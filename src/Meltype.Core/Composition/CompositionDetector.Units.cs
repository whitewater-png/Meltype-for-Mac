// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>
/// 要件 146: 数字のすぐ後ろの単位を、どこで区切るか。
/// 4Kmo は 4Km + お とも 4K + も とも、500gijou は 500ぎじょう とも 500g + いじょう とも読める。
/// 区切り方ごとに、後ろの読みの不自然さ (<see cref="UnitFollow"/>) を比べて、いちばん自然なものを選ぶ。同じくらいなら、前からの区切りのまま。
/// </summary>
public sealed partial class CompositionDetector
{
    private static readonly HashSet<string> NoWords = new(StringComparer.Ordinal);

    /// <summary>数字の後ろに打った英字の並び (単位 + 続き)。</summary>
    /// <param name="Text">打った英字。</param>
    /// <param name="Number">すぐ前の数字 (5.7 のような小数も)。</param>
    /// <param name="Final">確定するか、後ろに記号・数字が来たか。false なら打っている途中。</param>
    /// <param name="LongVowel">今打った - で終わるか (monita- の もにたー)。</param>
    /// <param name="AfterName">数字の前が英字の名前か (iPhone16・M4・PS5)。</param>
    internal readonly record struct UnitRun(string Text, string Number, bool Final, bool LongVowel, bool AfterName = false)
    {
        public bool Upper => char.IsAsciiLetterUpper(Text[0]);
        public char Letter => char.ToLowerInvariant(Text[0]);

        /// <summary>24p・1080p のように、コマ数・縦の画素数でよく打つ数字か。</summary>
        public static bool IsFrameNumber(string number) => number is "24" or "25" or "30" or "48" or "50" or "60" or "120" or "240" or "360" or "480" or "540" or "720" or "1080" or "1440" or "2160" or "4320";

        /// <summary>1 文字の単位と、よく組になる数字か (4K・8K、5G、3D、24h、1080p)。</summary>
        public bool Typical { get; } = char.ToLowerInvariant(Text[0]) switch
        {
            'k' => Number is "4" or "8" or "5.7" or "4.6" or "6.1",
            'g' => Number is "3" or "4" or "5" or "6",
            'd' => Number is "2" or "3",
            'h' => Number is "24",
            'p' => char.IsAsciiLetterUpper(Text[0]) || IsFrameNumber(Number),
            _ => false,
        };

        /// <summary>2 文字の単位 (km・pt) のことが、ほとんど無い組か (大文字の 4K・8K・5G、1080p)。</summary>
        public bool RarelyLongUnit => Typical && (Upper || Letter == 'p' && Number.Length > 2);
    }

    /// <summary>数字のすぐ後ろで、1 文字だけの単位としてよく打つ字か (4K・100m・1080p・65W・10x)。大文字は、15A・4Q のような字も。</summary>
    internal static bool IsOneLetterUnit(char letter) =>
        char.ToLowerInvariant(letter) is 'k' or 'g' or 'm' or 'p' or 'w' or 'v' or 'l' or 'd' or 't' or 'h' or 's' or 'c' or 'f' or 'b' or 'x' || char.IsAsciiLetterUpper(letter) && letter is not ('E' or 'I' or 'O' or 'U');

    /// <summary>
    /// 数字の後ろの英字の並びの、単位の文字数を決める。0 なら単位ではない。
    /// listed は、一覧の単位 (<see cref="CompositionText.UnitWords"/>) のいちばん長い綴りを取る、前からの決まりの答え (0 か、2 以上)。
    /// </summary>
    internal int UnitLengthAfterNumber(UnitRun run, int listed)
    {
        var text = run.Text;
        // 続きを打つまで待つ。大文字が続くなら略語 (3DCG・4KTV)
        if (text.Length < 2 || char.IsAsciiLetterUpper(text[1]) && listed == 0) return listed;
        // 60Hz は正しい書き方。cc は同じ字の重なり (50cc|hai を 50c|chai にしない)。RTX4070Ti のような 3 桁以上の数 + Ti は製品名
        if (text.StartsWith("Hz", StringComparison.Ordinal) || text.StartsWith("cc", StringComparison.OrdinalIgnoreCase) || run.Number.Length > 2 && text.StartsWith("Ti", StringComparison.Ordinal)) return listed;
        // iPhone16|Pro|かな・M2|Studio: 名前 + 数字の後ろの決まった英単語は、型番の続き
        if (StartsWithNameWord(text, run.Number, run.AfterName)) return listed;
        if (listed > 0) return ShorterUnitLength(run, listed);
        if (LongUnitBeforeSuffix(run) is var length and > 0) return length;
        return IsOneLetterUnit(text[0]) && text[0] != 'X' && IsLoneUnit(run) ? 1 : 0;
    }

    /// <summary>単位 last で終わる英字の並びが、英字の名前か (iPhone|16・PS|5・web|3)。日本語で終わるもの (きょうは|4K・PCの|30W) と、画質 (4K|60P・FHD|60P) は違う。HD は HD60 Pro (製品名) があるので名前とみる。</summary>
    internal bool IsNameBefore(IReadOnlyList<CompositionUnit> units, int last)
    {
        if (last < 0 || units[last].Raw.Length == 0 || !units[last].Raw.All(char.IsAsciiLetter)) return false;
        var letters = "";
        var first = last;
        for (; first >= 0 && units[first].Raw.Length > 0 && units[first].Raw.All(char.IsAsciiLetter); first--) letters = units[first].Raw + letters;
        if (letters is "FHD" or "UHD" or "QHD" || letters is "K" or "k" && first >= 0 && IsDigit(units[first])) return false;
        if (units[last].Kana == units[last].Raw) return true;
        return ProperNouns.Contains(letters.ToLowerInvariant()) || IsKnownEnglishWord(letters);
    }

    /// <summary>型番の続きの語 (iPhone16|Pro・5|Mini) から始まるか。afterName は、数字の前が英字の名前か。Pro・Pen は、60P|ろくが・60P|えんちょう と打つ数字でなければ、名前が無くても (16|Pro|かった)。</summary>
    private static bool StartsWithNameWord(string text, string number, bool afterName) =>
        (text.StartsWith("pro", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Pen", StringComparison.Ordinal)) && !UnitRun.IsFrameNumber(number) ||
        UnitWordLists.NameWords.Any(w => text.StartsWith(w, StringComparison.Ordinal)) ||
        afterName && UnitWordLists.NameWordsAfterName.Any(w => text.StartsWith(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// ローマ字としても読める単位 (min・sec・mol) の後ろに、以上・以下・以内 などが続く形 (5min|ijou)。
    /// 数字のすぐ後ろの日本語 (みにじょう) としては読めないときだけ、その単位の文字数。
    /// </summary>
    private int LongUnitBeforeSuffix(UnitRun run)
    {
        foreach (var length in CompositionText.UnitLengths(run.Text))
        {
            if (length < 3 || FollowAfterLongUnit(run, length, honorific: false) is not { StartsWithSuffixWord: true, Unknown: false } rest) continue;
            // 5min以下 と 5mini + 角煮・カメラ: 以下 の後ろは、終わりか助詞だけ
            if (ReadLetters(run.Text[length..], run.Final, run.LongVowel).Kana is ['い', 'か', var next, ..] && !UnitWordLists.ParticleHeads.Contains(next)) continue;
            if (FollowAfterNumber(run) is var plain && (plain.Unknown || plain.Cost - rest.Cost >= 0.9)) return length;
        }
        return 0;
    }

    /// <summary>一覧の単位 (listed 文字) より短く区切ったほうが、後ろの読みが自然なら、その文字数 (4K|も、500mA|は)。</summary>
    private int ShorterUnitLength(UnitRun run, int listed)
    {
        var text = run.Text;
        var letter = run.Letter;
        // 30cm|お|もちかえり・10km|お|さんぽ。4K・24p のように 1 文字の単位が多い組では、も・と + 名詞 (4K|も|えいが・60p|と|どうが) を先にする
        var honorific = letter != 'w' && !(run.Typical && (run.Upper || letter == 'p'));
        var best = listed;
        var bestRest = FollowAfterLongUnit(run, listed, honorific);
        // 大文字・小文字がそのとおりの、短い単位 (kWh|a と kW|ha)。5000mAh・10kWh と打ったものは、後ろが読めなくなるときだけ短くする
        var written = text.StartsWith("mAh", StringComparison.Ordinal) || text.StartsWith("kWh", StringComparison.Ordinal);
        foreach (var length in CompositionText.UnitLengths(text))
        {
            if (length >= listed || !CompositionText.IsExactUnit(text[..length])) continue;
            var rest = FollowAfterLongUnit(run, length, honorific);
            if (!rest.Broken && rest.Cost + (written ? 0.6 : 0.05) < bestRest.Cost) (best, bestRest) = (length, rest);
        }
        if (!IsOneLetterUnit(text[0]) || !(listed == 2 || run.Typical && listed == 3 && letter is 'd' or 'p')) return best;

        var shortest = FollowAfterLetter(run);
        // 読めない英字が残る綴り (4k|gopro・4k|gem) は、単位の後ろが決まった語でなければ今のまま
        if (shortest.Broken && !shortest.StartsWithSuffixWord) return best;
        // 英単語を根拠に短くするのは、今の区切りが日本語として読めないとき (4k|monitor。5mm|あけよう は今のまま)
        if (shortest.English && !bestRest.Unknown && bestRest.Cost < shortest.Cost + 1) return best;
        return shortest.Cost + AdvantageOfLongUnit(run, shortest, bestRest) < bestRest.Cost ? 1 : best;
    }

    /// <summary>
    /// 1 文字の単位にするのに要る、自然さの差。km・kg・gb・pt・cm は 1 文字の単位よりずっと多いので、はっきり自然なときだけ変える。
    /// 1 文字の単位と組になる数字でも、4・8 の km・kg と 24・30・60 の pt は、よくある重さ・距離・文字の大きさなので、少しだけ寄せる。
    /// </summary>
    private double AdvantageOfLongUnit(UnitRun run, UnitFollow shortest, UnitFollow longer)
    {
        var letter = run.Letter;
        var margin = run.Typical
            ? run.Upper || letter == 'd' || letter == 'p' && run.Number is { Length: > 2 } and not "120" ? -0.05 : letter == 'g' ? 0.05 : 0.35
            : letter switch
            {
                // 65W|は|この…: Wh + あこの は日本語にならない
                'w' when ReadLetters(run.Text[1..], run.Final, run.LongVowel).Kana is ['は', ..] topic && UnitWordLists.AfterTopicMarker.Any(w => topic.AsSpan(1).StartsWith(w)) => -3,
                // 100Mmade・100Msika: 大文字の Mm・Ms は、mm・ms ではない
                'm' when run.Upper && run.Text[1] is 's' or 'm' => -0.05,
                'k' when run.Upper && run.Number is "2" or "6" or "12" or "16" => 0.3,
                'k' or 'p' or 'c' => 0.6,
                'g' when !run.Upper => 0.45,
                _ => 0.05,
            };
        // 今の区切りの後ろが知らない語 (3mm|うすがた) なら、短い区切りがはっきり自然なとき (100m|さがす) だけ変える。知っている短い語の寄せ集め (むす + がた) には変えない
        if (longer.FirstUnknown && !longer.Broken && !shortest.StartsWithSuffixWord && !run.RarelyLongUnit) margin = Math.Max(margin, shortest.FirstIsSuffix ? 0.3 : 1.05);
        return margin;
    }

    /// <summary>一覧の単位が無いとき: 単位の字が後ろの字とつながって読める形 (500|ぎじょう、500|っが、4|くぉ) で、1 文字の単位 + 日本語 と読むほうが自然か。</summary>
    private bool IsLoneUnit(UnitRun run)
    {
        var (letter, next) = (run.Letter, run.Text[1]);
        var vowel = IsVowelLetter(next);
        var same = !vowel && char.ToLowerInvariant(next) == letter || letter == 't' && !run.Upper && run.Text.StartsWith("tch", StringComparison.Ordinal);
        // y・h・w と、小書き文字の綴り (lka = ゕ・xno = んお・tsi = つぃ) になる組。大文字の A・N の後ろの子音も
        var digraph = next is 'y' or 'h' or 'w' && (letter != 'c' || run.Upper) || letter is 'l' or 'x' && next is 'k' or 't' || letter == 'x' && next == 'n' ||
            letter == 't' && next == 's' && run.Text is [_, _, 'a' or 'i' or 'y' or 'h', ..] || run.Upper && letter is 'n' or 'a' && !vowel;
        // つながらない字 (4K|no・100m|tobu) は、分けなくても単位だけが英字で残る
        if (!vowel && !same && !digraph) return false;
        var follow = FollowAfterLetter(run);
        return run.Upper ? IsLoneCapitalUnit(run, follow, vowel, same) : IsLoneLowerUnit(run, follow, vowel, digraph);
    }

    /// <summary>大文字の 1 文字 (5G|antena・65W|ijou・4K|kara)。大文字で始まる英単語・名前でなければ単位。</summary>
    private bool IsLoneCapitalUnit(UnitRun run, UnitFollow follow, bool vowel, bool same)
    {
        var (text, letter, next) = (run.Text, run.Letter, run.Text[1]);
        // 大文字の後ろの同じ子音 (4Kkara) は っ ではない。L|kan・L|to も ゕ・っ ではない
        if (same || letter == 'l' && next is 'k' or 't' && !follow.Broken) return true;
        var listed = ListedWordCost(text);
        // 一覧の英単語だけか、英単語 + 助詞 (1Take・5Pin|が) は英語。3D|いめーじ・4K|あにめ のような決まった数字の組なら、長い語は日本語
        if (listed <= 1.55 && !follow.StartsWithSuffixWord && !(run.Typical && (run.LongVowel || follow.FirstLength >= 3))) return false;
        // 英単語 + 知っている日本語の語 (5Page|かった・3Stage|つくる) も英語。単位の後ろが 1 語で読める形 (5G|あんてな) と、よく続く語は日本語
        if (IsListedWordThenJapanese(text, follow)) return false;
        // 子音 + 母音 + n の 3 文字 (1Van|を・3Gen) は名前とみる。n を 2 回打てば 2M|えん
        if (vowel && !follow.StartsWithSuffixWord && text is [_, _, 'n', ..] && (text.Length == 3 || text[3] is not ('n' or 'y') && !IsVowelLetter(text[3]) && AfterEnglish(LowerLetters(text[3..])).Cost <= 0.55)) return false;
        // 一覧の英単語から始まらなければ単位。ただし、後ろが読めないとき (2Pac) は一覧の英単語 (4K|usb・5G|encoder) が続くときだけ。
        // 小文字で打てば数えることばや語になる名前 (8Tama・4Chan) は、後ろが決まった語でなければ英字のまま。65Wo は 65を ではない
        if (listed >= NotListed && "kgmpwvldthscfba".Contains(letter) &&
            (!follow.Broken && follow.Length > 0 && (letter == 'w' && next == 'o' || !ReadsAsNumberedWord(text.ToLowerInvariant(), run.Final)) || ListedWordCost(text[1..]) < NotListed)) return true;
        // 大文字で始まる一覧の英単語 (3Kinds・10Mare) と、単位 + 日本語 の、自然なほう
        if (!follow.Natural || !follow.FirstIsSuffix && follow.FirstLength < (run.Typical ? 2 : 3)) return false;
        if (vowel && (follow.OnlyPrefix && !run.LongVowel && follow.Length < 4 || !run.Typical && !follow.FirstIsSuffix && listed < NotListed)) return false;
        return listed + (run.Typical ? 0.15 : 0) > follow.Cost + 0.05;
    }

    /// <summary>
    /// 大文字で始まる綴り text を、単位 + 日本語 (follow は、その日本語の点数) でなく、英単語 + 日本語 (5Page|かった) と読むか。
    /// 単位の後ろが 1 語で読める形 (5G|あんてな) と、よく続く語は日本語。これから を corekara と打つ人はまれなので、ca・cu・co で始まれば 1 語でも英単語 (5Score|から)。
    /// </summary>
    private bool IsListedWordThenJapanese(string text, UnitFollow follow) =>
        !follow.StartsWithSuffixWord && (follow.Cost > 1.4 || text is [_, 'c', 'a' or 'u' or 'o', ..]) && StartsWithListedWordThenJapanese(text);

    /// <summary>大文字で始まる綴りが、一覧の英単語 (4 文字以上) + 知っている日本語の語 (Page|かった) か。60P|ろくが の Pro|くが は違う。3 文字の語は、5S|はたかい の sha のように日本語の途中によく現れるので見ない。</summary>
    private bool StartsWithListedWordThenJapanese(string text)
    {
        var word = text[..1] + LowerLetters(text[1..]);
        for (var length = Math.Min(word.Length - 1, 20); length >= 4; length--)
        {
            // khaki は、4K|は|きれい がふだんの文なので見ない
            if (word[..length].ToLowerInvariant() is var listed && (listed == "khaki" || !IsBundledEnglishWord(listed))) continue;
            var (kana, broken, _) = ReadLetters(word[length..], final: true, longVowel: false);
            if (broken || kana.Length < 2) continue;
            // 5Score|ください・5Score|め|だよ は、よく使う語の一覧に無い続き。3Store|に|する は、助詞 + 語
            if (UnitWordLists.AfterName.Any(w => kana.StartsWith(w, StringComparison.Ordinal))) return true;
            if (FollowOf(kana, true, NoWords, NoWords) is { Unknown: false, OnlyPrefix: false } || FollowOf(kana, true, UnitWordLists.SuffixesAfterEveryUnit, NoWords) is { FirstIsSuffix: true, Unknown: false }) return true;
        }
        return false;
    }

    /// <summary>
    /// 小文字の 1 文字 (500g|ijou・10t|torakku・4k|wo)。数字のすぐ後ろの日本語 (3|びょうご・10|たりない・2|きょり) として読めるなら、日本語のまま。
    /// 一覧に無いだけの日本語 (3|ふぉんと) もあるので、ローマ字としてつながる形は、単位の後ろが決まった語か長い語のときだけ単位にする。
    /// </summary>
    private bool IsLoneLowerUnit(UnitRun run, UnitFollow follow, bool vowel, bool digraph)
    {
        var letter = run.Letter;
        var (kana, broken, growing) = ReadLetters(run.Text, run.Final, run.LongVowel);
        if (broken && !follow.Natural) return false;
        // かな 1 音 + ー (3|ふぇーず・24|ほーる・3|ゔぁーじょん) は、カタカナ語の頭。続き (ず・る) を見て決め直せないので、日本語のままにする
        if (run.LongVowel && IsLongSound(kana)) return false;
        if (kana.StartsWith('っ') && letter is 'k' or 's' or 't' or 'p' && IsSokuonCounter(kana[1..], run, follow, growing)) return false;
        // 5|ぎが|いける: カタカナの単位で始まる読みは、後ろが何でも日本語。8|きゅう|が・24|ぴん|が: 2 文字以上の数えることば + 助詞 も
        if (UnitWordLists.SpelledUnits.Any(w => kana.StartsWith(w, StringComparison.Ordinal)) ||
            UnitWordLists.Counters.Any(c => c.Length >= 2 && kana.Length > c.Length && kana.StartsWith(c, StringComparison.Ordinal) && NounEndings.Any(w => kana.AsSpan(c.Length).StartsWith(w)))) return false;
        if (!broken && IsUnitFirstWord(run)) return true;
        if (!follow.Natural || !follow.FirstIsSuffix && follow.FirstLength < 2) return false;
        // 英単語を根拠に分けるのは、読めない英字が残るときだけ (8|かさなって を 8k|asana|って、3|ふぉんと を 3f|onto にしない)
        if (follow.English && !broken) return false;
        var plain = FollowAfterNumber(run);
        if (vowel && follow.OnlyPrefix && follow.Cost >= 1) return run.LongVowel && plain.Unknown;
        // 数えることば + よく続く語 (2|ほ|くれた・3|ぎょう|いらない) は、決まった数字でなければ日本語。2 文字以上の数えることば (5|ぎが|いじょう) は、どの数字でも
        if (UnitWordLists.Counters.Any(c => (!run.Typical || c.Length >= 2) && kana.Length > c.Length + 1 && kana.StartsWith(c, StringComparison.Ordinal) && UnitWordLists.AfterCounter.Any(w => w.Length >= 2 && kana.AsSpan(c.Length).StartsWith(w)))) return false;
        // 10|してみた・5|しらない は、10s|いて…・5s|いらない より日本語
        if (letter == 's' && kana is ['し', 'て' or 'た' or 'ま' or 'な' or 'よ' or 'ら' or 'り' or 'る' or 'ろ', ..]) return false;
        var moreNatural = follow.Cost + 0.05 < plain.Cost;
        // 決まった語 (500g|おおい・24h|えいぎょう) は、数えることば + 短い語 (500|ご|おい) より先
        if (follow.FirstIsSuffix && follow.FirstLength >= 3 && (run.Typical || !plain.StartsWithWord || plain.FirstLength < 3) && moreNatural) return true;
        // 2 文字以上の助詞から始まれば日本語 (3|だけ|だと、5|だけ|じゃ|だめ)
        if (NounEndings.Any(w => w.Length >= 2 && kana.StartsWith(w, StringComparison.Ordinal))) return false;
        if (ReadsAsCounted(kana, growing)) return false;
        if (!follow.FirstIsSuffix)
        {
            // 数えることばから始まる (3|びょう|ふ と 3b|ようふ)、助詞 1 文字 + 知らない語 (131|で|ふぐあい)
            if (!run.Typical && UnitWordLists.Counters.Any(c => kana.Length > c.Length && kana.StartsWith(c, StringComparison.Ordinal)) || kana.Length > 2 && "でがはもとへ".Contains(kana[0])) return false;
        }
        // 小さいかなで始まる読み (2|ぃれる) と、み + ゃ・ょ (100|みょこ) は、日本語の語にならない
        var joined = (vowel || digraph && !run.Text.StartsWith("my", StringComparison.Ordinal)) && !broken && !"っぁぃぅぇぉゃゅょゕゖ".Contains(kana[0]);
        if (run.Typical && moreNatural && !(joined && !follow.FirstIsSuffix && follow.FirstLength < (letter == 'g' ? 4 : 3))) return true;
        if (!(joined && !follow.FirstIsSuffix && follow.FirstLength < 4) && (plain.FirstUnknown || plain.Cost - follow.Cost >= 1.5)) return true;
        // よく使う語 (2|きょり・3|きょだい) は日本語のまま
        if (plain.StartsWithWord || growing && plain.OnlyPrefix) return false;
        return follow.FirstIsSuffix && !(vowel && follow.FirstLength < 2) && moreNatural;
    }

    /// <summary>かな 1 音 + ー (ふぇー・ほー・くぉー) か。小さいかな・を・ぢ・づ で始まる音 (10lo- = 10ぉー、4wo- = 4をー) は、カタカナ語の頭にならないので除く。</summary>
    private static bool IsLongSound(string kana) =>
        kana.Length > 1 && !"っぁぃぅぇぉゃゅょゕゖをぢづ".Contains(kana[0]) && kana.AsSpan(1).TrimStart("ぁぃぅぇぉゃゅょ") is "ー";

    /// <summary><see cref="UnitWordLists.UnitFirstWords"/> の語が続くか (500g|以上・100m|歩いた・500g|入り)。</summary>
    private bool IsUnitFirstWord(UnitRun run)
    {
        var reading = _romaji.AnalyzeFragmentForKana(LowerLetters(run.Text[1..])).Kana;
        bool Matches(UnitWordLists.UnitFirstWord w) =>
            reading.StartsWith(w.Word, StringComparison.Ordinal) && w.Units.Contains(run.Letter) &&
            // s|ijou は、し を shi と打つ人の 5s以上 (si と打つ人は sizyou)
            !(run.Letter == 's' && w.Word == "いじょう" && run.Text[2] != 'j') &&
            (reading.Length == w.Word.Length ? !w.MustContinue : w.Next.Length == 0 ? !w.NotNext.Contains(reading[w.Word.Length]) : w.Next.Contains(reading[w.Word.Length]));
        return UnitWordLists.UnitFirstWords.Any(Matches) || run.Typical && Matches(UnitWordLists.OpenAllDay);
    }

    /// <summary>1個・8歳・10分: 1・6・8・0 で終わる数の後ろの っ + 数えることば。3日 (みっか)・3つ (みっつ) も。kana は っ の後ろ。</summary>
    private static bool IsSokuonCounter(string kana, UnitRun run, UnitFollow follow, bool growing)
    {
        if (kana.Length == 0) return true;
        if (run.Number is "3" or "4" or "6" or "8" && (kana is "つめ" || kana[0] == 'つ' && (kana.Length == 1 || IsNounEnding(kana[1..])) || !run.Typical && (kana == "か" || kana.StartsWith("かめ", StringComparison.Ordinal)))) return true;
        if (run.Number is not [.., '1' or '6' or '8' or '0']) return false;
        // 8Kの解像度 (8kkaizoudo) のように、数えることばより長い語なら単位
        bool IsLongerWord(string counter) => run.Typical && !follow.FirstIsSuffix && !follow.OnlyPrefix && follow.Natural && follow.FirstLength >= counter.Length + 2 && !IsNounEnding(kana[counter.Length..]);
        if (UnitWordLists.SokuonCounters.Any(c => kana.StartsWith(c, StringComparison.Ordinal) && !IsLongerWord(c))) return true;
        // 数えることばの打ちかけ (1っk・1っし) は、続きを待つ
        return growing && UnitWordLists.SokuonCounters.Any(c => c.StartsWith(kana, StringComparison.Ordinal));
    }

    /// <summary>数字のすぐ後ろの読みが、数えることばか助詞から始まる日本語か (3|びょう|ご、3|こ|おくった、5|まで)。打っている途中なら、数えることばの頭でもよい。</summary>
    private bool ReadsAsCounted(string kana, bool growing)
    {
        if (growing && UnitWordLists.Counters.Any(c => c.StartsWith(kana, StringComparison.Ordinal))) return true;
        if (ReadsAsParticles(kana, growing, first: true)) return true;
        foreach (var counter in UnitWordLists.Counters)
        {
            if (!kana.StartsWith(counter, StringComparison.Ordinal)) continue;
            var rest = kana[counter.Length..];
            if (rest.Length == 0 || UnitWordLists.AfterCounter.Any(w => rest.StartsWith(w, StringComparison.Ordinal)) || NounEndings.Any(w => rest.StartsWith(w, StringComparison.Ordinal))) return true;
            if (rest.Length >= 2 && FollowOf(rest, !growing, NoWords, NoWords).StartsWithWord) return true;
            if (growing && FollowOf(rest, false, NoWords, NoWords).OnlyPrefix) return true;
        }
        return false;
    }

    /// <summary>助詞 (2 つまで) の後ろが、終わりか、2 文字以上の語か (ps5|を|かいたい、1.4|だ|と|でない)。</summary>
    private bool ReadsAsParticles(string kana, bool growing, bool first)
    {
        if (kana.Length == 0) return false;
        // を は助詞だけなので、後ろを見ない
        if (first && kana[0] == 'を') return kana is not [_, 'ー', ..];
        foreach (var particle in NounEndings)
        {
            if (!kana.StartsWith(particle, StringComparison.Ordinal)) continue;
            var rest = kana[particle.Length..];
            if (rest.Length == 0) return true;
            if (rest.Length >= 2 && FollowOf(rest, !growing, NoWords, NoWords) is var follow && (follow.StartsWithWord || growing && follow.OnlyPrefix || !first && !follow.Unknown)) return true;
            if (first && ReadsAsParticles(rest, growing, first: false)) return true;
        }
        return false;
    }

    /// <summary>数字の後ろの英字が、数えることばか、よく使う語か (8tama = 8玉・4chan = 4ちゃん)。</summary>
    private bool ReadsAsNumberedWord(string lower, bool final)
    {
        var (kana, broken, growing) = ReadLetters(lower, final, longVowel: false);
        if (kana.Length == 0 || broken) return false;
        return ReadsAsCounted(kana, growing) || FollowOf(kana, !growing, NoWords, NoWords) is { FirstUnknown: false, OnlyPrefix: false } plain && (plain.FirstLength >= 2 || kana.Length <= 2);
    }

    // ---- 後ろの読みの点数 ----

    private RomajiTypoCorrector? _unitScorer;

    private UnitFollow FollowOf(string kana, bool complete, HashSet<string> suffixes, HashSet<string> stems, bool honorific = false) =>
        (_unitScorer ??= RomajiTypoCorrector.Load(_romaji)).ScoreAfterUnit(kana, complete, suffixes, stems, honorific);

    /// <summary>1 文字の単位 unit (小文字) の後ろの読み kana の点数。</summary>
    private UnitFollow FollowOf(string kana, bool complete, char unit) => FollowOf(kana, complete, UnitWordLists.SuffixesAfterLetter.GetValueOrDefault(unit, UnitWordLists.SuffixesAfterEveryUnit), UnitWordLists.StemsAfterLetter.GetValueOrDefault(unit, NoWords));

    /// <summary>並びの先頭の 1 文字を単位とみたときの、後ろの点数。</summary>
    private UnitFollow FollowAfterLetter(UnitRun run) =>
        Follow(run.Text[1..], run, UnitWordLists.SuffixesAfterLetter.GetValueOrDefault(run.Letter, UnitWordLists.SuffixesAfterEveryUnit), UnitWordLists.StemsAfterLetter.GetValueOrDefault(run.Letter, NoWords));

    /// <summary>先頭の length 文字を単位とみたときの、後ろの点数。</summary>
    private UnitFollow FollowAfterLongUnit(UnitRun run, int length, bool honorific)
    {
        var kind = UnitWordLists.KindOf(run.Text[..length]);
        return Follow(run.Text[length..], run, UnitWordLists.SuffixesAfterLongUnit[kind], kind == LongUnitKind.Time ? NoWords : UnitWordLists.StemsAfterLongUnit, honorific);
    }

    /// <summary>単位が無い (数字のすぐ後ろから日本語) とみたときの点数。</summary>
    private UnitFollow FollowAfterNumber(UnitRun run) => Follow(run.Text, run, NoWords, NoWords);

    /// <summary>打った英字 rest を読んで、点数を付ける。同梱の一覧の 4 文字以上の英単語から始まるなら、英単語 1 つ + 残り とも比べる。</summary>
    private UnitFollow Follow(string rest, UnitRun run, HashSet<string> suffixes, HashSet<string> stems, bool honorific = false, bool english = true)
    {
        if (rest.Length == 0) return UnitFollow.Nothing;
        // 大文字の語が続く
        if (!char.IsAsciiLetterLower(rest[0])) return new(9, 0, false, true);
        var (kana, broken, growing) = ReadLetters(rest, run.Final, run.LongVowel);
        var follow = FollowOf(kana, !broken && !growing, suffixes, stems, honorific);
        if (broken) follow = follow with { Cost = follow.Cost + 1.5, Unknown = true, Broken = true };
        // 長音の手前で終わる語は、まだ続く (おー|ぷん)
        if (run.LongVowel && !follow.OnlyPrefix && follow.FirstLength >= kana.Length) follow = follow with { OnlyPrefix = true, Cost = Math.Max(follow.Cost, 1) };
        if (!english) return follow;
        var letters = LowerLetters(rest);
        for (var length = Math.Min(letters.Length, 20); length >= 4; length--)
        {
            if (!IsBundledEnglishWord(letters[..length])) continue;
            var after = AfterEnglish(letters[length..]);
            if (1 + after.Cost < follow.Cost) follow = new(1 + after.Cost, length, false, after.Unknown, English: true, Length: length + after.Length);
        }
        return follow;
    }

    /// <summary>英単語のすぐ後ろの英字の点数。助詞などでなければ 1 足す。子音だけなら打ちかけ。</summary>
    private UnitFollow AfterEnglish(string letters)
    {
        if (letters.Length == 0) return UnitFollow.Nothing;
        if (!letters.Any(IsVowelLetter)) return UnitFollow.Nothing with { Cost = 0.1 };
        var follow = Follow(letters, new(letters, "", Final: true, LongVowel: false), UnitWordLists.SuffixesAfterEveryUnit, NoWords, english: false);
        return follow.FirstIsSuffix ? follow : follow with { Cost = follow.Cost + 1 };
    }

    private const double NotListed = 9;

    /// <summary>大文字から始まる綴りを、一覧の英単語 (3 文字以上) + 残り とみたときの不自然さ (1Take|に)。始まらなければ <see cref="NotListed"/>。</summary>
    private double ListedWordCost(string text)
    {
        var word = text[..1] + LowerLetters(text[1..]);
        var best = NotListed;
        for (var length = Math.Min(word.Length, 20); length >= 3; length--)
        {
            if (IsBundledEnglishWord(word[..length].ToLowerInvariant())) best = Math.Min(best, 1 + AfterEnglish(word[length..]).Cost);
        }
        return best;
    }

    /// <summary>
    /// 英字の並び (大文字の手前まで) の読み。Broken は、読めない英字が残るか。Growing は、まだ続きを打つかもしれないか。
    /// 確定のときの最後の n は ん。
    /// </summary>
    private (string Kana, bool Broken, bool Growing) ReadLetters(string letters, bool final, bool longVowel)
    {
        var lower = LowerLetters(letters);
        var complete = final || lower.Length < letters.Length;
        var analysis = _romaji.AnalyzeFragmentForKana(lower);
        if (!analysis.IsValid) return (analysis.Kana, true, false);
        if (complete && analysis.Partial is "n" or "nn") return (analysis.Kana + "ん", false, false);
        if (complete && analysis.Partial.Length > 0) return (analysis.Kana, true, false);
        return longVowel && lower.Length == letters.Length ? (analysis.Kana + "ー", false, true) : (analysis.Kana, false, !complete);
    }

    /// <summary>先頭から続く小文字の英字。</summary>
    private static string LowerLetters(string text)
    {
        var end = 0;
        while (end < text.Length && char.IsAsciiLetterLower(text[end])) end++;
        return text[..end];
    }

    private static bool IsVowelLetter(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';

    // ---- 1 文字の単位の後ろの、英語と日本語の区切り (FindSpans から使う) ----

    /// <summary>位置 k から、一覧の 4 文字以上の英単語が始まるか (5G|sport・4K|stream)。</summary>
    private bool StartsBundledWord(IReadOnlyList<CompositionUnit> units, int k)
    {
        var letters = "";
        for (; k < units.Count && letters.Length < 16 && units[k].Raw.Length > 0 && units[k].Raw.All(char.IsAsciiLetterLower); k++)
        {
            letters += units[k].Raw;
            if (letters.Length >= 4 && IsBundledEnglishWord(letters)) return true;
        }
        return false;
    }

    /// <summary>単位 k から、英字の並びが終わるまでの読み (12 文字を超えたら止める)。大文字・読めない英字の手前まで。unreadable は、読めない英字の位置 (無ければ -1)。</summary>
    private static string KanaRun(IReadOnlyList<CompositionUnit> units, int k, string pending, out int unreadable)
    {
        var kana = "";
        unreadable = -1;
        for (; k < units.Count && units[k].Raw is [var first, ..] && char.IsAsciiLetter(first); k++)
        {
            if (char.IsAsciiLetterUpper(first) || kana.Length > 12) return kana;
            if (units[k].Kana == units[k].Raw)
            {
                if (!IsLaughter(units, k)) unreadable = k;
                return kana;
            }
            kana += units[k].Kana;
        }
        if (k < units.Count || pending.Length == 0) return kana;
        if (pending is "n" or "nn") return kana + "ん";
        unreadable = k;
        return kana;
    }

    /// <summary>
    /// 1 文字の単位のすぐ後ろ (位置 from) からを、[from, wordEnd) の英単語 + 残り とみるより、日本語とみるほうが自然か (4K|からて・5G|でも)。
    /// capital は、大文字の単位か。小文字の単位の後ろは、よく使う日本語の語と同じ読みなら日本語にする (4k|まけ)。日本語由来の英単語 (anime・karate) は、大文字の単位でも。
    /// </summary>
    private bool ReadsAsJapaneseAfterUnit(IReadOnlyList<CompositionUnit> units, int from, int wordEnd, string pending, bool capital = true, bool fromJapanese = true)
    {
        var rest = KanaRun(units, from, pending, out var unreadable);
        // 読めない英字が、英単語の中にある (ma|pp|i|n|g) なら英単語
        if (rest.Length == 0 || unreadable >= 0 && (unreadable < wordEnd || wordEnd >= units.Count)) return false;
        // star|re のように、語の終わりの字が、次の子音と合わせて っ に読まれた形。っれ・っは などは日本語にほとんど無い
        if (units[wordEnd - 1] is { Kana: "っ", Raw: "r" or "l" or "h" or "w" or "y" or "m" or "f" or "v" }) return false;
        // っで も同じ (3D|cad|で の か|っ|で)。べっど などは っど
        if (EndsInDBeforeParticle(units, wordEnd)) return false;
        // 長音が続くなら、日本語の語の途中 (pure|ー|ya|ー)
        if (wordEnd < units.Count && units[wordEnd].Kana == "ー") return true;
        var wordKana = Kana(units, from, wordEnd) + (wordEnd >= units.Count && pending is "n" or "nn" ? "ん" : "");
        var after = wordEnd >= units.Count ? "" : KanaRun(units, wordEnd, pending, out _);
        var follow = after.Length == 0 ? UnitFollow.Nothing with { FirstIsSuffix = true } : FollowOf(after, true, UnitWordLists.SuffixesAfterEveryUnit, NoWords);
        // 知っている日本語の語が、英単語の終わりをまたぐ (5G|しんがた の shin|がた) なら日本語
        if (after.Length > 0 && after[0] != 'を' && _romaji.Analyze(Raw(units, from, wordEnd).ToLowerInvariant()).IsValid &&
            FollowOf(rest, false, NoWords, NoWords) is { FirstUnknown: false, OnlyPrefix: false } whole && whole.FirstLength > wordKana.Length) return true;
        // 助詞 1 文字の後ろが短い語幹 (4K|game|を|みて) や打ちかけでも、助詞とみる。続きを打つたびに game と がめ が入れ替わらないように、比べるのは助詞まで
        // ただし、全体が日本語としてすらすら読めるなら日本語 (5G|の|めもり を gnome|もり にしない)
        if (after.Length > 0 && !follow.FirstIsSuffix && "をがはもにでとへの".Contains(after[0]) &&
            (after[0] == 'を' || FollowOf(rest, false, char.ToLowerInvariant(units[from - 1].Raw[0])) is not { Unknown: false, Cost: <= 2 })) follow = follow with { FirstIsSuffix = true, FirstLength = 1 };
        if (follow.FirstIsSuffix && after.Length > follow.FirstLength)
        {
            unreadable = -1;
            after = after[..follow.FirstLength];
            follow = FollowOf(after, true, UnitWordLists.SuffixesAfterEveryUnit, NoWords);
        }
        var word = (Raw(units, from, wordEnd) + (wordEnd >= units.Count ? pending : "")).ToLowerInvariant();
        var romaji = _romaji.Analyze(word) is { IsValid: true, Partial: "" or "n" };
        // 英単語の後ろが助詞などでないとき (movie|さつえい・logo|さくせい) は、ローマ字として読めない綴りか、っ で終わる読み (sound|でき) だけ英単語。safari|らりー・wake|ます は日本語
        if (!follow.FirstIsSuffix && (romaji && units[wordEnd - 1].Kana != "っ" || !follow.Natural || follow.OnlyPrefix || after.Length == 1 || StartsWithAuxiliary(after))) return true;
        // n で終わる 3 文字の語 (bin・pan) も、日本語の語 (瓶・パン) と同じ読みなら日本語。run (るん)・tie は英語
        if (romaji && (!capital || fromJapanese && IsJapaneseOriginWord(word) || word is [_, _, 'n']) && Array.BinarySearch(JapaneseReadings.Value, wordKana, StringComparer.Ordinal) >= 0) return true;
        var japanese = FollowOf(follow.FirstIsSuffix && after.Length > 0 ? wordKana + after : rest, false, char.ToLowerInvariant(units[from - 1].Raw[0]));
        return !japanese.Unknown && !japanese.OnlyPrefix && japanese.Cost + (unreadable >= 0 ? 0.5 : 0) + 0.05 < 1 + follow.Cost;
    }

    /// <summary>英単語の最後の d が、で・だ の d と合わせて っ に読まれた形 (cad|de = か|っ|で、cad|datta) か。wordEnd は英単語の終わり。</summary>
    private static bool EndsInDBeforeParticle(IReadOnlyList<CompositionUnit> units, int wordEnd) =>
        wordEnd < units.Count && units[wordEnd - 1] is { Kana: "っ", Raw: "d" } && units[wordEnd].Raw is "de" or "da";

    /// <summary>動詞の語尾 (ます・た・て) か。英単語の後ろには来ない。</summary>
    private static bool StartsWithAuxiliary(string kana) => kana.StartsWith("ます", StringComparison.Ordinal) || kana.StartsWith("ました", StringComparison.Ordinal) || kana[0] is 'た' or 'て' && kana.Length < 3;

    /// <summary>
    /// 1 文字の単位のすぐ後ろの区間 [i, j) が、一覧の 4 文字以上 (大文字の単位の後ろは 3 文字以上) の英単語なら、英語か日本語かを読みで決める。一覧の語でなければ null。
    /// スペルチェッカーの答えや、前後の語の点数では決めない (4K|monitor の後ろの を で日本語に傾いていた)。
    /// </summary>
    private bool? IsWordAfterOneLetterUnit(IReadOnlyList<CompositionUnit> units, SpanTable table, int i, int j, string pending)
    {
        var word = (table.Raw(i, j) + (j == units.Count ? pending : "")).ToLowerInvariant();
        // 利用者が英字・かなと覚えさせた語が先
        if (word.Length >= 4 && Memory?.Get(word) is { } learned) return learned;
        var capital = units[i - 1].Typed is not null;
        // 10s|matte (待って) は、日本語のほうが多い
        if (word.Length < (capital || EndsInDBeforeParticle(units, j) ? 3 : 4) || !capital && word == "matte" || !word.All(char.IsAsciiLetterLower) || !IsBundledEnglishWord(word) && !(EndsInDBeforeParticle(units, j) && BuiltInWordChecker.Shared.IsWord(word))) return null;
        return !ReadsAsJapaneseAfterUnit(units, i, j, pending, capital);
    }

    /// <summary>1 文字の単位 (end の手前まで) から始まる綴り [i, j) (p|ro・g|no|me・w|ha) を、英単語でなく 単位 + 日本語 と読むか。</summary>
    private bool JoinsOneLetterUnit(IReadOnlyList<CompositionUnit> units, SpanTable table, int j, int end, string pending, string tail, string word)
    {
        if (table.HasUnreadable(end, j) || tail.Length > 0 && _romaji.AnalyzeFragment(tail.ToLowerInvariant()) is not { IsValid: true, Partial: "" or "n" }) return false;
        if (word.Length > 3 && Memory?.Get(word) is true) return false;
        if (IsBundledEnglishWord(word)) return !(j > end && units[end].Kana is "ぁ" or "ぃ" or "ぅ" or "ぇ" or "ぉ") && ReadsAsJapaneseAfterUnit(units, end, j, pending, fromJapanese: false);
        // 数字のすぐ前の英字 (4|kgame|2) は、日本語として読める (100|vから|200v) ときだけ日本語
        return !(j < units.Count && IsDigit(units[j])) || j > end && FollowOf(Kana(units, end, j), true, char.ToLowerInvariant(units[end - 1].Raw[0])) is { Unknown: false, OnlyPrefix: false, Cost: <= 2.5 };
    }

    /// <summary>
    /// 大文字の 1 文字の単位の後ろ [end, stop) を分けると、名前がばらばらになるか: ローマ数字 (A7S|iii) と、
    /// 一覧にも (5 文字以上なら) スペルチェッカーにも無い英字のかけらが残る形 (4K|mini|LED の mini でないもの)。
    /// </summary>
    private bool LeavesNameFragment(IReadOnlyList<CompositionUnit> units, string pending, List<CompositionSegment> segments, int end, int stop)
    {
        if (Raw(units, end, stop) + (stop == units.Count ? pending : "") is "ii" or "iii" or "iv" or "vi" or "vii" or "viii" or "ix") return true;
        foreach (var (segment, first, last, _) in WithUnits(units, pending, segments))
        {
            if (segment.IsEnglish && first >= end && last <= stop && segment.Raw.All(char.IsAsciiLetterLower) && !IsBundledEnglishWord(segment.Raw) && !(segment.Raw.Length >= 5 && IsKnownEnglishWord(segment.Raw)) &&
                !(EndsInDBeforeParticle(units, last) && BuiltInWordChecker.Shared.IsWord(segment.Raw))) return true;
        }
        return false;
    }

    /// <summary>大文字の 1 文字の単位 (start) から始まる綴り [start, j) が、大文字で始まる英単語 (10|Stone|の・4|K|game) か。違えば 単位 + 日本語 (5|G|たいおう)。</summary>
    private bool IsCapitalWordAfterNumber(IReadOnlyList<CompositionUnit> units, int start, int j, string tail)
    {
        var pending = j == units.Count ? tail : "";
        var whole = (Raw(units, start, j) + tail).ToLowerInvariant();
        var part = whole[Raw(units, start, start + 1).Length..];
        if (whole.Length > 2 && IsBundledEnglishWord(whole) && IsListedWordThenJapanese(Raw(units, start, units.Count) + pending, FollowOf(KanaRun(units, start + 1, pending, out _), true, char.ToLowerInvariant(units[start].Raw[0])))) return true;
        if (whole.Length > 2 && IsBundledEnglishWord(whole)) return !ReadsAsJapaneseAfterUnit(units, start + 1, j, pending, fromJapanese: false);
        if (part.Length > 3 && Memory?.Get(part) is true) return true;
        // スペルチェッカーだけが知っている 5 文字以上の語 (3|Storehouse) も、日本語としてはっきり自然でなければ英語
        if (whole.Length > 4 && IsKnownEnglishWord(whole) && FollowOf(KanaRun(units, start + 1, pending, out _), true, char.ToLowerInvariant(units[start].Raw[0])) is not { Unknown: false, Cost: <= 1.6 }) return true;
        return part.Length > 2 && IsBundledEnglishWord(part) && !ReadsAsJapaneseAfterUnit(units, start + 1, j, pending);
    }
}
