// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

// 格子状の候補 (Tab で広げた 5 列) では、矢印キーを格子の向きに動かす。
// ← → は 1 つ前後、↑ ↓ は 1 行 (5 つ) 前後。

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

internal static class GridNavigationTests
{
    private static IReadOnlyList<string> Many(string reading) =>
        reading == "かわ" ? Enumerable.Range(1, 32).Select(i => "候補" + i).ToList() : [];

    private static CompositionTests.Keyboard Grid()
    {
        var k = new CompositionTests.Keyboard(moreCandidates: Many) { TabGrid = true };
        k.Type("kawa ");
        k.Press(VirtualKeys.Tab);
        Assert.True(k.Host.View?.Grid == true, "前提: 格子");
        Assert.True(k.Host.View!.Candidates!.Count > 12, "前提: 3 行以上ある");
        return k;
    }

    private static int Index(CompositionTests.Keyboard k) => k.Host.View!.SelectedIndex;

    [Test]
    public static void Down_MovesOneRow()
    {
        var k = Grid();
        var at = Index(k);
        k.Press(VirtualKeys.Down);
        Assert.Equal(at + 5, Index(k), "↓ で 1 行下 (5 つ先)");
    }

    [Test]
    public static void Up_MovesOneRowBack()
    {
        var k = Grid();
        k.Press(VirtualKeys.Down);
        k.Press(VirtualKeys.Down);
        var at = Index(k);
        k.Press(VirtualKeys.Up);
        Assert.Equal(at - 5, Index(k), "↑ で 1 行上");
    }

    [Test]
    public static void RightAndLeft_MoveOneCell()
    {
        var k = Grid();
        var at = Index(k);
        k.Press(VirtualKeys.Right);
        Assert.Equal(at + 1, Index(k), "→ で 1 つ右");
        k.Press(VirtualKeys.Left);
        Assert.Equal(at, Index(k), "← で 1 つ左");
        Assert.True(k.Host.View!.Converting, "変換のまま");
        Assert.True(k.Host.View!.Grid == true, "格子のまま");
    }

    [Test]
    public static void Down_WrapsToTheTopOfTheSameColumn()
    {
        var k = Grid();
        var n = k.Host.View!.Candidates!.Count;
        var column = Index(k) % 5;
        for (var i = 0; i < n; i++) k.Press(VirtualKeys.Down); // 最下段を越えるまで下へ
        var at = Index(k);
        Assert.True(at >= 0 && at < n, "範囲内: " + at);
        Assert.Equal(column, at % 5, "列は保つ");
    }

    [Test]
    public static void Up_AtTheTopWrapsToTheBottomOfTheSameColumn()
    {
        var k = Grid();
        // Tab で 1 つ目 (index 1) にいる。↑ で同じ列の最下段へ。
        var column = Index(k) % 5;
        var n = k.Host.View!.Candidates!.Count;
        k.Press(VirtualKeys.Up);
        var at = Index(k);
        Assert.True(at > 5 && at < n, "最下段に回る: " + at);
        Assert.Equal(column, at % 5, "列を保つ");
        Assert.True(at + 5 >= n, "その列の最後の行");
    }

    // 格子のマスの番号 (要件 095) は Swift の格子 (GridCandidatePanel.swift) が出す。番号は Core の数字キーの選び方に合わせて
    // 「一覧の先頭から 1〜9」にしているので、その前提をここで固める (Core は変えない。今も通るはずのテスト)。

    [Test]
    public static void Digit_SelectsFromTheTopOfTheList_NotFromTheSelection()
    {
        var k = Grid();
        var list = k.Host.View!.Candidates.ToList();
        // 選択を 3 行目 (10 番目より後) へ動かしても。9 個ずつのページで数える作り (1 列の候補ウィンドウ) に変わったら、
        // 2 ページ目の 3 番目が選ばれてこのテストが落ちる (2 行目のままだと 1 ページ目なので、その変化を捕まえられない)
        k.Press(VirtualKeys.Down);
        k.Press(VirtualKeys.Down);
        Assert.True(Index(k) >= 9, "前提: 10 番目より後を選んでいる: " + Index(k));
        k.Press(0x33);
        Assert.Equal(list[2], string.Concat(k.Host.Output), "3 は一覧の先頭から 3 番目で確定する (選んでいるマスからの番号ではない)");
    }

    [Test]
    public static void Digit_SelectsInGrid_EvenWhenTypeDigitsAfterConversionIsOn()
    {
        // 格子は Tab で出る。Tab は候補を動かす操作なので、設定「変換直後の数字は入力として打つ」が ON でも、格子の中の数字は番号で選ぶ。
        // Swift の格子は番号をいつも同じ濃さで出す (番号を薄くする場面が無い)。この前提が崩れたら、番号を薄くする仕組みが要る。
        var k = new CompositionTests.Keyboard(moreCandidates: Many) { TabGrid = true, TypeDigits = true };
        k.Type("kawa ");
        k.Press(VirtualKeys.Tab);
        Assert.True(k.Host.View?.Grid == true, "前提: 格子");
        var list = k.Host.View!.Candidates.ToList();
        Assert.Equal(1, Index(k), "前提: Tab で 2 番目を選んでいる");
        k.Press(0x34);
        Assert.Equal(list[3], string.Concat(k.Host.Output), "4 は 4 番目の候補で確定する");
        Assert.Equal(list[3], k.Host.Document, "4 は文字として入らない");
    }

    [Test]
    public static void WithoutGrid_ArrowsStayAsBefore()
    {
        var k = new CompositionTests.Keyboard(moreCandidates: Many) { TabGrid = false };
        k.Type("kawa ");
        var at = Index(k);
        k.Press(VirtualKeys.Down);
        Assert.Equal(at + 1, Index(k), "格子でなければ ↓ は 1 つ次 (今までどおり)");
    }

    [Test]
    public static void Grid_RightStillMovesClauseWhenNotGrid()
    {
        var k = new CompositionTests.Keyboard { TabGrid = true };
        k.Type("tanniwotoru ");
        k.Press(VirtualKeys.Right);
        Assert.Equal(1, k.Host.View!.SelectedClause, "Tab を押すまでは → は文節移動");
    }
}
