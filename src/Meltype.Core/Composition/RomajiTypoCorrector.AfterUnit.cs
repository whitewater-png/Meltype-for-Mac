// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>数字の後ろの単位 (4K・5kg) のすぐ後ろの読みを、語で区切ってみた結果 (要件 146)。</summary>
/// <param name="Cost">不自然さ。小さいほど自然。</param>
/// <param name="FirstLength">先頭の語の文字数。</param>
/// <param name="FirstIsSuffix">先頭が、助詞か、その単位のすぐ後ろによく来る語 (画質・以上) か。</param>
/// <param name="Unknown">知らないかなが、どこかに残るか。</param>
/// <param name="FirstUnknown">先頭の語が、知らない語か。</param>
/// <param name="OnlyPrefix">知っている語の頭でしかないか (もーど の もー)。打っている途中に起きる。</param>
/// <param name="FirstIsEnding">先頭が、名詞の後ろには来ない付属語 (た・ます) だけか。</param>
/// <param name="English">同梱の一覧の英単語から始まるか (4K|monitor)。</param>
/// <param name="Broken">ローマ字として読めない英字が残るか。</param>
/// <param name="Length">見た文字数。</param>
internal readonly record struct UnitFollow(double Cost, int FirstLength, bool FirstIsSuffix, bool Unknown, bool FirstUnknown = false, bool OnlyPrefix = false, bool FirstIsEnding = false, bool English = false, bool Broken = false, int Length = 0)
{
    /// <summary>後ろに何も無い。</summary>
    public static readonly UnitFollow Nothing = new(0, 0, false, false);

    /// <summary>2 文字以上の、知っている語から始まるか。</summary>
    public bool StartsWithWord => FirstLength >= 2 && !FirstUnknown && !OnlyPrefix && !Broken && !FirstIsEnding;

    /// <summary>その単位のすぐ後ろによく来る語 (助詞 1 文字を除く) から始まるか。</summary>
    public bool StartsWithSuffixWord => FirstIsSuffix && FirstLength >= 2;

    /// <summary>知らない語が無く、区切りの数が、読みの長さの割に多すぎないか。</summary>
    public bool Natural => !Unknown && Cost <= 1.2 + 0.4 * Length;
}

public sealed partial class RomajiTypoCorrector
{
    // 名詞・助詞の後ろに続く付属語 (た・て・って・ます・れる は、動詞の後ろだけなので入れない)
    private static readonly HashSet<string> AfterNoun = new(
    [
        "は", "が", "を", "に", "で", "と", "も", "へ", "の", "や", "か", "ね", "よ", "な", "わ", "さ", "だ", "です", "でし", "でしょ", "だっ", "でした", "でしょう", "でしょうか", "ですか", "ですね", "ですよ",
        "ある", "あり", "あっ", "ない", "なかっ", "なく", "なかった", "なくて", "いる", "こと", "もの", "ので", "から", "まで", "より", "けど", "けれど", "という", "でも", "だけ", "しか", "ほど", "くらい", "ぐらい", "など", "なら", "ずつ",
        "ところ", "とき", "ため", "ほう", "じゃ", "じゃない", "みたい", "らしい", "ながら",
    ], StringComparer.Ordinal);

    // 付属語の一覧 (FunctionWords) にあるが、単位のすぐ後ろでは 1 つの語とみるもの (4K|ある・16GB|ない)
    private static readonly HashSet<string> WordsAfterUnit = new(
        ["ある", "あり", "あっ", "あれ", "あれば", "ない", "なかっ", "なく", "いる", "いた", "いて", "おり", "おる", "こと", "もの", "とき", "ところ", "ため", "ほう", "わけ", "させ", "まし"], StringComparer.Ordinal);

    private static readonly HashSet<string> LetterNames = new(
        ["びー", "しー", "でぃー", "えふ", "じー", "えいち", "あい", "じぇー", "けー", "える", "えむ", "えぬ", "ぴー", "きゅー", "あーる", "えす", "てぃー", "ゆー", "ぶい", "えっくす", "わい", "ぜっと"], StringComparer.Ordinal);

    // 形容詞の語幹 (うす・おおき) の後ろに続く形
    private static readonly string[] AfterAdjectiveStem = ["すぎ", "すぎる", "すぎた", "すぎて", "すぎない", "すぎます", "すぎで", "め"];

    /// <summary>
    /// 単位 (か数字) のすぐ後ろの読み kana を、よく使う語・付属語で区切り、いちばん自然な区切りの不自然さを返す (要件 146)。
    /// 先頭の語は、suffixes (助詞と、その単位のすぐ後ろによく来る語) と stems (同じく動詞の語幹) が 0.5、よく使う語が 1、知らない語が 1.6 + 1 文字 0.35。
    /// 2 つ目からは、付属語 0.8 (動詞の後ろなら 0.5)、よく使う語 1、知らないかな 1 文字 3。
    /// suffixes のすぐ後ろに、動詞の語尾 (た・て・ます) は来ない (5k|ごと|した より 5kg|おとし|た)。
    /// </summary>
    /// <param name="complete">読みが、ここで終わるか。false なら、最後の語は打っている途中かもしれない。</param>
    /// <param name="honorific">お + 名詞 (30cm|お|もちかえり) を 1 語とみるか。</param>
    internal UnitFollow ScoreAfterUnit(string kana, bool complete, HashSet<string> suffixes, HashSet<string> stems, bool honorific)
    {
        const int limit = 12;
        const double none = double.MaxValue;
        if (kana.Length == 0) return new(3, 0, false, true, FirstUnknown: true);
        if (kana.Length > limit) (kana, complete) = (kana[..limit], false);
        var n = kana.Length;
        var words = _bank.Words.GetAlternateLookup<ReadOnlySpan<char>>();
        var nouns = _bank.Nouns.GetAlternateLookup<ReadOnlySpan<char>>();
        var function = Function.GetAlternateLookup<ReadOnlySpan<char>>();
        var afterNoun = AfterNoun.GetAlternateLookup<ReadOnlySpan<char>>();
        var wordsAfterUnit = WordsAfterUnit.GetAlternateLookup<ReadOnlySpan<char>>();
        var letterNames = LetterNames.GetAlternateLookup<ReadOnlySpan<char>>();
        var suffix = suffixes.GetAlternateLookup<ReadOnlySpan<char>>();
        var stem = stems.GetAlternateLookup<ReadOnlySpan<char>>();
        // [suffixes の語のすぐ後ろか (1) ほか (0), 何文字目まで区切ったか]
        var cost = new double[2, n + 1];
        var from = new (int Start, int State)[2, n + 1];
        var unknown = new bool[2, n + 1];
        for (var i = 1; i <= n; i++) cost[0, i] = cost[1, i] = none;
        cost[1, 0] = none;

        void Relax(int state, int start, int end, double step, bool isUnknown = false, int next = 0)
        {
            if (cost[state, start] == none || cost[state, start] + step >= cost[next, end]) return;
            cost[next, end] = cost[state, start] + step;
            from[next, end] = (start, state);
            unknown[next, end] = unknown[state, start] || isUnknown;
        }

        Span<char> adjective = stackalloc char[limit + 1];
        for (var end = 1; end <= n; end++)
        for (var length = end; length >= 1; length--)
        {
            var start = end - length;
            var piece = kana.AsSpan(start, length);
            var rest = kana.AsSpan(end);
            // うす|すぎる・おおき|め: い を付けると形容詞になる語幹
            if (length >= 2 && StartsWithAny(rest, AfterAdjectiveStem))
            {
                piece.CopyTo(adjective);
                adjective[length] = 'い';
                if (words.Contains(adjective[..(length + 1)]))
                {
                    if (start == 0) Relax(0, 0, end, 1);
                    else { Relax(0, start, end, 1.4); Relax(1, start, end, 1.4); }
                }
            }
            // 語幹 + すぎる・め と、え段で終わる語 + る (泳げ|る・えぐれ|れば)
            if (start > 1 && (IsOneOf(piece, AfterAdjectiveStem) || piece is "る" or "れば" && "えけげせてねへべめれ".Contains(kana[start - 1]))) Relax(0, start, end, 0.5);
            if (start == 0)
            {
                if (honorific && length >= 3 && piece[0] == 'お' && nouns.Contains(piece[1..])) Relax(0, 0, end, 1.2);
                // もーど の も、5kg|おとした を 5k|ごと|した と読んだ ごと、100m|しかない を 100ms|いか|ない と読んだ いか は、助詞などとみない
                var next = end < n ? kana[end] : '\0';
                if (suffix.Contains(piece) && next != 'ー' && !(piece is "ごと" && "しすさせそ".Contains(next)) && !(piece is "いか" && next == 'な')) Relax(0, 0, end, 0.5, next: 1);
                if (stem.Contains(piece)) Relax(0, 0, end, 0.5);
                else if (letterNames.Contains(piece) || wordsAfterUnit.Contains(piece)) Relax(0, 0, end, 1);
                else if (words.Contains(piece)) Relax(0, 0, end, function.Contains(piece) || length == 1 || piece is "がる" or "がっ" ? 2.5 : 1);
                else if (length == 1) Relax(0, 0, end, 3, isUnknown: true);
                else if (length <= 8) Relax(0, 0, end, 1.6 + 0.35 * length, isUnknown: true);
                continue;
            }
            for (var state = 0; state < 2; state++)
            {
                if (function.Contains(piece))
                {
                    // に・と・を・が と、3 文字以上の名詞 (たいおう・えんちょう) の後ろの する は続く
                    var suru = piece[0] is 'し' or 'す' && (kana[start - 1] is 'に' or 'と' or 'を' or 'が' || start >= 3);
                    var noun = afterNoun.Contains(piece);
                    Relax(state, start, end, state == 1 && !noun && !suru ? 3 : state == 0 && !noun ? 0.5 : 0.8);
                }
                // 助詞 1 文字 + 名詞 (5k|も|くに) は、1 語 (5km|おくに) より少し不自然
                else if (words.Contains(piece) || letterNames.Contains(piece)) Relax(state, start, end, length == 1 ? state == 1 ? 3 : 1.5 : state == 1 && start == 1 ? 1.4 : 1);
                else if (length == 1) Relax(state, start, end, piece[0] == 'ー' ? 0.5 : 3, isUnknown: piece[0] != 'ー');
            }
        }

        var last = cost[0, n] <= cost[1, n] ? 0 : 1;
        var (total, previous, isUnknownLeft, onlyPrefix) = (cost[last, n], from[last, n], unknown[last, n], false);
        // 最後の語は、打っている途中 (か、長音・記号の手前) かもしれないので、語の頭でもよい
        for (var start = 0; start < n; start++)
        {
            var tail = kana[start..];
            var suffixHead = start == 0 && tail.Length >= 2 && suffixes.Any(w => w.StartsWith(tail, StringComparison.Ordinal));
            if (tail.Length < 2 ? complete : !suffixHead && !IsReadingPrefix(tail)) continue;
            var state = cost[0, start] <= cost[1, start] ? 0 : 1;
            if (cost[state, start] == none) continue;
            var step = cost[state, start] + (complete ? 1.6 : suffixHead ? 0.6 : state == 1 && start == 1 ? 1.4 : 1.0);
            if (step < total) (total, previous, isUnknownLeft, onlyPrefix) = (step, (start, state), unknown[state, start], start == 0);
        }
        // 先頭の語まで戻る
        var firstEnd = n;
        var firstUnknown = !onlyPrefix && previous.Start == 0 && isUnknownLeft;
        while (previous.Start > 0)
        {
            firstEnd = previous.Start;
            firstUnknown = unknown[previous.State, firstEnd];
            previous = from[previous.State, firstEnd];
        }
        // 小さいかな・っ (って・っぽい のほか) で始まる日本語は無い
        if ("ぁぃぅぇぉゃゅょゕゖ".Contains(kana[0]) || kana[0] == 'っ' && kana is not [_, 'て' or 'ぽ', ..]) (total, isUnknownLeft, firstUnknown) = (total + 3, true, true);
        var head = kana.AsSpan(0, firstEnd);
        var isSuffix = suffix.Contains(head);
        return new(total, firstEnd, isSuffix, isUnknownLeft, firstUnknown, onlyPrefix, FirstIsEnding: !isSuffix && !stem.Contains(head) && !wordsAfterUnit.Contains(head) && function.Contains(head), Length: n);
    }

    private static bool StartsWithAny(ReadOnlySpan<char> text, string[] words)
    {
        foreach (var word in words) if (text.StartsWith(word)) return true;
        return false;
    }

    private static bool IsOneOf(ReadOnlySpan<char> text, string[] words)
    {
        foreach (var word in words) if (text.SequenceEqual(word)) return true;
        return false;
    }
}
