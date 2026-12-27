// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 147: 英単語のすぐ後ろ (空白なし) で打ち終わった まで・でも・かな・ごと・だし が、英単語 (made・demo・kana・goto・dashi) とみなされて英字のまま確定するのを直す。
/// 続けて打ったとき (PDFmadeyomu) と同じ読み方にする。
/// </summary>
internal static class KanaAfterEnglish147Tests
{
    private static readonly (string Typed, string Kana)[] Endings = [("made", "まで"), ("demo", "でも"), ("kana", "かな"), ("goto", "ごと"), ("dashi", "だし")];

    private static CompositionTests.Keyboard Typed(string typed, string? before = null, Action<CompositionTests.Keyboard>? setup = null)
    {
        var k = new CompositionTests.Keyboard();
        k.Host.PrecedingText = before;
        setup?.Invoke(k);
        k.Type(typed);
        return k;
    }

    /// <summary>Enter では かな で確定し、Space では確定せずに変換を始める (英字と空白で確定すると、続けて押した Enter がアプリに渡り、チャットでは送信になる)。</summary>
    private static void ExpectKana(string typed, string expected, string? before = null, Action<CompositionTests.Keyboard>? setup = null)
    {
        Assert.Equal(expected, Typed(typed, before, setup).Showing, $"[{before}] {typed} の表示");
        Assert.Equal(expected, Typed(typed + "\n", before, setup).Host.Document, $"[{before}] {typed} + Enter");
        var space = Typed(typed + " ", before, setup);
        Assert.True(space.Host.Document.Length == 0 && space.Host.View is { Converting: true }, $"[{before}] {typed} + Space は変換を始める: 「{space.Host.Document}」");
    }

    private static void ExpectSame(string typed, string? before = null, Action<CompositionTests.Keyboard>? setup = null) =>
        Assert.Equal(typed, Typed(typed + "\n", before, setup).Host.Document, $"[{before}] {typed}");

    [Test]
    public static void Req147_AfterEnglishWord_IsKana()
    {
        foreach (var word in new[] { "PDF", "Zoom", "iPhone", "Google", "GitHub", "windows", "github", "web", "server", "release", "readme.md", "docs/README.md", "iOS/Android", "Wi-Fi", "e-mail", "add-on" })
        {
            foreach (var (typed, kana) in Endings)
            {
                if (word == "Zoom" && typed == "made") continue; // 下の Req147_SameLetter で見る
                ExpectKana(word + typed, word + kana);
            }
        }
        // 拡張子・ドメインの後ろ。log・vue・info のように英単語でもある綴りも、一覧に無い tfvars も。
        // ドメイン + まで だけは、前からの決まりで英字のまま (github.commade。CompositionTests)
        foreach (var name in new[] { "server.log", "Meltype.vue", "example.info", "example.com", "main.tfvars" }) ExpectKana(name + "demo", name + "でも");
    }

    [Test]
    public static void Req147_SameLetter()
    {
        // 語の最後の文字と、語尾の頭が同じ (m + m)
        ExpectKana("Zoommade", "Zoomまで");
        ExpectKana("Androiddemo", "Androidでも");
        // macOS のスペルチェッカーは stdemo を英単語と答える。test を捨てて、入力の全体が英字になっていた
        WithChecker(["stdemo"], () => ExpectKana("testdemo", "testでも"));
    }

    [Test]
    public static void Req147_AfterCommittedWord_IsKana()
    {
        foreach (var before in new[] { "Zoom", "今日はZoom", "youtube", "web", "iPhone15" })
        {
            foreach (var (typed, kana) in Endings) ExpectKana(typed, kana, before);
        }
        Assert.Equal("まで？", Typed("made?\n", "Zoom").Host.Document, "後ろが記号");
        // 続けて確定するとき (Zoom Enter made Enter)
        Assert.Equal("Zoomまで", Typed("Zoom\nmade\n").Host.Document);
        // 数字と記号だけの語 (日付・時刻) の後ろ
        foreach (var before in new[] { "100", "10/5", "今日は2026-10-05", "12:30" }) ExpectKana("made", "まで", before);
        // 矢印をはさんでも同じ
        Assert.Equal("Zoom←→webまで", Typed("Zoom\nzhzlwebmade\n").Host.Document);
        // 日本語をはさんだら、その前の URL・パスは関係ない
        ExpectKana("demo", "でも", "https://example.comを見てweb");
        ExpectKana("demo", "でも", "docs/a.mdをweb");
        // 1 文字の大文字は名前のことがある (プランA でも)。web エディターは、語の後ろの空白を U+00A0 で渡すことがある
        ExpectKana("demo", "でも", "プランA");
        ExpectSame("livedemo", "the\u00a0");
        ExpectKana("livedemo", "liveでも", "sure\u00a0");
    }

    /// <summary>
    /// 次に英単語を確定しても、でも・まで を demo・made に戻さない (Zoom Enter demo Enter Google が ZoomdemoGoogle になっていた)。
    /// 日本語の後ろ (今日は Enter demo Enter Google) は変えない: 前からある動きで、この要件の範囲ではない。
    /// </summary>
    [Test]
    public static void Req147_AfterCommittedWord_NextEnglishWordDoesNotUndoIt()
    {
        foreach (var (typed, kana) in Endings)
        {
            Assert.Equal($"Zoom{kana}Google", Typed($"Zoom\n{typed}\nGoogle\n").Host.Document, typed);
            Assert.Equal($"Zoom{kana}Google", Typed($"Zoom\n{typed} \nGoogle\n").Host.Document, typed + " (Space で変換してから)");
        }
        Assert.Equal("ZoomでもGoogleでも", Typed("Zoom\ndemo\nGoogle\ndemo\n").Host.Document);
        // F10 で英字に直したときは、後ろに何が続いても英字のまま
        foreach (var (next, expected) in new[] { ("Google", "webdemoGoogle"), ("yomu", "webdemoよむ") })
        {
            var k = Typed("web\ndemo");
            k.Press(VirtualKeys.F10);
            k.Type("\n" + next + "\n");
            Assert.Equal(expected, k.Host.Document);
        }
    }

    /// <summary>1 音確定 (Shift+↓) で頭を確定した語の後ろと、判定の強さが「手動」のときの Tab の提案でも同じ。</summary>
    [Test]
    public static void Req147_FirstSoundCommit_AndManualSuggestion()
    {
        var k = new CompositionTests.Keyboard { TokMode = true };
        k.Type("iPhone");
        k.Key(VirtualKeys.LShift);
        k.Press(VirtualKeys.Down);
        k.Key(VirtualKeys.LShift, up: true);
        k.Type("demo\n");
        Assert.Equal("iPhoneでも", k.Host.Document, "1 音確定の後");

        Assert.Equal("webでも", Typed("webdemo\t\n", null, m => m.Level = DetectionLevel.Manual).Host.Document, "手動で Tab");
        Assert.Equal("Tab → web (英字に)", Typed("webdemo", null, m => m.Level = DetectionLevel.Manual).Host.View?.Hint?.Split('　')[0], "手動の提案は、英単語だけ");
        Assert.True(Typed("demo", "web", m => m.Level = DetectionLevel.Manual).Host.View?.Hint?.Contains("英字に") != true, "手動でも、確定した語の後ろの でも を英字にする提案は出ない");
    }

    /// <summary>
    /// ローマ字の文を選んで再変換するとき。くっつけた綴り (custommade) だけでは、日本語の文とみない (英文を選んでも、今までどおり候補を出さない)。
    /// 前の語までは渡らないので、英単語の後ろでは、名前とはっきり分かる語のときだけ日本語にする。
    /// </summary>
    [Test]
    public static void Req147_ReconvertRomaji()
    {
        foreach (var (selected, expected) in new[] { ("webmade okuru", "webまでおくる"), ("ffmpegmade", "ffmpegまで"), ("kyouha serverdemo ii", "今日は serverでもいい"), ("this custommade table wo kaimasita", "this custommade table をかいました") })
        {
            var k = new CompositionTests.Keyboard();
            Assert.True(k.Controller.ReconvertRomaji(selected), selected);
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, selected);
        }
        foreach (var sentence in new[] { "I bought a custommade table", "the custommade one is nice", "custommade shoes are nice", "I want to make custommade shoes", "webmade" })
        {
            Assert.True(!new CompositionTests.Keyboard().Controller.ReconvertRomaji(sentence), sentence + ": 英文のまま");
        }
    }

    [Test]
    public static void Req147_AfterNameWithDigits_IsKana()
    {
        foreach (var name in new[] { "iPhone15", "win11", "Windows11", "mp4", "step3", "PS5" })
        {
            foreach (var (typed, kana) in Endings) ExpectKana(name + typed, name + kana);
        }
        ExpectKana("GPT-4made", "GPT-4まで");
        ExpectKana("issue#12made", "issue#12まで");
        // から・だね は、macOS のスペルチェッカーだけが英単語と答える
        WithChecker(["kara", "dane"], () =>
        {
            ExpectKana("iPhone15kara", "iPhone15から");
            ExpectKana("win11dane", "win11だね");
            ExpectKana("COVID-19kara", "COVID-19から");
        });
        foreach (var typed in new[] { "win11pro", "part1026beta", "windows11home" }) ExpectSame(typed);
    }

    /// <summary>打ち終わりの読み方が、続けて打ったとき (よむ) と同じ。</summary>
    [Test]
    public static void Req147_SameAsWhenTypingContinues()
    {
        foreach (var word in new[] { "PDF", "iPhone", "web", "mail", "project", "live", "Slack", "win11" })
        {
            foreach (var (typed, _) in Endings)
            {
                var continued = Typed(word + typed + "yomu\n").Host.Document;
                Assert.True(continued.EndsWith("よむ", StringComparison.Ordinal), continued);
                Assert.Equal(continued[..^2], Typed(word + typed + "\n").Host.Document, word + typed);
            }
        }
    }

    /// <summary>守り: 英語の文・記号の後ろ・大文字で始まる語・辞書の 1 語・URL とパス・ので。</summary>
    [Test]
    public static void Req147_EnglishIsKept()
    {
        foreach (var (typed, before) in new[]
        {
            ("made", "I "), ("demo", "this is a "), ("made", "Zoom\n"), ("demo", "Zoom "), ("made", "(PDF)"),
            ("handmade", null), ("Handmade", null), ("Homemade", null), ("MyHandmade", null), ("made", "hand"), ("hand-made", null), ("(PDF)made", null), ("(PDF)dashi", null), ("dashi", "(PDF)"), ("live-demo", null), ("live_demo", null), ("liveDemo", null), ("childNode", null), ("childnode", null), ("rootnode", null),
            ("https://example.com/livedemo", null), ("https://example.com/60fpsdemo", null), ("https://github.com/Foo/livedemo", null), ("https://example.com/PDFmade", null), ("docs/livedemo", null), ("/tmp/livedemo", null), ("Desktop/custommade", null), ("src/Components/webdemo", null), ("src/Livedemo", null),
            ("livedemo", "docs/"), ("livedemo", "https://example.com/"), ("demo", "info@web"), ("#livedemo", null), ("my-livedemo", null), ("my-Livedemo", null), ("my-2made", null), ("-livedemo", null), ("www.example.webdemo", null), ("this.livedemo", null), ("mydemo", null), ("thisdemo", null), ("darkmode", null), ("landingpage", null),
        })
        {
            ExpectSame(typed, before);
        }
        Assert.Equal("ffmpeg -r 60fpsdemo", Typed("ffmpeg -r 60fpsdemo\n").Host.Document);
        WithChecker(["stdemo"], () => ExpectSame("testdemopage", "I like "));
        // つなげて 1 語の英単語は、スペルチェッカーだけが知っている語も
        WithChecker(["tailormade"], () => { ExpectSame("Tailormade"); ExpectSame("made", "tailor"); });
        // 続きの子音まで打つと英単語になる綴り (demos) は、打ちかけの s まで見て英字
        WithChecker(["demos"], () => ExpectSame("webdemos"));
        // 語だけを打った形は、前から かな
        foreach (var (typed, kana) in Endings) Assert.Equal(kana, Typed(typed + "\n").Host.Document, typed);
        // 英文の途中の 1 語の綴り。Space で変換を始めない (始めると、空白が消えて前後の語まで崩れる)
        foreach (var typed in new[] { "I made it", "I love Google. Livedemo is ready", "I use Zoom, Livedemo and Slack", "It's Livedemo", "I use example.livedemo today", "Homemade cookies", "I like selfmade things", "I like Livedemo things", "The Livedemo is ready", "Our Custommade shoes", "the custommade one", "we have a webdemo today", "I saw the webdemo and it was good" })
        {
            Assert.Equal(typed, Typed(typed + "\n").Host.Document, typed);
        }
    }

    /// <summary>英文の途中でも、大文字を含む語 (製品の名前) の後ろは日本語。英単語 1 つの後ろも日本語 (日本語の文の中の pull request)。</summary>
    [Test]
    public static void Req147_AfterSeveralWords_NamesAreFollowedByKana()
    {
        foreach (var (typed, expected) in new[] { ("Visual Studio Codemade", "Visual Studio Codeまで"), ("Final Cut Prodemo", "Final Cut Proでも"), ("pull requestmade", "pull requestまで"), ("GitHub actionsdemo", "GitHub actionsでも"), ("Hello-Workdemo", "Hello-Workでも"), ("IT supportmade", "IT supportまで") })
        {
            Assert.Equal(expected, Typed(typed + "\n").Host.Document, typed);
        }
    }

    /// <summary>コード系アプリ: コマンドの後ろは、名前とはっきり分かる語 (途中に大文字がある・大文字で始まる固有名詞・拡張子つき・大文字で始まる語が続いた名前) のときだけ。前の行の語とつながって見えるので、確定した語の後ろでは働かせない。</summary>
    [Test]
    public static void Req147_CodeApp()
    {
        static void Code(CompositionTests.Keyboard k) => k.CodeApp = true;
        ExpectKana("PDFmade", "PDFまで", null, Code);
        ExpectKana("commitmade", "commitまで", null, Code);
        ExpectKana("PDFmade", "PDFまで", "open ", Code);
        ExpectKana("Zoomdemo", "Zoomでも", "open ", Code);
        ExpectKana("Codemade", "Codeまで", "open Visual Studio ", Code);
        ExpectKana("readme.mdmade", "readme.mdまで", "cat ", Code);
        ExpectSame("livedemo", "cd ", Code);
        ExpectSame(".livedemo", "cd ", Code);
        ExpectSame("example.livedemo", "open ", Code);
        ExpectSame("webdemo", "npm run ", Code);
        ExpectSame("Livedemo", "mkdir ", Code);
        ExpectSame("githubdemo", "git clone ", Code);
        ExpectSame("test2made", "mkdir ", Code);
        WithChecker(["stdemo"], () => ExpectSame("testdemopage", "cd ", Code));
        ExpectSame("demo", "Zoom", Code);
        ExpectSame("node", "ls", Code);
        ExpectSame("src/livedemo", "ls ", Code);
    }

    [Test]
    public static void Req147_LearnedEnglish_IsKept()
    {
        foreach (var contextual in new[] { false, true })
        {
            var memory = new LanguageMemory(null) { ContextSensitive = contextual, Context = false };
            for (var i = 0; i < 2; i++) memory.Remember("demo", true, explicitChoice: true);
            CompositionTests.Detector.Memory = memory;
            try
            {
                memory.Context = null;
                ExpectSame("webdemo");
                memory.Context = true;
                ExpectSame("demo", "Zoom");
                // 英語の後ろで覚えた答えも、日本語の後ろで打つときに見る
                for (var i = 0; i < 2; i++) memory.Remember("kana", true, explicitChoice: true);
                memory.Context = false;
                Assert.Equal("きょうはwebkana", Typed("kyouhawebkana\n").Host.Document);
                memory.Context = true;
                for (var i = 0; i < 2; i++) memory.Remember("kara", true, explicitChoice: true);
                ExpectSame("iPhone15kara");
            }
            finally { CompositionTests.Detector.Memory = null; }
        }
        // かな と覚えた語は、記号のすぐ後ろでも かな (前に英単語が無い所)
        var kana = new LanguageMemory(null);
        foreach (var (typed, _) in Endings) for (var i = 0; i < 2; i++) kana.Remember(typed, false, explicitChoice: true);
        CompositionTests.Detector.Memory = kana;
        try
        {
            foreach (var (typed, reading) in Endings) Assert.Equal("(PDF)" + reading, Typed("(PDF)" + typed + "\n").Host.Document, typed);
        }
        finally { CompositionTests.Detector.Memory = null; }
        // くっつけた綴りを覚えたとき (辞書のファイルに足したときも同じ) は、その 1 語だけ英字。途中で確定しても同じ
        var glued = new LanguageMemory(null);
        glued.Remember("livedemo", true, explicitChoice: true);
        CompositionTests.Detector.Memory = glued;
        try
        {
            ExpectSame("livedemo");
            ExpectSame("Livedemo");
            ExpectSame("demo", "live");
            ExpectKana("webdemo", "webでも");
        }
        finally { CompositionTests.Detector.Memory = null; }
    }

    /// <summary>
    /// 英字に直しても、made・demo を英語と覚えない。覚えると、日本語だけの入力 (asitamade・sakanademo) まで英字になる。
    /// 確定した語の後ろで F10・確定した直後の F10・変換の候補から英字を選ぶ、の 3 つの道とも。
    /// </summary>
    [Test]
    public static void Req147_CorrectingToEnglish_DoesNotTeachTheWord()
    {
        void Check(string what, Action<CompositionTests.Keyboard> correct, bool spaces = false)
        {
            var memory = new LanguageMemory(null);
            CompositionTests.Detector.Memory = memory;
            try
            {
                for (var i = 0; i < 3; i++) correct(new CompositionTests.Keyboard(languages: memory) { SpaceAroundEnglish = spaces });
                Assert.Equal("さかなでも", new CompositionTests.Keyboard(languages: memory).Also(k => k.Type("sakanademo\n")).Host.Document, what);
                Assert.Equal(0, memory.Count, what + ": 何も覚えない");
            }
            finally { CompositionTests.Detector.Memory = null; }
        }
        Check("確定した語の後ろで F10", k => { k.Type("web\ndemo"); k.Press(VirtualKeys.F10); k.Type("\n"); Assert.Equal("webdemo", k.Host.Document); });
        Check("確定した語の後ろで Space、F10", k => { k.Type("web\ndemo "); k.Press(VirtualKeys.F10); k.Type("\n"); Assert.Equal("webdemo", k.Host.Document); });
        Check("確定した直後の F10", k => { k.Type("web\ndemo\n"); Assert.True(k.Controller.TryToggleLastWord(true, k.Host.Document), "F10 が効く"); Assert.Equal("webdemo", k.Host.Document); });
        // 設定「英単語の前後に半角スペース」が ON だと、英単語との間に空白が入る。その空白は語の切れ目とみない
        Check("確定した直後の F10 (前後に空白を入れる設定)", k => { k.Type("web\ndemo\n"); Assert.Equal("web でも", k.Host.Document); Assert.True(k.Controller.TryToggleLastWord(true, k.Host.Document), "F10 が効く"); }, spaces: true);
        static void Choose(CompositionTests.Keyboard k, string expected)
        {
            for (var i = 0; i < 30 && k.Showing != expected; i++) k.Press(VirtualKeys.Down);
            Assert.Equal(expected, k.Showing, "候補に、打ったままの英字がある");
            k.Type("\n");
        }
        Check("変換の候補から英字を選ぶ (確定した語の後ろ)", k => { k.Type("web\ndemo "); Choose(k, "demo"); });
        Check("変換の候補から英字を選ぶ (続けて打った語)", k => { k.Type("webdemo "); k.Press(VirtualKeys.Right); Choose(k, "webdemo"); });
        // 英単語の後ろでない所 (前に何も無い所) では、今までどおり覚える
        var alone = new LanguageMemory(null);
        for (var i = 0; i < 2; i++) new CompositionTests.Keyboard(languages: alone).Also(k => { k.Type("demo"); k.Press(VirtualKeys.F10); k.Type("\n"); });
        Assert.Equal(true, alone.Get("demo"), "demo だけを打って F10 で英字にすると、2 回で覚える");
    }

    /// <summary>その場で F10 を押せば英字に戻り、間違った語を覚えない。</summary>
    [Test]
    public static void Req147_F10_ReturnsToEnglish()
    {
        var memory = new LanguageMemory(null);
        var k = new CompositionTests.Keyboard(languages: memory);
        k.Type("livedemo");
        Assert.Equal("liveでも", k.Showing);
        k.Press(VirtualKeys.F10);
        k.Type("\n");
        Assert.Equal("livedemo", k.Host.Document);
        Assert.Equal(0, memory.Count, "live・demo のどちらも覚えない");
    }

    private static CompositionTests.Keyboard Also(this CompositionTests.Keyboard k, Action<CompositionTests.Keyboard> body)
    {
        body(k);
        return k;
    }

    private static void WithChecker(string[] words, Action body)
    {
        var detector = CompositionTests.Detector;
        var original = detector.SpellChecker;
        detector.SpellChecker = new Extra(words);
        try { body(); }
        finally { detector.SpellChecker = original; }
    }

    private sealed class Extra(string[] words) : Detection.IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string lower) => words.Contains(lower) || Detection.BuiltInWordChecker.Shared.IsWord(lower);
    }
}
