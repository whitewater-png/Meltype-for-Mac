// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Detection;

/// <summary>
/// 英語の固有名詞 (dictionaries/propernouns.txt)。小文字で引き、正しい大文字小文字の形 (GitHub, iPhone) を返す。
/// ローマ字としても読めてしまう固有名詞 (amazon, adobe) を英語として扱うのに使う。
/// </summary>
public sealed class ProperNouns
{
    private readonly Dictionary<string, string> _canonical = new(StringComparer.Ordinal);
    private readonly WordList _words = new();

    private static readonly Lazy<ProperNouns> EmbeddedInstance = new(LoadEmbedded);

    private static ProperNouns LoadEmbedded()
    {
        var nouns = new ProperNouns();
        nouns.AddText(DictionarySource.ReadEmbedded("propernouns.txt"));
        return nouns;
    }

    public static ProperNouns Load(string? userDirectory)
    {
        if (userDirectory is null) return EmbeddedInstance.Value;
        var path = Path.Combine(userDirectory, "propernouns.txt");
        if (!File.Exists(path)) return EmbeddedInstance.Value;
        var nouns = LoadEmbedded();
        try
        {
            nouns.AddText(Config.SafeFile.ReadAllText(path) ?? "");
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"ユーザーの固有名詞辞書を読めませんでした: {ex.Message}");
        }
        return nouns;
    }

    public void AddText(string text)
    {
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            foreach (var word in line.Split([' ', '\t', '\r', ','], StringSplitOptions.RemoveEmptyEntries))
            {
                // 長すぎる語は入れない (英語の判定の WordList に渡すと、先頭部分をすべて覚えるので長さの 2 乗のメモリを使う)
                if (word.Length > WordList.MaxWordLength || !word.All(char.IsAsciiLetterOrDigit)) continue;
                var lower = word.ToLowerInvariant();
                _canonical.TryAdd(lower, word);
                _words.Add(lower);
            }
        }
    }

    /// <summary>小文字の綴り (英語辞書に足す用)。</summary>
    public IEnumerable<string> LowercaseWords => _canonical.Keys;

    public bool Contains(string lower) => _canonical.ContainsKey(lower);

    public bool HasPrefix(string lower) => _words.HasPrefix(lower);

    /// <summary>正しい大文字小文字の形。固有名詞でなければ null。</summary>
    public string? Canonical(string lower) => _canonical.TryGetValue(lower, out var word) ? word : null;

    /// <summary>
    /// すべて小文字で打った語を自動で正しい大文字・小文字に直す形 (iphone → iPhone、iphone's → iPhone's)。直さないなら null。
    /// 直すのは、小文字と 2 文字目以降の大文字を両方含む固有名詞 (iPhone・GitHub・macOS など) だけ。
    /// 先頭だけ大文字 (Google) や全大文字 (LINE) の語、自分で大文字を混ぜて打った語 (IPHONE) はそのままにする。
    /// </summary>
    public string? AutoCanonical(string raw) =>
        string.IsNullOrEmpty(raw) ? null : AutoCanonical(raw.AsSpan());

    /// <summary>部分文字列を割り当てずに判定する Span 版の <see cref="AutoCanonical(string)"/>。</summary>
    public string? AutoCanonical(ReadOnlySpan<char> raw)
    {
        if (raw.IsEmpty) return null;
        var possessive = raw.Length > 2 && raw.EndsWith("'s", StringComparison.Ordinal);
        var stem = possessive ? raw[..^2] : raw;
        if (!_canonical.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(stem, out var word) || !IsMixedInternalUpper(word)) return null;
        return possessive ? word + "'s" : word;
    }

    private static bool IsMixedInternalUpper(string word)
    {
        var hasLower = false;
        var hasInternalUpper = false;
        for (var i = 0; i < word.Length; i++)
        {
            if (char.IsAsciiLetterLower(word[i])) hasLower = true;
            else if (i > 0 && char.IsAsciiLetterUpper(word[i])) hasInternalUpper = true;
        }
        return hasLower && hasInternalUpper;
    }
}
