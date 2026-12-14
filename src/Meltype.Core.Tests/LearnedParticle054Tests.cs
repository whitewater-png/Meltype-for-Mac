// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 054: 助詞と同じ綴りの短い語 (to) を英語とはっきり覚えていても、英語の語のすぐ後ろ (空白なし) の助詞 1 つ + 大文字で始まる語
/// (JavaScript|to|Python、iPhone|to|Android、dll|to|Cargo) では、覚えていないときと同じく助詞として区切る。英文の中 (I want to go) とコードの識別子 (parseJSONtoObject) は学習どおり英字。
/// 文書: docs/requirements/054-learned-particle-word-between-english.md
/// </summary>
internal static class LearnedParticle054Tests
{
    /// <summary>words をはっきり英語と覚えた状態で、実機と同じく同梱の英単語の一覧をスペルチェッカーにして打つ。</summary>
    private static string Typed(string keys, params string[] words)
    {
        var memory = new LanguageMemory(null);
        foreach (var word in words) memory.Remember(word, english: true, explicitChoice: true);
        var previousSpell = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        CompositionTests.Detector.Memory = memory;
        try
        {
            var k = new CompositionTests.Keyboard(languages: memory);
            k.Type(keys);
            return k.Host.Document.TrimEnd();
        }
        finally
        {
            CompositionTests.Detector.SpellChecker = previousSpell;
            CompositionTests.Detector.Memory = null;
        }
    }

    [Test]
    public static void Req054_LearnedParticleBetweenEnglishWords_SplitsAsParticle()
    {
        foreach (var (typed, learned, expected) in new[]
        {
            ("JavaScripttoPythonnoAPIwokakunin", new[] { "to" }, "JavaScriptとPythonのAPIをかくにん"),
            ("MeltypeTip.dlltoCargo.tomlwoREADME.mdnikirokusuru", new[] { "to" }, "MeltypeTip.dllとCargo.tomlをREADME.mdにきろくする"),
            ("JavaScripttoPythonnoAPIwokakunin", new[] { "no" }, "JavaScriptとPythonのAPIをかくにん"),
            ("JavaScripttoPythonnoAPIwokakunin", new[] { "to", "no" }, "JavaScriptとPythonのAPIをかくにん"),
            ("ChatGPTdeCSVwo3maitsukurimashita", new[] { "de" }, "ChatGPTでCSVを3まいつくりました"),
            ("NHKtoBSwomiru", new[] { "to" }, "NHKとBSをみる"),
            // 小文字で始まる語 + 助詞 + 大文字で始まる語 (リョウさんの依頼で範囲を広げた)
            ("iPhonetoAndroid", new[] { "to" }, "iPhoneとAndroid"),
            ("usbtoHDMI", new[] { "to" }, "usbとHDMI"),
            ("kyouhaiPhonetoAndroidwokau", new[] { "to" }, "きょうはiPhoneとAndroidをかう"),
            ("pythontoRust", new[] { "to" }, "pythonとRust"),
            ("usbtoHDMI", new[] { "to", "no", "de", "mo" }, "usbとHDMI"),
            ("kyouhausbtoHDMI", new[] { "to", "no", "de", "mo" }, "きょうはusbとHDMI"),
            // 学習なしと同じく分かれる (要件 050 から。英字で打ちたいときは F10。査読で見つけた形を固定する)
            ("mapStringtoInt", new[] { "to" }, "mapStringとInt"),
            ("ProtoBuf", new[] { "to" }, "ProとBuf"),
        })
        {
            Assert.Equal(expected, Typed(typed + "\n", learned), $"learned={string.Join(",", learned)} {typed}");
        }
    }

    [Test]
    public static void Req054_LearnedParticleWords_DoNotBreakIdentifiers()
    {
        // 覚えた助詞の語 (no・mo・de) が識別子の頭にあるとき、その後ろの助詞で語の途中を区切らない (査読で見つけた形)
        foreach (var typed in new[] { "nodeModules", "modeChange", "demoPage", "nodeJS", "modeSwitch", "nodeVersion" })
        {
            Assert.Equal(typed, Typed(typed + "\n", "to", "no", "de", "ga", "ni", "mo", "ha", "wo"), typed);
        }
    }

    [Test]
    public static void Req054_LearnedParticle_StaysEnglishInSentencesAndIdentifiers()
    {
        foreach (var (typed, expected) in new[]
        {
            ("I want to go", "I want to go"),
            ("go to school", "go to school"),
            ("to do", "to do"),
            ("to", "to"),
            ("parseJSONtoObject", "parseJSONtoObject"),
            ("loadCSVtoTable", "loadCSVtoTable"),
        })
        {
            Assert.Equal(expected, Typed(typed + "\n", "to"), typed);
        }
    }
}
