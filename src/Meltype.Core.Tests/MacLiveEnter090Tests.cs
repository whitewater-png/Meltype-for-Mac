// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 090: Mac 実機で 053 (#30b0e8)・056 (anm)・079 (\sin) が期待どおりにならない 3 件のテスト。
/// 文書: docs/requirements/090-mac-live-enter-fixes.md
/// </summary>
internal static class MacLiveEnter090Tests
{
    /// <summary>macOS の NSSpellChecker が nm・np を英単語と返す挙動を再現するチェッカー。</summary>
    private sealed class MacSpellCheckerStub : IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string word) =>
            word is "nm" or "np" || BuiltInWordChecker.Shared.IsWord(word);
    }

    private static string TypeWithMacSpellChecker(string keys, bool live)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = new MacSpellCheckerStub();
        try
        {
            var k = new CompositionTests.Keyboard(live: live);
            k.Type(keys);
            return k.Host.Document;
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    [Test]
    public static void Req090_TwoLetterSpellCheckerWordAfterJapanese_StaysJapanese()
    {
        foreach (var live in new[] { false, true })
        {
            var mode = live ? "live=ON" : "live=OFF";
            Assert.Equal("あんm", TypeWithMacSpellChecker("anm\n", live), $"anm ({mode})");
            Assert.Equal("さんm", TypeWithMacSpellChecker("sanm\n", live), $"sanm ({mode})");
            Assert.Equal("あんp", TypeWithMacSpellChecker("anp\n", live), $"anp ({mode})");
            Assert.Equal("ごはんm", TypeWithMacSpellChecker("gohanm\n", live), $"gohanm ({mode})");
            // 守り: 同梱辞書にある 2 文字の読めない英単語 (pc) は日本語の後ろでも今までどおり英語
            Assert.Equal(live ? "今日はpc" : "きょうはpc", TypeWithMacSpellChecker("kyouhapc\n", live), $"kyouhapc ({mode})");
        }
    }

    private static MeltypeSession CreateSession(bool live = true) =>
        new(CompositionTests.Detector, new CompositionTests.FakeConverter(),
            new CompositionOptions { LiveConversion = () => live },
            () => new Settings { LiveConversion = live });

    private static List<SessionResult> TypeKeys(MeltypeSession session, string text, bool altOnBackslash = false, string? before = null)
    {
        var results = new List<SessionResult>();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var vk = c switch
            {
                ' ' => VirtualKeys.Space,
                '\n' => VirtualKeys.Return,
                '\b' => VirtualKeys.Back,
                '#' => 0x33,
                '\\' => 0x07,
                _ when char.IsAsciiLetter(c) => char.ToUpperInvariant(c),
                _ when char.IsAsciiDigit(c) => c,
                _ => 0x07,
            };
            char? ch = c is ' ' or '\n' or '\b' ? null : c;
            var shift = c == '#' || char.IsAsciiLetterUpper(c);
            var alt = altOnBackslash && c == '\\';
            results.Add(session.HandleKey(vk, ch, shift, false, alt, false, i == 0 ? before : null));
        }
        return results;
    }

    [Test]
    public static void Req090_OptionBackslash_ComposesLatexCommand()
    {
        // JIS キーボードで \ を打つときは Option + ¥ (alt = true, ch = '\\')
        var session = CreateSession(live: true);
        var typed = TypeKeys(session, @"\sin", altOnBackslash: true, before: "");
        Assert.True(typed[0].Consumed, @"Option+¥ (\) は変換ボックスに入る");
        Assert.Equal(@"\sin", typed[^1].View?.Text, @"\sin の表示");
        var enter = TypeKeys(session, "\n")[0];
        Assert.Equal(@"\sin", enter.Commits.Single().Text, @"\sin の確定");

        // 変換ボックスの途中で Option+¥ (\) を打っても確定せず同じ変換ボックスで続く
        var mid = CreateSession(live: true);
        var midTyped = TypeKeys(mid, @"kansuu\sin", altOnBackslash: true, before: "");
        Assert.True(midTyped.All(r => r.Consumed && r.Commits.Count == 0), @"途中の Option+¥ (\) で確定しない");
        Assert.Equal(@"かんすう\sin", midTyped[^1].View?.Text, @"kansuu\sin の表示");
        var midEnter = TypeKeys(mid, "\n")[0];
        Assert.Equal(@"かんすう\sin", midEnter.Commits.Single().Text, @"kansuu\sin の確定");

        // 守り: Option + 非 ASCII 文字 (Option+a = å) や Option + 数字は今までどおりショートカットとして素通し・確定
        var guard = CreateSession(live: true);
        var optA = guard.HandleKey('A', 'å', false, false, true, false, "");
        Assert.True(!optA.Consumed, "変換ボックスが空のときの Option+a は素通し");
        var optDigit = guard.HandleKey('1', '1', false, false, true, false, "");
        Assert.True(!optDigit.Consumed, "変換ボックスが空のときの Option+1 は素通し");
        TypeKeys(guard, "kyou", before: "");
        var optAWhileComposing = guard.HandleKey('A', 'å', false, false, true, false);
        Assert.True(!optAWhileComposing.Consumed, "変換中の Option+a は確定して素通し");
        Assert.Equal("きょう", optAWhileComposing.Commits.Single().Text);
    }

    [Test]
    public static void Req090_SelectAllDeleteAfterCommit_AllowsHexColorImmediately()
    {
        foreach (var live in new[] { false, true })
        {
            var mode = live ? "live=ON" : "live=OFF";
            var session = CreateSession(live: live);
            // 1 回何か確定する (OwnCommitTrustMs = 1.5 秒以内)
            TypeKeys(session, "anb\n", before: "");
            // Cmd+A → BackSpace で全消し
            var cmdA = session.HandleKey('A', 'a', false, false, false, true, "あんb");
            Assert.True(!cmdA.Consumed, "Cmd+A はアプリに渡す");
            var bs = session.HandleKey(VirtualKeys.Back, null, false, false, false, false, "あんb");
            Assert.True(!bs.Consumed, "BackSpace はアプリに渡す");
            // すぐ (待機なし) に空の入力欄 (before: "") で #30b0e8 を打つ
            var typed = TypeKeys(session, "#30b0e8", before: "");
            Assert.Equal("#30b0e8", typed[^1].View?.Text, $"Cmd+A+BS 直後の #30b0e8 表示 ({mode})");
            var enter = TypeKeys(session, "\n")[0];
            Assert.Equal("#30b0e8", enter.Commits.Single().Text, $"Cmd+A+BS 直後の #30b0e8 確定 ({mode})");
        }

        // BackSpace のみで本文を消した直後も、macOS の空欄のように before: null が返る場合を含め #30b0e8 を守る
        var bsOnly = CreateSession(live: true);
        TypeKeys(bsOnly, "a\n", before: "");
        bsOnly.HandleKey(VirtualKeys.Back, null, false, false, false, false, "あ");
        var bsTyped = TypeKeys(bsOnly, "#30b0e8", before: null);
        Assert.Equal("#30b0e8", bsTyped[^1].View?.Text, "BS 直後 (before: null) の #30b0e8 表示");
        Assert.Equal("#30b0e8", TypeKeys(bsOnly, "\n")[0].Commits.Single().Text, "BS 直後 (before: null) の #30b0e8 確定");

        // マウスクリック (ForgetLastCommit) で別の空の入力欄に移った直後も、before: null でも #30b0e8 を守る
        var click = CreateSession(live: true);
        TypeKeys(click, "anb\n", before: "");
        click.ForgetLastCommit();
        var clickTyped = TypeKeys(click, "#30b0e8", before: null);
        Assert.Equal("#30b0e8", clickTyped[^1].View?.Text, "クリック直後 (before: null) の #30b0e8 表示");
        Assert.Equal("#30b0e8", TypeKeys(click, "\n")[0].Commits.Single().Text, "クリック直後 (before: null) の #30b0e8 確定");

        // 英語を Space 確定 ("hello ") した直後の Cmd+A → BackSpace でも、before: null で #30b0e8 を守る
        var spaceThenSelectAll = CreateSession(live: true);
        TypeKeys(spaceThenSelectAll, "hello ", before: "");
        spaceThenSelectAll.HandleKey('A', 'a', false, false, false, true, "hello ");
        spaceThenSelectAll.HandleKey(VirtualKeys.Back, null, false, false, false, false, "hello ");
        var afterSpaceTyped = TypeKeys(spaceThenSelectAll, "#30b0e8", before: null);
        Assert.Equal("#30b0e8", afterSpaceTyped[^1].View?.Text, "Space 確定後の Cmd+A+BS 直後の #30b0e8 表示");
        Assert.Equal("#30b0e8", TypeKeys(spaceThenSelectAll, "\n")[0].Commits.Single().Text, "Space 確定後の Cmd+A+BS 直後の #30b0e8 確定");

        // 守り: 確定直後の Space 素通し後は、アプリの before がまだ古いままでも空白後の語頭として保護区間が効く
        var spaceGuard = CreateSession(live: true);
        TypeKeys(spaceGuard, "nihongo\n", before: "");
        spaceGuard.HandleKey(VirtualKeys.Space, ' ', false, false, false, false, "にほんご");
        var pathTyped = TypeKeys(spaceGuard, "/tmp/foo", before: "にほんご");
        Assert.Equal("/tmp/foo", pathTyped[^1].View?.Text, "Space 直後の /tmp/foo");

        // 守り: 確定直後の Enter → BackSpace (改行だけ消した) は直前の確定の記録を維持する (I want ⏎⌫to)
        var enterBsGuard = CreateSession(live: true);
        TypeKeys(enterBsGuard, "I want ", before: "");
        enterBsGuard.HandleKey(VirtualKeys.Return, null, false, false, false, false, "I want ");
        enterBsGuard.HandleKey(VirtualKeys.Back, null, false, false, false, false, "I want \n");
        var toTyped = TypeKeys(enterBsGuard, "to", before: "");
        Assert.Equal("to", toTyped[^1].View?.Text, "I want ⏎⌫to は英文の続きとして英語");
    }
}
