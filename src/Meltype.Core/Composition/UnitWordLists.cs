// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>2 文字以上の単位の種類。後ろによく来る語が違う (30mm板 は 30m見た、60ms応答 は 60m相当 とも読める)。</summary>
internal enum LongUnitKind { Other, Length, Time }

/// <summary>
/// 要件 146: 数字 + 単位 の区切りを決めるときに使う、語の一覧。<see cref="CompositionDetector"/> の単位の区切り (CompositionDetector.Units.cs) が使う。
/// 「単位の後ろによく来る語」は、助詞 (<see cref="CompositionDetector.NounEndings"/>) に足す。よく使う語の一覧 (readings.txt) にある語も、ここに書くと、その単位の後ろで優先する。
/// 語を足すと、同じ綴りの別の読みが負ける。足したら Req146_TwoLetterUnits_KeepWords・Req146_PlainNumbersStay・Req146_CountersStay を流すこと。
/// </summary>
internal static class UnitWordLists
{
    // どの単位の後ろにも来る語
    private static readonly string[] AfterAnyUnit =
    [
        "じゃ", "ばかり", "のみ", "みたい", "っぽい", "では", "でも", "での", "には", "にも", "とは", "との", "への", "からの", "までの", "よりも", "とか", "だと", "ならでは", "なのに", "なので", "だけど", "という", "かな", "かなあ", "かも", "ごとに", "だし", "だって", "だろう", "でしょ", "でしょう", "がいい", "もいい", "でいい",
        "あれば", "いじょう", "いか", "いない", "いがい", "いこう", "いぜん", "みまん", "ぜんご", "あたり", "あまり", "ちょう", "じゃく", "ていど", "ぶん", "まえ", "よう", "たいおう", "ほしい", "いらない", "いらん",
    ];

    /// <summary>1 文字の単位 (小文字) ごとの、すぐ後ろによく来る語。</summary>
    public static readonly Dictionary<char, HashSet<string>> SuffixesAfterLetter = Suffixes(new Dictionary<char, string[]>
    {
        ['k'] = ["がしつ", "がぞう", "がめん", "もにたー", "もーど", "ばん", "ばんぐみ", "ばーじょん", "びでお", "ますたー", "みらーれす", "むけ", "がわ", "どうが", "えいぞう", "てれび", "さつえい", "ごうせい"],
        ['g'] = ["ばんど", "ばん", "ばーじょん", "びーむ", "つうしん", "かいせん", "すまほ", "おおい", "おもい", "おおきい", "いり", "おき"],
        ['m'] = ["さき", "そう", "てまえ", "みぎ", "ひだり", "しほう", "しんど", "しょうがい", "うえ", "した", "よこ", "おき", "おくれ", "いどう", "えんちょう", "むこう"],
        ['p'] = ["てれび", "どうが", "がしつ", "がぞう", "がめん", "もーど", "ばん"],
        ['w'] = ["そうとう", "でんげん", "じゅうでん", "きゅう", "しゅつりょく"],
        ['v'] = ["でんげん", "けいとう", "しき"],
        ['l'] = ["いり", "おちゃ", "おゆ", "ぺっと", "ぺっとぼとる", "ぼとる"],
        ['d'] = ["ぷりんたー", "ぴくちゃー", "えいが", "えいぞう", "あにめ", "あくしょん", "いんさつ", "いらすと", "いめーじ", "おんきょう", "おぶじぇくと", "もでる", "しょり"],
        ['t'] = ["とらっく", "だんぷ", "はん"],
        ['h'] = ["えいぎょう", "うけつけ", "おーぷん", "おき", "おくれ", "はん"],
        ['s'] = ["おき", "おくれ", "かん"],
        ['b'] = ["もでる"],
        ['f'] = ["えれべーたー", "えんとらんす", "おふぃす", "おりる", "おりて", "おりた"],
    });

    /// <summary>1 文字の単位ごとの、すぐ後ろによく来る動詞の語幹 (4k見る・100m歩く・24p撮った)。</summary>
    public static readonly Dictionary<char, HashSet<string>> StemsAfterLetter = Sets(new Dictionary<char, string[]>
    {
        ['k'] = ["みる", "みた", "みて", "みれ"],
        ['m'] = ["あるい", "あるく", "あるき", "あるける", "およい", "およぐ", "およぎ", "およげ", "はしっ", "はしる", "はしり", "はしれ", "すすん", "すすむ", "すすめ", "さがっ", "さがる", "もぐっ", "もぐる"],
        ['p'] = ["とっ", "とる", "とり", "とれ", "とれる"],
    });

    public static LongUnitKind KindOf(string unit) => unit.ToLowerInvariant() switch
    {
        "mm" or "cm" or "nm" or "um" => LongUnitKind.Length,
        "ms" or "ns" => LongUnitKind.Time,
        _ => LongUnitKind.Other,
    };

    /// <summary>2 文字以上の単位の、すぐ後ろによく来る語。1 文字の単位と取り合うのは母音・や行で始まる語だけなので、それだけを書く。</summary>
    public static readonly Dictionary<LongUnitKind, HashSet<string>> SuffixesAfterLongUnit = Suffixes(new Dictionary<LongUnitKind, string[]>
    {
        [LongUnitKind.Other] = ["おき", "おおい", "おもい", "おおきい", "おおきく", "おおく", "おくれ", "おそい", "おそく", "おうとう", "うえ", "うち", "いどう", "うかい", "えんちょう", "よゆう", "いり", "いっしゅう", "おーばー", "あっぷ", "あいだ", "はん", "いい", "あかん", "やばい"],
        [LongUnitKind.Length] = ["おき", "おおい", "おおきい", "おおきく", "おおく", "あつ", "うすぎり", "うすで", "うすがた", "うすめ", "あつぎり", "あつで", "いた", "おく", "うえ", "うち", "あな", "あき", "いどう", "えんちょう", "よゆう", "おーばー", "あいだ", "いい", "あかん", "やばい"],
        [LongUnitKind.Time] = ["おき", "おおい", "おくれ", "おそい", "おそく", "おうとう", "えんちょう", "おーばー", "あいだ", "いい", "あかん", "やばい"],
    });

    public static readonly HashSet<string> StemsAfterLongUnit = new(
    [
        "あるい", "あるく", "あるき", "あるける", "およい", "およぐ", "およぎ", "およげ", "おとし", "おとす", "おとせ", "おとさ", "おち", "あげ", "あがっ", "あがる", "あがり", "あけ", "あい", "いれ", "うごい", "うごく", "うごか", "おし", "おす", "おい", "おろし", "おくっ", "おくる",
        "えぐる", "えぐっ", "えぐれ", "えぐり", "いっ", "いく", "いけ", "うめ", "あっ", "ある", "あり", "あれば", "えた", "えて", "える", "えらんだ", "えらんで", "えらば", "えらぶ", "えらび", "えらべ", "うっ", "うる", "うり", "うすめ", "うつし", "うつす", "あまっ", "あまる", "あずけ",
    ], StringComparer.Ordinal);

    /// <summary>1200W|は|この…・65W|は|まだ: Wh + あこの・あまだ より、W + は を選ぶ語。</summary>
    public static readonly string[] AfterTopicMarker = ["この", "これ", "ここ", "その", "それ", "そこ", "あの", "どの", "どう", "もう", "まだ", "たりな", "ちょっと"];

    /// <summary>
    /// 1 文字の単位 + この語は、日本語 (100|まるいた・500|ぎり) として読めても単位にする。Units はその単位。
    /// Next は、続いてよい字 (空なら何でもよい)。NotNext は、続いてはいけない字。MustContinue は、語で終わるときは単位にしない (100|もよい は 100も良い)。
    /// </summary>
    public readonly record struct UnitFirstWord(string Word, string Units, string Next = "", string NotNext = "", bool MustContinue = false);

    public const string ParticleHeads = "のにをでがはもとなだへや";

    public static readonly UnitFirstWord[] UnitFirstWords =
    [
        new("いじょう", "gmwvlptdhkcfbs", ParticleHeads), new("いない", "gmwvlptdhcfbs", ParticleHeads), new("いか", "gmwvlptdhcfb", ParticleHeads), new("ある", "mg", "のがはもとけしよねなか"),
        new("いり", "gl", ParticleHeads), new("いれ", "gl", "たるてば", MustContinue: true), new("うっ", "g", "たて", MustContinue: true), new("あげ", "g", "たるて", MustContinue: true), new("やせ", "g", "たるて", MustContinue: true),
        new("あった", "g"), new("あって", "g"), new("おとした", "mg"), new("うしろ", "m", ParticleHeads),
        new("あるい", "m", "たて", MustContinue: true), new("あるく", "m"), new("あるき", "m"), new("あるけ", "m", "るたばなま", MustContinue: true),
        new("およいだ", "m"), new("およいで", "m", NotNext: "す", MustContinue: true), new("およぐ", "m"), new("およぎ", "m"), new("およげ", "m", "るたばなま", MustContinue: true),
        new("あがっ", "m", "たて", MustContinue: true), new("あがる", "m"), new("いっ", "m", "たて", MustContinue: true), new("いくと", "m"), new("おりる", "m"), new("おりた", "m"), new("おりて", "m"), new("おちた", "m"), new("おちて", "m"), new("おちる", "m"),
        new("やった", "h"), new("やって", "h"), new("やる", "h"), new("やすん", "s"), new("やすむ", "s"), new("やすみ", "s"),
    ];

    /// <summary>24h|あいてる。ほかの数字では 3|はいてる (履いてる) と読む。</summary>
    public static readonly UnitFirstWord OpenAllDay = new("あいて", "h", "るたいまなも", MustContinue: true);

    /// <summary>数字のすぐ後ろの、数えることば。</summary>
    public static readonly HashSet<string> Counters = new(
    [
        "つ", "こ", "にん", "めい", "かい", "がい", "ばん", "ど", "ほん", "ぼん", "ぽん", "まい", "さつ", "だい", "ひき", "びき", "ぴき", "わ", "とう", "けん", "げん", "そく", "ちゃく", "つう", "てん", "もん",
        "く", "じ", "じかん", "ふん", "ぷん", "びょう", "びょうかん", "にち", "しゅう", "しゅうかん", "かげつ", "がつ", "げつ", "ねん", "せいき", "さい", "ちょうめ", "ばんち", "ごう", "ごうしつ", "しつ", "せき", "せん", "ほ", "ぽ", "はく", "ぱく", "はつ", "ぱつ", "そう", "つい", "かいてん", "ばい", "はい", "ぱい", "ば", "たく", "まんにん", "だーす",
        "さら", "ぜん", "きれ", "つぶ", "てき", "はこ", "ばこ", "ぱこ", "くみ", "ぐみ", "せっと", "ぺーじ", "ぎょう", "れつ", "だん", "しゅるい", "とおり", "どおり", "どり", "かこく", "かしょ", "きょく", "さく", "まく", "しょう", "へん", "べん", "ぺん", "かん", "じょう", "こう", "もじ", "ご", "しゅ", "けた", "わり", "ぶ", "ぶんのいち", "ぶんかつ", "りん",
        "えん", "どる", "まん", "おく", "ちょう", "ひゃく", "びゃく", "ぴゃく", "ぽいんと", "しゃ", "きろ", "めが", "ぎが", "てら", "ぴん", "きゅう", "ぐらむ", "とん", "りっとる", "わっと", "ぼると", "めーとる", "せんち", "みり", "いんち", "しょく", "ぷく", "ひょう", "ひょうさ", "ぴょう", "ぱーせんと", "がっき", "せい", "き",
        "ぐち", "ぐん", "だて", "ばしら", "ふくろ", "ぶくろ", "びん", "ぞく", "ぞう", "たい", "きゃく", "きょう", "けい", "たば", "へや", "ますめ",
    ], StringComparer.Ordinal);

    /// <summary>かなで書く単位 (5ギガ・3キロ)。続きが何でも、数字のすぐ後ろでは日本語。</summary>
    public static readonly string[] SpelledUnits = ["ぎが", "めが", "てら", "きろ", "ぺいじ"];

    /// <summary>数字の後ろに続く、型番の語 (iPhone13Mini・5Studio)。</summary>
    public static readonly string[] NameWords = ["Mini", "Vita", "Tele", "Studio", "Skin"];

    /// <summary>大文字で始まる名前の後ろによく来るのに、よく使う語の一覧に無い続き (5Score|ください)。</summary>
    public static readonly string[] AfterName = ["ください", "ござい", "めだ", "めの", "めは", "めで", "めに", "めを", "めが", "めも", "めと", "めから", "めまで", "めする", "にさんか"];

    /// <summary>
    /// 名前 + 数字の後ろ (iPhone16・M4・PS5) だけで、型番の続きとみる語。
    /// 英単語の一覧全部にはしない (GH5S|はたかい の sha、LTE4G|ぷらん の gpu、Mac3D|あにめ の dan も英単語になる)。
    /// </summary>
    public static readonly string[] NameWordsAfterName = ["Pro", "Max", "Mini", "Studio", "Pen", "Phone", "Plus", "Slim", "Vita", "Tele", "Power", "Color", "Classic", "Compact", "Series", "Special", "Print", "Screen", "Server", "Mobile", "Tab", "Fold", "Flip", "Green"];

    /// <summary>数えることばの後ろに来る、よく使う語の一覧に無いか、短い続き (3秒後・3回目・2度来て・3個した)。</summary>
    public static readonly string[] AfterCounter =
    [
        "め", "ご", "まえ", "かん", "ぶん", "はん", "あと", "さき", "いじょう", "いか", "いない", "いこう", "いぜん", "いがい", "ぜんご", "みまん", "きざみ", "おき", "ちょう", "きて", "きた", "きま", "こな", "くる", "くれ", "くだ", "した", "して", "しろ", "する", "しま", "しな", "みた", "みて", "みる", "たり", "いら", "いり", "いっ",
        "な", "さ", "ぞ", "わ", "じゃ", "ばかり", "のみ", "らしい", "みたい", "だろ", "でしょ",
    ];

    /// <summary>っ の後ろに続く数えることば (1個・8歳・10分・6種類)。</summary>
    public static readonly string[] SokuonCounters =
    [
        "こ", "かい", "かいてん", "かげつ", "かしょ", "かこく", "けん", "き", "きょく", "く", "くみ", "こう", "かん", "けた", "きろ", "こく",
        "さい", "さいじ", "さつ", "しゅう", "しゅうかん", "しゅるい", "しょく", "しょう", "せき", "せん", "せんち", "せっと", "せい", "そく", "そう", "しゃ", "しん",
        "ちゃく", "ちょう", "ちょうめ", "つう", "つい", "つぼ", "つぶ", "とう", "とうしょう", "とん", "てん", "てき",
        "ぱ", "ぱい", "ぱく", "ぱつ", "ぺーじ", "ぴき", "ぴょう", "ぴょうかん", "ぷん", "ぷんかん", "ぷく", "ぺん", "ぽ", "ぽん", "ぽう",
    ];

    /// <summary>どの単位の後ろにも来る語と、助詞。</summary>
    public static readonly HashSet<string> SuffixesAfterEveryUnit = new(CompositionDetector.NounEndings.Concat(AfterAnyUnit), StringComparer.Ordinal);

    private static Dictionary<TKey, HashSet<string>> Suffixes<TKey>(Dictionary<TKey, string[]> words) where TKey : notnull =>
        Sets(words.ToDictionary(p => p.Key, p => CompositionDetector.NounEndings.Concat(AfterAnyUnit).Concat(p.Value).ToArray()));

    private static Dictionary<TKey, HashSet<string>> Sets<TKey>(Dictionary<TKey, string[]> words) where TKey : notnull =>
        words.ToDictionary(p => p.Key, p => new HashSet<string>(p.Value, StringComparer.Ordinal));
}
