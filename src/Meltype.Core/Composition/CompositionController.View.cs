// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 表示の組み立て: いまの状態から CompositionView を作る。
public sealed partial class CompositionController
{
    private void UpdateView()
    {
        if (_text.IsEmpty && _headCount == 0)
        {
            ClearConversionCaches();
            ResetPrediction();
            // 英数状態の判定中は何も表示しない (英語ならそのまま出るだけ)。
            _host.Hide();
            return;
        }
        if (ShowsTypedSpace)
        {
            _host.Show(new CompositionView(_spaceBeforeNext + " ", [], -1, false, (_options.TokMode() ? "Enter/↓ 確定　Space 候補" : "Enter 確定　Space/↓ 候補") + "　Esc 戻る", Reading: ReadingForDialog(string.Concat(_clauses.Select(c => c.Reading)))));
            return;
        }
        if (_converting && _clauses.Count > 0)
        {
            var selected = _clauses[_selectedClause];
            // 選んでいる文節は、最初から候補の一覧をすべて出す (Space を 1 回押しただけでは一部しか出ず、選び間違えやすかった)。
            if (!selected.IsEnglish && !selected.Expanded) Expand(selected);
            var convertedText = string.Concat(_clauses.Select(c => c.Text));
            var convertingHint = _options.TokMode()
                ? "←→ 区切り　Shift+←→ 文節　Space 候補　↓ 部分確定　Enter 確定　Esc 戻る"
                : "←→ 文節　Space/↓ 候補　Shift+←→ 区切り　Enter 確定　Esc 戻る";
            if (_retypeSuffix is not null) convertingHint = $"消した文節の後ろは「{SuffixText}」のまま　" + convertingHint;
            var meanings = _options.CandidateMeanings() ? CandidateMeanings(selected) : null;
            _host.Show(new CompositionView(
                convertedText + SuffixText,
                selected.Candidates,
                selected.Index,
                true,
                convertingHint,
                [.. _clauses.Select(c => c.Text), .. SuffixTexts],
                _selectedClause,
                CandidateNotes(selected),
                meanings?[selected.Index],
                MisspellingSuggestion(),
                Grid: _gridCandidates,
                Caret: _retypeSuffix is null ? -1 : convertedText.Length,
                Reading: ReadingForDialog(string.Concat(_clauses.Select(c => c.Reading)) + SuffixReading),
                Meanings: meanings));
        }
        else
        {
            var hint = _text.IsAlphanumeric ? "Enter 確定　Space 確定+空白　Shift+Space 日本語で変換　半角/全角 日本語に" : (_options.TabConversion() ? "Space/Tab 変換" : "Space 変換") + "　←→ 文節　Enter 確定　F7 カタカナ　F8 半角カナ　F10 英字";
            if (_options.TokMode() && _headCount == 0) hint += "　Shift+↓ 1音確定";
            if (_text.Suggestion() is { } suggestion) hint = $"Tab → {suggestion} (英字に)　" + hint;
            RefreshPredictions();
            var tail = CurrentDisplay(final: false);
            if (_headCount > 0)
            {
                // 固定した文節 (選んだ変換結果) + 未変換の文節。文節ごとの表示で、最後の 1 つが未変換 (選択中の文節は無し)。
                var fixedTexts = _clauses.Take(_headCount).Select(c => c.Text).ToList();
                hint = "Space 変換　←→ 文節　Enter 確定　Esc 変換前の読みに戻す";
                if (_retypeSuffix is not null) hint = $"消した文節の位置に打ち直す (後ろは「{SuffixText}」のまま)　" + hint;
                if (_text.Suggestion() is { } fixedSuggestion) hint = $"Tab → {fixedSuggestion} (英字に)　" + hint;
                var retypeText = string.Concat(fixedTexts) + tail;
                _host.Show(new CompositionView(retypeText + SuffixText, [], -1, false, hint, [.. fixedTexts, tail, .. SuffixTexts], -1, Suggestion: MisspellingSuggestion(),
                    Caret: _retypeSuffix is null ? -1 : retypeText.Length,
                    Reading: ReadingForDialog(string.Concat(_clauses.Take(_headCount).Select(c => c.Reading)) + _text.CompletedKana() + SuffixReading)));
                return;
            }
            _host.Show(new CompositionView(tail, [], -1, false, hint, Suggestion: MisspellingSuggestion(),
                Predictions: _predictions, SelectedPrediction: _predicting ? _predictionIndex : -1,
                Reading: ReadingForDialog(_text.CompletedKana())));
        }
    }
}
