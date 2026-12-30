// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 085: 本家 v1.8.0 の辞書追加の取り込み (#2497 cos・#2495 apt/rpm・#2770 zenz・#2791 ngrok・#2540 addon・wiki・本家 Issue #2621 (PR #2622) uBlock・#2846・#2873・#2773)。
/// 直る入力と、綴りの似た日本語が今までどおりの入力を同じ場所に置く。文書: docs/requirements/085-upstream-180-words.md
/// </summary>
internal static class Upstream180DICTTests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。</summary>
    private static string Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys + "\n");
            return k.Host.Document.TrimEnd();
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static void Check(params (string typed, string expected)[] cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Typed(typed), typed);
    }

    [Test]
    public static void Cos_StaysEnglish_SinAndTanStayJapanese()
    {
        // cos は こs に割れていた (#2497)。sin・tan は しん・たん と重なり、レーシング (re-singu) も崩れるので辞書には入れない
        Check(("cos", "cos"), ("coswo", "cosを"), ("kyouhacos", "きょうはcos"),
            // 逆向き: 綴りの似た日本語
            ("sin", "しん"), ("tan", "たん"), ("sinn", "しん"), ("tanoshii", "たのしい"), ("tanni", "たんい"), ("tantou", "たんとう"), ("tanaka", "たなか"),
            ("sinpai", "しんぱい"), ("sinnpai", "しんぱい"), ("sinnbun", "しんぶん"), ("cosupure", "こすぷれ"), ("singa", "しんが"), ("sinwo", "しんを"),
            ("re-singuka-", "れーしんぐかー"));
    }

    [Test]
    public static void AptAndRpmSubcommands_StayEnglish()
    {
        // apt・rpm のサブコマンド・オプション (#2495)
        Check(("autoremove", "autoremove"), ("autoremovesuru", "autoremoveする"), ("autopurge", "autopurge"), ("autoclean", "autoclean"),
            ("gencaches", "gencaches"), ("rdepends", "rdepends"), ("madison", "madison"), ("unhold", "unhold"), ("unholdsuru", "unholdする"),
            ("showauto", "showauto"), ("showautowo", "showautoを"), ("unmarkauto", "unmarkauto"), ("del", "del"), ("dep", "dep"),
            ("checksig", "checksig"), ("delsign", "delsign"), ("setugids", "setugids"), ("nodeps", "nodeps"), ("nosignature", "nosignature"),
            ("nodigest", "nodigest"), ("docfiles", "docfiles"), ("noscripts", "noscripts"), ("notriggers", "notriggers"),
            ("noplugins", "noplugins"), ("nofiledigest", "nofiledigest"), ("nobuild", "nobuild"), ("undefine", "undefine"), ("undefinewo", "undefineを"));
        // 逆向き: 綴りの似たかなの語は今までどおり (本家のテストと同じ入力)
        Check(("autoninaru", "あうとになる"), ("auto", "あうと"), ("deppa", "でっぱ"), ("depa-to", "でぱーと"), ("unmei", "うんめい"), ("unmetiyasu", "うんめちやす"),
            ("undou", "うんどう"), ("genki", "げんき"), ("madoguti", "まどぐち"), ("deru", "でる"), ("nodo", "のど"), ("nodeha", "のでは"),
            ("nosete", "のせて"), ("nobiru", "のびる"), ("dokode", "どこで"), ("settei", "せってい"), ("siguma", "しぐま"),
            ("depatika", "でぱちか"), ("depozitto", "でぽじっと"), ("andepandann", "あんでぱんだん"), ("unmetyaumai", "うんめちゃうまい"));
    }

    [Test]
    public static void Zenz_Ngrok_StayEnglish()
    {
        // zenz が ぜんz、ngrok が んgrok に割れていた (#2770・#2791)。ぜんぜん は同じ綴りで始まっても日本語
        Check(("zenz", "zenz"), ("zenzwotukau", "zenzをつかう"), ("zenzenn", "ぜんぜん"), ("zenzai", "ぜんざい"),
            ("ngrok", "ngrok"), ("korehangrok", "これはngrok"), ("ngrokwotukau", "ngrokをつかう"));
    }

    [Test]
    public static void OpsAddonInfraWiki_AreEnglish_AppAndCronAreNotTouched()
    {
        // addon・wiki (#2540)。ops・infra は母音を落とした日本語 (opsyon・infra) の補正を壊すので入れない。app は appwo → あっぷを の打ち間違いの補正を守るため入れない (english.txt の「入れない」の行)。cron は元から英字。
        // 辞書には入れないまま、要件 183 (文全体の判定) で infra・app が英字になった (前は いんふら・いんふらを・あっぷを)
        Check(("addonwo", "addonを"), ("opsyon", "おぷしょん"), ("opsyonn", "おぷしょん"), ("opsyonwo", "おぷしょんを"), ("infra", "infra"), ("infrawo", "infraを"), ("sorehawikininotteru", "それはwikiにのってる"), ("wiki", "wiki"),
            ("appwo", "appを"), ("cronwo", "cronを"),
            // 逆向き: 綴りの似たかなの語は今までどおり
            ("appuru", "あっぷる"), ("kappa", "かっぱ"), ("appare", "あっぱれ"), ("kuron", "くろん"), ("oppusu", "おっぷす"),
            ("adon", "あどん"), ("inhura", "いんふら"), ("uiki", "ういき"), ("wikipedia", "wikipedia"));
    }

    [Test]
    public static void UBlock_IsAProperNoun()
    {
        // uBlock (#2621)。propernouns.txt の正しい形は変換中の候補に出る。確定は github・icloud と同じく打ったとおりの小文字のまま (本家と違い、Mac は確定で大文字小文字を直さない)
        Assert.Equal("uBlock", ProperNouns.Load(null).Canonical("ublock"), "ublock の正しい形");
        Check(("ublockwo", "ublockを"), ("ublock", "ublock"));
    }

    [Test]
    public static void PullRequestAndReportedNames_AreCandidates()
    {
        // ぷるりく・ぷるりくえすと の候補に PR (#2791)、報告のあった名前 (#2846)
        var candidates = CandidateDictionary.Load(null);
        Assert.True(candidates.Lookup("ぷるりく").Contains("PR"), "ぷるりく → PR");
        Assert.True(candidates.Lookup("ぷるりくえすと").Contains("PR"), "ぷるりくえすと → PR");
        Assert.True(candidates.Lookup("ゔぃゔぁん").Contains("VIVANT"), "VIVANT");
        Assert.True(candidates.Lookup("ぶれいなっくす").Contains("brainux"), "brainux");
        Assert.True(candidates.Lookup("ちょくだい").Contains("chokudai"), "chokudai");
        Assert.True(candidates.Lookup("ゆきこーだー").Contains("yukicoder"), "yukicoder");
        Assert.True(candidates.Lookup("いもすほう").Contains("imos法"), "imos法");
        Assert.True(candidates.Lookup("にぶたんさく").Contains("二分探索"), "にぶたん → 二分探索");
        Assert.True(candidates.Lookup("せぐき").Contains("セグ木"), "セグ木");
        Assert.True(candidates.Lookup("せぐめんとぎ").Contains("セグメント木"), "セグメント木");
        Assert.True(candidates.Lookup("ゆにおんふぁいんど").Contains("Union-Find"), "Union-Find");
        // 歯車の用語 (#2773。小原歯車工業「歯車技術資料」に載っている表記)
        Assert.True(candidates.Lookup("はあつ").Contains("歯厚"), "歯厚");
        Assert.True(candidates.Lookup("げんはあつ").Contains("弦歯厚"), "弦歯厚");
        Assert.True(candidates.Lookup("またぎはあつ").Contains("またぎ歯厚"), "またぎ歯厚");
        Assert.True(!candidates.Lookup("はたけ").Contains("歯たけ"), "はたけ (畑) の候補に 歯たけ を出さない");
    }

    [Test]
    public static void ShortWordsSpelledLikeJapanese_AreNotAdded()
    {
        // 日本語と同じ綴りの短い語は入れない (brands.txt・propernouns.txt の方針。#2846 の keke は けけ (笑い) を潰す)
        Check(("keke", "けけ"), ("baba", "ばば"), ("jiji", "じじ"), ("joi", "じょい"), ("fofo", "ふぉふぉ"));
    }

    [Test]
    public static void BigCameraMisspelling_AndPhrase()
    {
        // ビッグカメラ → ビックカメラ (#2846)
        var found = MisspellingDictionary.Load(null).Find("ビッグカメラ");
        Assert.True(found is { Right: "ビックカメラ" }, "ビッグカメラ → ビックカメラ");
        // メスガキ口調を文節に分けない (#2873)
        Assert.True(new UserDictionary(null).Split("めすがきくちょう")?.Any(p => p.Word == "メスガキ口調") == true, "メスガキ口調");
    }
}
