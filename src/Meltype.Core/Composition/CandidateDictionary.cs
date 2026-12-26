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

    // 絵文字・顔文字の辞書 (AddTabText) から読んだ「読み → 語」の組と、普通の補助辞書 (AddText) から読んだ組 (要件 075)
    private readonly HashSet<(string Reading, string Word)> _emojiPairs = [];
    private readonly HashSet<(string Reading, string Word)> _plainPairs = [];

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
            foreach (var word in parts.Skip(1)) _plainPairs.Add((parts[0], word));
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
            foreach (var word in parts.Skip(1)) _emojiPairs.Add((parts[0], word));
        }
    }

    /// <summary>普通の補助辞書 (candidates.txt など) に、同じ「読み → 語」の組があるか。</summary>
    internal bool IsPlainPair(string reading, string word) => _plainPairs.Contains((reading, word));

    /// <summary>
    /// 「読み → 語」の組が、普通の語の代わりにならないものか: 絵文字・顔文字の辞書の語は全部、普通の補助辞書の語は、かなも漢字も 1 字も無いもの (NAND・★・ー)。
    /// 変換中の Delete の守り (要件 140) が、「ほかの語が残っている」と数えないために使う。両方の辞書にある組は、普通の補助辞書の語として文字で見る (<see cref="IsEmojiChoice"/> と同じ)。
    /// </summary>
    internal bool IsEnglishOrSymbol(string reading, string word) =>
        IsPlainPair(reading, word) ? !HasKanaOrKanji(word) : _emojiPairs.Contains((reading, word));

    /// <summary>かな (半角カタカナも) か漢字を 1 字でも含むか。ー や 々 だけのものは記号とみなす (含まない)。</summary>
    internal static bool HasKanaOrKanji(string text) =>
        text.EnumerateRunes().Any(r => r.Value is >= 0x3041 and <= 0x3096 or >= 0x30A1 and <= 0x30FA or >= 0xFF66 and <= 0xFF6F or >= 0xFF71 and <= 0xFF9D
            or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x3FFFF);

    /// <summary>
    /// 要件 075: 確定した文節 (読み → 候補) が、学習しない絵文字・顔文字の候補か。助詞つきの文節 (えがおが → 😊が) は、助詞を外した形でも調べる。
    /// 対象: 絵文字辞書にある組で、語が Unicode の絵文字を含む、または 2 文字以上の顔文字。
    /// 対象外: 1 文字の記号 (★ ° € 矢印・括弧)、普通の補助辞書にも同じ組がある語。
    /// 辞書に無い絵文字 (変換エンジンの別辞書から出るもの) は、語が Unicode の絵文字なら対象。
    /// </summary>
    public bool IsEmojiChoice(string reading, string text)
    {
        foreach (var ending in Endings)
        {
            if (ending.Length > 0 && !(reading.EndsWith(ending, StringComparison.Ordinal) && text.EndsWith(ending, StringComparison.Ordinal))) continue;
            var r = reading[..^ending.Length];
            var t = text[..^ending.Length];
            if (r.Length == 0 || t.Length == 0) continue;
            if (IsPlainPair(r, t)) continue;
            if (ContainsEmoji(t)) return true;
            if (_emojiPairs.Contains((r, t)) && RuneCountWithoutSelectors(t) >= 2) return true;
        }
        return false;
    }

    private static int RuneCountWithoutSelectors(string text)
    {
        var count = 0;
        foreach (var rune in text.EnumerateRunes()) if (rune.Value is not (0xFE0E or 0xFE0F)) count++;
        return count;
    }

    /// <summary>
    /// 文字列が Unicode の絵文字を含むか。C# の標準には Emoji の判定が無いので、Emoji_Presentation を持つ範囲の小さな表で見る。
    /// 異体字選択子 U+FE0F・キーキャップ U+20E3・ZWJ U+200D を含めば真。記号・ASCII・数字・かな・漢字だけなら偽。
    /// 限界: U+FE0F の無い文字表示の絵文字 (☺ ❤ ✂ ☎ など) は偽 (1 文字の記号と同じ扱い)。
    /// </summary>
    public static bool ContainsEmoji(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var v = rune.Value;
            if (v is 0xFE0F or 0x20E3 or 0x200D) return true;
            foreach (var (from, to) in EmojiRanges) if (v >= from && v <= to) return true;
        }
        return false;
    }

    private static readonly (int From, int To)[] EmojiRanges =
    [
        (0x1F300, 0x1F64F), (0x1F680, 0x1F6FF), (0x1F7E0, 0x1F7EB), (0x1F7F0, 0x1F7F0), (0x1F900, 0x1F9FF), (0x1FA70, 0x1FAFF), (0x1F1E6, 0x1F1FF),
        (0x1F004, 0x1F004), (0x1F0CF, 0x1F0CF), (0x1F170, 0x1F171), (0x1F17E, 0x1F17F), (0x1F18E, 0x1F18E), (0x1F191, 0x1F19A),
        (0x1F201, 0x1F202), (0x1F21A, 0x1F21A), (0x1F22F, 0x1F22F), (0x1F232, 0x1F23A), (0x1F250, 0x1F251),
        (0x231A, 0x231B), (0x23E9, 0x23F3), (0x23F8, 0x23FA), (0x25FD, 0x25FE), (0x2614, 0x2615), (0x2648, 0x2653), (0x267F, 0x267F), (0x2693, 0x2693),
        (0x26A1, 0x26A1), (0x26AA, 0x26AB), (0x26BD, 0x26BE), (0x26C4, 0x26C5), (0x26CE, 0x26CE), (0x26D4, 0x26D4), (0x26EA, 0x26EA), (0x26F2, 0x26F3),
        (0x26F5, 0x26F5), (0x26FA, 0x26FA), (0x26FD, 0x26FD), (0x2705, 0x2705), (0x270A, 0x270B), (0x2728, 0x2728), (0x274C, 0x274C), (0x274E, 0x274E),
        (0x2753, 0x2755), (0x2757, 0x2757), (0x2795, 0x2797), (0x27B0, 0x27B0), (0x27BF, 0x27BF), (0x2B1B, 0x2B1C), (0x2B50, 0x2B50), (0x2B55, 0x2B55),
    ];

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
        return LookupAsciiWords(reading);
    }

    // 英字を含む語 (りなっくす → Linux) の後ろにだけ、ほかに付いていてよい語尾 (要件 138)。Endings に足すと、登録語・専門用語集・
    // 絵文字を学習しない判定の範囲まで変わるので分けてある。どれかが別のものの末尾になる組は無いので、当たる語尾は 1 つだけ
    private static readonly string[] AsciiWordEndings = ["では", "にも", "には", "とは", "でも", "だった", "でした"];

    /// <summary>補助辞書の語の後ろに付く語尾の全部 (語だけの "" も)。どれか 1 つを外せば、辞書にある組になる。</summary>
    internal static readonly string[] AllEndings = [.. Endings, .. AsciiWordEndings];

    /// <summary>
    /// <see cref="Endings"/> では当たらない読みを、語 + では・だった など (りなっくす|では → Linuxでは) として引く (要件 138)。
    /// 普通の補助辞書の英字を含む語だけ。漢字の語は変換エンジンが出し、絵文字は あくまでも に 😈 が出るなど余計な候補が増えるので足さない。
    /// </summary>
    private IReadOnlyList<string> LookupAsciiWords(string reading)
    {
        foreach (var ending in AsciiWordEndings)
        {
            if (!reading.EndsWith(ending, StringComparison.Ordinal)) continue;
            var head = reading[..^ending.Length];
            // 2 文字以下の読みは普通の語と重なりやすい (なん|でも → NaNでも、たす|には → TASには、ぴん|とは → pingとは) ので使わない。損: らん|では → LANでは は出ない
            if (head.Length < 3 || !_entries.TryGetValue(head, out var words)) return [];
            return words.Where(w => w.Any(char.IsAsciiLetter) && IsPlainPair(head, w)).Select(w => w + ending).ToList();
        }
        return [];
    }
}
