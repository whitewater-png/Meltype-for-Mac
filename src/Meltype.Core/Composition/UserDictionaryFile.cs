// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Globalization;
using System.Text;

namespace Meltype.Composition;

/// <summary>
/// ユーザー辞書の取り込み・書き出し (ほかの日本語入力から乗り換えるとき・別の PC に移すとき)。
/// 取り込める形式: Microsoft IME の「一覧の出力」(UTF-16、「読み[Tab]語句[Tab]品詞」)、Google 日本語入力の「エクスポート」
/// (UTF-8、「読み[Tab]単語[Tab]品詞[Tab]コメント」)、Meltype の userdict.txt (「読み[Tab]単語」)。! と # で始まる行は飛ばす。
/// 書き出しは Microsoft IME の形式 (Microsoft IME・Google 日本語入力・ATOK のどれでも取り込める)。
/// 取り込む前の確認 (<see cref="Preview"/>。要件 113) は、取り込み (<see cref="Parse"/>) と同じ 1 行の読み方 (<see cref="ReadLine"/>) で数える。
/// </summary>
public static class UserDictionaryFile
{
    /// <summary>取り込んだ結果。Skipped は読みがかなでない・短すぎるなどで飛ばした行の数。</summary>
    public sealed record ImportResult(List<UserWord> Words, int Skipped, string Encoding);

    public static ImportResult Parse(byte[] bytes)
    {
        var (text, encoding) = Decode(bytes);
        var words = new List<UserWord>();
        var skipped = 0;
        foreach (var raw in text.Split('\n'))
        {
            var (word, reason) = ReadLine(raw.TrimEnd('\r'));
            if (word is not null) words.Add(word);
            else if (reason is not null) skipped++;
        }
        return new ImportResult(words, skipped, encoding);
    }

    // ---- 1 行の読み方 (取り込み Parse と、取り込む前の確認 Preview で共通) ----

    /// <summary>飛ばす理由: タブで区切った 2 つの欄が無い (形が合わない)。</summary>
    internal const string NoFieldsReason = "形が合いません (タブで区切った「読み」と「単語」がありません)";

    /// <summary>飛ばす理由: 読みが空。</summary>
    internal const string EmptyReadingReason = "読みが空です";

    /// <summary>飛ばす理由: 読みが短い (ほかの辞書から取り込む読みは <see cref="UserDictionary.MinReadingLength"/> 文字から)。</summary>
    internal static string ShortReadingReason => $"読みが短すぎます ({UserDictionary.MinReadingLength} 文字から)";

    /// <summary>飛ばす理由: 単語が空。</summary>
    internal const string EmptyWordReason = "単語が空です";

    /// <summary>飛ばす理由: 読みにかな以外の文字がある。</summary>
    internal const string NotKanaReason = "読みにかな以外の文字があります";

    /// <summary>
    /// 1 行 (行末の \r は取ったもの) を読む。読めたら語 (読みはカタカナをひらがなにしただけ。登録の前のそろえ・検めは <see cref="UserDictionary.AddMany"/>)、
    /// 読めなければ飛ばす理由。空の行と、! と # で始まる行 (見出し・コメント) は、どちらも null (数えない)。
    /// </summary>
    internal static (UserWord? Word, string? Reason) ReadLine(string line)
    {
        if (line.Length == 0 || line[0] is '!' or '#') return (null, null);
        var fields = line.Split('\t');
        if (fields.Length < 2) return (null, NoFieldsReason);
        var reading = ReadingNormalizer.KatakanaToHiragana(fields[0].Trim());
        var word = fields[1].Trim();
        if (reading.Length == 0) return (null, EmptyReadingReason);
        if (reading.Length < UserDictionary.MinReadingLength) return (null, ShortReadingReason);
        if (word.Length == 0) return (null, EmptyWordReason);
        if (!reading.All(ReadingNormalizer.IsReadingChar)) return (null, NotKanaReason);
        return (new UserWord(reading, word), null);
    }

    // ---- 取り込む前の確認 (要件 113) ----

    /// <summary>確認の結果に入れる、新しく入る語・飛ばす行の数 (それぞれ先頭から)。</summary>
    public const int PreviewSampleCount = 5;

    /// <summary>飛ばす行の中身を見せる長さ (文字数。超えたら「…」で切る)。</summary>
    internal const int PreviewTextLength = 40;

    /// <summary>新しく入る語 (Line は 1 始まりの行番号。Word は登録するときの形にそろえたもの)。</summary>
    public sealed record PreviewWord(int Line, UserWord Word);

    /// <summary>飛ばす行 (Line は 1 始まりの行番号。Text は行の中身の先頭。タブは ⇥ に、制御文字・書式文字は U+FFFD にしたもの)。</summary>
    public sealed record SkippedLine(int Line, string Reason, string Text);

    /// <summary>
    /// 取り込む前の確認の結果。NewCount + ExistingCount + SkippedCount は、数える行 (空の行・! と # で始まる行を除く) の数。
    /// 取り込み (<see cref="Parse"/> → <see cref="UserDictionary.AddMany"/>) との関係: 同じファイル・同じ辞書なら、
    /// 登録した数 = NewCount、登録済み・登録できなかった数 + 飛ばした行の数 = ExistingCount + SkippedCount。
    /// </summary>
    public sealed record ImportPreview(int NewCount, int ExistingCount, int SkippedCount, string Encoding,
        IReadOnlyList<PreviewWord> NewWords, IReadOnlyList<SkippedLine> SkippedLines);

    /// <summary>
    /// 取り込む前の確認 (要件 113): 取り込みと同じ規則で 1 行ずつ数える。登録はしない。
    /// 規則: 行の形・読み・単語 (<see cref="ReadLine"/>) → 登録と同じそろえ方と検め (<see cref="UserDictionary.PrepareForAdd"/>・<see cref="UserDictionary.Validate"/>)
    /// → existing (今の辞書の語) にあれば登録済み → ファイルの前の行と同じなら飛ばす → 新しく入る語。
    /// 文字コードを読めなければ、取り込みと同じ InvalidDataException。
    /// </summary>
    public static ImportPreview Preview(byte[] bytes, IEnumerable<UserWord> existing, int sampleCount = PreviewSampleCount)
    {
        var (text, encoding) = Decode(bytes);
        var registered = existing.ToHashSet();
        var firstLine = new Dictionary<UserWord, int>();
        var newWords = new List<PreviewWord>();
        var skippedLines = new List<SkippedLine>();
        int added = 0, already = 0, skipped = 0;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var number = i + 1;
            var (parsed, reason) = ReadLine(line);
            if (parsed is null && reason is null) continue;
            UserWord? word = null;
            if (parsed is not null)
            {
                word = UserDictionary.PrepareForAdd(parsed);
                if (UserDictionary.Validate(word.Reading, word.Word) is { } invalid) reason = invalid;
                else if (registered.Contains(word)) word = null;
                else if (firstLine.TryGetValue(word, out var first)) reason = string.Create(CultureInfo.InvariantCulture, $"同じ読みと単語が {first} 行目にもあります");
            }
            if (reason is not null)
            {
                skipped++;
                if (skippedLines.Count < sampleCount) skippedLines.Add(new SkippedLine(number, reason, Excerpt(line)));
            }
            else if (word is null)
            {
                already++;
            }
            else
            {
                added++;
                firstLine[word] = number;
                if (newWords.Count < sampleCount) newWords.Add(new PreviewWord(number, word));
            }
        }
        return new ImportPreview(added, already, skipped, encoding, newWords, skippedLines);
    }

    /// <summary>飛ばす行を見せるための先頭 (<see cref="PreviewTextLength"/> 文字まで)。タブは「 ⇥ 」、制御文字・書式文字・行の区切り・対になっていないサロゲートは U+FFFD。</summary>
    internal static string Excerpt(string line)
    {
        var builder = new StringBuilder();
        var count = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (count == PreviewTextLength)
            {
                builder.Append('…');
                break;
            }
            if (rune.Value == '\t') builder.Append(" ⇥ ");
            else if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                     or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) builder.Append('\uFFFD');
            else builder.Append(rune.ToString());
            count++;
        }
        return builder.ToString();
    }

    /// <summary>Microsoft IME の一覧の形式 (UTF-16 LE、BOM 付き) で書き出す。品詞はすべて名詞。</summary>
    public static byte[] Export(IEnumerable<UserWord> words)
    {
        var builder = new StringBuilder();
        builder.Append("!Microsoft IME Dictionary Tool\r\n");
        builder.Append("!Version:\r\n");
        builder.Append("!Format:WORDLIST\r\n");
        builder.Append("!User Dictionary Name: Meltype\r\n");
        builder.Append("!Output File Name:\r\n");
        // 本家 #1157: 地域設定 (タイの仏暦など) で年が変わらないよう、日時はいつも西暦の固定書式にする
        builder.Append(CultureInfo.InvariantCulture, $"!DateTime:{DateTime.Now:yyyy/MM/dd HH:mm:ss}\r\n\r\n");
        foreach (var word in words) builder.Append(CultureInfo.InvariantCulture, $"{word.Reading}\t{word.Word}\t名詞\r\n");
        return [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(builder.ToString())];
    }

    /// <summary>BOM を見て UTF-16 (LE / BE) か UTF-8 として読む。BOM が無ければ UTF-8、それで読めなければ UTF-16 LE とみなす。</summary>
    private static (string Text, string Encoding) Decode(byte[] bytes)
    {
        // BOM 付きも厳密に読む (壊れたバイトを U+FFFD に置き換えたまま語として登録しない)。BOM の無い UTF-8 と同じ扱い。
        try
        {
            if (bytes is [0xFF, 0xFE, ..]) return (new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true).GetString(bytes, 2, bytes.Length - 2), "UTF-16");
            if (bytes is [0xFE, 0xFF, ..]) return (new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true).GetString(bytes, 2, bytes.Length - 2), "UTF-16 BE");
            if (bytes is [0xEF, 0xBB, 0xBF, ..]) return (new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, 3, bytes.Length - 3), "UTF-8");
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("ファイルに壊れた文字 (読めないバイト) が含まれているため、取り込めませんでした。UTF-8 か UTF-16 で保存し直してください。");
        }
        try
        {
            var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            // 英字だけの BOM の無い UTF-16 は UTF-8 としても読めてしまうが、0 の文字が入る
            if (!utf8.Contains('\0')) return (utf8, "UTF-8");
            return (Encoding.Unicode.GetString(bytes), "UTF-16");
        }
        catch (DecoderFallbackException)
        {
            // BOM の無い UTF-16 (タブ・改行などの後ろに 0 が入る。UTF-8 の文には 0 は入らない)。Shift_JIS のファイルは読めないので、UTF-8 で保存し直してもらう。
            if (bytes.Length % 2 == 0 && bytes.Where((_, i) => i % 2 == 1).Any(b => b == 0)) return (Encoding.Unicode.GetString(bytes), "UTF-16");
            throw new InvalidDataException("文字コードを読めませんでした。UTF-8 か UTF-16 で保存したファイルを選んでください (Shift_JIS のファイルは、メモ帳などで UTF-8 で保存し直すと取り込めます)。");
        }
    }
}
