// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 要件 147: 英単語のすぐ後ろ (空白なし) で打ち終わった まで・でも・かな・ごと・だし を、英単語 (made・demo・kana・goto・dashi) にしない (PDF|made → PDFまで)。
/// 続けて打った形 (PDFmadeyomu) は前から日本語で、そこで打ち終わったときだけ英字になっていた。英文の I made は前が空白なので、ここには来ない。
/// 2 つの英単語をくっつけた綴り (livedemo) も日本語になるので、英語の綴りが続きやすい所では、前の語が名前とはっきり分かるときだけにする。
/// </summary>
public sealed partial class CompositionDetector
{
    /// <summary>英単語のすぐ後ろでは日本語と読む綴りか (まで・でも・かな・ごと・だし)。</summary>
    private static bool IsKanaWordAfterEnglish(string typed) => typed is "made" or "demo" or "kana" or "goto" or "dashi";

    /// <summary>数字で終わる名前 (iPhone15) のすぐ後ろでは日本語と読む綴りか。kara・dane (から・だね) は、macOS のスペルチェッカーが英単語と答える。</summary>
    internal static bool IsKanaWordAfterDigits(string typed) => IsKanaWordAfterEnglish(typed) || typed is "kara" or "dane";

    /// <summary>英字か数字で終わる文字列か。</summary>
    internal static bool EndsWithLetterOrDigit(string? text) => text is [.., var last] && char.IsAsciiLetterOrDigit(last);

    /// <summary>英文の中でしか使わない語。</summary>
    private static readonly HashSet<string> SentenceOnlyWords =
    [
        "a", "an", "the", "this", "that", "these", "those", "my", "your", "our", "his", "her", "their", "its", "i", "you", "we", "they", "he", "she", "it", "who",
        "is", "are", "was", "were", "be", "been", "have", "has", "had", "and", "or", "but", "in", "on", "at", "of", "to", "for", "with", "from", "by", "not", "just", "very",
    ];

    /// <summary>英文の中でしか使わない語か (the・The・I)。全部大文字の略語 (IT) は除く。</summary>
    private static bool IsSentenceOnlyWord(string word) => word.Skip(1).All(char.IsAsciiLetterLower) && SentenceOnlyWords.Contains(word.ToLowerInvariant());

    /// <summary>前の文脈によらず、英字と覚えた語か (日本語の後ろで覚えた答えも見る)。</summary>
    private bool IsLearnedEnglish(string word) => Memory is { } memory && (memory.Get(word) == true || memory.Get(word, context: false) == true || memory.Get(word, context: true) == true);

    /// <summary>. の後ろの綴りが、拡張子・ドメイン・番号か (readme.md・example.com・v1.0)。一覧に無い英単語 (com.example.web の web) は、点でつないだ名前の途中とみる。</summary>
    private bool IsExtension(string name) =>
        name.ToLowerInvariant() is var lower && (DomainSuffixes.Contains(lower) || FileExtensions.Contains(lower) || SplitStems.Contains(lower) || !IsKnownEnglishWord(lower));

    /// <summary>
    /// 英単語のすぐ後ろの typed (made・demo …) を、英単語にせず日本語と読むか。すぐ前が英字か数字のときだけ。
    /// before は、typed のすぐ前までの見えている文字列 (確定した文字も含む)。inSentence は、英文の途中か、コマンドの後ろか。
    /// </summary>
    private bool ReadsAsKana(string typed, string before, bool inSentence)
    {
        if (IsLearnedEnglish(typed)) return false;
        // 空白も日本語も含まない並び (docs/my-live) を、最後の語 (live) と、その前 (docs/my-) に分ける
        var from = before.Length;
        while (from > 0 && before[from - 1] is > ' ' and <= '~') from--;
        var token = before[from..];
        var start = token.Length;
        while (start > 0 && char.IsAsciiLetterOrDigit(token[start - 1])) start--;
        var (symbols, name) = (token[..start], token[start..]);
        if (name.Length == 0) return false; // 記号のすぐ後ろ ((PDF)|made) は、今までどおり
        // URL・メールアドレス・ハッシュタグの中は英字。番号の # (PR#123) は除く
        var isNumber = name.All(char.IsAsciiDigit);
        if (symbols.Contains(":/", StringComparison.Ordinal) || symbols.Contains('@') || symbols.Contains('#') && !isNumber) return false;
        // 数字と記号だけの並び (100、10/5、2026-10-05) に、英語の綴りは続かない
        if (!token.Any(char.IsAsciiLetter)) return true;
        // つなげて 1 語の英単語 (Hand|made。MyHand|made は最後の大文字から) と、英文の中でしか使わない語のすぐ後ろ (my|demo)。1 文字の I・A は名前のことがある。- の入った決まった語 (log-in) は除く
        var gap = start > 0 ? token[start - 1] : from > 0 ? before[from - 1] : '\0';
        var last = name[Math.Max(0, name.AsSpan().LastIndexOfAnyInRange('A', 'Z'))..];
        if (last.All(char.IsAsciiLetter) && (last + typed).ToLowerInvariant() is var joined && (IsBundledEnglishWord(joined) || IsSpellWord(joined))) return false;
        if (IsSentenceOnlyWord(name) && name is not ("I" or "A") && !IsHyphenatedEnglishWord(token.ToLowerInvariant())) return false;

        // 1 つ前の語。空白か - で区切ったもの (Visual Studio |Code、Hello-|Work)
        var afterSpace = gap is ' ' or '\u00a0';
        var earlier = afterSpace ? before[..from].TrimEnd(' ', '\u00a0') : gap == '-' ? token[..(start - 1)] : "";
        var previous = earlier[(earlier.LastIndexOfAny([' ', '\u00a0', '\u3000', '\t', '\n', '\r', '-', '/']) + 1)..];
        // 名前とはっきり分かる語: 拡張子つき (readme.md)、途中に大文字がある (PDF・iPhone)、大文字のある語 + - + 数字 (GPT-4)、
        // 大文字で始まる固有名詞 (Zoom)、大文字で始まる語が続いた名前 (Visual Studio Code。Google. や It's のような、記号の入った語の後ろは除く)
        if (gap == '.' && IsExtension(name) || name.Skip(1).Any(char.IsAsciiLetterUpper) || isNumber && gap == '-' && previous.Any(char.IsAsciiLetterUpper) ||
            char.IsAsciiLetterUpper(name[0]) && (_proper.Contains(name.ToLowerInvariant()) ||
                previous is [>= 'A' and <= 'Z', ..] && previous.All(char.IsAsciiLetterOrDigit) && !IsSentenceOnlyWord(previous))) return true;
        // 英語の綴りが続きやすい所: 英文の途中とコマンドの後ろ、the・my などと空白の後ろ、パスの中、点や - でつないだ名前 (e-mail のような決まった語は除く)
        return !(inSentence || afterSpace && IsSentenceOnlyWord(previous) || symbols.Contains('/') || gap == '.' ||
            symbols.Contains('-') && !IsHyphenatedEnglishWord(token.ToLowerInvariant()));
    }

    /// <summary>単位 i のすぐ前までの、見えている文字列 (確定した文字 + ここまでの区間 + 英単語の後ろの数字)。語の頭の - は、英字が続くと半角に戻るので - とみる。</summary>
    private static string TextBefore(IReadOnlyList<CompositionUnit> units, List<CompositionSegment> segments, int japaneseStart, int i, string? precedingTail) =>
        precedingTail + string.Concat(segments.Select(s => s.IsEnglish || s.Raw == "-" ? s.Raw : s.Kana)) + Raw(units, japaneseStart, i);
}
