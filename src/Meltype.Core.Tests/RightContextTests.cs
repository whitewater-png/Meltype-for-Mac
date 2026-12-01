// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 051: 広い文脈が ON (Zenzai が ON で Mozc でない) で、変換エンジンが右文脈を受け取れる (<see cref="IRightContextConverter"/>) とき、
/// キャレットの後ろの文字 (最初の改行まで・先頭 20 単位) を右文脈として渡す。OFF・右が空・英字で始まるときは今までどおり。
/// </summary>
internal static class RightContextTests
{
    /// <summary>読みをかなのまま 1 文節にし、呼ばれた (読み, 左文脈, 右文脈) を覚える変換エンジン。</summary>
    private sealed class RecordingConverter : IKanjiConverter, IRightContextConverter
    {
        public List<(string Kana, string? Context, string? Right)> Calls { get; } = [];

        public string? Convert(string hiragana) => null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Calls.Add((hiragana, context, null));
            return [new(hiragana, hiragana)];
        }

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context, string rightContext)
        {
            Calls.Add((hiragana, context, rightContext));
            return [new(hiragana, hiragana)];
        }
    }

    private static RecordingConverter Type(string? before, string? after, bool wide = true, string romaji = "hashi ")
    {
        var converter = new RecordingConverter();
        var k = new CompositionTests.Keyboard(converter: converter) { WideContext = wide };
        k.Host.PrecedingText = before;
        k.Host.FollowingText = after;
        k.Type(romaji);
        return converter;
    }

    /// <summary>その読みの要求に付いた右文脈 (重複なし、"|" でつなぐ。右文脈つきの要求が 1 つも無ければ "-")。
    /// 右文脈を渡す前には、右文脈なしの要求も必ずする (答えに漢字があれば右文脈を使わないため) ので、右文脈なしの要求は数えない。</summary>
    private static string RightsFor(RecordingConverter converter, string kana) =>
        string.Join("|", converter.Calls.Where(c => c.Kana == kana && c.Right is not null).Select(c => c.Right).Distinct()) is { Length: > 0 } rights ? rights : "-";

    [Test]
    public static void RightContext_IsPassedWhenOn()
    {
        var converter = Type(null, "でご飯を食べる");
        Assert.Equal("でご飯を食べる", RightsFor(converter, "はし"), "キャレットの後ろの文字を右文脈として渡す");
    }

    [Test]
    public static void RightContext_IsNotPassedWhenOffOrEmpty()
    {
        Assert.Equal("-", RightsFor(Type(null, "でご飯を食べる", wide: false), "はし"), "広い文脈が OFF (Zenzai OFF・Mozc) なら渡さない");
        Assert.Equal("-", RightsFor(Type(null, null), "はし"), "後ろに文字が無ければ今までどおり");
        Assert.Equal("-", RightsFor(Type(null, ""), "はし"), "空なら今までどおり");
        Assert.Equal("-", RightsFor(Type(null, "  "), "はし"), "空白だけなら渡さない");
        Assert.Equal("-", RightsFor(Type(null, "\nでご飯を食べる"), "はし"), "最初が改行 (次の行は別の文) なら渡さない");
        Assert.Equal("-", RightsFor(Type(null, "GitHub で"), "はし"), "英字で始まるなら渡さない");
    }

    [Test]
    public static void RightContext_StopsAtNewlineAndTwentyUnits()
    {
        Assert.Equal("でご飯", RightsFor(Type(null, "でご飯\n食べる"), "はし"), "最初の改行より前だけ");
        Assert.Equal("でご飯", RightsFor(Type(null, "でご飯\u2028食べる"), "はし"), "行区切り (U+2028) でも切る");
        var after = "あいうえおかきくけこさしすせそたちつてとなにぬねの"; // 25 文字
        Assert.Equal(after[..20], RightsFor(Type(null, after), "はし"), "先頭 20 単位だけ");
        var surrogate = new string('い', 19) + "\U00020BB7"; // 21 単位。先頭 20 単位の最後が 𠮷 の上位サロゲートになる
        Assert.Equal(new string('い', 19), RightsFor(Type(null, surrogate), "はし"), "最後の上位サロゲート単独は落とす");
    }

    [Test]
    public static void RightContext_IsPassedToBothRequestsWithLeftContext()
    {
        // 左文脈があるときは、左文脈ありとなしの 2 つを比べる。両方に同じ右文脈を付ける
        var converter = Type("今日は", "でご飯を食べる");
        var calls = converter.Calls.Where(c => c.Kana == "はし" && c.Right is not null).ToList();
        Assert.True(calls.Any(c => c.Context == "今日は"), "左文脈ありの要求に右文脈を付ける");
        Assert.True(calls.Any(c => c.Context is null), "左文脈なしの要求にも右文脈を付ける");
        Assert.True(calls.All(c => c.Right == "でご飯を食べる"), "どちらにも同じ右文脈を付ける");
    }

    [Test]
    public static void RightContext_OnlyForTheLastChunkOfALongReading()
    {
        // 50 文字を超える読みは区切って変換する。途中の区切りの右は続きの読みなので、入力欄の後ろの文字は最後の区切りにだけ渡す
        var converter = Type(null, "でご飯を食べる", romaji: string.Concat(Enumerable.Repeat("aiueo", 11)) + "sasisuseso "); // 65 文字
        var withRight = converter.Calls.Where(c => c.Right is not null).Select(c => c.Kana).Distinct().ToList();
        Assert.True(withRight.Count > 0, "最後の区切りには渡す");
        Assert.True(withRight.All(kana => kana.Length < 65 && kana.EndsWith("さしすせそ")), $"右文脈を付けたのは最後の区切りだけ ({string.Join(",", withRight)})");
        Assert.True(converter.Calls.Any(c => c.Right is null && c.Kana.Length == 50 && c.Kana.StartsWith("あいうえお")), "前の区切りには付けない");
    }

    [Test]
    public static void RightContext_OnlyForThePartBeforeTheCaret_WhenAUserWordSplitsTheReading()
    {
        // 登録語で割った途中の部分 (はし) の右は、登録語と続きの読み。入力欄の後ろの文字は最後の部分 (ふくめ) にだけ渡す
        var dictionary = new UserDictionary(null);
        Assert.True(dictionary.Add("きごうとう", "記号等") is null, "登録できる");
        var converter = new RecordingConverter();
        var k = new CompositionTests.Keyboard(converter: converter, userDictionary: dictionary) { WideContext = true };
        k.Host.FollowingText = "でご飯を食べる";
        k.Type("hashikigoutoufukume ");
        Assert.Equal("-", RightsFor(converter, "はし"), "途中の部分には付けない");
        Assert.Equal("でご飯を食べる", RightsFor(converter, "ふくめ"), "最後の部分には付ける");
    }

    [Test]
    public static void RightContext_NotForJapaneseFollowedByEnglish()
    {
        // 日本語の区間の後ろに英字の区間が続くとき、その日本語の右は英字 (入力欄の後ろの文字ではない)。最後の日本語の区間にだけ渡す
        var converter = Type(null, "でご飯を食べる", romaji: "hashiwopushsuru ");
        string Calls() => string.Join(";", converter.Calls.Select(c => $"{c.Kana}/{c.Right ?? "-"}"));
        Assert.True(converter.Calls.Any(c => c.Kana == "はしを"), $"英字の前の「はしを」も変換する ({Calls()})");
        Assert.Equal("-", RightsFor(converter, "はしを"), $"英字の前の区間には付けない ({Calls()})");
        Assert.Equal("でご飯を食べる", RightsFor(converter, "する"), $"最後の区間には付ける ({Calls()})");
    }

    [Test]
    public static void RightContext_IsPartOfTheCacheKey()
    {
        // 覚えた変換 (変換ボックスを閉じるまで残る) の鍵に右文脈を入れる。同じ読みでも、最後の部分 (右文脈つき) で覚えた結果を、
        // 途中の部分 (右文脈なし) に使い回さない
        var dictionary = new UserDictionary(null);
        Assert.True(dictionary.Add("きごうとう", "記号等") is null, "登録できる");
        var converter = new TwoAnswerConverter(new() { ["ぬめ"] = ("ぬめ", "布目") });
        var k = new CompositionTests.Keyboard(converter: converter, userDictionary: dictionary) { WideContext = true };
        k.Host.FollowingText = "でご飯を食べる";
        k.Type("nume ");
        Assert.Equal("布目", k.Showing, "最後の部分として右文脈つきで変換する");
        k.Press(VirtualKeys.Escape);
        Assert.True(k.Showing is not null, "Esc で打っている途中に戻る (変換ボックスは閉じない)");
        k.Type("kigoutoufukume ");
        Assert.True(k.Showing?.StartsWith("ぬめ") == true, $"途中の部分になったら、右文脈なしの答えを使う (覚えた右文脈つきの結果を使わない): {k.Showing}");
    }

    [Test]
    public static void RightContext_PlainConverterIsUnchanged()
    {
        // IRightContextConverter を持たない変換エンジン (Windows・Mozc・テストの偽物) は、今までどおり 2 引数で呼ばれる
        var k = new CompositionTests.Keyboard { WideContext = true };
        k.Host.FollowingText = "を取る";
        k.Type("tanniwotoru ");
        Assert.Equal("単位を取る", k.Host.View?.Text ?? string.Concat(k.Host.Output), "右文脈を受け取れないエンジンでも変換できる");
    }

    /// <summary>右文脈なしの答えと右文脈ありの答えを、読みごとに決めておける変換エンジン (要件 051 の追加: かなの時だけ右文脈)。</summary>
    private sealed class TwoAnswerConverter(Dictionary<string, (string Plain, string WithRight)> answers) : IKanjiConverter, IRightContextConverter
    {
        public List<(string Kana, string? Right)> Calls { get; } = [];

        public string? Convert(string hiragana) => null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Calls.Add((hiragana, null));
            return [new(hiragana, answers.TryGetValue(hiragana, out var a) ? a.Plain : hiragana)];
        }

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context, string rightContext)
        {
            Calls.Add((hiragana, rightContext));
            return [new(hiragana, answers.TryGetValue(hiragana, out var a) ? a.WithRight : hiragana)];
        }
    }

    private static (string Shown, TwoAnswerConverter Converter) TypeTwo(string romaji, string kana, string plain, string withRight, string after, string? before = null)
    {
        var converter = new TwoAnswerConverter(new() { [kana] = (plain, withRight) });
        var k = new CompositionTests.Keyboard(converter: converter) { WideContext = true };
        k.Host.PrecedingText = before;
        k.Host.FollowingText = after;
        k.Type(romaji);
        return (k.Showing ?? "", converter);
    }

    [Test]
    public static void RightContext_NotUsedWhenThePlainAnswerHasKanji()
    {
        // 実機 (2026-11-27): 「夏の日が続く」の前の atsui が 暑い → 熱い と悪くなった。右文脈なしで漢字が出ているなら、右文脈で変え直さない。
        // 読みと答えは、Core の候補の辞書に当たらない作りの語 (ぬめ → 滑女 / 布目) にする
        var (shown, converter) = TypeTwo("nume ", "ぬめ", "滑女", "布目", "夏の日が続く");
        Assert.Equal("滑女", shown, "右文脈なしの答えに漢字があれば、それを使う");
        Assert.True(converter.Calls.All(c => c.Right is null), "右文脈つきの要求はしない (Zenzai の推論を増やさない)");
        var (withLeft, _) = TypeTwo("nume ", "ぬめ", "滑女", "布目", "夏の日が続く", before: "今年も");
        Assert.Equal("滑女", withLeft, "左文脈があっても同じ");
        Assert.Equal("滑ぬ", TypeTwo("nume ", "ぬめ", "滑ぬ", "布目", "夏の日が続く").Shown, "漢字が 1 文字でもあれば右文脈を使わない");
    }

    [Test]
    public static void RightContext_UsedWhenThePlainAnswerIsKanaOnly()
    {
        // 049 で良くなった 23 行のうち 7 行は、右文脈なしの答えが読みのかなのまま (はしで → 箸で など)。この形だけ右文脈で変え直す
        var (shown, converter) = TypeTwo("nume ", "ぬめ", "ぬめ", "布目", "を数える");
        Assert.Equal("布目", shown, "ひらがなだけなら右文脈つきの答えを使う");
        Assert.True(converter.Calls.Any(c => c.Kana == "ぬめ" && c.Right == "を数える"), "右文脈つきで要求する");
        Assert.Equal("布目", TypeTwo("nume ", "ぬめ", "ヌメ", "布目", "を数える").Shown, "カタカナだけでも右文脈つきの答えを使う");
        Assert.Equal("ヌメ", TypeTwo("nume ", "ぬめ", "ヌメ", "布目", "").Shown, "後ろに文字が無ければ今までどおり");
        var (withLeft, _) = TypeTwo("nume ", "ぬめ", "ぬめ", "布目", "を数える", before: "今年も");
        Assert.Equal("布目", withLeft, "左文脈があっても同じ");
    }

    [Test]
    public static void IsKanaOnly_Rules()
    {
        Assert.True(CompositionController.IsKanaOnly("はしで"), "ひらがなだけ");
        Assert.True(CompositionController.IsKanaOnly("アメー"), "カタカナ・長音");
        Assert.True(CompositionController.IsKanaOnly("ｱﾒｰ"), "半角カナ");
        Assert.True(!CompositionController.IsKanaOnly("暑い"), "漢字を含む");
        Assert.True(!CompositionController.IsKanaOnly("ひと々"), "々 を含む");
        Assert.True(!CompositionController.IsKanaOnly("\U00020BB7"), "拡張 B の漢字");
        Assert.True(!CompositionController.IsKanaOnly("～"), "記号");
        Assert.True(!CompositionController.IsKanaOnly("123"), "数字");
        Assert.True(!CompositionController.IsKanaOnly("ABC"), "英字");
        Assert.True(!CompositionController.IsKanaOnly("あめ。"), "句読点を含む");
        Assert.True(!CompositionController.IsKanaOnly(""), "空");
    }

    /// <summary>左文脈の有無・右文脈の有無の 4 通りで、答え (文節は "|" で区切る) を決めておける変換エンジン。</summary>
    private sealed class FourAnswerConverter(string kana, string plain, string withLeft, string withRight, string withBoth) : IKanjiConverter, IRightContextConverter
    {
        public List<(string? Context, string? Right)> Calls { get; } = [];

        public string? Convert(string hiragana) => null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => Answer(hiragana, context, null);

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context, string rightContext) => Answer(hiragana, context, rightContext);

        private IReadOnlyList<ConversionClause> Answer(string hiragana, string? context, string? right)
        {
            if (hiragana != kana) return [new(hiragana, hiragana)];
            Calls.Add((context, right));
            var text = (context is null, right is null) switch { (true, true) => plain, (false, true) => withLeft, (true, false) => withRight, _ => withBoth };
            // 文節の読みは、答えの文節の文字数で読みを割る (テスト用。読みと答えの文字数が同じ前提)
            var result = new List<ConversionClause>();
            var at = 0;
            foreach (var part in text.Split('|'))
            {
                result.Add(new(hiragana.Substring(at, part.Length), part));
                at += part.Length;
            }
            return result;
        }
    }

    private static (string Shown, FourAnswerConverter Converter) TypeFour(FourAnswerConverter converter, string before, string after)
    {
        var k = new CompositionTests.Keyboard(converter: converter) { WideContext = true };
        k.Host.PrecedingText = before;
        k.Host.FollowingText = after;
        k.Type("nume ");
        return (k.Showing ?? "", converter);
    }

    [Test]
    public static void RightContext_GateLooksAtTheFinalPlainAnswer_WithLeftContext()
    {
        // 査読の指摘 (2026-12-01): 漢字の有無は、左文脈あり / なしの比べ合いが済んだ「右文脈なしの答え」で見る。
        // A: 左文脈ありは 滑女、なしは ぬめ (区切りは同じ) → 右文脈なしの答えは 滑女。右文脈を使うと区切りが変わる (布|目) が、使わない
        var (a, convA) = TypeFour(new("ぬめ", "ぬめ", "滑女", "布|目", "布|目"), "今年も", "夏の日が続く");
        Assert.Equal("滑女", a, "A: 右文脈なしの答えに漢字があれば、右文脈を使わない");
        Assert.True(convA.Calls.All(c => c.Right is null), "A: 右文脈つきの要求はしない");
        // B: 左文脈ありは ぬめ、なしは 滑|女 (区切りが違う) → 右文脈なしの答えは 滑|女
        var (b, convB) = TypeFour(new("ぬめ", "滑|女", "ぬめ", "布|目", "布|目"), "今年も", "夏の日が続く");
        Assert.Equal("滑女", b, "B: 右文脈なしの答えに漢字があれば、右文脈を使わない");
        Assert.True(convB.Calls.All(c => c.Right is null), "B: 右文脈つきの要求はしない");
        // C: 両方かな → 右文脈を左文脈あり / なしの両方の要求に付ける
        var (c, convC) = TypeFour(new("ぬめ", "ぬめ", "ぬめ", "布目", "布目"), "今年も", "を数える");
        Assert.Equal("布目", c, "C: 右文脈なしの答えがかなだけなら、右文脈を使う");
        Assert.True(convC.Calls.Any(x => x.Context is not null && x.Right == "を数える") && convC.Calls.Any(x => x.Context is null && x.Right == "を数える"),
            "C: 左文脈あり / なしの両方に同じ右文脈を付ける");
    }

    [Test]
    public static void RightContext_NotUsedWhenThePlainAnswerIsSymbolsOrDigits()
    {
        // 「かなの時だけ」(リョウさんの選択) なので、記号・数字・英字の答えも変え直さない
        foreach (var plain in new[] { "～～", "12", "AB" })
        {
            var (shown, converter) = TypeFour(new("ぬめ", plain, plain, "布目", "布目"), "", "を数える");
            Assert.True(shown != "布目", $"{plain}: 右文脈つきの答えを使わない ({shown})");
            Assert.True(converter.Calls.All(x => x.Right is null), $"{plain}: 右文脈つきの要求はしない");
        }
    }

    [Test]
    public static void RightContextOf_Rules()
    {
        Assert.Equal("を取る", CompositionController.RightContextOf("を取る"), "そのまま");
        Assert.True(CompositionController.RightContextOf(null) is null, "null");
        Assert.True(CompositionController.RightContextOf("abc の") is null, "英字で始まる");
        Assert.Equal("、それで", CompositionController.RightContextOf("、それで"), "句読点で始まってもよい");
    }
}
