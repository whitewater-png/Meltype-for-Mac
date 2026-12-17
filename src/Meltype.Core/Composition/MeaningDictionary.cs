// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 候補の日本語の意味 (dictionaries/meanings.txt。ウィクショナリー日本語版から作った表、CC BY-SA 4.0)。
/// 変換中に候補で止まったとき、その意味を出す (箸 → 食物を…二本一組で用いられる棒)。
/// </summary>
public sealed class MeaningDictionary
{
    // 読んだ文字列のまま持ち、書き方の索引だけを作る (要件 116。行ごとの文字列・リストに広げない)。意味は引いたときに文字列にする。
    private readonly TabbedLineIndex _index;
    // 活用する語の語幹 (持つ → 持、美しい → 美し) → 書き方の番号。持って・美しかった を引くのに使う。キーは書き方の頭の部分 (文字列を作らない)。
    private readonly SpanKeyTable _stems;

    /// <summary>一度に出す意味の数。</summary>
    private const int MaxSenses = 2;

    public int Count => _index.Count;

    // プロセスで 1 回だけ読む。IME の初期化の直後に裏のスレッドで先に読み始める (SessionWarmup、要件 112)。最初の入力欄と重なっても二重に読まない。
    private static readonly SharedLoad<MeaningDictionary> SharedInstance = new(() => Parse(Detection.DictionarySource.ReadEmbedded("meanings.txt")));

    public static MeaningDictionary Load() => SharedInstance.Value;

    /// <summary>共有の辞書を読み始めた回数 (テスト用。1 を超えないはず)。</summary>
    internal static int SharedLoadCount => SharedInstance.LoadCount;

    /// <summary>空の辞書 (今までの既定のコンストラクターと同じ)。</summary>
    public MeaningDictionary() : this("") { }

    private MeaningDictionary(string text)
    {
        _index = new TabbedLineIndex(text);
        _stems = new SpanKeyTable(_index.Text);
        // 動詞 (う段で終わる)・い形容詞 (い で終わる) は語幹でも引けるようにする。語幹に漢字が入るものだけ。
        // 同じ語幹の語が複数あれば、ファイルで先に出た語 (今までの TryAdd と同じ。書き方の番号は初出の順)。
        for (var group = 0; group < _index.Count; group++)
        {
            var word = _index.Key(group);
            if (word.Length >= 2 && "うくぐすつぬぶむるい".Contains(word[^1]) && ContainsKanji(word[..^1])) _stems.TryAdd(_index.KeyStart(group), word.Length - 1, group);
        }
        _stems.TrimExcess();
    }

    /// <summary>辞書の中身 (書き方 [TAB] 読み [TAB] 意味 の行) を読む。text はそのまま持つ (行ごとに文字列に広げない)。</summary>
    public static MeaningDictionary Parse(string text) => new(text);

    /// <summary>
    /// 候補 (text) の意味。reading はその文節の読み (橋 を はし と読んだのか きょう と読んだのかで意味を選ぶ)。
    /// 候補の先頭から一番長く一致する語を引き、残りはひらがな (助詞・送り仮名) だけのときに返す。無ければ null。
    /// </summary>
    public string? Lookup(string text, string? reading)
    {
        if (!HasKanjiOrKatakana(text, 0)) return null;
        var span = text.AsSpan();
        for (var length = Math.Min(_index.MaxKeyLength, text.Length); length >= 1; length--)
        {
            var head = span[..length];
            if (!_index.TryFind(head, out var group) && !_stems.TryGetValue(head, out group)) continue;
            if (HasKanjiOrKatakana(text, length)) return null;
            return Format(Choose(Senses(group), reading));
        }
        return null;
    }

    /// <summary>書き方の番号 group の行 (読み・意味) を、ファイルの順に文字列にする。</summary>
    private List<(string Reading, string Gloss)> Senses(int group)
    {
        var lines = _index.Lines(group);
        var senses = new List<(string Reading, string Gloss)>(lines.Length);
        foreach (var line in lines) senses.Add((_index.Field(line, 1), _index.Field(line, 2)));
        return senses;
    }

    private static bool ContainsKanji(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (IsKanji(c)) return true;
        return false;
    }

    private static bool HasKanjiOrKatakana(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
            if (IsKanji(text[i]) || IsKatakana(text[i])) return true;
        return false;
    }

    /// <summary>書き方 (text) の読み。読みの付いた行のうち最初のもの (確定後の再変換で読みに戻すのに使う)。無ければ null。</summary>
    public string? ReadingOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!_index.TryFind(text, out var group)) return null;
        foreach (var line in _index.Lines(group))
        {
            var reading = _index.Field(line, 1);
            if (reading.Length > 0) return reading;
        }
        return null;
    }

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
