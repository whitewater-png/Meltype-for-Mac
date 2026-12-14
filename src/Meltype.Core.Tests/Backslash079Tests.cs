// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 079: \ のすぐ後ろに続く英字 (LaTeX のコマンド \sin・\to・\mu・\frac) は、ローマ字として読めても英字のまま残す
/// (\しん・\と・\fらc になっていた。\alpha・\section は前から英字)。
/// 直る入力と、同じ形の守る入力を同じ場所に置く。文書: docs/requirements/079-backslash-latex-command.md
/// </summary>
internal static class Backslash079Tests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。</summary>
    private static CompositionTests.Keyboard Typed(string keys, Meltype.Config.DetectionLevel? level = null)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            if (level is { } l) k.Level = l;
            k.Type(keys);
            return k;
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static void Check(Dictionary<string, string> cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Typed(typed + "\n").Host.Document.TrimEnd(), typed);
    }

    [Test]
    public static void Req079_LettersAfterBackslash_StayAscii()
    {
        Check(new()
        {
            [@"\sin"] = @"\sin",
            [@"\to"] = @"\to",
            [@"\mu"] = @"\mu",
            [@"\frac"] = @"\frac",
            [@"\sum"] = @"\sum",
            [@"\cdot"] = @"\cdot",
            [@"\times"] = @"\times",
            [@"\n"] = @"\n",
            // 日本語のすぐ後ろでも、\ の後ろの英字だけが英字のまま
            [@"kansuu\sin"] = @"かんすう\sin",
            // \ が続いても、最後の \ の後ろの英字は英字のまま
            [@"\\sin"] = @"\\sin",
            // 1 つの入力に 2 つ
            [@"\sin\to"] = @"\sin\to",
        });
    }

    [Test]
    public static void Req079_LettersAfterKnownWord_StayAscii()
    {
        // \ の後ろの英字の並びは、頭が英語の語 (right・math・arc・up) でも最後まで英字のまま (\righたっrow・\mathっb になっていた)
        Check(new()
        {
            [@"\rightarrow"] = @"\rightarrow",
            [@"\leftrightarrow"] = @"\leftrightarrow",
            [@"\mathbb"] = @"\mathbb",
            [@"\texttt"] = @"\texttt",
            [@"\arccos"] = @"\arccos",
            [@"\upsilon"] = @"\upsilon",
            [@"\nabla"] = @"\nabla",
            [@"\subseteq"] = @"\subseteq",
        });
    }

    [Test]
    public static void Req079_TypoFix_DoesNotRewriteTheCommand()
    {
        // 確定の直前の打ち間違いの直しが、\ の後ろの英字を書き換えない (\sinh → \sin、\ddots → \ddote、\displaystyle → \displaystyぇ になっていた)
        Check(new()
        {
            [@"\sinh"] = @"\sinh",
            [@"\tanh"] = @"\tanh",
            [@"\ddots"] = @"\ddots",
            [@"\displaystyle"] = @"\displaystyle",
            [@"kyou\sinh"] = @"きょう\sinh",
            // 英語の区間のすぐ後ろの \ でも同じ (区間をまたいで見る)
            [@"meeting\sinh"] = @"meeting\sinh",
            // \ の無い語は今までどおり (要件 056 の後は ん の後ろの h を消さない)
            ["sinh"] = "しんh",
        });
    }

    [Test]
    public static void Req079_ShowsAsciiWhileTyping()
    {
        // Enter の前の表示も英字のまま (確定と表示がずれない)
        Assert.Equal(@"\sin", Typed(@"\sin").Host.View?.Text, @"\sin を打ち終えた時点の表示");
        Assert.Equal(@"\to", Typed(@"\to").Host.View?.Text, @"\to を打ち終えた時点の表示");
        // 打っている途中 (\s・\si) も英字のまま
        Assert.Equal(@"\si", Typed(@"\si").Host.View?.Text, @"\si の時点の表示");
    }

    [Test]
    public static void Req079_AfterTheCommand_JapaneseAsBefore()
    {
        Check(new()
        {
            // 空白の後ろは今までどおり日本語
            [@"\item kyou"] = @"\item きょう",
            [@"\sin wo"] = @"\sin を",
            // 英字の後ろの数字・日本語は今までどおり
            [@"\mu2kai"] = @"\mu2かい",
        });
    }

    [Test]
    public static void Req079_SymbolsAfterTheCommand_KeepCurrentWidth()
    {
        // 後ろの記号の幅は変えない (今の値。$…$ と { } を半角にするかは別の要件)
        Check(new()
        {
            [@"\frac{1}{2}"] = @"\frac｛1｝｛2｝",
            [@"\sqrt{2}ha"] = @"\sqrt｛2｝は",
            [@"\sin."] = @"\sin。",
            [@"\int_0^1"] = @"\int_0^1",
            // 英文の中の \ (英語の区間に入る \) の後ろも英字のまま
            [@"$\alpha-\beta$"] = @"＄\alpha-\beta＄",
        });
    }

    [Test]
    public static void Req079_ManualLevel_Unchanged()
    {
        // 判定の強さ「手動」では区間を分けない (今までどおり かな)
        Assert.Equal(@"\しん", Typed("\\sin\n", Meltype.Config.DetectionLevel.Manual).Host.Document.TrimEnd(), "手動");
    }

    [Test]
    public static void Req079_Guards_KeepCurrentBehavior()
    {
        Check(new()
        {
            // 前から英字のまま
            [@"\alpha"] = @"\alpha",
            [@"\section"] = @"\section",
            [@"\begin"] = @"\begin",
            [@"\LaTeX"] = @"\LaTeX",
            [@"C:\Windows\System32"] = @"C:\Windows\System32",
            // \ の後ろが英字でない (今の値)
            [@"ritsu\%"] = @"りつ\％",
            [@"100\"] = @"100\",
            [@"\100"] = @"\100",
            [@"\"] = @"\",
            // \ の無い入力は変わらない
            ["sin"] = "しん",
            ["kansuu"] = "かんすう",
            ["a/b"] = "あ/b",
        });
    }
}
