// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Composition;

// 確定した直後の語の打ち直し (F6 / F10) と、その取り消し。
public sealed partial class CompositionController
{
    /// <summary>
    /// 確定後の F10 / F6 (<see cref="TryToggleLastWord"/>) で直せる、直前に確定した 1 回分。表示した文字・打った英字・英語の区間があるか・日本語の区間があるか・確定した時刻。
    /// 単位は語ではなく「確定 1 回分」まるごと (変換中の F10 / F6 と同じ): 「きょうはsushiです」は英語も日本語も含むので、F6 でも F10 でも直せる (R43-1)。
    /// 自動の確定し直し用の <see cref="_correctable"/> とは別に持つ: そちらに全部の確定を入れると、曖昧でない語まで自動で書き換わる (R41-1)。
    /// </summary>
    /// <remarks>
    /// Raws = 英語だった区間・日本語だった区間それぞれの打った英字。
    /// 判定は区間の語 (sushi) で学習を引くので、学習も確定 1 回分まるごとの Raw (kyouhasushidesu) ではなく、この区間の語単位で行う。
    /// </remarks>
    private sealed record LastWord(string Text, string Raw, bool HasEnglish, bool HasJapanese, long Time, SegmentRawSet Raws);

    /// <summary>
    /// 確定の区間ごとの打った英字。JapaneseWord = 日本語の区間が 1 語と言えるか (F10 で英語として覚えてよいか)。
    /// 変換して確定したなら日本語の文節が 1 つ、変換しない確定なら日本語の区間が 1 つ。
    /// </summary>
    private sealed record SegmentRawSet(IReadOnlyList<string> English, IReadOnlyList<string> Japanese, bool JapaneseWord);

    private LastWord? _lastWord;

    /// <summary>
    /// 直前の 1 回分を直せる時間 (ミリ秒)。目で確かめて F 段へ手を伸ばすまでに 1〜2.5 秒かかるので、自分の確定を信じる時間 (<see cref="OwnCommitTrustMs"/> = 1.5 秒) とは分けて 3 秒にした (R43-2)。
    /// 主な安全装置は、末尾一致と、Swift が書き換え前に中身を確かめること。時間は、マウス押下が届かないアプリで、キャレットが動いたのに記録が残り続けないための保険。
    /// 実機で 3〜5 秒の間で決める (押したときの経過ミリ秒を診断ログに出す)。
    /// </summary>
    private const long LastWordTrustMs = 3000;

    /// <summary>
    /// F6 で英字からかなに直して開いた変換ボックスの元。Raw = 打った英字、Lead / Tail = 記録した文字の前後の空白 (直さずに残す)、
    /// Body = 入力欄から消した文字 (Esc で書き戻す)、Previous = 直す前の記録 (Esc で戻す)。
    /// Enter で確定するときに Raw を日本語として学習する (Esc では学習しない)。
    /// </summary>
    private sealed record ToggleBox(string Raw, string Lead, string Tail, string Body, LastWord Previous);

    private ToggleBox? _toggleBox;

    /// <summary>
    /// 直前のトグルを取り消す (<see cref="CancelToggle"/>) ための控え。Swift が入力欄の書き換えを確かめられず飛ばしたとき、
    /// 変換ボックス・記録・学習を直前に戻す (R41-3)。
    /// </summary>
    private sealed record ToggleUndo(LastWord Previous, List<CommitRecord> Correctable, string? OwnText, bool? OwnEnglish, long OwnTime, bool OpenedBox, LanguageMemory.RememberUndo? Learning);

    private ToggleUndo? _toggleUndo;
    private string? _toggleNotice;

    /// <summary>キャレットが動いたかもしれないとき (Meltype を通らなかったキー・クリック)。直前の語は確定し直さない。</summary>
    public void ForgetLastCommit()
    {
        FlushPendingLearning();
        ClearCorrectable();
        _lastWord = null;
    }

    /// <summary>
    /// 確定した直後の語を、1 キーで英字 (F10) / かな (F6) に直す。変換ボックスが無く、記録があり、キャレットの前 (precedingText) の末尾が
    /// 記録と一致したときだけ直して true (R41-4)。そうでなければ何もせず false で、キーはアプリに渡す (読めないホストでは飲み込まない)。
    /// 記録は選択に頼らない: 選択を返さないホスト (ターミナル・Google ドキュメント) でも、確定し直しと同じ「消す前に中身を確かめる」形で直せる。
    /// 英字にする: 入力欄の語を打った英字に置き換えて確定し、英字として学習する (2 回ルールはそのまま。1 回目で効かなければ <see cref="TakeToggleNotice"/>)。
    /// かなにする: 入力欄の語を消し、打った英字を読みにした変換ボックスを開く。Enter で確定したときに日本語として学習し、Esc なら元の語を書き戻す。
    /// 記録の前後の空白 (確定の Space・英単語の前後の空白の設定) は直さずに残す。
    /// </summary>
    public bool TryToggleLastWord(bool toEnglish, string? precedingText) => TryToggleLastWord(toEnglish, precedingText, dropTail: false);

    /// <summary>
    /// 英語で確定して空白を入れた直後の 2 回目の Space (設定 DoubleSpaceToJapanese)。F6 と同じく直前の語だけを消して読みの変換ボックスを開くが、
    /// 確定の空白も一緒に取り、Enter で確定しても空白は戻さない (Esc なら語も空白も書き戻す)。
    /// 直前の確定が英語だけで、空白で終わり、空白を含まない 1 語のときだけ効く。そうでなければ何もせず false (Space はそのまま空白になる)。
    /// </summary>
    public bool TryDoubleSpaceToJapanese(string? precedingText)
    {
        if (!_options.DoubleSpaceToJapanese() || IsComposing) return false;
        if (_lastWord is not { HasEnglish: true, HasJapanese: false } word) return false;
        var trimmed = word.Text.TrimEnd(' ');
        if (trimmed.Length == 0 || trimmed.Length == word.Text.Length || trimmed.Any(char.IsWhiteSpace) || word.Raw.Any(char.IsWhiteSpace)) return false;
        return TryToggleLastWord(toEnglish: false, precedingText, dropTail: true);
    }

    /// <summary>preceding の末尾が recorded と、ASCII の英字の大文字小文字を除いて同じか (長さは同じ・他の文字は完全一致)。ß など ASCII 以外の変換は同じとみなさない。</summary>
    private static bool SameWordIgnoringAsciiCase(string preceding, string recorded)
    {
        if (preceding.Length < recorded.Length) return false;
        var offset = preceding.Length - recorded.Length;
        for (var i = 0; i < recorded.Length; i++)
        {
            char a = preceding[offset + i], b = recorded[i];
            if (a == b) continue;
            if (!(char.IsAsciiLetter(a) && char.IsAsciiLetter(b) && char.ToLowerInvariant(a) == char.ToLowerInvariant(b))) return false;
        }
        return true;
    }

    private bool TryToggleLastWord(bool toEnglish, string? precedingText, bool dropTail)
    {
        _toggleUndo = null;
        _toggleNotice = null;
        if (IsComposing || _lastWord is not { } word) return false;
        var elapsed = Environment.TickCount64 - word.Time;
        // 有効時間を実機で決めるための記録 (3〜5 秒の間で決める)
        Diagnostics.Log.Info($"確定後の {(toEnglish ? "F10" : "F6")}: 確定から {elapsed} ミリ秒");
        if (elapsed >= LastWordTrustMs)
        {
            _lastWord = null;
            return false;
        }
        // 確定 1 回分まるごとが対象: F10 は日本語の区間があるとき、F6 は英語の区間があるときだけ効かせる
        if (!(toEnglish ? word.HasJapanese : word.HasEnglish) || precedingText is null) return false;
        var preceding = NoBreakToSpace(precedingText);
        var recorded = NoBreakToSpace(word.Text);
        // 画面の語。アプリが語頭などを大文字にした (TextEdit の自動大文字化: can→Can) ときは記録と大文字小文字だけが違う。
        // 2 回目の Space の読み直しでだけ、ASCII の英字の大文字小文字の違いに限って同じ語とみなす (消すのは画面にある文字列、読みは記録の raw=小文字側)
        var exact = preceding.EndsWith(recorded, StringComparison.Ordinal);
        var caseOnly = !exact && dropTail && SameWordIgnoringAsciiCase(preceding, recorded);
        var onScreen = caseOnly ? precedingText[^word.Text.Length..] : word.Text;
        if (caseOnly)
            Diagnostics.Log.Decision($"画面の語 {Diagnostics.Log.Text(onScreen)} は記録と大文字小文字だけが違うので、同じ語として読み直します");
        if (!exact && !caseOnly)
        {
            Diagnostics.Log.Decision("キャレットの前の文字が記録と違うので、確定後の F10 / F6 は効かせません");
            _lastWord = null;
            return false;
        }
        var lead = recorded.Length - recorded.TrimStart(' ').Length;
        var tailLength = recorded.Length - recorded.TrimEnd(' ').Length;
        if (lead + tailLength >= recorded.Length) return false;
        var body = onScreen[lead..];
        var tail = word.Text[^tailLength..];
        var beforeBody = preceding[..^body.Length];
        var previousCorrectable = _correctable.ToList();
        var ownText = _lastCommitText;
        var ownEnglish = _lastCommitEnglish;
        var ownTime = _lastCommitTime;

        if (toEnglish)
        {
            var replacement = word.Raw + tail;
            if (replacement == body) return false;
            // 学習するのは、確定が日本語の区間 1 つだけのとき。英語と日本語が混ざった確定 (きょうはsushiです) は、どの語を覚えるか決められない (文全体を英字にするのは稀) ので学習しない
            // 変換して確定したなら日本語の文節が 1 つのときだけ (今日は|寒い のような文は覚えない)。変換しない確定は日本語の区間が 1 つなら覚える
            var learnable = !_options.LearningPaused() && word.Raws is { English.Count: 0, Japanese.Count: 1, JapaneseWord: true } && !IsKanaAfterEnglish(word.Raws.Japanese[0], preceding[..^recorded.Length]);
            var learning = learnable ? _options.Languages?.RememberUndoable(word.Raws.Japanese[0], english: true, explicitChoice: true) : null;
            // 2 回ルール: よく使う日本語 (sushi・kyouha) は、はっきり英字にしても 1 回目は効かない。そのことを 1 回だけ知らせる (学習したときだけ)
            if (learning is not null && _options.Languages!.Get(word.Raws.Japanese[0].ToLowerInvariant()) != true) _toggleNotice = "もう一度英字にすると覚えます";
            Diagnostics.Log.Decision($"確定した直後の語を英字にしました: {Diagnostics.Log.Text(body)}→{Diagnostics.Log.Text(replacement)}");
            _host.DeleteBackward(body.Length, body);
            _host.CommitText(replacement);
            // 手で直した語を、自動の確定し直しが元に戻さない (R41-2)
            ClearCorrectable();
            // 次の F6 で日本語として覚え直すのは、元の英語の区間の語と、今 F10 で英語として覚えた語
            _lastWord = new LastWord(replacement, word.Raw, HasEnglish: true, HasJapanese: false, Environment.TickCount64,
                new SegmentRawSet(learnable ? [.. word.Raws.English, word.Raws.Japanese[0]] : word.Raws.English, [], JapaneseWord: false));
            SetOwnContext(beforeBody + replacement, english: true);
            Committed?.Invoke(replacement);
            _toggleUndo = new ToggleUndo(word, previousCorrectable, ownText, ownEnglish, ownTime, OpenedBox: false, learning);
            return true;
        }

        var kana = _detector.Romaji.ConvertForDisplay(word.Raw.ToLowerInvariant(), final: true);
        // かなに読めない語 (数字・記号・綴りがローマ字として成り立たない語) は直せないので、キーをそのまま通す
        if (kana.Length == 0 || kana.Any(char.IsAsciiLetter) || !kana.Any(c => c is >= 'ぁ' and <= 'ゖ')) return false;
        BeginComposition();
        // 変換の文脈は、消す語の前。BeginComposition は今の入力欄の文字 (消す語を含む) と、自分が最後に確定した語 (英語) を文脈にするので、直す
        _precedingText = beforeBody;
        _text.PrecedingEnglish = LanguageOf(beforeBody);
        _text.PrecedingEnglishSentence = IsEnglishSentence(beforeBody);
        _text.PrecedingTail = beforeBody;
        _reconvertOriginal = body;
        _text.SetKana(kana);
        StartConversion();
        if (!_converting)
        {
            _text.Clear();
            _reconvertOriginal = null;
            return false;
        }
        Diagnostics.Log.Decision($"確定した直後の語をかなにして変換を始めました: {Diagnostics.Log.Text(body)}→{Diagnostics.Log.Text(kana)}");
        _host.DeleteBackward(body.Length, body);
        _toggleBox = new ToggleBox(word.Raw, word.Text[..lead], dropTail ? "" : tail, body, word);
        _lastWord = null;
        ClearCorrectable();
        SetOwnContext(beforeBody, LanguageOf(beforeBody));
        _toggleUndo = new ToggleUndo(word, previousCorrectable, ownText, ownEnglish, ownTime, OpenedBox: true, Learning: null);
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// 直前の確定後の F10 / F6 を、なかったことにする。Swift が入力欄の書き換えを確かめられず飛ばしたときに呼ぶ (変換ボックスも出さない)。
    /// 変換ボックス・記録・学習・自分の確定の記録を、トグルの前に戻す (R41-3)。直前にトグルしていなければ何もしない。
    /// </summary>
    public void CancelToggle()
    {
        if (_toggleUndo is not { } undo) return;
        _toggleUndo = null;
        _toggleNotice = null;
        if (undo.OpenedBox)
        {
            _text.Clear();
            _converting = false;
            _clauses = [];
            _selectedClause = 0;
            _headCount = 0;
            _fixedUnits = [];
            _retypeSuffix = null;
            _reconvertOriginal = null;
            _toggleBox = null;
            ResetPrediction();
        }
        if (undo.Learning is not null) _options.Languages?.Undo(undo.Learning);
        ClearCorrectable();
        _correctable.AddRange(undo.Correctable);
        _lastCommitText = undo.OwnText;
        _lastCommitEnglish = undo.OwnEnglish;
        _lastCommitTime = undo.OwnTime;
        // 確かめられないアプリでもう一度押しても、また飛ばして取り消すだけなので、記録は捨てる (R43-7)
        _lastWord = null;
        Diagnostics.Log.Decision("入力欄の書き換えを確かめられなかったので、確定後の F10 / F6 を取り消しました");
    }

    /// <summary>直前のトグルを取り消すための控えを捨てる (次のキーを処理するとき。取消は書き換えの直後にだけ呼ぶ)。</summary>
    internal void DiscardToggleUndo() => _toggleUndo = null;

    /// <summary>トグルで 1 回目の学習が効かなかったときの案内 (1 回だけ。無ければ null)。</summary>
    public string? TakeToggleNotice()
    {
        var notice = _toggleNotice;
        _toggleNotice = null;
        return notice;
    }

    /// <summary>自分が最後に確定した文字の記録 (次の入力の文脈。アプリの読みが遅れても使う) を、書き換えた入力欄に合わせる。</summary>
    private void SetOwnContext(string? preceding, bool? english)
    {
        _lastCommitText = preceding is null ? null : preceding.Length > 20 ? preceding[^20..] : preceding;
        _lastCommitEnglish = english;
        _lastCommitTime = Environment.TickCount64;
    }

    /// <summary>F6 で開いた変換ボックスで F10: 打った英字どおりに戻す (往復)。学習はしない (F6 は Enter のときに学習するので、戻す学習が無い)。</summary>
    private void RevertToggleBox()
    {
        var box = _toggleBox!;
        _toggleBox = null;
        _text.Clear();
        _converting = false;
        _clauses = [];
        _selectedClause = 0;
        _reconvertOriginal = null;
        ResetPrediction();
        var restored = box.Raw + box.Tail;
        _host.CommitText(restored);
        _lastWord = new LastWord(restored, box.Raw, HasEnglish: true, HasJapanese: false, Environment.TickCount64, new SegmentRawSet(box.Previous.Raws.English, [], JapaneseWord: false));
        SetOwnContext((_precedingText ?? "") + restored, english: true);
        Committed?.Invoke(restored);
    }

    /// <summary>
    /// 再変換した変換ボックスを取り消した (変換前の Esc、F6 の箱で読みを消し切った BackSpace): 置き換えた元の文字を書き戻す (消えないように)。
    /// 確定後の F6 で開いた変換ボックスなら、直す前の記録も戻す (学習はまだしていない)。学習・文脈の記録はしない。
    /// </summary>
    private void RestoreReconvertedOriginal()
    {
        if (_reconvertOriginal is not { } original) return;
        _reconvertOriginal = null;
        _host.CommitText(original);
        if (_toggleBox is { } box) RestoreToggleBox(box);
    }

    /// <summary>F6 で開いた変換ボックスを Esc で取り消した: 消した語を書き戻し、記録も元に戻す。</summary>
    private void RestoreToggleBox(ToggleBox box)
    {
        _toggleBox = null;
        // Space 2 回の読み直し (語 + 空白を取った) を Esc で戻したあと、続けて Space を押したら普通の空白にする
        // (戻したのに、また読み直しが始まってしまうのを避ける。査読の指摘)。
        _lastWord = _options.DoubleSpaceToJapanese() && box.Body.EndsWith(' ')
            ? null
            : box.Previous with { Time = Environment.TickCount64 };
        SetOwnContext((_precedingText ?? "") + box.Body, box.Previous.HasEnglish && !box.Previous.HasJapanese);
    }

    /// <summary>F6 で開いた変換ボックスを、変換中のまま Esc 1 回で取り消す: 元の語を書き戻して閉じる (ローマ字の再変換と同じ。R43-8)。</summary>
    private void CancelToggleBoxToOriginal(ToggleBox box)
    {
        _text.Clear();
        _converting = false;
        _clauses = [];
        _selectedClause = 0;
        ResetPrediction();
        if (_reconvertOriginal is { } original)
        {
            _reconvertOriginal = null;
            _host.CommitText(original);
        }
        RestoreToggleBox(box);
    }

    /// <summary>
    /// 変換中でない Enter・Tab をアプリに渡した。アプリの入力欄には改行・タブが入るので、自分の確定の記録 (直後の 1.5 秒は入力欄より優先して使う) にも入れる。
    /// 入れないと、2 行目の文頭の語が直前の行の最後の文字につながって見え (Hi therePlease)、英文と読めない (実機のトレースで見つかった)。
    /// Space (Shift+Space も。選択が無ければアプリに空白が入る) も同じ: 日本語を確定してから Space で空白を入れ、/tmp/foo を打つとき、空白の後を語の頭と読めず、パスを守れない (査読 R57 必須 A)。
    /// 空白つきの引数を Enter で確定した直後 (<see cref="CommitTypedSpace"/>) に行が変わったら、次の行は英語の後ろとみない (要件 145)。
    /// </summary>
    public void NoteBreakKeyPassedToApp(int vk, bool shift = false)
    {
        // 間に Enter・Tab・Space・BackSpace が入ったら、「to do 」の取り消しはもう使わない (キャレット前の文字が変わるので、ユーザーが打った文字を消してしまう)
        _pairedRevert = null;
        if (_lastCommitText is null)
        {
            ResetContext();
            return;
        }
        // BackSpace で、記録の最後の改行・タブ・空白が消える (I want ⏎⌫to go)。本文を消したときは前の確定の記録を捨て、
        // アプリの入力欄を読む (空の入力欄で macOS の attributedSubstring が nil を返しても、消した前の語を持ち越さない。要件 090)。
        if (vk == VirtualKeys.Back)
        {
            // 確定済みの文字が 1 字消えるので、確定し直しの記録 (キャレット前の文字との照合に使う) はもう合わない
            ClearCorrectable();
            if (_lastCommitText.EndsWith('\n') || _lastCommitText.EndsWith('\t') || _lastCommitText.EndsWith(' ')) _lastCommitText = _lastCommitText[..^1];
            else ResetContext();
            return;
        }
        // Shift+Tab はタブが入るとは限らないので足さず、直前の文脈も維持する (既存仕様)。
        if (vk == VirtualKeys.Tab && shift) return;
        var added = vk == VirtualKeys.Return ? "\n" : vk == VirtualKeys.Tab ? "\t" : vk == VirtualKeys.Space ? " " : null;
        if (added is null)
        {
            ResetContext();
            return;
        }
        var joined = _lastCommitText + added;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        if (vk == VirtualKeys.Return && _typedSpaceCommitted) _lastCommitEnglish = false;
    }

    /// <summary>
    /// 修飾キーつきの Enter (Option+Enter の改行・Cmd+Enter の送信など) をアプリに渡した。改行が入るとは限らないので、記録には足さず、文脈も変えない。
    /// 空白つきの引数を Enter で確定した直後 (<see cref="CommitTypedSpace"/>) だけは、行が変わったものとして、英語の後ろとみない。
    /// </summary>
    public void NoteModifiedReturnPassedToApp()
    {
        if (_typedSpaceCommitted) _lastCommitEnglish = false;
    }
}
