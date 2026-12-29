// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 168: Markdown のリンクの記号を半角で残す (いつも) と、コードの行の文脈の試作 (設定 CodeLineContext が ON のときだけ)。</summary>
internal static class CodeLine168Tests
{
    private const string VsCode = "com.microsoft.VSCode";

    /// <summary>入力欄を文字列で持ち、Swift と同じ順番 (WantsLineBefore → LineBefore → HandleKey) で打つ。</summary>
    private sealed class Editor
    {
        public MeltypeSession Session { get; }
        public Settings Settings { get; } = new() { CodeLineContext = true };
        public string Doc { get; set; }
        /// <summary>前の文字を返さないエディターか。</summary>
        public bool Unreadable { get; init; }

        public Editor(string doc, string app = VsCode, bool on = true, bool kana = false)
        {
            Doc = doc;
            Settings.CodeLineContext = on;
            Session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions { KanaInput = () => kana }, () => Settings);
            Session.SetApp(app);
            Session.Direct = false;   // 利用者が日本語入力を選んでいる
        }

        public SessionResult Key(int vk, char? ch = null, bool control = false, bool shift = false)
        {
            var composing = Session.IsComposing;
            if (!composing && Session.WantsLineBefore) Session.LineBefore = Unreadable ? null : Doc;
            var before = composing || Unreadable ? null : Doc.Length > 20 ? Doc[^20..] : Doc;
            var result = Session.HandleKey(vk, ch, shift || ch is { } c && char.IsAsciiLetterUpper(c), control, false, false, before);
            foreach (var edit in result.Commits) Doc = Doc[..^edit.DeleteBefore] + edit.Text;
            if (!result.Consumed && !control && ch is { } typed) Doc += typed == '\r' ? '\n' : typed;
            return result;
        }

        // 記号は、文字の番号をそのまま仮想キーにすると矢印などと重なる (' = 右矢印) ので、記号のキー (0xDE) として送る
        public Editor Type(string text)
        {
            foreach (var c in text) Key(c == '\n' ? VirtualKeys.Return : c == ' ' ? VirtualKeys.Space : char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : 0xDE, c == '\n' ? '\r' : c);
            return this;
        }
    }

    [Test]
    public static void CodeLine_StaysEnglish_CommentAndStringAreJapanese()
    {
        Assert.Equal("int x = 1;\nreturn nani", new Editor("int x = 1;\n").Type("return nani").Doc, "コードの行は英字のまま");
        Assert.Equal("x = 1; // きょうは", new Editor("x = 1; // ").Type("kyouha").Commit(), "// の後は日本語");
        Assert.Equal("# きょうは", new Editor("# ").Type("kyouha").Commit(), "# の後は日本語");
        Assert.Equal("/* a\n きょうは", new Editor("/* a\n ").Type("kyouha").Commit(), "前の行から続くコメントの中も日本語");
        Assert.Equal("s = \"きょうは", new Editor("s = \"").Type("kyouha").Commit(), "文字列の中は日本語");
        Assert.Equal("> きょうは", new Editor("> ").Type("kyouha").Commit(), "AI の入力の行 (> ) は日本語");
    }

    [Test]
    public static void ClosingQuote_CommitsAndReturnsToCode()
    {
        Assert.Equal("log(\"きょうは\"); nani", new Editor("log(\"").Type("kyouha\"); nani").Doc, "閉じの引用符で確定して、後ろはコード");
        Assert.Equal("a = \"\"", new Editor("a = \"").Type("\"").Doc, "空の文字列も、引用符のまま閉じる");
        Assert.Equal("x = 1 // きょうは", new Editor("x = ").Type("1 // kyouha").Commit(), "コードからコメントへ、打ち続けて入る");
    }

    [Test]
    public static void HashAndProseAndBlockStrings()
    {
        Assert.Equal("color: #fff; #kaigi", new Editor("color: ").Type("#fff; #kaigi").Doc, "# の直後の英字 (色・id) は英字のまま");
        Assert.Equal("x\n# きょうは", new Editor("x\n").Type("# kyouha").Commit(), "「# 」はコメント");
        Assert.Equal("- きょうはかいぎ", new Editor("- きょうは").Type("kaigi").Commit(), "文章の行 (日本語がある) は、続きも日本語");
        Assert.Equal("log(\"日本\", kazu", new Editor("log(\"日本\", ").Type("kazu").Doc, "引用符の中の日本語だけなら、コードの行");
        var mixed = new Editor("s = \"").Type("kyou'ha'");
        Assert.True(mixed.Session.IsComposing && mixed.Doc == "s = \"", "\" の中の ' では確定しない: " + mixed.Doc);
        Assert.Equal("x = #\"きょう\"#", new Editor("x = ").Type("#\"kyou\"#").Doc, "# の直後の引用符も打ったまま");
        Assert.Equal("\"\"\"\nきょうは\"\"\"\nkazu", new Editor("\"\"\"\n").Type("kyouha\"\"\"\nkazu").Doc, "複数行の文字列を閉じて、後ろはコード");
    }

    [Test]
    public static void KanaInput_QuoteKeysAreKana()
    {
        var e = new Editor("x = '", kana: true);
        e.Key('G', 'g');          // き
        e.Key('7', '\'', shift: true);   // ゃ
        Assert.Equal("x = 'きゃ", e.Commit(), "かな入力では、引用符のキーで閉じない");
    }

    [Test]
    public static void Unchanged_WhenOffOrUnknownOrNotACodeEditor()
    {
        foreach (var (name, editor) in new (string, Editor)[]
        {
            ("設定 OFF", new Editor("int x;\n", on: false)),
            ("ふつうのアプリ", new Editor("int x;\n", "com.apple.TextEdit")),
            ("ターミナル", new Editor("$ ", "com.apple.Terminal")),
            ("前の文字を返さないエディター", new Editor("int x;\n") { Unreadable = true }),
            ("空の書類", new Editor("")),
        })
        {
            var doc = editor.Doc;
            Assert.Equal(doc + "きょうは", editor.Type("kyouha").Commit(), name + " では今までどおり日本語");
        }
        Assert.True(!new Settings().CodeLineContext, "既定は OFF");
    }

    [Test]
    public static void KanaKeyAgain_MakesTheCodeLineJapanese_UntilTheCaretMoves()
    {
        var e = new Editor("let ");
        e.Session.PreferJapaneseLine();
        e.Type("kyouha\n");
        Assert.Equal("let きょうは", e.Doc, "もう一度かなキーを押すと、コードの行でも日本語");
        e.Type("\nkyouha\n");
        Assert.Equal("let きょうは\nきょうは", e.Doc, "改行しても続ける");
        foreach (var (name, move) in new (string, Action<Editor>)[]
        {
            ("矢印", x => x.Key(VirtualKeys.Left)), ("Ctrl の操作", x => x.Key('E', null, control: true)),
            ("クリック", x => x.Session.ForgetLastCommit()), ("アプリの切り替え", x => { x.Session.SetApp(VsCode); x.Session.Direct = false; }),
        })
        {
            var moved = new Editor("let ");
            moved.Session.PreferJapaneseLine();
            move(moved);
            moved.Type("kyou");
            Assert.True(moved.Doc.EndsWith("let kyou", StringComparison.Ordinal) && !moved.Session.IsComposing, $"{name}で移ると、コードの行は英字に戻る: {moved.Doc}");
        }

        var direct = new Editor("let ");
        direct.Session.Direct = true;
        direct.Session.PreferJapaneseLine();   // 英数 → かなキー 1 回
        direct.Session.Direct = false;
        Assert.Equal("let kyou", direct.Type("kyou").Doc, "英数から戻しただけなら、コードの行は英字のまま");
    }

    private static string Commit(this Editor e)
    {
        e.Key(VirtualKeys.Return, '\r');
        return e.Doc;
    }
}
