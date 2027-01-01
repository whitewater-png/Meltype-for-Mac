// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>
/// すべて小文字で打った英語の固有名詞 (iphone・github・macos など) を、正しい大文字・小文字 (iPhone・GitHub・macOS) に整える (要件 162)。
/// ドメイン (github.com)・ドットファイル (.github)・識別子 (my_github・github-cli・iphone15)・パス (/github)・引用符やバッククォートの中 ("github"・`github`・'github') は変えない。
/// </summary>
internal static class ProperNounCase
{
    /// <summary>区間ループを 1 パスで前進するための軽量な引用符・直前文字状態 (ヒープ割り当てなし)。</summary>
    internal struct ContextState
    {
        public bool InDoubleQuote;
        public bool InBacktick;
        public bool InSingleQuote;
        public bool Escaped;
        public char PrevChar;
        public char LastChar;

        public static ContextState From(string? preceding)
        {
            var state = default(ContextState);
            state.Advance(preceding.AsSpan());
            return state;
        }

        public void Advance(ReadOnlySpan<char> text)
        {
            foreach (var c in text) AdvanceChar(c);
        }

        internal void AdvanceChar(char c)
        {
            UpdateQuoteState(c, LastChar);
            PrevChar = LastChar;
            LastChar = c;
        }

        private void UpdateQuoteState(char c, char prevChar)
        {
            if (c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085')
            {
                // 前の行の孤立した引用符が次の行に影響しないように行単位でリセットする
                InDoubleQuote = false;
                InBacktick = false;
                InSingleQuote = false;
                Escaped = false;
                return;
            }
            if (Escaped)
            {
                Escaped = false;
                return;
            }
            if (c == '\\' && (InDoubleQuote || InSingleQuote))
            {
                Escaped = true;
                return;
            }
            switch (c)
            {
                case '"':
                    if (!InBacktick && !InSingleQuote) InDoubleQuote = !InDoubleQuote;
                    break;
                case '`':
                    if (!InDoubleQuote && !InSingleQuote) InBacktick = !InBacktick;
                    break;
                case '\'':
                    if (!InDoubleQuote && !InBacktick)
                    {
                        if (InSingleQuote) InSingleQuote = false;
                        // 英字の直後の ' は短縮形・所有格 (don't, it's, users') なので、開き単一引用符にしない
                        else if (!char.IsAsciiLetter(prevChar)) InSingleQuote = true;
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// 英語区間の文字列に含まれる固有名詞トークンを補正する。補正が 1 件も無ければ元の文字列をそのまま返す (余分な割り当てをしない)。
    /// </summary>
    public static string Apply(
        string segmentText,
        ProperNouns properNouns,
        string? precedingTail,
        string? beforeInComposition,
        string? afterInComposition)
    {
        if (string.IsNullOrEmpty(segmentText)) return segmentText;
        var state = ContextState.From(precedingTail);
        state.Advance(beforeInComposition.AsSpan());
        return Apply(segmentText, properNouns, ref state, afterInComposition.AsSpan());
    }

    /// <summary>
    /// <see cref="ContextState"/> を前進させながら 1 パスで補正する (複数区間でも $O(N)$・非一致トークン無割り当て)。
    /// </summary>
    public static string Apply(
        string segmentText,
        ProperNouns properNouns,
        ref ContextState state,
        ReadOnlySpan<char> afterInComposition)
    {
        if (string.IsNullOrEmpty(segmentText)) return segmentText;

        var span = segmentText.AsSpan();
        StringBuilder? sb = null;
        var copiedUpTo = 0;
        var i = 0;
        while (i < span.Length)
        {
            var c = span[i];
            if (!char.IsAsciiLetter(c))
            {
                state.AdvanceChar(c);
                i++;
                continue;
            }

            var prevChar = state.LastChar;
            var prevPrevChar = state.PrevChar;
            var start = i;
            while (i < span.Length && char.IsAsciiLetter(span[i]))
            {
                state.AdvanceChar(span[i]);
                i++;
            }

            // 引用符・バッククォートの中は所有格 's の先読み前に抜ける ('foo's の閉じ ' を読み飛ばさない)
            if (state.InDoubleQuote || state.InBacktick || state.InSingleQuote) continue;

            // 所有格 's (iphone's → iPhone's): 後ろが英字でないときだけ 1 トークンに含める
            if (i + 1 < span.Length && span[i] == '\'' && span[i + 1] == 's' &&
                (i + 2 >= span.Length || !char.IsAsciiLetter(span[i + 2])))
            {
                state.AdvanceChar(span[i]);
                state.AdvanceChar(span[i + 1]);
                i += 2;
            }
            var end = i;

            if (IsBlockedBefore(prevChar, prevPrevChar)) continue;

            var nextChar = CharAfter(span, end, afterInComposition, offset: 0);
            var nextNextChar = CharAfter(span, end, afterInComposition, offset: 1);
            if (IsBlockedAfter(nextChar, nextNextChar)) continue;

            var token = span[start..end];
            if (properNouns.AutoCanonical(token) is not { } recased || token.Equals(recased.AsSpan(), StringComparison.Ordinal)) continue;

            sb ??= new StringBuilder(segmentText.Length);
            sb.Append(segmentText, copiedUpTo, start - copiedUpTo);
            sb.Append(recased);
            copiedUpTo = end;
        }

        if (sb is null) return segmentText;
        sb.Append(segmentText, copiedUpTo, segmentText.Length - copiedUpTo);
        return sb.ToString();
    }

    private static char CharAfter(ReadOnlySpan<char> text, int index, ReadOnlySpan<char> after, int offset)
    {
        var pos = index + offset;
        if (pos < text.Length) return text[pos];
        var afterPos = pos - text.Length;
        return afterPos < after.Length ? after[afterPos] : '\0';
    }

    private static bool IsBlockedBefore(char prevChar, char prevPrevChar)
    {
        if (char.IsAsciiLetterOrDigit(prevChar)) return true;
        if (prevChar is '_' or '-' or '/' or '\\' or '$' or '@' or '#' or '"' or '`' or '\'') return true;
        // 直前の . はドメイン・メンバーアクセス・ドットファイル (.github / foo().github / docs.github) のため保護。
        // 三点リーダー (...github) のように . が連続する場合のみ許容する。
        if (prevChar == '.' && prevPrevChar != '.') return true;
        // user=google・repo:github のような値・タグ (記号の両側が英数字)
        if (prevChar is ':' or '=' && char.IsAsciiLetterOrDigit(prevPrevChar)) return true;
        return false;
    }

    private static bool IsBlockedAfter(char nextChar, char nextNextChar)
    {
        if (char.IsAsciiLetterOrDigit(nextChar)) return true;
        if (nextChar is '_' or '-' or '/' or '\\' or '@') return true;
        if (nextChar is '.' or ':' or '=' && char.IsAsciiLetterOrDigit(nextNextChar)) return true;
        return false;
    }
}
