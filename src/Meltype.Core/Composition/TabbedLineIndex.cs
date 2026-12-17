// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// タブ区切りの同梱の辞書 (書き方 [TAB] 2 列目 [TAB] 3 列目) を、読んだ文字列のまま持ち、1 列目 (書き方) の索引だけを作る (要件 116)。
/// 行を 1 つずつ文字列・リストに広げないので、常駐のメモリが少ない。2・3 列目は引いたときに初めて文字列にする (<see cref="Field"/>)。
/// 行の読み方は今までの Parse と同じ: '\n' で分け、行末の '\r' を (いくつでも) 取り、空の行・'#' で始まる行・タブが 2 つ未満の行は飛ばす。
/// 4 列目から後ろは使わない。同じ書き方の行は、ファイルの中で離れていても、ファイルの順に並べて返す。
/// 書き方の比べ方は Ordinal (大文字小文字・全角半角を区別し、正規化しない)。読んだ後は変えないので、別々のスレッドから同時に引いてよい。
/// </summary>
internal sealed class TabbedLineIndex
{
    private readonly string _text;
    // 行の頭の位置 (_text の中の文字の位置)。書き方ごとに、書き方の初出の順にまとめ、その中はファイルの順。
    private readonly int[] _lines;
    // 書き方の番号 g の行は _lines[_groupStarts[g] .. _groupStarts[g + 1]]。
    private readonly int[] _groupStarts;
    // 書き方 → 書き方の番号 (初出の順に 0, 1, 2 …)。
    private readonly SpanKeyTable _keys;

    public TabbedLineIndex(string text)
    {
        _text = text;
        _keys = new SpanKeyTable(text);
        var lineStarts = new List<int>();
        var lineGroups = new List<int>();
        var maxKeyLength = 0;
        var position = 0;
        while (true)
        {
            var newline = text.IndexOf('\n', position);
            var end = newline < 0 ? text.Length : newline;
            var line = text.AsSpan(position, end - position).TrimEnd('\r');
            if (line.Length > 0 && line[0] != '#')
            {
                var tab = line.IndexOf('\t');
                if (tab >= 0 && line[(tab + 1)..].Contains('\t'))
                {
                    if (!_keys.TryGetValue(line[..tab], out var group))
                    {
                        group = _keys.Count;
                        _keys.TryAdd(position, tab, group);
                        maxKeyLength = Math.Max(maxKeyLength, tab);
                    }
                    lineStarts.Add(position);
                    lineGroups.Add(group);
                }
            }
            if (newline < 0) break;
            position = newline + 1;
        }

        // 書き方ごとにまとめる (数え上げの並べ替え。同じ書き方の中はファイルの順のまま)。
        var groupCount = _keys.Count;
        var starts = new int[groupCount + 1];
        foreach (var group in lineGroups) starts[group + 1]++;
        for (var group = 0; group < groupCount; group++) starts[group + 1] += starts[group];
        var next = starts.AsSpan(0, groupCount).ToArray();
        var lines = new int[lineStarts.Count];
        for (var i = 0; i < lineStarts.Count; i++) lines[next[lineGroups[i]]++] = lineStarts[i];
        _lines = lines;
        _groupStarts = starts;
        MaxKeyLength = maxKeyLength;
        _keys.TrimExcess();
    }

    /// <summary>読んだ文字列 (辞書のファイルの中身そのもの)。別の索引 (<see cref="SpanKeyTable"/>) を同じ文字列の上に作るのに使う。</summary>
    public string Text => _text;

    /// <summary>書き方の数 (同じ書き方の行は 1 つと数える)。</summary>
    public int Count => _groupStarts.Length - 1;

    /// <summary>一番長い書き方の長さ (UTF-16 の文字数)。</summary>
    public int MaxKeyLength { get; }

    /// <summary>書き方 key (Ordinal で完全に一致するもの) の番号。無ければ false。</summary>
    public bool TryFind(ReadOnlySpan<char> key, out int group) => _keys.TryGetValue(key, out group);

    /// <summary>書き方の番号 group の行の頭の位置 (ファイルの順)。</summary>
    public ReadOnlySpan<int> Lines(int group) => _lines.AsSpan(_groupStarts[group], _groupStarts[group + 1] - _groupStarts[group]);

    /// <summary>書き方の番号 group の書き方の、<see cref="Text"/> の中の位置 (その書き方の最初の行の頭)。</summary>
    public int KeyStart(int group) => _lines[_groupStarts[group]];

    /// <summary>書き方の番号 group の書き方。</summary>
    public ReadOnlySpan<char> Key(int group)
    {
        var start = KeyStart(group);
        return _text.AsSpan(start, _text.AsSpan(start).IndexOf('\t'));
    }

    /// <summary>
    /// 行 (行の頭の位置 line) の index 列目 (0 から数える。1 か 2) を文字列にする。行末の '\r' は含めない。
    /// 今までの Parse の line.TrimEnd('\r').Split('\t')[index] と同じ文字列 (空なら string.Empty)。
    /// </summary>
    public string Field(int line, int index)
    {
        var rest = _text.AsSpan(line);
        var newline = rest.IndexOf('\n');
        if (newline >= 0) rest = rest[..newline];
        rest = rest.TrimEnd('\r');
        var start = line;
        for (var i = 0; i < index; i++)
        {
            var tab = rest.IndexOf('\t');
            start += tab + 1;
            rest = rest[(tab + 1)..];
        }
        var end = rest.IndexOf('\t');
        return _text.Substring(start, end >= 0 ? end : rest.Length);
    }
}

/// <summary>
/// 文字列 (辞書のファイルの中身) の中の区間をキーにする、小さい開番地法のハッシュ表 (要件 116)。キーの文字列を作らずに、区間の位置と長さだけを持つ。
/// 比べ方は Ordinal。同じキーを 2 回足すと、先に足したものが残る (Dictionary.TryAdd と同じ)。
/// 足し終わった後は変えない (読むだけなら、別々のスレッドから同時に引いてよい)。
/// </summary>
internal sealed class SpanKeyTable
{
    private readonly string _text;
    // 番地 → 項目の番号 + 1 (0 は空き)。大きさは 2 のべき乗で、埋まるのは半分まで (探すのが必ず止まる)。
    private int[] _slots = new int[16];
    private int[] _starts = new int[16];
    private int[] _lengths = new int[16];
    private int[] _hashes = new int[16];
    private int[] _values = new int[16];

    public SpanKeyTable(string text) => _text = text;

    public int Count { get; private set; }

    public bool TryGetValue(ReadOnlySpan<char> key, out int value)
    {
        var hash = string.GetHashCode(key);
        var mask = _slots.Length - 1;
        for (var slot = hash & mask; ; slot = (slot + 1) & mask)
        {
            var entry = _slots[slot] - 1;
            if (entry < 0) break;
            if (_hashes[entry] == hash && _text.AsSpan(_starts[entry], _lengths[entry]).SequenceEqual(key))
            {
                value = _values[entry];
                return true;
            }
        }
        value = -1;
        return false;
    }

    /// <summary>_text の [start, start + length) をキーに value を足す。同じキーが既にあれば何もせず false。</summary>
    public bool TryAdd(int start, int length, int value)
    {
        var key = _text.AsSpan(start, length);
        if (TryGetValue(key, out _)) return false;
        if (Count == _starts.Length)
        {
            var size = Math.Max(16, Count * 2);
            Array.Resize(ref _starts, size);
            Array.Resize(ref _lengths, size);
            Array.Resize(ref _hashes, size);
            Array.Resize(ref _values, size);
        }
        _starts[Count] = start;
        _lengths[Count] = length;
        _hashes[Count] = string.GetHashCode(key);
        _values[Count] = value;
        Count++;
        if (Count * 2 > _slots.Length)
        {
            _slots = new int[_slots.Length * 2];
            for (var entry = 0; entry < Count; entry++) Place(entry);
        }
        else
        {
            Place(Count - 1);
        }
        return true;
    }

    /// <summary>足し終わったら呼ぶ。項目の配列を数に合わせて縮める (番地の表はそのまま)。</summary>
    public void TrimExcess()
    {
        Array.Resize(ref _starts, Count);
        Array.Resize(ref _lengths, Count);
        Array.Resize(ref _hashes, Count);
        Array.Resize(ref _values, Count);
    }

    private void Place(int entry)
    {
        var mask = _slots.Length - 1;
        var slot = _hashes[entry] & mask;
        while (_slots[slot] != 0) slot = (slot + 1) & mask;
        _slots[slot] = entry + 1;
    }
}
