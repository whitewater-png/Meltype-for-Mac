// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 127: hwinfo・hyinfo が hうぃんふぉ・hいんふぉ になっていた。英字のまま残す (この 2 語だけ。info 単独は変えていない)。
/// んふぉ を含む日本語・外来語 (会員フォーム・インフォーマル) は今までどおり。
/// 文書: docs/requirements/127-info-english.md
/// </summary>
internal static class InfoEnglish127Tests
{
    [Test]
    public static void Req127_HwinfoHyinfo_StayEnglish() => Check(
        [
            ("hyinfo64", "hyinfo64"),
            ("hyinfo", "hyinfo"),
            ("hwinfo", "hwinfo"),
            ("hyinfowo", "hyinfoを"),
            ("kyouhahwinfo", "きょうはhwinfo"),
            ("hyinfodemiru", "hyinfoでみる"),
        ]);

    /// <summary>
    /// 英字で確定した後に日本語を打っても、かなに書き換わらない (設定「確定後も文脈に合わせて直す」が ON でも)。
    /// Enter で確定した形と、Space で区切った形。
    /// </summary>
    [Test]
    public static void Req127_CommittedWord_IsNotRewritten() => Check(
        [
            ("hwinfo\nwokakunin", "hwinfoをかくにん"),
            ("hyinfo\nwokakunin", "hyinfoをかくにん"),
            ("hyinfo64\nwokakunin", "hyinfo64をかくにん"),
            ("hwinfo wokakunin", "hwinfo をかくにん"),
            ("hyinfo wokakunin", "hyinfo をかくにん"),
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
            ("hwinfonokakunin", "hwinfoのかくにん"),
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
        ]);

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
