// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 覚えた変換が、今の文に合うかの判定 (要件 194)。Zenzai が ON で、エンジンの答えと覚えた変換が違うときだけ使う。
public sealed partial class CompositionController
{
    /// <summary>
    /// 覚えた変換を 1 番目のままにする余裕 (確率の対数の差)。小さくすると、教えた語が出にくくなる。大きくすると、合わない文でも出る。
    /// 選び方と測った数字は docs/requirements/194-learning-fits-context.md。
    /// </summary>
    private const double LearnedAllowance = 2.0;

    private const int ScoreCacheLimit = 256;
    private readonly Dictionary<(string? Context, string Reading, string Text), double> _scores = [];

    /// <summary>
    /// 覚えた変換 learned を、文節 i の 1 番目にするか。Zenzai の点で、エンジンの答えのほうがどれだけ自然かを、
    /// この文の中 (here) と、前後の文が無いとき (alone) で比べる。alone の差は「その語がもともと選ばれにくい」分で、利用者が選んだことで打ち消す。
    /// 残り (here − alone) が、前後の文がエンジンの答えを後押しした分。それが余裕を超えたときだけ、エンジンの答えにする
    /// (「講演」を覚えた後の「子どもと公園で遊んだ」)。前に選び直した文と同じかそれより弱い差なら、いつも覚えた変換にする。
    /// 測れないとき (Zenzai が OFF・準備中・休止中) は、今までどおり覚えた変換にする。
    /// </summary>
    private bool LearnedFits(string kana, string? context, List<Clause> clauses, int i, string learned)
    {
        var (reading, engine) = (clauses[i].Reading, clauses[i].Text);
        if (engine == learned || !_options.WideConversionContext() || _converter is not IConversionScorer scorer) return true;
        var before = string.Concat(clauses.Take(i).Select(c => c.Text));
        var after = string.Concat(clauses.Skip(i + 1).Select(c => c.Text));
        if (Lead(scorer, context, kana, before, engine, learned, after) is not { } here || here <= LearnedAllowance) return true;
        if (Lead(scorer, null, reading, "", engine, learned, "") is not { } alone || here <= alone + LearnedAllowance) return true;
        return _options.History!.LessonsFor(reading, learned).Any(l => Lead(scorer, l.Context, l.Kana, l.Before, engine, learned, l.After) >= here);
    }

    /// <summary>文の中で、engine と書くほうが learned と書くより、どれだけ自然か (確率の対数の差)。測れなければ null。</summary>
    private double? Lead(IConversionScorer scorer, string? context, string kana, string before, string engine, string learned, string after) =>
        ScoreOf(scorer, context, kana, before + engine + after) - ScoreOf(scorer, context, kana, before + learned + after);

    private double? ScoreOf(IConversionScorer scorer, string? context, string reading, string text)
    {
        if (_scores.TryGetValue((context, reading, text), out var known)) return known;
        if (scorer.Score(context, reading, text) is not { } score) return null;
        if (_scores.Count >= ScoreCacheLimit) _scores.Clear();
        return _scores[(context, reading, text)] = score;
    }

    /// <summary>選び直した文節 clause の、文全体での位置 (英語の文節で区切った、日本語のひと続き)。</summary>
    private ConversionHistory.Lesson LessonOf(Clause clause)
    {
        var at = _clauses.IndexOf(clause);
        var (from, to) = (at, at + 1);
        while (from > 0 && !_clauses[from - 1].IsEnglish) from--;
        while (to < _clauses.Count && !_clauses[to].IsEnglish) to++;
        string Join(int start, int end, Func<Clause, string> part) => string.Concat(_clauses.Skip(start).Take(end - start).Select(part));
        return new(clause.Text, ConversionContext(), Join(from, to, c => c.Reading), Join(from, at, c => c.Text), Join(at + 1, to, c => c.Text));
    }
}
