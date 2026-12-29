// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 入力メニューの「学習を一時停止」(要件 164)。すべての入力欄で共通で、プロセスが動いている間だけ覚える。
/// ファイルには書かない: 止めたことを忘れたまま、ずっと学習しない状態にならないよう、IME を起動し直すと必ず解除される。
/// </summary>
public static class LearningPause
{
    private static volatile bool s_on;

    public static bool IsOn { get => s_on; set => s_on = value; }
}
