// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>ローマ字の打ち間違いを直した結果。Start と Length は直す前の英字の並びの中の位置。</summary>
public readonly record struct RomajiFix(string Wrong, string Right, string Kana);

/// <summary>
/// ローマ字の打ち間違い (onegaishimsu → onegaishimasu、arigatpu → arigatou、sumimasne → sumimasen) を直す。
/// ローマ字として読めない子音が残ったところだけを見て、その近くを 1 文字だけ直した綴り
/// (隣のキーとの打ち間違い・入れ替わり・抜け・余計な 1 文字) のうち、よく使う語の読みでいちばん自然に区切れるものを選ぶ。
/// 直したところが知っている語 (2 文字以上か、ます・です・て などの付属語) に入らなければ直さない。
/// </summary>
public sealed partial class RomajiTypoCorrector
{
    private sealed class WordBank
    {
        public readonly HashSet<string> Words = new(StringComparer.Ordinal);
        /// <summary>お を付けてよい語: 名詞 (活用の種類が無い語) と、動詞の連用形 (お|もちかえり・お|まち)。要件 146。</summary>
        public readonly HashSet<string> Nouns = new(StringComparer.Ordinal);
        public readonly int MaxLength;
        // 読みの前方一致 (2 文字以上)。t + s を つ にまとめるか決めるとき、よく使う語の頭になるかを見る (#594)。
        // 使うときまで作らない (辞書アプリなど IsCommonJapanese だけを使うところで、約 3 MB の表を作らない)。
        public readonly Lazy<HashSet<string>> Prefixes;

        public WordBank(string readings)
        {
            var maxLength = 0;
            void Add(string word)
            {
                if (word.Length == 0 || !Words.Add(word)) return;
                if (word.Length > maxLength) maxLength = word.Length;
            }
            foreach (var word in FunctionWords) Add(word);
            foreach (var rawLine in readings.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var parts = line.Split('\t');
                Add(parts[0]);
                if (parts.Length > 1) AddConjugations(parts[0], parts[1], Add);
                if (parts.Length == 1 && parts[0].Length >= 2) Nouns.Add(parts[0]);
                else if (parts.Length > 1 && MasuStem(parts[0], parts[1]) is { } stem) Nouns.Add(stem);
            }
            MaxLength = maxLength;
            Prefixes = new Lazy<HashSet<string>>(() =>
            {
                var prefixes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var word in Words)
                    for (var length = 2; length <= word.Length; length++) prefixes.Add(word[..length]);
                return prefixes;
            });
        }
    }

    private static readonly Lazy<WordBank> SharedBank = new(() => new WordBank(DictionarySource.ReadEmbedded("readings.txt")));

    private readonly RomajiDetector _romaji;
    private readonly WordBank _bank;

    public RomajiTypoCorrector(RomajiDetector romaji, string readings) : this(romaji, new WordBank(readings)) { }

    private RomajiTypoCorrector(RomajiDetector romaji, WordBank bank)
    {
        _romaji = romaji;
        _bank = bank;
    }

    /// <summary>読みが、よく使う語そのものか、その頭か (しゃつ、まほうつ)。</summary>
    public bool IsReadingPrefix(string hiragana) => _bank.Prefixes.Value.Contains(hiragana);

    public static RomajiTypoCorrector Load(RomajiDetector romaji) => new(romaji, SharedBank.Value);

    public int Count => _bank.Words.Count;

    /// <summary>読みがよく使う語 (または付属語・活用した形) か。</summary>
    public bool IsWord(string hiragana) => _bank.Words.Contains(hiragana);

    // 助詞・助動詞・よく付く語。1 文字でも語として数える。
    private static readonly string[] FunctionWords =
    [
        "は", "が", "を", "に", "で", "と", "も", "へ", "の", "や", "か", "ね", "よ", "な", "わ", "さ", "ぞ", "ぜ",
        "だ", "です", "でし", "でしょ", "ます", "まし", "ませ", "ましょ", "た", "て", "で", "だっ", "ない", "なかっ", "なく", "なけれ",
        "たい", "たく", "たかっ", "れる", "れ", "られ", "られる", "せる", "せ", "させ", "させる", "ば", "う", "よう", "ん",
        "し", "する", "さ", "しろ", "すれ", "して", "した", "しない", "こと", "もの", "ので", "から", "まで", "より", "けど", "けれど",
        "ながら", "って", "という", "でも", "ください", "くださ", "ちゃ", "じゃ", "じゃない", "ちゃう", "いる", "い", "いた", "いて",
        "ある", "あり", "あっ", "おり", "おる", "ござい", "ございます", "だけ", "しか", "ほど", "くらい", "ぐらい", "など", "なら",
        "たら", "だら", "たり", "だり", "ずつ", "そう", "らしい", "みたい", "ほう", "とき", "ところ", "ため", "はず", "わけ",
        "ました", "ません", "ましょう", "ませんでした", "でした", "でしょう", "ている", "ていた", "てい", "てる", "てた", "ちゃった", "なかった", "たかった",
        "ないで", "なくて", "られた", "れた", "ください", "でしょうか", "ですか", "ますか", "ですね", "ますね", "ですよ", "ますよ",
    ];

    private static readonly HashSet<string> Function = new(FunctionWords, StringComparer.Ordinal);

    /// <summary>動詞の連用形 (もちかえる → もちかえり、とどける → とどけ)。動詞でないか、短すぎれば null。</summary>
    private static string? MasuStem(string word, string kind) =>
        kind.StartsWith("v5", StringComparison.Ordinal) && word.Length > 1 && Rows.TryGetValue(word[^1], out var row) ? word[..^1] + row[1] :
        kind == "v1" && word.Length > 2 ? word[..^1] : null;

    /// <summary>活用する語の、付属語が続く形 (たべ、かき・かか・かい、はやく・はやかっ …)。</summary>
    private static void AddConjugations(string word, string kind, Action<string> add)
    {
        if (word.Length < 2) return;
        var stem = word[..^1];
        switch (kind)
        {
            case "v1":
                if (word[^1] == 'る') add(stem);
                break;
            case "i":
                if (word[^1] != 'い') break;
                foreach (var ending in (string[])["く", "かっ", "けれ", "さ", "そう"]) add(stem + ending);
                if (word == "いい") foreach (var ending in (string[])["よく", "よかっ", "よけれ"]) add(ending);
                break;
            case "vk":
                if (word.EndsWith("くる")) foreach (var form in (string[])["き", "こ", "く", "くれ"]) add(word[..^2] + form);
                break;
            case "vs":
                if (word.EndsWith("する")) foreach (var form in (string[])["し", "さ", "せ", "すれ", "しろ"]) add(word[..^2] + form);
                break;
            default:
                if (!kind.StartsWith("v5") || !Rows.TryGetValue(word[^1], out var row)) break;
                foreach (var kana in row) add(stem + kana);
                // 音便 (かい-た、およい-だ、かっ-た、よん-だ、いっ-た)
                var onbin = kind switch
                {
                    "v5k" => "い",
                    "v5g" => "い",
                    "v5k-s" or "v5t" or "v5r" or "v5u" or "v5aru" or "v5r-i" or "v5u-s" => "っ",
                    "v5b" or "v5m" or "v5n" => "ん",
                    _ => null,
                };
                if (onbin is not null) add(stem + onbin);
                // ござる・いらっしゃる・なさる は ます の前が い (ございます)
                if (kind == "v5aru") add(stem + "い");
                break;
        }
    }

    // 五段の語尾 → あ段・い段・え段・お段
    private static readonly Dictionary<char, string> Rows = new()
    {
        ['う'] = "わいえお", ['く'] = "かきけこ", ['ぐ'] = "がぎげご", ['す'] = "さしせそ", ['つ'] = "たちてと",
        ['ぬ'] = "なにねの", ['ぶ'] = "ばびべぼ", ['む'] = "まみめも", ['る'] = "らりれろ",
    };

    // QWERTY の隣のキー
    private static readonly Dictionary<char, string> Neighbors = new()
    {
        ['q'] = "wa", ['w'] = "qeas", ['e'] = "wrsd", ['r'] = "etdf", ['t'] = "ryfg", ['y'] = "tugh", ['u'] = "yihj", ['i'] = "uojk", ['o'] = "ipkl", ['p'] = "ol",
        ['a'] = "qwsz", ['s'] = "weadzx", ['d'] = "erfsxc", ['f'] = "rtdgcv", ['g'] = "tyfhvb", ['h'] = "yugjbn", ['j'] = "uihknm", ['k'] = "iojlm", ['l'] = "opk",
        ['z'] = "asx", ['x'] = "zsdc", ['c'] = "xdfv", ['v'] = "cfgb", ['b'] = "vghn", ['n'] = "bhjm", ['m'] = "njk",
    };

    private static bool IsVowel(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';

    /// <summary>
    /// 小文字の英字の並び letters (ローマ字として読めない子音を含む) を直す。直せなければ null。
    /// final でなければ、まだ打っている途中 (語末の子音はそのまま残してよい)。
    /// </summary>
    public RomajiFix? Fix(string letters, bool final)
    {
        var first = FirstUnreadable(letters, final);
        // 語頭の打ち間違いはまれで、英字 1 文字 + 日本語 (sだけが) のこともあるので見ない。
        if (first <= 0) return null;
        // 読めない英字が最後に 1 つ残っただけで、その前が 1 音だけ (baz の ba、kaq の ka) なら、打ち間違いとは決めない。
        // 1 音 (ば・か・さ) は付属語としても数えるので、直しの根拠にならない。略語・変数名・ファイル名 (foo_bar_baz) の末尾を消していた。
        // 2 音以上 (yoroshikuy の よろしく、desuh の です) の後ろの余計な 1 文字は、今までどおり直す。
        if (first == letters.Length - 1 && _romaji.AnalyzeFragment(letters[..first]) is { IsValid: true } lead &&
            lead.Tokens.Count + (lead.Partial.Length > 0 ? 1 : 0) < 2) return null;
        // 読めない子音の後ろに 2 文字以上打つまでは待つ (続きを打つと読めることがある: shimsu の s の後の u)。
        if (!final && letters.Length - first - 1 < 2) return null;
        // 語末に子音が 1 つ残っただけ (yoroshikuy) なら、隣のキーを一緒に押したときだけ消す
        // (teh を ては のように母音を足して直すと、英語の打ち間違いまで日本語にしてしまう)。
        if (first == letters.Length - 1 && _romaji.AnalyzeFragment(letters).IsValid)
        {
            var extra = letters[^1];
            // ん (語末の n) の後ろは消さない (anb を あん にしていた。要件 056、本家 #2461)。n の隣のキー (b・h・j・m) は
            // ば・は・じゃ・ま 行の頭でもあり、次の音の打ちかけのことが多い。表示 (あんb) のまま確定する。
            if (letters[^2] == 'n') return null;
            // o の後ろの k は消さない (naraok を ならお にしていた。要件 122、本家 #3350)。o と k は隣のキーだが、
            // 日本語の後ろに打つ ok は英単語のことが多い。消さなければ確定で ok として残る (zenbuok → ぜんぶok と同じ)。
            if (letters[^2] == 'o' && extra == 'k') return null;
            if (!(Neighbors.TryGetValue(extra, out var around) && around.Contains(letters[^2]) || extra == letters[^2])) return null;
            var trimmed = letters[..^1];
            var kana = _romaji.ConvertLenient(trimmed, final: true);
            return Segment(kana, kana.Length - 1).Known ? new RomajiFix(letters, trimmed, kana) : null;
        }

        var candidates = new Dictionary<string, (double Cost, int Edit)>(StringComparer.Ordinal);
        void Consider(string fixedLetters, int edit, double prior)
        {
            if (FirstUnreadable(fixedLetters, final) >= 0) return;
            if (candidates.TryGetValue(fixedLetters, out var existing) && existing.Cost <= prior) return;
            candidates[fixedLetters] = (prior, edit);
        }
        for (var k = Math.Max(1, first - 2); k <= Math.Min(letters.Length, first + 2); k++)
        {
            if (k < letters.Length)
            {
                var c = letters[k];
                // 隣のキーを押した (arigatpu → arigatou)
                if (Neighbors.TryGetValue(c, out var near))
                {
                    foreach (var n in near) Consider(letters[..k] + n + letters[(k + 1)..], k, 0.3);
                }
                // 余計な 1 文字 (隣のキーを一緒に押した・同じキーを 2 回押した)
                var previous = letters[k - 1];
                var next = k + 1 < letters.Length ? letters[k + 1] : '\0';
                if (c == previous || near?.Contains(previous) == true || near?.Contains(next) == true)
                {
                    Consider(letters[..k] + letters[(k + 1)..], k, 0.5);
                }
                // 入れ替わり (sumimasne → sumimasen)
                if (k + 1 < letters.Length && letters[k] != letters[k + 1])
                {
                    Consider(letters[..k] + letters[k + 1] + letters[k] + letters[(k + 2)..], k, 0.3);
                }
            }
            // 1 文字抜けた (onegaishimsu → onegaishimasu)
            for (var n = 'a'; n <= 'z'; n++)
            {
                Consider(letters[..k] + n + letters[k..], k, IsVowel(n) ? 0.3 : 0.8);
            }
        }
        if (candidates.Count == 0) return null;

        var ranked = new List<(string Letters, string Kana, double Cost)>();
        foreach (var (candidate, (prior, edit)) in candidates)
        {
            var analysis = _romaji.AnalyzeFragment(candidate);
            var kana = analysis.Kana + (final && analysis.Partial == "n" ? "ん" : "");
            // 直したところのかなの位置
            var position = 0;
            var kanaPosition = 0;
            var editKana = -1;
            foreach (var token in analysis.Tokens)
            {
                if (edit < position + token.Romaji.Length)
                {
                    editKana = kanaPosition;
                    break;
                }
                position += token.Romaji.Length;
                kanaPosition += token.Kana.Length;
            }
            if (editKana < 0) editKana = kana.Length - 1;
            var (cost, known) = Segment(kana, editKana);
            if (!known) continue;
            ranked.Add((candidate, kana, cost + prior));
        }
        if (ranked.Count == 0) return null;
        ranked.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        // 同じくらい自然な直し方が 2 つあるなら、どちらか分からないので直さない。
        if (ranked.Count > 1 && ranked[1].Cost - ranked[0].Cost < 0.2 && ranked[1].Kana != ranked[0].Kana) return null;
        // 直す前より自然でなければ直さない (読めない子音を英字 1 文字として数える)。
        var (before, _) = Segment(_romaji.ConvertLenient(letters, final), -1);
        if (ranked[0].Cost >= before) return null;
        return new RomajiFix(letters, ranked[0].Letters, ranked[0].Kana);
    }

    /// <summary>
    /// 英字の並びが、ローマ字としてよく使う日本語になるか (kyouha = きょう|は、sushi = すし)。
    /// 最後まで読めて、よく使う語の読みで区切ったとき、ほぼ 2 文字以上の語か付属語だけでできているもの。
    /// </summary>
    public bool IsCommonJapanese(string letters)
    {
        var lower = letters.ToLowerInvariant();
        var analysis = _romaji.AnalyzeFragment(lower);
        if (!analysis.IsValid || analysis.Partial is { Length: > 0 } and not "n") return false;
        var kana = analysis.Kana + (analysis.Partial == "n" ? "ん" : "");
        if (kana.Length < 2) return false;
        var (cost, _) = Segment(kana, -1);
        return cost <= kana.Length / 2.0;
    }

    /// <summary>
    /// 読みが、よく使う語・活用・付属語だけで最後まで区切れるか (なおっ|た|よ)。付属語でない 1 文字の語 (み|た|よ の み) は 1 つまで。
    /// 知らないかなが残るもの (tarfile を直した たりぇ) は、日本語の文とはみない。
    /// </summary>
    public bool IsMadeOfWords(string kana)
    {
        var words = _bank.Words.GetAlternateLookup<ReadOnlySpan<char>>();
        var function = Function.GetAlternateLookup<ReadOnlySpan<char>>();
        // singles[i]: 先頭の i 文字を区切るのに要る、1 文字の語の数 (区切れなければ 2)
        var singles = new int[kana.Length + 1];
        for (var end = 1; end <= kana.Length; end++)
        {
            singles[end] = kana[end - 1] is 'ー' or 'っ' ? singles[end - 1] : 2;
            for (var length = Math.Min(end, _bank.MaxLength); length >= 1; length--)
            {
                var piece = kana.AsSpan(end - length, length);
                if (words.Contains(piece)) singles[end] = Math.Min(singles[end], singles[end - length] + (length == 1 && !function.Contains(piece) ? 1 : 0));
            }
        }
        return singles[^1] <= 1;
    }

    /// <summary>ローマ字として読めない最初の文字の位置 (無ければ -1)。final でなければ語末の途中の子音は読めるとみなす。</summary>
    public int FirstUnreadable(string letters, bool final)
    {
        var analysis = _romaji.AnalyzeFragment(letters);
        if (analysis.IsValid) return final && analysis.Partial is { Length: > 0 } partial && partial != "n" ? letters.Length - partial.Length : -1;
        return analysis.Tokens.Sum(t => t.Romaji.Length);
    }

    /// <summary>
    /// かなをよく使う語の読みで区切ったときの不自然さ (区切りの数。知らない文字は 1 文字 3)。
    /// あわせて、at の位置のかなが知っている語 (2 文字以上か付属語) に入っているかを返す。
    /// </summary>
    private (double Cost, bool Known) Segment(string kana, int at)
    {
        var n = kana.Length;
        Span<double> cost = n < 128 ? stackalloc double[n + 1] : new double[n + 1];
        Span<int> from = n < 128 ? stackalloc int[n + 1] : new int[n + 1];
        cost[0] = 0;
        from[0] = 0;
        var words = _bank.Words.GetAlternateLookup<ReadOnlySpan<char>>();
        var function = Function.GetAlternateLookup<ReadOnlySpan<char>>();
        var maxLength = _bank.MaxLength;
        var kanaSpan = kana.AsSpan();
        for (var i = 1; i <= n; i++)
        {
            cost[i] = double.MaxValue;
            for (var length = Math.Min(i, maxLength); length >= 1; length--)
            {
                var piece = kanaSpan.Slice(i - length, length);
                double step;
                if (words.Contains(piece)) step = function.Contains(piece) ? 0.8 : length >= 2 ? 1 : 1.5;
                else if (length == 1) step = piece[0] is 'ー' or 'っ' ? 0.5 : 3;
                else continue;
                if (cost[i - length] + step < cost[i])
                {
                    cost[i] = cost[i - length] + step;
                    from[i] = i - length;
                }
            }
        }
        var known = at < 0;
        for (var i = n; i > 0 && !known; i = from[i])
        {
            if (from[i] > at || i <= at) continue;
            var piece = kanaSpan[from[i]..i];
            known = words.Contains(piece) && (piece.Length >= 2 || function.Contains(piece));
            break;
        }
        return (cost[n], known);
    }
}
