// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using System.Text.Json;
using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// ユーザー辞書の取り込む前の確認 (要件 113。「Meltype 辞書」の取り込みのシート)。
/// 取り込み (UserDictionaryFile.Parse → UserDictionary.AddMany) と同じ規則で、新しく入る語・登録済み・飛ばす行 (理由と行番号) を数え、登録はしないこと。
/// </summary>
internal static class UserDictionaryImportPreviewTests
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"meltype-preview-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    // 1 新しい / 2 見出し (数えない) / 3 登録済み / 4 形が合わない / 5 読みが空 / 6 読みが短い / 7 単語が空 / 8 読みがかなでない /
    // 9 長すぎる (登録の検め) / 10 制御文字 (登録の検め) / 11 カタカナの読み (ひらがなにして新しい) / 12 ファイルの中で重なる / 13 空の行 (数えない) / 14 コメント (数えない)
    private static readonly string Mixed = string.Join("\n",
        "めるたいぷ\tMeltype\t名詞",
        "!Microsoft IME Dictionary Tool",
        "ゆきしろ\t雪代",
        "タブの無い行",
        "\t空の読み",
        "き\t記",
        "きごう\t ",
        "kanji漢字\t漢字",
        new string('あ', 101) + "\t長い",
        "せいぎょ\t制\u0007御",
        "キゴウトウ\t記号等",
        " めるたいぷ \tMeltype ",
        "",
        "# コメント") + "\n";

    [Test]
    public static void Preview_CountsNewExistingSkipped_WithLineNumbersAndReasons()
    {
        var preview = UserDictionaryFile.Preview(Utf8(Mixed), [new UserWord("ゆきしろ", "雪代")], sampleCount: 20);
        Assert.Equal("UTF-8", preview.Encoding, "文字コード");
        Assert.Equal(2, preview.NewCount, "新しく入る語 (1 行目・11 行目)");
        Assert.Equal(1, preview.ExistingCount, "登録済み (3 行目)");
        Assert.Equal(8, preview.SkippedCount, "飛ばす行 (4〜10 行目と 12 行目)");
        Assert.Equal("1:めるたいぷ=Meltype,11:きごうとう=記号等",
            string.Join(",", preview.NewWords.Select(w => $"{w.Line}:{w.Word.Reading}={w.Word.Word}")), "新しく入る語は登録の形 (カタカナの読みはひらがなに)");
        Assert.Equal("4,5,6,7,8,9,10,12", string.Join(",", preview.SkippedLines.Select(l => l.Line)), "飛ばす行の行番号 (見出し・空の行・コメントは数えない)");
        string Reason(int line) => preview.SkippedLines.Single(l => l.Line == line).Reason;
        Assert.Equal(UserDictionaryFile.NoFieldsReason, Reason(4), "形が合わない");
        Assert.Equal(UserDictionaryFile.EmptyReadingReason, Reason(5), "読みが空");
        Assert.Equal(UserDictionaryFile.ShortReadingReason, Reason(6), "読みが短い");
        Assert.Equal(UserDictionaryFile.EmptyWordReason, Reason(7), "単語が空 (空白だけも)");
        Assert.Equal(UserDictionaryFile.NotKanaReason, Reason(8), "読みがかなでない");
        Assert.Equal(UserDictionary.Validate(new string('あ', 101), "長い"), Reason(9), "長すぎる (登録の検めと同じ理由)");
        Assert.Equal(UserDictionary.Validate("せいぎょ", "制\u0007御"), Reason(10), "制御文字 (登録の検めと同じ理由)");
        Assert.Equal("同じ読みと単語が 1 行目にもあります", Reason(12), "ファイルの前の行と同じ語");
        Assert.True(preview.SkippedLines.All(l => l.Reason.Length > 0), "どの行にも理由がある");
    }

    [Test]
    public static void Preview_SamplesAreLimited_AndTextIsSafeToShow()
    {
        var lines = new List<string>();
        for (var i = 0; i < 8; i++) lines.Add($"たんご{(char)('あ' + i)}\t単語{i}");
        for (var i = 0; i < 8; i++) lines.Add($"だめな行{i}");
        var preview = UserDictionaryFile.Preview(Utf8(string.Join("\n", lines)), []);
        Assert.Equal(8, preview.NewCount, "数は全部");
        Assert.Equal(8, preview.SkippedCount, "数は全部");
        Assert.Equal(UserDictionaryFile.PreviewSampleCount, preview.NewWords.Count, "新しく入る語は先頭の数行だけ");
        Assert.Equal(UserDictionaryFile.PreviewSampleCount, preview.SkippedLines.Count, "飛ばす行は先頭の数行だけ");
        Assert.Equal(1, preview.NewWords[0].Line, "先頭から");
        Assert.Equal(9, preview.SkippedLines[0].Line, "先頭から");

        Assert.Equal("よみ ⇥ 語 ⇥ 名詞", UserDictionaryFile.Excerpt("よみ\t語\t名詞"), "タブは ⇥ で見せる");
        Assert.Equal("制\uFFFD御\uFFFD", UserDictionaryFile.Excerpt("制\u0007御\u202E"), "制御文字・書式文字は U+FFFD");
        Assert.Equal("\uFFFDあ", UserDictionaryFile.Excerpt("\uD800あ"), "対になっていないサロゲートは U+FFFD");
        var longLine = new string('あ', 39) + "😀" + "いう";
        Assert.Equal(new string('あ', 39) + "😀…", UserDictionaryFile.Excerpt(longLine), "40 文字で切る (サロゲートの組は切らない)");
        Assert.Equal(new string('か', 40), UserDictionaryFile.Excerpt(new string('か', 40)), "ちょうど 40 文字なら切らない");
    }

    [Test]
    public static void Preview_MatchesImportCounts_AndChangesNothing()
    {
        var directory = TempDirectory();
        try
        {
            var dictionaryPath = Path.Combine(directory, "userdict.txt");
            var dictionary = new UserDictionary(dictionaryPath, builtIn: false);
            dictionary.AddNew("ゆきしろ", "雪代");
            var file = Path.Combine(directory, "import.txt");
            // Microsoft IME の形式 (UTF-16) でも同じ数え方
            File.WriteAllBytes(file, [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Mixed.Replace("\n", "\r\n"))]);
            var before = File.ReadAllBytes(dictionaryPath);

            Assert.True(DictionaryManagement.PreviewImport(dictionary, file, out var json) is null, "確認できる");
            Assert.Equal(Convert.ToBase64String(before), Convert.ToBase64String(File.ReadAllBytes(dictionaryPath)), "確認ではユーザー辞書のファイルを変えない");
            Assert.Equal(1, dictionary.Count, "確認では語を増やさない");

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var newCount = root.GetProperty("new").GetInt32();
            var existing = root.GetProperty("existing").GetInt32();
            var skipped = root.GetProperty("skipped").GetInt32();
            Assert.Equal("UTF-16", root.GetProperty("encoding").GetString(), "文字コード");
            Assert.Equal(2, root.GetProperty("newWords").GetArrayLength(), "新しく入る語の先頭");
            Assert.Equal("めるたいぷ", root.GetProperty("newWords")[0].GetProperty("reading").GetString(), "読み");
            Assert.Equal("Meltype", root.GetProperty("newWords")[0].GetProperty("word").GetString(), "単語");
            Assert.Equal(1, root.GetProperty("newWords")[0].GetProperty("line").GetInt32(), "行番号");
            var first = root.GetProperty("skippedLines")[0];
            Assert.Equal(4, first.GetProperty("line").GetInt32(), "飛ばす行の行番号");
            Assert.Equal(UserDictionaryFile.NoFieldsReason, first.GetProperty("reason").GetString(), "飛ばす理由");
            Assert.Equal("タブの無い行", first.GetProperty("text").GetString(), "飛ばす行の中身");

            Assert.True(DictionaryManagement.Import(dictionary, file, out var summary, out var added) is null, "取り込める");
            var parts = summary.Split('\t');
            var importedDuplicates = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            var importedSkipped = int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(newCount, added.Count, "確認の「新しく入る語」= 取り込みで登録した数");
            Assert.Equal(existing + skipped, importedDuplicates + importedSkipped, "確認の「登録済み」+「飛ばす」= 取り込みの「登録済み・登録できない」+「飛ばした行」");
            Assert.Equal("UTF-16", parts[3], "文字コードも同じ");

            // 取り込んだ後にもう一度確認すると、全部が登録済みか飛ばす行になる
            Assert.True(DictionaryManagement.PreviewImport(dictionary, file, out var again) is null, "もう一度確認できる");
            using var againDocument = JsonDocument.Parse(again);
            Assert.Equal(0, againDocument.RootElement.GetProperty("new").GetInt32(), "取り込んだ後は新しい語が無い");
            // 1・3・11 行目と、12 行目 (1 行目と同じ語。今は辞書にあるので、ファイルの中の重なりより先に登録済みとして数える = AddMany と同じ)
            Assert.Equal(4, againDocument.RootElement.GetProperty("existing").GetInt32(), "取り込んだ語は登録済みになる");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    [Test]
    public static void Preview_RefusesLikeImport()
    {
        var directory = TempDirectory();
        try
        {
            var dictionary = new UserDictionary(null, builtIn: false);
            var missing = Path.Combine(directory, "none.txt");
            var notFound = DictionaryManagement.PreviewImport(dictionary, missing, out var json);
            Assert.True(notFound is not null && json.Length == 0, "無いファイルは理由を返す");
            Assert.Equal(DictionaryManagement.Import(dictionary, missing, out _), notFound, "取り込みと同じ理由");
            var sjis = Path.Combine(directory, "sjis.txt");
            File.WriteAllBytes(sjis, [0x82, 0xA0, 0x09, 0x82, 0xA2, 0x0A, 0x82]);
            var error = DictionaryManagement.PreviewImport(dictionary, sjis, out _);
            Assert.True(error is not null && error.Contains("文字コード"), "読めない文字コードは理由を返す");
            Assert.Equal(DictionaryManagement.Import(dictionary, sjis, out _), error, "取り込みと同じ理由");
            Assert.Equal(0, dictionary.Count, "何も登録しない");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    [Test]
    public static void Parse_SkipsTheSameLinesAsPreview()
    {
        // 取り込み (Parse) の飛ばした行の数は、確認の 1 行の読み方 (ReadLine) で理由が付いた行の数と同じ
        var result = UserDictionaryFile.Parse(Utf8(Mixed));
        var readSkipped = Mixed.Split('\n').Count(line => UserDictionaryFile.ReadLine(line.TrimEnd('\r')).Reason is not null);
        Assert.Equal(5, result.Skipped, "形・読み・単語で飛ばす行 (4〜8 行目)");
        Assert.Equal(readSkipped, result.Skipped, "ReadLine と同じ");
        Assert.Equal(6, result.Words.Count, "残りの 1・3・9・10・11・12 行目は、登録の検め (AddMany) へ渡す");
    }
}
