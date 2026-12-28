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
            (@"\alpha", @"α|\alpha"), ("14:35-15:10", "14:35-15:10|14:35-15:10 (35分)|(35分)|35分"), ("23:30-0:15", "23:30-0:15|23:30-0:15 (45分)|(45分)|45分"),
            ("hex(dadada)", "#dadada|#DADADA|rgb(218, 218, 218)|hsl(0, 0%, 85%)|hex(dadada)"), ("rgb(59,130,246)", "#3b82f6|#3B82F6|rgb(59, 130, 246)|hsl(217, 91%, 60%)|rgb(59,130,246)"),
        }) Assert.Equal(expected, Join(UtilityCandidates.Typed(raw, Monday)), raw);
        Assert.True(UtilityCandidates.Typed("12/8", Monday)!.Contains("12/8(Tue)"), Join(UtilityCandidates.Typed("12/8", Monday)));
        Assert.True(UtilityCandidates.Typed("261208", Monday)!.Contains("2026年12月8日(火)"), Join(UtilityCandidates.Typed("261208", Monday)));
        foreach (var raw in new[] { "13/8", "2/30", "261340", "25:00-26:00", "9:00-9:00", "rgb(300,0,0)", "hex(xyz)", "print()", "uuid(v9)", "unix(99999999999999)" })
            Assert.True(UtilityCandidates.Typed(raw, Monday) is null, raw + ": " + Join(UtilityCandidates.Typed(raw, Monday)));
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
}
