// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 候補の日本語の意味 (dictionaries/meanings.txt。ウィクショナリー日本語版から作った表、CC BY-SA 4.0)。
/// 変換中に候補で止まったとき、その意味を出す (箸 → 食物を…二本一組で用いられる棒)。
/// </summary>
public sealed class MeaningDictionary
{
    private readonly Dictionary<string, List<(string Reading, string Gloss)>> _entries = new(StringComparer.Ordinal);
    // 活用する語の語幹 (持つ → 持、美しい → 美し) → 書き方。持って・美しかった を引くのに使う。
    private readonly Dictionary<string, string> _stems = new(StringComparer.Ordinal);
    private int _maxLength;

    /// <summary>一度に出す意味の数。</summary>
    private const int MaxSenses = 2;

    public int Count => _entries.Count;

    // プロセスで 1 回だけ読む。IME の初期化の直後に裏のスレッドで先に読み始める (SessionWarmup、要件 112)。最初の入力欄と重なっても二重に読まない。
    private static readonly SharedLoad<MeaningDictionary> SharedInstance = new(() => Parse(Detection.DictionarySource.ReadEmbedded("meanings.txt")));

    public static MeaningDictionary Load() => SharedInstance.Value;

    /// <summary>共有の辞書を読み始めた回数 (テスト用。1 を超えないはず)。</summary>
    internal static int SharedLoadCount => SharedInstance.LoadCount;

    public static MeaningDictionary Parse(string text)
    {
        var dictionary = new MeaningDictionary();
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
            // 動詞 (う段で終わる)・い形容詞 (い で終わる) は語幹でも引けるようにする。語幹に漢字が入るものだけ。
            if (word.Length >= 2 && "うくぐすつぬぶむるい".Contains(word[^1]) && word[..^1].Any(IsKanji)) dictionary._stems.TryAdd(word[..^1], word);
        }
        return dictionary;
    }

    /// <summary>
    /// 候補 (text) の意味。reading はその文節の読み (橋 を はし と読んだのか きょう と読んだのかで意味を選ぶ)。
    /// 候補の先頭から一番長く一致する語を引き、残りはひらがな (助詞・送り仮名) だけのときに返す。無ければ null。
    /// </summary>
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

    /// <summary>書き方 (text) の読み。読みの付いた行のうち最初のもの (確定後の再変換で読みに戻すのに使う)。無ければ null。</summary>
    public string? ReadingOf(string text) =>
        _entries.TryGetValue(text, out var senses) ? senses.Select(s => s.Reading).FirstOrDefault(r => r.Length > 0) : null;

    /// <summary>読みの印の付いた意味 (（はし）…) は、読みが合うものを先に。合うものが無ければ印の無いもの、それも無ければ全部。</summary>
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
