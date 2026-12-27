// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 144: 数量 (5kg)・英単語 (iPhone)・登録した語 (香坂) のすぐ後ろの助詞を、変換エンジンに「前に語がある」と伝えて選ぶ (5kg竹 → 5kgだけ)。
/// 変換エンジンの答えは、2026-12-27 に本物の azooKey (学習なし・Zenzai OFF) が返した文節をそのまま写したもの。A で始まる読みは、頭に A を付けて頼んだときの答え。
/// </summary>
internal static class AfterTypedWord144Tests
{
    /// <summary>本物の答えを写した変換エンジン。頼まれた読みを覚える。表に無い読みは、かなのまま 1 文節で返す。</summary>
    private sealed class RecordedConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["だけ"] = "だけ=竹", ["Aだけ"] = "Aだけ=Aだけ", ["だけの"] = "だけの=竹の", ["Aだけの"] = "Aだけの=Aだけの", ["だけのもんだい"] = "だけ=竹|のもんだい=の問題", ["Aだけのもんだい"] = "Aだけ=Aだけ|のもんだい=の問題",
            ["だけ200"] = "だけ200=岳200", ["Aだけ200"] = "Aだけ200=Aだけ200", ["だけんすう"] = "だけん=打鍵|すう=数", ["Aだけんすう"] = "Aだ=Aだ|けんすう=けんすう", ["だけんです"] = "だけんです=打鍵です",
            ["Aだけんです"] = "Aだけんです=Aだけんです", ["しか"] = "しか=歯科", ["Aしか"] = "Aしか=Aしか", ["しかない"] = "しかない=鹿内", ["Aしかない"] = "A=A|しかない=しかない", ["しかつんでない"] = "しかつんでない=死活んでない",
            ["Aしかつんでない"] = "Aしか=Aしか|つんでない=積んでない", ["しかつかえない"] = "しか=しか|つかえない=使えない", ["Aしかつかえない"] = "Aしか=Aしか|つかえない=使えない", ["しかと"] = "しかと=シカト", ["Aしかと"] = "A=A|しかと=シカト",
            ["しかとはいえない"] = "しか=歯科|とはいえない=とは言えない", ["Aしかとはいえない"] = "Aしか=Aしか|とはいえない=とは言えない", ["しかにいかない"] = "しか=歯科|にいかない=に行かない", ["Aしかにいかない"] = "Aしか=Aしか|にいかない=に行かない",
            ["しかのよやく"] = "しか=歯科|のよやく=の予約", ["Aしかのよやく"] = "A=A|しか=歯科|のよやく=の予約", ["しかへいかない"] = "しかへ=歯科へ|いかない=行かない", ["Aしかへいかない"] = "Aしか=Aしか|へいか=陛下|ない=内",
            ["しかまでいけない"] = "しかまで=歯科まで|いけない=行けない", ["Aしかまでいけない"] = "Aしか=Aしか|まで=間で|いけない=行けない", ["しかくりにっくにいかない"] = "しか=歯科|くりにっく=クリニック|にいかない=に行かない",
            ["Aしかくりにっくにいかない"] = "Aしか=Aしか|くりにっく=クリニック|にいかない=に行かない", ["しかくりにっくにまずでんわする"] = "しか=歯科|くりにっくにまず=クリニックにまず|でんわする=電話する", ["しかくもってない"] = "しかく=資格|もってない=持ってない",
            ["Aしかくもってない"] = "Aしかくもってない=Aしかくもってない", ["しかでない"] = "しかでない=歯科でない", ["Aしかでない"] = "Aしか=Aしか|でない=出ない", ["しかせっていできない"] = "しか=歯科|せっていできない=設定できない",
            ["Aしかせっていできない"] = "Aしか=Aしか|せっていできない=設定できない", ["ばかり"] = "ばかり=秤", ["Aばかり"] = "Aばかり=Aばかり", ["ばかりみる"] = "ばかり=ばかり|みる=見る", ["Aばかりみる"] = "Aばかりみる=Aばかりみる",
            ["さえ"] = "さえ=サエ", ["Aさえ"] = "Aさえ=Aさえ", ["さえない"] = "さえない=冴えない", ["Aさえない"] = "Aさえない=Aさえない", ["すら"] = "すら=スラ", ["Aすら"] = "Aすら=Aすら", ["なの"] = "なの=名の",
            ["Aなの"] = "Aなの=Aなの", ["なのってきた"] = "なのってきた=名乗ってきた", ["Aなのってきた"] = "Aなのってきた=Aなのってきた", ["よね"] = "よね=米", ["Aよね"] = "Aよね=Aよね", ["よねだ"] = "よねだ=米田",
            ["Aよねだ"] = "Aよねだ=Aよねだ", ["かしら"] = "かしら=頭", ["Aかしら"] = "Aかしら=Aかしら", ["かしらと"] = "かしらと=頭と", ["Aかしらと"] = "Aかしらと=Aかしらと", ["だの"] = "だの=ダの", ["Aだの"] = "Aだの=Aだの",
            ["まで"] = "まで=間で", ["Aまで"] = "Aまで=Aまで", ["までは"] = "までは=間では", ["Aまでは"] = "Aまでは=Aまでは", ["までつかう"] = "ま=間|でつかう=で使う", ["Aまでつかう"] = "Aまで=Aまで|つかう=使う",
            ["までのめる"] = "まで=間で|のめる=飲める", ["Aまでのめる"] = "Aまでのめる=Aまでのめる", ["いか"] = "いか=イカ", ["Aいか"] = "A=A|いか=以下", ["いかの"] = "いかの=イカの", ["Aいかの"] = "A=A|いかの=以下の",
            ["いかしきれない"] = "いかしきれない=活かしきれない", ["Aいかしきれない"] = "A=A|いか=以下|しきれない=しきれない", ["いない"] = "いない=いない", ["Aいない"] = "A=A|いない=以内", ["いないに"] = "いないに=いないに",
            ["Aいないに"] = "A=A|いないに=以内に", ["のみ"] = "のみ=飲み", ["Aのみ"] = "Aのみ=Aのみ", ["のみの"] = "のみの=ノミの", ["Aのみの"] = "Aのみの=Aのみの", ["のみ、"] = "のみ、=飲み、", ["Aのみ、"] = "Aのみ、=Aのみ、",
            ["のみのこした"] = "のみ=飲み|のこした=残した", ["Aのみのこした"] = "Aのみ=Aのみ|のこした=残した", ["のみたい"] = "のみたい=飲みたい", ["Aのみたい"] = "Aのみたい=Aのみたい", ["のみおわる"] = "のみ=飲み|おわる=終わる",
            ["Aのみおわる"] = "Aのみ=Aのみ|おわる=終わる", ["ばいく"] = "ばいく=バイク", ["とも"] = "とも=友", ["Aとも"] = "Aとも=Aとも", ["ともと"] = "ともと=友と", ["Aともと"] = "Aと=Aと|もと=元",
            ["ともれんけいできる"] = "とも=共|れんけいできる=連携できる", ["Aともれんけいできる"] = "Aとも=Aとも|れんけいできる=連携できる", ["ともや"] = "ともや=友也", ["Aともや"] = "Aともや=Aともや", ["ともね"] = "ともね=共寝",
            ["Aともね"] = "Aともね=Aともね", ["さえこ"] = "さえこ=冴子", ["Aさえこ"] = "A=A|さえこ=小枝子", ["のみにたいおう"] = "のみ=ノミ|にたいおう=に対応", ["Aのみにたいおう"] = "Aのみ=Aのみ|にたいおう=に対応",
            ["のみのきのう"] = "のみ=ノミ|のきのう=の機能", ["Aのみのきのう"] = "Aのみ=Aのみ|のきのう=の機能", ["いかしかおくれない"] = "いかしか=イカしか|おくれない=遅れない", ["Aいかしかおくれない"] = "A=A|いかしか=以下しか|おくれない=遅れない",
            ["しかくれない"] = "しかくれない=資格れない", ["Aしかくれない"] = "Aしかくれない=Aしかくれない", ["しかなんかいかない"] = "しかなんか=歯科なんか|いかない=行かない", ["なのを"] = "なのを=ナノを", ["Aなのを"] = "Aなのを=Aなのを",
            ["ごと"] = "ごと=毎", ["Aごと"] = "Aごと=Aごと", ["ごとのせってい"] = "ごと=言|のせってい=の設定", ["Aごとのせってい"] = "Aごと=Aごと|のせってい=の設定", ["くらい"] = "くらい=位", ["Aくらい"] = "Aくらい=Aくらい",
            ["くらいです"] = "くらいです=暗いです", ["Aくらいです"] = "Aくらいです=Aくらいです", ["ほど"] = "ほど=程", ["Aほど"] = "Aほど=Aほど", ["ほどかな"] = "ほどかな=解かな", ["Aほどかな"] = "Aほどかな=Aほどかな",
            ["しかよやくできない"] = "しか=歯科|よやくできない=予約できない", ["Aしかよやくできない"] = "Aしか=Aしか|よやくできない=予約できない", ["しかはいらない"] = "しか=歯科|はいらない=はいらない", ["Aしかはいらない"] = "Aしか=Aしか|はいらない=入らない",
            ["しかよやくしなきゃ"] = "しか=歯科|よやくしなきゃ=予約しなきゃ", ["Aしかよやくしなきゃ"] = "Aしか=Aしか|よやくしなきゃ=予約しなきゃ", ["しかよやくわすれずに"] = "しか=歯科|よやく=予約|わすれずに=忘れずに",
            ["Aしかよやくわすれずに"] = "Aしか=Aしか|よやく=予約|わすれずに=忘れずに", ["しかよやくとらないと"] = "しか=歯科|よやく=予約|とらないと=取らないと", ["Aしかよやくとらないと"] = "Aしか=Aしか|よやく=予約|とらないと=取らないと",
            ["しかつういん"] = "しか=歯科|つういん=通院", ["Aしかつういん"] = "Aしか=Aしか|つういん=痛いん", ["しかなのででられない"] = "しかなので=歯科なので|でられない=出られない", ["Aしかなのででられない"] = "Aしかなので=Aしかなので|でられない=出られない",
            ["しかからいかない"] = "しかから=歯科から|いかない=行かない", ["Aしかからいかない"] = "Aしか=Aしか|からいかない=辛いかない", ["しかならいかない"] = "しかなら=歯科なら|いかない=行かない", ["Aしかならいかない"] = "Aしかならいかない=Aしかならいかない",
            ["しかごむり"] = "しかご=シカゴ|むり=無理", ["Aしかごむり"] = "Aしか=Aしか|ごむり=ご無理", ["のみのいち"] = "のみのいち=蚤の市", ["Aのみのいち"] = "Aのみ=Aのみ|のいち=の一", ["ともどもよろしく"] = "ともども=共々|よろしく=よろしく",
            ["Aともどもよろしく"] = "Aとも=Aとも|ど=度|もよろしく=もよろしく", ["しかわからん"] = "しか=然|わからん=わからん", ["Aしかわからん"] = "Aしか=Aしか|わからん=わからん", ["しかはいってない"] = "しか=歯科|はいってない=は言ってない",
            ["Aしかはいってない"] = "Aしか=Aしか|はいってない=入ってない", ["しかやることがない"] = "しかやる=然やる|ことがない=ことがない", ["Aしかやることがない"] = "Aしかやる=Aしかやる|ことがない=ことがない",
            ["しかみたいものがない"] = "しかみたい=歯科みたい|ものがない=ものがない", ["Aしかみたいものがない"] = "A=A|しかみたい=しか見たい|ものがない=ものがない", ["しかたべん"] = "しかた=仕方|べん=弁", ["Aしかたべん"] = "Aしか=Aしか|たべん=食べん",
            ["しかよやくあるのでいけない"] = "しか=歯科|よやく=予約|あるので=あるので|いけない=行けない", ["Aしかよやくあるのでいけない"] = "Aしか=Aしか|よやく=予約|あるので=あるので|いけない=行けない",
            ["しかよやくしないとね"] = "しか=歯科|よやくし=予約し|ないとね=ないとね", ["Aしかよやくしないとね"] = "Aしか=Aしか|よやくし=予約し|ないとね=ないとね", ["しかよやくしなければ"] = "しか=歯科|よやくしなければ=予約しなければ",
            ["Aしかよやくしなければ"] = "Aしか=Aしか|よやくしなければ=予約しなければ", ["しかへやがみつからない"] = "しか=然|へや=部屋|がみつからない=が見つからない", ["Aしかへやがみつからない"] = "Aしか=Aしか|へや=部屋|がみつからない=が見つからない",
            ["しかよやくしないとなあ"] = "しか=歯科|よやくしないとなあ=予約しないとなあ", ["Aしかよやくしないとなあ"] = "Aしか=Aしか|よやくしないとなあ=予約しないとなあ", ["しかよやくまず、"] = "しか=歯科|よやくまず、=予約まず、",
            ["Aしかよやくまず、"] = "Aしか=Aしか|よやくまず、=予約まず、",
        };

        public List<string> Asked { get; } = [];
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Asked.Add(hiragana);
            if (!Answers.TryGetValue(hiragana, out var answer)) return [new(hiragana, hiragana)];
            return answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList();
        }
    }

    private static CompositionTests.Keyboard Keyboard(bool live = false, ConversionHistory? history = null, UserDictionary? words = null, RecordedConverter? converter = null, string? before = null, ContextRules? rules = null)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, userDictionary: words, converter: converter ?? new RecordedConverter(), contextRules: rules);
        k.Host.PrecedingText = before;
        return k;
    }

    /// <summary>打って Space で変換し、Enter で確定した文字。</summary>
    private static string Convert(string typed, ConversionHistory? history = null, UserDictionary? words = null, string? before = null)
    {
        var k = Keyboard(history: history, words: words, before: before);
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

    [Test]
    public static void Req144_DakeAndShika_AfterQuantity() =>
        All(("5kgdake", "5kgだけ"), ("100mldake", "100mlだけ"), ("16GBdake", "16GBだけ"), ("3kgshika", "3kgしか"), ("5minsshika", "5minsしか"),
            ("5kgdakeno", "5kgだけの"), ("5kgdakenomondai", "5kgだけの問題"), ("16GBshikanai", "16GBしかない"), ("16GBshikatundenai", "16GBしか積んでない"),
            ("3.5dake", "3.5だけ"), ("1,000dake", "1,000だけ"), ("1GBshikakurenai", "1GBしかくれない"));

    [Test]
    public static void Req144_OtherParticles_AfterQuantity() =>
        All(("5kgbakari", "5kgばかり"), ("5kgsae", "5kgさえ"), ("5kgsura", "5kgすら"), ("5kgnano", "5kgなの"), ("5kgyone", "5kgよね"), ("5kgkashira", "5kgかしら"), ("5kgdano", "5kgだの"),
            ("5kgmadeha", "5kgまでは"), ("5kgmadetukau", "5kgまで使う"));

    [Test]
    public static void Req144_BelowWithinOnly_AfterQuantity() =>
        All(("5kgika", "5kg以下"), ("5kgikano", "5kg以下の"), ("100mlika", "100ml以下"), ("5kginai", "5kg以内"), ("5kginaini", "5kg以内に"), ("3.5ika", "3.5以下"), ("1,000ika", "1,000以下"),
            ("100mlnomi", "100mlのみ"), ("100mlnomino", "100mlのみの"), ("16GBnominitaiou", "16GBのみに対応"), ("5MBikashikaokurenai", "5MB以下しか遅れない"));

    /// <summary>ごとの → 言の、くらいです → 暗いです のように、はっきり別の語になるときだけ直す。</summary>
    [Test]
    public static void Req144_GotoKuraiHodo_WhenTheAnswerIsAnotherWord() =>
        All(("5kggotonosettei", "5kgごとの設定"), ("5kgkuraidesu", "5kgくらいです"), ("5kghodokana", "5kgほどかな"), ("10:30kuraidesu", "10:30くらいです"));

    [Test]
    public static void Req144_AfterEnglishWord() =>
        All(("iphonedake", "iphoneだけ"), ("iphonedakeno", "iphoneだけの"), ("githubshikanai", "githubしかない"), ("iphoneshikadenai", "iphoneしか出ない"), ("iphoneshikasetteidekinai", "iphoneしか設定できない"),
            ("linebakari", "lineばかり"), ("iphonetomorenkeidekiru", "iphoneとも連携できる"), ("PDFnominokinou", "PDFのみの機能"), ("12/25dake", "12/25だけ"),
            ("12/25shikayoyakudekinai", "12/25しか予約できない"), ("iphoneshikahairanai", "iphoneしか入らない"), ("iphoneshikahaittenai", "iphoneしか入ってない"),
            ("12/25shikayarukotoganai", "12/25しかやることがない"), ("12/25shikamitaimonoganai", "12/25しか見たいものがない"), ("iphoneshikatabenn", "iphoneしか食べん"), ("12/25shikaheyagamitukaranai", "12/25しか部屋が見つからない"), ("iphoneshikawakaran", "iphoneしかわからん"));

    /// <summary>登録した語・同梱の語句で区切った続きも、変換エンジンには前の語が伝わらない (食事だけ → 食事竹。登録しなければ正しいのに、登録すると崩れる)。</summary>
    [Test]
    public static void Req144_AfterRegisteredOrBundledWord()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("めるたいぷ", "Meltype") is null && words.Add("こうさか", "香坂") is null, "登録できる");
        foreach (var (typed, expected) in new[] { ("merutaipudake", "Meltypeだけ"), ("kousakashikanai", "香坂しかない"), ("kousakamadeha", "香坂までは"), ("kousakashika", "香坂歯科"), ("kousakashikaniikanai", "香坂歯科に行かない") })
            Assert.Equal(expected, Convert(typed, words: words), typed);
        var bundled = new UserDictionary(null, builtIn: true);
        foreach (var (typed, expected) in new[] { ("shokujidake", "食事だけ"), ("shokujishikanai", "食事しかない"), ("ohimesamadakeno", "お姫様だけの") }) Assert.Equal(expected, Convert(typed, words: bundled), typed);
    }

    [Test]
    public static void Req144_LiveConversion_AndCommitWithoutConverting()
    {
        var k = Keyboard(live: true);
        k.Type("5kgdake");
        Assert.Equal("5kgだけ", k.Showing, "打っている間の表示");
        k.Type("\n");
        Assert.Equal("5kgだけ", k.Host.Document, "Enter だけで確定");
        k = Keyboard(live: true);
        k.Type("100mldake200ml ");
        Assert.Equal("100mlだけ200ml ", k.Host.Document, "英字で終わるときの Space (そのまま確定)");
        // 同じ読みを、単独と単位の後ろで続けて打つ: ライブ変換の覚えを使い回さない
        k = Keyboard(live: true);
        foreach (var (typed, expected) in new[]
                 {
                     ("dakenomondai", "竹の問題"), ("100mldakenomondai", "100mlだけの問題"), ("dakenomondai", "竹の問題"),
                     ("iphonekuraidesu", "iphone暗いです"), ("100mlkuraidesu", "100mlくらいです"), ("iphonekuraidesu", "iphone暗いです"),
                 })
        {
            k.Type(typed);
            Assert.Equal(expected, k.Showing, typed);
            while (k.Host.View is not null) k.Press(VirtualKeys.Escape);
        }
    }

    [Test]
    public static void Req144_AfterCommittedWord()
    {
        foreach (var before in new[] { "5kg", "今日は5kg", "iPhone" }) Assert.Equal("だけの", Convert("dakeno", before: before), before);
        Assert.Equal("以下", Convert("ika", before: "100"), "確定した数字の後ろ");
        foreach (var (typed, expected) in new[] { ("dake100mlno", "だけ100mlの"), ("dake10kgno", "だけ10kgの") }) Assert.Equal(expected, Convert(typed, before: "5kg"), "続きの途中に、また単位が入る");
        var k = Keyboard(live: true, before: "5kg");
        k.Type("dake200ml ");
        Assert.Equal("だけ200ml ", k.Host.Document, "確定した 5kg の後ろで、英字で終わるときの Space");
    }

    [Test]
    public static void Req144_WinsOverLearnedWord()
    {
        var history = Learned(("しか", "鹿"), ("いか", "イカ"));
        Assert.Equal("16GBしか", Convert("16GBshika", history), "覚えた 鹿 より助詞");
        Assert.Equal("16GBしか使えない", Convert("16GBshikatukaenai", history), "変換エンジンが かな と答えたときも");
        Assert.Equal("5kg以下", Convert("5kgika", history));
        Assert.Equal("5kgだけの難題", Convert("5kgdakenomondai", Learned(("だけ", "竹"), ("のもんだい", "の難題"))), "助詞の後ろの文節では、覚えた変換を使う");
        // 覚えた 暗い は、助詞の くらい より先にしない (位・程・毎・迄 を覚えたときだけ先)
        var others = Learned(("くらい", "暗い"), ("くらいです", "暗いです"), ("ほど", "解"), ("ごと", "言"), ("まで", "間で"));
        foreach (var (typed, expected) in new[] { ("5kgkurai", "5kg位"), ("5kgkuraidesu", "5kgくらいです"), ("5kghodo", "5kg程"), ("5kggotonosettei", "5kgごとの設定"), ("5kgmade", "5kgまで") })
            Assert.Equal(expected, Convert(typed, others), typed);
        Assert.Equal("鹿", Convert("shika", history), "単独では、覚えた 鹿 のまま");
        Assert.Equal("鹿", history.Get("しか"), "学習は書き換えない");
    }

    // ---- 変えない形 (実装前から通る) ----

    [Test]
    public static void Req144_OrdinaryWords_AreUnchanged() =>
        All(("5kgbaiku", "5kgバイク"), ("5kgbakarimiru", "5kgばかり見る"), ("100mlmadenomeru", "100mlまで飲める"), ("5kgdakensuu", "5kg打鍵数"), ("5kgdakendesu", "5kg打鍵です"), ("5kgshikato", "5kgシカト"), ("5kgyoneda", "5kg米田"), ("5kgkashirato", "5kg頭と"),
            ("iphonesaenai", "iphone冴えない"), ("NTTnanottekita", "NTT名乗ってきた"), ("linetomo", "line友"), ("linetomoto", "line友と"), ("MCtomoya", "MC友也"), ("MCtomone", "MC共寝"), ("iphonesaeko", "iphone冴子"), ("iPodnanowo", "iPodナノを"), ("16GBikashikirenai", "16GB活かしきれない"),
            ("500mlnomitai", "500ml飲みたい"), ("500mlnomiowaru", "500ml飲み終わる"), ("500mlnominokoshita", "500ml飲み残した"), ("500mlnomi,", "500ml飲み、"), ("5kgnominoiti", "5kg蚤の市"),
            ("iphonenomi", "iphone飲み"), ("iphoneika", "iphoneイカ"), ("iphoneinai", "iphoneいない"), ("iphonekuraidesu", "iphone暗いです"), ("12/25inai", "12/25いない"), ("10:30inai", "10:30いない"));

    /// <summary>英字の名前の歯科 (MT歯科) と資格 (AWS資格) は、助詞の しか と読み違えない。</summary>
    [Test]
    public static void Req144_DentalClinicAndLicense_AreUnchanged() =>
        All(("MTshika", "MT歯科"), ("MTshikanoyoyaku", "MT歯科の予約"), ("MTshikaniikanai", "MT歯科に行かない"), ("MTshikaheikanai", "MT歯科へ行かない"), ("MTshikamadeikenai", "MT歯科まで行けない"), ("MTshikanankaikanai", "MT歯科なんか行かない"),
            ("PCshikatohaienai", "PC歯科とは言えない"), ("MTshikakurinikkuniikanai", "MT歯科クリニックに行かない"), ("MTshikakurinikkunimazudennwasuru", "MT歯科クリニックにまず電話する"),
            ("AWSshikakumottenai", "AWS資格持ってない"), ("5kgshikaniikanai", "5kg歯科に行かない"), ("5kgshikamadeikenai", "5kg歯科まで行けない"),
            // 予定のメモ: しなきゃ・忘れずに は、しか と組になる打ち消しではない。今の答えが 歯科 + 助詞 と読めているときも変えない
            ("12/25shikayoyakushinakya", "12/25歯科予約しなきゃ"), ("12/25shikayoyakutoranaito", "12/25歯科予約取らないと"), ("12/25shikayoyakuwasurezuni", "12/25歯科予約忘れずに"),
            ("12/25shikayoyakushinaitone", "12/25歯科予約しないとね"), ("12/25shikayoyakushinaitonaa", "12/25歯科予約しないとなあ"), ("12/25shikayoyakushinakereba", "12/25歯科予約しなければ"), ("12/25shikayoyakuarunodeikenai", "12/25歯科予約あるので行けない"), ("12/25shikatuuin", "12/25歯科通院"), ("12/25shikayoyakumazu,", "12/25歯科予約まず、"),
            ("10:30shikananodederarenai", "10:30歯科なので出られない"), ("MTshikakaraikanai", "MT歯科から行かない"), ("MTshikanaraikanai", "MT歯科なら行かない"), ("12/25shikagomuri", "12/25シカゴ無理"));

    /// <summary>位・程・毎 は誤りではないので変えない。迄 と覚えさせた人と、人の名前 (紗英・智也・菜乃) を覚えさせた人には、覚えた変換を先に出す。</summary>
    [Test]
    public static void Req144_StyleAndLearnedNames_AreKept()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("まつもと", "松本") is null, "登録できる");
        var names = Learned(("さえ", "紗英"), ("ともや", "智也"), ("なの", "菜乃"), ("よね", "ヨネ"), ("かしら", "頭"));
        foreach (var (typed, expected) in new[] { ("matsumotosae", "松本紗英"), ("matsumototomoya", "松本智也"), ("matsumotonano", "松本菜乃"), ("matsumotoyone", "松本ヨネ"), ("matsumotokashira", "松本頭"), ("matsumototomodomoyoroshiku", "松本共々よろしく") })
            Assert.Equal(expected, Convert(typed, names, words), typed);
        All(("5kgkurai", "5kg位"), ("5kghodo", "5kg程"), ("5kggoto", "5kg毎"), ("5kgmade", "5kgまで"));
        Assert.Equal("5kg迄", Convert("5kgmade", Learned(("まで", "迄"))), "覚えた 迄");
        Assert.Equal("5kg迄の", Convert("5kgmadeno", Learned(("までの", "迄の"))), "覚えた 迄の");
    }

    [Test]
    public static void Req144_WithoutTypedWord_IsUnchanged()
    {
        All(("dake", "竹"), ("shika", "歯科"), ("ika", "イカ"), ("nomi", "飲み"));
        foreach (var before in new[] { "これ", "近くの", "5kg ", "iPhone ", "5kg。" }) Assert.Equal("歯科", Convert("shika", before: before), $"前が「{before}」");
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("こうさか", "香坂") is null, "登録できる");
        Assert.Equal("竹香坂", Convert("dakekousaka", words: words), "登録した語の前");
    }

    /// <summary>長い読みは 50 文字までに区切って変換する。頭を付けるのは最初の区切りだけで、「。」の後ろから始まる 2 つ目には付けない。</summary>
    [Test]
    public static void Req144_LaterChunkOfALongReading_IsUnchanged() =>
        Assert.Equal("5kg" + new string('か', 48) + "。竹の", Convert("5kg" + string.Concat(Enumerable.Repeat("ka", 48)) + ".dakeno"));

    [Test]
    public static void Req144_OldAnswer_StaysInTheList()
    {
        var k = Keyboard();
        k.Type("5kgdake ");
        k.Press(VirtualKeys.Right);
        Assert.True(k.Host.View!.Candidates.Contains("竹"), "竹 は 2 番目以降に残る: " + string.Join("・", k.Host.View!.Candidates));
    }

    [Test]
    public static void Req144_RegisteredWord_Wins()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("だけ", "嶽") is null, "登録できる");
        Assert.Equal("5kg嶽", Convert("5kgdake", words: words), "登録した語は今までどおり先");
    }

    /// <summary>文脈の手がかりの辞書 (contexts.txt) は、覚えた変換と同じく、助詞より先に当たる (今までどおり)。</summary>
    [Test]
    public static void Req144_ContextRule_Wins()
    {
        var rules = new ContextRules();
        rules.AddText("だけ 嶽 : 登山\n");
        var k = Keyboard(before: "登山の", rules: rules);
        k.Type("5kgdake \n");
        Assert.Equal("5kg嶽", k.Host.Document, "手がかりがあるとき");
    }

    [Test]
    public static void Req144_ZenzaiOn_AsksNothingExtra()
    {
        var converter = new RecordedConverter();
        var k = Keyboard(converter: converter);
        k.WideContext = true;
        k.Type("5kgdake \n");
        Assert.Equal("5kg竹", k.Host.Document, "Zenzai ON の答えには手を加えない (本物の Zenzai は だけ と答える)");
        Assert.True(!converter.Asked.Any(r => r.StartsWith('A')), "余分に頼まない: " + string.Join(",", converter.Asked));
    }

    [Test]
    public static void Req144_AsksOnceMore_OnlyForTheListedWords()
    {
        foreach (var typed in new[] { "5kgbaiku", "iphonewo", "5kgyori", "kyouhadake", "dake", "MTshikanoyoyaku", "iphonenomi", "5kgkurai" })
        {
            var converter = new RecordedConverter();
            Keyboard(live: true, converter: converter).Type(typed + " ");
            Assert.True(!converter.Asked.Any(r => r.StartsWith('A')), $"{typed}: 余分に頼まない: " + string.Join(",", converter.Asked));
        }
        // 頼み直すのは、1 打鍵に 1 回まで (同じ読みは覚えているので、もう頼まない)
        var counted = new RecordedConverter();
        var k = Keyboard(live: true, converter: counted);
        foreach (var c in "100mldakenomondai")
        {
            var asked = counted.Asked.Count(r => r.StartsWith('A'));
            k.Type(c.ToString());
            Assert.True(counted.Asked.Count(r => r.StartsWith('A')) - asked <= 1, $"{c} の打鍵で 1 回まで: " + string.Join(",", counted.Asked));
        }
    }
}
