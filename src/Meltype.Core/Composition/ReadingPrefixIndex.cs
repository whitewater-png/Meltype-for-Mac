// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 読みの前方一致を、全件をなめずに引くための索引 (要件 098)。読みを序数 (UTF-16 の並び) の昇順に並べ、二分探索で一致の先頭を見つける。
/// 返すのは、一致した項目の「元の位置」(作るときに渡した並びの番号) を小さい順に並べたもの。呼び出し側はその順に元の項目を取り出すので、
/// 全件を先頭から見て StartsWith で拾っていた今までの書き方と、同じものが同じ順に出る。
/// 作ったあとは変えない (中身が変わったら、持ち主が作り直して参照ごと入れ替える)。読むだけなのでロックは要らない。
/// </summary>
internal sealed class ReadingPrefixIndex
{
    // 読みの昇順。同じ読みどうしの順は決めない (返す前に元の位置で並べ直すので、結果には関係しない)。
    private readonly string[] _readings;
    // _readings[i] の元の位置。
    private readonly int[] _positions;

    /// <param name="readings">元の並びの読み。i 番目の読みの位置が i になる。</param>
    public ReadingPrefixIndex(IEnumerable<string> readings)
    {
        _readings = [.. readings];
        _positions = new int[_readings.Length];
        for (var i = 0; i < _positions.Length; i++) _positions[i] = i;
        // StartsWith (StringComparison.Ordinal) と同じ序数で並べる (前方一致する読みが、並べた配列の中で切れ目なく続くため)。
        Array.Sort(_readings, _positions, StringComparer.Ordinal);
    }

    public int Count => _readings.Length;

    /// <summary>読みが prefix で始まる項目の元の位置 (小さい順)。prefix が空なら全部。</summary>
    public List<int> Positions(string prefix)
    {
        // prefix 以上の最初の読み (prefix で始まる読みは、ここから切れ目なく続く)
        var low = 0;
        var high = _readings.Length;
        while (low < high)
        {
            var mid = (low + high) >>> 1;
            if (string.CompareOrdinal(_readings[mid], prefix) < 0) low = mid + 1;
            else high = mid;
        }
        var positions = new List<int>();
        for (var i = low; i < _readings.Length && _readings[i].StartsWith(prefix, StringComparison.Ordinal); i++) positions.Add(_positions[i]);
        // 元の並び (ファイルの順・覚えた順) に戻す。位置は重ならないので、安定でない並べ替えでも順は 1 つに決まる。
        positions.Sort();
        return positions;
    }
}
