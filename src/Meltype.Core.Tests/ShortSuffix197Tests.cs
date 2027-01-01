// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 197 (案 B): 英字で終わる語のすぐ後ろの 用・版・付き・側・中 は、かな 3 文字以下でも、打っている途中の表示と Enter で漢字にする (iphoneようで → iphone用で)。
/// 決まりは <see cref="SuffixAfterWord.ShortForm"/> と、Zenzai が ON のときの ようで・ようも (<see cref="SuffixAfterWord.IsUseAfterLetters"/>)。
/// 変換エンジンの答えは、Mac の製品の経路で出た字 (2027-01-01) に合わせた。
/// </summary>
internal static class ShortSuffix197Tests
{
    private sealed class RecordedConverter(bool zenzai) : IKanjiConverter, ILearningConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["ようの"] = "ようの=用の", ["ように"] = "ように=ように", ["ようと"] = "ようと=用途", ["ようです"] = "ようです=ようです", ["ようでした"] = "ようでした=ようでした", ["ようでしょう"] = "ようでしょう=ようでしょう", ["よう、"] = "よう、=用、",
            ["ばん"] = "ばん=版", ["ばんを"] = "ばんを=版を", ["ばんが"] = "ばんが=版が", ["ばんの"] = "ばんの=版の", ["ばんや"] = "ばんや=番屋", ["ばんぐみ"] = "ばんぐみ=番組",
            ["つき"] = "つき=付き", ["つきの"] = "つきの=付きの", ["つきに"] = "つきに=付きに", ["つき。"] = "つき。=付き。", ["つきあう"] = "つきあう=付き合う",
            ["がわで"] = "がわで=側で", ["がわ"] = "がわ=側", ["ちゅう"] = "ちゅう=中", ["てきを"] = "てきを=敵を", ["てんは"] = "てんは=点は", ["さんの"] = "さんの=さんの", ["ようすは"] = "ようすは=様子は",
            ["かいぎようで"] = "かいぎ=会議|ようで=用で", ["かいぎようも"] = "かいぎ=会議|ようも=用も", ["かいぎようでつかう"] = "かいぎ=会議|ようで=用で|つかう=使う", ["かいぎようでは"] = "かいぎ=会議|ようでは=用では",
            // 頼み直すと、会議 に引かれて後ろの字まで変わる (公園 → 講演)
            ["かいぎようでこうえんをさがす"] = "かいぎ=会議|ようで=用で|こうえんを=講演を|さがす=探す",
            ["かいぎようです"] = "かいぎ=会議|ようです=用です", ["かいぎように"] = "かいぎ=会議|ように=用に",
        };

        // ようで・ようも は、Zenzai が ON だとかなのまま、OFF だと 用で・用も
        private static readonly Dictionary<string, (string On, string Off)> Differs = new(StringComparer.Ordinal)
        {
            ["ようで"] = ("ようで=ようで", "ようで=用で"), ["ようも"] = ("ようも=ようも", "ようも=用も"), ["ようでは"] = ("ようでは=ようでは", "ようでは=用では"),
            ["ようでこうえんをさがす"] = ("ようで=ようで|こうえんを=公園を|さがす=探す", "ようで=用で|こうえんを=公園を|さがす=探す"),
            ["ようでつかう"] = ("ようで=ようで|つかう=使う", "ようで=用で|つかう=使う"), ["ようが"] = ("ようが=用が", "ようが=洋画"),
        };

        public List<string> Asked { get; } = [];
        public List<string> Learned { get; } = [];
        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses) { lock (Learned) Learned.AddRange(clauses.Select(c => c.Text)); }
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Asked.Add(hiragana);
            var answer = Differs.TryGetValue(hiragana, out var two) ? zenzai ? two.On : two.Off : Answers.GetValueOrDefault(hiragana, hiragana + "=" + hiragana);
            return answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList();
        }
    }

    private static CompositionTests.Keyboard Keyboard(bool zenzai = true, bool live = true, ConversionHistory? history = null, RecordedConverter? converter = null, DictionarySuggestions? suggestions = null, params (string Reading, string Word)[] registered)
    {
        var words = new UserDictionary(null, builtIn: false);
        foreach (var (reading, word) in registered) Assert.True(words.Add(reading, word) is null, "登録できる: " + word);
        return new CompositionTests.Keyboard(live: live, history: history, userDictionary: words, converter: converter ?? new RecordedConverter(zenzai), suggestions: suggestions) { WideContext = zenzai };
    }

    /// <summary>打っている途中の表示と、Enter で確定した字が、どちらも expected。</summary>
    private static void Check(bool zenzai, params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = Keyboard(zenzai);
            k.Type(typed);
            Assert.Equal(expected, k.Host.View!.Text, $"{typed} の表示 (Zenzai {zenzai})");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, $"{typed} + Enter (Zenzai {zenzai})");
        }
    }

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req197_ShortSuffix_IsKanji_OnDisplayAndEnter()
    {
        foreach (var zenzai in new[] { true, false })
        {
            Check(zenzai,
                ("iphoneyoude", "iphone用で"), ("iphoneyoumo", "iphone用も"), ("iphoneyouno", "iphone用の"), ("iphoneyou,", "iphone用、"), ("PDFbannwo", "PDF版を"), ("iphonebann", "iphone版"), ("PDFtukino", "PDF付きの"),
                ("iphonetuki", "iphone付き"), ("iphonetuki.", "iphone付き。"), ("githubgawade", "github側で"), ("MTGtyuu", "MTG中"), ("100mltukino", "100ml付きの"));
        }
    }

    /// <summary>用で と出た後に続けて打っても、ようで に戻らない。Zenzai が OFF の答えにそろえる。</summary>
    [Test]
    public static void Req197_ZenzaiOn_YouDe_IsUse_EvenWhenContinued()
    {
        Check(zenzai: true, ("iphoneyoudetukau", "iphone用で使う"), ("iphoneyoudeha", "iphone用では"), ("iphoneyoudesikatukau", "iphone用でしかつかう"), ("iphoneyoudekouenwosagasu", "iphone用で公園を探す"));
        foreach (var typed in new[] { "iphoneyoude", "iphoneyoumo" })
        {
            var k = Keyboard(live: false);
            k.Type(typed + " \n");
            Assert.Equal(typed == "iphoneyoude" ? "iphone用で" : "iphone用も", k.Host.Document, typed + " + Space");
        }
    }

    /// <summary>後ろに英単語が続く形。表示・Enter・Space で同じ字 (要件 150)。</summary>
    [Test]
    public static void Req197_BeforeEnglish_SameOnDisplayEnterAndSpace()
    {
        foreach (var zenzai in new[] { true, false })
        {
            Check(zenzai, ("PDFbannwogithub", "PDF版をgithub"), ("iphoneyoudegithub", "iphone用でgithub"));
            foreach (var (typed, expected) in new[] { ("PDFbannwogithub", "PDF版をgithub "), ("iphoneyoudegithub", "iphone用でgithub ") })
            {
                var k = Keyboard(zenzai);
                k.Type(typed + " ");
                Assert.Equal(expected.TrimEnd(), k.Host.Document.TrimEnd(), $"{typed} + Space (Zenzai {zenzai})");
            }
        }
    }

    // ---- 変えない形 ----

    /// <summary>Space の答えが決めた字と違うもの (用途・番屋・敵・点) は、かなのまま。ように・ようです は 用 と見分けられない。</summary>
    [Test]
    public static void Req197_OtherAnswers_StayKana()
    {
        foreach (var zenzai in new[] { true, false })
        {
            Check(zenzai,
                ("iphoneyouni", "iphoneように"), ("iphoneyouto", "iphoneようと"), ("iphonebannya", "iphoneばんや"), ("PDFtekiwo", "PDFてきを"), ("iphonetennha", "iphoneてんは"), ("iphonesannno", "iphoneさんの"),
                ("iphoneyoudesu", "iphoneようです"), ("iphoneyoudesita", "iphoneようでした"), ("iphoneyoudesyou", "iphoneようでしょう"), ("iphonebanngumi", "iphone番組"), ("iphonetukiau", "iphone付き合う"), ("iphoneyousuha", "iphone様子は"), ("githubtukau", "githubつかう"), ("mp4bannno", "mp4ばんの"));
        }
        Check(zenzai: false, ("iphoneyouga", "iphoneようが"));
    }

    /// <summary>英字で終わる語の後ろでなければ、短い読みはかなのまま。</summary>
    [Test]
    public static void Req197_NotAfterLetters_StaysKana()
    {
        foreach (var zenzai in new[] { true, false }) Check(zenzai, ("youde", "ようで"), ("bannno", "ばんの"), ("tukini", "つきに"), ("gawade", "がわで"));
        var k = Keyboard();
        k.Host.PrecedingText = "iphone";
        k.Type("bannwo\n");
        Assert.Equal("ばんを", k.Host.Document[^3..], "先に確定した英単語の後ろは、今回は変えない");
    }

    /// <summary>登録した語の後ろ (香坂ようで) の答えは、Zenzai が ON でも変えない。数字で終わる語の後ろも。</summary>
    [Test]
    public static void Req197_ZenzaiOn_YouDe_OnlyAfterLetters()
    {
        foreach (var (typed, expected) in new[] { ("kousakayoude", "香坂ようで"), ("v2youde", "v2ようで") })
        {
            var k = Keyboard(live: false, registered: ("こうさか", "香坂"));
            k.Type(typed + " \n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    [Test]
    public static void Req197_LiveConversionOff_EnterIsUnchanged()
    {
        foreach (var (typed, expected) in new[] { ("iphoneyoude", "iphoneようで"), ("PDFbannwo", "PDFばんを") })
        {
            var k = Keyboard(live: false);
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    /// <summary>覚えた変換が決めた字と違えば、Enter はかなのまま (関係の無い所で覚えた 月 を出さない)。Space は覚えた字。</summary>
    [Test]
    public static void Req197_LearnedOtherWord_EnterStaysKana_SpaceKeepsLearned()
    {
        var history = new ConversionHistory(null);
        history.Remember("ばんが", "番が");
        history.Remember("つき", "月");
        foreach (var (typed, enter, space) in new[] { ("LINEbannga", "LINEばんが", "LINE番が"), ("AWStuki", "AWSつき", "AWS月") })
        {
            var k = Keyboard(history: history);
            k.Type(typed + "\n");
            Assert.Equal(enter, k.Host.Document, typed + " + Enter");
            k = Keyboard(history: history);
            k.Type(typed + " \n");
            Assert.Equal(space, k.Host.Document, typed + " + Space");
        }
    }

    [Test]
    public static void Req197_RegisteredOtherWord_EnterStaysKana_SpaceKeepsRegistered()
    {
        foreach (var (typed, expected) in new[] { ("AWStukini\n", "AWSつきに"), ("AWStukini \n", "AWS月に") })
        {
            var k = Keyboard(registered: ("つき", "月"));
            k.Type(typed);
            Assert.Equal(expected, k.Host.Document, typed.TrimEnd('\n') + " + Enter");
        }
    }

    /// <summary>登録した語で決めた字になるとき (エンジンの答えはかなのまま) も、後ろに英単語が続く形の Space は、見えている字のまま。</summary>
    [Test]
    public static void Req197_RegisteredSuffix_BeforeEnglish_SpaceKeepsShown()
    {
        var k = Keyboard(registered: ("ばん", "版"));
        k.Type("PDFbannhegithub");
        Assert.Equal("PDF版へgithub", k.Host.View!.Text);
        k.Type(" ");
        Assert.Equal("PDF版へgithub", k.Host.Document.TrimEnd());
    }

    /// <summary>かなに戻したときは、調べた答えの使った回数を数えない。決めた字を確定したときも、変換エンジンには覚えさせない (見ずに通した字を強めない)。</summary>
    [Test]
    public static void Req197_LookedUpAnswer_IsNotLearned()
    {
        var history = new ConversionHistory(null);
        history.Remember("ばんが", "番が");
        var used = history.Usage()["番が"];
        var suggestions = new DictionarySuggestions(null);
        var converter = new RecordedConverter(zenzai: true);
        var k = Keyboard(history: history, converter: converter, suggestions: suggestions);
        k.Type("LINEbannga\n");
        Assert.Equal("LINEばんが", k.Host.Document);
        Assert.Equal(used, history.Usage()["番が"], "番が の回数を足さない");
        Assert.Equal(0, suggestions.Count, "番が を登録の提案に数えない");
        k.Type("PDFbannwo\n");
        Assert.True(history.Get("ばんを") is null, "版を を覚えない");
        lock (converter.Learned) Assert.Equal(0, converter.Learned.Count, string.Join(",", converter.Learned));
    }

    /// <summary>決めた形でない短い読みは、打っている途中に変換エンジンへ頼まない (今までと同じ速さ)。</summary>
    [Test]
    public static void Req197_OtherShortReadings_AreNotAsked()
    {
        foreach (var typed in new[] { "iphonedake", "iphonesannno", "youde", "iphonewo" })
        {
            var converter = new RecordedConverter(zenzai: true);
            Keyboard(converter: converter).Type(typed);
            Assert.Equal(0, converter.Asked.Count, $"{typed}: " + string.Join(",", converter.Asked));
        }
    }
}
