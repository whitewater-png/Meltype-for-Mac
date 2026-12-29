// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

// 直前に確定した語の見直し: 後ろの語を見て、英語 / 日本語を直す。
public sealed partial class CompositionController
{
    /// <summary>
    /// 直前に確定した語。英語とも日本語とも読める語 (i, sushi) を文脈が分からないまま確定したとき、
    /// 次の語で文脈がはっきりしたら確定し直す (I want: 「胃」→「I」)。キャレットが動いたら (ほかのキー・クリック) 無効。
    /// KeepEnglish = 英字で確定した語のうち、後ろに日本語が続いても英字のままにする語 (<see cref="StaysEnglishBeforeJapanese"/>。要件 135)。
    /// </summary>
    private sealed record CommitRecord(string Text, string Raw, bool English, bool SpaceIntended, bool KeepEnglish);

    /// <summary>続けて確定した、英語とも日本語とも読める語 (古い順)。make sure you → have で全部英語に直す。</summary>
    private readonly List<CommitRecord> _correctable = [];
    private const int MaxCorrectable = 4;

    /// <summary>ローマ字としても読める英語の代名詞 (you → よう、are → あれ、we → うぇ)。</summary>
    private static readonly HashSet<string> EnglishPronouns = new(StringComparer.OrdinalIgnoreCase) { "you", "are", "we", "me", "she" };

    /// <summary>
    /// 代名詞の直前に来る英語の機能語 (Are you・Thank you・Let me)。名詞 (iPhone you = iPhone 用・PC you = PC 用) は含めない。
    /// </summary>
    private static readonly HashSet<string> WordsBeforePronoun = new(StringComparer.OrdinalIgnoreCase)
    {
        "are", "is", "am", "was", "were", "do", "does", "did", "can", "could", "will", "would", "should", "shall", "have", "has", "had",
        "how", "what", "where", "who", "why", "when", "if", "that", "and", "but", "so", "because", "to", "for", "with", "about", "from", "like",
        "thank", "love", "miss", "see", "tell", "give", "show", "let", "call", "help", "hello", "hi", "hey", "bye", "hope", "think", "know", "want", "need",
    };

    /// <summary>
    /// go・so・do・to など、ローマ字としても読める英単語 (代名詞以外) の直前に来る英語の機能語。
    /// 上の一覧に、代名詞・助動詞・否定・頻度や動作を表す語などを足したもの (I go・we go・not go・please go・come here・also see)。
    /// ' を含む縮約形 (I'll go・can't see・let's go) は、一覧に無くても機能語として扱う。
    /// 名詞 (New York no tenki の York、dark mode no settei の mode、time・back・way …) は含めない: 名詞のあとの no・to・he は助詞のつもりのことが多い。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeAmbiguousWord = new(WordsBeforePronoun, StringComparer.OrdinalIgnoreCase)
    {
        "i", "you", "we", "they", "he", "she", "it", "me", "us", "them", "be", "may", "might", "must", "not", "never", "please", "going", "gonna", "wanna",
        "also", "always", "just", "really", "only", "even", "still", "ever", "oh", "been", "go", "come", "look", "stay", "get", "got", "went", "wait", "click", "live", "feel", "thanks", "ready", "able", "used",
    };

    /// <summary>助詞 (と・の・へ) と同じ綴りの英単語。代名詞のあとに来たら助詞のつもりのことが多い (I love you no koto = I love you のこと)。</summary>
    private static readonly HashSet<string> ParticleLikeWords = new(StringComparer.OrdinalIgnoreCase) { "to", "no", "he" };

    /// <summary>
    /// to・no・he (助詞と同じ綴り) の直前に来たとき、英語の続きと見なす語。go・so・do などと違い、to・no・he は日本語の助詞のつもりで打つことが多いので、
    /// 題名や名詞の末尾になりうる語 (Let It Go no uta、YouTube Live no haishin、SQL where no baai、Python and Go no hikaku) は含めない。
    /// 助動詞・否定・頻度を表す語など、文の途中にしか来ない語だけにする (査読 R10)。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeParticleLikeWord = new(StringComparer.OrdinalIgnoreCase)
    {
        "not", "never", "please", "going", "gonna", "wanna", "also", "always", "just", "really", "only", "even", "still", "ever", "been", "may", "might", "must", "got", "went", "ready", "able", "used",
    };

    /// <summary>縮約形か (I'll・can't・we're・I've・I'd・let's)。L'Arc・Moody's のような ' を含む名前は含めない (査読 R10)。</summary>
    private static bool IsContraction(string word)
    {
        var lower = word.ToLowerInvariant();
        return lower.EndsWith("n't", StringComparison.Ordinal) || lower.EndsWith("'ll", StringComparison.Ordinal) || lower.EndsWith("'re", StringComparison.Ordinal)
            || lower.EndsWith("'ve", StringComparison.Ordinal) || lower.EndsWith("'m", StringComparison.Ordinal) || lower.EndsWith("'d", StringComparison.Ordinal)
            || lower is "let's" or "it's" or "that's" or "what's" or "there's" or "here's" or "he's" or "she's" or "who's";
    }

    /// <summary>
    /// 直前に英語で確定した語が、英語の機能語 (Are・Thank・I) のすぐ後ろの、英語の文の続きか。
    /// そうなら、後ろに日本語が続いても (Are you すし？、I want to go すし) 日本語に確定し直さない。
    /// - you / are / we / me / she: 直前が <see cref="WordsBeforePronoun"/> のとき (本家 #265。「iPhone 用」の you は直す)
    /// - go・so・do・to など、それ以外の語: 直前が <see cref="WordsBeforeAmbiguousWord"/> のとき (本家 #317)。
    ///   日本語由来の語 (sushi・ramen: I love sushi + がすき) と 1 文字の i は、今までどおり確定し直す
    /// 英語の語の後ろ、は入力欄のキャレットの前 (自分の確定の記録・入力欄から読んだ文字) で見る。分からなければ false (従来どおり)。
    /// </summary>
    private bool StaysEnglishAfterFunctionWord(CommitRecord previous)
    {
        if (_precedingText is null) return false;
        var preceding = NoBreakToSpace(_precedingText);
        var original = NoBreakToSpace(previous.Text);
        if (!preceding.EndsWith(original, StringComparison.Ordinal)) return false;
        // Mac は ' を ’ (U+2019) で入れることがある。文字数は変わらないので、そろえて読む
        var before = preceding[..^original.Length].TrimEnd(' ').Replace('\u2019', '\'');
        var start = before.Length;
        while (start > 0 && (char.IsAsciiLetter(before[start - 1]) || before[start - 1] == '\'')) start--;
        // 直前が記号 (Hello, you) や英字でない文字のときは、従来どおり (語を取り出せない)
        // 語の前は、文頭・空白・行頭 (改行・タブの直後) のいずれか。2 行目以降の文は行頭から始まる (実機のトレースで見つかった)。
        // 日本語・記号・数字に直接つながるとき (これはwe) は読まない。
        if (start >= before.Length || (start > 0 && before[start - 1] is not (' ' or '\n' or '\r' or '\t'))) return false;
        var word = before[start..];
        if (EnglishPronouns.Contains(previous.Raw)) return WordsBeforePronoun.Contains(word);
        if (previous.Raw.Length < 2 || CompositionDetector.IsJapaneseOriginWord(previous.Raw.ToLowerInvariant())) return false;
        // to・no・he は、題名や名詞の末尾になりうる語の後ろ (Let It Go no uta) では助詞のつもりのことが多いので、狭い一覧にある語のときだけ残す
        if (ParticleLikeWords.Contains(previous.Raw)) return WordsBeforeParticleLikeWord.Contains(word) || IsContraction(word);
        return IsContraction(word) || WordsBeforeAmbiguousWord.Contains(word);
    }

    // ---- W12: 前の英単語を根拠に to / do / go などを英語側にする (本家 #1029 (3)) ----

    /// <summary>
    /// 英文の中で to の前に来る、疑問詞・to 不定詞を取る動詞や形容詞・前置詞 (What to do・Going to be・Ready to go・Due to)。
    /// 名詞・代名詞・接続詞・副詞・一般の形容詞 (free・good・it・and・not・thing・place・way・up・hard・about・get・back・next) は入れない:
    /// 後ろに日本語が続く「と」のつもりのことがあり、W12-1 の最初の一覧 (名詞・副詞を含む) は、日本語対照で 63 件を壊した (docs/W12_SHORTWORDS_2026-10-24.md §8)。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeToInEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        "what", "where", "how", "who", "whom", "which", "when", "why", "going", "gonna", "want", "wants", "wanted", "need", "needs", "needed", "have", "has", "had", "used",
        "able", "unable", "ready", "supposed", "ought", "try", "tried", "trying", "hoping", "planning", "got", "due", "according", "thanks", "forward", "glad", "sorry", "listening", "talking",
    };

    /// <summary>
    /// (a) 文末の to を英語にしてよい前の語。<see cref="WordsBeforeToInEnglish"/> から what / try を除く:
    /// 「What と」「try と」を日本語として打つ対照 (日本語対照の表) を壊さないため。後ろに do / go / be が続けば (b) が直す。
    /// </summary>
    private static bool EndsSentenceInEnglish(string word) => word is not ("what" or "try") && WordsBeforeToInEnglish.Contains(word);

    /// <summary>"Welcome to Tokyo" のように、大文字始まりの固有名詞の前の to を英語にしてよい、前の語。Up・Back・Next・Trip・Way などの名詞・副詞は日本語の「と」とも読めるので入れない。</summary>
    private static readonly HashSet<string> WordsBeforeToBeforeProperNoun = new(StringComparer.OrdinalIgnoreCase)
    {
        "welcome", "thanks", "due", "according", "going",
    };

    /// <summary>
    /// 入力欄のキャレットの直前が「英単語 + 空白 1 つ」なら、その英単語 (小文字)。そうでなければ null。
    /// 空白が 2 つ以上・記号・数字・日本語・語の途中は null。
    /// </summary>
    private string? EnglishWordBeforeCaret()
    {
        if (_precedingText is null || _lastCommitEnglish != true) return null;
        return EnglishWordBefore(NoBreakToSpace(_precedingText));
    }

    private static string? EnglishWordBefore(string text)
    {
        var before = text.Replace('\u2019', '\'');
        if (before.Length < 2 || before[^1] != ' ' || before[^2] == ' ') return null;
        before = before[..^1];
        var start = before.Length;
        while (start > 0 && (char.IsAsciiLetter(before[start - 1]) || before[start - 1] == '\'')) start--;
        if (start >= before.Length || (start > 0 && before[start - 1] is not (' ' or '\n' or '\r' or '\t'))) return null;
        return before[start..].ToLowerInvariant();
    }

    /// <summary>previous (確定した to) の直前の英単語 (小文字)。入力欄の記録と食い違う・分からなければ null。</summary>
    private string? EnglishWordBeforeRecord(CommitRecord previous)
    {
        if (_precedingText is null) return null;
        var preceding = NoBreakToSpace(_precedingText);
        var original = NoBreakToSpace(previous.Text);
        if (!preceding.EndsWith(original, StringComparison.Ordinal)) return null;
        return EnglishWordBefore(preceding[..^original.Length]);
    }

    /// <summary>語の判定から外す、語末の句読点・閉じ記号。記号そのものは確定文字列に残す。</summary>
    private static bool IsTrailingWordPunctuation(char c) => c is
        '?' or '!' or '.' or ',' or ';' or ':' or ')' or ']' or '}' or '>' or '\'' or '"' or
        '？' or '！' or '。' or '，' or '、' or '；' or '：' or '）' or '］' or '｝' or '＞' or '」' or '』' or '】' or '》' or '〉' or '　';

    /// <summary>語末の記号を除いた部分。do? を do、to。 を to として、既存の判定に渡す。</summary>
    internal static string WordBeforeTrailingPunctuation(string raw)
    {
        var end = raw.Length;
        while (end > 0 && IsTrailingWordPunctuation(raw[end - 1])) end--;
        return raw[..end];
    }

    /// <summary>
    /// (a) 文の終わりの to。直前が英単語 + 空白 1 つで、その語が <see cref="WordsBeforeToInEnglish"/> にあるとき英語にする (Where to・Going to)。
    /// 前の語を問わない案は、Slack to・Chrome to・Meeting to を壊したので採らなかった (docs/W12_SHORTWORDS_2026-10-24.md)。
    /// </summary>
    private bool PreferEnglishAtSentenceEnd(string raw)
    {
        if (WordBeforeTrailingPunctuation(raw) != "to") return false;
        var word = EnglishWordBeforeCaret();
        return word is { Length: >= 2 } && EndsSentenceInEnglish(word);
    }

    /// <summary>
    /// (b) 直前に日本語 (と) で確定した to があり、その前が英単語 + 空白 1 つで、今の語が do / go / be のとき、
    /// to と今の語を両方英語にする (What to do・Time to go)。確定し直したら true。
    /// </summary>
    private bool TryPairToWithInfinitive(string raw, bool spaceIntended, ref string text)
    {
        if (WordBeforeTrailingPunctuation(raw) is not ("do" or "go" or "be") || _correctable.Count == 0) return false;
        var previous = _correctable[^1];
        if (previous.English || previous.Raw != "to" || previous.Text != "と" || !previous.SpaceIntended) return false;
        var word = EnglishWordBeforeRecord(previous);
        if (word is null || word.Length < 2 || !WordsBeforeToInEnglish.Contains(word)) return false;
        if (!ReplacePreviousWithEnglish(previous)) return false;
        text = raw + (spaceIntended ? " " : "");
        return true;
    }

    /// <summary>後ろの語が日本語と分かる助詞 (ha・no・to・so は英語の語でもあるので入れない)。</summary>
    private static readonly HashSet<string> JapaneseParticles = new(StringComparer.Ordinal) { "ga", "wo", "ni", "de", "mo", "ka", "ne", "wa", "na", "ze", "zo" };
    /// <summary>(b) で書き換えた直後だけ持つ「to do 」(英語) と「とど」(日本語)。次の確定で後ろが日本語だったときに戻す。</summary>
    private (string English, string Japanese)? _pairedRevert;

    /// <summary>確定し直しの記録を無効にする。取り消し (<see cref="_pairedRevert"/>) も同じ記録に頼るので、一緒に捨てる。</summary>
    private void ClearCorrectable()
    {
        _correctable.Clear();
        _pairedRevert = null;
    }

    /// <summary>
    /// (b) の取り消し。do / go / be を確定した時点では後ろの語が分からないので、いったん英語にしてから、
    /// 次の語が日本語 (ko ni・助詞) と分かったら「to do 」を「とど」に戻す (free to do ko ni iku → free とどこにいく)。
    /// 次の語が no・to・so・u のような英語とも読める語のときは戻せない (docs/W12_SHORTWORDS_2026-10-24.md §8)。
    /// </summary>
    private bool TryRevertPairedInfinitive(string raw, bool english, (string English, string Japanese)? pending)
    {
        if (pending is not { } p || !p.English.EndsWith(" ", StringComparison.Ordinal)) return false;
        // Enter 確定 (末尾に空白がない) は従来どおり戻さない。Space 確定の組だけ、語と空白の間の記号を許す。
        if (WordBeforeTrailingPunctuation(p.English[..^1]) is not ("to do" or "to go" or "to be")) return false;
        if (_precedingText is null || (!JapaneseParticles.Contains(raw) && (english || _detector.IsAmbiguousWord(raw))) || !raw.Any(char.IsAsciiLetter)) return false;
        if (!NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(p.English), StringComparison.Ordinal)) return false;
        Diagnostics.Log.Decision($"後ろが日本語だったので、to を日本語のままに戻しました: {Diagnostics.Log.Text(p.English)}→{Diagnostics.Log.Text(p.Japanese)}");
        _host.DeleteBackward(p.English.Length, p.English);
        _host.CommitText(p.Japanese);
        _lastCommitText = p.Japanese;
        _correctable.Clear();
        return true;
    }

    /// <summary>確定した to (と) を、英語の to に書き換える。</summary>
    private bool ReplacePreviousWithEnglish(CommitRecord previous)
    {
        var original = previous.Text;
        if (_precedingText is not null && (original.Length > 20 || !NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(original), StringComparison.Ordinal))) return false;
        var replacement = previous.Raw + (previous.SpaceIntended ? " " : "");
        Diagnostics.Log.Decision($"前の英単語に合わせて確定し直しました: {Diagnostics.Log.Text(original)}→{Diagnostics.Log.Text(replacement)}");
        _host.DeleteBackward(original.Length, original);
        _host.CommitText(replacement);
        _lastCommitText = replacement;
        _correctable.Clear();
        return true;
    }

    /// <summary>(c) 大文字始まりの語の前の to を、前の語が <see cref="WordsBeforeToBeforeProperNoun"/> にあるときだけ英語にする。</summary>
    private bool AllowToBeforeProperNoun(CommitRecord previous) =>
        previous.Raw == "to" && EnglishWordBeforeRecord(previous) is { } word && WordsBeforeToBeforeProperNoun.Contains(word);

    /// <summary>
    /// 英字で確定した語 (raw) が、すぐ後ろに日本語を続けて打っても英字のままになる語か (datawo → dataを。要件 135)。data・issue のような語と、英字と覚えた語が当たる。
    /// 前の英語のおかげで英字になった語 (I love の後の sushi。続けて打つと すしを) は当たらず、今までどおり日本語に確定し直す。
    /// 助詞と同じ綴りの to・no・he は、英字と覚えていても、英語の名前の後ろでは助詞のつもりのことが多いので除く (Google Chrome to ringo → とりんご)。
    /// </summary>
    private bool StaysEnglishBeforeJapanese(string raw)
    {
        if (ParticleLikeWords.Contains(raw)) return false;
        // 覚えた語は、打って確かめるまでもない。カスタムローマ字表に nw のようなキーがあると、下の判定では語の最後の n が wo の w とくっつき、覚えた token まで外れる
        // 学習を前の文脈ごとに分ける設定では、日本語の後ろで覚えた答えも見る (GitHub の後の repo は、今の文脈では覚えていない語に見える。要件 135 の追補)
        if (_detector.Memory is { } memory && (memory.Get(raw) == true || memory.Get(raw, context: false) == true)) return true;
        var text = new CompositionText(_detector) { Level = _options.Level };
        foreach (var c in raw + "wo") text.Append(c);
        return text.Segments(final: true) is [{ IsEnglish: true } first, ..] && first.Raw == raw;
    }

    /// <summary>
    /// 今確定しようとしている語 (raw) で文脈がはっきりしたら、直前に確定した英語とも日本語とも読める語を確定し直す。
    /// 例: 「i」を Space で「胃」にした後に want と打つ → 「I want」、「sushi 」の後に「がすき」 → 「すしがすき」。
    /// </summary>
    private void CorrectPreviousCommit(string raw, bool english, string text)
    {
        if (_correctable.Count == 0 || !_options.AutoCorrect()) return;
        var previous = _correctable[^1];
        List<CommitRecord> targets = [];
        string? replacement = null;
        if (!previous.English && english && (_detector.IsDefinitelyEnglish(raw) ||
            previous.Raw == "to" && AllowToBeforeProperNoun(previous) && _detector.IsDefinitelyEnglish(WordBeforeTrailingPunctuation(raw))))
        {
            // 日本語で確定した語を英語に: 代名詞の i は I にし、Space で変換していたなら空白も入れる。
            // その前にも Space で区切って日本語にした語が続いていれば、まとめて英文に直す (make sure you have)。
            var start = _correctable.Count - 1;
            while (start > 0 && !_correctable[start - 1].English && _correctable[start - 1].SpaceIntended) start--;
            targets = _correctable.Skip(start).ToList();
            // 助詞と同じ形の短い語 (to, no) 1 語だけを、大文字で始まる語 (固有名詞) で直すことはしない (Google と Apple は日本語でもよく書く)。
            // 小文字の英単語で英文と分かったとき (let me know、do it) は直す。
            if (targets.Count == 1 && targets[0].Raw.Length <= 2 && targets[0].Raw != "i" && char.IsAsciiLetterUpper(raw.FirstOrDefault(char.IsAsciiLetter)) && !AllowToBeforeProperNoun(targets[0])) return;
            replacement = string.Concat(targets.Select(t => (t.Raw == "i" ? "I" : t.Raw) + (t.SpaceIntended ? " " : "")));
        }
        else if (previous.English && !english && !_detector.IsAmbiguousWord(raw) && raw.Any(char.IsAsciiLetter))
        {
            // 日本語をひと続きに打っても英字のままの語 (data・issue) と、英字と覚えた語は、分けて打っても英字のまま (dataを確認。要件 135)。
            if (previous.KeepEnglish) return;
            // コード系アプリで、打ったままの半角で確定した語 (b・v2) は、日本語が続いたとは限らない。前の語は、よく使う日本語の読み (OK sore v2 の それ) と
            // 助詞 (Claude Code no v2 の の) のときだけ戻し、ほかの英単語 (npm run b の run) と 1 文字の a・i (cp a b) は戻さない (要件 139)
            if (_options.CodeApp() && text.TrimEnd(' ') == raw && _detector.IsCommonJapanese?.Invoke(previous.Raw) != true &&
                !Particles.Contains(_detector.Romaji.ConvertForDisplay(previous.Raw.ToLowerInvariant(), final: true))) return;
            // 英語の機能語のすぐ後ろで確定した語 (Are you・I want to go) は、後ろに日本語が続いても英語のまま (Are you すし？)。
            if (StaysEnglishAfterFunctionWord(previous)) return;
            // 英語で確定した語を日本語に (Space で空白を入れていたら取る)。
            targets = [previous];
            replacement = _detector.Romaji.ConvertForDisplay(previous.Raw.ToLowerInvariant(), final: true);
        }
        var original = string.Concat(targets.Select(t => t.Text));
        if (replacement is null || replacement == original) return;

        // キャレットの前の文字が記録と違う (クリックで別の場所へ移った、など) なら、別の場所の文字を消してしまうので直さない。
        // 20 文字を超える分は前の文字列と比べられないので、その場合も直さない (安全側)。
        if (_precedingText is not null && (original.Length > 20 || !NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(original), StringComparison.Ordinal)))
        {
            Diagnostics.Log.Decision("キャレットの前の文字が記録と違うので確定し直しません");
            _correctable.Clear();
            return;
        }

        Diagnostics.Log.Decision($"前後の文脈に合わせて確定し直しました: {Diagnostics.Log.Text(original)}→{Diagnostics.Log.Text(replacement)}");
        _host.DeleteBackward(original.Length, original);
        _host.CommitText(replacement);
        _lastCommitText = replacement;
        _correctable.Clear();
    }

    /// <summary>
    /// 英単語のすぐ後ろ (before の最後が英字か数字) に打った まで・でも・かな・ごと・だし・から・だね か (要件 147)。
    /// 英字に直しても、その綴りを英語と覚えない (覚えると、日本語だけの asitamade まで「あしたmade」になる)。次に英単語を確定しても、英字に確定し直さない。
    /// </summary>
    private static bool IsKanaAfterEnglish(string raw, string? before) => CompositionDetector.IsKanaWordAfterDigits(raw) && CompositionDetector.EndsWithLetterOrDigit(before);
}
