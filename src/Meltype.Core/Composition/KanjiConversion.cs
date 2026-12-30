// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>文節 1 つ分の変換結果。Reading はその文節の読み (ひらがな)。</summary>
public sealed record ConversionClause(string Reading, string Text);

/// <summary>
/// ひらがな → 漢字かな混じりの変換。Meltype 自身は変換の辞書を持たず、OS や外部の変換エンジンを借りる
/// (Windows: Microsoft IME、Mac / Linux: Mozc など)。
/// </summary>
public interface IKanjiConverter
{
    /// <summary>全体を 1 回で変換する。変換できなければ null。</summary>
    string? Convert(string hiragana);

    /// <summary>
    /// 文節に区切って変換する。区切れなければ null。context は直前の確定済みの文字列 (変換の文脈として使うだけで、結果には含めない)。
    /// </summary>
    IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null);
}

/// <summary>
/// 右文脈 (キャレットの後ろの文字) も変換に使える変換エンジン (Mac の azooKey + Zenzai。要件 051)。
/// <see cref="IKanjiConverter"/> は Windows と共通なので変えず、使えるエンジンだけがこれを足す。
/// </summary>
public interface IRightContextConverter
{
    /// <summary><see cref="IKanjiConverter.ConvertClauses"/> と同じ。rightContext は キャレットの後ろの確定済みの文字列 (変換の文脈として使うだけで、結果には含めない)。</summary>
    IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context, string rightContext);
}

/// <summary>
/// 左文脈を渡しても、使わないことがある変換エンジン (Mac の azooKey は、Zenzai が OFF なら文脈を見ない。要件 165)。
/// 使わないときは、文脈ありとなしの答えが必ず同じになるので、本体は 1 回だけ頼む。これを足さないエンジン (Mozc) は、今までどおり 2 回頼んで比べる。
/// </summary>
public interface IContextOptionalConverter
{
    /// <summary>今、左文脈を変換に使うか。設定で変わるので、頼むたびに見る。</summary>
    bool UsesContext { get; }
}

/// <summary>
/// ある読みを、ある表記で書くのがどれくらい自然かを答えられる変換エンジン (Mac の Zenzai。要件 194)。覚えた変換が、今の文に合うかを確かめるのに使う。
/// </summary>
public interface IConversionScorer
{
    /// <summary>左文脈 context の後ろで、読み reading を text と書く確率の対数 (0 以下。大きいほど自然)。測れないとき (Zenzai の準備中・休止中) は null。</summary>
    double? Score(string? context, string reading, string text);
}

/// <summary>確定した変換を覚えられる変換エンジン (Mozc)。次から同じ読みで同じ文字列を先に出す。</summary>
public interface ILearningConverter
{
    /// <summary>ユーザーが確定した文節 (読みと文字列、区切りも確定したとおり) を覚えさせる。context は直前の確定済みの文字列。</summary>
    void Learn(string? context, IReadOnlyList<ConversionClause> clauses);
}
