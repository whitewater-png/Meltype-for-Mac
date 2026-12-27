// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.RegularExpressions;

namespace Meltype.Composition;

/// <summary>変換する読みのすぐ前で、変換エンジンに渡さずに決めた登録語 (こうさか → 香坂)。同梱の語句も同じ (要件 152)。</summary>
internal sealed record RegisteredWord(string Reading, string Text);

/// <summary>
/// 要件 152 (案 C): 登録した語・英単語・英字の付いた単位のすぐ後ろの さん・様・版・用・中・付き などを、別の字に変換しない (香坂山は → 香坂さんは、PDF番の → PDF版の)。
/// 原因は要件 144 (<see cref="TypedWordFollower"/>) と同じ: 前に語があることが伝わらないまま、単独の語 (山・番) として変換されていた。
/// このファイルは決まりだけを持つ: どの答えのときに頼み直すか (<see cref="Find"/>)、頼み直した答えを採用するか (<see cref="Accepts"/>)。変換エンジンに頼むのは CompositionController.ConvertSuffixAfterWord。
/// 助詞 (要件 144) と違い、同じ読みで始まる普通の語 (参加・番組・要望) が多いので、今の答えが決まった誤り (山は・番の) のときだけ直す。
/// 得: 名前・製品名に敬称や 版・用 を続けられる。さん は、選び直しても覚えない (ひらがなは学習しない) ので、直す手段がほかに無かった。
/// 損: 語のすぐ後ろの本物の 山・川・番・月 は変わることがある (鎌倉山に → 鎌倉さんに、LINE番の人 → LINE版の人)。もとの字は候補の 2 番目に残る。
/// 条件は、本物の azooKey の答えを打ち比べて決めた (要件 152)。どれを外しても、どこかの語が崩れる (SuffixAfterWord152Tests)。
/// </summary>
/// <param name="Reading">直す語の読み。変換する読みがこれで始まるとき。</param>
/// <param name="Answer">採用する字。頼み直した答えが、これで始まるときだけ使う。</param>
/// <param name="Wrong">今の答えがこれに合うときだけ頼み直す。</param>
internal sealed partial record SuffixAfterWord(string Reading, string Answer, Regex Wrong)
{
    /// <summary>頼み直すときに、読みの頭に付ける語の読みと字。</summary>
    public (string Reading, string Text) Head { get; private init; } = ("A", "A");

    /// <summary>登録した語の読みごと頼んでも今の答えになる (あそ + さんに → 阿蘇山に) なら、山・川の名前なので変えない。</summary>
    public bool MayBePlaceName { get; private init; }

    /// <summary>これに合う登録語の後ろでは変えない (誕生|月・電話|番)。</summary>
    private Regex? KeptAfter { get; init; }

    /// <summary>英数字の語の後ろでは、2 文字以上で英字で終わるときだけ (v2|番の は変えない)。</summary>
    private bool OnlyAfterLetters { get; init; }

    /// <summary>英数字の語の後ろでは、今の答えがこれに合えば変えない (AWS|月の支払い)。</summary>
    private Regex? KeptAfterTyped { get; init; }

    private static readonly SuffixAfterWord[] All =
    [
        new("さん", "さん", InsteadOfSan()) { MayBePlaceName = true, KeptAfter = Mountain() },
        new("さま", "様", InsteadOfSama()),
        // A を付けて頼むと 誌について になる。人の名字なら 氏
        new("し", "氏", InsteadOfShi()) { Head = ("たなか", "田中") },
        new("ばん", "版", InsteadOfBan()) { KeptAfter = Duty(), OnlyAfterLetters = true },
        new("よう", "用", InsteadOfYou()),
        new("ちゅう", "中", InsteadOfChuu()),
        new("つき", "付き", InsteadOfTsuki()) { KeptAfter = Month(), OnlyAfterLetters = true, KeptAfterTyped = MonthlyAmount() },
        new("たち", "たち", InsteadOfTachi()),
        new("てき", "的", InsteadOfTeki()),
        new("がわ", "側", InsteadOfGawa()) { MayBePlaceName = true, KeptAfter = River() },
    ];

    /// <summary>この読み (reading) の今の答え (shown) を頼み直すなら、その決まり。無ければ null。registered は、すぐ前の登録語 (無ければ null)。before は、そのときのすぐ前の文字。</summary>
    public static SuffixAfterWord? Find(string reading, string shown, RegisteredWord? registered, string before)
    {
        foreach (var suffix in All)
        {
            if (!reading.StartsWith(suffix.Reading, StringComparison.Ordinal) || !suffix.Wrong.IsMatch(shown)) continue;
            return (registered is null ? suffix.AppliesAfterTyped(TypedWordFollower.LastWord(before), shown) : suffix.KeptAfter?.IsMatch(registered.Text) != true) ? suffix : null;
        }
        return null;
    }

    /// <summary>英数字の語 (word) の後ろで直すか。英字の無い数字 (3.5・12/25) の後ろでは何もしない (要件 149)。</summary>
    private bool AppliesAfterTyped(string word, string shown) =>
        word.Any(char.IsAsciiLetter) && !(OnlyAfterLetters && (word.Length < 2 || !char.IsAsciiLetter(word[^1]))) && KeptAfterTyped?.IsMatch(shown) != true;

    /// <summary>頼み直した答え (text) を採用するか。産後の → さん後の のような答えは使わない。</summary>
    public bool Accepts(string text) => text.StartsWith(Answer, StringComparison.Ordinal) && Following().IsMatch(text[Answer.Length..]);

    /// <summary>
    /// 登録した語の読みごと頼んだ答え (whole) が、山・川の名前か (<see cref="MayBePlaceName"/>)。登録した字のすぐ後ろが今の答えの頭の字 (筑波|山) なら、後ろの文の字が違ってもよい
    /// (筑波山の超上から と 山の頂上から)。登録した字と違う字で答えたとき (登録した字が ひらがな の ふじ で、答えが 富士山に) は、後ろが今の答えと全部同じときだけ。
    /// </summary>
    public static bool IsPlaceName(string whole, string shown, RegisteredWord word) =>
        whole.StartsWith(word.Text + shown[0], StringComparison.Ordinal) || whole.EndsWith(shown, StringComparison.Ordinal);

    // ---- 今の答えの条件 (Wrong) ----

    /// <summary>1 文字の漢字のすぐ後ろが、助詞・「です」など・句読点・終わり (山は・番です)。山頂・番組・葉緑素 のような語には合わない。</summary>
    private const string End = "(?=$|[、。？！はがをにのともでへやだ]|から|まで|って|です|なら|より|という|じゃ)";

    /// <summary>山たちと は さんたちと。サント は さんと (サントリー は除く)、サンマで は さんまで、3夜・3打・3位枠 は さんや・さんだ・さんいわく。</summary>
    [GeneratedRegex("^(山(" + End + "|たち)|サント(?![ァ-ヶー])|サンマで|3夜|3打|3位枠)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfSan();

    [GeneratedRegex("^様似", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfSama();

    /// <summary>死は・死を・島で・視野 は、しは・しを・しまで・しや。</summary>
    [GeneratedRegex("^(子" + End + "|死[をは]|島で|視野$)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfShi();

    /// <summary>バント・バンカラ・バンダ は、ばんと・ばんから・ばんだ。晩 は、土曜晩まで のように正しいことがあるので入れない。</summary>
    [GeneratedRegex("^(番" + End + "|バント(?=$|[のは、。])|バンカラ|バンダ$)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfBan();

    /// <summary>要は・妖魔で は、ようは・ようまで。ように・ようです は、用 と見分けられないので入れない。</summary>
    [GeneratedRegex("^(葉" + End + "|要は|妖魔で)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfYou();

    /// <summary>中2の・中2で は、中学 2 年のことが多いうえに、頼み直すと 中にの・中に出 になるので入れない。中波 は ちゅうは。</summary>
    [GeneratedRegex("^(中2(?=$|[はも、。])|注" + End + "|ちゅう(?=$|[、。でだ])|中波)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfChuu();

    /// <summary>月ごとの量 (月に1000円・月に一回・月に何回) と、空の月 (月を見る・月がきれい)・月に行く は、そのまま。</summary>
    [GeneratedRegex("^月(?!に[0-9０-９一二三四五六七八九十百千万何数]|に行|へ行|[をがはも](見|眺|綺麗|きれい|出|欠|満))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTsuki();

    [GeneratedRegex("^質" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTachi();

    [GeneratedRegex("^敵" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTeki();

    [GeneratedRegex("^川" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfGawa();

    // ---- 変えない語 ----

    /// <summary>変換エンジンが 〜山 と読まない山のうち、名字ではまず使わないもの。鎌倉・成田・清水 は名字でもあるので、さん を先にする。</summary>
    [GeneratedRegex("^(六甲|比叡|羊蹄|大雪|岩木|鋸|金剛)$", RegexOptions.CultureInvariant)]
    private static partial Regex Mountain();

    [GeneratedRegex("^(信濃|相模|江の)$", RegexOptions.CultureInvariant)]
    private static partial Regex River();

    [GeneratedRegex("(電話|担当|留守|店|掃除|風呂|日直|当直|受付|見張り|火の|門|順|交代|不寝)$", RegexOptions.CultureInvariant)]
    private static partial Regex Duty();

    [GeneratedRegex("(誕生|決算|請求|支払い?|給与|給料|繁忙|閑散|対象|該当|開始|終了|発売|納品|契約|開催|締め|基準|入社|退職|出産|来店|出荷|研修|入金|納付|計上|利用|検針)$", RegexOptions.CultureInvariant)]
    private static partial Regex Month();

    /// <summary>月ごとのお金と量 (AWS月の支払い)。登録した語・同梱の語句の後ろでは 食事付きの料金 のほうが多いので、英数字の語の後ろだけで見る。</summary>
    [GeneratedRegex("^月の(料金|支払|上限|予算|売上|売り上げ|目標|費用|回数|利用|使用|平均|合計|収入|家賃)", RegexOptions.CultureInvariant)]
    private static partial Regex MonthlyAmount();

    // ---- 採用する答えの条件 ----

    /// <summary>採用する字のすぐ後ろ: 助詞・「です」など・句読点・終わり と、さんたち・さん宛て・さん曰く。</summary>
    [GeneratedRegex("^(" + End + "|宛|たち|いわく|曰く)", RegexOptions.CultureInvariant)]
    private static partial Regex Following();
}
