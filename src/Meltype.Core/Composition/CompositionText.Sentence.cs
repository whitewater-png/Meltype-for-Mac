// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;
using Meltype.Detection;
using System.Runtime.InteropServices;
using static Meltype.Detection.SentenceLattice;

namespace Meltype.Composition;

public sealed partial class CompositionText
{
    /// <summary>文全体の区切りのほうが、少なくともこれだけ軽いときに替える (500 で e 倍)。</summary>
    private const int SentenceMargin = 500;
    private const int SentenceSpaceBias = 3000;

    /// <summary>
    /// 語ごとの判定の区切りを、文全体でいちばん軽い区切り (<see cref="SentenceLattice"/>) と比べ、そちらがはっきり自然なら置き換える (要件 183)。
    /// 英字が続く並び 1 つずつを比べる。記号・数字・守った区間 (パス・ファイル名) は変えない。
    /// </summary>
    private IReadOnlyList<CompositionSegment> BySentence(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments, bool final)
    {
        _sentenceRuns.Clear();
        _englishTextRuns.Clear();
        if (KanaInput || EffectiveLevel != DetectionLevel.Balanced || CodeApp() || segments.Count == 0) return segments;
        if (SentenceLattice.Shared is not { } lattice) return segments;
        var table = _detector.Romaji.CustomTable?.Invoke();
        var raw = string.Concat(segments.Select(s => s.Raw));
        List<(int Start, int End, List<Piece> Pieces)>? changes = null;
        for (var at = 0; at < raw.Length;)
        {
            var end = at;
            while (end < raw.Length && (char.IsAsciiLetter(raw[end]) || raw[end] == '-')) end++;
            if (end == at) { at++; continue; }
            if (end - at >= 2 && !HasSymbolUnit(at, end) && !HasTableKey(raw[at..end]) && RunBySentence(lattice, raw, at, end, segments, final) is { } pieces) (changes ??= []).Add((at, end, pieces));
            at = end;
        }
        if (changes is null) return segments;

        var result = new List<CompositionSegment>();
        var position = 0;
        var change = 0;
        foreach (var segment in segments)
        {
            var start = position;
            position += segment.Raw.Length;
            for (var at = start; at < position;)
            {
                while (change < changes.Count && changes[change].End <= at) change++;
                if (change == changes.Count || changes[change].Start >= position)
                {
                    Append(at == start ? segment : Part(at, position, segment));
                    break;
                }
                if (changes[change].Start > at)
                {
                    Append(Part(at, changes[change].Start, segment));
                    at = changes[change].Start;
                }
                if (at == changes[change].Start)
                {
                    foreach (var piece in changes[change].Pieces)
                    {
                        var text = raw[(at + piece.Start)..(at + piece.End)];
                        Append(new CompositionSegment(piece.IsEnglish, piece.IsEnglish ? "" : PieceKana(text, at + piece.End == raw.Length), text));
                    }
                }
                at = Math.Min(position, changes[change].End);
            }
        }
        return result;

        // 利用者のローマ字表の綴りを含む並びは、語ごとの判定のまま (読みの辞書は標準のローマ字で引く)
        bool HasTableKey(string run)
        {
            if (table is null) return false;
            var lower = run.ToLowerInvariant();
            for (var i = 0; i < lower.Length; i++)
                for (var j = i + 1; j <= Math.Min(lower.Length, i + 4); j++)
                    if (table.TryGet(lower[i..j], out _)) return true;
            return false;
        }

        // zh (←) のように、英字の並びで打つ記号
        bool HasSymbolUnit(int from, int to)
        {
            var at = 0;
            foreach (var unit in units)
            {
                if (at >= to) break;
                if (at >= from && char.IsAsciiLetter(unit.Raw[0]) && unit.Kana is [> '\u007f' and var kana, ..] && kana is not (>= 'ぁ' and <= 'ー')) return true;
                at += unit.Raw.Length;
            }
            return false;
        }

        void Append(CompositionSegment segment)
        {
            if (segment.Raw.Length == 0) return;
            if (result.Count > 0 && result[^1] is var last && last.IsEnglish == segment.IsEnglish && !last.Protected && !segment.Protected && !last.FileName && !segment.FileName)
                result[^1] = new CompositionSegment(last.IsEnglish, last.Kana + segment.Kana, last.Raw + segment.Raw);
            else result.Add(segment);
        }

        // 変えない所の区間を途中で切ったとき。単位の境目ならその読みを使い、違えば読み直す
        CompositionSegment Part(int from, int to, CompositionSegment segment)
        {
            var text = raw[from..to];
            if (segment.IsEnglish) return segment with { Raw = text };
            var kana = new System.Text.StringBuilder();
            var at = 0;
            foreach (var unit in units)
            {
                if (at >= from && at + unit.Raw.Length <= to) kana.Append(unit.Kana);
                else if (at < to && at + unit.Raw.Length > from) return new CompositionSegment(false, KanaOf(text, true), text);
                at += unit.Raw.Length;
            }
            if (at < to) kana.Append(raw.AsSpan(Math.Max(at, from), to - Math.Max(at, from)));
            return new CompositionSegment(false, kana.ToString(), text);
        }

        // 入力途中の子音 (Pending) は、日本語の区間の読みに入れない約束 (表示と確定のときに足される)
        string PieceKana(string text, bool last) => last && _pending.Length > 0 && _pending.Length <= text.Length ? KanaOf(text[..^_pending.Length], true) : KanaOf(text, true);

        string KanaOf(string text, bool complete) => _detector.Romaji.ConvertForDisplay(text.ToLowerInvariant(), complete).Replace('-', 'ー');
    }

    /// <summary>設定「子音の略入力を候補に出す」が ON で、候補の辞書にある略入力か。</summary>
    public Func<string, bool> IsAbbreviation { get; set; } = _ => false;

    /// <summary>最後の区間分けで、英単語まじりと読んだ並び (打った文字の位置)。打ち間違いを直すかを慎重にみる。</summary>
    private readonly List<(int Start, int End)> _sentenceRuns = [];

    /// <summary>英文の途中の語として英字のままにした並び。打ち間違いを直さない。</summary>
    private readonly List<(int Start, int End)> _englishTextRuns = [];

    /// <summary>英文でよく使う語 (dictionaries/english-frequent.txt)。</summary>
    private static readonly Lazy<System.Collections.Frozen.FrozenSet<string>> s_frequent = new(() =>
        System.Collections.Frozen.FrozenSet.ToFrozenSet(WordList.ParseWords(DictionarySource.ReadEmbedded("english-frequent.txt")).Concat(["thank", "whatever"]).Select(w => w.ToLowerInvariant())));

    /// <summary>よく使う語のうち、日本語の文に出る名詞でもある語 (data・page・open・code)。この後ろは英文とは限らない。</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> s_nouns = System.Collections.Frozen.FrozenSet.ToFrozenSet(
        ["home", "page", "name", "data", "user", "line", "number", "check", "file", "code", "open", "start", "run", "set", "next", "show", "end", "place", "world", "game", "test", "best", "last", "back", "new", "day", "time", "love", "life", "two", "three", "one", "point", "first", "second", "question", "problem"]);

    /// <summary>名詞の後ろでは日本語のことが多い語 (Google made = Googleまで)。</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> s_afterNoun = System.Collections.Frozen.FrozenSet.ToFrozenSet(
        ["made", "do", "go", "so", "me", "take", "name", "use", "home", "same", "data", "i", "a", "u", "sure", "none", "one", "you", "come", "hi", "bad"]);

    /// <summary>助詞と同じ綴りの語。前の語をみて決める判定 (CompositionController.Correction) に任せる。</summary>
    private static bool IsParticleLike(string word) => word is "to" or "no" or "he" or "ha" or "ga" or "wo" or "ni" or "de" or "mo" or "ka" or "ne" or "wa" or "na" or "ya" or "yo";

    /// <summary>この並びの前の、空白で区切った語がどれくらい英文らしいか。0 = 英文ではない、1 = 英単語が 1 つ、2 = 英文でよく使う語か、2 語より長い英文。</summary>
    private int EnglishTextBefore(string raw, int start)
    {
        var text = (PrecedingTail + raw[..start]).Replace('\u00A0', ' ').Replace('\u2019', '\'');
        var end = text.Length - 1;
        if (end < 1 || text[end] != ' ') return 0;
        var from = WordStart(end);
        if (from == end) return 0;
        if (from > 0 && text[from - 1] is not (' ' or '\n' or '\r' or '\t' or '(' or '"')) return 0;
        var word = text[from..end].Trim('\'').ToLowerInvariant();
        if (s_frequent.Value.Contains(word) && !s_nouns.Contains(word) || word.Contains('\'')) return 2;
        return from >= 2 && text[from - 1] == ' ' && char.IsAsciiLetter(text[from - 2]) && WordStart(from - 1) < from - 2 ? 2 : 1;

        int WordStart(int at)
        {
            while (at > 0 && (char.IsAsciiLetter(text[at - 1]) || text[at - 1] == '\'')) at--;
            return at;
        }
    }

    private const int TextBonus1 = 2500, TextBonus2 = 7000;

    private static bool KeepsEnglishText(SentenceLattice.Reading reading, string run, int best, bool wordAndJapanese, int text, bool isNow)
    {
        var word = run.ToLowerInvariant();
        if (IsParticleLike(word) || CompositionDetector.IsJapaneseOriginWord(word)) return false;
        // 英語の一覧にもあるが、日本語のことがずっと多い語 (New York samui)
        if (word is "samui" or "itai" or "netai" or "sora" or "dane") return false;
        if (s_frequent.Value.Contains(word)) return isNow || text == 2 || !s_afterNoun.Contains(word);
        if (word.Length < 3) return false;
        // 製品の名前の後ろの まで・でも (Visual Studio Code|made。要件 147) は、語ごとの判定に任せる
        if (!isNow && run.Any(char.IsAsciiLetterUpper) && word.Length > 4 && (word.EndsWith("made", StringComparison.Ordinal) || word.EndsWith("demo", StringComparison.Ordinal) || word.EndsWith("kana", StringComparison.Ordinal))) return false;
        Span<Piece> whole = [new Piece(0, run.Length, true)];
        reading.AllowEnglish(whole);
        return reading.Cheapest(whole) is { } english && english.Cost - best <= (text != 2 ? wordAndJapanese ? 0 : TextBonus1 : wordAndJapanese ? 4000 : TextBonus2);
    }

    /// <summary>
    /// 語ごとの判定が英語とした nvim・nmap (要件 181) を、重みの一覧 (lattice.bin) にある同じ長さの名前の綴りにする。重みを読むときだけ使う。
    /// この 2 語は一覧に無いので、そのままでは をん|vim と読まれ、文の残りの区切りまで崩れる。一覧に足すと、にほん|map まで にほ|nmap になる。
    /// </summary>
    private static string WithListedNames(string run, List<Piece> now)
    {
        foreach (var piece in now)
            if (piece.IsEnglish && run[piece.Start..piece.End] is "nvim" or "nmap") run = string.Concat(run.AsSpan(0, piece.Start), "nvme", run.AsSpan(piece.End));
        return run;
    }

    private List<Piece>? RunBySentence(SentenceLattice lattice, string raw, int start, int end, IReadOnlyList<CompositionSegment> segments, bool final)
    {
        // 頭の - (-tag・-verbose) は、語ごとの判定のまま
        if (raw[start] == '-') return null;
        char previous = start > 0 ? raw[start - 1] : PrecedingTail is { Length: > 0 } tail ? tail[^1] : '\0', next = end < raw.Length ? raw[end] : '\0';
        if (char.IsAsciiDigit(previous) || start > 0 && IsNameSign(previous) || IsNameSign(next) && !(next is '.' && end + 1 == raw.Length)) return null;
        // 語ごとの判定の区切りを、この並びの中だけにする
        var now = new List<Piece>();
        var at = 0;
        foreach (var segment in segments)
        {
            int from = Math.Max(at, start), to = Math.Min(at + segment.Raw.Length, end);
            at += segment.Raw.Length;
            if (from >= to) continue;
            if (segment.Protected || segment.FileName) return null;
            now.Add(new Piece(from - start, to - start, segment.IsEnglish));
        }
        var run = raw[start..end];
        var before = previous == '\0' ? Before.Nothing : char.IsAscii(previous) ? Before.English : Before.Japanese;
        // 最後の並びは、確定するときも打っている間と同じ読み方をする (見えているとおりに確定する)
        var last = end == raw.Length;
        var reading = lattice.Read(WithListedNames(run, now), before, !last);
        if (reading.Cheapest() is not { } best) return null;
        // 英文の途中の語 (I love you の you)。Space ごとに確定するので、前の語は入力欄の文字でみる
        if (previous == ' ' && (next is '\0' or ' ' || char.IsPunctuation(next)) && EnglishTextBefore(raw, start) is var text and > 0)
        {
            var whole = new Piece(0, run.Length, true);
            var isNow = now is [{ IsEnglish: true }];
            if (KeepsEnglishText(reading, run, best.Cost, best.Pieces.Count >= 2 && (best.Listed || best.Pieces is [{ IsEnglish: true }, { IsEnglish: false }] || best.Pieces is [{ IsEnglish: true, End: >= 4 } head, ..] && lattice.IsListed(run[..head.End])), text, isNow))
            {
                _englishTextRuns.Add((start, end));
                return isNow ? null : [whole];
            }
        }
        // 母音の無い 2 文字 (vs・js・kg) は、かなにならない。英字として、後ろの空白を残す
        if (start == 0 && end == raw.Length && now is [{ IsEnglish: false }] && run.ToLowerInvariant() is ("js" or "ts" or "vs" or "kg" or "km" or "cm" or "st" or "th" or "rd" or "yr" or "hr" or "hrs") && !StaysJapanese(run)) return [new Piece(0, run.Length, true)];
        if (run.Length < 3) return null;
        // 1 音ずつ消して残った っ (kitte を 1 音消した きっ) は、英単語 (kit) にしない
        if (end == raw.Length && _pending.Length == 0 && _units is [.., { Kana: "っ", Raw.Length: 1 }]) return null;
        // 設定「子音の略入力を候補に出す」が ON のときの略入力 (ast → 明日)
        if (end - start == raw.Length && now is [{ IsEnglish: false }] && best.Pieces is [{ IsEnglish: true }] && IsAbbreviation(run)) return null;
        // 語ごとの判定が助詞の前までか、知っている語を名前にしているとき (Nintendo|no・Nintendo|atukai)、名前の途中 (Nint|endono) で切らず、名前の終わりへ境目を移す
        if (now is [{ IsEnglish: true } full, { IsEnglish: false } joined, ..] && char.IsAsciiLetterUpper(run[0]) && char.IsAsciiLetterLower(run[full.End - 1]) && (StartsWithParticle(run.AsSpan(joined.Start)) || full.End >= 5 && char.IsAsciiLetterLower(run[1]) && _detector.IsKnownEnglishWord(run[..full.End])) &&
            best.Pieces is [{ IsEnglish: true } cutHead, { IsEnglish: false } cutName, ..] && cutHead.End < full.End && cutName.End > full.End && !StartsWithJoint(run.AsSpan(cutHead.End)))
            (best.Pieces[0], best.Pieces[1]) = (full, new Piece(full.End, cutName.End, false));
        var mixed = best.Pieces.Any(p => p.IsEnglish);
        if (Same(best.Pieces, now))
        {
            if (mixed) _sentenceRuns.Add((start, end));
            return null;
        }
        // 日本語入力中はかなにする一覧の語 (exe)
        if (_detector.KanaInJapaneseMode()) foreach (var piece in best.Pieces) if (piece.IsEnglish && _detector.KanaInJapaneseModeWords.ContainsWord(run[piece.Start..piece.End].ToLowerInvariant())) return null;
        if (_detector.Memory is { } memory)
        {
            foreach (var piece in best.Pieces)
                for (var i = piece.Start; !piece.IsEnglish && i < piece.End; i++)
                    foreach (var part in now)
                        if (part.IsEnglish && part.Start < i + 1 && part.End > i && LearnedInside(run, part, i)) return null;
            foreach (var piece in best.Pieces) if (piece.IsEnglish && memory.Get(run[piece.Start..piece.End].ToLowerInvariant()) == false) return null;
            foreach (var piece in best.Pieces) if (!piece.IsEnglish && memory.Get(run[piece.Start..piece.End].ToLowerInvariant()) == true) return null;
            foreach (var piece in now) if (piece.IsEnglish && !best.Pieces.Contains(piece) && memory.Get(run[piece.Start..piece.End].ToLowerInvariant()) == true) return null;
        }
        reading.AllowEnglish(CollectionsMarshal.AsSpan(now));
        var kept = reading.Cheapest(CollectionsMarshal.AsSpan(now));
        var gain = (kept?.Cost ?? 99999) - best.Cost;
        var margin = KeepsWords(lattice, run, now, kept?.Listed == true, best.Pieces, next, open: last, gain) ? Keep
            : Margin(run, now, kept?.Listed == true, best.Pieces, best.Listed, spaced: previous == ' ' || next == ' ', open: last, gain);
        // 日本語の打ち間違い (iatku = いたく) を直せて、そのほうが自然なら、英単語を取り出さない
        if (margin != Keep && mixed && CorrectTypos() && now.All(p => !p.IsEnglish) && run.All(char.IsAsciiLetterLower) && !IsAllKana(run) &&
            TypoCorrector?.Fix(run, final: true) is { } typo && TypoIsNatural(run, typo.Right)) return null;
        if (margin == Keep || kept is { } same && same.Cost - best.Cost < margin) return null;
        if (mixed) _sentenceRuns.Add((start, end));
        // 一覧に無い名前 (zover|de) の頭の 1 音を日本語にして、短い語 (ver) を取り出さない。まとめて 1 つの名前にする
        if (now is [{ IsEnglish: true }] && best.Pieces is [{ IsEnglish: false, End: <= 2 } sound, { IsEnglish: true } word, { IsEnglish: false } after] && word.End - word.Start <= 3 && !IsParticle(run.AsSpan(0, sound.End)))
            return StaysJapanese(run[..word.End]) ? null : [new Piece(0, word.End, true), after];
        return best.Pieces;
    }

    /// <summary>利用者が日本語と覚えさせた語・日本語入力中はかなにする一覧の語・略入力か。</summary>
    private bool StaysJapanese(string word) => _detector.Memory?.Get(word.ToLowerInvariant()) == false || IsAbbreviation(word) ||
        _detector.KanaInJapaneseMode() && _detector.KanaInJapaneseModeWords.ContainsWord(word.ToLowerInvariant());

    /// <summary>語ごとの判定が英字にした区間 (<paramref name="part"/>) の、<paramref name="at"/> から始まる所に、英語と覚えた語 (webdemo の demo) があるか。</summary>
    private bool LearnedInside(string run, Piece part, int at)
    {
        for (var end = at + 3; end <= part.End; end++) if (_detector.Memory is { } memory && run[at..end].ToLowerInvariant() is var word && (memory.Get(word) ?? memory.Get(word, true) ?? memory.Get(word, false)) == true) return true;
        return false;
    }

    /// <summary>途中に大文字がある名前を、語ごとの判定と違う所で区切るのに要る差。</summary>
    private const int CamelGain = 6000;

    /// <summary>大文字のある名前と日本語の長い並びを、守る決まりに関わらず分けるのに要る差。</summary>
    private const int MixedGain = 8000;

    /// <summary>語ごとの判定をそのまま使う。</summary>
    private const int Keep = int.MaxValue;

    /// <summary>日本語の綴りか打ち間違いのことが多く、日本語の中では英単語にしない語 (jibun|def|totemo = じぶんでとても、obsha = おんしゃ)。</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> s_rarelyInJapanese = System.Collections.Frozen.FrozenSet.ToFrozenSet(["def", "obs", "alma", "lagos", "taco", "choco", "poet", "suite", "deno", "sent", "teats", "dome", "bayou", "wakatte", "kites", "rend"]);

    /// <summary>語ごとの判定の区切りのほうを、重みに関わらず守る形か。</summary>
    /// <param name="open">並びの続きを、これから打つかもしれない。</param>
    private bool KeepsWords(SentenceLattice lattice, string run, List<Piece> now, bool nowListed, List<Piece> best, char next, bool open, int gain)
    {
        if (IsClearlyMixed(run, now, best, gain)) return false;
        // 1 つの語だけの入力 (sushi・data・mine) は、語ごとの判定と学習に任せる。文全体でみて分かるのは、英単語と日本語の境目
        if (best.Count == 1 && now.Count == 1 && (now[0].IsEnglish || IsAllKana(run.ToLowerInvariant()) || open && !lattice.IsListed(run))) return true;
        // きたww
        if (run.EndsWith("ww", StringComparison.Ordinal) && best is [{ IsEnglish: true }]) return true;
        // 英字と読んでいた 1 語 (ramen) を、かなの途中 (ram|en) で切らない
        if (now is [{ IsEnglish: true }] && char.IsAsciiLetterLower(run[0]) && best.Count > 1 && best[0].IsEnglish && run[best[0].End] is ('a' or 'i' or 'u' or 'e' or 'o') && IsAllKana(run.ToLowerInvariant())) return true;
        // 英単語 + なの + 英単語 を、1 つの名前にしない (github|nano|iphone)
        if (best is [{ IsEnglish: true }] && now is [{ IsEnglish: true }, { IsEnglish: false } nano, { IsEnglish: true }] && run.AsSpan(nano.Start, nano.End - nano.Start) is "nano") return true;
        // 英単語の - (e-mail・bio-break)、数字が続く略語 (i18n)
        foreach (var piece in now) if (piece.IsEnglish && run.AsSpan(piece.Start, piece.End - piece.Start).Contains('-')) return true;
        // みてー (mite-|linux) を、- でつないだ 1 つの名前にしない。node-・site-・auto- のように名前の頭になる語は多いので、語は広げない。hermite-・marmite- の途中も除く (要件 186)
        for (var i = 0; i + 1 < now.Count; i++)
            if (!now[i].IsEnglish && run.AsSpan(now[i].Start, now[i].End - now[i].Start).EndsWith("mite-") && best.Any(p => p.IsEnglish && p.Start == now[i].End - 5 && p.End > now[i].End)) return true;
        // 括弧の前の 1 語 (foo(bar)) も、語ごとの判定のまま
        if (next is '(' or '[' or '{' && now is [{ IsEnglish: false }] && best is [{ IsEnglish: true }]) return true;
        if (char.IsAsciiDigit(next) && now[^1].IsEnglish) return true;
        // 英単語があると読んでいたのに、全部を日本語にする (radio|wokiku)
        if (best is [{ IsEnglish: false }] && now.All(p => !p.IsEnglish || p.End - p.Start >= 4 && (p.Start == 0 || p.End == run.Length) && (lattice.IsListed(run[p.Start..p.End]) || _detector.IsKnownEnglishWord(run[p.Start..p.End])))) return true;
        // 大文字で始まる名前を助詞でつないだ形 (Sony|to|Nintendo) を、1 つの名前にしない
        if (best is [{ IsEnglish: true }] && now is [{ IsEnglish: true }, { IsEnglish: false } joint, { IsEnglish: true } name] && IsParticle(run.AsSpan(joint.Start, joint.End - joint.Start)) && char.IsAsciiLetterUpper(run[name.Start])) return true;
        // 知っている英単語と、終わりまで打った日本語 (slack|ne・Pro|demo) を、一覧に無い 1 つの名前にしない
        if (best[^1] is { IsEnglish: true } whole && now is [.., { IsEnglish: true } known, { IsEnglish: false } after] && whole.Start == known.Start && !lattice.IsListed(run[whole.Start..]) && (lattice.IsListed(run[known.Start..known.End]) || _detector.IsKnownEnglishWord(run[known.Start..known.End])) &&
            (IsParticle(run.AsSpan(after.Start)) || run[after.Start..].ToLowerInvariant() is "ne" or "na" or "yo" or "demo" or "made" or "kara" or "desu" or "yori" or "dake" or "nado")) return true;
        // 打っている間は、最後の語が英単語の途中 (kyouha|amazo) のことがある
        if (open && now[^1].IsEnglish && !best[^1].IsEnglish && best[^1].Start <= now[^1].Start) return true;
        // 1 つの英字の並びを、英単語ではさまれた英単語 (test|demo|page) で分けない。頭の で (de|sync) でも分けない
        if (now is [{ IsEnglish: true }] && (best[0] is { IsEnglish: false, End: <= 2 } && best.Count == 2 && run.Length <= 9 || best is [{ IsEnglish: true }, { IsEnglish: false } middle, { IsEnglish: true }] && middle.End - middle.Start >= 4 && lattice.IsListed(run[middle.Start..middle.End]))) return true;
        // 〜する の形になっているのに、境目をずらす (rebait|suru と rebaits|uru)
        if (now is [.., { IsEnglish: true }, { IsEnglish: false } suru] && (run.AsSpan(suru.Start) is "su" || StartsWithSuru(run.AsSpan(suru.Start))) && !best.Any(p => p.Start == suru.Start)) return true;
        // 英単語の終わりの s を、次の日本語から取らない (rebaits|uru・chins|su)
        for (var i = 0; i + 1 < best.Count; i++)
            if (best[i].IsEnglish && !best[i + 1].IsEnglish && run[best[i].End - 1] is 's' or 'S' && !now.Any(p => p.Start == best[i + 1].Start) &&
                (run.AsSpan(best[i + 1].Start).StartsWith("uru") || run[best[i + 1].Start] == 's' && now.All(p => !p.IsEnglish) && best[i].End >= 2 && run[best[i].End - 2] == 'n')) return true;
        // つまる音の途中 (ha|ssita・ge|tchou) から、短い英単語 (has・get) を取り出さない
        for (var i = 0; i + 1 < best.Count; i++)
            if (best[i] is { IsEnglish: true } head && !best[i + 1].IsEnglish && head.End - head.Start is 3 or 4 && run[head.End - 2] is ('a' or 'i' or 'u' or 'e' or 'o') &&
                (run[head.End - 1] == 's' && run[head.End] == 's' || run[head.End - 1] == 't' && run.AsSpan(head.End).StartsWith("ch")) && now.Any(p => !p.IsEnglish && p.Start <= head.Start && p.End > head.End)) return true;
        // かなだけで読める並びの、拗音や つ の途中 (おk|や・ぶs|は・はt|すう) で切らない
        if (now.All(p => !p.IsEnglish) && IsAllKana(run.ToLowerInvariant()))
            for (var i = 0; i + 1 < best.Count; i++)
                if (best[i].IsEnglish && !best[i + 1].IsEnglish && (run.AsSpan(best[i + 1].Start).StartsWith("ya") && run[best[i].End - 1] is not ('a' or 'i' or 'u' or 'e' or 'o' or 'n') && !(best[i].End - best[i].Start >= 3 && gain >= 4200 && lattice.IsListed(run[best[i].Start..best[i].End])) ||
                    run[best[i].End - 1] == 't' && run.AsSpan(best[i + 1].Start).StartsWith("su") && !StartsWithSuru(run.AsSpan(best[i + 1].Start)) ||
                    run[best[i].End - 1] == 's' && best[i].End - best[i].Start <= 3 && run.AsSpan(best[i + 1].Start).StartsWith("ha"))) return true;
        // 頭の 1 文字だけを日本語にして、英単語を取り出さない (u|int|teigi)
        if (best is [{ IsEnglish: false, End: 1 }, { IsEnglish: true } inner, ..] && now[0].IsEnglish && now[0].End >= inner.End && _detector.IsKnownEnglishWord(run[..now[0].End])) return true;
        // 英単語の後ろに残った n 1 つ (vuitton|n) は、打ち間違い
        if (best is [.., { IsEnglish: false } last] && last.End - last.Start == 1 && best.Count > 1 && run[^1] is not ('a' or 'i' or 'u' or 'e' or 'o')) return true;
        foreach (var piece in best)
        {
            var text = run.AsSpan(piece.Start, piece.End - piece.Start);
            if (!piece.IsEnglish)
            {
                // 大文字を日本語の中に入れない (Netflixde|Anime)
                if (text.ContainsAnyInRange('A', 'Z')) return true;
                continue;
            }
            var word = text.ToString().ToLowerInvariant();
            var wasJapanese = now.Any(p => !p.IsEnglish && p.Start < piece.End && p.End > piece.Start);
            // 助詞を英単語に取り込まない (kyouha|st と kyou|hast)。英単語は 1 文字にしない (sa-bisugyou|c|demou)
            if (wasJapanese && now.Any(p => p.IsEnglish && p.Start > piece.Start && p.End == piece.End && (!lattice.IsListed(word) || word.Length <= 4) && IsParticle(run.AsSpan(piece.Start, p.Start - piece.Start)))) return true;
            if (wasJapanese && word.Length == 1 && (piece.Start > 0 || run.AsSpan(1).StartsWith("ch"))) return true;
            // つまる音 (i|tta・a|tta・i|ssho) から、it・at・is を取り出さない
            if (wasJapanese && word.Length == 2 && word[0] is ('a' or 'i' or 'u' or 'e' or 'o') && piece.End < run.Length && word[1] == run[piece.End] && now.All(p => !p.IsEnglish || p.Start >= piece.End || p.End <= piece.Start)) return true;
            // 自分ので|できる・スマホので|します。node なら nodeで|できる・nodeを と助詞が付くので、すぐ後ろが助詞でなければ ので。のの・このので・にはので とは続かないので、cluster|の|node|移行 と この|node|移行 は守らない
            if (wasJapanese && piece.Start > 0 && word == "node" && !StartsLikeAfterNode(run.AsSpan(piece.End)) && now.Any(p => !p.IsEnglish && p.Start <= piece.Start && p.End > piece.End) &&
                !now.Any(p => p.IsEnglish && p.End == piece.Start - 2 && run.AsSpan(p.End, 2) is "no") && !EndsBeforeNoun(run.AsSpan(0, piece.Start))) return true;
            // 〜ので|すむ・〜ので|しぬ の途中 (nodes|umu) で切らない
            if (wasJapanese && word == "nodes" && piece.End < run.Length && run[piece.End] is ('i' or 'u')) return true;
            // かなの間の、同じ子音 2 つ (te|pp|pai) は、つまる音の打ちすぎ
            if (wasJapanese && word.Length == 2 && word[0] == word[1] && piece.Start > 0 && piece.End < run.Length) return true;
            // 水野もでした・本もでした
            if (wasJapanese && word == "mode" && piece.Start > 0 && (run.AsSpan(piece.End).StartsWith("sita") || run.AsSpan(piece.End).StartsWith("shita"))) return true;
            // もう背 の前に日本語があるとき、mouse にするかは、語ごとの判定 (要件 182) に任せる
            if (wasJapanese && word == "mouse") return true;
            // いんふぉ〜 (infothin|mento)、Tシャツの打ちかけ (t|sha)
            if (wasJapanese && word.StartsWith("info", StringComparison.Ordinal) && !lattice.IsListed(word) || open && word is "ts") return true;
            if (wasJapanese && (s_rarelyInJapanese.Contains(word) || open && piece.End == run.Length && !lattice.IsListed(word) && word.Length < 6)) return true;
            // たべて|ねつる (net|suru)
            if (wasJapanese && word is "net" && piece.Start >= 2 && run.AsSpan(piece.Start - 2, 2) is "te" or "de" && run.AsSpan(piece.End).StartsWith("suru")) return true;
            // 日本語の途中の文字から始めて、大文字の名前までつながない (kyou|haPC…)
            var lowers = text.IndexOfAnyInRange('A', 'Z');
            if (wasJapanese && piece.Start > 0 && lowers > 0 && (lowers <= 2 || IsParticle(text[..lowers]))) return true;
            // 小文字と大文字の間の境目をつながない (kyouha|PC)
            for (var i = piece.Start + 1; i < piece.End && lowers > 0 && (lowers < 4 || gain < CamelGain); i++) if (char.IsAsciiLetterLower(run[i - 1]) && char.IsAsciiLetterUpper(run[i]) && now.Any(p => p.Start == i) && !lattice.IsListed(run[piece.Start..i])) return true;
        }
        foreach (var piece in now)
        {
            if (!piece.IsEnglish || piece.End - piece.Start < 4) continue;
            var word = run[piece.Start..piece.End];
            // 小文字で始まって大文字が続く名前 (oRPC)、知っている英単語の頭 (uint) を日本語にしない
            if (best.Any(p => !p.IsEnglish && p.Start == piece.Start) && (lattice.IsListed(word) || char.IsAsciiLetterLower(word[0]) && char.IsAsciiLetterUpper(word[1]))) return true;
            // 知っている英単語を日本語にしない (web|font|te)
            if (now.Count > 1 && now[^1] is { IsEnglish: false } tail && tail.Start == piece.End && tail.End - tail.Start <= 3 && lattice.IsListed(word) && !best.Any(p => p.IsEnglish && p.Start < piece.End && p.End > piece.Start)) return true;
            // 並びの途中の、大文字で始まる名前 (kaisha|Lanka) は、助詞の前でだけ分ける
            if (piece.Start > 0 && char.IsAsciiLetterUpper(word[0]) && best.FindIndex(p => !p.IsEnglish && p.Start > piece.Start && p.Start < piece.End) is var cut and >= 0 && (best[cut].Start == piece.Start + 1 && cut > 0 && best[cut - 1].Start == piece.Start && _detector.IsKnownEnglishWord(word) || best[cut].End - best[cut].Start <= 3 && !StartsWithParticle(run.AsSpan(best[cut].Start, best[cut].End - best[cut].Start)))) return true;
        }
        return false;
    }

    /// <summary>英字の名前の後ろに続く形 (助詞・上・内・および・または) で始まるか。</summary>
    private static bool StartsWithJoint(ReadOnlySpan<char> text)
    {
        foreach (var joint in (string[])["no", "wo", "ga", "ha", "ni", "de", "to", "mo", "ya", "ka", "ue", "uti", "uchi", "oyobi", "mataha"])
            if (text.StartsWith(joint)) return true;
        return false;
    }

    /// <summary>日本語の終わりの 1、2 文字か助詞に、大文字の名前がつながった形か (ha|PC)。</summary>
    private static bool StartsBeforeName(ReadOnlySpan<char> text) => text.IndexOfAnyInRange('A', 'Z') is var upper and > 0 && (upper <= 2 || IsParticle(text[..upper]));

    /// <summary>小文字も含む大文字の名前のすぐ後ろが、助詞で始まらない日本語か (Nint|endono・Tan|akano・Y|amadano)。名前の途中で切っている。一覧にある 4 文字からの語 (Node|izen) は除く。</summary>
    private static bool CutsName(string run, List<Piece> best)
    {
        for (var i = 0; i + 1 < best.Count; i++)
            if (best[i].IsEnglish && !best[i + 1].IsEnglish && char.IsAsciiLetterUpper(run[best[i].Start]) && (char.IsAsciiLetterLower(run[best[i].End - 1]) || best[i].End - best[i].Start == 1 && char.IsAsciiLetterLower(run[best[i].End])) && !(best[i].End - best[i].Start >= 4 && SentenceLattice.Shared!.IsListed(run[best[i].Start..best[i].End])) && !StartsWithJoint(run.AsSpan(best[i + 1].Start))) return true;
        return false;
    }

    /// <summary>大文字のある名前と日本語をつないだ長い並び (YAMLfairudeDeploymentwo) が、丸ごと英字か、名前の途中が日本語になっていて、分けたほうがずっと軽いか。</summary>
    private static bool IsClearlyMixed(string run, List<Piece> now, List<Piece> best, int gain) =>
        gain >= MixedGain && !CutsName(run, best) && run.AsSpan().ContainsAnyInRange('A', 'Z') && (now.All(p => p.IsEnglish) || now.Any(p => !p.IsEnglish && run.AsSpan(p.Start, p.End - p.Start).ContainsAnyInRange('A', 'Z'))) &&
        best.Any(p => p.IsEnglish && p.End - p.Start >= 3) && best.Any(p => !p.IsEnglish && StartsWithJoint(run.AsSpan(p.Start, p.End - p.Start))) && !best.Any(p => p.IsEnglish && StartsBeforeName(run.AsSpan(p.Start, p.End - p.Start))) && best.All(p => p.IsEnglish || !run.AsSpan(p.Start, p.End - p.Start).ContainsAnyInRange('A', 'Z'));

    /// <summary>語ごとの判定 (now) を文全体の区切り (best) に替えるのに、どれだけ軽くなる必要があるか。</summary>
    private static int Margin(string run, List<Piece> now, bool nowListed, List<Piece> best, bool listed, bool spaced, bool open, int gain)
    {
        var margin = SentenceMargin;
        if (IsClearlyMixed(run, now, best, gain)) return margin;
        // 語ごとの判定が英単語とした所を、もっと長い英単語にする (initials|tate と initialstate)
        if (listed && !run.AsSpan().ContainsAnyInRange('A', 'Z') && now.Count == best.Count && now[0].IsEnglish && best[0].IsEnglish && best[0].End > now[0].End && now.Count == 2 && best[0].End - now[0].End >= 3) return 0;
        if (now.All(p => p.IsEnglish))
        {
            // 空白で区切った英文の中の語・英単語だけのつながり (dark|mode)・途中から大文字の名前 (parseJSONtoObject)
            if (spaced) margin += SentenceSpaceBias;
            // 途中にも大文字がある名前 (NodePort|akusesu・backoffLimit|mimande) は、後ろが長い日本語で、はっきり軽いときだけ分ける
            if (!spaced && gain >= CamelGain && best is [{ IsEnglish: true, End: >= 6 } camel, { IsEnglish: false } rest] && rest.End - rest.Start >= 5 && run.AsSpan(1, camel.End - 1).ContainsAnyInRange('A', 'Z')) return margin;
            if (nowListed && now.Count > 1 || SentenceLattice.Shared!.IsListed(run) || char.IsAsciiLetterLower(run[0]) && run.Any(char.IsAsciiLetterUpper)) return Keep;
            // 大文字で始まる名前 (AWSsikaku・Yukishiro・Idepalm) は、英単語の後ろに助詞か長い日本語が続くときだけ分ける
            if (char.IsAsciiLetterUpper(run[0]) && !(best[0] is { IsEnglish: true, End: > 1 } && best.Count > 1 && (best[0].End > 2 || best[1].End - best[1].Start >= 5) && ((listed || SentenceLattice.Shared!.IsListed(run[..best[0].End]) || best[0].End >= 6 && !run.AsSpan(1, best[0].End - 1).ContainsAnyInRange('A', 'Z')) && StartsWithParticle(run.AsSpan(best[1].Start, best[1].End - best[1].Start)) || best[1].End - best[1].Start >= 9))) return Keep;
        }
        // 境目が 1 文字ずれるだけで、どちらも読める (event|shashin と events|hashin、atarasi|ios と atarasii|os)
        if (nowListed && now.Count == best.Count && now.Zip(best).All(p => p.First.IsEnglish == p.Second.IsEnglish && Math.Abs(p.First.Start - p.Second.Start) <= 1) && !best.Zip(now).Any(p => p.First.IsEnglish && p.First.Start == p.Second.Start + 1 && p.First.End - p.First.Start > 2))
            margin = run.Contains("sapuri", StringComparison.Ordinal) || run.EndsWith("ios", StringComparison.Ordinal) ? 2300 : 1600;
        for (var i = 0; i < best.Count; i++)
        {
            var piece = best[i];
            var word = run[piece.Start..piece.End].ToLowerInvariant();
            if (!piece.IsEnglish)
            {
                // 略語の後ろの長音 (GPT-) にはしない
                if (word is "-") return Keep;
                continue;
            }
            // 今は日本語と読んでいる所を英単語にする
            if (!now.Any(p => !p.IsEnglish && p.Start < piece.End && p.End > piece.Start)) continue;
            // 小書きの ぁ (kyalan = きゃぁん)
            if (word is "lan" && (i == 0 || run[piece.Start - 1] is 'a' or '-')) return Keep;
            // comichan = こみちゃん
            if (word[^1] == 'c' && piece.End < run.Length && run[piece.End] == 'h') margin = Math.Max(margin, 5000);
            // 次の音の打ちかけ (tabemas) や、一覧に無い名前の打ちかけのことがある
            if (open && piece.Start > 0 && piece.End == run.Length && (word.Length <= 3 && EndsUnfinished(word) || !SentenceLattice.Shared!.IsListed(word))) margin = Math.Max(margin, 2000);
            // 短い英単語のために、かなの途中 (ro|ma|ji の m と a の間) や、つまる音 (got|to) で切る
            if (word.Length <= 3 && run.Length <= 14 && piece.End < run.Length && (run[piece.End] is 'a' or 'i' or 'u' or 'e' or 'o' || piece.Start == 0 && run.Length <= 6 && run[piece.End] == word[^1]) && word[^1] is not ('a' or 'i' or 'u' or 'e' or 'o') && IsAllKana(run.ToLowerInvariant())) margin = Math.Max(margin, 3000);
            // かなだけで読める並びの、かな 1 つの途中 (さうんどふぉんと の font|hi、おーる の wall) で切る。pod|うち・pod|あいだ は、英単語の後ろに続く形
            if (word is not "ip" && IsAllKana(run.ToLowerInvariant()) && (CutsKana(run, piece.Start) || CutsKana(run, piece.End) && !StartsWithPlace(run.AsSpan(piece.End)))) margin = Math.Max(margin, 3000);
            // かなの途中 (pu|sho|n の sh と o の間) で切って、残りを日本語にする
            if (word is not "ip" && i > 0 && i + 1 < best.Count && !IsParticle(run.AsSpan(piece.Start - 2 < 0 ? 0 : piece.Start - 2, 2)) && run[piece.End] is ('a' or 'i' or 'u' or 'e' or 'o') && word[^1] is not ('a' or 'i' or 'u' or 'e' or 'o' or 'n') && IsAllKana(run.ToLowerInvariant())) margin = Math.Max(margin, 2000);
            if (IsAllKana(word)) margin = Math.Max(margin, s_oftenInJapanese.Contains(word) ? (word == "home" || word is "game" or "mode" && !run.AsSpan(0, piece.Start).EndsWith("no") || run.Length <= 10 ? 1200 : 0) : word == "code" ? 4500 : 2500);
        }
        return margin;
    }

    /// <summary>ローマ字としても読めるが、日本語の文の中でそのまま打つことの多い英単語。</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> s_oftenInJapanese = System.Collections.Frozen.FrozenSet.ToFrozenSet(["api", "ui", "node", "name", "use", "todo", "state", "data", "file", "time", "image", "beta", "home", "game", "base", "mode", "meta", "site", "date", "role", "core"]);

    /// <summary>かなだけで読める並びの、かな 1 つの綴りの途中か (n|da)。</summary>
    private static bool CutsKana(string run, int cut)
    {
        var lower = run.ToLowerInvariant();
        for (var at = 0; at < cut;)
        {
            if (!SentenceRomaji.UnitAt(lower, at, out _, out var stop)) return false;
            if (stop > cut) return true;
            at = stop;
        }
        return false;
    }

    /// <summary>名前のすぐ後ろに助詞なしで続く、母音で始まる言葉 (内・間・以外・以上・以前・以下・以降・上)。</summary>
    private static bool StartsWithPlace(ReadOnlySpan<char> text) =>
        text.StartsWith("uti") || text.StartsWith("uchi") || text.StartsWith("aida") || text.StartsWith("igai") || text.StartsWith("ijou") || text.StartsWith("izyou") || text.StartsWith("izen") || text.StartsWith("ika") || text.StartsWith("ikou") || text.StartsWith("ue");

    private static bool IsAllKana(string word)
    {
        for (var at = 0; at < word.Length;)
        {
            if (SentenceRomaji.UnitAt(word, at, out _, out var stop)) at = stop;
            else return word.AsSpan(at) is "n";
        }
        return true;
    }

    /// <summary>かなの後ろに、次の音の打ちかけの子音が 1 つ残る形か (mas・des・kit)。</summary>
    private static bool EndsUnfinished(string word) => word[^1] is not ('a' or 'i' or 'u' or 'e' or 'o' or 'n') && IsAllKana(word[..^1]);

    private static bool StartsWithSuru(ReadOnlySpan<char> text) =>
        text.StartsWith("suru") || text.StartsWith("shit") || text.StartsWith("shima") || text.StartsWith("sita") || text.StartsWith("site") || text.StartsWith("sima") || text.StartsWith("sare");

    /// <summary>node のすぐ後ろに来る形か (終わり・助詞)。できる・なる・やる のように、助詞と同じ綴りで始まる動詞は除く (〜ので できる)。</summary>
    private static bool StartsLikeAfterNode(ReadOnlySpan<char> text)
    {
        if (text.Length == 0) return true;
        foreach (var verb in (string[])["dek", "nar", "nat", "nao", "naka", "nai", "yar", "yat", "yam", "yas", "tom", "tor", "tot", "tob", "nom", "non", "nok", "nob", "nor", "hay", "haz", "haj", "hana", "hai", "mou", "mot", "mor", "nig", "nih", "niaw", "heik", "karak", "demuk"])
            if (text.StartsWith(verb)) return false;
        return StartsWithParticle(text);
    }

    /// <summary>後ろに名詞が来て、ので は来ない終わり方か (この・すべての・には)。くだもの・着物・上野・中野・吉野 は除く。</summary>
    private static bool EndsBeforeNoun(ReadOnlySpan<char> text) => text.EndsWith("no") && !text.EndsWith("mono") && !text.EndsWith("ueno") && !text.EndsWith("nakano") && !text.EndsWith("yosino") && !text.EndsWith("yoshino") || text.EndsWith("niha");

    private static bool IsParticle(ReadOnlySpan<char> text) => text is "no" or "wo" or "ga" or "ha" or "ni" or "de" or "to" or "mo" or "he" or "ya";

    private static bool StartsWithParticle(ReadOnlySpan<char> text)
    {
        foreach (var particle in (string[])["no", "wo", "ga", "ha", "ni", "de", "to", "mo", "he", "ya", "na", "kara", "made", "yori"])
            if (text.StartsWith(particle)) return true;
        return false;
    }

    /// <summary>打ち間違いを直した文 (all かな) が、英単語まじりと読んだ今の文よりはっきり自然か。</summary>
    private static bool TypoIsNatural(string typed, string right) =>
        SentenceLattice.Shared is { } lattice && lattice.Read(typed, Before.Nothing, true).Cheapest() is { } mixed &&
        lattice.Read(right, Before.Nothing, true).Cheapest([new Piece(0, right.Length, false)]) is { } fixedText && fixedText.Cost + (mixed.Listed ? TypoCost : TypoCostOfUnknown) < mixed.Cost;

    /// <summary>打ち間違い 1 つの重み。</summary>
    private const int TypoCost = 2500, TypoCostOfUnknown = 1000;

    private static bool Same(List<Piece> a, List<Piece> b) => CollectionsMarshal.AsSpan(a).SequenceEqual(CollectionsMarshal.AsSpan(b));

    /// <summary>英字とつながって 1 つの名前になる記号 (パス・ファイル名・アドレス・変数)。</summary>
    private static bool IsNameSign(char c) => c is '.' or '/' or '\\' or '_' or '@' or ':' or '~' or '#' or '$' or '=' or '&' or '+' or '*' or '%' or '<' or '>' or '|' or '`' or '\'' or '^';
}
