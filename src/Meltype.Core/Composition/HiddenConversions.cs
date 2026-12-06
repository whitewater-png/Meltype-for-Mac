// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 変換中の Delete で候補から外した「読み → 文字」の組 (要件 072)。プロセスが動いている間だけ覚える (保存しない)。
/// 入力欄ごとの入力セッション (CompositionController) をまたいで共有する (<see cref="Shared"/>。履歴 <see cref="ConversionHistory"/> と同じく、
/// 本体が全セッションに同じインスタンスを渡す)。複数セッションから呼ばれるので、すべて lock する。
/// 外せる数には上限がある: 超えたら、最初に外したものから戻す (うっかり Delete を重ねた被害を抑える)。
/// </summary>
internal sealed class HiddenConversions
{
    public const int Capacity = 30;

    /// <summary>本体のプロセスで 1 つだけ。再起動すると空に戻る。</summary>
    public static HiddenConversions Shared { get; } = new();

    private readonly object _gate = new();
    private readonly LinkedList<(string Reading, string Text)> _order = [];
    private readonly HashSet<(string Reading, string Text)> _set = [];

    public int Count { get { lock (_gate) return _set.Count; } }

    public bool Contains(string reading, string text)
    {
        lock (_gate) return _set.Count > 0 && _set.Contains((reading, text));
    }

    public void Add(string reading, string text)
    {
        lock (_gate)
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
}
