// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>要件 180: 英単語 + は 以外の助詞。丸ごとかなになる語 (bike・sedan) と、助詞とくっつく形 (exammo・lotionni)。</summary>
internal static class EnglishParticles180Tests
{
    private static void Check(params (string Keys, string Expected)[] cases)
    {
        foreach (var (keys, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys + "\n");
            Assert.Equal(expected, k.Host.Document, keys);
        }
    }

    /// <summary>ローマ字として読めて丸ごとかなになっていた語は、入力の先頭で助詞が続くときだけ英語にする (english-readable-particle.txt)。</summary>
    [Test]
    public static void ReadableWords_BeforeParticle_AreEnglish() => Check(("bikewo", "bikeを"), ("bikedesu", "bikeです"), ("bikekara", "bikeから"), ("bikemade", "bikeまで"), ("sedanninaru", "sedanになる"), ("sedannohanashi", "sedanのはなし"), ("piratega", "pirateが"), ("imageni", "imageに"), ("machinede", "machineで"), ("infowo", "infoを"), ("devotewo", "devoteを"), ("gameniireru", "gameにいれる"), ("menunoupdate", "menuのupdate"));

    /// <summary>単語の最後の子音・n が助詞とくっつく形と、表示は英字なのに確定で打ち間違いとして直されていた形。</summary>
    [Test]
    public static void LastConsonant_IsNotMergedIntoParticle() => Check(("lotionni", "lotionに"), ("lionnohanashi", "lionのはなし"), ("exammomiru", "examもみる"), ("viewwomiru", "viewをみる"), ("needdeyaru", "needでやる"), ("teapottoomou", "teapotとおもう"), ("bookkaramiru", "bookからみる"), ("riotwomiru", "riotをみる"), ("acedwo", "acedを"), ("buffkara", "buffから"));

    /// <summary>日本語になる綴りと、助詞が続かないときは変えない。</summary>
    [Test]
    public static void Japanese_IsUnchanged() => Check(("gatera", "がてら"), ("sakewonomu", "さけをのむ"), ("hidega", "ひでが"), ("siteha", "しては"), ("sitemo", "しても"), ("nodeha", "のでは"), ("humanwo", "ふまんを"), ("raiseno", "らいせの"), ("aidemo", "あいでも"), ("infodemikku", "いんふぉでみっく"), ("herohero", "へろへろ"), ("puredeta-", "ぷれでたー"), ("mementomori", "めめんともり"), ("gamennni", "がめんに"), ("gamennno", "がめんの"), ("imagenzai", "いまげんざい"), ("sizennni", "しぜんに"), ("rakutennno", "らくてんの"), ("romannni", "ろまんに"), ("hontounoimageniau", "ほんとうのimageにあう") /* 要件 183 で英字になった (前は ほんとうのいまげにあう) */, ("yokkakara", "よっかから"), ("sokkara", "そっから"), ("kyounobikewo", "きょうのびけを"), ("boutto", "ぼうっと"), ("gamenwomiru", "がめんをみる"), ("gamenga", "がめんが"), ("gametsui", "がめつい"), ("gameru", "がめる"), ("tadaimagenzai", "ただいまげんざい"), ("suitemo", "すいても"), ("suitekara", "すいてから"), ("suitehainai", "すいてはいない"), ("irongaaru", "いろんがある"), ("homemoshinai", "ほめもしない"), ("homehajimeru", "ほめはじめる"), ("buttekara", "ぶってから"), ("urinewosageru", "うりねをさげる"), ("insidehanai", "いんしではない"), ("mousewanishinai", "もうせわにしない"), ("poetto", "ぽえっと"), ("minuetto", "みぬえっと"), ("musenikui", "むせにくい"), ("gonehajimeru", "ごねはじめる"), ("koukawofumaete", "こうかをふまえて"));

    /// <summary>日本語を確定したすぐ後ろの、助詞から打ち始めた続き (が手・の手・が目) は英語にしない。ほかの語は英語にする。</summary>
    [Test]
    public static void AfterCommittedJapanese_ParticleThenJapanese_StaysKana()
    {
        foreach (var (keys, expected) in new[] { ("gateniireta", "がてにいれた"), ("notede", "のてで"), ("gamewo", "がめを"), ("noungatsuiteiru", "のうんがついている"), ("noonwowasurenai", "のおんをわすれない"), ("woodenwade", "をおでんわで"), ("deanwodasu", "であんをだす"), ("mousegatakai", "もうせがたかい"), ("bikewo", "bikeを") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type("kare\n");
            var before = k.Host.Document;
            k.Type(keys + "\n");
            Assert.Equal(before + expected, k.Host.Document, keys);
        }
    }

    /// <summary>1 文字消して打ち直しても、続けて打ったときと同じ。判定の強さが 手動 のときは英語にしない。</summary>
    [Test]
    public static void Backspace_AndManualLevel()
    {
        var k = new CompositionTests.Keyboard();
        k.Type("bikewo");
        k.Press(Meltype.Input.VirtualKeys.Back);
        Assert.Equal("びけ", k.Showing, "を を消すと語だけ");
        k.Type("ni\n");
        Assert.Equal("bikeに", k.Host.Document);

        var manual = new CompositionTests.Keyboard { Level = Meltype.Config.DetectionLevel.Manual };
        manual.Type("bikewo\n");
        Assert.Equal("びけを", manual.Host.Document);
    }

    /// <summary>辞書の一覧は、4 文字以上で、ほかの 2 つの一覧と重ならず、日本語の語 (さけ・ひで) を含まない。</summary>
    [Test]
    public static void WordList_IsDisjoint()
    {
        var words = Detection.DictionarySource.Load("english-readable-particle.txt", null).ToList();
        var others = Detection.DictionarySource.Load("english-readable.txt", null).Concat(Detection.DictionarySource.Load("english-readable-head.txt", null)).ToHashSet();
        Assert.Equal(words.Count, words.Distinct().Count(), "重複");
        Assert.Equal("", string.Join(" ", words.Where(w => w.Length < 4 || others.Contains(w))), "短い語・ほかの一覧の語");
        Assert.Equal("", string.Join(" ", words.Intersect(["sake", "hide", "date", "shin", "maria", "sushi", "site", "node", "suite", "iron", "home", "butte", "urine", "inside", "onsite", "core", "care"])), "日本語の語");
    }
}
