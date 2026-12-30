// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Detection;

/// <summary>標準のローマ字を、割り当てを作らずに 1 音ずつ読む (<see cref="SentenceLattice"/> 用。要件 183)。綴りの一覧は <see cref="RomajiDetector"/> と同じもの。</summary>
internal static class SentenceRomaji
{
    private static readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> s_kana = RomajiDetector.CompositionSpellings.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_partials = RomajiDetector.CompositionBeginnings.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>at から始まる 1 音。無ければ false。</summary>
    public static bool UnitAt(string lower, int at, out string kana, out int stop)
    {
        (kana, stop) = ("", at);
        if (at >= lower.Length) return false;
        var c = lower[at];
        if (c == '-') { (kana, stop) = ("ー", at + 1); return true; }
        if (c is < 'a' or > 'z') return false;
        for (var length = Math.Min(4, lower.Length - at); length > 0; length--)
        {
            if (!s_kana.TryGetValue(lower.AsSpan(at, length), out var found)) continue;
            (kana, stop) = (found, at + length);
            return true;
        }
        if (at + 1 >= lower.Length) return false;
        var next = lower[at + 1];
        if (c == 'n')
        {
            if (next == 'n') { (kana, stop) = ("ん", at + 2); return true; }
            if (next is (>= 'a' and <= 'z') and not ('a' or 'i' or 'u' or 'e' or 'o' or 'y') or '-') { (kana, stop) = ("ん", at + 1); return true; }
            return false;
        }
        // 同じ子音 2 つの 1 つ目は っ。tch も
        if ((next == c || c == 't' && next == 'c') && c is not ('a' or 'i' or 'u' or 'e' or 'o') && UnitAt(lower, at + 1, out _, out var end) && end > at + 2) { (kana, stop) = ("っ", at + 1); return true; }
        return false;
    }

    /// <summary>かなの打ちかけ (k・ky・sh)。</summary>
    public static bool IsPrefix(ReadOnlySpan<char> letters)
    {
        if (letters.Length > 1 && letters[0] == letters[1] && letters[0] is not ('n' or 'a' or 'i' or 'u' or 'e' or 'o')) letters = letters[1..];
        return letters is "n" || s_partials.Contains(letters);
    }
}
