// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 178: 自前の候補一覧をホイールで回したら、↓ などで候補を動かしたのと同じに数える。
/// 「変換直後の数字は入力として打つ」が ON でも、回した後の数字キーは、見えている番号の候補を選ぶ。
/// </summary>
internal static class WheelDigits178Tests
{
    private static CompositionTests.Keyboard List(bool typeDigits, bool grid = false)
    {
        var k = new CompositionTests.Keyboard(moreCandidates: reading => reading == "かわ" ? Enumerable.Range(1, 32).Select(i => "候補" + i).ToList() : [])
        {
            TypeDigits = typeDigits, TabGrid = grid,
        };
        k.Type("kawa ");
        Assert.True(k.Host.View is { Converting: true, Candidates.Count: > 12 }, "前提: 変換の一覧が出ている");
        return k;
    }

    [Test]
    public static void AfterWheel_DigitPicksTheVisibleRow_WhateverTheSetting()
    {
        foreach (var typeDigits in new[] { false, true })
        {
            foreach (var (top, digit) in new[] { (3, 1), (3, 4), (20, 9), (0, 3) })
            {
                var k = List(typeDigits);
                var list = k.Host.View!.Candidates.ToList();
                if (top == 0) k.Controller.ScrollCandidateList(5);   // 下へ回してから先頭へ戻す
                k.Controller.ScrollCandidateList(top);
                k.Press(0x30 + digit);
                Assert.Equal(list[top + digit - 1], string.Concat(k.Host.Output), $"1 行目 {top}、番号 {digit}、設定 {typeDigits}");
                Assert.True(k.Host.View?.Converting != true, "確定して変換は終わる");
            }
        }
    }

    [Test]
    public static void WithoutWheel_DigitStillFollowsTheSetting()
    {
        var k = List(typeDigits: true);
        var first = k.Host.View!.Candidates[k.Host.View!.SelectedIndex];
        k.Press(0x33);
        Assert.Equal(first, string.Concat(k.Host.Output), "回していなければ、今の候補で確定する");
        Assert.Equal("3", k.Host.View?.Text, "3 は入力になる");
    }

    [Test]
    public static void Wheel_DoesNotCarryOverToTheNextConversion()
    {
        var k = List(typeDigits: true);
        k.Controller.ScrollCandidateList(4);
        k.Press(VirtualKeys.Return);
        k.Host.Output.Clear();
        k.Type("kawa ");
        var first = k.Host.View!.Candidates[k.Host.View!.SelectedIndex];
        k.Press(0x32);
        Assert.Equal(first, string.Concat(k.Host.Output), "次の変換の直後の数字は、設定どおり入力");
        Assert.Equal("2", k.Host.View?.Text);
    }

    [Test]
    public static void Wheel_BeforeConverting_DoesNotCarryOver()
    {
        var k = new CompositionTests.Keyboard { TypeDigits = true };
        k.Controller.ScrollCandidateList(4);
        k.Type("gomi");
        k.Controller.ScrollCandidateList(4);
        k.Type(" ");
        var first = k.Host.View!.Candidates[k.Host.View!.SelectedIndex];
        k.Press(0x32);
        Assert.Equal(first, string.Concat(k.Host.Output), "変換を始める前の知らせは残らない");
    }

    [Test]
    public static void Session_PassesTheWheelToTheController()
    {
        // Mac の入口 (meltype_scroll_candidate_list) と同じ道
        var options = new CompositionOptions { TypeDigitsAfterConversion = () => true };
        var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), options, () => new Settings());
        foreach (var c in "gomi") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
        var view = session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false).View!;
        session.ScrollCandidateList(1);
        var picked = session.HandleKey(0x31, '1', false, false, false, false);
        Assert.Equal(view.Candidates[1], picked.Commits.Single().Text);
    }
}
