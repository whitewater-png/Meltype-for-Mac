// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Reflection;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 111: 区間分けの覚え (CompositionText.Segments) の鍵を、毎回つなぐ文字列から「単位の列の版と条件の組」に変えても、
/// 区間分けの結果が変わらないこと (改善案 O21・Q4)。
/// ・種を固定した乱数で、CompositionText の公開の操作 (英字・数字・記号・BackSpace・1 音確定・部分確定・読みに戻す・空にする・表示の形・打ち間違いの直し)
///   と、前後・判定の強さ・学習・スペルチェッカーなどの条件の変更を流し、各段階で「覚えた Segments()」と「覚えを使わない計算」が完全に一致すること。
/// ・Keyboard (CompositionController) に打鍵の列 (英字・数字・記号・Space・BS・Enter・矢印・Esc・Tab・F6〜F10) を流し、中の CompositionText で同じことを確かめる。
/// ・旧い文字列の鍵 (LegacySegmentsKey) と比べ、今の鍵が前と同じなら旧い鍵も前と同じ (今の鍵が旧い鍵の条件を 1 つも落としていない) こと。
/// ・旧い鍵の条件を 1 つずつ変えると、今の鍵も変わること。
/// ・版を進めずに単位を変えると、この照合が外れること (照合が版の進め忘れを見つけられる)。
/// 文書: docs/requirements/111-segment-cache-key.md
/// </summary>
internal static class SegmentsCacheKey111Tests
{
    private static CompositionDetector NewDetector()
    {
        // 共有の判定器 (CompositionTests.Detector) と同じ作り。学習・スペルチェッカーを差し替えるので、共有のものは使わない。
        var detector = CompositionDetector.CreateDefault();
        detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        return detector;
    }

    private static string Show(IReadOnlyList<CompositionSegment> segments) =>
        string.Join("|", segments.Select(s => (s.IsEnglish ? "E:" + s.Raw : "J:" + s.Kana + "/" + s.Raw) + (s.Protected ? "!" : "")));

    private readonly record struct Snapshot(CompositionText.SegmentsCacheKey Key, string Pending, string Legacy)
    {
        public bool SameKey(Snapshot other) => Key.SameAs(other.Key) && Pending == other.Pending;
    }

    private static Snapshot Take(CompositionText text, bool final) => new(text.CurrentSegmentsKey(final), text.Pending, text.LegacySegmentsKey(final));

    /// <summary>1 つの CompositionText を、段階ごとに照合する。</summary>
    private sealed class Checker
    {
        private readonly Snapshot?[] _previous = new Snapshot?[2];

        /// <summary>照合した回数 (打っている途中・打ち終わりを別に数える)。</summary>
        public int Checks { get; private set; }

        /// <summary>今の鍵が前の段階と同じだった回数 (旧い鍵との比べが空振りしていないかを見る)。</summary>
        public int SameKeys { get; private set; }

        /// <summary>単位か入力途中の子音がある状態で照合した回数。</summary>
        public int NonEmpty { get; private set; }

        public void Check(CompositionText text, string where)
        {
            foreach (var final in new[] { false, true })
            {
                var slot = final ? 1 : 0;
                var now = Take(text, final);
                if (_previous[slot] is { } previous && previous.SameKey(now))
                {
                    SameKeys++;
                    Assert.Equal(previous.Legacy, now.Legacy, $"今の鍵が前と同じなのに旧い鍵が違う (今の鍵が旧い鍵の条件を落としている) final={final} {where}");
                }
                _previous[slot] = now;

                // 先に覚えから引く (前の段階で覚えた結果が、版を進め忘れて残っていれば、ここで古い結果が返る)
                var cached = text.Segments(final);
                var fresh = text.SegmentsWithoutCache(final);
                Assert.True(cached.SequenceEqual(fresh), $"覚えた区間分けが、覚えを使わない計算と違う final={final} {where}\n  覚え: {Show(cached)}\n  計算: {Show(fresh)}");
                Assert.True(ReferenceEquals(cached, text.Segments(final)), $"何も変えずにもう一度呼ぶと覚えを使う final={final} {where}");
                Checks++;
                if (!text.IsEmpty) NonEmpty++;
            }
        }
    }

    // ---- CompositionText の操作を直接流す ----

    private static readonly string[] Words =
    [
        "kyouha", "nihongo", "konnnichiha", "shiteiru", "google", "meeting", "github", "api", "sushi", "new", "saw", "wwww", "make", "cd", "ls",
        "tetr.io", "(Ooh)", "[[note]]", "!git", "https://", "100,", "5percent", "Hello", "don't", "x64,", "10:30", "a/b", "tanniwotoru",
    ];

    private const string Vowels = "aiueo";
    private const string Consonants = "kstnhmyrwgzdbpjfvlqxnc";
    private const string Symbols = ",.-/!?()[]\"':@#";
    private static readonly string?[] Tails = [null, "", " ", "\t", "\n", "(", "「", "あ", "あ1", "abc", "word ", "12", "x64 ", "日本語"];
    private const string KanaReadings = "きょうはにほんごあいうえおかきくけこっー";

    private static char RandomLetter(Random random)
    {
        var c = random.Next(100) < 45 ? Vowels[random.Next(Vowels.Length)] : Consonants[random.Next(Consonants.Length)];
        return random.Next(100) < 8 ? char.ToUpperInvariant(c) : c;
    }

    private static T Pick<T>(Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];

    /// <summary>種ごとの設定と、学習の差し替え先。</summary>
    private sealed class TextRun
    {
        public required CompositionText Text { get; init; }
        public required CompositionDetector Detector { get; init; }
        public required LanguageMemory[] Memories { get; init; }
        public required bool KanaInput { get; init; }
    }

    private static TextRun NewTextRun(int seed)
    {
        var random = new Random(seed * 7919 + 17);
        var detector = NewDetector();
        var kanaInput = seed % 8 == 7;
        // 区間分けに関わらない設定 (打った記号の単位の作り方に関わる) は、種ごとに決めて途中で変えない
        var parentheses = Pick(random, Enum.GetValues<ParenthesisWidth>());
        var braces = Pick(random, Enum.GetValues<BraceWidth>());
        var fullWidth = random.Next(2) == 0;
        var zSymbols = random.Next(4) != 0;
        var nakaguro = random.Next(4) == 0;
        var text = new CompositionText(detector)
        {
            KanaInput = kanaInput,
            TypoCorrector = RomajiTypoCorrector.Load(detector.Romaji),
            Parentheses = () => parentheses,
            Braces = () => braces,
            FullWidthSymbols = () => fullWidth,
            ZSymbolConversion = () => zSymbols,
            SlashAsNakaguro = () => nakaguro,
        };
        return new TextRun { Text = text, Detector = detector, Memories = [new LanguageMemory(null), new LanguageMemory(null)], KanaInput = kanaInput };
    }

    /// <summary>1 つの操作をして、その名前を返す (外れたときの報告用)。</summary>
    private static string Step(TextRun run, Random random)
    {
        var text = run.Text;
        if (text.Raw.Length > 40)
        {
            text.Clear();
            return "Clear (長すぎるので)";
        }
        string Letter()
        {
            var c = RandomLetter(random);
            if (run.KanaInput)
            {
                // かな入力は Controller と同じく、キーのかなを 1 つずつ入れる
                if (Detection.KanaDetector.KanaForKey(char.ToUpperInvariant(c), char.IsAsciiLetterUpper(c)) is not { } kana) return $"(かなの無いキー {c})";
                text.AppendKana(c, kana);
                return $"AppendKana {c}{kana}";
            }
            text.Append(c);
            return $"Append {c}";
        }

        var roll = random.Next(100);
        // かな入力では、ローマ字の語・数字・記号・打ち間違いの直しの代わりにキーを打つ (かな入力の数字・記号のキーはかなになるので)
        if (run.KanaInput && roll is (>= 30 and < 47) or (>= 83 and < 85)) roll = 0;
        switch (roll)
        {
            case < 30:
                return Letter();
            case < 38:
            {
                var word = Pick(random, Words);
                foreach (var c in word) text.Append(c);
                return $"Append {word}";
            }
            case < 42:
            {
                var c = (char)('0' + random.Next(10));
                text.Append(c);
                return $"Append {c}";
            }
            case < 47:
            {
                var c = Symbols[random.Next(Symbols.Length)];
                text.Append(c);
                return $"Append {c}";
            }
            case < 57:
                text.RemoveLast();
                return "RemoveLast";
            case < 60:
                return $"TakeFirst → {text.TakeFirst()?.Text ?? "null"}";
            case < 62:
                text.Clear();
                if (random.Next(2) == 0) text.PrecedingTail = Pick(random, Tails);
                return $"Clear (前: {text.PrecedingTail ?? "null"})";
            case < 63:
            {
                var length = 1 + random.Next(6);
                var kana = string.Concat(Enumerable.Range(0, length).Select(_ => KanaReadings[random.Next(KanaReadings.Length)]));
                text.SetKana(kana);
                return $"SetKana {kana}";
            }
            case < 64:
                text.PrependReading("あい");
                return "PrependReading あい";
            case < 65:
                text.PrependUnits([new CompositionUnit("か", "ka"), new CompositionUnit("g", "g")]);
                return "PrependUnits ka g";
            case < 66:
            {
                if (text.Segments() is not [var first, ..]) return "(RemoveLeading: 区間なし)";
                var removed = text.RemoveLeading([(first.IsEnglish ? first.Raw : first.Kana, first.IsEnglish)]);
                return $"RemoveLeading {(first.IsEnglish ? first.Raw : first.Kana)} → {removed}";
            }
            case < 68:
            {
                var mode = random.Next(3) == 0 ? DisplayMode.Auto : Pick(random, Enum.GetValues<DisplayMode>());
                text.Mode = mode;
                return $"Mode {mode}";
            }
            case < 70:
            {
                bool? english = random.Next(3) switch { 0 => null, 1 => true, _ => false };
                text.PrecedingEnglish = english;
                return $"PrecedingEnglish {english?.ToString() ?? "null"}";
            }
            case < 71:
            {
                bool? english = random.Next(3) switch { 0 => null, 1 => true, _ => false };
                text.FollowingEnglish = english;
                return $"FollowingEnglish {english?.ToString() ?? "null"}";
            }
            case < 72:
                text.PrecedingEnglishSentence = !text.PrecedingEnglishSentence;
                return $"PrecedingEnglishSentence {text.PrecedingEnglishSentence}";
            case < 74:
                text.PrecedingTail = Pick(random, Tails);
                return $"PrecedingTail {text.PrecedingTail ?? "null"}";
            case < 75:
            {
                var code = random.Next(2) == 0;
                text.CodeApp = () => code;
                return $"CodeApp {code}";
            }
            case < 76:
                text.LaughterAfterKana = !text.LaughterAfterKana;
                return $"LaughterAfterKana {text.LaughterAfterKana}";
            case < 78:
            {
                DetectionLevel? level = random.Next(3) == 0 ? null : Pick(random, Enum.GetValues<DetectionLevel>());
                text.LevelOverride = level;
                return $"LevelOverride {level?.ToString() ?? "null"}";
            }
            case < 79:
            {
                var width = Pick(random, Enum.GetValues<SymbolWidthStyle>());
                text.SymbolWidth = () => width;
                return $"SymbolWidth {width}";
            }
            case < 80:
            {
                var style = Pick(random, Enum.GetValues<PunctuationStyle>());
                text.Punctuation = () => style;
                return $"Punctuation {style}";
            }
            case < 82:
            {
                switch (random.Next(4))
                {
                    case 0:
                        run.Detector.Memory = null;
                        return "Memory null";
                    case 1:
                        run.Detector.Memory = Pick(random, run.Memories);
                        return "Memory 差し替え";
                    default:
                        var word = Pick(random, new[] { "api", "sushi", "new", "make", "google", "kyouha", "saw" });
                        var english = random.Next(2) == 0;
                        (run.Detector.Memory ?? run.Memories[0]).Remember(word, english, explicitChoice: true);
                        return $"Remember {word} {english}";
                }
            }
            case < 83:
                run.Detector.SpellChecker = run.Detector.SpellChecker is null ? Detection.BuiltInWordChecker.Shared : null;
                return $"SpellChecker {(run.Detector.SpellChecker is null ? "null" : "Shared")}";
            case < 85:
            {
                var fixedTypo = text.FixTypos();
                return $"FixTypos → {fixedTypo}";
            }
            default:
            {
                // 読むだけの操作 (中で Segments を呼ぶ)
                _ = text.Display(final: random.Next(2) == 0);
                _ = text.ConversionSegments();
                _ = text.Suggestion();
                _ = text.IsAlphanumericAt(final: true);
                _ = text.IsCommandName;
                return "読むだけ (Display・ConversionSegments・Suggestion・IsAlphanumericAt・IsCommandName)";
            }
        }
    }

    [Test]
    public static void TextFuzz_CachedSegmentsMatchRecomputed()
    {
        const int seeds = 160, steps = 50;
        int checks = 0, nonEmpty = 0, sameKeys = 0;
        for (var seed = 0; seed < seeds; seed++)
        {
            var run = NewTextRun(seed);
            var random = new Random(seed);
            var checker = new Checker();
            var history = new List<string>();
            checker.Check(run.Text, $"種 {seed} の最初");
            for (var i = 0; i < steps; i++)
            {
                history.Add(Step(run, random));
                try { checker.Check(run.Text, ""); }
                catch (AssertionException e)
                {
                    throw new AssertionException($"{e.Message}\n  種 {seed} かな入力={run.KanaInput} の {i + 1} 手目。操作の並び: {string.Join(" / ", history)}");
                }
            }
            checks += checker.Checks;
            nonEmpty += checker.NonEmpty;
            sameKeys += checker.SameKeys;
        }
        // 照合が空振りしていない (打った内容のある状態まで届き、今の鍵が前と同じになる段階もある) ことを確かめる
        Assert.True(checks >= seeds * (steps + 1) * 2, $"照合した回数 {checks}");
        Assert.True(nonEmpty >= checks / 2, $"打った内容がある状態で照合した回数が少ない ({nonEmpty} / {checks})");
        Assert.True(sameKeys >= 100, $"今の鍵が前と同じだった回数が少ない (旧い鍵との比べが空振り): {sameKeys}");
    }

    // ---- Keyboard (CompositionController) に打鍵を流す ----

    private static readonly FieldInfo TextField =
        typeof(CompositionController).GetField("_text", BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("CompositionController._text が見つからない (名前を変えたらこのテストも直す)");

    private static readonly (string Label, int Vk)[] SpecialKeys =
    [
        ("Space", VirtualKeys.Space), ("BS", VirtualKeys.Back), ("Enter", VirtualKeys.Return), ("Esc", VirtualKeys.Escape), ("Tab", VirtualKeys.Tab),
        ("Left", VirtualKeys.Left), ("Right", VirtualKeys.Right), ("Up", VirtualKeys.Up), ("Down", VirtualKeys.Down),
        ("F6", VirtualKeys.F6), ("F7", VirtualKeys.F7), ("F8", VirtualKeys.F8), ("F9", VirtualKeys.F9), ("F10", VirtualKeys.F10),
    ];

    private static readonly string[] KeyboardWords = ["kyouha", "nihongo", "google", "meeting", "github", "api", "sushi", "make", "tanniwotoru", "100,", "konnnichiha"];

    [Test]
    public static void KeyboardFuzz_CachedSegmentsMatchRecomputed()
    {
        const int seeds = 40, steps = 60;
        int checks = 0, nonEmpty = 0, sameKeys = 0;
        for (var seed = 0; seed < seeds; seed++)
        {
            var random = new Random(1000 + seed);
            var k = new CompositionTests.Keyboard
            {
                CodeApp = seed % 5 == 4,
                TabConversion = seed % 3 == 1,
                Continue = seed % 4 == 2,
                LaughterAfterKana = seed % 6 == 5,
            };
            var text = (CompositionText)TextField.GetValue(k.Controller)!;
            var checker = new Checker();
            var history = new List<string>();
            for (var i = 0; i < steps; i++)
            {
                var roll = random.Next(100);
                string label;
                if (roll < 45)
                {
                    var c = RandomLetter(random);
                    k.Type(c.ToString());
                    label = c.ToString();
                }
                else if (roll < 53)
                {
                    label = Pick(random, KeyboardWords);
                    k.Type(label);
                }
                else if (roll < 57)
                {
                    label = Pick(random, new[] { "1", "5", ",", ".", "-", "/" });
                    k.Type(label);
                }
                else
                {
                    var (name, vk) = Pick(random, SpecialKeys);
                    k.Press(vk);
                    label = name;
                }
                history.Add(label);
                try { checker.Check(text, ""); }
                catch (AssertionException e)
                {
                    throw new AssertionException($"{e.Message}\n  種 {seed} の {i + 1} 打鍵目。打鍵の並び: {string.Join(" ", history)}");
                }
            }
            checks += checker.Checks;
            nonEmpty += checker.NonEmpty;
            sameKeys += checker.SameKeys;
        }
        Assert.True(checks >= seeds * steps * 2, $"照合した回数 {checks}");
        Assert.True(nonEmpty >= checks / 5, $"打った内容がある状態で照合した回数が少ない ({nonEmpty} / {checks})");
        Assert.True(sameKeys >= 50, $"今の鍵が前と同じだった回数が少ない (旧い鍵との比べが空振り): {sameKeys}");
    }

    // ---- 条件を 1 つずつ変える ----

    [Test]
    public static void EveryCondition_ChangesTheKey()
    {
        var detector = NewDetector();
        var text = new CompositionText(detector);
        foreach (var c in "kyouha") text.Append(c);
        text.Append('k');
        Assert.True(text.Pending == "k", $"入力途中の子音が残っている (実際: {text.Pending})");

        void Changes(string what, Action change, bool inLegacyKey = true)
        {
            var before = new[] { Take(text, false), Take(text, true) };
            _ = text.Segments(false);
            _ = text.Segments(true);
            change();
            foreach (var final in new[] { false, true })
            {
                var after = Take(text, final);
                var previous = before[final ? 1 : 0];
                Assert.True(!after.SameKey(previous), $"{what} を変えたら、今の鍵も変わる final={final}");
                if (inLegacyKey) Assert.True(after.Legacy != previous.Legacy, $"{what} は旧い鍵にも入っていた final={final}");
                var cached = text.Segments(final);
                var fresh = text.SegmentsWithoutCache(final);
                Assert.True(cached.SequenceEqual(fresh), $"{what} を変えたあと、覚えた区間分けが計算し直したものと同じ final={final}\n  覚え: {Show(cached)}\n  計算: {Show(fresh)}");
            }
        }

        Assert.True(!text.CurrentSegmentsKey(false).SameAs(text.CurrentSegmentsKey(true)), "打っている途中と打ち終わりで鍵が違う");
        Changes("単位 (英字を打って音にする)", () => text.Append('a'));
        Changes("入力途中の子音 (足す)", () => text.Append('s'));
        Assert.True(text.Pending == "s", $"入力途中の子音だけが変わった (実際: {text.Pending})");
        Changes("入力途中の子音 (消す)", text.RemoveLast);
        Changes("単位 (消す)", text.RemoveLast);
        Changes("キャレットの前が英語", () => text.PrecedingEnglish = true);
        Changes("キャレットの後ろが英語", () => text.FollowingEnglish = false);
        Changes("キャレットの前が英文の途中", () => text.PrecedingEnglishSentence = true);
        Changes("語の頭", () => text.PrecedingTail = "abc");
        Changes("(前の文字を空白に)", () => text.PrecedingTail = " ");
        Changes("改行の直後", () => text.PrecedingTail = "\n");
        Changes("(前の文字を空白に)", () => text.PrecedingTail = " ");
        Changes("前の開きの記号", () => text.PrecedingTail = "(");
        Changes("(前の文字をタブに)", () => text.PrecedingTail = "\t");
        Changes("英文の続き (英語 + 空白)", () => text.PrecedingTail = " ");
        Changes("(前の文字を日本語 + 英字に)", () => text.PrecedingTail = "あx");
        Changes("キャレットの前が数字", () => text.PrecedingTail = "あ1", inLegacyKey: false);
        Changes("(前の文字を無しに)", () => text.PrecedingTail = null);
        Changes("かな入力", () => text.KanaInput = true);
        Changes("(かな入力を戻す)", () => text.KanaInput = false);
        Changes("コード系アプリ", () => text.CodeApp = () => true);
        Changes("かな + w を笑いにする", () => text.LaughterAfterKana = true);
        Changes("判定の強さ", () => text.LevelOverride = DetectionLevel.Manual);
        Changes("記号の幅", () => text.SymbolWidth = () => SymbolWidthStyle.FullWidth, inLegacyKey: false);
        Changes("句読点", () => text.Punctuation = () => PunctuationStyle.Comma, inLegacyKey: false);
        var memory = new LanguageMemory(null);
        Changes("学習 (無し → あり)", () => detector.Memory = memory);
        Changes("学習の版", () => memory.Remember("google", english: false, explicitChoice: true));
        Changes("学習 (別のもの)", () => detector.Memory = new LanguageMemory(null), inLegacyKey: false);
        Changes("スペルチェッカー", () => detector.SpellChecker = null, inLegacyKey: false);
        Changes("1 音確定 (固定)", () => text.TakeFirst());
        Changes("空にする", text.Clear);
    }

    [Test]
    public static void UnchangedState_ReusesTheCachedSegments()
    {
        var text = new CompositionText(NewDetector());
        foreach (var c in "kyouhagoogle") text.Append(c);
        var first = text.Segments();
        var firstFinal = text.Segments(final: true);
        text.PrecedingEnglish = text.PrecedingEnglish;
        text.PrecedingTail = null;
        _ = text.IsAlphanumericAt(final: true);
        _ = text.ConversionSegments();
        Assert.True(ReferenceEquals(first, text.Segments()), "何も変わらなければ覚えた区間分けを使う (打っている途中)");
        Assert.True(ReferenceEquals(firstFinal, text.Segments(final: true)), "何も変わらなければ覚えた区間分けを使う (打ち終わり)");
        text.Append('a');
        Assert.True(!ReferenceEquals(first, text.Segments()), "打ったら計算し直す");
    }

    // ---- 版の進め忘れを照合が見つけること ----

    [Test]
    public static void UnitsChangedWithoutVersion_IsCaughtByTheCheck()
    {
        var text = new CompositionText(NewDetector());
        foreach (var c in "kyouha") text.Append(c);
        var checker = new Checker();
        checker.Check(text, "版を進めずに変える前");

        // 製品のコードには無い道: 単位の列の中の List を直接変えて、版を進めずに単位を足す (版を進め忘れた変更のまね)。
        var units = typeof(CompositionText).GetField("_units", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(text);
        Assert.True(units is not null, "CompositionText._units が見つからない (名前を変えたらこのテストも直す)");
        var items = units!.GetType().GetField("_items", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(units) as List<CompositionUnit>;
        Assert.True(items is not null, "単位の列の中の List (_items) が見つからない (名前を変えたらこのテストも直す)");
        var stale = text.Segments();
        items!.Add(new CompositionUnit("に", "ni"));
        Assert.True(ReferenceEquals(stale, text.Segments()), "版が進まないので、古い覚えが返る (まねができている)");
        Assert.True(!text.Segments().SequenceEqual(text.SegmentsWithoutCache(false)), "古い覚えは、計算し直したものと違う");

        var caught = false;
        try { checker.Check(text, "版を進めずに変えたあと"); }
        catch (AssertionException) { caught = true; }
        Assert.True(caught, "版を進め忘れた変更を、照合 (Checker) が外れとして見つける");

        // 公開の操作で変えれば版が進み、覚えと計算が合う
        text.Append('h');
        text.Append('o');
        new Checker().Check(text, "公開の操作で変えたあと");
    }
}
