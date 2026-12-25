// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.RegularExpressions;
using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>
/// 要件 137: ローマ字として読める名前 (memo・note) と 1 文字の名前 (b) のファイル名で、. を 。 にしない。
/// . より前だけを見ると めも・b は日本語なので めも。txt になっていた。. の後ろに拡張子が続くことを、名前を決めるときに見る。
/// 日本語の文 (すし。pdfをおくる・うーん。・v2.0にしました。logを…) を英字にしないよう、名前と見る綴りのほうを絞る。
/// </summary>
public sealed partial class CompositionDetector
{
    /// <summary>
    /// 英単語でもあるが、1 語で文になる・文の終わりに付く綴り (だめ・それ・まで・なので・みて・まって)。名前と見ない。
    /// よく使う読み (readings.txt) の語は行の頭では初めから名前と見ないので、ここはコマンドの後ろでも守る語と、readings.txt に無い活用の形。
    /// </summary>
    private static readonly HashSet<string> SentenceWords =
    [
        "no", "to", "ha", "he", "so", "ya", "yo", "de", "are", "sore", "dare", "ore", "dame", "made", "kana", "nano", "motto", "douse", "hobo", "tame", "wake", "kawaii",
        "akita", "atone", "butte", "kite", "mate", "matte", "mien", "mite", "suite", "tome", "tore", "wakatte",
    ];

    /// <summary>
    /// readings.txt に無いが、日本語の語・活用にもなる英単語 (漏れ・抜け・天丼・へへ)。語の頭では名前と見ない (コマンドの後ろの cat more.txt は名前)。
    /// 日本語由来の英単語 (suzuki・ramen・tokyo) は、english.txt の「日本語由来」の段落で見分ける。
    /// </summary>
    private static readonly HashSet<string> JapaneseWords =
    [
        "akin", "aside", "bake", "bandana", "banjo", "bare", "fume", "guru", "hahaha", "hehe", "hide", "hike", "hinge", "hose", "mace", "mango", "maria", "marina", "maze", "more", "muse",
        "noose", "nose", "nuke", "omen", "poncho", "saga", "sage", "sari", "shake", "shame", "shine", "shire", "sine", "sire", "taken", "tendon", "tire", "toe", "tone", "yoke",
    ];

    /// <summary>
    /// 同梱の英単語の一覧に無いか、日本語としても読めるが、ファイル名によく使う綴り。かなにすると意味を成さない語だけ (あっp・うちls・いこん)。
    /// 読み切れない綴りを広く名前と見ると、案b。(anb)・チャットの略語 (thx・wkwk) が崩れる。
    /// </summary>
    private static readonly HashSet<string> ExtraNames =
    [
        "hoge", "fuga", "piyo", "foo", "app", "apps", "util", "utils", "func", "funcs", "impl", "misc", "calc", "sync", "libs", "conf", "cfg", "consts", "schemas", "spec", "specs", "eval",
        "img", "imgs", "icon", "nav", "navbar", "sidebar", "footer", "signup", "cron", "doc", "intro", "demos", "backup", "changelog", "metadata", "wsgi", "asgi", "stdio",
    ];

    /// <summary>
    /// 日本語のすぐ後ろ (この|image.png) でも名前と見る語。日本語の語尾と重ならない、ファイル名によく使う語だけ。
    /// memo・note は入れない (まと|めも・こども|のて・会議の|めも。)。英単語すべてにすると、苦手 (ni|gate)・まとめて (mato|mete) が崩れる。
    /// </summary>
    private static readonly HashSet<string> NamesAfterJapanese = ["image", "data", "main", "todo", "info"];

    /// <summary>名前の中の 2 つ目の . の手前に来る短い語 (note.min.js・memo.test.ts・a.tar.gz)。</summary>
    private static readonly HashSet<string> MiddleLabels = ["min", "test", "spec", "tar", "config", "module", "local"];

    /// <summary>丁寧な文の終わり (です・ます・ません・ました・でした・ください・ましょう・でしょう と、その後ろの か・ね・よ) で終わる綴りか。</summary>
    internal static bool EndsPolitely(string letters) => PoliteEnding().IsMatch(letters);

    [GeneratedRegex("(?:desu|masu|masen|(?:ma|de)sh?ita|kudasai|(?:ma|de)s[hy]ou)(?:ka|ne|yo)?\\z")]
    private static partial Regex PoliteEnding();

    /// <summary>ファイル名を探すか。判定の強さ「手動」・かな入力の人には、何も変えない。</summary>
    internal static bool LooksForNames(DetectionLevel level, bool kanaInput) => !kanaInput && level != DetectionLevel.Manual;

    /// <summary>カスタムローマ字表で . に別のかなを割り当てているか (。のままなら違う)。その人の . は、名前の . と見ない (<see cref="IsDot"/> と同じ)。</summary>
    internal bool DotIsRemapped => _romaji.CustomTable?.Invoke() is { } table && table.TryGet(".", out var kana) && kana is not ("。" or "．" or ".");

    /// <summary>
    /// 名前を探さなくても、もう打ったまま残る名前 (webpack.common.js・this.component・docs/common.py.jinja) は、途中の拡張子 (.com) で切らず、名前を探さない区切りのままにする
    /// (打ち間違いの直しから守る印だけ付ける)。名前の後ろに助詞と、日本語 (test.py|wo|jikkoushite.log…) か次の名前 (a.txt|to|b.txt) が続くときは、切ったほうがよいので変えない。
    /// </summary>
    /// <param name="find">指定の単位からは名前を探さずに区切る。</param>
    private List<CompositionSegment> LeaveNamesAlreadyEnglish(IReadOnlyList<CompositionUnit> units, List<CompositionSegment> named, Func<IReadOnlySet<int>, List<CompositionSegment>> find)
    {
        var text = string.Concat(named.Select(s => s.Raw));
        var names = new List<(int Start, int End, bool Cut)>();
        for (int k = 0, start = 0; k < named.Count; start += named[k++].Raw.Length)
        {
            if (!named[k].FileName) continue;
            var end = start + named[k].Raw.Length;
            names.Add((start, end, k + 2 < named.Count && named[k + 2].FileName && TrailingParticles.Contains(named[k + 1].Raw) || StartsWithParticleAndJapanese(text[end..])));
        }
        // 名前の後ろで切るか、名前で終わるものだけなら、見比べる要が無い (名前の後ろに長い文を打つ間を重くしない)
        if (names.All(name => name.Cut || name.End == text.Length)) return named;

        var plain = find(Enumerable.Range(0, units.Count).ToHashSet());
        // 打ったままに見える文字。日本語の区間でも、かなにならない 1 文字のフォルダー (b/) は打ったまま
        var asTyped = plain.SelectMany(s => Enumerable.Repeat(s.IsEnglish || s.Kana == s.Raw, s.Raw.Length)).ToList();
        var untouched = new List<(int Start, int End)>();
        var (cutUntil, longer) = (0, false);
        foreach (var (start, end, cut) in names)
        {
            var run = asTyped.IndexOf(false, end) is var stop and >= 0 ? stop : text.Length;
            // 切ったら、同じ英字の続きの中の後ろの名前 (test.txt|to|memo.txt) も、切ったまま
            if (cut) cutUntil = run;
            else if (start >= cutUntil && asTyped.IndexOf(false, start, end - start) < 0)
            {
                untouched.Add((start, run));
                longer |= run > end;
            }
        }
        if (!longer) return named;
        if (untouched.Count < names.Count)
        {
            // 新しく見つけた名前もある (webpack.common.js,memo.txt): 手を出さない所だけ、名前を探さずに区切り直す
            var skip = new HashSet<int>();
            for (int u = 0, at = 0; u < units.Count; at += units[u++].Raw.Length) if (untouched.Any(name => at >= name.Start && at < name.End)) skip.Add(u);
            plain = find(skip);
        }
        for (int k = 0, at = 0; k < plain.Count; at += plain[k++].Raw.Length)
        {
            if (plain[k].IsEnglish && untouched.Any(name => at >= name.Start && at < name.End)) plain[k] = plain[k] with { FileName = true };
        }
        return plain;
    }

    /// <summary>
    /// 名前の後ろが、助詞と日本語か (wo|jikkoushite.log…・wo|sa-ba-ni)。最後の子音が打ちかけ (wo|sa-b) でもよい。まるごと英単語 (test.py|note.txt の note) なら違う。
    /// </summary>
    private bool StartsWithParticleAndJapanese(string after)
    {
        var length = 0;
        while (length < after.Length && (char.IsAsciiLetterOrDigit(after[length]) || after[length] == '-')) length++;
        return !IsBundledEnglishWord(after[..length]) && TrailingParticles.Any(p => length > p.Length + 1 && after.StartsWith(p, StringComparison.Ordinal) && after[p.Length] != '-' &&
            _romaji.Analyze(after[p.Length..length].Replace("-", "")) is var analysis && (ReadsAsJapanese(analysis) || length == after.Length && analysis is { IsValid: true, Kana.Length: > 0 }));
    }

    /// <summary>かなと覚えた語か (英字になった語を F6 でかなに直して確定すると覚える)。名前と見ない。</summary>
    private bool IsLearnedAsKana(string word) => Memory?.Get(word) == false;

    /// <summary>単位列に、先頭より後ろの . があるか (無い入力では、名前.拡張子 を探さない)。</summary>
    private static bool HasInnerDot(IReadOnlyList<CompositionUnit> units)
    {
        for (var k = 1; k < units.Count; k++) if (IsDot(units[k])) return true;
        return false;
    }

    /// <summary>句点・ピリオドとして打った . か (カスタムローマ字表で . に別のかなを割り当てていれば違う)。</summary>
    private static bool IsDot(CompositionUnit unit) => unit.Raw == "." && unit.Kana is ("。" or "．" or ".");

    /// <summary>
    /// start から始まる 名前.拡張子 (memo.txt・b.py・app.js・note.com) の終わり (単位の位置)。違えば -1。後ろの助詞は含まない (memo.txt|wo)。
    /// </summary>
    /// <param name="afterEnglish">すぐ前が英語の区間 (先頭なら確定済みの英語) か。</param>
    /// <param name="afterCommand">コード系アプリで、確定済みの英語の語と空白のすぐ後ろから打っているか (cat |encoder.py)。先頭 (start == 0) の判断に使う。</param>
    /// <param name="nextName">前に見つけた名前 + 助詞の後ろの、次の名前の始まり (image.png|to|note.txt)。無ければ -1。</param>
    /// <param name="following">この名前 + 助詞の後ろに次の名前が続くなら、その始まり。無ければ -1。</param>
    private int FileNameEnd(IReadOnlyList<CompositionUnit> units, int start, int japaneseStart, string pending, bool final, bool startsWord, bool afterEnglish,
        bool codeApp, bool afterCommand, DetectionLevel level, int nextName, out int following)
    {
        following = -1;
        var n = units.Count;
        bool IsStem(string raw) => raw.Length > 0 && raw.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' || c == '/' && codeApp);
        if (!IsStem(units[start].Raw) || units[start].Raw[0] is '-' or '/') return -1;
        var dot = start;
        while (dot < n && IsStem(units[dot].Raw)) dot++;
        if (dot >= n || !IsDot(units[dot])) return -1;
        var stem = Raw(units, start, dot);
        if (!stem.Any(char.IsAsciiLetter)) return -1;

        // 語の頭: 行の頭、空白・開きの括弧の後ろ、英語の区間に続く , と / (a.txt,|b.txt・docs/|note.md)、コード系アプリのシェルの記号の後ろ
        var before = start > 0 ? units[start - 1].Raw : "";
        var afterShellSymbol = codeApp && before is (">" or "<" or "|" or "=" or ":");
        var wordStart = start == nextName || (start == 0 ? startsWord : IsWordBoundaryRaw(before) || afterEnglish && before is ("," or "/") || afterShellSymbol);
        var afterJapanese = !wordStart && (start == 0 || start > japaneseStart && IsParticle(before));
        if (!wordStart && !afterJapanese) return -1;

        var end = ExtensionEnd(units, dot, pending, final, out var next);
        if (end < 0 || !IsName()) return -1;
        following = next;
        return end;

        bool IsName()
        {
            var isKanaLetter = stem is "a" or "i" or "u" or "e" or "o" or "n";
            if (afterJapanese) return NamesAfterJapanese.Contains(stem) && !IsLearnedAsKana(stem) || stem.Length == 1 && !isKanaLetter && stem != "w";
            var alone = end == n || !units[end].Raw.All(char.IsAsciiLetter);
            // かなになる 1 文字は、短い返事 (あ。pdfをおくります・ん。pdfをみた) かもしれないので、名前.拡張子 だけの語か、次の名前が続く (a.txt|to|b.txt) ときだけ
            if (isKanaLetter) return alone || next > 0;
            // 数字で始まる名前 (5man.pdf) は、5万。pdf と見分けられないので含めない
            if (char.IsAsciiLetter(stem[0]) && IsNameLike(stem, anySpelling: false)) return true;
            // コード系アプリのコマンドの後ろ (cat |encoder.py): 空白か記号か入力の終わりまでが 名前.拡張子 だけなら、長い綴り・日本語とも読める英単語でもよい。
            // 引用符の中 (cat "encoder.py") は、閉じの記号が来てから
            var argument = start == 0 ? afterCommand : codeApp && afterEnglish && (before == "/" || afterShellSymbol || IsWordBoundaryRaw(before) && end < n);
            return argument && alone && !EndsPolitely(stem) && IsNameLike(stem, anySpelling: true) && !SplitsIntoWordsAndKana(units, start, dot, level);
        }
    }

    /// <summary>
    /// 名前らしい綴りか。数字・_・/ と - で区切ったどの部分も、1 文字か、英単語か、決めた綴り (app・utils)。
    /// ローマ字として最後まで読める綴りは、英単語のほかは日本語とみる (kekka・dekita)。- を長音と読むと最後まで読めるもの (うーん・レポート) も同じ。
    /// </summary>
    /// <param name="anySpelling">
    /// コマンドの後ろか。そうなら、よく使う日本語の読みと同じ英単語 (demo・site)、長い綴り (encoder)、- や _ でつないだローマ字の部分 (particle-atsu) も名前と見る。
    /// </param>
    private bool IsNameLike(string stem, bool anySpelling)
    {
        var single = stem.All(char.IsAsciiLetter);
        foreach (var chunk in stem.Split("0123456789_/".ToCharArray(), StringSplitOptions.RemoveEmptyEntries))
        {
            var hyphenated = chunk.Contains('-');
            // - を長音と読むと最後まで読める (うーん・サーバー確認) なら日本語。コマンドの後ろでは、4 文字以上の語のある英単語どうし (japanese-mode) か、数字の前の - (memo-1) なら名前。
            // 辞書の長音の語 (ノート・エラー1) と、短い語どうし (no-do = ノード) は、どちらでも日本語
            if (hyphenated && ReadingWithLongVowels(chunk.TrimStart('-')) is { } reading)
            {
                var beforeDigit = chunk[^1] == '-' && !stem.EndsWith('-');
                var parts = chunk.Split('-');
                var words = parts.Any(part => part.Length >= 4) && parts.All(part => part.Length < 2 || ExtraNames.Contains(part) || IsBundledEnglishWord(part));
                if (!anySpelling || IsCommonReading(reading) || !beforeDigit && !words) return false;
            }
            foreach (var part in chunk.Split('-', StringSplitOptions.RemoveEmptyEntries))
            {
                if (single && SentenceWords.Contains(part)) return false;
                if (hyphenated && part == "era") return false; // era-script = エラーscript
                if (part.Length == 1) continue;
                if (IsLearnedAsKana(part)) return false;
                if (ExtraNames.Contains(part)) continue;
                var analysis = _romaji.AnalyzeFragment(part);
                var japanese = ReadsAsJapanese(analysis);
                var joined = hyphenated || stem.Contains('_');
                if (IsBundledEnglishWord(part))
                {
                    // すし・でも・先生 (よく使う日本語の読みと同じ英単語) は、行の頭では日本語 (先生1.pdf も)。memo.txt だけは名前 (めも。txt と打ちたいことはまず無い)
                    if (!anySpelling && !joined && stem != "memo" && japanese &&
                        (IsCommonReading(KanaOf(analysis)) || IsJapaneseOriginWord(part) || JapaneseWords.Contains(part))) return false;
                }
                else if (!anySpelling || japanese && !joined) return false;
            }
        }
        return true;
    }

    /// <summary>- を長音 ー と読んだ読み (repo-to = れぽーと)。どこかがローマ字として読めなければ null (my-note)。</summary>
    private string? ReadingWithLongVowels(string chunk)
    {
        var parts = chunk.Split('-');
        var readings = parts.Select(_romaji.AnalyzeFragment).ToList();
        return Enumerable.Range(0, parts.Length).All(k => parts[k].Length == 0 || ReadsAsJapanese(readings[k])) ? string.Join('ー', readings.Select(KanaOf)) : null;
    }

    private static string KanaOf(RomajiAnalysis analysis) => analysis.Kana + (analysis.Partial == "n" ? "ん" : "");

    /// <summary>
    /// 名前 [start, dot) が、今の区切りで英単語とかなにきれいに分かれる 1 続きの綴りか (commit|した・いま|build|した・test|でーた・5がつの|report・pr をだした・しりょうv2)。
    /// 今も読める文なので、名前と見ない。読めない英字が残る綴り (install|えr) は分かれるとみない。
    /// </summary>
    private bool SplitsIntoWordsAndKana(IReadOnlyList<CompositionUnit> units, int start, int dot, DetectionLevel level)
    {
        for (var k = start; k < dot; k++) if (!units[k].Raw.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
        // . まで渡す (後ろに . が続くときの区切りにする)。. の後ろが無いので、ここで名前.拡張子 は探さない
        var segments = Segment([.. units.Skip(start).Take(dot + 1 - start)], "", precedingEnglish: true, level: level, final: true);
        var words = segments.Where(s => s.Raw != ".").Select(s => (s.IsEnglish, Raw: s.Raw.TrimEnd('.'), Kana: KanaAndAbbreviation().Match(s.Kana.TrimEnd('。', '．', '.')))).ToList();
        // 3 文字の英単語も文の一部と見る所: 後ろが 2 文字以上の日本語 (tab|かくにん。how|と・zip|ふぃぇ は名前の howto・zipfile) か、前がよく使う 3 文字以上の語 (しりょう|doc。しゅ|til は名前の shutil)
        bool BesideJapanese(int k) =>
            k + 1 < words.Count && words[k + 1] is { IsEnglish: false, Kana: { Length: >= 2 } next } && !next.Value.Any(c => c is 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ') ||
            k > 0 && words[k - 1] is { IsEnglish: false, Kana: { Length: >= 3 } previous } && IsCommonReading(previous.Value);
        for (var k = 0; k < words.Count; k++)
        {
            var (isEnglish, raw, kana) = words[k];
            if (isEnglish ? !IsWordWithNumber(raw, BesideJapanese(k)) : !kana.Success || raw.StartsWith('-')) return false;
            // 英単語・略語のすぐ前の - は、その前が 1 つの語 (英単語・よく使う日本語) なら名前の - (man-|config・make-|pkg・しりょう-|final)、
            // そうでなければ長音 (はんどらー|list・さーばー|db)。- まで入れてよく使う語になるもの (えらー|script) は長音
            var abbreviation = kana.Groups["last"].Length;
            var (before, reading) = (raw[..^abbreviation], kana.Value[..^abbreviation]);
            if (!isEnglish && (k + 1 < words.Count || abbreviation > 0) && before.EndsWith('-') &&
                (IsBundledEnglishWord(before[..^1]) || IsCommonReading(reading[..^1])) && !IsCommonReading(reading)) return false;
        }
        // 版の付いた日本語の名前 (しりょう|v2)。その前が名前らしい綴り (memov2・demov2) なら名前
        if (words.Any(w => !w.IsEnglish && w.Kana.Groups["version"] is { Success: true } version && !IsNameLike(w.Raw[..^version.Length], anySpelling: true))) return true;
        // かなに読めた側も名前らしい英単語 (base|string・python|run) なら、英単語どうしの名前
        return words.Any(w => !w.IsEnglish && (w.Kana.Groups["first"].Success || w.Kana.Groups["last"].Success)) ||
            words.Any(w => w.IsEnglish) && words.Any(w => !w.IsEnglish && !IsNameLike(w.Raw, anySpelling: false));
    }

    /// <summary>
    /// 英単語か、英単語・1 文字・rev・ver に数字が付いたもの (report・test2・v2・rev2)。- が残る区切り (test-|けっか) は違う。
    /// 3 文字までの語は同梱の英単語の一覧に無いものが多く、今の区切りはスペルチェッカーの答えで英語にしている (tab・mtg)。母音の無い略語と、日本語の隣 (besideJapanese) では、ここでも聞く。
    /// </summary>
    private bool IsWordWithNumber(string raw, bool besideJapanese) => raw.Trim("0123456789".ToCharArray()) is var word && !raw.Contains('-') &&
        (word.Length <= 1 || word is "rev" or "ver" || IsKnownEnglishWord(word) || IsBundledEnglishWord(word) ||
         (besideJapanese || !word.Any(c => c is 'a' or 'i' or 'u' or 'e' or 'o')) && IsSpellWord(word));

    /// <summary>
    /// かなだけか、番号・母音の無い略語 1 つにかなが続く読み (5がつの・v2の・prをだした)。長音の語の後ろなら略語で終わってもよい (さーばーdb。うちls は違う)。版で終わってもよい (しりょうv2)。
    /// よく使う名前で同じ形になる wsgi・stdio は <see cref="ExtraNames"/> にある。
    /// </summary>
    [GeneratedRegex(@"\A(?:[a-z][0-9]+)?[ぁ-ー0-9]*(?:(?<first>[b-df-hj-np-tv-z]{2,})[ぁ-ー]+|(?<=ー.*)(?<last>[b-df-hj-np-tv-z]{2,})|(?<=[ぁ-ー])(?<version>[a-z][0-9]+))?\z")]
    private static partial Regex KanaAndAbbreviation();

    /// <summary>
    /// コマンドの後ろで打ち間違いを直した綴り right が、日本語か (encoder → encode・sendable → sendanle は違う)。
    /// です・ます などの終わりか、よく使う 4 文字以上の語の読み (おうしん。短い語は imp → imo のように名前と紛れる) か、
    /// 次に打った - を長音と読んで、よく使う語の頭になるもの (komyunithi|- = こみゅにてぃー)。
    /// </summary>
    internal bool IsJapaneseFix(string right, char next)
    {
        if (EndsPolitely(right)) return true;
        var reading = KanaOf(_romaji.AnalyzeFragment(right));
        if (reading.Length >= 4 && IsCommonReading(reading)) return true;
        if (next != '-') return false;
        var found = Array.BinarySearch(JapaneseReadings.Value, reading + "ー", StringComparer.Ordinal);
        return found >= 0 || ~found < JapaneseReadings.Value.Length && JapaneseReadings.Value[~found].StartsWith(reading + "ー", StringComparison.Ordinal);
    }

    /// <summary>
    /// コマンドの後ろで直しを確定まで待った綴りの後ろ rest (.vue・/main・_test.js) が名前の続きで、直した綴り right も日本語にならないか。
    /// それなら直さない (一覧に無い拡張子の package_finder.vue が、Enter で package_finde.vue に変わるのは気づきにくい)。
    /// 文の続き (.tsugiha…・.commitshite・_eigyou) か、直すと文の終わりの形 (〜した・〜って) や、よく使う語と付属語だけ (じかん・けいか|は) になるものは、今までどおり直す。
    /// </summary>
    internal bool KeepsNameSpelling(string right, string rest)
    {
        var word = NameRest().Match(rest).Value;
        if (word.Length == 0 || IsJapaneseFix(right, word[0]) || PlainEnding().IsMatch(right) || IsCommonJapanese?.Invoke(right) == true) return false;
        var parts = word.Split(['.', '-', '_', '/'], StringSplitOptions.RemoveEmptyEntries);
        // 一覧の拡張子 (.log) が続くのに名前と見なかった綴りは、文 (わかった。logを…)
        if (word[0] == '.' && parts.Length > 0 && IsNameExtension(parts[0])) return false;
        bool LooksEnglish(string part) => !ReadsAsJapanese(_romaji.Analyze(part)) || IsBundledEnglishWord(part);
        // . があれば、最後が拡張子らしい短い綴りのときだけ (次の文の .commitshite は違う)。日本語の文は、_ や / では終わらない
        return word.Contains('.') ? parts.Length > 0 && parts[^1].Length <= 5 && LooksEnglish(parts[^1]) : word is "_" or "/" || parts.Any(LooksEnglish);
    }

    /// <summary>くだけた文の終わり (わかった・やって・した・みて・ない・たい・する・だよ)。</summary>
    [GeneratedRegex("(?:tta|tte|sh?ita|sh?ite|mite|nai|tai|suru|dayo|dane)\\z")]
    private static partial Regex PlainEnding();

    /// <summary>綴りのすぐ後ろの、名前の続きになる文字 (. - _ / で始まり、小文字・数字と . - _ / が続く所まで)。</summary>
    [GeneratedRegex(@"\A[0-9]*[-._/][-._/a-z0-9]*")]
    private static partial Regex NameRest();

    /// <summary>打ち間違いを直した綴り right が、ローマ字としても読める名前か (imager.py を直した image)。1 字違いの名前には気づきにくいので、直さない。</summary>
    internal bool IsReadableName(string right) =>
        _romaji.AnalyzeFragment(right) is var analysis && ReadsAsJapanese(analysis) && !IsCommonReading(KanaOf(analysis)) && IsNameLike(right, anySpelling: false);

    /// <summary>よく使う日本語の語の読みか (readings.txt・brands.txt)。</summary>
    private static bool IsCommonReading(string kana) => Array.BinarySearch(JapaneseReadings.Value, kana, StringComparer.Ordinal) >= 0;

    /// <summary>ローマ字として最後まで読めるか (最後の n は ん)。</summary>
    private static bool ReadsAsJapanese(RomajiAnalysis analysis) => analysis is { IsValid: true, Partial: "" or "n" };

    /// <summary>
    /// 小文字で打った一覧の拡張子・ドメイン (txt・md・com) か、それに子音 1〜2 字が付いたもの (json|l・xls|m・md|x) で、日本語として最後まで読めないものか。
    /// 大文字 (めも。PDFを) は文の続きとみる。
    /// </summary>
    private bool IsNameExtension(string label)
    {
        if (label.All(char.IsAsciiLetter) && ReadsAsJapanese(_romaji.Analyze(label))) return false;
        if (SplitStems.Contains(label)) return true;
        for (var length = 2; length < label.Length; length++)
        {
            var (listed, rest) = (label[..length], label[length..]);
            // 笑いの w は何文字でも (memo.pdfwww)
            var consonants = rest.Length <= 2 && rest.All(c => char.IsAsciiLetterLower(c) && c is not ('a' or 'i' or 'u' or 'e' or 'o')) || rest.All(c => c == 'w');
            if (consonants && SplitStems.Contains(listed) && !JoinsAsSokuon(listed, rest)) return true;
        }
        return false;
    }

    /// <summary>拡張子の最後の字が、次の字と っ になって日本語として読めるか (ne|tto = ねっと、ba|tto = ばっと)。</summary>
    private bool JoinsAsSokuon(string extension, string rest) =>
        rest.Length > 0 && rest[0] == extension[^1] && ReadsAsJapanese(_romaji.Analyze(extension[..^1]));

    /// <summary>
    /// dot の . の後ろが拡張子なら、その終わり (単位の位置。後ろの助詞は含まない)。違えば -1。
    /// 助詞の後ろに次の 名前.拡張子 が続く (png|to|note.txt) なら、nextName にその始まりを入れる。
    /// </summary>
    private int ExtensionEnd(IReadOnlyList<CompositionUnit> units, int dot, string pending, bool final, out int nextName)
    {
        nextName = -1;
        var n = units.Count;
        var first = dot + 1;
        var labelEnd = first;
        while (labelEnd < n && units[labelEnd].Raw.Length > 0 && units[labelEnd].Raw.All(char.IsAsciiLetterOrDigit)) labelEnd++;
        var typing = labelEnd == n ? pending : "";
        var label = Raw(units, first, labelEnd) + typing;
        var dotAfterLabel = labelEnd < n && IsDot(units[labelEnd]);

        // 2 つ目の . へつなぐのは、手前が数字だけか、決めた短い語・拡張子のときだけ (memo.test.ts・memo.txt.bak)。v2.0にしました。logを… はつながない
        if (dotAfterLabel && label.Length > 0 && (label.All(char.IsAsciiDigit) || MiddleLabels.Contains(label) || IsNameExtension(label)))
        {
            if (ExtensionEnd(units, labelEnd, pending, final, out nextName) is var longer and > 0) return longer;
            nextName = -1;
        }
        // . の後ろの英字が最後まで日本語として読める (めも。ついか) なら、文頭の日本語。まるごと英単語 (component・common) なら、その頭の拡張子 (com) では切らない
        if (label.Length == 0 || label.All(char.IsAsciiLetter) && (ReadsAsJapanese(_romaji.Analyze(label)) || !IsNameExtension(label) && IsBundledEnglishWord(label))) return -1;

        // 名前.拡張子 + 助詞 + 次の 名前.拡張子 (image.png|to|note.txt)
        for (var k = first + 1; dotAfterLabel && labelEnd + 1 < n && k < labelEnd; k++)
        {
            if (!IsNameExtension(Raw(units, first, k))) continue;
            for (var next = k + 1; next < labelEnd; next++)
            {
                var name = Raw(units, next, labelEnd);
                if (!TrailingParticles.Contains(Raw(units, k, next)) || name.Any(char.IsAsciiLetterUpper) || !IsNameLike(name, anySpelling: false)) continue;
                nextName = next;
                return k;
            }
        }

        // 打ちかけの子音だけの拡張子 (py・sh・js)。1 文字の c・h は ちょ・は の打ちかけかもしれないので、打ち終わりだけ
        if (labelEnd == first) return IsNameExtension(label) && (final || label.Length >= 2) ? n : -1;

        // 後ろの助詞との切れ目は、英語の名前と同じ決まり (DotSuffixEnd) に任せる。2 つ目の . へつながないよう、この 1 つ分だけを渡す
        var part = labelEnd == n ? units : units.Take(labelEnd).ToList();
        int Checked(int end, string tail) =>
            end > first && Raw(units, first, end) + (end == n ? tail : "") is var extension && IsNameExtension(extension) && !JoinsAsSokuon(extension, label[extension.Length..]) ? end : -1;
        if (Checked(DotSuffixEnd(part, first, typing, final || labelEnd < n), typing) is var found and > 0)
        {
            // ドメインの後ろのパス (github.com/foo) は、今までどおり続けて英字
            return found == labelEnd && labelEnd < n && units[labelEnd].Raw == "/" ? Math.Max(found, DotSuffixEnd(units, first, pending, final)) : found;
        }
        if (typing.Length == 0) return -1;

        // 拡張子の後ろの打ちかけの子音 (memo.txt|w・memo.txt|wo|h) で、名前をかなに戻さない。打ち終わりも同じにして、見えていたとおりに確定する
        for (var length = label.Length - 1; length >= 2; length--)
        {
            if (IsNameExtension(label[..length]) && !JoinsAsSokuon(label[..length], label[length..]) && _romaji.AnalyzeFragment(label[length..]) is { IsValid: true, Kana: "" }) return n;
        }
        return Checked(DotSuffixEnd(part, first, "", true), "");
    }
}
