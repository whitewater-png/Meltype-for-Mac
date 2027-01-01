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
    /// <summary>自動で直す形の上書き (小文字 → 正式な表記。値が小文字のままの語は直さない)。propernouns-auto.txt と、ユーザーの propernouns.txt。</summary>
    private readonly Dictionary<string, string> _auto = new(StringComparer.Ordinal);

    private static readonly Lazy<ProperNouns> EmbeddedInstance = new(LoadEmbedded);

    private static ProperNouns LoadEmbedded()
    {
        var nouns = new ProperNouns();
        nouns.AddText(DictionarySource.ReadEmbedded("propernouns.txt"));
        foreach (var word in Words(DictionarySource.ReadEmbedded("propernouns-auto.txt"))) nouns._auto[word.ToLowerInvariant()] = word;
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
            nouns.AddUserText(Config.SafeFile.ReadAllText(path) ?? "");
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"ユーザーの固有名詞辞書を読めませんでした: {ex.Message}");
        }
        return nouns;
    }

    public void AddText(string text)
    {
        foreach (var word in Words(text))
        {
            var lower = word.ToLowerInvariant();
            _canonical.TryAdd(lower, word);
            _words.Add(lower);
        }
    }

    /// <summary>
    /// ユーザーの propernouns.txt を足す。書いた表記が同梱の表記より優先で、1 行に 1 語だけ書いた語は、先頭だけ大文字でも自動で直す (要件 200)。
    /// 小文字で書いた語 (google) は、自動では直さない。正しい形の候補は同梱の表記を残す。
    /// </summary>
    public void AddUserText(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var words = Words(line).ToList();
            foreach (var word in words)
            {
                var lower = word.ToLowerInvariant();
                // 1 行に 2 語以上 (Visual Studio Code) なら、先頭だけ大文字の語は自動の対象にしない。普通の code・new まで大文字になるため
                if (words.Count == 1 || word == lower || word.AsSpan(1).ContainsAnyInRange('A', 'Z')) _auto[lower] = word;
                if (word != lower) _canonical[lower] = word;
                else _canonical.TryAdd(lower, word);
                _words.Add(lower);
            }
        }
    }

    private static IEnumerable<string> Words(string text)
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
                yield return word;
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
    /// 直すのは、小文字と 2 文字目以降の大文字を両方含む固有名詞 (iPhone・GitHub・macOS など) と、
    /// propernouns-auto.txt の名前 (Google・NVIDIA。要件 200) と、ユーザーの propernouns.txt の語。
    /// 普通の英単語と同じ綴りの名前 (apple・line) や、自分で大文字を混ぜて打った語 (IPHONE) はそのままにする。
    /// </summary>
    public string? AutoCanonical(string raw) =>
        string.IsNullOrEmpty(raw) ? null : AutoCanonical(raw.AsSpan());

    /// <summary>部分文字列を割り当てずに判定する Span 版の <see cref="AutoCanonical(string)"/>。</summary>
    public string? AutoCanonical(ReadOnlySpan<char> raw)
    {
        if (raw.IsEmpty) return null;
        var possessive = raw.Length > 2 && raw.EndsWith("'s", StringComparison.Ordinal);
        var stem = possessive ? raw[..^2] : raw;
        if (_auto.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(stem, out var word))
        {
            if (stem.SequenceEqual(word)) return null;
        }
        else if (!_canonical.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(stem, out word) || !IsMixedInternalUpper(word)) return null;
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
