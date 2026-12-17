// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

// 要件 119: 縦の候補一覧 (Mac の IMKCandidates) を PageDown・矢印で動かすと、一覧がずれて見えている行に 1〜9 が振り直される。
// 数字キーは「いま見えている 1 行目 + n - 1」番目で確定する。見えている 1 行目は Swift が SetCandidateListTop で知らせる。
// 格子 (Tab) の番号は先頭の 9 マスに固定なので、知らせた値を使わない (GridNavigationTests と同じ数え方のまま)。

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

internal static class CandidateListTop119Tests
{
    private static IReadOnlyList<string> Many(string reading) =>
        reading == "かわ" ? Enumerable.Range(1, 32).Select(i => "候補" + i).ToList() : [];

    /// <summary>`kawa` Space で縦の一覧を出す (格子にしない)。</summary>
    private static CompositionTests.Keyboard List(bool typeDigits = false)
    {
        var k = new CompositionTests.Keyboard(moreCandidates: Many) { TypeDigits = typeDigits };
        k.Type("kawa ");
        Assert.True(k.Host.View?.Converting == true, "前提: 変換中");
        Assert.True(k.Host.View?.Grid != true, "前提: 格子ではない");
        return k;
    }

    private static List<string> Expanded(CompositionTests.Keyboard k)
    {
        // 数字キーの前に一覧を全部出す (PageDown は一覧を広げてから動かす)
        k.Press(VirtualKeys.Next);
        var list = k.Host.View!.Candidates.ToList();
        Assert.True(list.Count > 12, "前提: 10 個より多い候補がある: " + list.Count);
        Assert.Equal(9, k.Host.View!.SelectedIndex, "前提: PageDown で 10 番目 (位置 9)");
        return list;
    }

    [Test]
    public static void Req119_DigitAfterScroll_PicksTheVisibleRow()
    {
        // 実機: PageDown で 10 番目へ動くと、一覧は 1 行下へずれて 2〜10 番目が見える (見えている 1 行目は位置 1)。
        // 画面の 4 番は位置 4 の候補。今までは位置 3 (先頭から 4 番目) で確定していた。
        var k = List();
        var list = Expanded(k);
        k.Controller.SetCandidateListTop(1);
        k.Press(0x34);
        Assert.Equal(list[4], string.Concat(k.Host.Output), "4 は見えている 1 行目 (位置 1) から 4 番目 = 位置 4");
        Assert.True(k.Host.View?.Converting != true, "確定して変換は終わる");
    }

    [Test]
    public static void Req119_DigitWithTopZero_IsUnchanged()
    {
        // 一覧を動かしていないとき (既定の 0) は今までどおり、先頭から n 番目
        var k = List();
        var list = Expanded(k);
        k.Press(0x33);
        Assert.Equal(list[2], string.Concat(k.Host.Output), "知らせが無ければ 3 は先頭から 3 番目");
    }

    [Test]
    public static void Req119_Grid_IgnoresTheListTop()
    {
        // 格子の番号は先頭の 9 マスに固定。縦の一覧で知らせた値が残っていても使わない
        var k = new CompositionTests.Keyboard(moreCandidates: Many) { TabGrid = true };
        k.Type("kawa ");
        k.Press(VirtualKeys.Tab);
        Assert.True(k.Host.View?.Grid == true, "前提: 格子");
        var list = k.Host.View!.Candidates.ToList();
        k.Controller.SetCandidateListTop(5);
        k.Press(VirtualKeys.Down);
        k.Press(VirtualKeys.Down);
        k.Press(0x33);
        Assert.Equal(list[2], string.Concat(k.Host.Output), "格子の 3 は先頭から 3 番目のまま");
    }

    [Test]
    public static void Req119_DigitBeyondTheList_OnlyConsumesTheKey()
    {
        // 見えている 1 行目 + n が候補の数を超えたら、今の範囲外の番号と同じく、キーだけ消費して何もしない
        var k = List();
        var list = Expanded(k);
        k.Controller.SetCandidateListTop(list.Count - 2);
        k.Press(0x35);
        Assert.Equal("", string.Concat(k.Host.Output), "範囲外の番号では確定しない");
        Assert.True(k.Host.View?.Converting == true, "変換のまま");
        k.Press(0x32);
        Assert.Equal(list[^1], string.Concat(k.Host.Output), "範囲内の 2 は最後の候補");
    }

    [Test]
    public static void Req119_NegativeTop_IsTreatedAsZero()
    {
        var k = List();
        var list = Expanded(k);
        k.Controller.SetCandidateListTop(-3);
        k.Press(0x31);
        Assert.Equal(list[0], string.Concat(k.Host.Output), "負の値は 0 (先頭) として数える");
    }

    [Test]
    public static void Req119_ListTop_ResetsWhenNextConversionStarts()
    {
        // 確定して次の変換を始めたら先頭から (Swift は一覧を読み直すたびに 0 を知らせるが、本体だけでも残さない)
        var k = List();
        Expanded(k);
        k.Controller.SetCandidateListTop(4);
        k.Press(VirtualKeys.Return);
        k.Host.Output.Clear();
        k.Type("kawa ");
        var list = Expanded(k);
        k.Press(0x31);
        Assert.Equal(list[0], string.Concat(k.Host.Output), "前の変換の値は持ち越さない");
    }

    [Test]
    public static void Req119_TypeDigitsAfterConversion_StillTypesBeforeMoving()
    {
        // 設定「変換直後の数字は入力として打つ」ON: 動かす前の数字は今までどおり文字になる (知らせた値は関係ない)
        var k = List(typeDigits: true);
        var first = k.Host.View!.Candidates[k.Host.View!.SelectedIndex];
        k.Controller.SetCandidateListTop(1);
        k.Press(0x33);
        // 今の候補で確定して、3 は新しい入力として変換ボックスに入る (候補を番号で選んで確定しない)
        Assert.Equal(first, string.Concat(k.Host.Output), "今の候補で確定する (番号では選ばない)");
        Assert.Equal("3", k.Host.View?.Text, "3 は文字として入力になる");
    }

    [Test]
    public static void Req119_Session_PassesTheListTopToTheController()
    {
        // Mac の入口 (meltype_set_candidate_list_top) と同じ道: MeltypeSession.SetCandidateListTop
        var withTop = Converted();
        var plain = Converted();
        var candidates = plain.View!.Candidates.ToList();
        Assert.True(candidates.Count >= 3, "前提: 候補が 3 つ以上: " + candidates.Count);
        withTop.Session.SetCandidateListTop(1);
        var picked = withTop.Session.HandleKey(0x31, '1', false, false, false, false);
        Assert.True(picked.Commits.Any(c => c.Text == candidates[1]), "見えている 1 行目が位置 1 なら 1 は位置 1 の候補: " + string.Join(",", picked.Commits.Select(c => c.Text)));
        var first = plain.Session.HandleKey(0x31, '1', false, false, false, false);
        Assert.True(first.Commits.Any(c => c.Text == candidates[0]), "知らせなければ 1 は先頭の候補");
    }

    private static (MeltypeSession Session, CompositionView? View) Converted()
    {
        var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions(), () => new Settings());
        foreach (var c in "kawa") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
        var space = session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
        // 一覧を広げる (PageDown のあと PageUp で先頭へ戻す)
        session.HandleKey(VirtualKeys.Next, null, false, false, false, false);
        var view = session.HandleKey(VirtualKeys.Prior, null, false, false, false, false).View ?? space.View;
        Assert.True(view?.Converting == true, "前提: 変換中");
        return (session, view);
    }
}
