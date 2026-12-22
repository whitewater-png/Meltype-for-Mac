// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 124: lan・laos・lagos が小書きの ぁ になっていた (ぁん・ぁos)。英単語にする。
/// ただし ア段のかな・ゃ・ぁ・ふ・つ・ゔ の後ろ (うわぁん・なぁんか・ふぁん) と、長い英単語の頭 (langley) は今までどおり。
/// 文書: docs/requirements/124-la-english-words.md
/// </summary>
internal static class LaEnglishWords124Tests
{
    [Test]
    public static void Req124_LaWords_StayEnglish() => Check(
        [
            ("lan", "lan"),
            ("lanke-buru", "lanけーぶる"),
            ("wifitolan", "wifiとlan"),
            ("lanwo", "lanを"),
            ("lande", "lanで"),
            ("shanainolan", "しゃないのlan"),
            ("koushuulan", "こうしゅうlan"),
            ("lanka", "lanか"),
            ("lankaniiku", "lanかにいく"),
            ("laos", "laos"),
            ("lagos", "lagos"),
            ("lankara", "lanから"),
            ("lanka-do", "lanかーど"),
            ("laosga", "laosが"),
            ("datalan", "datalan"),
            ("data-lan", "data-lan"),
            ("javalan", "javalan"),
        ]);

    [Test]
    public static void Req124_Guards_SmallKanaKept() => Check(
        [
            ("la", "ぁ"),
            ("mala", "まぁ"),
            ("lab", "lab"),
            ("lamp", "lamp"),
            ("uwalan", "うわぁん"),
            ("walan", "わぁん"),
            ("kyalan", "きゃぁん"),
            ("gyalan", "ぎゃぁん"),
            ("nalanka", "なぁんか"),
            ("nalan", "なぁん"),
            ("nalanda", "なぁんだ"),
            ("malanai", "まぁない"),
            ("alanante", "あぁなんて"),
            ("nalagosan", "なぁごさん"),
            ("malaosaka", "まぁおさか"),
            ("korehaLan", "これはLan"),
            ("kaishaLanka", "かいしゃLanka"),
            ("yasumihaLaos", "やすみはLaos"),
            ("koregaLan", "これがLan"),
            ("fulan", "ふぁん"),
            ("doraibufulan", "どらいぶふぁん"),
            ("otottulan", "おとっつぁん"),
            ("esukuvulan", "えすくゔぁん"),
            ("uwa-lan", "うわーぁん"),
            ("kya-lan", "きゃーぁん"),
            ("langley", "langley"),
            ("lanthanum", "lanthanum"),
            ("lankester", "lankester"),
            ("korehalan", "これはぁん"),
            ("kaishalan", "かいしゃぁん"),
            ("lannotsunagu", "ぁんおつなぐ"),
            ("mailanka", "mailあんか"),
            ("toolanka", "toolあんか"),
            ("totalanka", "totalあんか"),
        ]);

    [Test]
    public static void Req124_LearnedEnglish_WinsOverCryGuard()
    {
        var memory = new Composition.LanguageMemory(null);
        memory.Remember("lan", english: true, explicitChoice: true);
        CompositionTests.Detector.Memory = memory;
        try
        {
            var k = new CompositionTests.Keyboard(languages: memory);
            k.Type("korehalan\n");
            Assert.Equal("これはlan", k.Host.Document, "korehalan");
        }
        finally
        {
            CompositionTests.Detector.Memory = null;
        }
    }

    private static void Check((string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }
}
