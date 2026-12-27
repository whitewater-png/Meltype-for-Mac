// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>要件 151: 略語・製品名のすぐ後ろの「日本語 + 英字の語」(AWS|sikaku|github) を、全部英字にしないで区切る。</summary>
public sealed partial class CompositionDetector
{
    /// <summary>日本語とみる最小のかなの数。短い読み (PC|re|boot・AI|un|learning・URL|pa|rams) は、一覧に無い英単語の頭かもしれない。</summary>
    private const int MinKanaAfterAcronym = 3;

    /// <summary>大文字 1 文字の後ろ (A|nisiyouka|github) は、名前 (Onitsuka・Unicharm) と紛れやすいので、もう 1 文字長く求める。</summary>
    private const int MinKanaAfterSingleCapital = 4;

    /// <summary>日本語の後ろの英単語の最小の長さ。3 文字の語 (pdf) は、区切ると しりょupdf のように別の決まりで崩れるので含めない。</summary>
    private const int MinWordAfterJapanese = 4;

    /// <summary>
    /// 英単語のすぐ後ろに続く日本語の始まりで、1 音の助詞 (<see cref="Detection.DictionaryDetector.StartsWithParticle"/>) と <see cref="ParticlesAfterX"/> に無いもの。
    /// (ParticlesAfterX は別のファイルにあり、静的な初期化の順番が決まっていないので、ここでは合わせずに使う所で両方を見る)
    /// </summary>
    private static readonly string[] JapaneseAfterWord =
        ["suru", "sita", "shita", "simasu", "shimasu", "kana", "tte", "toka", "tukau", "tsukau", "tukatte", "tsukatte", "sinai", "shinai", "datta", "janai"];

    /// <summary>英単語のすぐ後ろで文が終わるときの 1 音 (AWS|sikaku|slack|da)。続きがあると英単語の頭 (data・name) と紛れるので、ちょうど終わるときだけ。</summary>
    private static readonly string[] SentenceEndAfterWord = ["da", "ka", "na", "ne", "yo", "ya"];

    /// <summary>
    /// 頭 (AWS) の後ろの rest が、全体ではローマ字として読めなくても「日本語 + 英単語」(sikaku|google、sikaku|github|wo…) だから、頭の後ろで区切るか。
    /// </summary>
    /// <param name="whole">頭から始まる英字の並びの全体。</param>
    private bool IsJapaneseThenWord(string whole, string head, string rest, bool final)
    {
        // 頭は、大文字で終わる略語・固有名詞・大文字 1 文字だけ。ふつうの英単語 (Company|name|anime|panel) は除く
        var acronym = EndsWithAcronym(head);
        if (!(acronym || head.Length == 1 || head.Length >= 3 && _proper.Contains(head.ToLowerInvariant()))) return false;
        if (acronym || head.Length == 1)
        {
            // 頭の最後の大文字から英単語が始まる (NET|Framework、Emoji|coding)。略語の後ろの 4 文字の語 (IT|anken の tank) は、残りも英単語のときだけ
            var fromCapital = (head[^1] + rest).ToLowerInvariant();
            for (var e = 4; e <= Math.Min(fromCapital.Length, MaxEnglishSpanLength); e++)
            {
                if (IsBundledEnglishWord(fromCapital[..e]) &&
                    (e > 4 || !acronym || IsBundledEnglishWord(fromCapital[e..]))) return false;
            }
        }
        // 英単語で始まる (PDF|image|converter)。日本語の語の頭にもなる綴り (AWS|kaizen|github) は除く
        for (var e = 5; e <= Math.Min(rest.Length, MaxEnglishSpanLength); e++)
        {
            if (IsBundledEnglishWord(rest[..e]) && !_japanese.IsPrefix(rest[..e])) return false;
        }
        if (!HasJapaneseThenWord(rest, final, head.Length == 1 ? MinKanaAfterSingleCapital : MinKanaAfterAcronym)) return false;
        // 一覧に無くても、スペルチェッカーが全体か頭の後ろの全体を 1 つの英単語と言うなら、区切らない (Stoichiometric、HTML|unretainable)
        return !IsSpellWord(whole.ToLowerInvariant()) && !IsSpellWord(rest);
    }

    /// <summary>「minKana 文字以上のかなに読める日本語 + 英単語」で始まり、その後ろが終わりか日本語の始まりか。後ろの残りは、区切った後の判定に任せる (同じ所を何度も調べない)。</summary>
    private bool HasJapaneseThenWord(string rest, bool final, int minKana)
    {
        for (var k = 2; k <= rest.Length - MinWordAfterJapanese; k++)
        {
            // 読みを調べるのは、英単語が見つかったときだけ
            if (!WordStartsAt(rest, k, final)) continue;
            var japanese = rest[..k];
            if (_romaji.Analyze(japanese) is not { IsValid: true, Partial: "" or "n" } reading || reading.Kana.Length + reading.Partial.Length < minKana) continue;
            if (IsBundledEnglishWord(japanese) && !_japanese.Words.ContainsWord(japanese)) continue;
            return true;
        }
        return false;
    }

    /// <summary>位置 k から、一覧の英単語が始まり、その後ろが終わりか日本語の始まりか。打っている間は、最後まで続く打ちかけ (goog) も英単語とみる。</summary>
    private bool WordStartsAt(string rest, int k, bool final)
    {
        for (var end = k + MinWordAfterJapanese; end <= Math.Min(rest.Length, k + MaxEnglishSpanLength); end++)
        {
            var word = rest[k..end];
            if (end < rest.Length ? IsBundledEnglishWord(word) && StartsJapaneseAfterWord(word[^1], rest[end..], final)
                : IsBundledEnglishWord(word) || !final && (_english.IsPrefix(word) || _proper.HasPrefix(word))) return true;
        }
        return false;
    }

    /// <summary>
    /// 英単語のすぐ後ろの綴りが、日本語 (を・から・する) の始まりか。打っている間は、その打ちかけ (kar) でもよい。
    /// 1 文字の打ちかけ (slack|k) は、区切ると しかくsぁcっk のように崩れて見えるので、次の文字を待つ。
    /// </summary>
    private static bool StartsJapaneseAfterWord(char lastOfWord, string after, bool final)
    {
        if (after.Length < 2) return false;
        // slack|yo は k と yo が きょ とつながり、区切った後の判定で崩れる (しかくsぁcきょ。略語が無くても同じ)。母音と n の後ろ (google|yo) だけ
        if (after[0] == 'y' && lastOfWord is not ('a' or 'i' or 'u' or 'e' or 'o' or 'n')) return false;
        bool Matches(string word) => after.StartsWith(word, StringComparison.Ordinal) || !final && word.StartsWith(after, StringComparison.Ordinal);
        return Detection.DictionaryDetector.StartsWithParticle(after) is not null || SentenceEndAfterWord.Contains(after) ||
            ParticlesAfterX.Any(Matches) || JapaneseAfterWord.Any(Matches);
    }
}
