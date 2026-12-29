// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 164 (U15): 入力メニューの「学習を一時停止」が ON の間は、確定しても、変換の履歴・英語 / 日本語・英訳・登録提案・変換エンジンの
/// どれにも残さない。覚えてあることは今までどおり使い、OFF に戻せばまた覚える。どのテストも、止めないときに覚えること (前提) を先に確かめる。
/// </summary>
internal static class LearningPause164Tests
{
    private sealed class CountingConverter : IKanjiConverter, ILearningConverter
    {
        private readonly CompositionTests.FakeConverter _inner = new();
        private int _learned;
        public string? Convert(string hiragana) => _inner.Convert(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => _inner.ConvertClauses(hiragana, context);
        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses) => Interlocked.Increment(ref _learned);

        /// <summary>裏のスレッドの学習を待って、回数を返す (0 を期待するときも、遅れて届く分を少し待つ)。</summary>
        public int WaitLearned(int expected)
        {
            for (var i = 0; i < 200 && Volatile.Read(ref _learned) < expected; i++) Thread.Sleep(10);
            Thread.Sleep(50);
            return Volatile.Read(ref _learned);
        }
    }

    private sealed class Editor
    {
        public bool Paused { get; set; }
        public MeltypeSession Session { get; }
        public ConversionHistory History { get; } = new(null);
        public LanguageMemory Memory { get; } = new(null);
        public TranslationHistory Translations { get; } = new(null);
        public DictionarySuggestions Suggestions { get; } = new(null);
        public CountingConverter Converter { get; } = new();
        public string Doc { get; private set; } = "";
        public SessionResult? Last { get; private set; }

        public Editor(bool paused, bool ctrlKeys = false)
        {
            Paused = paused;
            var options = new CompositionOptions
            {
                History = History, Languages = Memory, TranslationHistory = Translations, Suggestions = Suggestions,
                DictionarySuggest = () => true, DictionarySuggestThreshold = () => 1,
                ToggleLastWordCtrlKeys = () => ctrlKeys, LearningPaused = () => Paused,
                MoreCandidates = reading => reading == "にほんご" ? ["日本語", "二本語", "日本後", "にほんご"] : [],
                Translations = TranslationDictionary.Parse("川\tn\triver,stream"),
                Predictions = reading => reading == "にほ" ? ["日本酒"] : [],
            };
            Session = new MeltypeSession(CompositionTests.Detector, Converter, options, () => new Settings());
        }

        public SessionResult Key(int vk, char? ch = null, bool control = false)
        {
            var result = Session.HandleKey(vk, ch, false, control, false, false, Session.IsComposing ? null : Doc);
            foreach (var edit in result.Commits) Doc = Doc[..^edit.DeleteBefore] + edit.Text;
            return Last = result;
        }

        public void Type(string text)
        {
            foreach (var c in text) Key(c == ' ' ? VirtualKeys.Space : char.ToUpperInvariant(c), c);
        }

        /// <summary>nihongo を変換し、2 番目の候補 (二本語) を選んで確定する。</summary>
        public void ChooseSecond()
        {
            Type("nihongo ");
            Key(VirtualKeys.Down);
            Key(VirtualKeys.Return);
            Assert.Equal("二本語", Doc[^3..], "前提: 選び直した候補で確定");
        }
    }

    [Test]
    public static void Paused_ChosenConversionIsNotRemembered_AnyStore()
    {
        foreach (var ctrlKeys in new[] { false, true })
        {
            var normal = new Editor(paused: false, ctrlKeys);
            normal.ChooseSecond();
            normal.Key(VirtualKeys.Left);   // 保留した変換エンジンへの学習も投入させる
            Assert.Equal("二本語", normal.History.Get("にほんご"), "前提: 止めなければ履歴に覚える");
            Assert.Equal(1, normal.Suggestions.Count, "前提: 止めなければ登録提案に数える");
            Assert.Equal(1, normal.Converter.WaitLearned(1), "前提: 止めなければ変換エンジンに学習させる");

            var paused = new Editor(paused: true, ctrlKeys);
            paused.ChooseSecond();
            paused.Key(VirtualKeys.Left);
            Assert.Equal(null, paused.History.Get("にほんご"), "止めている間は履歴に覚えない");
            Assert.Equal(0, paused.Suggestions.Count, "止めている間は登録提案に数えない");
            Assert.Equal(0, paused.Converter.WaitLearned(1), "止めている間は変換エンジンに学習させない");
        }
    }

    [Test]
    public static void Paused_LearnedWordIsStillUsed_ButNotTouchedOrForgotten()
    {
        var e = new Editor(paused: true);
        e.History.Remember("にほんご", "二本語");
        var before = e.History.Entries().Single(x => x.Reading == "にほんご");
        Thread.Sleep(30);
        e.Type("nihongo ");
        e.Key(VirtualKeys.Return);
        Assert.Equal("二本語", e.Doc, "覚えてある語は、止めている間も最初の候補に使う");
        var after = e.History.Entries().Single(x => x.Reading == "にほんご");
        Assert.Equal(before.Used, after.Used, "使った時刻も変えない (前提の時刻との差は、上の待ちで付けてある)");
    }

    /// <summary>候補の一覧から text を選んで確定する。</summary>
    private static void Choose(Editor e, string typed, string text)
    {
        e.Type(typed + " ");
        var view = e.Last!.View!;
        var index = view.Candidates.ToList().IndexOf(text);
        Assert.True(index >= 0, $"前提: 候補に {text}: " + string.Join(",", view.Candidates));
        for (var i = 0; i < index; i++) e.Key(VirtualKeys.Down);
        e.Key(VirtualKeys.Return);
        Assert.Equal(text, e.Doc, "前提: 選んだ候補で確定");
    }

    [Test]
    public static void Paused_ChoosingKanaDoesNotForgetTheLearnedWord()
    {
        static Editor Run(bool paused)
        {
            var e = new Editor(paused);
            e.History.Remember("にほんご", "二本語");
            Choose(e, "nihongo", "にほんご");
            return e;
        }
        Assert.Equal(null, Run(false).History.Get("にほんご"), "前提: 止めなければ、かなを選ぶと忘れる");
        Assert.Equal("二本語", Run(true).History.Get("にほんご"), "止めている間は、忘れもしない");
    }

    [Test]
    public static void Paused_TranslationIsNotRemembered()
    {
        foreach (var ctrlKeys in new[] { false, true })
        {
            var normal = new Editor(paused: false, ctrlKeys);
            Choose(normal, "kawa", "river");
            Assert.True(normal.Translations.Get("かわ").Count > 0, "前提: 止めなければ英訳の記録に残る");
            var paused = new Editor(paused: true, ctrlKeys);
            Choose(paused, "kawa", "river");
            Assert.Equal(0, paused.Translations.Get("かわ").Count, "止めている間は英訳の記録に残さない");
        }
    }

    [Test]
    public static void Paused_ForcedEnglishIsNotRemembered()
    {
        static Editor Run(bool paused)
        {
            var e = new Editor(paused);
            e.Type("nihongo");
            e.Key(VirtualKeys.F10);
            e.Key(VirtualKeys.Return);
            Assert.Equal("nihongo", e.Doc, "前提: F10 で英字にして確定");
            return e;
        }
        Assert.True(Run(false).Memory.Entries().Any(), "前提: 止めなければ英語として数える");
        Assert.True(!Run(true).Memory.Entries().Any(), "止めている間は英語 / 日本語の学習に残さない");
    }

    [Test]
    public static void Paused_ToggleAfterCommitIsNotRemembered_ButStillWorks()
    {
        static Editor Run(bool paused)
        {
            var e = new Editor(paused);
            e.Type("nihongo");
            e.Key(VirtualKeys.Return);
            e.Key(VirtualKeys.F10);   // 確定した直後の語を英字に直す
            Assert.Equal("nihongo", e.Doc, "確定した直後の F10 は、止めている間も効く");
            return e;
        }
        Assert.True(Run(false).Memory.Entries().Any(), "前提: 止めなければ覚える");
        Assert.True(!Run(true).Memory.Entries().Any(), "止めている間は覚えない");
    }

    [Test]
    public static void Paused_PredictionIsNotRemembered()
    {
        static Editor Run(bool paused)
        {
            var e = new Editor(paused);
            e.Type("niho");
            e.Key(VirtualKeys.Tab);
            e.Key(VirtualKeys.Return);
            Assert.Equal("日本酒", e.Doc, "前提: 予測候補で確定");
            return e;
        }
        Assert.True(Run(false).History.Entries().Any(), "前提: 止めなければ予測の履歴に覚える");
        Assert.True(!Run(true).History.Entries().Any(), "止めている間は予測の履歴に残さない");
    }

    [Test]
    public static void Resume_LearnsAgain()
    {
        var e = new Editor(paused: true);
        e.ChooseSecond();
        Assert.Equal(null, e.History.Get("にほんご"), "止めている間は覚えない");
        e.Paused = false;
        e.ChooseSecond();
        Assert.Equal("二本語", e.History.Get("にほんご"), "戻したら、次の確定から覚える");
    }

    /// <summary>製品と同じ作り方 (CreateDefault) のセッションが、入力メニューの切り替え (LearningPause.IsOn) を見る。上のテストは options を自分で渡すので、このつなぎは見ていない。</summary>
    [Test]
    public static void ProductSession_FollowsTheMenuFlag()
    {
        static int Run()
        {
            var converter = new CountingConverter();
            var session = MeltypeSession.CreateDefault(converter, null, null);
            foreach (var c in "nihongo") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
            session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
            var result = session.HandleKey(VirtualKeys.Return, '\r', false, false, false, false);
            Assert.True(result.Commits.Count > 0, "前提: 確定した");
            return converter.WaitLearned(1);
        }
        Assert.Equal(1, Run(), "前提: OFF なら変換エンジンに学習させる");
        try
        {
            LearningPause.IsOn = true;
            Assert.Equal(0, Run(), "ON なら学習させない");
        }
        finally { LearningPause.IsOn = false; }
        Assert.Equal(1, Run(), "OFF に戻すと、また学習させる");
    }

    [Test]
    public static void PauseFlag_StartsOff_AndIsNotASetting()
    {
        Assert.True(!LearningPause.IsOn, "起動したときは必ず OFF");
        Assert.True(!typeof(Settings).GetProperties().Any(p => p.Name.Contains("LearningPause", StringComparison.Ordinal)), "設定 (config.json) には残さない");
    }
}
