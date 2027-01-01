// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>要件 199: 前が日本語やカタカナ語の読みになる 英単語 + は (onionsは・musicは) と、かなになっていた英単語 + 助詞。</summary>
internal static class EnglishParticles199Tests
{
    private static void Check(string before, params (string Keys, string Expected)[] cases)
    {
        foreach (var (keys, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(before + keys + "\n");
            Assert.Equal(expected, k.Host.Document, before + keys);
        }
    }

    [Test]
    public static void Req199_EnglishAndParticle_IsSplit() => Check("", ("opinionshaooi", "opinionsはおおい"), ("camerasha", "camerasは"), ("camerashaooi", "camerasはおおい"), ("musicha", "musicは"), ("musichatanosii", "musicはたのしい"), ("tennisha", "tennisは"), ("basicha", "basicは"), ("gamesha", "gamesは"), ("gameshaomoshiroi", "gamesはおもしろい"), ("sitesha", "sitesは"), ("saunasha", "saunasは"), ("chinawo", "chinaを"), ("chinadesu", "chinaです"), ("mementowo", "mementoを"), ("resinde", "resinで"), ("judoha", "judoは"), ("fansdesu", "fansです"), ("oresdesu", "oresです"));

    [Test]
    public static void Req199_Japanese_IsUnchanged() => Check("", ("densha", "でんしゃ"), ("shinshawokau", "しんしゃをかう"), ("kansha", "かんしゃ"), ("hisshaha", "ひっしゃは"), ("manshadesu", "まんしゃです"), ("musichau", "むしちゃう"), ("musichaou", "むしちゃおう"), ("musichatta", "むしちゃった"), ("siteshaberu", "してしゃべる"), ("siteshaburu", "してしゃぶる"), ("kiteshagamu", "きてしゃがむ"), ("oreshaberu", "おれしゃべる"), ("panshaburu", "ぱんしゃぶる"), ("mementomori", "めめんともり"), ("chinamini", "ちなみに"), ("chinamu", "ちなむ"), ("judouteki", "じゅどうてき"), ("demotega", "でもてが"), ("ozonegawa", "おぞねがわ"), ("bodega", "ぼでが"), ("missha", "みっしゃ"));

    /// <summary>しゃ・ちゃ で終わる日本語 + 助詞と、蒸しちゃいけない・血なので・血流れてる・を蹴飛ばす は、かなのまま。</summary>
    [Test]
    public static void Req199_JapaneseWithParticle_IsUnchanged() => Check("", ("wagonshawokau", "わごんしゃをかう"), ("sedansha", "せだんしゃ"), ("siteshawo", "してしゃを"), ("kisshaga", "きっしゃが"), ("soreshareteru", "それしゃれてる"), ("musichaikenai", "むしちゃいけない"), ("musichanaranai", "むしちゃならない"), ("chinanode", "ちなので"), ("chinanode,", "ちなので、"), ("chinanoka?", "ちなのか？"), ("chinagasu", "ちながす"), ("chinanodesu", "ちなのです"), ("chinanoka", "ちなのか"), ("chinagareteru", "ちながれてる"), ("chinagashiteru", "ちながしてる"), ("woketobashita", "をけとばした"));

    /// <summary>は の後ろが助詞で始まる言葉のときは、英単語 + は のまま。</summary>
    [Test]
    public static void Req199_HaAndWordLikeParticle_IsSplit() => Check("", ("gameshatotemo", "gamesはとても"), ("gameshamou", "gamesはもう"), ("gameshanihon", "gamesはにほん"), ("chinagasuki", "chinaがすき"), ("chinanonihongo", "chinaのにほんご"), ("musichadame", "musicはだめ"));

    /// <summary>一覧が効くのは入力の先頭だけ。日本語の後ろ (きょう|むしちゃ) は今までどおり。</summary>
    [Test]
    public static void Req199_AfterJapanese_IsUnchanged() => Check("kyou", ("musicha", "きょうむしちゃ"), ("sitesha", "きょうしてしゃ"));
}
