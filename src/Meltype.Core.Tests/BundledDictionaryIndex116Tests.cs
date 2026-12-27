// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Diagnostics;
using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 116: 同梱の意味の辞書 (meanings.txt)・英訳の辞書 (translations.txt) を、行ごとの文字列・リストに広げず、
/// 読んだ文字列と書き方の索引だけで持つ。引いた結果が今までの全部広げる形 (下の Legacy*、要件 116 の前の実装をそのまま写したもの) と
/// 1 文字も変わらないこと・常駐のメモリが減ること・1 回の引きが遅くなりすぎないことを確かめる。
/// </summary>
internal static class BundledDictionaryIndex116Tests
{
    private static string MeaningsText => DictionarySource.ReadEmbedded("meanings.txt");
    private static string TranslationsText => DictionarySource.ReadEmbedded("translations.txt");

    // ---- 同梱の辞書のすべてのキーで、今までの形と同じ ----

    [Test]
    public static void Meanings_EveryBundledKey_SameAsTheExpandedForm()
    {
        // 共有の辞書 (IME が使う Load()、要件 112 の先読みと同じもの) と、今までの形で今読んだもの。
        var legacy = LegacyMeaningDictionary.Parse(MeaningsText);
        var mismatches = CompareMeanings(legacy, MeaningDictionary.Load(), out var compared);
        Assert.True(mismatches.Count == 0, $"意味の辞書の結果が今までと違う ({mismatches.Count} 件、比べたのは {compared} 件): " + string.Join(" / ", mismatches.Take(5)));
        Assert.True(compared > legacy.Count * 10, $"前提: すべてのキーで何通りも引いた: {compared}");
    }

    [Test]
    public static void Translations_EveryBundledKey_SameAsTheExpandedForm()
    {
        var legacy = LegacyTranslationDictionary.Parse(TranslationsText);
        var mismatches = CompareTranslations(legacy, TranslationDictionary.Load(), out var compared);
        Assert.True(mismatches.Count == 0, $"英訳の辞書の結果が今までと違う ({mismatches.Count} 件、比べたのは {compared} 件): " + string.Join(" / ", mismatches.Take(5)));
        Assert.True(compared > legacy.Count * 10, $"前提: すべてのキーで何通りも引いた: {compared}");
    }

    [Test]
    public static void Compare_CatchesAChangedOrderOfTheSameKey()
    {
        // 対照: 比べ方が、同じキーの行の順番の違い (今回の作り直しで一番崩しやすいところ) を捕まえられることを示す。
        // 同梱の辞書の、同じキーの 2 行を入れ替えたものを今までの形で読み、元の今までの形と比べると、違いが出る。
        // (引けるのは漢字・カタカナの入った書き方だけなので、そういう書き方の行を選ぶ)
        var meanings = SwapFirstSameKeyLines(MeaningsText, fields => fields[1].Length == 0 && HasKanjiOrKatakana(fields[0]));
        Assert.True(CompareMeanings(LegacyMeaningDictionary.Parse(MeaningsText), new LegacyAdapter(LegacyMeaningDictionary.Parse(meanings)), out _).Count > 0,
            "意味の辞書: 同じキーの行を入れ替えると違いが出る");
        var translations = SwapFirstSameKeyLines(TranslationsText, fields => HasKanjiOrKatakana(fields[0]));
        Assert.True(CompareTranslations(LegacyTranslationDictionary.Parse(TranslationsText), new LegacyTranslationAdapter(LegacyTranslationDictionary.Parse(translations)), out _).Count > 0,
            "英訳の辞書: 同じキーの行を入れ替えると違いが出る");
    }

    [Test]
    public static void BundledCounts_SameAsTheExpandedForm()
    {
        Assert.Equal(LegacyMeaningDictionary.Parse(MeaningsText).Count, MeaningDictionary.Load().Count, "意味の辞書の語の数");
        Assert.Equal(LegacyTranslationDictionary.Parse(TranslationsText).Count, TranslationDictionary.Load().Count, "英訳の辞書の語の数");
        Assert.True(MeaningDictionary.Load().Count > 10000 && TranslationDictionary.Load().Count > 10000, "前提: 同梱の辞書を読んだ");
        Assert.Equal(0, new MeaningDictionary().Count, "空の意味の辞書");
        Assert.Equal(0, new TranslationDictionary().Count, "空の英訳の辞書");
        Assert.Equal<string?>(null, new MeaningDictionary().Lookup("橋", null), "空の意味の辞書は引けない");
        Assert.Equal(0, new TranslationDictionary().Lookup("橋", "はし").Count, "空の英訳の辞書は引けない");
    }

    // ---- 小さい辞書で、決まりを 1 つずつ (今までの形とも比べる) ----

    [Test]
    public static void Meanings_DuplicateKeys_KeepTheFileOrderEvenWhenApart()
    {
        // 橋 の行がファイルの中で離れていても、ファイルの順 (A → C → D) に並ぶ。
        var text = "橋\tはし\tA。\n箸\tはし\tB。\n橋\tきょう\tC。\n橋\t\tD。\n橋\t\tE。\n";
        var dictionary = MeaningDictionary.Parse(text);
        Assert.Equal(2, dictionary.Count, "語の数 (同じ書き方は 1 つ)");
        Assert.Equal<string?>("① D。\n② E。", dictionary.Lookup("橋", null), "読みが無ければ印の無い意味 (ファイルの順)");
        Assert.Equal<string?>("① A。\n② D。", dictionary.Lookup("橋を", "はしを"), "読みが合う意味が先");
        Assert.Equal<string?>("① C。\n② D。", dictionary.Lookup("橋", "きょう"), "きょう と読んだとき");
        Assert.Equal<string?>("B。", dictionary.Lookup("箸", "はし"), "1 つだけなら番号を付けない");
        Assert.Equal<string?>("はし", dictionary.ReadingOf("橋"), "読みは、読みの付いた最初の行");
        SameAsLegacy(text, ["橋", "橋を", "箸", "橋箸", "はし"], [null, "", "はし", "はしを", "きょう"]);
    }

    [Test]
    public static void Meanings_MissingEmptyAndCase()
    {
        var text = "Hello World\tはろーわーるど\tあいさつ。\nＣＤ\tしーでぃー\t円盤。\nテレビ\t\t受像機。\n";
        var dictionary = MeaningDictionary.Parse(text);
        Assert.Equal<string?>(null, dictionary.Lookup("無い語", null), "無い語");
        Assert.Equal<string?>(null, dictionary.Lookup("", null), "空");
        Assert.Equal<string?>(null, dictionary.ReadingOf(""), "空の読み");
        Assert.Equal<string?>(null, dictionary.ReadingOf("無い"), "無い語の読み");
        Assert.Equal<string?>("はろーわーるど", dictionary.ReadingOf("Hello World"), "英字の書き方の読み");
        Assert.Equal<string?>(null, dictionary.ReadingOf("hello world"), "大文字小文字を区別する");
        Assert.Equal<string?>(null, dictionary.ReadingOf("ｃｄ"), "全角の大文字小文字も区別する");
        Assert.Equal<string?>("しーでぃー", dictionary.ReadingOf("ＣＤ"), "全角の英字の書き方");
        Assert.Equal<string?>(null, dictionary.ReadingOf("CD"), "全角と半角を同じにしない (正規化しない)");
        Assert.Equal<string?>("受像機。", dictionary.Lookup("テレビを", null), "カタカナの語");
        Assert.Equal<string?>(null, dictionary.Lookup("ﾃﾚﾋﾞ", null), "半角カタカナは別の語");
        SameAsLegacy(text, ["Hello World", "hello world", "ＣＤ", "ｃｄ", "CD", "テレビ", "テレビを", "ﾃﾚﾋﾞ", "", "無い語"], [null, "", "てれび"]);
    }

    [Test]
    public static void Meanings_LineRules_SameAsTheOldParse()
    {
        // 行の読み方: CRLF・行末の \r が 2 つ・# の行・タブの足りない行・4 列目・空の書き方・先頭の BOM (書き方の一部になる)・サロゲートペア。
        var text = "\uFEFF橋\t\tA\r\n# 箸\t\tB\n短い\tだけ\n端\t\tC\t余り\r\r\n\t\t空の書き方\n\r\n𠮷野家\tよしのや\t牛丼の店。\n山\t\t\r\n";
        var dictionary = MeaningDictionary.Parse(text);
        Assert.Equal(5, dictionary.Count, "語の数 (\\uFEFF橋・端・空の書き方・𠮷野家・山)");
        Assert.Equal<string?>(null, dictionary.Lookup("橋", null), "BOM の付いた書き方は 橋 ではない (今までどおり)");
        Assert.Equal<string?>(null, dictionary.Lookup("箸", null), "# の行は読まない");
        Assert.Equal<string?>(null, dictionary.Lookup("短い", null), "タブが 2 つ未満の行は読まない");
        Assert.Equal<string?>("C", dictionary.Lookup("端", null), "4 列目は使わず、行末の \\r は取る");
        Assert.Equal<string?>("牛丼の店。", dictionary.Lookup("𠮷野家に", "よしのやに"), "サロゲートペアの書き方");
        Assert.Equal<string?>("", dictionary.Lookup("山", null), "意味が空の行は空の文字列 (今までどおり)");
        Assert.Equal<string?>(null, dictionary.ReadingOf(""), "空の書き方は読みが無い");
        SameAsLegacy(text, ["\uFEFF橋", "橋", "箸", "短い", "端", "端を", "𠮷野家に", "𠮷", "\uD842", "端\uD842", "山", "山に"], [null, "", "よしのや"]);
    }

    [Test]
    public static void Meanings_Stems_FirstWordWins_AndWholeWordsComeFirst()
    {
        var text = "持つ\tもつ\t手に取る。\n美しい\t\tきれい。\n持す\t\t保つ。\n";
        var dictionary = MeaningDictionary.Parse(text);
        Assert.Equal<string?>("手に取る。", dictionary.Lookup("持って", "もって"), "語幹で引く (持って → 持つ)");
        Assert.Equal<string?>("きれい。", dictionary.Lookup("美しかった", null), "い形容詞の語幹");
        // 同じ語幹 (持) の語が 2 つ: ファイルで先の 持つ。
        Assert.Equal<string?>("手に取る。", dictionary.Lookup("持", null), "同じ語幹なら先に出た語");
        // 語幹と同じ書き方の語があれば、そちらが先。
        var whole = "持\t\t語そのもの。\n持つ\t\t手に取る。\n";
        Assert.Equal<string?>("語そのもの。", MeaningDictionary.Parse(whole).Lookup("持って", null), "語そのものが語幹より先");
        Assert.Equal<string?>(null, MeaningDictionary.Parse("カタる\t\t語幹がカタカナ。\n").Lookup("カタって", null), "語幹に漢字が無ければ語幹で引かない");
        SameAsLegacy(text, ["持って", "持", "持す", "美しかった", "美し", "美"], [null, "もって"]);
        SameAsLegacy(whole, ["持って", "持", "持つ"], [null]);
    }

    [Test]
    public static void Translations_DuplicatesMissingEmptyAndCase()
    {
        var text = "川\tn\triver\n山\tn\tmountain\n川\tn\tstream,river,,brook\nＣＤプレーヤー\tn\tCD player\n複雑\tna\tcomplex\n複雑\tn\tcomplexity\n";
        var dictionary = TranslationDictionary.Parse(text);
        Assert.Equal("river,stream,brook", string.Join(",", dictionary.Lookup("川", "かわ")), "離れた同じ書き方はファイルの順・重複は 1 つ・空の語は飛ばす");
        Assert.Equal<string?>("river, stream, brook", dictionary.Meaning("川"), "意味の形");
        Assert.Equal("complex,complexity", string.Join(",", dictionary.Lookup("複雑な", "ふくざつな")), "な なら な形容詞の訳が先");
        Assert.Equal("complexity,complex", string.Join(",", dictionary.Lookup("複雑", "ふくざつ")), "何も付かなければ名詞の訳が先");
        Assert.Equal(0, dictionary.Lookup("無い", "ない").Count, "無い語");
        Assert.Equal(0, dictionary.Lookup("", "").Count, "空");
        Assert.Equal<string?>(null, dictionary.Meaning(""), "空の意味");
        Assert.Equal<string?>("CD player", dictionary.Meaning("ＣＤプレーヤー"), "全角の英字の書き方");
        Assert.Equal<string?>(null, dictionary.Meaning("ｃｄプレーヤー"), "大文字小文字を区別する");
        Assert.Equal<string?>(null, dictionary.Meaning("CDプレーヤー"), "全角と半角を同じにしない");
        SameAsLegacyTranslations(text, ["川", "川を", "川ます", "山", "複雑", "複雑な", "複雑に", "ＣＤプレーヤー", "ｃｄプレーヤー", "", "無い"], ["", "かわ", "かわに"]);
    }

    // ---- 常駐のメモリ・1 回の引きの時間 ----

    [Test]
    public static void BundledDictionaries_UseMuchLessResidentMemory()
    {
        // 同梱のファイルを読んで作った辞書が、作った後に持ち続けるメモリ (GC の後)。今までの形と比べる。
        // 目安の見積もり (要件 116): 意味 4.7 MB → 1.8 MB、英訳 8.5 MB → 2.3 MB。ぶれに強いように、今までの形の 6 割を上限にする。
        // 実装の前は MeaningDictionary・TranslationDictionary が今までの形そのものなので、ほぼ 10 割になり外れる。
        // 先に、大きさの分かっている物で数え方を確かめる: 10 MB の配列と、1 つ 64 バイトの配列 10 万個 (入れ物を足して 7,200,024 バイト)
        foreach (var (size, make) in new (long, Func<object>)[] { (10 * 1024 * 1024, () => new byte[10 * 1024 * 1024]), (7_200_024, () => Enumerable.Range(0, 100_000).Select(_ => new byte[40]).ToArray()) })
        {
            var counted = Retained(make);
            Assert.True(Math.Abs(counted - size) < size / 20, $"数え方が違う: {size:N0} バイトの物が {counted:N0} バイト");
        }
        var legacyMeanings = Retained(() => LegacyMeaningDictionary.Parse(MeaningsText));
        var meanings = Retained(() => MeaningDictionary.Parse(MeaningsText));
        var legacyTranslations = Retained(() => LegacyTranslationDictionary.Parse(TranslationsText));
        var translations = Retained(() => TranslationDictionary.Parse(TranslationsText));
        static string Mb(long bytes) => $"{bytes / 1024.0 / 1024:F2} MB";
        Console.WriteLine($"  [規模] 常駐のメモリ 意味 {Mb(legacyMeanings)} → {Mb(meanings)} / 英訳 {Mb(legacyTranslations)} → {Mb(translations)}");
        Assert.True(legacyMeanings > 1024 * 1024 && legacyTranslations > 1024 * 1024, $"前提: 今までの形を測れた: {Mb(legacyMeanings)} / {Mb(legacyTranslations)}");
        Assert.True(meanings < legacyMeanings * 6 / 10, $"意味の辞書のメモリが減っていない: {Mb(legacyMeanings)} → {Mb(meanings)}");
        Assert.True(translations < legacyTranslations * 6 / 10, $"英訳の辞書のメモリが減っていない: {Mb(legacyTranslations)} → {Mb(translations)}");
    }

    [Test]
    public static void BundledDictionaries_EachLookupStaysFast()
    {
        // 候補を選ぶたびに引くので、1 回が数十 µs 以内の目安 (CI の遅い機械でも通るように、平均 50 µs を上限にする)。
        var meanings = MeaningDictionary.Load();
        var translations = TranslationDictionary.Load();
        var keys = LegacyMeaningDictionary.Parse(MeaningsText).Keys.Concat(LegacyTranslationDictionary.Parse(TranslationsText).Keys).ToList();
        void All()
        {
            foreach (var key in keys)
            {
                meanings.Lookup(key + "を", "を");
                meanings.ReadingOf(key);
                translations.Lookup(key + "を", key);
                translations.Meaning(key);
            }
        }
        All(); // 暖機
        var watch = Stopwatch.StartNew();
        All();
        var perLookup = watch.Elapsed.TotalMilliseconds * 1000 / (keys.Count * 4.0);
        Console.WriteLine($"  [規模] 同梱の辞書 1 回の引き 平均 {perLookup:F2} µs ({keys.Count * 4} 回)");
        Assert.True(perLookup < 50, $"1 回の引きが遅い: 平均 {perLookup:F2} µs");
    }

    // ---- 比べ方 ----

    /// <summary>make が作ったものが、GC の後に持ち続けるメモリ。</summary>
    private static long Retained(Func<object> make)
    {
        var before = LiveBytes();
        var made = make();
        var after = LiveBytes();
        GC.KeepAlive(made);
        return after - before;
    }

    /// <summary>
    /// GC の後に残っている物の大きさ。GC の報告の、置き場の大きさからすき間を引いた値を使う。
    /// GC.GetTotalMemory は使わない: 置き場の空きを含む概算で、10 MB の配列が 6.10 MB と出ることもある。前に流したテストしだいで値が変わり、
    /// 減った後の量が -7.33 MB と出たまま通っていて、要件 144 のテストが前に増えたら、減っているのに落ちた。
    /// </summary>
    private static long LiveBytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }

    /// <summary>意味の辞書の引き方 (今までの形と新しい形を同じ手順で比べるため)。</summary>
    private interface IMeanings
    {
        string? Lookup(string text, string? reading);
        string? ReadingOf(string text);
    }

    private sealed class MeaningsAdapter(MeaningDictionary dictionary) : IMeanings
    {
        public string? Lookup(string text, string? reading) => dictionary.Lookup(text, reading);
        public string? ReadingOf(string text) => dictionary.ReadingOf(text);
    }

    private sealed class LegacyAdapter(LegacyMeaningDictionary dictionary) : IMeanings
    {
        public string? Lookup(string text, string? reading) => dictionary.Lookup(text, reading);
        public string? ReadingOf(string text) => dictionary.ReadingOf(text);
    }

    private interface ITranslations
    {
        IReadOnlyList<string> Lookup(string text, string reading);
        string? Meaning(string text);
    }

    private sealed class TranslationsAdapter(TranslationDictionary dictionary) : ITranslations
    {
        public IReadOnlyList<string> Lookup(string text, string reading) => dictionary.Lookup(text, reading);
        public string? Meaning(string text) => dictionary.Meaning(text);
    }

    private sealed class LegacyTranslationAdapter(LegacyTranslationDictionary dictionary) : ITranslations
    {
        public IReadOnlyList<string> Lookup(string text, string reading) => dictionary.Lookup(text, reading);
        public string? Meaning(string text) => dictionary.Meaning(text);
    }

    private static List<string> CompareMeanings(LegacyMeaningDictionary legacy, MeaningDictionary actual, out int compared) =>
        CompareMeanings(legacy, new MeaningsAdapter(actual), out compared);

    /// <summary>今までの形 (expected) の全部のキーについて、何通りかの候補・読みで引き、違ったものを返す。</summary>
    private static List<string> CompareMeanings(LegacyMeaningDictionary expected, IMeanings actual, out int compared)
    {
        var mismatches = new List<string>();
        var count = 0;
        var reference = new LegacyAdapter(expected);
        void Check(string what, Func<IMeanings, string?> call)
        {
            count++;
            var (want, got) = (call(reference), call(actual));
            if (!string.Equals(want, got, StringComparison.Ordinal)) mismatches.Add($"{what}: 期待 {Show(want)} / 実際 {Show(got)}");
        }
        foreach (var key in expected.Keys)
        {
            var texts = new List<string> { key, key + "を", key + "は", key + "漢", key + "ア", "を" + key };
            if (key.Length >= 2) texts.AddRange([key[..^1], key[..^1] + "って", key[..^1] + "かった", key[..^1] + "ます"]);
            foreach (var variant in new[] { key.ToUpperInvariant(), key.ToLowerInvariant() })
                if (variant != key) texts.Add(variant);
            var readings = expected.Readings(key).Where(r => r.Length > 0).Distinct().ToList();
            var first = readings.FirstOrDefault();
            foreach (var text in texts)
            {
                Check($"Lookup({key} → {text}, null)", d => d.Lookup(text, null));
                if (first is not null) Check($"Lookup({text}, {first})", d => d.Lookup(text, first));
            }
            foreach (var reading in readings.Concat(new[] { "", "ん" }).Concat(readings.Select(r => r + "を")))
            {
                Check($"Lookup({key}, {reading})", d => d.Lookup(key, reading));
                Check($"Lookup({key}を, {reading}を)", d => d.Lookup(key + "を", reading + "を"));
            }
            foreach (var text in texts.Take(2).Concat(texts.Skip(6).Take(1)))
                Check($"ReadingOf({text})", d => d.ReadingOf(text));
        }
        compared = count;
        return mismatches;
    }

    private static List<string> CompareTranslations(LegacyTranslationDictionary legacy, TranslationDictionary actual, out int compared) =>
        CompareTranslations(legacy, new TranslationsAdapter(actual), out compared);

    private static List<string> CompareTranslations(LegacyTranslationDictionary expected, ITranslations actual, out int compared)
    {
        var mismatches = new List<string>();
        var count = 0;
        var reference = new LegacyTranslationAdapter(expected);
        void Check(string what, Func<ITranslations, string?> call)
        {
            count++;
            var (want, got) = (call(reference), call(actual));
            if (!string.Equals(want, got, StringComparison.Ordinal)) mismatches.Add($"{what}: 期待 {Show(want)} / 実際 {Show(got)}");
        }
        static string Join(IReadOnlyList<string> words) => words.Count + ":" + string.Join("\u0001", words);
        foreach (var key in expected.Keys)
        {
            var texts = new List<string> { key, key + "な", key + "に", key + "を", key + "です", key + "ます", key + "漢" };
            if (key.Length >= 2) texts.Add(key[..^1]);
            foreach (var variant in new[] { key.ToUpperInvariant(), key.ToLowerInvariant() })
                if (variant != key) texts.Add(variant);
            foreach (var text in texts)
            {
                Check($"Lookup({text}, \"\")", d => Join(d.Lookup(text, "")));
                Check($"Meaning({text})", d => d.Meaning(text));
            }
            // かなだけの語は読みで引く (1 回目の text では当たらない形)。
            Check($"Lookup(\\u0001, {key})", d => Join(d.Lookup("\u0001", key)));
            Check($"Lookup(\\u0001, {key}に)", d => Join(d.Lookup("\u0001", key + "に")));
            Check($"Lookup(\\u0001, {key}ます)", d => Join(d.Lookup("\u0001", key + "ます")));
        }
        compared = count;
        return mismatches;
    }

    private static void SameAsLegacy(string text, IReadOnlyList<string> texts, IReadOnlyList<string?> readings)
    {
        var (expected, actual) = (LegacyMeaningDictionary.Parse(text), MeaningDictionary.Parse(text));
        Assert.Equal(expected.Count, actual.Count, "語の数が今までと同じ");
        foreach (var t in texts)
        {
            foreach (var r in readings) Assert.Equal(expected.Lookup(t, r), actual.Lookup(t, r), $"Lookup({Show(t)}, {Show(r)}) が今までと同じ");
            Assert.Equal(expected.ReadingOf(t), actual.ReadingOf(t), $"ReadingOf({Show(t)}) が今までと同じ");
        }
    }

    private static void SameAsLegacyTranslations(string text, IReadOnlyList<string> texts, IReadOnlyList<string> readings)
    {
        var (expected, actual) = (LegacyTranslationDictionary.Parse(text), TranslationDictionary.Parse(text));
        Assert.Equal(expected.Count, actual.Count, "語の数が今までと同じ");
        foreach (var t in texts)
        {
            foreach (var r in readings) Assert.Equal(string.Join("\u0001", expected.Lookup(t, r)), string.Join("\u0001", actual.Lookup(t, r)), $"Lookup({Show(t)}, {Show(r)}) が今までと同じ");
            Assert.Equal(expected.Meaning(t), actual.Meaning(t), $"Meaning({Show(t)}) が今までと同じ");
        }
    }

    private static bool HasKanjiOrKatakana(string text) =>
        text.Any(c => c is >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or '々' or >= 'ァ' and <= 'ヶ');

    private static string Show(string? s) => s is null ? "null" : "\"" + s.Replace("\n", "\\n", StringComparison.Ordinal) + "\"";

    /// <summary>text の行のうち、同じキー (1 列目) で pick に合う最初の 2 行を入れ替える (対照用)。</summary>
    private static string SwapFirstSameKeyLines(string text, Func<string[], bool> pick)
    {
        var lines = text.Split('\n');
        var firstByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0 || lines[i][0] == '#') continue;
            var fields = lines[i].Split('\t');
            if (fields.Length < 3 || !pick(fields)) continue;
            if (firstByKey.TryGetValue(fields[0], out var j) && lines[j].Split('\t')[2] != fields[2])
            {
                (lines[i], lines[j]) = (lines[j], lines[i]);
                return string.Join('\n', lines);
            }
            firstByKey.TryAdd(fields[0], i);
        }
        throw new AssertionException("前提: 同じキーで中身の違う 2 行がある");
    }
}

/// <summary>
/// 要件 116 の前の意味の辞書 (行を全部 UTF-16 の文字列とリストに広げて持つ形)。結果を比べる基準として、テストの中にだけ残す。
/// 引き方 (Lookup・ReadingOf) は要件 116 の前の MeaningDictionary と同じ文。
/// </summary>
internal sealed class LegacyMeaningDictionary
{
    private readonly Dictionary<string, List<(string Reading, string Gloss)>> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _stems = new(StringComparer.Ordinal);
    private int _maxLength;
    private const int MaxSenses = 2;

    public int Count => _entries.Count;
    public IEnumerable<string> Keys => _entries.Keys;
    public IEnumerable<string> Readings(string key) => _entries[key].Select(s => s.Reading);

    public static LegacyMeaningDictionary Parse(string text)
    {
        var dictionary = new LegacyMeaningDictionary();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split('\t');
            if (fields.Length < 3) continue;
            var word = fields[0];
            if (!dictionary._entries.TryGetValue(word, out var list)) dictionary._entries[word] = list = [];
            list.Add((fields[1], fields[2]));
            dictionary._maxLength = Math.Max(dictionary._maxLength, word.Length);
            if (word.Length >= 2 && "うくぐすつぬぶむるい".Contains(word[^1]) && word[..^1].Any(IsKanji)) dictionary._stems.TryAdd(word[..^1], word);
        }
        return dictionary;
    }

    public string? Lookup(string text, string? reading)
    {
        if (!HasKanjiOrKatakana(text, 0)) return null;
        var entries = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        var stems = _stems.GetAlternateLookup<ReadOnlySpan<char>>();
        var span = text.AsSpan();
        for (var length = Math.Min(_maxLength, text.Length); length >= 1; length--)
        {
            var head = span[..length];
            if (!entries.TryGetValue(head, out var senses))
            {
                if (!stems.TryGetValue(head, out var word) || !_entries.TryGetValue(word, out senses)) continue;
            }
            if (HasKanjiOrKatakana(text, length)) return null;
            return Format(Choose(senses, reading));
        }
        return null;
    }

    private static bool HasKanjiOrKatakana(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
            if (IsKanji(text[i]) || IsKatakana(text[i])) return true;
        return false;
    }

    public string? ReadingOf(string text) =>
        _entries.TryGetValue(text, out var senses) ? senses.Select(s => s.Reading).FirstOrDefault(r => r.Length > 0) : null;

    private static List<string> Choose(List<(string Reading, string Gloss)> senses, string? reading)
    {
        var matching = reading is null ? [] : senses.Where(s => s.Reading.Length > 0 && reading.StartsWith(s.Reading, StringComparison.Ordinal)).ToList();
        if (matching.Count > 0) return matching.Concat(senses.Where(s => s.Reading.Length == 0)).Select(s => s.Gloss).ToList();
        var unmarked = senses.Where(s => s.Reading.Length == 0).ToList();
        return (unmarked.Count > 0 ? unmarked : senses).Select(s => s.Gloss).ToList();
    }

    private static string Format(List<string> glosses)
    {
        var shown = glosses.Take(MaxSenses).ToList();
        if (shown.Count == 1) return shown[0];
        return string.Join("\n", shown.Select((g, i) => $"{(char)('①' + i)} {g}"));
    }

    private static bool IsKanji(char c) => c is >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or '々';
    private static bool IsKatakana(char c) => c is >= 'ァ' and <= 'ヶ';
}

/// <summary>要件 116 の前の英訳の辞書 (全部広げて持つ形)。結果を比べる基準として、テストの中にだけ残す。引き方は要件 116 の前と同じ文。</summary>
internal sealed class LegacyTranslationDictionary
{
    private readonly Dictionary<string, List<(string Kind, string[] Words)>> _entries = new(StringComparer.Ordinal);
    private int _maxLength;

    public int Count => _entries.Count;
    public IEnumerable<string> Keys => _entries.Keys;

    public static LegacyTranslationDictionary Parse(string text)
    {
        var dictionary = new LegacyTranslationDictionary();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split('\t');
            if (fields.Length < 3) continue;
            if (!dictionary._entries.TryGetValue(fields[0], out var list)) dictionary._entries[fields[0]] = list = [];
            list.Add((fields[1], fields[2].Split(',', StringSplitOptions.RemoveEmptyEntries)));
            dictionary._maxLength = Math.Max(dictionary._maxLength, fields[0].Length);
        }
        return dictionary;
    }

    private static readonly HashSet<string> Endings = new(StringComparer.Ordinal)
    {
        "", "な", "に", "だ", "です", "の", "を", "が", "は", "も", "と", "で", "へ", "や", "から", "まで", "より", "って", "とか", "さ",
    };

    public IReadOnlyList<string> Lookup(string text, string reading)
    {
        var entries = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        var endings = Endings.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var pass = 0; pass < 2; pass++)
        {
            var key = pass == 0 ? text : reading;
            var span = key.AsSpan();
            for (var length = Math.Min(_maxLength, key.Length); length >= 1; length--)
            {
                if (!entries.TryGetValue(span[..length], out var list)) continue;
                var endingSpan = span[length..];
                if (!endings.Contains(endingSpan)) break;
                var ending = endingSpan.Length == 0 ? "" : key[length..];
                string[] order = ending switch
                {
                    "な" => ["na", "i", "n", "adv", "v"],
                    "に" => ["adv", "na", "n", "i", "v"],
                    _ => ["n", "na", "i", "v", "adv"],
                };
                var words = new List<string>();
                foreach (var kind in order)
                {
                    foreach (var (entryKind, entryWords) in list)
                    {
                        if (entryKind != kind) continue;
                        var suffix = ending == "な" || (ending == "に" && kind is "adv" or "na") ? "" : ending;
                        foreach (var word in entryWords) if (!words.Contains(word + suffix) && words.Count < 5) words.Add(word + suffix);
                    }
                }
                return words;
            }
        }
        return [];
    }

    public string? Meaning(string text)
    {
        if (!HasKanjiOrKatakana(text, 0)) return null;
        var entries = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        var span = text.AsSpan();
        for (var length = Math.Min(_maxLength, text.Length); length >= 1; length--)
        {
            if (!entries.TryGetValue(span[..length], out var list)) continue;
            if (HasKanjiOrKatakana(text, length)) return null;
            var words = new List<string>();
            foreach (var (_, entryWords) in list)
            {
                foreach (var word in entryWords) if (!words.Contains(word) && words.Count < 4) words.Add(word);
            }
            return words.Count == 0 ? null : string.Join(", ", words);
        }
        return null;
    }

    private static bool HasKanjiOrKatakana(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
            if (IsKanji(text[i]) || text[i] is >= 'ァ' and <= 'ヶ') return true;
        return false;
    }

    private static bool IsKanji(char c) => c is >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or '々';
}
