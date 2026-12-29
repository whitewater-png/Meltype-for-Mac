// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;

namespace Meltype.Composition;

// 確定: 変換ボックスの中身を文字列にして入力する。
public sealed partial class CompositionController
{
    // ---- 確定 ----

    /// <summary>暗黙の確定 (フォーカス移動・クリック・英数キー・Ctrl ショートカット): 文字は確定するが、F6 の変換ボックスの学習はしない。</summary>
    private void CommitIfAny()
    {
        if (!_text.IsEmpty || _headCount > 0) Commit(implicitly: true);
    }

    /// <param name="implicitly">暗黙の確定か。F6 で開いた変換ボックスは、Enter・Space など自分で確定したときだけ日本語として学習する (R43-3)。</param>
    /// <summary>Enter キーでの確定の最中か (設定 EnterCommitsAsShown が、Enter 以外の確定には効かないように)。</summary>
    private bool _committingByEnter;

    private void Commit(string suffix = "", bool fixEnglish = false, bool implicitly = false)
    {
        if (implicitly && ContinuesWithSpace)
        {
            CommitPlainArgument(_spaceBeforeNext!);
            return;
        }
        var converting = _converting && _clauses.Count > 0;
        // 変換後も続けて入力: 固定した文節 + 未変換の文節 (変換していなければ、表示のまま)。
        var fixedOnly = !converting && _headCount > 0;
        if (fixedOnly) TrimToFixedClauses();
        // 変換中でなければ、確定する文字列の元になったライブ変換の文節を集める (回数の記録用)。
        // 固定した文節があるときは、その後ろの未変換の文節 (CurrentDisplay) の分だけ (固定した文節は下の Learn で数えるので、二重に数えない)
        List<Clause>? liveClauses = null;
        string text;
        if (converting) text = string.Concat(_clauses.Select(c => c.Text)) + SuffixText;
        else
        {
            _liveClauseSink = [];
            string shown;
            try { shown = CurrentDisplay(final: true); }
            finally { liveClauses = _liveClauseSink; _liveClauseSink = null; }
            text = fixedOnly ? FixedText + shown + SuffixText : shown;
        }
        // 確定するのが、集めた文節 (ライブ変換の結果) のままか (語末の n をかなのまま確定する・文の終わりの to を英語にするときは違う)
        var liveResult = true;
        // 設定「Enter は見えているとおりに確定」: かな + 語末の n (かんたn) は、確定でライブ変換が漢字にせず、見えていたかなに n を ん にしただけで確定する (本家 #677)
        if (_committingByEnter && !converting && !fixedOnly && suffix.Length == 0 && !fixEnglish && _options.EnterCommitsAsShown() && _text.Mode == DisplayMode.Auto && _text.Pending == "n" &&
            CurrentDisplay(final: false) is { Length: > 1 } shownText && shownText[^1] == 'n' && shownText[^2] is >= '\u3041' and <= '\u3096')
        {
            text = shownText[..^1] + "ん";
            liveResult = false;
        }
        if (fixEnglish && !converting && _text.Mode == DisplayMode.Auto) text = FixEnglishTypo(text);
        var english = converting ? _clauses.All(c => c.IsEnglish) : _text.IsAlphanumericAt(final: true);
        // 確定後の F10 / F6 の対象: 英語の区間・日本語の区間があるか (確定 1 回分まるごと)
        var hasEnglish = english || (converting ? _clauses.Any(c => c.IsEnglish) : _text.Mode == DisplayMode.Auto && _text.Segments(final: true).Any(s => s.IsEnglish));
        var hasJapanese = !english && (converting ? _clauses.Any(c => !c.IsEnglish) : _text.Mode != DisplayMode.Auto || _text.Segments(final: true).Any(s => !s.IsEnglish));
        // 打ち直しの後ろに残した文節 (本家 #972) も、確定後の F6 / F10 の対象に含める。
        if (_retypeSuffix is { } retypeSuffix)
        {
            if (retypeSuffix.Any(s => s.IsEnglish)) hasEnglish = true;
            if (retypeSuffix.Any(s => !s.IsEnglish)) hasJapanese = true;
            if (retypeSuffix.Any(s => !s.IsEnglish)) english = false;
        }
        // 利用者がはっきり決めた確定 (候補を選び直した・F6〜F10 で表示を変えた・Tab で手動の提案を受けた) は、後ろの語を見て自動で確定し直さない
        // (sushi を F10 で英字にして確定したのに、次の「です」で「すし」に書き戻されていた)
        var chosen = ChosenByUser(converting || fixedOnly);
        var raws = SegmentRaws(converting);
        // 確定後の F6 で開いた変換ボックス (読みは打った英字から作ったかな。Raw は変換ボックスの中身ではなく、元の英字を使う)。
        // 続けて打って文節を固定していても (ContinueAfterConversion)、控えがあれば末尾の空白を戻す
        var toggle = _toggleBox;
        // ローマ字の再変換は、打ち直した文ではないので学習しない (日本語にした文を読みとして覚えない)
        if (converting && !_reconvertRomaji) Learn();
        else
        {
            // 固定した文節にローマ字の再変換の文が入っていても学習しない (要件 028)
            if (fixedOnly && !_reconvertRomaji) Learn();
            if (toggle is null) LearnLanguage();
        }
        // 日英の学習は、ここで 1 回だけ (Learn・LearnLanguage は、打った英字が無い変換ボックスでは日英を書かないので、二重にならない。R41-6)
        // 暗黙の確定 (フォーカス移動・クリックなど) は、文字は確定するが学習しない
        // 学習の単位は、判定と同じ区間の語 (sushi)。確定 1 回分まるごとの打った英字 (kyouhasushidesu) では、判定で引かれず効かない
        // 1 音確定 (Shift+↓) をしたあとの残りでは学習しない (LearnLanguage と同じ。R46 任意 1)
        if (toggle is not null && !implicitly && !_firstSoundCommitted)
        {
            foreach (var word in toggle.Previous.Raws.English) RememberLanguage(word, english: false, explicitChoice: true);
        }
        // 文の終わりの to (Where to): 前が英単語なら英語のまま (W12-1 a)。変換中・Space で始めた変換・固定した文節・F6 の変換ボックスは対象外
        if (!converting && !fixedOnly && !implicitly && !chosen && toggle is null && suffix.Length == 0 && !english && !_spaceStartedConversion && _text.Mode == DisplayMode.Auto && PreferEnglishAtSentenceEnd(_text.Raw))
        {
            text = _text.Raw;
            english = true;
            hasEnglish = true;
            hasJapanese = false;
            raws = new SegmentRawSet([_text.Raw], [], JapaneseWord: false);
            liveResult = false;
        }
        // ライブ変換の表示のまま (Space で変換せずに) Enter で確定したときは、確定した文節のうち学習済みの語を、予測用の回数と登録提案の回数に数える
        // (Space → Enter と同じ)。語末の n が ん になってライブ変換される (表示 こうえn → 確定 講演) 場合や、Enter の打ち間違いの直しで
        // 確定の形が表示と変わる場合も、確定した語を数える (数えるのは学習済みの語だけなので、見ずに通した誤変換を強めない)。
        // 設定「変換後も続けて入力」で固定した文節の後ろに続けて打った分も同じ (固定した文節は上の Learn で数えた)。
        // azooKey の学習と選び直しの記録はしない (見ずに通した誤変換を 1 回で強めないため)。
        // 暗黙の確定・Shift+Enter・英語で終わる Space・ライブ変換の結果を確定しない場合 (かなのまま・英語)・ローマ字の再変換・1 音確定の残り・F6 の変換ボックスでは数えない。
        if (liveResult && liveClauses is { Count: > 0 } && _committingByEnter && !implicitly && !_reconvertRomaji && !_firstSoundCommitted && toggle is null && suffix.Length == 0 && !fixEnglish)
        {
            RecordSuggestions(liveClauses);
            TouchUsed(liveClauses);
        }
        CommitText(text + (suffix.Length > 0 ? suffix : toggle?.Tail ?? ""), english, toggle?.Raw ?? _text.TypedRaw, chosen, hasEnglish, hasJapanese, toggle is null ? raws : ToggleRaws(toggle));
    }

    /// <summary>
    /// 利用者がはっきり決めた確定か (候補を選び直した・F6〜F10 で表示を変えた・Tab で手動の提案を受けた)。決めた確定は、後ろの語を見て自動で確定し直さない。
    /// clausesInUse = 文節が確定の中身になっているか (変換中・固定した文節あり)。
    /// </summary>
    private bool ChosenByUser(bool clausesInUse) =>
        (clausesInUse && _clauses.Any(c => c.Changed)) || _text.Mode != DisplayMode.Auto || _text.LevelOverride is not null;

    /// <summary>
    /// 確定後の F6 → Enter の確定の、区間ごとの打った英字。直す前の確定の区間が 1 つで、それが打った英字まるごと (sushi) のときだけ、続く F10 で覚えられる
    /// (kyouhasushidesu のように、まるごとが 1 区間でないものを英語として覚えない)。
    /// </summary>
    private static SegmentRawSet ToggleRaws(ToggleBox toggle)
    {
        var previous = toggle.Previous.Raws;
        var single = previous.English.Concat(previous.Japanese).ToList();
        return single.Count == 1 && string.Equals(single[0], toggle.Raw, StringComparison.OrdinalIgnoreCase)
            ? new SegmentRawSet([], [toggle.Raw], JapaneseWord: true)
            : new SegmentRawSet([], [], JapaneseWord: false);
    }

    /// <summary>
    /// 確定する文字列の、英語だった区間・日本語だった区間それぞれの打った英字 (確定後の F6 / F10 の学習の単位)。
    /// 変換中は文節から (英語の文節 = その英字、続く日本語の文節 = 文節ごとの英字をつないだもの)、そうでなければ表示モードに応じて区間から (区間ごとに 1 つ)。
    /// </summary>
    private SegmentRawSet SegmentRaws(bool converting)
    {
        List<string> english = [];
        List<string> japanese = [];
        if (converting)
        {
            var run = new StringBuilder();
            var runKnown = true;
            var japaneseClauses = 0;
            void Flush()
            {
                if (run.Length > 0 && runKnown) japanese.Add(run.ToString());
                run.Clear();
                runKnown = true;
            }
            foreach (var clause in _clauses)
            {
                if (clause.IsEnglish)
                {
                    Flush();
                    english.Add(clause.Reading);
                }
                else
                {
                    japaneseClauses++;
                    if (clause.Raw is { } raw) run.Append(raw);
                    else runKnown = false;
                }
            }
            Flush();
            // 変換して確定したなら、日本語の文節が 1 つのときだけ 1 語 (今日は|寒い は 2 文節なので 1 語ではない)
            return new SegmentRawSet(english, japanese, JapaneseWord: japaneseClauses == 1 && japanese.Count == 1);
        }
        if (_text.Mode != DisplayMode.Auto)
        {
            // F6〜F10 で表示を決めた: 確定した文字は全体が 1 つの言語。ただし学習の単位は、入力中の F10 / F6 の学習 (LearnLanguage) とそろえて自動の区間から作る
            // (確定後のトグルで、打った英字まるごと kyouhasushidesu を覚えない。R46-3)
            var automatic = _text.Segments(final: true);
            if (_text.IsAlphanumericAt(final: true))
            {
                // 英字にした: 確定後の F6 で日本語として覚え直すのは、自動でも英語だった区間と、入力中の F10 で英語として覚えた日本語 1 区間 (TryToggleLastWord の英字にする側と同じ形)
                english.AddRange(automatic.Where(s => s.IsEnglish).Select(s => s.Raw));
                if (automatic.Count == 1 && !automatic[0].IsEnglish) english.Add(automatic[0].Raw);
                return new SegmentRawSet(english, japanese, JapaneseWord: false);
            }
            // かな・カタカナにした: 自動の区間が 1 つだったときだけ 1 語 (英語と日本語が混ざっていたら、確定後の F10 で文まるごとを英語として覚えない)
            japanese.Add(_text.Raw);
            return new SegmentRawSet(english, japanese, JapaneseWord: automatic.Count == 1);
        }
        else
        {
            foreach (var segment in _text.Segments(final: true)) (segment.IsEnglish ? english : japanese).Add(segment.Raw);
        }
        // 変換しない確定 (ライブ変換・かな) は文節が分からない。日本語の区間が 1 つなら 1 語として扱う
        // (nihongo → F10 は覚えたい。kyouhasamui のような文まるごとも覚えるが、同じ文をそのまま打たない限り効かないだけで害は小さい。KNOWN_LIMITS)
        return new SegmentRawSet(english, japanese, JapaneseWord: japanese.Count == 1);
    }

    /// <summary>
    /// 1 音確定 (Shift+↓): 先頭の 1 音 (英字は 1 文字) だけを、見えている形で確定する。残りは入力のまま続ける。
    /// 1 音だけでは語にならないので、変換・英語/日本語の学習はせず、前の確定の確定し直しの対象にもしない。
    /// </summary>
    private void CommitFirstSound()
    {
        if (_text.TakeFirst() is not { } first)
        {
            // 入力途中の子音だけ (語末の n など) が残っているなら、それを確定する (n → ん)。
            Commit();
            return;
        }
        // 一部を確定したので、再変換の Esc で元の文字を書き戻さない (確定した分と二重になる)。
        _reconvertOriginal = null;
        // 最後の 1 音なら入力を終える (表示は閉じる)。
        if (_text.IsEmpty) CommitText("", first.English);
        // 残りは語の途中から始まるので、このあとの確定で英字 / かなの選び方 (F6〜F10) や変換を学習しない (kanpai の npai を英字として覚えない)。
        else _firstSoundCommitted = true;
        var text = first.Text;
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, null);
        ClearCorrectable();
        // 前の確定の、確定後の F10 / F6 の記録も消す (入力欄の末尾が変わった。部分確定 CommitPart と同じ。R46-2)
        _lastWord = null;
        _typedSpaceCommitted = false;
        _lastCommitEnglish = first.English;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        // 残りの入力の文脈 (変換・英語の判定) は、確定した 1 音の後ろとして続ける。
        _precedingText = (_precedingText ?? "") + text;
        _text.PrecedingEnglish = first.English;
        _text.PrecedingTail = _precedingText;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>
    /// 英単語で終わる文字列の最後の語が、よくある打ち間違い (teh、recieve) なら正しい綴りにする (Space で確定するとき)。
    /// </summary>
    private string FixEnglishTypo(string text)
    {
        // 注意: 今の Mac 版のスペルチェッカーには打ち間違いの自動修正が無いので、守った区間 (保護区間 /tmp/teh) は直らない。
        // 自動修正を足すと /tmp/teh も /tmp/the に直してしまうので、そのときは保護区間を除くこと。
        if (!_options.CorrectTypos()) return text;
        var start = text.Length;
        while (start > 0 && char.IsAsciiLetter(text[start - 1])) start--;
        if (start == text.Length || _detector.EnglishAutoCorrection(text[start..]) is not { } right) return text;
        Diagnostics.Log.Decision($"英語の打ち間違いを直しました: {Diagnostics.Log.Text(text[start..])}→{Diagnostics.Log.Text(right)}");
        return text[..start] + right;
    }

    /// <summary>Chrome・Safari の入力欄は行末の空白を U+00A0 で持つことがあるので、比べる前に半角空白に揃える。</summary>
    private static string NoBreakToSpace(string text) => text.Replace('\u00A0', ' ');

    /// <summary>確定して入力する。英語だったか日本語だったか・確定した文字列を、次の入力の文脈として覚えておく。</summary>
    private void CommitText(string text, bool english, string raw = "", bool chosen = false, bool hasEnglish = false, bool hasJapanese = false, SegmentRawSet? raws = null, bool plainArgument = false)
    {
        _escReverted = false;
        _typedSpaceCommitted = false;
        var spaceIntended = _spaceStartedConversion;
        _spaceStartedConversion = false;
        _tabStartedConversion = false;
        // 固定した文節を含む確定は、語の単位の判定 (英語とも日本語とも読める語の確定し直し) の対象にしない。
        var hadFixed = _headCount > 0;
        // 確定後の F6 で開いた変換ボックスの確定は、手で直した語。自動の確定し直しの対象にも、確定し直しの元にもしない (R41-2)。
        var fromToggle = _toggleBox is not null;
        // 1 音確定 (Shift+↓) のあとの残りの確定は語の途中から始まる (kanpai の npai)。確定後の F10 / F6 の対象にしない (npai を英語として覚えない)
        var afterFirstSound = _firstSoundCommitted;
        // 再変換 (選択 + Shift+Space) で入れ替えた文字は、打った英字ではないので、確定後の F10 / F6 の対象にしない。
        var reconverted = (_reconvertOriginal is not null && !fromToggle) || _reconvertRomaji;
        _toggleBox = null;
        // 誤変換の報告を調べられるように、打った英字・読み・文節の区切りもログに残す (ログはファイルに書く設定のときだけ保存される)。
        if (!_text.IsEmpty)
        {
            var clauses = _clauses.Count > 0 ? "　文節 " + string.Join(" | ", _clauses.Select(c => $"{c.Reading}→{c.Text}")) : "";
            if (Diagnostics.Log.RecordText) Diagnostics.Log.Info($"確定の内訳: 打った英字「{_text.Raw}」　読み「{_text.AllKana(final: true)}」{clauses}");
        }
        // コード系アプリで一覧の判定により英字にした確定 (open → open) は、確定し直しの対象にしない (次の「資料」で おぺん に書き戻されない)
        var commandName = _text.IsCommandName;
        _text.Clear();
        _reconvertOriginal = null;
        _reconvertRomaji = false;
        _firstSoundCommitted = false;
        _converting = false;
        _clauses = [];
        _headCount = 0;
        _fixedUnits = [];
        // 守り: 打ち直しの後ろに残した文節は、呼ぶ側が text に足している (Commit() と Space の英語の経路)。足し忘れると黙って消えるので、ログに残す (Q18)。
        if (_retypeSuffix is not null && SuffixText is { Length: > 0 } droppedSuffix && !text.Contains(droppedSuffix, StringComparison.Ordinal))
            Diagnostics.Log.Warn($"打ち直しの後ろの文節「{droppedSuffix}」が確定に含まれていません (確定「{text}」)。");
        _retypeSuffix = null;
        _clipboardCandidate = null;
        ResetPrediction();
        if (text.Length == 0) return;
        // 保護区間を含む確定も、設定どおり空白を入れる (./build.sh を。本家は末尾が保護区間のときは入れないが、Mac 版は設定どおり。パスそのものは崩れない)
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, _followingText);
        var jpText = text;
        var pendingRevert = _pairedRevert;
        _pairedRevert = null;
        (string English, string Japanese)? newRevert = null;
        if (!hadFixed && !fromToggle && !english && !chosen && !afterFirstSound && TryPairToWithInfinitive(raw, spaceIntended, ref text))
        {
            newRevert = ("to " + text, "と" + jpText);
            english = true;
            hasEnglish = true;
            hasJapanese = false;
            raws = new SegmentRawSet([raw], [], JapaneseWord: false);
        }
        else if (!hadFixed && !fromToggle && TryRevertPairedInfinitive(raw, english, pendingRevert)) { /* 戻した。この語はふつうに日本語で確定する */ }
        else if (!hadFixed && !fromToggle) CorrectPreviousCommit(raw, english && !plainArgument, text);
        // 英語とも日本語とも読める語を、文脈を決めずに (選び直さずに) 確定したときだけ、後で確定し直せるようにしておく。
        // 英単語のすぐ後ろの でも・まで は、くっつけて打ったことで日本語と決まっている (Zoom の後の でも を、次の Google に合わせて demo に戻さない。要件 147)。
        if (!hadFixed && !fromToggle && !chosen && !afterFirstSound && !commandName && _detector.IsAmbiguousWord(raw) && (english || !IsKanaAfterEnglish(raw, _precedingText)))
        {
            // 前の語の後に Space で区切って続けたときだけつなげる (それ以外は新しい並び)。
            if (_correctable.Count > 0 && !_correctable[^1].SpaceIntended) ClearCorrectable();
            // 英字のままにする語かは、ここで決める。次の語を確定するときに調べると、設定「学習を前の文脈ごとに分ける」では、覚えた語の答えが変わっている (要件 135)。
            _correctable.Add(new CommitRecord(text, raw, english, spaceIntended, KeepEnglish: english && StaysEnglishBeforeJapanese(raw)));
            if (_correctable.Count > MaxCorrectable) _correctable.RemoveAt(0);
        }
        else ClearCorrectable();
        _pairedRevert = newRevert;
        _lastCommitEnglish = english;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        // 確定後の F10 / F6 で直せる直前の 1 語 (打った英字が分かる確定だけ。固定した文節を含む・再変換の確定は記録しない)。
        // 区間ごとの打った英字が渡されない確定 (全部が英語・全部が日本語) は、確定 1 回分の打った英字が 1 区間
        raws ??= new SegmentRawSet(hasEnglish && !hasJapanese ? [raw] : [], hasJapanese && !hasEnglish ? [raw] : [], JapaneseWord: hasJapanese && !hasEnglish);
        _lastWord = !hadFixed && !reconverted && !afterFirstSound && raw.Any(char.IsAsciiLetter) && (hasEnglish || hasJapanese) ? new LastWord(text, raw, hasEnglish, hasJapanese, _lastCommitTime, raws) : null;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>
    /// 日本語 (かな・漢字) と英単語の間に半角スペースを入れる (今日はGitHubにpush → 今日は GitHub に push)。
    /// 英字を 1 つ以上含む英数字の並び (iPhone15、C++) を英単語とみなす。数字だけ (3時) と記号 (、。「」) の隣には入れない。々・〆・〇 は漢字と同じに扱う。
    /// 確定する文字列の端は、入力欄のキャレットの前後の文字 (before・after) との間も見る。
    /// </summary>
    internal static string AddSpacesAroundEnglish(string text, string? before, string? after)
    {
        // 々 (U+3005)・〆 (U+3006)・〇 (U+3007) は漢字と同じに扱う (日々GitHub → 日々 GitHub)。同じ区画の記号 (、。「」〃) は入れない
        static bool IsJapanese(char c) => c is (>= '\u3005' and <= '\u3007') or (>= '\u3040' and <= '\u30FF') or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or (>= '\uF900' and <= '\uFAFF');
        static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '+' or '#' or '.' or '\'' or '@';
        var previous = string.IsNullOrEmpty(before) ? '\0' : before[^1];
        var next = string.IsNullOrEmpty(after) ? '\0' : after[0];
        var builder = new StringBuilder(text.Length + 8);
        // 前に確定した英単語のすぐ後ろに日本語を続けるとき (GitHub|に)
        if (IsJapanese(text[0]) && char.IsAsciiLetter(previous)) builder.Append(' ');
        var i = 0;
        while (i < text.Length)
        {
            if (!IsWordChar(text[i]))
            {
                builder.Append(text[i++]);
                continue;
            }
            var end = i;
            while (end < text.Length && IsWordChar(text[end])) end++;
            // 語の端の記号 (. ' -) は語に含めない (Hello. の . の後ろに日本語が続いても、. の前に入れない)
            var start = i;
            var stop = end;
            while (stop > start && text[stop - 1] is '.' or '\'' or '-' or '@' or '_') stop--;
            var word = text[start..stop];
            var left = start > 0 ? text[start - 1] : previous;
            var right = stop < text.Length ? text[stop] : next;
            var isWord = word.Any(char.IsAsciiLetter);
            if (isWord && IsJapanese(left) && (builder.Length == 0 || builder[^1] != ' ')) builder.Append(' ');
            builder.Append(word);
            if (isWord && IsJapanese(right)) builder.Append(' ');
            builder.Append(text, stop, end - stop);
            i = end;
        }
        // 確定した日本語のすぐ後ろが英単語のとき (キャレットの後ろの文字)
        if (IsJapanese(text[^1]) && char.IsAsciiLetter(next)) builder.Append(' ');
        return builder.ToString();
    }

    /// <summary>変換ボックスの最後が英語の区間か (Space を空白として扱うか)。</summary>
    private bool EndsWithEnglish(bool final = false) =>
        _text.Mode == DisplayMode.Auto && _text.Segments(final) is { Count: > 0 } segments && segments[^1].IsEnglish;
}
