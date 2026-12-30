// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 153: ヘボン式の tsu の t が、前の て・から・ます などとつながって英単語 (te|a|t = teat、ka|ra|t = karat、su|i|t = suit) になり、
/// たべteatすい・だkaratすくる と崩れるのを直す (案 B)。英単語の最後の t + s を つ にしない決まり (commitする) の例外を足した。
/// </summary>
internal static class TsuAfterTe153Tests
{
    private static string Committed(string typed)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    private static string? Showing(string typed)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(typed);
        return k.Showing;
    }

    private static void AllCommit(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Committed(typed), typed);
    }

    [Test]
    public static void Req153_AfterEndings_ReadsTsu() => AllCommit(
        // て + あつ・ねつ
        ("tabeteatsui", "たべてあつい"), ("itteatsui", "いってあつい"), ("kaeteatsumaru", "かえてあつまる"), ("tabetenetsuru", "たべてねつる"),
        // から + つ、から・たら・なら・より の途中から
        ("dakaratsukuru", "だからつくる"), ("kokokaratsuzuku", "ここからつずく"), ("dakarabatsugunn", "だからばつぐん"), ("tabetarabatsugunn", "たべたらばつぐん"),
        ("sorenarabatsugunn", "それならばつぐん"), ("maeyoriotsukai", "まえよりおつかい"),
        // ます・です + いつ
        ("tabemasuitsumo", "たべますいつも"), ("oishiidesuitsumo", "おいしいですいつも"),
        // た・な + うつ、ば + いつ・あつ、れば + いつ
        ("mitautsukushii", "みたうつくしい"), ("kireinautsukushii", "きれいなうつくしい"), ("ikebaitsumo", "いけばいつも"), ("ikebaatsui", "いけばあつい"),
        ("surebaitsumo", "すればいつも"), ("nakerebaitsumo", "なければいつも"),
        // でしょう・ましょう + つ、ません (n 1 つ) + つ
        ("deshoutsumari", "でしょうつまり"), ("ikimashoutsugi", "いきましょうつぎ"), ("sumimasentsumari", "すみませんつまり"), ("tabemasentsugi", "たべませんつぎ"));

    [Test]
    public static void Req153_WhileTyping_ShowsKana()
    {
        // s を打った所から かな のまま見える (前は だkarats・たべteats・たべまsuits)
        foreach (var (typed, expected) in new[]
        {
            ("dakarats", "だからts"), ("dakaratsu", "だからつ"), ("tabeteats", "たべてあts"), ("tabeteatsu", "たべてあつ"), ("tabemasuitsu", "たべますいつ"),
        })
            Assert.Equal(expected, Showing(typed), typed);
    }

    [Test]
    public static void Req153_English_Unchanged() => AllCommit(
        ("commitsuru", "commitする"), ("kyouhacommitsuru", "きょうはcommitする"), ("tabetecommitsuru", "たべてcommitする"), ("kyouharesetsuru", "きょうはresetする"),
        ("kyouhaeditsuru", "きょうはeditする"), ("kyouhaformatsuru", "きょうはformatする"), ("kyouhaeventsuru", "きょうはeventする"), ("formatsuru", "formatする"),
        // 語の頭の英単語
        ("karatsuru", "karatする"), ("teatsuru", "teatする"), ("suitsuru", "suitする"), ("shoutsuru", "shoutする"), ("sentsuru", "sentする"),
        // 前の言葉が違えば英単語のまま (きょうは + suit・shout・sent)、綴りが違う (carat)、一覧に入れなかった形 (neat・goat)
        ("kyouhasuitsuru", "きょうはsuitする"), ("kyouhashoutsuru", "きょうはshoutする"), ("kyouhasentsuru", "きょうはsentする"), ("kyouhacaratsuru", "きょうはcaratする"),
        ("kyouhaneatsuru", "きょうはneatする"), ("korewogoatsuru", "これをgoatする"),
        // した・された の後ろ、大文字を含む綴り
        ("atodeshoutsareta", "あとでshoutされた"), ("imasuitshita", "いまsuitした"), ("atodeShoutsuru", "あとでShoutする"), ("korehaTeatsuru", "これはTeatする"), ("imaSentsuru", "いまSentする"), ("kyouhakaratSuru", "きょうはkaratする"), ("atodeshoutSuru", "あとでshoutする"),
        // 前の字が かな でない (略語の AI)、残り + つ が日本語の読みの頭でない (て + んつ)
        ("AIkaratsuru", "AIkaratする"), ("kyouhatentsuru", "きょうはtentする"));

    [Test]
    public static void Req153_KnownLoss_EnglishRightAfterKana() => AllCommit(
        // 受け入れた損 (リョウさん 2026-12-27「案 B で承認」) だった形。要件 183 で多くが英単語のままになった
        // (前は きょうはからつる・きょうはからts・きょうはてねts・たべてばいつる・きょうはばits・あとでしょうつる・あとでしょうts・いますいつる・だからばts)。
        // 要件 184 で、かなの途中 (karat|suru) では切りにくくしたので、kyouhakaratsuru は きょうはからつる に戻った
        // 今も損なのは kyouhateats・imasuits・imasentsuru (期待値は今の出力で、望ましい出力ではない)
        ("kyouhakaratsuru", "きょうはからつる"), ("kyouhakarats", "きょうはkarats"), ("kyouhateats", "きょうはてあて"), ("kyouhatenets", "きょうはtenets"),
        ("tabetebaitsuru", "たべてbaitする"), ("kyouhabaits", "きょうはbaits"), ("atodeshoutsuru", "あとでshoutする"), ("atodeshouts", "あとでshouts"),
        ("imasuitsuru", "いまsuitする"), ("imasuits", "いますits"), ("dakarabats", "だからbats"), ("imasentsuru", "いませんつる"));

    /// <summary>同梱の一覧に、macOS のスペルチェッカーだけが英単語と答える綴りを足したもの。</summary>
    private sealed class ExtraWordsChecker(params string[] words) : IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string lower) => words.Contains(lower) || BuiltInWordChecker.Shared.IsWord(lower);
    }

    [Test]
    public static void Req153_WordsOnlyMacKnows()
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = new ExtraWordsChecker("rebait", "baat", "naut", "rabat", "tenet", "taut", "huts");
        try
        {
            AllCommit(
                // れば + いつ: bait は長い英単語 rebait の終わりでもあるが、日本語として読む
                ("surebaitsumo", "すればいつも"), ("nakerebaitsumo", "なければいつも"), ("dekirebaitsuka", "できればいつか"), ("ikebaatsui", "いけばあつい"), ("kireinautsukushii", "きれいなうつくしい"),
                ("dakarabatsugunn", "だからばつぐん"), ("tabetarabatsugunn", "たべたらばつぐん"), ("sorenarabatsugunn", "それならばつぐん"),
                // 語の頭の rebait は英単語のまま。かなの後ろは受け入れた損 (huts は要件 183 で英字になった。前は たべればふts)
                ("rebaitsuru", "rebaitする"), ("kyouharebaitsuru", "きょうはればいつる"), ("taberebahuts", "たべればhuts"));
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }
}
