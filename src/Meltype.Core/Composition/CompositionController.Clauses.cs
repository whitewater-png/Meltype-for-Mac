// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Composition;

// 文節の操作: 選ぶ・動かす・消す・部分確定、変換の開始と、変換後も続けて入力する文節の固定。
public sealed partial class CompositionController
{
    /// <summary>
    /// 変換中に選んでいる文節を消す (本家 #972)。前の文節は変換したまま固定し、後ろの文節は変換したまま
    /// 打ち直した文節の後ろに付ける。消した文節の読みは捨てる (打ち直す)。
    /// </summary>
    private void DeleteSelectedClause()
    {
        var prefix = _clauses.Take(_selectedClause).ToList();
        var suffix = _clauses.Skip(_selectedClause + 1).Select(c => (c.Text, c.Reading, c.IsEnglish)).ToList();
        // 前の文節が固定済み (_headCount > 0) でも、固定した文節の単位と未変換の文節の単位を
        // まとめて扱う (固定した文節は _fixedUnits にあり、_text には無いため)。
        var units = _fixedUnits.Concat(_text.Units).ToList();
        _text.Clear();
        _text.PrependUnits(units);
        // 前の文節の単位 (打った英字つき) を覚えておく (Esc で変換前の読みに戻すときに使う)。
        var allUnits = _text.Units.ToList();
        _fixedUnits = _text.RemoveLeading(prefix.Select(c => (c.Reading, c.IsEnglish)))
            ? allUnits.Take(allUnits.Count - _text.Units.Count).ToList()
            : [];
        _text.Clear();
        _retypeSuffix = suffix.Count > 0 ? suffix : null;
        _clauses = prefix;
        _headCount = prefix.Count;
        _selectedClause = 0;
        _converting = false;
        _candidatesMoved = false;
        _clauseMoved = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        _tabStartedConversion = false;
        _spaceStartedConversion = false;
        _basePrecedingEnglish = _text.PrecedingEnglish;
        _basePrecedingSentence = _text.PrecedingEnglishSentence;
        _basePrecedingTail = _text.PrecedingTail;
        _text.PrecedingEnglish = LanguageOf(FixedText);
        _text.PrecedingEnglishSentence = IsEnglishSentence(PrecedingForConversion);
        _text.PrecedingTail = FixedText;
        ResetPrediction();
    }

    /// <summary>
    /// ATOK スタイル (TokMode) の Ctrl+← / Ctrl+→: 先頭 / 最後の文節を選ぶ (MeltypeSession が呼ぶ。Ctrl は
    /// ふだん「確定してショートカットへ」なので、変換ボックスの外で受ける)。変換中でなければ何もしない。
    /// </summary>
    internal void SelectEdgeClause(bool last)
    {
        if (!IsConverting) return;
        _candidatesMoved = true;
        var next = last ? _clauses.Count - 1 : 0;
        if (next != _selectedClause) _clauseMoved = true;
        _selectedClause = next;
        UpdateView();
    }

    /// <summary>選んでいる文節を delta だけ動かす (端では止まる)。</summary>
    private void MoveClauseBy(int delta)
    {
        var next = Math.Clamp(_selectedClause + delta, 0, _clauses.Count - 1);
        if (next == _selectedClause) return;
        _selectedClause = next;
        _clauseMoved = true;
    }

    /// <summary>
    /// ATOK スタイル (TokMode) の ↓ (部分確定): 先頭から選んでいる文節までを確定し、残りの文節は変換中のまま残して先頭を選ぶ。
    /// 最後の文節を選んでいれば、全部を確定する (Enter と同じ)。
    /// 変換後も続けて入力 (固定した文節) ・選んだ文の再変換の途中は、残す読みの扱いが合わないので、全部を確定する。
    /// </summary>
    /// <summary>括弧の外に英字があるか。`Japanese(nihongo)` は true、`(nihongo)` は false。</summary>
    private static bool HasAsciiLetterOutsideBrackets(string raw)
    {
        var depth = 0;
        var sawBracket = false;
        var asciiOutside = false;
        foreach (var c in raw)
        {
            if (c is '(' or '[' or '{') { depth++; sawBracket = true; }
            else if (c is ')' or ']' or '}') { if (depth > 0) depth--; }
            else if (depth == 0 && char.IsAsciiLetter(c)) asciiOutside = true;
        }
        // 対になった括弧があり、括弧の外に英字があるときだけ。`what to do)` のような単独の閉じ括弧は対象外。
        return sawBracket && depth == 0 && asciiOutside;
    }

    private void CommitThroughSelectedClause()
    {
        var count = _selectedClause + 1;
        if (count >= _clauses.Count || _headCount > 0 || _reconvertRomaji || _reconvertOriginal is not null)
        {
            Commit();
            return;
        }
        var committed = _clauses.Take(count).ToList();
        var rest = _clauses.Skip(count).ToList();
        var text = string.Concat(committed.Select(c => c.Text));
        // 確定する文節だけを学習する (Learn は _clauses を見る)
        _clauses = committed;
        Learn();
        // 残りの読み: 打った単位 (打った英字つき) をそのまま残せればそうする (F10 で打ったままの英字に戻せる)。合わなければ読みだけ。
        if (!_text.RemoveLeading(committed.Select(c => (c.Reading, c.IsEnglish))))
        {
            var mode = _text.Mode;
            _text.SetKana(string.Concat(rest.Select(c => c.Reading)));
            _text.Mode = mode;
        }
        var english = committed.All(c => c.IsEnglish);
        CommitPart(text, english);
        _clauses = rest;
        _selectedClause = 0;
        _converting = true;
        _candidatesMoved = false;
        // 確定した分は、残りの変換と学習の文脈 (キャレットの前) になる
        _precedingText = (_precedingText ?? "") + text;
        _text.PrecedingEnglish = english;
        _text.PrecedingTail = _precedingText;
    }

    /// <summary>
    /// 変換中の一部だけを確定して入力する (部分確定)。変換ボックスの中身は呼び出し側が残す。
    /// 確定し直し (英語とも日本語とも読める語) の対象にはしない。
    /// </summary>
    private void CommitPart(string text, bool english)
    {
        _spaceStartedConversion = false;
        ClearCorrectable();
        _lastWord = null;
        if (text.Length == 0) return;
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, null);
        _typedSpaceCommitted = false;
        _lastCommitEnglish = english;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>変換中の文節の候補を番号で選ぶ (Mac の候補ウィンドウをクリックしたときなど)。</summary>
    public void SelectCandidate(int index)
    {
        if (!_converting || _clauses.Count == 0) return;
        var clause = _clauses[_selectedClause];
        if (index < 0 || index >= clause.Candidates.Count) return;
        clause.Index = index;
        clause.Changed = true;
        TakeLongerReading(clause);
        UpdateView();
    }

    // ---- 変換後も続けて入力 ----

    /// <summary>固定した文節の、選んだ候補をつなげた文字列。</summary>
    private string FixedText => string.Concat(_clauses.Take(_headCount).Select(c => c.Text));

    /// <summary>変換の文脈にする、キャレットの前の文字列。固定した文節があれば、その分も含める。</summary>
    private string? PrecedingForConversion => _headCount == 0 ? _precedingText : (_precedingText ?? "") + FixedText;

    /// <summary>
    /// 直前の確定済みテキストの、空白・句読点を除いた最後の文字が英字か。
    /// 計算式を確定した後ろ (最後が数字) と、英文の後ろ (最後が英字) を区別する。
    /// </summary>
    private bool PrecededByEnglishLetter()
    {
        var text = _precedingText;
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c is ',' or '.' or '!' or '?' or ';' or ':' or '、' or '。') continue;
            return char.IsAsciiLetter(c);
        }
        return false;
    }

    /// <summary>設定「英語 / 日本語の学習を前の文脈ごとに分ける」: 学習の文脈 (前が英語か日本語か) を今の入力に合わせる。</summary>
    private void UpdateLearningContext()
    {
        if (_options.Languages is not { } memory) return;
        memory.ContextSensitive = _options.ContextualLearning();
        memory.Context = _text.PrecedingEnglish;
    }

    /// <summary>未変換の文節の変換結果 (_clauses の固定した文節より後ろ) を捨てる。</summary>
    private void TrimToFixedClauses()
    {
        if (_headCount > 0 && _clauses.Count > _headCount) _clauses = _clauses.Take(_headCount).ToList();
    }

    /// <summary>
    /// 変換中に新しい文字が打たれたとき。今までは今の候補で確定して新しい入力を始めていた。
    /// ContinueAfterConversion が ON なら、各文節の選択を保ったまま固定し、新しい文字は空の _text (未変換の文節) に入れる。
    /// </summary>
    private void EndConversionForNewInput()
    {
        // 引数の後ろの空白 (grep x |log) は、変換後も続けて入力する設定でも、その場で確定して入れる (要件 139)
        if (!_options.ContinueAfterConversion() || ContinuesWithSpace)
        {
            Commit(implicitly: true);
            BeginComposition();
            return;
        }
        // 初めて固定するとき、読みに戻すために元の手がかりを覚えておく。
        if (_headCount == 0)
        {
            _basePrecedingEnglish = _text.PrecedingEnglish;
            _basePrecedingSentence = _text.PrecedingEnglishSentence;
            _basePrecedingTail = _text.PrecedingTail;
        }
        _headCount = _clauses.Count;
        _converting = false;
        ResetPrediction();
        // 読みに戻すとき (Esc) のために、変換していた分の打った英字つきの単位を覚えておく。
        _fixedUnits.AddRange(_text.Units);
        // 変換した読みは文節が持っているので、_text は未変換の文節の分だけにする。
        _text.Clear();
        _text.KanaInput = _options.KanaInput();
        if (LanguageOf(FixedText) is { } english) _text.PrecedingEnglish = english;
        _text.PrecedingEnglishSentence = IsEnglishSentence(PrecedingForConversion);
        _text.PrecedingTail = FixedText;
    }

    /// <summary>固定した文節の最後を選んだ変換中の状態にする (未変換の文節を消し切ったとき)。</summary>
    private void SelectLastFixedClause()
    {
        TrimToFixedClauses();
        _selectedClause = _headCount - 1;
        _clauseMoved = false;
        _converting = true;
    }

    /// <summary>固定した文節を、変換前の読みに戻して、未変換の文節の前に付ける (変換前に打っていた状態に戻る)。</summary>
    private void UnfixClauses()
    {
        // 打ち直しの位置より後ろの文節があれば、それも読みに戻して 1 つの読みにする (消した文節は消えたまま)。
        if (_retypeSuffix is { } retypeSuffix)
        {
            var prefixReading = string.Concat(_clauses.Take(_headCount).Select(c => c.Reading));
            var all = prefixReading + _text.AllKana(final: false) + string.Concat(retypeSuffix.Select(s => s.Reading));
            _retypeSuffix = null;
            _fixedUnits = [];
            _text.SetKana(all);
            _text.Mode = DisplayMode.Auto;
            _text.PrecedingEnglish = _basePrecedingEnglish;
            _text.PrecedingEnglishSentence = _basePrecedingSentence;
            _text.PrecedingTail = _basePrecedingTail;
            _headCount = 0;
            _clauses = [];
            _selectedClause = 0;
            _clipboardCandidate = null;
            _converting = false;
            ResetPrediction();
            return;
        }
        var reading = string.Concat(_clauses.Take(_headCount).Select(c => c.Reading));
        // 固定する前に打っていた単位 (打った英字つき) があれば、それを戻す (F10 で打ったままの英字に戻せる)。読みが合わなければ読みだけ。
        if (string.Concat(_fixedUnits.Select(u => u.Kana)) == reading) _text.PrependUnits(_fixedUnits);
        else _text.PrependReading(reading);
        _fixedUnits = [];
        // 未変換の文節だけに効かせていた表示モード (F7 など) は、全体には引き継がない。
        _text.Mode = DisplayMode.Auto;
        _text.PrecedingEnglish = _basePrecedingEnglish;
        _text.PrecedingEnglishSentence = _basePrecedingSentence;
        _text.PrecedingTail = _basePrecedingTail;
        _headCount = 0;
        _clauses = [];
        _clipboardCandidate = null;
        _converting = false;
        ResetPrediction();
    }

    /// <summary>
    /// 固定した文節があれば、学習して、その文字列を返す (未変換の文節だけを直接 CommitText するとき、前に付ける)。
    /// 確定の処理 (CommitText) が文節を片付けるので、ここでは捨てない。
    /// </summary>
    private string TakeFixedClauses()
    {
        if (_headCount == 0) return "";
        var text = FixedText;
        TrimToFixedClauses();
        // ローマ字の再変換を含む確定は学習しない (要件 028。Commit の変換中の分岐と同じ規則)
        if (!_reconvertRomaji) Learn();
        return text;
    }

    /// <summary>
    /// 英語区間はそのまま、日本語区間は文脈を付けて変換エンジンで文節に区切って変換する。
    /// 英語区間も、ローマ字として読めれば日本語の候補 (go → 語 ご ゴ) を後ろに足す。preferJapanese (Shift+Space) なら前に出す。
    /// </summary>
    /// <param name="selectingClause">← → で文節を選ぶための変換か。日付の言い方も 1 つにまとめず、文節ごとに選べるままにする (要件 170)。</param>
    private void StartConversion(bool preferJapanese = false, bool selectingClause = false)
    {
        _spaceBeforeNext = null;
        _tabStartedConversion = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        _clauseMoved = false;
        // 設定「計算式を変換すると結果を候補に出す」: 数字と + - * / ^ ( ) だけの式 (本家 #796。^ は要件 006)
        if (_options.CalculatorCandidates() && !_text.KanaInput && _text.Mode == DisplayMode.Auto && Calculator.Evaluate(_text.Raw) is { } result)
        {
            var expression = _text.Raw.TrimEnd('=');
            _clauses = [new Clause(_text.Raw, true, Distinct([_text.Raw, result, $"{expression}={result}"])) { Raw = _text.Raw }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 打った形から作る候補 (要件 170): 関数・LaTeX の記号・時間の幅・12/8。
        // Shift+Space (preferJapanese) のときだけ。閉じ括弧で終わる英字の Space は、変換を始めてすぐ確定する (コードの uuid() が UUID に化ける) ので、ほかの経路では作らない。
        // 数字だけの 261208 は、今までの候補の後ろに足す (下の AddTypedDates)
        if (preferJapanese && _headCount == 0 && !_text.KanaInput && _text.Mode == DisplayMode.Auto && !_text.Raw.All(char.IsAsciiDigit) && UtilityCandidates.Typed(_text.Raw, _options.Now()) is { } typed)
        {
            // 日付・時間の幅・記号は英語の語ではない (12/8(火) を確定した後の made を まで にする)。どれも覚えない
            var isFunction = _text.Raw.EndsWith(')');
            _clauses = [new Clause(_text.Raw, isFunction, Distinct([.. typed])) { Raw = _text.Raw, DateTimeTexts = isFunction ? null : [.. typed] }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 設定「子音の略入力を候補に出す」: ast → 明日 (本家 #795)
        if (_options.ConsonantAbbreviations() && !_text.KanaInput && _text.Mode == DisplayMode.Auto &&
            _text.Raw is { Length: >= 2 } typedRaw && typedRaw.All(char.IsAsciiLetter) &&
            _options.Candidates?.Lookup(typedRaw.ToLowerInvariant()) is { Count: > 0 } abbreviation)
        {
            _clauses = [new Clause(typedRaw, true, Distinct([.. abbreviation, typedRaw, .. EnglishCandidates(typedRaw)])) { Raw = typedRaw }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 固定した文節があるときは、未変換の文節だけを変換して、固定した文節の後ろにつなぐ。
        TrimToFixedClauses();
        var clauses = new List<Clause>();
        var segments = _text.ConversionSegments();
        var autoCase = _options.ProperNounAutoCase();
        var caseState = autoCase ? ProperNounCase.ContextState.From(PrecedingForConversion) : default;
        var trailingAfter = autoCase && SuffixText.Length > 0 ? SuffixText : null;
        for (var s = 0; s < segments.Count; s++)
        {
            var segment = segments[s];
            if (segment.IsEnglish)
            {
                string? preferred = null;
                if (autoCase)
                {
                    if (!segment.Protected && !segment.FileName)
                    {
                        var afterInComp = CompositionText.NextSegmentPreview(segments, s, trailingAfter);
                        var recased = ProperNounCase.Apply(segment.Raw, _detector.ProperNouns, ref caseState, afterInComp.AsSpan());
                        if (recased != segment.Raw) preferred = recased;
                    }
                    else
                    {
                        caseState.Advance(segment.Raw.AsSpan());
                    }
                }
                var english = EnglishCandidates(segment.Raw, preferred);
                var romaji = RomajiCandidates(segment.Raw);
                clauses.Add(new Clause(segment.Raw, true, preferJapanese && romaji.Count > 0
                    ? Distinct([.. romaji, .. english])
                    : Distinct([.. english, .. romaji, .. NumberCandidates.For(segment.Raw)])));
                continue;
            }
            if (segment.Kana.Length == 0) continue;
            // Space で変換するときだけ、登録語が割った変換エンジンの文節 (しゅうさん → 集散) を候補の 2 番目に足す (要件 044)
            _offerEngineClause = true;
            List<Clause> japanese;
            // 後ろに英字などの区間が続くなら、この区間の右は入力欄の後ろの文字ではない
            var more = segments.Skip(s + 1).Any(x => x.IsEnglish ? x.Raw.Length > 0 : x.Kana.Length > 0);
            // すぐ前の文字 (確定済みの文字と、この入力の前の区間) も伝える。5kg|だけ の だけ を、前に語がある助詞として変換する (要件 144)
            var before = PrecedingWordText + string.Concat(clauses.Select(c => c.Text));
            try { japanese = WithTypedBefore(before, () => WithoutRightContext(more, () => ConvertJapanese(segment.Kana))); }
            finally { _offerEngineClause = false; }
            // 英語の区間のすぐ後ろの数字 (file1) には、数字だけで覚えた変換 (1 → ①) を使わない (要件 141)
            MarkAfterEnglish(japanese, s > 0 && segments[s - 1].IsEnglish);
            // 上の印を付けた後につなぐ: 先につなぐと、英字のすぐ後ろの数字に覚えた ③ が残る (file③日前)
            if (!selectingClause) japanese = JoinDateReading(segment.Kana, japanese);
            // 数字のすぐ後ろの , (きょうは100,) は、変換エンジンに渡さず , のまま残した文節を、表示と同じ読点にする (要件 081)
            if (s == segments.Count - 1 && japanese.Count > 0) ApplyTrailingNumberCommaMark(japanese[^1]);
            // 英単語 + する (push|した、deploy|しよう): 変換エンジンは英語の後ろの「した」だけを見て 下・死体・使用 にしてしまう。かなのまま
            if (s > 0 && segments[s - 1].IsEnglish && japanese.Count > 0 && IsSuruAfterEnglish(japanese[0])) Prefer(japanese[0], japanese[0].Reading);
            // 候補の最後に、打ったままの英字 (あぴ → api) と全角の英字も出す (Space を連打して英字に戻せる)。
            var offset = 0;
            foreach (var clause in japanese)
            {
                clause.Raw = _text.RawForReading(s, offset, clause.Reading.Length);
                offset += clause.Reading.Length;
                AddOldKana(clause);
                AddTranslations(clause);
                AddRawCandidates(clause);
                if (autoCase) caseState.Advance(clause.Text.AsSpan());
            }
            clauses.AddRange(japanese);
        }
        if (clauses.Count == 0) return;
        AddTypedDates(clauses);
        if (_headCount > 0) clauses.InsertRange(0, _clauses.Take(_headCount));
        _clauses = clauses;
        foreach (var clause in _clauses) MarkClipboardChoice(clause);
        _selectedClause = _headCount;
        _converting = true;
        _candidatesMoved = false;
    }

    /// <summary>格子 (5 列) の中で矢印の向きに選択を動かす。端では反対側へ回り、↑ ↓ は列を保つ。</summary>
    private void MoveInGrid(int vk)
    {
        const int Columns = 5;
        var clause = _clauses[_selectedClause];
        if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
        var count = clause.Candidates.Count;
        var at = clause.Index;
        int target;
        switch (vk)
        {
            case VirtualKeys.Left: target = (at - 1 + count) % count; break;
            case VirtualKeys.Right: target = (at + 1) % count; break;
            case VirtualKeys.Down:
                target = at + Columns < count ? at + Columns : at % Columns; // 最下段なら同じ列の先頭へ
                break;
            default: // Up
                target = at - Columns >= 0
                    ? at - Columns
                    : at + (count - 1 - at) / Columns * Columns; // 先頭の行なら同じ列の最下段へ
                break;
        }
        clause.Index = target;
        clause.Changed = true;
        TakeLongerReading(clause);
    }

    private void NextCandidate(int step)
    {
        var clause = _clauses[_selectedClause];
        if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
        clause.Index = (clause.Index + step + clause.Candidates.Count) % clause.Candidates.Count;
        clause.Changed = true;
        TakeLongerReading(clause);
    }

    /// <summary>
    /// 変換中に文節を選んだときに、変換エンジンの候補の一覧 (はし → 橋 端 箸 …) を 2 番目以降に足す。
    /// 一覧より前に残すもの: 元の区切りの変換 (要件 044) → 利用者が登録した語 (要件 130) → 計算の記号 → 2 回以上選んだ英訳 (要件 134)。
    /// 打つたびには呼ばない (時間がかかることがあるため。ライブ変換では呼ばない)。今選んでいる候補はそのまま選んだ状態にする。
    /// </summary>
    private void Expand(Clause clause)
    {
        clause.Expanded = true;
        if (_options.MoreCandidates is not { } more) return;
        var current = clause.Text;
        var merged = new List<string> { clause.Candidates[0] };
        // 利用者が登録した語 (1 番目が学習した語・文脈の手がかりの語のとき 2 番目以降にある) と、「2 番目に出す」決まりの候補 (計算の記号・2 回以上選んだ英訳) を、
        // エンジンの一覧 (最大 30 個) の後ろに回さない (要件 130・134)。
        // 同梱の語句・同梱の専門用語集の語は動かさない。変換中の Delete で外した登録語は、もう候補に無いので戻らない (要件 072)
        foreach (var word in (_options.UserDictionary?.LookupUserWords(clause.Reading) ?? []).Concat(clause.Raised ?? []))
        {
            if (clause.Candidates.Contains(word) && !merged.Contains(word)) merged.Add(word);
        }
        foreach (var candidate in more(clause.Reading).Select(c => NormalizeHalfWidth(c, clause.Reading)).Concat(clause.Candidates.Skip(1)))
        {
            if (!merged.Contains(candidate)) merged.Add(candidate);
        }
        // 登録語の文節の、エンジンの元の区切りの変換 (集散) は、エンジンの候補が増えても 2 番目に置く (要件 044)
        if (clause.Longer is { } longer)
        {
            merged.Remove(longer.Text);
            merged.Insert(Math.Min(1, merged.Count), longer.Text);
        }
        // エンジンの候補の一覧に、変換中の Delete で外した語が入っていても、戻さない (要件 072)。今選んでいる候補は外さない
        merged = FilterHidden(clause.Reading, merged, keep: current);
        clause.Candidates = merged;
        clause.Index = Math.Max(0, merged.IndexOf(current));
    }

    /// <summary>
    /// 登録語の文節 (しゅう → ★) で、候補の 2 番目の「エンジンの元の区切りの変換」(<see cref="Clause.Longer"/>。しゅうさん → 集散) を選んだら、
    /// 文節を元の読み (しゅうさん) まで伸ばす。伸ばし方は Shift+→ と同じ (後ろの文節から読みを取り、変わった文節は読みから変換し直す)。
    /// 伸ばした文節は選び直した扱いにするので、確定すると しゅうさん → 集散 を学習する。伸ばせないとき (後ろが英語の文節など) は、その候補を取り除く。
    /// </summary>
    private void TakeLongerReading(Clause clause)
    {
        if (clause.Longer is not { } longer || clause.Text != longer.Text) return;
        var at = _clauses.IndexOf(clause);
        var need = longer.Reading.Length - clause.Reading.Length;
        var possible = at == _selectedClause && !(_headCount > 0 && at == _headCount - 1);
        for (var j = at + 1; possible && need > 0; j++)
        {
            if (j >= _clauses.Count || _clauses[j].IsEnglish) possible = false;
            else need -= _clauses[j].Reading.Length;
        }
        if (!possible)
        {
            clause.Longer = null;
            clause.Candidates.Remove(longer.Text);
            clause.Index = 0;
            return;
        }
        while (clause.Reading.Length < longer.Reading.Length) Resize(+1);
        Prefer(clause, longer.Text);
        clause.Changed = true;
    }

    /// <summary>
    /// Shift+→ / Shift+←: 選択中の文節を 1 文字伸ばす / 縮める。はみ出した・空いた分は次の文節とやり取りし、
    /// 変わった文節は読みから変換し直す。英語の文節とは区切りをやり取りしない。
    /// </summary>
    private void Resize(int delta)
    {
        var current = _clauses[_selectedClause];
        if (current.IsEnglish) return;
        var next = _selectedClause + 1 < _clauses.Count ? _clauses[_selectedClause + 1] : null;
        if (next is { IsEnglish: true }) next = null;
        // 固定した文節と未変換の文節の境目は、またいで区切りを変えない。
        if (_headCount > 0 && _selectedClause == _headCount - 1) return;

        if (delta > 0)
        {
            if (next is null) return;
            current.Reading += next.Reading[0];
            next.Reading = next.Reading[1..];
            if (next.Reading.Length == 0)
            {
                if (_clauses.IndexOf(next) < _headCount) _headCount--;
                _clauses.Remove(next);
            }
            else Reconvert(next);
        }
        else
        {
            if (current.Reading.Length <= 1) return;
            var moved = current.Reading[^1];
            current.Reading = current.Reading[..^1];
            if (next is null)
            {
                next = new Clause(moved.ToString(), false, []);
                _clauses.Insert(_selectedClause + 1, next);
                // 固定した文節の中 (後ろが英語の文節のとき) に足した文節は、固定した側に数える。数えないと、
                // 最後の固定した文節が未変換の側に押し出され、あとで捨てられる。
                if (_selectedClause < _headCount) _headCount++;
            }
            else next.Reading = moved + next.Reading;
            Reconvert(next);
        }
        Reconvert(current);
    }

    private void Reconvert(Clause clause)
    {
        clause.Candidates = JapaneseCandidates(clause.Reading, null, out var dateTexts);
        clause.DateTimeTexts = dateTexts;
        clause.Longer = null;
        clause.Raised = null;
        clause.BeforePreferred = null;
        // 読みが変わったので候補一覧は引き直す。選択中の文節は伸縮前に開いた印 (Expanded) が残っていて、
        // 以後 Expand が呼ばれず作り直した 3〜4 件に固定されていた (Q26)。
        clause.Expanded = false;
        clause.Index = 0;
        clause.Changed = false;
        clause.ClipboardText = null;
        MarkClipboardChoice(clause);
        if (_options.History?.Get(clause.Reading) is { } learned) Prefer(clause, learned);
        KeepDigitsAfterEnglish(clause);
        if (_clauses.Count > 0 && ReferenceEquals(clause, _clauses[^1])) ApplyTrailingNumberCommaMark(clause);
    }

    /// <summary>
    /// 変換中の Delete: 選んでいる文節の読み R と、今表示している候補の文字 T について、R → T の学習を忘れる (要件 031)。
    /// 消すのは完全に (R, T) が一致する学習だけ: 履歴 (History) の R → T と、変換エンジン (azooKey) の学習。
    /// 同じ T の別の読みや、同じ R の別の語の学習は残す (予測の Delete が同じ語を全部消すのとは違う)。
    /// ユーザー辞書・専門用語集は消さない。忘れるものが無くても、候補を引き直すだけで害は無い。
    /// 消す範囲: Core の履歴は (R, T) の完全一致だけ。azooKey 側は、候補を作っている語の学習が、表層形が一致するものとしてまとめて消える
    /// (LongTermLearningMemory.merge の forgetTargets は表層形だけで消すので、同じ表層形の別の読みの学習も消えることがある)。取り消せない。
    /// 得: 実機で「学習する」が「がく週する」になるような、誤って覚えた 1 語を 1 キーで直せる。
    /// 要件 072: 学習が無かった押下 (履歴に 読み → 文字 が無い) で、引き直しても同じ語が先頭に残るなら、その (読み, 文字) を IME のプロセスが動いている間 (入力セッションをまたいで) 候補から外す
    /// (外したあとの先頭がかな系になるときは外さない)。学習があった押下は、学習を忘れるだけで外さない。
    /// 損: 学習が無い候補でうっかり Delete すると、その語がプロセスの再起動まで (別の書類でも) 消える。続けて押すと次々外れる (上限 30)。エンジン側だけに学習があるときは、1 回目で学習も語も消える。
    /// 損: 引き直しは、その文節の読みだけを単独で変換し直す。なので、広い文脈 (要件 017 の前の文) や、ライブ変換・文全体の変換の結果での並び、
    /// 文脈ルール (ContextRules) による並びは、忘れたあとの候補には効かない。選んでいた候補の位置も先頭に戻る。
    /// </summary>
    private void ForgetSelectedConversion(Clause clause)
    {
        var reading = clause.Reading;
        var text = clause.Text;
        var hadLearned = _options.History?.Get(reading) == text;
        _options.History?.ForgetPair(reading, text);
        _options.ForgetConversion?.Invoke(reading, text);
        // 忘れる前の結果 (エンジンの区切り・変換・ライブ変換) は捨てる。残すと、忘れた語がまた先頭に出る。
        _conversionCache.Clear();
        _liveCache.Clear();
        _clauseCache.Clear();
        _reordered.Clear();
        Reconvert(clause);
        if (!hadLearned && clause.Text == text && CanHide(reading, clause.Candidates, text))
        {
            _hiddenConversions.Add(reading, text);
            _conversionCache.Clear();
            _liveCache.Clear();
            _clauseCache.Clear();
            _reordered.Clear();
            Reconvert(clause);
        }
        // Reconvert は、変換を始めたときに足した候補 (英訳・旧かな・打ったままの英字) を作り直さないので、足し直す。
        clause.Translations.Clear();
        AddOldKana(clause);
        AddTranslations(clause);
        AddRawCandidates(clause);
    }
}
