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
/// 書き出しの既定は Microsoft IME の形式 (Microsoft IME・Google 日本語入力・ATOK のどれでも取り込める)。
/// ほかに Google 日本語入力の形式 (UTF-8) と、macOS の「テキスト置換」の形式 (XML の plist) を選べる (要件 109。<see cref="UserDictionaryExportFormat"/>)。
/// 取り込む前の確認 (<see cref="Preview"/>。要件 113) は、取り込み (<see cref="Parse"/>) と同じ 1 行の読み方 (<see cref="ReadLine"/>) で数える
/// (テキスト置換の plist は、取り込みと同じ件の読み方 (<see cref="ReadTextSubstitutions"/>) で、件の行番号を付けて数える)。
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
            var (word, reason) = ReadLine(raw.TrimEnd('\r'));
            if (word is not null) words.Add(word);
            else if (reason is not null) skipped++;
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
        var words = new List<UserWord>();
        var skipped = 0;
        foreach (var (_, word, _, _) in ReadTextSubstitutions(text, lineInfo: false))
        {
            if (word is null) skipped++;
            else words.Add(word);
        }
        return new ImportResult(words, skipped, TextSubstitutionsEncoding(encoding));
    }

    private static string TextSubstitutionsEncoding(string encoding) => $"{encoding} (macOS のテキスト置換)";

    /// <summary>
    /// テキスト置換の plist の件を 1 件ずつ読む (取り込み <see cref="ParseTextSubstitutions"/> と、取り込む前の確認 <see cref="Preview"/> で共通)。
    /// Line はその件の要素 (dict) の始まりの行 (1 始まり。ファイルの頭の BOM・空白の行も数える)。lineInfo が false なら 0 (取り込みは行番号を使わない。
    /// 行の情報を持たせると、大きな plist で読むときの割り当てが倍ほどになる)。読めた件は Word、飛ばす件は Reason と、見せる中身 (読み ⇥ 語)。
    /// 壊れた XML・形の違う plist は InvalidDataException (最初の件を読む前に投げる)。
    /// </summary>
    private static IEnumerable<(int Line, UserWord? Word, string? Reason, string Text)> ReadTextSubstitutions(string text, bool lineInfo = true)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };
        // XML 宣言は文書の先頭にしか置けないので、頭の BOM・空白は除いてから渡す (除いた分の改行は、行番号に足し戻す)
        var trimmed = text.TrimStart('\uFEFF').TrimStart();
        var skippedLines = LineBreaks(text.AsSpan(0, text.Length - trimmed.Length));
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(trimmed), settings);
            document = XDocument.Load(reader, lineInfo ? LoadOptions.SetLineInfo : LoadOptions.None);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"plist (XML) として読めませんでした ({ex.LineNumber + skippedLines} 行目)。テキスト置換の一覧から書き出したファイルを選んでください。");
        }
        if (document.Root is not { Name.LocalName: "plist" } root || root.Elements().ToList() is not [{ Name.LocalName: "array" } array])
        {
            throw new InvalidDataException("テキスト置換の書き出しの形 (plist の中に配列が 1 つ) ではないため、取り込めませんでした。");
        }
        return ReadItems(array, skippedLines);

        static IEnumerable<(int Line, UserWord? Word, string? Reason, string Text)> ReadItems(XElement array, int lineOffset)
        {
            foreach (var item in array.Elements())
            {
                var line = ((IXmlLineInfo)item).HasLineInfo() ? ((IXmlLineInfo)item).LineNumber + lineOffset : 0;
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
                    yield return (line, null, TextSubstitutionShapeReason, item.Name.LocalName == "dict" ? "" : "<" + item.Name.LocalName + ">");
                    continue;
                }
                var reading = UserDictionary.NormalizeReading(shortcut);
                var word = phrase.Trim();
                var shown = shortcut + "\t" + phrase;
                if (reading.Length < UserDictionary.MinReadingLength)
                {
                    yield return (line, null, reading.Length == 0 ? EmptyReadingReason : ShortReadingReason, shown);
                    continue;
                }
                if (UserDictionary.Validate(reading, word) is { } invalid)
                {
                    yield return (line, null, invalid, shown);
                    continue;
                }
                yield return (line, new UserWord(reading, word), null, shown);
            }
        }
    }

    /// <summary>改行の数 (XmlReader と同じく、\r\n・\r・\n をそれぞれ 1 つと数える)。</summary>
    private static int LineBreaks(ReadOnlySpan<char> text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n'))) count++;
        }
        return count;
    }

    /// <summary>飛ばす理由: テキスト置換の件に、読み (shortcut) か語 (phrase) が無い。</summary>
    internal const string TextSubstitutionShapeReason = "形が合いません (テキスト置換の「入力」(shortcut) と「変換」(phrase) がありません)";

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
    /// 取り込む前の確認の結果。NewCount + ExistingCount + SkippedCount は、数える行 (空の行・! と # で始まる行を除く) の数 (テキスト置換の plist なら件の数)。
    /// 取り込み (<see cref="Parse"/> → <see cref="UserDictionary.AddMany"/>) との関係: 同じファイル・同じ辞書なら、
    /// 登録した数 = NewCount、登録済み・登録できなかった数 + 飛ばした行の数 = ExistingCount + SkippedCount。
    /// </summary>
    public sealed record ImportPreview(int NewCount, int ExistingCount, int SkippedCount, string Encoding,
        IReadOnlyList<PreviewWord> NewWords, IReadOnlyList<SkippedLine> SkippedLines);

    /// <summary>
    /// 取り込む前の確認 (要件 113): 取り込みと同じ規則で 1 行ずつ (テキスト置換の plist は 1 件ずつ。行番号は件の dict の行) 数える。登録はしない。
    /// 規則: 行の形・読み・単語 (<see cref="ReadLine"/>。plist は <see cref="ReadTextSubstitutions"/>) → 登録と同じそろえ方と検め (<see cref="UserDictionary.PrepareForAdd"/>・<see cref="UserDictionary.Validate"/>)
    /// → existing (今の辞書の語) にあれば登録済み → ファイルの前の行と同じなら飛ばす → 新しく入る語。
    /// 文字コードを読めない・バイナリの plist・壊れた plist は、取り込みと同じ InvalidDataException。
    /// </summary>
    public static ImportPreview Preview(byte[] bytes, IEnumerable<UserWord> existing, int sampleCount = PreviewSampleCount)
    {
        // 取り込み (Parse) と同じ順で形を見分ける: バイナリの plist は断り、XML の plist (テキスト置換) は件ごとに数える
        if (bytes is [0x62, 0x70, 0x6C, 0x69, 0x73, 0x74, ..]) throw new InvalidDataException(BinaryPlistMessage);
        var (text, encoding) = Decode(bytes);
        IEnumerable<(int Line, UserWord? Word, string? Reason, string Text)> entries;
        if (IsXmlPlist(text))
        {
            entries = ReadTextSubstitutions(text);
            encoding = TextSubstitutionsEncoding(encoding);
        }
        else
        {
            entries = text.Split('\n').Select((raw, i) =>
            {
                var line = raw.TrimEnd('\r');
                var (word, reason) = ReadLine(line);
                return (Line: i + 1, Word: word, Reason: reason, Text: line);
            });
        }
        var registered = existing.ToHashSet();
        var firstLine = new Dictionary<UserWord, int>();
        var newWords = new List<PreviewWord>();
        var skippedLines = new List<SkippedLine>();
        int added = 0, already = 0, skipped = 0;
        foreach (var (number, parsed, parsedReason, shown) in entries)
        {
            var reason = parsedReason;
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
                if (skippedLines.Count < sampleCount) skippedLines.Add(new SkippedLine(number, reason, Excerpt(shown)));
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

    /// <summary>
    /// 形式を選んで書き出す (要件 109)。written に書いた語の数、skipped にその形式で書けないため飛ばした語の数を返す。
    /// Microsoft IME の形式は <see cref="Export(IEnumerable{UserWord})"/> とまったく同じ出力 (飛ばす語は無い)。
    /// Google 日本語入力の形式・テキスト置換の形式は、1 行・1 要素に収まらない語 (空・タブ・改行・対になっていないサロゲートを含む。plist は XML 1.0 で書けない制御文字も) を飛ばす。
    /// ユーザー辞書の語は登録のときの検め (<see cref="UserDictionary.Validate"/>) と読み込みのときの検めを通っているので、ふつうは 1 語も飛ばない。
    /// </summary>
    public static byte[] Export(IEnumerable<UserWord> words, UserDictionaryExportFormat format, out int written, out int skipped)
    {
        switch (format)
        {
            case UserDictionaryExportFormat.Google:
                return ExportGoogle(words, out written, out skipped);
            case UserDictionaryExportFormat.TextSubstitutionPlist:
                return ExportTextSubstitutions(words, out written, out skipped);
            case UserDictionaryExportFormat.MsIme:
                var list = words as IReadOnlyCollection<UserWord> ?? words.ToList();
                written = list.Count;
                skipped = 0;
                return Export(list);
            default:
                // FFI は FormatFromNumber で知らない数を先に断るので、ここへはコードの誤りでしか来ない
                throw new ArgumentOutOfRangeException(nameof(format), format, "知らない書き出しの形式です。");
        }
    }

    /// <summary>FFI (meltype_userdict_export_format) の数 → 形式。知らない数なら null。</summary>
    public static UserDictionaryExportFormat? FormatFromNumber(int value) => value switch
    {
        0 => UserDictionaryExportFormat.MsIme,
        1 => UserDictionaryExportFormat.Google,
        2 => UserDictionaryExportFormat.TextSubstitutionPlist,
        _ => null,
    };

    /// <summary>
    /// Google 日本語入力の「エクスポート」と同じ形 (UTF-8・BOM なし、「読み[Tab]単語[Tab]品詞[Tab]コメント」の行、改行は LF)。品詞はすべて名詞、コメントは空。
    /// Google 日本語入力の辞書ツールの「インポート」と、Meltype の取り込み (<see cref="Parse"/>) で読める。
    /// </summary>
    private static byte[] ExportGoogle(IEnumerable<UserWord> words, out int written, out int skipped)
    {
        var builder = new StringBuilder();
        written = 0;
        skipped = 0;
        foreach (var word in words)
        {
            if (!IsWritable(word.Reading, xml: false) || !IsWritable(word.Word, xml: false))
            {
                skipped++;
                continue;
            }
            builder.Append(word.Reading).Append('\t').Append(word.Word).Append("\t名詞\t\n");
            written++;
        }
        return new UTF8Encoding(false).GetBytes(builder.ToString());
    }

    /// <summary>テキスト置換の plist の頭 (macOS がテキスト置換の一覧をドラッグで書き出したものと同じ宣言)。DTD の URL は書くだけで、読む側も取りに行かない。</summary>
    private const string PlistHeader = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n"
        + "<plist version=\"1.0\">\n";

    /// <summary>
    /// macOS の「テキスト置換」の書き出し (Text Substitutions.plist) と同じ形の XML の plist (UTF-8・BOM なし)。
    /// 最上位は配列で、1 語が 1 つの dict (phrase = 語、shortcut = 読み)。0 語なら空の配列 (&lt;array/&gt;)。
    /// System.Xml は使わずに手で書く (NativeAOT のライブラリを大きくしないため。書く文字は決まっているので、エスケープは &amp; &lt; &gt; " の 4 つで足りる)。
    /// </summary>
    private static byte[] ExportTextSubstitutions(IEnumerable<UserWord> words, out int written, out int skipped)
    {
        var entries = new StringBuilder();
        written = 0;
        skipped = 0;
        foreach (var word in words)
        {
            if (!IsWritable(word.Reading, xml: true) || !IsWritable(word.Word, xml: true))
            {
                skipped++;
                continue;
            }
            entries.Append("\t<dict>\n\t\t<key>phrase</key>\n\t\t<string>").Append(EscapeXml(word.Word))
                .Append("</string>\n\t\t<key>shortcut</key>\n\t\t<string>").Append(EscapeXml(word.Reading))
                .Append("</string>\n\t</dict>\n");
            written++;
        }
        var builder = new StringBuilder(PlistHeader);
        if (entries.Length == 0) builder.Append("<array/>\n");
        else builder.Append("<array>\n").Append(entries).Append("</array>\n");
        builder.Append("</plist>\n");
        return new UTF8Encoding(false).GetBytes(builder.ToString());
    }

    /// <summary>XML の文字データのエスケープ (&amp; を最初に置き換える)。</summary>
    private static string EscapeXml(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    /// <summary>
    /// 新しい 2 つの形式の 1 行・1 要素に書けるか: 空でなく、タブ・改行 (CR・LF) と対になっていないサロゲートを含まない。
    /// xml なら、XML 1.0 で書けない文字 (U+0000〜U+001F・U+FFFE・U+FFFF) も含まない (文字参照 &amp;#x1; にしても XML 1.0 では不正のため、飛ばす)。
    /// </summary>
    private static bool IsWritable(string text, bool xml)
    {
        if (text.Length == 0) return false;
        var span = text.AsSpan();
        while (span.Length > 0)
        {
            if (Rune.DecodeFromUtf16(span, out var rune, out var consumed) != System.Buffers.OperationStatus.Done) return false;
            if (rune.Value is 0x09 or 0x0A or 0x0D) return false;
            if (xml && (rune.Value < 0x20 || rune.Value is 0xFFFE or 0xFFFF)) return false;
            span = span[consumed..];
        }
        return true;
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

/// <summary>
/// ユーザー辞書の書き出しの形式 (要件 109)。数は FFI (meltype_userdict_export_format) と Mac の辞書アプリ (MeltypeDictionaryKit の ExportFormat) が使うので変えない。
/// </summary>
public enum UserDictionaryExportFormat
{
    /// <summary>Microsoft IME の一覧の形式 (UTF-16 LE・BOM 付き、品詞はすべて名詞)。今までの書き出し。</summary>
    MsIme = 0,

    /// <summary>Google 日本語入力の形式 (UTF-8・BOM なし、「読み[Tab]単語[Tab]名詞[Tab]」)。</summary>
    Google = 1,

    /// <summary>macOS の「テキスト置換」の形式 (XML の plist。phrase = 語、shortcut = 読み)。</summary>
    TextSubstitutionPlist = 2,
}
