// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 112: 最初の入力欄 (MeltypeSession.CreateDefault) で読む同梱の重い辞書 (意味・英訳) を、IME の初期化 (meltype_init) の直後に
/// 裏のスレッドで先に読み始める (SessionWarmup)。結果を変えないこと・先読みと最初の入力欄が重なっても二重に読まず壊れないこと・
/// 先読みの例外で落ちないことを確かめる。
/// </summary>
internal static class SessionWarmup112Tests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    private static SessionResult Press(MeltypeSession session, char c) =>
        c == ' ' ? session.HandleKey(VirtualKeys.Space, null, false, false, false, false)
        : session.HandleKey(char.ToUpperInvariant(c), c, char.IsAsciiLetterUpper(c), false, false, false);

    /// <summary>決まった打鍵 (変換・次の候補・確定・取消) を打ち、1 キーごとの結果の JSON を並べる。</summary>
    private static List<string> Script(MeltypeSession session)
    {
        var json = new List<string>();
        foreach (var c in "kawa ") json.Add(Press(session, c).ToJson());
        json.Add(Press(session, ' ').ToJson());
        json.Add(session.HandleKey(VirtualKeys.Escape, null, false, false, false, false).ToJson());
        json.Add(session.HandleKey(VirtualKeys.Escape, null, false, false, false, false).ToJson());
        foreach (var c in "hashiwo ") json.Add(Press(session, c).ToJson());
        json.Add(session.HandleKey(VirtualKeys.Down, null, false, false, false, false).ToJson());
        json.Add(session.HandleKey(VirtualKeys.Return, null, false, false, false, false).ToJson());
        foreach (var c in "atsui ") json.Add(Press(session, c).ToJson());
        json.Add(session.HandleKey(VirtualKeys.Return, null, false, false, false, false).ToJson());
        return json;
    }

    private static MeltypeSession Session(MeaningDictionary meanings, TranslationDictionary translations) => new(
        CompositionTests.Detector,
        new CompositionTests.FakeConverter(),
        new CompositionOptions { Meanings = meanings, Translations = translations },
        () => new Settings());

    [Test]
    public static void Warmup_WarmedDictionariesGiveTheSameResultsAsAFreshLoad()
    {
        // 先読みした共有の辞書で作ったセッションと、先読みなし (最初の入力欄で読むのと同じく、同梱のファイルから今読んだもの) のセッションで、
        // 同じ打鍵の結果 (候補・意味・英訳・確定) が 1 キーごとに同じ。
        Assert.True(SessionWarmup.Start().Wait(Long), "先読みが終わる");
        var warmed = Script(Session(MeaningDictionary.Load(), TranslationDictionary.Load()));
        var fresh = Script(Session(
            MeaningDictionary.Parse(DictionarySource.ReadEmbedded("meanings.txt")),
            TranslationDictionary.Parse(DictionarySource.ReadEmbedded("translations.txt"))));
        Assert.Equal(fresh.Count, warmed.Count, "キーの数");
        for (var i = 0; i < fresh.Count; i++) Assert.Equal(fresh[i], warmed[i], $"{i} 番目のキーの結果");
        // 前提: 意味・英訳の辞書を本当に使った打鍵になっている (どちらも使わない打鍵なら、比べても意味がない)
        Assert.True(warmed.Any(j => j.Contains("\"meaning\":\"", StringComparison.Ordinal)), "前提: 意味が出る打鍵がある");
        Assert.True(warmed.Any(j => j.Contains("river", StringComparison.Ordinal)), "前提: 英訳 (川 → river) が出る打鍵がある");
    }

    [Test]
    public static void Warmup_RacingTheFirstSession_LoadsEachDictionaryOnce()
    {
        // 先読みを始めた直後に (読み終わりを待たずに) 最初の入力欄を作る。例外が出ず、共有の辞書を読み始めたのは各 1 回だけ。
        // (このテストだけを流すと本当に重なる。ほかのテストの後では読み終わっているが、1 回だけであることは変わらない)
        var started = SessionWarmup.Start();
        var again = SessionWarmup.Run(SessionWarmup.DefaultLoads);
        var session = MeltypeSession.CreateDefault(new CompositionTests.FakeConverter(), null, null);
        Assert.True(started.Wait(Long) && again.Wait(Long), "先読みが終わる");
        Assert.Equal(TaskStatus.RanToCompletion, started.Status, "先読みは失敗の状態にならない");
        Assert.Equal(TaskStatus.RanToCompletion, again.Status, "2 つ目の先読みも失敗の状態にならない");
        Assert.Equal(1, MeaningDictionary.SharedLoadCount, "意味の辞書を読み始めた回数");
        Assert.Equal(1, TranslationDictionary.SharedLoadCount, "英訳の辞書を読み始めた回数");
        // 作った入力欄は、先読みした辞書で意味を出す (設定「候補の意味を出す」が ON のとき。テストの保存場所の設定に従う)
        SessionResult? last = null;
        foreach (var c in "kawa ") last = Press(session, c);
        Assert.True(last?.View?.Converting == true, "前提: 変換中");
        if (SharedSettings.Shared.Current.ShowCandidateMeanings) Assert.True(last!.View!.Meaning is { Length: > 0 }, "川 の意味が出る");
    }

    [Test]
    public static void SharedLoad_FirstUseFromTwoThreads_LoadsOnceAndTheLaterCallerWaits()
    {
        // 先読み (裏のスレッド) が読み始めて、読み終わる前に最初の入力欄 (別のスレッド) が同じ辞書を求める形を、止め具 (gate) で作る。
        using var gate = new ManualResetEventSlim(false);
        var loads = 0;
        var shared = new SharedLoad<object>(() =>
        {
            Interlocked.Increment(ref loads);
            gate.Wait(Long);
            return new object();
        });
        var warmup = SessionWarmup.Run([("テストの辞書", () => _ = shared.Value)]);
        Assert.True(SpinWait.SpinUntil(() => shared.LoadCount == 1, Long), "前提: 先読みが読み始めた");
        var late = Task.Run(() => shared.Value);
        Assert.True(!late.Wait(TimeSpan.FromMilliseconds(200)), "後から来た側は、先読みの読み終わりを待つ (別には読み始めない)");
        Assert.Equal(1, shared.LoadCount, "後から来た側は読み始めない");
        gate.Set();
        Assert.True(late.Wait(Long) && warmup.Wait(Long), "両方が終わる");
        Assert.Equal(1, Volatile.Read(ref loads), "読んだのは 1 回だけ");
        Assert.True(ReferenceEquals(late.Result, shared.Value), "後から来た側も、先読みが読んだものを受け取る");

        // 対照: 同じ手順で、同時なら両方が読む Lazy (PublicationOnly) だと 2 回読む。上の数え方が二重の読み込みを捕まえられることを示す。
        using var controlGate = new ManualResetEventSlim(false);
        var controlLoads = 0;
        var control = new Lazy<object>(() =>
        {
            Interlocked.Increment(ref controlLoads);
            controlGate.Wait(Long);
            return new object();
        }, LazyThreadSafetyMode.PublicationOnly);
        var first = Task.Run(() => control.Value);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref controlLoads) == 1, Long), "対照の前提: 1 つ目が読み始めた");
        var second = Task.Run(() => control.Value);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref controlLoads) == 2, Long), "対照: PublicationOnly なら 2 つ目も読み始める");
        controlGate.Set();
        Assert.True(first.Wait(Long) && second.Wait(Long), "対照の両方が終わる");
    }

    [Test]
    public static void Warmup_ExceptionIsOnlyLogged_AndTheRestStillLoads()
    {
        // 先読みの 1 つが例外を投げても、先読みは失敗の状態にならず (裏のスレッドの例外で IME を落とさない)、残りは読み、ログに残る。
        var ran = false;
        var warmup = SessionWarmup.Run(
        [
            ("壊れたテストの辞書", () => throw new InvalidOperationException("テストの読み込みの失敗")),
            ("次のテストの辞書", () => ran = true),
        ]);
        Assert.True(warmup.Wait(Long), "先読みが終わる");
        Assert.Equal(TaskStatus.RanToCompletion, warmup.Status, "失敗の状態にならない");
        Assert.True(ran, "失敗した辞書の後ろも読む");
        Assert.True(Diagnostics.Log.Snapshot().Any(e => e.Level == Diagnostics.LogLevel.Warn
            && e.Message.Contains("壊れたテストの辞書", StringComparison.Ordinal) && e.Message.Contains("テストの読み込みの失敗", StringComparison.Ordinal)),
            "失敗はログ (Warn) に残る");
    }

    [Test]
    public static void Warmup_StartTwice_ReturnsTheSameWarmup()
    {
        // meltype_init が 2 回呼ばれても (Swift の初期化のやり直し)、先読みは 1 回だけ。
        var first = SessionWarmup.Start();
        Assert.True(ReferenceEquals(first, SessionWarmup.Start()), "2 回目は 1 回目と同じ先読みを返す");
        Assert.True(first.Wait(Long), "先読みが終わる");
        Assert.Equal(1, MeaningDictionary.SharedLoadCount, "意味の辞書を読み始めた回数");
        Assert.Equal(1, TranslationDictionary.SharedLoadCount, "英訳の辞書を読み始めた回数");
    }

    [Test]
    public static void Exports_InitStartsTheWarmup_AndCreateDoesNotWaitForIt()
    {
        // Mac (meltype_init) と Linux (meltype_init_mozc) の初期化が先読みを始める。meltype_create は先読みに触らない
        // (重なったときの待ちは共有の辞書の Lazy が受け持つ。Wait などで待つと、先読みが無いときより待ちが増えうる)。
        if (ExportsGuardTests.ReadExports() is not { } source) return;
        var entries = ExportsGuardTests.ParseEntries(source);
        foreach (var name in new[] { "meltype_init", "meltype_init_mozc" })
        {
            var entry = entries.Single(e => e.Name == name);
            Assert.True(entry.Body.Contains("SessionWarmup.Start();", StringComparison.Ordinal), $"{name} が先読みを始める: {entry.Body}");
        }
        var create = entries.Single(e => e.Name == "meltype_create");
        Assert.True(!create.Body.Contains("SessionWarmup", StringComparison.Ordinal), "meltype_create は先読みに触らない: " + create.Body);
    }
}
