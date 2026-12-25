// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 129: 予測の読みを、見えているとおりの文字 (英単語は打った英字のまま) から打ちかけの子音を除いたものにする。
/// 英単語をかなに直した読み (うぃんどwsあぷり) や子音の残った読み (ありがt) を変換エンジンに渡すと、
/// 崩れた候補 (ウィンドwsアプリ開発・有賀to) が返っていた。ここでは変換エンジンに渡る読みを見る (本物の候補は偽の変換エンジンでは測れない)。
/// </summary>
internal static class Prediction129Tests
{
    /// <summary>聞かれた読みを記録し、「読み + の続き」を 1 件だけ返す、偽の予測。</summary>
    private sealed class Engine
    {
        public List<string> Asked { get; } = [];

        public string? Last => Asked.Count == 0 ? null : Asked[^1];

        public IReadOnlyList<string> Predict(string reading)
        {
            Asked.Add(reading);
            return [reading + "の続き"];
        }
    }

    private static CompositionTests.Keyboard Keyboard(Engine engine, bool live = false, ConversionHistory? history = null, UserDictionary? dictionary = null) =>
        new(live: live, history: history, userDictionary: dictionary, predictions: engine.Predict);

    /// <summary>typed を打った後に、変換エンジンに聞いた最後の読み (1 度も聞いていなければ null)。</summary>
    private static string? AskedAfter(string typed, bool live = false)
    {
        var engine = new Engine();
        Keyboard(engine, live).Type(typed);
        return engine.Last;
    }

    private static string Predictions(CompositionTests.Keyboard k) => string.Join("|", k.Host.View?.Predictions ?? []);

    [Test]
    public static void Req129_EnglishSegment_KeepsTypedLetters()
    {
        foreach (var live in new[] { false, true })
        {
            foreach (var (typed, reading) in new[]
            {
                ("windowsapuri", "windowsあぷり"), ("windowsapu", "windowさぷ"), ("webapuri", "webあぷり"), ("googlekensaku", "googleけんさく"),
                ("excelnohyou", "excelのひょう"), ("zoomdekaigi", "zoomでかいぎ"), ("dataga", "dataが"), ("GitHubnokanri", "GitHubのかんり"),
                ("kyouhawindowsapuri", "きょうはwindowsあぷり"),
            })
            {
                var engine = new Engine();
                var k = Keyboard(engine, live);
                k.Type(typed);
                Assert.Equal(reading, engine.Last ?? "(聞いていない)", $"{typed} (ライブ変換 {live})");
                Assert.Equal(reading + "の続き", Predictions(k), $"{typed} の予測 (ライブ変換 {live})");
            }
        }
    }

    [Test]
    public static void Req129_Commit_LearnsShownReading()
    {
        var engine = new Engine();
        var history = new ConversionHistory(null);
        var k = Keyboard(engine, history: history);
        k.Type("windowsapuri");
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        Assert.Equal("windowsあぷりの続き", k.Host.Document, "選んだ予測がそのまま確定する");
        Assert.Equal("windowsあぷり→windowsあぷりの続き", string.Join(",", history.StoredEntries().Select(e => $"{e.Key}→{e.Value.Text}")), "見えているとおりの読みで覚える");
        Assert.True(history.Get("windowsあぷり") is null, "予測からの学習は、変換の最初の候補にしない (Q17)");
    }

    [Test]
    public static void Req129_PendingConsonant_PredictsFromTypedKana()
    {
        foreach (var (typed, reading) in new[]
        {
            ("arigat", "ありが"), ("toukyout", "とうきょう"), ("nihon", "にほ"), ("onegaish", "おねがい"), ("windowsapur", "windowさぷ"), ("100en", "100え"),
        })
        {
            Assert.Equal(reading, AskedAfter(typed) ?? "(聞いていない)", typed);
        }

        // F6 でひらがなにした表示でも同じ
        var engine = new Engine();
        var k = Keyboard(engine);
        k.Type("arigat");
        engine.Asked.Clear();
        k.Press(VirtualKeys.F6);
        Assert.Equal("ありが", engine.Last ?? "(聞いていない)", "arigat + F6");

        // 子音を除くと最小の文字数 (既定 2) に届かないときは聞かない (今までは かk で聞いて、書km のような候補が出た)
        foreach (var typed in new[] { "kak", "ot" }) Assert.True(AskedAfter(typed) is null, $"{typed} では聞かない: {AskedAfter(typed)}");
    }

    [Test]
    public static void Req129_ConsonantLeftAfterTypo_IsRemovedToo()
    {
        // arigat の次に k を打ち間違えて BackSpace で消すと、t は打ちかけではなくなるが、英字のまま見えている
        foreach (var (typed, back) in new[] { ("arigatk", 0), ("arigatk", 1) })
        {
            var engine = new Engine();
            var k = Keyboard(engine);
            k.Type(typed);
            for (var i = 0; i < back; i++) k.Press(VirtualKeys.Back);
            Assert.Equal("ありが", engine.Last ?? "(聞いていない)", $"{typed} + BackSpace {back} 回 (表示 {k.Showing})");
        }
    }

    [Test]
    public static void Req129_EnglishWithConsonantOnly_NoPrediction()
    {
        // 英単語のすぐ後ろが子音だけのときは、除くと英単語で終わるので、英語で終わっているときと同じく出さない (windowsn で windows10 が出ていた)
        foreach (var typed in new[] { "windowsn", "githubd", "kyouhawindowsn" })
        {
            var engine = new Engine();
            var k = Keyboard(engine);
            k.Type(typed[..^1]);
            engine.Asked.Clear();
            k.Type(typed[^1..]);
            Assert.True(k.Showing.EndsWith(typed[^7..], StringComparison.Ordinal), $"前提: {typed} は、英単語 + 子音と表示される: {k.Showing}");
            Assert.Equal("", Predictions(k), typed);
            Assert.True(engine.Last is null, $"{typed} では聞かない: {engine.Last}");
        }
    }

    [Test]
    public static void Req129_PendingConsonant_LearnsTypedKana()
    {
        var engine = new Engine();
        var history = new ConversionHistory(null);
        var k = Keyboard(engine, history: history);
        k.Type("arigat");
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        Assert.Equal("ありがの続き", k.Host.Document, "打ちかけの t は残らない");
        Assert.Equal("ありが→ありがの続き", string.Join(",", history.StoredEntries().Select(e => $"{e.Key}→{e.Value.Text}")), "子音を除いた読みで覚える");

        // 変換で選んで覚えた語は、子音の手前で予測を確定しても上書きしない (Q17)
        history = new ConversionHistory(null);
        history.Remember("とうきょう", "東京");
        k = Keyboard(new Engine(), history: history);
        k.Type("toukyout");
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        Assert.Equal("とうきょうの続き", k.Host.Document);
        Assert.Equal("東京", history.Get("とうきょう") ?? "(なし)", "変換の学習は残る");
    }

    [Test]
    public static void Req129_VisiblePendingKana_IsKept()
    {
        // 打ちかけでも、かなで見えているものは読みに入れる
        Assert.Equal("けっこん", AskedAfter("kekkonn") ?? "(聞いていない)", "nn の ん");
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = RomajiTable.Parse("ry\tらい\nryp\tりょう\n");
        romaji.CustomTable = () => table;
        try
        {
            Assert.Equal("とらい", AskedAfter("tory") ?? "(聞いていない)", "カスタムローマ字表の ry (続きがある打ちかけ)");
        }
        finally { romaji.CustomTable = previous; }
    }

    [Test]
    public static void Req129_UnitAfterDigits_IsKept()
    {
        // 数字のすぐ後ろの英字は単位の打ちかけ (50c → 50cm、10k → 10km)。除くと 50・10 の続きを聞いて、別の単位になる
        foreach (var (typed, reading) in new[] { ("50c", "50c"), ("5kg", "5kg"), ("10k", "10k"), ("kyouha10k", "きょうは10k") })
        {
            Assert.Equal(reading, AskedAfter(typed) ?? "(聞いていない)", typed);
        }
    }

    [Test]
    public static void Req129_RegisteredReadingWithConsonant_StillPredicted()
    {
        // 登録した読みには英字も入れられる (おk → OK)。打ちかけの子音を含む読みでも引き、先頭に置く
        var dictionary = new UserDictionary(null, builtIn: false);
        dictionary.Add("おt", "お疲れさまです");
        dictionary.Add("おk", "OK");
        dictionary.Add("tしゃつ", "Tシャツ");
        dictionary.Add("ありがとう", "有難う御座います"); // 子音を除いた読み (ありが) でも当たる語。子音まで合う語 (有り難く) を先にする
        dictionary.Add("ありがt", "有り難く");
        dictionary.LoadTerms([], null, ["# 名称: 自作\nおs\tお世話様\n"]);
        foreach (var (typed, expected) in new[]
        {
            ("ot", "お疲れさまです"), ("ok", "OK"), ("os", "お世話様"), ("tsha", "Tシャツ"), ("arigat", "有り難く"),
        })
        {
            var k = Keyboard(new Engine(), dictionary: dictionary);
            k.Type(typed);
            Assert.Equal(expected, k.Host.View?.Predictions?.FirstOrDefault() ?? "(出ない)", $"{typed}: " + Predictions(k));
            Assert.Equal(k.Host.View!.Predictions!.Count, k.Host.View.Predictions.Distinct().Count(), $"{typed}: 同じ語を 2 回出さない: " + Predictions(k));
        }

        // 短い読みは、子音を含む読みで覚える (お だけでは覚えない)
        var history = new ConversionHistory(null);
        var ok = Keyboard(new Engine(), history: history, dictionary: dictionary);
        ok.Type("ok");
        ok.Press(VirtualKeys.Tab);
        ok.Press(VirtualKeys.Return);
        Assert.Equal("OK", ok.Host.Document);
        Assert.Equal("おk→OK", string.Join(",", history.StoredEntries().Select(e => $"{e.Key}→{e.Value.Text}")));
    }

    [Test]
    public static void Req129_RegisteredReadingWithConsonant_KeepsUsageOrderAndLimit()
    {
        // 使った回数の多い登録語が上に来ること・最大 8 個・重なりを除くことは、子音を含む読みで引いた語でも今までどおり
        var dictionary = new UserDictionary(null, builtIn: false);
        dictionary.Add("おk", "OK");
        dictionary.Add("おk", "👌");
        var history = new ConversionHistory(null);
        var k = Keyboard(new Engine(), history: history, dictionary: dictionary);
        k.Type("ok");
        Assert.Equal("OK|👌", Predictions(k), "前提: 使う前は登録した順");
        k.Controller.SelectPrediction(1);
        Assert.Equal("👌", k.Host.Document);
        k = Keyboard(new Engine(), history: history, dictionary: dictionary);
        k.Type("ok");
        Assert.Equal("👌|OK", Predictions(k), "1 度選んだ語が上");

        // 子音を除いた読みでだけ当たる語 6 個と、子音まで合う語 5 個 (合わせて 11 個)
        for (var i = 0; i < 6; i++) dictionary.Add("ありがとう", $"有難う{i}");
        for (var i = 0; i < 5; i++) dictionary.Add("ありがt", $"有り難く{i}");
        k = Keyboard(new Engine(), dictionary: dictionary);
        k.Type("arigat");
        var predictions = k.Host.View!.Predictions!;
        Assert.Equal(8, predictions.Count, "最大 8 個: " + Predictions(k));
        Assert.Equal(8, predictions.Distinct().Count(), "重ならない: " + Predictions(k));
        Assert.True(predictions.Take(5).All(p => p.StartsWith("有り難く")), "子音まで合う語が先: " + Predictions(k));
    }

    [Test]
    public static void Req129_LearnedGarbage_IsNotLifted()
    {
        // 前に崩れた予測 (ありがt → 有賀to) を選んだことがあっても、子音を含む読みで先頭に引き上げない。履歴の語として後ろに残るだけ
        var history = new ConversionHistory(null);
        history.Remember("ありがt", "有賀to", fromPrediction: true);
        var k = Keyboard(new Engine(), history: history);
        k.Type("arigat");
        Assert.Equal("ありがの続き|有賀to", Predictions(k));
    }

    [Test]
    public static void Req129_HiraganaMode_KeepsShownKana()
    {
        // F6 でひらがなにすると、英単語も見えているとおりのかなで聞く (途中に残る英字は除かない。今までと同じ)
        var engine = new Engine();
        var k = Keyboard(engine);
        k.Type("windowsapuri");
        engine.Asked.Clear();
        k.Press(VirtualKeys.F6);
        Assert.Equal("うぃんどwsあぷり", engine.Last ?? "(聞いていない)");
    }

    [Test]
    public static void Req129_JapaneseReading_Unchanged()
    {
        // 日本語だけを打って子音で止まっていないときは、今までの読み (AllKana) と同じ。読みの途中の英字 (3d・t) も除かない
        foreach (var typed in new[]
        {
            "kaigi", "apuri", "yoroshikuonegaishimasu", "kyouhaiitenkidesune", "gakkoudetanoshiku", "3dpurinta", "3gatsu", "2026nenn", "tshatsu", "ra-men", "konnnichiha",
        })
        {
            var engine = new Engine();
            var k = Keyboard(engine);
            var text = new CompositionText(CompositionTests.Detector);
            var compared = 0;
            foreach (var c in typed)
            {
                engine.Asked.Clear();
                k.Type(c.ToString());
                text.Append(c);
                var kana = text.AllKana(final: false);
                if (engine.Last is null || text.AllKana(final: false).Length > text.CompletedKana().Length && char.IsAsciiLetter(kana[^1])) continue;
                Assert.Equal(kana, engine.Last, $"{typed} の {text.Raw}");
                compared++;
            }
            Assert.True(compared > 0, $"{typed}: 1 度も比べていない");
        }
        Assert.Equal("3dぷりんた", AskedAfter("3dpurinta") ?? "(聞いていない)");
        Assert.Equal("tしゃつ", AskedAfter("tshatsu") ?? "(聞いていない)");
    }

    [Test]
    public static void Req129_EndsWithEnglish_StillNoPrediction()
    {
        foreach (var typed in new[] { "google", "kyouhagoogle", "windowsap" })
        {
            var k = Keyboard(new Engine());
            k.Type(typed);
            Assert.Equal("", Predictions(k), typed + ": 英語で終わっているときは出さない");
        }
    }
}
