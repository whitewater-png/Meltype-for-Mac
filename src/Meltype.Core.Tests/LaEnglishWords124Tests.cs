// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 124: lan・lanka・laos・lagos が小書きの ぁ になっていた (ぁん・ぁos)。英単語にする。
/// ただし ア段のかな・ゃ・ぁ の後ろは、泣き声 (うわぁん・きゃぁん・なぁんか) の形なので今までどおり。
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
            ("lanka", "lanka"),
            ("lankaniiku", "lankaにいく"),
            ("laos", "laos"),
            ("lagos", "lagos"),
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
        ]);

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
