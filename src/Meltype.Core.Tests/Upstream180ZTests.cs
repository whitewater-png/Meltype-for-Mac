// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 080 (本家 #2725): 大文字 Z + 記号 (Z. Z, Z/ Z- Z[ Z]) を、小文字 z の記号入力 (z. = … など) として扱わない。
/// 小文字 z の記号・矢印は今までどおり。文書: docs/requirements/080-capital-z-symbol.md
/// </summary>
internal static class Upstream180ZTests
{
    private static string Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys);
            return k.Host.Document.TrimEnd();
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    [Test]
    public static void Req080_CapitalZ_IsNotSymbolPrefix()
    {
        foreach (var (typed, symbol) in new[] { ("Z.", "…"), ("Z,", "‥"), ("Z/", "・"), ("Z-", "～"), ("Z[", "『"), ("Z]", "』") })
        {
            var actual = Typed(typed + "\n");
            Assert.True(!actual.Contains(symbol), $"{typed} → {actual} (小文字 z の記号になっている)");
            Assert.True(actual.StartsWith('Z'), $"{typed} → {actual}");
        }
    }

    [Test]
    public static void Req080_LowercaseZ_SymbolsAndArrowsUnchanged()
    {
        Check(new()
        {
            ["z."] = "…", ["z,"] = "‥", ["z/"] = "・", ["z-"] = "～", ["z["] = "『", ["z]"] = "』",
            ["zh"] = "←", ["zj"] = "↓", ["zk"] = "↑", ["zl"] = "→",
        });
    }

    [Test]
    public static void Req080_CapitalZ_ArrowsAndOtherUses_Unchanged()
    {
        // Zh Zj Zk Zl は元から矢印にならない。Zjiku → Z軸 は別の原因でこの要件では直さない (Zjiku のまま)。
        Check(new()
        {
            ["Zh"] = "Zh", ["Zj"] = "Zj", ["Zk"] = "Zk", ["Zl"] = "Zl",
            ["Zoom"] = "Zoom", ["ZIP"] = "ZIP", ["Zsedai"] = "Zsedai", ["Zjiku"] = "Zjiku",
        });
    }

    private static void Check(Dictionary<string, string> cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Typed(typed + "\n"), typed);
    }
}
