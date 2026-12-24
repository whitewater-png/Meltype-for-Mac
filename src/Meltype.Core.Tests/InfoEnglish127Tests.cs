// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 127: info・hwinfo・hyinfo が いんふぉ になっていた。英字のまま残す。
/// ただし いんふぉ で始まる外来語 (インフォーマル) と、日本語のすぐ後ろ (kaiinfo-mu = 会員フォーム) は今までどおり。
/// 文書: docs/requirements/127-info-english.md
/// </summary>
internal static class InfoEnglish127Tests
{
    [Test]
    public static void Req127_Info_StaysEnglish() => Check(
        [
            ("info", "info"),
            ("info64", "info64"),
            ("hyinfo64", "hyinfo64"),
            ("hyinfo", "hyinfo"),
            ("hwinfo", "hwinfo"),
            ("infowo", "infoを"),
            ("hyinfowo", "hyinfoを"),
            ("kyouhahwinfo", "きょうはhwinfo"),
            ("infoga", "infoが"),
            ("infono", "infoの"),
            ("infode", "infoで"),
            ("infodesu", "infoです"),
            ("infokara", "infoから"),
            ("infomiru", "infoみる"),
            ("infowomiru", "infoをみる"),
            ("infonituite", "infoについて"),
            ("info.txt", "info.txt"),
            ("info-desk", "info-desk"),
            ("infobox", "infobox"),
            ("infobo-do", "infoぼーど"),
            ("infoshisutemu", "infoしすてむ"),
            ("infoguraidesu", "infoぐらいです"),
            ("infoba-jon", "infoばーじょん"),
            ("info-menu", "info-menu"),
        ]);

    [Test]
    public static void Req127_Guards_JapaneseKept() => Check(
        [
            ("Info", "Info"),
            ("INFO", "INFO"),
            ("sysinfo", "sysinfo"),
            ("cpuinfo", "cpuinfo"),
            ("hwinfo64", "hwinfo64"),
            ("hwinfowo", "hwinfoを"),
            ("win64", "win64"),
            ("information", "information"),
            ("informal", "informal"),
            ("info@example.com", "info@example.com"),
            ("infome-shon", "いんふぉめーしょん"),
            ("infome-shonwo", "いんふぉめーしょんを"),
            ("infomeshon", "いんふぉめしょん"),
            ("infomedhia", "いんふぉめでぃあ"),
            ("info-maru", "いんふぉーまる"),
            ("info-manto", "いんふぉーまんと"),
            ("info-mudokonsento", "いんふぉーむどこんせんと"),
            ("infogurafikku", "いんふぉぐらふぃっく"),
            ("infomathikusu", "いんふぉまてぃくす"),
            ("infoma-sharu", "いんふぉまーしゃる"),
            ("infodemikku", "いんふぉでみっく"),
            ("infoteinmento", "いんふぉていんめんと"),
            ("kaiinfo-mu", "かいいんふぉーむ"),
            ("shainforo-", "しゃいんふぉろー"),
            ("onrainfo-mu", "おんらいんふぉーむ"),
            ("dezainfonto", "でざいんふぉんと"),
            ("meinforuda", "めいんふぉるだ"),
            ("mainfo-mu", "mainふぉーむ"),
            ("insutainforo-", "いんすたいんふぉろー"),
            ("kyouhainfo", "きょうはいんふぉ"),
            ("infura", "いんふら"),
            ("indo", "いんど"),
            ("info-mu", "いんふぉーむ"),
            ("info-muwo", "いんふぉーむを"),
            ("info-ma-", "いんふぉーまー"),
            ("info-marithi", "いんふぉーまりてぃ"),
            ("infomateikusu", "いんふぉまていくす"),
            ("infomatikusu", "いんふぉまちくす"),
            ("infomatikkusu", "いんふぉまちっくす"),
            ("infothinmento", "いんふぉてぃんめんと"),
            ("infoshi-ku", "いんふぉしーく"),
            ("infome-ru", "いんふぉめーる"),
        ]);

    [Test]
    public static void Req127_LearnedWords()
    {
        // 日本語と覚えた info は、覚えたほうを使う
        Assert.Equal("いんふぉ", TypeWithMemory("info", english: false), "日本語と覚えた info");
        // 英語と覚えていても、いんふぉ で始まる外来語はかな (main を英字で覚えたときの マインド と同じ)
        Assert.Equal("いんふぉーまる", TypeWithMemory("info-maru", english: true), "英語と覚えた info + ーまる");
        // 日本語のすぐ後ろでも、英語と覚えた info は英字
        Assert.Equal("きょうはinfo", TypeWithMemory("kyouhainfo", english: true), "英語と覚えた info が日本語の後ろ");
    }

    private static string TypeWithMemory(string typed, bool english)
    {
        var memory = new Composition.LanguageMemory(null);
        memory.Remember("info", english, explicitChoice: true);
        CompositionTests.Detector.Memory = memory;
        try
        {
            var k = new CompositionTests.Keyboard(languages: memory);
            k.Type(typed + "\n");
            return k.Host.Document;
        }
        finally
        {
            CompositionTests.Detector.Memory = null;
        }
    }

    private static void Check((string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }
}
