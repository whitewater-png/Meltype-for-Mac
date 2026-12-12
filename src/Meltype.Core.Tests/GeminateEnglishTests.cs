// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 087 (本家 #3038 の確認から): 促音 (ss → っ) の 2 文字目から英単語 (sins・shins) を取らない。
/// nissinspaou が にっsinsぱおう になっていた。文書: docs/requirements/087-geminate-english-split.md
/// </summary>
internal static class GeminateEnglishTests
{
    /// <summary>打って、最後のキーの前の変換ボックスの表示と、Enter で確定した文字を返す。</summary>
    private static (string Showing, string Committed) Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys);
            var showing = k.Showing ?? "";
            k.Type("\n");
            return (showing, k.Host.Document.TrimEnd());
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    [Test]
    public static void Req087_GeminateThenEnglish_DoesNotSplitDoubledConsonant()
    {
        foreach (var (typed, expected) in new[] { ("nissinspaou", "にっしんspaおう"), ("nissinspa", "にっしんspa"), ("nisshinspaou", "にっしんspaおう") })
        {
            var (showing, committed) = Typed(typed);
            Assert.Equal(expected, committed, typed);
            Assert.True(!showing.Contains("sins") && !showing.Contains("shins"), $"{typed} の表示 {showing} (促音の 2 文字目から英単語を取っている)");
        }
    }

    [Test]
    public static void Req087_OtherForms_Unchanged()
    {
        foreach (var (typed, expected) in new[]
                 {
                     ("nissinnspaou", "にっしんspaおう"), ("nissinsupa", "にっしんすぱ"), ("issinsuru", "いっしんする"),
                     ("sins", "sins"), ("spa", "spa"), ("ittesports", "いってsports"),
                     // 英単語 + 英単語で、つなぎ目の子音が重なる形 (査読で見つけた。前の英語の区間の っ の後ろは止めない)
                     ("pushhash", "pushhash"), ("pushhook", "pushhook"), ("githubbranch", "githubbranch"),
                     ("gitlabbranch", "gitlabbranch"), ("dockerrun", "dockerrun"), ("matchhash", "matchhash"),
                 })
        {
            Assert.Equal(expected, Typed(typed).Committed, typed);
        }
    }
}
