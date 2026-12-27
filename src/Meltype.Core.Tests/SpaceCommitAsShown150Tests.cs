// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 150: 日本語の後ろに英字を続けた入力 (こうさかのiphone) を Space で確定したとき、見えていた字 (Enter の確定と同じ字) にする。
/// 変換エンジンの答えは、2026-12-27 に本物の azooKey (学習なし・Zenzai OFF) が返した文節をそのまま写したもの。
/// </summary>
internal static class SpaceCommitAsShown150Tests
{
    /// <summary>本物の答えを写した変換エンジン。表に無い読みは、かなのまま 1 文節で返す。学習を頼まれた回数を数える。</summary>
    private sealed class RecordedConverter : IKanjiConverter, ILearningConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["こうさかの"] = "こうさかの=高坂の", ["めるたいぷを"] = "めるたいぷを=メルタイプを", ["こうさかさんは"] = "こうさかさんは=香坂さんは", ["さんは"] = "さんは=山は", ["Aさんは"] = "Aさんは=Aさんは",
            ["きかんは"] = "きかんは=期間は", ["きょうはとてもあつい"] = "きょう=今日|はとても=はとても|あつい=熱い", ["きょう"] = "きょう=今日", ["きょうは"] = "きょうは=今日は", ["かいぎ"] = "かいぎ=会議",
            ["りょう"] = "りょう=量", ["まで"] = "まで=間で", ["から"] = "から=から", ["なの"] = "なの=名の", ["Aなの"] = "Aなの=Aなの", ["の"] = "の=の", ["を"] = "を=を",
            ["だけ"] = "だけ=竹", ["Aだけ"] = "Aだけ=Aだけ", ["だけ200"] = "だけ200=岳200", ["Aだけ200"] = "Aだけ200=Aだけ200", ["えんの"] = "えんの=塩の", ["35えんの"] = "35=35|えんの=円の",
            ["まい"] = "まい=米", ["3まい"] = "3まい=3枚", ["35まい"] = "35=35|まい=枚", ["5まん。"] = "5=5|まん。=マン。", ["まん。"] = "まん。=マン。", ["35まん。"] = "35=35|まん。=万。",
            // 直す前の道だけが頼む読み (記号の入った数字や登録語を含む読み全体)
            ["しょくじだけ200"] = "しょくじだけ200=食事岳200", ["12/25だけ"] = "12/25だけ=12/25岳", ["1,980えんの"] = "1,980えんの=1,980円の",
        };

        public int Learned { get; private set; }
        public string? Convert(string hiragana) => string.Concat(ConvertClauses(hiragana)!.Select(x => x.Text));
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            Answers.TryGetValue(hiragana, out var answer)
                ? answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList()
                : [new(hiragana, hiragana)];
        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses) => Learned++;
    }

    private static UserDictionary Words(params (string Reading, string Word)[] entries)
    {
        var words = new UserDictionary(null, builtIn: true);
        foreach (var (reading, word) in entries) Assert.True(words.Add(reading, word) is null, "登録できる: " + word);
        return words;
    }

    private static ConversionHistory History(params (string Reading, string Text)[] entries)
    {
        var history = new ConversionHistory(null);
        foreach (var (reading, text) in entries) history.Remember(reading, text);
        return history;
    }

    /// <summary>打って Space で確定した字。候補の窓は開かず、その場で確定する。</summary>
    private static string Space(string typed, UserDictionary? words = null, ConversionHistory? history = null, bool live = true)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, userDictionary: words ?? Words(), converter: new RecordedConverter());
        k.Type(typed + " ");
        Assert.True(!k.Controller.IsComposing, "その場で確定する: " + typed);
        return k.Host.Document;
    }

    /// <summary>Space で確定した字が期待どおりで、打っている間の表示・Enter だけで確定した字とも同じ。</summary>
    private static void SameAsShown(string typed, string expected, UserDictionary? words = null, ConversionHistory? history = null)
    {
        var k = new CompositionTests.Keyboard(live: true, history: history, userDictionary: words ?? Words(), converter: new RecordedConverter());
        k.Type(typed);
        Assert.Equal(expected, k.Showing, "打っている間の表示: " + typed);
        k.Type("\n");
        Assert.Equal(expected, k.Host.Document, "Enter だけで確定: " + typed);
        Assert.Equal(expected + " ", Space(typed, words, history), "Space で確定: " + typed);
    }

    // ---- 直す形 (実装前は落ちる) ----

    /// <summary>登録した語 (高坂の・メルタイプを になっていた)。</summary>
    [Test]
    public static void Req150_RegisteredWord_CommitsAsShown()
    {
        var words = Words(("こうさか", "香坂"), ("めるたいぷ", "Meltype"));
        SameAsShown("kousakanoiphone", "香坂のiphone", words);
        SameAsShown("merutaipuwogithub", "Meltypeをgithub", words);
        SameAsShown("githubwokousakanoiphone", "githubを香坂のiphone", words);
    }

    /// <summary>覚えた変換 (期間は になっていた)。</summary>
    [Test]
    public static void Req150_LearnedWord_CommitsAsShown() =>
        SameAsShown("kikannhaiphone", "気管はiphone", history: History(("きかんは", "気管は")));

    /// <summary>文脈の手がかり (contexts.txt の 今日 → 暑い)。何も登録していない人にも効く。</summary>
    [Test]
    public static void Req150_ContextHint_CommitsAsShown() => SameAsShown("kyouhatotemoatuigithub", "今日はとても暑いgithub");

    /// <summary>読みの中の数字・同梱の語句のすぐ後ろの助詞 (12/25岳github・食事岳200ml になっていた。要件 144 で残っていた形)。</summary>
    [Test]
    public static void Req150_ParticleInsideTheReading_CommitsAsShown()
    {
        SameAsShown("12/25dakegithub", "12/25だけgithub");
        SameAsShown("shokujidake200ml", "食事だけ200ml");
    }

    /// <summary>3 文字までの読みでも、登録した語を使う (量iphone になっていた)。表示は かな のまま。</summary>
    [Test]
    public static void Req150_ShortRegisteredWord() => Assert.Equal("リョウiphone ", Space("ryouiphone", Words(("りょう", "リョウ"))));

    /// <summary>英単語に挟まれた まで (github間でiphone になっていた)。</summary>
    [Test]
    public static void Req150_ParticleBetweenEnglish() => Assert.Equal("githubまでiphone ", Space("githubmadeiphone"));

    // ---- 守り (実装前から通る) ----

    /// <summary>3 文字までの読みは、かなで見せていても、確定で漢字にする。</summary>
    [Test]
    public static void Req150_ShortReading_IsStillConverted()
    {
        var k = new CompositionTests.Keyboard(live: true, converter: new RecordedConverter());
        k.Type("kyouiphone");
        Assert.Equal("きょうiphone", k.Showing, "打っている間はかな");
        k.Type(" ");
        Assert.Equal("今日iphone ", k.Host.Document);
    }

    /// <summary>エンジンの答えがかなの短い読み (から) は、別の語を覚えていても (空)、登録していても (菜乃) かなのまま。</summary>
    [Test]
    public static void Req150_ShortParticle_IgnoresLearnedOrRegisteredWord()
    {
        Assert.Equal("githubからiphone ", Space("githubkaraiphone", history: History(("から", "空"))));
        Assert.Equal("githubなのiphone ", Space("githubnanoiphone", Words(("なの", "菜乃"))));
    }

    /// <summary>数字の付いた短い読み (3まい) では、同じ読みの別の語を覚えていても (舞)、登録していても使わない。万 + 句点 (5マン。) も今までどおり 5万。</summary>
    [Test]
    public static void Req150_ShortCounter_IgnoresLearnedOrRegisteredWord()
    {
        foreach (var (words, history) in new[] { (Words(), History(("まい", "舞"))), (Words(("まい", "舞")), History()) })
        {
            Assert.Equal("3枚iphone ", Space("3maiiphone", words, history));
            Assert.Equal("iphone3枚google ", Space("iphone3maigoogle", words, history), "英単語の番号の後ろ");
            var k = new CompositionTests.Keyboard(live: true, history: history, userDictionary: words, converter: new RecordedConverter());
            k.Host.PrecedingText = "3";
            k.Type("maiiphone ");
            Assert.Equal("枚iphone ", k.Host.Document, "確定した 3 の後ろ");
        }
        Assert.Equal("5万。iphone ", Space("5mann.iphone"));
    }

    /// <summary>変換中に消して打ち直した文節 (設定 DeleteClauseOnBackspace) の後ろに残した文節は、この確定にも入る。</summary>
    [Test]
    public static void Req150_KeepsClausesAfterRetypedOne()
    {
        var k = new CompositionTests.Keyboard(live: true, userDictionary: Words(("こうさか", "香坂"))) { DeleteClauseOnBackspace = true };
        k.Type("e,shiran ");
        k.Press(Meltype.Input.VirtualKeys.Right);
        k.Press(Meltype.Input.VirtualKeys.Back);
        k.Type("kousakanogithub ");
        Assert.Equal("え香坂のgithub知らん ", k.Host.Document);
    }

    /// <summary>登録した名前 + さん (要件 152)・記号の入った数字 + 円 (要件 149) は、表示も確定も正しいまま。</summary>
    [Test]
    public static void Req150_SuffixAndCounter_StayCorrect()
    {
        SameAsShown("kousakasannhagithub", "香坂さんはgithub", Words(("こうさか", "香坂")));
        SameAsShown("1,980ennnoiphone", "1,980円のiphone");
    }

    [Test]
    public static void Req150_LiveConversionOff_StaysKana()
    {
        Assert.Equal("きょうはgoogle ", Space("kyouhagoogle", live: false));
        Assert.Equal("こうさかのiphone ", Space("kousakanoiphone", Words(("こうさか", "香坂")), live: false));
    }

    /// <summary>この確定では、変換の学習も回数の記録もしない (要件 026)。</summary>
    [Test]
    public static void Req150_DoesNotCountOrLearn()
    {
        var history = History(("きかんは", "気管は"));
        var version = history.Version;
        var usage = history.Usage()["気管は"];
        var converter = new RecordedConverter();
        var k = new CompositionTests.Keyboard(live: true, history: history, converter: converter);
        k.Type("kikannhaiphone kyouiphone ");
        Assert.Equal(0, converter.Learned, "変換エンジンに学習を頼まない");
        Assert.Equal(version, history.Version, "覚えた変換は増えない");
        Assert.True(Math.Abs(usage - history.Usage()["気管は"]) < 0.01, "回数は増えない");
    }

    /// <summary>
    /// 設定「変換後も続けて入力」: 選び直した文節 (気管は) を学習するのは、後ろの字を決めた後。先に学習すると、期間は と見えていたのに 気管は で確定する。
    /// 4 文字からの読みと、3 文字までの読みの両方。
    /// </summary>
    [Test]
    public static void Req150_ContinueAfterConversion_DecidesTextBeforeLearning()
    {
        foreach (var (typed, reading, first, second) in new[] { ("kikannha", "きかんは", "期間は", "気管は"), ("kaigi", "かいぎ", "会議", "懐疑") })
        {
            var history = new ConversionHistory(null);
            var k = new CompositionTests.Keyboard(live: true, history: history, converter: new RecordedConverter(), moreCandidates: r => r == reading ? [first, second] : []) { Continue = true };
            k.Type(typed + "  ");
            Assert.Equal(second, k.Showing, "前提: 2 番目を選んだ");
            k.Type(typed + "iphone ");
            Assert.Equal(second + first + "iphone ", k.Host.Document);
            Assert.Equal(second, history.Get(reading), "選び直した変換は、確定の後に覚えている");
        }
    }
}
