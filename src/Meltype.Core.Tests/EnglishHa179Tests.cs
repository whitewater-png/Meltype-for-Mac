// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 179: 英単語 + は の後ろに言葉が続いても分ける。しゃ・ちゃ から始まる語と、しゃ で終わる日本語は守る。</summary>
internal static class EnglishHa179Tests
{
    private static string Commit(string keys)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(keys + "\n");
        return k.Host.Document;
    }

    /// <summary>しゃい・しゃか・しゃこ・しゃつ とも読める続きでも、後ろの言葉が途中で切れるなら は で分ける。</summary>
    [Test]
    public static void WordsAfterHa_AreSplit()
    {
        foreach (var (keys, expected) in new[] { ("usershaii", "usersはいい"), ("usershakantan", "usersはかんたん"), ("usershakoko", "usersはここ"), ("usershatsukau", "usersはつかう"), ("usershatsukaeru", "usersはつかえる"),
                     ("usershataisetsu", "usersはたいせつ"), ("eventshakanousei", "eventsはかのうせい"), ("fileshaooi", "filesはおおい"), ("imageshahayai", "imagesははやい"), ("operationshakantan", "operationsはかんたん"), ("realistichatsumaranai", "realisticはつまらない"),
                     ("usershanai", "usersはない"), ("usershanaidesu", "usersはないです"), ("usershanaitoomou", "usersはないとおもう"), ("usershadou", "usersはどう"), ("usershadousuru", "usersはどうする"), ("usershadoudesuka", "usersはどうですか"), ("usershadouyatte", "usersはどうやって"), ("usershadounatta", "usersはどうなった"), ("usershanaiyo", "usersはないよ"), ("usershaitte", "usersはいって") })
            Assert.Equal(expected, Commit(keys), keys);
    }

    /// <summary>w で終わる英単語 + は (うぁ) も分け、what・whale などの英単語になったら戻す。</summary>
    [Test]
    public static void WordsEndingInW()
    {
        foreach (var (keys, expected) in new[] { ("viewha", "viewは"), ("windowhaooi", "windowはおおい"), ("drawhanai", "drawはない"), ("viewhatsukaenai", "viewはつかえない"), ("somewhat", "somewhat"), ("teamswhat", "teamswhat") })
            Assert.Equal(expected, Commit(keys), keys);
        var k = new CompositionTests.Keyboard();
        k.Type("viewha");
        k.Press(VirtualKeys.Back);
        Assert.Equal("view", k.Showing, "は だけ消える");
    }

    /// <summary>しゃ から始まる語が最後まで読めるときと、しゃ で終わる日本語は変えない。</summary>
    [Test]
    public static void ShaWords_StayJapanese()
    {
        foreach (var (keys, expected) in new[] { ("eventshashinten", "eventしゃしんてん"), ("officeshashoku", "officeしゃしょく"), ("eventshashingaii", "eventしゃしんがいい"), ("usershakaimondai", "userしゃかいもんだい"), ("usershaingairu", "userしゃいんがいる"),
                     ("companyshainshokudou", "companyしゃいんしょくどう"), ("teamshabetta", "teamしゃべった"), ("eventshashintte", "eventしゃしんって"), ("eventshashintakakatta", "eventしゃしんたかかった"), ("usersharyougawa", "userしゃりょうがわ"), ("eventshashubetsu", "eventしゃしゅべつ"), ("eventshashinyou", "eventしゃしんよう"),
                     ("usershanaide", "userしゃないで"), ("usershanaino", "userしゃないの"), ("officeshanaimuke", "officeしゃないむけ"), ("officeshanaimukeno", "officeしゃないむけの"), ("usershadouzoini", "userしゃどうぞいに"), ("usershanairiso-suwo", "userしゃないりそーすを"), ("postshadougawa", "postしゃどうがわ"), ("usershanaikiteiwo", "userしゃないきていを"), ("jitenshahayai", "じてんしゃはやい"), ("jibunshatakai", "じぶんしゃたかい"), ("kaishahaooi", "かいしゃはおおい") })
            Assert.Equal(expected, Commit(keys), keys);
    }
}
