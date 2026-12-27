// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 145: コード系アプリで、変換するかなの無い引数 (x・file2) の後の Space は、候補の窓を開かず、打った空白つき (x ) の未確定の文字で見せる。
/// 確定はまだしない (次の Enter が、ターミナルでは実行、チャットでは送信にならないように)。候補は、もう 1 回の Space・矢印で開く。
/// </summary>
internal static class ArgumentSpaceLook145Tests
{
    private const int Delete = 0x2E; // Mac では fn+delete

    private static readonly string[] Arguments = ["x", "b", "n", "xf", "file2", "v2", "v1.0.0", "HEAD~3"];

    private static CompositionTests.Keyboard Keyboard(string typed = "", bool codeApp = true, string? before = null, Action<CompositionTests.Keyboard>? setup = null)
    {
        var k = new CompositionTests.Keyboard { CodeApp = codeApp };
        k.Host.PrecedingText = before;
        setup?.Invoke(k);
        k.Type(typed);
        return k;
    }

    private static CompositionTests.Keyboard Press(CompositionTests.Keyboard k, int vk, bool shift = false)
    {
        k.Host.PhysicalShift = shift;
        k.Press(vk);
        k.Host.PhysicalShift = false;
        return k;
    }

    private static void AssertTypedSpace(CompositionTests.Keyboard k, string argument, string why)
    {
        Assert.Equal(argument + " ", k.Showing, why + ": 見え方");
        Assert.True(k.Host.View is { Converting: false, Candidates.Count: 0, Clauses: null or { Count: 0 }, Predictions: null or { Count: 0 } }, why + ": 候補の窓を出さない");
    }

    private static void AssertCandidates(CompositionTests.Keyboard k, string shown, string why)
    {
        Assert.Equal(shown, k.Showing, why + ": 見え方");
        Assert.True(k.Host.View is { Converting: true, Candidates.Count: > 1 }, why + ": 候補の窓を出す");
    }

    private static bool ReachedApp(CompositionTests.Keyboard k, string key) => k.Host.Events.Any(e => e == "passed:" + key || e == "down:" + key);

    [Test]
    public static void Req145_AfterTheSpace_ShowsTheSpaceAndNoCandidates()
    {
        foreach (var argument in Arguments)
        {
            var k = Keyboard($"cat {argument} ");
            Assert.Equal("cat ", k.Host.Document, argument + ": まだ確定しない");
            AssertTypedSpace(k, argument, argument);
        }
        foreach (var word in new[] { "gpg", "xz", "k" }) AssertTypedSpace(Keyboard(word + " "), word, "行の頭の " + word);
        AssertTypedSpace(Keyboard("API v2 "), "v2", "日本語の文の中");
        foreach (var (name, setup) in new (string, Action<CompositionTests.Keyboard>)[]
        {
            ("格子", k => k.TabGrid = true), ("Tab で変換", k => k.TabConversion = true), ("変換後も続けて入力", k => k.Continue = true), ("ATOK スタイル", k => k.TokMode = true),
            ("数字は入力", k => k.TypeDigits = true), ("文脈ごとの学習", k => k.ContextualLearning = true), ("記号を半角", k => k.FullWidthSymbols = false), ("子音の略入力", k => k.ConsonantAbbreviations = true),
        }) AssertTypedSpace(Keyboard("cat x ", setup: setup), "x", name);
        var live = new CompositionTests.Keyboard(live: true) { CodeApp = true };
        live.Type("cat x ");
        AssertTypedSpace(live, "x", "ライブ変換");
        // 数字だけを変換して選んだことがあっても (10 → 十)、英字の後ろの数字は打ったまま (要件 141)
        var history = new ConversionHistory(null);
        history.Remember("10", "十");
        var learned = new CompositionTests.Keyboard(history: history) { CodeApp = true };
        learned.Type("cat file10 ");
        AssertTypedSpace(learned, "file10", "10 → 十 を選んだことがある");
    }

    [Test]
    public static void Req145_Enter_CommitsWhatIsShown()
    {
        foreach (var argument in Arguments)
        {
            var k = Keyboard($"cat {argument} \n");
            Assert.Equal($"cat {argument} ", k.Host.Document, argument + " + Space + Enter: 見えているとおり、空白も確定する");
            Assert.True(k.Showing is null or "", argument + ": 未確定の文字は残らない");
            Assert.True(!ReachedApp(k, "0D"), argument + ": 1 回目の Enter はアプリに渡さない (実行・送信しない)");
            Assert.True(!k.Controller.TryToggleLastWord(toEnglish: false, k.Host.Document), argument + ": 確定した直後の F6 は効かない (次の Space をただの空白にするため、直前の語の記録を捨てる)");
            k.Type("log\n");
            Assert.Equal($"cat {argument} log", k.Host.Document, argument + ": Enter の後に続けて打つ");
            k.Type("\n");
            Assert.True(ReachedApp(k, "0D"), argument + ": 未確定の文字が無い Enter はアプリに渡る");
        }
        var shiftEnter = Press(Keyboard("cat x "), VirtualKeys.Return, shift: true);
        Assert.Equal("cat x ", shiftEnter.Host.Document, "Shift+Enter も、見えているとおり");
        Assert.True(ReachedApp(shiftEnter, "0D"), "Shift+Enter は、今までどおりアプリに渡る");
        // ATOK スタイルの ↓ (部分確定) は、見えている全部を確定する (file だけを確定して 3 の窓を出さない)
        foreach (var argument in new[] { "x", "file3" })
        {
            var down = Press(Keyboard($"cat {argument} ", setup: k => k.TokMode = true), VirtualKeys.Down);
            Assert.Equal($"cat {argument} ", down.Host.Document, argument + ": ATOK スタイルの ↓");
            Assert.True(down.Showing is null or "", argument + ": ATOK スタイルの ↓ の後に、未確定の文字は残らない");
        }
        Assert.Equal("cat ｘ", Keyboard("cat x  \n").Host.Document, "窓を開いてからの Enter は、今までどおり空白を入れない");
    }

    /// <summary>
    /// Enter で確定した後に同じ行へ続けて打つと、Enter を押さずに続けたときと同じ (次の引数でも窓が開かず、空白が残る)。⇩ は ATOK スタイルの ↓。
    /// Enter がアプリに渡ったことは MeltypeSession が Core に伝えるので、ここと次のテストは session で打つ。
    /// </summary>
    [Test]
    public static void Req145_AfterEnter_TheSameLineContinues()
    {
        foreach (var returnsText in new[] { true, false }) // 前の文字を返す欄 (VS Code) と、返さない欄 (ターミナル)
        {
            foreach (var (line, rest, expected) in new[]
            {
                ("cp file3 \n", "file4 dir", "file4 dir"), ("cat x \n", "n log", "n log"), ("cat x \n", "v2 log", "v2 log"), ("cat x \n", "5 log", "5 log"), ("cat x \n", "!=", "!="), ("cat x \n", "log", "log"),
                ("cp file3 ⇩", "file4 dir", "file4 dir"), ("API v2 \n", "de kaku", "でかく"), ("API v2 \n", "made", "まで"), ("cat x \n", "sushi", "すし"),
            }) Assert.Equal(expected, ReadAfter(line, rest, returnsText), $"{line.Replace("\n", "⏎")}{rest} (前の文字を返す欄 {returnsText})");
            // 設定「Space 2 回で日本語に」が ON でも、Enter の後の Space は、今までどおりただの空白 (n が ん にならない)
            Assert.Equal(" log", ReadAfter("cat n \n", " log", returnsText), "Enter の後の Space");
            Assert.Equal(" file4 dir", ReadAfter("cp file3 \n", " file4 dir", returnsText), "Enter の後に Space を打っても、同じ行の続き");
        }
    }

    /// <summary>引数 + Space で実行した行の、次の行は、今までと同じに読む (英語の後ろとみない。「あれ」が英字にならない。要件 139 の minimum 6)。⇧ は Shift+Enter、Ⓞ は Option+Enter、⇥ は Tab、⇓ は Shift+↓ (1 音確定)、⎋ は Esc。</summary>
    [Test]
    public static void Req145_AfterEnter_TheNextLineReadsAsBefore()
    {
        foreach (var returnsText in new[] { true, false })
        {
            foreach (var line in new[] { "cat x \n\n", "API v2 \n\n", "cat file2 \n\n", "gpg \n\n", "cat x ⇧", "API v2 ⇧", "cat x ⇩\n", "API v2 \nⓄ", "cat x \nⓄ" })
            {
                foreach (var (rest, expected) in new[] { ("are", "あれ"), ("sake", "さけ"), ("made", "まで"), ("!chuui", "！ちゅうい"), ("run", "るん"), ("n", "ん") })
                    Assert.Equal(expected, ReadAfter(line, rest, returnsText), $"{line.Replace("\n", "⏎")}{rest} (前の文字を返す欄 {returnsText})");
            }
            // 行の頭の 1 語だけの行も、次の行の語とつないで英文とみない
            foreach (var line in new[] { "gpg \n\n", "gpg ⇧", "gpg \nⓄ" })
                Assert.Equal("Slack ではなす", ReadAfter(line, "Slack de hanasu", returnsText), $"{line.Replace("\n", "⏎")}Slack de hanasu (前の文字を返す欄 {returnsText})");
            // 引数の後に英語の語を打った行・Tab の補完で終わった行の次は、今までどおり英語の後ろ
            foreach (var line in new[] { "cat x log\n\n", "cat x \nlog\n\n", "cat x log\nⓄ", "cat x ⇥\n" })
                Assert.Equal("are", ReadAfter(line, "are", returnsText), $"{line.Replace("\n", "⏎")}are (前の文字を返す欄 {returnsText})");
            // Enter で確定した後に Esc・貼り付けなどでアプリに操作が渡ったら、そこまでの文脈は捨てる。その後の Option+Enter でも、日本語の後ろとみない
            Assert.Equal("beeper", ReadAfter("cat x \n⎋Ⓞ", "beeper", returnsText), $"cat x ⏎⎋Ⓞbeeper (前の文字を返す欄 {returnsText})");
            // Enter で確定した後に、別の英語の語を部分確定・1 音確定して終わった行の次も、今までどおり
            foreach (var line in new[] { "cat x \nlogwo ⇩⎋⎋\n", "cat x \nlog⇓⎋\n" })
                Assert.Equal("are", ReadAfter(line, "are", returnsText), $"{line.Replace("\n", "⏎")}are (前の文字を返す欄 {returnsText})");
        }
    }

    /// <summary>もう 1 回の Space・矢印などで、今までと同じ候補を選ぶ。</summary>
    [Test]
    public static void Req145_AnotherSpaceOrArrow_OpensTheCandidates()
    {
        AssertCandidates(Keyboard("cat x  "), "ｘ", "もう 1 回の Space");
        AssertCandidates(Keyboard("cat n  "), "ん", "もう 1 回の Space (n)");
        foreach (var (vk, x, n, name) in new[]
        {
            (VirtualKeys.Down, "ｘ", "ん", "↓"), (VirtualKeys.Left, "x", "n", "←"), (VirtualKeys.Right, "x", "n", "→"),
            (VirtualKeys.Next, "ｘ", null, "PageDown"), (VirtualKeys.Prior, "x", "n", "PageUp"), (Delete, "x", "ん", "Delete"),
        })
        {
            AssertCandidates(Press(Keyboard("cat x "), vk), x, name);
            if (n is not null) AssertCandidates(Press(Keyboard("cat n "), vk), n, name + " (n)");
        }
        AssertCandidates(Press(Keyboard("cat x "), VirtualKeys.Space, shift: true), "ｘ", "Shift+Space");
        AssertCandidates(Press(Keyboard("cat file3 ", setup: k => k.TokMode = true), VirtualKeys.Left), "file3", "ATOK スタイルの ←");
        var up = Press(Keyboard("cat x "), VirtualKeys.Up);
        Assert.True(up.Host.View is { Converting: true, Candidates.Count: > 1 } && up.Showing != "x", "↑ は最後の候補");
        // 窓を開いた後の数字は候補の番号、続けて打った語は空白なし (今までどおり)
        var digit = Press(Keyboard("cat x "), VirtualKeys.Left);
        digit.Type("2\n");
        Assert.Equal("cat ｘ", digit.Host.Document, "← の後の 2 は候補の番号");
        Assert.Equal("cat ｘlog", Keyboard("cat x  log\n").Host.Document, "選んだ全角には空白を入れない");
    }

    /// <summary>F6〜F10 は、今までどおり変換をやめて表示を変える (見えていた空白は消える)。</summary>
    [Test]
    public static void Req145_FunctionKeys_StayTheSame()
    {
        foreach (var (vk, shown, committed) in new[] { (VirtualKeys.F6, "x", "cat xぉg"), (VirtualKeys.F9, "ｘ", "cat ｘｌｏｇ"), (VirtualKeys.F10, "x", "cat xlog") })
        {
            var k = Press(Keyboard("cat x "), vk);
            Assert.Equal(shown, k.Showing, $"F{vk - 0x6F}");
            k.Type("log\n");
            Assert.Equal(committed, k.Host.Document, $"F{vk - 0x6F} の後に続けて打つ");
        }
    }

    [Test]
    public static void Req145_EscAndBackspace_TakeTheSpaceBack()
    {
        foreach (var vk in new[] { VirtualKeys.Escape, VirtualKeys.Back })
        {
            var k = Press(Keyboard("cat x "), vk);
            Assert.Equal("cat ", k.Host.Document, "まだ確定しない");
            Assert.Equal("x", k.Showing, "空白だけが消える");
            k.Type(" ");
            AssertTypedSpace(k, "x", "もう 1 回 Space を押す");
            k.Press(vk);
            k.Type("f log\n");
            Assert.Equal("cat xf log", k.Host.Document, "続きを打つ");
        }
        Assert.Equal("cat か", Keyboard("cat k \ba\n").Host.Document, "打ちかけの子音に戻る");
    }

    /// <summary>設定「Tab で候補を格子状に広げる」が ON でも、窓が出ていない間の Tab は、確定してアプリに渡す (ファイル名の補完)。</summary>
    [Test]
    public static void Req145_TabGoesToTheApp_EvenWithTheGrid()
    {
        foreach (var argument in new[] { "x", "file2", "n" })
        {
            var k = Press(Keyboard($"cat {argument} ", setup: k => k.TabGrid = true), VirtualKeys.Tab);
            Assert.Equal($"cat {argument} ", k.Host.Document, argument + " + Tab");
            Assert.True(ReachedApp(k, "09"), argument + ": Tab はアプリに渡る");
        }
        var shiftTab = Press(Keyboard("cat x ", setup: k => k.TabGrid = true), VirtualKeys.Tab, shift: true);
        Assert.True(shiftTab.Host.Document == "cat x " && ReachedApp(shiftTab, "09"), "Shift+Tab も、確定してアプリに渡す: " + shiftTab.Host.Document);
        var grid = Press(Keyboard("cat x  ", setup: k => k.TabGrid = true), VirtualKeys.Tab);
        Assert.Equal("cat ", grid.Host.Document, "窓を開いた後の Tab では確定しない");
        Assert.True(grid.Host.View is { Grid: true }, "窓を開いた後の Tab は、今までどおり格子を出す");
    }

    /// <summary>窓を出すのが今までどおりの場面。</summary>
    [Test]
    public static void Req145_WhereTheCandidatesStillOpen()
    {
        AssertCandidates(Keyboard("cat x ", codeApp: false), "x", "一般アプリ");
        AssertCandidates(Keyboard("x ", before: "今日は"), "x", "日本語のすぐ後ろ");
        AssertCandidates(Keyboard("x ", before: "cat ", setup: k => k.Level = DetectionLevel.Manual), "x", "判定の強さ「手動」");
        AssertCandidates(Keyboard("cat e "), "え", "かなになる語");
        AssertCandidates(Keyboard("iphone15 "), "iphone15", "行の頭の英単語 + 数字");
        foreach (var (argument, shown) in new[] { ("x", "x"), ("n", "ん") })
        {
            AssertCandidates(Press(Keyboard("cat " + argument), VirtualKeys.Space, shift: true), shown, "Shift+Space で始めた変換 " + argument);
            AssertCandidates(Press(Keyboard("cat " + argument), VirtualKeys.Right), shown, "→ で始めた変換 " + argument);
            AssertCandidates(Press(Keyboard("cat " + argument, setup: k => k.TabConversion = true), VirtualKeys.Tab), shown, "「Tab で変換」の Tab で始めた変換 " + argument);
        }
        var kana = Keyboard(before: "cat ", setup: k => k.Kana = true);
        kana.TypeKanaKeys("x");
        kana.Press(VirtualKeys.Space);
        Assert.True(kana.Host.View is { Converting: true, Candidates.Count: > 1 }, "かな入力: " + kana.Showing);
        AssertCandidates(Keyboard("cat ast ", setup: k => k.ConsonantAbbreviations = true), "明日", "子音の略入力の候補が 1 番目に出る");
        // ローマ字の文の再変換。前に打った引数と同じ綴り (xf) になっても、ふつうの変換の見え方
        var dictionary = new UserDictionary(null);
        Assert.Equal(null, dictionary.AddNew("えっくすえふ", "xf"));
        var again = new CompositionTests.Keyboard(userDictionary: dictionary) { CodeApp = true };
        again.Type("cat xf ");
        again.Controller.CommitPending();
        Assert.True(again.Controller.ReconvertRomaji("ekkusuefu"), "ローマ字の再変換が始まる");
        again.Controller.Pump();
        Assert.True(again.Host.View is { Converting: true, Candidates.Count: > 1 }, "ローマ字の再変換は候補の窓を出す: " + again.Showing);
    }

    /// <summary>line を打った後に rest + Enter を打って、rest の分だけ入力欄に入った文字。</summary>
    private static string ReadAfter(string line, string rest, bool returnsText)
    {
        var field = new Field(returnsText, atok: line.Contains('⇩') || line.Contains('⇓'));
        field.Type(line);
        var start = field.Text.Length;
        field.Type(rest + "\n");
        return field.Text[start..];
    }

    /// <summary>Swift が呼ぶ口 (<see cref="MeltypeSession.HandleKey"/>) で打つ入力欄。</summary>
    private sealed class Field(bool returnsText, bool atok = false)
    {
        private readonly MeltypeSession _session = new(CompositionTests.Detector, new CompositionTests.FakeConverter(),
            new CompositionOptions { CodeApp = () => true, LiveConversion = () => false, TokMode = () => atok, DoubleSpaceToJapanese = () => true }, () => new Settings());
        private bool _composing;

        public string Text { get; private set; } = "";

        public void Type(string keys)
        {
            foreach (var c in keys)
            {
                var (vk, shift) = c switch
                {
                    '\n' => (VirtualKeys.Return, false),
                    '⇧' => (VirtualKeys.Return, true),
                    'Ⓞ' => (VirtualKeys.Return, false),
                    '⇩' => (VirtualKeys.Down, false),
                    '⇓' => (VirtualKeys.Down, true),
                    '⎋' => (VirtualKeys.Escape, false),
                    '⇥' => (VirtualKeys.Tab, false),
                    ' ' => (VirtualKeys.Space, false),
                    '!' => (0x31, true),
                    '=' => (0xBD, true), // JIS 配列
                    _ => ((int)char.ToUpperInvariant(c), char.IsAsciiLetterUpper(c)),
                };
                var readable = returnsText && !_composing;
                char? typed = c switch { '\n' or '⇧' or 'Ⓞ' => '\r', '⇩' or '⇓' or '⎋' => null, '⇥' => '\t', _ => c };
                var result = _session.HandleKey(vk, typed, shift, control: false, alt: c == 'Ⓞ', command: false, readable ? Text : null, readable ? "" : null);
                foreach (var commit in result.Commits) Text = Text[..^commit.DeleteBefore] + commit.Text;
                _composing = result.View is not null;
                if (!result.Consumed && typed is { } passed) Text += passed == '\r' ? '\n' : passed;
            }
        }
    }
}
