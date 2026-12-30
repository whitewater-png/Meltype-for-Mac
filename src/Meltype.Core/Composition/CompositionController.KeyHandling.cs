// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;
using Meltype.Input;

namespace Meltype.Composition;

// 状態機械のキー処理: 入力の開始と、打ったキーごとの状態の移り変わり (変換前・変換中・表示の切り替え)。「もしかして」(書き間違いの直し) を探して直す所も、キーから呼ぶのでここ。
public sealed partial class CompositionController
{
    private void HandleKey(KeyEvent e)
    {
        var vk = e.Vk;
        if (e.IsUp)
        {
            _swallowedShift.Remove(vk);
            // 押下をアプリに送ったキー、または押下が関所を閉じる前に通っていたキーは、離したこともアプリに伝える。
            var replayed = _replayedDown.Remove(vk);
            var capturedHere = _capturedDown.Remove(vk);
            if (replayed || !capturedHere) _host.Replay(e);
            return;
        }
        _capturedDown.Add(vk);
        // 前の確定の学習を確定済みにする (キー押下だけ。離しと修飾キーでは呼ばない。要件 073)
        if (!VirtualKeys.IsModifier(vk)) FlushPendingLearning();

        if (_heldLetters.Length > 0)
        {
            if (VirtualKeys.IsLetter(vk) && _swallowedShift.Count == 0 && !VirtualKeys.IsModifier(vk))
            {
                Hold(e);
                return;
            }
            // 母音の後の - は長音 (ro-maji → ろーまじ、de-ta → でーた)。英単語の途中にはまず出てこないので、ローマ字として
            // 読めれば日本語に戻す。英語の接頭辞 (e-mail、co-op) かもしれないときは - も送って判定を続け、- の後ろで決める
            // (e-mail → 英語、e-me-ru → えーめーる)。
            var part = LastHyphenPart();
            if (vk == VirtualKeys.OemMinus && _swallowedShift.Count == 0 && part.Length > 0 &&
                _detector.Romaji.AnalyzeFragment(part) is { IsValid: true, Partial: "" })
            {
                var prefix = !_heldLetters.ToString().Contains('-') && CompositionDetector.IsHyphenPrefix(part);
                _heldLetters.Append('-');
                _heldLastKeyTime = e.TimeMs;
                if (prefix)
                {
                    SendHeld(e);
                    return;
                }
                Diagnostics.Log.Decision($"英数状態でローマ字を検知: {Diagnostics.Log.Text(_heldLetters.ToString())} (母音の後の長音)");
                SwitchHeldToJapanese();
                return;
            }
            // 英字以外のキー・Shift で判定を打ち切り、英語として出してから、そのキーを普通に処理する。
            // キーの値は残さない: FileLog だけ ON (打った文字は記録しない設定) でも、数字・記号の仮想キーコードが並ぶと
            // 英字+数字の列 (パスワードに多い) が読み取れてしまう。分類だけ記録する。
            Diagnostics.Log.Info($"英数状態の判定を打ち切り: {VirtualKeys.DescribeKind(vk)} のキー (Shift {_swallowedShift.Count})");
            ReleaseHeldAsEnglish();
        }

        if (IsShift(vk))
        {
            // 大文字入力や文節の区切り変更のための Shift はアプリに渡さない。ほかのキーと一緒に送り直すときにまとめて送る。
            _swallowedShift.Add(vk);
            return;
        }
        if (VirtualKeys.IsModifier(vk))
        {
            // Ctrl / Alt / Win: ショートカットの前に確定する。
            CommitIfAny();
            ReplayDown(e);
            return;
        }
        if (_replayedDown.Any(IsCommandModifier))
        {
            CommitIfAny();
            ReplayDown(e);
            return;
        }

        if (!IsComposing)
        {
            StartWith(e);
            return;
        }

        // Shift+Enter: 確定したうえで、Enter をアプリに渡す (Web アプリの改行用)。Enter 単体は確定のみ (チャット欄で送信されないように)。
        if (vk == VirtualKeys.Return && (_swallowedShift.Count > 0 || _host.IsShiftDown()) && _options.ShiftEnterNewline())
        {
            if (_predicting) CommitPrediction(_predictions[_predictionIndex]);
            else
            {
                if (!_converting) _text.FixTypos(correct: !_options.EnterCommitsAsShown());
                if (ShowsTypedSpace) CommitTypedSpace();
                else Commit();
            }
            ReplayDown(e);
            return;
        }

        if (_converting && HandleConversionKey(vk)) return;
        if (_predicting && HandlePredictionKey(e)) return;

        switch (vk)
        {
            case VirtualKeys.Return:
                // 設定「Enter は見えているとおりに確定」: 打ち間違いの直しは Space で変換するときだけ (本家 #677)
                _text.FixTypos(correct: !_options.EnterCommitsAsShown());
                _committingByEnter = true;
                try { Commit(); } finally { _committingByEnter = false; }
                return;
            case VirtualKeys.Space when _swallowedShift.Count > 0 || _host.IsShiftDown():
                // Shift+Space: 英語と判定した語でも、ローマ字として読んで変換する (go → 語、camera → かめら)。
                _text.FixTypos();
                _spaceStartedConversion = true;
                StartConversion(preferJapanese: true);
                return;
            case VirtualKeys.Space when _headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepLoneHyphen():
                // 箇条書きの - は長音ではない: 半角の - と空白で確定する (- kyou wa)。
                Commit(suffix: " ", fixEnglish: true);
                return;
            case VirtualKeys.Space when _headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepSymbolsOnly():
                // 記号だけ (# メモ・// memo・> 引用) の後ろの Space は区切り: 半角の記号と空白で確定する (要件 055)。記号の候補 (＃ など) は Shift+Space で変換。
                Commit(suffix: " ", fixEnglish: true);
                return;
            case VirtualKeys.Space:
                _text.FixTypos();
                // 設定「計算式を変換すると結果を候補に出す」: 10/4 のような / を含む式は、
                // 下の「英数字は確定して空白」の経路に流れるため、ここで変換を始める (本家 #796 の Mac 側の補正)。
                if (_options.CalculatorCandidates() && !_text.KanaInput && _text.Mode == DisplayMode.Auto &&
                    !(_text.PrecedingEnglish == true && PrecededByEnglishLetter()) &&
                    Calculator.Evaluate(_text.Raw) is not null)
                {
                    _spaceStartedConversion = true;
                    StartConversion();
                    return;
                }
                // 英文の中の閉じ括弧の直後の Space は区切り。変換を始めて空白を飲まない。
                // 日本語だけの括弧 ((kakko)) では従来どおり Space 変換を残す (査読 C-1)。
                if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.EndsWithClosingBracket && HasAsciiLetterOutsideBrackets(_text.Raw))
                {
                    // 従来の最初の候補は採用するが、変換中のままにはせず、その場で確定して空白を入れる。
                    StartConversion();
                    Commit(suffix: " ", fixEnglish: true);
                    return;
                }
                // 英語と判定した語で終わっているなら、変換ではなく確定して空白を入れる
                // (日本語の部分は、ライブ変換が ON なら漢字にして、OFF なら見えているかなのまま確定)。
                // 数字だけ (1、12) は、前が英文なら確定して空白 (I have 2 cats)。それ以外は変換して ① 一 Ⅰ などの候補を出す。
                // コマンドの後ろの n (rm n log) は、x・file2 と同じく変換の形にする (下の最後の分岐。要件 139)
                if (_text.IsAlphanumericAt(final: true) && !DigitsStartConversion() && !_text.IsLoneNArgument)
                {
                    Commit(suffix: " ", fixEnglish: true);
                }
                // chosen は文節を見ない: 固定した文節を含む確定は CommitText が確定し直しを記録しない。Esc で戻った後の古い文節で誤って真にしない (R45 任意 1)
                // 打ち直しの後ろに残した文節 (本家 #972) も確定に含める (CommitText は _retypeSuffix を捨てるので、ここで足す)。
                // 後ろに日本語があれば、この確定は英語で終わっていない (Commit() と同じ補正。次の数字だけの Space を「英文の後ろ」と誤らない。Q18)
                else if (EndsWithEnglish(final: true) && !_text.IsLoneNArgument)
                {
                    // 字を決めてから、固定した文節を学習する (TakeFixedClauses)。先に学習すると、直前に選んだ変換が効いて、見えていた字と違う字になる (要件 150)
                    var text = FixEnglishTypo(_text.RenderSegments(final: true, _options.LiveConversion() ? CommitBeforeEnglish : null));
                    CommitText(TakeFixedClauses() + text + SuffixText + " ", english: !SuffixHasJapanese, _text.TypedRaw, ChosenByUser(clausesInUse: false), hasEnglish: true, hasJapanese: SuffixHasJapanese || _text.Segments(final: true).Any(s => !s.IsEnglish), SegmentRaws(converting: false));
                }
                else if (_text.Mode == DisplayMode.Auto && _detector.IsEnglishAtWordEnd(_text.Raw, _options.Level()))
                {
                    var word = _options.ProperNounAutoCase()
                        ? ProperNounCase.Apply(_text.Raw, _detector.ProperNouns, PrecedingForConversion, null, SuffixText.Length > 0 ? SuffixText : null)
                        : _text.Raw;
                    CommitText(TakeFixedClauses() + FixEnglishTypo(word) + SuffixText + " ", english: !SuffixHasJapanese, _text.Raw, ChosenByUser(clausesInUse: false), hasEnglish: true, hasJapanese: SuffixHasJapanese);
                }
                else
                {
                    // Space で変換した = 語の後に空白を打とうとした、とも取れる (確定し直して英語にするときに空白を足す)。
                    _spaceStartedConversion = true;
                    StartConversion();
                    _spaceBeforeNext = _text.PlainArgument();
                    // コマンドの後ろの n は、見えている n を 1 番目に出す。ん は次の候補 (Shift+Space・矢印・Tab で始めた変換は、今までどおり ん が 1 番目)
                    if (_text.IsLoneNArgument && _clauses is [var clause]) Prefer(clause, _text.Raw);
                }
                return;
            case VirtualKeys.Back:
                // 打ち直す文字が無い (消した文節の位置に何も打っていない) ときは、変換前の読みに戻す (消した文節は消えたまま)。
                if (_retypeSuffix is not null && _text.IsEmpty)
                {
                    UnfixClauses();
                    return;
                }
                _text.RemoveLast();
                if (_text.IsEmpty) _escReverted = false;
                // 未変換の文節を消し切ったら、前の文節の選択に戻る。
                if (_headCount > 0 && _text.IsEmpty) SelectLastFixedClause();
                // 確定後の F6 で開いた変換ボックスの読みを消し切った: 入力欄から消した語が消えたままにならないよう、Esc と同じく書き戻す (Q19)。
                // 選択の再変換 (F6 の箱ではない) は今までどおり、消し切ったら閉じるだけ (選択した文字は消える)。
                else if (_text.IsEmpty && _toggleBox is not null) RestoreReconvertedOriginal();
                return;
            case VirtualKeys.Escape when _headCount > 0:
                // 固定した文節を、変換前の読みに戻す (その次の Esc は今までどおり入力を取り消す)。
                UnfixClauses();
                return;
            case VirtualKeys.Escape when _options.EscStepsBack() && _reconvertOriginal is null && _toggleBox is null && StepBack():
                ResetPrediction();
                return;
            case VirtualKeys.Escape:
                _text.Clear();
                _escReverted = false;
                ResetPrediction();
                // 再変換した変換ボックスを Esc で取り消したら、置き換えた元の文字を書き戻す (消えないように)。学習・文脈の記録はしない。
                RestoreReconvertedOriginal();
                return;
            case VirtualKeys.Tab when FindMisspelling() is { } typo:
                // もしかして: 書き間違いを直す。
                FixMisspelling(typo);
                return;
            case VirtualKeys.Tab when _text.Suggestion() is not null:
                // 判定の強さが手動: 提案どおり英字にする。
                _text.LevelOverride = DetectionLevel.Balanced;
                return;
            case VirtualKeys.Tab when !_converting && _predictions.Count > 0 && !_text.IsCommandName:
                // 予測変換: 候補に入る (もしかして・英字への提案が優先)。
                // 本家と同じ: Shift+Tab は選ばない状態から最後の候補へ。
                _predicting = true;
                _predictionIndex = _swallowedShift.Count > 0 || _host.IsShiftDown() ? _predictions.Count - 1 : 0;
                return;
            case VirtualKeys.Tab when !_converting && _swallowedShift.Count == 0 && !_host.IsShiftDown() && _options.TabConversion() && TabStartsConversion():
                // Space なら変換を始める場面の Tab は、Space と同じく変換を始める (Microsoft IME と同じ。空白を打とうとした意味ではない: issue #219)。
                StartConversion();
                _tabStartedConversion = _converting;
                return;
            case VirtualKeys.F10 when _toggleBox is not null && _headCount == 0:
                // 確定後の F6 で開いた変換ボックスで F10: 打った英字どおりに戻す (F10 → F6 → F10 の往復)
                RevertToggleBox();
                return;
            case VirtualKeys.F6: SetMode(DisplayMode.Hiragana); return;
            case VirtualKeys.F7: SetMode(DisplayMode.Katakana); return;
            case VirtualKeys.F8: SetMode(DisplayMode.HalfWidthKatakana); return;
            case VirtualKeys.F9 when _options.AlphanumericKeyStartsAsTyped(): SetAlphanumericMode(DisplayMode.FullWidthAlphanumeric); return;
            case VirtualKeys.F10 when _options.AlphanumericKeyStartsAsTyped(): SetAlphanumericMode(DisplayMode.HalfWidthAlphanumeric); return;
            case VirtualKeys.F9: SetMode(DisplayMode.FullWidthAlphanumeric); return;
            case VirtualKeys.F10: SetMode(DisplayMode.HalfWidthAlphanumeric); return;
            case VirtualKeys.Down when _options.TokMode() && _headCount == 0 && _toggleBox is null && (_swallowedShift.Count > 0 || _host.IsShiftDown()):
                // ATOK スタイル (TokMode) の Shift+↓: 先頭の 1 音だけ確定し、残りは入力のまま (1 音確定)。
                // OFF のとき・変換中・固定した文節があるとき・確定後の F6 で開いた変換ボックスの中 (F10 / Esc で元の語に戻すので、一部だけ確定すると二重になる。R47-1) は今までどおり。
                CommitFirstSound();
                return;
            case VirtualKeys.Down when _options.DownSelectsPrediction() && !_converting && _predictions.Count > 0 && !_text.IsCommandName && !_text.IsAlphanumeric:
                // 本家 #993: ↓ で予測候補を選ぶ。Tab と同じく予測の選択に入る (Shift で最後の候補)。
                _predicting = true;
                _predictionIndex = _swallowedShift.Count > 0 || _host.IsShiftDown() ? _predictions.Count - 1 : 0;
                return;
            case VirtualKeys.Left or VirtualKeys.Right or VirtualKeys.Up or VirtualKeys.Down when !_text.IsAlphanumeric:
                // 変換前でも矢印キーで文節の選択に入る (Mac のライブ変換と同じ)。
                EnterClauseSelection(vk);
                return;
        }

        if (VirtualKeys.IsHankakuZenkaku(vk))
        {
            SetMode(_text.IsAlphanumeric ? DisplayMode.Hiragana : DisplayMode.HalfWidthAlphanumeric);
            return;
        }

        if (_text.KanaInput && KanaOf(e) is { } key)
        {
            if (_converting) EndConversionForNewInput();
            DropToggleBoxUnlessContinued();
            _typedAfterReconvert = true;
            _text.AppendKana(key.Raw, key.Kana);
            return;
        }

        if (_host.CharFromKey(e, _swallowedShift.Count > 0) is { } ch && !char.IsControl(ch) && ch != ' ')
        {
            // 変換中に次の文字を打ったら、今の候補で確定して新しい入力を始める (IME と同じ)。
            // ContinueAfterConversion が ON なら、確定せずに、今の候補のまま固定して続きを未変換の文節にする。
            if (_converting) EndConversionForNewInput();
            DropToggleBoxUnlessContinued();
            _typedAfterReconvert = true;
            _text.Append(ch);
            return;
        }

        // 矢印 (英字だけのとき)・Tab・Delete などは確定してから通す (暗黙の確定)。
        Commit(implicitly: true);
        ReplayDown(e);
    }

    /// <summary>
    /// 確定後の F6 で開いた変換ボックスに続けて打った。直した語だけの変換ボックスではなくなるので控えは捨てるが、
    /// ContinueAfterConversion で文節を固定して続けたとき (_headCount > 0) は、確定のときに末尾の空白を戻し、日本語として学習するので残す (R43-4)。
    /// 空白は続けて打った文字の後ろ (確定する文字列の末尾) に付く。
    /// </summary>
    private void DropToggleBoxUnlessContinued()
    {
        if (_headCount == 0) _toggleBox = null;
    }

    /// <summary>変換ボックスを開く記号・数字 (フック側の MeltypeEngine.StartsComposition と合わせる)。</summary>
    internal static bool StartsWithSymbol(char c) => c is >= '!' and <= '~' && !char.IsAsciiLetter(c);

    /// <summary>変換ボックスが空のときの最初の打鍵。英字・句読点なら入力を始め、それ以外はそのまま通す。</summary>
    private void StartWith(KeyEvent e)
    {
        // かな入力: かなのキーならすべて入力を始める (英数状態でなければ)。
        if (_options.KanaInput() && !_options.DirectMode() && KanaOf(e) is { } key)
        {
            BeginComposition();
            _text.AppendKana(key.Raw, key.Kana);
            return;
        }
        var c = _host.CharFromKey(e, _swallowedShift.Count > 0);
        var letter = VirtualKeys.IsLetter(e.Vk) && c is { } l && char.IsAsciiLetter(l);
        if (letter && _options.DirectMode())
        {
            // 英数状態: ローマ字かどうか判定する (打鍵はすぐ送る)。大文字で始まる語は英語なのでそのまま通す。
            if (_options.ClassifyDirect is null || _swallowedShift.Count > 0 || char.IsAsciiLetterUpper(c!.Value))
            {
                Diagnostics.Log.Info($"英数状態: {Diagnostics.Log.Text(c.ToString()!)}は大文字 / Shift なので英語のまま");
                ReplayDown(e);
                _options.DirectDecided?.Invoke(false);
            }
            else Hold(e);
            return;
        }
        // 句読点・かぎかっこ・長音・中黒・数字でも入力を始める (、。「」ー・)。英数状態ではそのまま通す。
        if (letter || (c is { } symbol && StartsWithSymbol(symbol) && !_options.DirectMode()))
        {
            BeginComposition();
            _text.Append(c!.Value);
            return;
        }
        ReplayDown(e);
    }

    /// <summary>
    /// 新しい入力を始める。入力欄のキャレットの前後の確定済みの文字を読みに行き、
    /// 英語とも日本語とも読める語の判定と、変換の文脈に使う。読めるまでは自分が最後に確定した文字列で代用する。
    /// </summary>
    private void BeginComposition()
    {
        _clipboardCandidate = null;
        _text.KanaInput = _options.KanaInput();
        _text.LaughterAfterKana = _options.LaughterAfterKana();
        ResetPrediction();
        _precedingUnknown = false;
        _reconvertOriginal = null;
        _typedAfterReconvert = false;
        _reconvertRomaji = false;
        _firstSoundCommitted = false;
        _tabStartedConversion = false;
        _toggleBox = null;
        var id = ++_compositionId;
        // 自分が確定した直後は、アプリ側のテキストがまだ更新されていないかもしれないので自分の記録を信じる。
        var recentOwnCommit = Environment.TickCount64 - _lastCommitTime < OwnCommitTrustMs;
        _precedingText = _lastCommitEnglish is null ? null : _lastCommitText;
        _followingText = null;
        _text.PrecedingEnglish = _lastCommitEnglish;
        _atLineStart = _precedingText is { Length: > 0 } && EndsAtLineStart(_precedingText);
        UpdateLearningContext();
        _text.PrecedingEnglishSentence = _lastCommitEnglish == true && IsEnglishSentenceBeyondArguments(_lastCommitText);
        // 保護区間 (/tmp/foo) を始めてよいか: 自分の確定の末尾で決める (日本語を確定した直後の /fuka は守らない)。確定が無い・分からなければ語の頭
        _text.PrecedingTail = _precedingText;
        _text.FollowingEnglish = null;
        _host.RequestSurroundingText((before, after) =>
        {
            // 返ってくるまでに別の入力になっていたら使わない。
            if (id != _compositionId) return;
            if (!recentOwnCommit && before is not null)
            {
                _precedingText = before;
                // 読めた前の文字を正とする (要件 087)。英語でも日本語でもない (空・先頭・空白だけ) ときも、前に確定した英語の記憶を持ち越さない。
                _text.PrecedingEnglish = LanguageOf(before);
                _atLineStart = before.Length == 0 || EndsAtLineStart(before);
                UpdateLearningContext();
                _text.PrecedingEnglishSentence = IsEnglishSentenceBeyondArguments(before);
                _text.PrecedingTail = before;
            }
            _followingText = after;
            _text.FollowingEnglish = LanguageOfStart(after);
            UpdateView();
        });
    }

    // ---- 変換 (文節) ----

    /// <summary>変換中だけ意味を持つキー。処理したら true。</summary>
    private bool HandleConversionKey(int vk)
    {
        var shift = _swallowedShift.Count > 0;
        var clause = _clauses[_selectedClause];
        if (_reconvertRomaji)
        {
            // ローマ字の再変換: 読みに戻れないので、Esc / BackSpace は選んだままの文に戻してやめる。区切りは変えられない。
            if (vk is VirtualKeys.Escape or VirtualKeys.Back)
            {
                CancelRomajiReconversion();
                return true;
            }
            if (shift && vk is VirtualKeys.Left or VirtualKeys.Right) return true;
        }
        var typedSpace = ShowsTypedSpace; // 下の行で「候補を動かした」になる前の見え方
        // 数字・修飾キー以外の操作 (Space・↓・↑・PageUp/Down・← →) をしたら、候補を見て選んでいる: 以後は数字で選べる (TypeDigitsAfterConversion)。
        if (!VirtualKeys.IsDigit(vk) && !VirtualKeys.IsModifier(vk)) _candidatesMoved = true;
        switch (vk)
        {
            // 0 は候補の番号に無い (候補は 1 から)。電話番号・番号 (denwa wa 03-…) の先頭の 0 が消えないよう、
            // 候補では受けず、今の候補で確定して新しい入力にする (ほかのキーと同じ)。
            case 0x30 when !shift && !_reconvertRomaji:
                return false;
            // 設定が ON なら、変換した直後 (候補をまだ動かしていない) の数字は入力として打つ。候補を動かした後は、番号で選べる。
            // (選んだ文字の Shift+Space と、確定した直後の F6 の再変換では、読みを打っていないので、最初から番号で選べる。そのあとに読みを打ち足したら、ふつうの変換と同じ。要件 177)
            case var typed when VirtualKeys.IsDigit(typed) && !shift && !_candidatesMoved && !_reconvertRomaji && (_reconvertOriginal is null || _typedAfterReconvert) && _options.TypeDigitsAfterConversion():
                return false;
            // 変換するかなの無い引数 (cat x 2) のすぐ後の数字は、候補の番号ではなく次の引数。候補を動かした後は、番号で選べる (要件 139)
            case var next when VirtualKeys.IsDigit(next) && !_candidatesMoved && ContinuesWithSpace:
                return false;
            // 候補ウィンドウの番号どおりに選んで、そのまま確定する (範囲外の番号はキーだけ消費して何もしない)。
            // 縦の一覧は、見えている 1 行目から数える (一覧を動かすと番号が振り直されるため。要件 119)。格子は先頭から数える。
            case var digit when VirtualKeys.IsDigit(digit) && !shift:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                var n = digit - 0x30;
                var picked = (_gridCandidates ? 0 : _candidateListTop) + n - 1;
                if (n >= 1 && picked >= 0 && picked < clause.Candidates.Count)
                {
                    clause.Index = picked;
                    clause.Changed = true;
                    TakeLongerReading(clause);
                    Commit();
                }
                return true;
            // Delete (Mac では fn+delete): 選んでいる文節の「読み → 今の候補」を学習から忘れて、その文節の候補を引き直す (要件 031)。
            // 英語の文節 (打った英字の候補)・ローマ字の再変換 (読みに戻れない)・Shift つき (Shift+Delete) は、今までどおり (確定して Delete をアプリに渡す)。
            // Ctrl・Option・Command つきの Delete は、手前の修飾キーの処理 (確定して通す) で済み、ここには届かない (テストで確認)。
            // 押しっぱなしの自動繰り返しで続けて忘れないことは、Core がキーの繰り返しを知れないので Swift (InputController) が受け持つ。
            case 0x2E when !shift && !clause.IsEnglish && !_reconvertRomaji:
                ForgetSelectedConversion(clause);
                return true;
            // 候補ウィンドウの 1 ページ (9 個) 分ずつ進む／戻る。端では止まる。
            case VirtualKeys.Next:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                clause.Index = Math.Min(clause.Index + 9, clause.Candidates.Count - 1);
                clause.Changed = true;
                TakeLongerReading(clause);
                return true;
            case VirtualKeys.Prior:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                clause.Index = Math.Max(clause.Index - 9, 0);
                clause.Changed = true;
                TakeLongerReading(clause);
                return true;
            // 格子状の候補 (Tab で広げた 5 列) では矢印を格子の向きに動かす: ← → は 1 つ、↑ ↓ は 1 行。
            case VirtualKeys.Left or VirtualKeys.Right or VirtualKeys.Up or VirtualKeys.Down
                when _gridCandidates && !shift:
                MoveInGrid(vk);
                return true;
            // ATOK スタイル (TokMode): ← → は文節の区切り、Shift+← → は文節の移動、↓ は部分確定。
            case VirtualKeys.Left or VirtualKeys.Right when _options.TokMode():
                if (_reconvertRomaji) return true; // ローマ字の再変換は区切りを変えられない
                if (shift) MoveClauseBy(vk == VirtualKeys.Left ? -1 : +1);
                else Resize(vk == VirtualKeys.Left ? -1 : +1);
                return true;
            case VirtualKeys.Down when _options.TokMode() && !shift:
                if (typedSpace) CommitTypedSpace(); // file3 の file だけを確定しない (見えているのは「file3 」)
                else CommitThroughSelectedClause();
                return true;
            case VirtualKeys.Space:
            case VirtualKeys.Down:
                NextCandidate(+1);
                return true;
            case VirtualKeys.Up:
                NextCandidate(-1);
                return true;
            case VirtualKeys.Right when shift:
                Resize(+1);
                return true;
            case VirtualKeys.Left when shift:
                Resize(-1);
                return true;
            case VirtualKeys.Right:
            {
                var next = Math.Min(_selectedClause + 1, _clauses.Count - 1);
                if (next != _selectedClause)
                {
                    _selectedClause = next;
                    _clauseMoved = true;
                }
                return true;
            }
            case VirtualKeys.Left:
            {
                var prev = Math.Max(_selectedClause - 1, 0);
                if (prev != _selectedClause)
                {
                    _selectedClause = prev;
                    _clauseMoved = true;
                }
                return true;
            }
            case VirtualKeys.Return:
                if (typedSpace) CommitTypedSpace();
                else Commit();
                return true;
            case VirtualKeys.Tab when FindMisspelling() is { } typo:
                // もしかして: 書き間違いを直して変換し直す。
                _converting = false;
                FixMisspelling(typo);
                StartConversion();
                return true;
            // 窓を出していない間の Tab (ls file3 |) は、格子を開かず、確定してアプリに渡す (ファイル名の補完)
            case VirtualKeys.Tab when !typedSpace && (_tabStartedConversion || _options.TabGrid()):
                // Tab で始めた変換の中では、Tab が次の候補、Shift+Tab が前の候補 (issue #219)。Space で始めた変換の中の Tab は今までどおり (確定して Tab を渡す)。
                // 「Tab で候補を格子状に広げる」が ON のときは、Space で始めた変換でも Tab で確定せずに次の候補へ移り、
                // 格子状の候補ウィンドウを出す (本家 #1016)。
                if (_options.TabGrid()) _gridCandidates = true;
                NextCandidate(shift || _host.IsShiftDown() ? -1 : +1);
                return true;
            case VirtualKeys.Escape when _toggleBox is { } toggleBox && _headCount == 0:
                // 確定後の F6 で開いた変換ボックス: Esc 1 回で元の語を書き戻す
                CancelToggleBoxToOriginal(toggleBox);
                return true;
            case VirtualKeys.Back:
            case VirtualKeys.Escape:
                _tabStartedConversion = false;
                // 設定「変換中の BackSpace で選んだ文節を消す」(本家 #972): ← → で文節を選んでから BackSpace を押したら、
                // その文節を消して、消した位置から打ち直す。文節を選ばずに押したときは、今までどおり変換を取り消す
                // (Space を押した直後に間違えて BackSpace を押したときに、打った読みが消えないように)。
                if (vk == VirtualKeys.Back && _options.DeleteClauseOnBackspace() &&
                    _selectedClause > 0 && _clauses.Count > 1 && (_headCount == 0 || _clauseMoved))
                {
                    DeleteSelectedClause();
                    return true;
                }
                if (_headCount > 0)
                {
                    // 未変換の文節の変換だけを取り消す (Backspace)。Esc、または未変換の文節が無いときは、固定した文節も変換前の読みに戻す。
                    if (vk == VirtualKeys.Escape || _clauses.Count == _headCount) UnfixClauses();
                    else
                    {
                        _converting = false;
                        TrimToFixedClauses();
                    }
                    return true;
                }
                // 変換を取り消して、かなの入力に戻る。
                _converting = false;
                return true;
            default:
                return false;
        }
    }

    private (int Start, int End, Misspelling Misspelling)? FindMisspelling() =>
        _options.Misspellings is { } dictionary ? _text.FindMisspelling(dictionary) : null;

    private void FixMisspelling((int Start, int End, Misspelling Misspelling) typo)
    {
        Diagnostics.Log.Decision($"もしかして: {Diagnostics.Log.Text(typo.Misspelling.Wrong)}→{Diagnostics.Log.Text(typo.Misspelling.Right)}に直しました。");
        _text.ReplaceReading(typo.Start, typo.End, typo.Misspelling.Right);
    }

    /// <summary>「もしかして」の案内。変換ボックスの、打った文字のすぐ下に出す (書き間違いが無ければ null)。</summary>
    private string? MisspellingSuggestion() => FindMisspelling() is { } typo ? $"もしかして: {typo.Misspelling.Right}　<Tab>で修正" : null;

    /// <summary>
    /// Space の分岐で変換を始める (StartConversion に行く) 場面か。Tab で始めるときも同じ場面に限る (issue #219)。
    /// Space と同じ順で判定するため、英語かを見る前に打ち間違いを直す (Enter で確定するときと同じ直し)。
    /// </summary>
    private bool TabStartsConversion()
    {
        // 保護区間 (パス・オプション・変数。1-4a) を含む入力は Tab で変換を始めない (確定して Tab を渡す)。本家と同じ。保護区間の後ろに日本語が続く
        // ./build.shde も含む。final: true は、--no-edit が打ち終わったときだけ保護区間になるため (統合の査読 R64 必須 1)
        if (_text.Mode == DisplayMode.Auto && _text.Segments(final: true).Any(s => s.Protected)) return false;
        if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepLoneHyphen()) return false;
        if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepSymbolsOnly()) return false; // 記号だけ (要件 055)。Space と同じく変換を始めない
        _text.FixTypos();
        if (_text.IsLoneNArgument) return true; // コマンドの後ろの n。Space と同じく変換の形にする (要件 139)
        var commitsAlphanumeric = _text.IsAlphanumericAt(final: true) && !DigitsStartConversion();
        return !commitsAlphanumeric && !EndsWithEnglish(final: true) && !(_text.Mode == DisplayMode.Auto && _detector.IsEnglishAtWordEnd(_text.Raw, _options.Level()));
    }

    /// <summary>変換前に矢印キーを押したとき: 文節に区切って、← なら最後の文節、→ なら最初の文節を選ぶ。</summary>
    private void EnterClauseSelection(int vk)
    {
        StartConversion(selectingClause: vk is VirtualKeys.Left or VirtualKeys.Right);
        if (!_converting) return;
        var shift = _swallowedShift.Count > 0;
        var next = vk == VirtualKeys.Left ? _clauses.Count - 1 : _headCount;
        if (next != _selectedClause) _clauseMoved = true;
        _selectedClause = next;
        if (shift && vk is VirtualKeys.Left or VirtualKeys.Right) Resize(vk == VirtualKeys.Left ? -1 : +1);
        else if (vk == VirtualKeys.Up) NextCandidate(-1);
    }

    /// <summary>
    /// 設定「Esc で一段ずつ戻す」(本家 #676): 見えている内容を 漢字 → ひらがな → 打ったローマ字 の順に一段戻す。見た目が変わらない段は飛ばす。
    /// 戻せる段が無ければ false (今までどおり全部消す)。戻した語は日本語 / 英語の判定として覚えない (_escReverted)。
    /// 変換中の Esc は先に変換を取り消して読みに戻す (ここへは来ない)。再変換・確定後 F6 の変換ボックスは元の文字を書き戻す Esc があるので対象外。
    /// </summary>
    private bool StepBack()
    {
        if (_text.IsEmpty) return false;
        var before = CurrentDisplay(final: false);
        // 今のモードより先の段だけ (ひらがなの次はローマ字。カタカナなどはひらがなへ)
        DisplayMode[] steps = _text.Mode switch
        {
            DisplayMode.Hiragana => [DisplayMode.HalfWidthAlphanumeric],
            DisplayMode.HalfWidthAlphanumeric => [],
            // 英字のまま見えている入力 (hello) は、かな (へっぉ) に変えても「一段戻す」にならない。戻せる段は無い (そのまま全部消す)
            DisplayMode.Auto when _text.IsAlphanumeric => [],
            _ => [DisplayMode.Hiragana, DisplayMode.HalfWidthAlphanumeric],
        };
        foreach (var mode in steps)
        {
            SetMode(mode);
            _escReverted = true;
            if (CurrentDisplay(final: false) != before) return true;
        }
        return false;
    }

    // Esc で戻した入力は、日英の判定として覚えない (確定か取り消しで下ろす)
    private bool _escReverted;

    private void SetMode(DisplayMode mode)
    {
        // 固定した文節だけが残っている (未変換の文節が空の) ときは、表示モードを変える相手がいない。
        if (_headCount > 0 && _text.IsEmpty) return;
        _converting = false;
        TrimToFixedClauses();
        _text.Mode = mode;
    }

    /// <summary>
    /// 設定 AlphanumericKeyStartsAsTyped が ON のときの F9 / F10: 1 回目は見えている内容にかかわらず打ったままの英字にする。
    /// すでにその英字で見せているときに続けて押すと、すべて大文字 → 先頭だけ大文字 → 打ったまま と切り替える
    /// (見た目の変わらない段は飛ばす: AI → Ai)。F6〜F8 を挟むと 1 回目に戻る。
    /// </summary>
    private void SetAlphanumericMode(DisplayMode mode)
    {
        if (_headCount > 0 && _text.IsEmpty) return;
        var sameMode = !_converting && _text.Mode == mode;
        if (!sameMode)
        {
            SetMode(mode);
            return;
        }
        var before = CurrentDisplay(final: false);
        for (var i = 0; i < 3; i++)
        {
            _text.Case = (LetterCase)(((int)_text.Case + 1) % 3);
            if (CurrentDisplay(final: false) != before) return;
        }
    }

    /// <summary>通常の入力処理 (HandleKey の末尾) で未確定に文字を足すキーか。かな入力のかなキー、または空白・制御文字でない文字。</summary>
    private bool TypesCharacter(KeyEvent e) =>
        (_text.KanaInput && KanaOf(e) is not null) ||
        (_host.CharFromKey(e, _swallowedShift.Count > 0) is { } ch && !char.IsControl(ch) && ch != ' ');
}
