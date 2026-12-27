// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 152: 登録した語 (香坂)・同梱の語句 (食事)・英単語 (PDF) のすぐ後ろの さん・様・版・用・中・付き などを、別の字に変換しない (香坂山は → 香坂さんは)。
/// 変換エンジンの答えは、2026-12-27 に本物の azooKey (学習なし・Zenzai OFF) が返した文節をそのまま写したもの。A・たなか・登録した語の読みで始まる読みは、それを頭に付けて頼んだときの答え。
/// </summary>
internal static class SuffixAfterWord152Tests
{
    /// <summary>本物の答えを写した変換エンジン。頼まれた読みを覚える。表に無い読みは、かなのまま 1 文節で返す。</summary>
    private sealed class RecordedConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["さ"] = "さ=差", ["Aさん"] = "Aさん=Aさん", ["こうさかさん"] = "こうさかさん=香坂さん", ["しゅうさん"] = "しゅうさん=シュウ酸", ["さん"] = "さん=山", ["Aさんは"] = "Aさんは=Aさんは", ["こうさかさんは"] = "こうさかさんは=香坂さんは", ["ふじさんは"] = "ふじさんは=富士山は",
            ["さんは"] = "さんは=山は", ["Aさんと"] = "Aさんと=Aさんと", ["こうさかさんと"] = "こうさかさんと=香坂さんと", ["さんと"] = "さんと=サント", ["Aさんに"] = "Aさんに=Aさんに", ["こうさかさんに"] = "こうさかさんに=香坂さんに", ["あそさんに"] = "あそさんに=阿蘇山に",
            ["つくばさんに"] = "つくばさんに=筑波山に", ["さんに"] = "さんに=山に", ["Aさんから"] = "Aさんから=Aさんから", ["こうさかさんから"] = "こうさかさんから=香坂さんから", ["つくばさんから"] = "つくばさんから=筑波山から", ["さんから"] = "さんから=山から", ["Aさんまで"] = "Aさんまで=Aさんまで",
            ["こうさかさんまで"] = "こうさかさんまで=香坂さんまで", ["さんまで"] = "さんまで=サンマで", ["Aさんだ"] = "Aさんだ=Aさんだ", ["こうさかさんだ"] = "こうさかさんだ=香坂さんだ", ["さんだ"] = "さんだ=3打", ["Aさんの"] = "Aさんの=Aさんの", ["こうさかさんの"] = "こうさかさんの=香坂さんの",
            ["さんの"] = "さんの=山の", ["Aさんのい"] = "Aさん=Aさん|のい=の意", ["こうさかさんのい"] = "こうさかさん=香坂さん|のい=の意", ["さんのい"] = "さん=山|のい=の意", ["Aさんのいけ"] = "Aさんの=Aさんの|いけ=イケ", ["こうさかさんのいけ"] = "こうさかさんの=香坂さんの|いけ=イケ",
            ["さんのいけ"] = "さんの=山の|いけ=イケ", ["Aさんのいけん"] = "Aさん=Aさん|のいけん=の意見", ["こうさかさんのいけん"] = "こうさかさん=香坂さん|のいけん=の意見", ["さんのいけん"] = "さん=山|のいけん=の意見", ["Aさまに"] = "A=A|さまに=様に", ["さまに"] = "さまに=様似",
            ["Aし"] = "A=A|し=氏", ["たなかし"] = "たなか=田中|し=氏", ["し"] = "し=し", ["Aしは"] = "A=A|しは=氏は", ["たなかしは"] = "たなか=田中|しは=氏は", ["しは"] = "しは=子は", ["Aしについて"] = "A=A|し=誌|について=について",
            ["たなかしについて"] = "たなか=田中|し=氏|について=について", ["しについて"] = "し=子|について=について", ["Aさんにはなした"] = "Aさん=Aさん|にはなした=に話した", ["たなかさんにはなした"] = "たなかさん=田中さん|にはなした=に話した", ["さんにはなした"] = "さん=山|にはなした=に話した",
            ["Aしゅうさん"] = "A=A|しゅうさん=集さん", ["たなかしゅうさん"] = "たなか=田中|しゅうさん=シュウさん", ["ゆーちゅ"] = "ゆーちゅ=ゆーちゅ", ["ゆーちゅー"] = "ゆーちゅー=ゆーチュー", ["ば"] = "ば=場", ["Aばん"] = "A=A|ばん=版", ["ばん"] = "ばん=番",
            ["Aばんの"] = "A=A|ばんの=版の", ["ばんの"] = "ばんの=番の", ["Aばんと"] = "A=A|ばんと=版と", ["ばんと"] = "ばんと=バント", ["Aばんから"] = "A=A|ばんから=版から", ["ばんから"] = "ばんから=バンカラ", ["よ"] = "よ=よ", ["Aよう"] = "A=A|よう=用",
            ["よう"] = "よう=葉", ["Aようの"] = "A=A|ようの=用の", ["ようの"] = "ようの=葉の", ["Aようは"] = "A=A|ようは=用は", ["ようは"] = "ようは=要は", ["Aちゅうに"] = "A=A|ちゅうに=中に", ["ちゅうに"] = "ちゅうに=中2", ["Aちゅうは"] = "A=A|ちゅうは=中は",
            ["ちゅうは"] = "ちゅうは=中波", ["Aちゅうを"] = "A=A|ちゅうを=中を", ["ちゅうを"] = "ちゅうを=注を", ["つ"] = "つ=つ", ["Aつき"] = "A=A|つき=付き", ["つき"] = "つき=月", ["Aつきの"] = "A=A|つきの=付きの", ["つきの"] = "つきの=月の",
            ["Aつきのぷ"] = "A=A|つきのぷ=付きのぷ", ["つきのぷ"] = "つきのぷ=月のぷ", ["Aつきのぷら"] = "A=A|つきの=付きの|ぷら=プラ", ["つきのぷら"] = "つきの=月の|ぷら=プラ", ["Aつきのぷらん"] = "A=A|つきの=付きの|ぷらん=プラン", ["つきのぷらん"] = "つきの=月の|ぷらん=プラン",
            ["Aたちは"] = "Aたちは=Aたちは", ["たちは"] = "たちは=質は", ["Aがわは"] = "A=A|がわは=側は", ["こうさかがわは"] = "こうさか=高坂|がわは=側は", ["すみだがわは"] = "すみだがわは=隅田川は", ["がわは"] = "がわは=川は", ["Aてきには"] = "A=A|てきには=的には",
            ["てきには"] = "てきには=敵には", ["Aつきのりょうきん"] = "A=A|つき=付き|のりょうきん=の料金", ["つきのりょうきん"] = "つき=月|のりょうきん=の料金", ["Aつきで"] = "A=A|つきで=付きで", ["つきで"] = "つきで=月で", ["Aつきで3000えん"] = "A=A|つきで=付きで|3000=3000|えん=円",
            ["つきで3000えん"] = "つきで=月で|3000=3000|えん=円", ["Aつきで500"] = "A=A|つきで500=付きで500", ["つきで500"] = "つきで500=月で500", ["Aつきで500えん"] = "A=A|つきで500=付きで500|えん=円", ["つきで500えん"] = "つきで500=月で500|えん=円",
            ["16"] = "16=16", ["15ようの"] = "15=15|ようの=用の", ["Aさんのちょうじょうからみえたけしき"] = "Aさん=Aさん|のちょう=の超|じょうから=上から|みえた=見えた|けしき=景色", ["つくばさんのちょうじょうからみえたけしき"] = "つくばさん=筑波山|のちょう=の超|じょうから=上から|みえた=見えた|けしき=景色",
            ["さんのちょうじょうからみえたけしき"] = "さんの=山の|ちょうじょうから=頂上から|みえた=見えた|けしき=景色", ["Aさんかする"] = "A=A|さんかする=参加する", ["さんかする"] = "さんかする=参加する", ["Aさんにん"] = "A=A|さんにん=3人", ["さんにん"] = "さんにん=3人",
            ["Aばんぐみ"] = "A=A|ばんぐみ=番組", ["ばんぐみ"] = "ばんぐみ=番組", ["Aばんごう"] = "A=A|ばんごう=番号", ["ばんごう"] = "ばんごう=番号", ["Aようぼう"] = "A=A|ようぼう=要望", ["ようぼう"] = "ようぼう=要望", ["Aちゅうい"] = "A=A|ちゅうい=注意",
            ["ちゅうい"] = "ちゅうい=注意", ["Aつきみ"] = "A=A|つきみ=月見", ["つきみ"] = "つきみ=月見", ["Aつきあい"] = "A=A|つきあい=付き合い", ["つきあい"] = "つきあい=付き合い", ["Aしごと"] = "A=A|しごと=仕事", ["たなかしごと"] = "たなか=田中|しごと=仕事",
            ["しごと"] = "しごと=仕事", ["Aしま"] = "A=A|しま=島", ["たなかしま"] = "たなか=田中|しま=島", ["しま"] = "しま=島", ["Aしました"] = "A=A|しました=しました", ["たなかしました"] = "たなか=田中|しました=しました", ["しました"] = "しました=しました",
            ["Aようがく"] = "A=A|ようがく=洋楽", ["ようがく"] = "ようがく=洋楽", ["Aように"] = "A=A|ように=用に", ["ように"] = "ように=ように", ["Aたちば"] = "A=A|たちば=立場", ["たちば"] = "たちば=立場", ["Aてきとう"] = "A=A|てきとう=適当", ["てきとう"] = "てきとう=適当",
            ["Aさんこう"] = "A=A|さんこう=3校", ["さんこう"] = "さんこう=参考", ["Aようも"] = "Aようも=Aようも", ["ようも"] = "ようも=葉も", ["Aちゅうにの"] = "A=A|ちゅうにの=中にの", ["ちゅうにの"] = "ちゅうにの=中2の", ["Aちゅうにで"] = "A=A|ちゅう=中|にで=に出",
            ["ちゅうにで"] = "ちゅうにで=中2で", ["Aつきに1000えん"] = "A=A|つきに=付きに|1000=1000|えん=円", ["つきに1000えん"] = "つきに=月に|1000=1000|えん=円", ["Aつきに"] = "A=A|つきに=付きに", ["つきに"] = "つきに=月に", ["Aつきに3"] = "A=A|つきに3=付きに3",
            ["つきに3"] = "つきに3=月に3", ["Aつきに3ぼん"] = "A=A|つきに3=付きに3|ぼん=本", ["つきに3ぼん"] = "つきに3=月に3|ぼん=本", ["Aつきをみる"] = "A=A|つき=付き|をみる=を見る", ["つきをみる"] = "つき=月|をみる=を見る", ["Aばんに"] = "A=A|ばんに=版に",
            ["ばんに"] = "ばんに=番に", ["Aばんまで"] = "A=A|ばんまで=版まで", ["ばんまで"] = "ばんまで=晩まで", ["15ばんの"] = "15=15|ばんの=番の", ["Aばんは。"] = "A=A|ばんは。=版は。", ["ばんは。"] = "ばんは。=番は。", ["Aばんは"] = "A=A|ばんは=版は",
            ["ばんは"] = "ばんは=番は",
        };

        public List<string> Asked { get; } = [];
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Asked.Add(hiragana);
            return Answers.TryGetValue(hiragana, out var answer)
                ? answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList()
                : [new(hiragana, hiragana)];
        }

        /// <summary>頭を付けて頼み直した回数 (A・たなか・登録した語の読み)。</summary>
        public int AskedAgain => Asked.Count(r => new[] { "A", "たなか", "こうさか", "つくば" }.Any(head => r.Length > head.Length && r.StartsWith(head, StringComparison.Ordinal)));
    }

    private static UserDictionary Words()
    {
        var words = new UserDictionary(null, builtIn: true);
        foreach (var (reading, word) in new[] { ("こうさか", "香坂"), ("たなか", "田仲"), ("ゆーちゅーぶ", "YouTube"), ("あそ", "阿蘇"), ("ふじ", "富士"), ("すみだ", "隅田"), ("ろっこう", "六甲"), ("しなの", "信濃"), ("でんわ", "電話"), ("たんじょう", "誕生"), ("どよう", "土曜"), ("しゅう", "秋"), ("つくば", "筑波") })
            Assert.True(words.Add(reading, word) is null, "登録できる: " + word);
        return words;
    }

    private static CompositionTests.Keyboard Keyboard(bool live = false, ConversionHistory? history = null, RecordedConverter? converter = null, string? before = null)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, userDictionary: Words(), converter: converter ?? new RecordedConverter());
        k.Host.PrecedingText = before;
        return k;
    }

    /// <summary>打って Space で変換し、Enter で確定した文字。</summary>
    private static string Convert(string typed, ConversionHistory? history = null, string? before = null)
    {
        var k = Keyboard(history: history, before: before);
        k.Type(typed + " \n");
        return k.Host.Document;
    }

    private static void All(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Convert(typed), typed);
    }

    private static ConversionHistory Learned(params (string Reading, string Text)[] words)
    {
        var history = new ConversionHistory(null);
        foreach (var (reading, text) in words) history.Remember(reading, text);
        return history;
    }

    // ---- 直す形 (実装前は落ちる) ----

    /// <summary>名前 + さん・様・氏 (香坂山は・香坂サント・香坂様似・香坂子について になっていた)。</summary>
    [Test]
    public static void Req152_HonorificAfterRegisteredName() =>
        All(
            ("kousakasann", "香坂さん"), ("kousakasannha", "香坂さんは"), ("kousakasannto", "香坂さんと"), ("kousakasannni", "香坂さんに"), ("kousakasannkara", "香坂さんから"), ("kousakasannmade", "香坂さんまで"),
            ("kousakasannda", "香坂さんだ"), ("kousakasannnoikenn", "香坂さんの意見"), ("kousakasamani", "香坂様に"), ("kousakashiha", "香坂氏は"), ("kousakashinituite", "香坂氏について"),
            ("kousakasanntotanakasannnihanashita", "香坂さんと田仲さんに話した"), ("shuusann", "秋さん"));

    /// <summary>製品名・名前 + 版・用・中・付き・たち・側・的 (YouTube番の・YouTube葉の・YouTube中2 になっていた)。</summary>
    [Test]
    public static void Req152_SuffixAfterRegisteredProduct() =>
        All(
            ("yu-tyu-bubannno", "YouTube版の"), ("yu-tyu-bubannto", "YouTube版と"), ("yu-tyu-bubannkara", "YouTube版から"), ("yu-tyu-buyouno", "YouTube用の"), ("yu-tyu-buyouha", "YouTube用は"),
            ("yu-tyu-butyuuni", "YouTube中に"), ("yu-tyu-butyuuha", "YouTube中は"), ("yu-tyu-butyuuwo", "YouTube中を"), ("yu-tyu-butukino", "YouTube付きの"), ("yu-tyu-butukinopurann", "YouTube付きのプラン"),
            ("kousakatatiha", "香坂たちは"), ("kousakagawaha", "香坂側は"), ("kousakatekiniha", "香坂的には"));

    /// <summary>何も登録していない人にも、同梱の語句の後ろで起きる (食事月の)。</summary>
    [Test]
    public static void Req152_AfterBundledPhrase() =>
        All(
            ("syokujitukino", "食事付きの"), ("syokujityuuni", "食事中に"), ("syokujitukinoryoukinn", "食事付きの料金"), ("syokujitukide3000enn", "食事付きで3000円"));

    /// <summary>英単語と、英字で終わる単位の後ろ (PDF番の・16GB番の)。</summary>
    [Test]
    public static void Req152_AfterEnglishWordAndUnit() =>
        All(
            ("PDFbannno", "PDF版の"), ("iphoneyouno", "iphone用の"), ("iphonesannni", "iphoneさんに"), ("iphonesannto", "iphoneさんと"), ("githubtyuuni", "github中に"), ("PDFtukino", "PDF付きの"),
            ("PDFtukide500enn", "PDF付きで500円"), ("iphonegawaha", "iphone側は"), ("16GBbannno", "16GB版の"), ("5kgyouno", "5kg用の"), ("iphone15youno", "iphone15用の"), ("githubtekiniha", "github的には"));

    [Test]
    public static void Req152_LiveConversion_AndCommitWithoutConverting()
    {
        foreach (var (typed, expected) in new[] { ("kousakasannha", "香坂さんは"), ("yu-tyu-buyouno", "YouTube用の"), ("syokujitukino", "食事付きの") })
        {
            var k = Keyboard(live: true);
            k.Type(typed);
            Assert.Equal(expected, k.Showing, "打っている間の表示");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, "Enter だけで確定");
        }
        // 同じ読みを、単独と英単語の後ろで続けて打つ: ライブ変換の覚えを使い回さない
        var same = Keyboard(live: true);
        foreach (var (typed, expected) in new[] { ("tukinopurann", "月のプラン"), ("PDFtukinopurann", "PDF付きのプラン"), ("tukinopurann", "月のプラン") })
        {
            same.Type(typed);
            Assert.Equal(expected, same.Showing, typed);
            while (same.Host.View is not null) same.Press(VirtualKeys.Escape);
        }
    }

    /// <summary>前の入力の登録語 (電話) が、次の入力に残らない。英字で終わる入力の Space は、変換エンジンに頼む道が違う (ConvertBeforeEnglish)。</summary>
    [Test]
    public static void Req152_RegisteredWord_DoesNotLeakIntoTheNextInput()
    {
        var k = Keyboard(live: true);
        k.Type("dennwabannni\niphonebannnoPDF ");
        Assert.Equal("電話番にiphone版のPDF ", k.Host.Document);
    }

    /// <summary>先に確定した英単語の後ろでも直す。確定した漢字の名前の後ろ (田中 | 山は) は、前に語があると分からないので、そのまま (残る形)。</summary>
    [Test]
    public static void Req152_AfterCommittedWord()
    {
        Assert.Equal("用の", Convert("youno", before: "YouTube"));
        Assert.Equal("山は", Convert("sannha", before: "田中"));
        Assert.Equal("番の", Convert("bannno", before: "iPhoneは3.5"), "すぐ前の語だけを見る (前のほうの英字は見ない)");
    }

    [Test]
    public static void Req152_OldAnswer_StaysInTheList()
    {
        foreach (var (typed, expected) in new[] { ("kousakasannha", "さんは・山は"), ("yu-tyu-bubannno", "版の・番の"), ("PDFtukino", "付きの・月の") })
        {
            var k = Keyboard();
            k.Type(typed + " ");
            k.Press(VirtualKeys.Right);
            Assert.Equal(expected, string.Join("・", k.Host.View!.Candidates.Take(2)), typed + ": もとの答えは 2 番目");
        }
    }

    // ---- 変えない形 ----

    /// <summary>登録した語の読みごと頼むと、エンジンの辞書にある山・川の名前だと分かる (筑波山)。分からない山・川は、語の一覧で守る (六甲山・信濃川)。</summary>
    [Test]
    public static void Req152_MountainsAndRivers_AreKept() =>
        All(
            ("asosannni", "阿蘇山に"), ("tukubasannni", "筑波山に"), ("tukubasannkara", "筑波山から"), ("tukubasannnotyoujoukaramietakesiki", "筑波山の頂上から見えた景色"), ("hujisannha", "富士山は"), ("sumidagawaha", "隅田川は"),
            ("rokkousannni", "六甲山に"), ("sinanogawaha", "信濃川は"));

    /// <summary>同じ読みで始まる普通の語と、頼み直しても 用 と読まれない形 (葉も)。</summary>
    [Test]
    public static void Req152_OrdinaryWords_AreUnchanged() =>
        All(
            ("kousakasannkasuru", "香坂参加する"), ("kousakasannninn", "香坂3人"), ("yu-tyu-bubanngumi", "YouTube番組"), ("yu-tyu-bubanngou", "YouTube番号"), ("kousakayoubou", "香坂要望"), ("kousakatyuui", "香坂注意"),
            ("kousakatukimi", "香坂月見"), ("kousakatukiai", "香坂付き合い"), ("kousakasigoto", "香坂仕事"), ("kousakasimasita", "香坂しました"), ("kousakasima", "香坂島"), ("yu-tyu-buyougaku", "YouTube洋楽"),
            ("yu-tyu-buyouni", "YouTubeように"), ("kousakatatiba", "香坂立場"), ("kousakatekitou", "香坂適当"), ("iphonesannkou", "iphone参考"), ("yu-tyu-buyoumo", "YouTube葉も"));

    /// <summary>中学 2 年の 中2。頼み直した答えは 中にの・中に出 になる。</summary>
    [Test]
    public static void Req152_SecondGrade_IsKept() =>
        All(
            ("kousakatyuunino", "香坂中2の"), ("kousakatyuunide", "香坂中2で"), ("githubtyuunino", "github中2の"));

    /// <summary>月ごとの量 (月に1000円・英単語の後ろの 月の料金) と、空の月。</summary>
    [Test]
    public static void Req152_MonthAsUnit_IsKept() =>
        All(
            ("iphonetukini1000enn", "iphone月に1000円"), ("yu-tyu-butukini3bonn", "YouTube月に3本"), ("PDFtukinoryoukinn", "PDF月の料金"), ("iphonetukiwomiru", "iphone月を見る"));

    /// <summary>月・番 と組になる語 (誕生月・電話番) と、曜日の 晩。</summary>
    [Test]
    public static void Req152_WordsBeforeMonthAndDuty_AreKept() =>
        All(
            ("tannjoutukino", "誕生月の"), ("dennwabannni", "電話番に"), ("doyoubannmade", "土曜晩まで"));

    /// <summary>数字で終わる語・日付・時刻の後ろ (数字の後ろの数えることばは、要件 149)。</summary>
    [Test]
    public static void Req152_AfterDigitsAndDates_IsUnchanged() =>
        All(
            ("v2bannno", "v2番の"), ("iphone15bannno", "iphone15番の"), ("12/25bannno", "12/25番の"), ("3.5tukino", "3.5月の"), ("1,000bannno", "1,000番の"), ("10:30sannni", "10:30山に"));

    /// <summary>自分で選んで覚えた変換が先。その読みだけ (山は を覚えていても、さんに は直る)。</summary>
    [Test]
    public static void Req152_LearnedWord_ComesFirst()
    {
        var history = Learned(("さんは", "山は"), ("ばんの", "番の"));
        foreach (var (typed, expected) in new[] { ("kousakasannha", "香坂山は"), ("kousakasannni", "香坂さんに"), ("PDFbannno", "PDF番の") }) Assert.Equal(expected, Convert(typed, history), typed);
    }

    /// <summary>短い登録語を使うかどうか (要件 043・044) は変えない: 集散 を選んで覚えた人には、集散 のまま。</summary>
    [Test]
    public static void Req152_ShortNames_Follow043And044() => Assert.Equal("集散", Convert("shuusann", Learned(("しゅうさん", "集散"))));

    [Test]
    public static void Req152_ZenzaiOn_IsUnchanged()
    {
        var converter = new RecordedConverter();
        var k = Keyboard(converter: converter);
        k.WideContext = true;
        k.Type("kousakasannha \n");
        Assert.Equal("香坂山は", k.Host.Document, "Zenzai ON の答えには手を加えない (本物の Zenzai は さんは と答える)");
        Assert.Equal(0, converter.AskedAgain, "余分に頼まない: " + string.Join(",", converter.Asked));
    }

    [Test]
    public static void Req152_AsksAgain_OnlyForTheListedAnswers()
    {
        foreach (var typed in new[] { "kousakasannkasuru", "yu-tyu-bubanngumi", "sannha", "rokkousannni", "tannjoutukino", "v2bannno" })
        {
            var converter = new RecordedConverter();
            Keyboard(converter: converter).Type(typed + " ");
            Assert.Equal(0, converter.AskedAgain, $"{typed}: 余分に頼まない: " + string.Join(",", converter.Asked));
        }
        // 頼み直すのは、1 打鍵に 2 回まで (2 回目は、山と川の名前かを確かめるとき。同じ読みは覚えているので、もう頼まない)
        var counted = new RecordedConverter();
        var k = Keyboard(live: true, converter: counted);
        foreach (var c in "kousakasannnoikenn")
        {
            var asked = counted.AskedAgain;
            k.Type(c.ToString());
            Assert.True(counted.AskedAgain - asked <= 2, $"{c} の打鍵で 2 回まで: " + string.Join(",", counted.Asked));
        }
    }

    /// <summary>長い読み (50 文字より長い) でも、登録した語のすぐ後ろにある最初の区切りは直す。2 つ目の区切りの頭は直さない。</summary>
    [Test]
    public static void Req152_LongReading_OnlyTheFirstChunk()
    {
        var kana = string.Concat(Enumerable.Repeat("ka", 48));
        Assert.Equal("YouTube版は。" + new string('か', 48) + "。番は", Convert("yu-tyu-bubannha." + kana + ".bannha"));
    }

    // ---- 決まりだけ (変換エンジンを通さない) ----

    /// <summary>読み reading の今の答え shown を、語の後ろで頼み直すか。word は登録した語。typed は英数字の語。</summary>
    private static bool Asks(string reading, string shown, string word = "香坂") => SuffixAfterWord.Find(reading, shown, new RegisteredWord("よみ", word), "A") is not null;
    private static bool AsksTyped(string reading, string shown, string typed) => SuffixAfterWord.Find(reading, shown, null, typed) is not null;

    private static void Each(string list, bool expected, Func<string, bool> asks)
    {
        foreach (var item in list.Split(' ')) Assert.Equal(expected, asks(item), item);
    }

    [Test]
    public static void Req152_Rules_WrongAnswers()
    {
        foreach (var (reading, yes, no) in new[]
                 {
                     ("さん", "山 山は 山、 山って 山なら 山じゃない 山たちと サント サントの サンマで 3夜 3打 3位枠", "山頂が 山荘です 山林 サントリー 参加 3人 産は さんが"),
                     ("さま", "様似", "様の サマー 様々"),
                     ("し", "子は 子、 死は 死を 島で 視野", "子供が 子育て 死に 市の 島 視野に した 試合"),
                     ("ばん", "番 番の 番です バント バントの バンカラ バンダ", "番組 番号 バントする バンダナ 晩まで 晩、 版の"),
                     ("よう", "葉 葉の 要は 妖魔で", "葉緑素 要望 ように ようです 洋画 用途 用田"),
                     ("ちゅう", "中2 中2は 中2も 中2、 注 注の 注で ちゅう ちゅうだ 中波", "中2の 中2で 中2病 注意 注文 中途の 昼夜 中です"),
                     ("つき", "月 月の 月は 月が 月に 月で3000円 月に入る", "月に1000円 月に一回 月に何回 月に数回 月に行く 月へ行く 月を見る 月がきれい 月は出た 月も満ちた 月見 月曜 月初め 月契約"),
                     ("たち", "質は 質の", "質問 立場 太刀"), ("てき", "敵は 敵には", "敵対 適当 的な"), ("がわ", "川は 川の", "川柳 側の"),
                 })
        {
            Each(yes, true, shown => Asks(reading, shown));
            Each(no, false, shown => Asks(reading, shown));
        }
    }

    [Test]
    public static void Req152_Rules_WordsKeptAfter()
    {
        Each("六甲 比叡 羊蹄 大雪 岩木 鋸 金剛", false, word => Asks("さんに", "山に", word));
        Each("鎌倉 成田 清水 金剛寺 香坂", true, word => Asks("さんに", "山に", word));
        Each("信濃 相模 江の", false, word => Asks("がわは", "川は", word));
        Each("阿蘇 皆 新信濃", true, word => Asks("がわは", "川は", word));
        Each("電話 固定電話 担当 留守 店 掃除 風呂 日直 当直 受付 見張り 火の 門 順 交代 不寝", false, word => Asks("ばんの", "番の", word));
        Each("YouTube 店舗 香坂", true, word => Asks("ばんの", "番の", word));
        Each("誕生 決算 本決算 請求 支払 支払い 給与 給料 繁忙 閑散 対象 該当 開始 終了 発売 納品 契約 開催 締め 基準 入社 退職 出産 来店 出荷 研修 入金 納付 計上 利用 検針", false, word => Asks("つきの", "月の", word));
        Each("食事 YouTube 利用者", true, word => Asks("つきの", "月の", word));
        Assert.True(Asks("さんは", "山は", "誕生") && Asks("ようの", "葉の", "電話"), "一覧は、その語だけで見る");
    }

    [Test]
    public static void Req152_Rules_AfterTypedWord()
    {
        Each("PDF iPhone 16GB 5kg 今日はPDF", true, typed => AsksTyped("ばんの", "番の", typed));
        Each("v2 iPhone15 A 5 3.5 12/25 香坂 PDFは", false, typed => AsksTyped("ばんの", "番の", typed));
        Each("v2 iPhone15 A PDF", true, typed => AsksTyped("ようの", "葉の", typed));
        Each("5 3.5 1,000 12/25 10:30 iPhoneは3.5", false, typed => AsksTyped("ようの", "葉の", typed));
        Each("v2 A 5", false, typed => AsksTyped("つきの", "月の", typed));
        Each("月の料金 月の支払い 月の上限 月の予算 月の売上 月の売り上げ 月の目標 月の費用 月の回数 月の利用 月の使用 月の平均 月の合計 月の収入 月の家賃", false, shown => AsksTyped("つきの", shown, "AWS"));
        Each("月の料金 月の支払い", true, shown => Asks("つきの", shown, "食事"));
        Assert.True(AsksTyped("つきの", "月のプラン", "AWS"), "量の語でなければ直す");
    }

    [Test]
    public static void Req152_Rules_PlaceName()
    {
        bool Is(string whole, string shown) => SuffixAfterWord.IsPlaceName(whole, shown, new RegisteredWord("つくば", "筑波"));
        Assert.True(Is("筑波山の超上から", "山の頂上から"), "後ろの文の字が違っても、山の名前");
        Assert.True(Is("つくば山に", "山に"), "登録した字と違う字で答えたとき");
        Assert.True(!Is("筑波さんに", "山に") && !Is("つくばさんの超上から", "山の頂上から"), "山の名前ではない");
    }

    /// <summary>頼み直した答えの、採用する字のすぐ後ろが助詞・終わりなどのときだけ使う。</summary>
    [Test]
    public static void Req152_Rules_WhatFollowsTheSuffix()
    {
        bool Accepts(string reading, string shown, string answer) => SuffixAfterWord.Find(reading, shown, new RegisteredWord("こうさか", "香坂"), "A")!.Accepts(answer);
        Each("さん さんは さん、 さんって さんです さんたちと さん宛て さんいわく さん曰く", true, answer => Accepts("さん", "山", answer));
        Each("さん後の さん性 三は さ", false, answer => Accepts("さん", "山", answer));
        Assert.True(Accepts("しに", "子に", "氏に") && !Accepts("しに", "子に", "誌に"), "氏 だけ");
        Assert.True(Accepts("ちゅうに", "中2", "中に") && !Accepts("ちゅうに", "中2", "中二"), "中");
    }
}
