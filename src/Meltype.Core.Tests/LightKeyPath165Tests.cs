// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 165: 打鍵ごとの仕事を減らしても、結果が変わらないこと (前後の文字を読まない・文脈なしの 2 回目を頼まない)。</summary>
internal static class LightKeyPath165Tests
{
    /// <summary>頼まれた (読み, 文脈) を控えるエンジン。文脈は見ない (Zenzai が OFF の azooKey と同じ)。</summary>
    private class Recorder : IKanjiConverter
    {
        private readonly CompositionTests.FakeConverter _inner = new();
        public List<(string Kana, string? Context)> Calls { get; } = [];
        public string? Convert(string hiragana) => _inner.Convert(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Calls.Add((hiragana, context));
            return _inner.ConvertClauses(hiragana);
        }
    }

    private sealed class OptionalRecorder(bool uses) : Recorder, IContextOptionalConverter
    {
        public bool UsesContext => uses;
    }

    private static string Convert(Recorder converter, string typed, string before)
    {
        var k = new CompositionTests.Keyboard(converter: converter);
        k.Host.PrecedingText = before;
        k.Type(typed + " ");
        return string.Join("|", k.Host.View!.Clauses ?? []) + " / " + string.Join(",", k.Host.View.Candidates);
    }

    [Test]
    public static void ContextFreeEngine_IsAskedOnce_WithTheSameAnswer()
    {
        foreach (var typed in new[] { "hashiwo", "nihongo", "kyouhahareda", "nihongowobenkyousuru" })
        {
            var plain = new Recorder();
            var skipping = new OptionalRecorder(uses: false);
            var using_ = new OptionalRecorder(uses: true);
            var expected = Convert(plain, typed, "昨日の話の続きで、");
            Assert.True(plain.Calls.Any(c => c.Context is not null) && plain.Calls.Count > plain.Calls.Select(c => c.Kana).Distinct().Count(),
                $"前提: 今までは文脈ありとなしの 2 回頼む ({typed})");
            Assert.Equal(expected, Convert(skipping, typed, "昨日の話の続きで、"), $"答えは同じ ({typed})");
            Assert.True(skipping.Calls.Count < plain.Calls.Count, $"頼む回数が減る ({typed}: {plain.Calls.Count} → {skipping.Calls.Count})");
            Assert.Equal(skipping.Calls.Count, skipping.Calls.Distinct().Count(), $"同じ頼みを繰り返さない ({typed})");
            Convert(using_, typed, "昨日の話の続きで、");
            Assert.Equal(string.Join(";", plain.Calls), string.Join(";", using_.Calls), $"文脈を使うエンジンには、今までどおり頼む ({typed})");
        }
    }

    private static MeltypeSession Session(Settings settings) => new(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions
    {
        History = new ConversionHistory(null), Languages = new LanguageMemory(null),
        ToggleLastWordCtrlKeys = () => true, DoubleSpaceToJapanese = () => true,
    }, () => settings);

    [Test]
    public static void NeedsSurroundingText_OnlyWhenKeysAreHandled()
    {
        var settings = new Settings();
        var session = Session(settings);
        Assert.True(session.NeedsSurroundingText, "日本語入力では読む");
        session.Direct = true;
        Assert.True(!session.NeedsSurroundingText, "英数では読まない");
        session.Direct = false;
        settings.Enabled = false;
        Assert.True(!session.NeedsSurroundingText, "全体の OFF では読まない");
        settings.Enabled = true;
        Assert.True(session.NeedsSurroundingText, "戻せば読む");
        settings.AppRules.Add(new AppRule { Process = "com.example.off", Enabled = false });
        session.SetApp("com.example.off");
        Assert.True(!session.AppEnabled && !session.NeedsSurroundingText, "アプリ別 OFF では読まない");
        session.SetApp("com.example.other");
        Assert.True(session.NeedsSurroundingText, "ほかのアプリに移れば読む");
    }

    /// <summary>
    /// 前後の文字を「いつも渡す」と「NeedsSurroundingText が false なら渡さない」で、同じ打鍵 (英数・全体の OFF への切り替えを混ぜる) の結果がすべて同じ。
    /// </summary>
    [Test]
    public static void SkippingSurroundingText_NeverChangesTheResult()
    {
        const string Letters = "aiueoknhstmgbyw";
        int skipped = 0, consumed = 0, keys = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var settings = new Settings();
            var always = Session(settings);
            var lazy = Session(settings);
            var log = new StringBuilder();
            for (var i = 0; i < 100; i++)
            {
                var roll = random.Next(100);
                if (roll < 6)
                {
                    always.Direct = lazy.Direct = !always.Direct;
                    log.Append("[英数]");
                    continue;
                }
                if (roll < 8)
                {
                    settings.Enabled = !settings.Enabled;
                    log.Append("[OFF]");
                    continue;
                }
                if (roll < 11)
                {
                    // キー以外の操作 (フォーカス移動の確定・候補のクリック・再変換) も、前のキーで控えた文字を使わないこと
                    var kind = random.Next(3);
                    SessionResult Act(MeltypeSession s) => kind switch { 0 => s.CommitPending(), 1 => s.SelectCandidate(0), _ => s.Reconvert("日本") };
                    log.Append($"[操作{kind}]");
                    Assert.Equal(Act(always).ToJson(), Act(lazy).ToJson(), $"seed={seed} {log}");
                    continue;
                }
                keys++;
                var (vk, ch, control) = roll switch
                {
                    < 60 => Letter(Letters[random.Next(Letters.Length)]),
                    < 72 => (VirtualKeys.Space, ' ', false),
                    < 82 => (VirtualKeys.Return, '\r', false),
                    < 87 => (VirtualKeys.Back, (char?)null, false),
                    < 91 => (VirtualKeys.F10, null, false),
                    < 94 => (VirtualKeys.F6, null, false),
                    < 97 => (0x5A, null, true),
                    _ => (VirtualKeys.Left, null, false),
                };
                var before = random.Next(3) switch { 0 => "I want ", 1 => "今日は", _ => "" };
                var after = random.Next(2) == 0 ? "です" : null;
                log.Append($"<{vk:x}>");
                // Swift と同じく、変換ボックスがあるときはどちらも読まない
                var composing = always.IsComposing;
                Assert.Equal(composing, lazy.IsComposing, $"seed={seed} {log}");
                var read = !composing && lazy.NeedsSurroundingText;
                if (!composing && !read) skipped++;
                var expected = always.HandleKey(vk, ch, false, control, false, false, composing ? null : before, composing ? null : after);
                var actual = lazy.HandleKey(vk, ch, false, control, false, false, read ? before : null, read ? after : null);
                if (expected.Consumed) consumed++;
                Assert.Equal(expected.ToJson(), actual.ToJson(), $"seed={seed} {log}");
            }
        }
        Assert.True(keys > 5000 && skipped > 200 && consumed > 500, $"前提: 読まない打鍵と、使った打鍵の両方がある ({keys}, {skipped}, {consumed})");

        static (int, char?, bool) Letter(char c) => (char.ToUpperInvariant(c), c, false);
    }
}
