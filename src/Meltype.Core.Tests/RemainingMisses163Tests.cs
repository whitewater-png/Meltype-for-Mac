// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 163 (T1-3): v1.7.1 比較の残存敗因 (数値入り略語・や+英単語・英単語+や・安全な英字間のと) の副作用ゼロ改善。
/// 文書: docs/requirements/163-v171-remaining-misses.md
/// </summary>
internal static class RemainingMisses163Tests
{
    private static string Commit(string keys, LanguageMemory? languages = null, string? preceding = null)
    {
        var k = new CompositionTests.Keyboard(languages: languages);
        if (preceding is not null) k.Host.PrecedingText = preceding;
        k.Type(keys + "\n");
        return string.Join("", k.Host.Output);
    }

    [Test]
    public static void NumeronymsAndChemicalFormulas_StayEnglish_WithoutBreakingJapanese()
    {
        // 数値入り技術略語・化学式
        Assert.Equal("i18n", Commit("i18n"), "i18n");
        Assert.Equal("l10n", Commit("l10n"), "l10n");
        Assert.Equal("h2o", Commit("h2o"), "h2o");
        Assert.Equal("H2O", Commit("H2O"), "H2O");
        Assert.Equal("a11y", Commit("a11y"), "a11y");
        Assert.Equal("k8s", Commit("k8s"), "k8s");
        Assert.Equal("e2e", Commit("e2e"), "e2e");
        Assert.Equal("E2EE", Commit("E2EE"), "E2EE");
        Assert.Equal("n8n", Commit("n8n"), "n8n");
        Assert.Equal("p2p", Commit("p2p"), "p2p");
        Assert.Equal("b2b", Commit("b2b"), "b2b");
        Assert.Equal("w3c", Commit("w3c"), "w3c");
        Assert.Equal("i18nで", Commit("i18nde"), "i18n + 助詞で");
        Assert.Equal("k8sで", Commit("k8sde"), "k8s + 助詞で");
        Assert.Equal("e2eてすと", Commit("e2etesuto"), "e2e + 日本語");
        Assert.Equal("e2eてすと。", Commit("e2etesuto."), "e2e + 日本語 + 句点");
        Assert.Equal("i18nたいおう。", Commit("i18ntaiou."), "i18n + 日本語 + 句点");
        Assert.Equal("e2eてすと2かい", Commit("e2etesuto2kai"), "e2e + 日本語 + 数字");
        Assert.Equal("e2eてすとでgithub", Commit("e2etesutodegithub"), "e2e + 日本語 + 別英単語");
        Assert.Equal("きょうはi18nで", Commit("kyouhai18nde"), "助詞の後ろの i18n");

        // 守り: 日本語の語 + 数字 + かな、母音終わり日本語 + 2e/2o、別識別子を壊さない
        Assert.Equal("もう1つ", Commit("mou1tu"), "もう1つ は日本語のまま");
        Assert.Equal("だい1だん", Commit("dai1dan"), "だい1だん は日本語のまま");
        Assert.Equal("ふうそく6め", Commit("huusoku6me"), "ふうそく6め は日本語のまま");
        Assert.Equal("まえ2えき", Commit("mae2eki"), "前2駅 は e2e に誤爆しない");
        Assert.Equal("うえ2えき", Commit("ue2eki"), "上2駅 は e2e に誤爆しない");
        Assert.Equal("いえ2えん", Commit("ie2en"), "家2円 は e2e に誤爆しない");
        Assert.Equal("しお2おく", Commit("shio2oku"), "塩2億 は o2o に誤爆しない");
        Assert.Equal("だい18ん", Commit("dai18n"), "dai18n は i18n に誤爆しない");
        Assert.Equal("h2お2", Commit("h2o2"), "h2o2 は h2o だけ切り出さない");
        Assert.Equal("ひ18ん", Commit("hi18n"), "hi18n は i18n に誤爆しない");
        Assert.Equal("い18んx", Commit("i18nx"), "i18nx は別識別子扱い");

        // ライブ入力中 (打ちかけ) に e2et〜e2etesuto で え2え にちらつかない
        var kLive = new CompositionTests.Keyboard();
        kLive.Type("e2et");
        Assert.Equal("e2et", kLive.Showing, "e2et の打ちかけで e2e が維持される");
        kLive.Type("e");
        Assert.Equal("e2eて", kLive.Showing, "e2ete で e2eて");
        kLive.Type("s");
        Assert.Equal("e2eてs", kLive.Showing, "e2etes で e2eてs");
        kLive.Type("uto\n");
        Assert.Equal("e2eてすと", string.Join("", kLive.Host.Output), "そのまま確定で e2eてすと");
    }

    [Test]
    public static void YaBeforeEnglish_SplitsParticleAndWord_WithoutBreakingEnglishOrIdentifiers()
    {
        Assert.Equal("やpython", Commit("yapython"), "yapython");
        Assert.Equal("やcursor", Commit("yacursor"), "yacursor");
        Assert.Equal("やslack", Commit("yaslack"), "yaslack");
        Assert.Equal("やstack", Commit("yastack"), "yastack");
        Assert.Equal("やplay", Commit("yaplay"), "yaplay");
        Assert.Equal("やsync", Commit("yasync"), "yasync");

        // 守り: ya で始まる英単語・日本語、および to/no/de/ha 始まりの識別子・属性を壊さない
        Assert.Equal("yahoo", Commit("yahoo"), "yahoo は英語のまま");
        Assert.Equal("yaml", Commit("yaml"), "yaml は英語のまま");
        Assert.Equal("やきとり", Commit("yakitori"), "やきとり は日本語のまま");
        Assert.Equal("やま", Commit("yama"), "やま は日本語のまま");
        Assert.Equal("toString", Commit("toString"), "toString (camelCase) は英語のまま");
        Assert.Equal("tostring", Commit("tostring"), "tostring は英語のまま");
        Assert.Equal("nowrap", Commit("nowrap"), "nowrap は英語のまま");
        Assert.Equal("desync", Commit("desync"), "desync は英語のまま");
        Assert.Equal("decompile", Commit("decompile"), "decompile は英語のまま");
    }

    [Test]
    public static void EnglishFollowedByYa_DoesNotMergeYoon_WithoutBreakingJapaneseOrBackyard()
    {
        Assert.Equal("githubや", Commit("githubya"), "githubya");
        Assert.Equal("slackや", Commit("slackya"), "slackya");

        // githuby の後に BackSpace で y を消して打ち直しても崩れない
        var kBs = new CompositionTests.Keyboard();
        kBs.Type("githuby");
        kBs.Press(VirtualKeys.Back);
        kBs.Type("ya\n");
        Assert.Equal("githubや", string.Join("", kBs.Host.Output), "githuby → BS → ya でも githubや");

        // 守り: 日本語の n+ya/yu/yo・拗音・原動力・登竜門・法量・送料・英単語 backyard を壊さない
        Assert.Equal("しにゃ", Commit("shinya"), "shinya は日本語の拗音 (しにゃ) のまま");
        Assert.Equal("しにょう", Commit("shinyou"), "shinyou は日本語の拗音 (しにょう) のまま");
        Assert.Equal("しんや", Commit("shinnya"), "shinnya (深夜) は日本語のまま");
        Assert.Equal("はっぴゃく", Commit("happyaku"), "八百 は日本語のまま");
        Assert.Equal("さんびゃく", Commit("sanbyaku"), "三百 は日本語のまま");
        Assert.Equal("げんどうりょく", Commit("gendouryoku"), "原動力 は日本語のまま");
        Assert.Equal("とうりゅうもん", Commit("touryuumon"), "登竜門 は日本語のまま");
        Assert.Equal("ほうりょう", Commit("houryou"), "法量 は日本語のまま");
        Assert.Equal("そうりょう", Commit("souryou"), "送料 は日本語のまま");
        Assert.Equal("かけきんでりょうり", Commit("kakekinderyouri"), "kinder の誤分離をしない");
        Assert.Equal("backyard", Commit("backyard"), "backyard は 1 語の英語のまま");
    }

    [Test]
    public static void EnglishToEnglish_SplitsSafePairs_WithoutBreakingSokuonOrIdentifiers()
    {
        Assert.Equal("devとprod", Commit("devtoprod"), "devtoprod");
        Assert.Equal("rdsとredshift", Commit("rdstoredshift"), "rdstoredshift");

        // 守り: 日本語の促音 + 英単語 (きっと・ねっと・ちゃっと等) を壊さない (main と同じ結果)
        Assert.Equal("きっとpython", Commit("kittopython"), "きっとpython は促音日本語のまま");
        // 要件 183 で shop が英字になった (前は ねっとしょ)
        Assert.Equal("ねっとshop", Commit("nettoshop"), "nettoshop は netとshop に割らない");
        Assert.Equal("ちゃっとgpt", Commit("chattogpt"), "ちゃっとgpt は促音日本語のまま");

        // 守り: camelCase / PascalCase 識別子・英文脈・単一英単語・日本語を壊さない
        Assert.Equal("jsonToYaml", Commit("jsonToYaml"), "jsonToYaml は英語のまま");
        Assert.Equal("DevToProd", Commit("DevToProd"), "DevToProd は英語のまま");
        Assert.Equal("TextToSpeech", Commit("TextToSpeech"), "TextToSpeech は英語のまま");
        Assert.Equal("devtoprod", Commit("devtoprod", preceding: "deploy "), "英語の直後の文脈では分割しない");
        Assert.Equal("milestone", Commit("milestone"), "milestone は英語のまま");
        Assert.Equal("cartoon", Commit("cartoon"), "cartoon は英語のまま");
        Assert.Equal("desktop", Commit("desktop"), "desktop は英語のまま");
        Assert.Equal("ほんとうに", Commit("hontouni"), "本当に は日本語のまま");

        // 守り: Memory で日本語指定した語 (全体・部分語) を尊重する
        var mem = new LanguageMemory(null);
        mem.Remember("devtoprod", english: false);
        mem.Remember("rds", english: false);
        var savedMem = CompositionTests.Detector.Memory;
        CompositionTests.Detector.Memory = mem;
        try
        {
            Assert.True(Commit("devtoprod", languages: mem) != "devとprod", "Memory で全体が false 学習済みの語は 3 分割しない");
            Assert.True(Commit("rdstoredshift", languages: mem) != "rdsとredshift", "Memory で部分語が false 学習済みの語は 3 分割しない");
        }
        finally
        {
            CompositionTests.Detector.Memory = savedMem;
        }
    }
}
