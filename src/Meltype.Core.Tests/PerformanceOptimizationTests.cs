// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>辞書・キャッシュの共有と、ライブ変換の不要な変換呼び出し削減を確かめるテスト。</summary>
internal static class PerformanceOptimizationTests
{
    [Test]
    public static void EmbeddedDictionaries_AreSharedAcrossCalls()
    {
        Assert.True(ReferenceEquals(MeaningDictionary.Load(), MeaningDictionary.Load()), "MeaningDictionary は共有される");
        Assert.True(ReferenceEquals(TranslationDictionary.Load(), TranslationDictionary.Load()), "TranslationDictionary は共有される");
        Assert.True(ReferenceEquals(CandidateDictionary.Load(null), CandidateDictionary.Load(null)), "CandidateDictionary (組み込みのみ) は共有される");
        Assert.True(ReferenceEquals(ContextRules.Load(null), ContextRules.Load(null)), "ContextRules (組み込みのみ) は共有される");
        Assert.True(ReferenceEquals(MisspellingDictionary.Load(null), MisspellingDictionary.Load(null)), "MisspellingDictionary (組み込みのみ) は共有される");
        Assert.True(ReferenceEquals(ProperNouns.Load(null), ProperNouns.Load(null)), "ProperNouns (組み込みのみ) は共有される");

        var emptyDir = Path.Combine(Path.GetTempPath(), $"meltype-perf-empty-{Guid.NewGuid():N}");
        Directory.CreateDirectory(emptyDir);
        try
        {
            Assert.True(ReferenceEquals(CandidateDictionary.Load(null), CandidateDictionary.Load(emptyDir)), "空のユーザー辞書フォルダでも組み込みを共有する");
            Assert.True(ReferenceEquals(ContextRules.Load(null), ContextRules.Load(emptyDir)), "空のユーザー辞書フォルダでも ContextRules を共有する");
            Assert.True(ReferenceEquals(MisspellingDictionary.Load(null), MisspellingDictionary.Load(emptyDir)), "空のユーザー辞書フォルダでも MisspellingDictionary を共有する");
            Assert.True(ReferenceEquals(ProperNouns.Load(null), ProperNouns.Load(emptyDir)), "空のユーザー辞書フォルダでも ProperNouns を共有する");
        }
        finally
        {
            Directory.Delete(emptyDir, recursive: true);
        }
    }

    [Test]
    public static void UserDictionaries_LoadIndependentlyWhenFileExists()
    {
        var userDir = Path.Combine(Path.GetTempPath(), $"meltype-perf-user-{Guid.NewGuid():N}");
        Directory.CreateDirectory(userDir);
        try
        {
            File.WriteAllText(Path.Combine(userDir, "candidates.txt"), "てすとよみ 独自候補\n");
            File.WriteAllText(Path.Combine(userDir, "contexts.txt"), "はし 独自橋 : 独自手がかり\n");
            File.WriteAllText(Path.Combine(userDir, "misspellings.txt"), "どくじごり\tどくじせい\n");
            File.WriteAllText(Path.Combine(userDir, "propernouns.txt"), "CustomBrandX\n");

            var candidates = CandidateDictionary.Load(userDir);
            Assert.True(!ReferenceEquals(CandidateDictionary.Load(null), candidates), "ユーザー候補辞書があれば独立インスタンス");
            Assert.True(candidates.Lookup("てすとよみ").Contains("独自候補"), "ユーザー候補が読まれる");
            Assert.True(!CandidateDictionary.Load(null).Lookup("てすとよみ").Contains("独自候補"), "組み込み共有インスタンスを汚さない");

            var rules = ContextRules.Load(userDir);
            Assert.True(!ReferenceEquals(ContextRules.Load(null), rules), "ユーザー文脈辞書があれば独立インスタンス");
            Assert.Equal("独自橋", rules.Choose("はし", "独自手がかり"));

            var misspellings = MisspellingDictionary.Load(userDir);
            Assert.True(!ReferenceEquals(MisspellingDictionary.Load(null), misspellings), "ユーザー書き間違い辞書があれば独立インスタンス");
            Assert.Equal("ドクジセイ", misspellings.Find("どくじごり")?.Right);

            var proper = ProperNouns.Load(userDir);
            Assert.True(!ReferenceEquals(ProperNouns.Load(null), proper), "ユーザー固有名詞辞書があれば独立インスタンス");
            Assert.Equal("CustomBrandX", proper.Canonical("custombrandx"));
        }
        finally
        {
            Directory.Delete(userDir, recursive: true);
        }
    }

    [Test]
    public static void CompositionDetector_SharesEmbeddedAssets_WhileKeepingPerSessionState()
    {
        var d1 = CompositionDetector.CreateDefault(null);
        var d2 = CompositionDetector.CreateDefault(null);
        Assert.True(!ReferenceEquals(d1, d2), "CompositionDetector 自体はセッションごとに独立");
        Assert.True(ReferenceEquals(d1.ProperNouns, d2.ProperNouns), "組み込みの ProperNouns 等の辞書は共有される");

        // 片方の設定を変えても他方に影響しない
        d1.KanaInJapaneseMode = () => true;
        Assert.True(!d2.KanaInJapaneseMode(), "セッション固有の設定は独立");

        // RomajiTypoCorrector.Load は独立した RomajiDetector を保持しつつ読み辞書を共有して動く
        var t1 = RomajiTypoCorrector.Load(d1.Romaji);
        var t2 = RomajiTypoCorrector.Load(d2.Romaji);
        Assert.Equal(t1.Count, t2.Count);
        Assert.True(t1.IsWord("ありがとう") && t2.IsWord("ありがとう"), "共有 WordBank で判定できる");

        // RomajiAnalysis の Kana はキャッシュされ、record の値等価性を壊さない
        RomajiToken[] tokens = [new RomajiToken("ka", "か"), new RomajiToken("na", "な")];
        var a1 = new RomajiAnalysis(true, tokens, "", null, 0, 0, 0, 0);
        var a2 = new RomajiAnalysis(true, tokens, "", null, 0, 0, 0, 0);
        Assert.Equal("かな", a1.Kana);
        Assert.True(ReferenceEquals(a1.Kana, a1.Kana), "RomajiAnalysis.Kana は毎回作り直されない");
        Assert.Equal(a1, a2, "Kana 参照前後で record の値等価性が保たれる");
        Assert.Equal(a1.GetHashCode(), a2.GetHashCode(), "Kana 参照前後で record のハッシュ値が変わらない");
    }

    private sealed class CountingConverter : IKanjiConverter
    {
        public int ConvertCalls { get; private set; }
        public int ConvertClausesCalls { get; private set; }

        public string? Convert(string hiragana)
        {
            ConvertCalls++;
            return hiragana switch
            {
                "きょうは" => "今日は",
                "てんき" => "天気",
                "きょうはてんき" => "今日は天気",
                _ => hiragana,
            };
        }

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            ConvertClausesCalls++;
            if (hiragana == "きょうはてんき")
                return [new ConversionClause("きょうは", "今日は"), new ConversionClause("てんき", "天気")];
            return [new ConversionClause(hiragana, hiragana)];
        }
    }

    [Test]
    public static void LiveConversion_DoesNotCallPerClauseConvert_UntilSpaceConversion()
    {
        var converter = new CountingConverter();
        var options = new CompositionOptions
        {
            LiveConversion = () => true,
            Candidates = CandidateDictionary.Load(null),
            ContextRules = ContextRules.Load(null),
        };
        var session = new MeltypeSession(CompositionDetector.CreateDefault(null), converter, options, () => new Config.Settings { LiveConversion = true });

        SessionResult? last = null;
        foreach (var ch in "kyouhatenki")
        {
            var vk = char.ToUpperInvariant(ch);
            last = session.HandleKey(vk, ch, shift: false, control: false, alt: false, command: false);
        }

        Assert.Equal("今日は天気", last?.View?.Text);
        Assert.True(converter.ConvertClausesCalls > 0, "ライブ変換で ConvertClauses は呼ばれる");
        // ライブ変換中だけなら文節単独の Convert(...) は 1 回も呼ばれない
        Assert.Equal(0, converter.ConvertCalls);

        // Space で変換モードに入れば候補が展開され、カタカナ等の候補も選べる
        var converted = session.HandleKey(0x20, ' ', shift: false, control: false, alt: false, command: false);
        Assert.True(converted.View?.Converting == true, "Space で変換モードに入る");
        Assert.Equal("今日は天気", converted.View?.Text);
        Assert.True(converted.View?.Candidates.Contains("キョウハ") == true, "変換モードでは文節の候補が展開される");
        Assert.True(converter.ConvertCalls > 0, "Space 変換では文節の候補展開のために Convert が呼ばれる");
    }
}
