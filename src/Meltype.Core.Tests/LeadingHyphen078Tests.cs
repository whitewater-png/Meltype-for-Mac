// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 078: 語の頭の - 1 本のすぐ後ろが英語の区間 (英単語) なら、- を長音 ー にせず半角のまま英語の区間に入れる
/// (検索の除外 -sale → ーsale になっていた。-filter のようにローマ字で読めない語は前から守られていた)。
/// 直る入力と、同じ形の守る入力を同じ場所に置く。文書: docs/requirements/078-leading-hyphen-english.md
/// </summary>
internal static class LeadingHyphen078Tests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。</summary>
    private static CompositionTests.Keyboard Typed(string keys, string? preceding = null)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            // 入力欄のキャレットの前にある (と見なす) 確定済みの文字。Document には入らないので、確定した文字だけを比べる
            k.Host.PrecedingText = preceding;
            k.Type(keys);
            return k;
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static void Check(Dictionary<string, string> cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Typed(typed + "\n").Host.Document.TrimEnd(), typed);
    }

    [Test]
    public static void Req078_LeadingHyphenBeforeEnglishWord_StaysHyphen()
    {
        Check(new()
        {
            ["-sale"] = "-sale",
            ["-tag"] = "-tag",
            ["-hello"] = "-hello",
            ["-line"] = "-line",
            // 後ろの助詞は今までどおり日本語
            ["-salewo"] = "-saleを",
        });
    }

    [Test]
    public static void Req078_LeadingHyphen_ShowsHyphenWhileTyping()
    {
        // Enter の前の表示も - のまま (確定と表示がずれない)
        var k = Typed("-sale");
        Assert.Equal("-sale", k.Host.View?.Text, "-sale を打ち終えた時点の表示");
    }

    [Test]
    public static void Req078_HyphenAfterCommittedSpace_StaysHyphen()
    {
        // 確定済みの文字の後ろの空白のあと (検索欄で 語 + 空白 + -除外語) も語の頭
        Assert.Equal("-sale", Typed("-sale\n", "検索 ").Host.Document.TrimEnd(), "空白の後ろ");
        // 日本語のすぐ後ろ (空白なし) は語の頭ではないので、今までどおり長音
        Assert.Equal("ーsale", Typed("-sale\n", "検索").Host.Document.TrimEnd(), "日本語のすぐ後ろ");
    }

    [Test]
    public static void Req078_Guards_KeepCurrentBehavior()
    {
        Check(new()
        {
            // 後ろが日本語の区間なら長音のまま
            ["-ringo"] = "ーりんご",
            ["-kyou"] = "ーきょう",
            ["-sorekara"] = "ーそれから",
            // 語の一部が日本語の区間に入る形は非目標 (今の値)
            ["-muted"] = "ーむted",
            // 箇条書き・長音・マイナス・数字の前
            ["- ringo"] = "- りんご",
            ["- hello"] = "- hello",
            ["sa-ba-"] = "さーばー",
            ["-10"] = "-10",
            ["kion-10do"] = "きおんー10ど",
            // 前から守られていたオプション
            ["-filter"] = "-filter",
            ["-rf"] = "-rf",
            ["-Sale"] = "-Sale",
            // 語の頭でない -
            ["kyou-sale"] = "きょうーsale",
            ["ringo-hello"] = "りんごーhello",
            // -- は K78 の範囲 (今の値)
            ["--sale"] = "ーーsale",
            ["---"] = "ーーー",
        });
    }
}
