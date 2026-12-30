// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 194: Zenzai が ON のとき、覚えた変換 (こうえんは → 講演は) は、前後の文が別の語 (公園は) をはっきり推す文では 1 番目にしない。2 番目に残す。
/// 選び直した文と、前後の文に手がかりが無い文では、今までどおり覚えた変換を使う。
/// </summary>
internal static class LearnedFits194Tests
{
    private const string Walk = "子どもと近所を散歩した。";
    private const string Lecture = "大学の先生の話を聞いた。";

    /// <summary>こうえんは を 公園は にする変換エンジン。Lead は、文脈ごとの「公園 と書くほうが 講演 と書くより自然な分」(文脈なしは null)。</summary>
    private sealed class ScoringConverter : IKanjiConverter, IConversionScorer
    {
        public Dictionary<string, double> Lead { get; } = new() { [""] = 1, [Walk] = 6, [Lecture] = -4 };
        public bool Ready { get; set; } = true;
        public List<(string? Context, string Reading, string Text)> Asked { get; } = [];

        public string? Convert(string hiragana) => hiragana == "こうえんは" ? "公園は" : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => hiragana switch
        {
            "こうえんは" => [new("こうえんは", "公園は")],
            "こうえんはひろい" => [new("こうえんは", "公園は"), new("ひろい", "広い")],
            _ => null,
        };

        public double? Score(string? context, string reading, string text)
        {
            Asked.Add((context, reading, text));
            return !Ready ? null : text.Contains("公園") ? -1 : -1 - Lead[context ?? ""];
        }
    }

    private static ConversionHistory Learned()
    {
        var history = new ConversionHistory(null);
        history.Remember("こうえんは", "講演は");
        return history;
    }

    private static CompositionTests.Keyboard Keyboard(IKanjiConverter converter, ConversionHistory history, string before, bool live = false, bool zenzai = true)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, converter: converter, moreCandidates: r => r == "こうえんは" ? ["公園は", "講演は", "公演は"] : []) { WideContext = zenzai };
        k.Host.PrecedingText = before;
        return k;
    }

    private static string Convert(IKanjiConverter converter, ConversionHistory history, string before, string keys = "kouenha", bool zenzai = true)
    {
        var k = Keyboard(converter, history, before, zenzai: zenzai);
        k.Type(keys + " \n");
        return k.Host.Document;
    }

    [Test]
    public static void Req194_ContextForAnotherWord_ShowsTheEngineAnswerFirst()
    {
        Assert.Equal("公園は", Convert(new ScoringConverter(), Learned(), Walk), "散歩の文");
        Assert.Equal("公園は広い", Convert(new ScoringConverter(), Learned(), Walk, "kouenhahiroi"), "後ろに続きがある文");
        var live = Keyboard(new ScoringConverter(), Learned(), Walk, live: true);
        live.Type("kouenha\n");
        Assert.Equal("公園は", live.Host.Document, "ライブ変換のまま Enter");
        // 覚えた変換は、候補の 2 番目に残る
        var k = Keyboard(new ScoringConverter(), Learned(), Walk);
        k.Type("kouenha ");
        k.Press(VirtualKeys.Down);
        k.Type("\n");
        Assert.Equal("講演は", k.Host.Document, "↓ を 1 回で、覚えた変換");
    }

    [Test]
    public static void Req194_NoHintInTheContext_KeepsTheLearnedWord()
    {
        Assert.Equal("講演は", Convert(new ScoringConverter(), Learned(), Lecture), "覚えた変換に合う文");
        Assert.Equal("講演は", Convert(new ScoringConverter(), Learned(), ""), "前の文が無い");
        // 差が「文脈なしの差 + 余裕 (2)」までは覚えた変換
        foreach (var (lead, expected) in new[] { (2.9, "講演は"), (3.1, "公園は") })
        {
            var converter = new ScoringConverter();
            converter.Lead[Walk] = lead;
            Assert.Equal(expected, Convert(converter, Learned(), Walk), $"差 {lead}");
        }
        // もともとモデルが選びにくい語 (文脈なしの差が大きい) は、その分だけ強く残す
        var rare = new ScoringConverter();
        rare.Lead[""] = 9;
        Assert.Equal("講演は", Convert(rare, Learned(), Walk), "文脈なしでも選ばれにくい語");
    }

    [Test]
    public static void Req194_SentenceWhereItWasChosen_AlwaysShowsTheLearnedWord()
    {
        var converter = new ScoringConverter();
        var history = new ConversionHistory(null);
        var k = Keyboard(converter, history, Walk);
        k.Type("kouenhahiroi ");
        k.Press(VirtualKeys.Down);
        k.Type("\n");
        Assert.Equal("講演は広い", k.Host.Document, "散歩の文で、わざと 講演は を選ぶ");
        Assert.Equal("講演は広い", Convert(converter, history, Walk, "kouenhahiroi"), "同じ文では、次から 講演は");
        converter.Lead["もっと強い文。"] = 8;
        converter.Lead["もう少し弱い文。"] = 5;
        Assert.Equal("講演は", Convert(converter, history, "もう少し弱い文。"), "選び直した文より弱い差でも 講演は");
        Assert.Equal("公園は", Convert(converter, history, "もっと強い文。"), "選び直した文より強い差なら 公園は");
        // 忘れたら、文も忘れる
        history.Forget("こうえんは");
        Assert.Equal(0, history.LessonsFor("こうえんは", "講演は").Count, "Forget で消える");
    }

    [Test]
    public static void Req194_WithoutScores_WorksAsBefore()
    {
        Assert.Equal("講演は", Convert(new ScoringConverter { Ready = false }, Learned(), Walk), "Zenzai の準備中・休止中");
        var off = new ScoringConverter();
        Assert.Equal("講演は", Convert(off, Learned(), Walk, zenzai: false), "Zenzai が OFF");
        Assert.Equal(0, off.Asked.Count, "OFF では点を尋ねない");
        // エンジンの答えと覚えた変換が同じ・覚えた変換が無いときは、点を尋ねない (打鍵を遅くしない)
        var same = new ScoringConverter();
        var history = new ConversionHistory(null);
        history.Remember("こうえんは", "公園は");
        Convert(same, history, Walk);
        Convert(same, new ConversionHistory(null), Walk);
        Assert.Equal(0, same.Asked.Count, "食い違わなければ尋ねない");
    }

    [Test]
    public static void Req194_AskedOncePerSentence()
    {
        var converter = new ScoringConverter();
        var k = Keyboard(converter, Learned(), Walk);
        k.Type("kouenha ");
        k.Press(VirtualKeys.Escape);
        k.Type(" \n");
        Assert.Equal(converter.Asked.Distinct().Count(), converter.Asked.Count, "同じ文の点を 2 度尋ねない");
        Assert.Equal(4, converter.Asked.Count, "この文で 2 つ・文脈なしで 2 つ");
    }

    [Test]
    public static void Req194_ChosenSentences_AreNotWrittenToTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"meltype-194-{Guid.NewGuid():N}.json");
        try
        {
            var history = new ConversionHistory(path);
            var k = Keyboard(new ScoringConverter(), history, Walk);
            k.Type("kouenhahiroi ");
            k.Press(VirtualKeys.Down);
            k.Type("\n");
            history.Flush();
            Assert.Equal(1, history.LessonsFor("こうえんは", "講演は").Count, "プロセスの中では覚えている");
            var json = System.Text.RegularExpressions.Regex.Unescape(File.ReadAllText(path));   // かなは符号の形で書かれる
            Assert.True(json.Contains("こうえんは") && !json.Contains("ひろい") && !json.Contains("広い") && !json.Contains("散歩"), "文はファイルに書かない");
            history.Clear();
            Assert.Equal(0, history.LessonsFor("こうえんは", "講演は").Count, "すべて消去で、文も消える");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
