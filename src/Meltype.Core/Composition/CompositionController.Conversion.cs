// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;

namespace Meltype.Composition;

// 変換エンジンの呼び出し: 読みの区切り・キャッシュ・渡す文脈・ライブ変換。
public sealed partial class CompositionController
{
    /// <summary>学習が終わっていれば、変換結果のキャッシュを捨てる (学習の前の結果を使い続けないため)。</summary>
    private void DropCachesIfLearned()
    {
        var generation = Volatile.Read(ref _learnGeneration);
        if (generation == _cacheGeneration) return;
        _conversionCache.Clear();
        _liveCache.Clear();
        _cacheGeneration = generation;
    }

    /// <summary>
    /// ユーザー辞書の読みが含まれていれば、その部分は登録した単語の文節にし、残りだけを変換エンジンで変換する
    /// (きごうとうふくめ → 記号等|含め)。含まれていなければ普通に変換する。
    /// ユーザーが登録した語のうち短い語が、変換エンジンの文節の途中から始まるときは、その語は使わない (<see cref="AlignUserWords"/>)。
    /// </summary>
    private List<Clause> ConvertJapanese(string kana) => ConvertJapaneseCore(kana, fullCandidates: true);

    private List<Clause> ConvertJapaneseCore(string kana, bool fullCandidates)
    {
        // 日付の言い方をまとめた形 (JoinDateReading) で直して覚えた字 (こんげつまつ → 今月末) は、ライブ変換・← → で始めた変換・記号の付いた形でも、読み全体で使う。
        // 経路で分けると、見えていた字がキーを押したときに変わる (要件 170)
        if (UtilityCandidates.IsDateReading(kana, _options.Now()) && _options.History?.Get(kana) is { } whole && !_hiddenConversions.Contains(kana, whole))
            return fullCandidates ? JoinDateReading(kana, ConvertJapaneseParts(kana, fullCandidates)) : [new Clause(kana, false, [whole])];
        return ConvertJapaneseParts(kana, fullCandidates);
    }

    private List<Clause> ConvertJapaneseParts(string kana, bool fullCandidates)
    {
        // ローマ字として読めずに残った英字 (こほぃc の c) と半角の記号 (... @) は、変換エンジンに渡すと別の記号 (© ．．． ＠) にされるので、
        // そのままの文節にする。数字は、記号・英字とつながっていればそのまま (3.0 の 3 を 1 文字だけ渡すと ❸ にされる)、
        // それ以外は変換エンジンに渡す (2026ねん → 2026年)。
        var keep = new bool[kana.Length];
        for (var i = 0; i < kana.Length; i++) keep[i] = kana[i] is >= '!' and <= '~' && !char.IsAsciiDigit(kana[i]);
        for (var i = 0; i < kana.Length; i++)
        {
            if (!char.IsAsciiDigit(kana[i])) continue;
            var end = i;
            while (end < kana.Length && char.IsAsciiDigit(kana[end])) end++;
            var touches = (i > 0 && keep[i - 1]) || (end < kana.Length && keep[end]);
            for (var k = i; k < end; k++) keep[k] = touches;
            i = end - 1;
        }
        if (keep.Any(k => k))
        {
            var result = new List<Clause>();
            var start = 0;
            for (var i = 1; i <= kana.Length; i++)
            {
                if (i < kana.Length && keep[i] == keep[start]) continue;
                var run = kana[start..i];
                if (keep[start]) result.Add(new Clause(run, false, fullCandidates ? Distinct([run, .. _options.Candidates?.Lookup(run) ?? [], CompositionText.ToFullWidth(run)]) : [run]));
                else
                {
                    // 英字・記号つきの数字のすぐ後ろ (5kg|だけ) には、前に語があることを伝える (要件 144)
                    var before = _typedBefore + kana[..start];
                    result.AddRange(WithTypedBefore(before, () => WithoutRightContext(i < kana.Length, () => ConvertJapaneseCore(run, fullCandidates))));
                }
                start = i;
            }
            return result;
        }
        if (_options.UserDictionary?.Split(kana) is not { } pieces) return ConvertWithEngine(kana, fullCandidates);
        pieces = WithoutWordsAfterNumber(kana, pieces, fullCandidates, out var yielded);
        var converted = ConvertPieces(kana, pieces, fullCandidates);
        if (!fullCandidates || yielded.Count == 0) return converted;
        // 数えることばに譲った登録語 (3|件と の 健と) は、候補の 2 番目に残す
        var offset = 0;
        foreach (var clause in converted)
        {
            if (yielded.TryGetValue(offset, out var word) && clause.Reading.StartsWith(word.Reading, StringComparison.Ordinal)) OfferSecond(clause, word.Text + clause.Reading[word.Reading.Length..]);
            offset += clause.Reading.Length;
        }
        return converted;
    }

    /// <summary>登録した語で割った読み (pieces) を、文節にする。語の部分は登録した語、残りは変換エンジンの答え。</summary>
    private List<Clause> ConvertPieces(string kana, List<(string Reading, string? Word)> pieces, bool fullCandidates)
    {
        if (pieces.All(p => p.Word is null)) return ConvertWithEngine(kana, fullCandidates);
        pieces = AlignUserWords(kana, pieces, out var wholeByEngine, out var longerAt, fullCandidates);
        if (wholeByEngine is not null) return wholeByEngine;
        var clauses = new List<Clause>();
        var registered = new List<Clause>();
        var at = 0;
        RegisteredWord? registeredBefore = null;
        foreach (var (reading, word) in pieces)
        {
            var start = at;
            at += reading.Length;
            if (word is not null) registeredBefore = new RegisteredWord(reading, word);
            if (word is null)
            {
                // 登録語で割った途中の部分の右は、続きの読み (入力欄の後ろの文字ではない)。登録語のすぐ後ろ (食事|だけ・香坂|さん) には、前に語があることを伝える (要件 144・152)
                clauses.AddRange(WithTypedBefore(start == 0 ? _typedBefore : AfterRegisteredWord, () => WithoutRightContext(at < kana.Length, () => ConvertWithEngine(reading, fullCandidates)), registeredBefore));
                continue;
            }
            var clause = fullCandidates || _hiddenConversions.Contains(reading, word)
                ? JapaneseClause(reading, word)
                : new Clause(reading, false, Distinct(word) is { Count: > 0 } single ? single : [reading]);
            if (fullCandidates && longerAt.TryGetValue(start, out var longer))
            {
                clause.Longer = longer;
                clause.Candidates.Remove(longer.Text);
                clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), longer.Text);
            }
            clauses.Add(clause);
            registered.Add(clause);
        }
        // 同梱の語句 (しょせん → 所詮) も、文脈の手がかり (試合 → 初戦) と学習で選び直せるようにする。
        // 変換エンジンの文節も、語句の文節を含めた前後で文脈の手がかりを見直す (甲斐性ない + こうかい → 後悔)。
        foreach (var clause in clauses)
        {
            var surrounding = (PrecedingForConversion ?? "") + string.Concat(clauses.Where(c => c != clause).Select(c => c.Text)) + (_followingText ?? "");
            var preferred = _options.ContextRules?.Choose(clause.Reading, surrounding) ?? (registered.Contains(clause) ? _options.History?.Get(clause.Reading) : null);
            if (preferred is not null) Prefer(clause, preferred);
        }
        return clauses;
    }

    /// <summary>
    /// 日本語のかなを変換エンジンで文節に区切って変換する。各文節の最初の候補は次の順で決める:
    ///   1. 文脈の手がかり辞書 (前後に 気温 があれば あつい → 暑い)
    ///   2. ユーザーが前に選び直した変換 (学習)。単位・英単語・登録した語のすぐ後ろの助詞と決めた文節では、別の語 (しか → 鹿) は使わない (要件 144)。数字のすぐ後ろの数えることばでも、別の字 (まい → 舞) は使わない (要件 155)
    ///   3. 変換エンジンの結果 (入力欄のキャレットの前の文字を文脈として渡している)
    /// </summary>
    private List<Clause> ConvertWithEngine(string kana, bool fullCandidates = true) => ConvertWithEngine(kana, out _, fullCandidates);

    /// <summary>failed は、変換エンジンが文節に区切れなかった (ConvertClauses が null を返した) ことがあったとき true。その結果は、読み全体を 1 文節にしたものになる。</summary>
    private List<Clause> ConvertWithEngine(string kana, out bool failed, bool fullCandidates = true)
    {
        failed = false;
        if (kana.Length <= ConvertChunkLength) return ConvertWithEngineOnce(kana, out failed, fullCandidates);
        // 長い読みは区切って変換する (変換エンジンの時間は読みの長さに比例するので、1 文字打つたびに全体を変換し直すと、長くなるほど重くなる)。
        // 区切りは「読みの前の部分」だけで決まるので、続きを打っても前の区切りは変わらず、前の部分の変換結果は覚えてあるものを使える。
        var clauses = new List<Clause>();
        var previous = "";
        try
        {
            var chunks = SplitForConversion(kana);
            for (var index = 0; index < chunks.Count; index++)
            {
                var chunk = chunks[index];
                // 2 つ目以降の区切りには、前の区切りの変換結果が文脈 (キャレットの前の文字) になる。
                if (previous.Length > 0) _chunkContext = (true, ContextOf(previous));
                // 右文脈 (キャレットの後ろの文字) は最後の区切りだけ。途中の区切りの右は続きの読みで、入力欄の後ろの文字ではない
                var chunkFailed = false;
                // 前の語 (5kg・香坂) のすぐ後ろは、最初の区切りだけ (要件 144・152)
                var converted = WithTypedBefore(index == 0 ? _typedBefore : "", () => WithoutRightContext(index < chunks.Count - 1, () =>
                {
                    var result = ConvertWithEngineOnce(chunk, out var f, fullCandidates);
                    chunkFailed = f;
                    return result;
                }), index == 0 ? _registeredBefore : null);
                failed |= chunkFailed;
                clauses.AddRange(converted);
                previous += string.Concat(converted.Select(c => c.Text));
            }
        }
        finally
        {
            _chunkContext = (false, null);
        }
        return clauses;
    }

    /// <summary>今変換している読みの右が、入力欄の後ろの文字ではないとき true (右文脈を渡さない)。
    /// 長い読みの途中の区切り・登録語や英字で割った途中の部分・再変換。</summary>
    private bool _notLastChunk;

    /// <summary>suppress なら、convert の間は右文脈を渡さない。入れ子でも外側の値を潰さない (外側が true ならそのまま)。</summary>
    private T WithoutRightContext<T>(bool suppress, Func<T> convert)
    {
        if (!suppress || _notLastChunk) return convert();
        _notLastChunk = true;
        try { return convert(); }
        finally { _notLastChunk = false; }
    }

    /// <summary>今変換している読みのすぐ前の文字 (要件 144)。英数字の語か登録した語で終わるときだけ、読みの頭の助詞の変換に使う (<see cref="ConvertAfterTypedWord"/>)。</summary>
    private string _typedBefore = "";

    /// <summary>登録した語のすぐ後ろを表す <see cref="_typedBefore"/>。漢字の語 (香坂) も、英字の語と同じに扱う。</summary>
    private const string AfterRegisteredWord = "A";

    /// <summary>今変換している読みのすぐ前の登録語 (要件 152)。無ければ null (英数字の語の後ろ・何も無いところ)。</summary>
    private RegisteredWord? _registeredBefore;

    /// <summary>convert の間、変換する読みのすぐ前の文字を before に、すぐ前の登録語を registered にする。</summary>
    private T WithTypedBefore<T>(string before, Func<T> convert, RegisteredWord? registered = null)
    {
        var (outer, outerRegistered) = (_typedBefore, _registeredBefore);
        (_typedBefore, _registeredBefore) = (before, registered);
        try { return convert(); }
        finally { (_typedBefore, _registeredBefore) = (outer, outerRegistered); }
    }

    /// <summary>ライブ変換と確定で、今変換している区間のすぐ前の文字 (確定済みの文字と、この入力の前の区間)。</summary>
    private string TextBeforeConverting => PrecedingWordText + _text.ConvertingAfter;

    /// <summary>
    /// すぐ前の語 (5kg) を見るときの、確定済みの文字と固定した文節。選んだ文字の再変換では、選んだ所の前の文字が分からない
    /// (<see cref="PrecedingForConversion"/> は、別の場所の直前の確定) ので、固定した文節 (再変換した iPhone に続けて打つとき) だけ。
    /// </summary>
    private string PrecedingWordText => _precedingUnknown ? FixedText : PrecedingForConversion ?? "";

    /// <summary>今の入力が、選んだ文字の再変換から始まった (<see cref="ReconvertKana"/>)。読みに戻して変換し直しても同じなので、次の入力を始めるまで変えない。</summary>
    private bool _precedingUnknown;

    /// <summary>この長さ (文字数) を超える読みは区切って変換する。</summary>
    internal const int ConvertChunkLength = 50;

    /// <summary>変換エンジンに渡す文脈を、区切りの途中だけ前の区切りの変換結果にする。</summary>
    private (bool Active, string? Text) _chunkContext;

    /// <summary>
    /// 長い読みを区切る。区切る位置は、先頭から見て決まる (後ろに文字が増えても、すでに区切った位置は動かない):
    /// 文末 (。！？) の後ろ、読点 (、) の後ろ (12 文字以上たまっていれば)、無ければ変換エンジンが文節に分けた位置 (最後の文節は窓の端で切れているので除く)、
    /// それも無ければ長さの上限。小さい ゃ ゅ ょ や っ の途中では切らない。
    /// </summary>
    private List<string> SplitForConversion(string kana)
    {
        var chunks = new List<string>();
        var start = 0;
        while (kana.Length - start > ConvertChunkLength)
        {
            var cut = -1;
            for (var i = start; i < start + ConvertChunkLength && cut < 0; i++)
            {
                if (kana[i] is '。' or '！' or '？' || kana[i] is '、' or '，' && i + 1 - start >= 12) cut = i + 1;
            }
            if (cut < 0)
            {
                var window = kana.Substring(start, ConvertChunkLength);
                var parts = EngineClauses(window, null);
                if (parts is { Count: >= 2 } && string.Concat(parts.Select(p => p.Reading)) == window)
                {
                    var length = window.Length - parts[^1].Reading.Length;
                    if (length >= ConvertChunkLength / 4) cut = start + length;
                }
            }
            if (cut < 0) cut = start + ConvertChunkLength;
            while (cut > start + 1 && cut < kana.Length && (SmallKana.Contains(kana[cut]) || kana[cut] == 'ー' || kana[cut - 1] == 'っ')) cut--;
            chunks.Add(kana[start..cut]);
            start = cut;
        }
        chunks.Add(kana[start..]);
        return chunks;
    }

    /// <summary>
    /// 同じ読み・文脈の変換エンジンの結果を覚えておく (打つたびの変換で、変わっていない前の部分をまた変換しないため)。
    /// 変換ボックスを閉じたら捨てる。いっぱいになったら、使ってから一番長いものから捨てる
    /// (今の区切りは打つたびに使うので残り、一度に全部が変換し直しになる山はできない)。
    /// </summary>
    private readonly Dictionary<(string Kana, string? Context, string? Right), (IReadOnlyList<ConversionClause> Parts, long Used)> _clauseCache = [];
    private long _clauseCacheClock;
    private const int ClauseCacheLimit = 512;

    /// <summary>right は右文脈 (<see cref="RightConversionContext"/>)。null なら今までどおり <see cref="IKanjiConverter.ConvertClauses"/> を呼ぶ。</summary>
    private IReadOnlyList<ConversionClause>? EngineClauses(string kana, string? context, string? right = null)
    {
        var rightConverter = _converter as IRightContextConverter;
        if (rightConverter is null) right = null;
        var key = (kana, context, right);
        if (_clauseCache.TryGetValue(key, out var cached))
        {
            _clauseCache[key] = (cached.Parts, ++_clauseCacheClock);
            return cached.Parts;
        }
        var parts = right is null ? _converter.ConvertClauses(kana, context) : rightConverter!.ConvertClauses(kana, context, right);
        // 失敗 (null) は覚えない: 次のキー・Space・Backspace でもう一度試せるように
        if (parts is null) return null;
        if (_clauseCache.Count >= ClauseCacheLimit)
        {
            foreach (var old in _clauseCache.OrderBy(e => e.Value.Used).Take(ClauseCacheLimit / 8).Select(e => e.Key).ToList()) _clauseCache.Remove(old);
        }
        _clauseCache[key] = (parts, ++_clauseCacheClock);
        return parts;
    }

    /// <summary>選び直した答え (要件 185)。打つたびに、変わっていない前の部分をまた比べないように覚えておく。</summary>
    private readonly Dictionary<(string Kana, string Text, string Before), IReadOnlyList<ConversionClause>?> _reordered = [];

    /// <summary>変換エンジンの答え parts を、文全体の自然さで選び直す (<see cref="CompositionOptions.Reorder"/>)。before は読みのすぐ前の語 (要件 191)。</summary>
    private IReadOnlyList<ConversionClause> Reordered(string kana, IReadOnlyList<ConversionClause> parts, string before)
    {
        if (_options.Reorder is not { } reorder) return parts;
        before = TypedWordFollower.LastWord(before);
        var key = (kana, string.Concat(parts.Select(p => p.Text)), before);
        if (!_reordered.TryGetValue(key, out var better))
        {
            if (_reordered.Count >= ClauseCacheLimit) _reordered.Clear();
            _reordered[key] = better = reorder(kana, parts, before);
        }
        return better ?? parts;
    }

    private void ClearConversionCaches()
    {
        _clauseCache.Clear();
        _reordered.Clear();
        _detector.ClearSpanCache();
    }

    private List<Clause> ConvertWithEngineOnce(string kana, bool fullCandidates = true) => ConvertWithEngineOnce(kana, out _, fullCandidates);

    private List<Clause> ConvertWithEngineOnce(string kana, out bool failed, bool fullCandidates = true)
    {
        // 文脈が無いまま「に」で始まる読みを変換すると、変換エンジンは「に」を語の頭と読む (になってしまう → 担ってしまう)。
        // 前の文脈が取れないときは、仮の文脈「これ」を付けて助詞として読ませる (これ + になってしまう → になってしまう)。
        // 「は」「で」なども助詞になりうるが、仮の文脈を付けると はしる → は知る のように崩れるので「に」だけ。
        var context = ConversionContext();
        var right = RightConversionContext();
        IReadOnlyList<ConversionClause>? Request(string? r) => context is not null
            ? ConvertWithContext(kana, context, r)
            : EngineClauses(kana, kana.Length >= 3 && kana[0] == 'に' ? "これ" : null, r);
        // 右文脈は、右文脈なしの (左文脈の比べ合いまで済んだ) 答えがかな (ひらがな・カタカナ・長音) だけのときにだけ使う
        // (要件 051 の追加。2026-12-01 リョウさんが選んだ)。049 の表では、右文脈で悪くなった 7 行はどれも右文脈なしで漢字の答えが当たっていた行で、
        // 実機でも 暑い → 熱い と悪くなった。かなだけでない答え (漢字・記号・数字・英字を含む) は変え直さず、右文脈つきの要求もしない。
        // 右文脈なしで失敗した (null) ときも右文脈つきで試す。かなだけのときは、変換エンジンへの要求が右文脈の分だけ増える (左文脈ありなら 2 回)
        var parts = Request(null);
        if (right is not null && _converter is IRightContextConverter && (parts is null || parts.Count > 0 && parts.All(c => IsKanaOnly(c.Text)))) parts = Request(right) ?? parts;
        // 文節に区切れなかったときは、全体を 1 文節にする。この 1 文節は変換エンジンの区切りではない (failed で呼び出し元に知らせる)
        failed = parts is null;
        parts ??= [new ConversionClause(kana, _converter.Convert(kana) ?? kana)];
        // 単位・英単語・登録した語のすぐ後ろの助詞は、前に語があると伝えて頼み直した答えを使う (5kg竹 → 5kgだけ。要件 144)
        TypedWordFollower? follower = null;
        var engine = parts;
        if (!failed) parts = ConvertAfterTypedWord(kana, parts, _typedBefore, context, out follower) ?? parts;
        // 数字のすぐ後ろの 円・人・個 も、同じように頼み直す (1,980塩 → 1,980円。要件 149)
        if (!failed && follower is null) parts = ConvertAfterNumber(kana, parts, context) ?? parts;
        // 頼み直した答えと、助詞で始まると決めた答え (間で直す = まで直す) は、前の語を見て決めたものなので、選び直さない
        if (!failed && follower is null && ReferenceEquals(parts, engine)) parts = Reordered(kana, parts, _typedBefore);
        // 数字のすぐ後ろの 万・億・兆 + 助詞 (3マンの → 3万の。要件 155)
        if (!failed) parts = ScalesAfterNumber(kana, parts);
        // 読み全体が補助辞書・絵文字の辞書の語 (かんがえるかお → 🤔) なら、文節に分けずに 1 つの文節にして候補を出す。
        if (parts.Count > 1 && _options.Candidates?.Contains(kana) == true)
        {
            parts = [new ConversionClause(kana, string.Concat(parts.Select(p => p.Text)))];
        }
        parts = JoinSmallKana(parts);
        var clauses = parts.Select(p =>
        {
            var normalized = NormalizeHalfWidth(p.Text, p.Reading);
            return fullCandidates || _hiddenConversions.Contains(p.Reading, normalized)
                ? JapaneseClause(p.Reading, normalized)
                : new Clause(p.Reading, false, Distinct(normalized) is { Count: > 0 } single ? single : [p.Reading]);
        }).ToList();
        var start = 0;
        for (var i = 0; i < clauses.Count; start += clauses[i].Reading.Length, i++)
        {
            var others = string.Concat(clauses.Where((_, k) => k != i).Select(c => c.Text));
            var surrounding = (PrecedingForConversion ?? "") + others + (_followingText ?? "");
            // 数字のすぐ後ろの かける・わる は × ÷ (3かける4 → 3×4)。覚えた変換より優先する。たす・ひく などは記号を候補の 2 番目に足す (本家 #321・#293)
            var math = AddMathSymbol(clauses, i);
            // 助詞と決めた文節 (16GB|しか) には、同じ読みで覚えた変換 (しか → 鹿) を使わない。使ってよい覚えた変換 (迄・紗英) は TypedWordFollower の表にある (要件 144)
            var learned = _options.History?.Get(clauses[i].Reading);
            if (i == 0 && learned is not null && follower?.PrefersLearned(learned) == false) learned = null;
            // 数字のすぐ後ろの数えることば (10|枚) には、同じ読みで覚えた別の字 (まい → 舞) を使わない。候補の 2 番目に残す (要件 155)
            var yielded = learned is not null && WordAfterNumber.Yields(clauses[i].Reading, clauses[i].Text, learned) && !WordAfterNumber.StartsWithPersonName(clauses[i].Reading) && !WordAfterNumber.StartsWithPersonName(kana[start..]) && LearnedYieldsAfter(_typedBefore + kana[..start]) ? learned : null;
            if (yielded is not null) learned = null;
            var preferred = math ?? _options.ContextRules?.Choose(clauses[i].Reading, surrounding) ?? learned;
            // 変換エンジンは、文節が「から」だけだと記号 (～) にしてしまう。記号だけの変換結果は、ひらがなの後ろに回す。
            preferred ??= IsSymbolOnly(clauses[i].Text) && clauses[i].Reading.All(c => c is >= 'ぁ' and <= 'ゖ') ? clauses[i].Reading : null;
            // 英単語に挟まれて助詞だけの文節になると、変換エンジンは漢字にしてしまう (github + に + push → 二)。助詞はかなのまま。
            preferred ??= Particles.Contains(clauses[i].Reading) && clauses[i].Text != clauses[i].Reading ? clauses[i].Reading : null;
            // カタカナの語の後ろの「っ」で始まる文節 (スパイダーマ + っ！) は、カタカナの「ッ」にする (スパイダーマッ！)。
            preferred ??= i > 0 && clauses[i].Text.StartsWith('っ') && clauses[i - 1].Text is [.., var last] && last is >= 'ァ' and <= 'ヺ' or 'ー'
                ? "ッ" + clauses[i].Text[1..] : null;
            // 文頭・記号の後ろの「え、」「え？」(聞き返し) を、変換エンジンは 得 にしてしまう (得、知らん)。かなのまま
            preferred ??= IsInterjection(clauses, i) ? clauses[i].Reading : null;
            // がち (ガチで) を、変換エンジンは 勝ち にしてしまう (勝ちでやばい)。勝ち の読みは かち なので、がち は ガチ にする
            preferred ??= clauses[i].Reading.StartsWith("がち", StringComparison.Ordinal) && clauses[i].Text.StartsWith("勝ち", StringComparison.Ordinal)
                ? "ガチ" + clauses[i].Text["勝ち".Length..] : null;
            if (preferred is not null) Prefer(clauses[i], preferred);
            if (yielded is not null && fullCandidates) OfferSecond(clauses[i], yielded);
        }
        return clauses;
    }

    /// <summary>
    /// 文脈付きと文脈なしの両方で変換し、文節の区切りが同じなら文脈付き (漢字の選び方だけが文脈で変わる: この本は + あつい → 厚い)、
    /// 区切りまで変わるなら文脈なしを使う。前に同じ語があると、統計変換エンジンは文脈に引きずられて区切りを変えてしまうため
    /// (「記号等」含め、 + きごうとう → き|ごうとう → 気強盗)。
    /// ただし広い文脈 (Mac の Zenzai ON) はニューラル変換で文脈による区切り崩れが起きないため、2 回比較を省いて文脈あり 1 回で返す (失敗時のみ文脈なしへフォールバック)。
    /// </summary>
    /// 右文脈 (right) は、比べる両方の要求に同じものを付ける (片方だけだと、右文脈で区切りが変わったときに右文脈なしの結果に落ちる)。
    private IReadOnlyList<ConversionClause>? ConvertWithContext(string kana, string context, string? right = null)
    {
        // 文脈を使わないエンジン (Zenzai が OFF の azooKey) は、文脈を付けても同じ答えなので、付けずに 1 回だけ頼む (要件 165)
        if (_converter is IContextOptionalConverter { UsesContext: false }) return EngineClauses(kana, null, right);
        var withContext = EngineClauses(kana, context, right);
        if (_options.WideConversionContext() && withContext is not null) return withContext;
        var plain = EngineClauses(kana, null, right);
        if (withContext is null || plain is null) return withContext ?? plain;
        return withContext.Select(c => c.Reading).SequenceEqual(plain.Select(c => c.Reading)) ? withContext : plain;
    }

    /// <summary>
    /// 変換エンジンに渡す文脈: キャレットの前の確定済みの文字のうち、同じ文の日本語の部分 (最大 10 文字)。
    /// 広い文脈 (Zenzai のとき。<see cref="CompositionOptions.WideConversionContext"/>) が ON なら、文をまたいで最後の改行より後ろの日本語 (最大 20 単位)。
    /// </summary>
    private string? ConversionContext() =>
        _chunkContext.Active ? _chunkContext.Text : _options.WideConversionContext() ? WideContextOf(PrecedingForConversion) : ContextOf(PrecedingForConversion);

    /// <summary>
    /// 広い文脈 (要件 017): 最後が日本語のとき、最後の改行より後ろの末尾 20 文字。「。！？」では切らない (前の文も手がかりにする)。
    /// 20 は Swift が入力欄から読む範囲 (UTF-16 の 20 単位) と同じ。改行より前は別の段落・別の発言なので混ぜない。
    /// </summary>
    private static string? WideContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || LanguageOf(text) != false) return null;
        text = text[(text.LastIndexOfAny(NewLines) + 1)..].Trim();
        if (text.Length > WideContextLength) text = text[^WideContextLength..];
        // サロゲートペアの途中から始めない。ここで切ったときだけでなく、自分の確定の記録 (_lastCommitText) もサロゲートを見ずに 20 単位で切ってある
        if (text.Length > 0 && char.IsLowSurrogate(text[0])) text = text[1..];
        return text.Length == 0 ? null : text;
    }

    private const int WideContextLength = 20;

    /// <summary>
    /// 変換エンジンに渡す右文脈 (要件 051): 広い文脈が ON (Zenzai が ON で Mozc でない) のとき、キャレットの後ろの確定済みの文字のうち、
    /// 最初の改行より前の先頭 20 単位。英字で始まる・空白だけ・長い読みの途中の区切りは渡さない (null)。
    /// </summary>
    private string? RightConversionContext() =>
        _notLastChunk || _text.ConvertingBeforeMore || !_options.WideConversionContext() ? null : RightContextOf(_followingText);

    internal static string? RightContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var newline = text.IndexOfAny(NewLines);
        if (newline >= 0) text = text[..newline];
        if (text.Length > WideContextLength) text = text[..WideContextLength];
        // サロゲートペアの途中で終わらない
        if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text = text[..^1];
        if (string.IsNullOrWhiteSpace(text) || LanguageOfStart(text) == true) return null;
        return text;
    }

    /// <summary>空でなく、ひらがな・カタカナ (半角を含む)・長音・濁点/半濁点だけでできているか (要件 051: 右文脈を使うかの判定)。</summary>
    internal static bool IsKanaOnly(string text) =>
        text.Length > 0 && text.All(c => c is (>= '\u3041' and <= '\u309F') or (>= '\u30A0' and <= '\u30FF') or (>= '\uFF66' and <= '\uFF9F'));

    /// <summary>広い文脈で改行とみなす文字。LF・CR に加えて、Unicode の行区切り (U+2028)・段落区切り (U+2029)・垂直タブ (U+000B。Word の行区切り)。OFF の文脈 (<see cref="SentenceEnds"/>) は今までどおり。</summary>
    private static readonly char[] NewLines = ['\n', '\r', '\u2028', '\u2029', '\v'];

    private string? ContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || LanguageOf(text) != false) return null;
        var start = text.LastIndexOfAny(SentenceEnds);
        text = text[(start + 1)..].Trim();
        if (text.Length > 10) text = text[^10..];
        // サロゲートペアの途中から始めない (要件 024)。ここで切ったときだけでなく、自分の確定の記録 (_lastCommitText) が 20 単位で切ってあるときもある
        if (text.Length > 0 && char.IsLowSurrogate(text[0])) text = text[1..];
        return text.Length == 0 ? null : text;
    }

    private static readonly char[] SentenceEnds = ['。', '！', '？', '\n', '\r'];

    private static readonly HashSet<string> Particles = ["は", "が", "を", "に", "で", "と", "も", "へ", "の", "や", "か", "から", "まで", "より"];

    // コードポイントで見る (要件 024)。𠮷・𩸽 は UTF-16 では 2 単位 (サロゲート) で、char.IsLetterOrDigit は false を返す。単独のサロゲートは U+FFFD (記号) で数える
    private static bool IsSymbolOnly(string text) => text.Length > 0 && !text.EnumerateRunes().Any(Rune.IsLetterOrDigit);

    /// <summary>同じかなを何度も変換しないようにキャッシュする。</summary>
    private string Convert(string kana)
    {
        DropCachesIfLearned();
        if (_conversionCache.TryGetValue(kana, out var cached)) return cached;
        var text = _converter.Convert(kana);
        if (text is not null) text = string.Concat(Reordered(kana, [new ConversionClause(kana, text)], "").Select(c => c.Text));
        var converted = NormalizeHalfWidth(text ?? kana, kana);
        if (_conversionCache.Count > 256) _conversionCache.Clear();
        _conversionCache[kana] = converted;
        return converted;
    }

    /// <summary>
    /// 英字で終わる入力 (こうさかのiphone) を Space で確定するときの、日本語の区間の字 (要件 150)。
    /// ライブ変換が漢字で見せる長さなら、Enter の確定と同じ字 (<see cref="LiveConvert"/>)。登録した語・覚えた変換・文脈の手がかりを使う。
    /// それより短い読みは、かなで見せていても漢字にする (きょうiphone → 今日iphone)。ただし、次の 2 つでは、登録した語・覚えた変換を使わない:
    /// エンジンの答えがかなのままの読み (githubからiphone の から を、覚えた 空 にしない) と、数字の付いた読み (3まいiphone の まい を、覚えた 舞 にしない)。
    /// </summary>
    private string CommitBeforeEnglish(string kana)
    {
        if (ShowsLiveConversion(kana)) return ConvertByClauses(kana);
        // 表示と Enter が漢字にする短い形は、Space でも同じ字にする (要件 197)
        if (ShortSuffix(kana) is { } suffix) return suffix;
        var plain = ConvertBeforeEnglish(kana);
        // 数字は、読みの中 (3まい) か、すぐ前 (iphone3|まい、3 を確定してから まい)
        return plain == kana || kana.Any(char.IsDigit) || TextBeforeConverting is [.., var last] && char.IsDigit(last) ? plain : ConvertByClauses(kana);
    }

    /// <summary>短い読みの、登録した語・覚えた変換を使わない答え (<see cref="CommitBeforeEnglish"/>)。<see cref="Convert"/> の答えのうち、前の語のすぐ後ろの助詞 (要件 144) と、数字のすぐ後ろの 円・人・個 (要件 149) だけを直す。</summary>
    private string ConvertBeforeEnglish(string kana)
    {
        var converted = Convert(kana);
        var before = TextBeforeConverting;
        var parts = ConvertAfterTypedWord(kana, [new ConversionClause(kana, converted)], before, null, out var follower);
        if (parts is not null || follower is not null) return Text(parts) ?? converted;
        // 記号つきの数字 (きょうは1/2こを) は読みの中に入っているので、最後の数字の後ろ (こを) だけを見る。表示も、そこで分けて変換している
        var end = kana.Length;
        while (end > 0 && kana[end - 1] is not (>= '!' and <= '~')) end--;
        var counted = kana[end..];
        if (counted.Length == 0 || CounterBefore(before + kana[..end]) == NumberKind.None || EngineClauses(counted, null) is not { } clauses) return converted;
        if (Text(clauses) is not { } shown || end > 0 && !converted.EndsWith(shown, StringComparison.Ordinal)) return converted;
        if (Text(WithTypedBefore(before + kana[..end], () => ConvertAfterNumber(counted, clauses, null))) is not { } answer) return converted;
        return end == 0 ? answer : converted[..^shown.Length] + answer;

        static string? Text(IReadOnlyList<ConversionClause>? clauses) => clauses is null ? null : string.Concat(clauses.Select(c => NormalizeHalfWidth(c.Text, c.Reading)));
    }

    /// <summary>
    /// ライブ変換を始める長さの判定用の文字数。かな・ー・数字・英字など文字として読めるものを数え、記号 (～ ! ? . ！ ？ 。 など) は数えない。
    /// (な～～～ のように記号で 4 文字に届いたものを変換しないため。12がつ・100えん のように数字を含む読みは数える。)
    /// </summary>
    private static int LengthForLiveConversion(string text)
    {
        var n = 0;
        foreach (var c in text)
            if (char.IsLetterOrDigit(c) || c == 'ー') n++;
        return n;
    }

    /// <summary>ライブ変換が漢字で見せる長さの読みか。</summary>
    private static bool ShowsLiveConversion(string kana) => LengthForLiveConversion(kana) >= LiveConversionMinLength;

    /// <summary>
    /// ライブ変換: Space を押したときと同じく、文脈・手がかり辞書・学習を使って文節ごとに変換した結果を見せる。
    /// 打つたびに呼ばれるので、かな・文脈・学習・ユーザー辞書の状態が同じならキャッシュを使う。
    /// </summary>
    private string LiveConvert(string kana) =>
        // な～～～ など、記号だけで文字数が 4 に達しても漢字にしない (本家 PR #632 / #505)。ー・数字・英字は数える (らーめん・12がつ を止めない)。
        ShowsLiveConversion(kana) ? ConvertByClauses(kana) : ShortSuffix(kana) ?? kana;

    /// <summary>
    /// 英字で終わる語のすぐ後ろの、4 文字に届かない 用・版・付き・側・中 (iphone|ようで・PDF|ばんを) を漢字にした字。それ以外は null で、かなのまま (要件 197)。
    /// Space と同じ答えを調べ、決めた字 (<see cref="SuffixAfterWord.ShortForm"/>) とちょうど同じときだけ使う。短い読みの答えは外れやすい (ようと → 用途、覚えた 番が) ので、ほかの字は出さない。
    /// 使わなかった答えの文節は、使った回数などに数えないよう、確定のための控え (<see cref="_liveClauseSink"/>) に入れない。
    /// </summary>
    private string? ShortSuffix(string kana)
    {
        if (!_text.ConvertingAfterEnglish || SuffixAfterWord.ShortForm(kana) is not { } expected || TextBeforeConverting is not [.., var last] || !char.IsAsciiLetter(last)) return null;
        var sink = _liveClauseSink;
        var before = sink?.Count ?? 0;
        if (ConvertByClauses(kana) == expected) return expected;
        sink?.RemoveRange(before, sink.Count - before);
        return null;
    }

    /// <summary>日本語の区間 1 つを、文節ごとに変換した第 1 候補 (<see cref="LiveConvert"/> と <see cref="CommitBeforeEnglish"/>)。</summary>
    private string ConvertByClauses(string kana)
    {
        DropCachesIfLearned();
        // 英語の区間のすぐ後ろかも鍵に入れる: 同じ読みでも、1womiru (①を見る) と file1womiru (file1を見る) で答えが違う (要件 141)
        // すぐ前の文字も鍵に入れる: 同じ英語の区間の後ろでも、iphonekuraidesu (iphone暗いです) と 100mlkuraidesu (100mlくらいです)、
        // PDF#3.5ko (番号) と PDF(3.5ko (3.5個) で答えが違う (要件 144・149)
        var before = TextBeforeConverting;
        var key = string.Join("\u0001", kana, PrecedingForConversion, _followingText, _options.History?.Version, _options.UserDictionary?.Version, _text.ConvertingAfterEnglish, before);
        if (_liveCache.TryGetValue(key, out var cached))
        {
            _liveClauseSink?.AddRange(cached.Clauses);
            return cached.Text;
        }
        // ライブ変換の表示では第 1 候補だけを使う。文節ごとの候補一覧 (JapaneseCandidates / 単独の Convert) は Space で変換に入るときに作る。
        var clauses = MarkAfterEnglish(WithTypedBefore(before, () => ConvertJapaneseCore(kana, fullCandidates: false)), _text.ConvertingAfterEnglish);
        var converted = string.Concat(clauses.Select(c => c.Text));
        if (_liveCache.Count > 256) _liveCache.Clear();
        _liveCache[key] = (converted, clauses);
        _liveClauseSink?.AddRange(clauses);
        return converted;
    }

    /// <summary>
    /// クイック語句登録のダイアログに渡す読み (見えている文字と同じ範囲の読み。打ち直しで残した後ろの文節の読みも含む)。空なら null。
    /// </summary>
    private static string? ReadingForDialog(string reading) => reading.Length == 0 ? null : reading;

    private string SuffixReading => _retypeSuffix is { } suffix ? string.Concat(suffix.Select(x => x.Reading)) : "";

    /// <summary>今の表示 (ライブ変換が有効なら日本語区間は漢字に変換済み)。</summary>
    private string CurrentDisplay(bool final) =>
        _text.Display(final, _options.LiveConversion() ? LiveConvert : null);
}
