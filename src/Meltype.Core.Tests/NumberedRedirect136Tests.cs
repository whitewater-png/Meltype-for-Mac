// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 136: コード系アプリ (ターミナル) の日本語入力中に、語の頭の「数字 1 つ + > &lt;」で始まるリダイレクト (2>&amp;1・2>/dev/null・2> err.log) を、打ったままの半角で確定する。
/// 変えるのは記号の幅と、後ろのパス・変数を守ることだけで、後ろの語の英語 / 日本語は変えない (2>すし は ＞ のまま)。
/// 後ろが数字の形 (2>1)、語の頭でない所、一般アプリ、判定の強さ「手動」、かな入力では今までどおり。
/// </summary>
internal static class NumberedRedirect136Tests
{
    private static CompositionTests.Keyboard Keyboard(string? before, bool codeApp = true, DetectionLevel level = DetectionLevel.Balanced)
    {
        var k = new CompositionTests.Keyboard { CodeApp = codeApp, Level = level };
        k.Host.PrecedingText = before;
        return k;
    }

    private static string Commit(string typed, string? before = null, bool codeApp = true, DetectionLevel level = DetectionLevel.Balanced)
    {
        var k = Keyboard(before, codeApp, level);
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>要件書の「数えた結果」の、数字で始まる形。</summary>
    private static readonly string[] Redirects =
    [
        "2>&1", "1>&2", "2>&-", "3>&1", "2>/dev/null", "1>/dev/null", "2>>/dev/null", "2>err.log", "2>>err.log", "2>/tmp/err.log", "2>~/err.log", "2>./err.log",
        "2>$LOG", "2>log", "2>error", "2>|err.log", "0<out.txt", "3<out.txt", "2> err.log", "2>> err.log", "2> /dev/null", "2>&1|less", "2>&1;", "2>/dev/null;", "2>/dev/null)",
    ];

    [Test]
    public static void Req136_CodeApp_Redirects_StayAsTyped()
    {
        foreach (var before in new[] { "make ", "ls -la ", "cat /tmp/a.log ", "echo \"エラー\" ", "cat メモ.txt ", null })
            foreach (var typed in Redirects)
                Assert.Equal(typed, Commit(typed, before), $"前が「{before}」の {typed}");
    }

    /// <summary>記号のすぐ後ろは語の頭: パスの中のローマ字 (kekka) も打ったまま。2>&amp;1 に続くシェルの記号も半角。</summary>
    [Test]
    public static void Req136_CodeApp_AfterRedirect_PathsAndShellSymbols_StayAsTyped()
    {
        foreach (var typed in new[] { "2>/tmp/kekka.txt", "2>>~/kekka.log", "2>./kekka.txt", "2>../kekka", "2>$HOME/kekka", "2>.env", "2>&1&", "2>&1&&ls", "2>&1>log", "2>&1>/dev/null", "2>&1</dev/null", "2>&1)\"", "2>&1'", "2>&1`", "2>&", "2>/", "2>~/", "2>../", "2<<EOF", "2<>err.log", "1<>/tmp/a" })
            Assert.Equal(typed, Commit(typed, "make "), typed);
        Assert.Equal("2>&1を", Commit("2>&1wo", "make "), "後ろの日本語は日本語のまま");
        Assert.Equal("2>/dev/null)を", Commit("2>/dev/null)wo", "("), "確定済みの ( の後ろでは、パスは閉じの ) まで (K77)");
    }

    [Test]
    public static void Req136_CodeApp_SpaceAfterRedirect_CommitsWithSpace()
    {
        foreach (var typed in new[] { "2>", "2>>", "2>&1", "2>/dev/null" })
        {
            var k = Keyboard("make ");
            k.Type(typed + " ");
            Assert.Equal(typed + " ", k.Host.Document, $"{typed} + Space は空白つきで確定する");
            Assert.True(string.IsNullOrEmpty(k.Showing), $"{typed} + Space で変換が始まらない (実際: {k.Showing})");
        }
    }

    /// <summary>設定「Tab で変換」が ON なら、後ろに日本語が続く形の Tab は、今までどおり変換を始める (数字と記号の区間に保護の印を付けると、確定してしまう)。</summary>
    [Test]
    public static void Req136_CodeApp_TabConversion_StillConvertsJapanese()
    {
        var k = Keyboard("make ");
        k.TabConversion = true;
        k.Type("2>&1kekka");
        k.Press(VirtualKeys.Tab);
        Assert.Equal("", k.Host.Document, "Tab で確定しない");
        Assert.Equal("2>&1けっか", k.Showing, "変換が始まる");
    }

    [Test]
    public static void Req136_CodeApp_ShownIsWhatIsCommitted()
    {
        foreach (var typed in Redirects.Where(r => !r.Contains(' ')).Concat(["2>/", "2>~/", "2>&", "2>1", "2>=1", "2>ringo", "2>sushi", "0<x", "10>5", "2>.zoverdesu", "0<.tmux.confha"]))
        {
            var k = Keyboard("make ");
            k.Type(typed);
            var shown = k.Showing;
            k.Type("\n");
            Assert.Equal(shown, k.Host.Document, $"{typed} の見え方と確定");
        }
    }

    /// <summary>コード系アプリでも、リダイレクトと言い切れない形は、一般アプリと同じ (全角) のまま。</summary>
    [Test]
    public static void Req136_CodeApp_OtherShapes_StayAsBefore()
    {
        foreach (var (typed, expected) in new[] { ("2>1", "2＞1"), ("1<2", "1＜2"), ("3>2>1", "3＞2＞1"), ("2>=1", "2＞＝1"), ("2>-1", "2＞ー1"), ("2>ringo", "2＞りんご"), ("0<x", "0＜x"), ("0<a", "0＜あ"), ("2>A", "2＞A"), ("0<idx<10", "0＜idx＜10"), ("10>5", "10＞5"), ("12>err.log", "12＞err.log"), ("2>&a", "2＞＆あ"), ("1>&2log_file", "1＞＆2log_file"), ("2>~sushi", "2＞～すし"), ("2>.desu", "2＞。です"), ("2>.sa", "2＞。さ") })
            Assert.Equal(expected, Commit(typed), typed);
    }

    /// <summary>後ろの語の英語 / 日本語は変えない。英語とも日本語とも読める語 (すし・のて) は日本語のまま (記号も今までどおり)、英字のまま残る語 (count) は記号の幅だけ変わる。</summary>
    [Test]
    public static void Req136_CodeApp_WordsAfterRedirect_KeepTheirLanguage()
    {
        foreach (var word in new[] { "sushi", "note", "sensei", "karaoke", "ringo", "data", "game", "site", "err", "count", "windows", "windowsapuri", "Windowsno", "log", "ok", "tempura" })
        {
            var code = Commit("2>" + word, "make ");
            var general = Commit("2>" + word, "make ", codeApp: false);
            Assert.Equal(general, code.Replace('>', '＞'), $"2>{word} の語の読み方は一般アプリと同じ");
            Assert.Equal(general["2＞".Length..] == word, code.StartsWith("2>", StringComparison.Ordinal), $"2>{word} の記号は、語が打ったまま残るときだけ半角");
        }
        Assert.Equal("0<count<10のときは", Commit("0<count<10 no toki ha"), "不等式");
        Assert.Equal("2＞すしです", Commit("2>sushi desu"), "日本語の文");
    }

    /// <summary>ドットファイルの名前のすぐ後ろに日本語が続いても、名前の字は打ったまま (先頭の区間でなくなるので、打ち間違いの直しが r や f を消していた。査読で見つかった)。</summary>
    [Test]
    public static void Req136_CodeApp_DotFileThenJapanese_KeepsTheName()
    {
        Assert.Equal("2>.zoverです", Commit("2>.zoverdesu", "make "), "2>.zoverdesu");
        Assert.Equal("0<.tmux.confは", Commit("0<.tmux.confha", "make "), "0<.tmux.confha");
    }

    /// <summary>設定「かな + w を笑いにする」が ON なら、記号の後ろの new も ね + w (査読で見つかった)。</summary>
    [Test]
    public static void Req136_CodeApp_LaughterAfterKana_StaysJapanese()
    {
        foreach (var (typed, expected) in new[] { ("2>new", "2＞ねw"), ("2>saw", "2＞さw"), ("2>&1new", "2>&1ねw"), ("2>err.log", "2>err.log") })
        {
            var k = Keyboard("make ");
            k.LaughterAfterKana = true;
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    /// <summary>カスタムローマ字表で ; などに別のかなを割り当てていれば、その記号はかなのまま (査読で見つかった)。</summary>
    [Test]
    public static void Req136_CodeApp_CustomTableSymbols_KeepTheirKana()
    {
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = Detection.RomajiTable.Parse(";\tから\n-\tおん\n");
        romaji.CustomTable = () => table;
        try
        {
            Assert.Equal("2>&1からを", Commit("2>&1;wo", "make "), "; → から");
            Assert.Equal("2＞＆おん", Commit("2>&-", "make "), "- → おん (番号をつなぐ形と見ない)");
            Assert.Equal("2>&1", Commit("2>&1", "make "), "割り当てていない記号");
        }
        finally { romaji.CustomTable = previous; }
    }

    [Test]
    public static void Req136_NotWordStart_GeneralApp_Manual_StayAsBefore()
    {
        Assert.Equal("2＞＆1", Commit("2>&1", "今日は"), "日本語を確定した直後 (語の頭でない)");
        Assert.Equal("2＞＆1", Commit("2>&1", "make ", codeApp: false), "一般アプリ");
        Assert.Equal("2＞/でv/null", Commit("2>/dev/null", "make ", codeApp: false), "一般アプリのパス");
        Assert.Equal("2＞＆1", Commit("2>&1", "make ", level: DetectionLevel.Manual), "判定の強さ「手動」");
        // かな入力では、2 と Shift+. は ふ と 。 のキー
        Assert.Equal(KanaKeys(codeApp: false), KanaKeys(codeApp: true), "かな入力");
    }

    private static string? KanaKeys(bool codeApp)
    {
        var k = Keyboard("make ", codeApp);
        k.Kana = true;
        k.TypeKeys((0x32, false), (0xBE, true));
        return k.Showing;
    }

    /// <summary>数字・記号・英字・_ を混ぜた乱数の打鍵で、例外が出ずに確定する (試作は 1>&amp;2log_file で例外を出した。乱数に _ を入れていなかったので、査読で見つかった)。</summary>
    [Test]
    public static void Req136_CodeApp_RandomKeys_DoNotThrow()
    {
        const string pool = "012>><<&&|/.~$-\"'`=;)(_aiueoknrstlgABN";
        var random = new Random(136);
        for (var i = 0; i < 3000; i++)
        {
            var typed = random.Next(10) + (random.Next(2) == 0 ? ">" : "<") + string.Concat(Enumerable.Range(0, random.Next(0, 9)).Select(_ => pool[random.Next(pool.Length)]));
            var k = Keyboard("make ");
            k.Type(typed);
            Assert.True(k.Showing is { Length: > 0 }, $"{typed} の見え方がある");
            k.Type("\n");
            Assert.True(k.Host.Document.Length > 0 && string.IsNullOrEmpty(k.Showing), $"{typed} が確定する");
        }
    }
}
