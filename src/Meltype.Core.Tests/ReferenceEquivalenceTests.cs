// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 160 (Q4): 「結果を変えずに速くする」最適化・リファクタリングに対する共通の参照等価テスト基盤。
/// 種を固定した擬似乱数入力で、索引・キャッシュ・高速化パスを使う実装と、キャッシュを使わない/ナイーブな参照実装の完全一致を検証する。
/// </summary>
internal static class ReferenceEquivalenceTests
{
    private const ulong DefaultSeed = 0x5EED_0160_2026_1228UL;

    private static ulong Next(ref ulong state)
    {
        state = state * 6364136223846793005UL + 1442695040888963407UL;
        return state;
    }

    private static int NextInt(ref ulong state, int maxExclusive) =>
        (int)((Next(ref state) >> 33) % (ulong)maxExclusive);

    [Test]
    public static void ReadingPrefixIndex_MatchesLinearScanOrderAcross500RandomQueries()
    {
        // 空索引の境界
        var emptyIndex = new ReadingPrefixIndex([]);
        Assert.Equal(0, emptyIndex.Count);
        Assert.Equal(0, emptyIndex.Positions("").Count);
        Assert.Equal(0, emptyIndex.Positions("あ").Count);

        // 重複読み・共通接頭辞を含むデータセット
        var state = DefaultSeed;
        var stems = new[] { "きょう", "あした", "かいぎ", "へんかん", "にほんご", "ぷろぐらむ", "かんり", "しすてむ", "あ", "い" };
        var tails = new[] { "", "は", "の", "を", "が", "です", "する", "した", "じょうほう", "せってい", "ー" };
        var readings = new List<string>(320);
        for (var i = 0; i < 320; i++)
        {
            var r = stems[NextInt(ref state, stems.Length)] + tails[NextInt(ref state, tails.Length)];
            if (NextInt(ref state, 4) == 0) r += tails[NextInt(ref state, tails.Length)];
            readings.Add(r);
        }

        var index = new ReadingPrefixIndex(readings);
        Assert.Equal(readings.Count, index.Count);
        var nonEmptyHits = 0;
        for (var q = 0; q < 500; q++)
        {
            string prefix;
            var roll = NextInt(ref state, 100);
            if (roll < 5)
            {
                prefix = "";
            }
            else if (roll < 75)
            {
                // 実在登録語の前方一致・完全一致から生成し、複数件ヒットと元位置昇順復元を確実に踏む
                var src = readings[NextInt(ref state, readings.Count)];
                var len = 1 + NextInt(ref state, src.Length);
                prefix = src[..len];
            }
            else
            {
                // 境界・不一致クエリ
                prefix = stems[NextInt(ref state, stems.Length)] + "んん";
            }

            var actual = index.Positions(prefix);
            var expected = new List<int>();
            for (var i = 0; i < readings.Count; i++)
                if (readings[i].StartsWith(prefix, StringComparison.Ordinal))
                    expected.Add(i);

            if (actual.Count > 0) nonEmptyHits++;
            Assert.Equal(expected.Count, actual.Count);
            for (var i = 0; i < expected.Count; i++)
                Assert.Equal(expected[i], actual[i]);
        }
        Assert.True(nonEmptyHits >= 300, $"実ヒット件数が十分にあること (実測 {nonEmptyHits})");
    }

    [Test]
    public static void CompositionText_SegmentsCache_MatchesWithoutCacheAcross500RandomEdits()
    {
        var state = DefaultSeed ^ 0xA5A5_5A5A_1234_5678UL;
        var detector = CompositionDetector.CreateDefault();
        detector.SpellChecker = BuiltInWordChecker.Shared;
        var live = new CompositionText(detector);

        var romajiChunks = new[]
        {
            "ka", "ki", "ku", "ke", "ko", "sa", "shi", "su", "se", "so", "ta", "tsu", "te", "to",
            "na", "ni", "nu", "ne", "no", "ha", "ma", "ra", "wa", "nn", "kya", "sho", "tta",
            "google", "github", "api", "main", "test", "README.md", "100", "-", "/", ".", " "
        };
        var modes = new[] { DisplayMode.Auto, DisplayMode.Hiragana, DisplayMode.Katakana, DisplayMode.HalfWidthAlphanumeric };
        var levels = new[] { DetectionLevel.Conservative, DetectionLevel.Balanced, DetectionLevel.Aggressive };
        var precedings = new[] { "", "今日は", "Hello ", "100", "GitHub" };
        var removeCount = 0;

        // 1. 日本語かな・英単語・記号・設定切替・RemoveLast・TakeFirst を混ぜた 500 ステップで
        //    Segments(final) とキャッシュを使わない SegmentsWithoutCache(final) の全 5 フィールド一致を検証
        for (var step = 0; step < 500; step++)
        {
            var roll = NextInt(ref state, 100);
            if (roll < 5 || live.Units.Count >= 35)
            {
                live.Clear();
            }
            else if (roll < 25 && !live.IsEmpty)
            {
                live.RemoveLast();
                removeCount++;
            }
            else if (roll < 32 && live.Units.Count >= 2)
            {
                _ = live.TakeFirst();
            }
            else if (roll < 42)
            {
                live.Mode = modes[NextInt(ref state, modes.Length)];
                live.LevelOverride = levels[NextInt(ref state, levels.Length)];
                live.PrecedingTail = precedings[NextInt(ref state, precedings.Length)];
            }
            else
            {
                var chunk = romajiChunks[NextInt(ref state, romajiChunks.Length)];
                foreach (var c in chunk) live.Append(c);
            }

            foreach (var final in new[] { false, true })
            {
                var cached = live.Segments(final);
                var uncached = live.SegmentsWithoutCache(final);
                Assert.Equal(uncached.Count, cached.Count);
                for (var i = 0; i < uncached.Count; i++)
                {
                    Assert.Equal(uncached[i].IsEnglish, cached[i].IsEnglish);
                    Assert.Equal(uncached[i].Raw, cached[i].Raw);
                    Assert.Equal(uncached[i].Kana, cached[i].Kana);
                    Assert.Equal(uncached[i].Protected, cached[i].Protected);
                    Assert.Equal(uncached[i].FileName, cached[i].FileName);
                }
            }
        }
        Assert.True(removeCount >= 50, $"かな単位を含む RemoveLast が十分に実行されたこと (実測 {removeCount})");

        // 2. Append / Clear のみ 200 ステップで、まっさらな CompositionText に同じキー列を打ち直した結果と完全一致すること
        var appendOnly = new CompositionText(detector);
        var typed = new List<char>(64);
        for (var step = 0; step < 200; step++)
        {
            if (NextInt(ref state, 100) < 10 || typed.Count >= 36)
            {
                appendOnly.Clear();
                typed.Clear();
            }
            else
            {
                var chunk = romajiChunks[NextInt(ref state, romajiChunks.Length)];
                foreach (var c in chunk) { appendOnly.Append(c); typed.Add(c); }
            }

            var fresh = new CompositionText(detector);
            foreach (var c in typed) fresh.Append(c);
            foreach (var final in new[] { false, true })
            {
                var actual = appendOnly.Segments(final);
                var expected = fresh.Segments(final);
                Assert.Equal(expected.Count, actual.Count);
                for (var i = 0; i < expected.Count; i++)
                {
                    Assert.Equal(expected[i].IsEnglish, actual[i].IsEnglish);
                    Assert.Equal(expected[i].Raw, actual[i].Raw);
                    Assert.Equal(expected[i].Kana, actual[i].Kana);
                    Assert.Equal(expected[i].Protected, actual[i].Protected);
                    Assert.Equal(expected[i].FileName, actual[i].FileName);
                }
                Assert.Equal(fresh.Display(final), appendOnly.Display(final));
            }
        }
    }

    [Test]
    public static void MisspellingDictionary_MatchesLegacyNaiveReferenceAcross500RandomInputs()
    {
        var state = DefaultSeed ^ 0x1357_9BDF_2468_ACE0UL;
        var embedded = DictionarySource.ReadEmbedded("misspellings.txt");
        var legacy = new LegacyMisspellingDictionary();
        var current = new MisspellingDictionary();
        legacy.AddText(embedded);
        current.AddText(embedded);

        var wrongs = legacy.Wrongs.ToArray();
        var rights = legacy.Rights.ToArray();
        var fillers = new[] { "きょうは", "あした", "です", "ます", "っ", "ー", "ゃ", "ゅ", "ょ", "カ\u3099", "ｶﾞ" };

        var hits = 0;
        for (var i = 0; i < 500; i++)
        {
            var sb = new StringBuilder();
            var kind = NextInt(ref state, 100);
            if (kind < 40 && wrongs.Length > 0)
            {
                sb.Append(fillers[NextInt(ref state, fillers.Length)]);
                sb.Append(wrongs[NextInt(ref state, wrongs.Length)]);
                sb.Append(fillers[NextInt(ref state, fillers.Length)]);
            }
            else if (kind < 75 && rights.Length > 0)
            {
                // 正しい語に長音/促音を混ぜてファジー探索を踏ませる
                var w = rights[NextInt(ref state, rights.Length)];
                sb.Append(fillers[NextInt(ref state, fillers.Length)]);
                sb.Append(w.Replace("ー", "", StringComparison.Ordinal));
                if (NextInt(ref state, 2) == 0) sb.Append('っ');
            }
            else if (kind < 85 && wrongs.Length > 0)
            {
                // StackLimit (256) を超える長文入力
                sb.Append(new string('あ', 270));
                sb.Append(wrongs[NextInt(ref state, wrongs.Length)]);
            }
            else
            {
                var pieces = 1 + NextInt(ref state, 5);
                for (var p = 0; p < pieces; p++) sb.Append(fillers[NextInt(ref state, fillers.Length)]);
            }

            var text = sb.ToString();
            var expected = legacy.Find(text);
            var actual = current.Find(text);
            var cached = current.Find(text);
            if (expected is not null) hits++;
            Assert.Equal(expected, actual);
            Assert.Equal(expected, cached);
        }
        Assert.True(hits >= 150, $"参照実装との非 null 一致が十分にあること (実測 {hits})");

        // Add によるキャッシュ無効化 (直前ヒットの読みに新規登録しても古いキャッシュを返さない。Add はカタカナを受け取る)
        const string customWrong = "てすとごじきゅーよん";
        Assert.True(current.Find(customWrong) is null, "登録前は null");
        current.AddText($"{customWrong}\tてすとせいごきゅーよん");
        legacy.AddText($"{customWrong}\tてすとせいごきゅーよん");
        Assert.Equal(legacy.Find(customWrong), current.Find(customWrong));
        Assert.True(current.Find(customWrong) is not null, "AddText 後はキャッシュを破棄して新規登録を返す");
    }
}
