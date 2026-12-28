// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 158: 正しく打った別の語 (アボガドロ定数・提出・ジャンプ) に、「もしかして: アボカド・ティッシュ・シャンプー」を出さない。
/// 文書: docs/requirements/158-misspelling-other-words.md
/// </summary>
internal static class MisspellingOtherWords158Tests
{
    private static string? Right(string reading) => MisspellingDictionary.Load(null).Find(reading)?.Right;

    [Test]
    public static void Req158_OtherWords_AreNotMisspellings()
    {
        foreach (var reading in new[]
        {
            "あぼがどろ", "あぼがどろていすう", "あぼがどろすう", "あぼかどろーる",
            "ていしゅ", "ていしゅつ", "しりょうをていしゅつする", "ていしゅうは", "ふていしゅうそ",
            "ていじゅう", "ていじゅうしゃ", "ていはく", "ていはくちゅう",
            "じゃんぷ", "じゃんぷする", "じゃんぷかっと", "とらいばる", "とらいばんど",
            "いんふるえんさー", "いんふるえんさーが", "ばずわーど", "えこーばっく", "しょるだーはっく", "どっとばっくふぁいる",
            "かすけーどぽーと", "あてさきぽーと", "どうてきぽーと", "てこぎぼーと",
            "めーかーていしゅつ", "はいぱーじゃんぷ", "おーなーていじゅう", "ふぇりーていはく", "ゆーざーいんふるえんさー",
        })
            Assert.Equal(null, Right(reading), $"{reading}: 正しい語なので、もしかしては出さない");
    }

    /// <summary>足した語のせいで、今まで見つけていた書き間違いを見落とさない・勧める語を変えない。</summary>
    [Test]
    public static void Req158_RealMisspellings_AreStillFound()
    {
        foreach (var (reading, right) in new[]
        {
            ("あぼがど", "アボカド"), ("あぼがどをたべる", "アボカド"), ("あぼがどさらだ", "アボカド"), ("あぼがどろーすと", "アボカドロー"),
            ("てぃしゅ", "ティッシュ"), ("ていっしゅ", "ティッシュ"), ("てぃーばっく", "ティーバッグ"),
            ("しゃんぷ", "シャンプー"), ("じゃんぷー", "シャンプー"), ("とらいばー", "ドライバー"),
            ("いんふるえんさ", "インフルエンザ"), ("ばすわーど", "パスワード"), ("ぱずわーど", "パスワード"),
            ("えこばっく", "エコバッグ"), ("しょるだーばっく", "ショルダーバッグ"), ("とーとばっく", "トートバッグ"),
            ("すけーとぼーと", "スケートボード"), ("きーぼーと", "キーボード"),
        })
            Assert.Equal(right, Right(reading), reading);
    }

    /// <summary>Tab で置き換えた後の読み全体が正しい。勧める語だけを見ると、うしろの っく や前の ー が消える壊れ方を見落とす。</summary>
    [Test]
    public static void Req158_FixedReading_IsWholeAndCorrect()
    {
        foreach (var (reading, expected) in new[]
        {
            ("あぼがどろーすと", "アボカドロースト"), ("あぼがどろーる", "アボカドロール"), ("あぼがどろっく", "アボカドロック"), ("あぼがどろこもこ", "アボカドロコモコ"),
            ("くりーみーあぼがどろーる", "クリーミーアボカドロール"), ("くりーみーあぼがどろーすと", "クリーミーアボカドロースト"),
            ("くりーみーあぼがどろっく", "クリーミーアボカドロック"), ("ばたーあぼがどろーすと", "バターアボカドロースト"), ("くりーみーあぼがど", "クリーミーアボカド"),
        })
        {
            var typo = MisspellingDictionary.Load(null).Find(reading);
            Assert.True(typo is not null, $"{reading}: 見つからない");
            var fixedReading = reading[..typo!.Value.Start] + typo.Value.Right + reading[(typo.Value.Start + typo.Value.Length)..];
            Assert.Equal(expected, CompositionText.ToKatakana(fixedReading), reading);
        }
    }

    /// <summary>足した語が、別の正しい語に新しい「もしかして」を出さない (トライバル を足すと ドライバールーム に出ていた、など)。</summary>
    [Test]
    public static void Req158_AddedWords_DoNotFlagOtherWords()
    {
        foreach (var reading in new[] { "どらいばーるーむ", "こんでぃしょなーるい", "ていしゅうにゅう", "あぼかどをたべる", "ぱすわーど", "いんふるえんざ", "しゃんぷー", "えこばっぐ",
            "あぼかどろ", "あぼかどろー", "あぼかどろーる", "あぼかどろーすと", "あぼかどろーすとびーふ", "あぼかどろっく", "あぼかどろこもこ",
            "あてさきほどおくりました", "あてさきほとんど", "てこぎほどはやくない", "どうてきほど", "じどうてきほど", "とうてきほど",
            "くりーみーあぼかどろーすと", "ばたーあぼかどろーる", "さーばーあぼがどろていすう" })
            Assert.Equal(null, Right(reading), reading);
    }

    /// <summary>打鍵から。案内が出ず、Tab を押しても読みが書き換わらない。</summary>
    [Test]
    public static void Req158_Typed_NoSuggestion_AndTabKeepsReading()
    {
        foreach (var (typed, wrongFix) in new[]
        {
            ("abogadoroteisuu", "あぼかど"), ("teishutsu", "てぃっしゅ"), ("janpu", "しゃんぷー"), ("teihaku", "てぃーばっぐ"),
            ("abokadoro-suto", "あぼがどろ"), ("kuri-mi-abokadoro-suto", "くりーみあぼ"), ("atesakihodookurimasita", "ぽーと"), ("tekogihodohayakunai", "ぼーと"),
        })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.True(k.Host.View!.Suggestion?.Contains("もしかして") != true, $"{typed}: {k.Host.View.Suggestion}");
            k.Press(VirtualKeys.Tab);
            var after = k.Host.Document + k.Showing; // 「もしかして」が無いときの Tab は確定になることがある (そのとき Showing は null)
            Assert.True(after.Length > 0 && !after.Contains(wrongFix, StringComparison.Ordinal), $"{typed} + Tab: {after}");
        }
        var typo = new CompositionTests.Keyboard();
        typo.Type("abogado");
        Assert.True(typo.Host.View!.Suggestion?.Contains("もしかして: アボカド") == true, $"abogado: {typo.Host.View.Suggestion}");
    }
}
