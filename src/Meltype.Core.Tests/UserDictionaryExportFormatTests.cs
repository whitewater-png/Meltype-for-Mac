// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// ユーザー辞書の書き出しの形式を選ぶ (要件 109): Microsoft IME (今までどおり)・Google 日本語入力 (UTF-8)・macOS のテキスト置換 (XML の plist)。
/// テキスト置換の plist を macOS (PropertyListSerialization) が読めるかは、辞書アプリの self-test と Mac 実機で確かめる。
/// </summary>
internal static class UserDictionaryExportFormatTests
{
    private static readonly UserWord[] Two = [new("ゆきしろ", "雪代"), new("めるたいぷ", "Meltype")];

    /// <summary>Microsoft IME の形式の書き出しの、日時の行を除いた中身 (要件 109 の前の UserDictionaryFile.Export と同じ文字列)。</summary>
    private const string MsImeExpected =
        "!Microsoft IME Dictionary Tool\r\n!Version:\r\n!Format:WORDLIST\r\n!User Dictionary Name: Meltype\r\n!Output File Name:\r\n!DateTime:<日時>\r\n\r\n"
        + "ゆきしろ\t雪代\t名詞\r\nめるたいぷ\tMeltype\t名詞\r\n";

    private static string MsImeText(byte[] bytes)
    {
        Assert.True(bytes is [0xFF, 0xFE, ..], "UTF-16 LE の BOM で始まる");
        var text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        Assert.True(Regex.IsMatch(text, @"!DateTime:\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}\r\n"), "日時は西暦の固定書式");
        return Regex.Replace(text, @"!DateTime:[^\r]*\r\n", "!DateTime:<日時>\r\n");
    }

    [Test]
    public static void Export_MsIme_IsTheSameAsBefore()
    {
        // 前からの書き出し (形式の引数なし) は今までと同じ文字列
        Assert.Equal(MsImeExpected, MsImeText(UserDictionaryFile.Export(Two)), "前からの Export の中身は変わらない");
        // 形式を選ぶ書き出しの Microsoft IME も、同じ文字列。飛ばす語は無い
        var bytes = UserDictionaryFile.Export(Two, UserDictionaryExportFormat.MsIme, out var written, out var skipped);
        Assert.Equal(MsImeExpected, MsImeText(bytes), "形式に MsIme を選んでも同じ中身");
        Assert.Equal(2, written, "2 語");
        Assert.Equal(0, skipped, "飛ばさない");
        Assert.Equal(2, UserDictionaryFile.Parse(bytes).Words.Count, "取り込みで読める");
    }

    [Test]
    public static void Export_Google_IsUtf8TabSeparatedWithoutBom()
    {
        var bytes = UserDictionaryFile.Export(Two, UserDictionaryExportFormat.Google, out var written, out var skipped);
        Assert.True(bytes is not [0xEF, 0xBB, 0xBF, ..], "BOM は付けない");
        Assert.Equal("ゆきしろ\t雪代\t名詞\t\nめるたいぷ\tMeltype\t名詞\t\n", new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), "読み Tab 単語 Tab 名詞 Tab (コメントは空) の行");
        Assert.Equal(2, written, "2 語");
        Assert.Equal(0, skipped, "飛ばさない");
        var back = UserDictionaryFile.Parse(bytes);
        Assert.Equal("UTF-8", back.Encoding, "UTF-8 として読める");
        Assert.True(back.Words.SequenceEqual(Two) && back.Skipped == 0, "取り込みで同じ語に戻る");
        Assert.Equal(0, UserDictionaryFile.Export([], UserDictionaryExportFormat.Google, out _, out _).Length, "0 語なら空のファイル");
    }

    [Test]
    public static void Export_Google_SkipsWordsThatDoNotFitInALine()
    {
        UserWord[] words =
        [
            new("たぶ", "語\tの中のタブ"),
            new("かいぎょう", "1 行目\n2 行目"),
            new("ふっき", "行頭\r復帰"),
            new("よみ\tたぶ", "読みのタブ"),
            new("", "空の読み"),
            new("からのご", ""),
            new("さろげーと", "壊れた\uD800文字"),
            new("ゆきしろ", "雪代"),
        ];
        var bytes = UserDictionaryFile.Export(words, UserDictionaryExportFormat.Google, out var written, out var skipped);
        Assert.Equal("ゆきしろ\t雪代\t名詞\t\n", Encoding.UTF8.GetString(bytes), "1 行に収まる語だけ");
        Assert.Equal(1, written, "書いた語");
        Assert.Equal(7, skipped, "タブ・改行・CR・読みのタブ・空の読み・空の語・対になっていないサロゲートを飛ばして数える");
    }

    [Test]
    public static void Export_Plist_HasTheTextSubstitutionShape()
    {
        var bytes = UserDictionaryFile.Export(Two, UserDictionaryExportFormat.TextSubstitutionPlist, out var written, out var skipped);
        Assert.True(bytes is not [0xEF, 0xBB, 0xBF, ..], "BOM は付けない");
        var expected = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
            + "<plist version=\"1.0\">\n<array>\n"
            + "\t<dict>\n\t\t<key>phrase</key>\n\t\t<string>雪代</string>\n\t\t<key>shortcut</key>\n\t\t<string>ゆきしろ</string>\n\t</dict>\n"
            + "\t<dict>\n\t\t<key>phrase</key>\n\t\t<string>Meltype</string>\n\t\t<key>shortcut</key>\n\t\t<string>めるたいぷ</string>\n\t</dict>\n"
            + "</array>\n</plist>\n";
        Assert.Equal(expected, new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), "テキスト置換の書き出しと同じ形 (配列の各要素が phrase と shortcut の dict)");
        Assert.Equal(2, written, "2 語");
        Assert.Equal(0, skipped, "飛ばさない");
        Assert.True(ReadPlist(bytes).SequenceEqual(Two), "XML として読み直すと同じ語");

        var empty = Encoding.UTF8.GetString(UserDictionaryFile.Export([], UserDictionaryExportFormat.TextSubstitutionPlist, out var none, out _));
        Assert.True(empty.EndsWith("<plist version=\"1.0\">\n<array/>\n</plist>\n", StringComparison.Ordinal) && none == 0, "0 語なら空の配列");
        Assert.Equal(0, ReadPlist(Encoding.UTF8.GetBytes(empty)).Count, "空の配列も XML として読める");
    }

    [Test]
    public static void Export_Plist_EscapesXmlCharacters()
    {
        UserWord[] words =
        [
            new("あんど", "A&B"),
            new("たぐ", "<b>太字</b>"),
            new("いんよう", "\"引用\" と 'アポストロフィ'"),
            new("じつぶつ", "&amp; は文字のまま"),
            new("えもじ", "絵文字\U0001F600と異体字葛\U000E0100"),
        ];
        var bytes = UserDictionaryFile.Export(words, UserDictionaryExportFormat.TextSubstitutionPlist, out var written, out var skipped);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.True(text.Contains("<string>A&amp;B</string>", StringComparison.Ordinal), "& は &amp;");
        Assert.True(text.Contains("<string>&lt;b&gt;太字&lt;/b&gt;</string>", StringComparison.Ordinal), "< > は &lt; &gt;");
        Assert.True(text.Contains("<string>&quot;引用&quot; と 'アポストロフィ'</string>", StringComparison.Ordinal), "\" は &quot;");
        Assert.True(text.Contains("<string>&amp;amp; は文字のまま</string>", StringComparison.Ordinal), "& を最初に置き換える (二重にしない・戻すと元の文字)");
        Assert.Equal(5, written, "5 語とも書く");
        Assert.Equal(0, skipped, "飛ばさない");
        Assert.True(ReadPlist(bytes).SequenceEqual(words), "XML として読み直すと元の語 (エスケープが戻る・補助面の文字もそのまま)");
    }

    [Test]
    public static void Export_Plist_SkipsCharactersXmlCannotHold()
    {
        UserWord[] words =
        [
            new("ぬる", "NUL\u0000の後ろ"),
            new("えすけーぷ", "ESC\u001B[31m"),
            new("たぶ", "語\tのタブ"),
            new("かいぎょう", "1 行目\n2 行目"),
            new("ふっき", "行頭\r復帰"),
            new("のんきゃら", "U+FFFE\uFFFE"),
            new("さろげーと", "壊れた\uDC00文字"),
            new("", "空の読み"),
            new("ゆきしろ", "雪代"),
        ];
        var bytes = UserDictionaryFile.Export(words, UserDictionaryExportFormat.TextSubstitutionPlist, out var written, out var skipped);
        Assert.Equal(1, written, "書けるのは 1 語");
        Assert.Equal(8, skipped, "NUL・ESC・タブ・改行・CR・U+FFFE・対になっていないサロゲート・空の読みを飛ばして数える");
        Assert.True(ReadPlist(bytes).SequenceEqual(new[] { new UserWord("ゆきしろ", "雪代") }), "残りは正しい XML");
    }

    [Test]
    public static void FormatFromNumber_MatchesTheFfiValues()
    {
        Assert.Equal<UserDictionaryExportFormat?>(UserDictionaryExportFormat.MsIme, UserDictionaryFile.FormatFromNumber(0), "0 = Microsoft IME");
        Assert.Equal<UserDictionaryExportFormat?>(UserDictionaryExportFormat.Google, UserDictionaryFile.FormatFromNumber(1), "1 = Google 日本語入力");
        Assert.Equal<UserDictionaryExportFormat?>(UserDictionaryExportFormat.TextSubstitutionPlist, UserDictionaryFile.FormatFromNumber(2), "2 = テキスト置換");
        Assert.Equal<UserDictionaryExportFormat?>(null, UserDictionaryFile.FormatFromNumber(3), "知らない数は null");
        Assert.Equal<UserDictionaryExportFormat?>(null, UserDictionaryFile.FormatFromNumber(-1), "負の数は null");
        Assert.True(Enum.GetValues<UserDictionaryExportFormat>().All(f => UserDictionaryFile.FormatFromNumber((int)f) == f), "すべての形式が数から戻る");
    }

    [Test]
    public static void Export_UnknownFormat_Throws()
    {
        // FFI は FormatFromNumber で先に断るので、ここへはコードの誤りでしか来ない。黙って Microsoft IME の形式にしない
        var thrown = false;
        try { UserDictionaryFile.Export(Two, (UserDictionaryExportFormat)99, out _, out _); }
        catch (ArgumentOutOfRangeException) { thrown = true; }
        Assert.True(thrown, "知らない形式の値は ArgumentOutOfRangeException");
        Assert.True(UserDictionaryFile.Export(Two, UserDictionaryExportFormat.MsIme, out var written, out _).Length > 0 && written == 2, "Microsoft IME の形式は今までどおり書ける");
    }

    [Test]
    public static void ManagementExport_EveryFormat_GoesThroughCheckExportTarget()
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var previousUser = TermDomains.UserDirectory;
        var terms = Path.Combine(directory, "terms");
        Directory.CreateDirectory(terms);
        TermDomains.UserDirectory = () => terms;
        try
        {
            var dictionary = new UserDictionary(null, builtIn: false);
            Assert.Equal(2, dictionary.AddRange(Two), "2 語を登録");
            var victim = Path.Combine(directory, "victim.txt");
            File.WriteAllText(victim, "元の内容");
            var fileLink = Path.Combine(directory, "file-link.txt");
            File.CreateSymbolicLink(fileLink, victim);
            foreach (var format in Enum.GetValues<UserDictionaryExportFormat>())
            {
                // 書き出し先そのものがシンボリックリンク: 断り、リンク先は変わらない
                Assert.True(DictionaryManagement.Export(dictionary, fileLink, format, out var linkCount, out _) is { Length: > 0 } && linkCount == 0, $"{format}: リンクへは書き出せない");
                Assert.Equal("元の内容", File.ReadAllText(victim), $"{format}: リンク先は変わらない");
                // 自作の専門用語集のフォルダーの中: 断り、何も作らない
                var inTerms = Path.Combine(terms, $"export-{format}.txt");
                Assert.True(DictionaryManagement.Export(dictionary, inTerms, format, out _, out _) is { Length: > 0 }, $"{format}: 専門用語集のフォルダーには書き出せない");
                Assert.True(!File.Exists(inTerms), $"{format}: 何も作らない");
                // ほかの場所へは書き出せ、中身は UserDictionaryFile.Export と同じ
                var path = Path.Combine(directory, $"export-{format}.out");
                Assert.Equal<string?>(null, DictionaryManagement.Export(dictionary, path, format, out var count, out var skipped), $"{format}: 書き出せる");
                Assert.Equal(2, count, $"{format}: 2 語");
                Assert.Equal(0, skipped, $"{format}: 飛ばさない");
                var expected = UserDictionaryFile.Export(Two, format, out _, out _);
                var actual = File.ReadAllBytes(path);
                if (format == UserDictionaryExportFormat.MsIme) Assert.Equal(MsImeText(expected), MsImeText(actual), $"{format}: 中身 (日時の行は除く)");
                else Assert.True(expected.AsSpan().SequenceEqual(actual), $"{format}: 中身が同じ");
            }
            // 形式の引数の無い前からの書き出しも、Microsoft IME の形式のまま
            var old = Path.Combine(directory, "old.txt");
            Assert.Equal<string?>(null, DictionaryManagement.Export(dictionary, old, out var oldCount), "前からの Export も書き出せる");
            Assert.Equal(2, oldCount, "前からの Export の語の数");
            Assert.Equal(MsImeExpected, MsImeText(File.ReadAllBytes(old)), "前からの Export の中身");
        }
        finally
        {
            TermDomains.UserDirectory = previousUser;
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    /// <summary>テストの側で plist を読む (DTD は読まない)。最上位の配列の dict ごとに shortcut → 読み、phrase → 語。</summary>
    private static List<UserWord> ReadPlist(byte[] bytes)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(bytes), settings);
        var root = XDocument.Load(reader).Root!;
        Assert.Equal("plist", root.Name.LocalName, "最上位は plist");
        var array = root.Elements().Single();
        Assert.Equal("array", array.Name.LocalName, "plist の中は配列 1 つ");
        var words = new List<UserWord>();
        foreach (var dict in array.Elements())
        {
            var children = dict.Elements().ToList();
            Assert.Equal(4, children.Count, "dict は key・string の 2 組");
            var map = new Dictionary<string, string>();
            for (var i = 0; i + 1 < children.Count; i += 2) map[children[i].Value] = children[i + 1].Value;
            words.Add(new UserWord(map["shortcut"], map["phrase"]));
        }
        return words;
    }
}
