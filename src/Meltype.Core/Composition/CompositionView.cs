// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 変換ボックスに表示する内容。変換中は文節ごとの文字列 (Clauses) と選択中の文節、その文節の候補を持つ。
/// </summary>
public sealed record CompositionView(
    string Text,
    IReadOnlyList<string> Candidates,
    int SelectedIndex,
    bool Converting,
    string Hint,
    IReadOnlyList<string>? Clauses = null,
    int SelectedClause = -1,
    IReadOnlyList<string?>? Notes = null,
    string? Meaning = null,
    string? Suggestion = null,
    IReadOnlyList<string>? Predictions = null,
    int SelectedPrediction = -1,
    bool Grid = false,
    /// <summary>
    /// 変換ボックスの中で文字を打つ位置 (Text の先頭からの文字数)。-1 なら末尾 (今までどおり)。
    /// 文節を消して打ち直すとき (本家 #972) に、消した文節の位置を指す。ホストが対応していなければ末尾のまま。
    /// </summary>
    int Caret = -1,
    /// <summary>
    /// 打っていた読み (ひらがな。クイック語句登録 (要件 067) がダイアログの読みの既定値に使う)。変換中は文節の読みをつないだもの、変換前は打った読み。
    /// 打ち終えた単位だけで、末尾の入力途中の子音 (おうt の t) は含めない。後ろに残した文節 (打ち直し) の読みも含む。取れなければ null (JSON には書かない)。
    /// </summary>
    string? Reading = null,
    /// <summary>
    /// 候補ごとの意味 (要件 190 の第 2 段)。Candidates と同じ長さ・同じ順で、意味の無い候補は null。Meaning は、このうち選んでいる候補のもの。
    /// 設定「候補の意味を表示」が OFF のとき・候補の一覧が無いときは、並びごと null (JSON にキーを書かない)。
    /// </summary>
    IReadOnlyList<string?>? Meanings = null);
