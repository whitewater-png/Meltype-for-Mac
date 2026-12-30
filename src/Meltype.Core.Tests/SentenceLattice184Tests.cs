// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>要件 184: 英単語まじりの文の日英の区切り (要件 183) の 2 回目の改善。正解表: eval/cases/sentence-184.tsv。</summary>
internal static class SentenceLattice184Tests
{
    private static string Committed(string keys)
    {
        var detector = CompositionTests.Detector;
        var previous = detector.SpellChecker;
        detector.SpellChecker = BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys + "\n");
            return k.Host.Document;
        }
        finally
        {
            detector.SpellChecker = previous;
        }
    }

    private static void Expect(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Committed(typed), typed);
    }

    /// <summary>大文字の名前と日本語をつないだ長い並びは、丸ごと英字にしない。</summary>
    [Test]
    public static void CapitalNamesAndJapanese_AreSplit() =>
        Expect(("YAMLfairudeDeploymentwotukuru", "YAMLふぁいるでDeploymentをつくる"), ("AWSsikakuwebwomiru", "AWSしかくwebをみる"));

    /// <summary>use・no などの付いた名前や、長い英単語を、途中で切らない (initials|tate)。</summary>
    [Test]
    public static void LongNames_AreKeptWhole() =>
        Expect(("usememonotukaikata", "usememoのつかいかた"), ("syokaihainitialstateninaru", "しょかいはinitialstateになる"), ("noexecuteniturusu", "noexecuteにつるす"));

    /// <summary>英単語 + 空白 の後ろでは、かなとしても読める mode も英単語。</summary>
    [Test]
    public static void KanaReadableWord_AfterEnglishAndSpace() => Expect(("strict modewotukau", "strict modeをつかう"));

    /// <summary>一覧に無い名前から短い語 (ver) を取り出さない。英単語 + なの + 英単語 も分けたまま。</summary>
    [Test]
    public static void Names_AreNotCutByShortWords() =>
        Expect(("zoverde", "zoverで"), ("githubnanoiphone", "githubなのiphone"), ("ramenwotaberu", "らめんをたべる"));

    /// <summary>日本語だけの文と、つまる音の打ちすぎ。</summary>
    [Test]
    public static void Japanese_IsUnchanged() =>
        Expect(("kitaww", "きたww"), ("tepppai", "てっっぱい"), ("uenonodedekiru", "うえののでできる"), ("nakanonodesimasu", "なかののでします"), ("sumahonodeheiki", "すまほのでへいき"),
            ("hikitudukinodenihaiti", "ひきつづきのでにはいち"), ("kinougameniokita", "きのうがめにおきた"));
}
