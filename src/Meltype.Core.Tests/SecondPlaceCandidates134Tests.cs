// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 134: 「2 番目に出す」決まりの候補 (計算の記号 1+1・2 回以上選んだ英訳) を、変換エンジンの候補の一覧の後ろに回さない。
/// 並びは 1 番目 → 元の区切りの変換 (要件 044) → 登録した語 (要件 130) → 計算の記号 → 英訳 → エンジンの一覧 → 残り。
/// 変換エンジンの一覧を渡さないテストでは下がらないので、ここでは一覧を多く返す (並びは実際の azooKey の一覧に似せた)。
/// </summary>
internal static class SecondPlaceCandidates134Tests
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
        ("ふくざつな", [("ふくざつな", "複雑な")]),
        ("かわ", [("かわ", "川")]),
        ("しゅう", [("しゅう", "週")]),
        ("しゅうさん", [("しゅうさん", "集散")]),
        ("10ぷらす5", [("10", "10"), ("ぷらす5", "プラス5")]),
        ("たす", [("たす", "TAS")]),
        ("たすさくら", [("たすさくら", "助桜")]),
        ("ぷらす", [("ぷらす", "プラス")]));

    /// <summary>変換エンジンの候補の一覧 (本物は最大 30 個)。</summary>
    private static readonly Dictionary<string, string[]> Lists = new()
    {
        ["ふくざつな"] = ["複雑な", "複雑名", "副雑な", "複雑ナ", "複雑無", "複座つな", "副ざつな", "複座つナ", "副雑名", "副雑ナ", "福雑な", "服雑な", "フクザツナ"],
        ["かわ"] = ["川", "皮", "河", "革", "変わ", "買わ", "カワ", "代わ", "飼わ", "かわ", "替わ", "変", "替", "代"],
        ["しゅう"] = ["週", "州", "衆", "しゅう", "周", "秀", "終", "集", "シュウ", "臭", "囚", "収", "宗"],
        ["1たす1"] = ["1たす1", "1タス1", "1TAS1", "1足す1", "一タス1", "1他ス1", "1多す1", "1他す1", "1多ス1", "1他素1", "1多須1", "1足す一", "1タス一"],
        ["ぷらす5"] = ["プラス5", "PLUS5", "plus5", "ぷらす5", "プラス五", "プラすご", "ぷらす五", "プラ巣5", "プラ州5", "プラ素5", "プラ酢5", "プラ洲5", "プら酢5"],
        ["たす"] = ["TAS", "タス", "足す", "たす", "他ス", "他す", "多ス", "他素", "多す", "他巣", "多素", "多須", "太巣"],
        ["ぷらす"] = ["プラス", "PLUS", "plus", "ぷらす", "プラす", "プラ州", "プら州", "プ等州", "プラ巣", "プラ素", "プラ酢", "プラ洲", "プら酢"],
    };

    private static IReadOnlyList<string> More(string reading) => Lists.TryGetValue(reading, out var list) ? list : [];

    private static readonly TranslationDictionary Translations = TranslationDictionary.Parse(
        "複雑\tna\tcomplex,complicated,intricate\n川\tn\triver,stream\n秋\tadv\tautumn,fall\n足す\tv\tadd,top up\n皮\tn\tskin,hide");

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

    /// <summary>英訳を選んだ記録 (読み・英訳・回数)。</summary>
    private static TranslationHistory Chosen(params (string Reading, string Word, int Times)[] words)
    {
        var history = new TranslationHistory(null);
        foreach (var (reading, word, times) in words)
            for (var i = 0; i < times; i++) history.Remember(reading, word);
        return history;
    }

    private static CompositionTests.Keyboard Keyboard(TranslationHistory? chosen = null, ConversionHistory? history = null, UserDictionary? words = null, string? preceding = null,
        bool live = false, Func<string, IReadOnlyList<string>>? more = null)
    {
        var k = new CompositionTests.Keyboard(live: live, converter: Converter, history: history, userDictionary: words, moreCandidates: more ?? More,
            translations: Translations, translationHistory: chosen ?? new TranslationHistory(null));
        k.Host.PrecedingText = preceding;
        return k;
    }

    private static string First(CompositionTests.Keyboard k, int count) => string.Join("・", k.Host.View!.Candidates.Take(count));

    private static string Convert(string typed, int count, TranslationHistory? chosen = null, ConversionHistory? history = null, UserDictionary? words = null, string? preceding = null)
    {
        var k = Keyboard(chosen, history, words, preceding);
        k.Type(typed + " ");
        return First(k, count);
    }

    /// <summary>候補の一覧から語を選んで、Enter で確定する。</summary>
    private static void Pick(CompositionTests.Keyboard k, string word)
    {
        var index = k.Host.View!.Candidates.ToList().IndexOf(word);
        Assert.True(index >= 0, $"{word} が候補にある: " + string.Join("・", k.Host.View.Candidates));
        k.Controller.SelectCandidate(index);
        k.Press(VirtualKeys.Return);
    }

    private static void ShiftArrow(CompositionTests.Keyboard k, int vk)
    {
        k.Host.PhysicalShift = true;
        k.Key(VirtualKeys.LShift);
        k.Press(vk);
        k.Key(VirtualKeys.LShift, up: true);
        k.Host.PhysicalShift = false;
    }

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req134_TranslationChosenTwice_IsSecond()
    {
        var chosen = new TranslationHistory(null);
        for (var i = 0; i < 2; i++)
        {
            var pick = Keyboard(chosen);
            pick.Type("fukuzatsuna ");
            Pick(pick, "complicated");
            Assert.Equal("complicated", pick.Host.Document, "前提: 英訳を選んで確定した");
        }
        var k = Keyboard(chosen);
        k.Type("fukuzatsuna ");
        Assert.Equal("複雑な・complicated・複雑名・副雑な・複雑ナ", First(k, 5), "製品では 13 番目だった形");
        k.Type(" \n");
        Assert.Equal("complicated", k.Host.Document, "Space をもう 1 回 + Enter で確定する");
    }

    [Test]
    public static void Req134_MathSymbol_IsSecond()
    {
        var k = Keyboard();
        k.Type("1tasu1 ");
        Assert.Equal("1たす1", string.Join("|", k.Host.View!.Clauses!), "前提: 式が 1 つの文節");
        Assert.Equal("1たす1・1+1・1タス1・1TAS1", First(k, 4), "製品では 6 番目だった形");
        k = Keyboard();
        k.Type("10purasu5 ");
        Assert.Equal("10|プラス5", string.Join("|", k.Host.View!.Clauses!), "前提: 数字は別の文節");
        k.Press(VirtualKeys.Right);
        Assert.Equal("プラス5・+5・PLUS5・plus5", First(k, 4));
    }

    [Test]
    public static void Req134_MathSymbol_IsSecond_AfterLearnedWord()
    {
        Assert.Equal("足す・+・TAS・タス", Convert("tasu", 4, history: Learned("たす", "足す"), preceding: "12"));
    }

    [Test]
    public static void Req134_RegisteredWords_ThenTranslation()
    {
        var words = Words(("かわ", "川口様"), ("かわ", "川上様"));
        Assert.Equal("川・川上様・川口様・river・皮・河", Convert("kawa", 6, Chosen(("かわ", "river", 2)), Learned("かわ", "川"), words), "登録した語 (新しい順) の次");
        Assert.Equal("川・川上様・川口様・皮・河", Convert("kawa", 5, Chosen(("かわ", "river", 1)), Learned("かわ", "川"), words), "1 回だけなら、登録した語の並びは今までどおり");
    }

    [Test]
    public static void Req134_RegisteredWord_ThenMathSymbol()
    {
        // たす の登録語が使われず (変換エンジンが たすさくら を 1 つの文節にする)、残った たす の候補に登録語と記号の両方が入る形
        var k = Keyboard(words: Words(("たす", "多須子"), ("さくら", "桜子")), preceding: "12");
        k.Type("tasusakura ");
        Assert.Equal("TAS|桜子", string.Join("|", k.Host.View!.Clauses!), "前提: たす の登録語は使われない");
        Assert.Equal("TAS・多須子・+・タス・足す", First(k, 5));
    }

    [Test]
    public static void Req134_EngineClause_Registered_Translation()
    {
        Assert.Equal("秋・集散・修・autumn・週・州", Convert("shuusan", 6, Chosen(("しゅう", "autumn", 2)), words: Words(("しゅう", "修"), ("しゅう", "秋"))));
    }

    [Test]
    public static void Req134_MathSymbol_ThenTranslation()
    {
        Assert.Equal("足す・+・add・TAS・タス", Convert("tasu", 5, Chosen(("たす", "add", 2)), Learned("たす", "足す"), preceding: "12"));
    }

    [Test]
    public static void Req134_AfterDelete_TranslationStaysSecond()
    {
        var history = Learned("かわ", "川");
        var k = Keyboard(Chosen(("かわ", "river", 2)), history);
        k.Type("kawa ");
        k.Press(0x2E); // Delete: 学習した 川 を忘れて、候補を作り直す
        Assert.True(history.Get("かわ") is null, "前提: 学習を忘れた");
        Assert.Equal("川・river・皮・河", First(k, 4));
        Assert.Equal(1, k.Host.View!.Candidates.Count(c => c == "river"), "2 回出さない");
    }

    [Test]
    public static void Req134_ContinueAfterConversion_FixedClauseStillSecond()
    {
        // 設定「変換後も続けて入力できる」: 一覧を開く前に固定した文節 (プラス5) を、後から選んでも 2 番目
        var k = Keyboard();
        k.Continue = true;
        k.Type("10purasu5 ");
        k.Type("kawa ");
        Assert.Equal("10|プラス5|川", string.Join("|", k.Host.View!.Clauses!), "前提: 前の変換が固定されて残る");
        k.Press(VirtualKeys.Left);
        Assert.Equal("プラス5・+5・PLUS5・plus5", First(k, 4));
    }

    // ---- 守る形 (実装前も通る) ----

    [Test]
    public static void Req134_ChosenOnce_StaysBehind()
    {
        var k = Keyboard(Chosen(("かわ", "stream", 1)));
        k.Type("kawa ");
        var candidates = k.Host.View!.Candidates.ToList();
        Assert.Equal("川・皮・河", First(k, 3));
        Assert.True(candidates.IndexOf("stream") > candidates.IndexOf("代") && candidates.IndexOf("river") == candidates.IndexOf("stream") + 1,
            "エンジンの一覧の後ろの、英訳の中の先頭: " + string.Join("・", candidates));
    }

    [Test]
    public static void Req134_OnlyMostChosenTranslation_MovesUp()
    {
        var k = Keyboard(Chosen(("かわ", "stream", 2), ("かわ", "river", 3)));
        k.Type("kawa ");
        var candidates = k.Host.View!.Candidates.ToList();
        Assert.True(candidates.IndexOf("river") < candidates.IndexOf("stream") && candidates.IndexOf("stream") > candidates.IndexOf("代"),
            "2 番目に多い英訳は、エンジンの一覧の後ろのまま: " + string.Join("・", candidates));
    }

    [Test]
    public static void Req134_FirstCandidateAndEnter_Unchanged()
    {
        foreach (var live in new[] { true, false })
        {
            var k = Keyboard(Chosen(("ふくざつな", "complicated", 5)), live: live);
            k.Type("fukuzatsuna");
            Assert.Equal(live ? "複雑な" : "ふくざつな", k.Showing, $"変換前の表示 (ライブ変換 {live})");
            k.Type(" \n");
            Assert.Equal("複雑な", k.Host.Document, "Space 1 回 + Enter は 1 番目");
        }
        var enter = Keyboard(Chosen(("ふくざつな", "complicated", 5)), live: true);
        enter.Type("fukuzatsuna\n");
        Assert.Equal("複雑な", enter.Host.Document, "Space を押さない Enter");
        enter = Keyboard(live: true);
        enter.Type("1tasu1\n");
        Assert.Equal("1たす1", enter.Host.Document, "Space を押さない Enter (計算の記号)");
    }

    [Test]
    public static void Req134_NoDuplicate_WhenEngineHasTheWord()
    {
        // エンジンの一覧にも同じ文字があるとき (6 番目の river・4 番目の 1+1)
        var k = Keyboard(Chosen(("かわ", "river", 2)), more: _ => ["川", "皮", "河", "革", "変わ", "river", "カワ", "代わ", "飼わ", "かわ", "替わ", "変", "替"]);
        k.Type("kawa ");
        Assert.Equal(1, k.Host.View!.Candidates.Count(c => c == "river"), string.Join("・", k.Host.View.Candidates));
        k = Keyboard(more: _ => ["1たす1", "1タス1", "1TAS1", "1+1", "1足す1", "一タス1", "1他ス1", "1多す1", "1他す1", "1多ス1", "1他素1", "1多須1", "1足す一"]);
        k.Type("1tasu1 ");
        Assert.Equal(1, k.Host.View!.Candidates.Count(c => c == "1+1"), string.Join("・", k.Host.View.Candidates));
        // 登録した語が、記号と同じ文字のとき
        k = Keyboard(words: Words(("たす", "+"), ("さくら", "桜子")), preceding: "12");
        k.Type("tasusakura ");
        Assert.Equal("TAS・+・タス", First(k, 3));
        Assert.Equal(1, k.Host.View!.Candidates.Count(c => c == "+"), string.Join("・", k.Host.View.Candidates));
    }

    [Test]
    public static void Req134_AfterResize_NothingLeftOver()
    {
        // 補助辞書 (candidates.txt) にも ぷらす → + がある。区切りを縮めて戻した ぷらす では、記号の決まりは働かないので、+ はエンジンの一覧の後ろ (今までどおり)
        var k = Keyboard(preceding: "12");
        k.Type("purasu ");
        ShiftArrow(k, VirtualKeys.Left);
        ShiftArrow(k, VirtualKeys.Right);
        Assert.Equal("プラス", string.Join("|", k.Host.View!.Clauses!), "前提: 文節が ぷらす に戻った");
        var candidates = k.Host.View.Candidates.ToList();
        Assert.True(candidates.IndexOf("+") > candidates.IndexOf("プら酢"), "前の読みの印が残っていない: " + string.Join("・", candidates));
        // 英訳は、区切り直した文節には出ない (今までどおり)
        k = Keyboard(Chosen(("かわ", "river", 2)));
        k.Type("kawa ");
        ShiftArrow(k, VirtualKeys.Left);
        ShiftArrow(k, VirtualKeys.Right);
        Assert.Equal("川", string.Join("|", k.Host.View!.Clauses!), "前提: 文節が かわ に戻った");
        Assert.True(!k.Host.View.Candidates.Contains("river"), "英訳が残っていない: " + string.Join("・", k.Host.View.Candidates));
    }

    [Test]
    public static void Req134_PickedTranslation_IsNotLearnedAsConversion()
    {
        // 英訳は英訳の記録にだけ入れる。ふつうの変換の学習に入れると、次から 1 番目に出て、Space を押さない Enter でも英語で確定してしまう
        var chosen = new TranslationHistory(null);
        var history = Learned();
        for (var i = 0; i < 3; i++)
        {
            var k = Keyboard(chosen, history);
            k.Type("kawa ");
            Assert.Equal("川", k.Host.View!.Candidates[0], $"{i} 回選んだ後の 1 番目");
            Pick(k, "river");
        }
        Assert.Equal(3, chosen.Get("かわ").Single().Count, "前提: 英訳の記録には入った");
        Assert.True(history.Get("かわ") is null, "ふつうの変換の学習には入らない");
    }

    /// <summary>
    /// 登録・学習・英訳を選んだ回数・計算の記号・元の区切りの変換 (044)・エンジンの一覧を乱数で組み合わせ、直す前の並べ方と比べる。
    /// 1 番目の候補の決め方と候補の集まりは変わらない。前に出る英訳も記号も無ければ、並びも同じ。ほかの候補どうしの順は変わらない。
    /// </summary>
    [Test]
    public static void Req134_RandomCombinations_OnlyMoveTheTwoKinds()
    {
        var random = new Random(134);
        // 打つ文字・選んでいる文節の読み・候補の材料 (最後の 1 つは、エンジンの一覧にも入る英訳か記号)・英訳の元の語・エンジンの答え
        (string Typed, string Reading, string[] Pool, string Source, string Answer)[] shapes =
        [
            ("kawa", "かわ", ["川", "皮", "河", "革", "変わ", "買わ", "代わ", "かわ", "カワ", "river"], "川", "川"),
            ("tasu", "たす", ["TAS", "タス", "足す", "たす", "他ス", "多す", "他巣", "多須", "+"], "足す", "TAS"),
            ("shuusan", "しゅう", ["週", "州", "衆", "周", "秀", "終", "しゅう", "シュウ", "秋", "autumn"], "秋", "週"),
            ("tasusakura", "たす", ["TAS", "タス", "足す", "たす", "他ス", "多す", "多須", "+", "add"], "足す", "TAS"),
        ];
        int moved = 0, neither = 0, wordsAndTranslation = 0, clauseAndTranslation = 0, wordsAndSymbol = 0, symbolAndTranslation = 0;
        for (var i = 0; i < 10_000; i++)
        {
            var (typed, reading, pool, source, answer) = shapes[random.Next(shapes.Length)];
            var digits = typed == "tasusakura" || typed == "tasu" && random.Next(4) != 0;
            var dictionary = typed == "tasusakura" ? Words(("さくら", "桜子")) : Words();
            // 044 の形は、しゅう の登録語が要る。たす だけの文節に登録語があると記号を足さない (今の決まり) ので、tasu では登録しない
            var count = typed == "tasu" ? 0 : random.Next(typed == "shuusan" ? 1 : 0, 4);
            for (; count > 0; count--) dictionary.Add(reading, random.Next(3) == 0 ? pool[random.Next(pool.Length - 1)] : "登録" + (char)('一' + random.Next(3)));
            var learned = random.Next(4) switch { 0 => null, 1 => pool[random.Next(pool.Length - 1)], _ => source };
            if (learned == reading || learned == CompositionText.ToKatakana(reading)) learned = null;
            var chosen = new TranslationHistory(null);
            foreach (var word in new[] { "river", "stream", "skin", "add", "top up", "autumn", "fall" })
                for (var n = random.Next(4); n > 0; n--) chosen.Remember(reading, word);
            var engine = pool.OrderBy(_ => random.Next()).Take(random.Next(pool.Length + 1)).ToArray();

            List<string> Candidates(Func<string, IReadOnlyList<string>>? more)
            {
                var k = new CompositionTests.Keyboard(converter: Converter, history: Learned(learned is null ? null : reading, learned), userDictionary: dictionary, moreCandidates: more,
                    translations: Translations, translationHistory: chosen);
                k.Host.PrecedingText = digits ? "12" : null; // 前の語で 1 番目が決まらないよう、数字のほかは入れない
                k.Type(typed + " ");
                return [.. k.Host.View!.Candidates];
            }
            // 一覧を渡さなければ (null)、足す前の並びがそのまま見える。直す前は「1 番目 → 044 → 登録した語 → エンジンの一覧 → 残り」の順につないでいた (要件 044・130)
            var before = Candidates(null);
            // 1 番目は、覚えた語 → 登録した語 (文節に使われる形だけ。tasusakura の たす は使われない) → エンジンの答え
            var first = learned ?? (typed == "tasusakura" ? null : dictionary.LookupUserWords(reading).FirstOrDefault()) ?? answer;
            var clause = before.Contains("集散") ? new[] { "集散" } : [];
            var words = dictionary.LookupUserWords(reading).Where(w => before.Contains(w) && w != before[0]).ToList();
            var legacy = new List<string> { before[0] };
            foreach (var c in clause.Concat(words).Concat(engine).Concat(before.Skip(1))) if (!legacy.Contains(c)) legacy.Add(c);

            var offered = Translations.Lookup(before[0], reading);
            var often = chosen.Get(reading).FirstOrDefault(l => l.Count >= 2 && offered.Contains(l.Word)).Word;
            var symbol = digits && before[0] != "+" ? "+" : null;
            var raised = new[] { symbol, often }.OfType<string>().Where(w => !words.Contains(w)).ToList();
            var expected = new List<string>([before[0], .. clause, .. words, .. raised]);
            expected.AddRange(legacy.Where(c => !expected.Contains(c)));

            var actual = Candidates(_ => engine);
            var label = $"{i} 回目 ({typed} / 登録 {string.Join(",", dictionary.LookupUserWords(reading))} / 学習 {learned} / 英訳 {string.Join(",", chosen.Get(reading))} / 一覧 {string.Join(",", engine)})";
            Assert.Equal(first, actual[0], "1 番目: " + label);
            Assert.Equal(string.Join("・", expected), string.Join("・", actual), label);
            Assert.Equal(string.Join("・", legacy.Order(StringComparer.Ordinal)), string.Join("・", actual.Order(StringComparer.Ordinal)), "候補の集まりは同じ: " + label);
            if (raised.Count == 0) { neither++; Assert.Equal(string.Join("・", legacy), string.Join("・", actual), "前に出るものが無ければ、直す前と同じ: " + label); }
            else if (!legacy.SequenceEqual(actual)) moved++;
            if (often is not null && words.Count > 0) wordsAndTranslation++;
            if (often is not null && clause.Length > 0) clauseAndTranslation++;
            if (symbol is not null && words.Count > 0) wordsAndSymbol++;
            if (symbol is not null && often is not null) symbolAndTranslation++;
        }
        Assert.True(new[] { moved, neither, wordsAndTranslation, clauseAndTranslation, wordsAndSymbol, symbolAndTranslation }.All(n => n > 500),
            $"並びが変わった {moved}・前に出るものが無い {neither}・登録と英訳 {wordsAndTranslation}・044 と英訳 {clauseAndTranslation}・登録と記号 {wordsAndSymbol}・記号と英訳 {symbolAndTranslation} (少なすぎると何も確かめていない)");
    }
}
