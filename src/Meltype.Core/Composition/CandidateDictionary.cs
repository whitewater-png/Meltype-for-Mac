// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 変換候補の補助辞書 (読み → 候補)。Microsoft IME の変換エンジンは最有力の 1 候補しか返さないので、
/// 同音異義語 (はし → 橋/箸/端、とうてん → 当店/読点) はここから出す。
/// 形式は 1 行に「読み 候補 候補 …」。# 以降はコメント。
/// 組み込みの dictionaries/candidates.txt と %LOCALAPPDATA%\Meltype\dictionaries\candidates.txt を読む。
/// </summary>
public sealed class CandidateDictionary
{
    private readonly Dictionary<string, List<string>> _entries = new(StringComparer.Ordinal);

    public int Count => _entries.Count;

    private static readonly Lazy<CandidateDictionary> EmbeddedInstance = new(LoadEmbedded);

    private static CandidateDictionary LoadEmbedded()
    {
        var dictionary = new CandidateDictionary();
        dictionary.AddText(Detection.DictionarySource.ReadEmbedded("candidates.txt"));
        dictionary.AddTabText(Detection.DictionarySource.ReadEmbedded("emoji.txt"));
        // Unicode CLDR の日本語の名前・キーワードから作った絵文字 (手で書いた emoji.txt の後に並ぶ)
        dictionary.AddTabText(Detection.DictionarySource.ReadEmbedded("emoji-cldr.txt"));
        // 英字で書く語 (リナックス → Linux)。JMdict から作ったもの
        dictionary.AddText(Detection.DictionarySource.ReadEmbedded("loanwords.txt"));
        // JMdict に無い社名・サービス名 (しゃおみ → Xiaomi)。手で書いたもの
        dictionary.AddText(Detection.DictionarySource.ReadEmbedded("brands.txt"));
        return dictionary;
    }

    public static CandidateDictionary Load(string? userDirectory)
    {
        if (userDirectory is null) return EmbeddedInstance.Value;
        var emoji = Path.Combine(userDirectory, "emoji.txt");
        var path = Path.Combine(userDirectory, "candidates.txt");
        var hasEmoji = File.Exists(emoji);
        var hasCandidates = File.Exists(path);
        if (!hasEmoji && !hasCandidates) return EmbeddedInstance.Value;
        var dictionary = LoadEmbedded();
        if (hasEmoji)
        {
            try
            {
                dictionary.AddTabText(Config.SafeFile.ReadAllText(emoji) ?? "");
            }
            catch (Exception ex)
            {
                Diagnostics.Log.Warn($"ユーザーの絵文字辞書を読めませんでした: {ex.Message}");
            }
        }
        if (hasCandidates)
        {
            try
            {
                dictionary.AddText(Config.SafeFile.ReadAllText(path) ?? "");
            }
            catch (Exception ex)
            {
                Diagnostics.Log.Warn($"ユーザーの候補辞書を読めませんでした: {ex.Message}");
            }
        }
        return dictionary;
    }

    public void AddText(string text)
    {
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            var parts = line.Split([' ', '\t', '\r', '　'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            Add(parts[0], parts.Skip(1));
        }
    }

    /// <summary>
    /// 絵文字・顔文字の辞書 (emoji.txt)。顔文字には空白や # が入るので、区切りはタブだけ、コメントは行頭の # だけ。
    /// </summary>
    public void AddTabText(string text)
    {
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.TrimStart().StartsWith('#')) continue;
            var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2) continue;
            Add(parts[0], parts.Skip(1));
        }
    }

    /// <summary>読みそのものが辞書にあるか (先頭一致ではなく)。</summary>
    public bool Contains(string reading) => _entries.ContainsKey(reading);

    public void Add(string reading, IEnumerable<string> words)
    {
        // 制御文字・書式文字を含む読み・語は入れない (ユーザー辞書と同じ決まり。データフォルダの dictionaries/ に置いた
        // 利用者の辞書から、見えない文字を候補に出して確定させないため)
        if (UserDictionary.HasUnsafeText(reading)) return;
        List<string>? list = null;
        foreach (var word in words)
        {
            if (UserDictionary.HasUnsafeText(word)) continue;
            if (list is null && !_entries.TryGetValue(reading, out list)) _entries[reading] = list = [];
            if (!list.Contains(word)) list.Add(word);
        }
    }

    /// <summary>
    /// 文節の読みに対する候補。文節は助詞などを含む (はしを) ので、辞書にある最長の先頭部分を置き換え、
    /// 残りはかなのまま付ける (箸を / 端を)。
    /// </summary>
    // 語の後ろに付いていてよい助詞・「だ」など
    internal static readonly HashSet<string> Endings =
        ["", "を", "が", "は", "に", "で", "と", "も", "へ", "の", "や", "な", "だ", "です", "から", "まで", "より", "って", "とか", "さ", "ね", "よ"];

    public IReadOnlyList<string> Lookup(string reading)
    {
        for (var length = reading.Length; length >= 1; length--)
        {
            // 1 文字の読み (い → 位 胃 …) は、その読みだけの文節のときだけ (いきを → 位きを にしない)。
            if (length == 1 && reading.Length > 1) break;
            // 残りが助詞など (はし|を) のときだけ。語の途中 (ふく|ざつな → 服ざつな) では使わない。
            if (!Endings.Contains(reading[length..])) continue;
            if (_entries.TryGetValue(reading[..length], out var words))
            {
                var rest = reading[length..];
                return words.Select(w => w + rest).ToList();
            }
        }
        return [];
    }
}
