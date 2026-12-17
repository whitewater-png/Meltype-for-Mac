// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Globalization;
using System.Text;

namespace Meltype.Composition;

/// <summary>読みの中に見つけた書き間違い。Start と Length は読み (カタカナ) の中の位置。</summary>
public readonly record struct Misspelling(int Start, int Length, string Wrong, string Right);

/// <summary>
/// よくある書き間違い (ブレスレッド → ブレスレット、シュミレーション → シミュレーション) の辞書。「もしかして」に使う。
/// misspellings.txt の 1 行は「誤り[Tab]正しい形」か、「正しい形」だけ。どちらも読み (カタカナ・ひらがな) で書く。
/// 正しい形だけの行 (と、誤りの行の正しい形) は、濁点・半濁点・促音 (ッ)・長音 (ー)・小書き文字だけが違う
/// 綴り (ブレスレッド、ブレースレット) を見つけるのにも使う。偶然の一致を避けるため 5 文字以上の語だけ。
/// </summary>
public sealed class MisspellingDictionary
{
    private const int FuzzyMinimumLength = 5;
    private readonly Dictionary<string, string> _wrong = new(StringComparer.Ordinal);
    private readonly HashSet<string> _right = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _rightByShape = new(StringComparer.Ordinal);

    public int Count => _wrong.Count + _right.Count;

    private static readonly Lazy<MisspellingDictionary> EmbeddedInstance = new(LoadEmbedded);

    private static MisspellingDictionary LoadEmbedded()
    {
        var dictionary = new MisspellingDictionary();
        dictionary.AddText(Detection.DictionarySource.ReadEmbedded("misspellings.txt"));
        return dictionary;
    }

    public static MisspellingDictionary Load(string? userDirectory)
    {
        if (userDirectory is null) return EmbeddedInstance.Value;
        var path = Path.Combine(userDirectory, "misspellings.txt");
        if (!File.Exists(path)) return EmbeddedInstance.Value;
        var dictionary = LoadEmbedded();
        try
        {
            dictionary.AddText(Config.SafeFile.ReadAllText(path) ?? "");
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"ユーザーの書き間違い辞書を読めませんでした: {ex.Message}");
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
            var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 1) AddRight(ToKatakana(parts[0]));
            else if (parts.Length >= 2) Add(ToKatakana(parts[0]), ToKatakana(parts[1]));
        }
    }

    public void Add(string wrong, string right)
    {
        if (wrong.Length == 0 || right.Length == 0 || wrong == right) return;
        // 制御文字・書式文字を含む語は入れない (ユーザー辞書と同じ決まり)
        if (UserDictionary.HasUnsafeText(wrong) || UserDictionary.HasUnsafeText(right)) return;
        _wrong[wrong] = right;
        Volatile.Write(ref _last, null); // 覚えている直前の結果は、足す前の辞書のもの
        AddRight(right);
    }

    private void AddRight(string right)
    {
        if (right.Length == 0 || UserDictionary.HasUnsafeText(right) || !_right.Add(right)) return;
        Volatile.Write(ref _last, null); // 覚えている直前の結果は、足す前の辞書のもの
        if (right.Length < FuzzyMinimumLength) return;
        var shape = Shape(right);
        if (!_rightByShape.TryGetValue(shape, out var list)) _rightByShape[shape] = list = [];
        list.Add(right);
    }

    /// <summary>読み (ひらがな・カタカナ) の中から書き間違いを 1 つ探す。無ければ null。</summary>
    /// <remarks>
    /// 表示のたびに呼ばれるので、見つからないときは文字列を作らない (要件 093)。読みの文字ごとの形を 1 回だけ作り、
    /// 部分の形はその並びの切り出し (ReadOnlySpan) で辞書を引く。文字ごとに分けると全体の正規化と変わりうる文字
    /// (<see cref="CharShape"/> が <see cref="NotByChar"/> を返す文字) を含む読みは、今までどおり部分ごとに <see cref="Shape"/> を呼ぶ。
    /// 結果は分ける前の実装と同じ (src/Meltype.Core.Tests/MisspellingFind093Tests.cs で照合する)。
    /// </remarks>
    public Misspelling? Find(string reading)
    {
        // 直前と同じ読みなら、前の結果を返す (表示の直後の Tab など、同じ読みで続けて呼ばれる)。辞書に足したら忘れる (Add・AddRight)。
        if (Volatile.Read(ref _last) is { } last && string.Equals(last.Reading, reading, StringComparison.Ordinal)) return last.Result;
        var result = FindUncached(reading);
        Volatile.Write(ref _last, new LastFind(reading, result));
        return result;
    }

    private sealed record LastFind(string Reading, Misspelling? Result);

    private LastFind? _last;

    /// <summary>この長さまでの読みは、作業用の文字の並びをスタックに置く (それより長い読みは配列を作る。結果は同じ)。</summary>
    private const int StackLimit = 256;

    private Misspelling? FindUncached(string reading)
    {
        // カタカナにする (CompositionText.ToKatakana と同じ: ぁ〜ゖ を 0x60 ずらす)。同時に、文字ごとの形で引けるかを見る。
        Span<char> buffer = reading.Length <= StackLimit ? stackalloc char[reading.Length] : new char[reading.Length];
        var byChar = true;
        for (var i = 0; i < reading.Length; i++)
        {
            var c = reading[i];
            if (c is >= 'ぁ' and <= 'ゖ') c = (char)(c + 0x60);
            buffer[i] = c;
            if (byChar && CharShape(c) == NotByChar) byChar = false;
        }
        ReadOnlySpan<char> text = buffer;

        // 1. 辞書に書いてある誤り (長いものを優先)
        Misspelling? best = null;
        foreach (var (wrong, right) in _wrong)
        {
            var index = text.IndexOf(wrong, StringComparison.Ordinal);
            if (index < 0 || best is { } b && b.Length >= wrong.Length) continue;
            // 正しい形の一部として出てきただけ (シミュレーション の中の …) なら誤りではない。
            if (IsInsideRight(text, index, wrong.Length)) continue;
            best = new Misspelling(index, wrong.Length, wrong, right);
        }
        if (best is not null) return best;

        // 2. 濁点・促音・長音・小書き文字だけが違う綴り
        return byChar ? FindFuzzyByChar(text) : FindFuzzyByString(text.ToString());
    }

    /// <summary>2. を、文字ごとの形の並びから引く (文字列を作らない)。読みのどの部分の形も、その部分の文字の形をつないだものと同じになる読みだけ。</summary>
    private Misspelling? FindFuzzyByChar(ReadOnlySpan<char> text)
    {
        var count = text.Length;
        // shaped: 形の空でない文字の形を詰めた並び。offsets[i]: 読みの i 文字目より前の形の数。部分 [start, start+length) の形は shaped[offsets[start]..offsets[start+length]]。
        Span<char> shaped = count <= StackLimit ? stackalloc char[count] : new char[count];
        Span<int> offsets = count <= StackLimit ? stackalloc int[count + 1] : new int[count + 1];
        var filled = 0;
        for (var i = 0; i < count; i++)
        {
            offsets[i] = filled;
            var shape = CharShape(text[i]);
            if (shape >= 0) shaped[filled++] = (char)shape;
        }
        offsets[count] = filled;

        var rights = _right.GetAlternateLookup<ReadOnlySpan<char>>();
        var byShape = _rightByShape.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var start = 0; start < count; start++)
        {
            for (var length = Math.Min(count - start, 20); length >= FuzzyMinimumLength - 1; length--)
            {
                var part = text.Slice(start, length);
                if (rights.Contains(part)) break; // 正しく打てている
                ReadOnlySpan<char> partShape = shaped[offsets[start]..offsets[start + length]];
                if (!byShape.TryGetValue(partShape, out var candidates)) continue;
                if (IsInsideRight(text, start, length)) continue;
                return new Misspelling(start, length, part.ToString(), candidates[0]);
            }
        }
        return null;
    }

    /// <summary>2. を、部分ごとに <see cref="Shape"/> を呼んで引く (要件 093 より前の道。文字ごとに分けられない文字を含む読み)。</summary>
    private Misspelling? FindFuzzyByString(string text)
    {
        for (var start = 0; start < text.Length; start++)
        {
            for (var length = Math.Min(text.Length - start, 20); length >= FuzzyMinimumLength - 1; length--)
            {
                var part = text.Substring(start, length);
                if (_right.Contains(part)) break; // 正しく打てている
                if (!_rightByShape.TryGetValue(Shape(part), out var candidates)) continue;
                var right = candidates[0];
                if (IsInsideRight(text, start, length)) continue;
                return new Misspelling(start, length, part, right);
            }
        }
        return null;
    }

    private bool IsInsideRight(ReadOnlySpan<char> text, int start, int length)
    {
        foreach (var right in _right)
        {
            if (right.Length <= length) continue;
            for (var from = Math.Max(0, start + length - right.Length); from <= start && from + right.Length <= text.Length; from++)
            {
                if (text.Slice(from, right.Length).SequenceEqual(right.AsSpan())) return true;
            }
        }
        return false;
    }

    /// <summary><see cref="CharShape"/> の値: その文字の形は空 (ッ・ー・単独の濁点)。</summary>
    internal const int EmptyShape = -1;

    /// <summary><see cref="CharShape"/> の値: 文字ごとに分けられない (この文字を含む読みは、部分ごとに <see cref="Shape"/> を呼ぶ)。</summary>
    internal const int NotByChar = -2;

    /// <summary>
    /// 1 文字の <see cref="Shape"/> (1 文字なら 0〜65535、空なら <see cref="EmptyShape"/>)。文字ごとに分けられない文字は <see cref="NotByChar"/>。
    /// 分けられるのは、ASCII の印字できる文字・U+3000〜U+3029・U+3030〜U+30FF (記号・ひらがな・カタカナ)・U+FF01〜U+FF9F (全角英数・半角カナ) だけ。
    /// これらの文字の正規分解に出てくる結合文字は U+3099・U+309A (結合クラスはどちらも 8) だけで、
    /// 結合クラスの違う結合文字が隣り合わないので、正規化 (FormD) の並べ替えが起きない。だから、これらの文字だけの文字列の分解は
    /// 1 文字ずつの分解をつないだものと同じで、Shape はその分解の 1 文字ずつの写像なので、部分の形は 1 文字ずつの形をつないだものと同じ。
    /// U+302A〜U+302F (結合クラス 218〜232) は、U+3099 と並べ替わりうるので外す。サロゲート (絵文字など) も外す。
    /// </summary>
    internal static int CharShape(char c) => c switch
    {
        >= ' ' and <= '~' => CharShapes.Ascii[c - ' '],
        >= '\u3000' and <= '\u30FF' => CharShapes.Kana[c - '\u3000'],
        >= '\uFF01' and <= '\uFF9F' => CharShapes.Wide[c - '\uFF01'],
        _ => NotByChar,
    };

    /// <summary>1 文字の形の表。最初に使うときに、<see cref="Shape"/> を 1 文字ずつ呼んで作る (表の中身を手で書かない)。</summary>
    private static class CharShapes
    {
        public static readonly int[] Ascii = Build(' ', '~');
        public static readonly int[] Kana = Build('\u3000', '\u30FF');
        public static readonly int[] Wide = Build('\uFF01', '\uFF9F');

        private static int[] Build(char first, char last)
        {
            var table = new int[last - first + 1];
            for (var c = first; c <= last; c++)
            {
                if (c is >= '\u302A' and <= '\u302F')
                {
                    table[c - first] = NotByChar;
                    continue;
                }
                string shape;
                try
                {
                    shape = Shape(c.ToString());
                }
                catch (ArgumentException)
                {
                    // 正規化できない文字 (表の範囲には無いはず) は、今の道で引く (例外も今までどおりに出る)。
                    table[c - first] = NotByChar;
                    continue;
                }
                table[c - first] = shape.Length switch
                {
                    0 => EmptyShape,
                    1 => shape[0],
                    _ => NotByChar, // 1 文字の形が 2 文字以上になる文字は、表の範囲には無いはず。あっても今の道で引く。
                };
            }
            return table;
        }
    }

    /// <summary>濁点・半濁点・促音・長音・小書き文字の違いを無視した形 (ブレスレッド と ブレスレット は同じ)。</summary>
    internal static string Shape(string katakana)
    {
        var builder = new StringBuilder(katakana.Length);
        foreach (var c in katakana.Normalize(NormalizationForm.FormD))
        {
            if (c is 'ッ' or 'ー' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(c switch
            {
                'ァ' => 'ア', 'ィ' => 'イ', 'ゥ' => 'ウ', 'ェ' => 'エ', 'ォ' => 'オ',
                'ャ' => 'ヤ', 'ュ' => 'ユ', 'ョ' => 'ヨ', 'ヮ' => 'ワ',
                _ => c,
            });
        }
        return builder.ToString();
    }

    internal static string ToKatakana(string text) => CompositionText.ToKatakana(text);
}
