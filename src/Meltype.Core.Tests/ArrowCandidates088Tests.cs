// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 088: -> ・ &lt;- を打って Space を押すと、読み ー＞ ・ ＜ー のまま、変換の候補に → ・ ← が無かった (本家 #3064 の確認から)。
/// 補助辞書 (candidates.txt) に読み ー＞ → → 、＜ー → ← を足し、候補に出すだけにする。最初の候補と Enter の確定は今までどおり。
/// 文書: docs/requirements/088-arrow-candidates.md
/// </summary>
internal static class ArrowCandidates088Tests
{
    private static IReadOnlyList<string> SpaceCandidates(string keys, bool fullWidthSymbols)
    {
        var k = new CompositionTests.Keyboard { FullWidthSymbols = fullWidthSymbols };
        k.Type(keys);
        k.TypeKeys((VirtualKeys.Space, false));
        var view = k.Host.View;
        Assert.True(view is { Converting: true }, keys + " + Space で変換中になる");
        return view!.Candidates.ToList();
    }

    [Test]
    public static void Req088_ArrowReadings_AreInCandidateDictionary()
    {
        var dictionary = CandidateDictionary.Load(null);
        Assert.True(dictionary.Lookup("ー＞").Contains("→"), "ー＞ → → : " + string.Join("|", dictionary.Lookup("ー＞")));
        Assert.True(dictionary.Lookup("＜ー").Contains("←"), "＜ー → ← : " + string.Join("|", dictionary.Lookup("＜ー")));
    }

    [Test]
    public static void Req088_ArrowThenSpace_OffersArrow()
    {
        // 設定「全角の記号」が ON (既定) のときだけ。OFF では > ・ < が半角のまま別の文節になる (ー | >) ので対象外 (要件の非目標)
        var right = SpaceCandidates("->", fullWidthSymbols: true);
        Assert.True(right.Contains("→"), "-> + Space の候補に →: " + string.Join(" ", right));
        Assert.Equal("ー＞", right[0], "-> + Space の最初の候補は今までどおり");
        var left = SpaceCandidates("<-", fullWidthSymbols: true);
        Assert.True(left.Contains("←"), "<- + Space の候補に ←: " + string.Join(" ", left));
        Assert.Equal("＜ー", left[0], "<- + Space の最初の候補は今までどおり");
    }

    [Test]
    public static void Req088_Guards_KeepCurrentCommit()
    {
        // 守る: Enter の確定・Space のあと Enter の確定は今までどおり (候補に足すだけ)
        foreach (var (typed, expected) in new[] { ("->\n", "ー＞"), ("<-\n", "＜ー"), ("-> \n", "ー＞"), ("<- \n", "＜ー"), ("- hello\n", "- hello") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(expected, k.Host.Document.TrimEnd(), typed.Replace("\n", "⏎"));
        }
    }
}
