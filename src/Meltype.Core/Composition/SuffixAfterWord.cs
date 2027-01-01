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
/// Zenzai が ON のときは、頼み直す頭と直す答えが違う (<see cref="HeadWithZenzai"/>、要件 193)。
/// 条件は、本物の azooKey の答えを打ち比べて決めた (要件 152)。どれを外しても、どこかの語が崩れる (SuffixAfterWord152Tests)。
/// </summary>
/// <param name="Reading">直す語の読み。変換する読みがこれで始まるとき。</param>
/// <param name="Answer">採用する字。頼み直した答えが、これで始まるときだけ使う。</param>
/// <param name="Wrong">今の答えがこれに合うときだけ頼み直す。</param>
internal sealed partial record SuffixAfterWord(string Reading, string Answer, Regex? Wrong)
{
    /// <summary>頼み直すときに、読みの頭に付ける語の読みと字。</summary>
    private (string Reading, string Text) Head { get; init; } = ("A", "A");

    /// <summary>
    /// Zenzai が ON のときの <see cref="Head"/> (要件 193)。Zenzai は英字の後ろだと A月だった・A盤との と答えるので、その語が続く日本語の名詞を付ける (画面付きだった・日本語版との)。
    /// null の決まりは、Zenzai が ON なら使わない: さん・様・中・側 は、Zenzai だと誤りがほとんど無く、直すと 大野山・筑波川 が 大野さん・筑波側 に崩れるだけだった。
    /// </summary>
    private (string Reading, string Text)? HeadWithZenzai { get; init; }

    /// <summary>Zenzai が ON のときの <see cref="Wrong"/>。null なら <see cref="Wrong"/> と同じ。</summary>
    private Regex? WrongWithZenzai { get; init; }

    /// <summary>Zenzai が ON のとき、登録した語の後ろでだけ、<see cref="WrongWithZenzai"/> に足して見る答え。英単語の後ろでは正しいことがあるもの (downloadしも、・AKB志田)。</summary>
    private Regex? WrongAfterNameWithZenzai { get; init; }

    /// <summary>Zenzai が ON のとき、英字で終わる語 (iphone・100ml) の後ろでだけ、<see cref="WrongWithZenzai"/> に足して見る答え (要件 197)。</summary>
    private Regex? WrongAfterLettersWithZenzai { get; init; }

    /// <summary>頼み直すときに、読みの頭に付ける語の読みと字。</summary>
    public (string Reading, string Text) HeadFor(bool zenzai) => zenzai && HeadWithZenzai is { } head ? head : Head;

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
        new("し", "氏", InsteadOfShi()) { Head = ("たなか", "田中"), HeadWithZenzai = ("たなか", "田中"), WrongWithZenzai = InsteadOfShiWithZenzai(), WrongAfterNameWithZenzai = InsteadOfShiAfterName() },
        new("ばん", "版", InsteadOfBan()) { KeptAfter = Duty(), OnlyAfterLetters = true, HeadWithZenzai = ("にほんご", "日本語") },
        new("よう", "用", InsteadOfYou()) { HeadWithZenzai = ("かいぎ", "会議"), WrongWithZenzai = InsteadOfYouWithZenzai(), WrongAfterLettersWithZenzai = InsteadOfYouAfterLetters() },
        new("ちゅう", "中", InsteadOfChuu()),
        new("つき", "付き", InsteadOfTsuki()) { KeptAfter = Month(), OnlyAfterLetters = true, KeptAfterTyped = MonthlyAmount(), HeadWithZenzai = ("がめん", "画面") },
        new("たち", "たち", InsteadOfTachi()) { HeadWithZenzai = ("たなか", "田中"), WrongWithZenzai = InsteadOfTachiWithZenzai() },
        new("てき", "的", InsteadOfTeki()) { HeadWithZenzai = ("せいじ", "政治"), WrongWithZenzai = InsteadOfTekiWithZenzai() },
        new("がわ", "側", InsteadOfGawa()) { MayBePlaceName = true, KeptAfter = River() },
        new("くん", "くん", null) { HeadWithZenzai = ("たなか", "田中"), WrongWithZenzai = InsteadOfKun() },
    ];

    /// <summary>この読み (reading) の今の答え (shown) を頼み直すなら、その決まり。無ければ null。registered は、すぐ前の登録語 (無ければ null)。before は、そのときのすぐ前の文字。</summary>
    public static SuffixAfterWord? Find(string reading, string shown, RegisteredWord? registered, string before, bool zenzai = false)
    {
        var afterLetters = registered is null && before is [.., var last] && char.IsAsciiLetter(last);
        foreach (var suffix in All)
        {
            if (!reading.StartsWith(suffix.Reading, StringComparison.Ordinal) || !suffix.IsWrong(shown, zenzai, registered is not null, afterLetters)) continue;
            return (registered is null ? suffix.AppliesAfterTyped(TypedWordFollower.LastWord(before), shown) : suffix.KeptAfter?.IsMatch(registered.Text) != true) ? suffix : null;
        }
        return null;
    }

    private bool IsWrong(string shown, bool zenzai, bool afterRegistered, bool afterLetters)
    {
        if (!zenzai) return Wrong?.IsMatch(shown) == true;
        return HeadWithZenzai is not null && ((WrongWithZenzai ?? Wrong)?.IsMatch(shown) == true || (afterRegistered && WrongAfterNameWithZenzai?.IsMatch(shown) == true)
            || (afterLetters && WrongAfterLettersWithZenzai?.IsMatch(shown) == true));
    }

    /// <summary>英数字の語 (word) の後ろで直すか。英字の無い数字 (3.5・12/25) の後ろでは何もしない (要件 149)。</summary>
    private bool AppliesAfterTyped(string word, string shown) =>
        word.Any(char.IsAsciiLetter) && !(OnlyAfterLetters && (word.Length < 2 || !char.IsAsciiLetter(word[^1]))) && KeptAfterTyped?.IsMatch(shown) != true;

    /// <summary>頼み直した答え (text) を採用するか。産後の → さん後の のような答えは使わない。</summary>
    public bool Accepts(string text, bool zenzai = false) =>
        text.StartsWith(Answer, StringComparison.Ordinal) && (Following().IsMatch(text[Answer.Length..]) || (zenzai && Katakana().IsMatch(text[Answer.Length..])));

    /// <summary>
    /// 読み (kana) が、よう・ばん・つき・がわ・ちゅう だけか、助詞 1 つ・句読点が付いた形なら、用・版・付き・側・中 にした字 (ようで → 用で)。違えば null (要件 197)。
    /// 的・店 などは、Space の答えが 敵・点 になることが多いので入れない。
    /// </summary>
    public static string? ShortForm(string kana)
    {
        if (ShortReading().Match(kana) is not { Success: true } match) return null;
        var word = match.Groups[1].Value switch { "よう" => "用", "ばん" => "版", "つき" => "付き", "がわ" => "側", _ => "中" };
        return word + kana[match.Groups[1].Length..];
    }

    [GeneratedRegex("^(よう|ばん|つき|がわ|ちゅう)[はがをにでとものへや]?[、。！？!?,.]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ShortReading();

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

    /// <summary>月ごとの量 (月に1000円・月に一回・月に何回) と、空の月 (月を見る・月がきれい)・月に行く・月はじめ は、そのまま。</summary>
    [GeneratedRegex("^月(?!に[0-9０-９一二三四五六七八九十百千万何数]|に行|へ行|はじめ|[をがはも](見|眺|綺麗|きれい|出|欠|満))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTsuki();

    [GeneratedRegex("^質" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTachi();

    [GeneratedRegex("^敵" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTeki();

    [GeneratedRegex("^川" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfGawa();

    // ---- Zenzai が ON のときの、今の答えの条件 (WrongWithZenzai) ----

    /// <summary>
    /// 香坂子だった・香坂しです・smith死に・香坂死について は、香坂氏だった・香坂氏です・smith氏に・香坂氏について。「し、」「し。」「しに」は、動詞の し (確認し、・食事し、・確認しに行く) と見分けられないので入れない。
    /// 死 だけの答えは しに (azooKey は に を落として答えることがある)。死にそう・死にました は 動詞の 死に。
    /// </summary>
    [GeneratedRegex("^(子(?=$|[はがをにのともでへやだ]|から|まで|って|です|なら|より|という|じゃ)|死(?=$|[をは]|に(?=[はも]?$|つい|対[しすせ]|関|よ[りるれ]))|島で|視野$|し(です|でした|だった|から|まで|より|という|について|との|だけ))", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfShiWithZenzai();

    /// <summary>
    /// 香坂使徒は・香坂志田・香坂しも・香坂死には は、香坂氏とは・香坂氏だ・香坂氏も・香坂氏には。死にはしない・死にはぐれる・死にもしない・死に物狂い は、そのまま。
    /// 市から・市で は、市の名前の後ろ (筑波市から) と見分けられないので入れない。
    /// </summary>
    [GeneratedRegex("^(死(も|に([、。]|は(?!し|せ|ぐれ)|も(?!の|狂|し|せ)))|使徒[のは]|(シダ|志田)(?=$|[、。])|し(で(?=$|[は、。])|も(?=$|[、。])|なら(?=$|[、。])|じゃ))", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfShiAfterName();

    /// <summary>
    /// ようだけ・洋からの・ようサムネイル は、用だけ・用からの・用サムネイル。ように・ような・ようだ (ようだけど も)・ようです は、用 と見分けられないので入れない。ようやっと も そのまま。洋画 は正しいことが多い。
    /// </summary>
    [GeneratedRegex("^(葉" + End + "|要は|妖魔で|よう(?=$|[はがをへ、。ァ-ヶ]|や(?!っと|く)|だけ(?!ど|れ)|から|まで|より|なら|って|という)|洋(?=$|[はをにのともでへや、。]|だけ|から|まで|です|なら|より))", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfYouWithZenzai();

    /// <summary>
    /// ようで使う・ようも は、用で使う・用も (Zenzai が OFF の答えと同じ)。ようです・ようでした・ようでしょう・ようでして は、用 と見分けられないので入れない。
    /// 損: 「の」を省いた readyようで も 用で になる。
    /// </summary>
    [GeneratedRegex("^よう(も|で(?!す|し[たてょ]))", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfYouAfterLetters();

    /// <summary>立ちはだかる は、そのまま。</summary>
    [GeneratedRegex("^(質|立ち(?!はだか))" + End, RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTachiWithZenzai();

    /// <summary>的に・的で・的だ・的です と続く形だけ。敵が多い・敵を倒す・敵として・敵だけ は、本物の 敵。</summary>
    [GeneratedRegex("^敵(?=$|[にで、。？！]|だ(?!らけ|け(?!ど|れど))|じゃ)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTekiWithZenzai();

    /// <summary>組んで・組んだ は、バンドを組んで の を を省いた形と見分けられないので入れない。</summary>
    [GeneratedRegex("^組んで(した|す)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfKun();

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

    /// <summary>用サムネイル・用アプリ。Zenzai が ON のときだけ。</summary>
    [GeneratedRegex("^[ァ-ヶ]", RegexOptions.CultureInvariant)]
    private static partial Regex Katakana();
}
