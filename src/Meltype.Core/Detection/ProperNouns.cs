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
}
