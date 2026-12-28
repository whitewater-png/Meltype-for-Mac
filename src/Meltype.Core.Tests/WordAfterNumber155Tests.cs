// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 155 (案 B): 覚えた変換 (まい → 舞)・登録した語 (けん → 健) を、数字のすぐ後ろの数えることばに当てない (10舞 → 10枚)。数字の後ろの 万・億・兆 + 助詞を直す (3マンの → 3万の)。
/// 変換エンジンの答えは、2026-12-28 に本物の azooKey (学習なし・Zenzai OFF) が返した文節をそのまま写したもの。
/// </summary>
internal static class WordAfterNumber155Tests
{
    /// <summary>本物の答えを写した変換エンジン。表に無い読みは、かなのまま 1 文節で返す。頼まれた読みを覚える。</summary>
    private sealed class RecordedConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["3けんさんきた"] = "3=3|けんさん=件さん|きた=来た", ["けんさんきた"] = "けんさん=件さん|きた=来た",
            ["100か"] = "100=100|か=課", ["100かい"] = "100=100|かい=回", ["100しょ"] = "100=100|しょ=書", ["100しょう"] = "100=100|しょう=章", ["100しょうの"] = "100=100|しょうの=章の", ["100しょうのびょ"] = "100=100|しょうの=章の|び=微|ょ=ョ",
            ["100しょうのびょう"] = "100=100|しょうの=章の|びょう=秒", ["100しょうのびょうい"] = "100=100|しょうの=勝の|びょう=病|い=位", ["100しょうのびょういん"] = "100=100|しょう=章|のびょういん=の病院", ["100ど"] = "100=100|ど=度",
            ["100どる"] = "100=100|どる=ドル", ["10けん"] = "10=10|けん=件", ["10けんみ"] = "10=10|けん=件|み=味", ["10けんみつ"] = "10=10|けん=軒|みつ=密", ["10けんみつか"] = "10=10|けん=軒|みつか=見つか",
            ["10けんみつかっ"] = "10=10|けん=軒|みつかっ=見つかっ", ["10けんみつかった"] = "10=10|けん=軒|みつかった=見つかった", ["10けんも"] = "10=10|けんも=件も", ["10ちょ"] = "10=10|ちょ=著", ["10ちょう"] = "10=10|ちょう=帖",
            ["10ちょうの"] = "10=10|ちょうの=長の", ["10まい"] = "10=10|まい=枚", ["10まいい"] = "10=10|まい=枚|い=位", ["10まいを"] = "10=10|まいを=枚を", ["10まん"] = "10=10|まん=万", ["10まんが"] = "10=10|まんが=漫画",
            ["10まんがほ"] = "10=10|まんが=漫画|ほ=ホ", ["10まんがほし"] = "10=10|まんがほし=漫画ほし", ["10まんがほしい"] = "10=10|まん=マン|がほしい=が欲しい", ["2"] = "2=2", ["2しょう"] = "2=2|しょう=章", ["2しょうで"] = "2=2|しょうで=章で",
            ["2まいちゃ"] = "2=2|まいちゃ=枚ちゃ", ["2まいちゃん"] = "2=2|まいちゃん=枚ちゃん", ["3"] = "3=3", ["30だい"] = "30=30|だい=台", ["35おく"] = "35=35|おく=億", ["35おくの"] = "35=35|おくの=億の", ["35かい"] = "35=35|かい=回",
            ["35けん"] = "35=35|けん=件", ["35けんと"] = "35=35|けんと=件と", ["35けんとあ"] = "35=35|けん=軒|とあ=斗亜", ["35けんとあう"] = "35=35|けん=件|とあう=と会う", ["35まい"] = "35=35|まい=枚", ["35まいを"] = "35=35|まいを=枚を",
            ["35まん"] = "35=35|まん=万", ["35まんが"] = "35=35|まんが=漫画", ["35まんがほ"] = "35=35|まんが=漫画|ほ=ホ", ["35まんがほし"] = "35=35|まんがほし=漫画ほし", ["35まんがほしい"] = "35=35|まん=マン|がほしい=が欲しい", ["3おくじょ"] = "3お=3お|くじょ=駆除",
            ["3おくじょう"] = "3=3|おくじょう=屋上", ["3おくで"] = "3=3|おくで=奥出", ["3おくです"] = "3=3|おくです=億です", ["3おくの"] = "3=3|おくの=奥の", ["3おくを"] = "3=3|おくを=奥を", ["3おくをこ"] = "3=3|おくを=奥を|こ=小",
            ["3おくをこえ"] = "3=3|おく=奥|をこえ=を超え", ["3おくをこえる"] = "3=3|おく=奥|をこえる=を超える", ["3かい"] = "3=3|かい=回", ["3かいぎ"] = "3=3|かい=回|ぎ=着", ["3かいしゃ"] = "3=3|かい=回|しゃ=者", ["3かいと"] = "3=3|かいと=回と",
            ["3かんが"] = "3=3|かんが=感が", ["3けん"] = "3=3|けん=件", ["3けんさ"] = "3=3|けんさ=検査", ["3けんさま"] = "3=3|けん=件|さま=様", ["3けんさん"] = "3=3|けんさん=件さん", ["3けんさんしょ"] = "3=3|けんさん=件さん|しょ=諸",
            ["3けんさんしょう"] = "3=3|けん=件|さんしょう=参照", ["3けんさんしょうし"] = "3=3|けん=件|さんしょうし=参照し", ["3けんさんしょうした"] = "3=3|けん=件|さんしょうした=参照した", ["3けんせ"] = "3=3|けんせ=件せ", ["3けんせん"] = "3=3|けん=件|せん=線",
            ["3けんせんせ"] = "3=3|けん=軒|せんせ=センセ", ["3けんせんせい"] = "3=3|けん=件|せんせい=先生", ["3けんと"] = "3=3|けんと=件と", ["3けんみ"] = "3=3|けん=件|み=味", ["3けんみつ"] = "3=3|けん=軒|みつ=密", ["3けんみつか"] = "3=3|けん=軒|みつか=見つか",
            ["3けんみつかっ"] = "3=3|けん=軒|みつかっ=見つかっ", ["3けんみつかった"] = "3=3|けん=軒|みつかった=見つかった", ["3たくに"] = "3=3|たくに=択に", ["3たくにわ"] = "3=3|たくにわ=択にわ", ["3たくにわけ"] = "3=3|たく=択|にわけ=に分け",
            ["3たくにわける"] = "3=3|たくに=択に|わける=分ける", ["3だいも"] = "3=3|だいも=台も", ["3だいもん"] = "3=3|だいもん=大問", ["3だいもんだ"] = "3=3|だいもんだ=台もんだ", ["3だいもんだい"] = "3=3|だい=台|もんだい=問題", ["3ちょう"] = "3=3|ちょう=長",
            ["3ちょうか"] = "3=3|ちょうか=帖か", ["3ちょうから"] = "3=3|ちょうから=長から", ["3ちょうせ"] = "3=3|ちょうせ=長せ", ["3ちょうせい"] = "3=3|ちょうせい=調整", ["3ちょうだ"] = "3=3|ちょうだ=長だ", ["3ちょうで"] = "3=3|ちょうで=長で",
            ["3ちょうです"] = "3=3|ちょうです=長です", ["3ちょうの"] = "3=3|ちょうの=長の", ["3ちょうほ"] = "3=3|ちょう=長|ほ=歩", ["3ちょうほど"] = "3=3|ちょうほど=帖ほど", ["3ばんつ"] = "3=3|ばんつ=番つ", ["3ばんつづ"] = "3=3|ばん=番|つづ=綴",
            ["3ばんつづけ"] = "3=3|ばん=番|つづけ=続け", ["3ばんつづけた"] = "3=3|ばん=番|つづけた=続けた", ["3まい"] = "3=3|まい=枚", ["3まいい"] = "3=3|まい=枚|い=位", ["3まいさ"] = "3=3|まい=枚|さ=差", ["3まいさま"] = "3=3|まい=枚|さま=様",
            ["3まいさん"] = "3=3|まいさん=枚さん", ["3まいさんと"] = "3=3|まいさんと=枚さんと", ["3まいさんとあ"] = "3=3|まいさん=枚さん|とあ=斗亜", ["3まいさんとあう"] = "3=3|まいさん=枚さん|とあう=と会う", ["3まいさんぷ"] = "3=3|まい=枚|さんぷ=散布",
            ["3まいさんぷる"] = "3=3|まい=枚|さんぷる=サンプル", ["3まいと"] = "3=3|まいと=枚と", ["3まいとま"] = "3=3|まいと=枚と|ま=真", ["3まいとまい"] = "3=3|まいと=枚と|まい=枚", ["3まん"] = "3=3|まん=万", ["3まんか"] = "3=3|まん=万|か=化",
            ["3まんかい"] = "3=3|まんかい=万回", ["3まんが"] = "3=3|まんが=漫画", ["3まんがほ"] = "3=3|まんが=漫画|ほ=ホ", ["3まんがほし"] = "3=3|まんがほし=漫画ほし", ["3まんがほしい"] = "3=3|まん=マン|がほしい=が欲しい", ["3まんしょ"] = "3=3|まんしょ=満所",
            ["3まんしょん"] = "3=3|まんしょん=マンション", ["3まんせ"] = "3=3|まんせ=マンせ", ["3まんせる"] = "3=3|まんせる=マンセル", ["3まんで"] = "3=3|まんで=マンで", ["3まんでー"] = "3まんでー=3万デー", ["3まんと"] = "3=3|まん=万|と=戸",
            ["3まんとが"] = "3=3|まんとが=マントが", ["3まんとを"] = "3=3|まんとを=マントを", ["3まんとをか"] = "3=3|まんとをか=マントをか", ["3まんとをかう"] = "3=3|まんと=マント|をかう=を買う", ["3まんに"] = "3=3|まんに=マンに", ["3まんの"] = "3=3|まんの=マンの",
            ["3まんのい"] = "3=3|まん=マン|のい=の意", ["3まんま"] = "3まんま=3まんま", ["3まんまで"] = "3まんまで=3まんまで", ["3まんら"] = "3=3|まんら=万ら", ["3まんらい"] = "3=3|まんらい=マンライ", ["3まんらいぶ"] = "3=3|まん=満|らいぶ=LIVE",
            ["3りょう"] = "3=3|りょう=両", ["3れんく"] = "3れんく=3れんく", ["3れんくん"] = "3=3|れんくん=連くん", ["Aさん"] = "Aさん=Aさん", ["あ"] = "あ=あ", ["あそ"] = "あそ=阿蘇", ["あそぶ"] = "あそぶ=遊ぶ", ["お"] = "お=お", ["おく"] = "おく=奥",
            ["おくの"] = "おくの=奥の", ["か"] = "か=か", ["かい"] = "かい=海", ["が"] = "が=が", ["がき"] = "がき=ガキ", ["がきた"] = "がきた=が来た", ["きょう3"] = "きょう3=今日3", ["きょう3ま"] = "きょう3=今日3|ま=間", ["きょう3まい"] = "きょう3=今日3|まい=枚",
            ["きょうは"] = "きょうは=今日は", ["きょうは3"] = "きょうは3=今日は3", ["きょうは3ま"] = "きょうは3=今日は3|ま=間", ["きょうは3まん"] = "きょうは3=今日は3|まん=満", ["きょうは3まんの"] = "きょうは3=今日は3|まんの=マンの",
            ["きょうは3まんのく"] = "きょうは3=今日は3|まんの=万の|く=区", ["きょうは3まんのくる"] = "きょうは3=今日は3|まんの=マンの|くる=繰る", ["きょうは3まんのくるま"] = "きょうは3=今日は3|まん=マン|のくるま=の車", ["くん"] = "くん=君", ["け"] = "け=家", ["けん"] = "けん=県",
            ["けんがき"] = "けん=県|がき=が来", ["けんがきた"] = "けん=県|がきた=が来た", ["けんさん"] = "けんさん=犬さん", ["けんと"] = "けんと=県都", ["けんとあ"] = "けんとあ=県都あ", ["けんとあう"] = "けん=県|とあう=と会う", ["さ"] = "さ=差", ["さま"] = "さま=さま",
            ["さん"] = "さん=山", ["せんせい"] = "せんせい=先生", ["だい2こ"] = "だい2=第2|こ=個", ["だい2こう"] = "だい2=第2|こう=項", ["だい2こうを"] = "だい2=第2|こうを=項を", ["だい2こうをか"] = "だい2=第2|こうをか=項をか",
            ["だい2こうをかく"] = "だい2=第2|こう=項|をかく=を書く", ["だい3だ"] = "だい3だ=第3だ", ["だい3だん"] = "だい3=第3|だん=段", ["ちゃん"] = "ちゃん=ちゃん", ["ちょうの"] = "ちょうの=町の", ["と"] = "と=と", ["とあう"] = "とあう=と会う", ["ぱー"] = "ぱー=ぱー",
            ["ぱーせ"] = "ぱーせ=ぱーせ", ["ぱーせん"] = "ぱーせん=パー線", ["ぱーせんと"] = "ぱーせんと=パーセント", ["ま"] = "ま=ま", ["まい"] = "まい=米", ["まいさん"] = "まいさん=マイさん", ["まいと"] = "まいと=まいと", ["まいとあ"] = "まいとあ=まいとあ",
            ["まいとあう"] = "まい=米|とあう=と会う", ["まいを"] = "まいを=舞を", ["まん"] = "まん=万", ["まんが"] = "まんが=漫画", ["まんがほ"] = "まんが=漫画|ほ=歩", ["まんがほし"] = "まんがほし=漫画ほし", ["まんがほしい"] = "まん=マン|がほしい=が欲しい", ["を"] = "を=を",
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

    /// <summary>1 回ずつ選んで確定した状態。</summary>
    private static ConversionHistory Learned(params (string Reading, string Text)[] pairs)
    {
        var history = new ConversionHistory(null);
        foreach (var (reading, text) in pairs) history.Remember(reading, text);
        return history;
    }

    private static UserDictionary Registered()
    {
        var words = new UserDictionary(null, builtIn: false);
        foreach (var (reading, text) in new[] { ("まい", "舞"), ("けん", "健"), ("かいと", "海斗"), ("りょう", "リョウ"), ("しょう", "翔"), ("れん", "蓮"), ("かん", "環") })
            Assert.True(words.Add(reading, text) is null, "登録できる");
        return words;
    }

    /// <summary>同じ読みの、数えることばでない字を覚えた人。</summary>
    private static ConversionHistory Names() => Learned(("まい", "舞"), ("かい", "海"), ("けん", "健"), ("まいを", "舞を"), ("けんも", "健も"), ("かんが", "勘が"), ("まんかい", "満開"));

    private static CompositionTests.Keyboard Keyboard(ConversionHistory? history = null, UserDictionary? words = null, bool live = false, string? before = null, RecordedConverter? converter = null)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, userDictionary: words, converter: converter ?? new RecordedConverter());
        k.Host.PrecedingText = before;
        return k;
    }

    /// <summary>Space で変換して Enter で確定した字と、ライブ変換のまま Enter で確定した字が、どちらも期待どおりか。</summary>
    private static void All(Func<ConversionHistory?> history, Func<UserDictionary?> words, string? before, params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var space = Keyboard(history(), words(), before: before);
            space.Type(typed + " \n");
            Assert.Equal(expected, space.Host.Document, $"{before}{typed} を Space で変換");
            if (typed.Length < LiveLength) continue;
            var live = Keyboard(history(), words(), live: true, before: before);
            live.Type(typed + "\n");
            Assert.Equal(expected, live.Host.Document, $"{before}{typed} をライブ変換のまま確定");
        }
    }

    /// <summary>これより短い打鍵は、ライブ変換が漢字にしないことがある (かな 4 文字から)。</summary>
    private const int LiveLength = 11;

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req155_LearnedWord_IsNotUsedAfterNumber() =>
        All(Names, () => null, null, ("10mai", "10枚"), ("100kai", "100回"), ("1,980mai", "1,980枚"), ("(3mai", "(3枚"), ("2-3mai", "2-3枚"), ("kyou3mai", "今日3枚"),
            ("10maiwo", "10枚を"), ("10kennmitukatta", "10軒見つかった"), ("10kennmo", "10件も"), ("3mannkai", "3万回"));

    [Test]
    public static void Req155_LearnedWord_IsNotUsedAfterCommittedNumber()
    {
        All(Names, () => null, "10", ("mai", "枚"));
        All(Names, () => null, "18", ("maiwo", "枚を"));
    }

    [Test]
    public static void Req155_RegisteredWord_IsNotUsedAfterNumber() =>
        All(() => null, Registered, null, ("10mai", "10枚"), ("10maiwo", "10枚を"), ("3kennto", "3件と"), ("2syoude", "2章で"), ("1,980kenn", "1,980件"), ("3kennmitukatta", "3軒見つかった"), ("2-3mai", "2-3枚"),
            ("3maitomai", "3枚と舞"));

    [Test]
    public static void Req155_Scales_AfterNumber() =>
        All(() => null, () => null, null, ("3mannno", "3万の"), ("3mannni", "3万に"), ("3mannde", "3万で"), ("3mannmade", "3万まで"), ("3okuno", "3億の"), ("3okudesu", "3億です"), ("3okuwokoeru", "3億を超える"),
            ("3mannto", "3万と"), ("3tyouno", "3兆の"), ("10tyouno", "10兆の"), ("3tyoudesu", "3兆です"), ("1,980okuno", "1,980億の"), ("2-3okuno", "2-3億の"), ("kyouha3mannnokuruma", "今日は3万の車"),
            ("3manngahosii", "3万が欲しい"), ("10manngahosii", "10万が欲しい"), ("3.5manngahosii", "3.5万が欲しい"));

    /// <summary>外した字は、候補の 2 番目に残る。登録した語は、助詞の付いた文節 (健と) でも。</summary>
    [Test]
    public static void Req155_YieldedWord_StaysSecond()
    {
        static void Second(CompositionTests.Keyboard k, string typed, string expected)
        {
            k.Type(typed + " ");
            k.Press(VirtualKeys.Right);
            Assert.Equal(expected, string.Join("・", k.Host.View!.Candidates.Take(2)), typed);
        }
        Second(Keyboard(Names()), "10mai", "枚・舞");
        Second(Keyboard(Names()), "10maiwo", "枚を・舞を");
        Second(Keyboard(words: Registered()), "10mai", "枚・舞");
        Second(Keyboard(words: Registered()), "3kennto", "件と・健と");
        Second(Keyboard(words: Registered()), "2syoude", "章で・翔で");
    }

    /// <summary>要件 150: 後ろに英字を続けて Space で確定する形も、表示と同じ直った字になる。</summary>
    [Test]
    public static void Req155_BeforeEnglish_CommitsTheCounter()
    {
        foreach (var (typed, expected, history) in new[] { ("10maiiphone ", "10枚iphone ", Names()), ("3mannnoiphone ", "3万のiphone ", null) })
        {
            var k = Keyboard(history, live: true);
            k.Type(typed);
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    // ---- 守り (実装前も通る) ----

    /// <summary>数字の後ろに書く字を、わざと覚えた人。数える単位でない字 (弾・大・晩) も残す。</summary>
    [Test]
    public static void Req155_LearnedCounter_IsStillUsed() =>
        All(() => Learned(("かい", "階"), ("けん", "軒"), ("だい", "大"), ("だん", "弾"), ("ばん", "晩")), () => null, null,
            ("3kai", "3階"), ("1,980kai", "1,980階"), ("3kenn", "3軒"), ("dai3dann", "第3弾"), ("3daimondai", "3大問題"), ("3banntuduketa", "3晩続けた"));

    /// <summary>漢字を使わない書き方 (100$・3.5%) と、床・稿 を覚えた人。</summary>
    [Test]
    public static void Req155_LearnedSymbolAndWrittenWord_AreStillUsed() =>
        All(() => Learned(("どる", "$"), ("ぱーせんと", "%"), ("しょう", "床"), ("こう", "稿"), ("たくに", "卓に")), () => null, null,
            ("100doru", "100$"), ("3.5pa-sennto", "3.5%"), ("100syounobyouinn", "100床の病院"), ("dai2kouwokaku", "第2稿を書く"), ("3takuniwakeru", "3卓に分ける"));

    /// <summary>数字の後ろに書く字の一覧。左の字を覚えていれば残し、右の字 (同じ読みの別の字) なら数えることばに譲る。一覧から字が抜けたら落ちる。</summary>
    [Test]
    public static void Req155_WrittenWords_AreKept()
    {
        foreach (var (reading, unit, kept, yielded) in new[]
        {
            ("だい", "台", "代題大", "第"), ("だん", "段", "団弾談", "壇男"), ("ばん", "番", "晩盤判", "蛮"), ("はん", "版", "班半藩犯判翻飯", "範"), ("しょう", "章", "勝升小省賞床将証唱抄", "笑翔"), ("せつ", "節", "説", "雪"),
            ("きょく", "局", "曲極", "旭"), ("とう", "等", "頭棟島党塔刀灯投湯筒答燈", "唐藤"), ("さい", "歳", "才菜彩祭", "際"), ("けん", "件", "軒県間圏権券鍵", "剣健犬"), ("げん", "軒", "間限元弦", "玄"), ("てん", "点", "店展転", "天"),
            ("しょく", "食", "色職", "触"), ("じょう", "条", "畳錠乗城帖丈場状", "情"), ("かん", "巻", "缶館貫間冠感艦管観刊", "勘環"), ("しゃ", "社", "者車舎射写", "斜"), ("かい", "回", "階会界戒", "海快"), ("がい", "階", "街", "害"),
            ("こう", "項", "校港稿講高候光考", "甲幸"), ("しゅう", "週", "周州集宗", "秋"), ("たく", "択", "卓宅", "拓"), ("ぐん", "軍", "群郡", "裙"), ("そく", "足", "則速束", "息"), ("ぞく", "足", "族", "賊"), ("しゃく", "尺", "勺", "釈"),
            ("さつ", "冊", "札刷", "殺"), ("にん", "人", "名", "忍"), ("ちょう", "兆", "丁町帖超挺庁頂調張", "蝶朝"), ("てい", "邸", "艇訂", "貞"), ("はい", "杯", "敗牌盃", "灰"), ("ぱい", "杯", "敗牌盃", "灰"), ("びょう", "秒", "病", "鋲"), ("ごう", "号", "合業", "剛"), ("しゅ", "種", "首酒", "朱"),
            ("きゅう", "級", "球休宮", "旧"), ("へん", "編", "辺遍篇片", "変"), ("びん", "便", "瓶壜", "敏"), ("せん", "戦", "千線銭船選泉扇", "仙"), ("はこ", "箱", "函", "匣"), ("とん", "トン", "噸瓲", "豚"), ("まん", "万", "萬", "慢"), ("えん", "円", "圓", "縁園"),
        })
        {
            foreach (var word in kept) Assert.True(!WordAfterNumber.Yields(reading, unit, word.ToString()), $"{reading} = {word} は残す");
            foreach (var word in yielded) Assert.True(WordAfterNumber.Yields(reading, unit, word.ToString()), $"{reading} = {word} は譲る");
            Assert.True(!WordAfterNumber.Yields(reading + "の", unit + "の", kept[0] + "の"), $"{reading}の = {kept[0]}の は残す");
        }
        foreach (var (reading, unit, word) in new[] { ("ぱーせんと", "パーセント", "%"), ("きろ", "キロ", "㎏"), ("きろ", "キロ", "キログラム"), ("かげつ", "ヶ月", "ケ月"), ("かげつ", "ヶ月", "箇月"), ("くみ", "組", "組み"), ("まい", "枚", "まい"), ("どるの", "ドルの", "$の") })
            Assert.True(!WordAfterNumber.Yields(reading, unit, word), $"{reading} = {word} は残す");
        foreach (var (reading, unit, word) in new[] { ("まい", "枚", "マイ"), ("けんの", "件の", "ケンの"), ("まい", "枚", "真衣") }) Assert.True(WordAfterNumber.Yields(reading, unit, word), $"{reading} = {word} は譲る");
    }

    /// <summary>覚えた名前 + 敬称も外さない。参照・サンプル のように、敬称と同じ読みで始まる別の語が続くときは外す。</summary>
    [Test]
    public static void Req155_LearnedName_BeforeHonorific_IsStillUsed()
    {
        All(() => Learned(("けん", "健"), ("けんさん", "健さん"), ("まいさん", "舞さん")), () => null, null, ("3kennsann", "3健さん"), ("3maisanntoau", "3舞さんと会う"), ("3kennsama", "3健様"), ("3kennsannkita", "3健さん来た"));
        All(() => Learned(("けん", "健")), () => null, null, ("3kennsannsyousita", "3件参照した"));
        All(() => null, Registered, null, ("3kennsennsei", "3健先生"), ("3maisannpuru", "3枚サンプル"));
        Assert.True(!WordAfterNumber.StartsWithPersonName("めいさま") && !WordAfterNumber.StartsWithPersonName("にんさま"), "3名さま は名前ではない");
        Assert.True(WordAfterNumber.StartsWithPersonName("けんせんぱいと"), "3健先輩と");
    }

    /// <summary>Delete で外した語 (要件 072) は、2 番目にも出さない。</summary>
    [Test]
    public static void Req155_HiddenWord_IsNotOffered()
    {
        var hidden = new HiddenConversions();
        hidden.Add("まい", "舞");
        var k = new CompositionTests.Keyboard(history: Names(), converter: new RecordedConverter(), hidden: hidden);
        k.Type("10mai ");
        k.Press(VirtualKeys.Right);
        Assert.True(!k.Host.View!.Candidates.Contains("舞"), string.Join("・", k.Host.View!.Candidates));
    }

    /// <summary>候補の一覧を広げても 2 番目のまま。</summary>
    [Test]
    public static void Req155_YieldedWord_StaysSecond_WhenExpanded()
    {
        var k = new CompositionTests.Keyboard(history: Names(), converter: new RecordedConverter(), moreCandidates: reading => reading == "まい" ? ["枚", "米", "毎", "舞"] : []);
        k.Type("10mai ");
        k.Press(VirtualKeys.Right);
        k.Type(" ");
        Assert.Equal("枚・舞", string.Join("・", k.Host.View!.Candidates.Take(2)));
        Assert.Equal("10舞", k.Host.View!.Text, "Space でもう 1 回押すと 舞");
    }

    /// <summary>変換エンジンの答えが数える単位でない (3感が) なら、覚えた字を使う。</summary>
    [Test]
    public static void Req155_LearnedWord_IsUsedWhenAnswerIsNotACounter() => All(Names, () => null, null, ("3kannga", "3勘が"));

    /// <summary>数字の無いところと、日付・時刻・分数・月日に見える小数・英字につながる数字・確定した西暦の後ろは変えない。</summary>
    [Test]
    public static void Req155_OtherPlaces_AreUnchanged()
    {
        All(Names, () => null, null, ("mai", "舞"), ("maiwo", "舞を"), ("12/25kenntoau", "12/25健と会う"), ("10:30maitoau", "10:30舞と会う"), ("1/2kenntoau", "1/2健と会う"), ("1/2mai", "1/2舞"),
            ("12.25kenntoau", "12.25健と会う"), ("12.25mai", "12.25舞"), ("iphone3mai", "iphone3舞"));
        All(Names, () => null, "2026", ("kenntoau", "健と会う"));
        All(() => null, Registered, null, ("mai", "舞"), ("kenngakita", "健が来た"), ("12/25maitoau", "12/25舞と会う"), ("1/2kenntoau", "1/2健と会う"), ("12.25kenntoau", "12.25健と会う"), ("iphone3mai", "iphone3舞"));
        All(() => null, () => null, null, ("12/25okuno", "12/25奥の"), ("v3.5okuno", "v3.5奥の"), ("iphone3mannno", "iphone3マンの"));
    }

    /// <summary>先に確定した数字の後ろでは、登録した語と 億・兆 は今のまま (名前や 奥の・町の と見分けられない)。</summary>
    [Test]
    public static void Req155_AfterCommittedNumber_RegisteredWordAndScalesAreUnchanged()
    {
        All(() => null, Registered, "10", ("maiwo", "舞を"));
        All(() => null, () => null, "10", ("tyouno", "町の"), ("okuno", "奥の"));
    }

    /// <summary>読みが数えることばとちょうど同じでない登録語・敬称が続く登録語と、変換エンジンの答えが数えることばでない (3感が) ときは外さない。</summary>
    [Test]
    public static void Req155_RegisteredName_IsStillUsed() =>
        All(() => null, Registered, null, ("3kaito", "3海斗"), ("3kaitoasobu", "3海斗遊ぶ"), ("3kannga", "3環が"), ("3ryou", "3リョウ"), ("3kennsann", "3健さん"), ("2maityann", "2舞ちゃん"), ("3rennkunn", "3蓮君"), ("3maisama", "3舞さま"));

    /// <summary>数字の後ろに書く字を登録した人 (圏) は、助詞が付いていても今までどおり。</summary>
    [Test]
    public static void Req155_RegisteredWrittenWord_IsStillUsed()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("けん", "圏") is null, "登録できる");
        All(() => null, () => words, null, ("3kennto", "3圏と"));
    }

    [Test]
    public static void Req155_OrdinaryWords_AreNotScales() =>
        All(() => null, () => null, null, ("3mannsyonn", "3マンション"), ("3mannga", "3漫画"), ("3mannseru", "3マンセル"), ("3tyousei", "3調整"), ("3tyouhodo", "3帖ほど"), ("3manntowokau", "3マントを買う"), ("3manntoga", "3マントが"), ("3mannde-", "3万デー"), ("3okuzyou", "3屋上"), ("3mannraibu", "3満LIVE"));

    /// <summary>万・億・兆 を直すのに、変換エンジンには余分に頼まない。</summary>
    [Test]
    public static void Req155_Scales_DoNotAskTheEngineAgain()
    {
        foreach (var typed in new[] { "3mannno", "3okuno", "10tyouno" })
        {
            var converter = new RecordedConverter();
            Keyboard(live: true, converter: converter).Type(typed + " ");
            Assert.True(!converter.Asked.Any(r => r.StartsWith("35", StringComparison.Ordinal)), typed + ": " + string.Join(",", converter.Asked));
        }
    }

    /// <summary>覚えた記録は消さない: 数字の後ろで 枚 を確定しても、数字の無いところでは 舞 のまま。</summary>
    [Test]
    public static void Req155_LearnedWord_IsKeptInHistory()
    {
        var history = Names();
        var k = Keyboard(history);
        k.Type("10mai \n");
        Assert.Equal("舞", history.Get("まい"));
    }
}
