// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 170: 打った形・日付の言い方から作る候補。</summary>
internal static class Utility170Tests
{
    private static readonly DateTime Monday = new(2026, 12, 28, 14, 5, 0);

    private static string Join(IEnumerable<string>? list) => list is null ? "(null)" : string.Join("|", list);

    [Test]
    public static void Typed_Values()
    {
        foreach (var (raw, expected) in new[]
        {
            (@"\alpha", @"α|\alpha"), ("14:35-15:10", "14:35-15:10|14:35-15:10 (35分)|(35分)|35分|１４：３５－１５：１０"), ("23:30-0:15", "23:30-0:15|23:30-0:15 (45分)|(45分)|45分|２３：３０－０：１５"), ("0:00-24:00", "0:00-24:00|0:00-24:00 (24時間)|(24時間)|24時間|０：００－２４：００"),
            ("hex(dadada)", "#dadada|#DADADA|rgb(218, 218, 218)|hsl(0, 0%, 85%)|hex(dadada)"), ("rgb(59,130,246)", "#3b82f6|#3B82F6|rgb(59, 130, 246)|hsl(217, 91%, 60%)|rgb(59,130,246)"),
        }) Assert.Equal(expected, Join(UtilityCandidates.Typed(raw, Monday)), raw);
        Assert.True(UtilityCandidates.Typed("12/8", Monday)!.Contains("12/8(Tue)"), Join(UtilityCandidates.Typed("12/8", Monday)));
        Assert.True(UtilityCandidates.Typed("261208", Monday)!.Contains("2026年12月8日(火)"), Join(UtilityCandidates.Typed("261208", Monday)));
        foreach (var raw in new[] { "13/8", "2/30", "261340", "25:00-26:00", "9:00-9:00", "rgb(300,0,0)", "hex(xyz)", "print()", "uuid(v9)", "unix(99999999999999)", "rgb(１,２,３)", "hsl(１,２%,３%)" })
            Assert.True(UtilityCandidates.Typed(raw, Monday) is null, raw + ": " + Join(UtilityCandidates.Typed(raw, Monday)));
    }

    /// <summary>端の日付は、時差によって範囲を外れる (日本時間では候補なし、UTC では計算できる)。どの時間帯でも例外を出さない。</summary>
    [Test]
    public static void Timestamp_EdgeDates_DoNotThrow()
    {
        foreach (var raw in new[] { "iso(0001-01-01)", "unix(0001-01-01)", "iso(9999-12-31)", "unix(9999-12-31T23:59:59-12:00)" })
            Assert.True(UtilityCandidates.Typed(raw, Monday) is null or { Count: > 1 }, raw);
    }

    [Test]
    public static void Reading_Dates()
    {
        foreach (var (reading, expected) in new[]
        {
            ("3にちご", "12月31日(木)"), ("２しゅうかんまえ", "12月14日(月)"), ("らいしゅうのきんようび", "1月8日(金)"), ("こんしゅうのにちようび", "1月3日(日)"),
            ("しあさって", "12月31日(木)"), ("おととい", "12月26日(土)"), ("こんげつまつ", "12月31日(木)"), ("らいげつまつ", "1月31日(日)"), ("せんげつまつ", "11月30日(月)"),
        }) Assert.Equal(expected, UtilityCandidates.FromReading(reading, Monday)?[0], reading);
        // 六曜: 旧暦の月と日の和。2026/1/1 は旧暦 11/13 で 大安、閏月のある 2025 年の 8/1 は閏 6/8 (6 + 8 = 14、6 で割った余り 2) で 先勝
        foreach (var (date, expected) in new[] { (new DateTime(2026, 1, 1), "大安"), (new DateTime(2025, 8, 1), "先勝"), (new DateTime(2025, 7, 25), "赤口"), (new DateTime(2026, 2, 17), "先勝") })
            Assert.Equal(expected, UtilityCandidates.Rokuyo(date), date.ToString("yyyy-MM-dd"));
    }

    private static CompositionTests.Keyboard ShiftSpace(string keys)
    {
        var k = new CompositionTests.Keyboard(now: () => Monday);
        k.Type(keys);
        k.Host.PhysicalShift = true;
        k.Press(VirtualKeys.Space);
        k.Host.PhysicalShift = false;
        return k;
    }

    /// <summary>英数字だけの形は、Space では今までどおり確定する (コードの uuid() や rgb(1,2,3) を化けさせない)。Shift+Space で候補を出す。</summary>
    [Test]
    public static void TypedForms_OnlyShiftSpaceConverts()
    {
        foreach (var keys in new[] { "uuid()", "unix()", "rgb(1,2,3)", "12/8", "14:35-15:10", @"\alpha" })
        {
            var plain = new CompositionTests.Keyboard();
            plain.Type(keys + " ");
            Assert.Equal(keys + " ", plain.Host.Document, keys + ": Space");
            var k = ShiftSpace(keys);
            Assert.True(k.Host.View?.Candidates.Contains(keys) == true, keys + ": 打ったままも残す: " + Join(k.Host.View?.Candidates));
            Assert.True(k.Host.View!.Candidates.Count >= 2, keys + ": " + Join(k.Host.View.Candidates));
        }
        foreach (var (keys, first) in new[] { ("hex(dadada)", "#dadada"), (@"\alpha", "α"), ("12/8", "12/8"), ("14:35-15:10", "14:35-15:10"), ("261208", "261208") })
            Assert.Equal(first, ShiftSpace(keys).Host.View?.Candidates[0], keys + ": 1 番目");
        Assert.True(ShiftSpace("261208").Host.View!.Candidates.Contains("2026年12月8日(火)"), "261208: " + Join(ShiftSpace("261208").Host.View!.Candidates));
    }

    /// <summary>日付の言い方は Space で変換し、いつもの候補の後ろに足す。選んだ日付は覚えない。</summary>
    [Test]
    public static void Readings_AppendDates_AndAreNotLearned()
    {
        foreach (var (keys, date) in new[] { ("3nichigo", "12月31日(木)"), ("raishuunokinnyoubi", "1月8日(金)"), ("kongetsumatsu", "12月31日(木)"), ("261208", "12月8日(火)") })
        {
            var history = new ConversionHistory(null);
            var k = new CompositionTests.Keyboard(history: history, now: () => Monday);
            k.Type(keys + " ");
            var first = k.Host.View!.Candidates[0];
            Assert.True(first != date, keys + ": 1 番目は今までどおり: " + first);
            for (var i = 0; i < 40 && k.Showing != date; i++) k.Press(VirtualKeys.Down);
            Assert.Equal(date, k.Showing, keys + ": 選べる");
            k.Type("\n");
            Assert.Equal(date, k.Host.Document, keys);
            var again = new CompositionTests.Keyboard(history: history, now: () => Monday);
            again.Type(keys + " ");
            Assert.Equal(first, again.Host.View!.Candidates[0], keys + ": 次も 1 番目は同じ (覚えない)");
        }
    }

    /// <summary>日付の言い方を文節に分ける変換エンジン (3|にち|ご、らいしゅうの|きんようび、こんげつ|まつ)。</summary>
    private sealed class SplittingConverter : IKanjiConverter
    {
        private static readonly (string Reading, string Text)[] Words =
            [("らいしゅうの", "来週の"), ("こんしゅうの", "今週の"), ("きんようび", "金曜日"), ("かよう", "歌謡"), ("こんげつ", "今月"), ("らいげつ", "来月"), ("まつ", "待つ"), ("まえ", "前"), ("にち", "日"), ("かげつ", "か月")];

        public string? Convert(string hiragana) => string.Concat(ConvertClauses(hiragana)!.Select(c => c.Text));

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            var result = new List<ConversionClause>();
            for (var i = 0; i < hiragana.Length;)
            {
                var (reading, text) = Words.FirstOrDefault(w => string.CompareOrdinal(hiragana, i, w.Reading, 0, w.Reading.Length) == 0);
                reading ??= hiragana[i].ToString();
                result.Add(new ConversionClause(reading, text ?? reading));
                i += reading.Length;
            }
            return result;
        }
    }

    /// <summary>登録した語・覚えた変換は、日付の言い方の中でも、ライブ変換の Enter と Space の 1 番目に今までどおり当たる (査読で見つかった形)。</summary>
    [Test]
    public static void DateReadings_KeepLearnedAndRegisteredWords()
    {
        foreach (var (keys, reading, word, registered, expected) in new[]
        {
            ("kongetsumatsu", "まつ", "末", false, "今月末"), ("raishuunokinnyoubi", "きんようび", "金曜", false, "来週の金曜"), ("raishuunokinnyoubi", "らいしゅうの", "翌週の", false, "翌週の金曜日"),
            ("2kagetsumae", "かげつ", "ヶ月", false, "2ヶ月前"), ("raigetsumatsu", "まつ", "松", true, "来月松"), ("3nichimae", "まえ", "前え", true, "3日前え"),
        })
        {
            CompositionTests.Keyboard Board(bool live)
            {
                var history = new ConversionHistory(null);
                var dictionary = new UserDictionary(null, builtIn: false);
                if (registered) dictionary.Add(reading, word); else history.Remember(reading, word);
                return new CompositionTests.Keyboard(live: live, history: history, userDictionary: dictionary, converter: new SplittingConverter(), now: () => Monday);
            }
            var typed = Board(live: true);
            typed.Type(keys + "\n");
            Assert.Equal(expected, typed.Host.Document, keys + " " + word + ": ライブ変換の Enter");
            var space = Board(live: false);
            space.Type(keys + " ");
            Assert.Equal(expected, space.Host.View!.Candidates[0], keys + " " + word + ": Space の 1 番目");
            Assert.True(space.Host.View.Candidates.Any(c => c.Contains("月") && c.EndsWith(')')), keys + ": 日付も出る: " + Join(space.Host.View.Candidates));
        }
        // 英字のすぐ後ろの数字には、覚えた ③ を使わない (要件 141)
        foreach (var (keys, expected) in new[] { ("file3nichimae", "file3日前"), ("file12gatsu8nichi", "file12がつ8日"), ("step3kagetsumae", "step3か月前") })
        {
            var history = new ConversionHistory(null);
            history.Remember("3", "③");
            history.Remember("12", "⑫");
            var file = new CompositionTests.Keyboard(history: history, converter: new SplittingConverter(), now: () => Monday);
            file.Type(keys + " \n");
            Assert.Equal(expected, file.Host.Document, keys + ": 覚えた丸数字");
        }
        // Space で直して確定した字は、次のライブ変換の Enter でも使う
        var fixedOnce = new ConversionHistory(null);
        var words = new CompositionTests.Keyboard(live: true, history: fixedOnce, converter: new SplittingConverter(), now: () => Monday, moreCandidates: r => r == "こんげつまつ" ? ["今月末"] : []);
        words.Type("kongetsumatsu ");
        for (var i = 0; i < 40 && words.Showing != "今月末"; i++) words.Press(VirtualKeys.Down);
        words.Type("\n");
        Assert.Equal("今月末", words.Host.Document, "Space で直す");
        var liveAgain = new CompositionTests.Keyboard(live: true, history: fixedOnce, converter: new SplittingConverter(), now: () => Monday);
        liveAgain.Type("kongetsumatsu\n");
        Assert.Equal("今月末", liveAgain.Host.Document, "次のライブ変換の Enter");
        // ← や、括弧の付いた形の Space でも、見えていた字を変えない
        foreach (var (keys, key, expected) in new[] { ("kongetsumatsu", VirtualKeys.Left, "今月末"), ("(kongetsumatsu)", VirtualKeys.Space, "(今月末)") })
        {
            var shown = new CompositionTests.Keyboard(live: true, history: fixedOnce, converter: new SplittingConverter(), now: () => Monday);
            shown.Type(keys);
            shown.Press(key);
            shown.Type("\n");
            Assert.Equal(expected, shown.Host.Document.Trim().Replace('（', '(').Replace('）', ')'), keys + ": まとめた形で覚えた字");
        }
        // ← → は文節を選ぶキーなので、まとめない (金曜日 だけを選び直せる)
        var arrow = new CompositionTests.Keyboard(converter: new SplittingConverter(), now: () => Monday);
        arrow.Type("raishuunokinnyoubi");
        arrow.Press(VirtualKeys.Left);
        Assert.Equal("金曜日", arrow.Host.View!.Candidates[0], "← で最後の文節だけを選ぶ");
        // 〜よう (今週の歌謡) は日付の言い方ではない
        var song = new CompositionTests.Keyboard(converter: new SplittingConverter(), now: () => Monday);
        song.Type("konshuunokayou ");
        Assert.True(!song.Host.View!.Candidates.Any(c => c.EndsWith(')')), Join(song.Host.View.Candidates));
    }

    /// <summary>日付・時間の幅・記号を確定した後の日本語は、英語の続きと見ない。</summary>
    [Test]
    public static void AfterTypedDate_JapaneseContinues()
    {
        foreach (var (keys, pick) in new[] { ("12/8", "12/8(火)"), ("12/8", "12月8日"), ("14:35-15:10", "35分"), (@"\alpha", "α") })
        {
            var k = ShiftSpace(keys);
            for (var i = 0; i < 40 && k.Showing != pick; i++) k.Press(VirtualKeys.Down);
            Assert.Equal(pick, k.Showing, keys);
            k.Type("\nmade\n");
            Assert.Equal(pick + "まで", k.Host.Document, keys);
        }
    }
}
