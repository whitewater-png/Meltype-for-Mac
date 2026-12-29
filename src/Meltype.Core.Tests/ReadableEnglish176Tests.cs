// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>要件 176: ローマ字として最後まで読める英単語 (fire・orange) を英語にする。日本語の途中によく現れる綴り (cope) は、入力の先頭と英語の後ろでだけ。</summary>
internal static class ReadableEnglish176Tests
{
    private static void Check(params (string Keys, string Expected)[] rows)
    {
        var saved = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            foreach (var (keys, expected) in rows)
            {
                var k = new CompositionTests.Keyboard();
                k.Type(keys + "\n");
                Assert.Equal(expected, k.Host.Document, keys);
            }
        }
        finally { CompositionTests.Detector.SpellChecker = saved; }
    }

    [Test]
    public static void ReadableWords_StayEnglish() => Check(
        ("orangega", "orangeが"), ("negationwo", "negationを"), ("nationno", "nationの"), ("define", "define"),
        ("korehaorangedesu", "これはorangeです"), ("kononationwo", "このnationを"));

    [Test]
    public static void HeadOnlyWords_AreEnglishAtTheHead_AndKanaInsideJapanese() => Check(
        ("reasonwo", "reasonを"), ("firega", "fireが"), ("korehafirewo", "これはふぃれを"),
        ("koreasonde", "これあそんで"), ("sorewomannindensha", "それをまんいんでんしゃ"), ("ouensureba", "おうえんすれば"));

    /// <summary>日本語の途中・前後に偶然その綴りが現れても、日本語のまま。</summary>
    [Test]
    public static void Japanese_IsKept() => Check(
        ("imagenzai", "いまげんざい"), ("hirometesou", "ひろめてそう"), ("sodatsu", "そだつ"), ("sagasu", "さがす"), ("kikaserareru", "きかせられる"), ("kakete", "かけて"),
        ("wasuretaindesu", "わすれたいんです"), ("korefusegu", "これふせぐ"), ("nakerebasinpai", "なければしんぱい"), ("yuuchangenki", "ゆうちゃんげんき"), ("githubdevote", "githubでvote"),
        ("yaharisenni", "やはりせんい"), ("madamezashimasu", "まだめざします"), ("kyouhaleft", "きょうはleft"), ("soredeline", "それでline"));

    /// <summary>「ん」を n 1 つで打ち、助詞や次の語につなぐ形 (raion|to、dezain|sureba) に、偶然その綴り (onto・insure) が現れても、日本語のまま。</summary>
    [Test]
    public static void SingleN_BeforeTheNextWord_IsKept() => Check(
        ("raionto", "らいおんと"), ("unto", "うんと"), ("ontowo", "おんとを"), ("dezainsureba", "でざいんすれば"), ("daunsureba", "だうんすれば"),
        ("ku-ponchoudai", "くーぽんちょうだい"), ("koufungimi", "こうふんぎみ"), ("hyoujuntaiou", "ひょうじゅんたいおう"), ("ressunken", "れっすんけん"),
        ("mangekyou", "まんげきょう"), ("rinseki", "りんせき"), ("banjoude", "ばんじょうで"), ("tendonwo", "てんどんを"), ("sundaeki", "すんだえき"));

    /// <summary>readings.txt に無い日本語 (地名・人名・外来語・複合語・活用)。査読で崩れが見つかった形。</summary>
    [Test]
    public static void NamesLoanwordsAndCompounds_AreKept() => Check(
        ("mikeikendesu", "みけいけんです"), ("domeinmei", "どめいんめい"), ("marinasantoaimasita", "まりなさんとあいました"), ("takenkara", "たけんから"),
        ("teasegahidoi", "てあせがひどい"), ("womanzokusaseru", "をまんぞくさせる"), ("womendouni", "をめんどうに"), ("aromanoiikaori", "あろまのいいかおり"),
        ("koubesidesu", "こうべしです"), ("numadudesu", "ぬまづです"), ("yomundane", "よむんだね"), ("kouengagetsuyou", "こうえんがげつよう"),
        ("insidento", "いんしでんと"), ("sofutoweagainsuto-ru", "そふとうぇあがいんすとーる"), ("giachenji", "ぎあちぇんじ"),
        // 「けん」を nn で打ち、母音・や行が続く形 (awaken + n と分けない)
        ("kanagawakennyokohamasi", "かながわけんよこはまし"), ("kanagawakennatugisi", "かながわけんあつぎし"), ("hiraisinnyoke", "ひらいしんよけ"), ("juurottennijou", "じゅうろってんいじょう"));

    /// <summary>機能語 + 語、語 + 宛て・んだよ など、ふつうの文のつなぎ目に、偶然その綴り (bison・senate) が現れても、日本語のまま。</summary>
    [Test]
    public static void SeamsInOrdinarySentences_AreKept() => Check(
        ("nanibibittendayo", "なにびびってんだよ"), ("konoyounawarekata", "このようなわれかた"), ("pureentori-", "ぷれえんとりー"), ("oyobisongaibaishou", "およびそんがいばいしょう"),
        ("nituitemizennni", "についてみぜんに"), ("amaritimeiteki", "あまりちめいてき"), ("kyousituateni", "きょうしつあてに"), ("musennatede", "むせんあてで"),
        ("rebateiu", "ればていう"), ("metabooi", "めたぼおい"), ("futonnageru", "ふとんあげる"), ("kinouattainsidento", "きのうあったいんしでんと"), ("tukattainnyou", "つかったいんよう"));

    [Test]
    public static void Lists_AreWellFormed()
    {
        var head = Detection.DictionarySource.Load("english-readable-head.txt", null).ToList();
        var all = Detection.DictionarySource.Load("english-readable.txt", null).ToHashSet();
        Assert.True(head.Count > 100, "読み込まれている: " + head.Count);
        Assert.Equal(head.Count, head.Distinct().Count(), "重複が無い");
        foreach (var word in head)
        {
            Assert.True(word.Length >= 4 && word.All(char.IsAsciiLetterLower) && CompositionTests.Detector.Romaji.AnalyzeFragment(word).IsValid, "4 文字以上で、ローマ字として読める: " + word);
            Assert.True(!all.Contains(word), "どこでも英語にする一覧と重ならない: " + word);
        }
    }
}
