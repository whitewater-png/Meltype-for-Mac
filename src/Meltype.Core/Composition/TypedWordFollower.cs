// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.RegularExpressions;

namespace Meltype.Composition;

/// <summary>変換する読みのすぐ前にある、変換エンジンに渡さずに決めた語の種類 (要件 144)。</summary>
internal enum TypedWord
{
    /// <summary>無い (空白・記号・日本語の後ろ、または何も無い)。</summary>
    None,

    /// <summary>数量: 数字で始まる英数字の語 (5kg・16GB・4K) と、小数や桁区切りの数 (3.5・1,000)。</summary>
    Quantity,

    /// <summary>日付や時刻の終わりの数字 (12/25・10:30)。</summary>
    DateOrTime,

    /// <summary>英字で始まる英数字の語 (iPhone・PDF・v2) と、登録した語・同梱の語句 (香坂・食事)。</summary>
    Word,
}

/// <summary>
/// 要件 144 (案 B): 単位・英単語・登録した語のすぐ後ろの助詞を、別の語に変換しない (5kg竹 → 5kgだけ、食事鹿内 → 食事しかない)。
/// これらの語は変換エンジンに渡さずに決めるので、続きの「だけ」は、前に語があることが伝わらないまま、単独の語 (竹) として変換されていた。
/// このファイルは決まりだけを持つ: どの助詞を、どの語の後ろで頼み直すか (<see cref="Find"/>・<see cref="KeepsShown"/>)、頼み直した答えを採用するか (<see cref="Accepts"/>)、
/// 覚えた変換とどちらを先に出すか (<see cref="PrefersLearned"/>)。変換エンジンに頼むのは CompositionController.ConvertAfterTypedWord。
/// 得: 量・製品名・登録した語に助詞を続けられる。損: 名前や日付の後ろの 歯科 は、後ろに「ない」が出てくると しか と読むことがある (MT歯科予約できない → MTしか予約できない)。
/// 条件は、本物の azooKey の答えを約 1 万 7 千打鍵で打ち比べて決めた (要件 144)。どれを外しても、どこかの語が崩れる (AfterTypedWord144Tests)。
/// </summary>
/// <param name="Reading">助詞の読み。変換する読みがこれで始まるとき。</param>
/// <param name="Answers">採用する答え。頼み直した答えが、このどれかで始まるときだけ使う。</param>
internal sealed partial record TypedWordFollower(string Reading, params string[] Answers)
{
    /// <summary>この種類の語の後ろでだけ効く。空なら、どの語の後ろでも。</summary>
    private TypedWord[] After { get; init; } = [];

    /// <summary>今の答えがこれに合うときだけ頼み直す (null なら、いつでも)。今の答えが普通の語として正しい形 (冴えない・友也) を守る。</summary>
    private Regex? Only { get; init; }

    /// <summary>採用する答えの、助詞の後ろに続く文字の条件 (null なら、何でもよい)。</summary>
    private Regex? Next { get; init; }

    /// <summary>覚えた変換がこのどれかで始まるときは、覚えた変換を先に出す。空なら、いつも助詞が先 (しか を 鹿 と覚えていても 16GBしか)。</summary>
    private string[] Learned { get; init; } = [];

    /// <summary>何を覚えていても、覚えた変換を先に出す (人の名前と同じ読みの助詞: 香坂|紗英・松本|菜乃)。</summary>
    private static readonly string[] AnyLearned = [""];

    // 上から見て、読みと条件が合った最初の 1 つを使う
    private static readonly TypedWordFollower[] All =
    [
        new("だけ", "だけ") { Next = AfterDake() },
        new("ばかり", "ばかり"),
        new("すら", "すら"),
        new("だの", "だの"),
        new("まで", "まで") { Learned = ["迄", "まで"] },
        new("しか", "しか") { Next = AfterShika() },
        new("さえ", "さえ") { Only = InsteadOfSae(), Learned = AnyLearned },
        new("なの", "なの") { Next = AfterNano(), Learned = AnyLearned },
        new("よね", "よね") { Next = AfterYone(), Learned = AnyLearned },
        new("かしら", "かしら") { Next = AfterKashira(), Learned = AnyLearned },
        new("とも", "とも") { Only = InsteadOfTomo(), Next = AfterTomo(), Learned = AnyLearned },
        new("いか", "以下") { After = [TypedWord.Quantity], Next = AfterIka() },
        new("いない", "以内") { After = [TypedWord.Quantity] },
        // ノミ は、どの語の後ろでも のみ (PDFのみの機能)。飲み は、数量の後ろで助詞などが続くときだけ (500ml飲み残した・水を500ml飲み、 はそのまま)
        new("のみ", "のみ") { Only = InsteadOfNomi() },
        new("のみ", "のみ") { After = [TypedWord.Quantity], Only = InsteadOfNomiAfterQuantity(), Next = AfterNomi() },
        // 位・程・毎 は書き方の好みなので、そのままにする。暗い・解・言 のような別の語になったときだけ直す
        new("くらい", "くらい", "位") { After = [TypedWord.Quantity, TypedWord.DateOrTime], Learned = ["位", "くらい"] },
        new("ほど", "ほど", "程") { Learned = ["程", "ほど"] },
        new("ごと", "ごと", "毎") { Learned = ["毎", "ごと"] },
    ];

    /// <summary>文字列 (text) の最後にある英数字の語の種類。</summary>
    public static TypedWord Before(string text)
    {
        var start = WordStart(text);
        if (start == text.Length) return TypedWord.None;
        if (!char.IsAsciiDigit(text[start])) return TypedWord.Word;
        var separated = start > 0 && text[start - 1] is '/' or ':' or '-';
        return separated && !text.AsSpan(start).ContainsAnyExceptInRange('0', '9') ? TypedWord.DateOrTime : TypedWord.Quantity;
    }

    /// <summary><see cref="Before"/> が見る部分だけ (最後の英数字の語と、その前の 1 文字)。変換結果の覚えの鍵に使う。</summary>
    public static string Tail(string text)
    {
        var start = WordStart(text);
        return start == text.Length ? "" : text[Math.Max(0, start - 1)..];
    }

    private static int WordStart(string text)
    {
        var start = text.Length;
        while (start > 0 && char.IsAsciiLetterOrDigit(text[start - 1])) start--;
        return start;
    }

    /// <summary>この読み (reading) の頭が、頼み直すかもしれない助詞なら、その決まり。shown は、見えている今の答え。無ければ null。</summary>
    public static TypedWordFollower? Find(string reading, string shown, TypedWord before)
    {
        foreach (var follower in All)
        {
            if (!reading.StartsWith(follower.Reading, StringComparison.Ordinal)) continue;
            if (follower.After.Length > 0 && !follower.After.Contains(before)) continue;
            if (follower.Only is { } only && !only.IsMatch(shown) && !follower.IsAnswer(shown)) continue;
            // 語の後ろの しか は、打ち消しと組になるときだけ (MT歯科・香坂歯科 がある)
            if (follower.ComparesWithDental(before) && !Negative().IsMatch(reading)) return null;
            return follower;
        }
        return null;
    }

    /// <summary>今の答えが、もう採用する答えで始まっている (5kgまで・5kg位)。頼み直すと ばかり見る → ばかりみる のような余計な変化が出るので、そのまま使う。</summary>
    public bool IsAnswer(string shown) => Answers.Any(a => shown.StartsWith(a, StringComparison.Ordinal));

    /// <summary>今の答えのままにする (頼み直さない) か: 資格・シカゴ・歯科クリニック と、歯科 + 助詞 (歯科から行かない・歯科なら行かない)。</summary>
    public bool KeepsShown(string shown, TypedWord before) => ComparesWithDental(before) && (DentalWord().IsMatch(shown) || DentalWithParticle().IsMatch(shown));

    /// <summary>頼み直した答え (text) を採用するか。</summary>
    public bool Accepts(string text, TypedWord before)
    {
        if (Answers.FirstOrDefault(a => text.StartsWith(a, StringComparison.Ordinal)) is not { } answer) return false;
        var next = text[answer.Length..];
        return (Next is null || Next.IsMatch(next)) && (!ComparesWithDental(before) || IsNegated(next));
    }

    /// <summary>覚えた変換 (learned) を、助詞より先に出すか。</summary>
    public bool PrefersLearned(string learned) => Learned.Any(l => learned.StartsWith(l, StringComparison.Ordinal));

    /// <summary>数量の後ろに 歯科 は来ないが、名前・製品名・日付の後ろには来る (MT歯科・12/25歯科)。そこの しか だけ、歯科 と見分ける条件を足す。</summary>
    private bool ComparesWithDental(TypedWord before) => Reading == "しか" && before != TypedWord.Quantity;

    /// <summary>
    /// しか の続き (next) に、しか と組になる打ち消しがあるか (しか予約できない)。
    /// 「しなければならない」の意味の言い方と 忘れないで (歯科予約しなきゃ・歯科予約忘れずに)、理由などの後ろの打ち消し (歯科予約あるので行けない) は、組にならない。
    /// </summary>
    private static bool IsNegated(string next)
    {
        var rest = Duty().Replace(next, "・");
        if (Negative().Match(rest) is not { Success: true } negative) return false;
        // 切り出した前半ではなく、元の文のまま位置で比べる (見つからない の から は、次の字を見て理由と分ける)
        return Reason().Match(rest) is not { Success: true } reason || reason.Index > negative.Index;
    }

    // ---- 今の答えの条件 (Only) ----

    /// <summary>サエ と 冴えみない (さえ見ない) は直す。冴えない・冴えて (冴える) と、冴子・紗英 (名前) は、そのまま。</summary>
    [GeneratedRegex("^(サエ|冴え(?!な|て|る|た|渡|わた|ず|ま))", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfSae();

    /// <summary>共連携 (とも連携) だけを直す。友也・友達 と 共々 は、そのまま。</summary>
    [GeneratedRegex("^共(?!々)", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfTomo();

    [GeneratedRegex("^ノミ", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfNomi();

    /// <summary>蚤の市 は、そのまま。</summary>
    [GeneratedRegex("^飲み", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadOfNomiAfterQuantity();

    // ---- 助詞の後ろに続く文字の条件 (Next) ----

    /// <summary>打鍵です (だけんです)・打鍵数 は だけ ではない。</summary>
    [GeneratedRegex("^(?!ん)", RegexOptions.CultureInvariant)]
    private static partial Regex AfterDake();

    /// <summary>歯科に・歯科まで・資格 (しかく) は しか ではない。くれない・できない・もらえない の頭のかな は除く。</summary>
    [GeneratedRegex("^(?![のにへをがはと、。？！]|く(?!れ)|で(?!き)|まで|じゃ|なんか|なんて|など|から|より|って|も(?![てらどうっ]))", RegexOptions.CultureInvariant)]
    private static partial Regex AfterShika();

    /// <summary>名乗って (なのって)・ナノを は なの ではない。</summary>
    [GeneratedRegex("^($|[でだにがかはよねさ、。？！])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterNano();

    /// <summary>米田 (よねだ) は よね ではない。</summary>
    [GeneratedRegex("^($|[ーねえぇっ、。？！])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterYone();

    /// <summary>頭と (かしらと) は かしら ではない。</summary>
    [GeneratedRegex("^($|[ーねっ、。？！])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterKashira();

    /// <summary>友・友と・共寝 は とも ではない。</summary>
    [GeneratedRegex("^(?!$|[のにへをがはとでね、。？！])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterTomo();

    /// <summary>活かしきれない・いかが・イカ釣り は 以下 ではない。</summary>
    [GeneratedRegex("^($|[のにではをもとかなだまさねよじへや、。？！]|しか|が(?!$|[、。？！な])|から|より|って|ばかり|くらい|(?!釣)[一-龠ァ-ヶ0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterIka();

    /// <summary>飲み、・飲み残した・飲みたい は のみ ではない。</summary>
    [GeneratedRegex("^($|の|で|を|が|は|なら|。)", RegexOptions.CultureInvariant)]
    private static partial Regex AfterNomi();

    // ---- 語の後ろの しか と 歯科 を見分ける条件 ----

    /// <summary>しか と組になる打ち消し。読みにも答えにも使う。終わりの ん は、使えん・分からん のような打ち消しの形だけ (通院 は違う)。「まず」の ず は違う。</summary>
    [GeneratedRegex("ない|なか[っろ]|なく|なけ|なき|なさ|ません|(?<!ま)ず(?=に|$|、|。)|ぬ$|[らわまべせへれけえてめきみ見]ん$|ねえ|ねー|無理|むり|ダメ|だめ|駄目", RegexOptions.CultureInvariant)]
    private static partial Regex Negative();

    /// <summary>「しなければならない」の意味の言い方 (しなきゃ・しないと・行かなければならない) と、忘れない。使えないと・できないと は、打ち消しのまま。</summary>
    [GeneratedRegex("な(きゃ|くちゃ|くては|ければ|いと)(いけ(ない|ません)|なら(ない|ん)|なりません|だめ|ダメ|駄目)|な(きゃ|くちゃ)" +
        "|(?<=[さかたなばまらわし]|入れ)な(いと|ければ)(?=[ねなよあぁー]*($|[、。？！]))|(忘|わす)れ(ない|なく|ず|ません)", RegexOptions.CultureInvariant)]
    private static partial Regex Duty();

    /// <summary>理由などの言い方。わからない・見つからない の から は違う。</summary>
    [GeneratedRegex("ので|から(?![なずんぬ])|ため|けど|のに", RegexOptions.CultureInvariant)]
    private static partial Regex Reason();

    /// <summary>しか で始まる普通の語。</summary>
    [GeneratedRegex("^(資格|シカゴ|歯科(クリニック|センター|オフィス|医|院|診|治療|検診|健診|衛生|技工|助手|外来|大学))", RegexOptions.CultureInvariant)]
    private static partial Regex DentalWord();

    /// <summary>
    /// 歯科 + 助詞や助動詞。頼み直すと 歯科から行かない が しか辛いかない になる。出す・やる・ならない・見たい・様子 の頭は除く (しか出せない・しかやらない)。
    /// 今の答えだけに使う。頼み直した答えの しか の後ろにも当てると、しかやることがない が 然やることがない のまま残る。
    /// </summary>
    [GeneratedRegex("^歯科(だ(?![さすせそ]|し[てたま])|から|まで|より|なら(?!な)|だけ|しか|さえ|すら|ばかり|こそ|ほど|など|なの|なん|みたい(?=[なにだで、。？！]|$)|らし|っぽ|って|じゃ" +
        "|や(?![らりるれろっめ])|か(?=わから|どう|も|な|$|[、。？！])|[よね](?=わから|$|[ー、。？！])|さん|さま|様(?!子))", RegexOptions.CultureInvariant)]
    private static partial Regex DentalWithParticle();
}
