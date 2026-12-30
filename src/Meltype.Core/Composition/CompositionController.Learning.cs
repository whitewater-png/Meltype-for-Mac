// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 確定の学習: 日英・変換の履歴・変換エンジン・登録の提案と、確定直後の取り消し。
public sealed partial class CompositionController
{
    /// <summary>
    /// ユーザーが自分で英字 / かなに直して確定した語を覚える (api と打って F10 で英字にした → 次から api は英字)。
    /// 自動の判定と違う方を選んだときだけ。1 語の英字だけを対象にする。
    /// </summary>
    private void LearnLanguage()
    {
        if (_firstSoundCommitted || _escReverted) return;
        // ローマ字の再変換は、選んだ文をまるごと日本語にした (語を自分で直した) のではない。文の中の英単語を日本語と覚えない。
        // 変換後も続けて入力で文節を固定したあと (_headCount > 0) は、_text は続けて打った分だけなので、その語の F6 / F10 は今までどおり覚える
        if (_reconvertRomaji && _headCount == 0) return;
        if (_options.Languages is not { } memory) return;
        var raw = _text.Raw;
        var automatic = _text.Segments(final: true);
        // 学習の単位は、判定と同じ区間の語 (sushi)。打った英字まるごと (kyouhasushidesu) では、判定で引かれず効かない。
        // 語として覚えられるか (2 文字以上の英字だけ) は Remember が確かめる (入力に「、」や数字が混ざっても、英語の区間 sushi は覚える。R46-4)
        void RememberWord(string word, bool english) => RememberLanguage(word, english, explicitChoice: true);
        switch (_text.Mode)
        {
            case DisplayMode.HalfWidthAlphanumeric or DisplayMode.FullWidthAlphanumeric when !automatic.All(s => s.IsEnglish):
                // 日本語の区間が 1 つだけ (英語の区間なし) のときだけ。混ざっていると、どの語を英語にしたいか決められない
                if (automatic.Count == 1 && !IsKanaAfterEnglish(raw, _text.PrecedingTail)) RememberWord(raw, english: true);
                break;
            case DisplayMode.Hiragana or DisplayMode.Katakana or DisplayMode.HalfWidthKatakana when automatic.Any(s => s.IsEnglish):
                foreach (var segment in automatic.Where(s => s.IsEnglish)) RememberWord(segment.Raw, english: false);
                break;
            case DisplayMode.Auto when _text.LevelOverride is not null && automatic.All(s => s.IsEnglish):
                // 判定の強さが手動で、Tab で提案どおり英字にした。
                foreach (var segment in automatic) RememberWord(segment.Raw, english: true);
                break;
        }
    }

    /// <summary>選び直した文節を学習する (次に同じ読みを変換したとき最初の候補にする)。</summary>
    private void Learn()
    {
        if (_firstSoundCommitted) return;
        // 変換の候補から打ったままの英字 (api) を選んで確定したら、その語は次から英字にする (F10 と同じ)。
        foreach (var clause in _clauses.Where((c, at) => !IsClipboardChoice(c) && !c.IsEnglish && c.Changed && c.Raw is { } raw && c.Text == raw && !IsKanaAfterEnglish(raw, at > 0 ? _clauses[at - 1].Text : _precedingText)))
        {
            RememberLanguage(clause.Raw!, english: true, explicitChoice: false);
        }
        // 英語と判定した語で日本語の候補 (go → 語) を選んだら、その語は次から日本語にする (F6 と同じ)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && c.IsEnglish && IsJapaneseText(c.Text) && c.Reading.All(char.IsAsciiLetter)))
        {
            RememberLanguage(clause.Reading, english: false, explicitChoice: false);
        }
        // 英訳を選んだら、英訳の記録に (普通の変換の学習より弱く効く)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && c.Translations.Contains(c.Text)))
        {
            RememberTranslation(clause.Reading, clause.Text);
        }
        LearnConversion();
        RecordSuggestions(_clauses);
        TouchUsed(_clauses);
        // 学習を一時停止している間は、覚えないだけでなく、かなを選んで忘れる (下の Forget) もしない (要件 164)
        if (_options.History is not { } history || _options.LearningPaused()) return;
        var hold = HoldLearning;
        // 覚える読みの条件は ConversionHistory.IsLearnableReading (読み込みと同じ。1 文字のかな・英字は覚えない)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && c.Changed && ConversionHistory.IsLearnableReading(c.Reading)))
        {
            // 英字の後ろの数字 (file1 の 1) で選び直した字は、その場だけ。数字だけを変換したときの学習は、増やしも消しもしない (要件 141)
            if (clause.IsDigitsAfterEnglish) continue;
            // かな・カタカナのまま確定したのは、その場限りのことが多いので覚えない。
            // ただし候補を選び直して (Changed) かなにしたなら、その読みで前に覚えた語は忘れる (本家 #2213。
            // 覚えた語が最初の候補に出続け、かなを選んで確定しても直らなかった)。変換せず Enter で確定しただけ (Changed でない) では忘れない。
            // 半角カナは対象外 (覚えないだけ)。
            if (clause.Text == clause.Reading || clause.Text == CompositionText.ToKatakana(clause.Reading))
            {
                history.Forget(clause.Reading);
                continue;
            }
            // 打ったままの英字を選んだのは、上で英語として覚えた。
            if (IsTrailingCommaMarkChoice(clause)) continue;
            if (clause.Text == CompositionText.ToHalfWidthKatakana(clause.Reading) || clause.Text == clause.Raw) continue;
            // 英訳は上で英訳の記録に入れた (ここで覚えると次から 1 番目に出てしまう)。
            if (clause.Translations.Contains(clause.Text)) continue;
            // 計算の記号 (かける → ×)・日付と時刻 (いま → 17:22) も覚えない
            if (IsMathSymbolChoice(clause) || IsDateTimeChoice(clause) || IsNumberChoice(clause) || IsUnitChoice(clause) || IsSeasonalChoice(clause) || IsEmojiChoice(clause)) continue;
            if (hold && history.RememberUndoable(clause.Reading, clause.Text) is { } undo) _undoLearning.Add(() => history.Undo(undo));
            else history.Remember(clause.Reading, clause.Text);
            if (_options.WideConversionContext()) history.Teach(clause.Reading, LessonOf(clause));
        }
    }

    /// <summary>学習済みの語をそのまま確定したときも、回数と新しさを更新する (予測を使用頻度で並べるため。並びは変わらない)。</summary>
    private void TouchUsed(IEnumerable<Clause> clauses)
    {
        if (_options.History is not { } history || _options.LearningPaused()) return;
        foreach (var clause in clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && !c.Changed && c.Reading.Length >= 2))
        {
            history.Touch(clause.Reading, clause.Text);
        }
    }

    /// <summary>
    /// 選び直して確定した「読み → 語」を、ユーザー辞書への登録提案として数える。
    /// 数えるのは、候補を選び直した文節と、前に選び直して学習した語をそのまま確定した文節だけ
    /// (エンジンや文脈辞書が最初から出した語は、辞書に無くても困っていないので数えない)。
    /// 読みがかな以外の文節・英語の文節・ひらがなだけの語・登録済みの語などは Suggestions 側で除く。
    /// </summary>
    private void RecordSuggestions(IEnumerable<Clause> clauses)
    {
        if (_options.Suggestions is not { } suggestions || !_options.DictionarySuggest() || _options.LearningPaused()) return;
        var threshold = _options.DictionarySuggestThreshold();
        // 日付・時刻 (きょう → 金曜日) も数えない (学習しないのと同じ理由。登録すると、次から古い日付が出る)
        foreach (var clause in clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && c.Text != c.Raw && !IsTrailingCommaMarkChoice(c) && !IsDateTimeChoice(c) && !IsNumberChoice(c) && !IsUnitChoice(c) && !IsSeasonalChoice(c) && !IsEmojiChoice(c)))
        {
            // 学習済みの語を最初の候補としてそのまま確定した場合 (History はこの後の Remember で更新されるので、ここで先に見る)。
            if (clause.Changed || _options.History?.Get(clause.Reading) == clause.Text)
            {
                suggestions.Record(clause.Reading, clause.Text, threshold, _options.UserDictionary);
            }
        }
    }

    /// <summary>
    /// 変換エンジン (Mozc) にも、確定した文節を覚えさせる。英語の文節・打ったままの英字で区切った、日本語の文節のまとまりごとに。
    /// 変換エンジンとのやり取りで入力を待たせないよう、裏で行う。
    /// </summary>
    private void LearnConversion()
    {
        if (_converter is not ILearningConverter learner || _options.LearningPaused()) return;
        // 学習する文節の前の文脈。固定した文節があっても、その前 (キャレットの前) の文字列にする。
        var context = ContextOf(_precedingText);
        var run = new List<ConversionClause>();
        void Flush()
        {
            if (run.Count == 0) return;
            var clauses = run.ToList();
            run.Clear();
            // 確定直後の Ctrl+Z (要件 073) で捨てられるよう、設定が ON のときは次のキー・マウス・フォーカス移動まで投入を保留する
            if (HoldLearning)
            {
                _pendingEngine.Add((learner, context, clauses));
                return;
            }
            DispatchEngineLearning(learner, context, clauses);
        }
        foreach (var clause in _clauses)
        {
            if (IsClipboardChoice(clause) || clause.IsEnglish || clause.Text == clause.Raw || clause.Translations.Contains(clause.Text) || clause.Reading.Any(char.IsAsciiLetterOrDigit) || IsMathSymbolChoice(clause) || IsDateTimeChoice(clause) || IsNumberChoice(clause) || IsUnitChoice(clause) || IsSeasonalChoice(clause) || IsEmojiChoice(clause))
            {
                Flush();
                continue;
            }
            run.Add(new ConversionClause(clause.Reading, clause.Text));
        }
        Flush();
    }

    /// <summary>変換エンジンへの学習を裏で投入する (LearnConversion と FlushPendingLearning の共通部分)。</summary>
    private void DispatchEngineLearning(ILearningConverter learner, string? context, List<ConversionClause> clauses)
    {
        // 変換エンジンが学習すると同じかなの変換結果が変わりうるので、変換結果のキャッシュを捨てる
        // (Swift 側の azooKey の結果キャッシュも学習のたびに捨てている。合わせないと、学習した語が次の変換に出ない)。
        // 学習は裏で後から終わるので、今捨てるのに加え、終わったときにも世代を進めて、その間に入った学習前の結果も捨てる
        _conversionCache.Clear();
        _liveCache.Clear();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            // 裏のスレッドの例外はプロセスごと落とすので、学習の失敗はログに残すだけにする
            try { learner.Learn(context, clauses); }
            catch (Exception ex) { Diagnostics.Log.Warn($"変換エンジンの学習に失敗しました: {ex.Message}"); }
            finally { Interlocked.Increment(ref _learnGeneration); }
        });
    }

    // ---- 確定直後の Ctrl+Z (要件 073) ----

    /// <summary>
    /// 確定の学習を保留して、確定直後の Ctrl+Z で残さないようにできるか。設定 ToggleLastWordCtrlKeys が ON のときだけ
    /// (OFF の人には何も変えない: 変換エンジンへの学習も今までどおり確定のたびに投入する)。
    /// </summary>
    private bool HoldLearning => _options.ToggleLastWordCtrlKeys();

    /// <summary>取り消し用の動作 (確定した順)。履歴・日英・英訳を覚える前に戻す。次のキー押下などで捨てる (<see cref="FlushPendingLearning"/>)。</summary>
    private readonly List<Action> _undoLearning = [];

    /// <summary>投入を保留した変換エンジンへの学習 (確定した順)。</summary>
    private readonly List<(ILearningConverter Learner, string? Context, List<ConversionClause> Clauses)> _pendingEngine = [];

    /// <summary>日英の学習。保留中 (HoldLearning) は、あとで戻せる形で覚える。</summary>
    private void RememberLanguage(string word, bool english, bool explicitChoice)
    {
        if (_options.Languages is not { } memory || _options.LearningPaused()) return;
        // 設定は 1 回だけ読む (読む間に切り替わっても、覚え方と控えが食い違わないように)
        var hold = HoldLearning;
        if (!hold) memory.Remember(word, english, explicitChoice);
        else if (memory.RememberUndoable(word, english, explicitChoice) is { } undo) _undoLearning.Add(() => memory.Undo(undo));
    }

    private void RememberTranslation(string reading, string word)
    {
        if (_options.TranslationHistory is not { } history || _options.LearningPaused()) return;
        if (HoldLearning) _undoLearning.Add(history.RememberUndoable(reading, word));
        else history.Remember(reading, word);
    }

    /// <summary>
    /// 保留していた学習を確定済みにする: 変換エンジンへの学習を投入し、取り消し用の動作は捨てる。控えが無ければ何もしない。
    /// 呼ぶのは、キー押下 (修飾キーのみは除く。離しでは呼ばない: Enter の離しで確定直後の控えが消える)・マウス・フォーカス移動・
    /// 候補のクリックの入口だけ。**Commit / Learn の中では呼ばない** (今の確定の控えを自分で空にする)。
    /// </summary>
    public void FlushPendingLearning()
    {
        _undoLearning.Clear();
        if (_pendingEngine.Count == 0) return;
        var batches = _pendingEngine.ToList();
        _pendingEngine.Clear();
        foreach (var (learner, context, clauses) in batches) DispatchEngineLearning(learner, context, clauses);
    }

    /// <summary>
    /// 確定した直後 (3 秒以内・次のキーの前) の Ctrl+Z (設定 ToggleLastWordCtrlKeys が ON のときだけ。MeltypeSession が呼ぶ): その確定の語を入力欄から消し、
    /// 履歴・日英・英訳の学習を確定前に戻し、変換エンジンへの学習 (保留中) を捨てる。直したら true (キーは使う)。
    /// 次のどれかなら何もせず false で、学習は残り、キーはアプリに渡る: 変換中・直せる確定の記録が無い・取り消す学習が無い・3 秒を過ぎた・
    /// キャレットの前の文字が読めない (precedingText が null) か、確定した文字列と末尾が一致しない。
    /// 入力欄の文字を消す道は確定後の F10 / F6 (TryToggleLastWord) と同じ (消す文字と元の文字を添える。Swift が中身を確かめてから消す)。
    /// </summary>
    public bool TryUndoLastCommit(string? precedingText)
    {
        if (!_options.ToggleLastWordCtrlKeys() || IsComposing || _lastWord is not { } word) return false;
        if (_undoLearning.Count == 0 && _pendingEngine.Count == 0) return false;
        if (precedingText is null || Environment.TickCount64 - word.Time >= LastWordTrustMs) return false;
        var preceding = NoBreakToSpace(precedingText);
        var recorded = NoBreakToSpace(word.Text);
        if (recorded.Length == 0 || !preceding.EndsWith(recorded, StringComparison.Ordinal)) return false;
        var onScreen = precedingText[^word.Text.Length..];
        var beforeWord = preceding[..^recorded.Length];
        Diagnostics.Log.Decision("確定した直後の取り消し (Ctrl+Z) なので、その確定の学習を残しませんでした");
        _host.DeleteBackward(word.Text.Length, onScreen);
        for (var i = _undoLearning.Count - 1; i >= 0; i--) _undoLearning[i]();
        _undoLearning.Clear();
        _pendingEngine.Clear();
        ClearCorrectable();
        _lastWord = null;
        SetOwnContext(beforeWord.Length == 0 ? null : beforeWord, beforeWord.Length == 0 ? null : LanguageOf(beforeWord));
        return true;
    }
}
