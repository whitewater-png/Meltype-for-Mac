// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;

namespace Meltype.Tests;

/// <summary>
/// 本家 v1.8.0 の #2378 (要件 081: 数字のすぐ後ろの , を読点に) と #2729 (要件 082: 3 つ以上続けた , は打ったまま) の取り込み。
/// </summary>
internal static class Upstream180PUNCTTests
{
    private static string Committed(string typed, PunctuationStyle style = PunctuationStyle.Japanese)
    {
        var k = new CompositionTests.Keyboard { Punctuation = style };
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>要件 081: 数字の末尾の , は読点になる。</summary>
    [Test]
    public static void CommaAtEndOfNumber_IsTouten()
    {
        foreach (var (typed, expected) in new[]
        {
            ("100,", "100、"), ("1,000,", "1,000、"), ("1.5,", "1.5、"), ("3.14,", "3.14、"), ("kyouha100,", "きょうは100、"),
            ("1,5,", "1,5、"), ("2024,", "2024、"), ("100,000,", "100,000、"),
        })
            Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>要件 081: 桁区切り・小数・後ろに続く入力は今までどおり。</summary>
    [Test]
    public static void CommaInsideNumber_IsKept()
    {
        foreach (var (typed, expected) in new[]
        {
            ("10,000", "10,000"), ("1,000", "1,000"), ("1,5", "1,5"), ("3.14", "3.14"), ("100.", "100."), ("1.5", "1.5"),
            ("1,000en", "1,000えん"), ("x64,arm64", "x64、arm64"), ("x64,ka", "x64、か"), ("kyou100,asu", "きょう100、あす"),
        })
            Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>要件 081: 読点は設定「句読点」に従う。</summary>
    [Test]
    public static void CommaAtEndOfNumber_FollowsPunctuationSetting()
    {
        Assert.Equal("100，", Committed("100,", PunctuationStyle.Comma), "，");
    }

    /// <summary>要件 081: 英文の続き (キャレットの前が空白で終わる英語) の数字の後の , は半角のまま。</summary>
    [Test]
    public static void CommaAfterNumber_InEnglishSentence_StaysHalfWidth()
    {
        foreach (var (before, typed, expected) in new[] { ("I want ", "2020,", "2020,"), ("In ", "100,", "100,"), ("Hello ", "1,000,", "1,000,"), ("", "100,", "100、"), ("きょうは", "100,", "100、") })
        {
            var k = new CompositionTests.Keyboard();
            k.Host.PrecedingText = before;
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, before + typed);
        }
        // Space で英文を続けても、英語の途中で変換にならない
        Assert.Equal("In 2020, we", Committed("In 2020, we"), "In 2020, we");
    }

    /// <summary>
    /// 要件 081: 表示 (showing) と確定 (committed) が、Enter・Space→Enter・F6 のどれでも一致する (査読の例)。
    /// F6 は打鍵そのまま・かなへの切替なので , に戻る。
    /// </summary>
    [Test]
    public static void CommaAfterNumber_ShowingMatchesCommitted()
    {
        foreach (var typed in new[] { "kyouha100,", "v1.2,", "x64,", "a1,", "Tokyo,2020,", "No.5,", "Q1,", "iPhone15,", "Windows11,", "1.5,", "100,", "1,000," })
        {
            foreach (var tail in new[] { "\n", " \n" })
            {
                var k = new CompositionTests.Keyboard();
                k.Type(typed);
                var showing = k.Showing ?? "";
                Assert.True(showing.EndsWith('、'), typed + ": 表示が読点で終わる " + showing);
                k.Type(tail);
                var committed = k.Host.Document.TrimEnd();
                Assert.True(committed.EndsWith('、'), typed + (tail == "\n" ? " Enter" : " Space→Enter") + ": 確定が読点で終わる: " + committed);
            }
            // F6 は打鍵そのまま・かなへの切替なので、読点は , に戻る (基準もそう)。押した後の表示と確定は一致する。
            var f6 = new CompositionTests.Keyboard();
            f6.Type(typed);
            var before = f6.Showing ?? "";
            f6.Press(0x75);
            var after = f6.Showing ?? "";
            Assert.True(before.EndsWith('、'), typed + " F6 前: " + before);
            Assert.True(after.EndsWith(','), typed + " F6 後は , に戻る: " + after);
            f6.Type("\n");
            Assert.Equal(after, f6.Host.Document, typed + " F6: 押した後の表示と確定");
        }
    }

    /// <summary>
    /// 要件 081: 数字のすぐ後ろの , の直前に漢字になる語があるとき (kyouha100,)、Space の変換で 今日は が先頭に出て、
    /// 確定は 今日は100、 になる (読みの末尾の 、 を変換エンジンに渡さない。査読の指摘)。
    /// </summary>
    [Test]
    public static void CommaAfterNumber_SpaceConvertsTheWordBefore()
    {
        foreach (var (typed, expected) in new[] { ("kyouha100,", "今日は100、"), ("kyou100,", "今日100、"), ("kyouha3,", "今日は3、"), ("kyouha1,000,", "今日は1,000、") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + " ");
            var view = k.Host.View!;
            Assert.True(view.Text.StartsWith(expected[..^1]) || view.Text == expected, typed + ": 変換の表示 " + view.Text);
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, typed + " Space→Enter");
        }
    }

    /// <summary>要件 082: 3 つ以上続けた , は打ったまま入る (今までは . になっていた)。</summary>
    [Test]
    public static void RepeatedCommas_AreKeptAsTyped()
    {
        foreach (var (typed, expected) in new[]
        {
            (",,,", ",,,"), (",,,,", ",,,,"), (",,,,,,", ",,,,,,"), (",,", "、、"), (",", "、"),
            ("...", "..."), ("....", "...."), ("..", "。。"),
        })
            Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>要件 082: 続けた , の後ろの日本語は今までの . と同じ扱い。</summary>
    [Test]
    public static void RepeatedCommas_ThenJapanese()
    {
        Assert.Equal(",,,か", Committed(",,,ka"), ",,,ka");
    }

    /// <summary>要件 082: Space で、打った数の読点・… が候補に出る。</summary>
    [Test]
    public static void RepeatedCommas_OfferTouten()
    {
        foreach (var (typed, want) in new[] { (",,, ", "、、、"), (",,, ", "..."), (",,, ", "…"), (",,,, ", ",,,,") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            var candidates = k.Host.View!.Candidates;
            Assert.True(candidates.Contains(want), typed + ": " + string.Join("|", candidates));
        }
    }
}
