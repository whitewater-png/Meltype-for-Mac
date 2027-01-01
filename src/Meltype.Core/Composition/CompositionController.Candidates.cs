// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 候補と注記の整形: 文節の候補の並び (訳・日付・単位・記号など)、外した候補、候補の横の注記。
public sealed partial class CompositionController
{
    /// <summary>
    /// 英訳の候補 (複雑な → complex, complicated …) を、日本語の候補の後ろに足す。
    /// 選んだことのある英訳は前に出す: 1 回なら英訳の中の先頭、2 回以上なら 2 番目 (変換エンジンの 1 番目の候補は動かさない。
    /// 元の区切りの変換・登録した語・計算の記号があれば、その次。<see cref="Expand"/>)。
    /// </summary>
    private void AddTranslations(Clause clause)
    {
        if (clause.IsEnglish || _options.Translations is not { } dictionary || !_options.TranslationCandidates()) return;
        var words = dictionary.Lookup(clause.Text, clause.Reading).Where(w => !clause.Candidates.Contains(w)).ToList();
        if (words.Count == 0) return;
        var learned = _options.TranslationHistory?.Get(clause.Reading) ?? [];
        // 選んだ回数の多い順に前へ
        words = learned.Select(l => l.Word).Where(words.Contains).Concat(words.Where(w => !learned.Any(l => l.Word == w))).ToList();
        foreach (var word in words) clause.Translations.Add(word);
        var often = learned.FirstOrDefault(l => l.Count >= 2 && words.Contains(l.Word)).Word;
        if (often is not null)
        {
            clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), often);
            (clause.Raised ??= []).Add(often);
            words.Remove(often);
        }
        clause.Candidates.AddRange(words);
    }

    /// <summary>
    /// 日付の言い方 (3にち|ご、らいしゅうの|きんようび) が文節に分かれていたら、日付の候補を付けるために 1 つの文節にする (要件 170)。
    /// Space などで変換を始めたときだけ (ライブ変換の Enter は変えない)。登録した語・覚えた変換・文脈の規則を当て終えた字をつなぐので、1 番目に見える字は分かれていたときと同じ。
    /// まとめた形で選び直して覚えた字があれば、それを 1 番目にする。
    /// </summary>
    private List<Clause> JoinDateReading(string kana, List<Clause> clauses)
    {
        if (clauses.Count < 2 || !UtilityCandidates.IsDateReading(kana, _options.Now())) return clauses;
        var joined = JapaneseClause(kana, string.Concat(clauses.Select(c => c.Text)));
        joined.AfterEnglish = clauses[0].AfterEnglish;
        if (_options.History?.Get(kana) is { } learned) Prefer(joined, learned);
        return [joined];
    }

    /// <summary>数字だけの 6 桁 (261208) の候補の後ろに、日付 (12月8日(火)) を足す。日付は覚えない (要件 170)。</summary>
    private void AddTypedDates(List<Clause> clauses)
    {
        if (_headCount > 0 || clauses is not [var clause] || _text.KanaInput || _text.Mode != DisplayMode.Auto || !_text.Raw.All(char.IsAsciiDigit)) return;
        foreach (var date in UtilityCandidates.Typed(_text.Raw, _options.Now()) ?? [])
        {
            if (clause.Candidates.Contains(date)) continue;
            clause.Candidates.Add(date);
            (clause.DateTimeTexts ??= new HashSet<string>(StringComparer.Ordinal)).Add(date);
        }
    }

    private void AddRawCandidates(Clause clause)
    {
        // 子音の略入力 (ast → 明日): 打った英字を読みとする候補 (candidates.txt の英字の読み) を足す (本家 #795)
        if (clause.Raw is { Length: >= 2 } abbreviation && abbreviation.All(char.IsAsciiLetter) && _options.Candidates is { } abbreviations)
        {
            foreach (var word in abbreviations.Lookup(abbreviation.ToLowerInvariant()))
            {
                if (!clause.Candidates.Contains(word)) clause.Candidates.Add(word);
            }
        }
        // 全角にした記号 (＃ （ ％) は、半角に戻した候補も出す (Space を続けて押すと半角の # ( %)。
        if (clause.Candidates.Count > 0 && CompositionText.SymbolsToHalfWidth(clause.Candidates[0]) is var half && half != clause.Candidates[0] &&
            !clause.Candidates.Contains(half))
        {
            clause.Candidates.Add(half);
        }
        if (clause.Raw is not { } raw || !raw.Any(c => c is >= '!' and <= '~')) return;
        foreach (var candidate in new[] { raw, CompositionText.ToFullWidth(raw) })
        {
            if (!clause.Candidates.Contains(candidate)) clause.Candidates.Add(candidate);
        }
        // 数字だけなら、漢数字 (二〇二六・二千二十六) と元号 (令和8年) も出す (本家 #769・#786)
        foreach (var candidate in NumberCandidates.For(raw))
        {
            if (!clause.Candidates.Contains(candidate)) clause.Candidates.Add(candidate);
        }
    }

    /// <summary>
    /// wi / we で打った うぃ / うぇ は、ゐ / ゑ (ヰ / ヱ) にした候補も出す (うぃすきー → ゐすきー、ヰスキー)。
    /// 候補の中の うぃ ウィ うぇ ウェ を置き換えた形を、打ったままの英字の候補より前に足す。
    /// </summary>
    private static void AddOldKana(Clause clause)
    {
        if (clause.IsEnglish || clause.Raw is not { } raw) return;
        var lower = raw.ToLowerInvariant();
        if (!lower.Contains("wi") && !lower.Contains("we")) return;
        if (!clause.Reading.Contains("うぃ") && !clause.Reading.Contains("うぇ")) return;
        static string Old(string text) => text.Replace("うぃ", "ゐ").Replace("うぇ", "ゑ").Replace("ウィ", "ヰ").Replace("ウェ", "ヱ");
        var added = new List<string>();
        foreach (var candidate in clause.Candidates.Concat([clause.Reading, CompositionText.ToKatakana(clause.Reading)]))
        {
            var old = Old(candidate);
            if (old != candidate && !clause.Candidates.Contains(old) && !added.Contains(old)) added.Add(old);
        }
        clause.Candidates.AddRange(added);
    }

    /// <summary>
    /// 文節の候補: 文の中での変換結果 → その文節だけでの変換結果 → 補助辞書の同音異義語 → ひらがな → カタカナ
    /// → 日付・時刻 (いま・なう・きょう)。
    /// </summary>
    private Clause JapaneseClause(string reading, string? inContext)
    {
        var candidates = JapaneseCandidates(reading, inContext, out var dateTexts);
        return new Clause(reading, false, candidates) { DateTimeTexts = dateTexts };
    }

    private List<string> JapaneseCandidates(string reading, string? inContext) => JapaneseCandidates(reading, inContext, out _);

    /// <param name="dateTexts">日付・時刻の分岐が作って、実際に候補へ足した文字列 (通常語として先にあったものは入れない)。なければ null。</param>
    private List<string> JapaneseCandidates(string reading, string? inContext, out HashSet<string>? dateTexts)
    {
        dateTexts = null;
        // ユーザー辞書に登録した単語は、文の中での変換結果の次に出す (文節の区切りを変えて読みが一致したときなど)。
        var candidates = Distinct(inContext);
        foreach (var word in _options.UserDictionary?.Lookup(reading) ?? []) if (!candidates.Contains(word)) candidates.Add(word);
        if (Convert(reading) is var standalone && !candidates.Contains(standalone)) candidates.Add(standalone);
        // 専門用語集の読みの短い語 (候補追加型) は、候補に足すだけ (強制しない)。
        foreach (var term in _options.UserDictionary?.LookupTermCandidates(reading) ?? []) if (!candidates.Contains(term)) candidates.Add(term);
        foreach (var extra in _options.Candidates?.Lookup(reading) ?? [])
        {
            if (!candidates.Contains(extra)) candidates.Add(extra);
        }
        foreach (var kana in new[] { reading, CompositionText.ToKatakana(reading), CompositionText.ToHalfWidthKatakana(reading) })
        {
            if (!candidates.Contains(kana)) candidates.Add(kana);
        }
        // 日付・時刻 (いま・なう・きょう) は、かなの後ろに出す (いつもの候補の並びは変えない)
        var times = TimeCandidates(reading, out var isDateTime);
        foreach (var time in times)
        {
            if (candidates.Contains(time)) continue;
            candidates.Add(time);
            if (isDateTime) (dateTexts ??= new HashSet<string>(StringComparer.Ordinal)).Add(time);
        }
        return FilterHidden(reading, candidates);
    }

    /// <summary>
    /// 変換中の Delete で外した (読み, 文字) を候補から除く (要件 072)。外した語を 1 つずつ、外したあとの先頭の普通の語がかな系でないときだけ除く
    /// (<see cref="CanHide"/>)。<paramref name="keep"/> は今選んでいる候補で、外さない。
    /// </summary>
    private List<string> FilterHidden(string reading, List<string> candidates, string? keep = null)
    {
        if (_hiddenConversions.Count == 0) return candidates;
        var result = candidates;
        foreach (var candidate in candidates)
        {
            if (candidate == keep || !_hiddenConversions.Contains(reading, candidate) || !CanHide(reading, result, candidate)) continue;
            result = result.Where(c => c != candidate).ToList();
        }
        // 先頭の語を外したときは、飛ばした英単語・絵文字・記号ではなく、守りが見た普通の語を先頭にする (資格 を外すと □ でなく 四角。要件 140)
        if (result[0] != candidates[0] && FirstOrdinary(reading, result) is { } first)
        {
            result.Remove(first);
            result.Insert(0, first);
        }
        return result;
    }

    /// <summary>
    /// <paramref name="text"/> を候補から外してよいか: 外したあとの先頭の普通の語 (<see cref="FirstOrdinary"/>) が、かな系 (読みそのもの・カタカナ・半角カタカナ) でないときだけ。
    /// 外すと先頭がかな系になるとき (読みのままのひらがなしか残らないとき) は、外さない。
    /// 外す語 <paramref name="text"/> 自体がかな系 (読み・カタカナ・半角カタカナ) のときも外さない (逃げ道。外すと起動中ずっと戻らない)。
    /// 損: おかしな変換 (等ラベル) を外して、同梱の英単語 (Laravel) を先頭にすることはできない (候補の一覧からは選べる。選べば、次から先頭に出る)。
    /// </summary>
    private bool CanHide(string reading, List<string> candidates, string text) =>
        !IsKanaLike(reading, text) && FirstOrdinary(reading, candidates, except: text) is { } first && !IsKanaLike(reading, first);

    /// <summary>同梱の英単語・絵文字・記号 (<see cref="IsBundledEnglishOrSymbol"/>) を飛ばした、先頭の候補。無ければ null。</summary>
    private string? FirstOrdinary(string reading, List<string> candidates, string? except = null) =>
        candidates.FirstOrDefault(c => c != except && !IsBundledEnglishOrSymbol(reading, c));

    /// <summary>
    /// 変換中の Delete の守りが「ほかの語が残っている」と数えない候補か (要件 140): 同梱の語 (補助辞書・絵文字・専門用語集・語句) のうち、絵文字・顔文字と、
    /// かなも漢字も無いもの (英単語・数字・記号)。数えると、何度も を 1 回外した後は打っただけで NANDも、時計を は ⏰を になる。語尾 (を・では など) は外して見る。
    /// 登録した語と、変換エンジンの 1 番目の答えは、同じ文字でも数える (登録した 国際標準 を外すと、変換エンジンの答えの ISO が先頭に来る)。
    /// </summary>
    private bool IsBundledEnglishOrSymbol(string reading, string candidate)
    {
        var dictionary = _options.UserDictionary;
        if (candidate == Convert(reading) || dictionary?.LookupUserWords(reading).Contains(candidate) == true) return false;
        foreach (var ending in CandidateDictionary.AllEndings)
        {
            if (!reading.EndsWith(ending, StringComparison.Ordinal) || !candidate.EndsWith(ending, StringComparison.Ordinal)) continue;
            var (stem, word) = (reading[..^ending.Length], candidate[..^ending.Length]);
            if (_options.Candidates?.IsEnglishOrSymbol(stem, word) == true) return true;
            if (dictionary is not null && !CandidateDictionary.HasKanaOrKanji(word) &&
                (dictionary.LookupTermCandidates(stem).Contains(word) || dictionary.Lookup(stem).Contains(word))) return true;
        }
        return false;
    }

    /// <summary>読みそのもの・カタカナ・半角カタカナか (要件 072 の「かな系」)。</summary>
    private static bool IsKanaLike(string reading, string text) =>
        text == reading || text == CompositionText.ToKatakana(reading) || text == CompositionText.ToHalfWidthKatakana(reading);

    /// <summary>文節の候補に、この入力でクリップボードから出した文字があれば、その文節に印を付ける。</summary>
    private void MarkClipboardChoice(Clause clause)
    {
        if (_clipboardCandidate is not { } clip) return;
        if (clause.Candidates.Contains(clip)) clause.ClipboardText = clip;
    }

    /// <summary>この文節で、クリップボードから出した候補を選んでいるか (選んだ候補は学習しない)。</summary>
    private static bool IsClipboardChoice(Clause clause) => clause.ClipboardText is { } clip && clause.Text == clip;

    /// <summary>今の時刻を表す読み (本家 #208)。</summary>
    private static readonly HashSet<string> NowReadings = ["いま", "なう"];

    private static readonly string[] WeekDays = ["日", "月", "火", "水", "木", "金", "土"];

    /// <summary>クリップボードの文字を候補に出す読み (本家 #807)。</summary>
    // 長音は、- を打ったとき (ぼーど) と o を続けたとき (ぼおど) の両方がある。
    private static readonly HashSet<string> ClipboardReadings = ["くりっぷぼーど", "くりっぷぼおど", "ぺーすと", "ぺえすと"];

    /// <summary>
    /// クリップボードの文字から、候補に出せる 1 行を取り出す。先頭の改行を飛ばし、次の改行までを前後の空白を除いて返す。
    /// 空・200 文字より長い・制御文字を含むときは null (本家 #807)。
    /// </summary>
    internal static string? ClipboardLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var start = 0;
        while (start < text.Length && (text[start] == '\r' || text[start] == '\n')) start++;
        var end = start;
        while (end < text.Length && text[end] != '\r' && text[end] != '\n') end++;
        var line = text[start..end].Trim();
        if (line.Length == 0 || line.Length > 200) return null;
        foreach (var c in line) if (char.IsControl(c)) return null;
        return line;
    }

    /// <summary>
    /// いま・なう の文節に今の日時、きょう の文節に今日の日付を候補として出す (本家 #208。書式は本家と同じ)。
    /// いま → 17:22 / 17時22分 / 午後5時22分 / 2026年10月9日(金) 17時22分 / 10月9日(金) 17時22分 / 2026年10月9日(金) 17:22 / 2026/10/09 17:22
    /// きょう → 2026年10月9日 / 2026年10月9日(金) / 10月9日 / 10月9日(金) / 2026/10/09 / 2026/10/09(金) / 10/9(金) / 2026-10-09 / 2026.10.09 / 金曜日 / 20261009
    /// 文節の読みがまるごとこの語のときだけ (いまから・きょうは では出さない)。
    /// </summary>
    /// <param name="isDateTime">返す候補が日付・時刻の分岐で作ったものか (クリップボード・元号の年・単位・時候の挨拶は false。学習の除外に使う)。</param>
    private IEnumerable<string> TimeCandidates(string reading, out bool isDateTime)
    {
        isDateTime = false;
        // クリップボードの文字 (設定「クリップボードの文字を候補に出す」: 本家 #807)。変換した瞬間に 1 回だけ読む。
        if (ClipboardReadings.Contains(reading) && _options.ClipboardCandidates() && ClipboardLine(_host.ClipboardText) is { } clip)
        {
            _clipboardCandidate = clip;
            return [clip];
        }
        if (EraToYear(reading) is { } year) return year;
        if (TypedUnitCandidates(reading) is { } units) return units;
        if (reading is "じこう" or "じこうのあいさつ") return SeasonalGreetings(_options.Now().Month);
        if (UtilityCandidates.FromReading(reading, _options.Now()) is { } utility)
        {
            isDateTime = true;
            return utility;
        }
        var isNow = NowReadings.Contains(reading);
        var isToday = reading == "きょう";
        var isWeekday = reading == "ようび";
        if (!isNow && !isToday && !isWeekday && !DayOffsets.ContainsKey(reading)) return [];
        isDateTime = true;
        var now = _options.Now();
        if (isWeekday)
        {
            var w = WeekDays[(int)now.DayOfWeek];
            return [$"{w}曜日", $"({w})", $"（{w}）"];
        }
        // ひづけ・あす・あした・きのう・あさって (要件 074): きょうの 10 個から、金曜日と 8 桁を除いた 8 個 + 全角括弧・和暦
        if (!isNow && !isToday)
        {
            var t = now.Date.AddDays(DayOffsets[reading]);
            var tw = WeekDays[(int)t.DayOfWeek];
            var td = $"{t.Year}年{t.Month}月{t.Day}日";
            var tm = $"{t.Month}月{t.Day}日";
            var ts = $"{t.Year:D4}/{t.Month:D2}/{t.Day:D2}";
            return [td, $"{td}({tw})", tm, $"{tm}({tw})", ts, $"{ts}({tw})", $"{t.Month}/{t.Day}({tw})", $"{t.Year:D4}-{t.Month:D2}-{t.Day:D2}", $"{t.Year:D4}.{t.Month:D2}.{t.Day:D2}",
                .. FullWidthDateCandidates(t)];
        }
        var day = WeekDays[(int)now.DayOfWeek];
        var date = $"{now.Year}年{now.Month}月{now.Day}日";
        var monthDay = $"{now.Month}月{now.Day}日";
        // 区切りの / と : は、地域の設定に左右されないように数字から組み立てる (DateTime の書式の / : は地域の区切りになる)
        var slashDate = $"{now.Year:D4}/{now.Month:D2}/{now.Day:D2}";
        var clock = $"{now.Hour:D2}:{now.Minute:D2}";
        // 本家 #1072 (f)・#1189: / 区切りの曜日つきと月日だけの曜日つき、8 桁 (yyyyMMdd)。既存の並びは変えず、/ 区切りの後ろ・日付の最後に足す。
        if (!isNow)
            return [date, $"{date}({day})", monthDay, $"{monthDay}({day})", slashDate, $"{slashDate}({day})", $"{now.Month}/{now.Day}({day})",
                $"{now.Year:D4}-{now.Month:D2}-{now.Day:D2}", $"{now.Year:D4}.{now.Month:D2}.{now.Day:D2}", $"{day}曜日", $"{now.Year:D4}{now.Month:D2}{now.Day:D2}",
                .. FullWidthDateCandidates(now)];
        var time = $"{now.Hour}時{now.Minute}分";
        return [clock, time, $"{(now.Hour < 12 ? "午前" : "午後")}{now.Hour % 12}時{now.Minute}分",
            $"{date}({day}) {time}", $"{monthDay}({day}) {time}", $"{date}({day}) {clock}", $"{slashDate} {clock}"];
    }

    /// <summary>日付の読みから、今日を 0 とした日数のずれ (要件 074)。ひづけは今日。</summary>
    private static readonly Dictionary<string, int> DayOffsets = new()
    {
        ["ひづけ"] = 0, ["あす"] = 1, ["あした"] = 1, ["きのう"] = -1, ["あさって"] = 2,
    };

    /// <summary>日本語表記の全角括弧つきの日付 (11月21日（土）・2026年11月21日（土）) と、令和 (2019/5/1 以降だけ。令和元年・令和8年)。</summary>
    private static IEnumerable<string> FullWidthDateCandidates(DateTime t)
    {
        var w = WeekDays[(int)t.DayOfWeek];
        yield return $"{t.Month}月{t.Day}日（{w}）";
        yield return $"{t.Year}年{t.Month}月{t.Day}日（{w}）";
        if (t.Date >= new DateTime(2019, 5, 1))
        {
            var n = t.Year - 2018;
            yield return $"令和{(n == 1 ? "元" : n.ToString(System.Globalization.CultureInfo.InvariantCulture))}年{t.Month}月{t.Day}日（{w}）";
        }
    }

    private static readonly System.Text.RegularExpressions.Regex EraReading =
        new("^(?<e>れいわ|へいせい|しょうわ|たいしょう|めいじ)(?<n>[0-9０-９]{1,2}|がん)ねん$");

    /// <summary>
    /// 元号の年 (れいわ8ねん・へいせいがんねん) を西暦にした候補 (2026年 / 2026)。元号の範囲 (明治 〜 令和) の外なら null (本家 #786)。
    /// </summary>
    internal static IEnumerable<string>? EraToYear(string reading)
    {
        if (EraReading.Match(reading) is not { Success: true } match) return null;
        var number = match.Groups["n"].Value;
        var n = number == "がん" ? 1 : int.Parse(new string(number.Select(c => c is >= '０' and <= '９' ? (char)(c - '０' + '0') : c).ToArray()), System.Globalization.CultureInfo.InvariantCulture);
        (int Start, int Last) range = match.Groups["e"].Value switch
        {
            "れいわ" => (2019, 2100),
            "へいせい" => (1989, 2019),
            "しょうわ" => (1926, 1989),
            "たいしょう" => (1912, 1926),
            _ => (1868, 1912),
        };
        var year = range.Start + n - 1;
        if (n < 1 || year > range.Last) return null;
        return [$"{year}年", year.ToString(System.Globalization.CultureInfo.InvariantCulture)];
    }

    /// <summary>尺貫法の単位 (読み → 単位の字、メートル法での大きさ、メートル法の単位)。</summary>
    private static readonly (string Reading, string Unit, double Size, string Metric, string Name)[] TraditionalUnits =
    [
        ("しゃく", "尺", 100.0 / 3.3, "cm", "尺"), ("すん", "寸", 10.0 / 3.3, "cm", "寸"), ("けん", "間", 200.0 / 110.0, "m", "間"),
        ("じょう", "丈", 100.0 / 33.0, "m", "丈"), ("つぼ", "坪", 400.0 / 121.0, "㎡", "坪"),
        ("ごう", "合", 180.39, "mL", "合"), ("しょう", "升", 1.8039, "L", "升"), ("と", "斗", 18.039, "L", "斗"),
        ("かん", "貫", 3.75, "kg", "貫"), ("もんめ", "匁", 3.75, "g", "匁"), ("きん", "斤", 600, "g", "斤"), ("りょう", "両", 37.5, "g", "両"),
    ];

    private static readonly System.Text.RegularExpressions.Regex UnitReading =
        new("^(?<n>[0-9０-９]{1,6}(?:[.．][0-9０-９]{1,3})?)(?<u>しゃく|すん|けん|じょう|つぼ|ごう|しょう|と|かん|もんめ|きん|りょう)$");

    /// <summary>
    /// 数字 + 尺貫法の単位の読み (3しゃく) の文節に、単位の字 (3尺) と、メートル法に直した大きさ (約90.91cm) を出す (本家 #787)。
    /// 尺貫法でなければ null。
    /// </summary>
    internal static IEnumerable<string>? TypedUnitCandidates(string reading)
    {
        if (UnitReading.Match(reading) is not { Success: true } match) return null;
        var digits = new string(match.Groups["n"].Value.Select(c => c switch { >= '０' and <= '９' => (char)(c - '０' + '0'), '．' => '.', _ => c }).ToArray());
        if (!double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)) return null;
        var unit = TraditionalUnits.First(u => u.Reading == match.Groups["u"].Value);
        var size = value * unit.Size;
        var text = size >= 100 ? Math.Round(size).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : Math.Round(size, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return [$"{digits}{unit.Unit}", $"約{text}{unit.Metric}"];
    }

    /// <summary>尺貫法の単位の候補 (3しゃく → 3尺・約90.91cm) か。学習しない (次からその候補が先頭に出ないように)。</summary>
    private static bool IsUnitChoice(Clause clause) => TypedUnitCandidates(clause.Reading)?.Contains(clause.Text) == true;

    /// <summary>月ごとの時候の挨拶 (「〜の候」の〜)。手紙・メールの書き出しに使う。</summary>
    private static readonly string[][] SeasonalTerms =
    [
        ["新春", "初春", "厳寒", "大寒"],
        ["余寒", "立春", "春寒", "梅花"],
        ["早春", "春分", "春暖", "浅春"],
        ["桜花", "陽春", "春暖", "晩春"],
        ["新緑", "薫風", "若葉", "立夏"],
        ["入梅", "梅雨", "向暑", "初夏"],
        ["盛夏", "猛暑", "大暑", "酷暑"],
        ["晩夏", "残暑", "立秋", "暮夏"],
        ["初秋", "新秋", "秋晴", "野分"],
        ["秋冷", "紅葉", "秋涼", "寒露"],
        ["晩秋", "霜降", "向寒", "初霜"],
        ["初冬", "師走", "寒冷", "歳晩"],
    ];

    /// <summary>
    /// じこう / じこうのあいさつ の文節に、今の月に合う時候の挨拶 (秋冷の候 / 拝啓　秋冷の候、…) を候補として出す (本家 #785)。
    /// 今の月を先に、続けて前後の月のものも出す。
    /// </summary>
    internal static IEnumerable<string> SeasonalGreetings(int month)
    {
        var months = new[] { month, (month + 10) % 12 + 1, month % 12 + 1 };
        var terms = months.SelectMany(m => SeasonalTerms[m - 1]).Distinct().ToList();
        return terms.Select(t => $"{t}の候").Concat([$"拝啓　{terms[0]}の候、"]);
    }

    /// <summary>
    /// 絵文字・顔文字の候補か (要件 075)。学習しない (覚えると、次から絵文字が第 1 候補に出る)。
    /// 1 文字の記号 (★ ° €) は対象外で、今までどおり学習する。ユーザー辞書に同じ「読み → 表記」を登録してあれば、除外しない (読み全体、または助詞を外した形の一致)。
    /// </summary>
    private bool IsEmojiChoice(Clause clause)
    {
        if (_options.Candidates?.IsEmojiChoice(clause.Reading, clause.Text) != true) return false;
        if (_options.UserDictionary is not { } user) return true;
        if (user.Lookup(clause.Reading).Contains(clause.Text)) return false;
        foreach (var ending in CandidateDictionary.Endings)
        {
            if (ending.Length == 0 || !clause.Reading.EndsWith(ending, StringComparison.Ordinal) || !clause.Text.EndsWith(ending, StringComparison.Ordinal)) continue;
            if (user.Lookup(clause.Reading[..^ending.Length]).Contains(clause.Text[..^ending.Length])) return false;
        }
        return true;
    }

    /// <summary>時候の挨拶の候補 (じこう → 秋冷の候) か。学習しない (次から古い挨拶が先頭に出ないように)。</summary>
    private static bool IsSeasonalChoice(Clause clause) => clause.Reading is "じこう" or "じこうのあいさつ";

    /// <summary>
    /// 数字の漢数字・元号 (2026 → 二千二十六・令和8年) と、元号の年 → 西暦 (れいわ8ねん → 2026年) の候補か。
    /// 1 文字の数字は P55 で学習するので含めない。2 文字以上の漢数字・元号は学習しない (次からその候補が先頭に出ないように)。
    /// </summary>
    private static bool IsNumberChoice(Clause clause)
    {
        if (clause.Reading.Length >= 2 && clause.Reading.All(c => char.IsAsciiDigit(c) || c is >= '０' and <= '９') &&
            NumberCandidates.For(clause.Reading).Contains(clause.Text)) return true;
        return EraToYear(clause.Reading)?.Contains(clause.Text) == true;
    }

    /// <summary>
    /// 日付・時刻の候補 (いま → 17:22、きょう → 10月9日・金曜日) を選んだ文節か。
    /// 学習しない (覚えると、次に打ったときに古い日時・違う日付が最初に出る)。
    /// </summary>
    private static bool IsDateTimeChoice(Clause clause) => clause.DateTimeTexts?.Contains(clause.Text) == true;

    /// <summary>英語の文節の候補: (自動補正があれば補正後 →) 打ったまま → 固有名詞の正しい形 (GitHub) → 先頭だけ大文字 → すべて大文字 → 全角。</summary>
    private List<string> EnglishCandidates(string raw, string? preferred = null)
    {
        var lower = raw.ToLowerInvariant();
        var capitalized = raw.Length > 0 ? char.ToUpperInvariant(raw[0]) + raw[1..] : raw;
        return Distinct(preferred, raw, _detector.ProperNouns.Canonical(lower), capitalized, raw.ToUpperInvariant(), CompositionText.ToFullWidth(raw));
    }

    /// <summary>文節の候補ごとの意味 (候補と同じ長さ・同じ順。要件 190): 日本語の意味 (ウィクショナリー)、無ければ英訳 (JMdict)、どちらも無ければ null。</summary>
    private string?[] CandidateMeanings(Clause clause)
    {
        var reading = clause.IsEnglish ? null : clause.Reading;
        var meanings = new string?[clause.Candidates.Count];
        for (var i = 0; i < meanings.Length; i++)
            meanings[i] = _options.Meanings?.Lookup(clause.Candidates[i], reading) ?? _options.Translations?.Meaning(clause.Candidates[i]);
        return meanings;
    }

    /// <summary>
    /// 候補の右に小さく出す注記: 英訳 (complex)、半角 / 全角 (同じ記号・英数字の半角と全角が両方候補にあるとき。# と ＃ は見分けにくい)。
    /// 注記が 1 つも無ければ null。
    /// </summary>
    private static List<string?>? CandidateNotes(Clause clause)
    {
        var notes = clause.Candidates.Select(c =>
        {
            if (clause.Translations.Contains(c)) return "英訳";
            var half = ToHalfWidth(c);
            if (half != c && clause.Candidates.Contains(half)) return "全角";
            var full = CompositionText.ToFullWidth(c);
            if (full != c && clause.Candidates.Contains(full)) return "半角";
            return null;
        }).ToList();
        return notes.Any(n => n is not null) ? notes : null;
    }

    /// <summary>全角の英数字・記号 (！〜～) と全角の空白を半角にする。</summary>
    private static string ToHalfWidth(string text) =>
        new(text.Select(c => c is >= '！' and <= '～' ? (char)(c - 0xFEE0) : c == '　' ? ' ' : c).ToArray());

    /// <summary>英語と判定した語を、ローマ字として読んだときの候補 (go → 語 ご ゴ)。読み切れなければ空。</summary>
    private List<string> RomajiCandidates(string raw)
    {
        // 大文字だけで打った語 (TEN) は、最後の n を ん と読む (TEN → てん: 本家 #841)。小文字の英文の中の語 (pen) は今までどおり
        var finalN = raw.All(char.IsAsciiLetterUpper);
        if (_detector.Romaji.AnalyzeFragment(raw.ToLowerInvariant()) is not { IsValid: true } analysis || analysis.Partial != "" && !(finalN && analysis.Partial == "n") ||
            analysis.Kana.Length == 0 && analysis.Partial.Length == 0) return [];
        return JapaneseCandidates(analysis.Kana + (analysis.Partial == "n" ? "ん" : ""), null);
    }

    /// <summary>日本語の候補 (かな・漢字) か。英語の文節で選ばれたら、その語を日本語として覚える。</summary>
    private static bool IsJapaneseText(string text) => text.Any(c => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '䶿' or >= '一' and <= '鿿');

    private static List<string> Distinct(params string?[] candidates)
    {
        var list = new List<string>();
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrEmpty(candidate) && !list.Contains(candidate)) list.Add(candidate);
        }
        return list;
    }
}
