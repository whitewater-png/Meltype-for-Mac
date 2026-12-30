// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 125: windowsapuri が windowさぷり になっていた (本家 #3353)。英単語の最後の子音が apuri の a と 1 つのかなにまとまり、
/// 区切りは単位の境目にしか置けないため。windows・ios・mac・web・android のすぐ後ろの apuri は、そのかなを割り直す。
/// 文書: docs/requirements/125-english-before-apuri.md
/// </summary>
internal static class Apuri125Tests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。</summary>
    private static void WithKeyboard(Action<CompositionTests.Keyboard> action)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try { action(new CompositionTests.Keyboard()); }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static void AssertCommits(string typed, string expected) => WithKeyboard(k =>
    {
        k.Type(typed + "\n");
        Assert.Equal(expected, k.Host.Document, typed);
    });

    [Test]
    public static void Req125_ListedWordsBeforeApuri_StayEnglish()
    {
        foreach (var (typed, expected) in new[]
        {
            ("windowsapuri", "windowsあぷり"), ("iosapuri", "iosあぷり"), ("macapuri", "macあぷり"), ("webapuri", "webあぷり"),
            ("androidapuri", "androidあぷり"), ("Windowsapuri", "Windowsあぷり"), ("Macapuri", "Macあぷり"), ("Webapuri", "Webあぷり"),
            ("Androidapuri", "Androidあぷり"), ("windowsapuriwo", "windowsあぷりを"), ("kyouhawindowsapuri", "きょうはwindowsあぷり"),
            ("windowsapurike-shon", "windowsあぷりけーしょん"), ("webapurikaihatsu", "webあぷりかいはつ"),
        })
        {
            AssertCommits(typed, expected);
        }
    }

    [Test]
    public static void Req125_OtherInputs_AreUnchanged()
    {
        foreach (var (typed, expected) in new[]
        {
            ("sapuri", "さぷり"), ("kasapuri", "かさぷり"), ("apuri", "あぷり"), ("windowsnoapuri", "windowsのあぷり"),
            ("studysapuri", "studyさぷり"), ("proteinsapuri", "proteinさぷり"), ("dogsapuri", "dogさぷり"), ("shiosapuri", "しおさぷり"),
            ("iOSapuri", "iOSあぷり"), ("windowsaapuri", "windowさあぷり"), ("gitapuri", "gitあぷり"), ("githubapuri", "githubあぷり"), // 要件 183 で git・github を英字にするようになった (前は ぎたぷり・ぎてゅばぷり)
            ("teamsapuri", "teamさぷり"), ("windowsapurei", "windowさぷれい"), ("windowsapu", "windowさぷ"),
        })
        {
            AssertCommits(typed, expected);
        }
    }

    // 査読で見つかった回帰: URL の中の androidapuri が androidあぷり になっていた
    [Test]
    public static void Req125_InsideUrl_IsKeptAsTyped()
    {
        foreach (var typed in new[] { "http://example.com/androidapuri", "https://github.com/foo/androidapuri/", "example.com/androidapuri", "www.androidapuri", "http://example.com/Androidapuri", "C:/Macapuri", "C:/Iosapuri", "example.com:8080/Webapuri" })
        {
            AssertCommits(typed, typed);
        }
        AssertCommits("iosapuri/androidapuri", "iosあぷり/androidあぷり");
        // 句点の後ろのローマ字と / はドメインではない (査読 2 周目)
        AssertCommits("desu.webapuri/androidapuri", "です。webあぷり/androidあぷり");
        AssertCommits("awww.webapuri", "あwww。webあぷり");
    }

    [Test]
    public static void Req125_WhileTyping_ChangesAtTheLastI() => WithKeyboard(k =>
    {
        k.Type("windowsapur");
        Assert.Equal("windowさぷr", k.Showing, "apuri がそろうまでは今までどおり");
        k.Type("i");
        Assert.Equal("windowsあぷり", k.Showing);
    });

    [Test]
    public static void Req125_Space_KeepsEnglishInComposition() => WithKeyboard(k =>
    {
        k.Type("macapuri ");
        Assert.Equal("macあぷり", k.Showing);
    });

    [Test]
    public static void Req125_Backspace_RemovesOneSound() => WithKeyboard(k =>
    {
        k.Type("windowsapuri\b");
        Assert.Equal("windowsあぷ", k.Showing);
        k.Type("ri\n");
        Assert.Equal("windowsあぷり", k.Host.Document);
    });

    [Test]
    public static void Req125_F10_RestoresTypedLetters() => WithKeyboard(k =>
    {
        k.Type("windowsapuri");
        k.Press(VirtualKeys.F10);
        Assert.Equal("windowsapuri", k.Showing);
    });

    [Test]
    public static void Req125_KanaInputAndManualLevel_AreUnchanged()
    {
        WithKeyboard(k =>
        {
            k.Level = Meltype.Config.DetectionLevel.Manual;
            k.Type("windowsapuri");
            Assert.Equal("うぃんどwさぷり", k.Showing, "手動では割り直さない");
        });
        var text = new Meltype.Composition.CompositionText(CompositionTests.Detector) { KanaInput = true };
        foreach (var (raw, kana) in new[] { ('s', 'さ'), ('p', 'ぷ'), ('r', 'り') }) text.AppendKana(raw, kana);
        Assert.Equal(3, text.Units.Count, "かな入力の単位は割らない");
    }
}
