// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 073: 確定した直後 (3 秒以内) の Ctrl+Z (設定 ToggleLastWordCtrlKeys が ON のときだけ) で、確定した語を消し、その確定の学習
/// (履歴・日英・英訳・変換エンジン) を残さない。入力欄は文字列 (Doc) で代え、本体が返した edit をそのまま当てる (LastWordToggleTests と同じ)。
/// </summary>
internal static class UndoLearningTests
{
    /// <summary>覚えさせた文節を数える変換エンジン。</summary>
    private sealed class CountingConverter : IKanjiConverter, ILearningConverter
    {
        private readonly CompositionTests.FakeConverter _inner = new();
        public List<string> Learned { get; } = [];
        public string? Convert(string hiragana) => _inner.Convert(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => _inner.ConvertClauses(hiragana, context);

        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses)
        {
            lock (Learned) Learned.Add(string.Join("|", clauses.Select(c => $"{c.Reading}={c.Text}")));
        }

        /// <summary>裏のスレッドの学習が終わるまで待って、回数を返す。</summary>
        public int WaitLearned(int expected)
        {
            for (var i = 0; i < 200; i++)
            {
                lock (Learned) if (Learned.Count >= expected) break;
                Thread.Sleep(10);
            }
            Thread.Sleep(30);
            lock (Learned) return Learned.Count;
        }
    }

    private sealed class Editor
    {
        public MeltypeSession Session { get; }
        public ConversionHistory History { get; } = new(null);
        public LanguageMemory Memory { get; } = new(null);
        public TranslationHistory Translations { get; } = new(null);
        public CountingConverter Converter { get; } = new();
        public string Doc { get; set; } = "";
        public SessionResult? Last { get; private set; }

        public Editor(bool ctrlKeys = true, bool continueAfterConversion = false)
        {
            var options = new CompositionOptions
            {
                History = History, Languages = Memory, TranslationHistory = Translations,
                ToggleLastWordCtrlKeys = () => ctrlKeys, ContinueAfterConversion = () => continueAfterConversion,
                MoreCandidates = reading => reading == "にほんご" ? ["日本語", "二本語", "日本後"] : [],
            };
            Session = new MeltypeSession(CompositionTests.Detector, Converter, options, () => new Settings());
        }

        /// <summary>Swift と同じく、変換中でなければキャレットの前の文字 (最大 20 文字) を渡す。null なら「読めないアプリ」。</summary>
        public bool Unreadable { get; set; }
        private string? Before => Session.IsComposing || Unreadable ? null : Doc.Length > 20 ? Doc[^20..] : Doc;

        private SessionResult Apply(SessionResult result)
        {
            foreach (var edit in result.Commits)
            {
                if (edit.DeleteBefore > 0)
                {
                    Assert.True(Doc.Length >= edit.DeleteBefore && (edit.Original is null || Doc.EndsWith(edit.Original, StringComparison.Ordinal)), $"消す文字が入力欄と違う: Doc={Doc} edit={edit}");
                    Doc = Doc[..^edit.DeleteBefore];
                }
                Doc += edit.Text;
            }
            return Last = result;
        }

        /// <summary>1 回のキー操作。実際の Swift と同じく、押下のあとに離しも送る (Session.HandleKey が押下と離しを Feed する)。</summary>
        public SessionResult Key(int vk, char? ch = null, bool shift = false, bool control = false) =>
            Apply(Session.HandleKey(vk, ch, shift, control, false, false, Before));

        public void Type(string text)
        {
            foreach (var c in text)
            {
                if (c == '\n') Key(VirtualKeys.Return);
                else if (c == ' ') Key(VirtualKeys.Space);
                else Key(char.IsAsciiLetter(c) ? char.ToUpperInvariant(c) : c, c, char.IsAsciiLetterUpper(c));
            }
        }

        public SessionResult CtrlZ() => Key(0x5A, null, control: true);
        public void Pending() => Apply(Session.CommitPending());
    }

    /// <summary>nihongo を Space で変換し、↓ で 2 番目の候補 (二本語) を選んで Enter で確定する。選び直したので履歴に覚える。</summary>
    private static void ConvertAndChooseSecond(Editor e)
    {
        e.Type("nihongo ");
        Assert.True(e.Session.IsComposing, "前提: 変換中");
        e.Key(VirtualKeys.Down);
        e.Key(VirtualKeys.Return);
        Assert.Equal("二本語", e.Doc, "前提: 選び直した候補で確定");
        Assert.Equal("二本語", e.History.Get("にほんご"), "前提: 履歴に覚えた");
    }

    [Test]
    public static void CtrlZ_AfterEnter_RemovesWordAndLearning_AfterKeyDownAndUp()
    {
        var e = new Editor();
        ConvertAndChooseSecond(e);   // Enter は押下と離しの両方が Session に入る
        var result = e.CtrlZ();
        Assert.True(result.Consumed && result.Toggle, "取り消せるので Ctrl+Z は使う");
        Assert.Equal("", e.Doc, "確定した語を消す");
        Assert.Equal(null, e.History.Get("にほんご"), "履歴は確定前 (無い) に戻る");
        Assert.Equal(0, e.Converter.WaitLearned(1), "変換エンジンへの学習は投入されない (保留を捨てた)");
    }

    [Test]
    public static void CtrlZ_RestoresThePreviousHistoryEntry_NotJustDeletes()
    {
        var e = new Editor();
        e.History.Remember("にほんご", "日本後");
        e.History.Remember("にほんご", "日本後");   // 回数 2
        var before = e.History.Entries().Single(x => x.Reading == "にほんご");
        e.Type("nihongo ");
        e.Key(VirtualKeys.Down);   // 先頭は 日本後。↓ で次の候補に選び直す
        e.Key(VirtualKeys.Return);
        Assert.True(e.History.Get("にほんご") != "日本後", "前提: 選び直して上書きした");
        e.CtrlZ();
        Assert.Equal("日本後", e.History.Get("にほんご"), "前の語に戻る (消えない)");
        Assert.Equal(before.Used, e.History.Entries().Single(x => x.Reading == "にほんご").Used, "使った時刻も前の項目のまま");
    }

    [Test]
    public static void CtrlZ_DoesNothing_WhenSettingIsOff_AndLearningIsImmediate()
    {
        var e = new Editor(ctrlKeys: false);
        ConvertAndChooseSecond(e);
        Assert.Equal(1, e.Converter.WaitLearned(1), "設定 OFF は今までどおり確定のたびに投入する (保留しない)");
        var result = e.CtrlZ();
        Assert.True(!result.Consumed, "設定 OFF の Ctrl+Z はアプリに渡る");
        Assert.Equal("二本語", e.Doc, "文字は消えない");
        Assert.Equal("二本語", e.History.Get("にほんご"), "学習は残る");
    }

    [Test]
    public static void CtrlZ_DoesNothing_WhenCaretTextIsUnreadable_OrDiffers_OrTooLate()
    {
        var unreadable = new Editor();
        ConvertAndChooseSecond(unreadable);
        unreadable.Unreadable = true;
        Assert.True(!unreadable.CtrlZ().Consumed, "読めないアプリでは素通し");
        Assert.Equal("二本語", unreadable.History.Get("にほんご"), "学習は残る");

        var differs = new Editor();
        ConvertAndChooseSecond(differs);
        differs.Doc += "x";   // キャレット前の末尾が確定した文字列と違う
        Assert.True(!differs.CtrlZ().Consumed, "末尾が違えば素通し");
        Assert.Equal("二本語", differs.History.Get("にほんご"), "学習は残る");
    }

    [Test]
    public static void NoUndo_AfterNextKey_AndEngineLearningIsFlushedByThatKey()
    {
        var e = new Editor();
        ConvertAndChooseSecond(e);
        Assert.Equal(0, e.Converter.WaitLearned(1), "保留中は投入されない (Enter の押下・離しでは投入しない)");
        e.Key(VirtualKeys.Left);   // 次のキー押下 (アプリに渡る矢印) で確定済みになる
        Assert.Equal(1, e.Converter.WaitLearned(1), "次のキー押下で、保留した学習が投入される");
        var result = e.CtrlZ();
        Assert.True(!result.Consumed, "確定の記録が次のキーで変わっているので取り消さない (アプリに渡る)");
        Assert.Equal("二本語", e.Doc, "文字は消えない");
        Assert.Equal("二本語", e.History.Get("にほんご"), "学習は残る");
    }

    [Test]
    public static void Flush_IgnoresModifierOnlyKeys_ButMouseAndPendingFlush()
    {
        var e = new Editor();
        ConvertAndChooseSecond(e);
        e.Session.HandleKey(VirtualKeys.LControl, null, false, false, false, false, e.Doc);   // 修飾キーのみ
        Assert.Equal(0, e.Converter.WaitLearned(1), "修飾キーの押下では投入しない");
        e.Session.ForgetLastCommit();   // マウス押下 (Swift が呼ぶ)
        Assert.Equal(1, e.Converter.WaitLearned(1), "マウス押下で投入される");
    }

    [Test]
    public static void CommitPending_FlushesImmediately_ImplicitCommitIsNotUndoable()
    {
        var e = new Editor();
        e.Type("nihongo ");
        e.Key(VirtualKeys.Down);
        e.Pending();   // フォーカス移動などの暗黙の確定。変換中でも Learn は走る
        Assert.Equal(1, e.Converter.WaitLearned(1), "暗黙の確定の学習はその場で投入される");
        Assert.True(!e.CtrlZ().Consumed, "暗黙の確定は Ctrl+Z で取り消さない");
    }

    [Test]
    public static void CtrlZ_UndoesLanguageLearning_FromLearnLanguage()
    {
        // sushi を F10 で英字にして確定 → Ctrl+Z: 日英の学習 (LearnLanguage) も戻る
        var e = new Editor();
        e.Type("sushi");
        e.Key(VirtualKeys.F10);
        e.Key(VirtualKeys.Return);
        var learned = e.Memory.Get("sushi");
        Assert.True(learned == true, "前提: F10 で英字にして確定すると英語として覚える");
        Assert.True(e.CtrlZ().Consumed, "取り消せる");
        Assert.Equal(null, e.Memory.Get("sushi"), "日英の学習は確定前 (無い) に戻る");
    }

    [Test]
    public static void CtrlZ_IsNotHandled_WhileComposing()
    {
        var e = new Editor();
        e.Type("nihongo");
        Assert.True(e.Session.IsComposing, "前提: 入力中");
        var result = e.CtrlZ();
        Assert.True(!result.Toggle, "入力中の Ctrl+Z は取り消しの対象ではない (今までの動き: 確定してアプリへ)");
        Assert.Equal(null, e.History.Get("にほんご"), "履歴は変わらない");
    }

    [Test]
    public static void CtrlZ_UndoesOnlyTheLastConfirmation_EarlierOneIsLearned()
    {
        var e = new Editor();
        ConvertAndChooseSecond(e);   // 1 回目の確定
        e.Type("nihongo ");
        e.Key(VirtualKeys.Down);
        e.Key(VirtualKeys.Return);   // 2 回目の確定。この押下で 1 回目の保留が投入される
        Assert.Equal(1, e.Converter.WaitLearned(1), "1 回目の学習は、2 回目の確定の押下で確定済みになった");
        Assert.True(e.CtrlZ().Consumed, "最後の確定は取り消せる");
        Assert.Equal("二本語", e.Doc, "最後の確定の語だけ消える");
        Assert.Equal(1, e.Converter.WaitLearned(2), "2 回目の学習は投入されない");
    }

    [Test]
    public static void CtrlZ_ThenOtherKeys_NeverLearnsTheDiscardedEngineLearning()
    {
        var e = new Editor();
        ConvertAndChooseSecond(e);
        Assert.True(e.CtrlZ().Consumed, "前提: 取り消せた");
        e.Key(VirtualKeys.Left);   // アプリに渡る矢印
        e.Key(VirtualKeys.Left);
        e.Session.ForgetLastCommit();
        Assert.Equal(0, e.Converter.WaitLearned(1), "捨てた学習が、あとのキー・マウスで投入されない");
    }

    [Test]
    public static void KeyUp_DoesNotFlushPendingEngineLearning()
    {
        // Controller を直接使う。↓ の部分確定 (TokMode) は変換中のまま (ゲートが閉じたまま) 1 文節を確定するので、↓ の「離し」が確定のあとに HandleKey へ届く。
        // その離しでは投入しない (押下だけで投入する)。Enter 単独の離しはゲートが開いていて HandleKey に届かない
        var converter = new CountingConverter();
        var k = new CompositionTests.Keyboard(converter: converter) { CtrlKeys = true, TokMode = true };
        k.Type("tanniwotoru ");
        Assert.True(k.Host.View?.Converting == true, "前提: 変換中");
        k.Press(VirtualKeys.Down);   // 押下 → 1 文節を部分確定 (保留) → 離し
        Assert.True(k.Controller.IsComposing, "前提: 部分確定のあとも入力中 (ゲートは閉じたまま)");
        Assert.Equal(0, converter.WaitLearned(1), "押下と離しのあとも、保留のまま");
        k.Press(VirtualKeys.Return);   // 次の押下: 前の保留を投入し、残りの確定が新しく保留になる
        Assert.Equal(1, converter.WaitLearned(1), "次のキー押下で、前の確定の保留だけが投入される");
    }

    [Test]
    public static void History_UndoOnlyWhenEntryIsStillTheOneWritten()
    {
        var h = new ConversionHistory(null);
        var first = h.RememberUndoable("あい", "愛")!;
        var second = h.RememberUndoable("あい", "藍")!;
        h.Undo(first);   // すでに別の学習に変わっているので何もしない
        Assert.Equal("藍", h.Get("あい"), "後の学習を消さない");
        h.Undo(second);
        Assert.Equal("愛", h.Get("あい"), "後の学習だけ戻す");
    }

    [Test]
    public static void TranslationHistory_UndoRestoresCount()
    {
        var t = new TranslationHistory(null);
        t.Remember("すし", "sushi");
        var undo = t.RememberUndoable("すし", "sushi");
        Assert.Equal(2, t.Get("すし").Single().Count, "前提: 2 回");
        undo();
        Assert.Equal(1, t.Get("すし").Single().Count, "1 回分だけ戻る");
        t.RememberUndoable("すし", "ramen")();
        Assert.Equal(1, t.Get("すし").Count(w => w.Word == "sushi"), "別の語の取り消しで、ほかを消さない");
    }
}
