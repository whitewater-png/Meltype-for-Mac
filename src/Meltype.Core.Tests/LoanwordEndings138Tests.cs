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

    // ---- 追補: 変換中の Delete (要件 072) で、普通の語が英単語に置き換わらない

    /// <summary>表どおりに、文節を分けずに返す偽のエンジン。本物の変換エンジンも、何度でも・インスタでは は 1 つの文節で返す。</summary>
    private sealed class OneClauseConverter(params (string Reading, string Text)[] table) : IKanjiConverter
    {
        public string? Convert(string hiragana) => table.FirstOrDefault(x => x.Reading == hiragana).Text;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            Convert(hiragana) is { } text ? [new(hiragana, text)] : null;
    }

    private static List<string> Candidates(CompositionTests.Keyboard k) => k.Host.View!.Candidates.ToList();

    [Test]
    public static void Req138_Delete_KeepsTheWord_WhenOnlyAddedEnglishWordsRemain()
    {
        // 何度でも を外すと、残りは 138 で足した NANDでも と、かなだけ。138 の前と同じように、外さない
        foreach (var (endingKeys, ending) in NewEndings)
        {
            var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter(("なんど" + ending, "何度" + ending)));
            k.Type("nanndo" + endingKeys + " ");
            var before = Candidates(k);
            Assert.Equal("何度" + ending, before[0], "前提: 先頭");
            Assert.True(before.Contains("NAND" + ending), "前提: 138 の候補がある: " + string.Join("|", before));
            k.Press(0x2E);
            k.Press(0x2E); // 続けて押しても同じ
            Assert.Equal(string.Join("|", before), string.Join("|", Candidates(k)), "Delete を押しても、候補も順番も変わらない");
            Assert.True(k.Host.View?.Converting == true && k.Host.View.SelectedIndex == 0, "変換中のまま、先頭を選んでいる");
            k.Press(VirtualKeys.Return);
            k.Type("nanndo" + endingKeys + " ");
            Assert.Equal("何度" + ending, Candidates(k)[0], "打ち直しても、先頭は同じ");
        }
    }

    [Test]
    public static void Req138_Delete_CountsNoneOfTheAddedEnglishWords()
    {
        // 英単語が 2 つある読み (いーぶい → EV・eV) でも、2 つ目を「残っている語」に数えない
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter(("いーぶいでは", "言い分では")));
        k.Type("i-buideha ");
        var before = Candidates(k);
        Assert.True(before[0] == "言い分では" && before.Contains("EVでは") && before.Contains("eVでは"), "前提: " + string.Join("|", before));
        k.Press(0x2E);
        Assert.Equal(string.Join("|", before), string.Join("|", Candidates(k)), "Delete を押しても変わらない");
        // 数えないのは、138 で足す候補だけ (同梱の辞書に無い英字の語・前からある語尾・2 文字の読みは、今までどおり数える)
        var dictionary = CandidateDictionary.Load(null);
        foreach (var (reading, text, added) in new[] { ("いーぶいでは", "eVでは", true), ("なんどでも", "NANDでも", true), ("なんどでも", "ABCでも", false), ("なんどでも", "何度でも", false), ("なんども", "NANDも", false), ("なんでも", "NaNでも", false) })
            Assert.Equal(added, dictionary.IsAsciiWordWithEnding(reading, text), reading + " → " + text);
    }

    [Test]
    public static void Req138_HiddenWord_ComesBack_WhenOnlyAddedEnglishWordsRemain()
    {
        // 何度でも を、ほかに普通の語が残っていたときに外した後で、その語が無くなった (登録を消したなど) 状態。残りが英単語とかなだけなら、外した語を戻す
        var hidden = new HiddenConversions();
        hidden.Add("なんどでも", "何度でも");
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter(("なんどでも", "何度でも")), hidden: hidden);
        k.Type("nanndodemo ");
        Assert.Equal("何度でも", Candidates(k)[0], "英単語を先頭にしない: " + string.Join("|", Candidates(k)));
    }

    [Test]
    public static void Req138_Delete_LiveConversion_DoesNotTurnIntoTheEnglishWord()
    {
        // 実機で見つけた形: Delete を 1 回押すと、次からは打っただけで NANDでも と出ていた
        var k = new CompositionTests.Keyboard(live: true, history: new ConversionHistory(null), converter: new OneClauseConverter(("なんどでも", "何度でも")));
        k.Type("nanndodemo");
        Assert.Equal("何度でも", k.Showing, "前提: ライブ変換の表示");
        k.Press(VirtualKeys.Space);
        k.Press(0x2E);
        k.Press(VirtualKeys.Back); // かなに戻る (ライブ変換の表示)
        Assert.Equal("何度でも", k.Showing, "Delete の後のライブ変換の表示");
        k.Press(VirtualKeys.Return);
        Assert.Equal("何度でも", k.Host.Document, "Enter の確定");
    }

    [Test]
    public static void Req138_Delete_StillHides_WhenAnotherWordRemains()
    {
        // 守り: 英単語の候補があっても、ほかに普通の語が残るなら、今までどおり外す。次の先頭は英単語ではなく、普通の語
        var dictionary = new UserDictionary(null);
        dictionary.Add("なんどでも", "南都でも");
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter(("なんどでも", "何度でも")), userDictionary: dictionary);
        k.Type("nanndodemo ");
        Assert.Equal("南都でも", Candidates(k)[0], "前提: 登録した語が先頭");
        k.Press(0x2E);
        Assert.True(!Candidates(k).Contains("南都でも"), "登録した語は外れる: " + string.Join("|", Candidates(k)));
        Assert.Equal("何度でも", Candidates(k)[0], "次の先頭は、変換エンジンの答え");
        k.Press(0x2E);
        Assert.Equal("何度でも", Candidates(k)[0], "残りが英単語とかなだけになったら、外さない");
    }

    [Test]
    public static void Req138_Delete_OldEndings_StayTheSame()
    {
        // 守り: 138 の前からある語尾 (も・を) と語だけの動きは、この追補では変えない (外れて、英単語が先頭に来る)
        foreach (var (keys, reading, text, english) in new[] { ("nanndomo", "なんども", "何度も", "NANDも"), ("nanndowo", "なんどを", "何度を", "NANDを"), ("nanndo", "なんど", "何度", "NAND") })
        {
            var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter((reading, text)));
            k.Type(keys + " ");
            Assert.Equal(text, Candidates(k)[0], "前提: 先頭");
            k.Press(0x2E);
            Assert.Equal(english, Candidates(k)[0], reading + " で Delete を押した後の先頭");
        }
    }
}
