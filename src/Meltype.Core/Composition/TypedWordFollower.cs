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
/// 得: 量・製品名・登録した語に助詞を続けられる。損: 名前や日付の後ろの 歯科 は、すぐ後ろに打ち消しの動詞が続くと しか と読む (MT歯科予約できない → MTしか予約できない)。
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

    /// <summary>採用する答え (<see cref="Answers"/>) のほかに、覚えた変換を先に出す字。覚えた変換がこのどれでもなければ、助詞が先 (しか を 鹿 と覚えていても 16GBしか)。</summary>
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
        new("まで", "まで") { Learned = ["迄"] },
        new("しか", "しか") { Next = AfterShika() },
        new("さえ", "さえ") { Only = InsteadOfSae(), Learned = AnyLearned },
        new("なの", "なの") { Next = AfterNano(), Learned = AnyLearned },
        new("よね", "よね") { Next = AfterYone(), Learned = AnyLearned },
        new("かしら", "かしら") { Next = AfterKashira(), Learned = AnyLearned },
        new("とも", "とも") { Only = InsteadOfTomo(), Next = AfterTomo(), Learned = AnyLearned },
        new("いか", "以下") { After = [TypedWord.Quantity], Next = AfterIka() },
        new("いない", "以内") { After = [TypedWord.Quantity], Next = AfterInai() },
        // ノミ は、どの語の後ろでも のみ (PDFのみの機能)。飲み は、数量の後ろで助詞などが続くときだけ (500ml飲み残した・水を500ml飲み、 はそのまま)
        new("のみ", "のみ") { Only = InsteadOfNomi() },
        new("のみ", "のみ") { After = [TypedWord.Quantity], Only = InsteadOfNomiAfterQuantity(), Next = AfterNomi() },
        // 位・程・毎 は書き方の好みなので、そのままにする。暗い・解・言 のような別の語になったときだけ直す
        new("くらい", "くらい", "位") { After = [TypedWord.Quantity, TypedWord.DateOrTime] },
        new("ほど", "ほど", "程"),
        new("ごと", "ごと", "毎"),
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

    /// <summary>文字列 (text) の最後にある英数字の語 (今日は5kg → 5kg)。無ければ空。</summary>
    public static string LastWord(string text) => text[WordStart(text)..];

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

    /// <summary>
    /// 今の答えのままにする (頼み直さない) か: 資格・シカゴ・歯科クリニック・歯科だよ など、しか で始まる普通の語。数量の後ろでも (24h歯科クリニック)。
    /// 資格 だけは、数量の後ろでは見ない: 5kg資格得ない (しか食えない)・5kg資格んでない (しか組んでない) が直らなくなる。5kg資格試験 は、頼み直しても しか にならない。
    /// </summary>
    public bool KeepsShown(string shown, TypedWord before) =>
        Reading == "しか" && WordFromShika().IsMatch(shown) && (ComparesWithDental(before) || !shown.StartsWith("資格", StringComparison.Ordinal));

    /// <summary>頼み直した答え (text) を採用するか。shown は、見えている今の答え。</summary>
    public bool Accepts(string text, string shown, TypedWord before)
    {
        if (Answers.FirstOrDefault(a => text.StartsWith(a, StringComparison.Ordinal)) is not { } answer) return false;
        var next = text[answer.Length..];
        if (Next is not null && !Next.IsMatch(next)) return false;
        if (!ComparesWithDental(before)) return true;
        // 今の答えが 歯科… でなければ (然やることがない・鹿内)、打ち消しがあれば しか にする。歯科… なら、それが正しいことも多い (12/25歯科予約しなきゃ・歯科通院で遅れます。すみません)。
        // 打ち消しに見える言い方を 1 つずつ除くと必ず漏れるので、しか と組になる形だけを通す
        if (!shown.StartsWith("歯科", StringComparison.Ordinal)) return Negative().IsMatch(next);
        // 歯科で治せなかった は、頼み直すと しか出直せなかった になる。歯科で… から直すのは、しか出ない・しかできない だけ
        if (shown.StartsWith("歯科で", StringComparison.Ordinal) && next is ['出', >= '一' and <= '龠', ..]) return false;
        return NegatedVerb().IsMatch(next);
    }

    /// <summary>覚えた変換 (learned) を、助詞より先に出すか。採用する答えで始まるもの (しか無い・5kg位) は、助詞と読んだうえでの書き方なので、いつも先に出す。</summary>
    public bool PrefersLearned(string learned) => Answers.Concat(Learned).Any(l => learned.StartsWith(l, StringComparison.Ordinal));

    /// <summary>名前・製品名・日付の後ろには 歯科 がよく来る (MT歯科・12/25歯科)。そこの しか だけ、歯科 と見分ける条件を足す。</summary>
    private bool ComparesWithDental(TypedWord before) => Reading == "しか" && before != TypedWord.Quantity;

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
    [GeneratedRegex("^($|[のにではをもとかなだまさねよじへや、。？！]|しか|が(?!$|[、。？！な])|って|ばかり|くらい|(?!釣)[一-龠ァ-ヶ0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex AfterIka();

    /// <summary>いないから・いないので・いないんです は 以内 ではない。</summary>
    [GeneratedRegex("^(?!から|ので|のに|けど|けれ|ん|し|らし|みたい)", RegexOptions.CultureInvariant)]
    private static partial Regex AfterInai();

    /// <summary>飲み、・飲み残した・飲みたい は のみ ではない。</summary>
    [GeneratedRegex("^($|の|で|を|が|は|なら|。)", RegexOptions.CultureInvariant)]
    private static partial Regex AfterNomi();

    // ---- 語の後ろの しか と 歯科 を見分ける条件 ----

    /// <summary>打ち消しの言い方。語の後ろの しか は、読みにこれが無ければ頼み直さず (MT歯科の予約)、頼み直した答えに無ければ使わない (読みの ちず・うらない は、答えでは 地図・占い)。</summary>
    [GeneratedRegex("ない|なか[っろ]|なく|なけ|なさ|ません|ず(?=に|$|、|。)|ぬ$|ん$|ねえ|ねー|無理|むり|ダメ|だめ|駄目", RegexOptions.CultureInvariant)]
    private static partial Regex Negative();

    /// <summary>漢字で始まる動詞の、活用の最後のかなの前まで (取|れない・合|わない・見つか|らない・取り消|せない)。〜して + 別の動詞 (麻酔して食べられない) は、1 つの動詞ではない。</summary>
    private const string VerbStem = "([一-龠々](?!して)[ぁ-ん]{1,2})?[一-龠々][ぁ-ん]{0,2}";

    /// <summary>どの動詞でも通す打ち消し。〜ずに (予約せずに行った) は、歯科 のほうが自然なので除く。</summary>
    private const string Negated = "なか|ません|ず(?!に)";

    /// <summary>〜ないと の と が、人の言葉や考えを受けるときの続き (対応しないと言われた・思う・聞いた・書いてある・との連絡)。予約しないといっぱいになる・と言い訳・と思い出す・とのちのち は違う。</summary>
    private const string Quoted = "(言|思)(わ|っ|う|いま)|い(う|われ|っ(て|た(?!ん)))|聞(い|きま)|書(い|か)|の(こと|[一-龠])";

    /// <summary>
    /// しか のすぐ後ろが、打ち消しの動詞 1 つ。名詞 (と が・を) が前に付いてもよい: 予約できない・日程が合わない・入ってない・出ない・見たいものがない。
    /// 間に別の言い方が入れば合わない (予約あります。参加できません・予約あるので行けない・予約かもしれない・予約だねー)。
    /// 初めに、歯科 のほうが自然な言い方を除く: 忘れない・漏れない・わからない・(料金) かからない・遅れないように・しないで・持ってなくてもいい と、頼む・尋ねる言い方 (取れないか聞く・予約できないですか・変更できませんか)。
    /// できない・入ってない の形は、〜なくて・〜なければ・〜ないと も通す。「しなければならない」の意味にならないため (予約できないと困る)。いけない・だめ などが続くときは除く。
    /// 取れない・決めない・合わない・しない の形は、「しなければならない」の意味で 歯科 の後ろによく来るので (予約決めないと・料金払わなくちゃ・予約取らなければ)、〜なくて・〜なければ は通さない。
    /// 〜ないと は、人の言葉や考えを受けるとき (<see cref="Quoted"/>) だけ通す。
    /// 除く言い方は 18 文字先まで見る: 名詞 8 文字 + を + 動詞 (受け付けて) の後ろの ませんか まで届く長さ (クレジットカードを受け付けてませんか)。
    /// 名詞 + がない (予約がない) と見分けられない 泳がない・急がない の形と、歯科から行かない が 辛い|か|ない になる 行かない・書かない の形は、入れない。
    /// </summary>
    [GeneratedRegex(
        "^(?![^、。？！]{0,18}(忘れ|漏れ|わから|分から|かから|(ない|ません)よう|なくて(も|いい|大丈夫)|(ない(です|でしょう)?|ません(でした)?)か(?![もら])|ないで(?!す|し)))" +
        "([一-龠々ァ-ヶーA-Za-z0-9]{0,8}[がを]?(" +
            "(でき|" + VerbStem + "[てで]い?)(" + Negated + "|ない(?!と(いけ|いか[んな]|だ|ダメ|駄目|まず|マズ|やば|ヤバ))|なく|なけ)" +
            "|(" + VerbStem + "[えけげせねべめれさたばまらわ]|し)(" + Negated + "|ない(?!と(?!" + Quoted + "))))" +
        "|出(" + Negated + "|ない)" +
        "|[^、。？！]{1,8}(もの|こと)が(ない|なか))", RegexOptions.CultureInvariant)]
    private static partial Regex NegatedVerb();

    /// <summary>しか で始まる普通の語と、歯科だよ・歯科なので・歯科かな・歯科みたいです。資格れない (しかくれない)・歯科ださない (しか出さない)・歯科みたいもの (しか見たいもの) は違う。</summary>
    [GeneratedRegex("^(資格(?!れ)|シカゴ|歯科(クリニック|センター|オフィス|医|院|診|治療|検診|健診|通院|衛生|技工|助手|外来|大学|系|だ(?![さすせそ]|し[てたま])|なの|なん|か[なも]|みたい(?=[なにだで])))", RegexOptions.CultureInvariant)]
    private static partial Regex WordFromShika();
}
