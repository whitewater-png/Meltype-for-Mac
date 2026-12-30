// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>要件 182: 日本語を確定したすぐ後ろ (前の行が日本語のときの行頭も) でも、mouse + 助詞 を英語にする (昨日の|mouseの)。</summary>
internal static class MouseAfterJapanese182Tests
{
    /// <summary>助詞が続けば英語。</summary>
    [Test]
    public static void Mouse_BeforeParticle_IsEnglish() => Check(("mouseno", "mouseの"), ("mousewougokasu", "mouseをうごかす"), ("mouseni", "mouseに"), ("mousedeugokasu", "mouseでうごかす"), ("mousekara", "mouseから"), ("mousemade", "mouseまで"), ("mousedesu", "mouseです"), ("mousega", "mouseが"), ("mousegaugokanai", "mouseがうごかない"), ("mousehaii", "mouseはいい"), ("mousemokau", "mouseもかう"), ("mousetoki-bo-do", "mouseときーぼーど"), ("mousegamitsukaranai", "mouseがみつからない"), ("mousegamada", "mouseがまだ"), ("mousetomonita-", "mouseともにたー"), ("mousenobasho", "mouseのばしょ"), ("mousenobatteri-", "mouseのばってりー"), ("mousetoisshoni", "mouseといっしょに"), ("mousetonosetsuzoku", "mouseとのせつぞく"), ("mousegamusenn", "mouseがむせん"), ("mousehashiroi", "mouseはしろい"), ("mousemoshiraberu", "mouseもしらべる"), ("mousehashimau", "mouseはしまう"), ("mousewomukougawani", "mouseをむこうがわに"));

    /// <summary>もう背が高い・も失せにくい・申せと言う と読める続きと、ほかの頭が助詞に読める語 (の手・が目・と県) は、かなのまま。</summary>
    [Test]
    public static void Japanese_IsUnchanged() => Check(("mousegatakai", "もうせがたかい"), ("mousegahikui", "もうせがひくい"), ("mousehatakai", "もうせはたかい"), ("mousenotakaihito", "もうせのたかいひと"), ("mousenobishinai", "もうせのびしない"), ("mousewonobasu", "もうせをのばす"), ("mousewomuketa", "もうせをむけた"), ("mousehanobinai", "もうせはのびない"), ("mousenikui", "もうせにくい"), ("mousemonoda", "もうせものだ"), ("mousehashinai", "もうせはしない"), ("mousemoshinai", "もうせもしない"), ("mousetoitta", "もうせといった"), ("mousewanishinai", "もうせわにしない"), ("mousete", "もうせて"), ("mousennnin", "もうせんにん"), ("mousekai", "もうせかい"), ("mousedai", "もうせだい"), ("mouse", "もうせ"), ("notewo", "のてを"), ("gamewo", "がめを"), ("tokenno", "とけんの"), ("mousetogiwada", "もうせとぎわだ"), ("mousetomono", "もうせともの"), ("mousemotare", "もうせもたれ"), ("mousegamareta", "もうせがまれた"), ("mousegamanai", "もうせがまない"), ("mousegandemo", "もうせがんでも"), ("mousegannde", "もうせがんで"), ("mousegannda", "もうせがんだ"), ("mousenobashita", "もうせのばした"), ("mousetoiwareta", "もうせといわれた"), ("mousetoieba", "もうせといえば"), ("mousetonokoto", "もうせとのこと"), ("mousetonaikai", "もうせとないかい"), ("mousewomuita", "もうせをむいた"), ("mousenobasita", "もうせのばした"), ("mousenobasou", "もうせのばそう"), ("mousehasinai", "もうせはしない"), ("mousemosinai", "もうせもしない"), ("mousehashimasenn", "もうせはしません"), ("mousetoiimasu", "もうせといいます"), ("mousetoiwanai", "もうせといわない"));

    private static void Check(params (string Keys, string Expected)[] cases)
    {
        // 同じ行の続きと、改行した後の行頭
        foreach (var commit in new[] { "kare\n", "kare\n\n" })
        foreach (var (keys, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(commit);
            var before = k.Host.Document;
            k.Type(keys + "\n");
            Assert.Equal(before + expected, k.Host.Document, keys);
        }
    }
}
