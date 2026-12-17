// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Diagnostics;
using System.Text;
using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 098: 予測の前方一致 (ユーザー辞書の語・自作の専門用語集の語・変換の履歴) を、毎キー全件なめずに読みの順の索引で引いても、
/// 結果が変える前と全く同じ (順番も) こと。変える前の実装の写し (LegacyPrediction098) と、乱数で作った辞書・履歴 (最大 5000 件規模) と読みで照合する (改善案 Q4)。
/// 中身を変えたあと (登録・削除・学習・忘れる・取り消し・上限で削る) にも、索引が作り直されて同じ結果になることを確かめる。
/// 文書: docs/requirements/098-prediction-index.md
/// </summary>
internal static class PredictionIndex098Tests
{
    // 短い字の組にして、前方一致がよく重なるようにする。ー・ゔ (ひらがなより後ろの序数)、数字・英字 (ひらがなより前の序数) も混ぜる。
    private const string Kana = "あいうかきくさしんー";
    private const string Rare = "ゔ1a";

    // 照合のときの今の時刻 (止めておく)。学習したときの時刻はこれより前で、同じ時刻を何度も使う (点数と時刻が同点の項目を作るため)。
    private static readonly DateTime QueryTime = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);

    private static string RandomReading(Random random, int min, int max)
    {
        var builder = new StringBuilder();
        var length = min + random.Next(max - min + 1);
        for (var i = 0; i < length; i++) builder.Append(random.Next(12) == 0 ? Rare[random.Next(Rare.Length)] : Kana[random.Next(Kana.Length)]);
        // ユーザー辞書の読みは、ひらがなを 1 文字は含む (Validate)
        if (!builder.ToString().Any(ReadingNormalizer.IsHiragana)) builder.Append('あ');
        return builder.ToString();
    }

    /// <summary>語の集まり。出どころをまたいで同じ語が出る (Distinct・使用実績の引き上げを通す)。読みと同じひらがなの語も混ぜる (読みそのままは予測から除く)。</summary>
    private static List<string> WordPool(Random random)
    {
        var pool = new List<string>();
        for (var i = 0; i < 260; i++) pool.Add("語" + i);
        for (var i = 0; i < 40; i++) pool.Add(RandomReading(random, 1, 3));
        pool.Add("Meltype");
        pool.Add("記号");
        return pool;
    }

    private static DateTime RandomUsedTime(Random random) => QueryTime.AddMinutes(-(random.Next(40) * 4321));

    private sealed class Scenario
    {
        public required UserDictionary Dictionary { get; init; }
        public required TermDictionary Terms { get; init; }
        public required ConversionHistory History { get; init; }
        public required List<string> Pool { get; init; }
        public required HashSet<string> Forgotten { get; init; }
        public required Func<string, IReadOnlyList<string>> Engine { get; init; }
        public required Action<DateTime> SetClock { get; init; }
        public int EngineCalls { get; set; }
    }

    private static Scenario Build(int seed, int userWords, int userTerms, int bundledTerms, int historyEntries)
    {
        var random = new Random(seed);
        var pool = WordPool(random);
        var dictionary = new UserDictionary(null, builtIn: false);
        var words = new List<UserWord>();
        for (var i = 0; i < userWords; i++) words.Add(new UserWord(RandomReading(random, 1, 7), pool[random.Next(pool.Count)]));
        Assert.True(dictionary.AddMany(words, out _) is null, "ユーザー辞書に登録できる");

        string TermLines(int count)
        {
            var builder = new StringBuilder();
            for (var i = 0; i < count; i++) builder.Append(RandomReading(random, 2, 7)).Append('\t').Append(pool[random.Next(pool.Count)]).Append('\n');
            return builder.ToString();
        }
        var terms = dictionary.LoadTerms([TermLines(bundledTerms)], null, [TermLines(userTerms)]);

        var history = new ConversionHistory(null);
        var now = QueryTime;
        history.Clock = () => now;
        var remembered = new List<(string Reading, string Text)>();
        for (var i = 0; i < historyEntries; i++)
        {
            now = RandomUsedTime(random);
            if (remembered.Count > 0 && random.Next(6) == 0)
            {
                // 同じ読みで同じ語をもう一度 (回数が増える)
                var (reading, text) = remembered[random.Next(remembered.Count)];
                history.Remember(reading, text);
            }
            else
            {
                var reading = RandomReading(random, 2, 8);
                var text = pool[random.Next(pool.Count)];
                history.Remember(reading, text, fromPrediction: random.Next(5) == 0);
                remembered.Add((reading, text));
            }
            if (remembered.Count > 0 && random.Next(10) == 0)
            {
                var (reading, text) = remembered[random.Next(remembered.Count)];
                history.Touch(reading, text);
            }
        }
        now = QueryTime;

        var forgotten = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 20; i++) forgotten.Add(pool[random.Next(pool.Count)]);
        Scenario? scenario = null;
        // 変換エンジンの予測の代わり (読みで決まる。同じ読みなら何度呼んでも同じ)
        IReadOnlyList<string> FakeEngine(string reading)
        {
            scenario!.EngineCalls++;
            var start = (reading.Length * 37 + (reading.Length == 0 ? 0 : reading[0]) * 11) % pool.Count;
            return [.. Enumerable.Range(0, 6).Select(i => pool[(start + i * 13) % pool.Count])];
        }
        scenario = new Scenario
        {
            Dictionary = dictionary, Terms = terms, History = history, Pool = pool, Forgotten = forgotten,
            Engine = FakeEngine, SetClock = time => now = time,
        };
        return scenario;
    }

    /// <summary>照合する読み: 空・1〜2 文字の全部・3 文字の乱数・登録した読みとその先頭・どれにも当たらない読み・予測のエンジンを呼ばない長さ (40 文字超)。</summary>
    private static List<string> Prefixes(Scenario scenario, int seed)
    {
        var random = new Random(seed);
        var alphabet = Kana + Rare;
        var prefixes = new List<string> { "", "ん", "ーー", "zz", "語", new string('あ', 41), new string('あ', 40) };
        foreach (var a in alphabet)
        {
            prefixes.Add(a.ToString());
            foreach (var b in alphabet) prefixes.Add($"{a}{b}");
        }
        for (var i = 0; i < 150; i++) prefixes.Add(RandomReading(random, 3, 3));
        var readings = scenario.Dictionary.Words.Select(w => w.Reading)
            .Concat(scenario.Terms.UserEntries.Select(e => e.Reading))
            .Concat(scenario.History.StoredEntries().Select(e => e.Key)).ToList();
        for (var i = 0; i < 200 && readings.Count > 0; i++)
        {
            var reading = readings[random.Next(readings.Count)];
            prefixes.Add(reading);
            prefixes.Add(reading[..Math.Max(1, reading.Length - 1)]);
            prefixes.Add(reading + "ん");
        }
        return prefixes;
    }

    private static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        Assert.True(e.SequenceEqual(a), $"{what}: 変える前と同じものが同じ順に出る\n期待: {string.Join(", ", e)}\n実際: {string.Join(", ", a)}");
    }

    private sealed class Coverage
    {
        public int Prefixes, UserWordHits, UserTermHits, HistoryHits, FullPredictions;
    }

    private static void AssertSameAsLegacy(Scenario s, string prefix, Coverage coverage)
    {
        var legacyWords = LegacyPrediction098.UserWords(s.Dictionary, prefix).ToList();
        Same(legacyWords, s.Dictionary.PredictWords(prefix), $"ユーザー辞書「{prefix}」");
        var legacyTerms = LegacyPrediction098.UserTerms(s.Terms, prefix).ToList();
        Same(legacyTerms, s.Dictionary.PredictUserTerms(prefix), $"自作の専門用語集「{prefix}」");
        var legacyHistory = LegacyPrediction098.HistoryStartingWith(s.History, prefix);
        Same(legacyHistory, s.History.StartingWith(prefix), $"変換の履歴「{prefix}」");
        // 予測の全体 (出どころの順・使用実績の引き上げ・忘れた語・読みそのまま・重複・8 個まで)。エンジンを呼んだ回数も同じ (8 個そろえばエンジンを呼ばない)。
        s.EngineCalls = 0;
        var legacy = LegacyPrediction098.CollectPredictions(prefix, s.Dictionary, s.Terms, s.History, s.Engine, s.Forgotten);
        var legacyCalls = s.EngineCalls;
        s.EngineCalls = 0;
        var current = CompositionController.CollectPredictions(prefix, s.Dictionary, s.History, s.Engine, s.Forgotten);
        Same(legacy, current, $"予測の全体「{prefix}」");
        Assert.Equal(legacyCalls, s.EngineCalls, $"予測のエンジンを呼んだ回数が変える前と同じ「{prefix}」");
        coverage.Prefixes++;
        if (legacyWords.Count > 0) coverage.UserWordHits++;
        if (legacyTerms.Count > 0) coverage.UserTermHits++;
        if (legacyHistory.Count > 0) coverage.HistoryHits++;
        if (legacy.Count == 8) coverage.FullPredictions++;
    }

    private static void CheckScenario(int seed, int userWords, int userTerms, int bundledTerms, int historyEntries)
    {
        var s = Build(seed, userWords, userTerms, bundledTerms, historyEntries);
        var coverage = new Coverage();
        foreach (var prefix in Prefixes(s, seed + 1)) AssertSameAsLegacy(s, prefix, coverage);
        Console.WriteLine($"        履歴 {s.History.Count} 件 / 照合 {coverage.Prefixes} 件 (ユーザー辞書に当たる {coverage.UserWordHits} / 自作の専門用語集 {coverage.UserTermHits} / 履歴 {coverage.HistoryHits} / 予測が 8 個 {coverage.FullPredictions})");
        // 照合が空振りばかりでないこと (当たらない読みどうしを比べても、照合したことにならない)
        Assert.True(coverage.UserWordHits >= 30 || userWords == 0, $"ユーザー辞書に当たる読みが十分にある ({coverage.UserWordHits})");
        Assert.True(coverage.UserTermHits >= 30 || userTerms == 0, $"自作の専門用語集に当たる読みが十分にある ({coverage.UserTermHits})");
        Assert.True(coverage.HistoryHits >= 30 || historyEntries == 0, $"履歴に当たる読みが十分にある ({coverage.HistoryHits})");
    }

    [Test]
    public static void Collect_MatchesLegacy_Large() => CheckScenario(seed: 98, userWords: 5000, userTerms: 3000, bundledTerms: 3000, historyEntries: 6500);

    [Test]
    public static void Collect_MatchesLegacy_Small() => CheckScenario(seed: 980, userWords: 60, userTerms: 40, bundledTerms: 40, historyEntries: 80);

    [Test]
    public static void Collect_MatchesLegacy_Empty() => CheckScenario(seed: 9800, userWords: 0, userTerms: 0, bundledTerms: 0, historyEntries: 0);

    [Test]
    public static void Collect_MatchesLegacy_AfterEveryChange()
    {
        // 索引を作った (一度引いた) あとで中身を変え、変えるたびに照合する (索引の作り直し忘れがあれば、ここで食い違う)。
        // 履歴は 5000 件の上限の手前から始め、上限で古い項目を削る (_entries の列挙の順が、覚えた順とずれる) のも通す。
        var s = Build(seed: 9898, userWords: 400, userTerms: 50, bundledTerms: 50, historyEntries: 4000);
        var random = new Random(98980);
        var coverage = new Coverage();
        var undos = new List<ConversionHistory.RememberUndo>();
        string Word() => s.Pool[random.Next(s.Pool.Count)];
        // 上限 (5000 件) の手前まで足す。ランダムな操作だけでは消す操作の方が多く件数が減っていくので、
        // 上限を超えるのは下の「step 0 と 300 で上限を超えるまで覚える」段で確実に通す。
        s.SetClock(QueryTime.AddDays(-200));
        while (s.History.Count < 4990) s.History.Remember(RandomReading(random, 5, 9), Word());
        s.SetClock(QueryTime);
        var trimmed = false;
        string StoredReading()
        {
            var stored = s.History.StoredEntries();
            return stored.Count == 0 ? RandomReading(random, 2, 6) : stored[random.Next(stored.Count)].Key;
        }
        var counts = new Dictionary<int, int>();
        for (var step = 0; step < 600; step++)
        {
            if (step is 0 or 300)
            {
                // 上限を超えるまで、ぶつかりにくい長い読みを覚え続ける (超えると 4500 件まで古い項目を削る)
                s.SetClock(RandomUsedTime(random));
                var last = "";
                for (var i = 0; i < 2000; i++)
                {
                    var previous = s.History.Count;
                    last = RandomReading(random, 9, 10);
                    s.History.Remember(last, Word());
                    if (s.History.Count < previous) { trimmed = true; break; }
                }
                s.SetClock(QueryTime);
                foreach (var prefix in new[] { last, last[..1], last[..2], "", RandomReading(random, 1, 2) })
                    AssertSameAsLegacy(s, prefix, coverage);
            }
            string changed;
            var op = random.Next(15);
            var before = s.History.Count;
            s.SetClock(RandomUsedTime(random));
            switch (op)
            {
                case 0:
                    changed = RandomReading(random, 1, 6);
                    s.Dictionary.Add(changed, Word());
                    break;
                case 1 when s.Dictionary.Words.Count > 0:
                    {
                        var word = s.Dictionary.Words[random.Next(s.Dictionary.Words.Count)];
                        changed = word.Reading;
                        s.Dictionary.Remove(word);
                        break;
                    }
                case 2 when s.Dictionary.Words.Count > 0:
                    {
                        var word = s.Dictionary.Words[random.Next(s.Dictionary.Words.Count)];
                        changed = RandomReading(random, 1, 6);
                        s.Dictionary.Update(word, changed, Word());
                        break;
                    }
                case 3 when s.Dictionary.Words.Count > 3:
                    {
                        var targets = Enumerable.Range(0, 3).Select(_ => s.Dictionary.Words[random.Next(s.Dictionary.Words.Count)]).ToList();
                        changed = targets[0].Reading;
                        if (s.Dictionary.RemoveRange(targets, out var removed) is null && random.Next(2) == 0) s.Dictionary.Restore(removed);
                        break;
                    }
                case 4:
                    changed = RandomReading(random, 1, 6);
                    s.Dictionary.AddMany(Enumerable.Range(0, 5).Select(i => new UserWord(i == 0 ? changed : RandomReading(random, 1, 6), Word())), out _);
                    break;
                case 5:
                case 6:
                case 7:
                    // 新しい読みを覚える (上限を超えると古い項目を削る)
                    changed = RandomReading(random, 2, 8);
                    s.History.Remember(changed, Word(), fromPrediction: random.Next(4) == 0);
                    break;
                case 8:
                    {
                        // 同じ読みで同じ語をもう一度 (回数が増える)
                        changed = StoredReading();
                        var stored = s.History.StoredEntries().FirstOrDefault(e => e.Key == changed);
                        if (stored.Value is not null) s.History.Remember(changed, stored.Value.Text);
                        break;
                    }
                case 9:
                    changed = StoredReading();
                    s.History.Forget(changed);
                    break;
                case 10:
                    {
                        changed = StoredReading();
                        var stored = s.History.StoredEntries().FirstOrDefault(e => e.Key == changed);
                        if (stored.Value is not null) s.History.ForgetText(stored.Value.Text);
                        break;
                    }
                case 11:
                    {
                        changed = StoredReading();
                        var stored = s.History.StoredEntries().FirstOrDefault(e => e.Key == changed);
                        if (stored.Value is not null) s.History.ForgetPair(changed, stored.Value.Text);
                        break;
                    }
                case 12:
                    {
                        changed = random.Next(2) == 0 ? StoredReading() : RandomReading(random, 2, 6);
                        if (s.History.RememberUndoable(changed, Word()) is { } written) undos.Add(written);
                        break;
                    }
                case 13 when undos.Count > 0:
                    {
                        var undo = undos[random.Next(undos.Count)];
                        undos.Remove(undo);
                        changed = undo.Reading;
                        s.History.Undo(undo);
                        break;
                    }
                default:
                    {
                        // そのまま確定 (回数と時刻だけ変わる。並びは変わりうるが、読みの集まりは変わらない)
                        changed = StoredReading();
                        var stored = s.History.StoredEntries().FirstOrDefault(e => e.Key == changed);
                        if (stored.Value is not null) s.History.Touch(changed, stored.Value.Text);
                        op = 14;
                        break;
                    }
            }
            counts[op] = counts.GetValueOrDefault(op) + 1;
            if (s.History.Count < before - 100) trimmed = true;
            s.SetClock(QueryTime);
            foreach (var prefix in new[] { changed, changed[..1], changed[..Math.Min(2, changed.Length)], "", RandomReading(random, 1, 2), RandomReading(random, 3, 3) })
                AssertSameAsLegacy(s, prefix, coverage);
        }
        // 全部消す (Clear) も、消したあと覚え直すのも同じ
        Assert.True(s.History.TryClear(), "履歴を全部消せる");
        foreach (var prefix in new[] { "", "あ", "かき" }) AssertSameAsLegacy(s, prefix, coverage);
        s.History.Remember("あいう", "語1");
        s.History.Remember("あい", "語2");
        foreach (var prefix in new[] { "", "あ", "あい", "あいう", "かき" }) AssertSameAsLegacy(s, prefix, coverage);
        Console.WriteLine($"        照合 {coverage.Prefixes} 件 (操作の内訳 {string.Join(" ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key}:{c.Value}"))} / 履歴に当たる {coverage.HistoryHits})");
        Assert.True(trimmed, "履歴が上限を超えて、古い項目を削った (列挙の順が覚えた順とずれる場合を通した)");
        Assert.True(coverage.HistoryHits >= 1000 && coverage.UserWordHits >= 500, $"照合が空振りばかりでない (履歴 {coverage.HistoryHits} / ユーザー辞書 {coverage.UserWordHits})");
    }

    [Test]
    public static void HistoryStartingWith_ReadsClockOnce()
    {
        // 点数は今の時刻で減るので、1 回の並べ替えの中で時刻を読み直すと、項目ごとに違う時刻で点数を出すことになる。
        // 今は 1 回だけ読んで全部の項目に同じ時刻を使う (同じ時刻を渡せば同じ並びになる)。
        var history = new ConversionHistory(null);
        var now = QueryTime.AddDays(-10);
        history.Clock = () => now;
        for (var i = 0; i < 300; i++)
        {
            now = QueryTime.AddDays(-(i % 30));
            history.Remember("あ" + i, "語" + i);
        }
        var reads = 0;
        history.Clock = () =>
        {
            reads++;
            return QueryTime;
        };
        var matches = history.StartingWith("あ1").ToList();
        Assert.True(matches.Count >= 100, $"項目がたくさん当たる ({matches.Count})");
        Assert.Equal(1, reads, "StartingWith は時計を 1 回だけ読む");
        history.Touch("あ1", "語1"); // 使用頻度の使い回しを捨てる (Touch も時計を読むので、数え直すのはこのあと)
        reads = 0;
        Assert.True(history.Usage().Count == 300, "使用頻度は全部の語");
        Assert.Equal(1, reads, "Usage も時計を 1 回だけ読む");
    }

    [Test]
    public static void Prediction_IndexedLookup_FasterThanFullScan()
    {
        // 5000 件のユーザー辞書・自作の専門用語集・履歴で、3 文字の読みの前方一致を、全件なめる変える前の書き方と比べる。
        // 時間は CI の機械で揺れるので、絶対の値は固定しない。変える前の 3 分の 1 以下であること (見込みは数十分の 1) だけを見る。測った値は表示する。
        var s = Build(seed: 4242, userWords: 5000, userTerms: 5000, bundledTerms: 0, historyEntries: 5000);
        var random = new Random(4243);
        var prefixes = Enumerable.Range(0, 64).Select(_ => RandomReading(random, 3, 3)).ToList();
        // 変える前の履歴は _entries をそのままなめていた。写しは一覧を毎回作るので、作るのは測る外で 1 回だけにする (変える前に有利な比べ方)。
        var stored = s.History.StoredEntries();
        var clock = s.History.Clock;
        List<(string, string)> LegacyHistory(string prefix) => stored.Where(e => e.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderByDescending(e => Math.Max(1, e.Value.Count) * Math.Pow(0.5, Math.Max(0, (clock() - e.Value.Used).TotalDays) / 30.0))
            .ThenByDescending(e => e.Value.Used).Select(e => (e.Key, e.Value.Text)).ToList();

        double Best(Action<string> action)
        {
            foreach (var prefix in prefixes) action(prefix); // 暖機
            var best = double.MaxValue;
            for (var round = 0; round < 5; round++)
            {
                var stopwatch = Stopwatch.StartNew();
                for (var repeat = 0; repeat < 20; repeat++)
                    foreach (var prefix in prefixes) action(prefix);
                best = Math.Min(best, stopwatch.Elapsed.TotalMilliseconds * 1000 / (20 * prefixes.Count));
            }
            return best; // 1 回あたりのマイクロ秒
        }
        var sink = 0;
        var legacyWords = Best(p => sink += LegacyPrediction098.UserWords(s.Dictionary, p).Count());
        var currentWords = Best(p => sink += s.Dictionary.PredictWords(p).Count);
        var legacyTerms = Best(p => sink += LegacyPrediction098.UserTerms(s.Terms, p).Count());
        var currentTerms = Best(p => sink += s.Dictionary.PredictUserTerms(p).Count());
        var legacyHistory = Best(p => sink += LegacyHistory(p).Count);
        var currentHistory = Best(p => sink += s.History.StartingWith(p).Count());
        Console.WriteLine($"        前方一致 1 回 (µs): ユーザー辞書 {legacyWords:F1} → {currentWords:F1} / 自作の専門用語集 {legacyTerms:F1} → {currentTerms:F1} / 履歴 {legacyHistory:F1} → {currentHistory:F1} (合計 {sink})");
        Assert.True(currentWords * 3 <= legacyWords, $"ユーザー辞書の前方一致が速くなる (変える前 {legacyWords:F1} µs / 今 {currentWords:F1} µs)");
        Assert.True(currentTerms * 3 <= legacyTerms, $"自作の専門用語集の前方一致が速くなる (変える前 {legacyTerms:F1} µs / 今 {currentTerms:F1} µs)");
        Assert.True(currentHistory * 3 <= legacyHistory, $"履歴の前方一致が速くなる (変える前 {legacyHistory:F1} µs / 今 {currentHistory:F1} µs)");
    }
}
