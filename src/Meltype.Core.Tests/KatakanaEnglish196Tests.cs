// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>
/// 要件 196: 開発・パソコン・ゲームのカタカナ語 (デバッグ・エクスポート) の候補に、英語のつづり (debug・export) を足す。
/// 語は translations.txt の末尾 (<see cref="Marker"/> の行から後ろ) に入っている。同梱の辞書をそのまま使って確かめる。
/// </summary>
internal static class KatakanaEnglish196Tests
{
    // tools/make-translations.mjs の marker と同じ
    private const string Marker = "# --- ここから下は tools/translations-loanwords.tsv";

    // 助詞の一覧は TranslationDictionary.Endings と同じ
    private static readonly string[] Endings =
        ["", "な", "に", "だ", "です", "の", "を", "が", "は", "も", "と", "で", "へ", "や", "から", "まで", "より", "って", "とか", "さ"];

    /// <summary>読みをそのままカタカナにする変換エンジン (助詞の を はひらがなのまま)。</summary>
    private sealed class KatakanaConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) =>
            hiragana.EndsWith('を') ? CompositionText.ToKatakana(hiragana[..^1]) + "を" : CompositionText.ToKatakana(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => [new(hiragana, Convert(hiragana)!)];
    }

    private static CompositionTests.Keyboard Converted(string typed, ConversionHistory? history = null, TranslationHistory? chosen = null)
    {
        var k = new CompositionTests.Keyboard(converter: new KatakanaConverter(), history: history,
            translations: TranslationDictionary.Load(), translationHistory: chosen);
        k.Type(typed + " ");
        return k;
    }

    private static void Offers(string typed, string first, string english)
    {
        var candidates = Converted(typed).Host.View!.Candidates;
        Assert.Equal(first, candidates[0], $"{typed} の 1 番目");
        Assert.True(candidates.Contains(english), $"{typed} の候補に {english}: " + string.Join("・", candidates));
    }

    private static (string Before, string[] Added) Split()
    {
        var text = DictionarySource.ReadEmbedded("translations.txt");
        var at = text.IndexOf(Marker, StringComparison.Ordinal);
        Assert.True(at > 0, "translations.txt に、足した語の始まりの行がある");
        return (text[..at], text[at..].Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && l[0] != '#').ToArray());
    }

    [Test]
    public static void Req196_MissingLoanwords_OfferEnglish()
    {
        Offers("debaggu", "デバッグ", "debug");
        Offers("ekusupo-to", "エクスポート", "export");
        Offers("risupo-nn", "リスポーン", "respawn");
        Offers("depuroi", "デプロイ", "deploy");
    }

    [Test]
    public static void Req196_WithParticle_OffersEnglish() => Offers("debagguwo", "デバッグを", "debugを");

    [Test]
    public static void Req196_WordsAlreadyOffered_StayTheSame()
    {
        Offers("sa-ba-", "サーバー", "server");
        Offers("konnpyu-ta-", "コンピューター", "computer");
    }

    [Test]
    public static void Req196_AddedReadings_AreThreeKanaOrLonger_AndNew()
    {
        var (before, added) = Split();
        var known = before.Split('\n').Select(l => l.Split('\t')[0]).ToHashSet(StringComparer.Ordinal);
        Assert.True(added.Length > 300, $"足した語の数: {added.Length}");
        foreach (var line in added)
        {
            var reading = line.Split('\t')[0];
            Assert.True(reading.Length >= 3 && reading.All(c => c is >= 'ぁ' and <= 'ゖ' or 'ー'), $"3 文字以上のひらがな: {line}");
            Assert.True(known.Add(reading), $"読みが重ならない: {line}");
        }
    }

    [Test]
    public static void Req196_ExistingWords_KeepTheirTranslations()
    {
        var before = Split().Before;
        var (old, now) = (TranslationDictionary.Parse(before), TranslationDictionary.Load());
        var compared = 0;
        foreach (var key in before.Split('\n').Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')[0]).Distinct())
        {
            foreach (var ending in Endings)
            {
                var text = key + ending;
                Assert.Equal(string.Join(",", old.Lookup(text, text)), string.Join(",", now.Lookup(text, text)), text);
                compared++;
            }
            Assert.Equal(old.Meaning(key) ?? "", now.Meaning(key) ?? "", $"{key} の意味");
        }
        Assert.True(compared > 100_000, $"比べた数: {compared}");
    }

    [Test]
    public static void Req196_PickedEnglish_IsNotLearnedAsConversion()
    {
        var (history, chosen) = (new ConversionHistory(null), new TranslationHistory(null));
        var k = Converted("debaggu", history, chosen);
        var index = k.Host.View!.Candidates.ToList().IndexOf("debug");
        Assert.True(index > 0, "debug が候補にある");
        k.Controller.SelectCandidate(index);
        k.Press(Input.VirtualKeys.Return);
        Assert.Equal("debug", k.Host.Document, "選んだ英語が入る");
        Assert.True(history.Get("でばっぐ") is null, "変換の学習には入らない");
        Assert.Equal(1, chosen.Get("でばっぐ").Single().Count, "英訳の記録には入る");
        Assert.Equal("デバッグ", Converted("debaggu", history, chosen).Host.View!.Candidates[0], "次も 1 番目はカタカナ");
    }
}
