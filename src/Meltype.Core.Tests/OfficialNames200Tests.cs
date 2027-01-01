// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 200: 小文字で打った会社・サービス・製品の名前 (google・nvidia) を、正式な表記にする。文書: docs/requirements/200-official-names.md</summary>
internal static class OfficialNames200Tests
{
    private static string Typed(string keys, bool codeApp = false)
    {
        var k = new CompositionTests.Keyboard { ProperNounAutoCase = true, CodeApp = codeApp };
        k.Type(keys + "\n");
        return string.Join("", k.Host.Output);
    }

    [Test]
    public static void Setting_DefaultIsOn() => Assert.True(new Settings().ProperNounAutoCase, "既定は ON");

    [Test]
    public static void OfficialNames_AreRecased()
    {
        foreach (var (typed, expected) in new[]
                 {
                     ("google", "Google"), ("nvidia", "NVIDIA"), ("microsoft", "Microsoft"), ("amazon", "Amazon"), ("aws", "AWS"),
                     ("photoshop", "Photoshop"), ("adobe", "Adobe"), ("premiere", "Premiere"), ("paypal", "PayPal"), ("iphone", "iPhone"),
                     ("googlede", "Googleで"), ("kyouhagooglewotukau", "きょうはGoogleをつかう"), ("nvidiano", "NVIDIAの"), ("google's", "Google's"),
                 })
            Assert.Equal(expected, Typed(typed), typed);
    }

    [Test]
    public static void OrdinaryWordsAndIdentifiers_StayAsTyped()
    {
        foreach (var typed in new[]
                 {
                     "apple", "line", "zoom", "word", "GOOGLE", "google.com", "google-cloud", "my_google", "@google", "newyork", "cocacola", "mcdonalds",
                     "roberta", "lora", "devito", "redis:latest", "redis:6379", "user=google",
                 })
            Assert.Equal(typed, Typed(typed), typed);
    }

    [Test]
    public static void CodeApps_KeepCommands()
    {
        foreach (var typed in new[] { "docker", "terraform", "github", "google" }) Assert.Equal(typed, Typed(typed, codeApp: true), typed);
    }

    [Test]
    public static void F10_And_SecondCandidate_KeepLowercase()
    {
        var k = new CompositionTests.Keyboard { ProperNounAutoCase = true };
        k.Type("google");
        Assert.Equal("Google", k.Showing);
        k.Press(VirtualKeys.F10);
        Assert.Equal("google", k.Showing);

        var c = new CompositionTests.Keyboard { ProperNounAutoCase = true };
        c.Type("googlewo ");
        Assert.Equal("Google", c.Host.View!.Clauses![0]);
        while (c.Host.View!.SelectedClause > 0) c.Press(VirtualKeys.Left);
        Assert.Equal("Google,google", string.Join(",", c.Host.View!.Candidates!.Take(2)));
    }

    [Test]
    public static void UserList_OverridesBuiltIn()
    {
        var nouns = new ProperNouns();
        nouns.AddText("Google GitHub Apple");
        nouns.AddUserText("github\nApple\nFoocorp\nVisual Studio MyCo\n");
        Assert.True(nouns.AutoCanonical("github") is null, "小文字で書いた語は直さない");
        Assert.Equal("GitHub", nouns.Canonical("github"), "候補の正しい形は残る");
        Assert.Equal("Apple", nouns.AutoCanonical("apple"), "ユーザーが書いた語は直す");
        Assert.Equal("Foocorp", nouns.AutoCanonical("foocorp"));
        Assert.True(nouns.AutoCanonical("visual") is null, "1 行に 2 語以上なら、先頭だけ大文字の語は直さない");
        Assert.Equal("Visual", nouns.Canonical("visual"), "候補には出る");
        Assert.Equal("MyCo", nouns.AutoCanonical("myco"));
    }

    [Test]
    public static void AutoList_MatchesProperNouns()
    {
        var nouns = ProperNouns.Load(null);
        foreach (var word in DictionarySource.ReadEmbedded("propernouns-auto.txt").Split('\n').Where(l => !l.StartsWith('#'))
                     .SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Where(w => w != w.ToLowerInvariant()))
            Assert.Equal(word, nouns.Canonical(word.ToLowerInvariant()), $"{word} は propernouns.txt にも同じ表記で書く");
    }
}
