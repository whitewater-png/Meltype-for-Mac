// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 130: 利用者が登録した語 (ユーザー辞書・自作の専門用語集) を、1 番目の候補のすぐ後ろ、変換エンジンの候補の一覧より前に置く。
/// 実機では、学習した語が 1 番目のとき、登録した語がエンジンの一覧の後ろ (19 番目) に回っていた。エンジンの一覧を多く返して、その並びを再現する。
/// </summary>
internal static class RegisteredWordOrder130Tests
{
    private sealed class MapConverter(params (string Reading, (string Reading, string Text)[] Clauses)[] map) : IKanjiConverter
    {
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            foreach (var (reading, clauses) in map)
                if (reading == hiragana) return clauses.Select(c => new ConversionClause(c.Reading, c.Text)).ToList();
            return [new(hiragana, hiragana)];
        }
    }

    private static readonly MapConverter Converter = new(
        ("しゅう", [("しゅう", "週")]),
        ("しゅうさん", [("しゅうさん", "集散")]),
        ("しゅうしゅうする", [("しゅうしゅうする", "収集する")]),
        ("しゅうにいく", [("しゅうに", "週に"), ("いく", "行く")]),
        ("にいく", [("に", "に"), ("いく", "行く")]),
        ("しょせん", [("しょせん", "緒戦")]),
        ("てをあらう", [("て", "手"), ("をあらう", "を洗う")]));

    /// <summary>変換エンジンの候補の一覧 (本物は最大 30 個)。</summary>
    private static readonly Dictionary<string, string[]> Lists = new()
    {
        ["よろ"] = ["よろ", "ヨロ", "寄ろ", "依ろ", "拠ろ", "因ろ", "撚ろ", "世路", "ヨ路", "良路", "縁ろ", "由ろ", "選ろ", "倚ろ", "據ろ", "縒ろ", "憑ろ"],
        ["しゅう"] = ["週", "州", "衆", "しゅう", "周", "秀", "終", "集", "シュウ", "臭", "囚", "収", "宗"],
        ["しょせん"] = ["緒戦", "しょせん", "諸戦", "書泉", "書仙", "初線", "諸線", "ショセン", "所せん", "書せん", "初せん", "処せん", "諸せん"],
        ["て"] = ["手", "て", "テ", "照", "弖", "天", "帝", "丁", "亭", "弟", "体", "底", "手手"],
    };

    private static IReadOnlyList<string> More(string reading) => Lists.TryGetValue(reading, out var list) ? list : [];

    private static UserDictionary Words(params (string Reading, string Word)[] words)
    {
        var dictionary = new UserDictionary(null, builtIn: false);
        foreach (var (reading, word) in words) Assert.True(dictionary.Add(reading, word) is null, $"登録できる: {reading} → {word}");
        return dictionary;
    }

    private static ConversionHistory Learned(string? reading = null, string? text = null)
    {
        var history = new ConversionHistory(null);
        if (reading is not null) history.Remember(reading, text!);
        return history;
    }

    private static CompositionTests.Keyboard Keyboard(UserDictionary dictionary, ConversionHistory? history = null, bool live = false,
        Func<string, IReadOnlyList<string>>? more = null, HiddenConversions? hidden = null) =>
        new(live: live, converter: Converter, history: history, userDictionary: dictionary, moreCandidates: more ?? More, hidden: hidden);

    private static string First(CompositionTests.Keyboard k, int count) => string.Join("・", k.Host.View!.Candidates.Take(count));

    private static string Convert(string typed, int count, UserDictionary dictionary, ConversionHistory? history = null)
    {
        var k = Keyboard(dictionary, history);
        k.Type(typed + " ");
        return First(k, count);
    }

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req130_LearnedFirst_RegisteredSecond()
    {
        Assert.Equal("よろしくお願いいたします・よろしくお願いします・よろ・ヨロ・寄ろ",
            Convert("yoro", 5, Words(("よろ", "よろしくお願いします")), Learned("よろ", "よろしくお願いいたします")), "実機では 19 番目だった形");
        Assert.Equal("州・秋・週・衆", Convert("shuu", 4, Words(("しゅう", "秋")), Learned("しゅう", "州")));
    }

    [Test]
    public static void Req130_ContextCueFirst_RegisteredSecond()
    {
        // 学習が無くても、前後の語で 1 番目が決まると (試合 → 初戦)、登録した語が下がっていた
        var k = Keyboard(Words(("しょせん", "初戦会")));
        k.Host.PrecedingText = "試合の";
        k.Type("shosen ");
        Assert.Equal("初戦・初戦会・緒戦・しょせん", First(k, 4));
    }

    [Test]
    public static void Req130_TwoRegisteredWords_BothBeforeEngine()
    {
        var words = Words(("しゅう", "秋"), ("しゅう", "修"));
        Assert.Equal("修・秋・週・州", Convert("shuu", 4, words), "学習なし。新しく登録した語が先");
        Assert.Equal("州・修・秋・週・衆", Convert("shuu", 5, words, Learned("しゅう", "州")), "別の語を覚えている");
        Assert.Equal("秋・修・週・州", Convert("shuu", 4, words, Learned("しゅう", "秋")), "登録語の 1 つを覚えている");
    }

    [Test]
    public static void Req130_OwnTermDomainWord_AfterUserWord()
    {
        var both = Words(("しゅう", "秋"));
        both.LoadTerms([], null, ["しゅう\t蹴\n"]);
        Assert.Equal("州・秋・蹴・週・衆", Convert("shuu", 5, both, Learned("しゅう", "州")), "ユーザー辞書 → 自作の専門用語集");
        var terms = Words();
        terms.LoadTerms([], null, ["しゅう\t蹴\n"]);
        Assert.Equal("州・蹴・週・衆", Convert("shuu", 4, terms, Learned("しゅう", "州")), "自作の専門用語集だけ (ユーザー辞書から移した語)");
    }

    [Test]
    public static void Req130_AfterResize_SameOrder()
    {
        // 登録語が使われない文節 (しゅうしゅうする) を、Shift+← で しゅう まで縮める
        var k = Keyboard(Words(("しゅう", "秋")), Learned("しゅう", "州"));
        k.Type("shuushuusuru ");
        Assert.Equal("収集する", string.Join("|", k.Host.View!.Clauses!), "前提: 登録語は割り込まない");
        k.Host.PhysicalShift = true;
        k.Key(VirtualKeys.LShift);
        for (var i = 0; i < 5; i++) k.Press(VirtualKeys.Left);
        k.Key(VirtualKeys.LShift, up: true);
        k.Host.PhysicalShift = false;
        Assert.Equal("州", k.Host.View!.Clauses![0], "前提: 文節が しゅう になった: " + string.Join("|", k.Host.View.Clauses));
        Assert.Equal("州・秋・週・衆", First(k, 4));
    }

    [Test]
    public static void Req130_OneCharReading_RegisteredSecond()
    {
        var k = Keyboard(Words(("て", "手配済み")));
        k.Type("tewoarau ");
        Assert.Equal("手|を洗う", string.Join("|", k.Host.View!.Clauses!), "前提: 1 文字の登録語は、文の中では使わない");
        Assert.Equal("手・手配済み・て・テ", First(k, 4));
    }

    [Test]
    public static void Req130_PickingRegisteredWord_MakesItFirst()
    {
        var dictionary = Words(("しゅう", "秋"));
        var history = Learned("しゅう", "州");
        var k = Keyboard(dictionary, history);
        k.Type("shuu ");
        k.Key(0x32); // 数字キーの 2
        Assert.Equal("秋", k.Host.Document, "2 番目は登録した語");
        Assert.Equal("秋・週・州・衆", Convert("shuu", 4, dictionary, history), "選んで確定すると、次は 1 番目");
    }

    [Test]
    public static void Req130_RegisteredComesAfterEngineClause()
    {
        // 要件 044 の「元の区切りの変換」(集散) が 2 番目、登録した語はその次
        Assert.Equal("州・集散・秋・週", Convert("shuusan", 4, Words(("しゅう", "秋")), Learned("しゅう", "州")));
        Assert.Equal("修・集散・秋・週", Convert("shuusan", 4, Words(("しゅう", "秋"), ("しゅう", "修"))), "2 語登録");
    }

    // ---- 守る形 (実装前も通る) ----

    [Test]
    public static void Req130_EngineClauseStaysSecond()
    {
        foreach (var history in new[] { Learned(), Learned("しゅう", "州") })
        {
            var k = Keyboard(Words(("しゅう", "秋"), ("しゅう", "修")), history);
            k.Type("shuusan ");
            Assert.Equal("集散", k.Host.View!.Candidates[1], "元の区切りの変換は 2 番目: " + First(k, 5));
        }
    }

    [Test]
    public static void Req130_BundledWords_NotMoved()
    {
        // 同梱の語句 (しょせん → 所詮) は、覚えた語が 1 番目のとき、今までどおりエンジンの一覧の後ろ。同じ読みに登録語があっても動かない
        foreach (var register in new[] { false, true })
        {
            var dictionary = new UserDictionary(null);
            if (register) dictionary.Add("しょせん", "初戦会");
            var k = Keyboard(dictionary, Learned("しょせん", "初戦"));
            k.Type("shosen ");
            var candidates = k.Host.View!.Candidates.ToList();
            Assert.Equal("初戦", candidates[0], "前提: 覚えた語が 1 番目");
            Assert.True(candidates.IndexOf("所詮") > candidates.IndexOf(Lists["しょせん"][^1]), $"同梱の語はエンジンの一覧の後ろ (登録 {register}): " + string.Join("・", candidates));
        }
    }

    [Test]
    public static void Req130_BundledTerms_NotMoved()
    {
        // 同梱の専門用語集の語 (4 文字の読みは強制型、3 文字の読みは候補追加型) も、エンジンの一覧の後ろのまま
        foreach (var (typed, reading, term, learned) in new[] { ("shosen", "しょせん", "諸仙", "初戦"), ("shuu", "しゅう", "蒐", "州") })
        {
            foreach (var register in new[] { false, true })
            {
                var dictionary = register ? Words((reading, "登録語")) : Words();
                dictionary.LoadTerms(["しょせん\t諸仙\nしゅう\t蒐\n"]);
                var k = Keyboard(dictionary, Learned(reading, learned));
                k.Type(typed + " ");
                var candidates = k.Host.View!.Candidates.ToList();
                Assert.True(candidates.IndexOf(term) > candidates.IndexOf(Lists[reading][^1]), $"{term} (登録 {register}): " + string.Join("・", candidates));
            }
        }
    }

    [Test]
    public static void Req130_HiddenRegisteredWord_StaysHidden()
    {
        // 変換中の Delete で外した登録語 (要件 072) を、置き直しで戻さない
        var dictionary = Words(("しゅう", "秋"), ("しゅう", "修"));
        var hidden = new HiddenConversions();
        var k = Keyboard(dictionary, hidden: hidden);
        k.Type("shuu ");
        Assert.Equal("修", k.Host.View!.Candidates[0], "前提");
        k.Press(0x2E); // Delete
        Assert.True(!k.Host.View!.Candidates.Contains("修"), "外れた: " + First(k, 6));
        var again = Keyboard(dictionary, Learned("しゅう", "州"), hidden: hidden);
        again.Type("shuu ");
        Assert.True(!again.Host.View!.Candidates.Contains("修"), "打ち直しても戻らない: " + First(again, 6));
    }

    [Test]
    public static void Req130_NoDuplicate_WhenEngineHasTheWord()
    {
        // エンジンの一覧にも登録した語があるとき
        var k = Keyboard(Words(("しゅう", "周")), Learned("しゅう", "州"));
        k.Type("shuu ");
        var candidates = k.Host.View!.Candidates;
        Assert.Equal(1, candidates.Count(c => c == "周"), "登録した語は 1 回だけ: " + string.Join("・", candidates));
        Assert.Equal(candidates.Count, candidates.Distinct().Count(), "ほかの語も重ならない");
    }

    [Test]
    public static void Req130_FirstCandidateAndLiveConversion_Unchanged()
    {
        // 覚えた語が 1 番目のまま。ライブ変換の表示と、Space を押さない Enter の確定も変わらない
        var k = Keyboard(Words(("しゅう", "修")), Learned("しゅう", "州"), live: true);
        k.Type("shuuniiku");
        Assert.Equal("州に行く", k.Showing, "ライブ変換の表示");
        k.Type("\n");
        Assert.Equal("州に行く", k.Host.Document, "Enter で確定");
    }

    /// <summary>
    /// 登録・学習・エンジンの一覧を乱数で組み合わせ、直す前の並べ方と比べる: 1 番目の候補と候補の集まりは常に同じ。登録語の無い読みは並びも同じ。
    /// 登録語のある読みは、1 番目の後ろに登録語が来て、残りの順は変わらない。
    /// </summary>
    [Test]
    public static void Req130_RandomCombinations_OnlyMoveRegisteredWords()
    {
        var random = new Random(130);
        string[] pool = ["秋", "修", "蹴", "柊", "週", "州", "衆", "周", "秀", "終", "集", "臭", "囚", "収", "宗", "しゅう", "シュウ"];
        string Pick() => pool[random.Next(pool.Length)];
        int withWords = 0, moved = 0;
        for (var i = 0; i < 10_000; i++)
        {
            var dictionary = new UserDictionary(null, builtIn: false);
            for (var n = random.Next(4); n > 0; n--) dictionary.Add("しゅう", Pick());
            if (random.Next(4) == 0) dictionary.LoadTerms([], null, [string.Concat(Enumerable.Range(0, 1 + random.Next(2)).Select(_ => $"しゅう\t{Pick()}\n"))]);
            var engine = pool.OrderBy(_ => random.Next()).Take(random.Next(pool.Length + 1)).ToArray();
            var learned = random.Next(3) == 0 ? null : Pick();

            List<string> Candidates(Func<string, IReadOnlyList<string>> more)
            {
                var k = Keyboard(dictionary, Learned(learned is null ? null : "しゅう", learned), more: more);
                k.Type("shuu ");
                return [.. k.Host.View!.Candidates];
            }
            // エンジンの一覧が空なら、足す前の並びがそのまま見える。直す前は「1 番目 → エンジンの一覧 → 残り」の順につないでいた
            var before = Candidates(_ => []);
            var legacy = new List<string> { before[0] };
            foreach (var c in engine.Concat(before.Skip(1))) if (!legacy.Contains(c)) legacy.Add(c);
            var registered = dictionary.LookupUserWords("しゅう").Where(w => w != before[0]).ToList();
            var expected = new List<string> { before[0] };
            expected.AddRange(registered);
            expected.AddRange(legacy.Skip(1).Where(c => !registered.Contains(c)));

            var actual = Candidates(_ => engine);
            Assert.Equal(string.Join("・", expected), string.Join("・", actual), $"{i} 回目 (登録 {string.Join(",", dictionary.LookupUserWords("しゅう"))} / 学習 {learned} / 一覧 {string.Join(",", engine)})");
            if (registered.Count == 0) Assert.Equal(string.Join("・", legacy), string.Join("・", actual), "登録語が動かないときは、直す前と同じ");
            else { withWords++; if (!legacy.SequenceEqual(actual)) moved++; }
        }
        Assert.True(withWords > 1000 && moved > 1000, $"登録語のある組み合わせ {withWords}・並びが変わった {moved} (少なすぎると何も確かめていない)");
    }
}
