// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>要件 202: 英字で書く製品の正式な名前を、同梱の語句 (phrases.txt) で最初から出す。</summary>
internal static class ProductNames202Tests
{
    private static string Show(string reading) => string.Join("|", new UserDictionary(null).Split(reading)?.Select(p => p.Word ?? p.Reading) ?? [reading]);

    private static void Check(params (string Reading, string Expected)[] cases)
    {
        foreach (var (reading, expected) in cases) Assert.Equal(expected, Show(reading), reading);
    }

    [Test]
    public static void Req202_ProductName_IsOneWord() => Check(("ぷれみあぷろでどうがをつくる", "Premiere Pro|でどうがをつくる"), ("あたらしいあふたーえふぇくつ", "あたらしい|After Effects"),
        ("びっとろっかーをゆうこうにする", "BitLocker|をゆうこうにする"), ("びじゅあるすたじおこーどをひらく", "Visual Studio Code|をひらく"), ("まっくぶっくえあーがほしい", "MacBook Air|がほしい"));

    /// <summary>途中まで同じ読みの語は、製品名で切らない。</summary>
    [Test]
    public static void Req202_LongerWord_IsNotCut() => Check(("ぷれみあぷろぐらむにさんかする", "プレミアプログラム|にさんかする"), ("ぷれみあぷろじぇくと", "プレミアプロジェクト"),
        ("ふぁいなるかっとぷろせす", "ファイナルカットプロセス"), ("ちょびっとろっかーをかたづけた", "ちょびっと|ろっかーをかたづけた"), ("ふぁいんちゅーんする", "ファインチューン|する"), ("まっくみにいく", "まっくみにいく"),
        ("きゃらがぱわーあっぷするあいてむ", "きゃらがぱわーあっぷするあいてむ"), ("すたっくおーばーふろーがおきた", "すたっくおーばーふろーがおきた"), ("ぷれみあぷろぐらみんぐ", "プレミアプログラミング"),
        ("あいぱっどぷろてくと", "iPadプロテクト"), ("めいんちゅーんあっぷ", "メインチューン|あっぷ"), ("でざいんちゅーん", "デザインチューン"));
}
