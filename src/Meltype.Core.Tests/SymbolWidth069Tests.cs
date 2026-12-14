// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;

namespace Meltype.Tests;

/// <summary>
/// 要件 069: 日本語の中で打った記号の幅を「未設定 / すべて全角 / すべて半角」から選ぶ設定と、句読点の「、．」。
/// 未設定は今までどおり (記号ごとの決まりと「記号を全角にする」「丸括弧」「中括弧」の設定)。文書: docs/requirements/069-symbol-width-setting.md
/// </summary>
internal static class SymbolWidth069Tests
{
    private static string Typed(string keys, Action<CompositionTests.Keyboard>? setup = null)
    {
        var k = new CompositionTests.Keyboard();
        setup?.Invoke(k);
        k.Type(keys);
        return string.Join("|", k.Host.Output);
    }

    [Test]
    public static void Req069_Auto_IsTodaysBehavior()
    {
        // 未設定 (既定): ! ? % ~ は全角、@ # / : ; | は半角、( ) は半角、{ } は全角、' " は ’ ”。
        Assert.Equal("きょうは！？％～@#/:;|(は)｛は｝", Typed("kyouha!?%~@#/:;|(ha){ha}\n"));
        Assert.Equal("きょうは’は”", Typed("kyouha'ha\"\n"));
    }

    [Test]
    public static void Req069_FullWidth_AllSymbolsFullWidth()
    {
        void Full(CompositionTests.Keyboard k) => k.SymbolWidth = SymbolWidthStyle.FullWidth;
        Assert.Equal("きょうは！？％～＠＃／：；｜（は）｛は｝", Typed("kyouha!?%~@#/:;|(ha){ha}\n", Full));
        Assert.Equal("きょうは＆＊＋＝＜＞＾＄", Typed("kyouha&*+=<>^$\n", Full));
        Assert.Equal("きょうは’は”", Typed("kyouha'ha\"\n", Full));
    }

    [Test]
    public static void Req069_FullWidth_KeepsUrlsPathsTimesAndDatesHalfWidth()
    {
        // すべて全角でも、英字・数字と隣り合う / : \ @ # は打ったままの半角 (URL・パス・時刻・日付が使えなくならないように)。
        void Full(CompositionTests.Keyboard k) => k.SymbolWidth = SymbolWidthStyle.FullWidth;
        Assert.Equal("きょうはhttps://example.com/a", Typed("kyouhahttps://example.com/a\n", Full));
        Assert.Equal("きょうはhttp://localhost:8080です", Typed("kyouhahttp://localhost:8080desu\n", Full));
        Assert.Equal("ここ:https://example.com", Typed("koko:https://example.com\n", Full));
        Assert.Equal("きょうは10:30から", Typed("kyouha10:30kara\n", Full));
        Assert.Equal("きょうは2026/12/03です", Typed("kyouha2026/12/03desu\n", Full));
        Assert.Equal("きょうは/usr/local/びんい", Typed("kyouha/usr/local/binni\n", Full));
        Assert.True(Typed("kyouhaC:\\Users\\fooni\n", Full).StartsWith("きょうはC:\\Users\\"), "Windows のパス");
        // 日本語に挟まれた記号は全角のまま。
        Assert.Equal("きょうは＠＃／：です", Typed("kyouha@#/:desu\n", Full));
        // 5percent → ％ (要件 053) は打った % と同じく全角。
        Assert.Equal("5％", Typed("5%\n", Full));
    }

    [Test]
    public static void Req069_HalfWidth_AllSymbolsHalfWidth()
    {
        void Half(CompositionTests.Keyboard k) => k.SymbolWidth = SymbolWidthStyle.HalfWidth;
        Assert.Equal("きょうは!?%~@#/:;|(は){は}", Typed("kyouha!?%~@#/:;|(ha){ha}\n", Half));
        Assert.Equal("きょうは&*+=<>^$", Typed("kyouha&*+=<>^$\n", Half));
        Assert.Equal("きょうは'は\"", Typed("kyouha'ha\"\n", Half));
    }

    [Test]
    public static void Req069_FullOrHalf_OverridesPerSymbolSettings()
    {
        // すべて半角は「記号を全角にする」ON・中括弧 全角 より優先、すべて全角は OFF・丸括弧 半角 より優先する。
        Assert.Equal("きょうは!(は){は}", Typed("kyouha!(ha){ha}\n", k =>
        {
            k.SymbolWidth = SymbolWidthStyle.HalfWidth;
            k.FullWidthSymbols = true;
            k.Parentheses = ParenthesisWidth.FullWidth;
            k.Braces = BraceWidth.FullWidth;
        }));
        Assert.Equal("きょうは！（は）｛は｝", Typed("kyouha!(ha){ha}\n", k =>
        {
            k.SymbolWidth = SymbolWidthStyle.FullWidth;
            k.FullWidthSymbols = false;
            k.Parentheses = ParenthesisWidth.HalfWidth;
            k.Braces = BraceWidth.HalfWidth;
        }));
    }

    [Test]
    public static void Req069_PunctuationBracketsAndLongVowel_Unchanged()
    {
        // 句読点 (, .)・「」 ([ ])・長音 (-) は幅の設定では変わらない。
        foreach (var width in new[] { SymbolWidthStyle.Auto, SymbolWidthStyle.FullWidth, SymbolWidthStyle.HalfWidth })
        {
            Assert.Equal("きょうは、。", Typed("kyouha,.\n", k => k.SymbolWidth = width), width.ToString());
            Assert.Equal("「きょう」", Typed("[kyou]\n", k => k.SymbolWidth = width), width.ToString());
            Assert.Equal("らーめん", Typed("ra-menn\n", k => k.SymbolWidth = width), width.ToString());
        }
    }

    [Test]
    public static void Req069_PercentAfterNumber_FollowsWidth()
    {
        // 要件 053 の 5percent → ％ は打った % と同じ単位なので、幅の設定に従う。
        Assert.Equal("5%", Typed("5%\n", k => k.SymbolWidth = SymbolWidthStyle.HalfWidth));
    }

    [Test]
    public static void Req069_JapanesePeriod_Punctuation()
    {
        Assert.Equal("きょうは、．", Typed("kyouha,.\n", k => k.Punctuation = PunctuationStyle.JapanesePeriod));
        Assert.Equal("きょうは、あめ．", Typed("kyouha,ame.\n", k => k.Punctuation = PunctuationStyle.JapanesePeriod));
    }

    [Test]
    public static void Req069_Settings_DefaultAndJson()
    {
        Assert.True(new Settings().SymbolWidth == SymbolWidthStyle.Auto, "既定は未設定");
        var dir = Path.Combine(Path.GetTempPath(), "meltype-069-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "config.json");
            File.WriteAllText(path, "{ \"SymbolWidth\": \"HalfWidth\", \"Punctuation\": \"JapanesePeriod\" }");
            var loaded = Settings.Load(path);
            Assert.True(loaded.SymbolWidth == SymbolWidthStyle.HalfWidth, "SymbolWidth を読む");
            Assert.True(loaded.Punctuation == PunctuationStyle.JapanesePeriod, "JapanesePeriod を読む");
            // 項目が無い古い config.json は未設定 (今までどおり)。
            File.WriteAllText(path, "{ \"FullWidthSymbols\": false }");
            var old = Settings.Load(path);
            Assert.True(old.SymbolWidth == SymbolWidthStyle.Auto && !old.FullWidthSymbols, "古い config.json は未設定のまま");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
