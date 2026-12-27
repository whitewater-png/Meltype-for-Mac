// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 139: コード系アプリ (ターミナル) で、変換するかなの無い引数 (x・xf・file2・v1.0.0) の後ろに打った空白を消さない (grep x log が grep xlog になっていた)。
/// Space では確定せず、候補を選び直さずに続けたとき (文字・数字・Tab・貼り付け) に空白を入れる。Esc・BackSpace・もう 1 回の Space は変えない。Space の後の見え方と Enter は、要件 145 (<see cref="ArgumentSpaceLook145Tests"/>)。
/// </summary>
internal static class ArgumentSpace139Tests
{
    private static CompositionTests.Keyboard Keyboard(bool codeApp = true, string? before = null, bool nilBefore = false)
    {
        var k = new CompositionTests.Keyboard { CodeApp = codeApp };
        k.Host.PrecedingText = before;
        k.Host.NilBefore = nilBefore;
        return k;
    }

    private static string Commit(string typed, Action<CompositionTests.Keyboard>? setup = null, bool codeApp = true, string? before = null)
    {
        var k = Keyboard(codeApp, before);
        setup?.Invoke(k);
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>記号で書いたキーも打つ: ⎋ Esc、⇥ Tab、← → ↓ ↑ 矢印、⑥ ⑦ ⑩ は F6・F7・F10、␣ は Shift+Space、⇓ は Shift+↓、◎ は別の欄へ移る。</summary>
    private static CompositionTests.Keyboard Press(CompositionTests.Keyboard k, string keys)
    {
        foreach (var c in keys)
        {
            switch (c)
            {
                case '⎋': k.Press(VirtualKeys.Escape); break;
                case '⇥': k.Press(VirtualKeys.Tab); break;
                case '←': k.Press(VirtualKeys.Left); break;
                case '→': k.Press(VirtualKeys.Right); break;
                case '↓': k.Press(VirtualKeys.Down); break;
                case '↑': k.Press(VirtualKeys.Up); break;
                case '⑥': k.Press(VirtualKeys.F6); break;
                case '⑦': k.Press(VirtualKeys.F7); break;
                case '⑩': k.Press(VirtualKeys.F10); break;
                case '␣' or '⇓':
                    k.Host.PhysicalShift = true;
                    k.Press(c == '␣' ? VirtualKeys.Space : VirtualKeys.Down);
                    k.Host.PhysicalShift = false;
                    break;
                case '◎': k.Controller.CommitPending(); break;
                default: k.Type(c.ToString()); break;
            }
        }
        return k;
    }

    /// <summary>変換するかなの無い引数: 子音 20 文字と n、2 文字以上の綴り、数字・記号入り。</summary>
    private static readonly string[] Arguments = [.. "bcdfghjklmnpqrstvwxyz".Select(c => c.ToString()), "xf", "xvf", "cvf", "pkg", "file2", "test1", "s3", "v2", "h264", "v1.0.0", "HEAD~3", "M4"];

    [Test]
    public static void Req139_AfterCommand_TheSpaceStays()
    {
        foreach (var argument in Arguments)
        {
            foreach (var tail in new[] { "log", "main.py", "b.txt", "2", "5 log", "0", "-n 5", "--all", "> out.txt", "| wc", "&& ls", "/tmp/x", "2>&1", "y" })
            {
                var typed = $"cat {argument} {tail}";
                Assert.Equal(typed, Commit(typed), typed);
            }
        }
        foreach (var typed in new[] { "grep -n x log", "cp file1 file2", "cp file1 file2 dir", "tar xf file.tar", "git tag v1.0.0 -m x", "aws s3 ls", "cp x encoder.py", "cat x; ls", "touch x1 x2 x3" })
            Assert.Equal(typed, Commit(typed), typed);
    }

    /// <summary>行の頭 (コマンド名の一覧に無い gpg・xz・k) は、英字だけの語。英単語 + 数字は今までどおり (要件 030)。</summary>
    [Test]
    public static void Req139_AtWordStart_OnlyLetters()
    {
        foreach (var typed in new[] { "gpg --edit-key x", "xz -d file", "k get pods", "x log" }) Assert.Equal(typed, Commit(typed), typed);
        Assert.Equal("ls\n    gpg --version", "ls\n    " + Commit("gpg --version", before: "ls\n    "), "字下げした行の頭");
        foreach (var (typed, expected) in new[] { ("iphone15 wo", "iphone15を"), ("file2 log", "file2log"), ("n log", "んlog"), ("n", "ん") }) Assert.Equal(expected, Commit(typed), typed);
        // 字下げした行の頭は、前の行の英語の後ろ (コマンドの後ろ) ではない
        foreach (var (typed, expected) in new[] { ("iphone15 wo", "iphone15を"), ("n log", "んlog") }) Assert.Equal(expected, Commit(typed, before: "ls\n    "), "字下げの後ろ: " + typed);
    }

    /// <summary>続けるのは文字だけではない: Tab の補完・貼り付け・英数キーなどの確定でも、打った空白が入る。</summary>
    [Test]
    public static void Req139_TabPasteAndFocusLoss_KeepTheSpace()
    {
        foreach (var argument in new[] { "x", "file2", "n", "v1.0.0" })
        {
            var tab = Keyboard();
            tab.Type($"cat {argument} ");
            Assert.Equal("cat ", tab.Host.Document, argument + ": Space では確定しない");
            Assert.Equal(argument + " ", tab.Showing, argument + ": Space の後の見え方 (要件 145)");
            tab.Press(VirtualKeys.Tab);
            Assert.Equal($"cat {argument} ", tab.Host.Document, argument + " + Tab");
            Assert.True(tab.Host.Events.Contains("down:09"), argument + ": Tab はアプリに渡る");

            var paste = Keyboard();
            paste.Type($"cat {argument} ");
            paste.Key(VirtualKeys.LControl);
            paste.Press('V');
            paste.Key(VirtualKeys.LControl, up: true);
            Assert.Equal($"cat {argument} ", paste.Host.Document, argument + " + Ctrl+V");

            var focus = Keyboard();
            focus.Type($"cat {argument} ");
            focus.Controller.CommitPending();
            Assert.Equal($"cat {argument} ", focus.Host.Document, argument + " + フォーカスが外れた");
        }
    }

    /// <summary>Enter は、見えているとおり空白も入れて確定するだけ (要件 145。アプリに渡さない = 実行・送信しない)。Esc・BackSpace・もう 1 回の Space・↓ は今までどおり。</summary>
    [Test]
    public static void Req139_EnterOnlyCommits_EscBackspaceAndCandidatesStayAsBefore()
    {
        foreach (var argument in new[] { "x", "file2", "n", "v2" })
        {
            var k = Keyboard();
            k.Type($"cat {argument} \n");
            Assert.Equal($"cat {argument} ", k.Host.Document, argument + " + Space + Enter");
            Assert.True(!k.Host.Events.Any(e => e is "passed:0D" or "down:0D"), argument + ": 1 回目の Enter はアプリに渡さない: " + string.Join("|", k.Host.Events));
            k.Type("\n");
            Assert.True(k.Host.Events.Any(e => e is "passed:0D" or "down:0D"), argument + ": 2 回目の Enter はアプリに渡る");
        }
        Assert.Equal("cat xy", Commit("cat x \by"), "Space + BackSpace は変換を取り消すだけ");
        Assert.Equal("cat か", Commit("cat k \ba"), "打ちかけに戻って続ける (ka)");
        Assert.Equal("cat ｘlog", Commit("cat x  log"), "もう 1 回の Space で選んだ全角には、空白を入れない");
        var escape = Keyboard();
        escape.Type("cat x ");
        escape.Press(VirtualKeys.Escape);
        Assert.Equal("x", escape.Showing, "Esc で変換を取り消す");
        escape.Type("f log\n");
        Assert.Equal("cat xf log", escape.Host.Document, "Esc の後に続けて打つ");
        // ↓ で候補を動かした後の数字は、候補の番号
        var down = Keyboard();
        down.Type("cat x ");
        down.Press(VirtualKeys.Down);
        down.Type("1log\n");
        Assert.Equal("cat xlog", down.Host.Document, "↓ の後の 1 は候補の番号");
        // Shift+Enter も、Enter と同じ
        var shiftEnter = Keyboard();
        shiftEnter.Type("cat x ");
        shiftEnter.Host.PhysicalShift = true;
        shiftEnter.Press(VirtualKeys.Return);
        Assert.Equal("cat x ", shiftEnter.Host.Document, "Shift+Enter");
    }

    /// <summary>空白を入れるのは、Space で始めた変換を、そのまま続けたときだけ。値はどれも直す前と同じ。</summary>
    [Test]
    public static void Req139_OnlyRightAfterTheSpace()
    {
        foreach (var (keys, expected, why) in new[]
        {
            ("cat x⎋", "cat ", "Esc だけなら打った文字は消える"),
            ("cat x ⎋◎", "cat x", "Esc で変換をやめてから、別の欄へ移る"), ("cat x \b◎", "cat x", "BackSpace で変換をやめてから"),
            ("cat x ⎋␣log\n", "cat xlog", "Esc の後に Shift+Space で始めた変換"), ("cat x→log\n", "cat xlog", "矢印で始めた変換"),
            ("cat x ←2\n", "cat ｘ", "← の後の数字は候補の番号"), ("cat x ↓↑2\n", "cat ｘ", "↓↑ で 1 番目に戻した後も候補の番号"), ("cat x ↓↑log\n", "cat xlog", "↓↑ で選んだ候補"),
            ("cat n→log\n", "cat んlog", "矢印で始めた変換の n"), ("cat n↓\n", "cat ん", "↓ で始めた変換の n"), ("cat n␣log\n", "cat んlog", "Shift+Space で始めた変換の n"),
            ("cat x⑥ log\n", "cat xlog", "F6 でかなにした語"), ("cat n⑥ log\n", "cat んlog", "F6 でかなにした n"), ("cat n⑦ \n", "cat ん", "F7 でカタカナにした n"), ("cat n⑩ log\n", "cat n log", "F10 で英字にした n は、その場で確定する"),
        }) Assert.Equal(expected, Press(Keyboard(), keys).Host.Document, why);
        // 打っている途中の n は、今までどおり打ちかけの子音 (→ は変換に入る。確定してアプリに渡さない)
        var arrow = Press(Keyboard(), "cat n→");
        Assert.Equal("cat ", arrow.Host.Document, "n の後の → では確定しない");
        Assert.True(!arrow.Host.Events.Any(e => e.EndsWith(":27")), "→ はアプリに渡らない: " + string.Join("|", arrow.Host.Events));
    }

    /// <summary>コマンドの後ろの n は n のままだが、ん も選べる: Space では n の次、Shift+Space では今までどおり 1 番目。確定した後の F6 でも ん に直せる。</summary>
    [Test]
    public static void Req139_LoneN_CanStillBecomeKana()
    {
        foreach (var keys in new[] { "cat n  ", "cat n ↓", "cat n␣" }) Assert.Equal("ん", Press(Keyboard(), keys).Showing, keys);
        foreach (var keys in new[] { "cat n⑥\n", "cat nn\n", "cat n  \n" }) Assert.Equal("cat ん", Press(Keyboard(), keys).Host.Document, keys);
        Assert.Equal("ン", Press(Keyboard(), "cat n␣↓").Showing, "Shift+Space の次の候補は、今までどおり ン");
        Assert.Equal("cat んlog", Press(Keyboard(), "cat n  log\n").Host.Document, "もう 1 回の Space で ん を選んだら、空白を入れない");
        var toggle = Press(Keyboard(), "cat n\n");
        Assert.Equal("cat n", toggle.Host.Document);
        Assert.True(toggle.Controller.TryToggleLastWord(toEnglish: false, toggle.Host.Document), "確定した直後の F6");
        Assert.Equal("cat ん", Press(toggle, "\n").Host.Document, "確定した直後の F6 と Enter");
    }

    /// <summary>前に打った英単語 (run・rebase・a) を日本語に書き戻さない。よく使う日本語の読み (sore・are) は、今までどおり戻す。</summary>
    [Test]
    public static void Req139_PreviousWord()
    {
        foreach (var typed in new[] { "npm run b", "git rebase v2", "git note b", "cp a b", "ls a b c", "npm i d3", "npm run file2 log" }) Assert.Equal(typed, Commit(typed), typed);
        foreach (var (typed, expected) in new[]
        {
            ("OK sore v2 desu", "OK それv2 です"), ("Claude are b wo", "Claude あれb を"), ("API demo b", "API でもb"),
            // 助詞。英単語が 2 つ以上続いた後では、いったん英字で確定している
            ("Claude Code no v2 wo tsukau", "Claude Code のv2 をつかう"), ("GitHub Actions to x wo", "GitHub Actions とx を"), ("VS Code he v2 wo", "VS Code へv2 を"), ("Claude Code ya v2 wo", "Claude Code やv2 を"),
            // 日本語が続くときの書き戻しは変えない (1 文字の a・i も)
            ("OK a wakatta", "OK あわかった"), ("cp a kekka", "cp あけっか"), ("API sushi gasuki", "API すしがすき"),
            ("OK matte v2 desu", "OK matte v2 です"), // 受け入れる変化
        }) Assert.Equal(expected, Commit(typed), typed);
        Assert.Equal("npm るんb", Commit("npm run b", codeApp: false), "一般アプリは今までどおり");
    }

    /// <summary>x・v2・gpg の後ろの日本語は、今までと同じ読み方 (英単語とも読める語・長音で始まる語も)。記号・数字だけの語を挟んでも同じ。</summary>
    [Test]
    public static void Req139_JapaneseAfterTheArgument_ReadsAsBefore()
    {
        foreach (var head in new[] { "API x", "API v2", "cat file2", "tar xf", "gpg", "API v2 -", "cat x |", "API v2 3" })
        {
            foreach (var (typed, kana) in new[]
            {
                ("de", "で"), ("made", "まで"), ("demo", "でも"), ("kara", "から"), ("mo", "も"), ("sushi", "すし"), ("sore", "それ"), ("are", "あれ"), ("kakunin", "かくにん"),
                ("a-kaibu", "あーかいぶ"), ("i-me-ru", "いーめーる"), ("u-ru", "うーる"), ("a-kaibuwotukau", "あーかいぶをつかう"), ("e-jento", "えーじぇんと"), ("60fpsmade", "60fpsまで"), ("125ccijou", "125ccいじょう"), ("3kai", "3かい"),
            })
            {
                Assert.Equal($"{head} {kana}", Commit($"{head} {typed}"), $"{head} {typed} + Enter");
                var space = Keyboard();
                space.Type($"{head} {typed} ");
                Assert.Equal($"{head} ", space.Host.Document, $"{head} {typed} + Space: 日本語の変換が始まる");
            }
            Assert.Equal($"{head} をつかう", Commit($"{head} wo tsukau"), head + " wo tsukau");
        }
        // 印は、英文の語にも数えない (後ろの語とつないで 1 語。gpg hey の hey も、行の始めのあいさつではない)
        foreach (var (typed, expected) in new[] { ("x Slack to Zoom", "x Slack とZoom"), ("x - Slack to iu", "x - Slack という"), ("run the API v2 to iu", "run the API v2 という"), ("gpg hey yo", "gpg hey よ"), ("x I'll go", "x I'll go"), ("API v2 de kaku", "API v2 でかく"), ("plan b no hou ga ii", "plan b のほうがいい"), ("API v2 -ringo", "API v2 -ringo"), ("API n desu", "API n です") })
            Assert.Equal(expected, Commit(typed), typed);
    }

    /// <summary>確定から時間がたって、自分の記録でなく入力欄から読んだ文字を使うときも、印の後ろの読み方は同じ。</summary>
    [Test]
    public static void Req139_AfterAPause_ReadsTheSame()
    {
        // field: 間をあけた後に入力欄が返す、キャレットの前の文字 (null なら打ったとおり)
        var lines = new (string First, string? Field, string Typed, string Expected)[]
        {
            ("API v2 - ", null, "sushi", "すし"), ("cat x | ", null, "made", "まで"), ("x API ", null, "ha", "は"),
            ("cat log\n\nx - ", "cat log\nx - ", "sushi", "すし"), // 自分の記録では前の行とつながり (logx)、入力欄の文字では離れている
            ("cat x log\n", "Hello world\nx go ", "so", "そ"), // 前の行の英単語は、語数に数えない
            ("cat x log\n", "cat x log\nHello ", "so", "so"), ("cat x log\n", "cat x log\nI want ", "to go", "to go"), // 印の無い行は、今までどおり英文の途中
        }.Select(line => (Line: line, Keyboard: Press(Keyboard(), line.First))).ToList();
        foreach (var (line, k) in lines) k.Host.PrecedingText = line.Field;
        Thread.Sleep(1700); // 自分の確定の記録を信じる時間 (OwnCommitTrustMs)
        foreach (var (line, k) in lines)
        {
            var start = k.Host.Document.Length;
            k.Type(line.Typed + "\n");
            Assert.Equal(line.Expected, k.Host.Document[start..], $"{(line.Field ?? line.First).Replace("\n", "⏎")}(間をあけて) {line.Typed}");
        }
    }

    /// <summary>前の行・同じ行の前のほうで x を打った後でも、ふつうの文は、test を打った後と同じ (印の記録が残って、英文が日本語に書き換わっていた。査読で見つけた)。</summary>
    [Test]
    public static void Req139_LaterSentences_AreNotAffected()
    {
        foreach (var nilBefore in new[] { false, true })
        {
            string After(string first, string sentence)
            {
                var k = Keyboard(nilBefore: nilBefore);
                k.Type(first + "\n\n");
                var start = k.Host.Document.Length;
                k.Type(sentence + "\n");
                return k.Host.Document[start..];
            }
            foreach (var sentence in new[]
            {
                "my name is taro", "sore de ii", "can you send me the file", "git sushi test wo", "git are test desu", "I have 2 cats and a dog", "please take the bus to the station", "kyou wa ii tenki desu", "API made test wo", "Slack to Zoom", "run the test again", "sushi",
                "hey yo", "oh no", "don't go", "I want to go to the store", // 1 語でも英文の始まりとみなす語 (あいさつ・感動詞・縮めた形)
            })
            {
                var expected = After("grep test log", sentence);
                foreach (var first in new[] { "grep x log", "cp file2 test", "gpg test log", "tar xf test log", "rm n log" })
                    Assert.Equal(expected, After(first, sentence), $"{first} の次の行の {sentence} (前の文字を返さない欄 {nilBefore})");
            }
        }
    }

    /// <summary>次の行の日本語の読み方は、今までと同じ: y と答えた後の「あれ」、引数・記号・数字で終わる行の後。印の記録は、前の行の語とつながっていても分かる (Terminal.app は Enter を IME に渡さない)。</summary>
    [Test]
    public static void Req139_TheNextLine_ReadsAsBefore()
    {
        foreach (var (typed, expected) in new[]
        {
            ("y\n\nare", "yあれ"), ("cat x\n\nmade", "cat xまで"), ("cat file2\n\nsore", "cat file2それ"),
            ("cat x |\n\nsushi", "cat x |すし"), ("kill s 5\n\nsore", "kill s 5それ"), ("cat x 2>&1\n\nmade", "cat x 2>&1まで"),
            ("cat test log\n\ngpg are", "cat test loggpg あれ"), ("cat test log\n\nx run", "cat test logx るん"),
            ("grep x log\n\nto", "grep x logと"), ("grep x log\n\nha iu", "grep x logはいう"),
        }) Assert.Equal(expected, Commit(typed), typed.Replace("\n", "⏎"));
    }

    /// <summary>引数の見分け (<see cref="CompositionText.PlainArgument"/>)。入力の途中では作りにくい形も、ここで見る。</summary>
    [Test]
    public static void Req139_PlainArgument()
    {
        string? Of(string typed, string? tail = "cat ", Action<CompositionText>? setup = null)
        {
            var text = new CompositionText(CompositionTests.Detector) { CodeApp = () => true, PrecedingTail = tail, PrecedingEnglish = CompositionController.LanguageOf(tail) };
            foreach (var c in typed) text.Append(c);
            setup?.Invoke(text);
            return text.PlainArgument();
        }
        foreach (var argument in Arguments) Assert.Equal(argument, Of(argument), argument);
        foreach (var other in new[] { "ka", "e", "kekka2", "5", "5;", "$1", "+5", "" }) Assert.Equal(null, Of(other), "コマンドの後ろの「" + other + "」");
        foreach (var tail in new[] { null, "", "ls\n", "ls\n    " })
        {
            foreach (var word in new[] { "x", "gpg", "xz" }) Assert.Equal(word, Of(word, tail), "行の頭の " + word);
            foreach (var word in new[] { "n", "file2", "v2", "" }) Assert.Equal(null, Of(word, tail), "行の頭の「" + word + "」");
        }
        Assert.Equal(null, Of("x", "今日は"), "日本語のすぐ後ろ");
        Assert.Equal(null, Of("x", setup: t => t.CodeApp = () => false), "一般アプリ");
        Assert.Equal(null, Of("x", setup: t => t.LevelOverride = DetectionLevel.Manual), "手動");
        Assert.Equal(null, Of("x", setup: t => t.Mode = DisplayMode.Hiragana), "F6");
        Assert.Equal(null, Of("", setup: t => { t.KanaInput = true; t.AppendKana('x', 'x'); }), "かな入力");
        Assert.Equal(null, Of("", setup: t => t.SetKana("xに")), "かなの混じる読み (Esc で変換前に戻した形)");
    }

    [Test]
    public static void Req139_WhereItDoesNotApply()
    {
        foreach (var (typed, expected) in new[] { ("grep x log", "grep xlog"), ("tar xf file.tar", "tar xffile.tar"), ("plan b de iku", "plan bでいく"), ("file2 log", "file2log"), ("rm n log", "rmんlog"), ("cat x 2", "cat ｘ") })
            Assert.Equal(expected, Commit(typed, codeApp: false), "一般アプリ: " + typed);
        foreach (var (typed, expected) in new[] { ("cat e log", "cat えlog"), ("gcc -o o x.c", "gcc -o おx.c"), ("git kekka2 log", "git けっか2log"), ("kakunin x log", "かくにんxlog"), ("API kakunin wo mite", "API かくにんをみて"), ("cat 3 log", "cat 3 log"), ("cat 5; ls", "cat 5;ls"), ("head -n +5 x", "head -n +5x") })
            Assert.Equal(expected, Commit(typed), typed);
        Assert.Equal("xlog", Commit("x log", before: "今日は"), "日本語を確定した直後");
        Assert.Equal("xかくにん", Commit("x kakunin", k => k.Level = DetectionLevel.Manual, before: "cat "), "判定の強さ「手動」");
        Assert.Equal("んかくにん", Commit("n kakunin", k => k.Level = DetectionLevel.Manual, before: "cat "), "手動の n");
        // かな入力: x のキーは さ。Space は今までどおり変換
        var kana = Keyboard(before: "cat ");
        kana.Kana = true;
        kana.TypeKanaKeys("x");
        kana.Press(VirtualKeys.Space);
        Assert.Equal("", kana.Host.Document, "かな入力の Space は変換を始める");
        kana.TypeKanaKeys("x");
        Assert.True(!kana.Host.Document.Contains(' '), "かな入力では空白を入れない: " + kana.Host.Document);
        var kanaN = Keyboard(before: "cat ");
        kanaN.Kana = true;
        kanaN.TypeKanaKeys("n");
        kanaN.Press(VirtualKeys.Return);
        Assert.Equal("み", kanaN.Host.Document, "かな入力の N のキーは み");
    }

    [Test]
    public static void Req139_ShiftSpace_StillOffersCandidates()
    {
        foreach (var argument in new[] { "x", "xf", "v2" })
        {
            var k = Keyboard();
            k.Type("cat " + argument);
            k.Host.PhysicalShift = true;
            k.Press(VirtualKeys.Space);
            k.Host.PhysicalShift = false;
            Assert.True(k.Host.View!.Candidates.Contains(CompositionText.ToFullWidth(argument)), $"{argument} の Shift+Space の候補: {string.Join("|", k.Host.View.Candidates)}");
            k.Type("log\n");
            Assert.Equal($"cat {argument}log", k.Host.Document, argument + ": Shift+Space で始めた変換には空白を入れない");
        }
    }

    /// <summary>変換の 1 番目が打ったままでない (前に選んだ候補・子音の略入力) ときは、見えている候補のまま、空白を入れない。</summary>
    [Test]
    public static void Req139_OnlyWhenTheFirstCandidateIsAsTyped()
    {
        // 数字だけを変換して選んだ候補 (10 → 十) は、英字の後ろの数字の 1 番目に出ない (要件 141) ので、打ったまま
        var history = new ConversionHistory(null);
        history.Remember("10", "十");
        var k = new CompositionTests.Keyboard(history: history) { CodeApp = true };
        k.Type("cat file10 ");
        Assert.Equal("file10 ", k.Showing, "10 → 十 を選んだことがある");
        k.Type("log\n");
        Assert.Equal("cat file10 log", k.Host.Document);
        // かながある語は、前に英字を選んでいて 1 番目に出ても、今までどおり
        foreach (var (reading, chosen, typed, expected) in new[] { ("で", "de", "Claude Code de kaku", "Claude Code deかく"), ("けっか", "kekka", "cat kekka log", "cat kekkalog") })
        {
            var learned = new ConversionHistory(null);
            learned.Remember(reading, chosen);
            var again = new CompositionTests.Keyboard(history: learned) { CodeApp = true };
            again.Type(typed + "\n");
            Assert.Equal(expected, again.Host.Document, $"{reading} → {chosen} を選んだことがある: {typed}");
        }
    }

    /// <summary>設定を 1 つずつ ON にしても同じ。「変換後も続けて入力」は、候補を選び直した後の未確定の表示が今までと同じ。</summary>
    [Test]
    public static void Req139_OptionalSettings()
    {
        foreach (var (name, setup) in new (string, Action<CompositionTests.Keyboard>)[]
        {
            ("変換後も続けて入力", k => k.Continue = true), ("見えているとおりに確定", k => k.EnterCommitsAsShown = true), ("英単語の前後に空白", k => k.SpaceAroundEnglish = true), ("Tab で変換", k => k.TabConversion = true),
            ("ATOK スタイル", k => k.TokMode = true), ("かな + w を笑いに", k => k.LaughterAfterKana = true), ("子音の略入力", k => k.ConsonantAbbreviations = true), ("数字は入力", k => k.TypeDigits = true), ("記号を半角", k => k.FullWidthSymbols = false),
            ("慎重", k => k.Level = DetectionLevel.Conservative), ("積極的", k => k.Level = DetectionLevel.Aggressive),
        })
            foreach (var typed in new[] { "cat x log", "cp file1 file2", "cat x 2", "rm n log", "cp a b" }) Assert.Equal(typed, Commit(typed, setup), $"{name}: {typed}");
        // 選び直した後は、固定した文節の続きとして未確定のまま
        var reselected = Keyboard();
        reselected.Continue = true;
        reselected.Type("API x  wo");
        Assert.Equal("API ", reselected.Host.Document, "選び直した x は確定しない");
        Assert.Equal("ｘを", reselected.Showing, "選び直した x の続き");
        // Tab で始めた変換 (Tab で変換) には、空白を入れない。n も、今までどおり Tab で変換を始める (アプリに渡さない)
        foreach (var argument in new[] { "file2", "x", "n" })
        {
            var tab = Keyboard();
            tab.TabConversion = true;
            Press(tab, $"cat {argument}⇥");
            Assert.Equal("cat ", tab.Host.Document, $"「Tab で変換」の {argument} + Tab は、変換を始める");
            tab.Type("log\n");
            Assert.Equal(argument == "n" ? "cat んlog" : $"cat {argument}log", tab.Host.Document, $"Tab で始めた変換 ({argument})");
        }
        // カスタムローマ字表で別のかなを割り当てた字は、変換するかながある
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = Detection.RomajiTable.Parse("x\tしゃ\nq\tん\n");
        romaji.CustomTable = () => table;
        try
        {
            Assert.Equal("cat しゃlog", Commit("cat x log"), "カスタムローマ字表の x → しゃ");
            Assert.Equal("cat b log", Commit("cat b log"), "割り当ての無い字");
        }
        finally { romaji.CustomTable = previous; }
    }

    /// <summary>フォーカスが変わったら、前の欄で打った印を持ち越さない。</summary>
    [Test]
    public static void Req139_LabelsAreForgottenWithTheField()
    {
        // 前の文字を返す欄で、v2 の後ろの英文は、打っていなければ今までどおり英語の後ろとして読む
        string Read(bool typedHere)
        {
            var k = Keyboard();
            if (typedHere) k.Type("API v2 log\n");
            k.Controller.ResetContext();
            k.Host.PrecedingText = "API v2 ";
            var start = k.Host.Document.Length;
            k.Type("made\n");
            return k.Host.Document[start..];
        }
        Assert.Equal(Read(typedHere: false), Read(typedHere: true), "前の欄で v2 を打っていても同じ");
    }

    /// <summary>語・記号・数字・大文字・空白・Enter・BackSpace を混ぜた打鍵で、例外が出ずに確定する。</summary>
    [Test]
    public static void Req139_RandomKeys_DoNotThrow()
    {
        var random = new Random(139);
        string[] pieces = ["x", "n", "a", "i", "e", "xf", "v2", "file2", "gpg", "cat", "git", "run", "kekka", "made", "de", "no", "b.txt", "2", "10", "2>&1", "_", "-", "|", "~", "/", ".", ",", "!", "M4", "API", "A", "\b", "\n", " ", " ", " ", " ", " "];
        for (var i = 0; i < 3000; i++)
        {
            var typed = string.Concat(Enumerable.Range(0, random.Next(3, 14)).Select(_ => pieces[random.Next(pieces.Length)]));
            var k = Keyboard(codeApp: i % 4 != 0, nilBefore: i % 2 == 0);
            k.Continue = i % 5 == 0;
            try
            {
                k.Type(typed + "\n");
            }
            catch (Exception e) { throw new Exception($"「{typed.Replace("\n", "⏎").Replace("\b", "⌫")}」で例外: {e}"); }
        }
    }
}
