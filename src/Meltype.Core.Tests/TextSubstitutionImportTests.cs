// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// macOS の「テキスト置換」の書き出し (Text Substitutions.plist) の取り込み (要件 096)。
/// 実物の形は Apple が公開していないので、手で作った XML の plist で確かめる (実物の形は Mac で確かめる。未確認)。
/// </summary>
internal static class TextSubstitutionImportTests
{
    private const string Header = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n";

    private static string Entry(string shortcut, string phrase) =>
        $"\t<dict>\n\t\t<key>phrase</key>\n\t\t<string>{phrase}</string>\n\t\t<key>shortcut</key>\n\t\t<string>{shortcut}</string>\n\t</dict>\n";

    private static string Plist(params string[] entries) => "<plist version=\"1.0\">\n<array>\n" + string.Concat(entries) + "</array>\n</plist>\n";

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static bool ThrowsInvalidData(byte[] bytes, out string message)
    {
        message = "";
        try { UserDictionaryFile.Parse(bytes); }
        catch (InvalidDataException ex)
        {
            message = ex.Message;
            return true;
        }
        return false;
    }

    [Test]
    public static void Plist_TwoEntries_AreImported()
    {
        var result = UserDictionaryFile.Parse(Utf8(Header + Plist(Entry("よろ", "よろしくお願いします"), Entry("メルタイプ", "Meltype"))));
        Assert.Equal(2, result.Words.Count, "2 件とも読む (いまはタブ区切りとして読んで 0 語になる)");
        Assert.Equal(new UserWord("よろ", "よろしくお願いします"), result.Words[0], "shortcut が読み、phrase が語");
        Assert.Equal(new UserWord("めるたいぷ", "Meltype"), result.Words[1], "カタカナの読みはひらがなにする");
        Assert.Equal(0, result.Skipped, "飛ばした行は無い");
        Assert.True(result.Encoding.StartsWith("UTF-8", StringComparison.Ordinal) && result.Encoding.Contains("テキスト置換"), "文字コードの欄に形式の名前を添える: " + result.Encoding);

        // キーの順 (shortcut が先) と、XML の文字参照 (&amp;) も読める
        var swapped = "<plist version=\"1.0\"><array><dict><key>shortcut</key><string>あんど</string><key>phrase</key><string>A&amp;B</string></dict></array></plist>";
        var other = UserDictionaryFile.Parse(Utf8(swapped));
        Assert.Equal(new UserWord("あんど", "A&B"), other.Words.Single(), "キーの順に依らない・文字参照は戻す");
    }

    [Test]
    public static void Plist_NonHiraganaShortcuts_AreSkippedAndCounted()
    {
        var plist = Header + Plist(
            Entry("omw", "On my way!"),        // 英字だけの読み (Mac の標準の置換)
            Entry("東京", "とうきょう"),        // 漢字の読み
            Entry("あ", "亜"),                 // 1 文字 (取り込みの最小の長さより短い)
            Entry("きごう", ""),               // 語が空
            Entry("かいぎょう", "1 行目\n2 行目"), // 語に改行 (userdict.txt の 1 行に入らない)
            "\t<dict>\n\t\t<key>phrase</key>\n\t\t<string>読みが無い</string>\n\t</dict>\n", // shortcut が無い
            Entry("ゆきしろ", "雪代"));
        var result = UserDictionaryFile.Parse(Utf8(plist));
        Assert.Equal(1, result.Words.Count, "登録できる 1 件だけ");
        Assert.Equal(new UserWord("ゆきしろ", "雪代"), result.Words[0], "確認");
        Assert.Equal(6, result.Skipped, "英字・漢字・1 文字・空の語・改行の語・shortcut の無い dict を飛ばして数える");
    }

    [Test]
    public static void Plist_EmptyArray_ImportsNothing()
    {
        foreach (var array in new[] { "<array/>", "<array></array>", "<array>\n</array>" })
        {
            var result = UserDictionaryFile.Parse(Utf8(Header + "<plist version=\"1.0\">\n" + array + "\n</plist>\n"));
            Assert.Equal(0, result.Words.Count, array + " は 0 語");
            Assert.Equal(0, result.Skipped, array + " は飛ばし 0");
        }
    }

    [Test]
    public static void Plist_WithDoctype_IsRead()
    {
        var text = Header + Plist(Entry("ゆきしろ", "雪代"));
        Assert.Equal(1, UserDictionaryFile.Parse(Utf8(text)).Words.Count, "Apple の DTD の URL つきの DOCTYPE があっても読む (取りに行かない)");
        Assert.Equal(1, UserDictionaryFile.Parse([0xEF, 0xBB, 0xBF, .. Utf8(text)]).Words.Count, "BOM 付き UTF-8");
        Assert.Equal(1, UserDictionaryFile.Parse(Utf8("\n  " + text)).Words.Count, "頭の空白・改行");
        Assert.Equal(1, UserDictionaryFile.Parse(Utf8(Plist(Entry("ゆきしろ", "雪代")))).Words.Count, "XML 宣言の無い <plist> から");
        Assert.Equal(1, UserDictionaryFile.Parse([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text.Replace("UTF-8", "UTF-16"))]).Words.Count, "UTF-16 (BOM 付き)");
    }

    [Test]
    public static void Plist_ExternalEntity_IsNotResolved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-plist-xxe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            // 参照先は手元の一時ファイル (外へ出ないテスト)。中身が語に入れば、外部の取得をしたことになる。
            var secret = Path.Combine(directory, "secret.txt");
            File.WriteAllText(secret, "ひみつのなかみ");
            var uri = new Uri(secret).AbsoluteUri;
            var dtd = Path.Combine(directory, "evil.dtd");
            File.WriteAllText(dtd, $"<!ENTITY fromdtd SYSTEM \"{uri}\">");
            var cases = new[]
            {
                ("外部実体", $"<?xml version=\"1.0\"?>\n<!DOCTYPE plist [ <!ENTITY x SYSTEM \"{uri}\"> ]>\n" + Plist(Entry("ゆきしろ", "&x;"))),
                ("外部 DTD の中の実体", $"<?xml version=\"1.0\"?>\n<!DOCTYPE plist SYSTEM \"{new Uri(dtd).AbsoluteUri}\">\n" + Plist(Entry("ゆきしろ", "&fromdtd;"))),
                ("パラメーター実体", $"<?xml version=\"1.0\"?>\n<!DOCTYPE plist [ <!ENTITY % p SYSTEM \"{new Uri(dtd).AbsoluteUri}\"> %p; ]>\n" + Plist(Entry("ゆきしろ", "&fromdtd;"))),
            };
            foreach (var (name, text) in cases)
            {
                try
                {
                    var result = UserDictionaryFile.Parse(Utf8(text));
                    Assert.True(result.Words.All(w => !w.Word.Contains("ひみつ") && !w.Reading.Contains("ひみつ")), name + ": 参照先の中身が語に入らない");
                }
                catch (InvalidDataException)
                {
                    // 実体を読まずに断るのもよい (取り込みの理由として返る)
                }
            }

            // 対照: 内部の実体も展開しない (DTD を読まないので、宣言した実体は無いものとして断る)。語に「展開した中身」が入らない。
            var internalEntity = "<?xml version=\"1.0\"?>\n<!DOCTYPE plist [ <!ENTITY y \"てんかい\"> ]>\n" + Plist(Entry("ゆきしろ", "&y;"));
            try { Assert.True(UserDictionaryFile.Parse(Utf8(internalEntity)).Words.All(w => !w.Word.Contains("てんかい")), "内部の実体も展開しない"); }
            catch (InvalidDataException) { }
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
    }

    [Test]
    public static void Plist_Binary_IsRejectedWithReason()
    {
        byte[] binary = [.. Encoding.ASCII.GetBytes("bplist00"), 0xA1, 0x01, 0xD2, 0x02, 0x03, 0x04, 0x05, 0x00, 0xFF];
        Assert.True(ThrowsInvalidData(binary, out var message), "バイナリの plist は読まない");
        Assert.True(message.Contains("バイナリ"), "理由に「バイナリ」(文字コードの理由にしない): " + message);
        Assert.True(ThrowsInvalidData(Encoding.ASCII.GetBytes("bplist00"), out _), "頭だけでも断る");
    }

    [Test]
    public static void Plist_Preview_CountsLikeImport()
    {
        // 取り込む前の確認 (要件 113) も、テキスト置換の plist を取り込みと同じ規則で数える (タブ区切りの行として読んで、全部を「形が合わない」にしない)。
        // 行番号は、その件の <dict> の始まりの行 (XML の宣言・DOCTYPE・<plist>・<array> の 4 行の後で、1 件は 6 行)
        var text = Header + Plist(Entry("よろ", "よろしくお願いします"), Entry("ゆきしろ", "雪代"), Entry("omw", "On my way!"), Entry("よろ", "よろしくお願いします"));
        var preview = UserDictionaryFile.Preview(Utf8(text), [new UserWord("ゆきしろ", "雪代")], sampleCount: 20);
        Assert.Equal(1, preview.NewCount, "新しく入る語は「よろ」の 1 語");
        Assert.Equal(1, preview.ExistingCount, "「ゆきしろ」は登録済み");
        Assert.Equal(2, preview.SkippedCount, "英字の読み (omw) と、ファイルの中で重なる 2 つ目の「よろ」を飛ばす");
        Assert.True(preview.Encoding.Contains("テキスト置換"), "文字コードの欄は取り込みと同じ: " + preview.Encoding);
        Assert.Equal(new UserWord("よろ", "よろしくお願いします"), preview.NewWords.Single().Word, "新しく入る語");
        Assert.Equal(5, preview.NewWords.Single().Line, "1 件目の <dict> は 5 行目");
        Assert.Equal(17, preview.SkippedLines[0].Line, "3 件目 (omw) の <dict> は 17 行目");
        Assert.Equal(23, preview.SkippedLines[1].Line, "4 件目の <dict> は 23 行目");
        Assert.True(preview.SkippedLines[1].Reason.Contains("5 行目"), "重なりの理由は前の件の行: " + preview.SkippedLines[1].Reason);

        // 取り込みと数が合う: 登録した数 = NewCount、取り込みの飛ばした数 + 登録済み・重なり = ExistingCount + SkippedCount
        var parsed = UserDictionaryFile.Parse(Utf8(text));
        Assert.Equal(preview.NewCount + preview.ExistingCount + preview.SkippedCount, parsed.Words.Count + parsed.Skipped, "確認と取り込みで件数の合計が同じ");

        // バイナリの plist は、確認でも取り込みと同じ理由で断る
        byte[] binary = [.. Encoding.ASCII.GetBytes("bplist00"), 0xA1, 0x01];
        var message = "";
        try { UserDictionaryFile.Preview(binary, []); }
        catch (InvalidDataException ex) { message = ex.Message; }
        Assert.Equal(UserDictionaryFile.BinaryPlistMessage, message, "バイナリの plist の理由");
    }

    [Test]
    public static void Plist_Preview_LineNumbersAfterLeadingBlankLines()
    {
        // 頭の空白の行 (\n・\r\n・\r だけ) は、XML に渡す前に除くが、行番号には足し戻す (XmlReader と同じく \r\n・\r・\n をそれぞれ 1 行と数える)
        var body = Header + Plist(Entry("よろ", "よろしくお願いします"));
        foreach (var (head, expected) in new[] { ("", 5), ("\n\n\n", 8), ("\r\n\r\n", 7), ("\r\r", 7), ("\uFEFF\n", 6) })
        {
            var preview = UserDictionaryFile.Preview(Utf8(head + body), []);
            Assert.Equal(expected, preview.NewWords.Single().Line, $"頭に {head.Replace("\r", "\\r").Replace("\n", "\\n")} があるときの 1 件目の行");
        }

        // 壊れた XML の理由の行番号も、頭の空白の行を足し戻す (3 行の空白の後の 2 行目が壊れている → 5 行目)
        var message = "";
        try { UserDictionaryFile.Preview(Utf8("\n\n\n<plist>\n<array><dict></array>\n</plist>\n"), []); }
        catch (InvalidDataException ex) { message = ex.Message; }
        Assert.True(message.Contains("(5 行目)"), "壊れた XML の行: " + message);

        // 入力 (shortcut) が空の件は、タブ区切りの行と同じく「読みが空です」
        var empty = UserDictionaryFile.Preview(Utf8(Header + Plist(Entry("", "空の読み"))), []);
        Assert.Equal(UserDictionaryFile.EmptyReadingReason, empty.SkippedLines.Single().Reason, "空の読みの理由");
    }

    [Test]
    public static void Plist_DeeplyNestedKey_IsSkippedWithoutStackOverflow()
    {
        // key の中を 10 万段入れ子にする (約 0.7 MB。取り込みの上限 20 MB より小さい)。
        // Value で子孫をたどると段の数だけ再帰するので、中に要素がある key は読まない。
        // テストのメインスレッドはスタックが大きく、直す前でも通りうるので、スタックの小さいスレッド (512 KB) で読む
        // (直す前に落ちることは CI か Mac で確かめる。未確認)
        const int depth = 100_000;
        var nested = new StringBuilder(depth * 7 + 8);
        for (var i = 0; i < depth; i++) nested.Append("<a>");
        nested.Append("shortcut");
        for (var i = 0; i < depth; i++) nested.Append("</a>");
        var plist = Header + "<plist version=\"1.0\">\n<array>\n"
            + "<dict><key>" + nested + "</key><string>ゆきしろ</string><key>phrase</key><string>雪代</string></dict>\n"
            + Entry("よろ", "よろしく")
            + "</array>\n</plist>\n";
        var bytes = Utf8(plist);
        UserDictionaryFile.ImportResult? result = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = UserDictionaryFile.Parse(bytes); }
            catch (Exception e) { error = e; }
        }, maxStackSize: 512 * 1024);
        thread.Start();
        thread.Join();
        if (error is not null) throw new InvalidOperationException($"読み込みで例外: {error.GetType().Name}: {error.Message}", error);
        var r = result!;
        Assert.Equal(new UserWord("よろ", "よろしく"), r.Words.Single(), "ふつうの行は読む");
        Assert.Equal(1, r.Skipped, "入れ子の key の行は飛ばした行に数える");
    }

    [Test]
    public static void Plist_BrokenXml_DoesNotCrash()
    {
        var broken = new (string Name, string Text)[]
        {
            ("閉じていないタグ", Header + "<plist version=\"1.0\">\n<array>\n<dict><key>shortcut</key><string>ゆきしろ"),
            ("最上位が dict", Header + "<plist version=\"1.0\">\n<dict><key>shortcut</key><string>ゆきしろ</string></dict>\n</plist>\n"),
            ("plist でない XML", "<?xml version=\"1.0\"?>\n<html><body>ゆきしろ</body></html>\n"),
            ("plist が空", "<plist version=\"1.0\"></plist>"),
            ("宣言だけ", "<?xml version=\"1.0\"?>"),
        };
        foreach (var (name, text) in broken)
        {
            var threw = false;
            try { UserDictionaryFile.Parse(Utf8(text)); }
            catch (InvalidDataException) { threw = true; }
            // InvalidDataException 以外 (XmlException など) が出たら、この行に来ずにテストが落ちる
            Assert.True(threw, name + " は InvalidDataException (取り込みの理由として画面に出る)");
        }

        // 配列の中の dict でない要素・値が string でない欄は、その件だけ飛ばす (ファイル全体は断らない)
        var mixed = Header + "<plist version=\"1.0\"><array><string>ゆきしろ</string><dict><key>shortcut</key><integer>1</integer><key>phrase</key><string>一</string></dict>"
            + Entry("ゆきしろ", "雪代") + "</array></plist>";
        var result = UserDictionaryFile.Parse(Utf8(mixed));
        Assert.Equal(1, result.Words.Count, "読める 1 件は読む");
        Assert.Equal(2, result.Skipped, "dict でない要素・shortcut が string でない dict を数える");

        // 対照: タブ区切りのファイルは、今までどおり (頭が < でないので plist として読まない)
        Assert.Equal("UTF-8", UserDictionaryFile.Parse(Utf8("ゆきしろ\t雪代\n")).Encoding, "タブ区切りの形は変わらない");
    }

    [Test]
    public static void Plist_Import_DuplicatesAndLimit()
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-plist-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "Text Substitutions.plist");
            File.WriteAllBytes(file, Utf8(Header + Plist(Entry("ゆきしろ", "雪代"), Entry("ゆきしろ", "雪代"), Entry("omw", "On my way!"))));
            var target = new UserDictionary(null, builtIn: false);
            Assert.True(DictionaryManagement.Import(target, file, out var summary, out var added) is null, "取り込める");
            var fields = summary.Split('\t');
            Assert.Equal("1", fields[0], "同じ読みと語は 1 語だけ登録する");
            Assert.Equal("1", fields[1], "2 回目は登録済みに数える");
            Assert.Equal("1", fields[2], "英字の読みは飛ばした行に数える");
            Assert.True(fields[3].Contains("テキスト置換"), "文字コードの欄: " + fields[3]);
            Assert.Equal(1, added.Count, "取り消しで消す語");

            // 上限 (20 MB) を超えるファイルは、読む前に断る (頭が plist でも同じ)
            var large = Path.Combine(directory, "large.plist");
            using (var stream = File.Create(large))
            {
                stream.Write(Utf8(Header));
                stream.SetLength(DictionaryManagement.MaxImportBytes + 1);
            }
            Assert.True(DictionaryManagement.Import(target, large, out _) is { } error && error.Contains("大きすぎ"), "大きすぎるファイルは断る");
            Assert.Equal(1, target.Count, "断ったときは何も増えない");

            // バイナリの plist は、取り込みの理由として返る
            var binary = Path.Combine(directory, "binary.plist");
            File.WriteAllBytes(binary, [.. Encoding.ASCII.GetBytes("bplist00"), 0xA0, 0x08]);
            Assert.True(DictionaryManagement.Import(target, binary, out _) is { } reason && reason.Contains("バイナリ"), "バイナリの plist の理由");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
    }
}
