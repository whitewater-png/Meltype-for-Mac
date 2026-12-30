// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 183: 日本語と英単語の混ざった文を、語ごとの判定に加えて文全体の区切り (SentenceLattice) で比べ、はっきり自然なほうにする。
/// 正解表: eval/cases/sentence-183.tsv。
/// </summary>
internal static class SentenceLattice183Tests
{
    /// <summary>実機と同じくスペルチェッカーあり (同梱の英単語の一覧) で打つ。学習は判定器とキーボードの両方に付ける。</summary>
    private static CompositionTests.Keyboard Typed(string keys, LanguageMemory? memory = null, Action<CompositionTests.Keyboard>? setup = null)
    {
        var detector = CompositionTests.Detector;
        var (previousSpell, previousMemory) = (detector.SpellChecker, detector.Memory);
        (detector.SpellChecker, detector.Memory) = (BuiltInWordChecker.Shared, memory);
        try
        {
            var k = new CompositionTests.Keyboard(languages: memory);
            setup?.Invoke(k);
            k.Type(keys);
            return k;
        }
        finally
        {
            (detector.SpellChecker, detector.Memory) = (previousSpell, previousMemory);
        }
    }

    private static string Committed(string keys, LanguageMemory? memory = null, Action<CompositionTests.Keyboard>? setup = null) =>
        Typed(keys + "\n", memory, setup).Host.Document;

    /// <summary>words をはっきり覚えた学習。日本語としてよく使う綴り (demo = でも) は 2 回で覚える決まりなので、2 回直したことにする。</summary>
    private static LanguageMemory Learned(bool english, params string[] words)
    {
        var memory = new LanguageMemory(null);
        foreach (var word in words) for (var i = 0; i < 2; i++) memory.Remember(word, english, explicitChoice: true);
        return memory;
    }

    [Test]
    public static void Data_IsEmbedded() => Assert.True(SentenceLattice.Shared is not null, "文全体の判定のデータ (dictionaries/lattice.bin) が埋め込まれている");

    [Test]
    public static void MixedSentences_SplitAtTheWords()
    {
        foreach (var (typed, expected) in new[]
        {
            ("reactnokonpo-nento", "reactのこんぽーねんと"), ("podwosakujosuru", "podをさくじょする"), ("statewokousinsuru", "stateをこうしんする"),
            ("konoapiwotukatteiru", "このapiをつかっている"), ("kyounotodowokaku", "きょうのtodoをかく"), ("senpainocodewoyomu", "せんぱいのcodeをよむ"),
            ("kaishanodatawotorikomu", "かいしゃのdataをとりこむ"), ("senshuunokpiwomatomeru", "せんしゅうのkpiをまとめる"),
            // 途中に大文字がある名前を、日本語の中でも崩さない (前は jobのばcこっfLimitをふやす)
            ("backoffLimitwofuyasu", "backoffLimitをふやす"), ("jobnobackoffLimitwofuyasu", "jobのbackoffLimitをふやす"),
        })
            Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>英単語と同じ綴り (image・node・todo・data・demo・name・make) を含んでいても、日本語だけの文は日本語。</summary>
    [Test]
    public static void PlainJapanese_IsUnchanged()
    {
        foreach (var (typed, expected) in new[]
        {
            ("imagekiwomiteiru", "いまげきをみている"), ("kodomonodearu", "こどものである"), ("kyounotodoke", "きょうのとどけ"), ("hadatanoteire", "はだたのていれ"),
            ("sokodematteite", "そこでまっていて"), ("amewonamenagaraaruku", "あめをなめながらあるく"), ("makenikuikimochi", "まけにくいきもち"),
            ("sumaidearu", "すまいである"), ("sushi", "すし"), ("kyouhaiitenkidesu", "きょうはいいてんきです"),
        })
            Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>Enter の前に見えているものが、そのまま入る。</summary>
    [Test]
    public static void Showing_IsWhatEnterCommits()
    {
        foreach (var typed in new[] { "reactnokonpo-nento", "podwosakujosuru", "konoapiwotukatteiru", "kyounotodowokaku", "senpainocodewoyomu", "jobnobackoffLimitwofuyasu", "imagekiwomiteiru", "kodomonodearu",
            // 終わりが短い英単語・打ちかけの語で、ローマ字の打ち間違いにも見える形と、途中に大文字がある名前
            "kyouhadata", "konoapi", "korehacode", "tabemas", "des", "DaemonSetwosakusei" })
        {
            var showing = Typed(typed).Showing;
            Assert.Equal(showing, Committed(typed), typed);
        }
    }

    [Test]
    public static void LearnedWords_AreRespected()
    {
        // かなと覚えた語は、文全体では英単語が自然でも かな のまま
        Assert.Equal("このapiをつかっている", Committed("konoapiwotukatteiru"), "覚えていないとき");
        Assert.Equal("このあぴをつかっている", Committed("konoapiwotukatteiru", Learned(false, "api")), "api を かな と覚えた");
        Assert.Equal("せんぱいのこでをよむ", Committed("senpainocodewoyomu", Learned(false, "code")), "code を かな と覚えた");
        // 英語と覚えた語 (demo) は、英字の並びの途中 (webdemo) にあっても日本語にしない
        Assert.Equal("webでも", Committed("webdemo"), "覚えていないとき");
        Assert.Equal("webdemo", Committed("webdemo", Learned(true, "demo")), "demo を英語と覚えた");
    }

    /// <summary>設定「日本語入力中は一覧の語をかなで変換する」が ON のとき、一覧の語 (exe) は文の中でも かな。</summary>
    [Test]
    public static void KanaInJapaneseMode_ListedWordStaysKana()
    {
        var detector = CompositionTests.Detector;
        var previous = detector.KanaInJapaneseMode;
        try
        {
            detector.KanaInJapaneseMode = () => true;
            Assert.Equal("えぇ", Committed("exe"), "exe だけ");
            Assert.Equal("このえぇをうごかす", Committed("konoexewougokasu"), "文の中");
            detector.KanaInJapaneseMode = () => false;
            Assert.Equal("このexeをうごかす", Committed("konoexewougokasu"), "OFF なら英字");
        }
        finally { detector.KanaInJapaneseMode = previous; }
    }

    /// <summary>利用者のローマ字表の綴りを含む並びは、語ごとの判定のまま。含まない並びは文全体でみる。</summary>
    [Test]
    public static void CustomRomajiTable_RunWithAKey_KeepsWordJudgment()
    {
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = RomajiTable.Parse("qq\tき\n");
        try
        {
            romaji.CustomTable = () => table;
            Assert.Equal("このあぴをきる", Committed("konoapiwoqqru"), "表の綴り qq を含む");
            Assert.Equal("このapiをつかう", Committed("konoapiwotukau"), "表の綴りを含まない");
        }
        finally { romaji.CustomTable = previous; }
    }

    /// <summary>設定「子音の略入力を候補に出す」が ON なら、ast を英単語にせず、略入力の候補 (明日) が先頭に出る。</summary>
    [Test]
    public static void ConsonantAbbreviation_StillOffered()
    {
        var k = Typed("ast ", setup: k => k.ConsonantAbbreviations = true);
        Assert.Equal("明日", k.Host.View?.Candidates.FirstOrDefault(), "ast の候補の先頭");
    }

    /// <summary>kitte を 1 音消したとき、残りの kit を英単語にしない。</summary>
    [Test]
    public static void Backspace_LeavesSmallTsu() => Assert.Equal("きっ", Typed("kitte\b").Showing, "kitte + BackSpace");

    /// <summary>コード系アプリと、判定の強さが 標準 以外のときは、文全体ではみない (語ごとの判定の答えのまま)。</summary>
    [Test]
    public static void CodeAppAndOtherLevels_KeepWordJudgment()
    {
        foreach (var (name, setup) in new (string, Action<CompositionTests.Keyboard>)[]
        {
            ("コード系アプリ", k => k.CodeApp = true),
            ("控えめ", k => k.Level = DetectionLevel.Conservative),
            ("手動", k => k.Level = DetectionLevel.Manual),
            ("積極的", k => k.Level = DetectionLevel.Aggressive),
        })
        {
            Assert.Equal("このあぴをつかっている", Committed("konoapiwotukatteiru", setup: setup), name + ": api");
            Assert.Equal("せんぱいのこでをよむ", Committed("senpainocodewoyomu", setup: setup), name + ": code");
        }
    }

    /// <summary>どんな英字の並びでも落ちず、打った文字を取りこぼさない (1 文字の区間などで、範囲の外を読んでいた)。</summary>
    [Test]
    public static void RandomLetters_DoNotThrow()
    {
        var random = new Random(183);
        string[] parts = ["s", "su", "ssu", "tchi", "uru", "ha", "wo", "n", "nn", "-", "A", "PC", "get", "has", "pod", "Pod", "de", "x", "zh", "q", "info", "lan", "ios", "name", "c", "ch", "mouse", " ", "1", "(", "."];
        for (var i = 0; i < 4000; i++)
        {
            var typed = string.Concat(Enumerable.Range(0, random.Next(1, 7)).Select(_ => random.Next(4) == 0 ? ((char)('a' + random.Next(26))).ToString() : parts[random.Next(parts.Length)]));
            var text = new CompositionText(CompositionTests.Detector);
            foreach (var c in typed) text.Append(c);
            foreach (var final in new[] { false, true })
                Assert.Equal(text.Raw, string.Concat(text.Segments(final).Select(s => s.Raw)), typed);
        }
    }

    /// <summary>壊れたデータ (途中で切れた・印が違う) は使わず、語ごとの判定だけにする。</summary>
    [Test]
    public static void BrokenData_IsNotUsed()
    {
        using var stream = typeof(SentenceLattice).Assembly.GetManifestResourceStream("Meltype.dictionaries.lattice.bin")!;
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        Assert.Equal(true, SentenceLattice.IsWhole(data), "そのまま");
        Assert.Equal(false, SentenceLattice.IsWhole(data.AsSpan(0, data.Length - 1)), "1 バイト足りない");
        Assert.Equal(false, SentenceLattice.IsWhole(data.AsSpan(0, 100)), "頭だけ");
        data[0] ^= 1;
        Assert.Equal(false, SentenceLattice.IsWhole(data), "印が違う");
    }
}
