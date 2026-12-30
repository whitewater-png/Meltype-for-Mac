// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 「判定を調べる」タブ (DictionaryManagement.ExplainDetection)。学習はどれも一時フォルダーに作り、ユーザーのデータには触らない。
/// </summary>
internal static class ExplainDetectionTests
{
    private static string Explain(string typed, LanguageMemory memory, string before = "", string after = "", DetectionLevel level = DetectionLevel.Balanced) =>
        DictionaryManagement.ExplainDetection(typed, before, after, level, CompositionTests.Detector, memory, BuiltInWordChecker.Shared);

    /// <summary>
    /// 同じ入力を IME の本体 (CompositionController) に 1 キーずつ打ったときの、確定する前の区間 (ExplainDetection の 1 行目と同じ書き方)。
    /// 学習 (memory)・スペルチェッカー (同梱の表) は、画面の判定と同じものを判定器に付けて打つ。
    /// </summary>
    private static string TypedIntoIme(string typed, LanguageMemory memory, string before, string after, DetectionLevel level)
    {
        var detector = CompositionTests.Detector;
        var savedMemory = detector.Memory;
        var savedChecker = detector.SpellChecker;
        try
        {
            detector.Memory = memory;
            detector.SpellChecker = BuiltInWordChecker.Shared;
            var keyboard = new CompositionTests.Keyboard { Level = level };
            keyboard.Host.PrecedingText = before.Length == 0 ? null : before;
            keyboard.Host.FollowingText = after.Length == 0 ? null : after;
            keyboard.Type(typed);
            return string.Join('|', keyboard.Controller.AutomaticSegments().Select(s => s.IsEnglish ? "EN:" + s.Raw : "JA:" + s.Kana));
        }
        finally
        {
            detector.Memory = savedMemory;
            detector.SpellChecker = savedChecker;
        }
    }

    private static string Segments(string result) => result.Split('\n').First(l => l.StartsWith("segments\t", StringComparison.Ordinal))["segments\t".Length..];

    private static string[]? Variant(string result, string name) =>
        result.Split('\n').Select(l => l.Split('\t')).FirstOrDefault(f => f.Length == 4 && f[0] == "variant" && f[1] == name);

    private static LanguageMemory Memory(string path, params (string Word, bool English)[] words)
    {
        var memory = new LanguageMemory(path)
        {
            IsCommonJapanese = RomajiTypoCorrector.Load(CompositionTests.Detector.Romaji).IsCommonJapanese,
        };
        foreach (var (word, english) in words) Assert.Equal(null, memory.Set(word, english), $"{word} を足せる");
        return memory;
    }

    private static string TempFile(out Action cleanup)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"meltype-explain-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        cleanup = () =>
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        };
        return Path.Combine(directory, "languages.json");
    }

    [Test]
    public static void Segments_ThreeExamples()
    {
        var empty = new LanguageMemory(null);
        // 英語の 1 語だけ・日本語だけ・混ざった文。形は EN:打った英字 と JA:かな を | でつなぐ (JA は読みのかな)
        Assert.Equal("EN:hello", Segments(Explain("hello", empty)), "英語だけ");
        Assert.Equal("JA:にほんご", Segments(Explain("nihongo", empty)), "日本語だけ");
        Assert.Equal("JA:きょうは|EN:github|JA:をつかう", Segments(Explain("kyouhagithubwotsukau", empty)), "日本語の中の英単語");
    }

    [Test]
    public static void MemoryWithout_ChangesResult()
    {
        var path = TempFile(out var cleanup);
        try
        {
            // bun は英語とも日本語 (ぶん) とも読める (api は、要件 183 で学習が無くても英語になったので、例を替えた)。日本語と判定される文でも、学習した語は自動の判定より優先される。
            var empty = Explain("bunwotsukau", new LanguageMemory(null));
            var memory = Memory(path, ("bun", true));
            var learned = Explain("bunwotsukau", memory);
            Assert.True(Segments(learned) != Segments(empty), $"学習すると区間が変わる ({Segments(empty)} → {Segments(learned)})");
            Assert.True(Segments(learned).StartsWith("EN:bun", StringComparison.Ordinal), "bun は英語になる: " + Segments(learned));

            var off = Variant(learned, "memory-off");
            Assert.True(off is { } && off[3] == "1" && off[2] == Segments(empty), "学習を全部外すと、学習前と同じ区間に戻る");
            var without = Variant(learned, "memory-without:bun");
            Assert.True(without is { } && without[3] == "1" && without[2] == Segments(empty), "bun だけ外しても戻る");

            // 区間に含まれない語は、外す候補に出ない
            var other = Memory(TempFile(out var cleanup2), ("github", true), ("bun", true));
            try
            {
                Assert.True(Variant(Explain("bunwotsukau", other), "memory-without:github") is null, "含まれない語は出さない");
            }
            finally { cleanup2(); }
        }
        finally { cleanup(); }
    }

    [Test]
    public static void MemoryPending_ListsWordsWaitingForSecondTime()
    {
        var path = TempFile(out var cleanup);
        try
        {
            // kyouha を 1 回だけ英字にした → まだ効かない (2 回目待ち)
            var memory = Memory(path);
            memory.Remember("kyouha", english: true, explicitChoice: true);
            var result = Explain("kyouhasushi", memory);
            Assert.True(result.Split('\n').Contains("memory-pending\tkyouha"), "2 回目待ちの語を出す");
            Assert.True(Variant(result, "memory-without:kyouha") is null, "効いていない語は外す候補にしない");
        }
        finally { cleanup(); }
    }

    [Test]
    public static void Level_ChangesResult_AndSkipsCurrent()
    {
        var empty = new LanguageMemory(null);
        // 同じ入力でも、強さを変えると区間が変わる語がある (どれかの強さで変わることを、短い語の組で確かめる)
        var changed = new[] { "kyouhamakeshimasu", "apiwotsukau", "nobody", "makeitso", "nohitoga", "toitsu", "goto", "repo" }
            .Any(t => Enum.GetValues<DetectionLevel>().Any(level =>
                Explain(t, empty, level: level).Split('\n').Any(l => l.StartsWith("variant\tlevel:", StringComparison.Ordinal) && l.EndsWith("\t1", StringComparison.Ordinal))));
        Assert.True(changed, "強さを変えると結果が変わる入力がある");

        var result = Explain("kyouhasushi", empty, level: DetectionLevel.Conservative);
        Assert.True(Variant(result, "level:Conservative") is null, "今の強さは試さない");
        Assert.True(Variant(result, "level:Aggressive") is not null && Variant(result, "level:Balanced") is not null && Variant(result, "level:Manual") is not null, "ほかの 3 つは試す");
    }

    [Test]
    public static void Context_VariantsSkipTheCurrentKind()
    {
        var empty = new LanguageMemory(null);
        var plain = Explain("sushi", empty);
        Assert.True(Variant(plain, "before-english") is not null && Variant(plain, "before-japanese") is not null, "前の文字が無いなら英語・日本語を試す");
        Assert.True(Variant(plain, "before-none") is null && Variant(plain, "after-none") is null, "もう無いものは試さない");
        Assert.True(Variant(plain, "after-english") is not null, "後ろが無いなら後ろが英語を試す");

        var japanese = Explain("sushi", empty, before: "今日は");
        Assert.True(Variant(japanese, "before-japanese") is null && Variant(japanese, "before-none") is not null, "前が日本語なら日本語は試さず、無しは試す");
    }

    [Test]
    public static void DoesNotChangeLanguagesFile()
    {
        var path = TempFile(out var cleanup);
        try
        {
            var memory = Memory(path, ("api", true), ("sushi", false));
            var bytes = File.ReadAllBytes(path);
            var stamp = File.GetLastWriteTimeUtc(path);
            var files = Directory.GetFiles(Path.GetDirectoryName(path)!).Order().ToArray(); // 足したときのロックなども含む
            Thread.Sleep(1100); // 更新時刻が 1 秒単位のファイルシステムでも、書き直せば変わって見えるように
            for (var i = 0; i < 3; i++) Explain("kyouhaapiwotsukausushi", memory);
            Assert.True(bytes.SequenceEqual(File.ReadAllBytes(path)), "中身が同じ");
            Assert.True(stamp == File.GetLastWriteTimeUtc(path), "更新時刻も同じ");
            Assert.True(files.SequenceEqual(Directory.GetFiles(Path.GetDirectoryName(path)!).Order()), "ファイルを増やさない");
            Assert.True(memory.Get("api") == true && memory.Get("sushi") == false, "写しを使ったので、元の学習は消えていない");
        }
        finally { cleanup(); }
    }

    [Test]
    public static void RestoresDetectorSettings()
    {
        var memory = new LanguageMemory(null);
        var checker = BuiltInWordChecker.Shared;
        var detector = CompositionDetector.CreateDefault();
        var mine = new LanguageMemory(null);
        detector.Memory = mine;
        detector.SpellChecker = null;
        DictionaryManagement.ExplainDetection("hello", "", "", DetectionLevel.Balanced, detector, memory, checker);
        Assert.True(ReferenceEquals(detector.Memory, mine) && detector.SpellChecker is null, "渡した判定器の設定は元に戻す");
    }

    [Test]
    public static void LongOrOddContext_DoesNotThrow()
    {
        var empty = new LanguageMemory(null);
        var before = string.Concat(Enumerable.Repeat("今日は good day 😀 ", 10));
        var after = string.Concat(Enumerable.Repeat("😀 hello です ", 10));
        var result = Explain("kyouhasushi", empty, before, after);
        Assert.True(result.StartsWith("segments\t", StringComparison.Ordinal), "20 文字を超える前後の文字でも落ちない");
        // サロゲートペアの途中で切っても落ちない (切り方を変えて何通りか)
        for (var n = 18; n <= 24; n++)
        {
            Explain("sushi", empty, string.Concat(Enumerable.Repeat("😀", n)), string.Concat(Enumerable.Repeat("😀", n)));
        }
        Assert.Equal("segments\t", Explain("", empty), "空の入力は区間なし");
        Assert.Equal("segments\t", Explain("   ", empty), "空白だけも区間なし");
        Assert.Equal("segments\t", Explain("kyou ha", empty), "空白の入った入力は判定しない (Space は変換のキー)");
        Assert.True(Segments(Explain(new string('a', 5000), empty)).Length > 0, "長すぎる入力も落ちない");
    }

    [Test]
    public static void BeforeEnglish_ChangesResult()
    {
        var empty = new LanguageMemory(null);
        // repo は前に何も無ければ「れぽ」。前が英語 (meeting) なら repo のまま
        var result = Explain("repo", empty);
        Assert.Equal("JA:れぽ", Segments(result), "前の文字が無いと日本語");
        var variant = Variant(result, "before-english");
        Assert.True(variant is { } && variant[2] == "EN:repo" && variant[3] == "1", "前の文字が英語なら結果が変わる: " + string.Join("\t", variant ?? []));
        Assert.Equal("EN:repo", Segments(Explain("repo", empty, before: "meeting")), "実際に前が英語なら、1 行目もその答え");
        // demo は、英単語にくっつけると でも (要件 147)。英単語と空白の後ろなら demo のまま、と出す
        var demo = Variant(Explain("demo", empty), "before-english");
        Assert.True(demo is { } && demo[2] == "EN:demo" && demo[3] == "1", "demo も、前の文字が英語なら変わる: " + string.Join("\t", demo ?? []));
    }

    [Test]
    public static void MemoryWithout_TriesEveryLearnedWordInTyped()
    {
        var path = TempFile(out var cleanup);
        try
        {
            // 2 文字の語が 10 語あっても、打った文字に含まれる語はすべて外す条件になる (8 件で打ち切らない)。含まれない語は出ない
            var words = new[] { "ab", "cd", "ef", "gh", "ij", "kl", "mn", "op", "qr", "st" };
            var memory = Memory(path, [.. words.Select(w => (w, true)), ("zz", true)]);
            var result = Explain("abcdefghijklmnopqrst", memory);
            foreach (var word in words) Assert.True(Variant(result, "memory-without:" + word) is not null, word + " を外す条件がある");
            Assert.True(Variant(result, "memory-without:zz") is null, "含まれない語は出さない");
            Assert.Equal(10, result.Split('\n').Count(l => l.StartsWith("variant\tmemory-without:", StringComparison.Ordinal)), "全部で 10 件");
        }
        finally { cleanup(); }
    }

    [Test]
    public static void SegmentsMatchTheImeTypedOneKeyAtATime()
    {
        var path = TempFile(out var cleanup);
        try
        {
            var empty = new LanguageMemory(null);
            var learned = Memory(path, ("api", true), ("bun", true), ("sushi", false));
            // (学習, 前の文字, 後ろの文字) の 3 通り × 入力のいくつか。画面の答え (ExplainDetection の 1 行目) = IME の答え
            var scenarios = new (string Name, LanguageMemory Memory, string Before, string After)[]
            {
                ("前の文字あり (日本語)", empty, "今日は", ""),
                ("前の文字あり (英語)", empty, "meeting ", "です"),
                ("学習あり", learned, "", ""),
                ("なし", empty, "", ""),
            };
            var inputs = new[] { "repo", "sushi", "api", "kyouhasushidesu", "apiwotsukau", "bunwotsukau", "kyouhagithubwotsukau", "meetingwoshimasu", "nihongo", "hello" };
            foreach (var (name, memory, before, after) in scenarios)
            {
                foreach (var level in new[] { DetectionLevel.Balanced, DetectionLevel.Aggressive })
                {
                    foreach (var typed in inputs)
                    {
                        var ime = TypedIntoIme(typed, memory, before, after, level);
                        var screen = Segments(Explain(typed, memory, before, after, level));
                        Assert.Equal(ime, screen, $"{name} / {level} / {typed}");
                    }
                }
            }
            // 学習が答えに効く例 (一致しているだけでなく、学習の有無で違う答えを比べている)。api は、要件 183 で学習が無くても英語になったので bun (ぶん) で見る
            Assert.True(TypedIntoIme("bunwotsukau", learned, "", "", DetectionLevel.Balanced) != TypedIntoIme("bunwotsukau", empty, "", "", DetectionLevel.Balanced), "学習ありと無しで IME の答えが違う例");
        }
        finally { cleanup(); }
    }

    // ---- スペルチェッカーを使わない場合 (要件 104、改善案 D7) ----

    /// <summary>
    /// 実機の NSSpellChecker のまね: 決めた語も英単語と答え、それ以外は同梱の英単語表と同じに答える。
    /// 同梱の表そのもの (BuiltInWordChecker.Shared) とは別の物なので、「スペルチェッカーを使わない」条件を試す。
    /// </summary>
    private sealed class ExtraWordsChecker(params string[] words) : IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string lower) => words.Contains(lower) || BuiltInWordChecker.Shared.IsWord(lower);
    }

    private static string ExplainWith(IWordChecker checker, string typed, string before = "", string after = "") =>
        DictionaryManagement.ExplainDetection(typed, before, after, DetectionLevel.Balanced, CompositionTests.Detector, new LanguageMemory(null), checker);

    private static string? SpellCheckerEffectLine(string result) =>
        result.Split('\n').Select(l => l.Split('\t')).Where(f => f.Length == 2 && f[0] == "spellchecker-effect").Select(f => f[1]).SingleOrDefault();

    /// <summary>区間の文字列 (EN:語|JA:かな) の、英語の区間の英字の数。</summary>
    private static int EnglishLetters(string segments) =>
        segments.Split('|').Where(p => p.StartsWith("EN:", StringComparison.Ordinal)).Sum(p => p.Length - 3);

    [Test]
    public static void SpellCheckerOff_AnswersWordForWholeInput_ChangesResult()
    {
        // K84 (NSSpellChecker の答えの表での比較): 日本語を含む入力全体をスペルチェッカーが英単語と答え、英字のままになる。
        // スペルチェッカーが入力全体を英単語と答える場合、同梱の英単語表で判定し直すと区間が変わり、変わった向き (英字が多い) を出す。
        // 要件 183 で、残りの 6 つはスペルチェッカーの答えに関わらず 語 + 日本語 に分かれるようになった (変わらないことを見る)。natsufes・harufes (なつフェス) は今も変わる
        var inputs = new[] { "natsufes", "harufes", "residentsga", "konosugarwo", "beginsmo", "bokumoexplains", "senseidefaculty", "kyoutotelevision" };
        var moreEnglish = 0;
        foreach (var typed in inputs)
        {
            var result = ExplainWith(new ExtraWordsChecker(typed), typed);
            var variant = Variant(result, "spellchecker-off") ?? Array.Empty<string>();
            Assert.Equal(4, variant.Length, typed + ": スペルチェッカーを使わない条件がある");
            if (variant.Length != 4) continue;
            // 同梱の英単語表での区間 = 同梱の表を渡したときの 1 行目 (判定そのものは変えていない)
            var listed = Segments(Explain(typed, new LanguageMemory(null)));
            Assert.Equal(listed, variant[2], typed + ": 同梱の英単語表で判定し直した区間");
            var changed = Segments(result) != listed;
            Assert.Equal(changed ? "1" : "0", variant[3], typed + ": 変わったかの印");
            var effect = SpellCheckerEffectLine(result);
            Assert.True(changed == (effect is not null), $"{typed}: 変わったときだけ向きを出す ({effect ?? "なし"})");
            if (!changed) continue;
            var difference = EnglishLetters(Segments(result)) - EnglishLetters(listed);
            Assert.Equal(difference > 0 ? "more-english" : difference < 0 ? "less-english" : "split", effect, typed + ": 向き");
            if (effect == "more-english") moreEnglish++;
        }
        Assert.True(moreEnglish > 0, "スペルチェッカーが英単語と答えたために英字が多くなる入力がある");
    }

    [Test]
    public static void SpellCheckerOff_SameAnswersAsList_DoesNotChange()
    {
        // スペルチェッカーが同梱の英単語表と同じに答える (英単語と答えない語がある) なら、区間は変わらず、向きの行も出さない
        foreach (var typed in new[] { "kyouhagithubwotsukau", "residentsga", "repo", "hello" })
        {
            var result = ExplainWith(new ExtraWordsChecker(), typed);
            var variant = Variant(result, "spellchecker-off");
            Assert.True(variant is { } && variant[3] == "0" && variant[2] == Segments(result), typed + ": 変わらない");
            Assert.True(SpellCheckerEffectLine(result) is null, typed + ": 向きの行は出さない");
            Assert.Equal(Segments(Explain(typed, new LanguageMemory(null))), Segments(result), typed + ": 1 行目も同梱の表と同じ");
        }
    }

    [Test]
    public static void SpellCheckerOff_NotTriedWithTheBundledList()
    {
        // 渡されたのが同梱の英単語表そのもの (Linux・テスト・画面がスペルチェッカーを登録していない) なら、比べるものが無いので試さない
        var result = Explain("residentsga", new LanguageMemory(null));
        Assert.True(Variant(result, "spellchecker-off") is null && SpellCheckerEffectLine(result) is null, "同梱の表なら試さない");
    }

    [Test]
    public static void SpellCheckerEffect_Direction()
    {
        static CompositionSegment En(string raw) => new(true, "", raw);
        static CompositionSegment Ja(string raw, string kana) => new(false, kana, raw);
        Assert.Equal("more-english", DictionaryManagement.SpellCheckerEffect([En("residentsga")], [En("residents"), Ja("ga", "が")]), "スペルチェッカーで英字が多い");
        Assert.Equal("less-english", DictionaryManagement.SpellCheckerEffect([En("residents"), Ja("ga", "が")], [En("residentsga")]), "スペルチェッカーで英字が少ない");
        Assert.Equal("split", DictionaryManagement.SpellCheckerEffect([En("ab"), Ja("cd", "こ")], [Ja("ab", "あ"), En("cd")]), "英字の数が同じで区切り方が違う");
        Assert.Equal(null, DictionaryManagement.SpellCheckerEffect([En("ab"), Ja("cd", "こ")], [En("ab"), Ja("cd", "こ")]), "同じなら null");
        Assert.Equal(null, DictionaryManagement.SpellCheckerEffect([], []), "区間なしも null");
    }

    [Test]
    public static void SpellCheckerOff_RestoresDetectorChecker()
    {
        // 同梱の表に替えて判定し直したあとも、渡したスペルチェッカーで残りを調べ、判定器の設定は元に戻す
        var detector = CompositionDetector.CreateDefault();
        var mine = new ExtraWordsChecker("residentsga");
        detector.SpellChecker = mine;
        var checker = new ExtraWordsChecker("residentsga");
        DictionaryManagement.ExplainDetection("residentsga", "", "", DetectionLevel.Balanced, detector, new LanguageMemory(null), checker);
        Assert.True(ReferenceEquals(detector.SpellChecker, mine), "判定器のスペルチェッカーは元に戻す");
    }

    [Test]
    public static void ContextIsCutLikeTheIme()
    {
        var empty = new LanguageMemory(null);
        // 20 文字より前は読まない: 日本語の文字が 21 文字目より前にあっても、直前 20 文字がすべて英字なら「前が英語」と同じ答え
        var farJapanese = "今日は" + new string('x', 20);
        Assert.Equal(Explain("sushi", empty, before: new string('x', 20)), Explain("sushi", empty, before: farJapanese), "20 文字より前は読まない");
    }
}
