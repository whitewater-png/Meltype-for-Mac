// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;

namespace Meltype.Tests;

/// <summary>要件 166: 学習データの保存をまとめても、失わない・消したものが戻らない・読む側を待たせない。</summary>
internal static class DeferredSave166Tests
{
    private static void InFolder(Action<string> body)
    {
        var folder = Directory.CreateTempSubdirectory("meltype-save166-").FullName;
        try { body(folder); }
        finally { Directory.Delete(folder, true); }
    }

    private static bool WaitFor(Func<bool> done, int milliseconds)
    {
        var end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            if (done()) return true;
            Thread.Sleep(10);
        }
        return done();
    }

    private static void Learn(ConversionHistory history, DictionarySuggestions suggestions, TranslationHistory translations, int i)
    {
        history.Remember("はし" + (char)('あ' + i), "箸" + i);
        suggestions.Record("はし" + (char)('あ' + i), "箸" + i, 3);
        translations.Remember("はし" + (char)('あ' + i), "word" + i);
    }

    [Test]
    public static void Learning_IsNotWrittenInTheCommit_ButIsWrittenOnceAfterTheDelay()
    {
        InFolder(folder =>
        {
            string c = Path.Combine(folder, "c.json"), s = Path.Combine(folder, "s.json"), t = Path.Combine(folder, "t.json");
            var history = new ConversionHistory(c, 300);
            var suggestions = new DictionarySuggestions(s, 300);
            var translations = new TranslationHistory(t, 300);
            for (var i = 0; i < 20; i++) Learn(history, suggestions, translations, i);
            Assert.True(!File.Exists(c) && !File.Exists(s) && !File.Exists(t), "確定の中では書かない");
            Assert.Equal("箸19", history.Get("はし" + (char)('あ' + 19)), "書く前から効く");
            Assert.True(WaitFor(() => File.Exists(c) && File.Exists(s) && File.Exists(t), 5000), "少し待つと書かれる");
            Assert.Equal(20, new ConversionHistory(c).Count);
            Assert.Equal(20, new DictionarySuggestions(s).Count);
            Assert.Equal(1, new TranslationHistory(t).Get("はし" + (char)('あ' + 19)).Count);
        });
    }

    [Test]
    public static void ConstantLearning_IsStillWrittenWithinTheLimit()
    {
        InFolder(folder =>
        {
            var path = Path.Combine(folder, "x.json");
            var gate = new object();
            var value = 0;
            var save = new DeferredSave(path, gate, () => value.ToString(System.Globalization.CultureInfo.InvariantCulture), "失敗") { DelayMs = 300, LimitMs = 1000 };
            var start = Environment.TickCount64;
            // まとめる時間より短い間隔で変わり続けても、最初の変更から上限の時間までに 1 回は書く
            while (!File.Exists(path) && Environment.TickCount64 - start < 10_000)
            {
                lock (gate) { value++; save.Mark(); }
                save.Schedule();
                Thread.Sleep(50);
            }
            var took = Environment.TickCount64 - start;
            Assert.True(File.Exists(path) && took >= 700 && took <= 5000, $"上限までに書く ({took} ms)");
        });
    }

    [Test]
    public static void Flush_WritesEverythingShared()
    {
        InFolder(folder =>
        {
            string c = Path.Combine(folder, "c.json"), s = Path.Combine(folder, "s.json"), t = Path.Combine(folder, "t.json");
            Learn(ConversionHistory.Shared(c), DictionarySuggestions.Shared(s), TranslationHistory.Shared(t), 0);
            Assert.True(!File.Exists(c) && !File.Exists(s) && !File.Exists(t), "前提: 共有のものは、まとめている");
            LearningData.Flush();
            Assert.Equal("箸0", new ConversionHistory(c).Get("はしあ"));
            Assert.Equal(1, new DictionarySuggestions(s).Count);
            Assert.Equal(1, new TranslationHistory(t).Get("はしあ").Count);
            var stamp = File.GetLastWriteTimeUtc(c);
            LearningData.Flush();
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(c), "書くものが無ければ触らない");
        });
    }

    [Test]
    public static void ExplicitRemoval_IsWrittenAtOnce_AndPendingLearningDoesNotBringItBack()
    {
        InFolder(folder =>
        {
            var path = Path.Combine(folder, "c.json");
            var history = new ConversionHistory(path, 300);
            history.Remember("はし", "箸");
            history.Remember("かみ", "紙");
            Assert.True(history.ForgetPair("はし", "箸"), "消した");
            Assert.True(new ConversionHistory(path).Get("はし") is null, "消す操作は、待たずにファイルに書く");
            Assert.Equal("紙", new ConversionHistory(path).Get("かみ"), "まとめていた分も一緒に書く");
            Assert.Equal(null, After(() => history.ForgetText("紙")).Get("かみ"), "語で消す (予測の Delete) のも、待たずに書く");
            history.Remember("はし", "橋");
            history.Flush();
            Assert.Equal("橋", new ConversionHistory(path).Get("はし"), "前提: ファイルにある");
            Assert.Equal(null, After(() => history.Forget("はし")).Get("はし"), "読みで消すのも、待たずに書く");
            history.Remember("はし", "橋");
            history.TryClear();
            Assert.Equal(0, new ConversionHistory(path).Count, "すべて消す操作も、待たずに書く");
            ConversionHistory After(Action remove) { remove(); return new ConversionHistory(path); }
            Thread.Sleep(700);
            Assert.Equal(0, new ConversionHistory(path).Count, "あとから、まとめていた保存が消したものを戻さない");

            var file = Path.Combine(folder, "s.json");
            var suggestions = new DictionarySuggestions(file, 300);
            suggestions.Record("きごう", "記号", 1);
            suggestions.Reject("きごう", "記号");
            Assert.Equal(0, new DictionarySuggestions(file).Pending(1).Count, "「登録しない」も、待たずに書く");
            suggestions.Record("こうほ", "候補", 1);
            suggestions.Flush();
            Assert.Equal(1, new DictionarySuggestions(file).Pending(1).Count, "前提: ファイルにある");
            suggestions.Remove("こうほ", "候補");
            Assert.Equal(0, new DictionarySuggestions(file).Pending(1).Count, "登録した組を外すのも、待たずに書く");
            suggestions.TryClear();
            Thread.Sleep(700);
            Assert.Equal(0, new DictionarySuggestions(file).Count, "消去のあと、戻らない");
        });
    }

    [Test]
    public static void Undo_BeforeTheSave_LeavesNothingInTheFile()
    {
        InFolder(folder =>
        {
            var path = Path.Combine(folder, "c.json");
            var history = new ConversionHistory(path, 200);
            var undo = history.RememberUndoable("はし", "箸")!;
            history.Undo(undo);
            history.Flush();
            Assert.Equal(0, new ConversionHistory(path).Count, "取り消した語はファイルに残らない");
            // 保存されたあとの取り消し (確定 → 2 秒後に保存 → Ctrl+Z) も、ファイルから消える
            var saved = history.RememberUndoable("はし", "箸")!;
            history.Flush();
            Assert.Equal(1, new ConversionHistory(path).Count, "前提: 保存された");
            history.Undo(saved);
            history.Flush();
            Assert.Equal(0, new ConversionHistory(path).Count, "保存されたあとに取り消した語も残らない");
            var words = Path.Combine(folder, "t.json");
            var translations = new TranslationHistory(words, 60_000);
            var back = translations.RememberUndoable("すし", "sushi");
            translations.Flush();
            back();
            translations.Flush();
            Assert.Equal(0, new TranslationHistory(words).Get("すし").Count, "英訳も同じ");
        });
    }

    [Test]
    public static void FailedSave_IsReported_AndRetriedWithTheNextChange()
    {
        InFolder(folder =>
        {
            // 保存先をフォルダーにして、必ず失敗させる (権限に頼らないので root でも同じ)
            var path = Path.Combine(folder, "c.json");
            var history = new ConversionHistory(path, 60_000);
            history.Remember("はし", "箸");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "x"), "");
            Assert.True(!history.TryClear(), "書けなかった消去は、成功と答えない");
            Directory.Delete(path, true);
            history.Flush();
            Assert.True(File.Exists(path) && new ConversionHistory(path).Count == 0, "書けるようになったら、次に入力欄を離れるときなどに書き直す");
            history.Remember("かみ", "紙");
            history.Flush();
            Assert.Equal("紙", new ConversionHistory(path).Get("かみ"), "そのあとの学習も書く");
        });
    }

    [Test]
    public static void ReadersAreNotBlockedByTheFileWrite()
    {
        InFolder(folder =>
        {
            var gate = new object();
            var readable = false;
            var save = new DeferredSave(Path.Combine(folder, "x.json"), gate, () => "{}", "失敗")
            {
                // 書いている途中に、別のスレッド (キーの処理) が内容のロックを取れるか
                BeforeWrite = () => readable = Task.Run(() =>
                {
                    if (!Monitor.TryEnter(gate, 2000)) return false;
                    Monitor.Exit(gate);
                    return true;
                }).Result,
            };
            lock (gate) save.Mark();
            Assert.True(save.Flush() && readable, "書いている間も、内容を読める");
        });
    }

    [Test]
    public static void DeletedFolder_IsNotRecreatedByAPendingSave()
    {
        InFolder(folder =>
        {
            var data = Path.Combine(folder, "data");
            Directory.CreateDirectory(data);
            var history = new ConversionHistory(Path.Combine(data, "c.json"), 200);
            history.Remember("はし", "箸");
            Directory.Delete(data, true);
            Thread.Sleep(800);
            Assert.True(!Directory.Exists(data), "データを消したあとに、まとめていた保存が作り直さない");
        });
    }

    [Test]
    public static void ManyThreads_DoNotDeadlock_AndTheLastStateIsSaved()
    {
        InFolder(folder =>
        {
            var path = Path.Combine(folder, "c.json");
            var history = new ConversionHistory(path, 1);
            var tasks = Enumerable.Range(0, 8).Select(n => Task.Run(() =>
            {
                for (var i = 0; i < 60; i++)
                {
                    history.Remember("は" + (char)('あ' + n) + (char)('あ' + i % 40), "語" + i);
                    history.Get("はし");
                    history.Touch("は" + (char)('あ' + n) + "あ", "語0");
                    if (i % 20 == 0) history.Flush();
                    if (i % 25 == 0) history.Forget("は" + (char)('あ' + n) + "い");
                }
            })).ToArray();
            Assert.True(Task.WaitAll(tasks, 60_000), "固まらない");
            history.Flush();
            var saved = new ConversionHistory(path);
            Assert.Equal(string.Join(",", history.Entries().Select(e => e.Reading + e.Text).Order()), string.Join(",", saved.Entries().Select(e => e.Reading + e.Text).Order()), "最後の内容がファイルにある");
        });
    }
}
