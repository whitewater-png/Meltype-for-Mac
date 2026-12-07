// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 077: ver / Ver の後ろに数字が続く形 (版の書き方。ver1.4・Ver1.4・ver3) を英字のまま確定する。
/// 前は ver1.4 が ゔぇr1.4 になっていた (ve を ゔぇ と読み、r が残る)。dictionaries/english.txt の「略語・ゲームの名前」の段落に ver を足して直した。
/// 判定のコードは変えていない。正解表: eval/cases/ver-number-077.tsv。文書: docs/requirements/077-ver-number.md
/// </summary>
internal static class VerNumber077Tests
{
    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。</summary>
    private static string Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys);
            return k.Host.Document;
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static void Check(Dictionary<string, string> cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Typed(typed + "\n"), typed);
    }

    [Test]
    public static void Req077_VerFollowedByNumber_StaysEnglish()
    {
        Check(new()
        {
            ["ver1.4"] = "ver1.4",
            ["Ver1.4"] = "Ver1.4",
            ["ver1.4.0"] = "ver1.4.0",
            ["ver3"] = "ver3",
            ["ver1.4deshuusei"] = "ver1.4でしゅうせい",
            ["saishinver1.4"] = "さいしんver1.4",
            ["kyouhaver1.4desu"] = "きょうはver1.4です",
            ["ver2no"] = "ver2の",
        });
    }

    [Test]
    public static void Req077_OtherVersionShapesAndJapaneseVeReadings_DoNotChange()
    {
        // 前から英字のままの形と、ヴェ で始まる日本語の読み (ヴェルサイユ・ヴェルディ) は今の値のまま。
        Check(new()
        {
            ["v1.4"] = "v1.4",
            ["rev2"] = "rev2",
            ["vol3"] = "vol3",
            ["version1.4"] = "version1.4",
            ["server3"] = "server3",
            ["ep3"] = "えp3",
            ["verageru"] = "ゔぇらげる",
            ["verusaiyu"] = "ゔぇるさいゆ",
            ["verudhi"] = "ゔぇるでぃ",
            ["kyouhaverusaiyu"] = "きょうはゔぇるさいゆ",
        });
    }
}
