// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using System.Text.Json;

namespace Meltype.Update;

/// <summary>見つかった新しい版 (更新してよいと判定できたものだけ)。</summary>
public sealed record UpdateInfo(string Version, string DownloadUrl, string Sha256, long Size, string ReleaseUrl, string Summary = "")
{
    /// <summary>Swift に渡す形 (版・URL・SHA-256・サイズ・リリースページを改行でつなぐ。要約があれば 6 行目以降に出す)。</summary>
    public string ToLines()
    {
        var head = string.Join('\n', Version, DownloadUrl, Sha256, Size.ToString(System.Globalization.CultureInfo.InvariantCulture), ReleaseUrl);
        return string.IsNullOrEmpty(Summary) ? head : head + "\n" + Summary;
    }
}

/// <summary>
/// GitHub の最新 Release の JSON (releases/latest) から、「更新してよい新しい版か」を判定する純粋なロジック。
/// 通信は Swift 側 (URLSession) が行い、ここは文字列を受け取るだけ (System.Net は使わない)。
/// 取得元が乗っ取られた・壊れた場合に備え、URL・ファイル名・サイズ・SHA-256 を厳しく見て、1 つでも外れたら更新不可 (null) にする。
/// </summary>
public static class UpdateCheck
{
    /// <summary>ダウンロードを許す URL の先頭。ここ以外 (別ホスト・別リポジトリ) の資産は使わない。</summary>
    public const string DownloadPrefix = "https://github.com/whitewater-png/Meltype-for-Mac/releases/download/";

    /// <summary>リリースページとして開いてよい URL の先頭。</summary>
    public const string ReleasePagePrefix = "https://github.com/whitewater-png/Meltype-for-Mac/releases";

    /// <summary>zip のサイズの上限 (100 MB)。</summary>
    public const long MaxAssetSize = 100L * 1024 * 1024;

    /// <summary>受け取る JSON のサイズの上限 (1 MB)。releases/latest は通常数 KB なので、これを超えるものは異常として読まない。</summary>
    public const int MaxJsonBytes = 1024 * 1024;

    /// <summary>ダイアログに出す変更点の要約の文字数上限。</summary>
    public const int MaxSummaryChars = 600;

    /// <summary>ダイアログに出す変更点の要約の行数上限。</summary>
    public const int MaxSummaryLines = 10;

    private const int MaxBodyScanChars = 32_768;

    /// <summary>
    /// releaseJson を読み、currentVersion より新しい更新可能な版があればその情報を返す。無い・不正・判定できないときは null。
    /// 例外は外に出さない (IME を落とさない)。
    /// </summary>
    public static UpdateInfo? Evaluate(string? releaseJson, string? currentVersion)
    {
        try
        {
            if (string.IsNullOrEmpty(releaseJson) || Encoding.UTF8.GetByteCount(releaseJson) > MaxJsonBytes) return null;
            if (!TryParseVersion(currentVersion, out var current)) return null;

            using var document = JsonDocument.Parse(releaseJson, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            // 下書き・先行版は、利用者に見せない
            if (GetBool(root, "draft") || GetBool(root, "prerelease")) return null;

            var tag = GetString(root, "tag_name");
            if (!TryParseTag(tag, out var versionText, out var latest)) return null;
            if (Compare(latest, current) <= 0) return null;

            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            var expectedName = $"Meltype-mac-{versionText}.zip";
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object || GetString(asset, "name") != expectedName) continue;

                var url = GetString(asset, "browser_download_url");
                if (!IsExpectedDownloadUrl(url, tag!, expectedName)) return null;

                if (!asset.TryGetProperty("size", out var sizeElement) || !sizeElement.TryGetInt64(out var size) || size <= 0 || size > MaxAssetSize) return null;

                var sha = ParseDigest(GetString(asset, "digest"));
                if (sha is null) return null;

                var releaseUrl = GetString(root, "html_url");
                var safeReleaseUrl = IsExpectedReleaseUrl(releaseUrl) ? releaseUrl! : ReleasePagePrefix;
                var summary = SummarizeBody(GetString(root, "body"));
                return new UpdateInfo(versionText, url!, sha, size, safeReleaseUrl, summary);
            }
            return null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// ダウンロード URL が、このリポジトリの Release の「そのタグ・そのファイル名」だけを指しているか。
    /// 接頭辞の一致だけだと `../` や `%2e%2e` で別のパスへ逃げられるので、パス全体を完全一致で見て、
    /// パーセントエンコード・バックスラッシュ・空白・制御文字・`..`・ポート指定・query・fragment・ユーザー情報は全て拒否する。
    /// </summary>
    private static bool IsExpectedDownloadUrl(string? url, string tag, string fileName)
    {
        if (url is null || url.Length > 300) return false;
        foreach (var c in url)
            if (c is '%' or '\\' or ' ' or '#' or '?' or '@' || char.IsControl(c) || char.IsWhiteSpace(c) || c > '~') return false;
        if (url.Contains("..", StringComparison.Ordinal)) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" || !uri.IsDefaultPort) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        return uri.AbsolutePath == $"/whitewater-png/Meltype-for-Mac/releases/download/{tag}/{fileName}" && url == DownloadPrefix + tag + "/" + fileName;
    }

    /// <summary>
    /// リリースページ URL がこのリポジトリの /releases 配下だけを指し、改行・制御文字・`..` などを含まないか。
    /// `ToLines()` は改行区切りで Swift へ渡すため、改行文字の混入は行インジェクションになる。
    /// </summary>
    private static bool IsExpectedReleaseUrl(string? url)
    {
        if (url is null || url.Length > 300) return false;
        foreach (var c in url)
            if (c is '\\' or ' ' or '@' || char.IsControl(c) || char.IsWhiteSpace(c) || c > '~') return false;
        if (url.Contains("..", StringComparison.Ordinal)) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" || !uri.IsDefaultPort) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        const string pathPrefix = "/whitewater-png/Meltype-for-Mac/releases";
        return (uri.AbsolutePath == pathPrefix || uri.AbsolutePath.StartsWith(pathPrefix + "/", StringComparison.Ordinal))
            && (url == ReleasePagePrefix || url.StartsWith(ReleasePagePrefix + "/", StringComparison.Ordinal));
    }

    /// <summary>"sha256:" + 64 桁の 16 進だけを受け付け、小文字の 64 桁にして返す。</summary>
    private static string? ParseDigest(string? digest)
    {
        const string prefix = "sha256:";
        if (digest is null || !digest.StartsWith(prefix, StringComparison.Ordinal) || digest.Length != prefix.Length + 64) return null;
        var hex = digest[prefix.Length..];
        foreach (var c in hex)
            if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F')) return null;
        return hex.ToLowerInvariant();
    }

    /// <summary>タグ (v1.0.4 / v1.0.4-mac / 1.0.4) から版の数字を取り出す。それ以外の形 (-beta など) は受け付けない。</summary>
    private static bool TryParseTag(string? tag, out string versionText, out int[] parts)
    {
        versionText = "";
        parts = [];
        if (string.IsNullOrEmpty(tag) || tag.Length > 40) return false;
        var text = tag;
        if (text[0] is 'v' or 'V') text = text[1..];
        if (text.EndsWith("-mac", StringComparison.Ordinal)) text = text[..^4];
        if (!TryParseVersion(text, out parts)) return false;
        versionText = text;
        return true;
    }

    /// <summary>"1.0.4" のように、数字を . でつないだ 2〜4 個の形だけを数にする。</summary>
    private static bool TryParseVersion(string? text, out int[] parts)
    {
        parts = [];
        if (string.IsNullOrEmpty(text) || text.Length > 30) return false;
        var pieces = text.Split('.');
        if (pieces.Length is < 2 or > 4) return false;
        var numbers = new int[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            var piece = pieces[i];
            if (piece.Length is 0 or > 6) return false;
            foreach (var c in piece) if (c is < '0' or > '9') return false;
            numbers[i] = int.Parse(piece, System.Globalization.CultureInfo.InvariantCulture);
        }
        parts = numbers;
        return true;
    }

    /// <summary>数として比較する (1.0.10 > 1.0.9。桁が足りない側は 0 とみなす)。</summary>
    private static int Compare(int[] a, int[] b)
    {
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : 0;
            var y = i < b.Length ? b[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool GetBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>
    /// GitHub Release の本文 (Markdown) から、ダイアログ表示用の安全な短い要約を作る。
    /// 外から来る文字列のため、制御文字・Bidi 制御文字・HTML タグ・URL・Markdown 画像/装飾を除き、真の O(N) 線形走査で長さ・行数を制限する。
    /// </summary>
    public static string SummarizeBody(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var scanLen = Math.Min(body.Length, MaxBodyScanChars);
        var clippedInput = body.Length > MaxBodyScanChars;
        if (clippedInput && scanLen > 0 && char.IsHighSurrogate(body[scanLen - 1])) scanLen--;
        var lines = new List<string>(MaxSummaryLines);
        var truncated = clippedInput;
        var index = 0;

        while (index < scanLen)
        {
            var lineStart = index;
            while (index < scanLen && body[index] is not '\n' and not '\r') index++;
            var rawLine = body.AsSpan(lineStart, index - lineStart);
            if (index < scanLen && body[index] == '\r' && index + 1 < scanLen && body[index + 1] == '\n') index += 2;
            else if (index < scanLen) index++;

            var cleaned = CleanSummaryLine(rawLine);
            if (cleaned.Length == 0) continue;

            if (lines.Count >= MaxSummaryLines)
            {
                truncated = true;
                break;
            }
            lines.Add(cleaned);
        }

        if (lines.Count == 0) return "";

        var sb = new StringBuilder(Math.Min(MaxSummaryChars, 640));
        for (var i = 0; i < lines.Count; i++)
        {
            var separator = i == 0 ? 0 : 1;
            var remaining = MaxSummaryChars - sb.Length - separator;
            if (remaining <= 0)
            {
                truncated = true;
                break;
            }
            var line = lines[i];
            if (line.Length <= remaining)
            {
                if (separator == 1) sb.Append('\n');
                sb.Append(line);
            }
            else
            {
                if (separator == 1 && remaining >= 2)
                {
                    sb.Append('\n');
                    AppendSafePrefix(sb, line, remaining - 1);
                }
                else if (separator == 0)
                {
                    AppendSafePrefix(sb, line, remaining - 1);
                }
                truncated = true;
                break;
            }
        }

        var result = sb.ToString().TrimEnd();
        if (result.Length == 0) return "";
        if (!truncated) return result;

        // 末尾を "…" にして MaxSummaryChars 以内に収める
        if (result.EndsWith('…')) return result;
        if (result.Length >= MaxSummaryChars)
        {
            var cut = MaxSummaryChars - 1;
            if (cut > 0 && char.IsHighSurrogate(result[cut - 1])) cut--;
            result = result[..cut].TrimEnd();
        }
        return result.Length == 0 ? "" : result + "…";
    }

    private static void AppendSafePrefix(StringBuilder sb, string text, int maxChars)
    {
        if (maxChars <= 0) return;
        var len = Math.Min(text.Length, maxChars);
        if (len > 0 && len < text.Length && char.IsHighSurrogate(text[len - 1])) len--;
        if (len > 0) sb.Append(text, 0, len);
    }

    private static string CleanSummaryLine(ReadOnlySpan<char> raw)
    {
        // コードフェンス行 (``` / ~~~) はそのまま飛ばす
        var trimmedStart = raw.TrimStart();
        if (trimmedStart.StartsWith("```", StringComparison.Ordinal) || trimmedStart.StartsWith("~~~", StringComparison.Ordinal))
            return "";

        // 1. 制御文字・Bidi 制御文字・行区切り文字の除去と HTML タグ (<tag...>) の除去 (O(N))
        var stage1 = new StringBuilder(raw.Length);
        var noMoreGt = false;
        var i = 0;
        while (i < raw.Length)
        {
            var c = raw[i];
            if (IsUnsafeChar(c)) { i++; continue; }
            if (c == '<' && !noMoreGt && i + 1 < raw.Length && IsHtmlTagStart(raw[i + 1]))
            {
                var close = raw[(i + 1)..].IndexOf('>');
                if (close >= 0)
                {
                    i += close + 2;
                    continue;
                }
                noMoreGt = true;
            }
            stage1.Append(c == '\t' ? ' ' : c);
            i++;
        }

        var s = stage1.ToString();
        if (s.Length == 0) return "";

        // 2. 画像付きリンク [![alt](img)](url)・画像 ![alt](url) の除去、リンク [text](url) → text (O(N))
        var stage2 = new StringBuilder(s.Length);
        var noMoreBracket = false;
        var noMoreParen = false;
        i = 0;
        while (i < s.Length)
        {
            // 画像付きリンク: [![alt](img)](url) を丸ごと除去
            if (!noMoreBracket && !noMoreParen && s[i] == '[' && i + 2 < s.Length && s[i + 1] == '!' && s[i + 2] == '['
                && TrySkipLinkedImage(s, i, out var linkedImgEnd, ref noMoreBracket, ref noMoreParen))
            {
                i = linkedImgEnd;
                continue;
            }
            if (!noMoreBracket && !noMoreParen && s[i] == '!' && i + 1 < s.Length && s[i + 1] == '['
                && TrySkipMarkdownLink(s, i + 1, out _, out var imgEnd, ref noMoreBracket, ref noMoreParen))
            {
                i = imgEnd;
                continue;
            }
            if (!noMoreBracket && !noMoreParen && s[i] == '['
                && TrySkipMarkdownLink(s, i, out var label, out var linkEnd, ref noMoreBracket, ref noMoreParen))
            {
                stage2.Append(label);
                i = linkEnd;
                continue;
            }
            stage2.Append(s[i]);
            i++;
        }

        // 3. 行頭の見出し/引用記号を添字 1 回スライスで除去 (O(N)) し、水平線を落とす
        var t = stage2.ToString().Trim();
        var start = 0;
        while (start < t.Length && (t[start] is '#' or '>' || char.IsWhiteSpace(t[start]))) start++;
        if (start > 0) t = t[start..];

        if (IsHorizontalRule(t)) return "";

        var prefix = "";
        if (t.StartsWith("- ", StringComparison.Ordinal) || t.StartsWith("* ", StringComparison.Ordinal))
        {
            prefix = "・";
            var afterBullet = 2;
            while (afterBullet < t.Length && char.IsWhiteSpace(t[afterBullet])) afterBullet++;
            t = t[afterBullet..];
        }

        // 4. インライン装飾 (` / ** / __ / ~~ / *) を URL 除去より先に落とす (ht**tp**s:// 等の回避防止)
        var stage4 = new StringBuilder(t.Length);
        for (i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (c is '`' or '*') continue;
            if ((c == '_' || c == '~') && i + 1 < t.Length && t[i + 1] == c)
            {
                i++;
                continue;
            }
            stage4.Append(c);
        }

        // 5. 装飾除去後に生 URL (http:// / https://) を除去し、連続空白を圧縮する
        var u = stage4.ToString();
        var finalSb = new StringBuilder(prefix.Length + u.Length);
        finalSb.Append(prefix);
        var prevSpace = false;
        i = 0;
        while (i < u.Length)
        {
            if (StartsWithHttpUrl(u, i))
            {
                i = SkipUrl(u, i);
                continue;
            }
            var c = u[i];
            if (char.IsWhiteSpace(c))
            {
                if (!prevSpace && finalSb.Length > prefix.Length)
                {
                    finalSb.Append(' ');
                    prevSpace = true;
                }
                i++;
                continue;
            }
            prevSpace = false;
            finalSb.Append(c);
            i++;
        }

        var cleaned = finalSb.ToString().Trim();
        return cleaned == "・" ? "" : cleaned;
    }

    private static bool IsUnsafeChar(char c) =>
        (char.IsControl(c) && c != '\t') ||
        c is '\u061C' or '\u200E' or '\u200F' or '\u2028' or '\u2029' or '\uFEFF'
          or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    private static bool IsHtmlTagStart(char next) =>
        (next is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '/' or '!' or '?');

    private static bool TrySkipLinkedImage(string s, int openOuter, out int nextIndex, ref bool noMoreBracket, ref bool noMoreParen)
    {
        nextIndex = openOuter;
        if (!TrySkipMarkdownLink(s, openOuter + 2, out _, out var imgEnd, ref noMoreBracket, ref noMoreParen)) return false;
        if (imgEnd + 1 >= s.Length || s[imgEnd] != ']' || s[imgEnd + 1] != '(') return false;
        var closeOuter = s.IndexOf(')', imgEnd + 2);
        if (closeOuter < 0) { noMoreParen = true; return false; }
        nextIndex = closeOuter + 1;
        return true;
    }

    private static bool TrySkipMarkdownLink(string s, int openBracket, out string label, out int nextIndex, ref bool noMoreBracket, ref bool noMoreParen)
    {
        label = "";
        nextIndex = openBracket;
        var closeBracket = s.IndexOf(']', openBracket + 1);
        if (closeBracket < 0) { noMoreBracket = true; return false; }
        if (closeBracket + 1 >= s.Length || s[closeBracket + 1] != '(') return false;
        var closeParen = s.IndexOf(')', closeBracket + 2);
        if (closeParen < 0) { noMoreParen = true; return false; }
        label = s[(openBracket + 1)..closeBracket];
        nextIndex = closeParen + 1;
        return true;
    }

    private static bool StartsWithHttpUrl(string s, int index) =>
        s.AsSpan(index).StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        s.AsSpan(index).StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    private static int SkipUrl(string s, int index)
    {
        while (index < s.Length)
        {
            var c = s[index];
            if (char.IsWhiteSpace(c) || c is ')' or ']' or '>' or '"' or '\'' or '、' or '。' or '）' or '」' or '】') break;
            index++;
        }
        return index;
    }

    private static bool IsHorizontalRule(string t)
    {
        if (t.Length < 3) return false;
        var mark = t[0];
        if (mark is not ('-' or '*' or '_')) return false;
        var count = 0;
        foreach (var c in t)
        {
            if (c == mark) count++;
            else if (!char.IsWhiteSpace(c)) return false;
        }
        return count >= 3;
    }
}
