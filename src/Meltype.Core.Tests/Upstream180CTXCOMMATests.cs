// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;

namespace Meltype.Tests;

/// <summary>
/// 要件 086: 前の文字が数字で終わる (英文の続きでない) とき、先頭の , を「英語の後」として半角に固定しない。
/// 前の文字は Host.PrecedingText で渡す (実機の InputController が渡すキャレット前の文字列と同じ道)。
/// </summary>
internal static class Upstream180CTXCOMMATests
{
    private static (string doc, string cand) Run(string? before, string typed, string tail)
    {
        var k = new CompositionTests.Keyboard(live: true);
        k.Host.PrecedingText = before;
        k.Type(typed + tail);
        var v = k.Host.View;
        var cand = tail == " " && v is not null && v.Converting ? string.Join("/", v.Candidates.Take(3)) : "";
        return (k.Host.Document, cand);
    }

    // 前が数字で終わり英文でない: , は日本語の読点になる (,, → 、、 / ,,, Space は候補が出る)
    private static readonly string?[] NumberBefores = ["1,000", "100", "今日は100", "Z。 … 100", "今日は\n100", "今日は 100 ", "東京2", "今日は、100", "今日は“100”", "今日は… 100", "今日は😀100", "今日は\u3000100"];
    // 前が英文・英単語: 今までどおり半角
    private static readonly string?[] EnglishBefores = ["Hello", "I want ", "今日は GitHub ", "I have 2", "GitHub 100", "In 2020", "abc2", "“Hello” 100", "Hello — 100", "Hello… 100", "café 100", "Привет 100", "Zürich 2026", "Hello\u3000100", "Hello \u3000100", "Hello\u3000\u3000100", "Hello 😀 100", "Hello😀100", "Hello 🇯🇵 100"];
    // 数字ではない前: 今までどおり (日本語は読点、空・改行は読点)
    private static readonly string?[] OtherBefores = [null, "", "今日は晴れ。", "今日は", "今日は\n", "東京", "今日は、", " "];

    [Test]
    public static void AfterNumberCommasBecomeJapanese()
    {
        foreach (var before in NumberBefores)
            foreach (var tail in new[] { "\n", " " })
            {
                Assert.Equal("、", Run(before, ",", "\n").doc, $"{before} , Enter");
                Assert.Equal("、、", Run(before, ",,", "\n").doc, $"{before} ,, Enter");
                var (doc, cand) = Run(before, ",,,", tail);
                if (tail == " ") Assert.True(cand.Length > 0, $"{before} ,,, Space は候補が出る: [{doc}]");
                else Assert.Equal(",,,", doc, $"{before} ,,, Enter は打ったまま (082)");
            }
    }

    [Test]
    public static void AfterEnglishCommasStayHalfWidth()
    {
        foreach (var before in EnglishBefores)
        {
            Assert.Equal(",", Run(before, ",", "\n").doc, $"{before} , Enter");
            Assert.Equal(",,", Run(before, ",,", "\n").doc, $"{before} ,, Enter");
            Assert.Equal(",,,", Run(before, ",,,", "\n").doc, $"{before} ,,, Enter");
            Assert.Equal("", Run(before, ",,,", " ").cand, $"{before} ,,, Space は候補が出ない (英語の後)");
        }
    }

    [Test]
    public static void OtherPrecedingUnchanged()
    {
        foreach (var before in OtherBefores)
        {
            Assert.Equal("、、", Run(before, ",,", "\n").doc, $"{before} ,, Enter");
            Assert.True(Run(before, ",,,", " ").cand.Length > 0, $"{before} ,,, Space は候補が出る");
        }
    }

    [Test]
    public static void DigitGroupingInsideNumberIsNotBroken()
    {
        // 数字の中の桁区切り: , の後ろに数字が続くなら半角のまま (1,000 を打つ途中)
        Assert.Equal("1,000", Run(null, "1,000", "\n").doc, "1,000 を続けて打つ");
        Assert.Equal(",000", Run("100", ",000", "\n").doc, "100 の後に ,000");
        Assert.Equal("1,000", Run("今日は", "1,000", "\n").doc, "今日は の後に 1,000");
    }
}
