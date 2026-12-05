// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.Json;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 067 (クイック語句登録): 変換ボックスの JSON に「打っていた読み」(view.reading) を出す。
/// 変換前は打った読み (末尾の入力途中の子音は除く)、変換中は文節の読みをつないだもの。無いときはキーごと出さない
/// (Swift が無いキーを nil として読めるので、版数 meltype_abi_version は上げない)。
/// </summary>
internal static class QuickAddReadingTests
{
    private static MeltypeSession Create() => new(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions(), () => new Settings());

    private static SessionResult Type(MeltypeSession session, string text)
    {
        SessionResult? last = null;
        foreach (var c in text)
            last = session.HandleKey(c == ' ' ? VirtualKeys.Space : char.ToUpperInvariant(c), c == ' ' ? null : c, false, false, false, false);
        return last!;
    }

    private static string? Reading(SessionResult result)
    {
        using var document = JsonDocument.Parse(result.ToJson());
        var view = document.RootElement.GetProperty("view");
        return view.TryGetProperty("reading", out var reading) ? reading.GetString() : null;
    }

    [Test]
    public static void ReadingForDialog_DropsTheTrailingLettersAndEmptyIsNull()
    {
        Assert.Equal("おう", CompositionController.ReadingForDialog("おうt"), "末尾の入力途中の子音は取る");
        Assert.Equal("きごうとう", CompositionController.ReadingForDialog("きごうとう"), "かなだけならそのまま");
        Assert.Equal("ごじゅっ", CompositionController.ReadingForDialog("ごじゅっcc"), "末尾の英字を全部取る");
        Assert.True(CompositionController.ReadingForDialog("t") is null, "英字だけなら null");
        Assert.True(CompositionController.ReadingForDialog("") is null, "空は null");
    }

    [Test]
    public static void Session_TypedReadingIsInTheJsonBeforeConversion()
    {
        Assert.Equal("きごうとう", Reading(Type(Create(), "kigoutou")), "変換前は打った読み");
        Assert.Equal("きごう", Reading(Type(Create(), "kigout")), "入力途中の子音 (t) は含めない");
    }

    [Test]
    public static void Session_ConvertingReadingIsTheClauseReadingsInTheJson()
    {
        var result = Type(Create(), "kigoutou ");
        using var document = JsonDocument.Parse(result.ToJson());
        Assert.True(document.RootElement.GetProperty("view").GetProperty("converting").GetBoolean(), "変換中になっている");
        Assert.Equal("きごうとう", Reading(result), "変換中は文節の読みをつないだもの (表示は変換後の文字でも読みは打った読み)");
    }

    [Test]
    public static void Json_OmitsTheReadingKeyWhenThereIsNone()
    {
        var none = new SessionResult(true, [], new CompositionView("x", ["y"], 0, true, "h", ["x"], 0)).ToJson();
        Assert.True(!none.Contains("\"reading\""), "読みが無いときはキーごと出さない (今までの JSON と同じ形)");
        var some = new SessionResult(true, [], new CompositionView("x", [], -1, false, "h", Reading: "え")).ToJson();
        Assert.True(some.Contains("\"reading\":\"え\""), "あれば書く");
    }
}
