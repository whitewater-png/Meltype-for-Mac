// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 068: 日本語のすぐ後ろの .NET (imatukutteru.NETno、kore.NETno) の . が句点になっていた (本家 #2660)。
/// 直る入力と、同じ形の守る入力 (文の区切りの .、ほかの大文字の語) を同じ場所に置く。
/// 文書: docs/requirements/068-dotnet-after-japanese.md、正解表: eval/cases/dotnet-068.tsv
/// </summary>
internal static class DotNetAfterJapanese068Tests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。返すのは (Enter の前の表示, Enter の後の確定)。</summary>
    private static (string Shown, string Committed) Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys);
            var shown = k.Host.Document + k.Showing;
            k.Type("\n");
            return (shown, k.Host.Document);
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    [Test]
    public static void Req068_DotNetAfterJapanese_KeepsHalfWidthDot()
    {
        foreach (var (typed, expected) in new[]
        {
            ("imatukutteru.NETno", "いまつくってる.NETの"),
            ("kore.NETno", "これ.NETの"),
            ("imatukutteru.NETnoba-jonntte", "いまつくってる.NETのばーじょんって"),
            ("kore.NET", "これ.NET"),
            ("kore.NETde", "これ.NETで"),
            ("kore.NETwotsukau", "これ.NETをつかう"),
            ("kore.NET8de", "これ.NET8で"),
            ("C#to.NETno", "C#と.NETの"),
            ("dotto.NETha", "どっと.NETは"),
        })
        {
            var (shown, committed) = Typed(typed);
            Assert.Equal(expected, committed, typed);
            // 打っている間に見えていたものと、Enter で入るものが同じ
            Assert.Equal(shown, committed, typed + " の表示");
        }
    }

    [Test]
    public static void Req068_SentenceDotAndOtherCapitalWords_StayAsBefore()
    {
        foreach (var (typed, expected) in new[]
        {
            // 文頭・英語の語の後ろ (前から崩れない形)
            (".NETno", ".NETの"), ("ASP.NETde", "ASP.NETで"), ("Node.jsde", "Node.jsで"),
            // 文の区切りの . は句点のまま
            ("kyouhaiitenki.ashitaha", "きょうはいいてんき。あしたは"), ("oyayubisifuto.kananyu", "おやゆびしふと。かなにゅ"),
            ("sore.Itsu", "それ。Itsu"), ("owari.Next", "おわり。Next"),
            // 大文字 3 文字の NET でない形 (打ちかけ・小文字入り・ほかの語) は今までどおり
            ("kore.N", "これ。N"), ("kore.NE", "これ。NE"), ("kore.Net", "これ。Net"), ("kore.PDFwo", "これ。PDFを"), ("sore.OKdesu", "それ。OKです"),
            // N・NE で始まるほかの大文字 3 文字 (E・T の比較を外す改造で落ちる。査読 1 周目)
            ("ikimasu.NTTno", "いきます。NTTの"), ("yatta.NEW", "やった。NEW"), ("ikimasu.NECno", "いきます。NECの"),
            // ET で終わるほかの大文字 3 文字 (N の比較を外す改造で落ちる。査読 2 周目)
            ("kore.GETno", "これ。GETの"), ("kore.SETde", "これ。SETで"),
            // 英字の語のすぐ後ろの .NET は名前の続き ('s・_) を切らない (前がかなの条件を外す改造で落ちる。査読 2 周目)
            ("I use ASP.NET's API", "I use ASP.NET's API"), ("ASP.NET's feature", "ASP.NET's feature"), ("ASP.NET_no", "ASP.NET_no"), ("ASP.NETflix", "ASP.NETflix"),
            // 英字の語・記号の後ろ、後ろが ' ・_ の形は今回の規則の外 (今の値。非目標)
            ("korehaASP.NETde", "これはASP。NETで"), ("(.NETno", "(。NETの"), ("C#.NETno", "C#。NETの"),
            ("kore.NET'sno", "これ。NET'sの"), ("kore.NET_no", "これ。NET_no"),
            // 文頭は今回の規則の外 (今の値。i > 0 を外す改造で落ちる)
            (".NETsugoi", "。NETすごい"),
            // 後ろに大文字が続く形 (別の語かもしれない) は今までどおり
            ("kore.NETWORK", "これ。NETWORK"), ("kore.NETFramework", "これ。NETFramework"),
        })
        {
            Assert.Equal(expected, Typed(typed).Committed, typed);
        }
    }

    [Test]
    public static void Req068_LowercaseEnglishAfterDotNet_AcceptedChange()
    {
        // 受け入れる変化の記録 (要件定義書): .NET で切るので、後ろに小文字で続けた英語の語は NET と 1 語にならない。
        // 前は これ。NETflix (NET から末尾まで 1 つの英語)。直すなら、この期待と要件定義書を一緒に変える。
        Assert.Equal("これ.NETfぃx", Typed("kore.NETflix").Committed, "kore.NETflix");
        Assert.Equal("これ.NETwork", Typed("kore.NETwork").Committed, "kore.NETwork");
    }

    [Test]
    public static void Req068_DotTurnsHalfWidth_WhenTIsTyped_AndBackWhenCapitalFollows()
    {
        // T を打ったところで . が半角になり、続けて大文字を打つと句点に戻る (打ち足すたびに決め直す)
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type("kore.NE");
            Assert.Equal("これ。NE", k.Host.Document + k.Showing, "kore.NE");
            k.Type("T");
            Assert.Equal("これ.NET", k.Host.Document + k.Showing, "kore.NET");
            k.Type("F");
            Assert.Equal("これ。NETF", k.Host.Document + k.Showing, "kore.NETF");
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }
}
