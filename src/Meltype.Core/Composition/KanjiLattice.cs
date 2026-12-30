// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Meltype.Composition;

/// <summary>
/// 変換エンジンの候補を、文全体のつながりの自然さで選び直す (要件 185)。
/// 読みを辞書の語に分けたときの、語の重みと、隣り合う品詞のつながりの重みの和がいちばん軽い候補を選ぶ。
/// データ (dictionaries/kanji.bin) は Mozc の辞書から tools/make-kanji.py で作る。
/// </summary>
internal sealed unsafe class KanjiLattice
{
    /// <summary>
    /// 1 番目以外を選ぶときに、その候補の重みに足す値。大きいほど替わりにくい。
    /// NotFirst: 区切りが違うとき。SameBreaks: 区切りは同じで字だけが違うとき。同音の語は、つながりの重みでは見分けにくい (昨日の → 機能の、県の予算 → 件の予算)。
    /// ToKana: 漢字をひらがなにしただけのとき (お願いします → おねがいします)。
    /// NotOffered: エンジンの候補に無い答えに、さらに足す。FromKana: エンジンがかなのままにした読みを替えるときに、さらに足す。
    /// </summary>
    private const int NotFirst = 500, SameBreaks = 1500, ToKana = 3000, NotOffered = 1000, FromKana = 2000;
    /// <summary>辞書に無い読みを、かなのまま 1 語とするときの重み (1 字目と、2 字目から) と、記号 1 字・数の重み。</summary>
    private const int Unknown = 9000, UnknownMore = 2500, Symbol = 5000, Numeral = 3500;
    private const int LongestWord = 15, LongestReading = 120, MostCandidates = 10;
    private const int Impossible = 1 << 28;

    private readonly byte* _connect, _data;
    private readonly ushort* _pairs, _chars;
    private readonly uint* _blocks;
    private readonly int _lefts, _blockCount, _dataLength;
    /// <summary>品詞の組の番号 (tools/make-kanji.py の並び): 0 は文の境目、1 は名詞、2 は数。</summary>
    private const int Edge = 0, Noun = 1, Number = 2;

    private KanjiLattice(byte* data)
    {
        var head = (uint*)data;
        _lefts = (int)head[1];
        byte* At(int i) => data + head[4 + i * 2];
        _connect = At(0);
        _pairs = (ushort*)At(1);
        _chars = (ushort*)At(2);
        _blocks = (uint*)At(3);
        _data = At(4);
        (_blockCount, _dataLength) = ((int)head[4 + 3 * 2 + 1] / 4, (int)head[4 + 4 * 2 + 1]);
    }

    private static readonly Lazy<KanjiLattice?> s_shared = new(Load);

    /// <summary>同梱のデータ。読めなければ null (変換エンジンの順番のままになる)。</summary>
    public static KanjiLattice? Shared => s_shared.Value;

    private static KanjiLattice? Load()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Meltype.dictionaries.kanji.bin");
        // 埋め込んだデータは、プロセスが終わるまで同じ場所にある。写さずにそのまま読む (使った所だけがメモリに載る)
        if (stream is not UnmanagedMemoryStream memory || !IsWhole(new ReadOnlySpan<byte>(memory.PositionPointer, (int)memory.Length))) return null;
        return new KanjiLattice(memory.PositionPointer);
    }

    /// <summary>印と、5 つの組がどれもデータの中に収まっているか。</summary>
    internal static bool IsWhole(ReadOnlySpan<byte> data)
    {
        const int Tables = 5, Head = 16 + Tables * 8;
        if (data.Length < Head) return false;
        var head = MemoryMarshal.Cast<byte, uint>(data[..Head]);
        if (head[0] != 0x314A4B4D || head[3] != Tables || head[5] != (long)head[1] * head[2]) return false;
        for (var i = 4; i < head.Length; i += 2) if (head[i] < Head || (long)head[i] + head[i + 1] > data.Length) return false;
        return true;
    }

    private readonly record struct Word(int Start, int End, string Text, int Left, int Right, int Cost);

    /// <summary>読みと表記をここまで進めた、いちばん軽い道。</summary>
    private readonly record struct Step(int TextEnd, int Right, int Total, int Word, int Previous);

    /// <summary>
    /// 候補 (エンジンの順) の中から、いちばん自然なものを文節に分けて返す。エンジンの 1 番目のままでよいとき・分からないときは null。
    /// </summary>
    /// <param name="before">読みのすぐ前の英単語・単位・数 (iPhone・5kg・3)。無ければ空。</param>
    public IReadOnlyList<ConversionClause>? Choose(string reading, IReadOnlyList<string> candidates, string before = "")
    {
        var chosen = Choose(reading, candidates, Edge);
        if (chosen is null || before.Length == 0) return chosen;
        // 前に語があるときは、文の頭とみても、名詞や数の続きとみても同じ答えになるときだけ替える。
        // 文の頭とだけみると 5kgのみの → 5kgの身の、続きとだけみると iPhone飲み → iPhoneの見 になる (要件 191)
        var following = Choose(reading, candidates, char.IsDigit(before[^1]) ? Number : Noun);
        return following is not null && following.Select(c => c.Text).SequenceEqual(chosen.Select(c => c.Text)) ? chosen : null;
    }

    private List<ConversionClause>? Choose(string reading, IReadOnlyList<string> candidates, int start)
    {
        if (candidates.Count == 0 || reading.Length is < 2 or > LongestReading || !reading.All(c => Code(c) >= 0 || Marks.Contains(c))) return null;
        var words = new List<Word>();
        var starts = new int[reading.Length + 1];
        for (var i = 0; i < reading.Length; i++)
        {
            starts[i] = words.Count;
            WordsAt(reading, i, words);
        }
        starts[reading.Length] = words.Count;

        var first = candidates[0];
        var (firstCost, firstPath) = Cheapest(reading, words, starts, first, start);
        // 英字の名前 (GitHub) は、辞書の語に分けられなくてもそのまま
        if (firstPath is null && first.Any(char.IsAsciiLetter)) return null;
        // エンジンがかなのままにした読み (であっても) は、漢字にしにくくする
        if (first == reading) firstCost -= FromKana;
        var numbers = Numbers(first);
        var (best, bestText, bestPath) = (firstCost, first, (List<ConversionClause>?)null);
        for (var i = 1; i < Math.Min(candidates.Count, MostCandidates); i++)
        {
            var (cost, path) = Cheapest(reading, words, starts, candidates[i], start);
            if (path is null || !Numbers(candidates[i]).SequenceEqual(numbers)) continue;
            cost += OnlyKana(candidates[i], first) ? ToKana
                : firstPath is null || !SameReadings(path, firstPath) ? NotFirst
                : SameBreaks;
            if (cost < best) (best, bestText, bestPath) = (cost, candidates[i], path);
        }
        // エンジンが出していない、辞書でいちばん軽い答え。数の書き方 (1・一) が違うものは使わない
        var (own, ownPath) = Cheapest(reading, words, starts, null, start);
        if (own + NotFirst + NotOffered < best && ownPath is not null)
        {
            var text = string.Concat(ownPath.Select(c => c.Text));
            if (!candidates.Take(MostCandidates).Contains(text) && !OnlyKana(text, first) && Numbers(text).SequenceEqual(numbers)) (bestText, bestPath) = (text, ownPath);
        }
        return bestText == first ? null : bestPath;
    }

    /// <summary>first の漢字・カタカナの一部を、ひらがなにしただけの表記か (以下の通り → 以下のとおり)。</summary>
    private static bool OnlyKana(string text, string first)
    {
        var at = 0;
        foreach (var c in text.Where(c => c is not (>= 'ぁ' and <= 'ゖ')))
        {
            at = first.IndexOf(c, at) + 1;
            if (at == 0) return false;
        }
        return true;
    }

    private static bool SameReadings(List<ConversionClause> a, List<ConversionClause> b) => a.Select(c => c.Reading.Length).SequenceEqual(b.Select(c => c.Reading.Length));

    /// <summary>表記の中の数と、そのすぐ後ろの字。これが 1 番目と違う候補には替えない (10時から → 従事から、3時に → 3児に)。記号も同じ (パーセント → %)。</summary>
    private static List<(char Digit, char Next)> Numbers(string text)
    {
        var numbers = new List<(char, char)>();
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsLetter(text[i]) || text[i] is >= '0' and <= '9' or >= '０' and <= '９' || "〇一二三四五六七八九十百千万".Contains(text[i])) numbers.Add((text[i], i + 1 < text.Length ? text[i + 1] : '\0'));
        }
        return numbers;
    }

    /// <summary>読みを、表記 text になるように語に分ける、いちばん軽い分け方。text が null なら、どの表記でもよい。</summary>
    private (int Cost, List<ConversionClause>? Clauses) Cheapest(string reading, List<Word> words, int[] starts, string? text, int start)
    {
        var steps = new List<Step> { new(0, start, 0, -1, -1) };
        var at = new List<int>[reading.Length + 1];
        at[0] = [0];
        for (var i = 0; i < reading.Length; i++)
        {
            if (at[i] is not { } here) continue;
            for (var w = starts[i]; w < starts[i + 1]; w++)
            {
                var word = words[w];
                if (text is null && word.Cost < 0) continue;
                // 辞書に無いかな・数は、候補の重みを出すときだけ使う (重みを負にして印にしている)
                var own = Math.Abs(word.Cost);
                // 表記の同じ場所から来る道ごとに、いちばん軽いもの
                for (var h = 0; h < here.Count; h++)
                {
                    var from = steps[here[h]];
                    if (h > 0 && steps[here[h - 1]].TextEnd == from.TextEnd) continue;
                    if (text is not null && string.CompareOrdinal(text, from.TextEnd, word.Text, 0, word.Text.Length) != 0) continue;
                    var (total, previous) = (int.MaxValue, -1);
                    for (var g = h; g < here.Count && steps[here[g]] is var s && s.TextEnd == from.TextEnd; g++)
                    {
                        var c = s.Total + Connect(s.Right, word.Left);
                        if (c < total) (total, previous) = (c, here[g]);
                    }
                    Offer(at, steps, word.End, new Step(text is null ? 0 : from.TextEnd + word.Text.Length, word.Right, total + own, w, previous));
                }
            }
        }
        var (cost, last) = (Impossible, -1);
        foreach (var i in at[reading.Length] ?? [])
        {
            var s = steps[i];
            if (text is not null && s.TextEnd != text.Length) continue;
            if (s.Total + Connect(s.Right, Edge) is var c && c < cost) (cost, last) = (c, i);
        }
        if (last < 0) return (Impossible, null);
        var path = new List<Word>();
        for (; steps[last].Word >= 0; last = steps[last].Previous) path.Add(words[steps[last].Word]);
        path.Reverse();
        return (cost, Clauses(reading, path));
    }

    /// <summary>同じ場所・同じ右の組に来る道は、軽い方だけ残す。表記の場所が同じ道は続けて並べる。</summary>
    private static void Offer(List<int>[] at, List<Step> steps, int end, Step step)
    {
        var there = at[end] ??= [];
        var after = there.Count;
        for (var i = 0; i < there.Count; i++)
        {
            var old = steps[there[i]];
            if (old.TextEnd != step.TextEnd) continue;
            if (old.Right == step.Right)
            {
                // ここより後ろの場所はまだ読んでいないので、書き換えてよい
                if (step.Total < old.Total) steps[there[i]] = step;
                return;
            }
            after = i + 1;
        }
        there.Insert(after, steps.Count);
        steps.Add(step);
    }

    /// <summary>語を文節にまとめる。変換エンジン (mac/Sources/MeltypeIME/Converter.swift の clauses) と同じく、ひらがなだけの 3 字までの語は前に付ける。</summary>
    private static List<ConversionClause> Clauses(string reading, List<Word> path)
    {
        var clauses = new List<ConversionClause>();
        foreach (var word in path)
        {
            var part = reading[word.Start..word.End];
            if (clauses.Count > 0 && part.Length <= 3 && word.Text == part) clauses[^1] = new(clauses[^1].Reading + part, clauses[^1].Text + part);
            else clauses.Add(new(part, word.Text));
        }
        return clauses;
    }

    /// <summary>読みの中にあってよい記号。ほかの記号・数字・英字があれば、辞書の語のつながりでは比べられないので、エンジンの順番のまま。</summary>
    private const string Marks = "、。，．！？";

    private int Connect(int right, int left) => _connect[right * _lefts + left] * 64;

    // ---- 辞書 ----

    private static int Code(char c) => c == 'ー' ? 0 : c is >= 'ぁ' and <= 'ゖ' ? c - 0x3040 : -1;

    private void WordsAt(string reading, int start, List<Word> words)
    {
        var longest = 0;
        while (longest < LongestWord && start + longest < reading.Length && Code(reading[start + longest]) >= 0) longest++;
        for (var n = 1; n <= longest; n++)
        {
            var part = reading.Substring(start, n);
            if (Find(part) is { } entry) AddEntries(entry, part, start, words);
        }
        for (var n = 1; n <= longest; n++)
        {
            var part = reading.Substring(start, n);
            // 辞書に無い読みは、候補がかなで書いているときだけ、かなのまま 1 語にする
            var cost = Unknown + UnknownMore * (n - 1);
            words.Add(new(start, start + n, part, Noun, Noun, -cost));
            if (CompositionText.ToKatakana(part) is var katakana && katakana != part) words.Add(new(start, start + n, katakana, Noun, Noun, -cost));
            if (TryNumber(part, out var number))
            {
                words.Add(new(start, start + n, number.ToString(System.Globalization.CultureInfo.InvariantCulture), Number, Number, -Numeral));
                words.Add(new(start, start + n, KanjiNumber(number), Number, Number, -Numeral));
            }
        }
        // 句読点は、文の境目とみる
        if (longest == 0) words.Add(new(start, start + 1, reading[start].ToString(), Edge, Edge, Symbol));
    }

    /// <summary>読みの語の並びの場所。無ければ null。</summary>
    private int? Find(string reading)
    {
        var (low, high) = (0, _blockCount - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            var p = _data + _blocks[middle];
            var length = *p & 15;
            var order = 0;
            for (var i = 0; order == 0 && i < length && i < reading.Length; i++) order = p[1 + i] - Code(reading[i]);
            if (order == 0) order = length - reading.Length;
            if (order <= 0) low = middle; else high = middle - 1;
        }
        var end = low + 1 < _blockCount ? _data + _blocks[low + 1] : _data + _dataLength;
        // same: 前の読みと、探している読みの、頭から同じ長さ
        var same = 0;
        for (var p = _data + _blocks[low]; p < end;)
        {
            int shared = *p >> 4, more = *p & 15;
            p++;
            if (shared < same) return null;
            if (shared == same)
            {
                var i = 0;
                while (i < more && same < reading.Length && p[i] == Code(reading[same])) { i++; same++; }
                if (same == reading.Length && i == more) return (int)(p + more - _data);
            }
            p += more;
            p += 2 + BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(p, 2));
        }
        return null;
    }

    private void AddEntries(int offset, string reading, int start, List<Word> words)
    {
        var p = _data + offset;
        var end = p + 2 + BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(p, 2));
        p += 2;
        var text = reading;
        // 前の部分も終わりの部分も 15 字まで (長さを 4 ビットずつで持つため)
        Span<char> buffer = stackalloc char[30];
        while (p < end)
        {
            var head = p[0] | p[1] << 8;
            var cost = p[2] * 50;
            p += 3;
            switch (head >> 14)
            {
                case 0: text = reading; break;
                case 1: text = CompositionText.ToKatakana(reading); break;
                case 2:
                    int front = *p >> 4, tail = *p & 15;
                    p++;
                    for (var i = 0; i < front; i++)
                    {
                        int c = *p++;
                        if (c >= 192) c = 192 + ((c - 192) << 8 | *p++);
                        buffer[i] = (char)_chars[c];
                    }
                    reading.AsSpan(reading.Length - tail).CopyTo(buffer[front..]);
                    text = new string(buffer[..(front + tail)]);
                    break;
            }
            var pair = head & 0x3FFF;
            words.Add(new(start, start + reading.Length, text, _pairs[pair * 2], _pairs[pair * 2 + 1], cost));
        }
    }

    // ---- 数 ----

    private static readonly (string Reading, int Value)[] s_ones =
        [("いち", 1), ("いっ", 1), ("に", 2), ("さん", 3), ("よん", 4), ("よ", 4), ("し", 4), ("ご", 5), ("ろく", 6), ("ろっ", 6), ("なな", 7), ("しち", 7), ("はち", 8), ("はっ", 8), ("きゅう", 9), ("く", 9)];
    private static readonly (string Reading, int Value)[] s_tens =
        [.. from t in new[] { "じゅう", "じゅっ", "じっ" } from o in new[] { ("", 1), ("に", 2), ("さん", 3), ("よん", 4), ("ご", 5), ("ろく", 6), ("なな", 7), ("しち", 7), ("はち", 8), ("きゅう", 9) } select (o.Item1 + t, o.Item2 * 10)];
    private static readonly (string Reading, int Value)[] s_hundreds =
        [("ひゃく", 100), ("にひゃく", 200), ("さんびゃく", 300), ("よんひゃく", 400), ("ごひゃく", 500), ("ろっぴゃく", 600), ("ななひゃく", 700), ("はっぴゃく", 800), ("きゅうひゃく", 900)];
    private static readonly (string Reading, int Value)[] s_thousands =
        [("せん", 1000), ("にせん", 2000), ("さんぜん", 3000), ("よんせん", 4000), ("ごせん", 5000), ("ろくせん", 6000), ("ななせん", 7000), ("はっせん", 8000), ("きゅうせん", 9000)];
    private static readonly (string Reading, int Value)[][] s_places = [s_thousands, s_hundreds, s_tens, s_ones];

    /// <summary>1 から 9999 までの数の読みか (せんきゅうひゃくきゅうじゅういち)。</summary>
    internal static bool TryNumber(ReadOnlySpan<char> reading, out int number)
    {
        if (reading is "ぜろ" or "れい") { number = 0; return true; }
        return Read(reading, 0, 0, out number) && number > 0;

        static bool Read(ReadOnlySpan<char> rest, int place, int sum, out int number)
        {
            number = sum;
            if (rest.IsEmpty) return true;
            for (; place < s_places.Length; place++)
            {
                foreach (var (word, value) in s_places[place])
                {
                    if (rest.StartsWith(word) && Read(rest[word.Length..], place + 1, sum + value, out number)) return true;
                }
            }
            return false;
        }
    }

    internal static string KanjiNumber(int number)
    {
        if (number == 0) return "〇";
        var text = "";
        foreach (var (unit, name) in new[] { (1000, "千"), (100, "百"), (10, "十"), (1, "") })
        {
            var digit = number / unit;
            number %= unit;
            if (digit > 0) text += (digit == 1 && name != "" ? "" : "〇一二三四五六七八九"[digit].ToString()) + name;
        }
        return text;
    }
}
