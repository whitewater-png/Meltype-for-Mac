// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 193: Zenzai が ON のとき、登録した語・英単語のすぐ後ろの 版・用・付き・的・氏・たち・くん を、別の字に変換しない (iphone月だった → iphone付きだった)。
/// 決まりは <see cref="SuffixAfterWord"/>。変換エンジンの答えは、本物の azooKey (Zenzai ON) から写した。「月はじめの」と「し、」から後ろは今のモデル、ほかは要件 193 の混ぜたモデル。文脈つきの答えは、鍵の頭に文脈を付けた。
/// </summary>
internal static class SuffixWithZenzai193Tests
{
    private const string Lecture = "教授が学会で話す。";

    private sealed class RecordedConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["つき"] = "つき=月", ["がめんつき"] = "がめん=画面|つき=付き", ["つきだった"] = "つきだった=月だった", ["がめんつきだった"] = "がめん=画面|つきだった=付きだった",
            ["つきから"] = "つきから=月から", ["がめんつきから"] = "がめん=画面|つきから=付きから",
            ["ばんとの"] = "ばんとの=バントの", ["にほんごばんとの"] = "にほんごばんとの=日本語版との", ["ばんからの"] = "ばんからの=バンカラの", ["にほんごばんからの"] = "にほんごばんからの=日本語版からの",
            ["ようだけ"] = "ようだけ=ようだけ", ["かいぎようだけ"] = "かいぎ=会議|ようだけ=用だけ", ["ようからの"] = "ようからの=洋からの", ["かいぎようからの"] = "かいぎ=会議|ようからの=用からの",
            ["ようさむねいる"] = "よう=よう|さむねいる=サムネイル", ["かいぎようさむねいる"] = "かいぎ=会議|よう=用|さむねいる=サムネイル",
            ["しです"] = "しです=しです", ["たなかしです"] = "たなか=田中|しです=氏です", ["くんでした"] = "くんでした=組んでした", ["たなかくんでした"] = "たなかくんでした=田中くんでした",
            ["たち、"] = "たち、=立ち、", ["たなかたち、"] = "たなかたち、=田中たち、", ["てきだった"] = "てきだった=敵だった", ["せいじてきだった"] = "せいじてきだった=政治的だった",
            ["つきはじめの"] = "つきはじめの=月はじめの", ["がめんつきはじめの"] = "がめん=画面|つき=付き|はじめの=初めの", ["つきに1000えん"] = "つきに=月に|1000=1000|えん=円", ["がめんつきに1000えん"] = "がめん=画面|つきに=付きに|1000=1000|えん=円",
            ["ように"] = "ように=ように", ["かいぎように"] = "かいぎ=会議|ように=用に", ["ようが"] = "ようが=洋画", ["かいぎようが"] = "かいぎ=会議|ようが=用が",
            ["くんで"] = "くんで=組んで", ["たなかくんで"] = "たなかくんで=田中くんで", ["がわは"] = "がわは=川は", ["かいしゃがわは"] = "かいしゃがわは=会社側は", ["さんは"] = "さんは=山は", ["たなかさんは"] = "たなかさんは=田中さんは",
            ["し、"] = "し、=し、", ["たなかし、"] = "たなか=田中|し、=氏、", ["てきがおおすぎる"] = "てき=敵|がおおすぎる=が多すぎる", ["せいじてきがおおすぎる"] = "せいじてき=政治的|がおおすぎる=が多すぎる",
            ["てきだらけ"] = "てきだらけ=敵だらけ", ["せいじてきだらけ"] = "せいじてきだらけ=政治的だらけ", ["たちはだかる"] = "たちはだかる=立ちはだかる", ["たなかたちはだかる"] = "たなかたちはだ=田中たちはだ|かる=軽",
            ["ようだけど"] = "ようだけど=ようだけど", ["かいぎようだけど"] = "かいぎ=会議|ようだけど=用だけど",
            ["てきだけ"] = "てきだけ=敵だけ", ["せいじてきだけ"] = "せいじてきだけ=政治的だけ", ["てきだけど"] = "てきだけど=的だけど", ["ようやっと"] = "ようやっと=ようやっと", ["かいぎようやっと"] = "かいぎ=会議|ようやっと=用やっと",
            ["つきからのこうえんで"] = "つきから=月から|のこうえんで=の公演で", ["がめんつきからのこうえんで"] = "がめん=画面|つきから=付きから|のこうえんで=の公演で",
            [Lecture + "つきからのこうえんで"] = "つきからの=月からの|こうえんで=講演で", [Lecture + "がめんつきからのこうえんで"] = "がめん=画面|つきからの=付きからの|こうえんで=講演で",
        };

        private static readonly string[] Heads = ["A", "たなか", "にほんご", "かいぎ", "がめん", "せいじ"];

        public List<string> Asked { get; } = [];
        public int AskedAgain => Asked.Count(r => Heads.Any(head => r.Length > head.Length && r.StartsWith(head, StringComparison.Ordinal)));
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Asked.Add(hiragana);
            return Answers.TryGetValue(context + hiragana, out var answer) || Answers.TryGetValue(hiragana, out answer)
                ? answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList()
                : [new(hiragana, hiragana)];
        }
    }

    private static CompositionTests.Keyboard Keyboard(RecordedConverter converter, bool zenzai = true, ConversionHistory? history = null)
    {
        var words = new UserDictionary(null, builtIn: false);
        foreach (var (reading, word) in new[] { ("こうさか", "香坂"), ("ゆーちゅーぶ", "YouTube"), ("つくば", "筑波") }) Assert.True(words.Add(reading, word) is null, "登録できる: " + word);
        return new CompositionTests.Keyboard(live: false, history: history, userDictionary: words, converter: converter) { WideContext = zenzai };
    }

    private static void All(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = Keyboard(new RecordedConverter());
            k.Type(typed + " \n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req193_SuffixAfterEnglishWord() =>
        All(
            ("iphonetukidatta", "iphone付きだった"), ("PDFtukikara", "PDF付きから"), ("iphonebanntono", "iphone版との"), ("PDFbannkarano", "PDF版からの"), ("iphoneyoudake", "iphone用だけ"),
            ("iphoneyoukarano", "iphone用からの"), ("githubtekidatta", "github的だった"));

    [Test]
    public static void Req193_SuffixAfterRegisteredWord() =>
        All(
            ("yu-tyu-butukidatta", "YouTube付きだった"), ("yu-tyu-buyoudake", "YouTube用だけ"), ("yu-tyu-buyousamuneiru", "YouTube用サムネイル"), ("kousakasidesu", "香坂氏です"), ("kousakakunndesita", "香坂くんでした"),
            ("kousakatati,", "香坂たち、"));

    // ---- 変えない形 ----

    /// <summary>ように は 用に と、洋画・組んで は 用が・くんで と見分けられない。さん・側 は、直すと山と川の名前が崩れる。</summary>
    [Test]
    public static void Req193_AmbiguousAnswers_AreKept() =>
        All(
            ("iphoneyouni", "iphoneように"), ("Netflixyouga", "Netflix洋画"), ("kousakakunnde", "香坂組んで"), ("tukubagawaha", "筑波川は"), ("tukubasannha", "筑波山は"), ("iphonetukihajimeno", "iphone月はじめの"),
            ("iphonetukini1000enn", "iphone月に1000円"));

    /// <summary>動詞の し (download し、)、本物の 敵、立ちはだかる、ようだけど。査読で見つかった形。</summary>
    [Test]
    public static void Req193_OrdinaryWords_AreKept() =>
        All(
            ("downloadsi,", "downloadし、"), ("kousakasi,", "香坂し、"), ("AItekigaoosugiru", "AI敵が多すぎる"), ("NPCtekidarake", "NPC敵だらけ"), ("iphonetatihadakaru", "iphone立ちはだかる"), ("iphoneyoudakedo", "iphoneようだけど"),
            ("AItekidake", "AI敵だけ"), ("AItekidakedo", "AI的だけど"), ("iphoneyouyatto", "iphoneようやっと"));

    /// <summary>頼み直すときも同じ文脈を渡す。渡さないと、後ろの 講演 が 公演 に変わる。</summary>
    [Test]
    public static void Req193_AsksAgain_WithTheSameContext()
    {
        var k = Keyboard(new RecordedConverter());
        k.Host.PrecedingText = Lecture;
        k.Type("PDFtukikaranokouennde \n");
        Assert.Equal("PDF付きからの講演で", k.Host.Document);
    }

    [Test]
    public static void Req193_KeptAnswers_AreNotAskedAgain()
    {
        foreach (var typed in new[] { "iphoneyouni", "tukubagawaha", "tukubasannha", "iphonetukihajimeno", "tukidatta" })
        {
            var converter = new RecordedConverter();
            Keyboard(converter).Type(typed + " ");
            Assert.Equal(0, converter.AskedAgain, $"{typed}: 余分に頼まない: " + string.Join(",", converter.Asked));
        }
    }

    /// <summary>Zenzai が OFF のときの決まり (要件 152) は変えない: 頭は A のままで、かなの ようだけ・しです は頼み直さない。</summary>
    [Test]
    public static void Req193_ZenzaiOff_IsUnchanged()
    {
        foreach (var (typed, expected) in new[] { ("iphoneyoudake", "iphoneようだけ"), ("kousakasidesu", "香坂しです"), ("kousakakunndesita", "香坂組んでした"), ("yu-tyu-buyousamuneiru", "YouTubeようサムネイル") })
        {
            var converter = new RecordedConverter();
            var k = Keyboard(converter, zenzai: false);
            k.Type(typed + " \n");
            Assert.Equal(expected, k.Host.Document, typed);
            Assert.Equal(0, converter.Asked.Count(r => r.StartsWith("かいぎ", StringComparison.Ordinal) || r.StartsWith("たなか", StringComparison.Ordinal)), typed);
        }
    }

    /// <summary>月はじめの は、Zenzai が OFF でも頼み直さない (付きはじめの になっていた)。</summary>
    [Test]
    public static void Req193_BeginningOfMonth_IsKept_ZenzaiOff()
    {
        var converter = new RecordedConverter();
        Keyboard(converter, zenzai: false).Type("iphonetukihajimeno ");
        Assert.Equal(0, converter.AskedAgain, "余分に頼まない: " + string.Join(",", converter.Asked));
    }

    /// <summary>自分で選んで覚えた変換が先。</summary>
    [Test]
    public static void Req193_LearnedWord_ComesFirst()
    {
        var history = new ConversionHistory(null);
        history.Remember("つきだった", "月だった");
        var k = Keyboard(new RecordedConverter(), history: history);
        k.Type("iphonetukidatta \n");
        Assert.Equal("iphone月だった", k.Host.Document);
    }
}
