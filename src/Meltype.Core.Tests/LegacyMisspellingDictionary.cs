// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Globalization;
using System.Text;
using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 093 (「もしかして」探しの割り当てを減らす) より前の MisspellingDictionary の写し。辞書を作る所と Find は、変える前のコードのまま (変えない)。
/// 新しい MisspellingDictionary.Find が、変える前と全く同じ結果を返すことを確かめる参照実装 (MisspellingFind093Tests)。
/// 組み込み辞書・ユーザー辞書の読み込み (Load) は写さない (同じ文を AddText に渡して作る)。
/// 将来、「もしかして」の判定をわざと変えるときは、このファイルではなく MisspellingFind093Tests の照合を見直す。
/// </summary>
internal sealed class LegacyMisspellingDictionary
{
    private const int FuzzyMinimumLength = 5;
    private readonly Dictionary<string, string> _wrong = new(StringComparer.Ordinal);
    private readonly HashSet<string> _right = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _rightByShape = new(StringComparer.Ordinal);

    /// <summary>テストの入力を作るため (誤りの見出し・正しい形)。</summary>
    public IEnumerable<string> Wrongs => _wrong.Keys;

    public IEnumerable<string> Rights => _right;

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
        AddRight(right);
    }

    private void AddRight(string right)
    {
        if (right.Length == 0 || UserDictionary.HasUnsafeText(right) || !_right.Add(right) || right.Length < FuzzyMinimumLength) return;
        var shape = Shape(right);
        if (!_rightByShape.TryGetValue(shape, out var list)) _rightByShape[shape] = list = [];
        list.Add(right);
    }

    /// <summary>読み (ひらがな・カタカナ) の中から書き間違いを 1 つ探す。無ければ null。</summary>
    public Misspelling? Find(string reading)
    {
        var text = ToKatakana(reading);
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

    private bool IsInsideRight(string text, int start, int length)
    {
        foreach (var right in _right)
        {
            if (right.Length <= length) continue;
            for (var from = Math.Max(0, start + length - right.Length); from <= start && from + right.Length <= text.Length; from++)
            {
                if (string.CompareOrdinal(text, from, right, 0, right.Length) == 0) return true;
            }
        }
        return false;
    }

    /// <summary>濁点・半濁点・促音・長音・小書き文字の違いを無視した形 (ブレスレッド と ブレスレット は同じ)。</summary>
    public static string Shape(string katakana)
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

    private static string ToKatakana(string text) => CompositionText.ToKatakana(text);
}
