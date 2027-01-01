// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.RegularExpressions;

namespace Meltype.Composition;

// 変換後ガード: 変換エンジンの答えの手直し (登録語・打った語の後ろ・数字の後ろ・記号・文節のつなぎ方)。
public sealed partial class CompositionController
{
    /// <summary>
    /// この拍数より短い読みのユーザーの語は、変換エンジンの文節の途中から始まるときは使わない (<see cref="AlignUserWords"/>)。
    /// この拍数以上の読みの語は、途中から始まっても使う。拍数は <see cref="UserWordMoraCount"/> で数える (文字数ではない)。
    /// 短い語 (しの → 紫乃) は、わたしのことがすき の途中の しの のように、ほかの語の一部に偶然現れやすい。
    /// 長い語 (めるたいぷ → Meltype) は偶然つながりにくく、変換エンジンは未知の語を助詞とくっつけて区切りがち
    /// (きょうは|めるたいぷを|つかう のように、助詞の後ろの語が文節の途中になる) なので、途中から始まっても使うほうが登録した意図に合う。
    /// 実際の azooKey で登録語入りの約 140 文を比べた結果: 3 にすると、本家の問題例 (しの) が直り、変更前に使えていた登録語が落ちるのは 2 文字の語だけになる。
    /// 4 にすると、3 文字の語 (さくら・ひなた・ゆうき などの名前) が助詞の後ろで落ちる。
    /// 値 (3) は文字数で決めたときのまま変えない。数え方だけを拍に直した (要件 032)。
    /// </summary>
    internal const int InsideClauseMinReadingLength = 3;

    /// <summary>
    /// ユーザーの語の読みの拍数。読みの文字数から、直前の文字といっしょに 1 拍と数える小さいかな (ゃゅょぁぃぅぇぉ。拗音と外来語の小さい母音) を引く。
    /// っ・ん・長音 (ー) は 1 拍のまま。しゅう・じゅん・しょう は 3 文字だが 2 拍、ふぁいる・ちゃんと は 4 文字だが 3 拍、らーめん は 4 拍。
    /// 数えるのはひらがなの読み。カタカナの読みは、登録のときにひらがなに直される (<see cref="ReadingNormalizer.ForUserDictionary"/>) 前提で、ここでは直さない。
    /// 得: しゅう・じゅう・しょう のような音は、がくしゅうする・しゅうがく のようにどの語の途中にも現れやすい。文字数 3 の語として扱うと、
    ///     いろいろな文の途中にユーザー辞書の語が割り込んで文節を壊す (実機で起きた「学習する」→「がく週する」)。2 拍の語として、短い語と同じ扱いにして防ぐ。
    /// 損: 影響を受けるのは、小さいかな (拗音・外来語の小さい母音) を含み、拍数が 3 未満の語 (じゅん・しゅう・しょう・きょう など。3 文字以上のもの) だけ。
    ///     それらは、変換エンジンの文節の途中から始まるときは使われなくなる (文節の頭から始まるときは今までどおり使う。
    ///     使いたいときは文節の区切りを Shift+←→ で変えれば、候補から選べる)。小さいかなを含まない語、拍数が 3 以上の語は、今までと同じ。
    /// </summary>
    internal static int UserWordMoraCount(string reading)
    {
        var count = 0;
        for (var i = 0; i < reading.Length; i++)
        {
            // 先頭の小さいかなは、直前の文字が無いので 1 拍として数える
            if (i > 0 && reading[i] is 'ゃ' or 'ゅ' or 'ょ' or 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ') continue;
            count++;
        }
        return count;
    }

    /// <summary>
    /// ユーザーが登録した語 (自作の専門用語集の語を含む) の読みが、変換エンジンの文節の途中から始まるなら、その語では区切らない (本家 #374・PR #385)。
    /// しの → 紫乃 を登録すると、わたしのことがすき の途中の しの で区切って 綿紫乃事が好き になっていた
    /// (変換エンジンは わたしの|ことが|すき と区切るので、しの は文節の途中から始まる)。文節の頭から始まる語 (しのがきた の しの) は今までどおり。
    /// 対象は、読みの拍数 (<see cref="UserWordMoraCount"/>) が <see cref="InsideClauseMinReadingLength"/> より短い語だけ。それ以上の長さの語は、途中から始まっても使う
    /// (実際の azooKey は きょうは|めるたいぷを|つかう のように助詞とくっつけて区切るので、文節の頭かどうかだけで決めると、助詞の後ろの登録語が落ちる)。
    /// 同梱の語句 (phrases.txt) と同梱の専門用語集の強制語は、変換エンジンが区切りを間違える語を補うものなので、そのまま使う。
    /// 使わなくなった語は、文節の区切りを Shift+←→ で変えれば、候補から選べる。
    /// 変換エンジンを余分に呼ぶのは、短い (拍数がしきい値より短い) ユーザーの語が、読みの先頭以外から始まるとき、または先頭で後ろに付属語 (<see cref="UserWordTrailers"/>) でないかなが続くときだけ (要件 043。先頭の語 + 付属語だけなら、文節の一部だけを覆うことはないので呼ばない)。
    /// 例外 (要件 044): Space で変換するとき (<see cref="_offerEngineClause"/>) と、語 + 付属語の変換を学習してあるときは、語 + 付属語だけでも全体を呼ぶ。
    /// 前者は、登録語が割ったエンジンの文節 (しゅうさん → 集散) を、登録語の文節の候補の 2 番目に出す (<see cref="Clause.Longer"/>) ため。後者は、一度選んだ 集散 を次から先に出すため。
    /// 結果はキャッシュ付きの ConvertWithEngine と同じなので、同じ読みは打つたびにまた変換しない。
    /// 変換エンジンが文節に区切れなかったとき (ConvertClauses が null) は、文節の頭が分からないので、何も変えずに元の語の割り当てを返す。
    /// 使う語が 1 つも残らなければ、変換エンジンの結果 (wholeByEngine) をそのまま返す。
    /// </summary>
    private List<(string Reading, string? Word)> AlignUserWords(string kana, List<(string Reading, string? Word)> pieces, out List<Clause>? wholeByEngine,
        out Dictionary<int, (string Reading, string Text)> longerAt, bool fullCandidates = true)
    {
        wholeByEngine = null;
        longerAt = [];
        if (_options.UserDictionary is not { } dictionary) return pieces;
        var position = 0;
        var inside = false;
        foreach (var (reading, word) in pieces)
        {
            // 短い語は、途中から始まるとき (position > 0) に加え、先頭でも、後ろに助詞でないかなが続くなら、エンジンの文節の読みの一部だけを覆うことがある (要件 043)
            if (word is not null && UserWordMoraCount(reading) < InsideClauseMinReadingLength && dictionary.IsUserReading(reading)
                && (position > 0 || !UserWordTrailers.Contains(kana[(position + reading.Length)..]) || _offerEngineClause || HasLearnedWithTrailer(reading, kana[(position + reading.Length)..]))) inside = true;
            position += reading.Length;
        }
        if (!inside) return pieces;
        var engine = ConvertWithEngine(kana, out var failed, fullCandidates);
        // 失敗した変換は、読み全体を 1 文節にした結果 (文節の頭が位置 0 だけ) なので、使うと先頭以外の語が全部落ちる
        if (failed || string.Concat(engine.Select(c => c.Reading)) != kana) return pieces;
        var starts = new HashSet<int>();
        var clauseAt = new Dictionary<int, string>();
        var clauseTextAt = new Dictionary<int, string>();
        for (int i = 0, offset = 0; i < engine.Count; offset += engine[i].Reading.Length, i++) { starts.Add(offset); clauseAt[offset] = engine[i].Reading; clauseTextAt[offset] = engine[i].Text; }
        var aligned = new List<(string Reading, string? Word)>();
        position = 0;
        foreach (var (reading, word) in pieces)
        {
            var keep = word is not null && (UserWordMoraCount(reading) >= InsideClauseMinReadingLength || !dictionary.IsUserReading(reading)
                || (starts.Contains(position) && !CoversOnlyPartOfClause(reading, clauseAt[position]) && !IsLearnedEngineClause(reading, clauseAt[position])));
            // 登録語が変換エンジンの文節 (語 + 付属語) を割ったときは、エンジンの文節の変換を候補の 2 番目に出せるよう覚えておく (要件 044)。
            // 付属語がかなのまま (秋が) なら、登録語 + 助詞と同じ意味なので足さない
            if (keep && word is not null && UserWordMoraCount(reading) < InsideClauseMinReadingLength && dictionary.IsUserReading(reading) && starts.Contains(position)
                && clauseAt[position] is var whole && whole.Length > reading.Length && whole.StartsWith(reading, StringComparison.Ordinal)
                && !clauseTextAt[position].EndsWith(whole[reading.Length..], StringComparison.Ordinal) && clauseTextAt[position] != whole)
                longerAt[position] = (whole, clauseTextAt[position]);
            // 使わない語の読みは、前後の変換エンジンに渡す部分とつなげる
            if (!keep && aligned.Count > 0 && aligned[^1].Word is null) aligned[^1] = (aligned[^1].Reading + reading, null);
            else aligned.Add(keep ? (reading, word) : (reading, null));
            position += reading.Length;
        }
        if (aligned.All(p => p.Word is null)) wholeByEngine = engine;
        return aligned;
    }

    /// <summary>
    /// 登録した語の後ろに付いてよいかな (<see cref="CoversOnlyPartOfClause"/>)。助詞・「だ」など (<see cref="CandidateDictionary.Endings"/>) に、
    /// 名前に付く敬称 (さん・くん・ちゃん・さま) と、よく続く付属語 (だけ・だった・でした・のこと・ですか・でも・ので・には・では・との・だよ) を足したもの。
    /// 「する」は足さない (しょうする → 称する・ゆうする → 有する のように、短い読みで始まる動詞の語幹と区別できないので)。
    /// 得: 名前 + 敬称・付属語 (しゅうさん・しゅうだった) で登録語が使われる。損: 足した語と同じ読みの普通の語 (しゅうさん → 集散) は、登録語 + さん になる。
    /// </summary>
    private static readonly HashSet<string> UserWordTrailers = new(CandidateDictionary.Endings, StringComparer.Ordinal)
    {
        "さん", "くん", "ちゃん", "さま", "だけ", "だった", "でした", "のこと", "ですか", "でも", "ので", "には", "では", "との", "だよ",
    };

    /// <summary>
    /// 短いユーザーの語 (読み word) が、変換エンジンの文節 (読み clause。同じ位置から始まる) の読みの先頭の一部だけを覆い、残りが助詞など
    /// (<see cref="UserWordTrailers"/>) でないとき true。そのときは、その語は使わない (要件 043)。
    /// しゅう → 秋 を登録していると、エンジンが ごみを|しゅうしゅうする と区切るとき、文節の頭の しゅう に 秋 が入って、残りが しゅうする → 週する になっていた
    /// (ごみを秋週する)。しゅう|が・しゅう|の|いえ のように、語と助詞、または語だけの文節 (しゅうが・しゅう) なら使う。
    /// 得: 登録した短い読みで始まる別の語 (しゅうしゅう・しゅうかん・しゅうちゅう) の文節が壊れない。
    /// 損: 登録語 + 助詞でも、エンジンが表にない付属語 (しゅうだった など) を含めて 1 文節にしたときは使われない (Shift+←→ で区切り直せば候補から選べる)。
    /// 語が複数の文節にまたがるとき (clause が語より短い)・語の読みと文節の頭が違うときは、今までどおり使う。
    /// </summary>
    /// <summary>Space で変換しているあいだ true (<see cref="Clause.Longer"/> を作るために、登録語 + 付属語でも変換エンジンの文節を調べる)。</summary>
    private bool _offerEngineClause;

    /// <summary>
    /// 登録語 + 付属語の文節 (しゅうさん) の変換を、前に選び直して学習していれば true (要件 044)。そのときは登録語で割らず、エンジンの文節 (学習した変換) を使う。
    /// 得: 一度 集散 を選べば、次からは Space 1 回で 集散。損: 学習した後に名前 + さん にしたいときは、文節を縮めて登録語の文節を出す。
    /// </summary>
    private bool IsLearnedEngineClause(string word, string clause) =>
        clause.Length > word.Length && clause.StartsWith(word, StringComparison.Ordinal) && _options.History?.Get(clause) is not null;

    private bool HasLearnedWithTrailer(string word, string rest) =>
        _options.History is { } history && UserWordTrailers.Any(t => rest.StartsWith(t, StringComparison.Ordinal) && history.Get(word + t) is not null);

    private static bool CoversOnlyPartOfClause(string word, string clause) =>
        clause.Length > word.Length && clause.StartsWith(word, StringComparison.Ordinal) && !UserWordTrailers.Contains(clause[word.Length..]);

    /// <summary>
    /// 単位・英単語・登録した語のすぐ後ろの助詞 (5kg|だけ) の答え (要件 144)。parts (今の答え) のままでよければ null。
    /// 変換エンジンは前に語があることを知らず、単独の語 (竹) と答える。読みの頭に英字を 1 文字付けて頼み直すと、語の後ろの助詞と読む。
    /// 頼み直した答えは、決めた助詞で始まるときだけ使う (いつも使うと、早く起きる → は約起きる のように、関係のない文が崩れる)。決まりは <see cref="TypedWordFollower"/>。
    /// Zenzai が ON のときは、変換エンジンが前の文字を見て答えるので、助詞は直さない。版・用・付き など (<see cref="ConvertSuffixAfterWord"/>) と、ようで・ようも (<see cref="SuffixAfterWord.IsUseAfterLetters"/>) だけを見る。
    /// </summary>
    /// <param name="typedBefore">変換する読みのすぐ前の文字。</param>
    /// <param name="context">parts を頼んだときの文脈。Zenzai が ON のときだけ使う。</param>
    /// <param name="follower">1 つ目の文節が助詞と決まったときの、その決まり。</param>
    private IReadOnlyList<ConversionClause>? ConvertAfterTypedWord(string kana, IReadOnlyList<ConversionClause> parts, string typedBefore, string? context, out TypedWordFollower? follower)
    {
        follower = null;
        var before = TypedWordFollower.Before(typedBefore);
        if (before == TypedWord.None || parts.Count == 0) return null;
        // 答えは、見える形で比べる: 助詞だけの文節 (間で) は、後の決まり (Particles) で かな (まで) になる
        static string Shown(IEnumerable<ConversionClause> clauses) => string.Concat(clauses.Select(c => Particles.Contains(c.Reading) ? c.Reading : c.Text));
        var shown = Shown(parts);
        if (_options.WideConversionContext() && _registeredBefore is null && char.IsAsciiLetter(typedBefore[^1]) && SuffixAfterWord.IsUseAfterLetters(shown)
            && parts[0] is { } first && first.Reading.StartsWith("よう", StringComparison.Ordinal) && first.Text.StartsWith("よう", StringComparison.Ordinal))
        {
            return [new ConversionClause(first.Reading, "用" + first.Text["よう".Length..]), .. parts.Skip(1)];
        }
        if (_options.WideConversionContext()) return ConvertSuffixAfterWord(kana, shown, typedBefore, context, zenzai: true);
        if (TypedWordFollower.Find(kana, shown, before) is not { } found) return ConvertSuffixAfterWord(kana, shown, typedBefore, null, zenzai: false);
        if (found.IsAnswer(shown))
        {
            follower = found;
            return null;
        }
        if (found.KeepsShown(shown, before)) return null;
        if (EngineClauses(TypedWordHead + kana, null) is not { } asked || WithoutHead(asked, TypedWordHead) is not { Count: > 0 } answer) return null;
        if (!found.Accepts(Shown(answer), shown, before)) return null;
        follower = found;
        return answer;
    }

    /// <summary>
    /// 登録した語・英単語のすぐ後ろの さん・様・版・用 など (香坂|さんは) の答え (要件 152)。今の答え (shown) のままでよければ null。
    /// 頼み方は <see cref="ConvertAfterTypedWord"/> と同じで、読みの頭に語を付けて頼み直す。決まりは <see cref="SuffixAfterWord"/>。
    /// 覚えた変換 (自分で選んだ 山は) は、今までどおり先に出す。
    /// </summary>
    private IReadOnlyList<ConversionClause>? ConvertSuffixAfterWord(string kana, string shown, string typedBefore, string? context, bool zenzai)
    {
        if (SuffixAfterWord.Find(kana, shown, _registeredBefore, typedBefore, zenzai) is not { } suffix) return null;
        var head = suffix.HeadFor(zenzai);
        // 文脈も同じものを渡す: 渡さないと、後ろの同音異義語が変わる (月からの講演で → 付きからの公演で)
        var asked = context is null ? EngineClauses(head.Reading + kana, null) : ConvertWithContext(head.Reading + kana, context);
        if (asked is null || WithoutHead(asked, head.Reading, head.Text) is not { Count: > 0 } answer) return null;
        if (!suffix.Accepts(string.Concat(answer.Select(c => c.Text)), zenzai)) return null;
        return suffix.MayBePlaceName && _registeredBefore is { } word && EngineClauses(word.Reading + kana, null) is { } whole
            && SuffixAfterWord.IsPlaceName(string.Concat(whole.Select(c => c.Text)), shown, word) ? null : answer;
    }

    /// <summary>頼み直すときに、読みの頭に付ける字。打った語をそのまま付けると、数字で終わる語 (h264・iphone15) の後ろで 岳・子か になるので、いつも同じ英字にする。</summary>
    private const string TypedWordHead = "A";

    /// <summary>
    /// 読み head (字は headText。省くと head と同じ) を付けて頼んだ答えから、head の分を外す (Aだけ=Aだけ → だけ=だけ、A=A|しかない=しかない → しかない=しかない、たなかしは=田中氏は → しは=氏は)。
    /// head が別の字に変わっていて外せなければ null。
    /// </summary>
    private static List<ConversionClause>? WithoutHead(IReadOnlyList<ConversionClause> clauses, string head, string? headText = null)
    {
        headText ??= head;
        if (clauses.Count == 0) return null;
        var first = clauses[0];
        var text = NormalizeHalfWidth(first.Text, first.Reading);
        if (!first.Reading.StartsWith(head, StringComparison.Ordinal) || !text.StartsWith(headText, StringComparison.Ordinal)) return null;
        // 頭だけの文節なら捨てる
        if (first.Reading.Length == head.Length) return text.Length == headText.Length ? [.. clauses.Skip(1)] : null;
        return [new ConversionClause(first.Reading[head.Length..], text[headText.Length..]), .. clauses.Skip(1)];
    }

    /// <summary>
    /// 数字のすぐ後ろの数えることば (1,980|えん) の答え (要件 149)。parts (今の答え) のままでよければ null。
    /// <see cref="ConvertAfterTypedWord"/> と同じ考えで、読みの頭に数字を付けて頼み直し、数えることばとして読めるときだけ使う。決まりは <see cref="CounterAfterNumber"/>。
    /// Zenzai が ON でも、1,980えん・1,000兼 のような誤りが残るので、頼み直す。
    /// </summary>
    /// <param name="context">parts を頼んだときの文脈。</param>
    private IReadOnlyList<ConversionClause>? ConvertAfterNumber(string kana, IReadOnlyList<ConversionClause> parts, string? context)
    {
        var kind = CounterBefore(_typedBefore);
        if (!CounterAfterNumber.Asks(kana, parts, kind, _options.WideConversionContext())) return null;
        var asked = context is null ? EngineClauses(CounterAfterNumber.Head + kana, null) : ConvertWithContext(CounterAfterNumber.Head + kana, context);
        return asked is not null && WithoutHead(asked, CounterAfterNumber.Head) is { Count: > 0 } answer && CounterAfterNumber.Accepts(parts, answer, kind) ? answer : null;
    }

    /// <summary>数量の数字のすぐ後ろの 万・億・兆 + 助詞の文節を直した文節 (要件 155)。変換エンジンには頼まない。決まりは <see cref="WordAfterNumber.Scale"/>。</summary>
    private IReadOnlyList<ConversionClause> ScalesAfterNumber(string kana, IReadOnlyList<ConversionClause> parts)
    {
        List<ConversionClause>? result = null;
        var start = 0;
        for (var i = 0; i < parts.Count; start += parts[i].Reading.Length, i++)
        {
            var (reading, text) = (parts[i].Reading, parts[i].Text);
            // 数字と 1 つの文節になっていることもある (3まんまで)
            var digits = reading.TakeWhile(char.IsAsciiDigit).Count();
            if (text.Length < digits) continue;
            if (WordAfterNumber.Scale(reading[digits..], text[digits..], i + 1 < parts.Count ? parts[i + 1].Text : "") is not { } scale) continue;
            if ((CounterBefore(_typedBefore + kana[..(start + digits)]) & NumberKind.Amount) == 0) continue;
            result ??= [.. parts];
            result[i] = new ConversionClause(reading, text[..digits] + scale);
        }
        return result ?? parts;
    }

    /// <summary>
    /// 登録した語で割った読み (pieces) から、数量の数字のすぐ後ろの数えることばに当たった語 (3|健|と) を外す (要件 155)。外した語は、前後の読みとつなげて変換エンジンに渡す。
    /// 外すのは、読みが数えることばとちょうど同じで、すぐ後ろが敬称でなく、変換エンジンの答えが数えることば (3|件と) のときだけ。
    /// 先に確定した数字の後ろでは外さない (名前が続くこともあり、見分けられない)。
    /// </summary>
    /// <param name="yielded">外した語。鍵は読みの中の位置。</param>
    private List<(string Reading, string? Word)> WithoutWordsAfterNumber(string kana, List<(string Reading, string? Word)> pieces, bool fullCandidates, out Dictionary<int, (string Reading, string Text)> yielded)
    {
        yielded = [];
        List<Clause>? engine = null;
        var end = 0;
        foreach (var (reading, word) in pieces)
        {
            var start = end;
            end += reading.Length;
            if (word is null || !WordAfterNumber.IsCounterReading(reading) || WordAfterNumber.StartsWithPersonName(kana[start..]) || (CounterBefore(_typedBefore + kana[..start]) & NumberKind.Amount) == 0) continue;
            engine ??= ConvertWithEngine(kana, fullCandidates);
            var at = 0;
            var clause = engine.FirstOrDefault(c => (at += c.Reading.Length) - c.Reading.Length == start);
            if (clause is not null && clause.Reading.StartsWith(reading, StringComparison.Ordinal) && WordAfterNumber.Yields(clause.Reading, clause.Text, word + clause.Reading[reading.Length..])) yielded[start] = (reading, word);
        }
        if (yielded.Count == 0) return pieces;
        var result = new List<(string Reading, string? Word)>();
        end = 0;
        foreach (var (reading, word) in pieces)
        {
            var kept = yielded.ContainsKey(end) ? null : word;
            end += reading.Length;
            if (kept is null && result.Count > 0 && result[^1].Word is null) result[^1] = (result[^1].Reading + reading, null);
            else result.Add((reading, kept));
        }
        return result;
    }

    /// <summary>
    /// すぐ前の文字 (before) が、覚えた変換より数えることばを優先する数字で終わるか (要件 155): 整数・小数・量の範囲。先に確定した整数・小数も含む (西暦は除く)。
    /// 分数 (1/2) と月日に見える小数 (12.25) は、日付のことがある (1/2健と会う) ので含まない。
    /// </summary>
    private bool LearnedYieldsAfter(string before) =>
        CounterBefore(before) is not (NumberKind.None or NumberKind.Year) && (CounterAfterNumber.Before(before, committed: false) & NumberKind.Amount) != 0;

    /// <summary>候補の 2 番目に text を置く。候補の一覧を広げても、変換エンジンの候補の後ろに回さない。Delete で外した語は出さない。</summary>
    private void OfferSecond(Clause clause, string text)
    {
        if (clause.Text == text || _hiddenConversions.Contains(clause.Reading, text)) return;
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), text);
        (clause.Raised ??= []).Add(text);
    }

    /// <summary>すぐ前の文字 (before) の、終わりの数字の種類。すべて確定済みの文字なら、量とは限らない (iOS 18 この問題)。</summary>
    private NumberKind CounterBefore(string before) => CounterAfterNumber.Before(before, committed: before == PrecedingWordText);

    /// <summary>
    /// 計算の言葉 (かける・わる …) で始まる文節の読み。前に数字が付いていてもよい (3かける)。後ろには何が続いてもよい
    /// (azooKey は 3|かける4は12 のように、かけるの後ろの数字と助詞まで 1 つの文節にする)。
    /// </summary>
    [GeneratedRegex(@"^(?<a>(?:[0-9０-９]+(?:[.．][0-9０-９]+)?)?)(?<op>かける|わる|たす|ひく|ぷらす|まいなす|いこーる)(?<rest>.*)$", RegexOptions.Singleline)]
    private static partial Regex MathOperator();

    private static bool IsDigit(char c) => char.IsAsciiDigit(c) || c is >= '０' and <= '９';

    private static readonly char[] MathSymbols = ['×', '÷', '+', '＋', '-', '－', '−', '=', '＝'];

    /// <summary>
    /// 数字のすぐ後ろの計算の言葉の文節に、記号の候補を足す (3かける4 → 3×4、1たす1 → 1+1: 本家 #321・#293)。
    /// かける・わる は、前が数字で、後ろが数字か文の終わりのときだけ記号を最初の候補にする (その文字列を返す)。
    /// 後ろに言葉が続く (3かける人、10わるい) ときは動詞なので動かさない。
    /// たす・ひく などは動詞 (足す・引く) のことも多いので、2 番目の候補に足すだけ (null を返す)。変換エンジンの一覧の後ろに回らないよう、印を付ける (<see cref="Clause.Raised"/>)。
    /// 5分かける・3時間かける のように、数字と かける の間に単位があれば前が数字ではないので何もしない。
    /// + - = の全角・半角は、前の数字に合わせる。
    /// </summary>
    private string? AddMathSymbol(List<Clause> clauses, int i)
    {
        var clause = clauses[i];
        if (clause.IsEnglish || clause.Candidates.Count == 0 || MathOperator().Match(clause.Reading) is not { Success: true } match) return null;
        var digits = match.Groups["a"].Value;
        var rest = match.Groups["rest"].Value;
        var before = digits.Length > 0 ? digits : i > 0 ? clauses[i - 1].Text : PrecedingForConversion ?? "";
        if (before.Length == 0 || !IsDigit(before[^1])) return null;
        // 数字の前が英字 (mp3・A4) なら、数ではなく名前の一部
        var start = before.Length;
        while (start > 0 && (IsDigit(before[start - 1]) || before[start - 1] is '.' or '．')) start--;
        if (start > 0 && char.IsAsciiLetter(before[start - 1])) return null;
        var op = match.Groups["op"].Value;
        // 後ろが数字で始まるか、文の終わりか (かける人・わるい・かけるなら のように言葉が続くなら動詞)
        var numeric = rest.Length > 0 ? IsDigit(rest[0])
            : i + 1 < clauses.Count ? clauses[i + 1].Text is [var head, ..] && IsDigit(head)
            : _followingText is not [var following, ..] || !char.IsLetter(following);
        if (!numeric) return null;
        var full = !char.IsAsciiDigit(before[^1]);
        var symbol = op switch
        {
            "かける" => "×",
            "わる" => "÷",
            "たす" or "ぷらす" => full ? "＋" : "+",
            "ひく" or "まいなす" => full ? "－" : "-",
            _ => full ? "＝" : "=",
        };
        // 変換エンジンの文字列のうち、動詞の部分 (掛ける・書ける・悪) だけを記号にする。後ろの数字・助詞 (4は12) はそのまま
        var engine = clause.Candidates[0];
        var lead = 0;
        if (digits.Length > 0) while (lead < engine.Length && (IsDigit(engine[lead]) || engine[lead] is '.' or '．')) lead++;
        var tailStart = rest.Length == 0 ? engine.Length : lead;
        while (tailStart < engine.Length && !IsDigit(engine[tailStart])) tailStart++;
        var tail = rest.Length == 0 ? "" : tailStart < engine.Length ? engine[tailStart..] : rest;
        var text = engine[..lead] + symbol + tail;
        if (op is "かける" or "わる") return text;
        // たす・ひく: 変換エンジンがすでに記号を最初にしていれば足さない
        if (engine.IndexOfAny(MathSymbols) >= 0) return null;
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), text);
        (clause.Raised ??= []).Add(text);
        return null;
    }

    /// <summary>計算の言葉の文節で、記号の候補 (×、+) を選んだか。学習しない (覚えると 電話をかける まで × になる)。</summary>
    private static bool IsMathSymbolChoice(Clause clause) =>
        MathOperator().Match(clause.Reading) is { Success: true } match && (match.Groups["rest"].Value is not [var head, ..] || IsDigit(head))
        && clause.Text.IndexOfAny(MathSymbols) >= 0;

    /// <summary>する の活用 (した・して・しない・しよう・したい …) で始まる読み。</summary>
    private static readonly string[] SuruForms = ["する", "すれ", "した", "して", "しま", "しな", "しよ", "しと", "しちゃ", "しろ", "され", "させ", "せず"];

    /// <summary>英単語の後ろの、する の活用の文節を、変換エンジンが漢字で始めた (した → 下、したい → 死体、しよう → 使用)。</summary>
    private static bool IsSuruAfterEnglish(Clause clause) =>
        SuruForms.Any(clause.Reading.StartsWith) && clause.Text.Length > 0 && !IsKana(clause.Text[0]) && clause.Text != clause.Reading;

    private static readonly HashSet<char> SentencePunctuation = ['、', '。', '，', '．', ',', '.', '！', '？', '!', '?', '…', '‥', '「', '」', '(', ')', '（', '）', ' ', '　'];

    /// <summary>
    /// 文節が「え」だけ (後ろに記号が付いていてもよい) で、文の頭か記号の後ろにあり、後ろが記号か文の終わりか。
    /// こういう「え」は聞き返し・驚き (え、しらん) で、絵 や 得 ではない。
    /// </summary>
    private bool IsInterjection(List<Clause> clauses, int i)
    {
        var reading = clauses[i].Reading;
        if (reading.Length == 0 || reading[0] != 'え' || !reading.Skip(1).All(SentencePunctuation.Contains) || clauses[i].Text == reading) return false;
        var before = i > 0 ? clauses[i - 1].Text : PrecedingForConversion ?? "";
        if (before.Length > 0 && !SentencePunctuation.Contains(before[^1])) return false;
        if (reading.Length > 1) return true;
        return i + 1 == clauses.Count || clauses[i + 1].Text is [var next, ..] && SentencePunctuation.Contains(next);
    }

    /// <summary>
    /// 小書きのかな (ぃ ぇ ゃ …) で始まる文節は前の文節とつなげる。小書きのかなから始まる語は無いので、
    /// 変換エンジンの知らない語を区切り間違えたもの (こうぃ → 光|ぃ)。つなげた読みは、その文節だけで変換し直す
    /// (こうぃ → コウィ。wi で打っていれば こゐ も候補に出る)。
    /// </summary>
    private IReadOnlyList<ConversionClause> JoinSmallKana(IReadOnlyList<ConversionClause> parts)
    {
        if (!parts.Skip(1).Any(p => p.Reading.Length > 0 && SmallKana.Contains(p.Reading[0]))) return parts;
        var joined = new List<ConversionClause>();
        foreach (var part in parts)
        {
            if (joined.Count > 0 && part.Reading.Length > 0 && SmallKana.Contains(part.Reading[0]))
            {
                var reading = joined[^1].Reading + part.Reading;
                // 変換しても漢字の後ろに小書きのかなが残る (光ぃ) なら、カタカナ (コウィ) にする。
                var text = Convert(reading);
                if (Enumerable.Range(1, Math.Max(0, text.Length - 1)).Any(i => SmallKana.Contains(text[i]) && !IsKana(text[i - 1]))) text = CompositionText.ToKatakana(reading);
                joined[^1] = new ConversionClause(reading, text);
            }
            else joined.Add(part);
        }
        return joined;
    }

    private const string SmallKana = "ぁぃぅぇぉゃゅょゎァィゥェォャュョヮ";

    private static bool IsKana(char c) => c is (>= 'ぁ' and <= 'ゖ') or (>= 'ァ' and <= 'ヺ') or 'ー';

    private void Prefer(Clause clause, string text)
    {
        // 変換中の Delete で外した語は、文脈ルール・履歴・エンジンの元の区切りが選んでも、先頭に戻さない (要件 072)
        if (_hiddenConversions.Contains(clause.Reading, text)) return;
        clause.BeforePreferred ??= clause.Candidates.FirstOrDefault();
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(0, text);
        clause.Index = 0;
    }

    /// <summary>英語の区間のすぐ後ろの読みを変換した文節なら (afterEnglish)、最初の文節に印を付ける (<see cref="Clause.AfterEnglish"/>)。渡した一覧をそのまま返す。</summary>
    private static List<Clause> MarkAfterEnglish(List<Clause> clauses, bool afterEnglish)
    {
        if (!afterEnglish || clauses.Count == 0) return clauses;
        clauses[0].AfterEnglish = true;
        KeepDigitsAfterEnglish(clauses[0]);
        return clauses;
    }

    /// <summary>
    /// 英語の区間のすぐ後ろの数字 (file1 の 1) は、数字だけを変換して覚えた字 (1 → ①) と文脈の規則で、1 番目を替えない (要件 141)。
    /// 替える前の 1 番目 (打ったままの数字) に戻し、覚えた字は 2 番目にする。替えていないとき (覚えていない人) は、何もしない。
    /// 損: STEP① のように、英字の後ろにわざと丸数字を付ける人は、毎回選ぶことになる。
    /// 見えている英字では決めない: かなで打った語の変換結果 (①|Excelで) や、確定済みの英字・固定した文節の後ろまで広げると、箇条書きの ① が 1 になる。
    /// </summary>
    private static void KeepDigitsAfterEnglish(Clause clause)
    {
        if (!clause.IsDigitsAfterEnglish || clause.BeforePreferred is not { } first) return;
        (clause.Raised ??= []).Add(clause.Text);
        clause.Candidates.Remove(first);
        clause.Candidates.Insert(0, first);
    }

    /// <summary>
    /// 変換エンジンは読みの中の英数字を全角にする (2025ねん → ２０２５年、sだけが → ｓだけが) ので、
    /// 半角で打った数字・英字は半角に戻す。読みに半角の英数字が無ければ (全角を選んだ候補など) そのまま。
    /// </summary>
    internal static string NormalizeHalfWidth(string converted, string reading)
    {
        var digits = reading.Any(char.IsAsciiDigit);
        var letters = reading.Any(char.IsAsciiLetter);
        if (!digits && !letters) return converted;
        var chars = converted.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (digits && chars[i] is >= '０' and <= '９') chars[i] = (char)(chars[i] - 0xFEE0);
            else if (letters && chars[i] is >= 'Ａ' and <= 'Ｚ' or >= 'ａ' and <= 'ｚ') chars[i] = (char)(chars[i] - 0xFEE0);
        }
        return new string(chars);
    }

    /// <summary>
    /// 数字のすぐ後ろの , (きょうは100,) で終わる入力の最後の文節の候補の末尾 , を、設定に従う読点にする (要件 081)。
    /// 候補を作るすべての経路 (変換の開始・文節の伸縮・引き直し) から呼ぶ。最後の文節でなければ呼ばない。
    /// </summary>
    private void ApplyTrailingNumberCommaMark(Clause clause)
    {
        if (clause.IsEnglish || _text.TrailingNumberCommaMark is not { } mark || !clause.Reading.EndsWith(',')) return;
        clause.Candidates = Distinct([.. clause.Candidates.Select(c => c.EndsWith(',') ? c[..^1] + mark : c)]);
    }

    /// <summary>読みが , で終わり、語がその , を読点 (、 ，) に置き換えただけのもの (100, → 100、)。読点は設定で変わるので、覚えない。</summary>
    private static bool IsTrailingCommaMarkChoice(Clause clause) =>
        clause.Reading.EndsWith(',') && clause.Text.Length == clause.Reading.Length && clause.Text[^1] is '、' or '，' &&
        clause.Text.AsSpan(0, clause.Text.Length - 1).SequenceEqual(clause.Reading.AsSpan(0, clause.Reading.Length - 1));
}
