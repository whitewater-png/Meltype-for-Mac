// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 177: 「変換直後の数字は入力として打つ」が ON でも、再変換 (選んだ文字の Shift+Space・確定した直後の F6) では、最初から数字キーで候補を選べる。
/// 普通の変換の直後の数字は、設定どおり入力になる (zu Space 1 → 図1)。
/// </summary>
internal static class ReconvertDigits177Tests
{
    private static MeltypeSession Create(bool typeDigits) =>
        new(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions { TypeDigitsAfterConversion = () => typeDigits }, () => new Settings());

    private static SessionResult Press(MeltypeSession session, int vk) => session.HandleKey(vk, null, false, false, false, false);

    [Test]
    public static void Selection_DigitPicksCandidate_WhateverTheSetting()
    {
        foreach (var typeDigits in new[] { false, true })
        {
            foreach (var (selected, digit, expected) in new[] { ("ごみ", 0x32, "ゴミ"), ("きょう", 0x33, "キョウ"), ("きょう", 0x31, "今日") })
            {
                var session = Create(typeDigits);
                var opened = session.Reconvert(selected);
                Assert.Equal(expected, opened.View!.Candidates[digit - 0x31], $"{selected}: 見えている番号の候補");
                var pick = Press(session, digit);
                Assert.True(pick.Consumed, $"数字はアプリに渡さない: {selected}, 設定 {typeDigits}");
                Assert.Equal(expected, pick.Commits.Single().Text, $"{selected}, 設定 {typeDigits}");
                Assert.True(!session.IsComposing, "確定したら閉じる");
            }
        }
    }

    [Test]
    public static void ToggleLastWordWithF6_DigitPicksCandidate_WhateverTheSetting()
    {
        foreach (var typeDigits in new[] { false, true })
        {
            var options = new CompositionOptions { TypeDigitsAfterConversion = () => typeDigits, Languages = new LanguageMemory(null) };
            var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), options, () => new Settings());
            foreach (var c in "orange") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
            Assert.Equal("orange", Press(session, VirtualKeys.Return).Commits.Single().Text, "前提: 英字で確定");
            var opened = session.HandleKey(VirtualKeys.F6, null, false, false, false, false, "orange");
            Assert.True(opened.View is { Candidates.Count: > 1 }, "F6 で変換の一覧が開く");
            var second = opened.View!.Candidates[1];
            var pick = Press(session, 0x32);
            Assert.True(pick.Consumed, $"数字はアプリに渡さない。設定 {typeDigits}");
            Assert.Equal(second, pick.Commits.Single().Text, $"2 番目の候補で確定する。設定 {typeDigits}");
        }
    }

    [Test]
    public static void OrdinaryConversion_DigitStillFollowsTheSetting()
    {
        foreach (var (typeDigits, consumed) in new[] { (false, true), (true, false) })
        {
            var session = Create(typeDigits);
            foreach (var c in "gomi") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
            Press(session, VirtualKeys.Space);
            var first = Press(session, 0x32);
            Assert.Equal(consumed ? "ゴミ" : "ごみ", first.Commits.First().Text, $"設定 {typeDigits}");
        }
    }
}
