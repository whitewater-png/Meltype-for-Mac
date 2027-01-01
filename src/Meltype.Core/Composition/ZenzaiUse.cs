// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// Zenzai を今の変換に使うか (要件 195)。設定が ON でも、モデルが無い・準備中・遅くて休んでいる間は、変換エンジンは Zenzai なしで答える。
/// そのとき本体だけが「ON」のつもりで動くと、漢字の選び直し (要件 185・191) も止まり、設定が OFF の人より悪くなるので、OFF と同じに動かす。
/// 使えるかは OS 側 (Swift) が変わるたびに知らせる。知らせない OS・古い Swift では、今までどおり設定だけで決まる。プロセスの中だけの値で、ファイルには書かない。
/// </summary>
internal static class ZenzaiUse
{
    private static volatile bool s_unavailable;

    /// <summary>モデルが使えるか。知らせがあるまでは true (設定だけで決まる)。</summary>
    public static bool Available { get => !s_unavailable; set => s_unavailable = !value; }

    private static volatile bool s_light;

    /// <summary>軽いモデル (要件 201) を今の変換に使うか。設定が OFF でも、前後の文脈を見て答えるので、本体は Zenzai が ON のときと同じに動かす。知らせない OS・古い Swift では false。</summary>
    public static bool Light { get => s_light; set => s_light = value; }

    /// <summary>設定が ON でモデルも使える、または軽いモデルを使う。</summary>
    public static bool IsOn(bool setting) => s_light || (setting && !s_unavailable);
}
