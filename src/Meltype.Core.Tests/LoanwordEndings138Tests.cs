// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 138: 英単語の読み + では・だった・にも など (りなっくすでは) で Space を押すと、同梱の候補 (Linuxでは) が出なかった (本家 #3585 から)。
/// 文書: docs/requirements/138-loanword-endings.md
/// </summary>
internal static class LoanwordEndings138Tests
{
    private static readonly (string Keys, string Kana)[] NewEndings =
        [("deha", "では"), ("nimo", "にも"), ("niha", "には"), ("toha", "とは"), ("demo", "でも"), ("datta", "だった"), ("deshita", "でした")];

    private static List<string> SpaceCandidates(string keys)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(keys);
        k.TypeKeys((VirtualKeys.Space, false));
        var view = k.Host.View;
        Assert.True(view is { Converting: true }, keys + " + Space で変換中になる");
        return view!.Candidates.ToList();
    }

    /// <summary>同梱の補助辞書にある、英字を含む語 (読み, 語)。</summary>
    private static IEnumerable<(string Reading, string Word)> AsciiWords()
    {
        foreach (var file in new[] { "candidates.txt", "loanwords.txt", "brands.txt" })
        {
            foreach (var line in Detection.DictionarySource.ReadEmbedded(file).Split('\n'))
            {
                var parts = line.Split('#')[0].Split([' ', '\t', '\r', '　'], StringSplitOptions.RemoveEmptyEntries);
                foreach (var word in parts.Skip(1).Where(w => w.Any(char.IsAsciiLetter))) yield return (parts[0], word);
            }
        }
    }

    [Test]
    public static void Req138_LoanwordPlusEnding_IsOffered()
    {
        foreach (var (keys, kana, word) in new[] { ("rinakkusu", "りなっくす", "Linux"), ("kuro-mu", "くろーむ", "Chrome"), ("aifo-nn", "あいふぉーん", "iPhone") })
        {
            foreach (var (endingKeys, ending) in NewEndings)
            {
                var candidates = SpaceCandidates(keys + endingKeys);
                Assert.True(candidates.Contains(word + ending), kana + ending + " の候補に " + word + ending + ": " + string.Join("|", candidates));
                Assert.Equal(kana + ending, candidates[0], "最初の候補は今までどおり (偽の変換エンジンの答え)");
            }
        }
    }

    [Test]
    public static void Req138_AllAsciiWords_AcceptEveryEnding()
    {
        var dictionary = CandidateDictionary.Load(null);
        var words = AsciiWords().Where(w => w.Reading.Length >= 3).ToList();
        Assert.True(words.Count > 1000, "補助辞書の英字の語: " + words.Count);
        var missing = (from w in words from e in NewEndings
                       where !dictionary.Lookup(w.Reading + e.Kana).Contains(w.Word + e.Kana)
                       select w.Reading + e.Kana + " → " + w.Word + e.Kana).ToList();
        Assert.True(missing.Count == 0, missing.Count + " 件出ない: " + string.Join("、", missing.Take(20)));
    }

    [Test]
    public static void Req138_UserCandidates_AcceptNewEndings()
    {
        // 利用者の candidates.txt と同じ読み込み (AddText) の語にも効く。同じ読みの漢字の語は足さない
        var own = new CandidateDictionary();
        own.AddText("てすとご TestWord 試験語");
        Assert.Equal("TestWordでは", string.Join("|", own.Lookup("てすとごでは")), "利用者の補助辞書");
    }

    [Test]
    public static void Req138_Guards_StayTheSame()
    {
        var dictionary = CandidateDictionary.Load(null);
        // 今までの語尾は、中身も順番も同じ (英字を含まない語・絵文字も残る)
        foreach (var reading in new[] { "りなっくす", "はし", "えがお" })
            foreach (var ending in new[] { "を", "は", "で", "です", "から" })
                Assert.Equal(string.Join("|", dictionary.Lookup(reading).Select(w => w + ending)), string.Join("|", dictionary.Lookup(reading + ending)), reading + ending);
        foreach (var (reading, longer) in new[] { ("えふでは", "えふで"), ("しーとは", "しーと"), ("ぽすとは", "ぽすと") })
            Assert.Equal(string.Join("|", dictionary.Lookup(longer).Select(w => w + "は")), string.Join("|", dictionary.Lookup(reading)), reading + ": 長い語が先");
        // 新しい語尾で足すのは英字の語だけ。漢字・絵文字・顔文字は足さない (あくまでも に 😈 を出さない)
        foreach (var reading in new[] { "はしでは", "とうてんでは", "えがおでは", "あくまでも", "いかにも", "からには", "なかにも", "おねがいでした", "がっくりでした", "おやすみでは" })
            Assert.Equal("", string.Join("|", dictionary.Lookup(reading)), reading);
        // 2 文字以下の読みには足さない (何でも・足すには・ピントは に、NaNでも・TASには・pingとは を付けない)
        foreach (var reading in new[] { "なんでも", "なんにも", "たすには", "あいとは", "ぴんとは", "ででは", "でには" })
            Assert.Equal("", string.Join("|", dictionary.Lookup(reading)), reading);
        // 語尾でない続きには足さない
        foreach (var reading in new[] { "りなっくすではない", "りなっくすだったら", "りなっくすでし", "りなっくすしんだった", "では", "でも" })
            Assert.True(!dictionary.Lookup(reading).Any(w => w.StartsWith("Linux", StringComparison.Ordinal) || w.EndsWith("では", StringComparison.Ordinal)), reading + ": " + string.Join("|", dictionary.Lookup(reading)));
        // Enter の確定・Space のあと Enter の確定は変わらない
        foreach (var (typed, expected) in new[] { ("rinakkusudeha\n", "りなっくすでは"), ("rinakkusudeha \n", "りなっくすでは"), ("nandemo \n", "なんでも") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(expected, k.Host.Document.TrimEnd(), typed.Replace("\n", "⏎"));
        }
    }
}
