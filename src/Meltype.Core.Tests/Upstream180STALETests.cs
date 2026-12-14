// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 087: 同じ入力欄で前に英語を確定した後、文書の先頭・行頭など英文の続きでない所で数字だけ + Space を打っても、変換に入る。
/// 英文の途中 (I have 2 ) は今までどおり空白で確定。文書: docs/requirements/087-digit-space-stale-english.md
/// </summary>
internal static class Upstream180STALETests
{
    // 自分の確定を信じる時間 (OwnCommitTrustMs = 1.5 秒) を過ぎるまで待つ時間
    private const int PastTrustMs = 1700;

    /// <summary>前の確定 (commit: none / E (英語 + Enter) / ES (英語 + Space) / J (日本語 + Enter)) をしてから、caret の前が before の状態で keys + Space を打つ。変換に入れば true。</summary>
    private static List<(string Case, bool Converted)> Run(IEnumerable<(string Commit, string? Before, string Keys)> cases, bool waitPastTrust)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var prepared = new List<(string Case, CompositionTests.Keyboard K, string Keys)>();
            foreach (var (commit, before, keys) in cases)
            {
                var k = new CompositionTests.Keyboard(live: true) { ZSymbolConversion = false, FullWidthSymbols = false };
                switch (commit)
                {
                    case "E": k.Type("hello\n"); break;
                    case "ES": k.Type("hello "); break;
                    case "J": k.Type("kyou\n"); break;
                }
                if (before == "<nil>") k.Host.NilBefore = true; else k.Host.PrecedingText = before;
                prepared.Add(($"commit={commit} before={Show(before)} keys={keys}", k, keys));
            }
            if (waitPastTrust) Thread.Sleep(PastTrustMs);
            var result = new List<(string, bool)>();
            foreach (var (name, k, keys) in prepared)
            {
                k.Type(keys + " ");
                result.Add((name, k.Host.View?.Converting == true));
            }
            return result;
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static string Show(string? s) => s is null || s == "<nil>" ? "null" : "\"" + s.Replace("\n", "\\n") + "\"";

    private static void Expect(string commit, string? before, bool converts, bool waitPastTrust = true, string[]? keys = null)
    {
        var cases = (keys ?? ["1", "12", "100"]).Select(k => (commit, before, k)).ToList();
        foreach (var (name, converted) in Run(cases, waitPastTrust))
            Assert.True(converted == converts, $"{name} wait={waitPastTrust}: {(converted ? "変換に入った" : "空白で確定した")} (期待: {(converts ? "変換" : "空白")})");
    }

    [Test]
    public static void Req087_StaleEnglishCommit_DoesNotBlockConversion_AtDocumentStart()
    {
        // 前に英語を確定した → 新しい書類 (前の文字が空文字) / 日本語の後ろ / 行頭
        Expect("E", "", converts: true);
        Expect("ES", "", converts: true);
        Expect("E", "今日は", converts: true);
        Expect("ES", "今日は", converts: true);
        Expect("E", "\n", converts: true);
    }

    [Test]
    public static void Req087_LineStart_AfterEnglishLine_Converts()
    {
        // 前の行が英語で終わっていても、行頭の数字 + Space は英文の続きではない
        Expect("none", "Hello world\n", converts: true);
        Expect("E", "I have a pen\n", converts: true);
        Expect("none", "I have a pen\n  ", converts: true);
        Expect("none", "I have a pen\r\n", converts: true);
        Expect("none", "今日は\n", converts: true);
    }

    [Test]
    public static void Req087_MidSentenceEnglish_StaysSpace()
    {
        foreach (var commit in new[] { "none", "E", "ES", "J" })
        {
            Expect(commit, "I have ", converts: false);
            Expect(commit, "version ", converts: false);
            Expect(commit, "Hello world ", converts: false);
        }
    }

    [Test]
    public static void Req087_OwnEnglishCommit_JustNow_StillStaysSpace()
    {
        // 確定の直後 (1.5 秒以内) は自分の記録を信じる: hello + Space の直後の 1 Space は英文の続き (今までどおり)
        Expect("ES", "hello ", converts: false, waitPastTrust: false);
        Expect("ES", "<nil>", converts: false, waitPastTrust: false);
    }

    [Test]
    public static void Req087_UnreadableBefore_KeepsOwnRecord()
    {
        // 前の文字を読めない (null) ときは、今までどおり自分の記録に頼る (直さない)
        Expect("ES", "<nil>", converts: false);
        Expect("none", "<nil>", converts: true);
        Expect("J", "<nil>", converts: true);
    }

    [Test]
    public static void Req087_NonDigitInputs_Unchanged()
    {
        // 数字だけでない入力は対象外: 1.5 は今までどおり空白で確定
        Expect("E", "", converts: false, keys: ["1.5"]);
        Expect("none", "I have ", converts: false, keys: ["1.5"]);
    }

    [Test]
    public static void Req087_EnglishWordAfterStaleCommit_StillEnglish()
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard(live: true);
            k.Type("hello\n");
            k.Host.PrecedingText = "";
            Thread.Sleep(PastTrustMs);
            k.Type("world\n");
            Assert.True(k.Host.Document.TrimEnd().EndsWith("world"), "確定: " + k.Host.Document);
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    /// <summary>前後の木で同じ入力を打ち比べるための一覧 (環境変数 MELTYPE_087_MATRIX に出力先がある時だけ書く。普段は何もしない)。</summary>
    [Test]
    public static void Req087_MatrixDump()
    {
        var path = Environment.GetEnvironmentVariable("MELTYPE_087_MATRIX");
        if (string.IsNullOrEmpty(path)) return;
        string?[] befores = ["<nil>", "", "今日は", "I have ", "version ", "Hello world ", "Hello world", "abc", "Hello world\n", "今日は\n", "\n", "I have a pen\n  ", "hello,\n", "。", "1", "(", "   ", "Thanks, see ", "日本語 GitHub ", "I have a pen\r\n"];
        var keysList = new[] { "1", "12", "100", "7", "2024" };
        var lines = new List<string>();
        foreach (var wait in new[] { false, true })
        {
            var cases = (from commit in new[] { "none", "E", "ES", "J" } from b in befores from k in keysList select (commit, b, k)).ToList();
            foreach (var (name, converted) in Run(cases, wait)) lines.Add($"{name} wait={wait}\t{(converted ? "conv" : "space")}");
        }
        File.WriteAllLines(path, lines);
    }
}
