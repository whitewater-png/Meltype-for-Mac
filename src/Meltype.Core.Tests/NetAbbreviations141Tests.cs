// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 141: ネットの略語 idk・lol・omg が いdk・ぉl・おmg に崩れていた。英字のまま残す。
/// 打ち間違いの直し (omgaku → おんがく、taidk → たいど) と、小書きの ぉ・っ (uloltu → うぉっ) は今までどおり。
/// 文書: docs/requirements/141-net-abbreviations-english.md
/// </summary>
internal static class NetAbbreviations141Tests
{
    [Test]
    public static void Req141_Abbreviations_StayEnglish() => Check(
        [
            ("idk", "idk"),
            ("lol", "lol"),
            ("omg", "omg"),
            ("idk lol", "idk lol"),
            ("idkwakaranai", "idkわからない"),
            ("idk wakaranai", "idk わからない"),
            ("idkkedo", "idkけど"),
            ("sorehalol", "それはlol"),
            ("sorehaidkwakaranai", "それはidkわからない"),
            ("sorewa lol", "それわlol"),
            ("soreomg", "それomg"),
            ("soreidk", "それidk"),
            ("yabaiidk", "やばいidk"),
            ("sugoilol", "すごいlol"),
            ("warotalol", "わろたlol"),
            ("majidelolyabai", "まじでlolやばい"),
            ("sorehalolyabai", "それはlolやばい"),
            ("kyouhalolwakaranai", "きょうはlolわからない"),
            ("kusololwakaranai", "くそlolわからない"),
            ("omg sugoi", "omg すごい"),
            ("sugoi omg", "すごいomg"),
            ("omgyabai", "omgやばい"),
            ("omgtte", "omgって"),
            ("omgda", "omgだ"),
            ("lolwo", "lolを"),
            ("lolda", "lolだ"),
            ("lolwarota", "lolわろた"),
            ("lolkara", "lolから"),
            ("lolkaita", "lolかいた"),
            ("I love lol", "I love lol"),
            ("idk what", "idk what"),
        ]);

    [Test]
    public static void Req141_Guards_Unchanged() => Check(
        [
            ("imo", "いも"),
            ("IDkyouyuu", "IDきょうゆう"),
            ("idkyouyuu", "idきょうゆう"),
            ("IDkyoka", "IDきょか"),
            ("watashinoIDkyouyuushite", "わたしのIDきょうゆうして"),
            ("androidkyouyuu", "androidきょうゆう"),
            ("COVIDkyuuzou", "COVIDきゅうぞう"),
            ("zoomgyoumu", "zoomぎょうむ"),
            ("roomgyousha", "roomぎょうしゃ"),
            ("ROMgyousha", "ROMぎょうしゃ"),
            ("https://x.com/lolkara", "https://x.com/lolkara"),
            ("ido", "いど"),
            ("olive", "olive"),
            ("omoi", "おもい"),
            ("omega", "omega"),
            ("logo", "logo"),
            ("Idk", "Idk"),
            ("LOL", "LOL"),
            ("OMG", "OMG"),
            ("rly", "rly"),
            ("pls", "pls"),
            ("btw", "btw"),
            ("tbh", "tbh"),
            ("omgaku", "おんがく"),
            ("omgakuwo", "おんがくを"),
            ("omga", "omega"),
            ("teidk", "ていど"),
            ("maidk", "まいど"),
            ("taidk", "たいど"),
            ("suraidk", "すらいど"),
            ("lole", "ぉぇ"),
            ("lolipoppu", "ぉぃぽっぷ"),
            ("uloltu", "うぉっ"),
            ("loltu", "ぉっ"),
            ("lolyabai@example.com", "lolyabai@example.com"),
            ("https://x.com/lolyabai", "https://x.com/lolyabai"),
        ]);

    /// <summary>英字で確定した後に日本語を打っても、かなに書き換わらない (Enter・Space のどちらで区切っても)。</summary>
    [Test]
    public static void Req141_CommittedWord_IsNotRewritten() => Check(
        [
            ("idk\nwokakunin", "idkをかくにん"),
            ("lol\nwokakunin", "lolをかくにん"),
            ("omg\nwokakunin", "omgをかくにん"),
            ("lol wokakunin", "lol をかくにん"),
        ]);

    /// <summary>割り直した後の BackSpace は、割り直した音だけを消す。</summary>
    [Test]
    public static void Req141_BackspaceAfterSplit() => Check(
        [
            ("idkwa\b", "idk"),
            ("lolya\bwarota", "lolわろた"),
        ]);

    /// <summary>英字と覚えた略語は、打ち間違いとして直さない。</summary>
    [Test]
    public static void Req141_LearnedEnglish_IsNotFixedAsTypo() => WithMemory("idk", true, [("taidk", "たidk")]);

    [Test]
    public static void Req141_LearnedOmg_IsNotFixedAsTypo() => WithMemory("omg", true, [("omgaku", "おmがく")]);

    /// <summary>判定の強さが「手動」なら割り直さない。</summary>
    [Test]
    public static void Req141_ManualLevel_IsNotSplit()
    {
        var k = new CompositionTests.Keyboard { Level = Meltype.Config.DetectionLevel.Manual };
        k.Type("lolya\n");
        Assert.Equal("ぉゃ", k.Host.Document, "lolya");
    }

    /// <summary>日本語と覚えた綴りは、割り直さない。</summary>
    [Test]
    public static void Req141_LearnedJapanese_IsNotSplit() => WithMemory("lol", false, [("lolya", "ぉゃ")]);

    private static void WithMemory(string word, bool english, (string Typed, string Expected)[] cases)
    {
        var memory = new Composition.LanguageMemory(null);
        memory.Remember(word, english, explicitChoice: true);
        CompositionTests.Detector.Memory = memory;
        try
        {
            Check(cases, memory);
        }
        finally
        {
            CompositionTests.Detector.Memory = null;
        }
    }

    private static void Check((string Typed, string Expected)[] cases, Composition.LanguageMemory? memory = null)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard(languages: memory);
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }
}
