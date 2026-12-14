// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>要件 083 (本家 #2267): 覚えた 1 文字の記号 (1 → ①) が、保存して読み直すと消えない。学習の保存先は一時フォルダー。</summary>
internal static class Upstream180LEARN1Tests
{
    private static string NewDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-learn1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Test]
    public static void LEARN1_1_SingleSymbolReading_SurvivesReload()
    {
        var directory = NewDirectory();
        try
        {
            var path = Path.Combine(directory, "conversions.json");
            var first = new ConversionHistory(path);
            first.Remember("1", "①");
            first.Remember("(", "（");
            first.Remember("ふ゛", "x");
            first.Flush();
            var second = new ConversionHistory(path);
            Assert.Equal("①", second.Get("1"), "1 → ① が読み直しても残る");
            Assert.Equal("（", second.Get("("), "( → （ が読み直しても残る");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public static void LEARN1_2_SingleKanaReading_StillDroppedOnLoad()
    {
        var directory = NewDirectory();
        try
        {
            var path = Path.Combine(directory, "conversions.json");
            File.WriteAllText(path, "{\"き\":{\"Text\":\"記\",\"Used\":\"2026-01-01T00:00:00\",\"Count\":1},\"a\":{\"Text\":\"A\",\"Used\":\"2026-01-01T00:00:00\",\"Count\":1},\"1\":{\"Text\":\"①\",\"Used\":\"2026-01-01T00:00:00\",\"Count\":1}}");
            var history = new ConversionHistory(path);
            Assert.Equal(null, history.Get("き"), "1 文字のかなは今までどおり読まない");
            Assert.Equal(null, history.Get("a"), "1 文字の英字は今までどおり読まない");
            Assert.Equal("①", history.Get("1"), "1 文字の数字は読む");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public static void LEARN1_3_ReadingRule_SameForLearnAndLoad()
    {
        Assert.True(ConversionHistory.IsLearnableReading("1"), "1");
        Assert.True(ConversionHistory.IsLearnableReading("("), "(");
        Assert.True(ConversionHistory.IsLearnableReading("きごう"), "2 文字以上");
        Assert.True(!ConversionHistory.IsLearnableReading("き"), "き");
        Assert.True(!ConversionHistory.IsLearnableReading("ア"), "ア");
        Assert.True(!ConversionHistory.IsLearnableReading("a"), "a");
        Assert.True(!ConversionHistory.IsLearnableReading(""), "空");
    }
}
