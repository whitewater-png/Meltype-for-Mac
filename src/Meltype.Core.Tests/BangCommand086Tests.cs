// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 086: 入力の頭の ! のすぐ後ろが英語 (!git status・!ls・!pip install。Claude Code・Jupyter の ! コマンド) なら、! を半角のまま確定する。
/// 後ろが日本語 (!chuui)・文の終わり (sugoi!)・語の途中 (yatta! google)・入力の途中の ! は今までどおり全角。
/// 文書: docs/requirements/086-bang-command-halfwidth.md
/// </summary>
internal static class BangCommand086Tests
{
    private static string Typed(string keys, bool codeApp, string before = "")
    {
        var k = new CompositionTests.Keyboard { CodeApp = codeApp };
        if (before.Length > 0) k.Host.PrecedingText = before;
        k.Type(keys);
        return k.Host.Document;
    }

    private static void Check(Dictionary<string, string> cases)
    {
        foreach (var codeApp in new[] { false, true })
            foreach (var (typed, expected) in cases)
                Assert.Equal(expected, Typed(typed + "\n", codeApp), typed + (codeApp ? " (コード系アプリ)" : " (一般アプリ)"));
    }

    [Test]
    public static void Req086_LeadingBangBeforeEnglish_IsHalfWidth()
    {
        Check(new()
        {
            ["!git status"] = "!git status",
            ["!ls"] = "!ls",
            ["!pip install"] = "!pip install",
            ["!git"] = "!git",
            ["!wget https://example.com"] = "!wget https://example.com",
        });
    }

    [Test]
    public static void Req086_Guards_KeepFullWidth()
    {
        Check(new()
        {
            ["!chuui"] = "！ちゅうい",
            ["sugoi!"] = "すごい！",
            ["yatta! google"] = "やった！google",
            ["!"] = "！",
            ["!!"] = "！！",
            ["!sugoi"] = "！すごい",
            ["!nihongo"] = "！にほんご",
            ["!a"] = "！あ",
            ["!1"] = "！1",
            ["!="] = "！＝",
            ["!www"] = "！www",
            ["!wwwnani"] = "！wwwなに", // 笑いの www の後ろに日本語が続いても全角
            ["!l"] = "！l", // 英字 1 文字は変えない
            ["!k"] = "！k",
            ["!A"] = "！A", // 大文字でも 1 文字は変えない
            ["!Iga"] = "！Iが",
            ["!I am"] = "！I am",
            ["kore !ls"] = "これ！ls",
            ["(!ls)"] = "(！ls)",
        });
    }

    [Test]
    public static void Req086_AcceptedChanges_EnglishWordThenJapanese()
    {
        // ! のすぐ後ろが英語なら、その後ろに日本語が続いても半角 (受け入れる変化。要件の表)
        Check(new()
        {
            ["!gitwotukau"] = "!gitをつかう",
            ["!stopsite"] = "!stopして",
            ["!ok desu"] = "!ok です",
            // ! が半角になっても、感動詞 (Oh) の後ろの no は今までどおり英字 (！Oh no → !Oh no)
            ["!Oh no"] = "!Oh no",
        });
    }

    [Test]
    public static void Req086_Composing_ShowsHalfWidthOnceEnglish()
    {
        foreach (var codeApp in new[] { false, true })
        {
            var k = new CompositionTests.Keyboard { CodeApp = codeApp };
            k.Type("!g");
            Assert.Equal("！g", k.Showing, "!g はまだ英語と決まらないので全角");
            k.Type("i");
            Assert.Equal("！ぎ", k.Showing, "!gi は日本語に読めるので全角");
            k.Type("t");
            Assert.Equal("!git", k.Showing, "!git は英語なので、打っている間も半角");
            k.Type("\n");
            Assert.Equal("!git", k.Host.Document, "表示どおりに確定する");

            // かなに読めない英字 (ls) は、打っている間は今までどおり。打ち終わりで半角にする
            var l = new CompositionTests.Keyboard { CodeApp = codeApp };
            l.Type("!ls");
            Assert.Equal("！ls", l.Showing, "!ls は打っている間は全角 (s が打ちかけ)");
            l.Type("\n");
            Assert.Equal("!ls", l.Host.Document, "Enter で半角");
        }
    }

    [Test]
    public static void Req086_NotAtWordStart_KeepsFullWidth()
    {
        // 日本語を確定したすぐ後ろ (語の頭でない) の ! は今までどおり全角
        foreach (var codeApp in new[] { false, true })
        {
            Assert.Equal("！git", Typed("!git\n", codeApp, "すごい"), "日本語のすぐ後ろ" + (codeApp ? " (コード系アプリ)" : ""));
            Assert.Equal("！ls", Typed("!ls\n", codeApp, "すごい"), "日本語のすぐ後ろ" + (codeApp ? " (コード系アプリ)" : ""));
            // 空白・改行の後ろは語の頭
            Assert.Equal("!git", Typed("!git\n", codeApp, "すごい "), "空白の後ろ");
            Assert.Equal("!ls", Typed("!ls\n", codeApp, "すごい\n"), "改行の後ろ");
        }
    }

    [Test]
    public static void Req086_OtherSettings_Unchanged()
    {
        // 判定の強さ「手動」・かな入力では変えない
        var manual = new CompositionTests.Keyboard { Level = Meltype.Config.DetectionLevel.Manual };
        manual.Type("!ls\n");
        Assert.Equal("！ls", manual.Host.Document, "手動では今までどおり");

        // 記号を半角にする設定では、もともと半角 (守り)
        var half = new CompositionTests.Keyboard { FullWidthSymbols = false };
        half.Type("!chuui\n");
        Assert.Equal("!ちゅうい", half.Host.Document, "半角の設定は今までどおり");
    }

    [Test]
    public static void Req086_Interjection_AfterHalfWidthBang()
    {
        // 受け入れる変化: 記号を半角にする設定や、キャレットの前が半角の !oh のときも、感動詞の後ろの no は英字 (base は の)
        var half = new CompositionTests.Keyboard { FullWidthSymbols = false };
        half.Type("!Oh no\n");
        Assert.Equal("!Oh no", half.Host.Document, "記号を半角にする設定の !Oh no");
        Assert.Equal("no", Typed("no\n", false, "!oh "), "キャレットの前が !oh ");
        Assert.Equal("no", Typed("no\n", false, "すごい!oh "), "キャレットの前が すごい!oh  (全角の すごい！oh  と同じ)");
        // ! が 2 つ以上・感動詞でない語は今までどおり
        Assert.Equal("の", Typed("no\n", false, "!!oh "), "! が 2 つ");
        Assert.Equal("の", Typed("no\n", false, "!git "), "感動詞でない語");
    }

    [Test]
    public static void Req086_OtherKeys()
    {
        // F10 (英字にする) は打ったまま (守り)
        var f = new CompositionTests.Keyboard();
        f.Type("!chuui");
        f.TypeKeys((VirtualKeys.F10, false));
        f.Type("\n");
        Assert.Equal("!chuui", f.Host.Document, "F10 は今までどおり打ったまま");

        // 1 音確定 (Shift+↓) で前の ( を確定したあとの !git は、入力の頭ではないので全角のまま (守り)
        foreach (var codeApp in new[] { false, true })
        {
            var k = new CompositionTests.Keyboard { TokMode = true, CodeApp = codeApp };
            k.Type("(!git");
            k.Key(VirtualKeys.LShift); k.Press(VirtualKeys.Down); k.Key(VirtualKeys.LShift, up: true);
            k.Type("\n");
            Assert.Equal("(！git", k.Host.Document, "1 音確定のあと" + (codeApp ? " (コード系アプリ)" : ""));
        }
    }
}
