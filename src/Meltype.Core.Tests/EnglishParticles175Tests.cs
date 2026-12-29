// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 175: 英単語の最後の s・c と は、d と で・です を分ける。打っている途中の割り直しと戻し。</summary>
internal static class EnglishParticles175Tests
{
    private static string Commit(CompositionTests.Keyboard k, string keys)
    {
        k.Type(keys + "\n");
        return k.Host.Document;
    }

    /// <summary>続きを打って別の英単語になったら、1 音に戻す。</summary>
    [Test]
    public static void LongerWord_JoinsAgain()
    {
        foreach (var word in new[] { "filesharing", "marshall", "harshest", "mechanic", "merchandise", "purchase", "overshadow", "usershape" })
            Assert.Equal(word, Commit(new CompositionTests.Keyboard(), word), word);
    }

    /// <summary>BackSpace で は を消すと英単語が残り、打ち直しても同じになる。</summary>
    [Test]
    public static void BackSpace_LeavesTheWord()
    {
        foreach (var (word, expected) in new[] { ("users", "usersは"), ("class", "classは"), ("mystic", "mysticは") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(word + "ha");
            Assert.Equal(expected, k.Showing, word);
            k.Press(VirtualKeys.Back);
            Assert.Equal(word, k.Showing, word + ": は を消す");
            k.Type("ha");
            Assert.Equal(expected, k.Showing, word + ": 打ち直す");
            k.Press(VirtualKeys.Back);
            Assert.Equal(word + "を", Commit(k, "wo"), word + ": を に替える");
        }
        var japanese = new CompositionTests.Keyboard();
        japanese.Type("kaisha");
        japanese.Press(VirtualKeys.Back);
        Assert.Equal("かい", japanese.Showing, "日本語は 1 音で消える");
    }

    /// <summary>後ろに日本語が続いても、Space の変換・ライブ変換でも、同じ所で分ける。</summary>
    [Test]
    public static void SentencesAndConversion()
    {
        foreach (var (keys, expected) in new[] { ("usershaooi", "usersはおおい"), ("usershatakai", "usersはたかい"), ("filesha3tsu", "filesは3つ"), ("tarrieddesuka", "tarriedですか"), ("kyouhausershausersha", "きょうはusersはusersは") })
            Assert.Equal(expected, Commit(new CompositionTests.Keyboard(), keys), keys);
        var live = new CompositionTests.Keyboard(live: true);
        Assert.Equal("usersは", Commit(live, "usersha"), "ライブ変換");
        var space = new CompositionTests.Keyboard();
        space.Type("usersha ");
        Assert.Equal("usersは", Commit(space, ""), "Space の変換");
    }

    /// <summary>日本語の語・日本語の語 + しゃ と、手動の判定では分けない。</summary>
    [Test]
    public static void Japanese_IsNotSplit()
    {
        foreach (var (keys, expected) in new[] { ("kaisha", "かいしゃ"), ("jitensha", "じてんしゃ"), ("jibunshaha", "じぶんしゃは"), ("densha", "でんしゃ"), ("beddodesu", "べっどです"), ("o-punsha", "おーぷんしゃ"), ("tonichatta", "とにちゃった"), ("himetesha", "ひめてしゃ"), ("tsutometedde", "つとめてっで"), ("hissha", "ひっしゃ"), ("konohisshaha", "このひっしゃは"),
                     ("karedemodeshabaru", "かれでもでしゃばる"), ("koredemodeshaberu", "これでもでしゃべる"), ("kamiganobiteshashin", "かみがのびてしゃしん"), ("comichan", "こみちゃん"), ("sonichanga", "そにちゃんが"), ("aromashawa-", "あろましゃわー"), ("monoreposhashin", "ものれぽしゃしん"),
                     ("kyouhaeventshashinwotoru", "きょうはeventしゃしんをとる"), ("groupshain", "groupしゃいん"), ("usershachoudesu", "userしゃちょうです"), ("teamshabette", "teamしゃべって"), ("usershakaijin", "userしゃかいじん"), ("eventshashinshuu", "eventしゃしんしゅう"), ("usershachousan", "userしゃちょうさん"), ("usershanaide", "userしゃないで") /* usershanai は要件 179 で usersはない */, ("panichan", "ぱにちゃん"), ("magichanga", "まぎちゃんが") })
            Assert.Equal(expected, Commit(new CompositionTests.Keyboard(), keys), keys);
    }

    /// <summary>URL・パスの中と、もとからの決まりで分けた略語 (vc|hairu、public|ha) は変えない。</summary>
    [Test]
    public static void UrlsAndAbbreviations_StayAsBefore()
    {
        foreach (var (keys, expected) in new[] { ("https://x.jp/usersha", "https://x.jp/usersha"), ("www.x.com/filesha", "www.x.com/filesha"), ("src/usersha", "src/usersha"), ("publicharts", "publicharts"), ("metrichart", "metrichart"), ("vchairu", "vcはいる") })
            Assert.Equal(expected, Commit(new CompositionTests.Keyboard(), keys), keys);
    }

    /// <summary>1 音確定 (Shift+↓) の後に続けて打っても、見えていた分け方を変えない。</summary>
    [Test]
    public static void ShiftDown_KeepsWhatWasShown()
    {
        var k = new CompositionTests.Keyboard();
        k.Type("usersha");
        k.Host.PhysicalShift = true;
        k.Press(VirtualKeys.Down);
        k.Host.PhysicalShift = false;
        k.Type("ooi\n");
        Assert.Equal("usersはおおい", k.Host.Document);
    }
}
