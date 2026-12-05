// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 変換中の Delete で候補から外した「読み → 文字」の組 (要件 072)。IME の起動中だけ覚える (保存しない)。
/// 外せる数には上限がある: 超えたら、最初に外したものから戻す (うっかり Delete を重ねた被害を抑える)。
/// </summary>
internal sealed class HiddenConversions
{
    public const int Capacity = 30;

    private readonly LinkedList<(string Reading, string Text)> _order = [];
    private readonly HashSet<(string Reading, string Text)> _set = [];

    public int Count => _set.Count;

    public bool Contains(string reading, string text) => _set.Count > 0 && _set.Contains((reading, text));

    public IEnumerable<(string Reading, string Text)> Items => _order;

    public void Add(string reading, string text)
    {
        if (!_set.Add((reading, text))) return;
        _order.AddLast((reading, text));
        while (_order.Count > Capacity)
        {
            _set.Remove(_order.First!.Value);
            _order.RemoveFirst();
        }
    }
}
