// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 177: 「変換直後の数字は入力として打つ」が ON でも、再変換 (選んだ文字の Shift+Space・確定した直後の F6) では、最初から数字キーで候補を選べる。
/// 普通の変換の直後の数字は、設定どおり入力になる (hyou Space 3 → 表3)。
/// </summary>
internal static class ReconvertDigits177Tests
{
    private static MeltypeSession Create(bool typeDigits) =>
        new(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions { TypeDigitsAfterConversion = () => typeDigits }, () => new Settings());

    private static void Type(MeltypeSession session, string letters)
    {
        foreach (var c in letters) session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
    }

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
            Type(session, "orange");
            Assert.Equal("orange", Press(session, VirtualKeys.Return).Commits.Single().Text, "前提: 英字で確定");
            var opened = session.HandleKey(VirtualKeys.F6, null, false, false, false, false, "orange");
            Assert.True(opened.View is { Candidates.Count: > 1 }, "F6 で変換の一覧が開く");
            var second = opened.View!.Candidates[1];
            var pick = Press(session, 0x32);
            Assert.True(pick.Consumed, $"数字はアプリに渡さない。設定 {typeDigits}");
            Assert.Equal(second, pick.Commits.Single().Text, $"2 番目の候補で確定する。設定 {typeDigits}");
        }
    }

    /// <summary>英語で確定して空白を入れた直後の、2 回目の Space (DoubleSpaceToJapanese) で開いた一覧も、最初から番号。</summary>
    [Test]
    public static void DoubleSpace_DigitPicksCandidate_WhateverTheSetting()
    {
        foreach (var typeDigits in new[] { false, true })
        {
            var options = new CompositionOptions { TypeDigitsAfterConversion = () => typeDigits, DoubleSpaceToJapanese = () => true, Languages = new LanguageMemory(null) };
            var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), options, () => new Settings());
            Type(session, "orange");
            Assert.Equal("orange ", string.Concat(Press(session, VirtualKeys.Space).Commits.Select(c => c.Text)), "前提: 英字と空白で確定");
            var opened = session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false, "orange ");
            Assert.True(opened.View is { Candidates.Count: > 1 }, "2 回目の Space で変換の一覧が開く");
            Assert.Equal(opened.View!.Candidates[1], Press(session, 0x32).Commits.Single().Text.TrimEnd(), $"設定 {typeDigits}");
        }
    }

    /// <summary>再変換のあとに読みを打ち足して変換した直後の数字は、ふつうの変換と同じで、設定が ON なら入力になる (再変換の印が残って番号にならない)。</summary>
    [Test]
    public static void TypingAfterReconversion_DigitFollowsTheSettingAgain()
    {
        foreach (var how in new[] { "BackSpace", "Esc", "続けて打つ", "F6 と BackSpace", "F6 と続けて打つ" })
        {
            var options = new CompositionOptions { TypeDigitsAfterConversion = () => true, ContinueAfterConversion = () => how.EndsWith("続けて打つ", StringComparison.Ordinal), Languages = new LanguageMemory(null) };
            var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), options, () => new Settings());
            if (how.StartsWith("F6", StringComparison.Ordinal))
            {
                Type(session, "orange");
                Press(session, VirtualKeys.Return);
                Assert.True(session.HandleKey(VirtualKeys.F6, null, false, false, false, false, "orange").View is not null, "前提: F6 で開く");
            }
            else Assert.True(session.Reconvert("きょう").View is not null, "前提: 再変換で開く");
            if (how.EndsWith("BackSpace", StringComparison.Ordinal)) Press(session, VirtualKeys.Back);
            if (how == "Esc") Press(session, VirtualKeys.Escape);
            Type(session, "zu");
            Assert.True(Press(session, VirtualKeys.Space).View is { Candidates.Count: > 1 }, "前提: 変換の一覧が開く: " + how);
            var digit = session.HandleKey(0x32, '2', false, false, false, false);
            var text = string.Concat(digit.Commits.Select(c => c.Text)) + digit.View?.Text;
            Assert.True(text.Contains('ず') && !text.Contains('ズ'), $"2 番目の候補 (ズ) を選ばない: {how} → {text}");
        }
    }

    [Test]
    public static void OrdinaryConversion_DigitStillFollowsTheSetting()
    {
        foreach (var (typeDigits, consumed) in new[] { (false, true), (true, false) })
        {
            var session = Create(typeDigits);
            Type(session, "gomi");
            Press(session, VirtualKeys.Space);
            var first = Press(session, 0x32);
            Assert.Equal(consumed ? "ゴミ" : "ごみ", first.Commits.First().Text, $"設定 {typeDigits}");
        }
    }
}
