// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.Json;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 190 の第 2 段: 候補ごとの意味を JSON の view.meanings に出す。候補 (view.candidates) と同じ長さ・同じ順で、意味の無い候補は null。
/// 設定「候補の意味を表示」が ON なら、全部 null でもキーを出す (Swift は、キーがあるかで ON か OFF かを知る)。OFF ならキーごと無く、今までの JSON と同じ。
/// </summary>
internal static class CandidateMeanings190Tests
{
    private static readonly string[] Homophones = ["橋", "箸", "端", "嘴"];

    private static MeltypeSession Create(bool show, IReadOnlyList<string>? more = null, MeaningDictionary? meanings = null) => new(
        CompositionTests.Detector,
        new CompositionTests.FakeConverter(),
        new CompositionOptions
        {
            Meanings = meanings ?? MeaningDictionary.Parse("橋\t\t川を渡るもの\n橋\tきょう\t脳の一部\n箸\t\t食べる道具\n箸\t\tつまむ\"棒\"\n"),
            Translations = TranslationDictionary.Parse("端\tn\tedge,end\n川\tn\triver\n"),
            MoreCandidates = _ => more ?? Homophones,
            CandidateMeanings = () => show,
        },
        () => new Settings());

    private static SessionResult Type(MeltypeSession session, string text)
    {
        SessionResult? last = null;
        foreach (var c in text)
            last = session.HandleKey(c == ' ' ? VirtualKeys.Space : char.ToUpperInvariant(c), c == ' ' ? null : c, false, false, false, false);
        return last!;
    }

    private static SessionResult Press(MeltypeSession session, int key) => session.HandleKey(key, null, false, false, false, false);

    private static JsonElement View(SessionResult result) => JsonDocument.Parse(result.ToJson()).RootElement.GetProperty("view");

    private static string?[] Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()).ToArray();

    [Test]
    public static void Session_MeaningsAreTheMeaningOfEachCandidateInTheSameOrder()
    {
        var view = View(Type(Create(show: true), "hashi "));
        var candidates = Strings(view.GetProperty("candidates"));
        var meanings = Strings(view.GetProperty("meanings"));
        var detail = string.Join(",", candidates) + " / " + string.Join(",", meanings.Select(m => m ?? "(null)"));
        Assert.Equal(candidates.Length, meanings.Length, "候補と同じ長さ: " + detail);
        string? At(string candidate) => meanings[Array.IndexOf(candidates, candidate)];
        Assert.Equal("川を渡るもの", At("橋"), "読み (はし) に合う意味: " + detail);
        Assert.Equal("① 食べる道具\n② つまむ\"棒\"", At("箸"), "意味が 2 つなら今と同じ書き方 (改行でつなぐ): " + detail);
        Assert.Equal("edge, end", At("端"), "日本語の意味が無ければ英訳: " + detail);
        Assert.Equal(null, At("嘴"), "どちらも無ければ null: " + detail);
        Assert.Equal(null, At("はし"), "かなだけの候補は null: " + detail);
    }

    [Test]
    public static void Session_MeaningOfTheSelectedCandidateIsTheOneInMeanings()
    {
        // 帯は選んだ候補の意味を出す。meaning (今までのキー) と meanings[selectedIndex] がずれると、行の中と帯で違う意味になる。
        var session = Create(show: true);
        var result = Type(session, "hashi ");
        var count = View(result).GetProperty("candidates").GetArrayLength();
        for (var i = 0; i < count; i++)
        {
            var view = View(result);
            var selected = view.GetProperty("selectedIndex").GetInt32();
            Assert.Equal(view.GetProperty("meaning").GetString(), Strings(view.GetProperty("meanings"))[selected], $"{selected} 番目の候補");
            Assert.Equal(count, view.GetProperty("meanings").GetArrayLength(), "動かしても候補と同じ長さ");
            result = Press(session, VirtualKeys.Down);
        }
    }

    [Test]
    public static void Session_MeaningsKeyStaysEvenWhenThereIsNoMeaning()
    {
        // 帯を出すかは、このキーがあるかで決まる。意味の無い語でキーが消えると、窓の高さが変わる。
        var view = View(Type(Create(show: true, more: ["歯科"]), "sika "));
        var meanings = Strings(view.GetProperty("meanings"));
        Assert.Equal(view.GetProperty("candidates").GetArrayLength(), meanings.Length, "全部 null でも候補と同じ長さ");
        Assert.True(meanings.All(m => m is null), "意味は 1 つも無い");
    }

    [Test]
    public static void Session_EnglishClauseHasTheKeyWithoutMeanings()
    {
        // 英字の文節の候補 (school・School・全角) に、Core の意味は付かない (英単語の意味は Swift が macOS の辞書で引く)。キーはあり、長さも同じ。
        var session = Create(show: true);
        var view = View(Type(session, "schoolnohashi "));
        for (var i = 0; i < 3 && !Strings(view.GetProperty("candidates")).Contains("school"); i++) view = View(Press(session, VirtualKeys.Left));
        var candidates = Strings(view.GetProperty("candidates"));
        Assert.True(candidates.Contains("school"), "英字の文節: " + string.Join(",", candidates));
        var meanings = Strings(view.GetProperty("meanings"));
        Assert.Equal(candidates.Length, meanings.Length);
        Assert.True(meanings.All(m => m is null), "Core の意味は無い");
    }

    [Test]
    public static void Session_MeaningsFollowTheSelectedClause()
    {
        // 文節を移ると、候補も意味もその文節のもの (前の文節の意味を使い回さない)。
        var session = new MeltypeSession(CompositionTests.Detector, new TwoClauseConverter(), new CompositionOptions
        {
            Meanings = MeaningDictionary.Parse("川\t\t水の流れ\n橋\t\t川を渡るもの\n"),
            CandidateMeanings = () => true,
        }, () => new Settings());
        var first = View(Type(session, "kawahashi "));
        var second = View(Press(session, VirtualKeys.Right));
        string? Of(JsonElement view, string candidate) => Strings(view.GetProperty("meanings"))[Array.IndexOf(Strings(view.GetProperty("candidates")), candidate)];
        Assert.Equal("水の流れ", Of(first, "川"));
        Assert.Equal("川を渡るもの", Of(second, "橋"));
        Assert.Equal(second.GetProperty("candidates").GetArrayLength(), second.GetProperty("meanings").GetArrayLength());
    }

    private sealed class TwoClauseConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "かわはし" ? [new("かわ", "川"), new("はし", "橋")] : null;
    }

    [Test]
    public static void Session_OffHasNoKeyAndTheJsonIsTheSameAsBefore()
    {
        // OFF の JSON は今までと 1 文字も変わらない。ON の JSON から meanings を抜き、meaning を null にしたものと同じ。
        foreach (var typed in new[] { "hashi ", "kawa ", "sika " })
        {
            var off = Type(Create(show: false), typed).ToJson();
            Assert.True(!off.Contains("\"meanings\""), "OFF ならキーごと無い: " + off);
            Assert.True(off.Contains("\"meaning\":null"), "OFF なら meaning は null のまま: " + off);
            var on = Type(Create(show: true), typed).ToJson();
            var start = on.IndexOf(",\"meanings\":[", StringComparison.Ordinal);
            Assert.True(start > 0, "ON ならキーがある: " + on);
            Assert.True(on.EndsWith("]}}"), "meanings は view の最後のキー: " + on);
            Assert.Equal(WithoutMeaning(off), WithoutMeaning(on[..start] + "}}"), typed);
        }

        static string WithoutMeaning(string json)
        {
            var from = json.IndexOf("\"meaning\":", StringComparison.Ordinal);
            var to = json.IndexOf(",\"predictions\":", StringComparison.Ordinal);
            return json[..from] + json[to..];
        }
    }

    [Test]
    public static void Session_NoMeaningsWhileTyping()
    {
        // 変換前 (候補の一覧が無い。予測だけ) は、ON でもキーを出さない。
        var typing = Type(Create(show: true), "hashi").ToJson();
        Assert.True(!typing.Contains("\"meanings\""), typing);
    }

    private static string JsonWith(IReadOnlyList<string> candidates, IReadOnlyList<string?>? notes, IReadOnlyList<string?>? meanings) =>
        new SessionResult(true, [], new CompositionView("x", candidates, 0, true, "h", ["x"], 0, notes, Meanings: meanings)).ToJson();

    [Test]
    public static void Json_MeaningsAreCutOrPaddedToTheCandidates_AndEscaped()
    {
        Assert.True(!JsonWith(["a", "b"], ["英訳", null], null).Contains("\"meanings\""), "Meanings が null (設定 OFF) なら出さない");
        Assert.True(JsonWith(["a", "b"], null, [null, null]).EndsWith(",\"meanings\":[null,null]}}"), "全部 null でも出す");
        Assert.True(JsonWith(["a", "b"], ["英訳", null], [null, "い"]).EndsWith(",\"notes\":[\"英訳\",null],\"meanings\":[null,\"い\"]}}"), "notes の後ろ");
        Assert.True(JsonWith(["a", "b", "c"], null, ["い"]).EndsWith(",\"meanings\":[\"い\",null,null]}}"), "足りない分は null");
        Assert.True(JsonWith(["a"], null, ["い", "余り"]).EndsWith(",\"meanings\":[\"い\"]}}"), "多い分は捨てる");
        const string Tricky = "① \"引用\"\\\n② 二行目\u0001";
        using var document = JsonDocument.Parse(JsonWith(["a"], null, [Tricky]));
        Assert.Equal(Tricky, document.RootElement.GetProperty("view").GetProperty("meanings")[0].GetString(), "引用符・改行・制御文字も正しく書く");
    }

    [Test]
    public static void Session_TheSettingIsReadEachTime()
    {
        // 設定・辞書アプリで切り替えたら、次のキーから効く。
        var show = true;
        var session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions
        {
            MoreCandidates = _ => Homophones,
            CandidateMeanings = () => show,
        }, () => new Settings());
        Assert.True(Type(session, "hashi ").ToJson().Contains("\"meanings\":["), "ON");
        show = false;
        Assert.True(!Press(session, VirtualKeys.Down).ToJson().Contains("\"meanings\""), "OFF にした次のキー");
    }
}
