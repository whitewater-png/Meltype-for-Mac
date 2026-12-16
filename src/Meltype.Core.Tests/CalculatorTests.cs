// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>P49 (本家 #796): 計算式の評価。四則演算と括弧だけを自前で読む。</summary>
internal static class CalculatorTests
{
    [Test]
    public static void Evaluate_BasicArithmetic()
    {
        Assert.Equal("7", Calculator.Evaluate("1+2*3"));
        Assert.Equal("9", Calculator.Evaluate("(1+2)*3"));
        Assert.Equal("2.5", Calculator.Evaluate("10/4"));
        Assert.Equal("0.3333333333", Calculator.Evaluate("1/3"), "小数 10 桁で丸める");
        Assert.Equal("2", Calculator.Evaluate("-3+5"), "負の数");
        Assert.Equal("3", Calculator.Evaluate("1.5*2"), "小数");
        Assert.Equal("7", Calculator.Evaluate("1+2*3="), "末尾の = は無視");
        Assert.Equal("3", Calculator.Evaluate("１＋２"), "全角の数字と記号");
        Assert.Equal("12", Calculator.Evaluate("3×4"), "×");
        Assert.Equal("5", Calculator.Evaluate("10÷2"), "÷");
    }

    [Test]
    public static void Evaluate_RejectsInvalidExpressions()
    {
        foreach (var text in new[] { "", "1", "abc", "1+", "(1+2", "1/0", "1e15", "1+2a", new string('1', 81) })
            Assert.True(Calculator.Evaluate(text) is null, text);
        Assert.True(Calculator.Evaluate("1000000000000000+0") is null, "1e15 以上は出さない");
        Assert.Equal("100000000000000", Calculator.Evaluate("100000000000000+0"), "1e14 は出せる");
    }

    [Test]
    public static void Evaluate_Boundaries_FoundByMutationTesting()
    {
        // 変異テスト (2026-12-16) で、境界の演算子を変えても落ちなかった箇所を固定する。
        Assert.Equal("2", Calculator.Evaluate("1+" + new string('0', 77) + "1"), "ちょうど 80 文字は式として読む");
        Assert.True(Calculator.Evaluate("1+" + new string('0', 78) + "1") is null, "81 文字は式にしない");
        Assert.Equal("10", Calculator.Evaluate("９+１"), "全角の ９ も数字");
        Assert.True(Calculator.Evaluate("10^15") is null, "べき乗の結果がちょうど 1e15 でも出さない");
        Assert.Equal("100000000000000", Calculator.Evaluate("10^14"), "べき乗の結果 1e14 は出せる");
        Assert.True(Calculator.Evaluate("1+2)") is null, "閉じ括弧が余る式は式にしない");
        Assert.True(Calculator.Evaluate("(1+2))") is null, "閉じ括弧が余る式は式にしない (括弧つき)");
        Assert.Equal("0", Calculator.Evaluate("2*0"), "0 を掛けるのは式");
        Assert.Equal("0", Calculator.Evaluate("0/5"), "0 を割られる側は式");
        Assert.True(Calculator.Evaluate("5/0") is null, "0 で割るのは式にしない");
    }

    [Test]
    public static void Evaluate_HyphenOnly_RejectsDateAndPhoneLikeSequences()
    {
        // Q24: - だけが演算子の列は、日付・電話番号のことが多い。= で終わらなければ - は 1 個までしか式と見なさない。
        foreach (var text in new[] { "2026-10-27", "03-1234-5678", "10-3-2", "２０２６－１０－２７" })
            Assert.True(Calculator.Evaluate(text) is null, text + " は式ではない: " + Calculator.Evaluate(text));
    }

    [Test]
    public static void Evaluate_HyphenOnly_AcceptsSingleMinusOrEqualsSuffix()
    {
        Assert.Equal("7", Calculator.Evaluate("10-3"), "- が 1 個なら式");
        Assert.Equal("7", Calculator.Evaluate("10-3="), "= つき");
        Assert.Equal("5", Calculator.Evaluate("10-3-2="), "= で終われば - が 2 個でも式");
        Assert.Equal("5", Calculator.Evaluate("2*3-1"), "* を含めば - が何個でも式");
        Assert.Equal("-4", Calculator.Evaluate("1+2-3-4"), "+ を含めば - が何個でも式");
        Assert.Equal("-3", Calculator.Evaluate("-3"), "単独の -3 は今までどおり (- が 1 個)");
    }

    [Test]
    public static void Evaluate_NegativeZero_IsShownAsZero()
    {
        // L4b-3: 0*-1 は -0.0 になり、"0.##########" が -0 と出していた。
        Assert.Equal("0", Calculator.Evaluate("0*-1"));
        Assert.Equal("0", Calculator.Evaluate("-0"));
    }
    [Test]
    public static void Evaluate_Power()
    {
        // 要件 006 (本家 #1403): ^ はべき乗。右結合で、* / より先、単項の - より先。
        Assert.Equal("1024", Calculator.Evaluate("2^10"));
        Assert.Equal("1024", Calculator.Evaluate("2^10="), "= つき");
        Assert.Equal("8", Calculator.Evaluate("(1+1)^3"), "括弧");
        Assert.Equal("1024", Calculator.Evaluate("２＾１０"), "全角");
        Assert.Equal("512", Calculator.Evaluate("2^3^2"), "右結合 (2^(3^2))");
        Assert.Equal("-4", Calculator.Evaluate("-2^2"), "単項の - より先 (-(2^2))");
        Assert.Equal("4", Calculator.Evaluate("(-2)^2"), "括弧の中の負の数");
        Assert.Equal("0.5", Calculator.Evaluate("2^-1"), "負の指数");
        Assert.Equal("13", Calculator.Evaluate("1+3*2^2"), "* より先");
        Assert.Equal("1.4142135624", Calculator.Evaluate("2^0.5"), "小数の指数");
        Assert.Equal("100000000000000", Calculator.Evaluate("10^14"), "1e14 は出せる");
        Assert.Equal("95367431640625", Calculator.Evaluate("5^20"), "本家 #1403 の例 (約 95 兆) は上限 1e15 の内側なので出す");
    }

    [Test]
    public static void Evaluate_Power_RejectsHugeAndInvalid()
    {
        // 途中の値でも 1e15 以上・実数でない・無限大になるべき乗は出さない (固まらない・表示を崩さない)。
        foreach (var text in new[] { "5^25", "10^15", "10^100", "10^100/10^90", "9^9^9", "(-8)^0.5", "0^-1", "^^", "^_^", "3^", "^3", "2^^3", "2^(1" })
            Assert.True(Calculator.Evaluate(text) is null, text + " は null: " + Calculator.Evaluate(text));
    }
}
