// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using System.Text.RegularExpressions;
using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>
/// 変換ボックスの中身のうち、どこを英字のまま見せるかを決める。
///
/// 日本語入力中に google と打って「ごおｇぇ」になるのを防ぐのが目的。英語かどうかは区間ごとに判定するので、
/// 「きょうは google」なら google の部分だけが英字になる。区間の区切りはかな 1 音の境目だけ。
/// 未確定のうちは何度でも表示を作り直せるので、ここでの判定は IME 自動切替より積極的でよいが、
/// 既定は日本語で、英語と判断できる根拠があるときだけ英字にする。
/// </summary>
public sealed partial class CompositionDetector
{
    private readonly RomajiDetector _romaji;
    private readonly DictionaryDetector _japanese;
    private readonly EnglishDetector _english;
    private readonly TypoDetector _typo;
    private readonly ProperNouns _proper;
    private readonly KanaDetector? _kana;

    /// <summary>ローマ字としても読める、よく使う拡張子 (Meltype.ace、setup.ini)。読めない拡張子 (dll、json) は一覧に無くても英字のまま。</summary>
    private static readonly HashSet<string> FileExtensions =
    [
        "a", "ace", "ada", "ado", "ann", "ape", "ase", "dae", "di", "do", "fifo", "fon", "geo", "go", "ifo", "ii", "ini", "ino", "ipa", "iso", "jade", "ko",
        "ma", "metadata", "midi", "mime", "mo", "mobi", "o", "oga", "ora", "oso", "otio", "po", "pyo", "ra", "re", "rego", "rei", "resi", "ru", "sami",
        "so", "suo", "tese", "ufo", "vue", "gcno", "gcda", "tga",
        // 末尾が助詞・日本語の打ち間違いに見える拡張子 (l|ha、acc|de、benco|de、sarif、shacl)
        "lha", "accde", "bencode", "sarif", "shacl", "afphoto", "ssa", "tta", "mka", "rda", "usda",
    ];

    /// <summary>
    /// 助詞の前で名前を分けるときに、拡張子・ドメインとみなすよく使う名前 (読めない拡張子の一覧)。ここに無い読めない短い語 (gc・t) は、助詞だけが続いても分けない。
    /// (Mac 版で追加: 本家の PR #267 は名前全体を英字にしてしまい、readme.md|を、amazon.co.jp|で のような助詞が日本語にならなかった)
    /// </summary>
    private static readonly HashSet<string> SplitStems =
    [
        "txt", "pdf", "json", "md", "html", "htm", "css", "js", "ts", "tsx", "jsx", "py", "rs", "rb", "php", "java", "kt", "swift", "cpp", "hpp", "cs", "sh", "bat", "ps1",
        "yml", "yaml", "toml", "xml", "csv", "tsv", "log", "sql", "lua", "dart", "scala", "ex", "exs", "zig", "zip", "gz", "tar", "tgz", "7z", "rar", "mp3", "mp4", "mov", "avi", "mkv", "wav", "flac", "aac", "m4a",
        "png", "jpg", "jpeg", "gif", "svg", "webp", "psd", "prproj", "aep", "srt", "ass", "vtt", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "rtf", "exe", "dll", "msi",
        "dmg", "pkg", "apk", "img", "bak", "tmp", "cfg", "conf", "lock", "env", "tv", "jp", "com", "net", "org", "io", "dev", "app",
        "c", "h", "m", "r", "ai",
    ];

    internal static readonly HashSet<string> DomainSuffixes = ["ai", "app", "au", "biz", "ca", "cn", "co", "com", "de", "dev", "edu", "eu", "fr", "gg", "gov", "info", "in", "io", "jp", "kr", "me", "net", "org", "uk", "us", "xyz"];

    public CompositionDetector(RomajiDetector romaji, DictionaryDetector japanese, EnglishDetector english, TypoDetector typo, ProperNouns? proper = null,
        KanaDetector? kana = null)
    {
        _kana = kana;
        _romaji = romaji;
        _japanese = japanese;
        _english = english;
        _typo = typo;
        _proper = proper ?? new ProperNouns();
    }

    private sealed record DefaultAssets(
        DictionaryDetector Japanese,
        ProperNouns Proper,
        EnglishDetector English,
        TypoDetector Typo,
        KanaDetector Kana,
        string[] JapaneseModeWords);

    private static readonly Lazy<DefaultAssets> EmbeddedAssets = new(() =>
    {
        var romaji = new RomajiDetector();
        var japaneseWords = DictionarySource.Load("japanese.txt", null).ToList();
        var japanese = new DictionaryDetector(japaneseWords, romaji);
        var proper = ProperNouns.Load(null);
        var english = new EnglishDetector(DictionarySource.Load("english.txt", null).Concat(proper.LowercaseWords));
        var modeWords = DictionarySource.Load("japanese-mode.txt", null).ToArray();
        return new DefaultAssets(japanese, proper, english, new TypoDetector(japanese.Words), new KanaDetector(japaneseWords, romaji), modeWords);
    });

    private static bool HasAnyUserDictionary(string? userDictionaryDirectory) =>
        userDictionaryDirectory is not null &&
        (File.Exists(Path.Combine(userDictionaryDirectory, "japanese.txt")) ||
         File.Exists(Path.Combine(userDictionaryDirectory, "english.txt")) ||
         File.Exists(Path.Combine(userDictionaryDirectory, "propernouns.txt")) ||
         File.Exists(Path.Combine(userDictionaryDirectory, "japanese-mode.txt")));

    public static CompositionDetector CreateDefault(string? userDictionaryDirectory = null)
    {
        if (!HasAnyUserDictionary(userDictionaryDirectory))
        {
            var assets = EmbeddedAssets.Value;
            var shared = new CompositionDetector(new RomajiDetector(), assets.Japanese, assets.English, assets.Typo, assets.Proper, assets.Kana);
            foreach (var word in assets.JapaneseModeWords) shared.KanaInJapaneseModeWords.Add(word);
            return shared;
        }
        var romaji = new RomajiDetector();
        var japaneseWords = DictionarySource.Load("japanese.txt", userDictionaryDirectory).ToList();
        var japanese = new DictionaryDetector(japaneseWords, romaji);
        var proper = ProperNouns.Load(userDictionaryDirectory);
        var english = new EnglishDetector(DictionarySource.Load("english.txt", userDictionaryDirectory).Concat(proper.LowercaseWords));
        var detector = new CompositionDetector(romaji, japanese, english, new TypoDetector(japanese.Words), proper, new KanaDetector(japaneseWords, romaji));
        // 設定「日本語入力中は一覧の語をかなで変換する」(本家 #1023) の語。ユーザー辞書の japanese-mode.txt も足せる。
        foreach (var word in DictionarySource.Load("japanese-mode.txt", userDictionaryDirectory)) detector.KanaInJapaneseModeWords.Add(word);
        return detector;
    }

    /// <summary>
    /// 語 (lower) に後ろの 1 音 (最初の母音まで) を足した読みが、よく使う日本語の語 (readings.txt)・ブランド名 (brands.txt) の頭になるか
    /// (main + do = まいんど = マインド、main + ku = まいんく = マインクラフト)。english-readable.txt の語でも、そう続くときは英語にしない (Q11)。
    /// </summary>
    private bool ContinuesJapaneseWord(string lower, string? next)
    {
        if (string.IsNullOrEmpty(next)) return false;
        var mora = new StringBuilder();
        var vowel = false;
        foreach (var c in next)
        {
            if (!char.IsAsciiLetter(c)) break;
            mora.Append(char.ToLowerInvariant(c));
            if (char.ToLowerInvariant(c) is 'a' or 'i' or 'u' or 'e' or 'o') { vowel = true; break; }
        }
        return vowel && StartsJapaneseReading(lower + mora);
    }

    /// <summary>
    /// english-readable.txt の語のうち、日本語のすぐ後ろでは英語にしない語。読みの頭 (まい) が、日本語の語の終わり (うまい・あまい・せまい) と
    /// つながってしまう (umaindesu = うまいんです、kumainda = くまいんだ)。英語にするのは、入力の先頭 (mainni)・英語の後ろ (gitmainni・origin/main) だけ。
    /// 同じ入力の中の日本語や、かな側の記号 (`main`・(main)・。) の後ろでは今までどおりかな。入力の先頭は、前に確定した文 (前の行) が日本語でも英語にする
    /// (前の行が日本語の TextEdit で mainnima-ji が まいんに → mine に になっていた。Q11 の実機確認)。
    /// </summary>
    // code・cache (要件 038): c 綴りの日本語 (tacodesu = たこです、chocodesu = ちょこです) を守るため、日本語のすぐ後ろでは英語にしない。
    private static readonly HashSet<string> NotAfterJapanese = new(StringComparer.Ordinal) { "main", "domain", "data", "code", "cache" };

    /// <summary>ローマ字 letters の読みで始まる、よく使う日本語の語・ブランド名があるか。</summary>
    private bool StartsJapaneseReading(string letters) => ReadingOf(letters) is { } head && StartsJapaneseReadingKana(head);

    private static bool StartsJapaneseReadingKana(string head)
    {
        var readings = JapaneseReadings.Value;
        var index = Array.BinarySearch(readings, head, StringComparer.Ordinal);
        if (index < 0) index = ~index;
        return index < readings.Length && readings[index].StartsWith(head, StringComparison.Ordinal);
    }

    /// <summary>ローマ字の読み (最後の n は ん)。最後まで読めなければ null。</summary>
    private string? ReadingOf(string letters)
    {
        var analysis = _romaji.AnalyzeFragment(letters);
        if (!analysis.IsValid || analysis.Partial is { Length: > 0 } and not "n") return null;
        return analysis.Kana + (analysis.Partial == "n" ? "ん" : "");
    }

    /// <summary>よく使う日本語の語の読み (readings.txt) とブランド名の読み (brands.txt) を、並べたもの。</summary>
    private static readonly Lazy<string[]> JapaneseReadings = new(() =>
    {
        var words = new SortedSet<string>(StringComparer.Ordinal);
        // まいんち (毎日のくだけた形) は readings.txt に無いので足す
        words.Add("まいんち");
        foreach (var file in new[] { "readings.txt", "brands.txt" })
        {
            foreach (var rawLine in DictionarySource.ReadEmbedded(file).Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var reading = line.Split([' ', '\t'], 2)[0];
                if (reading.Length > 0 && reading[0] is >= 'ぁ' and <= 'ゖ') words.Add(reading);
            }
        }
        return [.. words];
    });

    /// <summary>入力の中で 1 語として完結している代名詞 (それ・これ・あれ・どれ・かれ・だれ)。</summary>
    private static readonly HashSet<string> PronounsBeforeParticle = new(StringComparer.Ordinal) { "それ", "これ", "あれ", "どれ", "かれ", "だれ" };

    private static readonly HashSet<string> PronounHeads = new(StringComparer.Ordinal) { "so", "ko", "a", "do", "ka", "da" };

    /// <summary>かなの並び (英字と、伸ばす音の -) だけの単位か。</summary>
    private static bool IsKanaRun(string raw) => raw.Length > 0 && raw.All(c => char.IsAsciiLetter(c) || c == '-');

    /// <summary>
    /// 区間 [start, end) が english-readable.txt の語 (remote) で、先頭の れ の前が代名詞の頭の音 (そ|れ = それ) で、その語の途中の単位が助詞 (も)、
    /// 助詞の後ろ (て|いしゅつ = ていしゅつ) が 2 音以上の日本語の語の頭になるか (soremoteishutsu = それも + 提出)。要件 039。
    /// 代名詞は、入力の先頭・空白や記号の後ろにあるときだけ (語として完結しているとき)。かな の後ろ (やまだ|れもて の だれ、きょうも|それもて) は、
    /// 辞書に無い語 (ももこ・ともか) の途中かもしれず、辞書の照合では塞ぎきれないので、日本語の語 + remote のまま (安全側)。要件 039 の R6・R6b・R6c。
    /// </summary>
    private bool ReadableWordSplitsIntoJapanese(IReadOnlyList<CompositionUnit> units, int start, int end, string pending)
    {
        // 安い条件で先に返す (打つたびに全部の区間を調べるので、文字列を作る前に見る)
        if (start < 1 || end - start < 3 || units[start].Raw != "re" || !PronounHeads.Contains(units[start - 1].Raw)) return false;
        if (start >= 2 && IsKanaRun(units[start - 2].Raw)) return false;
        var n = units.Count;
        if (!ReadableEnglish.Value.ContainsWord((Raw(units, start, end) + (end == n ? pending : "")).ToLowerInvariant())) return false;
        for (var k = start + 1; k < end - 1; k++)
        {
            if (!IsParticle(units[k].Raw) || ReadingOf(Raw(units, start - 1, k)) is not { } word || !PronounsBeforeParticle.Contains(word)) continue;
            var rest = new StringBuilder();
            for (var m = k + 1; m < n && units[m].Raw.Length > 0 && units[m].Raw.All(char.IsAsciiLetter); m++) rest.Append(units[m].Raw);
            if (rest.Length > 0 && Enumerable.Range(k + 1, n - k - 1).All(m => units[m].Raw.Length > 0 && units[m].Raw.All(char.IsAsciiLetter))) rest.Append(pending);
            var analysis = _romaji.AnalyzeFragment(rest.ToString().ToLowerInvariant());
            if (analysis.IsValid && analysis.Kana.Length >= 2 && StartsJapaneseReadingKana(analysis.Kana)) return true;
        }
        return false;
    }

    /// <summary>english-readable.txt の語か (ローマ字として最後まで読めても英語にする語)。</summary>
    public bool IsReadableEnglishWord(string lower) => ReadableEnglish.Value.ContainsWord(lower);

    /// <summary>english-readable-head.txt の語か (入力の先頭と英語の後ろでだけ英語にする語)。</summary>
    internal bool IsHeadOnlyEnglishWord(string lower) => HeadOnlyEnglish.Value.ContainsWord(lower);

    private static readonly Lazy<WordList> ReadableEnglish = new(() =>
    {
        var list = new WordList();
        foreach (var word in DictionarySource.Load("english-readable.txt", null)) list.Add(word);
        foreach (var word in DictionarySource.Load("english-readable-head.txt", null)) list.Add(word);
        return list;
    });

    /// <summary>english-readable-head.txt の語 (cope・reason)。綴りが日本語の途中 (これ|遊んで) によく現れるので、入力の先頭と英語の後ろでだけ英語にする (要件 176)。</summary>
    private static readonly Lazy<WordList> HeadOnlyEnglish = new(() =>
    {
        var list = new WordList();
        foreach (var word in DictionarySource.Load("english-readable-head.txt", null)) list.Add(word);
        return list;
    });

    /// <summary>
    /// english-readable-particle.txt の語 (bike・sedan)。入力の先頭 (か英語のすぐ後ろ) で、すぐ後ろに助詞が続くときだけ英語にする (要件 180)。
    /// 日本語の語 (さけ・ひで) と、助詞まで含めて日本語になる綴り (site|ha = しては) は入れていない。
    /// </summary>
    private static readonly Lazy<WordList> EnglishBeforeParticle = new(() =>
    {
        var list = new WordList();
        foreach (var word in DictionarySource.Load("english-readable-particle.txt", null)) list.Add(word);
        return list;
    });

    /// <summary>english-before-ha.txt の語 (onions・music)。入力の先頭で は が続くときは、しゃ・ちゃ にまとめずに 英単語 + は と読む (要件 199)。</summary>
    private static readonly Lazy<WordList> EnglishBeforeHa = new(() =>
    {
        var list = new WordList();
        foreach (var word in DictionarySource.Load("english-before-ha.txt", null)) list.Add(word);
        return list;
    });

    private static readonly string[] ChinaAsJapanese = ["nodes", "gare", "gashit", "gasit", "gasana"];
    private static readonly string[] WokeAsJapanese = ["toba", "gashi", "gasi", "gasu"];

    /// <summary>english-before-ha.txt の語か。</summary>
    internal bool IsEnglishBeforeHaWord(string lower) => EnglishBeforeHa.Value.ContainsWord(lower);

    /// <summary>n を除いた残り (vim・vm・map) も英字として打つ語。日本語のすぐ後ろの n は、前の語の ん (にほん|map) かもしれない (要件 181)。</summary>
    private static readonly HashSet<string> NamesAfterFinalN = new(StringComparer.Ordinal) { "nvim", "nvm", "nmap" };

    /// <summary>
    /// 単位 i から始まる word (nmap) が、日本語のすぐ後ろにあり、n を前の語の ん から取っているかもしれないか (nihon|map)。
    /// をん と続く日本語は無いので、を の後ろ (korewo|nvim) は除く。英字と覚えた語も、今までどおり英字。
    /// </summary>
    private bool TakesFinalN(IReadOnlyList<CompositionUnit> units, int i, string word) =>
        i > 0 && word[0] == 'n' && NamesAfterFinalN.Contains(word) &&
        IsKanaRun(units[i - 1].Raw) && units[i - 1].Kana != "を" && Memory?.Get(word) is not true;

    /// <summary>
    /// 綴りの頭が助詞に読める語 (ga|te = が手、no|te = の手、no|un = の運、de|an = で案) か。日本語や英語を確定したすぐ後ろ・英語のすぐ後ろでは、
    /// 助詞から打ち始めた続き (彼 → gateniireta = が手に入れた、github|de|vote) なので英語にしない (要件 180)。
    /// </summary>
    private static bool StartsLikeParticle(string lower) => Detection.DictionaryDetector.StartsWithParticle(lower) is not null;

    /// <summary>
    /// 頭が助詞に読める語のうち、日本語や英語を確定したすぐ後ろ (前の行が日本語のときの行頭も) でも英語にする語 (昨日の|mouse|no。要件 182)。
    /// の手 (note)・が目 (game)・と県 (token) のように、助詞 + よく使う日本語になる語は入れない。
    /// </summary>
    private const string EnglishAfterCommitted = "mouse";

    /// <summary>mouse に続くと日本語になる綴り: もう背が高い・もう背伸び・も失せにくい・も失せ物・申せと言う・もう瀬戸際・もうせがまれ (要件 182)。</summary>
    private static readonly string[] JapaneseAfterMouse =
        ["gataka", "gahiku", "ganobi", "hataka", "hahiku", "hanobi", "notaka", "nohiku", "nobi", "nobasu", "nobashi", "nobasi", "nobasa", "nobase", "nobaso", "wonoba", "womuku", "womuke", "womuki", "womui",
         "nikui", "mono", "hashina", "hasina", "moshina", "mosina", "hashimase", "hasimase", "moshimase", "mosimase", "toiu", "toitt", "toieba", "toiwa", "toiima", "tonoko",
         "togiwa", "tomono", "tonaika", "motare", "gamana", "gamare", "ganda", "gande", "gannda", "gannde"];

    private static readonly string[] TwoUnitParticles = ["kara", "made", "yori", "dake"];

    /// <summary>
    /// 区間の次の 1 単位。先頭の english-readable-particle.txt の語の後ろだけは、2 単位の助詞 (bike|kara) を助詞と分かるように 2 単位をつなげる
    /// (1 単位目の ka だけでは、日本語の続きと区別できない)。
    /// </summary>
    private static string NextAfter(IReadOnlyList<CompositionUnit> units, SpanTable table, int i, int j, string pending)
    {
        var n = units.Count;
        if (i == 0 && j + 1 < n && units[j].Raw + units[j + 1].Raw is var two && TwoUnitParticles.Contains(two) && EnglishBeforeParticle.Value.ContainsWord(table.Raw(i, j))) return two;
        // 日本語になる続き (mouse|nobi、china|gare、woke|toba) は、4 単位先まで見ないと助詞 (mouse|no) と区別できない
        if (i == 0 && j + 1 < n && table.Raw(i, j) is EnglishAfterCommitted or "china" or "woke") return string.Concat(units.Skip(j).Take(4).Select(u => u.Raw)) + (j + 4 >= n ? pending : "");
        return units[j].Raw + (j + 1 == n ? pending : "");
    }

    /// <summary>english-readable-particle.txt の語 lower の後ろに助詞 (next の頭) が続き、日本語の語の頭にはならないか。before は前が英語か (IsEnglishSpanCore と同じ)。</summary>
    private bool IsEnglishBeforeParticle(string lower, string? next, int before, bool startOfInput) =>
        lower.Length >= 4 && next is { Length: > 0 } && (startOfInput || before > 0) && EnglishBeforeParticle.Value.ContainsWord(lower) &&
        !(StartsLikeParticle(lower) && (before != 0 || !startOfInput) && !(startOfInput && lower == EnglishAfterCommitted && !JapaneseAfterMouse.Any(j => next.StartsWith(j, StringComparison.OrdinalIgnoreCase)))) &&
        // infodemikku (インフォデミック) の途中
        !(lower == "info" && next.StartsWith("de", StringComparison.OrdinalIgnoreCase)) &&
        // mementomori (メメント・モリ) の途中 (要件 199)
        !(lower == "memento" && next.StartsWith("mo", StringComparison.OrdinalIgnoreCase)) &&
        // bodega (ボデガ)
        !(lower == "bode" && next.StartsWith("ga", StringComparison.OrdinalIgnoreCase)) &&
        // 血なので・血なのに・血なのか、血流れてる・血流してる、を蹴飛ばす・を汚す (前の文字が読めない欄の先頭)
        !(lower == "china" && (string.Concat(next.ToLowerInvariant().TakeWhile(char.IsAsciiLetter)) is "node" or "noni" or "noka" or "gasu" || ChinaAsJapanese.Any(j => next.StartsWith(j, StringComparison.OrdinalIgnoreCase)))) &&
        !(lower == "woke" && WokeAsJapanese.Any(j => next.StartsWith(j, StringComparison.OrdinalIgnoreCase))) &&
        (Detection.DictionaryDetector.StartsWithParticle(next.ToLowerInvariant()) is not (null or "wa") || TwoUnitParticles.Any(p => next.StartsWith(p, StringComparison.OrdinalIgnoreCase))) &&
        !ContinuesJapaneseWord(lower, next);

    /// <summary>english-readable-particle.txt の語か。</summary>
    internal bool IsEnglishBeforeParticleWord(string lower) => EnglishBeforeParticle.Value.ContainsWord(lower);

    /// <summary>
    /// english.txt の「日本語由来で英語としても使われる語」(sushi, anime, tofu …)。本家 Pull Request #317 と同じ読み方。
    /// </summary>
    private static readonly Lazy<HashSet<string>> JapaneseOriginWords = new(() =>
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var inSection = false;
        foreach (var line in DictionarySource.ReadEmbedded("english.txt").Split('\n'))
        {
            if (line.StartsWith("# ---", StringComparison.Ordinal))
            {
                inSection = line.Contains("日本語由来");
                continue;
            }
            if (!inSection || line.StartsWith('#')) continue;
            // 日本語由来の語の後ろに、同じ段落で続けて技術用語などを並べてあるので、空行までを読む
            if (line.Trim().Length == 0)
            {
                inSection = false;
                continue;
            }
            foreach (var word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) words.Add(word);
        }
        return words;
    });

    /// <summary>日本語由来で英語としても使われる語か (sushi, ramen)。英文の中に出てきても、日本語のつもりのことがある。</summary>
    public static bool IsJapaneseOriginWord(string lower) => JapaneseOriginWords.Value.Contains(lower);

    public RomajiDetector Romaji => _romaji;

    /// <summary>普通の英単語の判定に使う Windows のスペルチェッカー。null なら同梱の辞書だけ。</summary>
    public IWordChecker? SpellChecker { get; set; }

    /// <summary>ユーザーが英字 / かなに直して覚えた語 (自動の判定より優先する)。</summary>
    public LanguageMemory? Memory { get; set; }

    /// <summary>英字の並びが、ローマ字としてよく使う日本語になるか (kyouha = 今日は、tomato = とまと)。無ければ使わない。</summary>
    public Func<string, bool>? IsCommonJapanese { get; set; }

    /// <summary>
    /// 日本語入力中に、一覧の語 (<see cref="KanaInJapaneseModeWords"/>) を英語ではなく かな として変換するか (本家 #1023)。
    /// 既定は false (今までどおり)。英語の文の中 (前が英単語) とファイルの拡張子は、ON でも英字のまま。
    /// 英数 (直接入力) では変換ボックスを通らないので、この設定に関係なく英字で入る。
    /// </summary>
    public Func<bool> KanaInJapaneseMode { get; set; } = () => false;

    /// <summary>
    /// 英単語のすぐ後ろに続けて打った大文字の英字 (Koki Ogawa の Ogawa) を、日本語の文の中でも英語にするか (本家 #1039)。
    /// 既定は false (今までどおり、O|gawa のように 1 文字の大文字 + 助詞で始まる語に分かれる)。
    /// </summary>
    public Func<bool> KeepEnglishNameAfterEnglish { get; set; } = () => false;

    /// <summary>日本語入力中に かな として変換する語 (dictionaries/japanese-mode.txt)。CreateDefault が読み込む。</summary>
    public WordList KanaInJapaneseModeWords { get; } = new();

    public ProperNouns ProperNouns => _proper;

    /// <summary>
    /// 単位列 (+ 入力途中の子音) を英語区間と日本語区間に分ける。
    /// 先頭から見て、ある単位から始まる最長の「英語と言える」区間があればそこを英語にする。
    /// </summary>
    /// <param name="precedingEnglish">入力欄のキャレットの前の確定済みの文字が英語なら true、日本語なら false、分からなければ null。</param>
    /// <param name="followingEnglish">キャレットの後ろの文字が英語なら true、日本語なら false、分からなければ null。</param>
    /// <param name="level">判定の強さ。手動 (Manual) では Shift で打った大文字始まりの語だけを英語にする。</param>
    /// <param name="englishSentence">キャレットの前が英文 (空白で区切った英単語が 2 語以上続いて空白で終わる: "I want ")。
    /// 日本語の文の中の英単語 (GitHub の) より強い英語の根拠として扱う。</param>
    /// <param name="startsWord">先頭の単位が語の頭か (キャレットの前が無い・分からない・空白・開きの記号)。保護区間 (/tmp/foo・--no-install) は語の頭からだけ守る。
    /// 日本語を確定した直後の /fuka は語の頭ではない。<see cref="IsWordStartAfter"/> で決める。</param>
    /// <param name="precedingOpener">キャレットの前の文字が開きの記号ならその記号 (<see cref="OpenerBefore"/>)。保護区間の範囲を、対応する閉じの記号までにする。</param>
    /// <param name="afterNewline">キャレットの前が行頭か (最後の改行の後ろが空白・タブ・全角空白だけ。<see cref="IsNewlineAfter"/>)。前の行の英語は、オプションの「直前が英語」にしない。</param>
    /// <param name="codeApp">コード系アプリか。パスと、コマンドの後ろの 名前.拡張子 (要件 137) の見方が変わる。</param>
    /// <param name="afterCommand">コード系アプリで、キャレットの前が英語の語と空白か (cat |kekka.csv)。</param>
    /// <param name="precedingTail">キャレットの前の確定済みの文字列。英単語のすぐ後ろの made・demo を、前の語で決める (要件 147)。分からなければ null。</param>
    /// <param name="afterLetter">キャレットの前の文字が英字か (Zoom|deno)。すぐ後ろの deno を での と読む (要件 143)。</param>
    public IReadOnlyList<CompositionSegment> Segment(IReadOnlyList<CompositionUnit> units, string pending, bool? precedingEnglish = null, bool? followingEnglish = null,
        DetectionLevel level = DetectionLevel.Balanced, bool englishSentence = false, bool kanaInput = false, bool final = false, bool startsWord = true, string? precedingOpener = null, bool afterNewline = false, bool afterNumber = false,
        bool codeApp = false, bool afterCommand = false, string? precedingTail = null, bool afterLetter = false)
    {
        // 先頭の z + h/j/k/l の矢印 (zh = ←) は、英語かどうかを判定せず日本語の区間にする。
        // (macOS のスペルチェッカーは zh を英単語と答えるので、判定に回すと矢印が元の綴りに戻る。先頭の zhang・zlib は CompositionText が矢印を取り消して英字に戻す)
        var arrows = 0;
        while (!kanaInput && arrows < units.Count && CompositionText.IsArrowUnit(units[arrows])) arrows++;
        if (arrows > 0)
        {
            var arrowSegment = Japanese(units, 0, arrows, "");
            if (arrows == units.Count && pending.Length == 0) return [arrowSegment];
            // 矢印のあとは語の頭ではない (直前の単位が空白ではない)
            return [arrowSegment, .. Segment([.. units.Skip(arrows)], pending, precedingEnglish, followingEnglish, level, englishSentence, kanaInput, final, startsWord: false, afterNumber: afterNumber, codeApp: codeApp, precedingTail: precedingTail + arrowSegment.Kana)];
        }
        // 記号を混ぜて書く名前・略語 (B.o.B、U.S.A.、Chri$tian、Ke$ha) は、入力全体がその形のときだけ英字のまま 1 語にする (本家 #303・PR #315)。
        // 英単語に見えないので、FindSpans (日本語の打ちかけとして B.お。B などに区切る) や P29 の DotSuffixEnd には回さない。
        if (!kanaInput && level != DetectionLevel.Manual && Raw(units, 0, units.Count) + pending is var stylized && IsStylizedName(stylized))
        {
            return [new CompositionSegment(true, "", stylized)];
        }
        // notNames: 名前.拡張子 (要件 137) を探さない所
        List<CompositionSegment> Find(IReadOnlySet<int>? notNames)
        {
            var spans = FindSpansAfterUnits(units, pending, precedingEnglish, followingEnglish, level, englishSentence && precedingEnglish == true, kanaInput, final, startsWord: startsWord, precedingOpener: precedingOpener, afterNewline: afterNewline, afterNumber: afterNumber, codeApp: codeApp, afterCommand: afterCommand, notNames: notNames, precedingTail: precedingTail, afterLetter: afterLetter);
            // 英語の後ろの , . は半角にしたが、すぐ後ろに日本語が続いた (Ok,konnna → Ok、こんな) なら、日本語の文の句読点にして分け直す。
            return !kanaInput && PunctuationBeforeJapanese(units, spans) is { } japanesePunctuation
                ? FindSpansAfterUnits(units, pending, precedingEnglish, followingEnglish, level, englishSentence && precedingEnglish == true, kanaInput, final, japanesePunctuation, startsWord, precedingOpener, afterNewline, afterNumber, codeApp, afterCommand, notNames, precedingTail, afterLetter)
                : spans;
        }
        var segments = Find(null);
        if (kanaInput) return segments;
        if (segments.Any(s => s.FileName)) segments = LeaveNamesAlreadyEnglish(units, segments, Find);
        if (level != DetectionLevel.Manual) segments = HyphenBeforeEnglish(units, segments, startsWord);
        if (level != DetectionLevel.Manual) segments = LettersAfterBackslash(units, pending, segments);
        // 辞書にない英単語 (stackoverflow など) を最初から打っているなら全体を英語にする (カスタム表でしか読めない綴りは除く)。
        // 途中の区間 (… flow) だけを英語にすると「sたcこvえrflow」のようになってしまう。
        // ただし先頭が辞書の英単語として区切れている (github に push) ならその区切りを使う。
        var whole = Raw(units, 0, units.Count) + pending;
        if (level != DetectionLevel.Manual && SplitEnglishToEnglish(units, pending, whole, precedingEnglish, englishSentence) is { } toSplit) return toSplit;
        if (UnknownWordThenJapanese(units, pending, segments, level, whole) is { } split) return split;
        if (level != DetectionLevel.Manual && !segments[0].IsEnglish && !StartsWithYaBeforeEnglish(segments, precedingEnglish, englishSentence) && Memory?.Get(whole.ToLowerInvariant()) != false && IsUnknownEnglishWord(whole) && !IsTableOnlySpelling(whole))
        {
            return [new CompositionSegment(true, "", whole)];
        }
        return segments;
    }

    /// <summary>
    /// 記号を混ぜて書く名前・略語か (本家 #303・PR #315 の IsStylizedName を、Mac 版の Segment に合わせて狭めた)。次の 2 つだけ。
    /// ・英字 1 文字ずつを . でつないだ、大文字を含む略語 (B.o.B、U.S.A.、T.K.O.)。後ろに日本語が続く形 (U.S.A.no) は含まない。
    /// ・大文字で始まり、$ の両側に英字がある名前 (Chri$tian、Ke$ha、A$AP)。語末の $ (Kyou$) と先頭の $ ($100)・数字つき (1$) は含まない。
    /// どちらも入力全体 (変換ボックスの先頭から最後まで。空白は含まない) がその形のときだけ。数字・単位・ドメイン (10.5、No.5、example.com) は対象外。
    /// </summary>
    private static bool IsStylizedName(string token) =>
        token.Length >= 3 && token.IndexOfAny(['.', '$']) > 0 && // 1 キーごとに呼ばれるので、記号が無い入力はここで除く
        (token.Any(char.IsAsciiLetterUpper) && DottedLetters().IsMatch(token) ||
         char.IsAsciiLetterUpper(token[0]) && DollarName().IsMatch(token));

    [GeneratedRegex(@"^(?:[A-Za-z]\.)+[A-Za-z]\.?\z")]
    private static partial Regex DottedLetters();

    [GeneratedRegex(@"^[A-Za-z]+(?:\$[A-Za-z]+)+\z")]
    private static partial Regex DollarName();

    /// <summary>
    /// 要件 078: 語の頭 (入力の先頭で <paramref name="startsWord"/>、または空白・開きの記号の直後) の - 1 本が日本語の区間の最後にあり、
    /// すぐ後ろの区間が英字で始まる英語の区間なら、- を英語の区間の頭に移す (検索の除外 -sale が ーsale になっていた)。
    /// 語の判定は変えない (後ろが日本語の -ringo は ーりんご のまま)。-- (K78) と、語の途中の - (kyou-sale) は対象外。
    /// </summary>
    private static List<CompositionSegment> HyphenBeforeEnglish(IReadOnlyList<CompositionUnit> units, List<CompositionSegment> segments, bool startsWord)
    {
        List<CompositionSegment>? changed = null;
        var unit = 0;
        for (var s = 0; s < segments.Count; s++)
        {
            var remaining = segments[s].Raw.Length;
            while (unit < units.Count && remaining > 0)
            {
                remaining -= units[unit].Raw.Length;
                unit++;
            }
            // unit は区間 s の次の単位。区間 s の最後の単位 (unit - 1) が - で、区間 s がその単位で終わっているか
            var last = unit - 1;
            if (remaining != 0 || last < 0 || units[last].Raw != "-" || segments[s].IsEnglish || s + 1 >= segments.Count) continue;
            var next = segments[s + 1];
            if (!next.IsEnglish || next.Raw.Length == 0 || !char.IsAsciiLetter(next.Raw[0])) continue;
            if (!(last == 0 ? startsWord : IsWordBoundaryRaw(units[last - 1].Raw))) continue;
            var japanese = segments[s];
            var kana = units[last].Kana;
            if (!japanese.Raw.EndsWith('-') || !japanese.Kana.EndsWith(kana, StringComparison.Ordinal)) continue;
            changed ??= [.. segments];
            var at = s + (changed.Count - segments.Count);
            changed[at + 1] = next with { Raw = "-" + next.Raw };
            if (japanese.Raw.Length == 1) changed.RemoveAt(at);
            else changed[at] = japanese with { Raw = japanese.Raw[..^1], Kana = japanese.Kana[..^kana.Length] };
        }
        return changed ?? segments;
    }

    /// <summary>
    /// 要件 079: 日本語の区間の中の \ のすぐ後ろに続く英字 (LaTeX のコマンド \sin・\to・\mu・\frac) を、ローマ字として読めても英字の区間に分ける
    /// (\しん・\と・\fらc になっていた)。範囲は英字だけの単位が続く所まで (区間の最後まで英字なら、打ちかけの英字も含む: \sin の n、\n)。
    /// 前から英語の区間 (\alpha) と、後ろの記号・数字・空白には手を入れない。英語の語の後ろに続く英字 (\right|arrow、\alpha|wo) は同じ並びなので英字にする。
    /// 区間分けの後で分けるので、後ろの記号の幅は今までどおり。
    /// </summary>
    private static List<CompositionSegment> LettersAfterBackslash(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments)
    {
        static bool IsLetters(string raw) => raw.Length > 0 && raw.All(char.IsAsciiLetter);
        // 1 キーごとに呼ばれるので、\ が無い入力はここで除く
        var any = false;
        for (var k = 0; k < units.Count && !any; k++) any = units[k].Raw == "\\";
        if (!any) return segments;
        List<CompositionSegment>? result = null;
        var unit = 0;
        for (var s = 0; s < segments.Count; s++)
        {
            var segment = segments[s];
            var first = unit;
            var remaining = segment.Raw.Length;
            while (unit < units.Count && remaining > 0)
            {
                remaining -= units[unit].Raw.Length;
                unit++;
            }
            // 区間が単位の切れ目に合わない (残りが打ちかけの英字と同じでない) ときは、何も変えない
            var tail = remaining == 0 ? "" : unit == units.Count && s == segments.Count - 1 && remaining == pending.Length ? pending : null;
            if (tail is null) return segments;
            if (segment.IsEnglish)
            {
                result?.Add(segment);
                continue;
            }
            var pieces = new List<CompositionSegment>();
            var start = first;
            // k は \ の後ろの英字の並びの中の位置 (\ のすぐ後ろか、その続き。前の区間が英語の語でも続きとみなす: \right|arrow、\math|bb)。
            // k == unit は、打ちかけの英字だけが続く形
            for (var k = first; k <= unit; k++)
            {
                if (!InCommand(units, k)) continue;
                var end = k;
                while (end < unit && IsLetters(units[end].Raw)) end++;
                var withTail = end == unit && IsLetters(tail);
                if (end == k && !withTail) continue;
                if (k > start) pieces.Add(Japanese(units, start, k, ""));
                pieces.Add(new CompositionSegment(true, "", Raw(units, k, end) + (withTail ? tail : "")));
                if (withTail) tail = "";
                start = end;
                k = end;
            }
            if (pieces.Count == 0)
            {
                result?.Add(segment);
                continue;
            }
            if (start < unit || tail.Length > 0) pieces.Add(Japanese(units, start, unit, tail));
            result ??= [.. segments.Take(s)];
            result.AddRange(pieces);
        }
        return result ?? segments;
    }

    /// <summary>単位の位置 k が、\ の後ろに続く英字の並びの中か (\ のすぐ後ろか、そこから英字だけの単位が k の手前まで続いている)。要件 079。</summary>
    internal static bool InCommand(IReadOnlyList<CompositionUnit> units, int k)
    {
        for (var i = k - 1; i >= 0; i--)
        {
            var raw = units[i].Raw;
            if (raw == "\\") return true;
            if (raw.Length == 0 || !raw.All(char.IsAsciiLetter)) return false;
        }
        return false;
    }

    private List<CompositionSegment>? UnknownWordThenJapanese(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments, DetectionLevel level, string whole)
    {
        // 知らない英字の語 + 助詞で始まる日本語 (grokga、grokniyoruto) を最初から打っているなら、語は英字・後ろは日本語 (grokが)。
        // 語は、ローマ字の打ちかけとしても読めない (gr) もの。後ろは最後までローマ字として読めるもの。
        if (level != DetectionLevel.Manual && !segments[0].IsEnglish && whole.All(char.IsAsciiLetter) && !IsKnownEnglishWord(whole))
        {
            for (var k = 1; k < units.Count; k++)
            {
                var stem = Raw(units, 0, k).ToLowerInvariant();
                if (stem.Length < 3 || _romaji.AnalyzeFragment(stem).IsValid || IsKnownEnglishWord(stem) && stem.Length >= 5) continue;
                // 語の頭から読めない (gr): 日本語の後ろの英単語 (kyouha|google) ではない。
                // 読めない 1 文字の後ろが最後まで読める (s|dake) なら、英字 1 文字 + 日本語。
                var readable = _romaji.Analyze(stem).Tokens.Sum(t => t.Romaji.Length);
                if (readable >= 2 || _romaji.Analyze(stem[(readable + 1)..]) is { IsValid: true, Partial: "" }) continue;
                var rest = (Raw(units, k, units.Count) + pending).ToLowerInvariant();
                if (!TrailingParticles.Any(p => rest.StartsWith(p, StringComparison.Ordinal)) ||
                    _romaji.Analyze(rest) is not { IsValid: true, Partial: "" or "n" }) continue;
                return [new CompositionSegment(true, "", Raw(units, 0, k)), Japanese(units, k, units.Count, pending)];
            }
        }
        return null;
    }

    /// <summary>
    /// 英語の区間にした , . だけの区間のうち、すぐ後ろが英字を打った日本語の区間 (こんな) のものの単位の位置。無ければ null。
    /// 後ろが空白・記号だけ (Ok, thanks の空白) や英語なら英文の句読点のまま。
    /// </summary>
    private static HashSet<int>? PunctuationBeforeJapanese(IReadOnlyList<CompositionUnit> units, List<CompositionSegment> segments)
    {
        HashSet<int>? result = null;
        var unit = 0;
        for (var s = 0; s < segments.Count; s++)
        {
            var first = unit;
            for (var remaining = segments[s].Raw.Length; unit < units.Count && remaining > 0; unit++) remaining -= units[unit].Raw.Length;
            if (!segments[s].IsEnglish || segments[s].Raw is not { Length: > 0 } raw || !raw.All(c => c is ',' or '.')) continue;
            if (s + 1 < segments.Count && !segments[s + 1].IsEnglish && segments[s + 1].Raw is [var next, ..] && char.IsAsciiLetter(next))
            {
                result ??= [];
                for (var k = first; k < unit; k++) result.Add(k);
            }
        }
        return result;
    }

    private List<CompositionSegment> FindSpans(IReadOnlyList<CompositionUnit> units, string pending, bool? precedingEnglish, bool? followingEnglish, DetectionLevel level, bool englishSentence, bool kanaInput, bool final,
        HashSet<int>? japanesePunctuation = null, bool startsWord = true, string? precedingOpener = null, bool afterNewline = false, bool afterNumber = false,
        bool codeApp = false, bool afterCommand = false, IReadOnlySet<int>? notNames = null, string? precedingTail = null, bool afterLetter = false)
    {
        var n = units.Count;
        var segments = new List<CompositionSegment>();
        var japaneseStart = 0;
        var table = new SpanTable(units);
        // 区間の前が英語か: 先頭なら入力欄の確定済みの文字、途中なら直前の区間 (英語区間の直後なら英語、それ以外は日本語)。
        bool? PrecededByEnglish(int start) => start == 0 ? precedingEnglish : segments.Count > 0 && segments[^1].IsEnglish && japaneseStart == start;
        // 前の文脈の点数: 英文の続きなら +2、英語なら +1、日本語なら -1、分からなければ 0。
        int BeforeScore(int start) => start == 0 && englishSentence ? 2 : Score(PrecededByEnglish(start));
        // 語の頭から始まる直前が英語の語 (オプション -name の根拠): 先頭なら入力欄の確定済みの文字、途中なら直前の英語の区間 (間は空白・記号だけ)
        bool EnglishWordBefore(int start)
        {
            if (start == 0) return precedingEnglish == true && !afterNewline;
            if (segments.Count == 0 || !segments[^1].IsEnglish) return false;
            for (var k = japaneseStart; k < start; k++)
            {
                if (!IsAsciiSymbol(units[k]) && !IsAllWhiteSpace(units[k].Raw)) return false;
            }
            return true;
        }
        var i = 0;
        var bracketCloser = -1;
        var findsNames = LooksForNames(level, kanaInput) && HasInnerDot(units);
        var nextName = -1; // 名前.拡張子 + 助詞 の後ろの、次の名前の始まり (image.png|to|note.txt)
        var numberAfterEnglish = false; // 最後に見た数字の前が英語の語か (ffmpeg -r 60fps。要件 133)
        // 英文の途中か、コマンドの後ろか (要件 147)。前が英語なのに何の語か分からないとき (ローマ字の文の再変換) も、英文の途中とみる
        var inSentence = englishSentence || afterCommand || precedingEnglish == true && precedingTail is null;
        while (i < n)
        {
            var found = -1;
            // 数字のすぐ後ろの単位 (50|cc、5|kg、60|Hz) の中から始まるなら、その単位の範囲 (要件 133)
            var unitAfterNumber = kanaInput ? (-1, -1) : UnitAfterNumber(units, i);
            if (IsDigit(units[i]) && !(i > 0 && IsDigit(units[i - 1]))) numberAfterEnglish = EnglishWordBefore(i);
            // 保護区間 (パス・オプション・変数) は、語の頭から空白まで英字のまま (1-4a)。以下の判定より先に決める。
            var protectedEnd = !kanaInput && level != DetectionLevel.Manual ? ProtectedEnd(units, i, pending, final, startsWord, EnglishWordBefore, precedingOpener, PrecededByEnglish(i) == true) : -1;
            if (protectedEnd >= 0)
            {
                found = protectedEnd;
                // 日本語の 「 (確定済みの 「 も) に対応する ] は範囲に入れず、日本語の 」 のまま (下の「英語の後ろの記号は半角」に回さない)
                if (protectedEnd < n && units[protectedEnd].Raw == "]" && (i > 0 ? units[i - 1].Raw == "[" && PrecededByEnglish(i) != true : precedingOpener == "「")) bracketCloser = protectedEnd;
            }
            // 2 つの名前の間の助詞 (image.png|to|note.txt の to) は、次の名前の始まりまで日本語
            if (found < 0 && i < nextName)
            {
                i++;
                continue;
            }
            // 名前.拡張子 (memo.txt・b.txt) は、名前がローマ字として読めても 1 つの英語の区間にする (要件 137)
            var following = -1;
            var fileName = findsNames && found < 0 && notNames?.Contains(i) != true ? FileNameEnd(units, i, japaneseStart, pending, final, startsWord, PrecededByEnglish(i) == true, codeApp, afterCommand, level, nextName, out following) : -1;
            if (fileName > 0)
            {
                found = fileName;
                nextName = following;
            }
            // 日本語の区間の途中の i + 大文字で始まる知っている名前 (atarashi|i|OS) は、i を前のかなに付けると日本語の語 (atarashii・kawaii) で
            // 終わるなら、形容詞の い として日本語に残す (要件 076、本家 #2836。あたらしiOS になっていた)。すごい|iPhone (sugoii は語ではない) は今のまま。
            if (found < 0 && protectedEnd < 0 && !kanaInput && level != DetectionLevel.Manual && i > japaneseStart && AdjectiveIBeforeIName(units, japaneseStart, i, pending))
            {
                i++;
                continue;
            }
            // ドメイン・拡張子の . の後ろは、ローマ字として読めても英字のままにする (tetr.io、Tetr.TV、MeltypeTip.dll)。
            // (本家 yksr-melt/Meltype の PR #267 / issue #260・#254 と同じ変更)
            if (found < 0 && !kanaInput && level != DetectionLevel.Manual && i > 0 && units[i - 1].Raw == "." && PrecededByEnglish(i) == true) found = DotSuffixEnd(units, i, pending, final);
            // 入力の先頭の .gitignore / .env / .exe などドットファイルは英字のままにする (本家 803719c、#34)。
            // 途中の 3.14desu や「です。」の . には使わない (i == 0 のときだけ)。
            if (found < 0 && !kanaInput && level != DetectionLevel.Manual && i == 0 && units[i].Raw == ".")
            {
                var dotfile = DotSuffixEnd(units, i + 1, pending, final);
                if (dotfile > i + 1) found = dotfile;
            }
            // 英文の中の記号 (, . ! ? -) は読点・句点にせず半角のまま。日本語の文の中の英単語の後 (今日はgoogle、) は日本語の記号。
            // (かな入力では 、。 も かなのキーなので対象外。改行の直後の - は前の行の英語の続きではない: --sorekara の「ーー」。A-5)
            if (found < 0 && !kanaInput && i != bracketCloser && IsAsciiSymbol(units[i]) && PrecededByEnglish(i) == true && !(i == 0 && afterNewline && units[i].Raw == "-") && !(i == 0 && afterNumber && !englishSentence && units[i].Raw == ",") && segments.All(s => s.IsEnglish || !s.Raw.Any(char.IsAsciiLetter)) &&
                japanesePunctuation?.Contains(i) != true) found = i + 1;
            // 前に日本語の区間があっても、英語の語のすぐ後ろの . に、拡張子・ドメイン (Cargo.toml、README.md) が空白なしで続くか、
            // 版の名前 (preview・beta・rc) の後ろの . に数字が続く (preview.4) なら、名前の中の . なので半角のまま
            // (要件 050。句点にすると Cargo。toml・preview。4 になっていた)。ほかの語の後ろの数字 (Mac.3jikara) は、今までどおり句点
            if (found < 0 && !kanaInput && level != DetectionLevel.Manual && units[i].Raw == "." && i > 0 && i + 1 < n && PrecededByEnglish(i) == true &&
                char.IsAsciiLetter(units[i - 1].Raw[^1]) && japanesePunctuation?.Contains(i) != true &&
                (units[i + 1].Raw is [var digitAfter, ..] && char.IsAsciiDigit(digitAfter) && VersionLabelBefore(units, i) || NameAfterDot(units, i + 1, pending, final))) found = i + 1;
            // 日本語のすぐ後ろの .NET (imatukutteru.NETno、kore.NETno) は、. から名前なので半角のまま 1 つの英語の区間にする
            // (要件 068。句点にすると いまつくってる。NETの になっていた)。大文字 3 文字の NET だけ (sore.Next・kore.Net は今までどおり句点)。
            // . のすぐ前の単位がかな (れ・と) のときだけ。英字の語の後ろ (ASP.NET's・VB.NET_no) は、名前の続きを切ってしまうので今までどおり (査読 2 周目)
            if (found < 0 && !kanaInput && level != DetectionLevel.Manual && i > 0 && units[i].Raw == "." && DotNetNameEnd(units, i, pending) is var dotNet and > 0) found = dotNet;
            if (!kanaInput && found < 0) found = UserNameEnd(units, i, pending);
            // 設定「英単語の後ろの英字の名前を英語にする」(本家 #1039): 前が英語の語 (Koki Ogawa の Ogawa) は、
            // 1 文字の大文字 + 助詞で始まる語 (O|gawa) に分けない。英語の文脈の続きなので、そのまま英語の区間として見る。
            if (!kanaInput && found < 0 && level != DetectionLevel.Manual && !(KeepEnglishNameAfterEnglish() && table.StartsWithUpper(i) && PrecededByEnglish(i) == true))
                found = CapitalizedWordEnd(units, i, pending, final, PrecededByEnglish(i) == true);
            if (!kanaInput && found < 0 && level != DetectionLevel.Manual) found = HyphenatedWordEnd(units, i, pending);
            // 英語の語 + 数字のすぐ後ろの英単語 (part1026|beta、win11|pro) は、ローマ字として読めても英語 (ベタ にしない)。
            // 助詞で始まるなら日本語 (PS5|wokaitai)。
            if (!kanaInput && found < 0 && level != DetectionLevel.Manual && AlphanumericSuffixEnd(units, i, pending, segments, japaneseStart, precedingTail, inSentence) is var suffix and > 0) found = suffix;
            // 数字を含む固有名詞・技術略語・化学式 (i18n・l10n・h2o・a11y・k8s・e2e など。要件 163)
            if (!kanaInput && found < 0 && level != DetectionLevel.Manual && AlphanumericProperNounEnd(units, i, pending, final, PrecededByEnglish(i) == true) is var alphaProper and > 0) found = alphaProper;
            // 英語の区間になれるのは、英字 (と ') だけでできた、長すぎない区間 (IsEnglishSpan を参照)。
            // それ以外の区間は判定するまでもなく英語ではないので、判定を飛ばす (長い文で、打つたびに全部の区間を調べて遅くなっていた)。
            var upperStart = table.StartsWithUpper(i);
            // 学習した語 (Memory) は、長くても今までどおり調べる
            var lengthLimit = Math.Max(MaxEnglishSpanLength, Memory?.MaxWordLength ?? 0);
            // 促音 (ss → っ) の 2 文字目から始まる英語の区間は取らない (要件 087。nis|sins|paou の sins で にっsinsぱおう に崩れていた)。
            // 重ねた子音の 1 文字目を っ に読んだのは日本語の語の途中だから。英単語はその前 (っ の単位) からなら今までどおり探す。
            // っ の単位が前の英語の区間の最後の文字 (push|hash の h、github|branch の b) なら、英単語の境目なので止めない (査読で見つけた)。
            var splitsGeminate = !kanaInput && SplitsGeminate(units, i) && PrecededByEnglish(i) != true;
            // 数字の前が英語 (ffmpeg -r 60fps|demo) か、前の英語の区間が数字を含む名前 (example.com/60fps|demo) なら、後ろも英語の続き
            var before = !kanaInput && i > 0 ? UnitAfterNumber(units, i - 1) : (Start: -1, End: -1);
            var followsUnit = i > 0 && before.End == i && !numberAfterEnglish &&
                !(PrecededByEnglish(i) == true && segments[^1].Raw.Length > i - before.Start);
            // 英単語のすぐ後ろか (Zoom を確定した後の made も)。コード系アプリの確定した語は、前の行の語かもしれないので除く (startsWord)
            var attached = !kanaInput && PrecededByEnglish(i) == true && (i > 0 || !startsWord);
            for (var j = splitsGeminate ? i : ReferenceMode ? n : kanaInput ? table.LastLetterEnd(i) : table.LastEnglishEnd(i); j > i && found < 0; j--)
            {
                if (!ReferenceMode && table.Length(i, j, pending) > lengthLimit && !(j == n && upperStart) && !table.HasApostrophe(i, j)) continue;
                // 区間の後ろ: 末尾まで打っているならキャレットの後ろの文字、途中なら続きの日本語。
                // 後ろが記号だけ (let's go! の !) なら、語はそこで打ち終わっている: Enter で確定するときと同じく末尾の語として見る
                // (記号を日本語の続きとみなして、英文の中の go・no を ご・の にしていた)。
                // (入力が 1 語 + 記号だけのとき。途中の区間 (BE|kana|?) の後ろの記号は、今までどおり日本語の続きとみなす)
                var symbolsAfter = i == 0 && j < n && pending.Length == 0 && AllAsciiSymbols(units, j, n);
                var after = j == n || symbolsAfter ? followingEnglish : false;
                // 英単語のすぐ後ろの する の活用 (push + site = して、commit + sita = した) は、英単語 (site) でも日本語
                // (末尾だと pushsite 全体が英字になっていた)。
                if (!kanaInput && PrecededByEnglish(i) == true && IsSuruForm(table.Kana(i, j))) continue;
                // カスタム表: 実機のスペルチェッカーだけが英単語と言う短い綴り (hast) の後ろに表のキーが続き (kt)、
                // 区間と続きの英字を合わせると表でだけ最後まで読める綴りになる (hastkt = ha + st + kt) なら、英語の区間にしない。
                if (!kanaInput && !ReferenceMode && j < n && IsTableOnlyContinuation(table.Raw(i, j), table.Raw(j, n) + pending)) continue;
                // 〜ん (n 1 回) の後ろの って・っす など (すみませ|n|t|te) は、英単語 (sent) に割らない (要件 148)
                if (!kanaInput && SplitsSpokenEnding(units, table, i, j, pending, japaneseStart, PrecededByEnglish(i) == true)) continue;
                // english-readable.txt の語 (remote = れもて) が、日本語の語 + 助詞 + 日本語の語 (そ|れ|も|て… = それも + て…) の途中から始まっているなら、英語にしない (要件 039)。
                if (!kanaInput && ReadableWordSplitsIntoJapanese(units, i, j, pending)) continue;
                // 英語の区間のすぐ後ろ (空白なし) の助詞 1 つ + 大文字で始まる語 (JavaScript|to|Python、iPhone|to|Android、usb|to|HDMI、dll|to|Cargo) の助詞は、
                // 助詞と同じ綴りの語 (to) を英語と覚えていても (F10 で英字に直した)、覚えた英語を使わない (要件 054。覚えた to で全部英字になっていた)。
                // 覚えていない人の判定は変えない (覚えた英語のときだけ飛ばす)。英文の中 (want to Go) は前が空白なので対象外。
                // 小文字で始まる識別子 (keytoValue) も分かれる。英字にしたいときは F10 (リョウさんの依頼で範囲を広げた。2026-11-30)
                if (!kanaInput && i > 0 && PrecededByEnglish(i) == true && units[i - 1].Raw is [.., var letterBefore] && char.IsAsciiLetter(letterBefore) &&
                    ParticleBeforeCapitalEnd(units, i) == j && Memory?.Get(table.Raw(i, j).ToLowerInvariant()) == true &&
                    // 前の英語の区間が覚えた助詞の語そのもの (no|de|Modules、mo|de|Change) なら、語の途中なので使わない (査読で見つけた nodeModules の崩れ)
                    !IsParticle(segments[^1].Raw.ToLowerInvariant())) continue;
                // 単位の文字と、その後ろの日本語をつないだ綴り (cc|ba、g|o|to、s|ha) は英語の区間にしない。単位のすぐ後ろの made・demo・goto は まで・でも・ごと (要件 133)
                if (JoinsUnitWithJapanese(units, table, i, j, unitAfterNumber, pending) || followsUnit && IsKanaWordAfterUnit(table.Raw(i, j) + (j == n ? pending : ""))) continue;
                // 英単語のすぐ後ろの made・demo・kana・goto・dashi は まで・でも・かな・ごと・だし (要件 147)
                if (attached && table.Raw(i, j) + (j == n ? pending : "") is var typed && IsKanaWordAfterEnglish(typed) && ReadsAsKana(typed, TextBefore(units, segments, japaneseStart, i, precedingTail), inSentence)) continue;
                // 打った英字のすぐ後ろの での は、固有名詞の Deno ではない (Zoom|deno が Enter でも英字のまま確定していた。要件 143)。打ちかけの子音が続く denon は、別の語かもしれないので除く
                if (!kanaInput && table.Raw(i, j) == "deno" && (j < n || pending.Length == 0) && Memory?.Get("deno") is not true &&
                    (i > 0 ? units[i - 1].Raw is [.., var letter] && char.IsAsciiLetter(letter) : afterLetter)) continue;
                // にほん|map を にほ|nmap に割らない (要件 181)
                if (!kanaInput && PrecededByEnglish(i) != true && TakesFinalN(units, i, table.Raw(i, j) + (j == n ? pending : ""))) continue;
                // lan・laos・lagos は、泣き声や ふぁ などの形、長い英単語の頭なら、ここでは英語の区間にしない (要件 124)
                if (!kanaInput && KeepsSmallKana(units, i, table.Raw(i, j) + (j == n ? pending : ""), j < n ? table.Raw(j, n) + pending : "", PrecededByEnglish(i) == true, final)) continue;
                // 1 文字の単位のすぐ後ろの、一覧の英単語 (4K|monitor|を)。手動のときは、今までどおり英字にしない (要件 146)
                if (followsUnit && before.End - before.Start == 1 && level != DetectionLevel.Manual && IsWordAfterOneLetterUnit(units, table, i, j, pending) is { } isWord)
                {
                    if (!isWord) continue;
                    found = j;
                    break;
                }
                var english = kanaInput
                    ? IsEnglishSpanKana(table.Raw(i, j), table.Kana(i, j), atEnd: j == n, BeforeScore(i), after, level, final)
                    : IsEnglishSpan(table.Raw(i, j) + (j == n ? pending : ""), atEnd: j == n, BeforeScore(i), after, startOfInput: i == 0, level, final, endsWord: symbolsAfter,
                        unreadable: table.HasUnreadable(i, j) || EndsWithLoneSokuon(units, j) || EndsWithDoubledConsonant(units, table, i, j), next: j < n ? NextAfter(units, table, i, j, pending) : null,
                        // 略語の形の語 (api) + の + 英単語 (apinoerror)。先に安い条件 (の・残りの長さ) を見てから文字列を作る (長い文で遅くしない)
                        noThenEnglish: j + 1 < n && !symbolsAfter && units[j].Raw == "no" && table.Length(j + 1, n, pending) >= 3 &&
                            IsSpelledAcronym(table.Raw(i, j).ToLowerInvariant()) && IsEnglishWordAfterNo(table.Raw(j + 1, n) + pending),
                        startsWord: i == 0 ? startsWord : IsWordBoundaryRaw(units[i - 1].Raw));
                if (english)
                {
                    found = j;
                    break;
                }
            }
            // 途中で終わる英語の区間 (te + al… の teal) より、少し後ろから末尾まで続く長い英単語 (alcoholic) があれば、そちらを取る
            // (sometealcoholic → 染めて + alcoholic。teal を取ると残りの coholic がローマ字になってしまう)。
            if (found > i && found < n && !kanaInput && !IsAsciiSymbol(units[i]) && protectedEnd < 0 && fileName < 0)
            {
                // 後ろに日本語が続いてもよい (motte|school|he → mottes を取ると chool が ちょおl になる。持って + school + へ)。
                var foundLength = Raw(units, i, found).Length;
                // ただし、見つけた区間が同梱の一覧の語 (over・email・candidate) で、長い語が「見つけた区間の後ろの部分 + 助詞 1 つ」
                // (o|ver + de、e|mail + to、ca|ndidate + de) で同梱の一覧に無い語なら、それでは捨てない。実機の NSSpellChecker は
                // そういう断片 (verde・mailto・ndidatede・thermo・steno) も英単語と答えるので、overdesu が英字のまま、emailto が えmailto、
                // candidatedesu が かndidatedeす になっていた。捨てる条件に AND を 1 つ足しただけなので、捨てるのは変更前に捨てていた
                // 場合の一部だけ。助詞 1 つに限るのは、長い語が後ろの英字まで続く場合 (hi|ring + tone の ringtone、de|al + pine の alpine)
                // は、長い語のほうが打ちたい語のことが多いため (前後比較で、助詞 1 つに限らないと よく使う語 で外れが出た)。
                // 後ろの部分 + でも・まで など (te|st + demo の stdemo) も捨てない。英文の途中とコマンドの後ろでは、今までどおり (要件 147)。
                var foundListed = IsBundledEnglishWord(Raw(units, i, found).ToLowerInvariant());
                for (var k = i + 1; k < found && found >= 0; k++)
                {
                    for (var e = ReferenceMode ? n : table.LastLetterEnd(k); e > found; e--)
                    {
                        if (table.Length(k, e, pending) < foundLength || !ReferenceMode && table.Length(k, e, pending) > lengthLimit) continue;
                        var word = table.Raw(k, e) + (e == n ? pending : "");
                        if (word.Length >= foundLength &&
                            (IsLongEnglishWord(word) ||
                             i == 0 && !foundListed && foundLength == 3 &&
                             table.Raw(i, found).StartsWith("ya", StringComparison.Ordinal) &&
                             word.Length >= 4 && word.All(char.IsAsciiLetter) &&
                             word.ToLowerInvariant() is var wLower && !_romaji.Analyze(wLower).IsValid && IsBundledEnglishWord(wLower)) &&
                            !(foundListed && !IsBundledEnglishWord(word.ToLowerInvariant()) && word[Raw(units, k, found).Length..] is var rest &&
                                (IsParticle(rest) || !inSentence && IsKanaWordAfterEnglish(rest))))
                        {
                            found = -1;
                            break;
                        }
                    }
                }
            }
            if (found < 0)
            {
                i++;
                continue;
            }
            if (i > japaneseStart) segments.Add(Japanese(units, japaneseStart, i, ""));
            segments.Add(new CompositionSegment(true, "", Raw(units, i, found) + (found == n ? pending : ""), Protected: protectedEnd >= 0, FileName: fileName > 0));
            i = found;
            japaneseStart = found;
            if (found == n) return segments;
        }

        // 打ちかけの 1 文字だけ (how r u の r): 1 文字の語の決まり (前が英語なら r・u は英字) で見る。
        if (n == 0 && !kanaInput && pending.Length == 1 && char.IsAsciiLetterLower(pending[0]) &&
            IsEnglishSpan(pending, atEnd: true, BeforeScore(0), followingEnglish, startOfInput: true, level, final))
        {
            return [new CompositionSegment(true, "", pending)];
        }
        // Shift を押して打った入力途中の子音 (W, K) は大文字のまま英字で見せる (かなの読み途中として小文字にしない)。
        if (pending.Length > 0 && char.IsAsciiLetterUpper(pending[0]))
        {
            if (japaneseStart < n) segments.Add(Japanese(units, japaneseStart, n, ""));
            segments.Add(new CompositionSegment(true, "", pending));
            return segments;
        }
        if (japaneseStart < n || pending.Length > 0 || segments.Count == 0)
        {
            segments.Add(Japanese(units, japaneseStart, n, pending));
        }
        return segments;
    }

    /// <summary>
    /// 単位 i が、直前の促音の単位 (重ねた子音の 1 文字目を っ と読んだもの: nissin の 2 つ目の s) と同じ小文字の子音で始まるか (要件 087)。
    /// </summary>
    private static bool SplitsGeminate(IReadOnlyList<CompositionUnit> units, int i) =>
        i > 0 && units[i - 1] is { Kana: "っ", Raw: [var doubled] } && char.IsAsciiLetterLower(doubled) &&
        units[i].Raw is [var first, ..] && first == doubled;

    /// <summary>
    /// 位置 dot (1 以上) の . のすぐ前の単位がかなで、すぐ後ろが大文字の N・E・T の 3 単位で、その後ろに大文字・' ・_ が続かないなら、T の次の位置。違えば -1 (要件 068)。
    /// 後ろに大文字が続く形 (.NETWORK・.NETFramework) は別の語かもしれないので含めない。' と _ (.NET's・.NET_no) は英字の名前の続きなので含めない。
    /// 数字 (.NET8) と小文字 (助詞: .NETno) は名前の後ろ。
    /// </summary>
    private static int DotNetNameEnd(IReadOnlyList<CompositionUnit> units, int dot, string pending)
    {
        var end = dot + 4;
        static bool IsKana(char c) => c is >= 'ぁ' and <= 'ー';
        if (units[dot - 1].Kana is not { Length: > 0 } before || !before.All(IsKana)) return -1;
        if (end > units.Count || units[dot + 1].Raw != "N" || units[dot + 2].Raw != "E" || units[dot + 3].Raw != "T") return -1;
        var next = end < units.Count ? units[end].Raw : pending;
        return next is [var c, ..] && (char.IsAsciiLetterUpper(c) || c is '\'' or '_') ? -1 : end;
    }

    /// <summary>
    /// . の後ろが拡張子・ドメインの名前 (DotSuffixEnd) で、記号・数字を含むか、一覧の拡張子・ドメインでローマ字として最後まで読めないか (co.jp・toml・com・md)。
    /// 読める名前 (de・me・ai・co の頭の 。では・。めでたい・。あいに・。ここで) は文頭の日本語なので含めない (要件 050 の査読)。
    /// </summary>
    private bool NameAfterDot(IReadOnlyList<CompositionUnit> units, int start, string pending, bool final)
    {
        var end = DotSuffixEnd(units, start, pending, final);
        if (end <= start) return false;
        var name = (Raw(units, start, end) + (end == units.Count ? pending : "")).ToLowerInvariant();
        static bool Full(RomajiAnalysis a) => a is { IsValid: true, Partial: "" or "n" };
        if (!name.All(char.IsAsciiLetter)) return true;
        // 拡張子 + 助詞の後ろの、大文字で始まる次の名前 (meltype.app|no|Info.plist、index.html|to|Style.scss) の . は、一覧に無い拡張子でも半角
        // (後ろがローマ字として最後まで読める名前 (Mac.ainiku・Mac.dehanai) は、文頭の日本語かもしれないので除く)
        if (FollowsSplitDottedName(units, start - 1) && !Full(_romaji.Analyze(name)) && !Full(_romaji.Analyze(RomajiDetector.ReadCRow(name)))) return true;
        // ふつうの英単語 (Mac.goodbye・Mac.mail) は、文末の英単語 + 句点 + 次の文の英単語かもしれないので含めない。一覧の拡張子・ドメインだけ
        if (!DomainSuffixes.Contains(name) && !FileExtensions.Contains(name) && !SplitStems.Contains(name)) return false;
        return !Full(_romaji.Analyze(name)) && !Full(_romaji.Analyze(RomajiDetector.ReadCRow(name)));
    }

    /// <summary>
    /// . の前の語が大文字で始まり、その前が「名前.拡張子 + 助詞」(meltype.app|no) か (要件 050 の査読)。
    /// DotSuffixEnd が助詞の前で終えた名前の、次の名前の . を見分ける。
    /// </summary>
    private static bool FollowsSplitDottedName(IReadOnlyList<CompositionUnit> units, int dot)
    {
        var word = dot;
        while (word > 0 && units[word - 1].Raw.Length > 0 && units[word - 1].Raw.All(char.IsAsciiLetter) && !IsParticle(units[word - 1].Raw)) word--;
        if (word == dot || !char.IsAsciiLetterUpper(units[word].Raw[0]) || word < 3 || !IsParticle(units[word - 1].Raw)) return false;
        var stem = word - 1;
        while (stem > 0 && units[stem - 1].Raw.Length > 0 && units[stem - 1].Raw.All(char.IsAsciiLetterOrDigit)) stem--;
        if (stem >= word - 1 || stem == 0 || units[stem - 1].Raw != ".") return false;
        // 拡張子は一覧の名前だけ (mp4・md・app。v1.2 の 2・3.5kg の 5kg は名前.拡張子と見ない)
        var extension = Raw(units, stem, word - 1).ToLowerInvariant();
        return DomainSuffixes.Contains(extension) || FileExtensions.Contains(extension) || SplitStems.Contains(extension);
    }

    /// <summary>. の前の英字の並び (dot の直前まで) が、版の名前に付ける語 (preview・beta・rc・build) か (要件 050)。</summary>
    private static bool VersionLabelBefore(IReadOnlyList<CompositionUnit> units, int dot)
    {
        var start = dot;
        while (start > 0 && units[start - 1].Raw.Length > 0 && units[start - 1].Raw.All(char.IsAsciiLetter)) start--;
        return VersionLabels.Contains(Raw(units, start, dot).ToLowerInvariant());
    }

    private static readonly HashSet<string> VersionLabels = ["alpha", "beta", "preview", "rc", "pre", "dev", "build", "canary", "nightly", "patch", "update", "release", "insider", "snapshot", "lts"];

    /// <summary>
    /// これより長い英字の並びは、1 語の英単語 (辞書・スペルチェッカーの語、固有名詞、短縮形) にならない。
    /// 打った内容が長くなっても区間分けが遅くならないよう、これを超える区間は判定しない。
    /// (大文字で始めて末尾まで打った区間だけは、長さに関係なく英語なので、今までどおり判定する)
    /// </summary>
    internal const int MaxEnglishSpanLength = 48;

    /// <summary>テスト用: true なら区間を飛ばす最適化と判定の覚えを使わない (素朴な全探索。最適化が結果を変えないことの照合用)。</summary>
    internal static bool ReferenceMode { get; set; }

    /// <summary>区間の判定の覚えを捨てる (変換ボックスが空になったとき・リセットのとき)。</summary>
    public void ClearSpanCache()
    {
        lock (_spanCache) _spanCache.Clear();
    }

    /// <summary>
    /// FindSpans が区間 [i, j) の読み・打った英字・長さを何度も使うので、単位列から 1 度だけ作る表。
    /// 区間のたびに単位を 1 つずつつなぎ直すと、長さの 3 乗で遅くなる。
    /// </summary>
    private sealed class SpanTable
    {
        private readonly IReadOnlyList<CompositionUnit> _units;
        private readonly int _n;
        private readonly string _raw;
        private readonly string _kana;
        private readonly int[] _rawOffset;
        private readonly int[] _kanaOffset;
        // k 以降で最初に「英字と ' だけ」でない単位 / 「英字だけ」でない単位の位置 (無ければ n)
        private readonly int[] _nextNonEnglish;
        private readonly int[] _nextNonLetter;
        private readonly int[] _unreadable;
        private readonly int[] _apostrophes;

        public SpanTable(IReadOnlyList<CompositionUnit> units)
        {
            _units = units;
            _n = units.Count;
            _rawOffset = new int[_n + 1];
            _kanaOffset = new int[_n + 1];
            _nextNonEnglish = new int[_n + 1];
            _nextNonLetter = new int[_n + 1];
            _unreadable = new int[_n + 1];
            _apostrophes = new int[_n + 1];
            var raw = new StringBuilder();
            var kana = new StringBuilder();
            for (var k = 0; k < _n; k++)
            {
                _rawOffset[k] = raw.Length;
                _kanaOffset[k] = kana.Length;
                raw.Append(units[k].Raw);
                kana.Append(units[k].Kana);
            }
            _rawOffset[_n] = raw.Length;
            _kanaOffset[_n] = kana.Length;
            _raw = raw.ToString();
            _kana = kana.ToString();
            _nextNonEnglish[_n] = _n;
            _nextNonLetter[_n] = _n;
            for (var k = _n - 1; k >= 0; k--)
            {
                var text = units[k].Raw;
                _nextNonEnglish[k] = text.All(c => char.IsAsciiLetter(c) || c == '\'') ? _nextNonEnglish[k + 1] : k;
                _nextNonLetter[k] = text.All(char.IsAsciiLetter) ? _nextNonLetter[k + 1] : k;
            }
            for (var k = 0; k < _n; k++)
            {
                _apostrophes[k + 1] = _apostrophes[k] + (units[k].Raw.Contains('\'') ? 1 : 0);
                // 読めなかった英字 (読みが打った英字のまま) の数。笑いの w は数えない
                var unreadable = units[k] is { Raw.Length: 1 } unit && unit.Kana == unit.Raw && char.IsAsciiLetter(unit.Raw[0]) && !IsLaughter(units, k);
                _unreadable[k + 1] = _unreadable[k] + (unreadable ? 1 : 0);
            }
        }

        /// <summary>[i, j) の打った英字 (pending は含まない)。</summary>
        public string Raw(int i, int j) => _raw.Substring(_rawOffset[i], _rawOffset[j] - _rawOffset[i]);

        public string Kana(int i, int j) => _kana.Substring(_kanaOffset[i], _kanaOffset[j] - _kanaOffset[i]);

        /// <summary>[i, j) の打った英字の長さ。j が末尾なら入力途中の子音 (pending) も含む。</summary>
        public int Length(int i, int j, string pending) => _rawOffset[j] - _rawOffset[i] + (j == _n ? pending.Length : 0);

        /// <summary>[i, j) に ' がある (短縮形 don't の判定は、語の長さを見ないので、長さで飛ばさない)。</summary>
        public bool HasApostrophe(int i, int j) => _apostrophes[j] - _apostrophes[i] > 0;

        public bool HasUnreadable(int i, int j) => _unreadable[j] - _unreadable[i] > 0;

        public bool StartsWithUpper(int i) => i < _n && _units[i].Raw.Length > 0 && char.IsAsciiLetterUpper(_units[i].Raw[0]);

        /// <summary>i から始まる区間の終わりの最大値 (これより後ろは英字と ' 以外の単位を含むので英語にならない)。</summary>
        public int LastEnglishEnd(int i) => _nextNonEnglish[i] < _n ? _nextNonEnglish[i] : _n;

        /// <summary>同じく、英字だけの区間 (かな入力の判定・長い英単語の判定用)。</summary>
        public int LastLetterEnd(int i) => _nextNonLetter[i] < _n ? _nextNonLetter[i] : _n;
    }

    /// <summary>
    /// 英語とも日本語とも読める語か (i, sushi, make, repo): 英単語で、ローマ字としても最後まで読める (母音か ん で終わる)。
    /// 確定した後で前後の文脈と食い違ったら、確定し直す対象になる。
    /// </summary>
    public bool IsAmbiguousWord(string raw)
    {
        if (raw.Length == 0 || !raw.All(char.IsAsciiLetter) || raw.Any(char.IsAsciiLetterUpper)) return false;
        var lower = raw.ToLowerInvariant();
        if (!_english.Words.ContainsWord(lower) || _proper.Contains(lower)) return false;
        var analysis = _romaji.Analyze(lower);
        return analysis.IsValid && analysis.Partial is "" or "n";
    }

    /// <summary>
    /// 確実に英語の語か (want, google, Tokyo): ローマ字として読めない・子音で終わる英単語・固有名詞・大文字で始まる。
    /// 前後の文脈にかかわらず英語なので、直前に確定した語を確定し直す根拠にできる。
    /// </summary>
    public bool IsDefinitelyEnglish(string raw)
    {
        if (raw.Length == 0 || !raw.All(char.IsAsciiLetter)) return false;
        if (char.IsAsciiLetterUpper(raw[0])) return true;
        var lower = raw.ToLowerInvariant();
        if (_proper.Contains(lower)) return true;
        var analysis = _romaji.Analyze(lower);
        if (!analysis.IsValid) return _english.Words.ContainsWord(lower) || _english.IsPrefix(lower) || lower.Length >= 4;
        // 確定するときに呼ぶので、語は打ち終わっている (it が itai の打ちかけかは気にしない)。
        var word = _english.Words.ContainsWord(lower) || IsSpellWord(lower);
        return word && analysis.Partial.Length > 0 && analysis.Partial != "n";
    }

    /// <summary>
    /// Space を押した時点で、かなにならない子音が残る英単語か (my, by, meeting)。日本語として変換しても子音が残るだけなので、
    /// 英語として確定して空白を入れる。
    /// </summary>
    public bool IsEnglishAtWordEnd(string raw, DetectionLevel level)
    {
        if (level == DetectionLevel.Manual || raw.Length < 2 || !raw.All(char.IsAsciiLetter)) return false;
        var lower = raw.ToLowerInvariant();
        // 設定「日本語入力中は一覧の語をかなで変換する」(本家 #1023): 一覧の語は、Space でも英語として確定しない
        // (変換を始めて かな の候補を出す)。英語の文の中は、このメソッドに来る前に英語の区間として確定する。
        if (KanaInJapaneseMode() && KanaInJapaneseModeWords.ContainsWord(lower)) return false;
        var analysis = _romaji.Analyze(lower);
        if (!analysis.IsValid || analysis.Partial.Length == 0 || analysis.Partial is "n" or "nn") return false;
        return _english.Words.ContainsWord(lower) || IsSpellWord(lower);
    }

    /// <summary>スペルチェッカーが正しいと言う英単語か、よくある打ち間違い (teh、recieve) か。</summary>
    internal bool IsSpellWord(string lower) =>
        // macOS の NSSpellChecker は 73 文字以上の未知の文字列を検査せず「誤りなし」(= 語) と返す (実測 60〜72 文字は語でない、73 文字以上は全部語)。
        // 長いローマ字の文を 1 語の英単語とみなさない (本家 PR #709)。
        lower.Length <= 72 && SpellChecker is { } checker && (checker.IsWord(lower) || checker.AutoCorrection(lower) is not null);

    /// <summary>
    /// 助詞 (de・ni・no…) で始まり、残り 3 文字以上が英単語の語 (de|vote = devote、no|vice = novice)。
    /// 残りの判定にスペルチェッカーは使わず、同梱の表 (english.txt・固有名詞・4 文字以上は english-words.txt) と覚えた語だけを見る。
    /// 実機の NSSpellChecker は rive を英単語と答えるので、スペルチェッカーで見ると derive も de|rive になり、
    /// deriveyadevote が でりゔぇやでvote になっていた (テストの同梱の表には rive が無いので deriveやでvote)。
    /// </summary>
    private bool StartsWithParticleThenEnglishWord(string lower)
    {
        if (Detection.DictionaryDetector.StartsWithParticle(lower) is not { } particle || lower.Length - particle.Length < 3) return false;
        var rest = lower[particle.Length..];
        if (!rest.All(char.IsAsciiLetterLower)) return false;
        if (Memory?.Get(rest) is { } learned) return learned;
        return _english.Words.ContainsWord(rest) || _proper.Contains(rest) || (rest.Length >= 4 && Detection.BuiltInWordChecker.Shared.IsWord(rest));
    }

    internal bool IsJapaneseWordOrPrefix(string kana) => _kana?.IsJapaneseWordOrPrefix(kana) == true;

    /// <summary>よくある英語の打ち間違いなら正しい綴り (teh → the)。大文字で始まる語は大文字で始める。</summary>
    public string? EnglishAutoCorrection(string word)
    {
        if (word.Length < 2 || !word.All(char.IsAsciiLetter) || SpellChecker?.AutoCorrection(word.ToLowerInvariant()) is not { } right) return null;
        if (word.All(char.IsAsciiLetterUpper) && word.Length > 1) return right.ToUpperInvariant();
        return char.IsAsciiLetterUpper(word[0]) ? char.ToUpperInvariant(right[0]) + right[1..] : right;
    }

    /// <summary>同梱の英単語の辞書・固有名詞にある語か、ユーザーが英字に直して覚えた語か (ok、github)。スペルチェッカーは使わない。</summary>
    public bool IsListedEnglishWord(string lower) =>
        lower.Length >= 2 && (Memory?.Get(lower) ?? (_english.Words.ContainsWord(lower) || _proper.Contains(lower)));

    /// <summary>
    /// 同梱の一覧にある英単語か (IsListedEnglishWord か、4 文字以上なら english-words.txt = BuiltInWordChecker)。スペルチェッカーは使わない
    /// (IsListedEnglishWord は学習した語も見るので、厳密には「同梱の一覧 + 学習」)。
    /// 語の途中から始まる断片 (verde・umol) は実機の NSSpellChecker が英単語と答えるので、それを根拠にする規則の守りに使う。
    /// </summary>
    internal bool IsBundledEnglishWord(string lower) =>
        IsListedEnglishWord(lower) || (lower.Length >= 4 && Detection.BuiltInWordChecker.Shared.IsWord(lower));

    /// <summary>
    /// 知っている英単語か (同梱の辞書・固有名詞・ユーザーが英字に直して覚えた語・4 文字以上ならスペルチェッカー)。
    /// python + no の n のように、英単語の最後の n と次の音がくっつくのを防ぐのに使う。
    /// </summary>
    public bool IsKnownEnglishWord(string word)
    {
        var lower = word.ToLowerInvariant();
        if (lower.Length < 3 || !lower.All(char.IsAsciiLetterLower)) return false;
        if (Memory?.Get(lower) is { } learned) return learned;
        return _english.Words.ContainsWord(lower) || _proper.Contains(lower) || (lower.Length >= 4 && IsSpellWord(lower));
    }

    private static readonly string[] SuruForms = ["する", "すれ", "した", "して", "しま", "しな", "しよ", "しと", "しちゃ", "しろ", "され", "させ", "せず"];

    /// <summary>する の活用 (して・した・します …) だけでできたかなか。</summary>
    private static bool IsSuruForm(string kana) => SuruForms.Any(kana.StartsWith) && kana.All(c => c is >= 'ぁ' and <= 'ゖ' or 'ー');

    private static int Score(bool? english) => english switch { true => 1, false => -1, null => 0 };

    /// <summary>英文の中では半角のままにする記号。[ ] は日本語の入力では「」なので含めない (英単語の後ろでも「」: bot「Thinking」)。</summary>
    private static bool IsAsciiSymbol(CompositionUnit unit) =>
        unit.Raw.Length == 1 && unit.Raw[0] is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(unit.Raw[0]) && unit.Raw[0] is not ('[' or ']');


    /// <param name="final">打ち終わった (Space・Enter)。末尾の区間でも、英単語の打ちかけ (amaz) は英語の根拠にしない。</param>
    /// <param name="unreadable">区間にローマ字として読めなかった英字がある (zoom + de の m、bug + wo の g)。</param>
    /// <param name="endsWord">区間の後ろが記号だけ (let's go! の go)。語はそこで打ち終わっているので、短い語も末尾の語と同じく見る。</param>
    /// <param name="noThenEnglish">区間が略語の形の語 (api) で、後ろが の + 英単語 (apinoerror の no + error)。</param>
    /// <param name="startsWord">区間が語の頭から始まる (前が無い・空白・開きの記号)。日本語のすぐ後ろと見分けて、名前の打ちかけを英字で見せるかを決める (要件 143)。</param>
    private bool IsEnglishSpan(string span, bool atEnd, int before, bool? after, bool startOfInput, DetectionLevel level, bool final = false, bool unreadable = false, string? next = null, bool endsWord = false, bool noThenEnglish = false, bool startsWord = false)
    {
        // 1 キー打つたびに、ほぼ同じ区間 (前のキーまでに調べた区間) を何度も判定するので、結果を覚えておく。
        // 判定は引数と、学習した語 (Memory) とスペルチェッカーだけで決まる。それらが変わったら捨てる。
        var flags = (atEnd ? 1 : 0) | (startOfInput ? 2 : 0) | (final ? 4 : 0) | (unreadable ? 8 : 0) | (endsWord ? 16 : 0) |
                    ((after is null ? 0 : after.Value ? 1 : 2) << 5) | ((int)level << 7) | (KanaInJapaneseMode() ? 1 << 9 : 0) | ((before + 8) << 10) | (noThenEnglish ? 1 << 20 : 0) | (startsWord ? 1 << 21 : 0);
        // カスタムローマ字表でしか最後まで読めない綴り (表 st・kt に対する stkt) は、英語ではなく日本語 (C1)。結果は表で変わるので、覚えた結果は使わない。
        if (!ReferenceMode && IsTableOnlySpelling(span)) return false;
        if (ReferenceMode) return IsEnglishSpanCore(span, atEnd, before, after, startOfInput, level, final, unreadable, next, endsWord, noThenEnglish, startsWord);
        var key = (span, next, flags);
        lock (_spanCache)
        {
            if (!ReferenceEquals(_spanCacheMemory, Memory) || _spanCacheMemoryVersion != (Memory?.Version ?? -1) || !ReferenceEquals(_spanCacheChecker, SpellChecker) || _spanCache.Count > 20000)
            {
                _spanCache.Clear();
                _spanCacheMemory = Memory;
                _spanCacheMemoryVersion = Memory?.Version ?? -1;
                _spanCacheChecker = SpellChecker;
            }
            if (_spanCache.TryGetValue(key, out var cached)) return cached;
        }
        var result = IsEnglishSpanCore(span, atEnd, before, after, startOfInput, level, final, unreadable, next, endsWord, noThenEnglish, startsWord);
        lock (_spanCache) _spanCache[key] = result;
        return result;
    }

    /// <summary>
    /// 区間全体が、標準の綴りでは読めず、カスタム表のキーを使うと最後まで読める小文字の綴りか (C1)。
    /// 標準で読める綴り・表のキーを 1 つも使わない綴り・英単語として知っている語 (string / ring / apple / stereo) は対象にしない:
    /// 表 ON でも、表のキーが語全体を覆うときだけ日本語にして、英語の判定は変えない。表が無い・OFF のときは常に false。
    /// </summary>
    private bool IsTableOnlySpelling(string span)
    {
        // 安いもの (表を引かない判定) を先に見る: 区間ごとに呼ばれ、表の取得はファイルの更新確認を伴うため。
        if (span.Length < 2 || !span.All(char.IsAsciiLetterLower)) return false;
        if (_romaji.AnalyzeFragment(span) is { IsValid: true, Partial: "" or "n" }) return false;
        if (_romaji.CustomTable?.Invoke() is not { } table) return false;
        var analysis = _romaji.AnalyzeFragmentForKana(span);
        if (!analysis.IsValid || analysis.Partial.Length > 0 || !analysis.Tokens.Any(t => table.TryGet(t.Romaji, out _))) return false;
        return !(IsListedEnglishWord(span) || IsKnownEnglishWord(span) || IsSpellWord(span));
    }

    /// <summary>
    /// 区間 (hast) が実機のスペルチェッカーだけで英単語になる短い綴りで、その後ろの英字 (kt…) と合わせた全体 (hastkt) が
    /// カスタム表でだけ最後まで読める綴り (IsTableOnlySpelling) か。そうなら区間は英語ではなく日本語の一部 (きょう + は + したこと)。
    /// 同梱の英単語・固有名詞・学習した語 (IsBundledEnglishWord) は対象にしない: string / ring / apple / stop は表 ON でも変わらない。
    /// 表が無い・OFF・区間の後ろが英小文字でないときは常に false。
    /// </summary>
    private bool IsTableOnlyContinuation(string span, string rest)
    {
        // 安いもの (表を引かない判定) を先に見る
        if (span.Length < 2 || rest.Length == 0 || !span.All(char.IsAsciiLetterLower) || !char.IsAsciiLetterLower(rest[0])) return false;
        var run = rest.TakeWhile(char.IsAsciiLetterLower).Count();
        if (run + span.Length > MaxEnglishSpanLength) return false;
        if (IsBundledEnglishWord(span) || !IsSpellWord(span)) return false;
        return IsTableOnlySpelling(span + rest[..run]);
    }

    /// <summary>
    /// 小書きの ぁ (la) と同じ綴りで始まる英単語 (lan・laos・lagos。lago は打っている途中) を、英語の区間にしないか (要件 124)。
    /// 英語と覚えた語は、いつも英語の区間にできる。
    /// </summary>
    private bool KeepsSmallKana(IReadOnlyList<CompositionUnit> units, int i, string span, string rest, bool afterEnglish, bool final)
    {
        var lower = span.ToLowerInvariant();
        if (lower is not ("lan" or "laos" or "lago" or "lagos") || Memory?.Get(lower) is true) return false;
        // 泣き声 (うわぁん・きゃーぁん) や ふぁ・つぁ・ゔぁ は、小文字の綴りなら日本語のまま。大文字で打った Lan は固有名詞。
        if (span == lower && !afterEnglish && KanaBefore(units, i) is { } kana && "あかさたなはまやらわがざだばぱぁゃふつゔ".Contains(kana)) return true;
        // 後ろの英字がローマ字としても同梱の英単語としても読めないなら、長い英単語 (langley・lanthanum) の頭。
        var letters = new string(rest.TakeWhile(char.IsAsciiLetter).ToArray()).ToLowerInvariant();
        if (letters.Length == 0 || IsBundledEnglishWord(letters)) return false;
        var analysis = _romaji.AnalyzeFragment(letters);
        return !analysis.IsValid || final && analysis.Partial is not ("" or "n");
    }

    /// <summary>
    /// 区間 [i, j) (j が末尾なら入力途中の子音も含む) が、数字のすぐ後ろの単位 unit の文字から始まって単位の後ろまで続く綴り (50|ccba、5k|goto) のとき、
    /// 英語の区間にしないか (要件 133)。単位の英字は <see cref="CompositionText"/> が英字のまま残したもので、読めなかった英字 (英語の根拠) ではない。
    /// 既定は日本語で、次だけ英語として残す (今までどおり判定する):
    /// ・単位の後ろに読めない英字がある (5|mins、4k|games、10|msec)
    /// ・単位の後ろが小さいかなで始まる (4k|blu|ray)
    /// ・同梱の一覧の語で、単位の後ろが日本語として読める証拠が無い (4k|movie、3d|logo、4k|photo|nara)
    /// ・数字のすぐ前の、型番か単位 + 一覧の語 (4k|game|2、60hz|game|2)
    /// ・英字と覚えた 4 文字以上の語
    /// 大文字の入った単位は <see cref="FindSpansAfterUnits"/> が小文字に直してから渡すので、ここでは見ない。
    /// </summary>
    private bool JoinsUnitWithJapanese(IReadOnlyList<CompositionUnit> units, SpanTable table, int i, int j, (int Start, int End) unit, string pending)
    {
        var (start, end) = unit;
        var tail = j == units.Count ? pending : "";
        if (start < 0 || j < end || j == end && tail.Length == 0 || HasUpper(units, start, end)) return false;
        var word = (table.Raw(i, j) + tail).ToLowerInvariant();
        // 小文字に直した大文字の単位 (FindSpansAfterUnits。Typed がある) は単位と分かっているので、すぐ後ろから一覧の語 (1TB|ssd) が始まるなら、またぐ綴り (tbs) にしない
        if (i == start && HasTyped(units, start, end) && ListedWordFrom(units, table, end, pending)) return true;
        if (end == start + 1) return JoinsOneLetterUnit(units, table, j, end, pending, tail, word);
        if (table.HasUnreadable(end, j) || tail.Length > 0 && _romaji.AnalyzeFragment(tail.ToLowerInvariant()) is not { IsValid: true, Partial: "" or "n" }) return false;
        // っ に読んだ子音で終わる区間は、単位の続きの英字 (5|mins|shika の s、60|kmh|hodo の h、10|kbit|chotto の t)。って (5min|tte) は日本語
        if (tail.Length == 0 && j < units.Count && units[j - 1] is { Kana: "っ", Raw.Length: 1 } && (word.EndsWith("bit", StringComparison.Ordinal) || units[j].Raw != "te" && j == end + 1)) return false;
        if (word.Length > 3 && Memory?.Get(word) is true) return false;
        // 単位の後ろが小さいかなで始まる日本語は無い (4k|blu|ray の ぅ)
        if (j > end && units[end].Kana is "ぁ" or "ぃ" or "ぅ" or "ぇ" or "ぉ") return false;
        // すぐ後ろが数字の英単語 (4k|game|2、60hz|game|2) は、今までどおり「数字の前の短い英字は略語」の決まりに任せる
        if (!IsBundledEnglishWord(word)) return !(j < units.Count && IsDigit(units[j]) && IsWordFromUnit(units, start, end, j));
        // 単位の後ろが助詞などだけ (10m|sha の は、12p|two の を、rem|made の まで)
        var kana = table.Kana(end, j) + (tail.Length > 0 ? "ん" : "");
        if (IsNounEnding(kana) || IsNounEnding(KanaToRunEnd(units, end, pending))) return true;
        var nextIsLetter = j < units.Count && char.IsAsciiLetter(units[j].Raw[0]);
        // 大文字で始まる語 (10m|bike|Air) は、日本語の続きではない
        var nextIsKana = nextIsLetter && units[j].Kana != units[j].Raw && !char.IsAsciiLetterUpper(units[j].Raw[0]);
        if (word.Length < 3) return !nextIsLetter || nextIsKana;
        // 一覧の語の後ろに日本語が続く: 助詞などだけなら英単語 (4k|photo|nara)。単位の後ろが日本語の語の頭として読めるなら日本語 (5k|goto|shita の おとし)
        return nextIsKana && !IsNounEnding(KanaToRunEnd(units, j, pending)) && StartsJapaneseAfterUnit(kana + units[j].Kana);
    }

    /// <summary>単位のすぐ後ろの読みが、日本語の語の頭になるか。readings.txt の語と、そこに無い活用形 (<see cref="InflectedAfterUnit"/>) で見る。</summary>
    private static bool StartsJapaneseAfterUnit(string kana) => StartsJapaneseReadingKana(kana) || InflectedAfterUnit.Any(form => form.StartsWith(kana, StringComparison.Ordinal));

    /// <summary>
    /// 単位のすぐ後ろによく続く活用形 (10km|あれば、5mm|あけて、100ml|いれて)。readings.txt には辞書の形しか無いので、単位の後ろだけで足す。
    /// おとそう・おとせば は入れない (4k|photo|さつえい が 4kph|おとさつえい に崩れる)。
    /// </summary>
    private static readonly string[] InflectedAfterUnit =
    [
        "あれば", "あって", "あった", "あけて", "あけた", "あければ", "あけない", "あけます", "あけよう", "あけられ", "いれて", "いれた", "いれれば", "いれない", "いれます", "いれよう", "いれられ",
        "あげて", "あげた", "あげれば", "あげない", "あげます", "あてて", "あてた", "あてれば", "あてよう",
    ];

    /// <summary>
    /// <see cref="FindSpans"/> で区間に分ける。数字のすぐ後ろの大文字の入った単位 (60Hz、16GB、500mL) から始まる綴りが、単位の後ろまで続けて英語になったら
    /// (「大文字で始めた語は英語」の決まり)、その単位を小文字で打ったときと同じ分け方にする (60Hz|の、16GB|いじょうの|MacBook。要件 133)。
    /// 読めない英字が残る分け方 (60Hz|へvc) なら、名前の綴り (HEVC) とみて、元のまま英語にする。
    /// </summary>
    private List<CompositionSegment> FindSpansAfterUnits(IReadOnlyList<CompositionUnit> units, string pending, bool? precedingEnglish, bool? followingEnglish, DetectionLevel level, bool englishSentence, bool kanaInput, bool final,
        HashSet<int>? japanesePunctuation = null, bool startsWord = true, string? precedingOpener = null, bool afterNewline = false, bool afterNumber = false,
        bool codeApp = false, bool afterCommand = false, IReadOnlySet<int>? notNames = null, string? precedingTail = null, bool afterLetter = false)
    {
        List<CompositionSegment> Find(IReadOnlyList<CompositionUnit> typed) =>
            FindSpans(typed, pending, precedingEnglish, followingEnglish, level, englishSentence, kanaInput, final, japanesePunctuation, startsWord, precedingOpener, afterNewline, afterNumber, codeApp, afterCommand, notNames, precedingTail, afterLetter);
        var segments = Find(units);
        if (kanaInput || CapitalUnitsJoined(units, pending, segments) is not { } joined) return segments;
        for (var tries = 0; tries < 2 && joined.Count > 0; tries++)
        {
            var typed = units.ToArray();
            foreach (var (start, end) in joined)
            {
                // Typed に打った文字を残す (小文字に直した単位の印)
                for (var k = start; k < end; k++) typed[k] = new CompositionUnit(typed[k].Kana.ToLowerInvariant(), typed[k].Raw.ToLowerInvariant(), typed[k].Raw);
            }
            var retry = Find(typed);
            // 読めない英字が残る単位は、元のまま (残りの単位だけで、もう 1 度分ける)
            if (joined.RemoveAll(unit => !SplitsIntoJapanese(typed, pending, retry, unit, final)) == 0) return WithTypedLetters(units, pending, retry);
        }
        return segments;
    }

    /// <summary>数字のすぐ後ろの大文字の入った単位のうち、その文字から始まる英語の区間が単位の後ろまで続くもの (60|Hzno)。無ければ null。</summary>
    private List<(int Start, int End)>? CapitalUnitsJoined(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments)
    {
        List<(int Start, int End)>? result = null;
        for (var k = 1; k < units.Count; k++)
        {
            if (!IsDigit(units[k - 1]) || UnitAfterNumber(units, k) is not (var start and >= 0, var end) || !HasUpper(units, start, end) || InUrl(units, start)) continue;
            foreach (var (segment, first, last, tail) in WithUnits(units, pending, segments))
            {
                if (first < start) continue;
                if (first >= end) break;
                if (segment.IsEnglish && !segment.Protected && (last > end || last == end && tail.Length > 0) && !IsWordAfterNumber(units, start, first, last, end, tail)) (result ??= []).Add((start, end));
            }
        }
        return result;
    }

    /// <summary>区間ごとに、単位の範囲 [First, Last) と、区間に含まれる打ちかけの英字。</summary>
    private static IEnumerable<(CompositionSegment Segment, int First, int Last, string Tail)> WithUnits(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments)
    {
        var first = 0;
        foreach (var segment in segments)
        {
            var last = first;
            var rest = segment.Raw.Length;
            for (; last < units.Count && rest > 0; last++) rest -= units[last].Raw.Length;
            yield return (segment, first, last, rest > 0 ? pending : "");
            first = last;
        }
    }

    /// <summary>
    /// 数字のすぐ後ろの英語の区間 [i, j) が、大文字の単位でなく英単語とみてよいか (後ろが助詞などだけの 10M|sha の は、60Hz|made の まで は違う):
    /// ・単位 + 一覧の 4 文字以上の語 (60Hz|game。日本語の語と同じ読みの 60Hz|tango は除く)、10Gb|e (10GbE)
    /// ・大文字 1 文字の型番 + 一覧の語 (3D|logo、4K|game、5G|base)
    /// ・大文字から始まる一覧の 4 文字以上の語 (100m|Line、4k|Movie、16G|Book、4K|Mini|LED)。後ろのかなまで足すと日本語の語の頭になる 50mL|ure|shii (うれし) は除く
    /// </summary>
    private bool IsWordAfterNumber(IReadOnlyList<CompositionUnit> units, int start, int i, int j, int end, string tail)
    {
        string Word(int from) => (Raw(units, from, j) + tail).ToLowerInvariant();
        bool Upper(int k) => char.IsAsciiLetterUpper(units[k].Raw[0]);
        if (end == start + 1) return IsCapitalWordAfterNumber(units, start, j, tail);
        var kana = Kana(units, end, j) + (tail is "n" or "nn" ? "ん" : "");
        if (IsNounEnding(kana)) return false;
        var part = Word(end);
        if (part == "e") return j == units.Count;
        if (part.Length > 3 && IsBundledEnglishWord(part) && Array.BinarySearch(JapaneseReadings.Value, kana, StringComparer.Ordinal) < 0) return true;
        if (Upper(start) && i <= start + 1 && Word(start + 1) is var model && model.Length > (i == start ? 2 : 3) && IsBundledEnglishWord(model)) return true;
        for (var k = i; k < end; k++)
        {
            if (!Upper(k)) continue;
            // 大文字で始まる一覧の語に、大文字で始まる語が続く (4K|Game|TV、2|White|LED)。mini は一覧に無いので、この形 (4K|Mini|LED) だけ足す
            for (var e = end + 1; e < j; e++)
            {
                if (Upper(e) && Raw(units, k, e).ToLowerInvariant() is { Length: > 3 } first && (first == "mini" || IsBundledEnglishWord(first))) return true;
            }
            if (Word(k) is { Length: > 3 } word && IsBundledEnglishWord(word)) return !(j < units.Count && units[j].Kana != units[j].Raw && StartsJapaneseAfterUnit(kana + units[j].Kana));
        }
        return false;
    }

    /// <summary>
    /// 数字のすぐ後ろの単位から to までが、型番 1 文字 + 一覧の英単語 (4K|game、100m|line) か、単位 + 一覧の英単語 (60Hz|game) か。単位の後ろが助詞などだけなら違う (60fps|made の まで)。
    /// </summary>
    private bool IsWordFromUnit(IReadOnlyList<CompositionUnit> units, int start, int end, int to) =>
        !IsNounEnding(Kana(units, end, to)) && (Raw(units, start + 1, to) is { Length: > 2 } model && IsBundledEnglishWord(model.ToLowerInvariant()) || IsWordNotJapanese(units, end, to));

    /// <summary>単位 [from, to) の綴りが、一覧の 4 文字以上の英単語で、日本語の語や助詞と同じ読みではないか (game は がめ なので英単語。tango・made は 単語・まで)。</summary>
    private bool IsWordNotJapanese(IReadOnlyList<CompositionUnit> units, int from, int to) =>
        Raw(units, from, to) is { Length: > 3 } word && IsBundledEnglishWord(word.ToLowerInvariant()) && Kana(units, from, to) is var kana && !IsNounEnding(kana) &&
        Array.BinarySearch(JapaneseReadings.Value, kana, StringComparer.Ordinal) < 0;

    /// <summary>単位 unit から続く英字の並びが、日本語と英語の区間に、読めない英字を残さずに分かれているか (日本語が 1 つも無ければ、分けなくてよいので false)。</summary>
    private bool SplitsIntoJapanese(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments, (int Start, int End) unit, bool final)
    {
        var (start, end) = unit;
        var stop = end;
        while (stop < units.Count && units[stop].Raw is [var letter, ..] && char.IsAsciiLetter(letter)) stop++;
        if (end == start + 1 && LeavesNameFragment(units, pending, segments, end, stop)) return false;
        var japanese = false;
        foreach (var (segment, first, last, tail) in WithUnits(units, pending, segments))
        {
            var (from, to) = (Math.Max(first, end), Math.Min(last, stop));
            if (segment.IsEnglish || from > to || from == to && tail.Length == 0) continue;
            for (var k = from; k < to; k++)
            {
                // 読めない英字か、英単語の最後の子音が大文字の語の頭の母音とくっついた音 (monito|rI|PS の り) が残る
                if (units[k].Kana == units[k].Raw && !IsLaughter(units, k) || units[k].Raw is [var head, .. var rest] && char.IsAsciiLetterLower(head) && rest.Any(char.IsAsciiLetterUpper)) return false;
            }
            var kana = Kana(units, from, to);
            // 後ろが英語の区間か (打ちかけの T だけの 10Gbase|T も)
            var beforeEnglish = last < stop || stop == units.Count && pending.Length > tail.Length;
            if (from == end)
            {
                // 単位のすぐ後ろが小さいかな・っ で始まる日本語は無い (60KMH|hodo の っほど)。って・っぽい は別
                if (kana is ['ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ', ..] || kana is ['っ', ..] and not ['っ', 'て' or 'ぽ', ..]) return false;
                // 英語の前が、助詞でない 1 文字だけの日本語 (お|led = oled、ご|pro = gopro)
                if (beforeEnglish && to - from == 1 && !IsNounEnding(kana)) return false;
            }
            // 日本語に読んだ所がまるごと一覧の英単語で、前か後ろも英語 (もちおん|blur = motionblur、4kg|あめ|TV = 4K|game|TV、logo|かせ = logocase)。
            // 打ちかけの n が残っているとき (monitor|がめん の game + n) は、まるごとではないので見ない
            if (from == end ? beforeEnglish && IsWordFromUnit(units, start, end, to) : tail.Length == 0 && IsWordNotJapanese(units, from, to)) return false;
            // 打ちかけの子音は、打っている途中なら続きを待つ。確定するときは読めない英字
            if (stop == units.Count && tail is not ("" or "n" or "nn") && (final || !_romaji.AnalyzeFragment(tail).IsValid)) return false;
            japanese |= from < to;
        }
        return japanese;
    }

    /// <summary>単位 k から、同梱の一覧の 3 文字以上の英単語が始まるか (1TB|ssd)。</summary>
    private bool ListedWordFrom(IReadOnlyList<CompositionUnit> units, SpanTable table, int k, string pending)
    {
        if (k >= units.Count) return false;
        for (var j = table.LastLetterEnd(k); j > k; j--)
        {
            var word = table.Raw(k, j) + (j == units.Count ? pending : "");
            if (word.Length < 3) return false;
            if (word.Length <= 24 && IsBundledEnglishWord(word.ToLowerInvariant())) return true;
        }
        return false;
    }

    /// <summary>単位 k が、空白を挟まない URL・ドライブ名のパス (https://…、C:/…、C:\…) の中か。</summary>
    private static bool InUrl(IReadOnlyList<CompositionUnit> units, int k)
    {
        var text = Raw(units, 0, k);
        var word = text.AsSpan(text.LastIndexOfAny([' ', '\u3000', '\n', '\t']) + 1);
        return word.Contains(":/", StringComparison.Ordinal) || word.Contains(":\\", StringComparison.Ordinal);
    }

    /// <summary>単位の文字を小文字にして分けた区間を、打った文字 (units) に戻す。</summary>
    private static List<CompositionSegment> WithTypedLetters(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments) =>
        [.. WithUnits(units, pending, segments).Select(s => s.Segment with { Raw = Raw(units, s.First, s.Last) + s.Tail, Kana = s.Segment.IsEnglish ? "" : Kana(units, s.First, s.Last) })];

    private static bool HasTyped(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            if (units[k].Typed is not null) return true;
        }
        return false;
    }

    private static bool HasUpper(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            if (units[k].Raw.Any(char.IsAsciiLetterUpper)) return true;
        }
        return false;
    }

    private static bool IsDigit(CompositionUnit unit) => unit.Raw is [var digit] && char.IsAsciiDigit(digit);

    /// <summary>単位 i が、数字のすぐ後ろで英字のまま残した単位 (50|c|c|ば、5|k|g、4|K|も) の中にあれば、その単位の範囲。無ければ (-1, -1)。</summary>
    private (int Start, int End) UnitAfterNumber(IReadOnlyList<CompositionUnit> units, int i)
    {
        static bool IsLetter(CompositionUnit unit) => unit.Raw is [var c] && char.IsAsciiLetter(c) && unit.Kana == unit.Raw;
        var start = i;
        while (start >= 0 && i - start < CompositionText.MaxUnitWordLength && IsLetter(units[start])) start--;
        if (start == i || start < 0 || !IsDigit(units[start])) return (-1, -1);
        start++;
        var letters = "";
        for (var k = start; k < units.Count && letters.Length < CompositionText.MaxUnitWordLength && IsLetter(units[k]); k++) letters += units[k].Typed ?? units[k].Raw;
        foreach (var length in CompositionText.UnitLengths(letters))
        {
            if (length > i - start) return (start, start + length);
        }
        // 名前 + 数字の後ろの英単語 (iPhone16|Pro) は、型番の続きで、単位ではない
        if (i == start && IsOneLetterUnit(letters[0]))
        {
            var number = start - 1;
            while (number >= 0 && units[number].Raw is [var c] && (char.IsAsciiDigit(c) || c == '.')) number--;
            if (StartsWithNameWord(string.Concat(units.Skip(start).TakeWhile(u => u.Raw.Length > 0 && u.Raw.All(char.IsAsciiLetter)).Select(u => u.Raw)), string.Concat(units.Skip(number + 1).Take(start - number - 1).Select(u => u.Raw)), IsNameBefore(units, number))) return (-1, -1);
        }
        // 1 文字の単位 (4|K、100|m。要件 146)。すぐ後ろに大文字か読めない英字が続くなら略語 (3|DCG・4|kvm) なので、一覧の英単語 (4|K|stream) のときだけ
        return i == start && IsOneLetterUnit(letters[0]) && (letters.Length == 1 || StartsBundledWord(units, start + 1)) ? (start, start + 1) : (-1, -1);
    }

    /// <summary>
    /// 単位のすぐ後ろでは英単語でなく日本語と読む綴りか (60fps|made = まで、16GB|demo = でも、500ml|goto = ごと、100ml|i = 以上・入れて… の い。要件 133)。
    /// 単位が英語の区間になると、続く made や i を英文の続きとみなしていた。英字と覚えた語は、今までどおり英語。
    /// </summary>
    private bool IsKanaWordAfterUnit(string typed) => typed is "made" or "demo" or "goto" or "a" or "i" or "u" && Memory?.Get(typed) is not true;

    /// <summary>単位 k から、かなの単位が続いて英字の並びが終わるまでの読み。途中に読めない英字があるか、長すぎるときは空。</summary>
    private static string KanaToRunEnd(IReadOnlyList<CompositionUnit> units, int k, string pending)
    {
        const int longest = 8;
        var kana = "";
        for (; k < units.Count && units[k].Raw is [var first, ..] && char.IsAsciiLetter(first); k++)
        {
            if (units[k].Kana == units[k].Raw || kana.Length > longest) return "";
            kana += units[k].Kana;
        }
        return k < units.Count || pending.Length == 0 ? kana : pending is "n" or "nn" ? kana + "ん" : "";
    }

    /// <summary>名詞・英単語・単位のすぐ後ろに付く、助詞・です などの並びだけか (の、まで、からは、だけです)。した は入れない (5kgotoshita は goto した より 落とした)。</summary>
    private static bool IsNounEnding(string kana)
    {
        if (kana.Length == 0) return false;
        foreach (var ending in NounEndings)
        {
            if (kana.StartsWith(ending, StringComparison.Ordinal) && (kana.Length == ending.Length || IsNounEnding(kana[ending.Length..]))) return true;
        }
        return false;
    }

    internal static readonly string[] NounEndings =
    [
        "が", "を", "に", "で", "と", "の", "は", "も", "へ", "や", "か", "ね", "よ", "から", "まで", "より", "だけ", "しか", "なら", "など", "ごと", "ずつ", "ほど", "くらい", "ぐらい", "って", "けど",
        "だ", "です", "でした", "だった",
    ];

    /// <summary>
    /// 固有名詞の頭と同じ綴りが、日本語としても読めるか (要件 143)。ローマ字として読み切れて、4 文字 (doha・nata) か、
    /// よく使う語か、それに助詞が付いた形 (zende = ぜん|で、taiwa = たいわ)。amazo (あまぞ)・youtu (ようつ) は、名前の打ちかけ。
    /// </summary>
    private bool IsAlsoJapanese(string lower)
    {
        var analysis = _romaji.Analyze(lower);
        var kana = analysis.Kana;
        return ReadsAsJapanese(analysis) &&
            (lower.Length == 4 || Enumerable.Range(1, kana.Length).Any(to => (to == kana.Length || IsNounEnding(kana[to..])) && IsCommonReading(kana[..to])));
    }

    /// <summary>単位 i のすぐ前のかな。長音 (ー) は、のばしている前の音を見る。</summary>
    private static char? KanaBefore(IReadOnlyList<CompositionUnit> units, int i)
    {
        for (var k = i - 1; k >= 0; k--)
        {
            if (units[k].Kana is [.., var last] && last != 'ー') return last;
        }
        return null;
    }

    private readonly Dictionary<(string Span, string? Next, int Flags), bool> _spanCache = [];
    private LanguageMemory? _spanCacheMemory;
    private int _spanCacheMemoryVersion;
    private Detection.IWordChecker? _spanCacheChecker;

    private bool IsEnglishSpanCore(string span, bool atEnd, int before, bool? after, bool startOfInput, DetectionLevel level, bool final, bool unreadable, string? next, bool endsWord, bool noThenEnglish, bool startsWord)
    {
        // まだ続きを打つかもしれない末尾の区間 (打ちかけの英単語を英語と見てよい)。
        var growing = atEnd && !final;
        if (IsContraction(span)) return level != DetectionLevel.Manual || char.IsAsciiLetterUpper(span[0]);
        if (span.Length == 0 || !span.All(char.IsAsciiLetter)) return false;
        var lower = span.ToLowerInvariant();
        // 小文字で始まって途中に大文字がある区間 (iPC、meteSNS) は、固有名詞の書き方 (iPhone・eBay・macOS) でなければ 1 語ではない:
        // 小文字の部分は前の日本語の続き (atarashi|i|PC → あたらしいPC、motome|te|SNS → 求めてSNS)。
        if (char.IsAsciiLetterLower(span[0]) && span.Skip(1).Any(char.IsAsciiLetterUpper) && _proper.Canonical(lower) != span) return false;
        // 短い区間の最後の子音が、次の音と合わせて っ になる (u|lo|t + ti = ぉっち) なら、英単語 (lot) ではなく日本語の途中
        if (lower.Length <= 4 && next is [var following, ..] && char.ToLowerInvariant(following) == lower[^1] && lower[^1] is not ('a' or 'i' or 'u' or 'e' or 'o' or 'n') &&
            _romaji.AnalyzeFragment(lower[..^1]) is { IsValid: true, Partial: "" } &&
            // 同梱の一覧の 4 文字の語 + 助詞 (exam|mo、need|de) は、EndsWithDoubledConsonant が見分けている (要件 180)
            !(unreadable && lower.Length == 4 && lower[^1] is 'd' or 'k' or 'm' or 'w' or 't'))
        {
            return false;
        }
        // 数字のすぐ前の、ローマ字として読めない子音で始まる短い英字 (kaibunsho|rta|2026、ps5): 略語。日本語の打ちかけではない
        // ただし、単位 (またはその後ろの部分) + 助詞 (1.5|kg|to|100MB の kgto・gto) は略語ではない: 単位と助詞に分ける (要件 050)
        if (next is [var digit, ..] && char.IsAsciiDigit(digit) && span.Length is >= 2 and <= 6 && span.All(char.IsAsciiLetter) &&
            _romaji.AnalyzeFragment(lower[..2]) is { IsValid: false } &&
            !CompositionText.UnitWords.Any(u => TrailingParticles.Any(p => lower.Length > p.Length && lower.EndsWith(p, StringComparison.Ordinal) && u.EndsWith(lower[..^p.Length], StringComparison.Ordinal))))
        {
            return true;
        }
        // 日本語のすぐ後ろで、助詞 + 英単語 (dochira|mo|user の mouser) は、スペルチェッカーが 1 語と言っても 助詞 + 英単語
        // (同梱の英語の辞書の語は除く)。後ろの英単語の区間は、この後で別に見る。
        // ただし区間全体が同梱の英単語の一覧 (english-words.txt) の語 (derive・delivery・topics) なら、残りが同梱の表の語
        // (#69 の守りと同じ StartsWithParticleThenEnglishWord の意味) のときだけ分ける。スペルチェッカーだけが語と言う残りでは分けない:
        // 実機の NSSpellChecker は rive・livery・pics を英単語と答えるので、kyouhaderive が きょうはでりゔぇ、
        // kyounotopics が きょうのとpics になっていた (K82)。区間全体が一覧に無い語 (decarbonize) は、今までどおりスペルチェッカーにも聞く。
        // この除外は分けないほう (英字のまま) にしか働かない: 分けるのは、除外が無かったとき (K82 の前) に分けていた場合の一部だけ。
        if (before < 0 && Detection.DictionaryDetector.StartsWithParticle(lower) is { } leading && lower.Length - leading.Length >= 3 &&
            !_english.Words.ContainsWord(lower) && IsKnownEnglishWord(lower[leading.Length..]) &&
            !(Detection.BuiltInWordChecker.Shared.IsWord(lower) && !StartsWithParticleThenEnglishWord(lower)))
        {
            return false;
        }

        var inDictionary = _english.Words.ContainsWord(lower);
        // 知らない英字の語 + 助詞 (grok|ga、figma|de) は、助詞までを 1 語にしない。語の部分だけの区間はこの後で別に見る
        if (EndsWithParticleAfterUnknownWord(lower)) return false;
        // Windows のスペルチェッカーの英単語 (meeting, name …)。ローマ字の語 (kore, sore) まで含む緩いものなので、
        // ローマ字として読めない語か、前後の文脈で英語と分かるときだけ使う (同梱の辞書の語より弱い)。
        var conservative = level == DetectionLevel.Conservative;
        // 小書き文字の綴り (mala = まぁ, xtu = っ) で最後まで読める語は、日本語をわざわざ打っている。同梱の辞書の英単語以外は日本語。
        // (6 文字以上のスペルチェッカーの英単語は除く: chocolate の la = ぁ でも英語)
        var smallKanaSpelling = !_romaji.Analyze(lower).IsValid && _romaji.AnalyzeFragment(lower) is { IsValid: true, Partial: "" } && !(lower.Length >= 6 && IsSpellWord(lower));
        var spellWord = !inDictionary && !smallKanaSpelling && IsSpellWord(lower);
        var exact = inDictionary || (spellWord && !_romaji.Analyze(lower).IsValid);
        var prefix = growing && lower.Length >= 4 && !conservative && !smallKanaSpelling && _english.IsPrefix(lower);

        // 大文字で始まる語 (Shift を押して打った) は固有名詞や英文。1 文字 (I) でも、末尾まで打っている途中でも英語。
        // 手動でもこれだけは英語にする (Shift を押したのはユーザーの明示的な指定)。
        // 大文字で始まる語の後ろに記号が続く (Ah! Ooh, Wow.) なら、その語で終わっている: スペルチェッカーの語でも英語。
        if (char.IsAsciiLetterUpper(span[0]) && (exact || prefix || atEnd || (spellWord && next is [var symbol, ..] && !char.IsAsciiLetterOrDigit(symbol)))) return true;
        // 大文字で始まり、ローマ字として最後まで読めない語 (Tel の l) の後ろに : ; が続く (Tel: 03-…、Fax: …) なら、その語で終わっている英語 (項目名)。
        // 打っている途中 (Tel) は末尾の語として英語なので、: を打っても てl: に変えない。最後まで読める語は日本語のまま。
        // , . ! ? は日本語の句読点でもあるので対象にしない。
        if (char.IsAsciiLetterUpper(span[0]) && span.Length >= 3 && next is [var closing, ..] && closing is (':' or ';') &&
            !(_romaji.AnalyzeFragment(lower) is { IsValid: true, Partial: "" or "n" }) && !(Memory?.Get(lower) is false)) return true;
        if (level == DetectionLevel.Manual) return false;
        // 設定「日本語入力中は一覧の語をかなで変換する」(本家 #1023): 英語の辞書にある語でも、
        // 前が英語でない (日本語の続き・入力の先頭) なら日本語として扱う。英語の文の中と .exe は今までどおり英語。
        if (KanaInJapaneseMode() && before <= 0 && KanaInJapaneseModeWords.ContainsWord(lower)) return false;
        // 小書き文字の綴り (xe = ぇ) でしか最後まで読めない、同梱の辞書の 3 文字の英単語 (exe) は、日本語のすぐ後ろ・後ろに日本語が続くときも英字のまま
        // (korehaexedesu → これはexeです。入力の先頭の exewo → exeを と同じ。K98)。後ろの日本語を数えると えぇ になっていた。
        // 日本語の語の頭になる綴り (xa・xi で始まる語など) と固有名詞は除く。設定が ON のときは、上で一覧の語を先に かな にしている。
        if (inDictionary && smallKanaSpelling && lower.Length == 3 && before <= 0 && !_japanese.IsPrefix(lower) && !_proper.Contains(lower)) return true;
        // ユーザーが英字 / かなに直して覚えた語。ただし短くてローマ字として読める語 (go、no) は、日本語のすぐ後ろ
        // (nihon|go) では使わない (一度 go を英字で確定しただけで、日本語 が にほんgo になっていた)。
        // english-readable.txt の語 (main) を英字で覚えていても、続く 1 音とでよく使う語・ブランド名の頭になる (main + do = マインド) ときは、覚えた英字を使わない (Q11 の実機確認)。
        // 日本語の後ろでは覚えた英字を今までどおり使う (記号の後ろの `main`・(main) は、覚えた英字でしか英字にならないため。査読 R33 の 3 回目)。
        if (Memory?.Get(lower) is { } learned && !(learned && before < 0 && lower.Length <= 3 && _romaji.AnalyzeFragment(lower) is { IsValid: true, Partial: "" }) &&
            !(learned && ReadableEnglish.Value.ContainsWord(lower) && ContinuesJapaneseWord(lower, next))) return learned;
        // 5 文字以上の英単語で、ローマ字としても読めるもの:
        // - c 行の綴り (camera、coffee、class) は英語。日本語を打つときは k を使う (カメラ は kamera)。
        // - ローマ字として読むと ぢ・づ になる綴り (radio = らぢお、studio、audio) で、ふつうの日本語の語にならないなら英語。
        //   (sake・tokyo・suzuki のような日本由来の語は、ふつうのかなになるので、ここでは英語にしない)
        //   日本語の語にもなるもの (tomato = とまと、piano = ぴあの、anime) は、今までどおり前後の文脈で決める。
        // 日本語の辞書の語 (suzuki) と、慎重なときは使わない。続きと合わせて日本語の語になる (sense + i = せんせい) ときも使わない。
        if (lower.Length >= 5 && !conservative && (inDictionary || IsSpellWord(lower)) && !_japanese.IsPrefix(lower) &&
            !_proper.Contains(lower) && _romaji.AnalyzeFragment(lower) is { IsValid: true } &&
            !(next is { Length: > 0 } && IsCommonJapanese is { } common && !common(lower) && common(lower + next.ToLowerInvariant())))
        {
            if (lower.Contains('c') && !lower.Contains("ch")) return true;
            if (_romaji.AnalyzeFragment(lower).Kana.IndexOfAny(['ぢ', 'づ']) >= 0 && IsCommonJapanese?.Invoke(lower) != true) return true;
        }
        // ローマ字として最後まで読めても、日本語の語にならない英単語 (feature = ふぇあつれ、remote = れもて。dictionaries/english-readable.txt、#12)。
        // 日本語の語の始まりにもならない語だけを入れているので、後ろに日本語が続いても (feature|wo) 英語。
        // ただし、続く 1 音と合わせて日本語の語の頭になるなら日本語 (main + do = マインド・マインドセット。main + de = main で は英語。Q11)。
        // main・domain は、日本語のすぐ後ろでは使わない (う + まいんです = うまいんです、あまいんだよ、せまいんじゃない。査読 R33)。
        if (lower.Length >= 4 && ReadableEnglish.Value.ContainsWord(lower) && !ContinuesJapaneseWord(lower, next) &&
            !(!startOfInput && before < 0 && (NotAfterJapanese.Contains(lower) || HeadOnlyEnglish.Value.ContainsWord(lower)))) return true;
        // 助詞が続くときだけ英語にする語 (bike|wo・sedan|ni。english-readable-particle.txt、要件 180)
        if (IsEnglishBeforeParticle(lower, next, before, startOfInput)) return true;
        // c 行の綴りで読める語 (care = かれ、can = かん) が日本語の途中にあるなら、日本語を打っている (fucarete → ふかれて、shoucanshi → しょうかんし)。
        // 入力全体がその語だけのときは英語。
        if (!(startOfInput && atEnd))
        {
            if (lower.Contains('c') && _romaji.Analyze(RomajiDetector.ReadCRow(lower)) is { IsValid: true, Partial: "" or "n" }) return false;
            // v 行 (va = ゔぁ): 辞書の英単語 (video) でなければ日本語 (vanpaia → ゔぁんぱいあ → ヴァンパイア)。
            // スペルチェッカーの 5 文字以上の英単語 (invite、private) は、ゔぃ と読める綴りでも英語 (いんviteしました になっていた: 本家 c6b281e、issue #69)。
            // ただし 助詞 + 英単語 とも読める語 (de|vote = devote) は今までどおり (githubdevote → githubでvote。本家の c6b281e はここを壊す)。
            if (lower.Contains('v') && !lower.Contains('l') && !lower.Contains('x') && !inDictionary && !_proper.Contains(lower) &&
                !(lower.Length >= 5 && IsSpellWord(lower) && IsCommonJapanese?.Invoke(lower) != true && !StartsWithParticleThenEnglishWord(lower)) &&
                _romaji.AnalyzeFragment(lower) is { IsValid: true, Partial: "" or "n" })
            {
                return false;
            }
        }
        // 1 文字は英文の中の a / i だけ。
        // 1 文字は英文の中の a / i と、チャットの略し方の u (you)・r (are) だけ。前が英語の語なら英字 (A fool a fool a, for u / how r u)。
        // 語として独立している (後ろが空白・記号・終わり) ときだけ。後ろにかなが続く (HH|i|reta = HH いれた) なら日本語の 1 音。
        if (span.Length < 2) return lower is "a" or "i" or "u" or "r" && before >= 1 && !(next is { Length: > 0 } && char.IsAsciiLetter(next[0]));

        // 英語の固有名詞 (amazon, adobe, netflix) は、ローマ字として読めても英語。日本語の語と同じ綴りなら除く。
        // 短い名前 (ben, tom) の偶然の一致 (にほんごの|ben|きょう) を避けるため 4 文字以上。文の途中の区間なら
        // 5 文字以上 (きょうは|amazon|で) か、ローマ字として読めないもの。末尾の 4 文字の語は、日本語のすぐ後ろでなければ
        // (ある程度は の teido|ha を tei|doha = Doha にしない)。慎重なら、ローマ字として読めないものだけ。
        // ただし、ローマ字として最後まで読める固有名詞 (korea = これあ) の後ろに、助詞でない日本語が続くなら、日本語の語の途中
        // (korea|reka → これあれか。Korea|reka にしない)。助詞が続くなら固有名詞 (korea|de → Koreaで)。
        // 「n」で終わる語 (karen) は Analyze の Partial が "n" になる。続きと合わせて日本語の語になるなら、
        // 固有名詞ではなく日本語の語の途中 (karenda- → カレンダー。本家 #920・#965)。
        if (lower.Length >= 4 && _proper.Contains(lower) && next is { Length: > 0 } && char.IsAsciiLetter(next[0]) &&
            (_romaji.Analyze(lower) is { IsValid: true, Partial: "" } || _japanese.IsPrefix(lower + next.ToLowerInvariant())) &&
            (Detection.DictionaryDetector.StartsWithParticle(next.ToLowerInvariant()) is null ||
             // 続きが助詞で始まっても、続きと合わせて japanese.txt の語の頭になる (karen + to = karento = カレント。本家 #1596) なら日本語の語の途中
             _japanese.IsPrefix(lower + next.ToLowerInvariant())))
        {
            return false;
        }
        if (lower.Length >= 4 && _proper.Contains(lower) && !_japanese.Words.ContainsWord(lower) &&
            (conservative ? !_romaji.Analyze(lower).IsValid : (atEnd && before >= 0) || lower.Length >= 5 || !_romaji.Analyze(lower).IsValid))
        {
            return true;
        }
        // 打ちかけの固有名詞 (goog・amaz) は、打ち終える前から英字で見せる。ただし、日本語のすぐ後ろで、日本語としても読める綴りは、日本語の語の終わりとみて待つ
        // (こん|doha、つ|mari、にほん|deno。要件 143)。語の頭と英語の後ろは、名前を打ち始める所なので待たない。
        if (growing && lower.Length >= 4 && !conservative && !smallKanaSpelling && _proper.HasPrefix(lower) && !_japanese.IsPrefix(lower) &&
            (before >= 0 || startsWord || !IsAlsoJapanese(lower))) return true;

        // 英単語で、ローマ字として読めない英字を含む (zoom + でかいぎ → m が読めない)。日本語の文の途中でも英語。
        // 日本語の後ろで、助詞 + 読めない英字 (の + ts: jissainotsyu) は、英単語 (not) ではなく 助詞 + 英字。
        // 助詞の後ろがローマ字の打ちかけ (ts = つ) のときだけ。ローマ字にならない (he + lp: help) なら英単語。
        if (unreadable && before < 0 && Detection.DictionaryDetector.StartsWithParticle(lower) is { } particle && lower.Length - particle.Length <= 2 &&
            _romaji.AnalyzeFragment(lower[particle.Length..]).IsValid) return false;
        // 同梱の辞書の英単語で、ローマ字としては促音 (っ) を使わないと読めない語 (issue = いっすえ, apple) は英語。
        // 日本語の語 (の先頭) なら除く。
        if (inDictionary && lower.Length >= 4 && _romaji.Analyze(lower) is { IsValid: true, Sokuon: > 0 } && !_japanese.IsPrefix(lower)) return true;
        // 2 文字でも、同梱の辞書の語で読めない英字がある (ok + notasuku の k) なら英語。
        if (unreadable && (exact || spellWord) && (lower.Length >= 3 || inDictionary)) return true;

        // 英語とも日本語とも読める語 (sushi, repo, make) は前後の両方で決める。前が英語なら +1・日本語なら -1、
        // 後ろも同じように数え、合計が必要な点数に届けば英語 (どちらも分からない・食い違うときは日本語)。
        // 入力の先頭で末尾まで打っている途中なら英単語の先頭でも数える (英文の続きを打っている途中を英字で見せる)。
        // 変換ボックス内の英語区間の続きは、偶然の一致 (google + de) を避けるため 3 文字以上の英単語そのものだけ。
        // 助詞などと同じ 2 文字の語 (no, to, ga) は、前後の両方が英語のときだけ (標準)。
        var ambiguous = level switch
        {
            // 積極的でも、助詞と同じ形の 2 文字 (ni, ga) は英単語の先頭というだけでは英語にしない。
            DetectionLevel.Aggressive => startOfInput && atEnd ? exact || spellWord || (!final && lower.Length >= 3 && _english.IsPrefix(lower)) : exact || spellWord,
            DetectionLevel.Conservative => (exact || spellWord) && (lower.Length >= 3 || before >= 2),
            _ => startOfInput && endsWord ? exact || spellWord :
                startOfInput && atEnd ? exact || spellWord || lower.Length == 1 || (!final && !smallKanaSpelling && _english.IsPrefix(lower)) : (exact || spellWord) && lower.Length >= 3,
        };
        var needed = level switch
        {
            DetectionLevel.Aggressive => 1,
            DetectionLevel.Conservative => 2,
            // 助詞と同じ形の 2 文字の語 (no, to, ga) は両側が必要。子音で終わる語 (is, at, my) は日本語の語にならないので片側でよい。
            _ => lower.Length <= 2 && _romaji.Analyze(lower) is { IsValid: true, Partial: "" or "n" } ? 2 : 1,
        };
        // 前の語が英語 (Tell・Not・Let・Why・I) で、続く語が me・do・we のとき (Tell me more・Not me・We do・Let me go・Why do we go) は、前の 1 語だけでも英語にする。
        // 標準では助詞と同じ形の 2 文字の語 (no・to) と同じに、前後の両方が英語でないと英語にしないので、英文の末尾や途中の me・do が め・ど になっていた (本家 #1185 の B 群。要件 038)。
        // 前が日本語 (before < 0) のときは今までどおり (kyouha me → きょうは め)。
        if (lower is "me" or "do" or "we" && before >= 1) needed = 1;
        // スペルチェッカーだけが知っている、最後までローマ字として読める語 (shite, kore) は、前の英単語 1 つ (push) では足りない
        // (pushshite → pushして)。英文の続き (+2) か、前後の両方が英語のときだけ。
        if (spellWord && !inDictionary && _romaji.Analyze(lower) is { IsValid: true, Partial: "" }) needed = Math.Max(needed, 2);
        // 略語の形の辞書の語 (api) の後ろが の + 英単語 (apinoerror の no + error) なら、後ろは英語として数える
        // (後ろを常に日本語と数えると api が あぴ になる。要件 001)。日本語の語 (sore・are) と、略語でない語 (sake・take) は今までどおり。
        if (noThenEnglish && after == false && inDictionary && !_japanese.Words.ContainsWord(lower)) after = true;
        // 前が英文でも、後ろが日本語なら英文の強さは数えない (I love |sushi| が好き → 食い違うので日本語)。
        if (ambiguous && (after == false ? Math.Min(before, 1) : before) + Score(after) >= needed) return true;
        var analysis = _romaji.Analyze(lower);
        if (!exact && !prefix && !spellWord) return false;

        if (!analysis.IsValid)
        {
            if (!exact && !prefix) return false;
            // 日本語のすぐ後ろの短い英単語 (thin) が、変換ボックスの綴り (thi = てぃ) では最後まで読めて、続き (gu) とも読めるなら、
            // 外来語のカタカナ (hosu|thin|gu = ホスティング) を打っている途中。英単語にしない (ほすthinぐ になっていた。本家 #153、P45-2)。
            // ただし、同梱の辞書の 4 文字の語で、小書きの l・x (le = ぇ) を使わないと読めない綴り (file = ふぃぇ) の後ろが助詞 (file|wo) なら、
            // 外来語の途中ではなく英単語 (要件 050。nofilewo が のふぃぇを になっていた)
            if (before < 0 && !atEnd && lower.Length <= 4 && next is { Length: > 0 } && char.IsAsciiLetter(next[0]) &&
                _romaji.AnalyzeFragment(lower) is { IsValid: true, Partial: "" or "n" } &&
                _romaji.AnalyzeFragment(lower + next.ToLowerInvariant()).IsValid &&
                !(inDictionary && smallKanaSpelling && lower.Length == 4 && lower.IndexOfAny(['l', 'x']) > 0 && !_japanese.IsPrefix(lower) &&
                  Detection.DictionaryDetector.StartsWithParticle(next.ToLowerInvariant()) is not null))
            {
                return false;
            }
            if (!exact && smallKanaSpelling) return false;
            // 日本語のすぐ後ろの 2 文字の語で、変換ボックスでは読める綴り (こ + we = こうぇ、wi = うぃ) は日本語。
            if (smallKanaSpelling && lower.Length <= 2 && before < 0) return false;
            // 日本語のすぐ後ろの 2 文字以下で同梱辞書に無い語 (実機の NSSpellChecker が英単語と返す nm・np など) は英語にしない
            // (anm → あnm、sanm → さnm、anp → あnp になっていた。要件 090。同梱辞書の ok・pc などは今までどおり)。
            if (before < 0 && lower.Length <= 2 && !inDictionary) return false;
            // ローマ字として読めない英単語。途中の区間は 3 文字以上だけ (短い語の偶然の一致を避ける)。
            return (atEnd && (exact || !conservative)) || span.Length >= 3;
        }
        // ローマ字として読めても、末尾が子音の英単語 (git, zoom, about) で、日本語の語の途中でもないなら英語。
        // スペルチェッカーだけが知っている語 (meeting, my) は、前が日本語でないときだけ。
        // 打ち終わっていれば、日本語の語の打ちかけ (it → itai) かどうかは気にしなくてよい。
        var notJapanesePrefix = final || !_japanese.IsPrefix(lower);
        if (spellWord && atEnd && before >= 0 && analysis.Partial.Length > 0 && analysis.Partial != "n" && notJapanesePrefix) return true;
        return atEnd && exact && (!conservative || lower.Length >= 3) && analysis.Partial.Length > 0 && analysis.Partial != "n" && notJapanesePrefix;
    }

    /// <summary>
    /// かな入力 (JIS) の区間が英語か。打ったキーの英字 (Raw) が英単語で、かなとしては日本語の語にならないなら英語。
    /// かなとしても日本語の語 (の先頭) になるなら、ローマ字入力の「英語とも日本語とも読める語」と同じく前後の文脈で決める。
    /// </summary>
    private bool IsEnglishSpanKana(string span, string kana, bool atEnd, int before, bool? after, DetectionLevel level, bool final = false)
    {
        if (span.Length == 0 || !span.All(char.IsAsciiLetter)) return false;
        var lower = span.ToLowerInvariant();
        var inDictionary = _english.Words.ContainsWord(lower) || (lower.Length >= 4 && _proper.Contains(lower));
        // キー列が偶然スペルチェッカーの語になることがあるので、スペルチェッカーの語は 4 文字以上だけ。
        var word = inDictionary || (lower.Length >= 4 && IsSpellWord(lower));
        var prefix = atEnd && !final && level == DetectionLevel.Aggressive && lower.Length >= 4 && _english.IsPrefix(lower);

        // Shift を押して打った大文字で始まる語は英語 (手動でも)。
        if (char.IsAsciiLetterUpper(span[0]) && (word || prefix || atEnd)) return true;
        if (level == DetectionLevel.Manual) return false;
        if (Memory?.Get(lower) is { } learned) return learned;
        if (!(word || prefix) || lower.Length < 2) return false;

        var japanese = _kana?.IsJapaneseWordOrPrefix(kana) == true;
        var context = (after == false ? Math.Min(before, 1) : before) + Score(after);
        if (context >= (level == DetectionLevel.Conservative ? 2 : 1)) return true;
        if (japanese || context < 0) return false;
        var minimum = level switch { DetectionLevel.Aggressive => 2, DetectionLevel.Conservative => 4, _ => 3 };
        return lower.Length >= minimum;
    }

    // 大文字で終わる略語と見なす頭の最小の長さ。3 文字以下 (McA・LeB) は名前の途中、4 文字以上 (PlanB・TypeA) は英単語 + 大文字 1 文字として略語に残す
    // (本家 yksr-melt/Meltype の 1640142 / issue #266 と同じ変更)
    private const int MinCamelAcronymLength = 4;

    // SNS の X の後ろでだけ助詞として見る、2 音以上の助詞 (Xnado → Xなど、Xkara → Xから)。
    // ほかの大文字 1 文字には広げない: 名前 (Ishikawa → Iしかわ、Imadegawa → Iまでがわ、Okara → Oから) を区切ってしまうため (査読 R32)。
    // や (Xya) は入れない。全体の助詞の表 (DictionaryDetector) は変えない。
    private static readonly string[] ParticlesAfterX = ["kara", "made", "nado", "nara", "nante", "yori", "dake", "shika", "sika", "bakari", "kurai", "gurai"];

    /// <summary>
    /// 大文字で終わる略語 (OCR、AutoIME、PlanB) か。McA・LeB のように、短い頭 (Mc・Le) の後ろの大文字で終わるものは、
    /// 略語ではなく名前 (McAfee・LeBron) の途中と見る (本家 issue #266)。
    /// </summary>
    private static bool EndsWithAcronym(string head) =>
        head.Length >= 2 && char.IsAsciiLetterUpper(head[^1]) && !(head.Length < MinCamelAcronymLength && char.IsAsciiLetterLower(head[^2]));

    /// <summary>
    /// 大文字で始まる語 (Shift を押して打った) の後ろに日本語が続いているなら、その語の終わり (単位の位置)。無ければ -1。
    /// 大文字で始まる区間は末尾まで英語になるので、そのままでは AutoIMEnotesuto → 全部英字 になってしまう。
    /// 語は、知っている英単語 (Github) か、大文字で終わる語 (AutoIME, OK, NHK)。後ろは 3 文字以上の小文字で、ローマ字として読めるもの。
    /// </summary>
    private int CapitalizedWordEnd(IReadOnlyList<CompositionUnit> units, int start, string pending, bool final, bool precededByEnglish = false)
    {
        // 見るのは、次の記号・数字・空白まで (長い文の OCR|woshi, … では、後ろの , までの woshi を見る)
        var n = start;
        while (n < units.Count && units[n].Raw.All(char.IsAsciiLetter) && units[n].Raw.Length > 0) n++;
        if (n < units.Count) pending = "";
        var whole = Raw(units, start, n) + pending;
        // 2 文字目が大文字の語 (iPad、iPhone、eSports) も、知っている語なら同じように区切る (iPad|deii → iPad でいい)
        var lowerStart = whole.Length >= 2 && char.IsAsciiLetterLower(whole[0]) && char.IsAsciiLetterUpper(whole[1]);
        if (whole.Length == 0 || !char.IsAsciiLetterUpper(whole[0]) && !lowerStart) return -1;
        // 全体が英単語・固有名詞 (Tokyo, Github) なら区切らない。
        if (IsKnownCapitalizedWord(whole)) return -1;
        // 略語・知っている語 + 助詞 + 大文字で始まる次の語 (URL|wo…PDF、ChatGPT|de|CSV、JavaScript|to|Python) は、最初の助詞の前で区切る (要件 050)。
        // 下の探し方は長い頭から見るので、後ろの略語までを 1 語にしていた (URLwoshirasetekudasaiPDF|wo、ChatGPTdeCSV|wo)。
        // 英字の語の途中 (parse|JSONtoObject のように、前の英語の区間に空白なしで続く) では使わない (コードの識別子。要件 050 の査読)
        var midWord = start > 0 && precededByEnglish && units[start - 1].Raw is [.., var last] && char.IsAsciiLetter(last);
        if (!midWord && EarliestParticleBeforeCapital(units, start, n) is var early and > 0) return early;
        for (var k = n - 1; k > start; k--)
        {
            var head = Raw(units, start, k);
            if (!head.All(char.IsAsciiLetter)) continue;
            if (lowerStart && !(head.Length >= 3 && IsKnownCapitalizedWord(head))) continue;
            // 大文字の略語に小文字が続いた形 (AIde、AIni) は語ではない。略語 (AI) の後ろがローマ字 (dekiru) と見る (本家 #129、P45-10)
            if (IsAcronymWithLowerTail(head)) continue;
            // 後ろは小文字のローマ字 (長音の - を含んでもよい: TSyu-za- の yu-za-)。
            var rest = Raw(units, k, n) + pending;
            // 後ろが助詞 1 つだけ (OCR|wo、English|ga) なら 2 文字でもよい
            if ((rest.Length < 3 && Detection.DictionaryDetector.StartsWithParticle(rest) != rest) || !rest.All(c => char.IsAsciiLetterLower(c) || c == '-') || !char.IsAsciiLetterLower(rest[0])) continue;
            // 知っている英単語・略語 (English、OCR) の後ろが助詞で始まるなら、その後ろに英単語が続いても (English|wo|happy) 区切る
            var knownHead = EndsWithAcronym(head) || head.Length >= 3 && IsKnownCapitalizedWord(head) || head.Length >= 4 && IsSpellWord(head.ToLowerInvariant());
            if (knownHead && Detection.DictionaryDetector.StartsWithParticle(rest) is not null) return k;
            var analysis = _romaji.AnalyzeFragment(rest.Replace("-", ""));
            // 日本語の後ろに英字の語が続く (AWS|sikaku|google、確定するときの AWS|sikaku|github) なら区切る (要件 151)。それ以外 (URL|param) は、読めなければ区切らない
            if ((!analysis.IsValid || (final && analysis.Partial.Length > 0 && analysis.Partial != "n")) && !IsJapaneseThenWord(whole, head, rest, final)) continue;
            // 大文字で終わる略語 (OCR)、知っている語 (Tokyo)、スペルチェッカーの 4 文字以上の語 (English)
            if (EndsWithAcronym(head) || head.Length >= 3 && IsKnownCapitalizedWord(head) || head.Length >= 4 && IsSpellWord(head.ToLowerInvariant())) return k;
            // 大文字 1 文字 + 助詞で始まるローマ字 (A|nisiyouka → Aにしようか、B|noan → Bの案)。
            // 名前 (Tanaka、Hanako) を区切らないよう、後ろが助詞で始まるときだけ。
            if (head.Length == 1 && char.IsAsciiLetterUpper(head[0]) && Detection.DictionaryDetector.StartsWithParticle(rest.Replace("-", "")) is not null) return k;
            // SNS の X の後ろだけは、2 音以上の助詞 (Xnado → Xなど、Xkara → Xから) でも区切る。
            if (head == "X" && ParticlesAfterX.FirstOrDefault(rest.Replace("-", "").StartsWith) is not null) return k;
        }
        // 後ろに大文字で始まる語が続く (Japanese|to|English…) と、後ろが小文字だけにならず上では区切れない。
        // 次の大文字の前までを見て、知っている語 + 助詞で始まるローマ字 (Japanese|to) なら区切る。
        var camel = start + 1;
        while (camel < n && !units[camel].Raw.Any(char.IsAsciiLetterUpper)) camel++;
        for (var k = camel - 1; camel < n && k > start; k--)
        {
            var head = Raw(units, start, k);
            var rest = Raw(units, k, camel);
            if (!rest.All(char.IsAsciiLetterLower) || Detection.DictionaryDetector.StartsWithParticle(rest) is null || !_romaji.AnalyzeFragment(rest).IsValid) continue;
            if (head.Length >= 3 && IsKnownCapitalizedWord(head) || head.Length >= 4 && IsSpellWord(head.ToLowerInvariant())) return k;
        }
        return -1;
    }

    /// <summary>
    /// 単位 i が小文字の i 1 つで、すぐ後ろが大文字で始まり、i から始まる知っている名前 (iOS・iMac・iPad・iPhone) が続き、
    /// 日本語の区間 (japaneseStart〜i) の後ろに i を付けた綴りが、4 文字以上の日本語の辞書の語 (japanese.txt。利用者辞書を含む: atarashii・kawaii・ookii) で終わるか (要件 076)。
    /// </summary>
    private bool AdjectiveIBeforeIName(IReadOnlyList<CompositionUnit> units, int japaneseStart, int i, string pending)
    {
        if (units[i].Raw != "i" || i + 1 >= units.Count || units[i + 1].Raw is not [var capital, ..] || !char.IsAsciiLetterUpper(capital)) return false;
        var before = Raw(units, japaneseStart, i);
        if (before is not [.., 'i']) return false;
        var end = i + 1;
        while (end < units.Count && units[end].Raw.Length > 0 && units[end].Raw.All(char.IsAsciiLetter)) end++;
        var name = false;
        for (var e = end; e > i + 1 && !name; e--) name = IsKnownCapitalizedWord(Raw(units, i, e) + (e == units.Count ? pending : ""));
        if (!name) return false;
        var withI = before + "i";
        for (var length = 4; length <= withI.Length; length++)
        {
            if (_japanese.Words.ContainsWord(withI[^length..])) return true;
        }
        return false;
    }

    /// <summary>
    /// start から、助詞 1 つ (to・no・de・wo …、小文字だけ) のすぐ後ろに大文字で始まる単位が続くなら、その助詞の終わり (単位の位置)。無ければ -1 (要件 054)。
    /// </summary>
    private static int ParticleBeforeCapitalEnd(IReadOnlyList<CompositionUnit> units, int start)
    {
        for (var end = start + 1; end < units.Count; end++)
        {
            if (!units[end - 1].Raw.All(char.IsAsciiLetterLower)) return -1;
            if (units[end].Raw is [var head, ..] && char.IsAsciiLetterUpper(head)) return IsParticle(Raw(units, start, end)) ? end : -1;
        }
        return -1;
    }

    /// <summary>
    /// 大文字で始まる語の並び (start〜n、英字だけ) の中で、略語 (大文字で終わる 2 文字以上) か知っている語 (3 文字以上) の頭の直後に、
    /// 助詞で始まる小文字のローマ字が次の大文字の直前まで続く、最初の位置 (要件 050)。無ければ -1。
    /// 例: URL|woshirasetekudasai|PDF、ChatGPT|de|CSV、JavaScript|to|Python、Python|no|API。
    /// 頭から次の大文字の後ろまでが 1 つの知っている語 (PhotoShop の Pho|to|Shop) なら区切らない。
    /// </summary>
    private int EarliestParticleBeforeCapital(IReadOnlyList<CompositionUnit> units, int start, int n)
    {
        // 小文字で始まる語 (parseJSON|to|Object・loadCSV|to|Table のコードの識別子) には使わない
        if (!char.IsAsciiLetterUpper(units[start].Raw[0])) return -1;
        for (var capital = start + 1; capital < n; capital++)
        {
            // 次の大文字の単位 (小文字の後ろのものだけ: URL の R・L は語の途中)
            if (!char.IsAsciiLetterUpper(units[capital].Raw[0]) || !char.IsAsciiLetterLower(units[capital - 1].Raw[^1])) continue;
            // 小文字が続く所の頭から順に (最初の助詞で区切る)
            var lowerStart = capital;
            while (lowerStart > start + 1 && units[lowerStart - 1].Raw.All(char.IsAsciiLetterLower)) lowerStart--;
            for (var k = lowerStart; k < capital; k++)
            {
                var head = Raw(units, start, k);
                var rest = Raw(units, k, capital);
                if (Detection.DictionaryDetector.StartsWithParticle(rest) is null || !_romaji.AnalyzeFragment(rest).IsValid) continue;
                if (IsAcronymWithLowerTail(head)) continue;
                if (!(EndsWithAcronym(head) || head.Length >= 3 && IsKnownCapitalizedWord(head))) continue;
                // 小文字の部分そのもの (AI|note|Book) か、頭の最後の大文字 + 小文字の部分 (A|I+dea|Lab の Idea) が 4 文字以上の英単語なら、名前の続きなので区切らない
                if (rest.Length >= 4 && IsKnownEnglishWord(rest) || rest.Length >= 3 && char.IsAsciiLetterUpper(head[^1]) && IsKnownEnglishWord(head[^1] + rest)) continue;
                // 頭 + 助詞 + 次の語の一部が 1 つの知っている語 (PhotoShop = photoshop) なら区切らない
                var longer = false;
                for (var e = n; e > capital && !longer; e--) longer = IsKnownCapitalizedWord(Raw(units, start, e));
                if (longer) return -1;
                return k;
            }
        }
        return -1;
    }

    /// <summary>
    /// 大文字 2 文字以上の後ろに小文字が続く (AIde・GPTni)。iOS・IDEs のような知っている書き方でなければ、
    /// 1 つの語ではなく、略語 + ローマ字の打ち始め。(本家 #129、P45-10)
    /// </summary>
    private bool IsAcronymWithLowerTail(string head)
    {
        var upper = 0;
        while (upper < head.Length && char.IsAsciiLetterUpper(head[upper])) upper++;
        return upper >= 2 && upper < head.Length && head[upper..].All(char.IsAsciiLetterLower) && !IsKnownCapitalizedWord(head);
    }

    // - を付けて使う英語の接頭辞 (e-mail、re-do、co-op、x-ray)。接頭辞 + - + 3 文字以上の英単語なら英語。
    // 1 文字の母音 (o-bun = オーブン) は日本語の長音とまぎらわしいので e と x だけ。
    private static readonly HashSet<string> HyphenPrefixes = ["e", "x", "re", "co", "ex", "non", "anti", "semi", "multi", "pre", "sub", "post", "mid", "self", "well"];

    // 接頭辞の規則では拾えない、- の入ったよく使う英単語 (後ろが 2 文字以下など)
    private static readonly HashSet<string> HyphenatedWords = ["bio-break", "co-op", "re-do", "x-ray", "t-shirt", "wi-fi", "hi-fi", "lo-fi", "sci-fi", "e-book", "e-sports", "k-pop", "j-pop", "j-rock", "j-core", "p-hub", "talk-admin", "r-18", "sub-6", "gpt-6.7", "gpt-oss", "create-next-app", "create-react-app", "a-z", "u-turn", "check-in", "log-in", "sign-in", "add-on", "plug-in", "built-in", "follow-up", "set-up", "pop-up", "drop-down", "blu-ray"];
    // 日本語のローマ字の途中を英語の接頭辞と誤認しないよう、日本語に続けて拾うのは明示した英数字表記だけ。
    private static readonly HashSet<string> NumericHyphenatedWords = ["r-18", "sub-6", "gpt-6.7"];

    /// <summary>- を付けて使う英語の接頭辞か (e、re、co …)。英数状態で、- の後を見てから英語か決めるのに使う。</summary>
    public static bool IsHyphenPrefix(string lower) => HyphenPrefixes.Contains(lower);

    /// <summary>- の入った英単語か (e-mail、co-op、re-do、x-ray)。</summary>
    public bool IsHyphenatedEnglishWord(string lower)
    {
        if (HyphenatedWords.Contains(lower)) return true;
        var dash = lower.IndexOf('-');
        if (dash <= 0 || lower.IndexOf('-', dash + 1) >= 0) return false;
        var rest = lower[(dash + 1)..];
        // re-n|map (れーん + map)・co-n|map (こーん + map) は、接頭辞ではなく長音の後ろの ん (要件 181)
        if (NamesAfterFinalN.Contains(rest)) return false;
        return HyphenPrefixes.Contains(lower[..dash]) && rest.Length >= 3 && rest.All(char.IsAsciiLetterLower) && IsKnownEnglishWord(rest);
    }

    /// <summary>語の頭になる開きの記号 (`「『(（"'[) と、対応する閉じの記号。</summary>
    private static readonly Dictionary<string, string> WordOpeners = new()
    {
        ["`"] = "`", ["「"] = "」", ["『"] = "』", ["("] = ")", ["（"] = "）", ["\""] = "\"", ["'"] = "'", ["["] = "]",
    };

    /// <summary>打った 1 単位が空白か開きの記号なら、その次は語の頭。</summary>
    internal static bool IsWordBoundaryRaw(string raw) => raw.Length > 0 && (raw.All(char.IsWhiteSpace) || WordOpeners.ContainsKey(raw));

    /// <summary>
    /// キャレットの前の確定済みの文字列の次が語の頭か (保護区間を始めてよいか)。
    /// 前の文字が無い・分からない (null・空)・空白・開きの記号なら語の頭。それ以外 (日本語を確定した直後の /fuka) は語の途中。
    /// </summary>
    /// <param name="codeApp">コード系アプリか。そうなら、前の文字が ASCII (英字・記号) でも語の頭とみなす。末尾の ASCII 数字の並びはとばして、その前の文字で決める (sleep 10・v2・10 は語の頭、予算は10・第3 は語の途中)。日本語に当たる ASCII 以外の文字のあとは語の途中。</param>
    public static bool IsWordStartAfter(string? preceding, bool codeApp = false)
    {
        if (string.IsNullOrEmpty(preceding) || char.IsWhiteSpace(preceding[^1]) || WordOpeners.ContainsKey(preceding[^1].ToString())) return true;
        if (!codeApp) return false;
        var end = preceding.Length;
        while (end > 0 && char.IsAsciiDigit(preceding[end - 1])) end--;
        return end == 0 || char.IsWhiteSpace(preceding[end - 1]) || WordOpeners.ContainsKey(preceding[end - 1].ToString()) || char.IsAscii(preceding[end - 1]);
    }

    /// <summary>
    /// キャレットの前が数字で終わり、英文の続きではないか (100・1,000・今日は100)。最後の改行・日本語の文字より後ろに英字 (é・キリル文字など ASCII 以外の英字も含む) が無く、空白を除いた最後が数字。
    /// (I have 2・GitHub 100・abc2 は英字があるので false。先頭の , を半角に固定するかの判断に使う。要件 081 の 100, → 100、 と考え方をそろえる)
    /// </summary>
    public static bool IsNumberAfter(string? preceding)
    {
        if (string.IsNullOrEmpty(preceding)) return false;
        var end = preceding.Length;
        while (end > 0 && char.IsWhiteSpace(preceding[end - 1])) end--;
        if (end == 0 || !char.IsAsciiDigit(preceding[end - 1])) return false;
        for (var i = end - 1; i >= 0; i--)
        {
            var c = preceding[i];
            if (c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085') break;
            if (char.IsAsciiLetter(c)) return false;
            if (IsJapaneseStop(c)) break; // かな・漢字・日本語の句読点・全角形 (日本語の文): ここで遡りをやめる
            if (c >= 0x80 && char.IsLetter(c)) return false; // é・キリル文字など ASCII 以外の英字は英語とみなす。全角空白・引用符・ダッシュ・…・絵文字 (サロゲート) は飛ばして遡る
        }
        return true;
    }

    /// <summary>IsNumberAfter が遡りをやめる日本語の文字: かな (長音 ー を含む) U+3040–30FF、CJK 漢字 U+3400–9FFF・U+F900–FAFF、CJK の句読点・括弧 U+3001–303F (全角空白 U+3000 は除く)、全角形・半角カナ U+FF01–FFEF。</summary>
    private static bool IsJapaneseStop(char c) =>
        c is >= '\u3001' and <= '\u303F' or >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF01' and <= '\uFFEF';

    /// <summary>キャレットの前が改行のあとか (最後の改行 \n・\r・U+2028・U+2029・U+0085 より後ろが空白 (半角・タブ・全角) だけ。空も含む)。オプション (-name) の「直前が英語」は同じ行の英語だけ。</summary>
    public static bool IsNewlineAfter(string? preceding)
    {
        if (string.IsNullOrEmpty(preceding)) return false;
        for (var i = preceding.Length - 1; i >= 0; i--)
        {
            var c = preceding[i];
            if (c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085') return true;
            if (!char.IsWhiteSpace(c)) return false;
        }
        return false;
    }

    /// <summary>
    /// コード系アプリの語の頭で、打ち終わりに英字のままにするコマンド名 (K79。小文字の英字のあとに数字が 0 個以上・完全一致)。今の判定で、Space で変換が始まる・確定で日本語になるものだけを入れる。
    /// </summary>
    public static readonly HashSet<string> CommandNames = new(StringComparer.Ordinal)
    {
        // 英語と判定されず、Space で変換が始まる (cd・ls・rm・cp・df・sh・gh・rg・fd・jq・wc)・確定で日本語になる (ln → lん、du → づ、vi → ゔぃ、su → す、man → まん、make → まけ、
        // sudo → すど、open → おぺん、node → ので、go → ご、bun → ぶん、nano → なの、more → もれ、uv → うv、eza → えざ、env → えんv、unalias → うなぃas)
        "cd", "ls", "rm", "cp", "ln", "du", "df", "vi", "su", "sh", "man", "make", "sudo", "open", "node", "go", "bun", "nano", "more", "gh", "uv", "rg", "fd", "jq", "eza", "wc", "env", "unalias",
        // `--repro` で Space・Enter を試して崩れたもの (bg・fg・tr・bc は Space で変換が始まる。dd → っd、nc → んc、uname → うなめ、nohup → のふp、time → ちめ、date → だて、tee → てえ)
        "bg", "fg", "tr", "bc", "dd", "nc", "uname", "nohup", "time", "date", "tee",
        // 指示書で崩れると挙げられた。同梱の英単語の一覧では崩れない。原因は未確認 (echo → えちょ、code → こで)
        "echo", "code",
        // 英単語 + 数字の名前 (python3 → python + 3 で最後の区間が日本語になり、Space で変換が始まって空白が消える。pip3 も同じ。要件 030)
        "python3", "pip3",
    };

    /// <summary>キャレットの前の文字が開きの記号 (`「『(（"'[) ならその記号。無ければ null (保護区間の範囲を閉じの記号までにするため)。</summary>
    public static string? OpenerBefore(string? preceding) =>
        !string.IsNullOrEmpty(preceding) && WordOpeners.ContainsKey(preceding[^1].ToString()) ? preceding[^1].ToString() : null;

    /// <summary>
    /// 保護区間 (1-4a): 語の頭 (入力の先頭か空白・開きの記号の後) から始まる パス・オプション・変数 の終わり (単位の位置)。無ければ -1。
    /// 入力の先頭 (start == 0) が語の頭かは startsWord で決める (直前に日本語を確定した直後の /fuka・/iie を守らないため)。
    /// ・パス: ./ ../ ~/ のあとか、/ のあとにパスの要素が続く (a/b・1/2・/// は守らない)。パスの判定は本家 1.2.1 の ProtectedSpanScanner.TryPosixPath
    ///   (GPL-3.0-or-later、Copyright (C) 2026 0924haruto12) と同じ規則。範囲は本家と違い、空白まで。
    /// ・オプション (Mac 独自): - + 英字は、ローマ字として読めない (-xzvf)・大文字を含む (-Wall)・1〜2 文字で終わる (-la)・直前が英語 (find . -name) のとき。
    ///   -- + 英字 (小説・台詞の「ーー」と同じ打ち方) も同じく絞る: = を含む (--color=auto)・- で区切った部分のどれかがローマ字として最後まで読めない (--no-install・--dry-run)・
    ///   最初の英字がローマ字として読めない (--help・--force)・大文字を含む・直前が英語のときだけ。--sorekara・--sate・--ko-hi-wo (長音の -) は守らない。
    /// ・変数 (Mac 独自): $ のあとが英字か { ($HOME、${PATH}。$100 は守らない)。
    /// 範囲は空白か入力の終わりまで。開きの記号の直後から始まったときは、対応する閉じの記号まで (`./build.sh` wo → `./build.sh` を)。
    /// ただしパス・変数の最後の要素が拡張子付きなら、<see cref="DotSuffixEnd"/> の終わりで止める
    /// (./build.shde → ./build.sh|で)。拡張子が無ければ空白まで英字のまま (/tmp/fooni)。
    /// </summary>
    private int ProtectedEnd(IReadOnlyList<CompositionUnit> units, int start, string pending, bool final, bool startsWord, Func<int, bool> englishWordBefore, string? precedingOpener, bool precededByEnglish)
    {
        static bool IsSpace(CompositionUnit unit) => unit.Raw.Length > 0 && unit.Raw.All(char.IsWhiteSpace);
        var n = units.Count;
        if (units[start].Raw.Length == 0 || IsSpace(units[start]) || !(start == 0 ? startsWord : IsWordBoundaryRaw(units[start - 1].Raw))) return -1;
        var wordEnd = start;
        while (wordEnd < n && !IsSpace(units[wordEnd])) wordEnd++;
        // 開きの記号の直後なら、範囲は対応する閉じの記号まで (閉じの記号も含める)。閉じが無ければ空白まで。
        // 開きの記号が確定済みの文字の側にあるとき (start == 0) は、キャレットの前の文字から決める。
        // 確定済みの 「 に対応するのは、打った ] (日本語の 」)。確定済みの全角の （ に対応するのは、打った ) (閉じは半角の ) のまま範囲に入り、幅はそろわない。後ろの助詞は日本語に戻る)
        var closeAt = -1;
        var opener = start > 0 ? units[start - 1].Raw : precedingOpener;
        var closer = "";
        var hasCloser = opener is not null && (start == 0 && opener == "「" ? (closer = "]") is not null
            : start == 0 && opener == "（" ? (closer = ")") is not null
            : WordOpeners.TryGetValue(opener, out closer!));
        if (hasCloser)
        {
            for (var k = start; k < wordEnd; k++)
            {
                if (units[k].Raw != closer) continue;
                closeAt = k;
                wordEnd = k;
                break;
            }
        }
        // [ ] は、[ が日本語の区間にあれば「」になるので、閉じの ] は範囲に入れず、日本語の区間に残す (「~/Documents」を)。
        // 半角の [ が確定済みの側にあるとき (E の経路。打った [ は英語の後ろでも半角にならない) だけ、] も半角で範囲に入れる (see [~/Documents]を)。ほかの閉じの記号は半角のまま範囲に入れる
        var closerStaysJapanese = start == 0 ? opener == "「" : opener == "[" && !precededByEnglish;
        int Finish(int end) => closeAt >= 0 && end == closeAt && !closerStaysJapanese ? closeAt + 1 : end;
        var word = Raw(units, start, wordEnd) + (wordEnd == n ? pending : "");
        if (word.Length < 2) return -1;
        static bool ElementStart(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~';
        var afterHead = word.StartsWith("../", StringComparison.Ordinal) ? 3
            : word.StartsWith("./", StringComparison.Ordinal) || word.StartsWith("~/", StringComparison.Ordinal) ? 2
            : word[0] == '/' ? 1 : -1;
        var isPath = afterHead > 0 && afterHead < word.Length && ElementStart(word[afterHead]);
        var isVariable = word[0] == '$' && (char.IsAsciiLetter(word[1]) || word[1] == '{');
        var isOption = false;
        if (word[0] == '-' && char.IsAsciiLetter(word[1]) || word.StartsWith("--", StringComparison.Ordinal) && word.Length >= 3 && char.IsAsciiLetter(word[2]))
        {
            var dashes = word[1] == '-' ? 2 : 1;
            var letters = new string(word.Skip(dashes).TakeWhile(char.IsAsciiLetter).ToArray());
            var unreadable = !_romaji.AnalyzeFragment(letters.ToLowerInvariant()).IsValid;
            if (dashes == 2)
            {
                // -- は小説・台詞の「ーー」(--sorekara) にも使うので、- と同じく絞る。--name のようなローマ字として読めるオプションは英語の後ろでだけ守る。
                // 長音の - (--ko-hi-wo・--ra-men) は日本語なので、- で区切った部分が全部ローマ字として「最後まで」読めるなら守らない。
                // 最後まで読める = { IsValid, Partial が "" か n (語末の n は ん) }。語末が n 以外の子音 (--no-edit の t・--ff-only の ly・--all の l) で終わる日本語は無いので、守る。
                // - の前の部分はいつもこの条件。最後の部分は、打ち終わり (final か後ろが空白) のときだけこの条件にする
                // (打っている途中は IsValid だけ。「ーー」を打つ途中で子音ごとに英字と日本語が入れ替わらないため。--no-edit は打っている間は日本語に見え、確定で英字になる)。= と大文字を含むものは守る
                var complete = final || wordEnd < n;
                var parts = word[2..].Split('-', StringSplitOptions.RemoveEmptyEntries);
                bool Unreadable(string part, bool isLast)
                {
                    var analysis = _romaji.AnalyzeFragment(part.ToLowerInvariant());
                    return !analysis.IsValid || (!isLast || complete) && analysis.Partial is { Length: > 0 } and not "n";
                }
                var hasUnreadablePart = word.Length > 3 && word.IndexOf('-', 2) >= 0 && parts.Select((part, i) => Unreadable(part, i == parts.Length - 1)).Any(bad => bad);
                var firstUnreadable = Unreadable(letters, letters.Length == word.Length - 2);
                isOption = word.IndexOf('=', 2) >= 0 || hasUnreadablePart || firstUnreadable || word.Skip(2).Any(char.IsAsciiLetterUpper) || englishWordBefore(start);
            }
            else
            {
                isOption = unreadable || letters.Any(char.IsAsciiLetterUpper)
                    || letters.Length <= 2 && letters.Length == word.Length - 1 || englishWordBefore(start);
            }
        }
        if (HexColorLength(word, final || wordEnd < n) is var hexColor and > 0)
        {
            // カラーコード (#30b0e8) は # と 16 進の桁だけを英字のまま。後ろの記号 (; , )) は今までどおり判定する。桁の終わりが単位の途中なら守らない
            var hexOffset = 0;
            for (var k = start; k < wordEnd; k++)
            {
                if (hexOffset == hexColor) return k;
                hexOffset += units[k].Raw.Length;
                if (hexOffset > hexColor) return -1;
            }
            return Finish(wordEnd);
        }
        if (!isPath && !isVariable && !isOption) return -1;
        if (isOption) return Finish(wordEnd);
        // 最後の要素が拡張子付き (最初の . が要素の先頭ではない) なら、拡張子の終わりまで。後ろの助詞は今までどおり判定する。
        var elementStart = word.LastIndexOf('/') + 1;
        if (elementStart + 1 >= word.Length) return Finish(wordEnd);
        var dot = word.IndexOf('.', elementStart + 1);
        if (dot < 0 || dot + 1 >= word.Length) return Finish(wordEnd);
        var offset = 0;
        for (var k = start; k < wordEnd; k++)
        {
            if (offset == dot && units[k].Raw == ".")
            {
                var end = k + 1 < n ? DotSuffixEnd(units, k + 1, pending, final) : -1;
                return Finish(end > k + 1 && end <= wordEnd ? end : wordEnd);
            }
            offset += units[k].Raw.Length;
        }
        return Finish(wordEnd);
    }

    /// <summary>
    /// 語 (空白まで) が # + 16 進のカラーコード (#30b0e8・#fff・#30b0e8ff) で始まるなら、# と桁の文字数。違えば 0 (要件 053、本家 #2383)。
    /// 桁は 3・4・6・8 で、後ろは語の終わりか英字・数字以外の記号 (; , ))。後ろに英字が続く形 (#30b0e8wo) は守らない。
    /// 桁の終わりの de は、2 桁短くてもカラーコードなら助詞の で として残す (#beefde → #beef|で、#30b0e8de → #30b0e8|で)。
    /// ハッシュタグと見分けられない形は守らない: 英字だけでローマ字として最後まで読める (#abe・#eee。c を か行に読む #cafe も)、
    /// 数字の後ろに読める英字だけが続く (#1de・#10ba)。頭の っ も読める形に数える (#fffa っっふぁ・#bba っば)。数字だけ (#123) は今も英字のままなので扱わない。
    /// 打っている途中 (語の後ろに空白も記号も無く、確定でもない) は、英字がローマ字の打ちかけとして読めるあいだはかなのまま
    /// (#caf → #かf。ハッシュタグ #cafe を打つ途中で英字にちらつかないため)。--no-edit の判定と同じく、確定・空白・記号で英字にする (#fff は確定で英字)。
    /// </summary>
    private int HexColorLength(string word, bool wordClosed)
    {
        if (word.Length < 4 || word[0] != '#') return 0;
        var digits = 0;
        while (1 + digits < word.Length && char.IsAsciiHexDigit(word[1 + digits])) digits++;
        if (1 + digits < word.Length && char.IsAsciiLetterOrDigit(word[1 + digits])) return 0;
        var hex = word.Substring(1, digits).ToLowerInvariant();
        var complete = wordClosed || 1 + digits < word.Length;
        if (digits is 6 or 8 && hex.EndsWith("de", StringComparison.Ordinal)) return IsHexColor(hex[..^2], true) ? digits - 1 : 0;
        return IsHexColor(hex, complete) ? 1 + digits : 0;
    }

    private bool IsHexColor(string hex, bool complete)
    {
        if (hex.Length is not (3 or 4 or 6 or 8) || !hex.Any(char.IsAsciiLetter)) return false;
        static bool Full(RomajiAnalysis a) => a is { IsValid: true, Partial: "" or "n" };
        var letters = hex.TrimStart("0123456789".ToCharArray());
        if (!letters.All(char.IsAsciiLetter)) return true;
        var cRow = RomajiDetector.ReadCRow(letters);
        if (!complete && (_romaji.AnalyzeFragment(letters).IsValid || _romaji.AnalyzeFragment(cRow).IsValid)) return false;
        return !(Full(_romaji.Analyze(letters)) || Full(_romaji.Analyze(cRow)) || Full(_romaji.AnalyzeFragment(letters)) || Full(_romaji.AnalyzeFragment(cRow)));
    }

    /// <summary>
    /// start から始まるユーザー名の終わり。無ければ -1。
    /// @ の後ろ (Discord・X のメンション @kuraido) と、_ の入った語 (upah_setu、cafely_latte) は、ローマ字として読めても英字のまま。
    /// 英字・数字・_ が続く所までがユーザー名 (@ の後ろは、メールアドレスのドメインの . - も含める)。
    /// </summary>
    private static int UserNameEnd(IReadOnlyList<CompositionUnit> units, int start, string pending)
    {
        static bool IsNameUnit(CompositionUnit unit) => unit.Raw.Length > 0 && unit.Raw.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        var n = units.Count;
        if (!IsNameUnit(units[start]) || start > 0 && IsNameUnit(units[start - 1])) return -1;
        var mention = start > 0 && units[start - 1].Raw == "@";
        var end = start;
        while (end < n && IsNameUnit(units[end])) end++;
        // メールアドレスのドメイン (taro@gmail.com) の . - も続けて英字に。
        while (mention && end + 1 < n && units[end].Raw is "." or "-" && IsNameUnit(units[end + 1]))
        {
            end++;
            while (end < n && IsNameUnit(units[end])) end++;
        }
        var name = Raw(units, start, end) + (end == n ? pending : "");
        if (!name.Any(char.IsAsciiLetter)) return -1;
        if (mention || name.Contains('_')) return end;
        // メールアドレスの @ より前 (tanaka@、yamada.taro@): @ を打ったら、その前も英字のまま。
        // @ の後ろのドメインは、上の @ の後ろの決まりで英字になる (たなか@gmail.com になっていた。本家 #59、P45-7)。
        if (start == 0 || units[start - 1].Raw is " " or "<" or "(" or "\"" or "'" or ":" or ",")
        {
            var local = end;
            while (local + 1 < n && units[local].Raw is "." or "-" or "+" && IsNameUnit(units[local + 1]))
            {
                local++;
                while (local < n && IsNameUnit(units[local])) local++;
            }
            // @ の後ろに英字が続いたとき (ドメインを打ち始めた) だけ。あと@3人 (ato@3nin) のような @ は日本語のまま
            var domainStarts = local + 1 < n ? units[local + 1].Raw is [var first, ..] && char.IsAsciiLetter(first) : local + 1 == n && pending is [var p, ..] && char.IsAsciiLetter(p);
            if (local < n && units[local].Raw == "@" && domainStarts) return local + 1;
        }
        return -1;
    }

    /// <summary>
    /// 英語の語のすぐ後ろの . に続く、ドメイン・拡張子 (tetr.io、MeltypeTip.dll、abi.json、go.mod) の終わり。無ければ -1 (issue #260)。
    /// ドメインは語全体が一致するときだけ (config の co、index の in を英字にして、残りをローマ字にしていた)。
    /// 拡張子は、ローマ字として読めない (dll、aab)・数字や . / を含む (e57、go.mod)・よく使う拡張子 (ace、ini) なら英字のまま。
    /// 最後までローマ字として読める語 (Meltype.desu) は、今までどおり判定する。後ろの助詞からは日本語 (MeltypeTip.dll|wokesu)。
    /// </summary>
    private int DotSuffixEnd(IReadOnlyList<CompositionUnit> units, int start, string pending, bool final)
    {
        static bool IsPart(CompositionUnit unit) => unit.Raw.Length > 0 && unit.Raw.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '+');
        var n = units.Count;
        if (start >= n || !IsPart(units[start])) return -1;
        var end = start;
        while (end < n && IsPart(units[end])) end++;
        // 一覧の拡張子・ドメイン + 助詞 + 大文字で始まる次の名前 (MeltypeTip.dll|to|Cargo.toml、Cargo.toml|wo|README.md) は、
        // . で続く所まで 1 つの名前にせず、助詞の前で終わる (要件 050。次の名前は、助詞の後ろでもう一度判定する)
        for (var k = start + 1; k < end; k++)
        {
            var stem = Raw(units, start, k).ToLowerInvariant();
            if (stem.Length > 8) break;
            if (!DomainSuffixes.Contains(stem) && !FileExtensions.Contains(stem) && !SplitStems.Contains(stem)) continue;
            var rest = Raw(units, k, end);
            if (TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is { } particle &&
                rest.Length > particle.Length && char.IsAsciiLetterUpper(rest[particle.Length]) &&
                // 次の名前が英字のまま残る語 (知っている語・大文字だけの略語) のときだけ。そうでない語 (App) は、分けると かな になる (Aっp)
                rest[particle.Length..].TakeWhile(char.IsAsciiLetter).ToArray() is var nextName &&
                (nextName.All(char.IsAsciiLetterUpper) || IsKnownCapitalizedWord(new string(nextName)))) return k;
        }
        // . / - で続く所まで 1 つの名前 (abi.json、go.work.sum、cargo/config.toml、db-journal)
        while (end + 1 < n && units[end].Raw is "." or "/" or "-" && IsPart(units[end + 1]))
        {
            end++;
            while (end < n && IsPart(units[end])) end++;
        }
        var name = Raw(units, start, end) + (end == n ? pending : "");
        if (!name.Any(char.IsAsciiLetter)) return -1;
        var lower = name.ToLowerInvariant();
        var growing = end == n && !final;
        static bool Known(string label) => DomainSuffixes.Contains(label) || FileExtensions.Contains(label);
        var lastLabel = lower[(lower.LastIndexOfAny(['.', '/']) + 1)..];
        // 打っている途中も、最後の子音までかなになるときだけ読めるとみなす (Meltype.bas を ばs と表示すると、確定で打ち間違いとして ば に直される)
        bool Readable(string text) => _romaji.Analyze(text) is { IsValid: true, Partial: "" or "n" };
        // 「っ」で始まる語 (tte・ppoi) も読める (ローマ字の解析は先頭の子音の重なりを読めないとする)
        bool ReadableJ(string text) => Readable(text) || text.Length >= 3 && text[0] == text[1] && char.IsAsciiLetter(text[0]) && text[0] is not ('a' or 'e' or 'i' or 'o' or 'u' or 'n') && Readable(text[1..]);
        // 拡張子の一覧にあっても、日本語としてよく打つ綴り (OK.ii yo、etc.mo、Hello.ko、rei) は英字に決めない (Mac 版の修正)
        bool Forced(string label) => DomainSuffixes.Contains(label) || FileExtensions.Contains(label) && !(label.Length <= 2 || label == "rei");
        if (Forced(lower) || Forced(lastLabel)) return end;
        // ドメイン・拡張子の打ちかけ (tetr.i)
        // 打っている途中の「っ」(OK.tt → OK.っt) は、英字に決めない (英字にすると っ の単位にならない)
        if (growing && lastLabel.Length >= 2 && lastLabel[^1] == lastLabel[^2] && lastLabel[^1] is not ('a' or 'e' or 'i' or 'o' or 'u' or 'n') && char.IsAsciiLetter(lastLabel[^1])
            && Readable(lastLabel[..^2] + lastLabel[^1] + "a")) return -1;
        if (growing && DomainSuffixes.Concat(FileExtensions).Any(s => s.Length >= 3 && s.StartsWith(lastLabel, StringComparison.Ordinal))) return end;
        // 最後のラベル (co.jpde なら jpde) の先頭の単位
        var labelStart = start;
        for (var q = end - 1; q >= start; q--)
        {
            if (units[q].Raw is "." or "/") { labelStart = q + 1; break; }
        }
        // 「っ」で始まり、単位がすべてかなになっている語 (tte = っ + て、ppoi) も読める語とみなす (ローマ字の解析は先頭の tt を読めないとする)
        var allKana = labelStart < end && units[labelStart].Kana == "っ" && (end < n || pending.Length == 0)
            && Enumerable.Range(labelStart, end - labelStart).All(q => units[q].Kana != units[q].Raw && units[q].Raw.All(char.IsAsciiLetter));
        var readable = Readable(lastLabel.Replace("-", "")) || Readable(lastLabel) || allKana;
        // 4 文字以上の英単語の後ろが、何も無いか、助詞で始まる日本語 (browser|dehiraku、browser|de)
        bool EnglishWordThenJapanese(string text)
        {
            for (var j = Math.Min(text.Length, 24); j >= 4; j--)
            {
                if (!text[..j].All(char.IsAsciiLetter) || !IsKnownEnglishWord(text[..j])) continue;
                var tail = text[j..];
                if (tail.Length == 0) return true;
                if (TrailingParticles.FirstOrDefault(p => tail.StartsWith(p, StringComparison.Ordinal)) is { } p &&
                    (tail.Length == p.Length || Readable(tail[p.Length..]))) return true;
            }
            return false;
        }
        string RestFrom(int k) => (Raw(units, k, end) + (end == n ? pending : "")).ToLowerInvariant();
        // 助詞の後ろが大文字の略語・数字で始まる (mp4|wo|MP3ni、Next.js|no|SSR)
        bool UpperOrDigitStart(int k, int particleLength)
        {
            var raw = Raw(units, k, end) + (end == n ? pending : "");
            return raw.Length > particleLength + 1 && (char.IsAsciiLetterUpper(raw[particleLength]) && char.IsAsciiLetterUpper(raw[particleLength + 1]) || char.IsAsciiDigit(raw[particleLength]));
        }
        // ラベルが頭より長い英単語で始まる (doc|tored の doctor、tar|get の target) か
        bool LongerEnglishPrefix(int stemLength)
        {
            var label = RestFrom(labelStart);
            for (var j = Math.Min(label.Length, 24); j > stemLength + 1; j--)
                if (j >= 4 && label[..j].All(char.IsAsciiLetter) && IsKnownEnglishWord(label[..j])) return true;
            return false;
        }
        // 最後のラベルがそれ自体ふつうの英単語 (video・storage・organize) なら、途中で分けない (vi|deo を vi|で|お にしない)
        var labelIsEnglishWord = lastLabel.Length >= 4 && lastLabel.All(char.IsAsciiLetter) && IsKnownEnglishWord(lastLabel);
        // 拡張子・ドメイン・英単語の後ろが助詞で始まる日本語なら、そこまで (Mac 版の修正: 本家の PR #267 のままだと、名前を丸ごと英字に
        // 決めるので、今まで日本語にできていた助詞がローマ字のまま残った: mp4wokesu、co.jpde、readme.mdwo、plistwokesu、systemwo)
        if (!labelIsEnglishWord && !readable)
        {
            // 0. 一覧にある拡張子・ドメインの頭を先に、長いものから (com|made|kesu を comma|de・co|mmade と、md|dayo を m|ddayo と分けない)
            //   0a. 助詞が続く (m|kara|kesu を mka|rakesu としない)
            for (var k = end - 1; k > labelStart; k--)
            {
                var stem = Raw(units, labelStart, k).ToLowerInvariant();
                if (stem.Length > 8 || !Known(stem) && !SplitStems.Contains(stem)) continue;
                var rest = RestFrom(k);
                if (TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is not { } particle) continue;
                var after = rest[particle.Length..];
                // made だけ: ドメイン (github.com|made) は英字のまま、拡張子は今までどおり判定する
                if (particle == "made" && after.Length == 0) return DomainSuffixes.Contains(stem) ? end : -1;
                if ((stem + particle).Length >= 4 && IsKnownEnglishWord(stem + particle)) continue;
                if (after.Length == 0 || Readable(after) || UpperOrDigitStart(k, particle.Length) || after.Length >= 3 && IsKnownEnglishWord(after) && (stem.Length >= 3 || SplitStems.Contains(stem) || after.Length >= 4)) return k;
                // 助詞の後ろが、4 文字以上の英単語 + 助詞で始まる日本語 (README.md|wo|browser|dehiraku。要件 050)
                if (EnglishWordThenJapanese(after)) return k;
            }
            // 1. 長い英単語の頭を先に探す (golden|ga を gol|de|nga、extension|ganai を ex|tension と分けない)。0b より先に
            for (var k = end - 1; k > labelStart; k--)
            {
                var stem = Raw(units, labelStart, k).ToLowerInvariant();
                if (stem.Length < 4 || stem.Length > 24 || !stem.All(char.IsAsciiLetter) || !IsKnownEnglishWord(stem)) continue;
                var rest = RestFrom(k);
                // 助詞以外の日本語 (export|ttara、documentation|dayo): 4 文字以上の読める語で、英単語でないもの (user|name・data|base は分けない)
                if ((rest.Length >= 4 || rest.Length == 3 && rest[0] == rest[1]) && ReadableJ(rest) && !IsKnownEnglishWord(rest) && !TrailingParticles.Any(p => rest.StartsWith(p, StringComparison.Ordinal))) return k;
                if (TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is not { } particle) continue;
                var after = rest[particle.Length..];
                if (after.Length == 0 || ParticleTails.Contains(after) || after.Length >= 2 && Readable(after) || after.Length >= 3 && IsKnownEnglishWord(after)) return k;
            }
            //   0b. 助詞以外の日本語が続く (README.md|dayo・くらい・っぽい、github.com|janai)。3 文字以上の読める日本語は何でも、
            //   2 文字は一覧の短い頭だけ。頭が 2 文字以下なら、よく使う拡張子 (md・ts・js) のときだけ (mka・usda を m|か・us|だ にしない)
            for (var k = end - 1; k > labelStart; k--)
            {
                var stem = Raw(units, labelStart, k).ToLowerInvariant();
                if (stem.Length > 8 || !Known(stem) && !SplitStems.Contains(stem)) continue;
                var rest = RestFrom(k);
                var shortOk = stem.Length >= 3 || stem.Length == 2 && SplitStems.Contains(stem);
                // 頭より長い英単語で始まる (tar|getttara の target) なら分けない
                if (LongerEnglishPrefix(stem.Length)) continue;
                if (rest.Length >= 4 && ReadableJ(rest) || rest.Length == 3 && shortOk && ReadableJ(rest)
                    || rest.Length == 2 && shortOk && Readable(rest) && FollowWordsShort.Contains(rest)) return k;
            }
            // 数字の後ろが読める日本語 (No.1.1made の 1|made、5kaime) なら、数字入りの頭 (1ma|de) では分けない
            var digitLead = lastLabel.TakeWhile(char.IsAsciiDigit).Count();
            var digitThenJapanese = digitLead > 0 && lastLabel.Length - digitLead >= 2 && Readable(lastLabel[digitLead..]);
            // 2. 短い頭から
            for (var k = labelStart + 1; k < end; k++)
            {
                var stem = Raw(units, labelStart, k).ToLowerInvariant();
                if (stem.Length > 24) break;
                var rest = RestFrom(k);
                // 13 文字以上の長い名前 (preventDefault|to) は、助詞だけが続くときだけ
                if (stem.Length > 12)
                {
                    if (stem.All(char.IsAsciiLetter) && !Readable(stem) && TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is { } longParticle
                        && (rest.Length == longParticle.Length || rest.Length - longParticle.Length >= 3 && Readable(rest[longParticle.Length..]))) return k;
                    continue;
                }
                // 一覧に無い読めない名前の後ろに、「っ」で始まる 4 文字以上の読める語 (pub|ttara、xyz|kke)
                //   「っ」の後ろが助詞なら、名前の最後の文字 + 助詞 (plis|ttokesu ではなく plist|to|kesu)
                if (stem.Length >= 2 && stem.All(char.IsAsciiLetter) && !Readable(stem) && rest.Length >= 3 && rest[0] == rest[1] && ReadableJ(rest) && !Readable(rest)
                    && !TrailingParticles.Any(p => rest[1..].StartsWith(p, StringComparison.Ordinal)) && !LongerEnglishPrefix(stem.Length)) return k;
                // 一覧に無い読めない名前の後ろに、助詞以外の日本語の長い頭が続く (plist|dayo、notes|janai)
                if (stem.Length >= 2 && stem.All(char.IsAsciiLetter) && !Readable(stem) && rest.Length >= 3 && ReadableJ(rest)
                    && FollowWordsLong.Any(w => rest.StartsWith(w, StringComparison.Ordinal)) && !IsKnownEnglishWord(stem + rest[..Math.Min(rest.Length, 3)])) return k;
                if (TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is not { } particle) continue;
                var afterParticle = rest[particle.Length..];
                // 助詞の made だけが続くときは、英単語の made と区別できないので今までどおり判定する (dwg|made)
                if (particle == "made" && afterParticle.Length == 0) return -1;
                // 1 文字の頭 (s|no、v|wo|kesu、s|ni|push): 助詞だけか、助詞の後ろが 3 文字以上の読める語・4 文字以上の英単語のとき。
                // 助詞 to (英単語が続くときは mo も) は分けない (s|to|rage、s|mo|king の英単語と区別できない)
                if (stem.Length == 1 && char.IsAsciiLetter(stem[0]) && stem[0] is not ('a' or 'e' or 'i' or 'o' or 'u')
                    && (afterParticle.Length == 0 || ParticleTails.Contains(afterParticle) || particle != "to" && afterParticle.Length >= 3 && Readable(afterParticle)
                        || particle is not ("to" or "mo") && afterParticle.Length >= 4 && IsKnownEnglishWord(afterParticle))) return k;
                var known = Known(stem) || SplitStems.Contains(stem);
                // 数字入りの拡張子 (mp4・7z・h264)。数字だけ (No.1.1made の 1) や - の入った頭 (1-3set|to) は除く
                var stemLike = known || !digitThenJapanese && stem.Any(char.IsAsciiDigit) && stem.Any(char.IsAsciiLetter) && stem.All(char.IsAsciiLetterOrDigit) && stem.Length <= 8;
                // 英単語が続くのは、ドメイン・拡張子が 3 文字以上か、よく使う拡張子のときだけ (au|to|mount にしない)
                var englishAfter = afterParticle.Length >= 3 && IsKnownEnglishWord(afterParticle) && (stem.Length >= 3 || SplitStems.Contains(stem) || stem.Any(char.IsAsciiDigit));
                if (stemLike && !LongerEnglishPrefix(stem.Length) && (afterParticle.Length == 0 || Readable(afterParticle) || englishAfter || UpperOrDigitStart(k, particle.Length))) return k;
                // ドメイン・拡張子の後ろが、助詞で始まる日本語の語 (jp|nikki)
                if (known && rest.Length >= 4 && Readable(rest)) return k;
                // 一覧に無い読めない頭 + 助詞 (plist|wo|kesu、ahk|de|wa、db|wo、id|ga、lib|ni|push)。英単語の途中で分けないように:
                //   頭は読めない語 (ローマ字として読める頭は、ふつうの判定に任せる)。頭 + 助詞が英単語の頭 (pho|to = photo) なら分けない
                //   助詞の後ろが読める語は、3 文字以上か、頭に母音が無いとき (gitig|no|re・car|to|on は分けない)。英単語が続くのは頭が 3 文字以上のとき
                if (stem.Length < 2 || !stem.All(char.IsAsciiLetter) || Readable(stem)) continue;
                if ((stem + particle).Length >= 4 && IsKnownEnglishWord(stem + particle)) continue;
                var hasVowel = stem.Any(c => c is 'a' or 'e' or 'i' or 'o' or 'u');
                var ok = afterParticle.Length == 0 || ParticleTails.Contains(afterParticle)
                    || Readable(afterParticle) && (afterParticle.Length >= 3 || !hasVowel)
                    || (stem.Length >= 3 || !hasVowel) && afterParticle.Length >= 3 && IsKnownEnglishWord(afterParticle);
                if (ok) return k;
            }
        }
        // ラベル全体が読める語は、ドメインの後ろの助詞だけ分ける (tetr.io|de、github.com|ni|push。Meltype.desu は今までどおり)
        if (!labelIsEnglishWord && readable)
        {
            for (var k = labelStart + 1; k < end; k++)
            {
                var stem = Raw(units, labelStart, k).ToLowerInvariant();
                if (stem.Length > 6) break;
                if (!DomainSuffixes.Contains(stem)) continue;
                var rest = RestFrom(k);
                if (rest.Length >= 3 && rest[0] == rest[1] && ReadableJ(rest) && !Readable(rest)) return k;
                if (TrailingParticles.FirstOrDefault(p => rest.StartsWith(p, StringComparison.Ordinal)) is not { } particle) continue;
                var after = rest[particle.Length..];
                if (after.Length == 0 || Readable(after) || stem.Length >= 3 && after.Length >= 3 && IsKnownEnglishWord(after)) return k;
            }
        }
        // 日本語の語の打ち間違い (wakarimashta・sumimasne・gomne) は、今までどおり判定する (変更前は確定で直していた)
        if (!labelIsEnglishWord && !readable && lastLabel.All(char.IsAsciiLetter) && lastLabel.Length >= TypoDetector.MinLength)
        {
            var typo = new List<Contribution>();
            _typo.Evaluate(lastLabel, typo);
            if (typo.Count > 0) return -1;
        }
        if (lower.Any(c => char.IsAsciiDigit(c) || c is '.' or '/' or '_' or '+'))
        {
            // 最後のラベルが、数字の後ろの日本語 (No.5kaime、No.1.2bai、Vol.1-3setto) や、1 文字の略語の後ろの日本語 (A.I.nohanashi、A.I.ha) なら、
            // 英字に決めず今までどおり判定する。URL・パス (github.com/foo)・ファイル名 (a.b.json) は、今までどおり英字のまま
            if (!lower.Any(c => c is '/' or '_' or '+') && !Known(lastLabel))
            {
                var tail = new string(lastLabel.SkipWhile(c => char.IsAsciiDigit(c) || c is '-' or '~').ToArray());
                var lead = lastLabel[..^tail.Length];
                var tailLetters = tail.Replace("-", "");
                if (tailLetters.Length >= 2 && tail.Length > 0 && char.IsAsciiLetter(tail[0]) && tail.All(c => char.IsAsciiLetter(c) || c == '-') && ReadableJ(tailLetters))
                {
                    if (lead.Any(char.IsAsciiDigit)) return -1;
                    var labels = lower.Split('.');
                    if (lead.Length == 0 && labels.Length >= 2 && labels[..^1].All(l => l.Length == 1 && char.IsAsciiLetter(l[0]))) return -1;
                }
            }
            return end;
        }
        // 最後までローマ字として読める語 (Meltype.desu) は、ふつうに判定する
        return readable ? -1 : end;
    }

    /// <summary>
    /// start から始まる - の入った英単語 (e-mail、co-op) の終わり。無ければ -1。
    /// 後ろに日本語が続いてもよい (e-mail|de) ので、- の後ろは長い方から英単語になる所を探す。
    /// </summary>
    private int HyphenatedWordEnd(IReadOnlyList<CompositionUnit> units, int start, string pending)
    {
        var n = units.Count;
        // 日本語を打っている最中のローマ字列では、明示した英数字表記だけを英語として切り出す。
        var afterJapaneseRomaji = start > 0 && units[start - 1].Raw.Length > 0 && units[start - 1].Raw.All(char.IsAsciiLetter) &&
                                  units[start - 1].Kana != units[start - 1].Raw;
        if (start > 0 && units[start - 1].Raw.Length > 0 && units[start - 1].Raw.All(char.IsAsciiLetter) && !afterJapaneseRomaji) return -1;
        var dash = start;
        while (dash < n && units[dash].Raw.Length > 0 && units[dash].Raw.All(char.IsAsciiLetter)) dash++;
        if (dash == start || dash >= n || units[dash].Raw != "-") return -1;
        for (var end = n; end > dash + 1; end--)
        {
            var word = (Raw(units, start, end) + (end == n ? pending : "")).ToLowerInvariant();
            if (afterJapaneseRomaji ? NumericHyphenatedWords.Contains(word) : IsHyphenatedEnglishWord(word)) return end;
        }
        return -1;
    }

    /// <summary>英語の短縮形 (don't, it's, I'm, you're, we'll, can't)。' の前が英単語か n't の形。</summary>
    private bool IsContraction(string span)
    {
        var apostrophe = span.IndexOf('\'');
        if (apostrophe <= 0 || apostrophe != span.LastIndexOf('\'')) return false;
        var stem = span[..apostrophe].ToLowerInvariant();
        var suffix = span[(apostrophe + 1)..].ToLowerInvariant();
        // 語の最後の g を ' にした書き方 (swingin' = swinging、rockin'): stem + g が英単語なら英語
        if (suffix.Length == 0 && stem.Length >= 3 && stem.EndsWith("in", StringComparison.Ordinal) && stem.All(char.IsAsciiLetterLower)) return IsKnownEnglishWord(stem + "g");
        if (!stem.All(char.IsAsciiLetterLower) || suffix is not ("t" or "s" or "re" or "ve" or "ll" or "d" or "m")) return false;
        if (suffix == "t") return stem.Length >= 2 && stem[^1] == 'n';
        return stem == "i" || _english.Words.ContainsWord(stem) || _proper.Contains(stem);
    }

    /// <summary>ちょうど助詞 1 つ (de・mo・to・no …、DictionaryDetector.StartsWithParticle の表) か。</summary>
    private static bool IsParticle(string raw) => Detection.DictionaryDetector.StartsWithParticle(raw) is { } particle && particle.Length == raw.Length;

    /// <summary>ローマ字として読めない、5 文字以上の英単語 (alcoholic, pressure)。</summary>
    private bool IsLongEnglishWord(string raw)
    {
        if (raw.Length < 5 || !raw.All(char.IsAsciiLetter)) return false;
        var lower = raw.ToLowerInvariant();
        if (_romaji.Analyze(lower).IsValid) return false;
        return _english.Words.ContainsWord(lower) || _proper.Contains(lower) || IsSpellWord(lower);
    }

    /// <summary>助詞の後ろに続く短い助詞 (de|wa、to|mo、ni|ha)。拡張子の後ろの助詞の重なりとして扱う。</summary>
    private static readonly HashSet<string> ParticleTails = ["wa", "ha", "mo", "no", "ni", "de", "to", "ga", "wo", "ne", "yo", "made", "kara"];

    /// <summary>
    /// 拡張子・ドメインの後ろに直接続く、助詞以外の日本語の頭 (README.md|dayo、github.com|janai、Node.js|nara)。
    /// 一覧にある拡張子・ドメインの後ろでは、3 文字以上の読める日本語なら何でも分け、2 文字ならこの短い一覧のものだけ。一覧に無い名前の後ろでは長いものだけを使う (pho|ne = phone のような英単語の途中を分けないため)。
    /// </summary>
    private static readonly string[] FollowWordsShort = ["da", "ka", "ne", "yo", "he", "ya", "sa", "na", "tte", "tto", "kke", "jan"];
    private static readonly string[] FollowWordsLong = ["dayo", "dane", "dakara", "dake", "desu", "deshita", "janai", "jaa", "nara", "nanode", "nano", "nanoni", "shika", "mitai", "ppoi", "rashii", "kamo", "kana", "toka", "nado", "tte", "datta", "kurai", "gurai", "koso", "sura", "bakari", "nomi", "goto", "zenbu", "igai", "ijou", "ika"];

    /// <summary>
    /// の の後ろの打鍵が、英字のまま残る 3 文字以上の英単語だけでできているか (apinoerror の error)。同梱の一覧の語だけを見る (スペルチェッカーは使わない)。
    /// 最後までローマ字として読める語 (hero・game・time) は後ろもかなになるので数えない (animenohero の前だけ英字になっていた)。
    /// 読めない英字が残る語 (error の最後の r、update の p) だけを数える。
    /// </summary>
    private bool IsEnglishWordAfterNo(string rest)
    {
        var lower = rest.ToLowerInvariant();
        return lower.Length >= 3 && lower.AsSpan().IndexOfAnyExceptInRange('a', 'z') < 0 && IsBundledEnglishWord(lower) &&
            _romaji.Analyze(lower) is not { IsValid: true, Partial: "" };
    }

    /// <summary>
    /// 英字 1 文字ずつ読む略語か (api = えーぴーあい、url、cpu)。loanwords.txt (JMdict) で大文字だけで書き、読みが英字の名前を並べたものになっている語。
    /// 大文字で書いても語として読む略語 (NASA = なさ、TEN = てん) や、日本由来の語 (sake)・英単語 (take) は含まない。
    /// </summary>
    private static bool IsSpelledAcronym(string lower) => SpelledAcronyms.Value.Contains(lower);

    private static readonly Lazy<HashSet<string>> SpelledAcronyms = new(() =>
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawLine in DictionarySource.ReadEmbedded("loanwords.txt").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var p = 1; p < parts.Length; p++)
            {
                if (parts[p].Length >= 2 && parts[p].All(char.IsAsciiLetterUpper) && IsLetterNames(parts[p], parts[0])) words.Add(parts[p].ToLowerInvariant());
            }
        }
        return words;
    });

    /// <summary>読み (ひらがな) が、英字 (大文字) の名前を 1 文字ずつ並べたものか (API と えーぴーあい)。</summary>
    private static bool IsLetterNames(string letters, string reading)
    {
        if (letters.Length == 0) return reading.Length == 0;
        foreach (var name in LetterNames[letters[0] - 'A'])
        {
            if (reading.StartsWith(name, StringComparison.Ordinal) && IsLetterNames(letters[1..], reading[name.Length..])) return true;
        }
        return false;
    }

    // 英字の名前 (JMdict の読みに出る書き方)。A から Z の順
    private static readonly string[][] LetterNames =
    [
        ["えー", "えい"], ["びー"], ["しー"], ["でぃー", "でー"], ["いー"], ["えふ"], ["じー"], ["えいち", "えっち"], ["あい"], ["じぇー", "じぇい"],
        ["けー", "けい"], ["える"], ["えむ"], ["えぬ"], ["おー"], ["ぴー"], ["きゅー"], ["あーる"], ["えす"], ["てぃー", "てー"],
        ["ゆー"], ["ぶい", "ぶいー", "ゔぃー"], ["だぶりゅー", "だぶる"], ["えっくす"], ["わい"], ["ぜっと", "ぜっど", "ずぃー"],
    ];

    private static readonly string[] TrailingParticles = ["kara", "made", "yori", "ga", "wo", "ni", "de", "no", "to", "mo", "ha", "wa"];

    /// <summary>
    /// 知らない英字の語 + 助詞 (grokga = grok + が) か。語の部分は 3 文字以上でローマ字として読めないもの、全体は辞書に無いもの。
    /// 語の最後の子音と助詞の頭が同じ (lot + to = ろっと) なら っ の綴りなので除く。
    /// </summary>
    private bool EndsWithParticleAfterUnknownWord(string lower)
    {
        // english-readable の語 (opencode・claudecode) は「知らない語 + 助詞 (de)」ではない (本家と同じ。U6)
        if (_english.Words.ContainsWord(lower) || _proper.Contains(lower) || ReadableEnglish.Value.ContainsWord(lower) ||
            Memory?.Get(lower) == true || IsSpellWord(lower)) return false;
        foreach (var particle in TrailingParticles)
        {
            if (!lower.EndsWith(particle, StringComparison.Ordinal)) continue;
            var stem = lower[..^particle.Length];
            if (stem.Length < 3 || stem[^1] == particle[0]) return false;
            return !_romaji.Analyze(stem).IsValid;
        }
        return false;
    }

    private bool IsKnownCapitalizedWord(string word)
    {
        var lower = word.ToLowerInvariant();
        return Memory?.Get(lower) == true || _english.Words.ContainsWord(lower) || _proper.Contains(lower);
    }

    /// <summary>
    /// 全体が「小文字の同梱英単語/固有名詞 + 助詞と (to) + 小文字の同梱英単語/固有名詞」(devtoprod・rdstoredshift)
    /// であり、促音 (っ + to = っと)・camelCase・英文中・学習済み/カスタム表/日本語モード語のいずれにも該当しないとき、
    /// 3 区間 (EN | JA:と | EN) に分ける (要件 163)。
    /// </summary>
    private List<CompositionSegment>? SplitEnglishToEnglish(IReadOnlyList<CompositionUnit> units, string pending, string whole, bool? precedingEnglish, bool englishSentence)
    {
        if (precedingEnglish == true || englishSentence || whole.Length < 8 || units.Count < 3) return null;
        // ホットパス最適化: 先に促音でない小文字 "to" 単位の存在をゼロアロケーションで確認する
        var hasTo = false;
        for (var k = 1; k < units.Count - 1; k++)
        {
            if (units[k].Raw == "to" && units[k - 1].Kana != "っ")
            {
                hasTo = true;
                break;
            }
        }
        if (!hasTo) return null;
        if (!whole.All(char.IsAsciiLetterLower)) return null;
        if (Memory?.Get(whole) == false || IsKnownEnglishWord(whole) || IsTableOnlySpelling(whole) ||
            _romaji.Analyze(whole) is { IsValid: true, Partial: "" or "n" })
        {
            return null;
        }
        var kanaInJa = KanaInJapaneseMode();
        for (var k = 1; k < units.Count - 1; k++)
        {
            if (units[k].Raw != "to" || units[k - 1].Kana == "っ") continue;
            var left = Raw(units, 0, k);
            var right = Raw(units, k + 1, units.Count) + pending;
            if (left.Length < 3 || right.Length < 3) continue;
            if (Memory?.Get(left) == false || Memory?.Get(right) == false) continue;
            if (kanaInJa && (KanaInJapaneseModeWords.ContainsWord(left) || KanaInJapaneseModeWords.ContainsWord(right))) continue;
            if (!IsBundledEnglishWord(left) || !IsBundledEnglishWord(right)) continue;
            if (_romaji.Analyze(left) is { IsValid: true, Partial: "" or "n" }) continue;
            if (_romaji.Analyze(right) is { IsValid: true, Partial: "" or "n" }) continue;
            return
            [
                new CompositionSegment(true, "", left),
                Japanese(units, k, k + 1, ""),
                new CompositionSegment(true, "", right),
            ];
        }
        return null;
    }

    /// <summary>
    /// すでに「小文字の助詞 ya + 4 文字以上の小文字の同梱英単語」に分かれているか (yapython → やpython、要件 163)。
    /// IsUnknownEnglishWord(whole) がこの区切りを 1 語の英字に潰さないようにする (toString・nofollow・desync 等の英語接頭辞・camelCase には触れない)。
    /// </summary>
    private bool StartsWithYaBeforeEnglish(IReadOnlyList<CompositionSegment> segments, bool? precedingEnglish, bool englishSentence)
    {
        if (precedingEnglish == true || englishSentence || segments.Count < 2 || segments[0].IsEnglish || !segments[1].IsEnglish) return false;
        if (segments[0].Raw != "ya") return false;
        var word = segments[1].Raw;
        return word.Length >= 4 && char.IsAsciiLetterLower(word[0]) && IsBundledEnglishWord(word);
    }

    /// <summary>
    /// 数字を含む既知の固有名詞・技術略語・化学式 (i18n・l10n・h2o・a11y・k8s・e2e・n8n など。要件 163) の終わり位置。違えば -1。
    /// </summary>
    private int AlphanumericProperNounEnd(IReadOnlyList<CompositionUnit> units, int start, string pending, bool final, bool precededByEnglish)
    {
        var firstRaw = units[start].Raw;
        if (firstRaw.Length == 0 || !char.IsAsciiLetter(firstRaw[0])) return -1;
        // ホットパス最適化: start から最大 8 文字分の連続英数字 (末尾 pending 含む) に数字が 1 つも無ければアロケーション無しで即抜ける
        var scanLen = 0;
        var anyDigit = false;
        for (var k = start; k < units.Count && scanLen < 8; k++)
        {
            var u = units[k].Raw;
            if (u.Length == 0) break;
            var allAlnum = true;
            foreach (var ch in u)
            {
                if (char.IsAsciiDigit(ch)) anyDigit = true;
                else if (!char.IsAsciiLetter(ch)) { allAlnum = false; break; }
            }
            if (!allAlnum) break;
            scanLen += u.Length;
        }
        if (!anyDigit && pending.Length > 0 && scanLen < 8)
        {
            foreach (var ch in pending)
            {
                if (char.IsAsciiDigit(ch)) { anyDigit = true; break; }
                if (!char.IsAsciiLetter(ch)) break;
            }
        }
        if (!anyDigit) return -1;

        // 直前の境界チェック:
        // - 先頭 (start == 0)・英語区間の直後・空白/記号の直後は許可
        // - 日本語かな単位の直後は、助詞 (きょうは|i18n 等) のときだけ許可し、mae2eki・ie2en・shio2oku・dai18n 等の誤爆を防ぐ
        if (start > 0 && !precededByEnglish)
        {
            var prev = units[start - 1];
            if (!IsWordBoundaryRaw(prev.Raw))
            {
                var prevLower = prev.Raw.ToLowerInvariant();
                var isKanaParticle = prev.Kana != prev.Raw && (IsParticle(prevLower) || prevLower == "ya");
                if (!isKanaParticle) return -1;
            }
        }

        var raw = "";
        var hasDigit = false;
        var bestEnd = -1;
        string? bestLower = null;
        for (var k = start; k < units.Count; k++)
        {
            var u = units[k].Raw;
            if (u.Length == 0 || !u.All(char.IsAsciiLetterOrDigit)) break;
            if (raw.Length + u.Length > 8) break;
            raw += u;
            if (u.Any(char.IsAsciiDigit)) hasDigit = true;
            if (hasDigit)
            {
                var lower = raw.ToLowerInvariant();
                if (_proper.Contains(lower) && Memory?.Get(lower) != false)
                {
                    bestEnd = k + 1;
                    bestLower = lower;
                }
            }
            if (k + 1 == units.Count && pending.Length > 0 && pending.All(char.IsAsciiLetterOrDigit) && raw.Length + pending.Length <= 8)
            {
                var withPending = raw + pending;
                if (hasDigit || pending.Any(char.IsAsciiDigit))
                {
                    var lower = withPending.ToLowerInvariant();
                    if (_proper.Contains(lower) && Memory?.Get(lower) != false)
                    {
                        bestEnd = units.Count;
                        bestLower = lower;
                    }
                }
            }
        }
        if (bestEnd <= start || bestLower is null) return -1;
        // 末尾まで一致した (pending 消費含む) ならそのまま採用
        if (bestEnd == units.Count)
        {
            if (pending.Length > 0 && pending.All(char.IsAsciiLetterOrDigit))
            {
                var full = (Raw(units, start, units.Count) + pending).ToLowerInvariant();
                if (!_proper.Contains(full) || Memory?.Get(full) == false)
                {
                    // 入力中 (!final) の末尾にローマ字の打ちかけ子音 1〜2 文字 (e2et・e2es 等) がある間は、略語が かな にちらつかないように維持する
                    if (!final && pending.Length <= 2 && pending.All(char.IsAsciiLetter)) return bestEnd;
                    return -1;
                }
            }
            return bestEnd;
        }
        // 直後が数字 (h2o2 など) は別識別子なので不採用
        var nextUnit = units[bestEnd];
        if (IsDigit(nextUnit)) return -1;
        // 直後が英字で始まるなら、直後の連続英字区間 (記号・数字・空白の手前まで) が助詞またはローマ字として読める日本語 (e2etesuto. / e2etesutodegithub / i18nde 等) のときだけ採用
        if (nextUnit.Raw is [var nextFirst, ..] && char.IsAsciiLetter(nextFirst))
        {
            var alphaEnd = bestEnd;
            while (alphaEnd < units.Count && units[alphaEnd].Raw.Length > 0 && units[alphaEnd].Raw.All(char.IsAsciiLetter)) alphaEnd++;
            var trailingPending = alphaEnd == units.Count && pending.Length > 0 && pending.All(char.IsAsciiLetter) ? pending : "";
            var rest = (Raw(units, bestEnd, alphaEnd) + trailingPending).ToLowerInvariant();
            var startsParticle = TrailingParticles.Any(p => rest.StartsWith(p, StringComparison.Ordinal)) || rest.StartsWith("ya", StringComparison.Ordinal);
            if (startsParticle) return bestEnd;
            var romaji = _romaji.Analyze(rest);
            if (romaji.IsValid && (!final || romaji.Partial is "" or "n")) return bestEnd;
            // 後ろに日本語 + 別英単語 (e2etesutodegithub 等) が続く場合: 先頭 2 音以上がかなとして読めているなら日本語の後続とみなす
            var leadingKanaUnits = 0;
            for (var m = bestEnd; m < alphaEnd && units[m].Kana != units[m].Raw; m++) leadingKanaUnits++;
            if (leadingKanaUnits >= 2) return bestEnd;
            return -1;
        }
        return bestEnd;
    }

    /// <summary>最初の 3 文字以内でローマ字として読めなくなる、4 文字以上の語 (日本語の打ち間違いでもないもの)。</summary>
    private bool IsUnknownEnglishWord(string raw)
    {
        if (raw.Length < 4 || !raw.All(char.IsAsciiLetter)) return false;
        var lower = raw.ToLowerInvariant();
        var analysis = _romaji.Analyze(lower);
        if (analysis.IsValid) return false;
        // 小書き文字などの綴り (kaxnji, ulo) まで含めれば読めるなら、日本語を打っている。
        if (_romaji.AnalyzeFragment(lower).IsValid) return false;
        var firstInvalid = analysis.Tokens.Sum(t => t.Romaji.Length);
        if (firstInvalid >= 3) return false;
        // 読めない文字の後ろが普通のローマ字なら、英字 1 文字 + 日本語 (sだけが, Xがわかる) を打っている。
        var rest = lower[(firstInvalid + 1)..];
        if (rest.Length >= 3 && _romaji.AnalyzeFragment(rest).IsValid) return false;
        var typo = new List<Contribution>();
        _typo.Evaluate(lower, typo);
        return typo.Count == 0;
    }

    private static CompositionSegment Japanese(IReadOnlyList<CompositionUnit> units, int start, int end, string pending) =>
        new(false, Kana(units, start, end), Raw(units, start, end) + pending);

    /// <summary>単位 [start, end) に、ローマ字として読めなかった英字 (かなにならなかった 1 文字) があるか。</summary>
    /// <summary>
    /// 英語の区間 + 数字のすぐ後ろ (part1026|beta) から始まる英字の並びが英単語なら、その終わり。違えば -1。
    /// segments・japaneseStart は FindSpans の途中の状態 (数字が、直前の英語の区間のすぐ後ろにあるかを見る)。
    /// </summary>
    private int AlphanumericSuffixEnd(IReadOnlyList<CompositionUnit> units, int start, string pending, List<CompositionSegment> segments, int japaneseStart, string? precedingTail, bool inSentence)
    {
        if (start == 0 || !IsDigit(units[start - 1]) || units[start].Raw.Length == 0 || !char.IsAsciiLetter(units[start].Raw[0])) return -1;
        var k = start - 1;
        while (k >= 0 && IsDigit(units[k])) k--;
        if (k < 0 || segments.Count == 0 || !segments[^1].IsEnglish || japaneseStart != k + 1) return -1;
        var end = start;
        while (end < units.Count && units[end].Raw.Length > 0 && units[end].Raw.All(char.IsAsciiLetter)) end++;
        var word = Raw(units, start, end) + (end == units.Count ? pending : "");
        if (Detection.DictionaryDetector.StartsWithParticle(word.ToLowerInvariant()) is not null || !IsKnownEnglishWord(word)) return -1;
        // まで・から など (iPhone15|made、iPhone15|kara) は日本語 (要件 147)
        if (IsKanaWordAfterDigits(word) && ReadsAsKana(word, TextBefore(units, segments, japaneseStart, start, precedingTail), inSentence)) return -1;
        return end;
    }

    /// <summary>
    /// 区間 [.., end) が、ん の後の っ (1 文字の子音) で終わるか (meeting|ga の g = っ)。区間だけを見るとこの子音は読めない
    /// (英単語の最後の子音) ので、読めない英字を含む区間と同じに扱う。
    /// </summary>
    private static bool EndsWithLoneSokuon(IReadOnlyList<CompositionUnit> units, int end) =>
        end >= 2 && end < units.Count && units[end - 1] is { Kana: "っ", Raw.Length: 1 } && units[end - 2].Kana == "ん";

    /// <summary>1 音が、名詞の後ろに付く助詞 (は・が・を・に・の・で・と・も) の形か。や は やめて などの語の頭に多いので入れない。</summary>
    internal static bool EndsWithParticleKana(string kana) => kana is "は" or "が" or "を" or "に" or "の" or "で" or "と" or "も";

    /// <summary>
    /// 区間 [i, j) が、同梱の一覧の英単語 (4 文字以上) の最後の子音で終わり、すぐ後ろが同じ子音の助詞か (tarried|desu、exam|mo、view|wo、tenet|to、book|kara。要件 175・180)。
    /// 子音が後ろと合わさって っ に読まれるが、っで は日本語の語の途中にほとんど無く、っも・っを は無いので、読めない英字を含む区間と同じに扱う。
    /// っと は日本語に多い (ぼうっと) ので、後ろまで読んで日本語の語なら扱わない。
    /// </summary>
    private bool EndsWithDoubledConsonant(IReadOnlyList<CompositionUnit> units, SpanTable table, int i, int j)
    {
        if (j >= units.Count || j - i < 2 || units[j - 1] is not { Kana: "っ", Raw: [var last] } || (last, units[j].Raw) is not (('d', "de") or ('m', "mo") or ('w', "wo") or ('t', "to") or ('k', "ka"))) return false;
        // っか は日本語に多い (いっかい) ので、入力の先頭の 英単語 + から (book|kara) だけ
        if (last == 'k' && !(i == 0 && j + 1 < units.Count && units[j + 1].Raw == "ra")) return false;
        if (i > 0 && char.IsAsciiLetter(units[i - 1].Raw[^1]) && !(EndsWithParticleKana(units[i - 1].Kana) && IsAfterCommonJapanese(units, i))) return false;
        if (table.Raw(i, j) is not { Length: >= 4 } word || !IsBundledEnglishWord(word) || IsJapaneseReading(table.Kana(i, j + 1))) return false;
        if (last is 'm' or 'w') return true;
        if (last == 'k') return IsCommonJapanese?.Invoke(word + "ka") != true;
        if (last == 't' && (JapaneseWithTo.Contains(word) || IsCommonJapanese?.Invoke(word + "to") == true)) return false;
        // 入力の先頭の need・paid は、ねえ・ぱい と読めても、ねえっで とは続かない
        return (last == 'd' && i == 0 || !IsJapaneseReading(table.Kana(i, j - 1))) && !JapaneseRunsInto(units, i, j - 1);
    }

    /// <summary>と まで含めると、日本語 (ぽうっと) やカタカナ語 (ポエット・ミヌエット・ファゴット) になる英単語。よく使う読みの一覧には無い。</summary>
    private static readonly HashSet<string> JapaneseWithTo = new(StringComparer.Ordinal) { "bayonet", "beret", "chariot", "fagot", "habitat", "minuet", "omit", "poet", "pout" };

    /// <summary>i の前の、英字の並びの全体が、よく使う日本語か (きょうは|foamed)。語の途中の も (も|metedde = もめてっで) は違う。</summary>
    private bool IsAfterCommonJapanese(IReadOnlyList<CompositionUnit> units, int i)
    {
        var start = i;
        while (start > 0 && units[start - 1].Raw.Length > 0 && units[start - 1].Raw.All(c => char.IsAsciiLetterLower(c) || c == '-')) start--;
        return IsInflectedJapanese(units, start, i);
    }

    /// <summary>i より前から始まり end で終わる、よく使う日本語があるか (つと|めて の つとめて)。英単語の前の助詞に見える 1 音 (と) が、語の途中のときに使う。</summary>
    private bool JapaneseRunsInto(IReadOnlyList<CompositionUnit> units, int i, int end)
    {
        for (var k = i - 1; k >= 0 && units[k].Raw.Length > 0 && units[k].Raw.All(c => char.IsAsciiLetterLower(c) || c == '-'); k--)
        {
            if (IsInflectedJapanese(units, k, end)) return true;
        }
        return false;
    }

    /// <summary>単位 [start, end) が、活用した形も含めて、よく使う日本語か (ながめて・はやびけ)。</summary>
    internal bool IsInflectedJapanese(IReadOnlyList<CompositionUnit> units, int start, int end) => IsCommonJapanese?.Invoke(Raw(units, start, end)) == true;

    private static bool HasUnreadable(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            if (units[k] is { Raw.Length: 1 } unit && unit.Kana == unit.Raw && char.IsAsciiLetter(unit.Raw[0]) && !IsLaughter(units, k)) return true;
        }
        return false;
    }

    /// <summary>
    /// かなのすぐ後ろに続く w の単位 (きた|w|w): 笑いとして w のまま残したもの。ローマ字として読めなかった英字 (zoom の m) とは違うので、
    /// 英単語の根拠にしない (kiyagat|ta|w の ta + w を英単語 taw にしていた)。
    /// </summary>
    private static bool IsLaughter(IReadOnlyList<CompositionUnit> units, int k)
    {
        var i = k;
        while (i >= 0 && units[i].Raw is "w" or "W" && units[i].Kana == units[i].Raw) i--;
        if (!(i < k && i >= 0 && units[i].Kana is [var kana, ..] && kana is >= 'ぁ' and <= 'ヺ')) return false;
        for (var j = k + 1; j < units.Count; j++)
        {
            var raw = units[j].Raw;
            if (raw.Length == 0 || !char.IsAsciiLetter(raw[0])) break;
            if (raw is not ("w" or "W")) return false;
        }
        return true;
    }

    private static bool AllAsciiSymbols(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        for (var k = start; k < end; k++) if (!IsAsciiSymbol(units[k])) return false;
        return true;
    }

    private static bool IsAllWhiteSpace(string text)
    {
        for (var i = 0; i < text.Length; i++) if (!char.IsWhiteSpace(text[i])) return false;
        return true;
    }

    private static string Kana(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        var count = end - start;
        if (count <= 0) return "";
        if (count == 1) return units[start].Kana;
        var length = 0;
        for (var k = start; k < end; k++) length += units[k].Kana.Length;
        return string.Create(length, (units, start, end), static (span, state) =>
        {
            var pos = 0;
            for (var k = state.start; k < state.end; k++)
            {
                var s = state.units[k].Kana;
                s.CopyTo(span[pos..]);
                pos += s.Length;
            }
        });
    }

    private static string Raw(IReadOnlyList<CompositionUnit> units, int start, int end)
    {
        var count = end - start;
        if (count <= 0) return "";
        if (count == 1) return units[start].Raw;
        var length = 0;
        for (var k = start; k < end; k++) length += units[k].Raw.Length;
        return string.Create(length, (units, start, end), static (span, state) =>
        {
            var pos = 0;
            for (var k = state.start; k < state.end; k++)
            {
                var s = state.units[k].Raw;
                s.CopyTo(span[pos..]);
                pos += s.Length;
            }
        });
    }
}
