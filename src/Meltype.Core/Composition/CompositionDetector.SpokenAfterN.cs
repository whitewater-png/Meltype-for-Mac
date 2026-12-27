// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>「〜ん」の後ろの って・っす など (すみませ|n|t|te) を、ん を n 1 回で打っても英単語 (sent) に割らない (要件 148)。</summary>
public sealed partial class CompositionDetector
{
    // 英単語のすぐ後ろに付く、て で始まる語の頭 (int|定義、font|テスト)。Except の字が続くか、て を除いた残りがよく使う読みの 4 文字以上の語なら、って + 日本語 (って|ストーカー、って|イギリス、って|ストレス)
    private static readonly (string Head, string Except)[] CodeWordsAfterEnglish = [("ていぎ", ""), ("ていすう", ""), ("てすと", "ーっ")];

    // 同じく、font|提供・font|的な など。〜ん が前の字とつなげて日本語の語になるとき (高|いん) は見ない (って|意識・って|医者・って|移動・って|気になる・って|続く・って|準備)
    private static readonly (string Head, string Except)[] WordsAfterEnglish =
        [("ていあ", ""), ("ていきょ", ""), ("ていし", "きゃょ"), ("ていせい", ""), ("ていど", "う"), ("てきごう", ""), ("てきせい", ""), ("てきせつ", ""), ("てきとう", ""), ("てきな", ""), ("てきに", "なしいかくすせさ"), ("てきよ", ""), ("てじゅん", "ばびすちぐ"), ("てつづ", "くけ"), ("てつず", "くけ")];

    // って のほかの、ん の後ろに付く話し言葉の語尾 (いいん|っすか、おかあさん|ったら、しらん|っつの、いいん|っしょ)
    private static readonly string[] SpokenEndings =
        ["すか", "すよ", "すね", "すわ", "すけど", "すけれど", "すから", "すし", "すな", "すぞ", "すぜ", "すって", "すもん", "すが", "すので", "すのに", "すんで", "すや", "しょね", "たら", "たって", "つーか", "つーの", "つーこと", "つーわけ", "つーん", "つって", "つった", "つっても", "つの", "つうか", "つうの", "つうこと", "つうわけ", "つうん"];

    /// <summary>
    /// 英単語とみた区間 [i, j) が、ん と っ の子音で終わる綴り (sen|t、in|s) で、後ろが って・っす などの話し言葉なので、日本語の途中とみるか。
    /// ・後ろが英単語らしい (<see cref="IsWordAfterEnglish"/>・<see cref="StartsEnglishWord"/>) なら、英単語のまま。
    /// ・前の字とつなげて日本語の語になる (じ|ぶん、すみま|せん、高|いん、食べ|たいん、知|らん) なら、日本語。
    /// ・ならないときは、1 音 + ん (sent = せん) か、ん までの読みが日本語の語 (saint = さいん) で、英単語とみる理由が無いときだけ、日本語。
    ///   理由: すぐ前が英単語 (web|font)、頭が小書きの読み (lint = ぃんt)、英字と覚えた語。
    /// </summary>
    private bool SplitsSpokenEnding(IReadOnlyList<CompositionUnit> units, SpanTable table, int i, int j, string pending, int japaneseStart, bool afterEnglish)
    {
        if (j - i < 3 || !EndsWithLoneSokuon(units, j) || table.HasUnreadable(i, j - 1) || char.IsAsciiLetterUpper(units[j].Raw[0])) return false;
        // 英単語でなければ、ここで見なくても英語の区間にならない (打つたびに全部の区間を調べるので、先に返す)
        var word = table.Raw(i, j).ToLowerInvariant();
        if (!IsBundledEnglishWord(word) && !IsSpellWord(word)) return false;
        // っ の後ろの読み。英字の並びの終わり (笑いの w の前も) まで読めたか
        static bool Letter(CompositionUnit unit) => char.IsAsciiLetter(unit.Raw[0]) || unit.Raw == "-";
        var rest = "";
        var k = j;
        for (; k < units.Count && rest.Length < 6 && Letter(units[k]) && units[k].Raw != "w" && units[k].Kana != units[k].Raw; k++) rest += units[k].Kana;
        var laugh = k;
        while (laugh < units.Count && units[laugh].Raw == "w") laugh++;
        var ended = laugh == units.Count || !Letter(units[laugh]);
        var ending = ended ? rest.TrimEnd('ー') : rest;
        var te = units[j].Raw == "te";
        var japanese = EndsJapaneseWord(units, japaneseStart, i, j - 1);
        if (te && IsWordAfterEnglish(k == units.Count && pending is "n" or "nn" ? rest + "ん" : rest, japanese) || StartsEnglishWord(units, table, j, pending, japanese)) return false;
        if (japanese) return te || Array.Exists(SpokenEndings, e => ending.StartsWith(e, StringComparison.Ordinal) || ended && e.StartsWith(ending, StringComparison.Ordinal));
        if (afterEnglish || units[i].Kana[0] is 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ' || Memory?.Get(word) is true) return false;
        if (!te && !(ended && ending is "す" or "しょ") && !Array.Exists(SpokenEndings, e => ending.StartsWith(e, StringComparison.Ordinal))) return false;
        return j - i == 3 || !IsBundledEnglishWord(table.Raw(i, j - 1)) && IsCommonReading(Kana(units, i, j - 1));
    }

    /// <summary>
    /// 単位 i の前の日本語の字 (単位 from から。4 つまで) からつなげて end で終わる読みが、日本語の語か。
    /// 一覧の語 (じぶん・びょういん)、〜ません、〜ちゃん、〜らん・〜るん・〜わん (知らん・するん・言わん)、い・う で終わる 3 音以上の一覧の語 + ん (わるいん・ちがうん)、〜たいん。
    /// 文の途中で、前に付くのが助詞・い・な の 1 音だけなら (この|rent の のれん、あたらし|い|int の いいん、おおき|な|int の ないん)、一覧の語でも数えない。
    /// </summary>
    private static bool EndsJapaneseWord(IReadOnlyList<CompositionUnit> units, int from, int i, int end)
    {
        // 〜ちゃん と、前に字がある らん・るん・わん (知|rant、す|runt、言|want)
        if (end - i == 2 && (units[i].Kana == "ちゃ" || i > from && units[i].Kana is "ら" or "る" or "わ")) return true;
        // 〜たいん。た の前は、い段か え段 (たべたいん・わす|retain|s)。この|taint・mountain は違う
        var ta = end - 3;
        if (ta > from && units[ta].Kana == "た" && units[ta + 1].Kana == "い" && units[ta - 1].Raw[^1] is 'i' or 'e') return true;
        for (var start = i - 1; start >= from && start > i - 5 && units[start].Kana != units[start].Raw; start--)
        {
            var kana = Kana(units, start, end);
            if (kana == "ません" || kana is [_, _, .., 'い' or 'う', 'ん'] && IsCommonReading(kana[..^1])) return true;
            if (IsCommonReading(kana) && !(start == i - 1 && start > from && "はがをにのでともへやいな".Contains(kana[0]))) return true;
        }
        return false;
    }

    /// <summary>
    /// て の後ろまでの読みが、って + 日本語ではなく、英単語のすぐ後ろに付く語か (int|ていぎ、font|てきよう)。
    /// てん・てー で始まる語は、ってんだ・ってんの・ってんで・ってんね・ってんじゃ・ってー のほかは語とみる。
    /// 〜ん が前の字とつなげて日本語の語にならないとき (japanese でない) は、よく使う読みの 4 文字以上の語 (font|てくのろじー) も。
    /// ただし、て を除いた残りも日本語の語の頭になる (て|じょうだん = 手錠・冗談、て|ちょう = 手帳・超) なら、って + その語とみる。
    /// </summary>
    private static bool IsWordAfterEnglish(string rest, bool japanese)
    {
        bool Starts((string Head, string Except) word) => rest.StartsWith(word.Head, StringComparison.Ordinal) && !(rest.Length > word.Head.Length && word.Except.Contains(rest[word.Head.Length]));
        if (rest is ['て', 'ん', not ('だ' or 'の' or 'で' or 'ね'), ..] && !rest.StartsWith("てんじゃ", StringComparison.Ordinal) || rest is ['て', 'ー', not 'ー', ..]) return true;
        if (Array.Exists(CodeWordsAfterEnglish, Starts)) return !StartsListed(rest[1..], 4);
        return !japanese && (Array.Exists(WordsAfterEnglish, Starts) || StartsListed(rest, 4) && !StartsListed(rest[1..], 3));
    }

    /// <summary>読みの頭が、よく使う読みの length 文字以上の語か。</summary>
    private static bool StartsListed(string kana, int length)
    {
        for (; length <= kana.Length; length++)
        {
            if (IsCommonReading(kana[..length])) return true;
        }
        return false;
    }

    /// <summary>
    /// 単位 k から、英単語が始まるか (fon|t|text)。かなでも最後まで読める綴り (texture) は、6 文字以上のときだけ (tenet・tease・terai は って|ネット・って|焦った・って|来週)。
    /// 〜ん が前の字とつなげて日本語の語になる (japanese) ときは、打ちかけの子音 1 つで 4 文字になる綴り (高いんって|あm の team) は、続きを待つ。
    /// </summary>
    private bool StartsEnglishWord(IReadOnlyList<CompositionUnit> units, SpanTable table, int k, string pending, bool japanese)
    {
        for (var end = table.LastLetterEnd(k); end > k; end--)
        {
            var tail = end == units.Count ? pending : "";
            var length = table.Length(k, end, pending);
            if (length is >= 4 and <= 24 && (length > 5 || table.HasUnreadable(k, end) || tail is ['x' or 'l', ..] || !japanese && tail is not ("" or "n" or "nn")) &&
                IsKnownEnglishWord(table.Raw(k, end) + tail)) return true;
        }
        return false;
    }
}
