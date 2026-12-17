// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 098 (予測の前方一致を毎キー全件なめない) より前の実装の写し。中身は変える前のコードのまま (変えない)。
/// ユーザー辞書の語・自作の専門用語集の語・変換の履歴を全件なめて StartsWith で拾い、履歴の点数は項目ごとに時計を読む。
/// 今の実装 (読みの順の索引で引く) が、これと全く同じものを同じ順に返すことを PredictionIndex098Tests が確かめる。
/// 将来、予測の並びをわざと変えるときは、このファイルではなく PredictionIndex098Tests の照合をやめるか、期待を変える。
/// </summary>
internal static class LegacyPrediction098
{
    private const int MaxPredictions = 8;

    /// <summary>CompositionController.CollectPredictions (変える前)。自作の専門用語集の語は、UserDictionary が持つ専門用語集 (userTerms) から全件なめて拾う。</summary>
    public static List<string> CollectPredictions(string reading, UserDictionary? userDictionary, TermDictionary? userTerms, ConversionHistory? conversionHistory,
        Func<string, IReadOnlyList<string>>? predictions, IReadOnlySet<string> forgotten)
    {
        var usage = conversionHistory is null ? new Dictionary<string, double>() : Usage(conversionHistory);
        double Used(string word) => usage.TryGetValue(word, out var score) ? score : 0;
        IEnumerable<string> Sources()
        {
            if (userDictionary is { } dictionary)
            {
                foreach (var word in UserWords(dictionary, reading).OrderByDescending(Used)) yield return word;
            }
            if (userDictionary is { } termSource)
            {
                foreach (var word in UserTerms(userTerms ?? TermDictionary.Empty, reading).OrderByDescending(Used)) yield return word;
                foreach (var word in termSource.PredictTerms(reading).OrderByDescending(Used)) yield return word;
            }
            if (reading.Length <= CompositionController.MaxPredictionReadingLength && predictions?.Invoke(reading) is { } engine)
            {
                foreach (var word in engine.OrderByDescending(Used).Where(w => !forgotten.Contains(w))) yield return word;
            }
            if (conversionHistory is { } history)
            {
                foreach (var (_, text) in HistoryStartingWith(history, reading).Where(e => !forgotten.Contains(e.Text))) yield return text;
            }
        }
        return Sources().Where(w => w.Length > 0 && w != reading).Distinct().Take(MaxPredictions).ToList();
    }

    /// <summary>CollectPredictions の中のユーザー辞書の語 (変える前: 全件なめる)。</summary>
    public static IEnumerable<string> UserWords(UserDictionary dictionary, string reading) =>
        dictionary.Words.Where(w => w.Reading.StartsWith(reading, StringComparison.Ordinal)).Select(w => w.Word);

    /// <summary>TermDictionary.UserStartingWith (変える前: 全件なめる)。</summary>
    public static IEnumerable<string> UserTerms(TermDictionary terms, string prefix)
    {
        if (prefix.Length == 0) yield break;
        foreach (var (reading, word) in terms.UserEntries)
        {
            if (reading.StartsWith(prefix, StringComparison.Ordinal)) yield return word;
        }
    }

    /// <summary>ConversionHistory.StartingWith (変える前: 全件なめ、項目ごとに時計を読む)。</summary>
    public static List<(string Reading, string Text)> HistoryStartingWith(ConversionHistory history, string prefix)
    {
        var entries = history.StoredEntries();
        return entries.Where(e => e.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderByDescending(e => Score(e.Value, history.Clock)).ThenByDescending(e => e.Value.Used).Select(e => (e.Key, e.Value.Text)).ToList();
    }

    /// <summary>ConversionHistory.Usage (変える前。1 分の使い回しは除く: 時計を止めて照合するので、使い回しても結果は同じ)。</summary>
    public static Dictionary<string, double> Usage(ConversionHistory history)
    {
        var usage = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (_, entry) in history.StoredEntries())
        {
            if (string.IsNullOrEmpty(entry.Text)) continue;
            var score = Score(entry, history.Clock);
            if (!usage.TryGetValue(entry.Text, out var best) || score > best) usage[entry.Text] = score;
        }
        return usage;
    }

    /// <summary>ConversionHistory.Score (変える前: 呼ぶたびに時計を読む)。</summary>
    private static double Score(ConversionHistory.Entry entry, Func<DateTime> clock)
    {
        var days = Math.Max(0, (clock() - entry.Used).TotalDays);
        return Math.Max(1, entry.Count) * Math.Pow(0.5, days / 30.0);
    }
}
