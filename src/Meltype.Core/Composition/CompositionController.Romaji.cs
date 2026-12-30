// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;

namespace Meltype.Composition;

// 確定済みの文字の再変換 (読みから・ローマ字のまま入った文から)。
public sealed partial class CompositionController
{
    /// <summary>
    /// 確定済みの文字列の読み (ひらがな) から変換ボックスを開き、そのまま変換を始める (再変換)。
    /// 入力中のときや、変換できなかったときは何もせず false。開いたら関所も閉じ、続くキーを変換中として扱う。
    /// </summary>
    internal bool ReconvertKana(string kana, string original)
    {
        if (kana.Length == 0 || IsComposing) return false;
        // 選んだことでキャレットは動いている。直前の語は、あとの F10 / F6 の対象にしない (ReconvertRomaji と同じ)
        _lastWord = null;
        BeginComposition();
        _precedingUnknown = true;
        _reconvertOriginal = original;
        _text.SetKana(kana);
        StartConversion();
        if (!_converting)
        {
            _text.Clear();
            _reconvertOriginal = null;
            return false;
        }
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// ローマ字のまま入った文か (英字を含み、半角の英数字・記号・空白だけ)。
    /// 本家 #332 (CompositionController.IsRomajiText) を取り込んだ。途中に改行・タブ・全角の文字を含むものは、今までの再変換に任せる。
    /// 選択の前後の空白・改行・タブは、<see cref="TrimLineEdges"/> で先に切り離してから渡す (ReconvertRomaji がやる)。
    /// </summary>
    internal static bool IsRomajiText(string text) =>
        text.Any(char.IsAsciiLetter) && text.All(c => c is >= ' ' and <= '~') && text.Trim().Length > 0;

    /// <summary>
    /// 選択の前後に付いた空白・改行 (\n・\r\n)・タブを切り離す: (前, 本体, 後)。段落を 3 回クリックすると末尾に改行が付き、Windows 系の文書は \r\n、表計算のセルはタブが付く。
    /// 本体の途中の改行・タブは切り離さない (複数行・複数セルの選択は <see cref="IsRomajiText"/> が偽にして、今までどおり候補を出さない)。
    /// 空白と改行・タブ以外 (全角空白・垂直タブ・U+2029 など) は切り離さない: 確信が持てない文字は、今までの判定に任せる。
    /// </summary>
    internal static (string Lead, string Core, string Trail) TrimLineEdges(string text)
    {
        static bool IsEdge(char c) => c is ' ' or '\n' or '\r' or '\t';
        var start = 0;
        while (start < text.Length && IsEdge(text[start])) start++;
        var end = text.Length;
        while (end > start && IsEdge(text[end - 1])) end--;
        return (text[..start], text[start..end], text[end..]);
    }

    /// <summary>
    /// ローマ字のまま入った文 (Meltype が止まっていた・英数のまま打った) を、読みに戻さず Meltype の判定で日本語にして、変換中の候補として見せる (Mac の選択 + Shift+Space)。
    /// 候補は 日本語にした文 → 選んだままの文。Enter で選んだ文字と置き換え、Esc / BackSpace で選んだままに戻す。
    /// 日本語だと言える所が無い (英文・URL・パス・コード。<see cref="IsRomajiEvidence"/>・<see cref="IsParticleAfterEnglish"/>・<see cref="RomajiMinShare"/>) ときは、何もせず false (今までの再変換に任せる)。
    /// 学習はしない (打ち直した文ではないため)。
    /// 本家 #332 の移植 (候補の出し方は本家と同じ。変換は ConvertJapanese にして、ユーザー辞書・学習した変換を使う。本家は日本語だと言える所の判定をしない = 英文の to・on・so も日本語にする)。
    /// </summary>
    internal bool ReconvertRomaji(string text)
    {
        // 前後の改行・タブ (と空白) は本体から切り離して判定・変換し、候補と置き換えにそのまま付け直す (Enter は選んだ範囲全体を置き換えるので、改行を落とさない)
        var (lead, core, trail) = TrimLineEdges(text);
        if (IsComposing || !IsRomajiText(core)) return false;
        var parts = SplitRomajiText(core, out var hasEvidence, out var hasParticle);
        if (!(hasParticle || (hasEvidence && EnoughJapanese(parts))))
        {
            Diagnostics.Log.Info("再変換: 選んだ文字に、日本語にする所がありませんでした。");
            return false;
        }
        // 選んだことでキャレットは動いている。直前に確定した語を、あとで確定し直さない (確定し直すと、選んだ文字ではなく手前の文字を消す)
        ClearCorrectable();
        _lastWord = null;
        BeginComposition();
        // 選んだ文字の前後の空白・改行・タブは、置き換えても残す
        var converted = lead
            // 再変換は、選んだ文字の後ろの文字を右文脈にしない (要件 051 の範囲外。今までどおり)
            + JoinRomajiParts(parts, (kana, afterEnglish) => DigitHyphens(string.Concat(MarkAfterEnglish(WithoutRightContext(true, () => ConvertJapaneseCore(kana, fullCandidates: false)), afterEnglish).Select(c => c.Text))))
            + trail;
        if (converted.Trim().Length == 0 || converted == text)
        {
            _text.Clear();
            return false;
        }
        _reconvertOriginal = text;
        _reconvertRomaji = true;
        _spaceBeforeNext = null;
        _tabStartedConversion = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        foreach (var c in converted) _text.AppendKana(c, c);
        _text.Mode = DisplayMode.Hiragana;
        // 候補を開くだけなので、Expanded にして変換エンジンの追加候補 (読み = 日本語にした文) を引かない
        _clauses = [new Clause(converted, false, [converted, text]) { Expanded = true }];
        _selectedClause = 0;
        _converting = true;
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// 数字のすぐ後ろの長音 ー を、打った - に戻す (10-ji → 10-時、03-1234-5678desu → 03-1234-5678です、3-4nin → 3-4人)。
    /// 長音はかなの母音の後ろにしか意味が無いので、数字の後ろの ー は区切りの - を打ったもの。変換エンジンには今までどおり ー で渡し (読みと変換結果を変えない)、結果だけ直す。
    /// 全角の数字の後ろは全角の －。かなの後ろの長音 (ko-hi-2hai のこーひー) は変えない。
    /// </summary>
    internal static string DigitHyphens(string text)
    {
        if (!text.Contains('ー')) return text;
        var chars = text.ToCharArray();
        for (var i = 1; i < chars.Length; i++)
        {
            if (chars[i] != 'ー') continue;
            if (char.IsAsciiDigit(chars[i - 1])) chars[i] = '-';
            else if (chars[i - 1] is >= '０' and <= '９') chars[i] = '－';
        }
        return new string(chars);
    }

    /// <summary>日本語の区間の英字が、文全体の英字の <see cref="RomajiMinShare"/> 以上か。英文に紛れた 1 語 (Hello, my name is Ryo.) で日本語にしないための下限。</summary>
    private static bool EnoughJapanese(List<RomajiPart> parts)
    {
        var total = parts.Sum(p => p.Letters);
        // 小文字に直した語 (文頭の語) の字数は、日本語の割合に数えない: 数えると、英文の頭が make・run・you のような曖昧な語のとき、割合の下限を越えて英文に候補が出る
        var japanese = parts.Where(p => !p.English && !p.Lowered).Sum(p => p.Letters);
        return total > 0 && japanese >= total * RomajiMinShare;
    }

    /// <summary>日本語の区間の英字が文全体に占める割合の下限 (前後比較で決めた値)。</summary>
    internal const double RomajiMinShare = 0.25;

    /// <summary>ローマ字の文の 1 区間。English は英語 (Text は打ったまま)、でなければ日本語 (Text はかな)。NewWord は、空白で区切った語の先頭か。</summary>
    private readonly record struct RomajiPart(bool English, string Text, bool NewWord, int Letters = 0, bool Lowered = false, bool Literal = false);

    /// <summary>
    /// ローマ字の文を、空白で区切った語ごとに英語 / 日本語に分ける (打ったときと同じ判定。前の語が英語なら、それも手がかりにする)。
    /// hasEvidence は、日本語の区間に「日本語だという証拠」が 1 つでもあるか (<see cref="IsRomajiEvidence"/>)。hasParticle は、英語の語のすぐ後ろ (同じ語の中) に助詞が続くか (<see cref="IsParticleAfterEnglish"/>)。
    /// どちらも無ければ、ローマ字に見える英文を日本語にしてしまわないよう、何もしない。
    /// 記号を含む語 (URL・パス・メール・ファイル名・コマンドの引数・製品名) は、判定にかけず英字のまま残す。
    /// </summary>
    private List<RomajiPart> SplitRomajiText(string text, out bool hasEvidence, out bool hasParticle)
    {
        var parts = new List<RomajiPart>();
        hasEvidence = false;
        hasParticle = false;
        bool? previousEnglish = null;
        var sentenceStart = true;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // 文頭 (と . ! ? の後) の語は、アプリが自動で大文字にしたものかもしれない: 先頭の 1 文字だけ大文字なら、小文字にして判定・変換する (この語自体は日本語の証拠にしない)
            var lowered = sentenceStart && InitialCapitalWord.IsMatch(word);
            sentenceStart = SentenceEnd.IsMatch(word);
            if (IsCodeLikeWord(word))
            {
                parts.Add(new RomajiPart(true, word, true, word.Count(char.IsAsciiLetter)));
                previousEnglish = true;
                continue;
            }
            // 英字を含まず - を含む語 (箇条書きの -、電話番号・日付の 03-1234-5678、空白で区切った -) は、長音 ー にせず前後の空白ごとそのまま残す。
            // 語の中の長音 (ra-men・su-pa-) は英字を含むので、今までどおり。次の語への手がかりは「英語の後ろ」にしない (英文の後ろの - sushi ga suki も日本語として判定する)
            if (word.Contains('-') && !word.Any(char.IsAsciiLetter))
            {
                parts.Add(new RomajiPart(true, word, true, Literal: true));
                previousEnglish = false;
                continue;
            }
            // 前の語が日本語でも「日本語の続き」とはしない (空白で区切って打った語なので、語の途中ではない)。
            // 前までが英文 (英語 2 語以上) という手がかり (PrecedingEnglishSentence) は使わない: pull request no / Visual Studio Code no の no が英語のまま残るため (docs/IMPROVEMENT_PLAN.md の P36 の前後比較)。
            // 使うのは、直前が感動詞 1 語のとき (爆弾にはなれない oh no! の no を の にしない) だけ。
            var typed = new CompositionText(_detector)
            {
                Level = () => _options.Level(),
                TypoCorrector = _options.RomajiTypos,
                CorrectTypos = () => _options.CorrectTypos(),
                Punctuation = () => _options.Punctuation(),
                FullWidthSymbols = () => _options.FullWidthSymbols(),
                SymbolWidth = () => _options.SymbolWidth(),
                Parentheses = () => _options.Parentheses(),
                Braces = () => _options.Braces(),
                ZSymbolConversion = () => _options.ZSymbolConversion(),
                SlashAsNakaguro = () => _options.SlashAsNakaguro(),
                PrecedingEnglish = previousEnglish == true ? true : null,
                PrecedingEnglishSentence = previousEnglish == true && AfterSingleEnglishWord(JoinForJudgment(parts)) && IsEnglishSentence(JoinForJudgment(parts) + " "),
            };
            foreach (var c in lowered ? char.ToLowerInvariant(word[0]) + word[1..] : word) typed.Append(c);
            typed.FixTypos();
            var segments = typed.FinalSegments();
            var first = true;
            CompositionSegment? before = null;
            var lastEnglish = false;
            foreach (var (segment, kana) in segments)
            {
                // 日本語と判定されても、かなに読めた所が 1 つも無い (my の m + y のように、読み切れない英字だけ) 区間は英語として扱う
                var english = segment.IsEnglish || (kana.Any(char.IsAsciiLetter) && kana.All(c => c < 0x80));
                // 小文字に直した語が英語として残るときは、打ったままの大文字に戻す
                var raw = lowered && first && english && segment.Raw.Length > 0 && segment.Raw[0] == char.ToLowerInvariant(word[0]) ? word[0] + segment.Raw[1..] : segment.Raw;
                parts.Add(new RomajiPart(english, english ? raw : kana, first, segment.Raw.Count(char.IsAsciiLetter), lowered));
                first = false;
                if (!lowered)
                {
                    if (IsRomajiEvidence(before, segment, kana)) hasEvidence = true;
                    if (IsParticleAfterEnglish(before, segment)) hasParticle = true;
                }
                before = segment;
                lastEnglish = english;
            }
            previousEnglish = segments.Count > 0 && lastEnglish;
        }
        return parts;
    }

    /// <summary>
    /// 日本語のローマ字だと言える区間か: 前後の数字・文末の記号 (2026nen の 2026、arigatou! の !) を除いた中身が英字だけ (長音の - は可) で 3 文字以上、
    /// かなが 2 つ以上読め (Take|shi の shi、by|F|ri|day の ri のように、英単語の端が 1 音だけ読めたものを除く)、英単語 (to・no・so・do・name …) でもない。
    /// to・on・so のような英文の中の短い語や、a3f9c1d のような英数字の並びだけでは、日本語にしない。
    /// 大文字で始まる語 (Kenji・Tanaka-san) と、敬称だけの語 (san・kun・chan・sama) も証拠にしない: 英文の中の人名は、直後に ! . , ? が付くと「語として確定」して日本語に読めるが、
    /// それだけでは日本語だと言えない (Thanks, Kenji! / Hi Tanaka! / Thanks, Takeshi san!)。文頭の Kyou・Ohayou のような大文字の語は、語ごとの判定で元から英語になるので、この規則で失うものは無い。
    /// </summary>
    private bool IsRomajiEvidence(CompositionSegment? before, CompositionSegment segment, string kana)
    {
        if (segment.IsEnglish || kana.Count(c => c is >= 'ぁ' and <= 'ヿ') < 2) return false;
        // 大文字で始まる英語の語のすぐ後ろ (Naka|mura、Take|shi のように、人名・固有名詞を途中で区切ったもの) や、
        // 数字の入った語 (k8s|kara) のすぐ後ろは、証拠にしない
        if (before is { IsEnglish: true } && (char.IsAsciiLetterUpper(before.Value.Raw[0]) || before.Value.Raw.Any(char.IsAsciiDigit))) return false;
        var core = segment.Raw.Trim("0123456789.,!?~'".ToCharArray());
        if (core.Length > 0 && char.IsAsciiLetterUpper(core[0])) return false;
        if (RomajiHonorifics.Contains(core)) return false;
        return core.Length >= RomajiEvidenceLetters && core.All(c => char.IsAsciiLetter(c) || c == '-') && core.Count(char.IsAsciiLetter) >= RomajiEvidenceLetters
            && !_detector.IsKnownEnglishWord(core);
    }

    /// <summary>先頭の 1 文字だけが大文字の語 (Asita・Kenji,・Tanaka-san。全部大文字の PR や 1 文字の I は含めない)。</summary>
    private static readonly System.Text.RegularExpressions.Regex InitialCapitalWord = new("^[A-Z][a-z]+(-[a-z]+)*[.,!?]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>文の終わりの記号で終わる語。次の語は文頭として扱う。</summary>
    private static readonly System.Text.RegularExpressions.Regex SentenceEnd = new("[.!?]$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>敬称。単独の語 (Takeshi san の san) は、英文の中の人名にも付くので、日本語の証拠にしない (sensei は英単語の表にあるので、元から証拠にならない: 入れても結果が変わらなかった)。</summary>
    private static readonly HashSet<string> RomajiHonorifics = new(StringComparer.Ordinal) { "san", "kun", "chan", "sama" };

    private static readonly HashSet<string> RomajiParticles = new(StringComparer.Ordinal) { "de", "wo", "ha", "ga", "ni", "to", "no", "mo", "wa", "he", "ya", "kara", "made", "yori", "dake", "nado", "desu", "dayo" };

    /// <summary>
    /// 小文字の英語の語のすぐ後ろ (同じ語の中) に続く助詞 (sdk|to、xml|de): 英文の中の別の語にはならない、日本語だと言える形。
    /// 大文字で始まる語は除く (Cly|de、Typ|ha、Ma|nto のような固有名詞・人名 Mako|to は、語の終わりが助詞に見えるだけ)。
    /// 知っている英単語 + made も除く (custom|made): 英文の中の、くっつけた綴りかもしれない (要件 147)。
    /// </summary>
    private bool IsParticleAfterEnglish(CompositionSegment? before, CompositionSegment segment) =>
        before is { IsEnglish: true, Raw.Length: >= 2 } && char.IsAsciiLetterLower(before.Value.Raw[0]) && !before.Value.Raw.Any(char.IsAsciiDigit) &&
        !segment.IsEnglish && RomajiParticles.Contains(segment.Raw) &&
        !(segment.Raw == "made" && _detector.IsKnownEnglishWord(before.Value.Raw));

    /// <summary>
    /// 前の語までの文を、次の語の判定 (感動詞 1 語の後ろか・英文の後ろか) のためにつなぐ。そのまま残した - の語は、今までどおり長音 ー として数える
    /// (半角の - のままだと、- oh no の oh の手前で「日本語より後ろ」の走査が止まらず、感動詞の後ろの no が の になる)。
    /// </summary>
    private static string JoinForJudgment(List<RomajiPart> parts) =>
        JoinRomajiParts(parts.Select(p => p.Literal ? p with { English = false, Text = p.Text.Replace('-', 'ー') } : p).ToList(), (kana, _) => kana);

    /// <summary>文 (ここまでの区間をつないだもの) の最後の日本語より後ろが、英語 1 語だけか (oh、hey)。</summary>
    private static bool AfterSingleEnglishWord(string text)
    {
        var start = text.Length;
        while (start > 0 && text[start - 1] < 0x80) start--;
        return text[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 1;
    }

    /// <summary>ローマ字の再変換で、日本語だと言える区間に必要な英字の数。英文の中の短い語 (to・on・so) だけで日本語にしないための下限。</summary>
    internal const int RomajiEvidenceLetters = 3;

    /// <summary>
    /// URL・パス・メール・ファイル名・コマンドの引数・コード・製品名のように、そのまま英字で残す語か:
    /// 記号 (/ \ : = @ _ < > { } ( ) [ ] | & $ # * ; % ^ ` " +)、先頭の - / .、英数字の間の .、小文字のあとの大文字 (iPhone・azooKey)。
    /// 文末の . , ! ? や、長音の - は含めない。日本語を Shift で区切って打った語 (TanakaMakoto) も、今までどおり何もしない。
    /// </summary>
    private static bool IsCodeLikeWord(string word)
    {
        if (word.Length > 1 && word[0] == '-' && (word[1] == '-' || char.IsAsciiLetterOrDigit(word[1]))) return true;
        if (word.Length > 1 && word[0] == '.' && char.IsAsciiLetterOrDigit(word[1])) return true;
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            if (i > 0 && char.IsAsciiLetterUpper(c) && char.IsAsciiLetterLower(word[i - 1])) return true;
            if (c is '/' or '\\' or ':' or '=' or '@' or '_' or '<' or '>' or '{' or '}' or '(' or ')' or '[' or ']' or '|' or '&' or '$' or '#' or '*' or ';' or '%' or '^' or '`' or '"' or '+') return true;
            if (c == '.' && i > 0 && i < word.Length - 1 && char.IsAsciiLetterOrDigit(word[i - 1]) && char.IsAsciiLetterOrDigit(word[i + 1])) return true;
        }
        return false;
    }

    /// <summary>
    /// SplitRomajiText の結果を 1 つの文にする。日本語の区間は続くものをつなげて convert (かな・英語のすぐ後ろか → 変換結果) にかけ、
    /// 空白で区切って打った語の境目の、英語の前後には空白を残す (asita no meeting de review shimasu → 明日の meeting で review します)。
    /// 空白なしで打った語の中 (kyouhagoogledekensaku) では空白を足さない。
    /// </summary>
    private static string JoinRomajiParts(List<RomajiPart> parts, Func<string, bool, string> convert)
    {
        var output = new StringBuilder();
        var kana = new StringBuilder();
        void FlushKana()
        {
            if (kana.Length > 0) output.Append(convert(kana.ToString(), output.Length > 0 && output[^1] != ' '));
            kana.Clear();
        }
        foreach (var (english, part, newWord, _, _, _) in parts)
        {
            if (english)
            {
                FlushKana();
                if (newWord && output.Length > 0 && output[^1] != ' ') output.Append(' ');
                output.Append(part);
                continue;
            }
            // 英語のあとに空白で区切って続く日本語は、空白を残す (続く日本語どうしは空白なしでつなげる)
            if (kana.Length == 0 && newWord && output.Length > 0 && output[^1] != ' ') output.Append(' ');
            kana.Append(part);
        }
        FlushKana();
        return output.ToString();
    }

    /// <summary>ローマ字の再変換で開いた変換ボックスか (学習しない・Esc / BackSpace でそのまま元に戻す)。</summary>
    private bool _reconvertRomaji;
    // この入力で 1 音確定 (Shift+↓) をしたか。残りは語の途中からなので、確定のときに学習しない。
    private bool _firstSoundCommitted;

    /// <summary>ローマ字の再変換をやめて、選んでいた元の文字を書き戻す (変換ボックスは閉じる)。</summary>
    private void CancelRomajiReconversion()
    {
        _clipboardCandidate = null;
        _text.Clear();
        _converting = false;
        _clauseMoved = false;
        _clauses = [];
        _selectedClause = 0;
        _headCount = 0;
        _fixedUnits = [];
        _retypeSuffix = null;
        _reconvertRomaji = false;
        ResetPrediction();
        if (_reconvertOriginal is { } original)
        {
            _reconvertOriginal = null;
            _host.CommitText(original);
        }
    }
}
