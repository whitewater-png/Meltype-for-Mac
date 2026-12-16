// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Meltype.Composition;

/// <summary>
/// ユーザー辞書の取り込み・書き出し (ほかの日本語入力から乗り換えるとき・別の PC に移すとき)。
/// 取り込める形式: Microsoft IME の「一覧の出力」(UTF-16、「読み[Tab]語句[Tab]品詞」)、Google 日本語入力の「エクスポート」
/// (UTF-8、「読み[Tab]単語[Tab]品詞[Tab]コメント」)、Meltype の userdict.txt (「読み[Tab]単語」)。! と # で始まる行は飛ばす。
/// macOS の「テキスト置換」の書き出し (Text Substitutions.plist。XML の plist で、最上位の配列の dict の shortcut が読み・phrase が語)。
/// 形式は中身の頭で見分ける (BOM と空白の後ろが &lt;?xml・&lt;!DOCTYPE plist・&lt;plist なら plist)。バイナリの plist (bplist) は読まない。
/// 書き出しは Microsoft IME の形式 (Microsoft IME・Google 日本語入力・ATOK のどれでも取り込める)。
/// </summary>
public static class UserDictionaryFile
{
    /// <summary>取り込んだ結果。Skipped は読みがかなでない・短すぎるなどで飛ばした行の数。</summary>
    public sealed record ImportResult(List<UserWord> Words, int Skipped, string Encoding);

    /// <summary>バイナリの plist を選んだとき。</summary>
    public const string BinaryPlistMessage = "バイナリの plist は読めません。システム設定の「テキスト置換」の一覧からデスクトップへドラッグして書き出したファイルか、XML の plist (ターミナルで plutil -convert xml1 で変換したもの) を選んでください。";

    public static ImportResult Parse(byte[] bytes)
    {
        // バイナリの plist (bplist00 など) は文字コードとしても読めないので、先に見分けて理由を返す
        if (bytes is [0x62, 0x70, 0x6C, 0x69, 0x73, 0x74, ..]) throw new InvalidDataException(BinaryPlistMessage);
        var (text, encoding) = Decode(bytes);
        if (IsXmlPlist(text)) return ParseTextSubstitutions(text, encoding);
        var words = new List<UserWord>();
        var skipped = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] is '!' or '#') continue;
            var fields = line.Split('\t');
            if (fields.Length < 2)
            {
                skipped++;
                continue;
            }
            var reading = ReadingNormalizer.KatakanaToHiragana(fields[0].Trim());
            var word = fields[1].Trim();
            if (reading.Length < UserDictionary.MinReadingLength || word.Length == 0 || !reading.All(ReadingNormalizer.IsReadingChar))
            {
                skipped++;
                continue;
            }
            words.Add(new UserWord(reading, word));
        }
        return new ImportResult(words, skipped, encoding);
    }

    /// <summary>頭 (BOM・空白の後ろ) が XML の plist か。タブ区切りの辞書の行は &lt; で始まらない (読みに &lt; は使えない)。</summary>
    private static bool IsXmlPlist(string text)
    {
        var head = text.AsSpan().TrimStart('\uFEFF').TrimStart();
        return head.StartsWith("<?xml", StringComparison.Ordinal) || head.StartsWith("<!DOCTYPE plist", StringComparison.Ordinal) || head.StartsWith("<plist", StringComparison.Ordinal);
    }

    /// <summary>
    /// macOS の「テキスト置換」の書き出し (XML の plist) を読む。最上位は配列で、各要素の dict の shortcut (読み) と phrase (語) を取る。
    /// 読みが登録の決まり (<see cref="UserDictionary.Validate"/>: ひらがなを含み、読みに使える文字だけ) に合わない・短すぎる・語が登録できない件は飛ばして数える
    /// (Mac の標準の置換 omw → On my way! のような英字の読みは飛ばす)。
    /// 外へは何も取りに行かない: DTD (Apple の DTD の URL・外部実体) は読まず (DtdProcessing.Ignore)、XmlResolver も使わない。
    /// 壊れた XML・形の違う plist は InvalidDataException (取り込みの理由として画面に出る)。
    /// </summary>
    private static ImportResult ParseTextSubstitutions(string text, string encoding)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };
        XDocument document;
        try
        {
            // XML 宣言は文書の先頭にしか置けないので、頭の BOM・空白は除いてから渡す
            using var reader = XmlReader.Create(new StringReader(text.TrimStart('\uFEFF').TrimStart()), settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"plist (XML) として読めませんでした ({ex.LineNumber} 行目)。テキスト置換の一覧から書き出したファイルを選んでください。");
        }
        if (document.Root is not { Name.LocalName: "plist" } root || root.Elements().ToList() is not [{ Name.LocalName: "array" } array])
        {
            throw new InvalidDataException("テキスト置換の書き出しの形 (plist の中に配列が 1 つ) ではないため、取り込めませんでした。");
        }
        var words = new List<UserWord>();
        var skipped = 0;
        foreach (var item in array.Elements())
        {
            string? shortcut = null;
            string? phrase = null;
            if (item.Name.LocalName == "dict")
            {
                // dict の中は「key の次に値」の並び。値が string のものだけ読む
                var children = item.Elements().ToList();
                for (var i = 0; i + 1 < children.Count; i++)
                {
                    if (children[i].Name.LocalName != "key" || children[i + 1].Name.LocalName != "string") continue;
                    // key・string の中身は文字だけ。中に要素があるものは読まない (Value は子孫を再帰でたどるので、深い入れ子でスタックがあふれる)
                    if (children[i].HasElements || children[i + 1].HasElements) continue;
                    if (children[i].Value == "shortcut") shortcut = children[i + 1].Value;
                    else if (children[i].Value == "phrase") phrase = children[i + 1].Value;
                }
            }
            if (shortcut is null || phrase is null)
            {
                skipped++;
                continue;
            }
            var reading = UserDictionary.NormalizeReading(shortcut);
            var word = phrase.Trim();
            if (reading.Length < UserDictionary.MinReadingLength || UserDictionary.Validate(reading, word) is not null)
            {
                skipped++;
                continue;
            }
            words.Add(new UserWord(reading, word));
        }
        return new ImportResult(words, skipped, $"{encoding} (macOS のテキスト置換)");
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
