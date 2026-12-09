// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 084 (本家 #2213): 変換の候補からかなを選んで確定したら、その読みで前に覚えた漢字の学習を忘れる。
/// 忘れるのは「候補を選び直した (Changed) 文節で、確定した文字が読みそのまま (ひらがな) かカタカナ」のときだけ。
/// 変換せず Enter・変換して先頭のまま Enter・F6/F7・半角カナ・漢字の候補では忘れない。保存先は一時フォルダー。
/// </summary>
internal static class Upstream180LEARN2Tests
{
    private static ConversionHistory Learned(string? path = null)
    {
        var history = new ConversionHistory(path);
        history.Remember("では", "出端");
        return history;
    }

    /// <summary>「deha」を打って Space で変換し、finish が true になる候補まで進める。</summary>
    private static CompositionTests.Keyboard Convert(ConversionHistory history, Func<string, bool> pick)
    {
        var k = new CompositionTests.Keyboard(history: history);
        k.Type("deha ");
        Assert.Equal("出端", k.Showing, "覚えた語が最初の候補");
        for (var i = 0; i < 40 && !pick(k.Showing ?? ""); i++) k.Press(VirtualKeys.Space);
        Assert.True(pick(k.Showing ?? ""), $"目的の候補まで進める: {k.Showing}");
        return k;
    }

    [Test]
    public static void HiraganaChoiceForgets()
    {
        var history = Learned();
        var k = Convert(history, s => s == "では");
        k.Type("\n");
        Assert.Equal("では", k.Host.Document, "かなで確定");
        Assert.True(history.Get("では") is null, "忘れた");
        var next = new CompositionTests.Keyboard(history: history);
        next.Type("deha ");
        Assert.Equal("では", next.Showing, "次の では は 出端 を先頭にしない");
    }

    [Test]
    public static void KatakanaChoiceForgets()
    {
        var history = Learned();
        var k = Convert(history, s => s == "デハ");
        k.Type("\n");
        Assert.Equal("デハ", k.Host.Document);
        Assert.True(history.Get("では") is null, "カタカナの候補でも忘れる");
    }

    [Test]
    public static void PlainEnterWithoutConversionKeepsLearning()
    {
        var history = Learned();
        var k = new CompositionTests.Keyboard(history: history);
        k.Type("deha\n");
        Assert.Equal("では", k.Host.Document, "変換せず Enter でかな確定");
        Assert.Equal("出端", history.Get("では"), "変換せずに Enter だけでは忘れない");
    }

    [Test]
    public static void EnterOnFirstCandidateKeepsLearning()
    {
        var history = Learned();
        var k = new CompositionTests.Keyboard(history: history);
        k.Type("deha \n");
        Assert.Equal("出端", k.Host.Document);
        Assert.Equal("出端", history.Get("では"), "先頭の候補を確定しても忘れない");
    }

    [Test]
    public static void F6F7WithoutConvertingKeepsLearning()
    {
        foreach (var f in new[] { VirtualKeys.F6, VirtualKeys.F7 })
        {
            var history = Learned();
            var k = new CompositionTests.Keyboard(history: history);
            k.Type("deha");
            k.Press(f);
            k.Type("\n");
            Assert.Equal("出端", history.Get("では"), $"F{(f == VirtualKeys.F6 ? 6 : 7)} で変換前にかな化して確定しても忘れない (本家の実装に合わせる)");
        }
    }

    [Test]
    public static void F6F7AfterSpaceKeepsLearning()
    {
        foreach (var f in new[] { VirtualKeys.F6, VirtualKeys.F7 })
        {
            var history = Learned();
            var k = new CompositionTests.Keyboard(history: history);
            k.Type("deha ");
            k.Press(f);
            k.Type("\n");
            Assert.Equal("出端", history.Get("では"), "変換後の F6/F7 は候補を選び直したのではないので忘れない");
        }
    }

    [Test]
    public static void KanjiChoiceDoesNotForget()
    {
        var history = Learned();
        var k = Convert(history, s => s != "出端" && s != "では" && s != "デハ");
        k.Type("\n");
        Assert.True(history.Get("では") is not null, "別の漢字を選んだら学習は新しい語に変わる (忘れて空にはならない)");
    }

    [Test]
    public static void OtherReadingsAreKept()
    {
        var history = Learned();
        history.Remember("では", "出端");
        history.Remember("ございます", "御座います");
        var k = Convert(history, s => s == "では");
        k.Type("\n");
        Assert.Equal("御座います", history.Get("ございます"), "他の読みの学習は消えない");
    }

    [Test]
    public static void ForgetIsSavedToFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "meltype-learn2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "conversions.json");
            var history = Learned(path);
            history.Flush();
            Assert.True(new ConversionHistory(path).Get("では") == "出端", "保存された");
            var k = Convert(history, s => s == "では");
            k.Type("\n");
            Assert.True(new ConversionHistory(path).Get("では") is null, "忘れたことが保存先にも反映される");
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>「たんいをとる」を たんい|を...ではなく たんいを | とる に区切る偽のエンジン。</summary>
    private sealed class TwoClauseConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "たんいを" ? "単位を" : hiragana == "とる" ? "撮る" : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "たんいをとる" ? [new("たんいを", "単位を"), new("とる", "撮る")] : null;
    }

    private static CompositionTests.Keyboard TwoClauses(ConversionHistory history) =>
        new(history: history, converter: new TwoClauseConverter(),
            moreCandidates: r => r == "たんいを" ? ["単位を", "たんいを", "タンイヲ"] : r == "とる" ? ["撮る", "取る", "とる"] : []);

    [Test]
    public static void OtherClausesAreKept()
    {
        var history = new ConversionHistory(null);
        history.Remember("たんいを", "単位を");
        history.Remember("とる", "撮る");
        var k = TwoClauses(history);
        k.Type("tanniwotoru ");
        Assert.True(k.Host.View?.Converting == true, "変換中");
        for (var i = 0; i < 10 && k.Showing is { } t && !t.StartsWith("たんいを"); i++) k.Press(VirtualKeys.Space);
        k.Type("\n");
        Assert.Equal(null, history.Get("たんいを"), "かなを選んだ文節は忘れる");
        Assert.Equal("撮る", history.Get("とる"), "選んでいない他の文節の学習は残る");
    }

    [Test]
    public static void MovedAndReturnedToKanjiKeepsLearning()
    {
        var history = Learned();
        var k = new CompositionTests.Keyboard(history: history);
        k.Type("deha ");
        k.Press(VirtualKeys.Space);
        k.Press(VirtualKeys.Up);
        Assert.Equal("出端", k.Showing, "先頭の漢字に戻した");
        k.Type("\n");
        Assert.Equal("出端", history.Get("では"), "動かして漢字に戻して確定しても残る");
    }

    // 伸縮後に学習が残ることを確かめる。Reconvert の Changed リセット自体は守っていない
    // (履歴のある読みは伸縮後も履歴の語が先頭に来るので、リセットを消しても赤にならない)。
    [Test]
    public static void ResizedClauseKeepsLearning()
    {
        var history = new ConversionHistory(null);
        history.Remember("たんいを", "単位を");
        var k = TwoClauses(history);
        k.Type("tanniwotoru ");
        k.Key(VirtualKeys.LShift);
        k.Press(VirtualKeys.Right);
        k.Press(VirtualKeys.Left);
        k.Key(VirtualKeys.LShift, up: true);
        k.Type("\n");
        Assert.Equal("単位を", history.Get("たんいを"), "文節を伸縮して確定しても残る (伸縮で Changed は戻る)");
    }
}
