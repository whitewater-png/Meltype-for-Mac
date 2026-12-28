// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Globalization;
using System.Text.RegularExpressions;

namespace Meltype.Composition;

/// <summary>変換する読みのすぐ前にある、変換エンジンに渡さずに決めた数字の種類 (要件 149)。</summary>
[Flags]
internal enum NumberKind
{
    /// <summary>数えることばを直さない: 数字が無い、日付・時刻・時間帯・得点・電話番号・版の番号 (12/25・10:30・10-12・2-1・1.5.0)、英字や # につながる数字 (v3.5・#3)。</summary>
    None = 0,

    /// <summary>整数: 1,980・(3・合計:3。</summary>
    Whole = 1,

    /// <summary>小数: 3.5。見出しの番号 (2.1) と見分けられない。</summary>
    Decimal = 2,

    /// <summary>量の範囲: 2-3・5-10・1,000-2,000。</summary>
    Range = 4,

    /// <summary>分数: 1/2・3/4。日付と見分けられない。</summary>
    Fraction = 8,

    /// <summary>量かどうかわからない数字: 先に確定した数字 (10・iOS 18) と、月日に見える小数 (12.25)。</summary>
    Unsure = 16,

    /// <summary>先に確定した、西暦らしい 4 けた (2026)。</summary>
    Year = 32,

    /// <summary>数量とわかる数字。</summary>
    Amount = Whole | Decimal | Range,
}

/// <summary>
/// 要件 149 (案 C): 数字のすぐ後ろの「数えることば」(円・人・個) を、別の字に変換しない (1,980塩 → 1,980円、(3任) → (3人))。
/// 記号とつながった数字と確定済みの数字は、変換エンジンに渡さない。続きの「えん」は、前に数字があることが伝わらないまま、単独の語 (塩) として変換されていた。
/// このファイルは決まりだけを持つ: 前の数字の種類 (<see cref="Before"/>)、頼み直すか (<see cref="Asks"/>)、頼み直した答えを採用するか (<see cref="Accepts"/>)。
/// 変換エンジンに頼むのは CompositionController.ConvertAfterNumber。
/// 得: 値段・人数・時間・割合を、記号つきでも書ける。損: 見出しの番号と時間帯は、小数・量の範囲と見分けられない (2.1習慣の見直し → 2.1週間の見直し、10-15子が起きた → 10-15個が起きた)。
/// 条件は、本物の azooKey の答えを約 4 万打鍵で打ち比べて決めた。一覧に語を足すときは、同じ読みのふつうの語と、頭が同じ数えることばの両方を打って確かめる
/// (片方だけ見ると、もう片方が崩れる。書いて を守ろうとして、2-3回程度 を止めたことがある)。
/// </summary>
internal static partial class CounterAfterNumber
{
    /// <summary>頼み直すときに、読みの頭に付ける数字。2 けたならどれでもほぼ同じ答えになる (1 けただと つ部 のように崩れる) ので、特別な読みの無いものにした。</summary>
    public const string Head = "35";

    // ---- 表 ----

    /// <summary>数えることば。After は、どの数字の後ろで使うか。</summary>
    private sealed record Counter(string Reading, string Text, NumberKind After);

    /// <summary>どれも、数字を付けて頼むと正しくなり、単独では別の字になることがあるもの。</summary>
    private static readonly Counter[] Counters =
    [
        .. Table(NumberKind.Amount | NumberKind.Unsure,
            "せんえん=千円 だい=台 かい=回 かい=階 ど=度 てん=点 ぱい=杯 そく=足 つぶ=粒 はこ=箱 わり=割 ばい=倍 どる=ドル ふん=分 ぷん=分 びょう=秒 しゅうかん=週間 " +
            "かげつ=か月 かげつ=ヶ月 かげつ=カ月 かげつ=ヵ月 にち=日 にちかん=日間 さい=歳 さい=才 じごろ=時頃 きろ=キロ とん=トン せんち=センチ めが=メガ つぼ=坪 だん=段 しょく=食 はく=泊 ぱく=泊 " +
            "かいぶん=回分 まん=万 ちょうえん=兆円 とうぶん=等分 はん=版 しゃく=尺 すん=寸 こうねん=光年 じはん=時半 しんすう=進数"),
        .. Table(NumberKind.Amount | NumberKind.Unsure | NumberKind.Year, "えん=円 にん=人 ねん=年"),
        .. Table(NumberKind.Amount | NumberKind.Unsure | NumberKind.Fraction, "こ=個 まい=枚 ほん=本 ぼん=本 ぽん=本 はい=杯 たば=束 ふくろ=袋 きれ=切れ ごう=合"),
        // 小数にはまず付かないもの。小数の後ろでも使うと、見出しの番号や版の番号の後ろの語を壊す (2.1表の作成 → 票の、3.2県の条例 → 件の、17.2急に → 級に)
        .. Table(NumberKind.Whole | NumberKind.Range | NumberKind.Unsure,
            "けん=件 けん=軒 ばん=番 さつ=冊 とう=頭 とう=等 くみ=組 しょう=章 こう=項 しゃ=社 もん=問 しゅうねん=周年 ねんせい=年生 さいじ=歳児 はつ=発 ごうせん=号線 ごうき=号機 ばんせん=番線 ごうとう=号棟 ごうかん=号館 " +
            "ちょうめ=丁目 どめ=度目 い=位 ご=語 きゅう=級 がい=階 わ=話 ほ=歩 ぶ=部 さら=皿 ひき=匹 かこく=か国 かこく=カ国 かこく=ヶ国 かこく=ヵ国 かしょ=箇所 かしょ=か所 かしょ=カ所 かしょ=ヶ所 しき=式 へん=編 れん=連 " +
            "じょう=条 たく=択 しつ=室 つう=通 しゅ=種 かいき=回忌"),
        .. Table(NumberKind.Whole, "ひょう=票 ぶん=分 しんとう=親等 かねん=カ年 かねん=か年 かねん=ヶ年 かねん=ヵ年 せつ=節"),
        .. Table(NumberKind.Range, "かいせん=回戦"),
        .. Table(NumberKind.Whole | NumberKind.Range, "きせい=期生"),
        .. Table(NumberKind.Whole | NumberKind.Decimal, "おく=億 てら=テラ からっと=カラット"),
    ];

    /// <summary>数えることばの前に付いてよい大きな数 (3万円・1億人)。</summary>
    private static readonly (string Reading, string Text)[] Scales = [("", ""), ("まん", "万"), ("おく", "億")];

    /// <summary>万・億 の後ろに付くもの。ほかは付けない (満載 → 万歳、臆病 → 億秒 になる)。</summary>
    private static readonly string[] AfterScale = "円 人 件 回 個 台 枚 本 冊 部 歩 年 トン 社 匹".Split(' ');

    /// <summary>
    /// 数えることばのすぐ後ろに付く、決まった続き (円|以上・人|前・時間|半)。To は付く相手 (空なら何にでも)。
    /// Strong は、今の答えがふつうの語として通っていても採用するもの (塩分 → 円分、人文 → 人分)。
    /// </summary>
    private sealed record Suffix(string Reading, string Text, bool Strong, string[] To)
    {
        /// <summary>この数えることば (counter) に付くか。円・人 は、千円・万人 のように前に字があってもよい。</summary>
        public bool Fits(string counter) => To.Length == 0 || To.Any(to => counter == to || to is "円" or "人" && counter.EndsWith(to, StringComparison.Ordinal));
    }

    private const string Durations = "分 秒 時間 日 年 週間 か月 ヶ月 カ月 ヵ月";
    private const string Amounts = "円 人 件 個 台 枚 本 冊 社 キロ トン センチ 度 万 割 点 " + Durations;
    private const string Spans = "日間 泊 " + Durations;

    private static readonly Suffix[] Suffixes =
    [
        .. Suffixed(true, "いじょう=以上 いか=以下 いない=以内 いこう=以降 みまん=未満 ぜんご=前後 ていど=程度"),
        .. Suffixed(true, "ぶん=分", "円 人 個 枚 本 台 回 食 杯 袋 箱 冊 粒 切れ 週間 時間 日 年 か月 ヶ月 カ月 ヵ月"),
        .. Suffixed(true, Ordinal + "=目", "回 度 人 個 枚 本 件 番 杯 台 問 段 泊 匹 冊 組 社 日 年 話"),
        .. Suffixed(true, "きょう=強 じゃく=弱", Amounts),
        .. Suffixed(true, "まんてん=満点", "点"),
        .. Suffixed(true, "だい=台", "円 点 度 歳 分 秒 番 人 件 回 本 万"),
        .. Suffixed(true, "まえ=前", "人 個 " + Spans),
        .. Suffixed(true, "かぞく=家族 たいせい=体制", "人"),
        .. Suffixed(true, "ご=後 かん=間 はん=半", Spans),
        .. Suffixed(false, "そうとう=相当 ひつよう=必要 たり=足り たら=足ら げんてい=限定 ぜい=税 たっせい=達成 とっぱ=突破 さいせい=再生 ちょう=超 ごえ=超え こえ=超え こえ=越え びき=引き ぞう=増 げん=減 のこ=残 ちか=近 あま=余 さき=先"),
        .. Suffixed(false, "いり=入り", "個 枚 本 袋 粒 冊"),
        .. Suffixed(false, "した=下 うえ=上", "歳 段 円 点 級 個"),
        .. Suffixed(false, "さ=差", "点 円 秒 度 分 歳 段 票"),
        .. Suffixed(false, "さつ=札 だま=玉", "円"),
        .. Suffixed(false, "ぐみ=組 よう=用 のり=乗 せい=制", "人"),
    ];

    /// <summary>順番の 目。小数には付かない (3.5個目 とは言わない)。</summary>
    private const string Ordinal = "め";

    /// <summary>後ろの「か」を問いかけと読んでよいもの (演歌 → 円か)。件か (喧嘩)・項か (効果)・章か (消化) は違う。</summary>
    private static readonly string[] Askable = "円 人 個 回 枚 本 台 度 分 秒 時間 日 年 歳 点 杯 冊 泊 万円 億円 万人".Split(' ');

    /// <summary>する・した を付けてよいもの (1,980円した・3回する)。</summary>
    private static readonly string[] Doable = "円 回 泊 倍 件 度".Split(' ');

    /// <summary>1 字で語の頭に付く字 (再放送・初公開・即完売)。後ろにふつうの語が続くとき、同じ読みの数えることば (歳・発・足) と取り違えない。</summary>
    private static readonly Dictionary<string, string> Prefixes = new()
    {
        ["歳"] = "再最", ["才"] = "再最", ["発"] = "初", ["足"] = "即", ["章"] = "小", ["項"] = "高", ["等"] = "当", ["頭"] = "当", ["級"] = "急旧", ["台"] = "大",
    };

    private static IEnumerable<(string Reading, string Text)> Pairs(string words) => words.Split(' ').Select(w => w.Split('=')).Select(w => (w[0], w[1]));
    private static IEnumerable<Counter> Table(NumberKind after, string words) => Pairs(words).Select(w => new Counter(w.Reading, w.Text, after));
    private static IEnumerable<Suffix> Suffixed(bool strong, string words, string to = "") =>
        Pairs(words).Select(w => new Suffix(w.Reading, w.Text, strong, to.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    // ---- 前の数字 ----

    /// <summary>
    /// 変換する読みのすぐ前の文字 (text) の、終わりの数字の種類。committed は、text がすべて入力欄で確定済みのとき true
    /// (量とは限らない: iOS 18 この問題)。西暦らしい 4 けたは、後ろに来る語が違うので分ける (2026規制の見直し)。
    /// </summary>
    public static NumberKind Before(string text, bool committed)
    {
        var kind = Before(text);
        if (!committed || kind is not (NumberKind.Whole or NumberKind.Decimal)) return kind;
        return CommittedYear().IsMatch(text) ? NumberKind.Year : NumberKind.Unsure;
    }

    private static NumberKind Before(string text)
    {
        if (text.Length == 0 || !char.IsAsciiDigit(text[^1])) return NumberKind.None;
        var start = text.Length;
        while (start > 0 && (char.IsAsciiDigit(text[start - 1]) || text[start - 1] is '.' or ',' or ':' or '/' or '-' or '~')) start--;
        // 英字につながる数字 (v3.5・A4・iPhone15) と、番号や命令の一部 (#3・$1・2>&1) は、数ではない
        if (start > 0 && (char.IsAsciiLetter(text[start - 1]) || text[start - 1] is '#' or '$' or '@' or '_' or '\\' or '%' or '&' or '|' or ';' or '^' or '`')) return NumberKind.None;
        var number = text[start..].TrimStart('.', ',', ':', '/', '-', '~');
        if (WholeNumber().IsMatch(number)) return NumberKind.Whole;
        if (MonthAndDay().IsMatch(number)) return NumberKind.Unsure;
        if (DecimalNumber().IsMatch(number)) return NumberKind.Decimal;
        if (FractionNumber().Match(number) is { Success: true } fraction)
            return int.Parse(fraction.Groups[1].ValueSpan, CultureInfo.InvariantCulture) < int.Parse(fraction.Groups[2].ValueSpan, CultureInfo.InvariantCulture) ? NumberKind.Fraction : NumberKind.None;
        return RangeNumber().Match(number) is { Success: true } range && IsAmount(range.Groups[1].Value, range.Groups[2].Value) ? NumberKind.Range : NumberKind.None;
    }

    /// <summary>
    /// 量の範囲か: 小さい順で、10 まで (2-3)・5 の倍数どうし (5-10)・3 けた以上か小数や桁区切り (1,000-2,000)。
    /// 時間帯 (10-12)・得点 (2-1・0-1)・電話番号 (03-1234) は違う。
    /// </summary>
    private static bool IsAmount(string from, string to)
    {
        static bool Padded(string n) => n.Length > 1 && n[0] == '0' && n[1] != '.';
        static bool Parse(string n, out double value) => double.TryParse(n.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        if (Padded(from) || Padded(to) || !Parse(from, out var a) || !Parse(to, out var b) || a >= b) return false;
        if (a == 0 && b <= 10 && !from.Contains('.') && !to.Contains('.')) return false;
        return b <= 10 || a % 5 == 0 && b % 5 == 0 || from.Length > 2 && to.Length > 2;
    }

    [GeneratedRegex(@"(?<![\d,.])(19|20)[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CommittedYear();

    [GeneratedRegex("^[0-9]+(,[0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex WholeNumber();

    /// <summary>12.25 は、小数より月日のことが多い。</summary>
    [GeneratedRegex(@"^(1[0-2]|[1-9])\.(1[0-9]|2[0-9]|3[01])$", RegexOptions.CultureInvariant)]
    private static partial Regex MonthAndDay();

    [GeneratedRegex(@"^[0-9]+(,[0-9]+)*\.[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalNumber();

    [GeneratedRegex("^([0-9])/([234568]|10)$", RegexOptions.CultureInvariant)]
    private static partial Regex FractionNumber();

    [GeneratedRegex(@"^([0-9,]+(?:\.[0-9]+)?)[-~]([0-9,]+(?:\.[0-9]+)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex RangeNumber();

    // ---- 頼み直すか ----

    /// <summary>
    /// この読み (kana) を、数字を付けて頼み直すか: 読みが、その数字の後ろで使う数えることばで始まるとき。shown は今の答え。
    /// neural (Zenzai ON) では、今の答えがもう数えることばで始まっていれば頼み直さない (3.5度上がった → 3.5度あがった を防ぐ)。
    /// </summary>
    public static bool Asks(string kana, IReadOnlyList<ConversionClause> shown, NumberKind kind, bool neural)
    {
        if (kind == NumberKind.None || shown.Count == 0 || !Counters.Any(c => Follows(c, kind) && kana.StartsWith(c.Reading, StringComparison.Ordinal))) return false;
        if (CommonWord().IsMatch(kana)) return false;
        // 助詞の「は」で始まるのは、数字の説明 (1,980は|いなくなった → 杯|なくなった)
        if (shown[0].Reading == "は") return false;
        // 小数は版の番号のことがある (17.2この不具合)
        if (kind == NumberKind.Decimal && kana.StartsWith("この", StringComparison.Ordinal)) return false;
        // 値段の後ろの 買い上げる。腕を 2-3回上げる は通す
        if (kind != NumberKind.Range && kana.StartsWith("かいあげ", StringComparison.Ordinal)) return false;
        return !neural || !IsCounter(Stem(shown[0]));
    }

    private static bool Follows(Counter counter, NumberKind kind) => (counter.After & kind) != 0;

    private static bool IsCounter((string Reading, string Text) word) => Counters.Any(c => c.Reading == word.Reading && c.Text == word.Text);

    /// <summary>
    /// 数えることばと読みの頭が同じ、よく使う語 (さらに → 皿に、買い物 → 回もの)。これで始まる読みは頼み直さない。
    /// 後ろに (?!…) があるのは、頭が同じ数えることばの形を通すため (書いて は守り、回程度・回定休 は通す)。
    /// </summary>
    [GeneratedRegex(
        "^(さらに|きゅうに|ねんのため|とんでも|とんでい|とんでき|とんだし|とんと(?!か|ら)|しょうがな|しょうもな|じゅうぶん|だいぶん(?!$|[のをがにで、。])|だい(かつやく|しょうり|がめん|わりびき|かいまく|かいぎ|そうじ|こうひょう|にんき|せいこう|さくせん|へんしん|ばーげん|せーる)|とうに|とうさん|さいと|さいだー|" +
        "かいもの|かいた(?!っせい|べ|のん|のむ|たく|たか|ずね|めし|めす|いけん|すう)|かいて(?!いど|いしゅつ|いねい|つだ|んけん)|かいとい[たてく]|かいに(いく|いこ|いき|いった|いって|きた|きて|くる)|かいやす(?!み|む|ん)|" +
        "ばいと|ほんもの|ほんと(?!った|って|る|ど)|ほんま|ほんの(すこし|ちょっと|きもち)|こもの|はい[、。！？]|はいはい|はいっ|はこの|おくっ|てんと(?=$|[でをがはにのもだやなか、。])|ひきかえ|ひきわり|ひきなお|ひきつ|" +
        "どの(くらい|みち|よう|こーす|ぷらん|さいず|しょうひん|みせ|ばーじょん)|" +
        "こう(なる|なっ|なら|だ(?=$|[とかがけよねっ、。])|です|ある)|" +
        "この(よう|うえ|みせ|ばしょ|とおり|しあい|じてん|まま|あと|ひ|とき|あいだ|たび|さき|ほか|ころ|ごろ|へん|まえ|つぎ|ねだん|かかく|りょう|あじ|さいず|せいのう|くおりてぃ|でざいん|すぺっく|きかく|おおきさ|ていど|やすさ|たかさ|ひんしつ|しな|こーす|ぷらん|こ(?=$|[はがもをにとの、。])))",
        RegexOptions.CultureInvariant)]
    private static partial Regex CommonWord();

    // ---- 採用するか ----

    /// <summary>
    /// 数字を付けて頼んだ答え (answer。数字は外してある) を、今の答え (shown) の代わりに使うか。いつも使うと、延期 → 円機、最小 → 歳賞 のように、ふつうの語が壊れる。
    /// 1. 同じ読みの取り違え (塩 → 円) なら、どの数字の後ろでも。
    /// 2. 今の答えがもっと長い語 (エンデ → 円|で、ドア → 度|上がった) なら、数量の後ろで、数えることばの後ろが自然に続くときだけ。
    /// </summary>
    public static bool Accepts(IReadOnlyList<ConversionClause> shown, IReadOnlyList<ConversionClause> answer, NumberKind kind)
    {
        if (Continuation.After(answer, kind) is not { } next) return false;
        // 語の途中で切れた答え (書いて|ください → 回|てください) と、数字が続く答え
        if (next.Text is [var head, ..] && char.IsDigit(head) || next.IsWord && Inflection().IsMatch(next.Text)) return false;
        var counter = next.Counter;
        var amount = (kind & NumberKind.Amount) != 0;
        var (stemReading, stem) = Stem(shown[0]);

        // 違うのが数えることばの部分だけ (任のチーム → 人のチーム) なら、その部分 (任)。文節の切れ目が違っても、同じ読みとわかる
        var swapped = Swapped(string.Concat(shown.Select(c => c.Text)), next, amount);
        var sameReading = swapped is not null || stemReading.Length == counter.Reading.Length || shown[0].Reading.Length == counter.Reading.Length;
        var first = swapped ?? stem;
        if (sameReading)
        {
            // 今の答えが、もう数えることば: 別の数えることば (頭 → 等) にはしない。同じなら、決まった続きだけを直す (分|いない → 分|以内)
            if (IsCounter((swapped is null ? stemReading : counter.Reading, first)) && (first != counter.Text || next.IsWord)) return false;
            if (next.IsWord)
            {
                if (first.Length > 0 && Prefixes.TryGetValue(counter.Text, out var prefixes) && prefixes.Contains(first[^1]) && !(first[^1] == '大' && kind is NumberKind.Whole or NumberKind.Range)) return false;
                if (OneKanji().IsMatch(next.Text) || !amount && Noun().IsMatch(next.Text)) return false;
            }
            if (next.Kana.Length > 0 ? next.IsDoing || ShortParticles(next.Kana) : !next.Joined || swapped is not null || next.Suffix is not null) return true;
        }
        // 今の答えが、同じ字で始まる長い語 (本文 → 本|分、本棚 → 本だ|な)。段位|上 → 段|以上 は直す
        else if (first.StartsWith(counter.Text, StringComparison.Ordinal) && next.Suffix is not { Strong: true, Text: not "分" } && !(shown.Count > 1 && OneKanji().IsMatch(shown[1].Text))) return false;

        // 名前 + さん ((1遠藤さん → 円堂|さん)
        if (!amount || PersonName().IsMatch(string.Concat(shown.Select(c => c.Text)))) return false;
        if (next.Kana.Length > 0)
            return (next.IsDoing || Particles(next.Kana) || next.Kana is "か" or "かー" && Askable.Contains(counter.Text)) && !(stem.Length >= 4 && stem.All(IsKatakana));
        if (next.IsEnd || next.Suffix is { Strong: true }) return true;
        if (next.Suffix is not null || next.IsParticle) return next.IsParticle && next.Text.All(IsHiragana) || !IsWord(shown, stem, exceptFragment: true);
        if (next.Joined) return false;
        // ふつうの語が続く (度|上がった): 今の答えが、語として通っていないとき。カタカナとかなの混ざった答え (和田さん → 話|ダさん、擦った → 個|スった) は、語の途中で切れている
        return !OneKanji().IsMatch(next.Text) && !IsWord(shown, stem, exceptFragment: kind != NumberKind.Decimal) && !shown[0].Text.All(IsHiragana) && !(next.Text.Any(IsKatakana) && next.Text.Any(IsHiragana));
    }

    /// <summary>答えの頭の数えることばと、その後ろの続き。</summary>
    /// <param name="Counter">数えることば (前に 万・億 が付いてもよい)。</param>
    /// <param name="Text">すぐ後ろの字: 同じ文節の残り。無ければ次の文節。</param>
    /// <param name="Rest">数えることばの後ろの、答えの終わりまで。</param>
    /// <param name="Joined">数えることばと同じ文節に続いている (円の・人のチーム)。</param>
    /// <param name="Kana">同じ文節で、かなのまま続く部分 (円の の の、人のチーム の の)。</param>
    /// <param name="Suffix">決まった続き (円|以上)。</param>
    private sealed record Continuation((string Reading, string Text) Counter, string Text, string Rest, bool Joined, string Kana, Suffix? Suffix)
    {
        /// <summary>数えることばで終わる (1,980円)。句読点・括弧・～ の前でも (1,980円、送料込み・「1,980円」・1,980円～)。</summary>
        public bool IsEnd => Text.Length == 0 || "、。！？，．・～「」『』（）【】()".Contains(Text[0]);

        /// <summary>次の文節が、助詞で始まる (個|も)。</summary>
        public bool IsParticle { get; } = !Joined && Suffix is null && StartsWithParticle().IsMatch(Text);

        /// <summary>ふつうの語が続く (人|集まる)。</summary>
        public bool IsWord => !IsEnd && Kana.Length == 0 && Suffix is null && !IsParticle;

        /// <summary>する・した が続く (1,980円した)。</summary>
        public bool IsDoing => Doing().IsMatch(Kana) && (Doable.Contains(Counter.Text) || Counter.Text.EndsWith('円'));

        /// <summary>答えが、この種類の数字の後ろで使う数えることばで始まらなければ null。</summary>
        public static Continuation? After(IReadOnlyList<ConversionClause> answer, NumberKind kind)
        {
            var text = string.Concat(answer.Select(c => c.Text));
            if (Longest(string.Concat(answer.Select(c => c.Reading)), text, kind) is not { } counter) return null;
            var (reading, length, i) = (counter.Reading.Length, counter.Text.Length, 0);
            while (i < answer.Count && answer[i].Reading.Length <= reading && answer[i].Text.Length <= length)
            {
                reading -= answer[i].Reading.Length;
                length -= answer[i].Text.Length;
                i++;
            }
            // 後ろに「ー」のある語が続くと、答えは文節に分かれず 1 つで返る (人のチーム)。数えることばが文節の途中で終わる
            var joined = reading > 0 || length > 0;
            if (joined && (i >= answer.Count || answer[i].Reading.Length <= reading || answer[i].Text.Length <= length)) return null;
            var (nextReading, next) = i < answer.Count ? (answer[i].Reading[reading..], answer[i].Text[length..]) : ("", "");
            var kana = 0;
            while (joined && kana < Math.Min(nextReading.Length, next.Length) && nextReading[kana] == next[kana] && IsHiragana(next[kana])) kana++;
            var suffix = Suffixes.FirstOrDefault(s => !(kind == NumberKind.Decimal && s.Reading == Ordinal) && nextReading.StartsWith(s.Reading, StringComparison.Ordinal) && next.StartsWith(s.Text, StringComparison.Ordinal) && s.Fits(counter.Text));
            return new Continuation(counter, next, text[counter.Text.Length..], joined, next[..kana], suffix);
        }

        /// <summary>答えの頭の数えることばのうち、いちばん長いもの (回分 は 回 より先)。</summary>
        private static (string Reading, string Text)? Longest(string reading, string text, NumberKind kind)
        {
            (string Reading, string Text)? best = null;
            foreach (var (scaleReading, scale) in Scales)
            {
                if (!reading.StartsWith(scaleReading, StringComparison.Ordinal) || !text.StartsWith(scale, StringComparison.Ordinal)) continue;
                foreach (var c in Counters)
                {
                    if (!Follows(c, kind) || scale.Length > 0 && !AfterScale.Contains(c.Text)) continue;
                    if (!reading.AsSpan(scaleReading.Length).StartsWith(c.Reading) || !text.AsSpan(scale.Length).StartsWith(c.Text)) continue;
                    if (best is null || scale.Length + c.Text.Length > best.Value.Text.Length) best = (scaleReading + c.Reading, scale + c.Text);
                }
            }
            return best;
        }
    }

    /// <summary>今の答え (shown) と頼み直した答えが、数えることばの部分だけ違うとき、今の答えのその部分 (任のチーム → 任)。違えば null。</summary>
    private static string? Swapped(string shown, Continuation next, bool amount)
    {
        if (next.Rest.Length == 0 || shown.Length <= next.Rest.Length || !shown.EndsWith(next.Rest, StringComparison.Ordinal)) return null;
        var part = shown[..^next.Rest.Length];
        // 量かどうかわからない数字の後ろでは、かなの語 (この・はい) を変えない。ほんの → 本の だけは直す
        if (!amount && next.Counter.Text != "本" && part.All(IsHiragana)) return null;
        if (next.Kana.Length > 0 || next.IsEnd || next.IsParticle || next.Suffix is not null) return part;
        return IsKatakana(next.Rest[0]) && !IsKatakana(part[^1]) ? part : null;
    }

    /// <summary>
    /// 今の答えの 1 つ目の語 (stem) が、語として通っているか: 漢字 2 字以上 (解散) か、カタカナ 3 字以上 (ブランド)。塩素|ん・テント|った のように途中で切れたものは違う。
    /// exceptFragment なら、すぐ後ろが漢字 1 字の切れ端 (開催|性・演奏|等) のものも違うとみなす。
    /// </summary>
    private static bool IsWord(IReadOnlyList<ConversionClause> shown, string stem, bool exceptFragment)
    {
        if (stem.Count(IsKanji) < 2 && !(stem.Length >= 3 && stem.All(IsKatakana))) return false;
        var ending = shown[0].Text[stem.Length..];
        var complete = ending.Length == 0 || ShortParticles(ending) || Doing().IsMatch(ending) || ending is [var okurigana] && "りいきみしけせえめれ".Contains(okurigana);
        return complete && !(exceptFragment && shown.Count > 1 && Fragment().IsMatch(shown[1].Text) && !"分前後中間用者日月年時".Contains(shown[1].Text[0]));
    }

    /// <summary>文節から、後ろのかな (塩の の の) を外した読みと文字。</summary>
    private static (string Reading, string Text) Stem(ConversionClause clause)
    {
        var (r, t) = (clause.Reading.Length, clause.Text.Length);
        while (r > 0 && t > 0 && clause.Reading[r - 1] == clause.Text[t - 1] && IsHiragana(clause.Text[t - 1])) { r--; t--; }
        return (clause.Reading[..r], clause.Text[..t]);
    }

    private static bool IsHiragana(char c) => c is >= 'ぁ' and <= 'ゖ' or 'ー';
    private static bool IsKatakana(char c) => c is >= 'ァ' and <= 'ヺ' or 'ー';
    private static bool IsKanji(char c) => c is >= '一' and <= '龠' or '々' or 'ヶ';

    // ---- 後ろに続くかな ----

    /// <summary>照合するかなの長さの上限。のでのでので… のような繰り返しで、照合の後戻りが増えないように。</summary>
    private const int LongestKana = 20;

    /// <summary>
    /// 助詞・助動詞と、数量の後ろによく続く言い方。文節の残りの全体がこの並びのときだけ、数えることばの続きとみなす
    /// (父さんの → 等|さんの、書いて → 回|て は違う)。
    /// </summary>
    private const string Particle =
        "(?:かな|かも|らしい|みたい|じゃん|やん|だけど|だな|だったら|なんて|やつ|はず|いい|もした|あったら|もの|から|まで|より|でした|です|だった|せい|うち|ところ|どころか|おき|がかり|いっぱい|きっかり|" +
        "なくなった|なくなる|なくなり|なくなって|あげた|あげる|もすれば|もする|もします|もしました|もしない|くらいする|ぐらいする|くらいします|ぐらいします|くらいした|ぐらいした|なので|なのに|なのか|なの|あれば|" +
        "がこの|をこの|がその|をその|もない|がまだ|はまだ|しかない|じゃない|だけ|しか|くらい|ぐらい|ほど|ずつ|ごと|なら|など|とか|って(?!い[るたなま])|ちょうど|ちょっと|ぴったり|ぶり|ばかり|" +
        "あった|ある|あり|いる|いた|いない|かかった|かかる|かかり|なった|なる|なり|もらった|もらう|やった|やる|ため|たら|でも|ので|のに|の|は|に|で|と|も|へ|だ|ー)";

    /// <summary>今の答えがもっと長い語 (エンデ) でも、数えることば + 助詞と読んでよい並び。</summary>
    internal static bool Particles(string kana) => kana.Length <= LongestKana && ParticleRun().IsMatch(kana);

    /// <summary>同じ読みの取り違え (塩かよ → 円かよ) と、語の後ろ (解散だよ) の並び。<see cref="Particles"/> に、終わりの か・よ・ね と じゃ を足す。</summary>
    private static bool ShortParticles(string kana) => kana.Length <= LongestKana && ParticleRunOrEnding().IsMatch(kana);

    /// <summary>文節の字が助詞で始まるか (が欲しい)。</summary>
    internal static bool StartsWithParticleText(string text) => StartsWithParticle().IsMatch(text);

    [GeneratedRegex("^" + Particle + "*(が|を)?ー*$", RegexOptions.CultureInvariant)]
    private static partial Regex ParticleRun();

    [GeneratedRegex("^(?:" + Particle + "|じゃ)*(が|を|か|かな|よ|ね|よね)?ー*$", RegexOptions.CultureInvariant)]
    private static partial Regex ParticleRunOrEnding();

    [GeneratedRegex("^(" + Particle + "|が|を)", RegexOptions.CultureInvariant)]
    private static partial Regex StartsWithParticle();

    [GeneratedRegex("^[一-龠々ァ-ヶー]+(さん|ちゃん|くん|さま|たち)", RegexOptions.CultureInvariant)]
    private static partial Regex PersonName();

    [GeneratedRegex("^(する|した|して|します|しました|しない|すれば)", RegexOptions.CultureInvariant)]
    private static partial Regex Doing();

    /// <summary>活用の途中。数えることばの後ろがこれなら、語の途中で切れた答え (書いて|ください → 回|てください)。</summary>
    [GeneratedRegex("^(て|た(?!ら|だ|っぷり)|っ|ち(?!ょ)|ます|ませ|まし|やす|しま|しな|しょ|ん|られ|れ|ろ|よう(?!や)|がり|がた|でもな)", RegexOptions.CultureInvariant)]
    private static partial Regex Inflection();

    /// <summary>漢字 1 字 + 助詞。数えることばの後ろがこれなら、語の途中で切れた答え (延期 → 円|機、だいぶ、 → 台|部、)。</summary>
    [GeneratedRegex("^[一-龠々〆ヶ](の|が|は|を|に|で|と|も|へ|や|か|な|だ|です|から|まで|より|、|。)*$", RegexOptions.CultureInvariant)]
    private static partial Regex OneKanji();

    /// <summary>今の答えの 2 つ目の文節が、漢字 1 字の切れ端 (開催|性・縁談|し)。</summary>
    [GeneratedRegex("^[一-龠々〆ヶ](の|が|は|を|に|で|と|も|へ|や|か|だ|です|な|から|まで|より|だけ|ず|した|して|する|さ|し)*$", RegexOptions.CultureInvariant)]
    private static partial Regex Fragment();

    /// <summary>名詞 (漢字だけか、カタカナで始まる)。量かどうかわからない数字の後ろで、数えることば + 名詞 とは読まない (県|発生 → 件|発生)。</summary>
    [GeneratedRegex("^[一-龠々〆ヶ]+(の|が|は|を|に|で|と|も|へ|から|まで|より|です|でした|だ|だった|だけ|など|や|か|ね|よ|、|。)*$|^[ァ-ヶー]+", RegexOptions.CultureInvariant)]
    private static partial Regex Noun();
}
