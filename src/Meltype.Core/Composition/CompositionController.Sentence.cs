// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 空白つきの引数の状態と確定 (要件 139) と、前の文の見分け: 英文の途中か、前後の文字が英語か日本語か。
public sealed partial class CompositionController
{
    // ---- 変換するかなの無い引数 (要件 139) ----

    /// <summary>Space で始めた変換が、変換するかなの無い引数 (x・file2) のものなら、その文字 (<see cref="CompositionText.PlainArgument"/>)。違えば null。変換中だけ意味を持つ (次の変換・再変換を始めるときに消す)。</summary>
    private string? _spaceBeforeNext;

    /// <summary>
    /// 次の文字・数字・Tab・貼り付けなどで続けたら (暗黙の確定)、打った空白を入れて確定する場面か。
    /// Space を押した時点では確定しない (確定すると、次の Enter がアプリに届き、ターミナルでは実行、チャットでは送信になる)。
    /// 候補を選び直した後と、前に選んだ候補・略入力の候補が 1 番目に出て、見えているのが打ったままの文字でないときは、今までどおり空白を入れない。
    /// </summary>
    private bool ContinuesWithSpace =>
        _converting && _spaceBeforeNext is { } argument && !_clauses.Any(c => c.Changed) && string.Concat(_clauses.Select(c => c.Text)) == argument;

    /// <summary>
    /// 引数の後の Space を、候補の窓を開かずに、空白つきの未確定の文字 (x ) で見せている間か (要件 145)。窓が開くと、確定しないと続けられないように見えた。
    /// Enter は見えているとおりに確定する (<see cref="CommitTypedSpace"/>)。もう 1 回の Space・矢印などで候補を動かしたら、ふつうの変換の見え方 (候補の窓) にする。
    /// </summary>
    private bool ShowsTypedSpace => ContinuesWithSpace && !_candidatesMoved;

    /// <summary>
    /// 直前の確定が、空白つきの引数を見せている間の Enter (Shift+Enter・ATOK スタイルの ↓ も) だったか (<see cref="CommitTypedSpace"/>)。次の確定と、文脈を捨てるとき (<see cref="ResetContext"/>) に消す。
    /// 続けて打って確定した引数・Tab で補完した引数には付けない (付けると、次の行の who -a が うぉーあ に崩れる)。
    /// </summary>
    private bool _typedSpaceCommitted;

    /// <summary>
    /// 空白つきの引数 (x ) を見せている間の Enter: 続けて打ったときと同じに、空白も入れて確定する (同じ行の続きの読み方も同じになる)。
    /// 行が変わったら英語の後ろとみない (<see cref="NoteBreakKeyPassedToApp"/>)。次の行の「あれ」が are のまま残らないように (要件 139 の minimum 6)。
    /// </summary>
    private void CommitTypedSpace()
    {
        CommitPlainArgument(_spaceBeforeNext!);
        _lastWord = null; // 空白はもう打った分なので、次の Space はただの空白 (設定「Space 2 回で日本語に」で n が ん にならない)
        _typedSpaceCommitted = true;
    }

    /// <summary>
    /// この入力欄で、空白つきで確定した引数の綴り (x・v2・gpg)。英単語とは限らないので、後ろの語を英語に寄せず、英文の語にも数えない。メモリの中だけで、保存しない。
    /// </summary>
    private readonly HashSet<string> _plainArguments = new(StringComparer.Ordinal);

    private const int MaxPlainArguments = 200;

    private void CommitPlainArgument(string argument)
    {
        Diagnostics.Log.Decision($"変換するかなが無いので、引数の区切りとみて空白を入れました: {Diagnostics.Log.Text(argument)}");
        CommitText(argument + " ", english: true, argument, hasEnglish: true, plainArgument: true);
        if (_plainArguments.Count >= MaxPlainArguments) _plainArguments.Clear();
        _plainArguments.Add(argument);
        // 自分の記録では、前の行の語とつながることがある (Terminal.app は Enter を IME に渡さないので、log⏎ の後の x は logx)。その綴りも覚える
        _plainArguments.Add(WordsOfLastLine(_lastCommitText!)[^1]);
    }

    /// <summary>最後の行 (改行の後ろ) を空白で区切った語。</summary>
    private static string[] WordsOfLastLine(string text, StringSplitOptions options = StringSplitOptions.RemoveEmptyEntries) => text[(text.LastIndexOfAny(['\n', '\r']) + 1)..].Split(' ', options);

    /// <summary>
    /// 前の文字が、空白つきで確定した引数 (API v2 |) で終わるか。後ろに記号だけ・数字だけの語 (API v2 - |・kill s 5) があってもよい。
    /// 空白で終わらなくてもよい: Terminal.app では、記号や数字で終わる行の次の行も、自分の記録ではすぐ後ろに見える。
    /// </summary>
    private bool EndsWithPlainArgument(string? text)
    {
        if (_plainArguments.Count == 0 || text is null) return false;
        return WordsOfLastLine(text).LastOrDefault(word => _plainArguments.Contains(word) || !word.All(c => c is > ' ' and <= '~' && !char.IsAsciiLetter(c))) is { } last &&
            _plainArguments.Contains(last);
    }

    /// <summary>
    /// 英文の途中か (<see cref="IsEnglishSentence"/>)。空白つきで確定した引数は、後ろの語とつないで数える (x Slack は 1 語なので、後ろの to を と と読む)。
    /// 引数の後ろの空白が消えていたときと同じ数え方にして、後ろの語の読み方を変えない (要件 139)。
    /// </summary>
    private bool IsEnglishSentenceBeyondArguments(string? text)
    {
        if (_plainArguments.Count == 0 || text is null) return IsEnglishSentence(text);
        var words = WordsOfLastLine(text, StringSplitOptions.None);
        return IsEnglishSentence(string.Concat(words.Select((word, i) => i == words.Length - 1 || _plainArguments.Contains(word) ? word : word + " ")));
    }

    /// <summary>前の文字が行頭か (改行で終わる。その後ろが空白だけでもよい)。</summary>
    private static bool EndsAtLineStart(string before)
    {
        var i = before.LastIndexOfAny(['\n', '\r']);
        return i >= 0 && before.AsSpan(i + 1).Trim().IsEmpty;
    }

    /// <summary>
    /// 数字だけ (1、12) の Space を変換にするか。前が英文なら確定して空白 (I have 2 cats)。
    /// ただし行頭・文書の先頭は英文の続きではないので変換する (要件 087。前の行が英語で終わっていても)。
    /// </summary>
    private bool DigitsStartConversion() =>
        _text.Mode == DisplayMode.Auto && _text.IsNumeric && _text.Raw.All(char.IsAsciiDigit) && (_text.PrecedingEnglish != true || _atLineStart);

    /// <summary>
    /// 英文の途中か: 最後の行の日本語の文字より後ろが、空白で区切った英単語 2 語以上で、空白で終わる ("I want ", "Thanks, see ")。
    /// 日本語の文の中の英単語 ("今日は GitHub ") は 1 語なので当たらない。
    /// </summary>
    /// <summary>1 語でも英文の始まりとみなす、行の始めのあいさつ・感動詞。</summary>
    private static readonly HashSet<string> SentenceOpeners = ["hey", "hi", "hello", "oh", "wow", "yeah", "yes", "well", "so", "hmm", "ah", "ooh", "oops", "thanks", "sorry", "please", "dear", "yay", "whoa", "nope", "yep"];

    /// <summary>日本語の後ろでも英文の始まりとみなす感動詞 (日本語のローマ字としては使わない綴りのもの)。</summary>
    private static readonly HashSet<string> Interjections = ["oh", "wow", "yeah", "ooh", "oops", "whoa", "woah", "yay", "hmm", "hey"];

    internal static bool IsEnglishSentence(string? text)
    {
        if (string.IsNullOrEmpty(text) || text[^1] != ' ') return false;
        var start = text.Length;
        while (start > 0 && text[start - 1] < 0x80 && text[start - 1] is not ('\n' or '\r')) start--;
        var words = text[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // 行の始めのあいさつ・感動詞 (hey・hi・oh …) なら 1 語でも英文の始まり ("hey " の後の yo)。
        // ほかの 1 語 (GitHub no repo の GitHub) は、日本語の文の中の英単語のことが多いので 2 語以上
        var lineStart = start == 0 || text[start - 1] is '\n' or '\r';
        if (lineStart && words is [var first] && SentenceOpeners.Contains(first.TrimEnd(',', '!', '.').ToLowerInvariant())) return true;
        // 感動詞 (oh・wow・yeah …) は日本語の後ろでも英文の始まり (爆弾にはなれない oh + no! の no を の にしない)
        // 語の頭の半角の ! 1 つ (!Oh no。要件 086) は、全角の ！ だったときと同じく語に数えない
        if (words is [var interjection] && Interjections.Contains((interjection is ['!', .. var rest] ? rest : interjection).TrimEnd(',', '!', '.').ToLowerInvariant())) return true;
        // 行の始めの、' で縮めた英語 (I'll・We're・don't) も 1 語で英文の始まり ("I'll " の後の go)。ローマ字には ' が入らない
        if (lineStart && words is [var contraction] && System.Text.RegularExpressions.Regex.IsMatch(contraction, @"^[A-Za-z]+['’][A-Za-z]{1,2}$")) return true;
        return words.Length >= 2 && words.All(w => w.Any(char.IsAsciiLetter) && w.All(c => char.IsAsciiLetterOrDigit(c) || c is ',' or '.' or '\'' or '-' or '!' or '?' or ':' or ';'));
    }

    /// <summary>確定済みの文字列の最後の (空白以外の) 文字が英数字なら英語、かな・漢字・全角記号なら日本語。</summary>
    internal static bool? LanguageOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            if (Classify(text[i]) is { } english) return english;
            if (text[i] >= 0x80 && !char.IsWhiteSpace(text[i]) && text[i] != '　') return null;
        }
        return null;
    }

    /// <summary>キャレットの後ろの文字列の最初の (空白以外の) 文字で判断する。</summary>
    internal static bool? LanguageOfStart(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var c in text)
        {
            if (c is '\r' or '\n') return null; // 次の行は別の文
            if (Classify(c) is { } english) return english;
            if (c >= 0x80 && !char.IsWhiteSpace(c) && c != '　') return null;
        }
        return null;
    }

    /// <summary>
    /// 英数字なら英語 (true)、かな・漢字・全角文字・日本語の文で使う記号 (○ ※ ★ 「」 など U+2000 以降) なら日本語 (false)、
    /// 空白や英文の記号なら判断しない (null)。
    /// </summary>
    private static bool? Classify(char c)
    {
        if (char.IsAsciiLetterOrDigit(c)) return true;
        if (c >= '\u2000' && !char.IsWhiteSpace(c) && c != '\u3000') return false;
        return null;
    }
}
