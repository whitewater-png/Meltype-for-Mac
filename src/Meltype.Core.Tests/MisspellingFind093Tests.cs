// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 093: 「もしかして」探し (MisspellingDictionary.Find) の割り当てを減らしても、結果が変える前と全く同じこと。
/// 変える前の実装の写し (LegacyMisspellingDictionary) と、たくさんの読みで照合する。あわせて 1 回あたりの割り当てを比べる (改善案 Q1)。
/// 文書: docs/requirements/093-misspelling-find-alloc.md
/// </summary>
internal static class MisspellingFind093Tests
{
    /// <summary>ユーザー辞書の形の端の例 (形が空の正しい形・半角カナ・英字・結合文字の濁点・単独の濁点の記号)。組み込みに足して、両方に同じものを入れる。</summary>
    private const string ExtraEntries =
        "ーーーーー\n" +
        "ｶﾞｷﾞｸﾞｹﾞｺﾞ\n" +
        "ABCDEFG\n" +
        "カ\u3099キクケコサ\n" +
        "カ゛キ゛ク゛ケ゛\n" +
        "ぱぴぷぺぽぽ\tばびぶべぼぼ\n" +
        "ＡＢＣＤＥＦ\n";

    private static (LegacyMisspellingDictionary Legacy, MisspellingDictionary Current) Build(bool extra)
    {
        var text = DictionarySource.ReadEmbedded("misspellings.txt");
        var legacy = new LegacyMisspellingDictionary();
        var current = new MisspellingDictionary();
        legacy.AddText(text);
        current.AddText(text);
        if (extra)
        {
            legacy.AddText(ExtraEntries);
            current.AddText(ExtraEntries);
        }
        return (legacy, current);
    }

    private static string Outcome(Func<Misspelling?> find)
    {
        try
        {
            return find()?.ToString() ?? "なし";
        }
        catch (Exception ex)
        {
            return "例外 " + ex.GetType().Name;
        }
    }

    /// <summary>読みの全文字を文字ごとの形で引けるか (新しい Find の速い道を通るか)。</summary>
    private static bool ByChar(string reading) =>
        CompositionText.ToKatakana(reading).All(c => MisspellingDictionary.CharShape(c) != MisspellingDictionary.NotByChar);

    private static string? FindEvalCases()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "eval", "cases"))) return Path.Combine(dir.FullName, "eval", "cases");
        return null;
    }

    /// <summary>
    /// 正解表 (eval/cases/*.tsv) の打鍵を 1 文字ずつ打ったときの読み (かな) の列。1 キーごとの読みを全部返す (表示のたびに Find が呼ばれるのと同じ)。
    /// 打鍵は、印字できる ASCII の続く所まで (かなで打つ行・改行の後ろは使わない)。続けて同じ読みは 1 つにする。
    /// </summary>
    private static List<string> TypingReadings(int maxCases = int.MaxValue)
    {
        var root = FindEvalCases();
        Assert.True(root is not null, "eval/cases が見つかる");
        var cases = new List<Checks.EvalCase>();
        foreach (var file in Directory.GetFiles(root!, "*.tsv").OrderBy(f => f, StringComparer.Ordinal))
            cases.AddRange(Checks.ParseCases(File.ReadLines(file), Path.GetFileName(file), fourColumns: true));
        var readings = new List<string>();
        foreach (var evalCase in cases.Take(maxCases))
        {
            var text = new CompositionText(CompositionTests.Detector);
            foreach (var c in evalCase.Typed)
            {
                if (c is < ' ' or > '~') break;
                text.Append(c);
                var reading = string.Concat(text.Units.Select(u => u.Kana));
                if (readings.Count == 0 || readings[^1] != reading) readings.Add(reading);
            }
        }
        return readings;
    }

    /// <summary>正解表の期待 (かな・英字・記号・漢字の混じった文)。漢字などを含むものは、今までの道 (部分ごとに正規化) を通る。</summary>
    private static IEnumerable<string> EvalExpectations()
    {
        var root = FindEvalCases()!;
        foreach (var file in Directory.GetFiles(root, "*.tsv").OrderBy(f => f, StringComparer.Ordinal))
            foreach (var evalCase in Checks.ParseCases(File.ReadLines(file), Path.GetFileName(file), fourColumns: true))
                yield return evalCase.Expected;
    }

    private const string Hiragana = "ぁあぃいぅうぇえぉおかがきぎくぐけげこごさざしじすずせぜそぞただちぢっつづてでとどなにぬねのはばぱひびぴふぶぷへべぺほぼぽまみむめもゃやゅゆょよらりるれろゎわゐゑをんゔゕゖゝゞ";
    private const string Katakana = "ァアィイゥウェエォオカガキギクグケゲコゴサザシジスズセゼソゾタダチヂッツヅテデトドナニヌネノハバパヒビピフブプヘベペホボポマミムメモャヤュユョヨラリルレロヮワヰヱヲンヴヵヶヷヸヹヺヽヾ";
    private const string KanaMarks = "ーッ゛゜\u3099\u309A、。「」・〜";
    private const string AsciiAndWide = "abcxyzABCXYZ0123456789-.,/ !?ＡＢＣ０１２！？ｱｶﾞﾊﾟｯｰﾞﾟ";
    // 文字ごとの形で引けない文字 (今までの道を通る): 漢字・結合文字 (U+302A・U+302E・U+0301)・ラテン文字・絵文字 (サロゲートの組)・単独のサロゲート
    private static readonly string[] Others = ["漢", "字", "\u302A", "\u302E", "e\u0301", "é", "😀", "\uD83D", "\uDE00", "\u3099\u302A"];

    private static string RandomText(Random random, string alphabet, int maxLength, bool others)
    {
        var builder = new StringBuilder();
        var length = random.Next(maxLength + 1);
        for (var i = 0; i < length; i++)
        {
            if (others && random.Next(8) == 0) builder.Append(Others[random.Next(Others.Length)]);
            else builder.Append(alphabet[random.Next(alphabet.Length)]);
        }
        return builder.ToString();
    }

    /// <summary>正しい形を少しだけ崩す (濁点を足す・取る、小書きにする・戻す、ッ・ー を足す・取る)。崩した語を、前後にかなを付けて返す。</summary>
    private static string Mutate(Random random, string word)
    {
        const string small = "ァィゥェォャュョヮッ";
        const string large = "アイウエオヤユヨワツ";
        var chars = new StringBuilder(word);
        var times = 1 + random.Next(2);
        for (var t = 0; t < times && chars.Length > 0; t++)
        {
            var at = random.Next(chars.Length);
            var c = chars[at];
            switch (random.Next(5))
            {
                case 0: // 濁点を取る
                    {
                        var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
                        if (decomposed.Length == 2) chars[at] = decomposed[0];
                        break;
                    }
                case 1: // 濁点を足す
                    {
                        var composed = (c + "\u3099").Normalize(NormalizationForm.FormC);
                        if (composed.Length == 1) chars[at] = composed[0];
                        break;
                    }
                case 2: // 小書き ⇔ 大きい字
                    {
                        var s = small.IndexOf(c);
                        var l = large.IndexOf(c);
                        if (s >= 0) chars[at] = large[s];
                        else if (l >= 0) chars[at] = small[l];
                        break;
                    }
                case 3:
                    chars.Insert(at, random.Next(2) == 0 ? 'ッ' : 'ー');
                    break;
                default:
                    if (c is 'ッ' or 'ー') chars.Remove(at, 1);
                    break;
            }
        }
        var mutated = chars.ToString();
        if (random.Next(3) == 0) mutated = ReadingNormalizer.KatakanaToHiragana(mutated);
        return RandomText(random, Hiragana, 4, false) + mutated + RandomText(random, Hiragana, 4, false);
    }

    private static List<string> AllReadings(LegacyMisspellingDictionary legacy)
    {
        var random = new Random(93);
        var readings = new List<string> { "", "ブレスレッド", "しゅみれーしょん", "シミュレーション", "ビッグカメラ", "くだしあ", "ください", "おしえてくだしあ" };
        readings.AddRange(TypingReadings());
        readings.AddRange(EvalExpectations());
        foreach (var word in legacy.Wrongs.Concat(legacy.Rights).ToList())
        {
            readings.Add(word);
            readings.Add(ReadingNormalizer.KatakanaToHiragana(word));
            readings.Add("きょうは" + word + "をかった");
            readings.Add(word + "ー");
            for (var i = 0; i < 4; i++) readings.Add(Mutate(random, word));
        }
        var rights = legacy.Rights.ToList();
        for (var i = 0; i < 1500; i++) readings.Add(Mutate(random, rights[random.Next(rights.Count)]) + Mutate(random, rights[random.Next(rights.Count)]));
        var kana = Hiragana + Katakana + KanaMarks;
        for (var i = 0; i < 2000; i++) readings.Add(RandomText(random, kana, 30, false));
        for (var i = 0; i < 1000; i++) readings.Add(RandomText(random, kana + AsciiAndWide, 30, false));
        for (var i = 0; i < 1000; i++) readings.Add(RandomText(random, kana + AsciiAndWide, 30, true));
        // 作業用の並びをスタックに置かない長い読み (256 文字より長い)
        for (var i = 0; i < 20; i++) readings.Add(RandomText(random, kana, 300, false) + rights[random.Next(rights.Count)] + RandomText(random, kana, 40, false));
        return readings;
    }

    private static void AssertSameAsLegacy(bool extra)
    {
        var (legacy, current) = Build(extra);
        var readings = AllReadings(legacy);
        int byChar = 0, byCharFound = 0, byString = 0, byStringFound = 0;
        foreach (var reading in readings)
        {
            var expected = Outcome(() => legacy.Find(reading));
            Assert.Equal(expected, Outcome(() => current.Find(reading)), $"Find の結果が変える前と同じ: \"{reading}\"");
            // 続けて同じ読み (覚えている直前の結果) でも同じ
            Assert.Equal(expected, Outcome(() => current.Find(reading)), $"続けて同じ読みでも同じ: \"{reading}\"");
            if (ByChar(reading))
            {
                byChar++;
                if (expected != "なし") byCharFound++;
            }
            else
            {
                byString++;
                if (expected != "なし") byStringFound++;
            }
        }
        Console.WriteLine($"        照合 {readings.Count} 件 (文字ごとの形で引く {byChar} 件・うち見つかる {byCharFound} 件 / 今までの道 {byString} 件・うち見つかる {byStringFound} 件)");
        // 照合が両方の道を十分に通っていること (片方しか通らないと、照合したことにならない)
        Assert.True(byChar >= 5000, $"文字ごとの形で引く読みが十分にある ({byChar})");
        Assert.True(byCharFound >= 300, $"文字ごとの形で引いて見つかる読みが十分にある ({byCharFound})");
        Assert.True(byString >= 300, $"今までの道を通る読みが十分にある ({byString})");
    }

    [Test]
    public static void Find_MatchesLegacy_EmbeddedDictionary() => AssertSameAsLegacy(extra: false);

    [Test]
    public static void Find_MatchesLegacy_WithUserEntries() => AssertSameAsLegacy(extra: true);

    [Test]
    public static void Find_ForgetsLastResult_WhenEntriesAreAdded()
    {
        var dictionary = new MisspellingDictionary();
        Assert.Equal(null, dictionary.Find("てすとごりよみ"), "足す前は見つからない");
        dictionary.Add("テストゴリヨミ", "テストセイヨミ");
        Assert.Equal("テストセイヨミ", dictionary.Find("てすとごりよみ")?.Right, "足したら、覚えていた前の結果ではなく新しい辞書で探す");
        Assert.Equal(null, dictionary.Find("ぶれすれっど"), "正しい形を足す前は見つからない");
        dictionary.AddText("ブレスレット\n");
        Assert.Equal("ブレスレット", dictionary.Find("ぶれすれっど")?.Right, "正しい形だけの行を足しても、覚えていた前の結果ではなく新しい辞書で探す");
    }

    [Test]
    public static void CharShape_IsShapeOfOneChar_ForAllChars()
    {
        var byChar = 0;
        for (var code = 0; code <= 0xFFFF; code++)
        {
            var c = (char)code;
            var shape = MisspellingDictionary.CharShape(c);
            if (shape == MisspellingDictionary.NotByChar) continue;
            byChar++;
            var expected = MisspellingDictionary.Shape(c.ToString());
            Assert.Equal(expected, shape == MisspellingDictionary.EmptyShape ? "" : ((char)shape).ToString(), $"1 文字の形 U+{code:X4}");
        }
        Assert.True(byChar >= 400, $"文字ごとの形で引ける文字が十分にある ({byChar})");
        Assert.Equal('カ', (char)MisspellingDictionary.CharShape('ガ'), "ガ の形は カ");
        Assert.Equal('ア', (char)MisspellingDictionary.CharShape('ァ'), "ァ の形は ア");
        Assert.Equal(MisspellingDictionary.EmptyShape, MisspellingDictionary.CharShape('ッ'), "ッ の形は空");
        Assert.Equal(MisspellingDictionary.EmptyShape, MisspellingDictionary.CharShape('ー'), "ー の形は空");
        Assert.Equal(MisspellingDictionary.EmptyShape, MisspellingDictionary.CharShape('\u3099'), "結合文字の濁点の形は空");
        Assert.Equal(MisspellingDictionary.NotByChar, MisspellingDictionary.CharShape('\u302A'), "結合クラスの違う結合文字は分けない");
        Assert.Equal(MisspellingDictionary.NotByChar, MisspellingDictionary.CharShape('漢'), "漢字は分けない");
        Assert.Equal(MisspellingDictionary.NotByChar, MisspellingDictionary.CharShape('\uD83D'), "サロゲートは分けない");
    }

    [Test]
    public static void Shape_EqualsConcatenatedCharShapes_ForByCharText()
    {
        // 文字ごとの形で引ける文字だけの文字列なら、全体の形 (Shape) は 1 文字ずつの形をつないだものと同じ (新しい Find が頼っている性質)。
        var alphabet = new StringBuilder();
        for (var code = 0; code <= 0xFFFF; code++)
            if (MisspellingDictionary.CharShape((char)code) != MisspellingDictionary.NotByChar) alphabet.Append((char)code);
        var all = alphabet.ToString();
        var kana = Hiragana + Katakana + KanaMarks;
        var random = new Random(1093);
        for (var i = 0; i < 20000; i++)
        {
            var text = RandomText(random, i % 2 == 0 ? all : kana, 24, false);
            var joined = new StringBuilder();
            foreach (var c in text)
            {
                var shape = MisspellingDictionary.CharShape(c);
                if (shape >= 0) joined.Append((char)shape);
            }
            Assert.Equal(MisspellingDictionary.Shape(text), joined.ToString(), $"形 U+{string.Join(" ", text.Select(c => ((int)c).ToString("X4")))}");
        }
    }

    [Test]
    public static void Find_AllocatesAtMostHalfOfLegacy()
    {
        // 改善案 Q1: 決まった読みの列 (正解表の先頭 400 行を 1 キーずつ打ったときの読み) で、Find が割り当てるバイト数を変える前と比べる。
        // CI で絶対の値を測り続けていないので、絶対のバイト数は固定しない (相対の条件だけ)。測った値は表示する。
        var (legacy, current) = Build(extra: false);
        var readings = TypingReadings(400);
        Assert.True(readings.Count >= 1000, $"測る読みが十分にある ({readings.Count})");
        // JIT・表の初期化・辞書の読み込みを先に済ませる
        foreach (var reading in readings)
        {
            legacy.Find(reading);
            current.Find(reading);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var reading in readings) legacy.Find(reading);
        var legacyBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var reading in readings) current.Find(reading);
        var currentBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"        Find の割り当て ({readings.Count} 回): 変える前 {legacyBytes:N0} B (1 回 {legacyBytes / readings.Count:N0} B) / 今 {currentBytes:N0} B (1 回 {currentBytes / readings.Count:N0} B)");
        Assert.True(legacyBytes > 0, "変える前の実装は割り当てる (測れている)");
        Assert.True(currentBytes * 2 <= legacyBytes, $"今の Find の割り当ては変える前の半分以下 (変える前 {legacyBytes} B / 今 {currentBytes} B)");
    }
}
