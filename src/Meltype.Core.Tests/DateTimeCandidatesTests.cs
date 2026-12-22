// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// いま / なう / きょう の日時の候補 (本家 #208)。書式・並びは本家の今の形 (c211d24・aef35bc・1745a92) に合わせる。
/// 時刻は CompositionOptions.Now で固定する。
/// </summary>
internal static class DateTimeCandidatesTests
{
    /// <summary>2026/10/9 は金曜日。</summary>
    private static readonly DateTime Friday = new(2026, 10, 9, 17, 22, 0);

    private static List<string> CandidatesOf(string keys, DateTime now, Func<string, IReadOnlyList<string>>? more = null)
    {
        var k = new CompositionTests.Keyboard(now: () => now, moreCandidates: more);
        k.Type(keys);
        return k.Host.View!.Candidates.ToList();
    }

    /// <summary>list の中の日時の候補 (want に含まれるもの) を、list に並んだ順で。</summary>
    private static string Picked(List<string> list, string[] want) => string.Join("|", list.Where(want.Contains));

    private static readonly string[] NowAt1722 =
        ["17:22", "17時22分", "午後5時22分", "2026年10月9日(金) 17時22分", "10月9日(金) 17時22分", "2026年10月9日(金) 17:22", "2026/10/09 17:22"];

    private static readonly string[] TodayFriday =
        ["2026年10月9日", "2026年10月9日(金)", "10月9日", "10月9日(金)", "2026/10/09", "2026-10-09", "2026.10.09", "金曜日"];

    [Test]
    public static void Now_Formats()
    {
        foreach (var keys in new[] { "ima ", "nau " })
        {
            var list = CandidatesOf(keys, Friday);
            Assert.Equal(string.Join("|", NowAt1722), Picked(list, NowAt1722), keys + ": " + string.Join(",", list));
        }
    }

    [Test]
    public static void Today_Formats()
    {
        var list = CandidatesOf("kyou ", Friday);
        Assert.Equal(string.Join("|", TodayFriday), Picked(list, TodayFriday), string.Join(",", list));
    }

    [Test]
    public static void Now_MorningMidnightNoon()
    {
        // 時は 2 桁 (09:05)。午前 / 午後: 0 時台は午前 0 時、12 時台は午後 0 時
        var morning = CandidatesOf("ima ", new DateTime(2026, 10, 9, 9, 5, 0));
        Assert.True(morning.Contains("09:05") && morning.Contains("9時5分") && morning.Contains("午前9時5分"), string.Join(",", morning));
        var midnight = CandidatesOf("ima ", new DateTime(2026, 10, 9, 0, 5, 0));
        Assert.True(midnight.Contains("00:05") && midnight.Contains("午前0時5分"), string.Join(",", midnight));
        var noon = CandidatesOf("ima ", new DateTime(2026, 10, 9, 12, 30, 0));
        Assert.True(noon.Contains("午後0時30分"), string.Join(",", noon));
        var late = CandidatesOf("ima ", new DateTime(2026, 10, 9, 23, 0, 0));
        Assert.True(late.Contains("午後11時0分") && late.Contains("23:00"), "ちょうどの時刻も 0分 と書く (本家と同じ): " + string.Join(",", late));
    }

    [Test]
    public static void Weekdays_SundayToSaturday()
    {
        var sunday = new DateTime(2026, 10, 11, 8, 0, 0);
        var days = Enumerable.Range(0, 7).Select(i => CandidatesOf("kyou ", sunday.AddDays(i)).Single(c => c.EndsWith("曜日", StringComparison.Ordinal)));
        Assert.Equal("日曜日月曜日火曜日水曜日木曜日金曜日土曜日", string.Concat(days), "日曜始まりの曜日");
    }

    [Test]
    public static void Conversion_KeepsUsualCandidatesFirst()
    {
        // いつもの候補 (今日・今) と かな・カタカナ の並びは変えず、日時の候補はその後ろ
        var list = CandidatesOf("kyou ", Friday);
        Assert.Equal("今日", list[0], "最初の候補は動かさない: " + string.Join(",", list));
        Assert.Equal("きょう", list[1], "2 番目 (Space 2 回目) は前と同じ: " + string.Join(",", list));
        Assert.True(list.IndexOf("2026年10月9日") > list.IndexOf("ｷｮｳ"), "半角カタカナの後ろ: " + string.Join(",", list));

        var more = CandidatesOf("ima ", Friday, reading => reading == "いま" ? ["今", "居間", "イマ"] : []);
        var k = new CompositionTests.Keyboard(now: () => Friday, moreCandidates: reading => reading == "いま" ? ["今", "居間", "イマ"] : []);
        k.Type("ima ");
        k.Type(" ");
        var expanded = k.Host.View!.Candidates.ToList();
        Assert.True(expanded.IndexOf("居間") >= 0 && expanded.IndexOf("居間") < expanded.IndexOf("17:22"),
            "変換エンジンの候補 (居間) を足しても、日時の候補は後ろ: " + string.Join(",", expanded));
        Assert.True(more.Contains("17:22"), "広げる前から出ている: " + string.Join(",", more));
    }

    [Test]
    public static void OtherReadings_GiveNothing()
    {
        foreach (var keys in new[] { "imada ", "kyouha ", "imakara ", "ashitaha ", "kinouno ", "hizuke " })
        {
            var list = CandidatesOf(keys, Friday);
            Assert.True(!list.Any(c => c.Contains("17:22") || c.Contains("2026") || c == "金曜日"), keys + " では出さない: " + string.Join(",", list));
        }
    }

    /// <summary>確定した文節を記録する変換エンジン (学習に渡るものを調べる)。</summary>
    private sealed class LearningProbe : IKanjiConverter, ILearningConverter
    {
        private readonly CompositionTests.FakeConverter _inner = new();
        public List<string> Learned { get; } = [];
        public string? Convert(string hiragana) => _inner.Convert(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => _inner.ConvertClauses(hiragana, context);
        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses)
        {
            lock (Learned) Learned.AddRange(clauses.Select(c => c.Text));
        }
    }

    [Test]
    public static void ChosenDateTime_IsNotLearned()
    {
        // 日時の候補は覚えさせない (変換の記録・変換エンジン・登録の提案のどれにも)。覚えると、次に古い時刻・日付が最初に出る。
        foreach (var (keys, pick) in new[] { ("ima ", "17:22"), ("kyou ", "2026年10月9日"), ("kyou ", "金曜日"), ("nau ", "17時22分") })
        {
            var probe = new LearningProbe();
            var history = new ConversionHistory(null);
            var suggestions = new DictionarySuggestions(null);
            var k = new CompositionTests.Keyboard(history: history, converter: probe, suggestions: suggestions, suggestThreshold: 1, now: () => Friday);
            k.Type(keys);
            var first = k.Showing;
            for (var i = 0; i < 40 && k.Showing != pick; i++) k.Type(" ");
            Assert.Equal(pick, k.Showing, keys + ": 日時の候補まで進む");
            k.Type("\n");
            Assert.Equal(pick, string.Concat(k.Host.Output), keys + ": 確定");
            Thread.Sleep(100);
            lock (probe.Learned) Assert.Equal(0, probe.Learned.Count, keys + ": 変換エンジンに渡さない: " + string.Join(",", probe.Learned));
            Assert.Equal(0, suggestions.Pending(1).Count, keys + ": 登録の提案に数えない");

            var next = new CompositionTests.Keyboard(history: history, now: () => Friday.AddHours(1));
            next.Type(keys);
            Assert.Equal(first, next.Showing, keys + ": 次の最初の候補は前と同じ (日時を覚えていない)");
        }
    }

    [Test]
    public static void ChosenUsualCandidate_IsStillLearned()
    {
        // 日時でない候補 (きょう → キョウ) は今までどおり覚える (学習しない条件を広げすぎていない)
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, now: () => Friday, moreCandidates: r => r == "きょう" ? ["今日", "京"] : []);
        k.Type("kyou ");
        for (var i = 0; i < 10 && k.Showing != "京"; i++) k.Type(" ");
        Assert.Equal("京", k.Showing, "京 まで進む");
        k.Type("\n");
        Assert.Equal("京", history.Get("きょう"), "京 は覚える");
    }

    // ---- 要件 074: あす・あした・きのう・あさって・ひづけ・ようび、和暦・全角括弧 ----

    private static readonly string[] Wd = ["日", "月", "火", "水", "木", "金", "土"];

    /// <summary>ひづけ・あす・きのう・あさって の期待 (日付 d。曜日つき・全角括弧・令和は d から別に組む)。</summary>
    private static string[] Expected(DateTime d, bool reiwa = true)
    {
        var w = Wd[(int)d.DayOfWeek];
        var ymd = $"{d.Year}年{d.Month}月{d.Day}日";
        var md = $"{d.Month}月{d.Day}日";
        var slash = $"{d.Year:D4}/{d.Month:D2}/{d.Day:D2}";
        var list = new List<string> { ymd, $"{ymd}({w})", md, $"{md}({w})", slash, $"{slash}({w})", $"{d.Month}/{d.Day}({w})", $"{d.Year:D4}-{d.Month:D2}-{d.Day:D2}", $"{d.Year:D4}.{d.Month:D2}.{d.Day:D2}",
            $"{md}（{w}）", $"{ymd}（{w}）" };
        if (reiwa) list.Add($"令和{d.Year - 2018}年{md}（{w}）");
        return [.. list];
    }

    /// <summary>日付の分岐の候補 (数字・曜日・括弧で始まるもの)。通常の語・かなは除く。</summary>
    private static List<string> DateOnly(List<string> list) =>
        list.Where(c => c.Any(char.IsAsciiDigit) || c.EndsWith("曜日", StringComparison.Ordinal) || c.StartsWith('(') || c.StartsWith('（')).ToList();

    [Test]
    public static void Tomorrow_Yesterday_DayAfter()
    {
        foreach (var keys in new[] { "ashita ", "asu " })
            Assert.Equal(string.Join("|", Expected(Friday.AddDays(1))), string.Join("|", DateOnly(CandidatesOf(keys, Friday))), keys);
        Assert.Equal(string.Join("|", Expected(Friday.AddDays(-1))), string.Join("|", DateOnly(CandidatesOf("kinou ", Friday))), "kinou は前の日 (木)");
        Assert.Equal(string.Join("|", Expected(Friday.AddDays(2))), string.Join("|", DateOnly(CandidatesOf("asatte ", Friday))), "asatte");
        Assert.Equal(12, Expected(Friday).Length, "新しい読みは 12 個 (要件 123 でドット区切りを 1 つ足した)");
    }

    [Test]
    public static void Req123_DotDate_RightAfterHyphenDate_ForAllDateReadings()
    {
        // 要件 123 (本家 #3386): yyyy.MM.dd は yyyy-MM-dd のすぐ後ろ。ほかの候補の並びは変えない
        foreach (var (keys, offset) in new[] { ("kyou ", 0), ("hiduke ", 0), ("asu ", 1), ("ashita ", 1), ("kinou ", -1), ("asatte ", 2) })
        {
            var d = Friday.AddDays(offset);
            var list = DateOnly(CandidatesOf(keys, Friday));
            var hyphen = $"{d.Year:D4}-{d.Month:D2}-{d.Day:D2}";
            var dot = $"{d.Year:D4}.{d.Month:D2}.{d.Day:D2}";
            Assert.True(list.Contains(dot), $"{keys}: {dot} が出る: {string.Join(",", list)}");
            Assert.Equal(list.IndexOf(hyphen) + 1, list.IndexOf(dot), $"{keys}: ハイフン区切りのすぐ後ろ");
            Assert.Equal(1, list.Count(c => c == dot), $"{keys}: 1 つだけ");
            Assert.True(list[0].StartsWith($"{d.Year}年", StringComparison.Ordinal), $"{keys}: 先頭は今まで通り");
        }
        // 月日が 1 桁でも 0 埋め (2026.01.05)
        var jan = DateOnly(CandidatesOf("kyou ", new DateTime(2026, 1, 5, 9, 0, 0)));
        Assert.True(jan.Contains("2026.01.05"), string.Join(",", jan));
        // 時刻の読み (いま) には出さない
        Assert.True(!CandidatesOf("ima ", Friday).Any(c => c.Contains("2026.10.09")), "いま に日付のドット区切りは無い");
    }

    [Test]
    public static void Reiwa_And_FullWidthParens()
    {
        var list = CandidatesOf("kyou ", Friday);
        // 今の 10 個 + ドット区切り (要件 123) は並びも変えず、新しい 3 個がその後ろ (全部で 14 個)
        var all = DateOnly(list);
        Assert.Equal(14, all.Count, string.Join("|", all));
        Assert.Equal(string.Join("|", TodayFriday.Concat(["2026/10/09(金)", "10/9(金)", "20261009"]).OrderBy(c => all.IndexOf(c))), string.Join("|", all.Take(11).Where(c => !c.Contains('（'))), "今の候補");
        Assert.Equal("10月9日（金）|2026年10月9日（金）|令和8年10月9日（金）", string.Join("|", all.Skip(11)), "新しい 3 個はいちばん後ろ");
        Assert.True(all.Contains("2026年10月9日(金)"), "半角括弧の候補は残る");
    }

    [Test]
    public static void Hizuke_And_Youbi()
    {
        // ひづけ = hiduke (づ は du)。きょうの 10 個から 金曜日・8 桁を除いた 8 個 + 全角括弧・令和
        var hizuke = CandidatesOf("hiduke ", Friday, r => r == "ひづけ" ? ["日付"] : []);
        Assert.Equal(string.Join("|", Expected(Friday)), string.Join("|", DateOnly(hizuke)), string.Join(",", hizuke));
        Assert.Equal("金曜日|(金)|（金）", string.Join("|", DateOnly(CandidatesOf("youbi ", Friday))));
        // 通常の語は残る (広げた候補に出る)
        var k = new CompositionTests.Keyboard(now: () => Friday, moreCandidates: r => r == "ようび" ? ["曜日"] : r == "ひづけ" ? ["日付"] : []);
        k.Type("youbi ");
        k.Type(" ");
        Assert.True(k.Host.View!.Candidates.Contains("曜日"), string.Join(",", k.Host.View.Candidates));
        var h = new CompositionTests.Keyboard(now: () => Friday, moreCandidates: r => r == "ひづけ" ? ["日付"] : []);
        h.Type("hiduke ");
        h.Type(" ");
        Assert.True(h.Host.View!.Candidates.Contains("日付"), string.Join(",", h.Host.View.Candidates));
    }

    [Test]
    public static void Boundaries()
    {
        // (打鍵, 打った日時, 対象の日の期待する候補, 出ない候補)  和暦は対象の日が 2019/5/1 以降かで決まる
        (string Keys, DateTime At, string Want, string? Not)[] table =
        [
            ("kyou ", new(2019, 4, 30, 9, 0, 0), "2019年4月30日（火）", "令和"),
            ("ashita ", new(2019, 4, 30, 9, 0, 0), "令和元年5月1日（水）", null),
            ("asatte ", new(2019, 4, 29, 9, 0, 0), "令和元年5月1日（水）", null),
            ("kyou ", new(2019, 5, 1, 9, 0, 0), "令和元年5月1日（水）", null),
            ("kinou ", new(2019, 5, 1, 9, 0, 0), "2019年4月30日（火）", "令和"),
            ("kinou ", new(2019, 5, 2, 9, 0, 0), "令和元年5月1日（水）", null),
            ("kyou ", new(2020, 1, 1, 9, 0, 0), "令和2年1月1日（水）", null),
            ("ashita ", new(2026, 12, 31, 23, 59, 0), "令和9年1月1日（金）", null),
            ("ashita ", new(2026, 12, 31, 0, 0, 0), "2027年1月1日（金）", null),
            ("ashita ", new(2028, 2, 28, 12, 0, 0), "2028年2月29日（火）", null),
            ("kinou ", new(2028, 3, 1, 12, 0, 0), "2028年2月29日（火）", null),
        ];
        foreach (var (keys, at, want, not) in table)
        {
            var list = CandidatesOf(keys, at);
            Assert.True(list.Contains(want), $"{keys} {at:yyyy/MM/dd HH:mm}: {want} が出る: {string.Join(",", list)}");
            if (not is not null) Assert.True(!list.Any(c => c.Contains(not)), $"{keys} {at:yyyy/MM/dd}: {not} は出ない: {string.Join(",", list)}");
        }
    }

    [Test]
    public static void KeepsUsualCandidatesFirst_NewReadings()
    {
        foreach (var (keys, first) in new[] { ("ashita ", "あした"), ("kinou ", "きのう"), ("hiduke ", "ひづけ"), ("youbi ", "ようび"), ("asatte ", "あさって") })
        {
            var list = CandidatesOf(keys, Friday);
            Assert.Equal(first, list[0], keys + " 最初の候補は動かない: " + string.Join(",", list));
            var katakana = list.IndexOf(CompositionText.ToHalfWidthKatakana(first));
            Assert.True(katakana >= 0 && list.FindIndex(c => c.Any(char.IsAsciiDigit) || c.StartsWith('(') || c.StartsWith('（') || c.EndsWith("曜日", StringComparison.Ordinal)) > katakana,
                keys + " 日付は半角カタカナの後ろ: " + string.Join(",", list));
        }
    }

    /// <summary>候補を Space で送って pick を選び、Enter で確定する。</summary>
    private static void Choose(CompositionTests.Keyboard k, string keys, string pick)
    {
        k.Type(keys);
        for (var i = 0; i < 40 && k.Showing != pick; i++) k.Type(" ");
        Assert.Equal(pick, k.Showing, keys + ": " + pick + " まで進む");
        k.Type("\n");
    }

    [Test]
    public static void ChosenNewDateCandidates_AreNotLearned()
    {
        foreach (var (keys, reading, pick) in new[]
        {
            ("ashita ", "あした", "令和8年10月10日（土）"), ("asu ", "あす", "2026年10月10日"), ("youbi ", "ようび", "（金）"), ("youbi ", "ようび", "(金)"), ("youbi ", "ようび", "金曜日"),
            ("kinou ", "きのう", "2026/10/08(木)"), ("asatte ", "あさって", "10/11(日)"), ("hiduke ", "ひづけ", "令和8年10月9日（金）"), ("kyou ", "きょう", "令和8年10月9日（金）"),
            ("kyou ", "きょう", "2026.10.09"), ("ashita ", "あした", "2026.10.10"),
        })
        {
            var history = new ConversionHistory(null);
            var k = new CompositionTests.Keyboard(history: history, now: () => Friday);
            Choose(k, keys, pick);
            Assert.Equal(pick, string.Concat(k.Host.Output), keys + ": 確定");
            Assert.True(history.Get(reading) is null, keys + ": 覚えない (" + pick + ")");
            var firstKeyboard = new CompositionTests.Keyboard(now: () => Friday);
            firstKeyboard.Type(keys);
            var first = firstKeyboard.Showing;
            var next = new CompositionTests.Keyboard(history: history, now: () => Friday.AddHours(1));
            next.Type(keys);
            Assert.Equal(first, next.Showing, keys + ": 次の最初の候補は前と同じ");
        }
    }

    /// <summary>きょう の変換エンジンの候補に、生成する日付と同じ文字列の通常語 (金曜日) を返す。</summary>
    private sealed class WeekdayWordConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "きょう" ? "金曜日" : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "きょう" ? [new("きょう", "京")] : null;
    }

    [Test]
    public static void ChosenUsualWords_AreStillLearned()
    {
        // 通常語は今までどおり覚える。文字の形 (曜日で終わる・括弧) で止めると、通常語の「曜日」まで止まる。
        foreach (var (keys, reading, pick) in new[] { ("youbi ", "ようび", "曜日"), ("hiduke ", "ひづけ", "日付"), ("ashita ", "あした", "明日") })
        {
            var history = new ConversionHistory(null);
            var k = new CompositionTests.Keyboard(history: history, now: () => Friday,
                moreCandidates: r => r == reading ? [pick] : []);
            Choose(k, keys, pick);
            Assert.Equal(pick, history.Get(reading), keys + ": 通常語 " + pick + " は覚える");
        }
        // 生成した日付と同じ文字列でも、通常語として先に候補にあれば (足していないので) 覚える
        var h = new ConversionHistory(null);
        var kk = new CompositionTests.Keyboard(history: h, converter: new WeekdayWordConverter(), now: () => Friday);
        Choose(kk, "kyou ", "金曜日");
        Assert.Equal("金曜日", h.Get("きょう"), "通常語として先にある 金曜日 は覚える");
    }

    [Test]
    public static void OtherBranches_KeepTheirOwnRules()
    {
        // TimeCandidates はクリップボード・元号の年・単位・時候の挨拶も返す。日付・時刻の分岐だけが集合に入る。
        // 元号の年 (れいわ8ねん → 2026年) は、それ自身の判定 (IsNumberChoice) で今までどおり学習しない。
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, now: () => Friday);
        Choose(k, "reiwa8nen ", "2026年");
        Assert.True(history.Get("れいわ8ねん") is null, "元号の年は今までどおり覚えない");
        // 日付でも時刻でもない読み (じこう) の候補は日付の分岐の候補に数えない。きょうの日付が混ざらない
        var jikou = CandidatesOf("jikou ", Friday);
        Assert.True(!jikou.Any(c => c.Contains("（金）") || c.Contains("2026年10月9日")), string.Join(",", jikou));
    }

    /// <summary>あした|に と区切る変換エンジン (Shift+→ / Shift+← で読みが変わる)。</summary>
    private sealed class AshitaNiConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "あしたに" ? [new("あした", "明日"), new("に", "に")] : null;
    }

    [Test]
    public static void Resize_RebuildsDateTimeTexts()
    {
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, converter: new AshitaNiConverter(), now: () => Friday);
        k.Type("ashitani ");
        var clauses = k.Host.View!.Clauses!.ToList();
        Assert.Equal("明日|に", string.Join("|", clauses), "前提: あした|に");
        Assert.True(k.Host.View.Candidates.Any(c => c.Contains("令和8年10月10日（土）")), "あした の文節には日付が付く (想定した挙動): " + string.Join(",", k.Host.View.Candidates));
        // Shift+→ で あしたに の 1 文節にすると、読みが変わるので日付の候補は付かない
        k.Key(VirtualKeys.LShift);
        k.Press(VirtualKeys.Right);
        Assert.True(!k.Host.View!.Candidates.Any(c => c.Contains("令和8年")), "あしたに には日付が付かない: " + string.Join(",", k.Host.View.Candidates));
        // Shift+← で あした に戻すと、日付の候補が作り直され、選んで確定しても学習しない
        k.Press(VirtualKeys.Left);
        Assert.True(k.Host.View!.Candidates.Contains("令和8年10月10日（土）"), "戻すと日付が付く: " + string.Join(",", k.Host.View.Candidates));
        k.Key(VirtualKeys.LShift, up: true);
        for (var i = 0; i < 40 && k.Showing != "令和8年10月10日（土）"; i++) k.Type(" ");
        k.Type("\n");
        Assert.True(history.Get("あした") is null, "再変換 (Shift+←) の後でも、日付の候補は覚えない");
    }

    /// <summary>あしたに を 1 文節で返す変換エンジン (Shift+← で あした|に に割る入口)。</summary>
    private sealed class AshitaNiWholeConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "あしたに" ? [new("あしたに", "明日に")] : null;
    }

    [Test]
    public static void Resize_CreatesDateTimeTextsForNewReading()
    {
        // 日付の読みでなかった文節 (あしたに) が、伸縮の後で あした になる: Reconvert が集合を作らないと、日付の候補を覚えてしまう
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, converter: new AshitaNiWholeConverter(), now: () => Friday);
        k.Type("ashitani ");
        Assert.True(!k.Host.View!.Candidates.Any(c => c.Contains("令和8年")), "前提: あしたに には日付が付かない");
        k.Key(VirtualKeys.LShift);
        k.Press(VirtualKeys.Left);   // あした|に
        k.Press(VirtualKeys.Right);  // あしたに
        k.Press(VirtualKeys.Left);   // あした|に (2 回目)
        k.Key(VirtualKeys.LShift, up: true);
        Assert.True(k.Host.View!.Candidates.Contains("令和8年10月10日（土）"), "前提: あした に日付が付く: " + string.Join(",", k.Host.View.Candidates));
        for (var i = 0; i < 40 && k.Showing != "令和8年10月10日（土）に"; i++) k.Type(" ");
        Assert.Equal("令和8年10月10日（土）に", k.Showing, "日付まで進む");
        k.Type("\n");
        Assert.True(history.Get("あした") is null, "伸縮で作り直した文節の日付も覚えない");
    }
}
