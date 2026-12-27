// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 141 (案 A): 英語の区間のすぐ後ろの数字 (file1 の 1) は、覚えた変換 (1 → ①) と文脈の規則で 1 番目を替えない。覚えた字は 2 番目に出る。
/// 数字だけ・英字の前 (3D)・日本語とつながる数字 (1月) は、今までどおり覚えた変換を使う。
/// </summary>
internal static class LearnedDigits141Tests
{
    /// <summary>本物の変換エンジンと同じく、数字と日本語を別の文節にする (1をみる → 1|を見る、1がつ → 1|月、の1 → の|1)。</summary>
    private sealed class SplittingConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
        {
            ["をみる"] = "を見る", ["がつ"] = "月", ["がつに"] = "月に", ["かいめに"] = "回目に", ["でけんさく"] = "で検索", ["えくせるで"] = "Excelで",
        };

        public string? Convert(string hiragana) => Words.GetValueOrDefault(hiragana);

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            var digits = hiragana.TakeWhile(char.IsAsciiDigit).Count();
            if (digits > 0 && Words.TryGetValue(hiragana[digits..], out var word)) return [new(hiragana[..digits], hiragana[..digits]), new(hiragana[digits..], word)];
            if (hiragana.Length > 1 && hiragana[0] == 'の' && hiragana.Skip(1).All(char.IsAsciiDigit)) return [new("の", "の"), new(hiragana[1..], hiragana[1..])];
            return Words.TryGetValue(hiragana, out var whole) ? [new(hiragana, whole)] : null;
        }
    }

    private static ConversionHistory Learned(params (string Reading, string Text)[] pairs)
    {
        var history = new ConversionHistory(null);
        foreach (var (reading, text) in pairs.Length > 0 ? pairs : [("1", "①"), ("2", "②"), ("3", "③"), ("4", "④"), ("8", "⑧"), ("15", "１５")]) history.Remember(reading, text);
        return history;
    }

    private static CompositionTests.Keyboard Keyboard(ConversionHistory history, bool live = false, bool code = false, UserDictionary? dictionary = null, ContextRules? rules = null) =>
        new(live: live, history: history, converter: new SplittingConverter(), moreCandidates: reading => reading == "1" ? ["1", "一", "①", "１"] : [], userDictionary: dictionary, contextRules: rules) { CodeApp = code };

    private static string Type(string typed, bool live = false, bool code = false, ConversionHistory? history = null)
    {
        var k = Keyboard(history ?? Learned(), live, code);
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>Shift を押したまま矢印を押す (文節を伸ばす・縮める)。</summary>
    private static void Resize(CompositionTests.Keyboard k, int arrow)
    {
        k.Key(VirtualKeys.LShift);
        k.Press(arrow);
        k.Key(VirtualKeys.LShift, up: true);
    }

    [Test]
    public static void Req141_DigitsAfterEnglish_StayAsTyped()
    {
        foreach (var code in new[] { false, true })
            foreach (var (typed, expected) in new[] { ("file1 wo", "file1を"), ("iphone1 no", "iphone1の"), ("iphone15 wo", "iphone15を"), ("utf-8 no", "utf-8の"), ("port:1 no", "port:1の"), ("A4 no", "A4の"), ("mp3 wo", "mp3を"), ("part1of3 no", "part1of3の") })
                Assert.Equal(expected, Type(typed, code: code), typed);
        // カスタムローマ字表で数字を出すキーを作っていても同じ
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = RomajiTable.Parse("la\t1\n");
        romaji.CustomTable = () => table;
        try { Assert.Equal("google1を", Type("googlela wo"), "カスタムローマ字表の la → 1"); }
        finally { romaji.CustomTable = previous; }
    }

    [Test]
    public static void Req141_TerminalArguments_KeepDigitsAndSpaces()
    {
        foreach (var typed in new[] { "ssh web1 ls", "echo file1 file2 file3", "cp file1 file2", "git log HEAD~3 x" }) Assert.Equal(typed, Type(typed, code: true), typed);
    }

    [Test]
    public static void Req141_LiveConversion_NeverShowsTheLearnedDigit()
    {
        var k = Keyboard(Learned(), live: true);
        foreach (var c in "file1womiru")
        {
            k.Type(c.ToString());
            Assert.True(k.Showing?.Contains('①') != true, $"打っている途中: {k.Showing}");
        }
        k.Type("\n");
        Assert.Equal("file1を見る", k.Host.Document);
    }

    [Test]
    public static void Req141_LiveConversion_CacheIsNotSharedWithStandaloneDigits()
    {
        var k = Keyboard(Learned(), live: true);
        k.Type("1womiru");
        Assert.Equal("①を見る", k.Showing, "英字とくっついていなければ、今までどおり");
        k.Press(VirtualKeys.Escape);
        k.Type("file1womiru");
        Assert.Equal("file1を見る", k.Showing, "同じ読みを先に変換していても");
        k.Press(VirtualKeys.Escape);
        k.Type("1womiru");
        Assert.Equal("①を見る", k.Showing, "逆の順でも");
    }

    /// <summary>文節を伸び縮みさせて引き直した後も同じ。「変換後も続けて入力」で固定した文節の中でも同じ。</summary>
    [Test]
    public static void Req141_ResizedClause_StaysAsTyped()
    {
        // 縮める前の文節 (1を) にも、覚えた変換がある
        var k = Keyboard(Learned(("1", "①"), ("1を", "壱を")));
        k.Type("file1wo ");
        Assert.Equal("file壱を", k.Showing, "前提: かなが付いた文節は、今までどおり");
        k.Press(VirtualKeys.Right);
        Resize(k, VirtualKeys.Left);
        Assert.Equal("file1を", k.Showing);

        k = Keyboard(Learned(), live: true);
        k.Continue = true;
        k.Type("file1womiru kakunin ");
        Assert.Equal("file|1|を見る|かくにん", string.Join("|", k.Host.View!.Clauses!), "前提: file1を見る は固定した文節");
        k.Press(VirtualKeys.Left);
        k.Press(VirtualKeys.Left);
        Resize(k, VirtualKeys.Right);
        Resize(k, VirtualKeys.Left);
        Assert.Equal("file|1|を見る|かくにん", string.Join("|", k.Host.View!.Clauses!), "固定した文節を伸ばして、縮める");
    }

    /// <summary>ATOK スタイルの ↓ で、前の英字だけを確定した (部分確定) 後も、残った数字の扱いは変わらない。</summary>
    [Test]
    public static void Req141_AfterPartialCommit_StaysAsTyped()
    {
        var learned = Learned(("1", "１"));
        var k = Keyboard(learned);
        k.TokMode = true;
        k.Type("file1womiru ");
        k.Press(VirtualKeys.Down);
        Assert.Equal("file", k.Host.Document, "前提: ↓ で英字だけを確定");
        Assert.Equal("1を見る", k.Showing);
        for (var i = 0; i < 6 && k.Showing != "一を見る"; i++) k.Type(" ");
        k.Type("\n");
        Assert.Equal("file一を見る", k.Host.Document, "選んだその場では入る");
        Assert.Equal("１", learned.Get("1"), "選び直しても、1 だけの学習は変わらない");
    }

    [Test]
    public static void Req141_ReconvertedSelection_StaysAsTyped()
    {
        foreach (var (selected, expected) in new[] { ("file1 wo miru", "file1を見る"), ("file 1 wo miru", "file ①を見る") })
        {
            var k = Keyboard(Learned());
            Assert.True(k.Controller.ReconvertRomaji(selected), selected + ": 再変換できる");
            k.Controller.Pump();
            Assert.Equal(expected, k.Showing, selected);
        }
        // ローマ字でない文を選んだとき (読みに戻してから変換する)
        var kana = Keyboard(Learned());
        Assert.True(kana.Controller.ReconvertKana("file1をみる", "file①を見る"), "再変換できる");
        kana.Controller.Pump();
        Assert.Equal("file1を見る", kana.Showing);
    }

    /// <summary>規則が替えた字も、覚えた変換と同じ (利用者の contexts.txt に、読みが数字だけの行があるとき)。</summary>
    [Test]
    public static void Req141_ContextRule_DoesNotReplaceDigitsAfterEnglish()
    {
        var rules = new ContextRules();
        rules.AddText("1 ① : を見る\n");
        foreach (var live in new[] { false, true })
        {
            var k = Keyboard(new ConversionHistory(null), live, rules: rules);
            k.Type("file1womiru ");
            Assert.Equal("file1を見る", k.Showing, "英字の後ろ");
            k = Keyboard(new ConversionHistory(null), live, rules: rules);
            k.Type("1womiru ");
            Assert.Equal("①を見る", k.Showing, "数字だけなら、今までどおり");
        }
        // 登録語で読みが割れると、同じ文節に規則が 2 回当たる
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("をみる", "を観る") is null, "登録できる");
        rules.AddText("1 ① : 手順\n");
        foreach (var (typed, expected) in new[] { ("file1womiru ", "file1を観る"), ("1womiru ", "①を観る") })
        {
            var k = Keyboard(new ConversionHistory(null), dictionary: words, rules: rules);
            k.Host.PrecedingText = "手順";
            k.Type(typed);
            Assert.Equal(expected, k.Showing, "登録語と手がかり: " + typed);
        }
    }

    [Test]
    public static void Req141_LearnedConversion_IsSecond()
    {
        var k = Keyboard(Learned(("1", "１")));
        k.Type("file1 ");
        k.Press(VirtualKeys.Right);
        Assert.Equal("1|１|一|①", string.Join("|", k.Host.View!.Candidates.Take(4)));
        k.Type(" \n");
        Assert.Equal("file１", k.Host.Document, "Space 1 回で選べる");
    }

    /// <summary>英字の後ろで選び直した字は、その場だけ: 数字だけの学習を、増やしも消しもしない。Delete (fn+delete) で忘れさせるのは、今までどおり。</summary>
    [Test]
    public static void Req141_ChoiceBesideEnglish_IsNeitherLearnedNorForgotten()
    {
        var empty = new ConversionHistory(null);
        var k = Keyboard(empty);
        k.Type("file1 ");
        k.Press(VirtualKeys.Right);
        for (var i = 0; i < 6 && k.Showing != "file①"; i++) k.Type(" ");
        k.Type("\n");
        Assert.Equal("file①", k.Host.Document, "選んだその場では入る");
        Assert.True(empty.Get("1") is null, "1 だけの変換としては覚えない");

        var learned = Learned(("1", "①"));
        k = Keyboard(learned);
        k.Type("file1 ");
        k.Press(VirtualKeys.Right);
        k.Press(VirtualKeys.Down);
        k.Press(VirtualKeys.Up);
        k.Type("\n");
        Assert.Equal("file1", k.Host.Document);
        Assert.Equal("①", learned.Get("1"), "英字の後ろで 1 に戻しても、1 だけの学習は消えない");

        k = Keyboard(learned);
        k.Type("file1 ");
        k.Press(VirtualKeys.Right);
        k.Press(VirtualKeys.Down);
        Assert.Equal("file①", k.Showing, "前提: 2 番目の ① を選んでいる");
        k.Press(0x2E);
        Assert.Equal("file1", k.Showing, "Delete の後");
        Assert.True(learned.Get("1") is null, "Delete は、選んでいる字の学習を忘れさせる");
    }

    [Test]
    public static void Req141_StandaloneDigits_KeepTheLearnedConversion()
    {
        Assert.Equal("①", Type("1 "));
        Assert.Equal("１５", Type("15 "));
        Assert.Equal("①", Type("1 ", code: true), "ターミナルでも");
        Assert.Equal("①googleで検索", Type("1 googledekensaku", live: true), "先に変換した ① の後ろに英字を続けても、選んだまま");
        var k = Keyboard(Learned(), live: true);
        k.Continue = true;
        k.Type("1 googledekensaku ");
        Assert.Equal("①googleで検索", k.Showing, "変換後も続けて入力する設定でも");
    }

    /// <summary>「変換後も続けて入力」で固定した文節は、確定した文字と同じ扱い: 後ろに英字を続けても、覚える・忘れるは今までどおり。</summary>
    [Test]
    public static void Req141_FixedClauses_LearnAndForgetAsBefore()
    {
        var history = Learned(("1", "①"));
        var k = Keyboard(history, live: true);
        (k.Continue, k.TypeDigits) = (true, true);
        k.Type("1 googledekensaku ");
        k.Press(VirtualKeys.Left);
        k.Type(" \n");
        Assert.Equal("1googleで検索", k.Host.Document);
        Assert.True(history.Get("1") is null, "1 番目に出た ① を 1 に戻して確定したら、忘れる");
        history = new ConversionHistory(null);
        k = Keyboard(history, live: true);
        (k.Continue, k.TypeDigits) = (true, true);
        k.Type("google");
        k.Press(VirtualKeys.Return);
        k.Type("kyouha 1 ");
        for (var i = 0; i < 6 && k.Showing?.EndsWith('①') != true; i++) k.Type(" ");
        k.Type("\n");
        Assert.Equal("①", history.Get("1"), "数字だけを打って選んだ字は、覚える");
    }

    [Test]
    public static void Req141_DigitsBeforeEnglish_KeepTheLearnedConversion()
    {
        foreach (var (typed, expected) in new[] { ("3Dwo tukau", "③Dをつかう"), ("4Kno", "4Kの"), ("4Kno e", "④Kのえ") }) Assert.Equal(expected, Type(typed), typed);
        var k = Keyboard(Learned());
        k.Type("1googledekensaku ");
        Assert.Equal("①googleで検索", k.Showing);
    }

    [Test]
    public static void Req141_DigitsWithJapanese_KeepTheLearnedConversion()
    {
        foreach (var (typed, expected) in new[] { ("1gatuni", "①月に"), ("2kaimeni", "②回目に"), ("kyou1gatu", "きょう1がつ") }) Assert.Equal(expected, Type(typed, live: true), typed);
        Assert.Equal("APIの①", Type("APIno1 "), "英字の後ろの日本語につながる数字も、日本語とつながる数字");
    }

    /// <summary>かなで打った語の変換結果が英字で始まっても (えくせる → Excel)、英語の区間ではない (①Excel)。</summary>
    [Test]
    public static void Req141_JapaneseReadingShownInLetters_KeepsTheLearnedConversion()
    {
        Assert.Equal("①Excelで", Type("1ekuserude", live: true));
        var k = Keyboard(Learned());
        k.Type("1ekuserude ");
        Assert.Equal("①Excelで", k.Showing);
    }

    [Test]
    public static void Req141_AfterCommittedEnglish_KeepsTheLearnedConversion()
    {
        Assert.Equal("きょうはAPI①", Type("kyouhaAPI\n1 "), "数字だけを打って変換したら、前の文字に関係なく、選んだ字");
        Assert.Equal("file①を見る", Type("file\n1womiru", live: true));
        Assert.Equal("file ①を見る", Type("file 1womiru", live: true));
    }

    /// <summary>替えないのは、数字だけの文節。英字の後ろの日本語や、数字とかなが 1 つになった文節は、今までどおり覚えた変換を使う。</summary>
    [Test]
    public static void Req141_JapaneseAfterEnglish_KeepsTheLearnedConversion()
    {
        foreach (var live in new[] { false, true })
            foreach (var (reading, text, typed, expected) in new[] { ("をみる", "を観る", "filewomiru ", "fileを観る"), ("1の", "一の", "file1no ", "file一の") })
            {
                var k = Keyboard(Learned((reading, text)), live);
                k.Type(typed);
                Assert.Equal(expected, k.Showing, typed);
            }
    }

    /// <summary>辞書のファイルに書いた、読みが数字だけの語 (画面からは登録できない) は、覚えた変換ではないので今までどおり。</summary>
    [Test]
    public static void Req141_RegisteredDigits_KeepTheRegisteredWord()
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "userdict.txt");
            File.WriteAllText(path, "110\t警察\n", new UTF8Encoding(false));
            foreach (var (typed, expected) in new[] { ("file110 ", "file警察"), ("file110womiru ", "file警察を見る"), ("110 ", "警察") })
                foreach (var live in new[] { false, true })
                {
                    var k = Keyboard(new ConversionHistory(null), live, dictionary: new UserDictionary(path, builtIn: false));
                    k.Type(typed);
                    Assert.Equal(expected, k.Showing, typed);
                }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public static void Req141_WithoutLearning_NothingChanges()
    {
        foreach (var (typed, expected) in new[] { ("v1 wo", "v1を"), ("3.0", "3.0"), ("2026nen", "2026ねん"), ("head -n 1 memo.txt", "head -n 1 memo.txt") })
        {
            Assert.Equal(expected, Type(typed, history: new ConversionHistory(null)), typed);
            Assert.Equal(expected, Type(typed), typed + " (覚えていても)");
        }
        foreach (var (typed, expected) in new[] { ("file1 wo", "file1を"), ("file1womiru", "file1を見る"), ("1gatuni", "1月に"), ("3Dwo tukau", "3Dをつかう") }) Assert.Equal(expected, Type(typed, live: true, history: new ConversionHistory(null)), typed);
    }
}
