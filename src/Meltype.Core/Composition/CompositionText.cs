// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Config;

namespace Meltype.Composition;

/// <summary>変換ボックスの表示形式。Auto 以外は F6〜F10 などでユーザーが明示的に選んだもの。</summary>
public enum DisplayMode { Auto, Hiragana, Katakana, HalfWidthKatakana, FullWidthAlphanumeric, HalfWidthAlphanumeric }

/// <summary>F9 / F10 で英字にしたときの大文字・小文字 (設定 AlphanumericKeyStartsAsTyped が ON のときだけ切り替わる)。</summary>
public enum LetterCase { AsTyped, Upper, Capitalized }

/// <summary>
/// 変換ボックス内の 1 単位。ローマ字 1 音 (きょ, っ, ん …)・ローマ字として読めなかった英字 1 文字・記号 1 文字のいずれか。
/// Raw は実際に打った文字 (英語として表示するときに使う)。
/// </summary>
/// <param name="Typed">Raw と違う綴りで打った単位の、打った綴り (要件 053: percent を ％ にした単位の percent)。表示モードを F6〜F10 に変えたら、この綴りに戻す。</param>
public readonly record struct CompositionUnit(string Kana, string Raw, string? Typed = null);

/// <summary>
/// 表示上のひとまとまり。英語と判定した区間は英字のまま、それ以外は日本語 (かな/漢字)。
/// Protected は、パス・オプション・変数 (1-4a の保護区間) で英字にした区間。打ち間違いの直しの対象にしない。
/// FileName は、名前.拡張子 と見た区間 (memo.txt。要件 137)。これも打ち間違いの直しの対象にしない。Protected と違い、後ろの日本語は Tab で変換できる。
/// </summary>
public readonly record struct CompositionSegment(bool IsEnglish, string Kana, string Raw, bool Protected = false, bool FileName = false);

/// <summary>
/// 未確定の入力。打ったそばからローマ字をかな 1 音ずつの単位にしていき、まだ音にならない子音
/// (k, ky, n …) だけを Pending に残す。BackSpace は 1 音ずつ消える。
/// 英単語の判定は区間ごとに行うので、「きょうは google」のように日本語の後ろの英単語だけが英字になる。
/// </summary>
public sealed partial class CompositionText
{
    // 単位の列。変える操作はすべて UnitList を通り、そのたびに版 (Version) が進む (要件 111: 区間分けの覚えの鍵に使う)。
    private readonly UnitList _units = new();
    private readonly StringBuilder _pending = new();
    private readonly CompositionDetector _detector;

    public CompositionText(CompositionDetector detector) => _detector = detector;

    public IReadOnlyList<CompositionUnit> Units => _units;
    public string Pending => _pending.ToString();
    public bool IsEmpty => _units.Count == 0 && _pending.Length == 0;
    private DisplayMode _mode = DisplayMode.Auto;

    /// <summary>表示形式を変えると、英字の大文字・小文字は打ったままに戻る。</summary>
    public DisplayMode Mode
    {
        get => _mode;
        set
        {
            // F6〜F10 で見せる字を、確定する字と同じにする (5kmo は 5kmお と見えて 5kも で確定するので、F7 で 5kモ と見せる。要件 146)
            if (value != DisplayMode.Auto && !KanaInput && !IsEmpty)
            {
                SplitUnitAfterNumber(final: true);
                Normalize(final: false);
            }
            _mode = value;
            Case = LetterCase.AsTyped;
            if (value != DisplayMode.Auto) RestoreTypedSpelling();
        }
    }

    /// <summary>F9 / F10 の英字の大文字・小文字。既定 (と OFF のとき) は常に打ったまま。</summary>
    public LetterCase Case { get; set; } = LetterCase.AsTyped;

    /// <summary>自動判定の強さ (設定)。</summary>
    public Func<DetectionLevel> Level { get; set; } = () => DetectionLevel.Balanced;

    /// <summary>この入力だけ判定の強さを変える (手動のときに Tab で提案を受け入れる)。確定・取り消しで戻る。</summary>
    public DetectionLevel? LevelOverride { get; set; }

    private DetectionLevel EffectiveLevel => LevelOverride ?? Level();

    /// <summary>かな入力 (JIS) か。かな入力では <see cref="AppendKana"/> で 1 キー 1 文字ずつ入れる。</summary>
    public bool KanaInput { get; set; }

    /// <summary>
    /// かな入力の 1 キー。raw はそのキーの英字 (英単語の判定と、英語として見せるときに使う)。
    /// 濁点・半濁点は直前のかなに付ける (か + ゛ → が)。
    /// </summary>
    public void AppendKana(char raw, char kana)
    {
        if (kana is '゛' or '゜' && _units.Count > 0 && _units[^1].Kana.Length == 1 &&
            Detection.KanaDetector.Combine(_units[^1].Kana[0], kana) is { } combined)
        {
            var last = _units[^1];
            _units[^1] = new CompositionUnit(combined.ToString(), last.Raw + raw);
            return;
        }
        _units.Add(new CompositionUnit(kana.ToString(), raw.ToString()));
    }

    /// <summary>打った文字そのもの。</summary>
    public string Raw => string.Concat(_units.Select(u => u.Raw)) + _pending;

    /// <summary>打った綴りのままの英字 (％ にした percent は percent。要件 053)。確定の記録 (確定した直後の F10 で戻す打鍵) に使う。位置の計算には Raw を使う。</summary>
    public string TypedRaw => string.Concat(_units.Select(u => u.Typed ?? u.Raw)) + _pending;

    /// <summary>入力の末尾が閉じ括弧か。表示幅の設定に関わらず、打った記号で判定する。</summary>
    public bool EndsWithClosingBracket => _pending.Length == 0 && _units.Count > 0 && _units[^1].Raw is ")" or "]" or "}";

    public void Append(char c)
    {
        AppendCore(c);
        // 長音 (aromashawa-) は英字の経路を通らないので、ここで決め直す (要件 175)
        if (c == '-' && !KanaInput) SplitEnglishBeforeHa();
    }

    private void AppendCore(char c)
    {
        // カスタムローマ字表に記号入りのキー (; : [ など) があり、打った記号でキーが揃う (または伸びる) ときだけ、表を優先する。
        // 表が無い・OFF・記号入りのキーが無い・キーに届かない記号は、これまでの規則 (全角化・z+記号・区切り) のまま。
        if (TryAppendTableSymbol(c)) return;
        // 英数字の間に打った . / - はドメイン名や略語の区切り。入力直後は後続文字が分からないため、
        // 次の英数字が来た時点で句点・長音として読んだ記号を半角に戻す (tetr.io、J-core)。
        if (char.IsAsciiLetterOrDigit(c) && _units.Count >= 2 && (_units[^1].Raw is "." or "-") &&
            _units[^2].Raw.Length > 0 && char.IsAsciiLetterOrDigit(_units[^2].Raw[^1]))
        {
            var preceding = new StringBuilder();
            for (var i = _units.Count - 2; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetterOrDigit); i--) preceding.Insert(0, _units[i].Raw);
            var word = preceding.ToString();
            var lower = word.ToLowerInvariant();
            var acronym = word.Any(char.IsAsciiLetterUpper) && word.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));
            var knownUnambiguous = word.Length >= 3 && _detector.IsKnownEnglishWord(word) && !_detector.Romaji.AnalyzeFragment(lower).IsValid;
            // 小文字で打った、ローマ字として最後まで読める固有名詞 (siri-zu の siri) は、英字の語として数えない (長音のまま。本家 #656)。
            // 長音の - の前だけ。. の前 (miro.com・canon.jp) は、今までどおり固有名詞として数える。
            var properNoun = _detector.ProperNouns.Contains(lower) &&
                (_units[^1].Raw == "." || char.IsAsciiLetterUpper(word[0]) || !_detector.Romaji.AnalyzeFragment(lower).IsValid);
            var loneConsonant = word.Length == 1 && char.IsAsciiLetterLower(word[0]) && word[0] is not ('a' or 'i' or 'u' or 'e' or 'o');
            if (acronym || knownUnambiguous || properNoun || _units[^1].Raw == "-" && loneConsonant)
                _units[^1] = _units[^1] with { Kana = _units[^1].Raw };
        }
        // 日本語を確定した直後に打った / を中黒 (・) にする (本家 #990、設定で ON/OFF)。
        // 行頭・空白の直後・英語の直後は、URL やパスを打てるように打ったままの / にする。
        // 変換ボックスの最初の打鍵 (直前の確定が日本語) のときだけ。途中の / は今までどおり半角。
        if (c == '/' && SlashAsNakaguro() && _units.Count == 0 && _pending.Length == 0 &&
            PrecedingEnglish == false && !PrecedingWordStart && PrecedingTail is { Length: > 0 } precedingTail &&
            IsJapaneseLetter(precedingTail[^1]))
        {
            _units.Add(new CompositionUnit("・", "/"));
            return;
        }
        // / を 3 つ続けて打ったら … (三点リーダー)。URL (file:///) の : の後ろは除く。
        if (c == '/' && _pending.Length == 0 && _units.Count >= 2 && _units[^1].Raw == "/" && _units[^2].Raw == "/" &&
            !(_units.Count >= 3 && _units[^3].Raw == ":"))
        {
            _units.RemoveRange(_units.Count - 2, 2);
            _units.Add(new CompositionUnit("…", "///"));
            return;
        }
        // 数字の後の , は、次も数字なら桁区切り (1,000) のまま、それ以外なら読点 (x64、arm64)。
        // 末尾の , (100,) は、単位は桁区切りのままにして、区間にするときに読点にする (TrailingNumberComma)。
        if (!char.IsAsciiDigit(c) && _pending.Length == 0 && _units.Count >= 2 && _units[^1] is { Raw: ",", Kana: "," } &&
            _units[^2].Raw is [var digit] && char.IsAsciiDigit(digit))
        {
            _units[^1] = _units[^1] with { Kana = Symbol(',').ToString() };
        }
        if (char.IsAsciiLetter(c))
        {
            // z + h/j/k/l = ← ↓ ↑ → (Apple の日本語入力と同じ)。変換ボックスの先頭 (または矢印だけが続いた後) に限る。
            // 同じ変換ボックスの途中 (文の途中・記号の後ろ・語の途中) の zl・zk・zh は、英語 (zlib・buzzkill・quizlet) や z の打ち間違い (zu → zj) なので矢印にしない。
            // (Space などで確定すると新しい変換ボックスの先頭になるので、そのあとの単独の zh・zk・zl は矢印になる。)
            if (_pending.Length == 1 && _pending[0] == 'z' && _units.All(IsArrowUnit) && ZArrow(c) is { } arrow)
            {
                _pending.Clear();
                _units.Add(new CompositionUnit(arrow.ToString(), "z" + c));
                return;
            }
            // 先頭の zh・zk・zl に英字が続いたら矢印ではなく英語 (zhang・zlib・zkp) なので、打った綴りに戻す。
            // z は次の矢印 (zhzl) の頭かもしれないので戻さない。
            if (_pending.Length == 0 && _units.Count == 1 && IsArrowUnit(_units[0]) && c != 'z')
            {
                _pending.Append(_units[0].Raw);
                _units.Clear();
            }
            // 大文字に続けて打った大文字 (TS, IME の S, M) は略語の 1 文字。後ろのローマ字 (yu) とつなげて かな (しゅ) にしない。
            var lastTyped = _pending.Length > 0 ? _pending[^1] : _units.Count > 0 && _units[^1].Raw.Length > 0 ? _units[^1].Raw[^1] : '\0';
            if (char.IsAsciiLetterUpper(c) && char.IsAsciiLetterUpper(lastTyped))
            {
                Normalize(final: true);
                _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
                return;
            }
            SplitEnglishFinalN(c);
            // 直前の「ローマ字として読めなかった英字」は、次の文字と合わせると読めることがある
            // (test の t を消して u を打つ → s + u = す)。入力途中の子音に戻して読み直す。略語の大文字 (TS の S) は戻さない。
            var pulled = new StringBuilder();
            while (_units.Count > 0 && _units[^1] is { Raw.Length: 1 } last && last.Kana == last.Raw && char.IsAsciiLetter(last.Raw[0]) &&
                   !(char.IsAsciiLetterUpper(last.Raw[0]) && _units.Count >= 2 && _units[^2].Raw is { Length: > 0 } before && char.IsAsciiLetterUpper(before[^1])) &&
                   // 英単語の最後の l / x (hotel の l) は、次の文字と合わせて小書き文字 (lya = ゃ) にしない。
                   !(last.Raw is "l" or "x" or "L" or "X" && EndsWithEnglishWordFromUnit(_units.Count)) &&
                   // 語の頭の大文字の X 1 文字 (SNS の X) も、次の文字と合わせて小書き文字 (xn = ん・xa = ぁ) にしない。
                   !(last.Raw is "X" && IsLoneCapitalX(_units.Count - 1, last.Raw)) &&
                   // 英単語の最後の t (commit の t) も、続けて打った s と合わせて ts (つ) にしない。
                   !(last.Raw is "t" or "T" && _pending.Length > 0 && _pending[0] is 's' or 'S' && EndsWithEnglishWordFromUnit(_units.Count, tsuFollows: true, capitalS: _pending[0] is 'S')) &&
                   // 英単語の最後の子音 (github の b。n は除く) も、続けて打った y と合わせて拗音 (bya = びゃ) にしない (要件 163)。
                   !(last.Raw is not ("n" or "N") && _pending.Length > 0 && _pending[0] is 'y' or 'Y' && EndsWithUnreadableEnglishWord(_units.Count)))
            {
                pulled.Insert(0, last.Raw);
                _units.RemoveAt(_units.Count - 1);
            }
            _pending.Insert(0, pulled.ToString());
            // 英単語 (hotel) の最後の l / x の次に打った文字は、l / x と合わせて小書き文字 (hotel + ya → ほてゃ) にしない。
            if (_pending.Length == 1 && _pending[0] is 'l' or 'x' or 'L' or 'X' && (EndsWithEnglishWordFromUnit(_units.Count, _pending.ToString()) || IsLoneCapitalX(_units.Count, _pending.ToString())))
            {
                _units.Add(new CompositionUnit(_pending.ToString(), _pending.ToString()));
                _pending.Clear();
            }
            // 英単語の最後の t の次に打った s は、t と合わせて ts (つ・つぃ) にしない
            // (commit + suru・site → こっみつる・こっみつぃて ではなく commitする・commitして)。
            // 読めない子音がいくつか残っていても同じ (reflect + sareta の ct + s → reflectされた。refェcつァれた になっていた。本家 #77、P45-3)。
            if (_pending.Length >= 1 && _pending[^1] is 't' or 'T' && c is 's' or 'S' && _pending.ToString().All(char.IsAsciiLetter) &&
                EndsWithEnglishWordFromUnit(_units.Count, _pending.ToString(), tsuFollows: true, capitalS: c is 'S'))
            {
                foreach (var letter in _pending.ToString()) _units.Add(new CompositionUnit(letter.ToString(), letter.ToString()));
                _pending.Clear();
            }
            // つ にまとめた t + s (shut + s) の後ろが u 以外の母音なら つぁ・つぃ ではないので、英単語の t と s に分け直す (shutした。本家 35beb60、P45-11)。
            if (_pending.Length >= 2 && _pending[^2] is 't' or 'T' && _pending[^1] is 's' or 'S' && c is 'a' or 'i' or 'e' or 'o' or 'A' or 'I' or 'E' or 'O' &&
                _pending.ToString().All(char.IsAsciiLetter) && EndsWithEnglishWordFromUnit(_units.Count, _pending.ToString()[..^1]))
            {
                foreach (var letter in _pending.ToString()[..^1]) _units.Add(new CompositionUnit(letter.ToString(), letter.ToString()));
                _pending.Remove(0, _pending.Length - 1);
            }
            // 英単語の最後の子音 (github の b。n は除く) の次に打った y は、拗音 (bya = びゃ) にしない (githubya → githubや。要件 163)。
            if (_pending.Length >= 1 && c is 'y' or 'Y' && _pending[^1] is not ('n' or 'N') &&
                _pending.ToString() is var pendingText && pendingText.All(char.IsAsciiLetter) &&
                EndsWithUnreadableEnglishWord(_units.Count, pendingText))
            {
                foreach (var letter in pendingText) _units.Add(new CompositionUnit(letter.ToString(), letter.ToString()));
                _pending.Clear();
            }
            _pending.Append(c);
            SplitUnitAfterNumber(final: false);
            Normalize(final: false);
            RereadSmallTsuAfterEnglishL();
            SplitEnglishBeforeApuri();
            SplitEnglishBeforeHa();
            return;
        }
        // 大文字の Z は英字。Z. Z, Z/ Z- Z[ Z] を z の記号 (… ‥ ・ ～ 『 』) にしない (本家 #2725)。小文字の z は今までどおり。
        if (_pending.Length > 0 && _pending[^1] == 'z' && ZSymbol(c) is { } z)
        {
            // 設定で OFF にできる (本家 #1008)。OFF のときは記号を変換せず、直前の英字 (jazz の zz) も
            // 打ったまま残す (1000Hz. → 1000H… ではなく 1000Hz.)。z + h j k l の矢印はこの設定を使わない。
            if (!ZSymbolConversion())
            {
                // 直前の英字は、もうかなに読んであっても打った綴りに戻す (じゃ + zz → jazz)。
                // ただし戻すのは、直前の英字の並び (単位の Raw + 保留中の文字) の末尾が知っている英単語のときだけ。
                // 日本語 (きょう + z、ずっと + z) はかなのまま残す (本家 #1008 の OFF の副作用を直す)。
                // 矢印 (zh = ←) はさかのぼらない。
                var start = _units.Count;
                while (start > 0 && _units[start - 1].Raw.Length > 0 && _units[start - 1].Raw.All(char.IsAsciiLetter) && !IsArrowUnit(_units[start - 1])) start--;
                var wordStart = -1;
                var tail = _pending.ToString();
                for (var i = _units.Count - 1; i >= start; i--)
                {
                    tail = _units[i].Raw + tail;
                    if (IsEnglishWordEnding(tail)) wordStart = i;
                }
                // 数字のすぐ後ろの短い英字は、単位・略語 (10oz・3rd・5kg)。打ったまま残す。
                var run = string.Concat(_units.Skip(start).Select(u => u.Raw));
                if (wordStart < 0 && start > 0 && _units[start - 1].Raw is [var unitDigit] && char.IsAsciiDigit(unitDigit) && run.Length is > 0 and <= 2)
                    wordStart = start;
                if (wordStart >= 0)
                {
                    // 英単語 (jazz・1000hz・10oz) は、打った綴りの英字のまま残す (1 文字ずつ。英単語として
                    // 見えている間は、打ち間違いの直しも対象にしない)。記号は別の単位。
                    var letters = string.Concat(_units.Skip(wordStart).Select(u => u.Raw)) + _pending;
                    _units.RemoveRange(wordStart, _units.Count - wordStart);
                    foreach (var letter in letters) _units.Add(new CompositionUnit(letter.ToString(), letter.ToString()));
                    _pending.Clear();
                    _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
                    return;
                }
                // 英単語にならない英字 (kazoekata の z) は、記号と合わせて 1 つの単位にする。
                // 別々の単位にすると英字の並びが z で終わり、確定の直前の打ち間違いの直しが次の打鍵で z を落とす
                // (かぞえかたz.です が かぞえかた.です になっていた)。Raw に記号を含む単位は
                // 英字の並び (Raw が全部英字) の外になるので、直しは触らない。印を持つ必要がない。
                var typed = _pending.ToString() + c;
                _pending.Clear();
                _units.Add(new CompositionUnit(typed, typed));
                return;
            }
            var raw = _pending[^1].ToString() + c;
            _pending.Length--;
            Normalize(final: true);
            _units.Add(new CompositionUnit(z.ToString(), raw));
            return;
        }
        _hyphenFollows = c == '-';
        // 記号・数字の前で、途中の n は ん に、読めない子音は英字のまま確定させる。
        Normalize(final: true);
        // 数字の前では打ち間違いを直さない (rta2026・ps5・win11 の英字は略語)。数字の後ろの単位を英字のままにするのは FixTypos の中
        if (char.IsAsciiDigit(c))
        {
            SplitUnitAfterNumber(final: true);
            // 単位の後ろの残り (5kg|to の to) を保留に戻したままにすると、今打った数字が残りより前の単位になる
            // (1.5kgto100MB → 1.5kg1と00MB)。数字を足す前に、残りを単位に戻す (要件 050)
            Normalize(final: true);
        }
        // 名前の中にも入る記号 (. - _ /) では、ファイル名の綴りを直さない (cat encoder. → encode. になっていた。要件 137。SpoilsName)
        else
        {
            FixTypos(correct: c != '@', mark: c);
            // 数字の後ろの単位を分け直すと、続きの最後の n・子音が保留に戻る。記号を足す前に単位にする (10kmhashirimasen. が 10kmはしりませ。ん、100Mbps. が 100Mbp。s になっていた。要件 133)
            if (_pending.Length > 0) Normalize(final: true);
        }
        _hyphenFollows = false;
        // 数字の後の . と , は小数点・桁区切り (GPL3.0、1,000)。ここでは句点・読点にしない。
        if (c is ',' or '.' && _units.Count > 0 && _units[^1].Raw is [var previous] && char.IsAsciiDigit(previous))
        {
            _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
            return;
        }
        // , や . を 3 つ続けたら打ったまま入れる (,,, ... 要件 082)。打った数の 、、、 ・ 。。。 は変換の候補に出す。
        // 2 つまでは句読点 (、、 。。)。3 つ目で、先に打った 2 つも打ったままに戻す。
        if (c is ',' or '.')
        {
            var run = 0;
            while (run < _units.Count && _units[^(run + 1)].Raw is "," or ".") run++;
            if (run >= 2)
            {
                for (var k = _units.Count - run; k < _units.Count; k++) _units[k] = _units[k] with { Kana = _units[k].Raw };
                _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
                return;
            }
        }
        // 長音はかなの母音の後ろにしか意味が無い。変換ボックスの先頭 (箇条書きの - kyou wa)・数字の後ろ (10-ji、03-1234-5678)・
        // 半角のままにした - の後ろ (--)・母音の無い英字の後ろ (pt-query、ls-files) の - は区切りや記号なので、長音 ー にせず打ったままの半角で残す。
        if (c == '-' && IsPlainHyphenPosition())
        {
            _units.Add(new CompositionUnit("-", "-"));
            return;
        }
        _units.Add(new CompositionUnit(Symbol(c).ToString(), c.ToString()));
    }

    /// <summary>
    /// 記号 c を表のキーの一部として pending に入れる。入れたら true。
    /// pending + c が表のキー (または長いキーの先頭) ならそのまま伸ばす。そうでなくても c 単独が表のキー (の先頭) なら、
    /// 今の pending を標準の綴りで確定してから c を新しいキーの先頭にする (B2 と同じ不一致時のフォールバック)。
    /// 先頭の z + 記号 (z. = …, z[ = 『) は、z + c 自体が表のキーでない限り従来の規則に任せる。
    /// </summary>
    private bool TryAppendTableSymbol(char c)
    {
        if (KanaInput || !Detection.RomajiTable.IsSymbolKeyChar(c)) return false;
        if (_detector.Romaji.CustomTable?.Invoke() is not { HasSymbolKeys: true } table) return false;
        var pending = _pending.ToString().ToLowerInvariant();
        if (!table.Extends(pending + c))
        {
            if (pending.Length == 0 || !table.Extends(c.ToString())) return false;
            if (pending == "z" && ZSymbol(c) is not null) return false;
            Normalize(final: true);
        }
        _pending.Append(c);
        SplitUnitAfterNumber(final: false);
        Normalize(final: false);
        return true;
    }

    /// <summary>
    /// 変換ボックスに - だけがあるとき、半角の - にする (箇条書きの - kyou wa。Space で確定して空白を入れる前に呼ぶ)。
    /// 打った直後は長音 ー のまま (単独の - で長音を打つ人もいる)。変えたら true。
    /// </summary>
    public bool KeepLoneHyphen()
    {
        if (_pending.Length > 0 || _units.Count != 1 || _units[0].Raw != "-") return false;
        _units[0] = _units[0] with { Kana = "-" };
        return true;
    }

    /// <summary>
    /// 変換ボックスに ASCII の記号だけ (# ## // > * など) があるとき、打ったままの半角にする (要件 055。# メモ・// memo・> 引用。Space で確定して空白を入れる前に呼ぶ)。
    /// 句読点・括弧・引用符になる記号 (, . [ ] ( ) { } ! ? ~ ' ") と、記号以外の表示になった単位 (日本語の後ろの / → ・、- → ー) を含むときは対象外 (今までどおり Space で変換)。対象なら true。
    /// </summary>
    public bool KeepSymbolsOnly()
    {
        if (_pending.Length > 0 || _units.Count == 0) return false;
        foreach (var u in _units)
        {
            if (u.Raw is not [var c] || !IsSpaceSeparatedSymbol(c)) return false;
            if (u.Kana != c.ToString() && u.Kana != ((char)(c + 0xFEE0)).ToString()) return false;
        }
        for (var i = 0; i < _units.Count; i++) _units[i] = _units[i] with { Kana = _units[i].Raw };
        return true;
    }

    /// <summary>空白で区切って使う ASCII の記号か (見出しの #、コメントの //、引用の >、箇条書きの * +)。日本語の句読点・括弧・引用符になる記号は含めない。</summary>
    private static bool IsSpaceSeparatedSymbol(char c) =>
        c is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(c) && c is not (',' or '.' or '[' or ']' or '(' or ')' or '{' or '}' or '!' or '?' or '~' or '\'' or '"');

    /// <summary>今打った - が、長音ではなく半角の - のままにする位置か (数字の後ろ・半角の - の後ろ・母音の無い英字 2 文字以上の後ろ)。</summary>
    private bool IsPlainHyphenPosition()
    {
        if (_pending.Length > 0 || _units.Count == 0) return false;
        var last = _units[^1];
        if (EndsWithConsonantOnlyLetters()) return true;
        return last.Raw.Length > 0 && (char.IsAsciiDigit(last.Raw[^1]) || last.Raw == "-" && last.Kana == "-");
    }

    /// <summary>
    /// 末尾が、かなにならなかった英字 2 文字以上で母音 (aiueo) を含まないか (pt・ls・cd・rm)。母音の無い並びの後ろの - は長音になれないので、コマンド名のハイフンとして半角のまま残す。
    /// </summary>
    private bool EndsWithConsonantOnlyLetters()
    {
        var count = 0;
        for (var i = _units.Count - 1; i >= 0; i--)
        {
            var u = _units[i];
            if (u.Raw.Length != 1 || !char.IsAsciiLetter(u.Raw[0]) || u.Kana != u.Raw) break;
            if (char.ToLowerInvariant(u.Raw[0]) is 'a' or 'i' or 'u' or 'e' or 'o') return false;
            count++;
        }
        return count >= 2;
    }

    /// <summary>
    /// 英単語の最後の n と、続けて打った n + 母音 (の・な …) が「nn → ん」とまとまってしまうのを防ぐ
    /// (python + no → pythonno → python + ん + お ではなく python + の)。
    /// 直前の単位が nn でできた ん で、その前の英字と 1 つ目の n で知っている英単語になり、今打ったのが母音か y なら、
    /// ん を 1 つ目の n だけにして、2 つ目の n を今打った文字とつなげる。
    /// </summary>
    private void SplitEnglishFinalN(char c)
    {
        if (_pending.Length > 0 || _units.Count < 2 || char.ToLowerInvariant(c) is not ('a' or 'i' or 'u' or 'e' or 'o' or 'y')) return;
        if (_units[^1] is not { Kana: "ん" } last || !last.Raw.Equals("nn", StringComparison.OrdinalIgnoreCase)) return;
        // 直前の英字の並び (英字だけの単位) の後ろの部分 + n が英単語か (きょうは + python の python)。
        var letters = new StringBuilder();
        var before = _units.Count - 2;
        for (; before >= 0 && _units[before].Raw.All(char.IsAsciiLetter); before--) letters.Insert(0, _units[before].Raw);
        var run = letters.ToString() + last.Raw[0];
        for (var start = 0; start <= run.Length - 3; start++)
        {
            if (!_detector.IsKnownEnglishWord(run[start..])) continue;
            // ローマ字として最後まで読める語 (gomen の omen = おめ + n) は、日本語を打っている (ごめんよ)。
            // 分けるのは、ローマ字として読めない英単語 (python、kotlin、json) だけ。
            // ただし、ローマ字として読めても英語にする語 (english-readable.txt の main) は分ける (main + ni → mainに。Q11)。
            if (_detector.Romaji.AnalyzeFragment(run[start..].ToLowerInvariant()) is { IsValid: true } && !_detector.IsReadableEnglishWord(run[start..].ToLowerInvariant()) &&
                !(start == 0 && before < 0 && (IsEnglishBeforeNiOrNo(run, c) || c is 'i' or 'o' && _detector.IsEnglishBeforeParticleWord(run)))) continue;
            // 入力の先頭でだけ英語にする語 (woman) は、日本語の途中 (それを|まんいん) では分けない (要件 176)
            if ((start > 0 || before >= 0) && _detector.IsHeadOnlyEnglishWord(run[start..].ToLowerInvariant())) continue;
            _units[^1] = new CompositionUnit("ん", last.Raw[..1]);
            _pending.Append(last.Raw[1]);
            return;
        }
    }

    /// <summary>
    /// 入力の先頭の run (最後が n) が、ローマ字として読めても日本語ではない英単語 (lotion・salon) で、に・の が続くか (c が i・o)。要件 180。
    /// 日本語の語 (らくてん・ろまん) と、5 文字に満たない語 (l を含む lion などは除く) は見ない。短い語は english-readable-particle.txt に入れたものだけ分ける。
    /// </summary>
    private bool IsEnglishBeforeNiOrNo(string run, char c) =>
        c is 'i' or 'o' && (run.Length >= 5 || run.Length == 4 && run.Contains('l')) && run.All(char.IsAsciiLetterLower) && _detector.IsBundledEnglishWord(run) &&
        !_detector.IsJapaneseReading(_detector.Romaji.AnalyzeFragment(run[..^1]).Kana + "ん") && (run.EndsWith("ion", StringComparison.Ordinal) || _detector.IsCommonJapanese?.Invoke(run) != true);

    /// <summary>
    /// 英単語の最後の s・c と は (users|ha、class|ha、mystic|ha) が 1 音 (しゃ・ちゃ) にまとまると、区切りは単位の境目にしか置けないので、全部が英字か全部がかなになる。
    /// 同梱の一覧の英単語 + は なら、子音 + は に割る (要件 175)。1 打鍵ごとに、続きも見て決め直す: 別の英単語 (file|sharing) や日本語 (これで|も|でしゃばる) になったら 1 音に戻す。
    /// 決め直すのは、最後の英字の並びの中の、最後の sha・cha だけ。
    /// </summary>
    private void SplitEnglishBeforeHa()
    {
        if (EffectiveLevel == DetectionLevel.Manual) return;
        static bool InRun(CompositionUnit unit) => unit.Raw.Length > 0 && unit.Raw.All(c => char.IsAsciiLetterLower(c) || c == '-');
        for (var i = _units.Count - 1; i > 0 && InRun(_units[i]); i--)
        {
            var joined = _units[i] is { Raw: "sha", Kana: "しゃ" } or { Raw: "cha", Kana: "ちゃ" } or { Raw: "wha", Kana: "うぁ" };
            var split = !joined && _units[i] is { Raw: "ha", Kana: "は" } && _units[i - 1] is { Raw: "s", Kana: "s" } or { Raw: "c", Kana: "c" } or { Raw: "w", Kana: "w" };
            if (!joined && !split) continue;
            var end = joined ? i : i - 1;
            // 1 音確定 (Shift+↓) で見え方を固定した所は、決め直さない
            if (_frozen is not null && end < FrozenCount(_units)) return;
            var consonant = joined ? _units[i].Raw[..1] : _units[end].Raw;
            var start = end;
            while (start > 0 && InRun(_units[start - 1])) start--;
            if (IsEnglishAndHa(start, end, consonant, i + 1) == split) return;
            if (split)
            {
                // 略語の c と は (vc|hairu、public|ha) は、別の決まり (EndsWithListedAbbreviation) で分けてあるので戻さない
                if (consonant == "c" && !Enumerable.Range(start, end - start).Any(k => IsEnglishBeforeHa(k, end, consonant) && !(_detector.IsListedEnglishWord(Letters(k, end) + consonant) && !_detector.Romaji.Analyze(Letters(k, end) + consonant).IsValid))) return;
                _units[end] = new CompositionUnit(MoraWithHa(consonant), consonant + "ha");
                _units.RemoveAt(i);
                return;
            }
            _units[i] = new CompositionUnit("は", "ha");
            _units.Insert(i, new CompositionUnit(consonant, consonant));
            return;
        }
    }

    /// <summary>子音 + ha が 1 音にまとまったときの読み。</summary>
    private static string MoraWithHa(string consonant) => consonant switch { "s" => "しゃ", "c" => "ちゃ", _ => "うぁ" };

    /// <summary>
    /// english-before-ha.txt の語の しゃ・ちゃ に続くかなが、かなのまま読む日本語の続きか (要件 199)。
    /// ちゃ: 蒸しちゃう・蒸しちゃえ・蒸しちゃおう・蒸しちゃいけない・蒸しちゃならない。しゃ: して|しゃぶる・それ|しゃれてる と、きっしゃ|が・きっしゃ|を (「は + 助詞」という続きは無い)。
    /// </summary>
    private static bool ContinuesJapaneseAfterListed(string consonant, string next) => consonant == "c"
        ? next is ['う' or 'え', ..] or "お" || new[] { "おう", "おっ", "いけな", "いけま", "いかん", "いかな", "ならな", "なりま" }.Any(j => next.StartsWith(j, StringComparison.Ordinal))
        : next is ['ぶ' or 'を', ..] or "が" or "に" or "の" or "と" or "で" or "も" or "から" or "まで" or "です" or "ですか" or "ですね" or "でした" or "だった" || next.StartsWith("れて", StringComparison.Ordinal) || next.StartsWith("れた", StringComparison.Ordinal);

    /// <summary>
    /// 英字の並び [start, end) + 子音 + ha + 続き (after から) が、英単語 + は か。
    /// ローマ字として読めない英単語 (users) は、続きが英単語でなければ は とみる。読める英単語 (files・modes) は、日本語として読めるなら日本語にする。
    /// </summary>
    private bool IsEnglishAndHa(int start, int end, string consonant, int after)
    {
        // URL・パス・メールアドレス・識別子の中 (x.jp/usersha、src/usersha) は英字のまま
        if (start > 0 && _units[start - 1].Raw is "/" or "\\" or "@" or "_" or "#" or "=" or "&") return false;
        // 日本語のすぐ後ろなら、助詞の後ろ (きょうは|users) だけ (ひ|metes は割らない)
        var word = -1;
        for (var k = start; k < end && word < 0; k++)
        {
            if ((k == start || CompositionDetector.EndsWithParticleKana(_units[k - 1].Kana)) && IsEnglishBeforeHa(k, end, consonant)) word = k;
        }
        if (word < 0) return false;
        var letters = Letters(after, _units.Count) + _pending;
        if (letters.Length > 0)
        {
            // 続けて別の英単語 (file|sharing、marshall)
            var longer = consonant + "ha" + letters;
            // c・w で終わる語 + はつ (realistic|hatsumei、view|hatsukau) の chats・what は除く
            if (longer.Length >= (consonant == "s" ? 5 : 6) && _detector.IsBundledEnglishWord(longer)) return false;
            for (var k = end - 1; k >= start; k--)
            {
                if (_detector.IsBundledEnglishWord(Letters(k, end) + longer)) return false;
            }
        }
        var mora = MoraWithHa(consonant);
        // 最後の n は ん とみる (group|shain は、Enter で しゃいん になる)
        var next = string.Concat(_units.Skip(after).Select(u => u.Kana)) + (_pending is { Length: > 0 } && _pending[0] == 'n' ? "ん" : "");
        var phrase = IsPhraseAfterHa(mora, next, letters);
        // 〜ちゃん・〜ちゃった (panic|han)
        if (consonant == "c" && next is ['っ' or 'ん', ..]) return false;
        // 英単語 + しゃ から始まる日本語 (event|しゃしん、user|しゃかいじん)。s を取っても英単語のときだけ。
        // users|は + ない・かいて とも読めるが、字だけでは決まらないので、しゃ から最後まで読めるなら、前からの しゃ のままにする (リョウさんが選んだ案 A。続きの見方は IsPhraseAfterHa)
        if (consonant == "s" && _detector.IsBundledEnglishWord(Letters(word, end)) &&
            (StartsWithReading(mora + next) || next is ['べ', 'ら' or 'り' or 'る' or 'れ' or 'ろ' or 'っ', ..]) && !phrase) return false;
        if (_detector.Romaji.AnalyzeFragment(Letters(word, end) + consonant + "ha") is not { IsValid: true, Partial: "" }) return true;
        // しゃ まで付けてローマ字として読める綴り (tens・modes・comic・hiss|ha = ひっしゃ)
        // 助詞の後ろの、助詞で始まる綴り (それで|modes の も|で|しゃべる) は、助詞が続いたもの
        if (word > start && CompositionDetector.EndsWithParticleKana(_units[word].Kana)) return false;
        // 前がよく使う日本語 (きょうは) と読めないなら、カタカナ語の途中 (ぼーどさぽ|と|pass) のことがある
        if (word > start && _detector.IsCommonJapanese?.Invoke(Letters(start, word)) != true) return false;
        var tail = mora + next;
        // 〜しゃは (てんしゃは)・〜ちゃった・〜ちゃん・しゃー・しゃわー。は で始まる語 (はやい・はじめて) が続くときは除く
        if (next is ['は', ..] && !(phrase && (StartsWithReading(next) || !IsMadeOfWords(next[1..]))) || next is ['っ' or 'ん' or 'ー' or '-', ..] or ['わ', 'ー' or '-', ..]) return false;
        // しゃ・ちゃ から始まる日本語の語 (しゃしん・しゃべって) が続く
        if (!phrase && StartsWithReading(tail)) return false;
        var typed = consonant + "ha" + Letters(after, _units.Count);
        if (!phrase && next.Length > 0 && _detector.IsCommonJapanese?.Invoke(typed) == true) return false;
        // 入力の先頭の onions|は・music|は は、前が日本語やカタカナ語の読みでも割る (要件 199)。むしちゃう・むしちゃえ・むしちゃおう (蒸しちゃう) と、して|しゃぶる・ぱん|しゃぶる は除く
        var listed = word == 0 && _detector.IsEnglishBeforeHaWord(Letters(word, end) + consonant) && !ContinuesJapaneseAfterListed(consonant, next);
        // 英単語の頭か、それより前から始まる日本語 (じ|てんしゃ の tens、じぶん|しゃ の buns、ながめて|しゃ の metes)
        for (var k = start; k <= word && !listed; k++)
        {
            var stem = Kana(k, end);
            // うぁ で終わる日本語は無いので、w は語の頭 (うぃんど|うぁ) を見ない
            if (consonant != "w" && (_detector.IsJapaneseReading(stem) || _detector.IsJapaneseReading(stem + mora))) return false;
            if (k < word && _detector.IsInflectedJapanese(_units, k, end)) return false;
        }
        // -ion で終わる語 (operat|ions) の おんしゃ (御社) は、語の途中がたまたま読めただけ
        var ion = Letters(word, end).EndsWith("ion", StringComparison.Ordinal);
        // 続きまで読むと日本語の語 (で|しゃばる、ほ|しゃく)
        for (var k = start; k < end && next.Length > 0; k++)
        {
            if (_detector.IsJapaneseReading(Kana(k, end) + tail)) return false;
            // は の後ろが文になるときは、しゃ で終わる語の前まで日本語 (3 文字以上) のときだけ。images の いま|げしゃ (今|下車) は見ない
            if (k > word && (phrase
                ? !ion && Kana(start, k).Length >= 3 && _detector.IsJapaneseReading(Kana(k, end) + mora) && _detector.IsCommonJapanese?.Invoke(Letters(start, k)) == true
                : _detector.IsCommonJapanese?.Invoke(Letters(k, end) + typed) == true)) return false;
        }
        return true;
    }

    /// <summary>
    /// は の後ろの続き (next。打った綴り letters) が日本語の文 (かんたん・ここ・つかう) で、しゃ・ちゃ から読むと語が途中で切れるか (しゃか|んたん、しゃこ|こ)。
    /// どちらでも最後まで読める続き (しゃかいじん = は|かいじん) は false。ない・どう だけは は を先にみる (要件 179)。
    /// </summary>
    private bool IsPhraseAfterHa(string mora, string next, string letters)
    {
        if (next.Length < 2 || TypoCorrector is null || next is ['べ', 'ら' or 'り' or 'る' or 'れ' or 'ろ' or 'っ', ..] or ['べ', 'ん', 'な', ..]) return false;
        // ない・どう の後ろは、短い終助詞 (ない|よ) と一覧の言葉 (どう|やって) も文とみる
        if (_detector.IsCommonJapanese?.Invoke(letters) != true && !(next is ['な', 'い', ..] or ['ど', 'う', ..] && (next[2..].All(c => c is 'よ' or 'ね' or 'さ' or 'わ' or 'な' or 'ぞ') || AfterNaiOrDou.Any(word => next[2..].StartsWith(word, StringComparison.Ordinal))))) return false;
        var kana = mora + next;
        for (var length = 3; length <= kana.Length; length++)
        {
            if ((_detector.IsJapaneseReading(kana[..length]) || ShaWords.Contains(kana[..length])) && ContinuesNoun(kana[..length], kana[length..], next)) return false;
        }
        return true;
    }

    /// <summary>しゃ・ちゃ から始まる名詞 noun の後ろの tail が、続きとして読めるか (しゃしん|を、しゃかい|もんだい)。next は は の後ろとして読んだ続きの全体。</summary>
    private bool ContinuesNoun(string noun, string tail, string next)
    {
        // users|は|ない・users|は|どう は、社内・車道 より先にみる (リョウさんが選んだ。2026-12-29)。社内|で のように助詞が続く形と、社内|規定 は守る
        if (noun is "しゃない" or "しゃどう")
        {
            if (AfterNaiOrDou.Any(word => tail.StartsWith(word, StringComparison.Ordinal)) || noun == "しゃどう" && tail.StartsWith("でも", StringComparison.Ordinal)) return false;
            return StartsWithParticle(tail, CaseParticles) || AfterPlace.Any(word => tail.StartsWith(word, StringComparison.Ordinal)) || noun == "しゃない" && StartsWithReading(tail);
        }
        if (tail.Length == 0) return true;
        // 続きが 4 文字以上の 1 語 (かのうせい) で始まるなら、短い しゃか・しゃつ に助詞が付いた形 (しゃか|の|うせい) ではない
        if (noun.Length == 3 && Enumerable.Range(4, Math.Max(0, next.Length - 3)).Any(n => _detector.IsJapaneseReading(next[..n]))) return false;
        if (StartsWithParticle(tail, CaseParticles) || StartsWithParticle(tail, AfterNoun) || noun.Length >= 4 && StartsWithParticle(tail, AfterLongNoun)) return true;
        // しゃい・しゃか・しゃく・しゃこ・しゃつ の後ろに助詞なしで語は続かない (しゃつ|かえる より は|つかえる)
        if (noun.Length == 3) return false;
        // 続きの全体が 1 語 (たいせつ・かいはつ) なら、短い語が残る読み (しゃたい|せつ) より自然
        if (tail.Length <= 2 && _detector.IsJapaneseReading(next)) return false;
        // しゃかい|た・しゃかい|て は、は|かいた・は|かいて
        if (noun[^1] == 'い' && tail[0] is 'た' or 'て') return StartsWithReading(tail);
        return IsMadeOfWords(tail) || StartsWithReading(tail);
    }

    /// <summary>tail が particles のどれかで始まり、その後ろが無いか、2 文字以上の日本語か。</summary>
    private bool StartsWithParticle(string tail, string[] particles) => particles.Any(particle =>
        tail.StartsWith(particle, StringComparison.Ordinal) && (tail.Length == particle.Length || tail.Length - particle.Length >= 2 && IsMadeOfWords(tail[particle.Length..])));

    private bool IsMadeOfWords(string kana) => TypoCorrector?.IsMadeOfWords(kana) == true;

    /// <summary>同梱の読みの一覧に無いが、英単語の後ろに続けて打つことのある しゃ の語 (event|写真展、company|社食)。要件 179。</summary>
    private static readonly HashSet<string> ShaWords = new(StringComparer.Ordinal)
    {
        "しゃしんてん", "しゃしんかん", "しゃないほう", "しゃしんかい", "しゃないがい", "しゃふう", "しゃろうし", "しゃしんたて", "しゃしんどり", "しゃしんてき", "しゃしょく", "しゃくよう", "しゃくようしょ", "しゃくねつ", "しゃくりょう", "しゃくじいこうえん",
        "しゃこしょうめい", "しゃこいれ", "しゃかんきょり", "しゃないてき", "しゃちく", "しゃいにんぐ", "しゃくしじょうぎ",
    };

    private static readonly string[] CaseParticles = ["は", "が", "を", "に", "の", "で", "と", "も", "へ", "や", "から", "まで", "より"];

    /// <summary>助詞のほかに名詞のすぐ後ろに付くもの (しゃしん|です)。</summary>
    private static readonly string[] AfterNoun = ["だ", "な", "です", "など", "さん", "たち"];

    /// <summary>4 文字以上の名詞のすぐ後ろに付くもの (しゃしん|って、しゃりょう|がわ)。しゃい・しゃか の後ろは は|いって・は|かって なので見ない。</summary>
    private static readonly string[] AfterLongNoun = ["って", "なんて", "っけ", "がわ", "べつ", "よう"];

    /// <summary>社内・車道 のすぐ後ろに付くもの (しゃない|むけ、しゃどう|ぞい)。</summary>
    private static readonly string[] AfterPlace = ["むけ", "がわ", "ぞい"];

    /// <summary>ない・どう の後ろに続くと、社内・車道 とは読めないもの (ない|ので、どう|でしょう、ない|とおもう)。</summary>
    private static readonly string[] AfterNaiOrDou = ["です", "でし", "やって", "なった", "わけ", "ばあい", "ので", "のに", "のか", "かも", "とおも", "といけ", "らしい", "みたい"];

    /// <summary>読みが、3 文字以上の同梱の日本語 (しゃかい・しゃしん・ちゃわん) で始まるか。</summary>
    private bool StartsWithReading(string kana)
    {
        for (var length = 3; length <= kana.Length; length++)
        {
            if (_detector.IsJapaneseReading(kana[..length])) return true;
        }
        return false;
    }

    /// <summary>単位 [start, end) の打った綴り。</summary>
    private string Letters(int start, int end) => string.Concat(_units.Skip(start).Take(end - start).Select(u => u.Raw));

    /// <summary>単位 [start, end) の読み。</summary>
    private string Kana(int start, int end) => string.Concat(_units.Skip(start).Take(end - start).Select(u => u.Kana));

    /// <summary>単位 [i, end) に last を足した綴りが、同梱の一覧の英単語 (4 文字以上。ローマ字として読めない綴りは 3 文字以上) か。</summary>
    private bool IsEnglishBeforeHa(int i, int end, string last)
    {
        var word = Letters(i, end) + last;
        return word.Length >= 3 && _detector.IsBundledEnglishWord(word) &&
            (word.Length >= 4 || !_detector.Romaji.AnalyzeFragment(word[..^1]).IsValid);
    }

    /// <summary>後ろの apuri (アプリ) と 1 音にまとまった最後の子音を割り直す英単語 (要件 125)。</summary>
    private static readonly string[] WordsBeforeApuri = ["windows", "ios", "mac", "web", "android"];

    /// <summary>
    /// 英単語の最後の子音と apuri の a が 1 音 (さ・か・ば・だ) にまとまると、区切りは単位の境目にしか置けないので、
    /// windows + apuri が window + さぷり になる。apuri がそろった時点で、その音を子音 + あ に割り直す (要件 125、本家 #3353)。
    /// 一覧の語だけ、語の頭が単位の境目にあるときだけ (shi|o|sa の ios は対象にしない)。
    /// 一覧の語に限るのは、protein + サプリ・dog + サプリ のような形を「アプリ」にしないため。
    /// </summary>
    private void SplitEnglishBeforeApuri()
    {
        if (_pending.Length > 0 || EffectiveLevel == DetectionLevel.Manual || _units.Count < 4) return;
        if (_units[^1].Raw != "ri" || _units[^2].Raw != "pu" || _units[^3].Raw is not [var consonant, 'a']) return;
        var letters = consonant.ToString();
        for (var i = _units.Count - 4; i >= 0 && letters.Length < 7 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            if (!WordsBeforeApuri.Contains(letters, StringComparer.OrdinalIgnoreCase)) continue;
            if (UrlBeforeWord.IsMatch(string.Concat(_units.Take(i).Select(u => u.Raw)))) return;
            _units[^3] = new CompositionUnit(consonant.ToString(), consonant.ToString());
            _units.InsertRange(_units.Count - 2, SplitIntoUnits("a"));
            return;
        }
    }

    /// <summary>
    /// これより後ろは URL・ドメイン・ドライブ名の中と見る打った形 (:// 、www. 、.com/ 、:8080/ 、C:/)。打ったまま英字で確定できているので割り直さない (要件 125)。
    /// . の後ろはドメインの末尾の一覧だけ (desu.webapuri/ の . は句点)。/ だけ (iosapuri/androidapuri) は URL と見ない。
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex UrlBeforeWord = new(
        @"://|(?<![A-Za-z])www\.|\.(?:" + string.Join('|', CompositionDetector.DomainSuffixes) + @")/|:[0-9]+/|(?<![A-Za-z])[A-Za-z]:[/\\]",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// 英単語の最後の l + tu / tsu を、英単語 + つ ではなく、英単語 + 小書きの っ で読み直す (moral|ltu|te = もらって)。
    /// 英単語の最後の l は、次の文字を打った時点で英字として固定される (moral|tu = moralつ) ので、ここで読み直す。
    /// 後ろの tute が日本語として不自然で、英単語 + つ の方が自然なとき (mail|tukau = つかう) は、今までどおり英単語 + つ に戻す。
    /// 大文字を含むとき (Moraltute) と「っっ」になるとき (sukilltute) は読み直さない。本家 #104 (P45-5)。
    /// </summary>
    private void RereadSmallTsuAfterEnglishL()
    {
        var common = _detector.IsCommonJapanese;
        if (common is null) return;
        var start = _units.Count;
        while (start > 0 && _units[start - 1].Raw is { Length: > 0 } raw && raw.All(char.IsAsciiLetter)) start--;
        // 末尾に近い方から、英字として固定された l (次が tu/tsu) か、ltu/ltsu を っ として読んだ単位を探す
        var li = -1;
        for (var i = _units.Count - 1; i >= start && li < 0; i--)
        {
            var fixedL = _units[i] is { Raw: "l", Kana: "l" } && i + 1 < _units.Count && _units[i + 1] is { Raw: "tu" or "tsu", Kana: "つ" };
            if (fixedL || _units[i] is { Raw: "ltu" or "ltsu", Kana: "っ" }) li = i;
        }
        if (li < 0) return;
        // 英単語の始まり: li - 1 から前へ、stem + l が 4 文字以上の知っている英単語になる位置
        var w = -1;
        var stem = "";
        for (var i = li - 1; i >= start && w < 0; i--)
        {
            stem = _units[i].Raw + stem;
            if (stem.Length + 1 >= 4 && (stem + "l") is var word && word.All(char.IsAsciiLetterLower) && _detector.IsKnownEnglishWord(word)) w = i;
        }
        if (w < 0) return;
        var isFixedL = _units[li].Kana == "l";
        var restAfterL = _units[li].Raw[1..] + string.Concat(_units.Skip(li + 1).Select(u => u.Raw));
        var whole = stem + "l" + restAfterL;
        if (whole.Any(char.IsAsciiLetterUpper)) return;
        var useTsu = common(whole) && !common(restAfterL) && !_detector.Romaji.AnalyzeFragment(whole).Kana.Contains("っっ");
        if (isFixedL && useTsu)
        {
            var tsu = _units[li + 1];
            _units.RemoveRange(li, 2);
            _units.Insert(li, new CompositionUnit("っ", "l" + tsu.Raw));
        }
        else if (!isFixedL && !useTsu)
        {
            var raw = _units[li].Raw;
            _units[li] = new CompositionUnit("l", "l");
            _units.Insert(li + 1, new CompositionUnit("つ", raw[1..]));
        }
    }

    /// <summary>units の count 個目より前で、英字だけの単位が続く部分 (前の英字)。</summary>
    private string LettersBefore(int count)
    {
        var letters = new StringBuilder();
        for (var i = count - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--) letters.Insert(0, _units[i].Raw);
        return letters.ToString();
    }

    /// <summary>
    /// kwo を k + を に割るか。英単語の最後の k のあとに を を打ったとき (back|wo・ink|wo・ok|wo) だけ割る。
    /// 日本語の綴りの途中 (akwo・ikwo) は、そこまでの英字が英単語にならないので割らない (→ あくぉ・いくぉ)。
    /// 同梱の辞書 (ok・bank) と、スペルチェッカーだけが知っている語 (ink) の両方を見る。
    /// </summary>
    private bool EndsWithEnglishWordBeforeKwo()
    {
        var letters = "k";
        for (var i = _units.Count - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            if (letters.Length < 2) continue;
            var lower = letters.ToLowerInvariant();
            if (_detector.IsListedEnglishWord(lower) || _detector.IsKnownEnglishWord(lower) || _detector.IsSpellWord(lower)) return true;
        }
        return false;
    }

    /// <summary>
    /// 英字の並び (打った綴り) の末尾が、知っている英単語か (jazz・quiz・jazz の前の ずっと は語ではない)。
    /// z + 記号を OFF にしたとき、かなに読んだ直前の英字を打った綴りに戻してよいかの判定に使う。
    /// </summary>
    private bool IsEnglishWordEnding(string letters)
    {
        if (letters.Length < 3 || !letters.All(char.IsAsciiLetter)) return false;
        var lower = letters.ToLowerInvariant();
        return _detector.IsListedEnglishWord(lower) || _detector.IsKnownEnglishWord(lower) || _detector.IsSpellWord(lower);
    }

    /// <summary>英字の並びの最後が、4 文字以上の知っている英単語で終わっているか (… hotel)。</summary>
    private bool EndsWithEnglishWord(string letters)
    {
        for (var start = 0; start <= letters.Length - 4; start++)
        {
            if (_detector.IsKnownEnglishWord(letters[start..])) return true;
        }
        return false;
    }

    /// <summary>
    /// 語の頭で Shift を押して打った X 1 文字 (SNS の X) か: extra が大文字の X で、その前 (最初の count 個の単位の最後) が英字の単位ではない (入力の先頭・日本語・記号・数字の後ろ)。
    /// 次の文字と合わせて小書き文字 (xn = ん・xa = ぁ・xtu = っ) にすると、Xnotoukou が んおとうこう になる。小文字の x (xtu = っ) は今までどおり。
    /// </summary>
    private bool IsLoneCapitalX(int count, string extra) =>
        extra == "X" && !(count > 0 && _units[count - 1] is { Raw: [.., var previous] } unit && char.IsAsciiLetter(previous) && unit.Kana == unit.Raw);

    /// <summary>
    /// 最後の count 個の単位 (の英字の並び) + extra が、4 文字以上の知っている英単語で終わっているか (ほ|て|l = hotel)。
    /// 英単語は単位の区切りから始まるものだけを見る。音の途中から始まる語 (から|な|l の anal、だ|め|x の amex) は、
    /// ローマ字で打っている日本語 (からなぁ・だめぇ) の一部なので英単語とみなさない。
    /// </summary>
    /// <summary>
    /// 単位 start から最後の t までを、t + s の つ まで含めて読むと日本語の語かその頭になるか
    /// (shitsumon の しつ、teishutsu の しゅつ)。前の かな から読んでもよい (ochitsuku の おちつ)。本家 35beb60 (P45-11)。
    /// </summary>
    private bool ReadsAsJapaneseWithTsu(int start, int count, string extra, bool capitalS)
    {
        var last = count;
        if (extra.Length == 0 && count > start && _units[count - 1].Raw is "t" or "T") last = count - 1;
        else if (extra is not ("t" or "T")) return false;
        if (ReadsAsJapaneseAfterParticle(start, last) || (!capitalS && ReadsAsJapaneseAcrossEnding(start, last))) return true;
        var kana = "";
        for (var i = last - 1; i >= 0; i--)
        {
            if (!_units[i].Kana.All(c => c is >= 'ぁ' and <= 'ゖ' or 'ー') || _units[i].Raw.Length == 0 || !_units[i].Raw.All(char.IsAsciiLetter)) return false;
            kana = _units[i].Kana + kana;
            if (i <= start && kana.Length + 1 >= (i == start ? 2 : 3) && (_detector.IsJapaneseWordOrPrefix(kana + "つ") || TypoCorrector?.IsReadingPrefix(kana + "つ") == true)) return true;
        }
        return false;
    }

    /// <summary>
    /// 英単語が「助詞の単位 + 1 音 + 最後の t」(と|て|mo|a|t の moat・he|a|t の heat・de|bu|t の debut) で、助詞の前が かな のとき、
    /// 助詞の次の 1 音 + t + s の つ を読むと日本語の語かその頭になるか (あつ・おつ・うつ・いつ・ぶつ)。要件 033。
    /// 助詞から読む <see cref="ReadsAsJapaneseWithTsu"/> の本体は「もあつ」「てもあつ」…しか見ないので、totemoatsui が とてもatすい になっていた。
    /// 得: 今日も暑い・とても暑い・ここでも暑い・それもお疲れさま が英字に割れない。
    /// 損: かな + 助詞のすぐ後ろに空白なしで続けた heats・moats・toots などの複数形が、Enter で へあts のように割れる
    /// (語の頭・空白の後ろは今までどおり英単語)。助詞の次が 2 音以上の語 (moment・deceit) は対象にしない (きょうはmomentする を守る)。
    /// </summary>
    private bool ReadsAsJapaneseAfterParticle(int start, int last)
    {
        if (start < 1 || start + 2 != last || !IsKanaUnit(_units[start - 1])) return false;
        // い + に + t (i|ni|t の init): にほんい|について・せつめい|について の に + つ。要件 040
        // 助詞の を の後ろは除く (を で終わる語は無いので、これをinitする は英単語のまま)。u|ni|t の unit は対象にしない
        // (きょう|について の u は IsLongVowelU が見ている。unit の損を増やさない)
        if (_units[start] is { Raw: "i", Kana: "い" } && _units[start + 1] is { Kana: "に" } ni && IsKanaUnit(ni) && _units[start - 1].Kana != "を")
            return _detector.IsJapaneseWordOrPrefix("につ") || TypoCorrector?.IsReadingPrefix("につ") == true;
        if (!IsParticleUnit(_units[start]) || !IsKanaUnit(_units[start + 1])) return false;
        var reading = _units[start + 1].Kana + "つ";
        return _detector.IsJapaneseWordOrPrefix(reading) || TypoCorrector?.IsReadingPrefix(reading) == true;
    }

    /// <summary>
    /// 英単語 (単位 start から last の前まで + 最後の t) の頭が、前の かな から続く言葉 (て・から・ます・です・た・な・ば・なら・たら・より・でしょう・ましょう・ません) の終わりで、
    /// 残り + t + s の つ が日本語の語かその頭になるか (たべ|te|a|t の teat、だ|ka|ra|t の karat、たべま|su|i|t の suit、で|sho|u|t の shout)。要件 153。
    /// 得: 食べて熱い・だから作る・食べますいつも・でしょうつまり・すみませんつまり が英字に割れない。
    /// 損: かな のすぐ後ろに空白なしで続けた karat・teat・tenet・bait・rebait・taut と、で・ま の後ろの shout・suit、ま の後ろの sent、から などの後ろの bats、ば の後ろの huts は、する・複数形の s が続くと割れる
    /// (あとでshoutする → あとでしょうつる)。語の頭・空白の後ろ・大文字を含む綴り (Shoutsuru、shoutSuru) は今までどおり英単語。
    /// ね (neat) と、名詞のすぐ後ろ (それいご|あつい の goat) は、英単語を守るため対象にしない。
    /// </summary>
    private bool ReadsAsJapaneseAcrossEnding(int start, int last)
    {
        if (start < 1 || !IsKanaUnit(_units[start - 1])) return false;
        for (var i = start; i < last; i++)
        {
            if (!IsKanaUnit(_units[i]) || _units[i].Raw.Any(char.IsAsciiLetterUpper)) return false;
        }
        // れば + いつ (re|ba|i|t の rebait)
        if (last == start + 3) return IsRebaUnits(start) && _units[start + 2].Kana == "い";
        if (last != start + 2) return false;
        var (before, head, next) = (_units[start - 1].Kana, _units[start], _units[start + 1]);
        // 言葉の終わりが英単語の中にある: から + つ、でしょう・ましょう + つ、ません (n 1 つ) + つ。か は ka だけ (ca で打った carat は英単語のまま)
        if (head.Raw == "ka" && next.Kana == "ら") return true;
        if (head.Kana == "しょ" && next.Kana == "う" && before is "で" or "ま") return true;
        if (head.Kana == "せ" && next is { Kana: "ん", Raw: "n" } && before == "ま") return true;
        // 言葉の終わりが英単語の頭の 1 音: て + あつ・ねつ、ます + いつ、た + うつ、なら + ばつ、より + おつ
        if (head.Kana is not ("て" or "た" or "な" or "ば") && (before + head.Kana) is not ("ます" or "です" or "から" or "なら" or "たら" or "より")) return false;
        var reading = next.Kana + "つ";
        return _detector.IsJapaneseWordOrPrefix(reading) || TypoCorrector?.IsReadingPrefix(reading) == true;
    }

    /// <summary>単位 i から れ|ば (re|ba) と続くか。れば + いつ の中の bait を、長い英単語 rebait の終わりとみて英字に残さないために使う (要件 153)。</summary>
    private bool IsRebaUnits(int i) => i >= 0 && i + 1 < _units.Count && _units[i].Raw == "re" && _units[i + 1].Raw == "ba";

    private static bool IsParticleUnit(CompositionUnit unit) =>
        unit.Kana is "も" or "は" or "が" or "を" or "に" or "で" or "と" or "の" or "へ" or "や" && unit.Raw.All(char.IsAsciiLetter);

    private static bool IsKanaUnit(CompositionUnit unit) =>
        unit.Raw.Length > 0 && unit.Raw.All(char.IsAsciiLetter) && unit.Kana.Length > 0 && unit.Kana.All(c => c is >= 'ぁ' and <= 'ゖ' or 'ー');

    /// <summary>
    /// 単位 i が、前の かな (o・u の段) を伸ばす う (そ|u・ほんと|u) か。本家 7a20aff。
    /// 助詞の を の後ろは除く (を を伸ばす語は無いので、これを|unset|する の unset は英単語のまま)。
    /// </summary>
    private bool IsLongVowelU(int i) =>
        i > 0 && _units[i] is { Raw: "u", Kana: "う" } && _units[i - 1] is { Kana: [.., var kana], Raw: [.., var vowel] } &&
        kana is >= 'ぁ' and <= 'ゖ' and not 'を' && vowel is 'o' or 'u';

    /// <summary>
    /// 単位 i から後ろの英字 letters (+ extra) が 4 文字以上の知っている英単語で、さらに前の単位へ伸ばした英字の並びも知っている英単語か (empowerment の中の ment)。
    /// 英字の単位だけをさかのぼる。EndsWithEnglishWordFromUnit が「かな + つ が読みの頭」で飛ばす断片に、より長い知っている語が重なっているかを見る。
    /// </summary>
    private bool IsPartOfLongerEnglishWord(int i, string letters)
    {
        if (letters.Length < 4 || !_detector.IsKnownEnglishWord(letters)) return false;
        for (var j = i - 1; j >= 0 && _units[j].Raw.Length > 0 && _units[j].Raw.All(char.IsAsciiLetter); j--)
        {
            letters = _units[j].Raw + letters;
            if (letters.Length >= 4 && _detector.IsKnownEnglishWord(letters)) return true;
        }
        return false;
    }

    private bool EndsWithEnglishWordFromUnit(int count, string extra = "", bool tsuFollows = false, bool capitalS = false)
    {
        var letters = extra;
        for (var i = count - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            // 大文字の略語の途中 (AI の I) から始まる語 (Init) は見ない (AInitsuite の t と s を つ にまとめるように。本家 #129、P45-10)
            if (i > 0 && char.IsAsciiLetterUpper(_units[i].Raw[0]) && _units[i - 1].Raw is [.., var before] && char.IsAsciiLetterUpper(before)) continue;
            // 伸ばす音の う (そう・きょう・ほんとう の u) から始まる語 (unit) は見ない (sounitsuite の t と s を つ にまとめるように。本家 7a20aff)
            if (tsuFollows && IsLongVowelU(i)) continue;
            // 英単語の最後の c・w と は に分けた所 (realistic|ha、view|ha) から始まる chat・what は見ない (realisticはつまらない・viewはつかえない。要件 179)
            if (tsuFollows && i + 1 < count && _units[i] is { Raw: "c", Kana: "c" } or { Raw: "w", Kana: "w" } && _units[i + 1] is { Raw: "ha", Kana: "は" }) continue;
            // 続けて打った s と合わせた つ まで読むと日本語の語 (shitsumon の shit) なら、英単語として見ない (本家 35beb60、P45-11)
            // ただし、その断片 (ment) が知っている英単語で、さらに前へ伸ばした並び (unemployment・empowerment) も知っている英単語なら、断片は長い語の終わりなので日本語とは見ない
            // (P46-20 が ment・dent・pant を読みの頭として飛ばし、main の規則 (伸ばす音の u から始まる語・同梱の一覧にない母音 1 つの単位から始まる語を見ない) が長い語を飛ばすと、
            // どちらも見られずに t と s が つ にまとまった。5 回目の統合の確認)
            if (tsuFollows && ReadsAsJapaneseWithTsu(i, count, extra, capitalS) && (IsRebaUnits(i - 1) || !IsPartOfLongerEnglishWord(i, letters))) continue;
            // 英字の並びの途中にある母音 1 つの単位 (kyo|u、sense|i) から始まる語は、同梱の一覧の語 (IsBundledEnglishWord) のときだけ見る。
            // 実機の NSSpellChecker は、日本語の音の途中から始まる短い語 (kyo|u|mo|l の umol) も英単語と答えるので、きょうも + like の
            // l を英字に残し、kyoumolike が きょumolいけ になっていた。変更前の条件に AND を 1 つ足しただけなので、l・x・t を英字に
            // 残すのは変更前に残していた場合の一部だけ。母音 1 つの単位に限るのは、子音で始まる単位 (kyouha|vi|ll の vill) からの語は
            // 英単語の頭のことが多く、同梱の一覧だけで見ると villa・viola が ゔぃっぁ になったため。
            var fromLoneVowel = i > 0 && IsLetters(_units[i - 1].Raw) && _units[i].Raw is [var vowel] && "aiueoAIUEO".Contains(vowel);
            if (letters.Length >= 4 && _detector.IsKnownEnglishWord(letters) && (!fromLoneVowel || _detector.IsBundledEnglishWord(letters.ToLowerInvariant()))) return true;
        }
        return false;
    }

    /// <summary>
    /// 最後の単位からさかのぼった英字 + extra が、4 文字以上のローマ字として読めない同梱英単語・固有名詞 (github・slack など) か (要件 163)。
    /// 日本語の語幹 + y (shinya・shinyou・happyaku 等) を誤って切らないよう、ローマ字として読めない同梱語だけに限定する。
    /// </summary>
    private bool EndsWithUnreadableEnglishWord(int count, string extra = "")
    {
        var letters = extra;
        for (var i = count - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            if (i > 0 && char.IsAsciiLetterUpper(_units[i].Raw[0]) && _units[i - 1].Raw is [.., var before] && char.IsAsciiLetterUpper(before)) continue;
            if (letters.Length < 4) continue;
            var lower = letters.ToLowerInvariant();
            // 最後の 1 文字を除いても標準ローマ字として読めない同梱英単語・固有名詞 (github・slack 等) だけに限定し、
            // houryou (法量)・souryou (送料)・douryoku (動力)・kakekinderyouri 等の日本語 (末尾子音の前が標準ローマ字で読める) を壊さない。
            if (!_detector.Romaji.Analyze(lower[..^1]).IsValid && _detector.IsBundledEnglishWord(lower)) return true;
        }
        return false;
    }

    /// <summary>
    /// 最後の単位からさかのぼった英字 + extra が、同梱の辞書の略語・語 (vrc・vc・jc) で、ローマ字としては読めないものか。
    /// 語は単位の区切りから始まるものだけを見る。
    /// </summary>
    private bool EndsWithListedAbbreviation(string extra)
    {
        // 大文字の略語の後ろの小文字 (ED + cyau = ちゃう) は、略語の続きではない
        if (_units.Count > 0 && _units[^1].Raw is [.., var last] && char.IsAsciiLetterUpper(last) && extra.Any(char.IsAsciiLetterLower)) return false;
        // 数字のすぐ後ろの 1 文字の単位 (3d|chizu・60p|choudo) は、略語 (dc・pc) の頭ではない (要件 146)。2vc・2pc の v と、1 桁の数の後ろの p は略語の頭
        if (_units.Count > 1 && _units[^1].Raw is [var unit] && unit != 'v' && CompositionDetector.IsOneLetterUnit(unit) && IsDigits(_units[^2].Raw) &&
            (unit != 'p' || _units.Count > 2 && IsDigits(_units[^3].Raw))) return false;
        var letters = extra;
        for (var i = _units.Count - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            var lower = letters.ToLowerInvariant();
            if (_detector.IsListedEnglishWord(lower) && !_detector.Romaji.Analyze(lower).IsValid) return true;
        }
        return false;
    }

    /// <summary>1 音 (または 1 文字) 消す。入力途中の子音があればそれを 1 文字消す。</summary>
    public void RemoveLast()
    {
        RemoveLastCore();
        // 消した後の綴りでも、直接打ったときと同じ所で分ける (要件 175)
        if (!KanaInput) SplitEnglishBeforeHa();
    }

    private void RemoveLastCore()
    {
        // 1 音確定で固定した見え方は、消した単位から後ろを捨てる (消したあとに打った文字は、固定した英字と綴りが同じでも判定し直す)。
        // 入力途中の子音だけを消したときは、子音の固定は残す (Japan の n を消して n を打ち直しても n。別の文字なら子音が違うので使われない)。
        if (_pending.Length > 0) _pending.Length--;
        else if (_units.Count > 0)
        {
            _frozenPending = null;
            // 末尾が英字に見えているか (1 文字ずつ消すか) は、固定した見え方のままで決める。
            var englishTail = Mode is DisplayMode.HalfWidthAlphanumeric or DisplayMode.FullWidthAlphanumeric ||
                              (Mode == DisplayMode.Auto && Segments() is { Count: > 0 } segments && segments[^1].IsEnglish);
            if (_frozen is not null) _frozen = _frozen.Take(Math.Min(FrozenCount(_units), _units.Count - 1)).ToList();
            var last = _units[^1];
            // 表キーでできた単位は、1 打鍵戻して残りを表+標準で読み直す (kak → ka → か)。
            // 標準の 1 音 (kyo など) は従来どおり単位ごと消す。
            var customTail = !KanaInput && last.Raw.Length > 1 &&
                             (_detector.Romaji.CustomTable?.Invoke()?.TryGet(last.Raw.ToLowerInvariant(), out _) ?? false);
            // z + 記号を OFF にしたときの、打った英字 + 記号の単位 (かぞえかたz. の z.) は 1 文字ずつ消す
            // (BackSpace 1 回で . だけ消す。単位ごと消すと、打ち直したい記号で z まで消えていた)。
            if (!KanaInput && last.Raw.Length > 1 && last.Kana == last.Raw && !last.Raw.All(char.IsAsciiLetter))
            {
                _units[^1] = last with { Kana = last.Kana[..^1], Raw = last.Raw[..^1] };
                return;
            }
            _units.RemoveAt(_units.Count - 1);
            // 英字として見せている部分は 1 文字ずつ消す (google の "le" のように 1 音にまとまった単位を丸ごと消さない)。
            if ((englishTail || customTail) && last.Raw.Length > 1 && !KanaInput)
            {
                _pending.Append(last.Raw[..^1]);
                Normalize(final: false);
            }
        }
        if (IsEmpty)
        {
            Mode = DisplayMode.Auto;
            LevelOverride = null;
            _frozen = null;
        }
    }

    /// <summary>
    /// 先頭の 1 音を取り出して、見えている形 (カタカナにしていればカタカナ、半角にした開きの記号は半角) で返す (ATOK の 1 音確定、Shift+↓)。残りは入力のまま残す。
    /// 英字として見せている部分は 1 文字だけ取り出す (google の g)。きょ のように小書きのかなが続く音は、単位が分かれていても (再変換・かな入力) まとめて 1 音。
    /// 自動判定では、残りの英語 / 日本語の判定を、取り出す前に見えていたまま固定する (Hello の H を取り出したあとの ello を、日本語として読み直さない)。
    /// 取り出せる音が無い (入力途中の子音だけ) なら null。
    /// </summary>
    public (string Text, bool English)? TakeFirst()
    {
        if (_units.Count == 0) return null;
        if (Mode != DisplayMode.Auto || IsNumeric) return TakeFirstShown();

        // 開きの記号を半角で見せているなら、その形を単位に書き込んでおく (取り出したあとも同じ形で見せる)。
        if (HalfWidthOpeners(Segments()) is { } adjusted)
        {
            for (var i = 0; i < _units.Count; i++) _units[i] = adjusted[i];
        }
        var segments = Segments();
        var before = RenderSegments(final: false, null);
        var englishAt = new List<bool>();
        foreach (var segment in segments) foreach (var _ in segment.Raw) englishAt.Add(segment.IsEnglish);
        var languages = new List<(string Raw, bool English)>();
        for (int i = 0, offset = 0; i < _units.Count; offset += _units[i].Raw.Length, i++)
        {
            languages.Add((_units[i].Raw, offset < englishAt.Count && englishAt[offset]));
        }

        // 入力途中の子音 (Japan の n) の見え方も固定する (英字に見えていた n を、残りが無くなってから ん にしない)。
        var unitLength = _units.Sum(u => u.Raw.Length);
        var pendingEnglish = _pending.Length > 0 && englishAt.Count == unitLength + _pending.Length ? englishAt[^1] : (bool?)null;

        var first = _units[0];
        var english = languages[0].English;
        string fallback;
        if (!english)
        {
            var count = SoundLength(0, i => !languages[i].English);
            fallback = string.Concat(_units.Take(count).Select(u => u.Kana));
            _units.RemoveRange(0, count);
            languages.RemoveRange(0, count);
        }
        else
        {
            // かな入力は 1 キー 1 単位 (濁点を付けたものは 2 キー) なので、単位ごと取り出す。
            fallback = KanaInput ? first.Raw : first.Raw[..1];
            _units.RemoveAt(0);
            languages.RemoveAt(0);
            if (first.Raw.Length > 1 && !KanaInput)
            {
                // 1 音にまとまった英字 (go) の残り (o) は、単位に分け直す (F6 で かな にしたときの読み)。英字として見せるのは変わらない。
                var rest = SplitIntoUnits(first.Raw[1..]);
                _units.InsertRange(0, rest);
                languages.InsertRange(0, rest.Select(u => (u.Raw, true)));
            }
        }
        _frozen = languages;
        _frozenPending = pendingEnglish is null ? null : (Pending, pendingEnglish.Value);
        ResetIfEmpty();
        var after = IsEmpty ? "" : RenderSegments(final: false, null);
        // 見えていた文字列から、残りの見え方を除いた部分 = 取り出した 1 音の見え方。合わなければ単位の文字にする。
        var text = before.Length > after.Length && before.EndsWith(after, StringComparison.Ordinal) ? before[..^after.Length] : fallback;
        return (text, english);
    }

    /// <summary>自動判定でないとき (F6〜F10・数字だけ) の 1 音確定。見え方は表示モードで決まる。</summary>
    private (string Text, bool English) TakeFirstShown()
    {
        var first = _units[0];
        var english = Mode is DisplayMode.HalfWidthAlphanumeric or DisplayMode.FullWidthAlphanumeric || Mode == DisplayMode.Auto;
        if (!english)
        {
            var count = SoundLength(0, _ => true);
            var reading = string.Concat(_units.Take(count).Select(u => u.Kana));
            _units.RemoveRange(0, count);
            var kana = Mode switch
            {
                DisplayMode.Katakana => ToKatakana(reading),
                DisplayMode.HalfWidthKatakana => ToHalfWidthKatakana(reading),
                _ => reading,
            };
            ResetIfEmpty();
            return (kana, false);
        }
        var letter = KanaInput ? first.Raw : first.Raw[..1];
        // 最後の 1 文字を取り出すと表示モードが戻るので、先に見えている形にしておく。
        var shown = Mode == DisplayMode.FullWidthAlphanumeric ? ToFullWidth(letter) : letter;
        _units.RemoveAt(0);
        if (first.Raw.Length > 1 && !KanaInput) _units.InsertRange(0, SplitIntoUnits(first.Raw[1..]));
        ResetIfEmpty();
        return (shown, true);
    }

    private static readonly string SmallKana = "ぁぃぅぇぉゃゅょゎァィゥェォャュョヮ";

    /// <summary>start から 1 音の単位の数。後ろに続く小書きのかな 1 文字だけの単位 (再変換の き|ょ、かな入力の き|ょ) は同じ音。</summary>
    private int SoundLength(int start, Func<int, bool> sameRun)
    {
        var end = start + 1;
        while (end < _units.Count && sameRun(end) && _units[end].Kana is [var c] && SmallKana.Contains(c)) end++;
        return end - start;
    }

    /// <summary>英字の並び (1 音の一部) を、打ったときと同じように単位に分ける。音にならない英字は 1 文字ずつの単位にする。</summary>
    private List<CompositionUnit> SplitIntoUnits(string letters)
    {
        var text = new CompositionText(_detector);
        foreach (var c in letters) text.Append(c);
        return [.. text.Units, .. text.Pending.Select(c => new CompositionUnit(c.ToString(), c.ToString()))];
    }

    /// <summary>
    /// 1 音確定で固定した、先頭からの単位ごとの英語 / 日本語 (取り出す前の見え方)。単位の英字が合う所まで使い、その後ろ (新しく打った文字など) は今までどおり判定する。
    /// </summary>
    private List<(string Raw, bool English)>? _frozen;

    /// <summary>1 音確定のときの入力途中の子音と、その英語 / 日本語。子音が変わらず、その前の単位がすべて固定のままのときだけ使う。</summary>
    private (string Pending, bool English)? _frozenPending;

    /// <summary>入力途中の子音を、1 音確定のときの見え方のまま扱うか (その前の単位 frozen 個がすべて固定のまま)。</summary>
    private bool PendingFrozen(int frozen, int units) =>
        _frozen is not null && frozen == units && units == _frozen.Count && _pending.Length > 0 && _frozenPending is { } p && p.Pending == Pending;

    private int FrozenCount(IReadOnlyList<CompositionUnit> units)
    {
        if (_frozen is null) return 0;
        var count = 0;
        while (count < _frozen.Count && count < units.Count && units[count].Raw == _frozen[count].Raw) count++;
        return count;
    }

    private void ResetIfEmpty()
    {
        if (!IsEmpty) return;
        Mode = DisplayMode.Auto;
        LevelOverride = null;
    }

    /// <summary>
    /// 読み (ひらがな) をそのまま入れる。確定後の再変換用で、打鍵を経ないので Raw も読みと同じにする
    /// (英字として判定されない)。それまでの内容は捨てる。
    /// </summary>
    public void SetKana(string kana)
    {
        Clear();
        foreach (var c in kana) _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
    }

    /// <summary>
    /// 読み (ひらがな) を、今の内容の前に付ける。変換後も続けて入力するとき、固定していた文節を変換前の読みに戻すのに使う。
    /// SetKana と同じく、Raw も読みと同じにする。
    /// </summary>
    public void PrependReading(string kana)
    {
        _frozen = null;
        _units.InsertRange(0, kana.Select(c => new CompositionUnit(c.ToString(), c.ToString())));
    }

    /// <summary>
    /// 先頭から、文節の並び (日本語の文節は読み、英語の文節は打った英字) に当たる単位を取り除く (部分確定で、確定した分を除く)。
    /// 文節の区切りが 1 音の途中にある・中身が合わないときは false で、何も変えない。
    /// </summary>
    public bool RemoveLeading(IEnumerable<(string Text, bool English)> parts)
    {
        var index = 0;
        foreach (var (text, english) in parts)
        {
            var position = 0;
            while (position < text.Length)
            {
                if (index >= _units.Count) return false;
                var piece = english ? _units[index].Raw : _units[index].Kana;
                if (piece.Length == 0 || position + piece.Length > text.Length || string.CompareOrdinal(text, position, piece, 0, piece.Length) != 0) return false;
                position += piece.Length;
                index++;
            }
        }
        _units.RemoveRange(0, index);
        // 1 音確定で固定した見え方は、先頭の単位を基準にしているので捨てる (部分確定のあとは、残りを今までどおり判定する)。
        _frozen = null;
        _frozenPending = null;
        return true;
    }

    /// <summary>単位 (読みと打った英字) を、今の内容の前に付ける。固定していた文節を、打ったままの状態に戻すのに使う。</summary>
    public void PrependUnits(IEnumerable<CompositionUnit> units)
    {
        _frozen = null;
        _units.InsertRange(0, units.ToList());
    }

    public void Clear()
    {
        _frozen = null;
        _frozenPending = null;
        _units.Clear();
        _pending.Clear();
        Mode = DisplayMode.Auto;
        LevelOverride = null;
    }

    /// <summary>
    /// 数字のすぐ後ろの単位 (10mm、5min、3mol)。ローマ字として読める綴りでも英字のままにする
    /// (10mmで が 10っまで、5min が 5みん になっていた)。ローマ字として読めない単位 (kg、cm、px) は今までどおり英字になる。
    /// 数字の後ろでよく打つ日本語 (人 nin、個 ko、回 kai、万 man、度 do、時 ji) と同じ綴りの単位は入れない。
    /// cc (50cc 原付)・pp・ppm・ppb は、同じ子音を 2 つ打つと っ + 子音 になるので、これが無いと 50cc が 50っc になっていた。
    /// 数字 (半角) の直後だけに効く。pp は後ろに母音が続くなら、っぷ のローマ字 (1ppun = 1っぷん) かもしれないので今までどおり (単位にしない)。
    /// cc は後ろが母音でも単位 (125ccijou = 125cc以上。要件 133)。後ろが h・y・w (50ccは・50ccや・50ccを) は、単位 + 助詞を優先する。
    /// </summary>
    internal static readonly string[] UnitWords =
    [
        "mmol", "kcal", "mhz", "ghz", "khz", "kwh", "mah", "mol", "min", "sec", "rem", "dpi", "ppi", "fps", "bpm", "rpm", "mph", "kph",
        "ppm", "ppb", "cal", "pp", "cc", "mm", "cm", "km", "nm", "um", "mg", "kg", "ml", "dl", "ms", "ns", "hz", "kb", "mb", "gb", "tb", "px", "pt", "em", "wh",
    ];

    // 要件 146 で足した単位。小文字で打っても、日本語とぶつからないもの
    private static readonly string[] AddedUnitWords = ["mbps", "gbps", "kbps", "tbps", "psi"];

    // 要件 146 で足した単位。小文字の綴りが日本語とぶつかる (500ma = 500ま、10kwo = 10くぉ) ので、大文字・小文字がこのとおりのときだけ
    private static readonly HashSet<string> ExactUnitWords = new(["kW", "MW", "GW", "mW", "kV", "mV", "mA", "dB", "hPa", "kPa", "MPa", "kJ", "MJ", "PS", "MP", "PB"], StringComparer.Ordinal);

    private static readonly HashSet<string> AllUnitWords = new(UnitWords.Concat(AddedUnitWords), StringComparer.OrdinalIgnoreCase);

    /// <summary>いちばん長い単位の文字数。</summary>
    internal static readonly int MaxUnitWordLength = AllUnitWords.Max(u => u.Length);

    /// <summary>大文字・小文字がこのとおりのときだけの単位 (kW・mA・dB) か。</summary>
    internal static bool IsExactUnit(string text) => ExactUnitWords.Contains(text);

    /// <summary>数字の後ろの英字の並び run の先頭にある、一覧の単位の文字数を、長い順に全部 (kWh… なら 3 と 2)。</summary>
    internal static IEnumerable<int> UnitLengths(string run)
    {
        for (var length = Math.Min(run.Length, MaxUnitWordLength); length >= 2; length--)
        {
            var unit = run[..length];
            // 60psika は 60p + しか (要件 146)
            if (IsExactUnit(unit) || AllUnitWords.Contains(unit) && !(unit == "psi" && run.StartsWith("psika", StringComparison.Ordinal))) yield return length;
        }
    }

    // 今打った記号が - か (長音 もにたー の - かもしれない)。SplitUnitAfterNumber が見る
    private bool _hyphenFollows;

    /// <summary>
    /// 数字の後ろに打った英字 (と打ちかけ) が単位で始まるなら、その単位を英字のままの単位 (1 文字ずつ) にする。
    /// 単位の後ろにまだ文字が続くとき (10mm + で) か、確定するとき (final) だけ。より長い単位の打ちかけ (mm + o → mmol) なら待つ。
    /// どこまでを単位とみるかは、後ろの読みの自然さで決める (4K|も・5km|およぐ。要件 146、<see cref="CompositionDetector.UnitLengthAfterNumber"/>)。
    /// </summary>
    private void SplitUnitAfterNumber(bool final)
    {
        // かな入力の数字のキーは かな (あのこ = 3kb)。あkb になっていた (要件 133)
        if (KanaInput) return;
        ReopenPercentAfterNumber();
        // 最後の数字の位置 (その後ろが英字だけのとき)
        var digit = _units.Count - 1;
        while (digit >= 0 && IsLetters(_units[digit].Raw)) digit--;
        if (digit < 0 || _units[digit].Raw is not [var d] || !char.IsAsciiDigit(d)) return;
        var run = string.Concat(_units.Skip(digit + 1).Select(u => u.Raw)) + _pending;
        if (run.Length == 0) return;
        var lower = run.ToLowerInvariant();
        if (SplitPercentAfterNumber(digit, run, lower, final)) return;
        if (ListedUnitLength(run, lower, final) is not { } length) return;
        // カラーコード・タグ (#1ffa・#4Kmo) の数字の後ろは、一覧の単位だけ
        var number = NumberEndingAt(digit);
        if (digit - number.Length < 0 || _units[digit - number.Length].Raw != "#") length = _detector.UnitLengthAfterNumber(new(run, number, final, _hyphenFollows, _detector.IsNameBefore(_units, digit - number.Length)), length);
        if (length == 0)
        {
            RejoinUnit(digit, run, lower);
            return;
        }
        ReplaceRunAfterNumber(digit, run, run[..length].Select(letter => new CompositionUnit(letter.ToString(), letter.ToString())));
    }

    private static bool IsDigits(string raw) => raw is [var c] && char.IsAsciiDigit(c);

    /// <summary>単位 digit で終わる数字 (5.7 のような小数も)。</summary>
    private string NumberEndingAt(int digit)
    {
        var start = digit;
        while (start > 0 && _units[start - 1].Raw is [var c] && (char.IsAsciiDigit(c) || c == '.')) start--;
        return string.Concat(_units.Skip(start).Take(digit - start + 1).Select(u => u.Raw));
    }

    /// <summary>
    /// 数字の後ろの英字の並び run の先頭にある、一覧の単位の、いちばん長い綴りの文字数。単位が無ければ 0。
    /// 続きしだいなので待つ (5m|m・5mm|o) なら null。
    /// </summary>
    private int? ListedUnitLength(string run, string lower, bool final)
    {
        foreach (var length in UnitLengths(run))
        {
            // まだ続きを打つかもしれない。cc で始まる長い単位は無いので、打った時点で 50cc と見せる (50っc と出ていた。本家と同じ。要件 133)
            if (run.Length == length) return final || run == "cc" ? length : null;
            // より長い単位の打ちかけなら待つ。小文字の 5mmo は 5mmol の打ちかけだが、5mmoo まで打つか確定すれば決める (要件 133。10M + も は今までどおり)
            // 要件 146 で足した単位 (100Mbps) は、並び全体がその頭のときだけ待つ
            var typed = run.StartsWith("mm", StringComparison.Ordinal) ? lower : lower[..(length + 1)];
            if (!(final && run == "mmo") && UnitWords.Any(u => u.Length > length && u.StartsWith(typed, StringComparison.Ordinal)) ||
                !final && AddedUnitWords.Any(u => u.Length > length && u.StartsWith(lower, StringComparison.Ordinal))) return null;
            if (lower[length] is not ('a' or 'i' or 'u' or 'e' or 'o')) return length;
            // 小文字の母音が続くなら、ローマ字の語の途中 (10mina → 10みな) かもしれないので単位にしない
            // ただし単位の最後の文字の前までがローマ字として読めない (51km|ijou の k) なら、母音とつなげても読めないので単位 (51km以上)
            // mAh・mA と打ったもの (5000mAh|ijou) は、ローマ字 (まひ…) ではないので単位 (要件 133・146)
            if (!IsExactUnit(run[..length]) && !run.StartsWith("mAh", StringComparison.Ordinal) && _detector.Romaji.Analyze(lower[..(length - 1)]) is { IsValid: true, Partial: "" }) return 0;
            // pp + 母音は っぷ (1ppun = 1っぷん)。小文字の cc + 母音は単位 (125ccijou = 125cc以上。本家と同じ。要件 133)
            return lower.StartsWith("pp", StringComparison.Ordinal) && length == 2 || lower.StartsWith("cc", StringComparison.Ordinal) && !run.StartsWith("cc", StringComparison.Ordinal) ? 0 : length;
        }
        return 0;
    }

    /// <summary>
    /// 前の打鍵で単位に分けた並びが、続きを打って単位でなくなった (8s|よ → 8しょく、2l|いお → 2lion、13min|いか → 13みにから) なら、はじめから打ち直した形に戻す (要件 146)。
    /// </summary>
    private void RejoinUnit(int digit, string run, string lower)
    {
        static bool IsUnread(CompositionUnit unit) => unit.Raw is [var c] && char.IsAsciiLetter(c) && unit.Kana == unit.Raw;
        // 分けてあるのは、数字のすぐ後ろの読めない英字が、1 文字か、一覧の単位と同じ文字数のとき
        var split = _units.Skip(digit + 1).TakeWhile(IsUnread).Count();
        if (split == 0 || split > 1 && !UnitLengths(run).Contains(split)) return;
        // ローマ字として次の字とつながらなければ (4k|no)、打ち直しても同じ
        if (_detector.Romaji.AnalyzeFragmentForKana(lower) .Tokens.Count == 0) return;
        // 1 文字ずつの決まり (英単語の最後の n の扱いなど) を通すために、打ち直す
        var again = new CompositionText(_detector) { TypoCorrector = TypoCorrector };
        foreach (var c in run) again.Append(c);
        ReplaceRunAfterNumber(digit, run, again.Units);
    }

    /// <summary>percent で始まる長い英単語 (長い順)。数字の後ろでも ％ にせず、英字の語のまま残す (要件 053)。</summary>
    private static readonly string[] PercentWords = ["percentages", "percentiles", "percentage", "percentile", "percents"];

    /// <summary>
    /// 要件 053: 日本語の文の中で、数字のすぐ後ろの percent を、打った % と同じ単位 (日本語の中では ％。設定で半角) にする。
    /// 前が日本語 (きょうは5percent) か、後ろに日本語が続く (5percent|nowaribiki) ときだけ。後ろが英字の語 (5percentrule) なら今までどおり。
    /// 置き換えた単位は打った綴りを覚えておき、F6〜F10 に変えたら percent に戻す。
    /// percent で始まる長い語 (percentage・percentile・percents) と、その打ちかけは英字の語のまま (1 文字ずつの単位にして、かなに読まない)。
    /// 英文の後ろ・コード系アプリ・自動判定でない表示 (F6〜F10)・かな入力では置き換えない。扱ったら true (単位の判定はしない)。
    /// </summary>
    private bool SplitPercentAfterNumber(int digit, string run, string lower, bool final)
    {
        const string percent = "percent";
        if (!lower.StartsWith(percent, StringComparison.Ordinal) || Mode != DisplayMode.Auto || KanaInput || CodeApp() || PrecedingEnglishSentence) return false;
        // 長い語の打ちかけ (percenta・percentil) は、続きを待つ
        if (!final && PercentWords.Any(w => w.Length > lower.Length && w.StartsWith(lower, StringComparison.Ordinal))) return true;
        string? longer = PercentWords.FirstOrDefault(w => lower.StartsWith(w, StringComparison.Ordinal));
        if (longer is not null)
        {
            if (lower.Length == longer.Length && !final) return true;
            ReplaceRunAfterNumber(digit, run, run[..longer.Length].Select(c => new CompositionUnit(c.ToString(), c.ToString())));
            return true;
        }
        // percent で始まる、一覧に無い英単語 (percenter) も置き換えない
        if (lower.Length > percent.Length && _detector.IsKnownEnglishWord(lower)) return false;
        // 確定するとき、続きが最後までローマ字として読めない (5percent|er の r) なら英字の語の一部なので置き換えない
        if (final && lower.Length > percent.Length &&
            _detector.Romaji.Analyze(lower[percent.Length..]) is not { IsValid: true, Partial: "" or "n" }) return false;
        var japaneseBefore = JapaneseBeforeNumber(digit);
        if (lower.Length == percent.Length && (!final || !japaneseBefore)) return false;
        var savedUnits = _units.ToList();
        var savedPending = _pending.ToString();
        ReplaceRunAfterNumber(digit, run, [new CompositionUnit(Symbol('%').ToString(), "%", run[..percent.Length])]);
        if (japaneseBefore) return true;
        // 前が日本語でなければ、後ろの続き (5percent|nowaribiki の no) を読んでみて、日本語の区間があるときだけ置き換える
        // (5percentrule・5percentwise のように英字が続くなら、今までどおり)
        // 続きを読む間は、置き換えたばかりの ％ を決め直さない (ReopenPercentAfterNumber が呼び返して終わらなくなる)
        _readingAfterPercent = true;
        try { Normalize(final); }
        finally { _readingAfterPercent = false; }
        if (JapaneseAfter(digit + 1)) return true;
        _units.Clear();
        _units.AddRange(savedUnits);
        _pending.Clear();
        _pending.Append(savedPending);
        return false;
    }

    /// <summary>_units[unit] より後ろの区間 (入力途中を含む) に、日本語 (かな) の区間があるか。</summary>
    private bool JapaneseAfter(int unit)
    {
        var after = _units.Take(unit + 1).Sum(u => u.Raw.Length);
        var offset = 0;
        foreach (var segment in Segments(final: false))
        {
            // 区間は数字・％ とつながっていることがある (5％の)。後ろにかかる日本語の区間を見る
            if (offset + segment.Raw.Length > after && !segment.IsEnglish && segment.Kana.Any(IsJapaneseLetter)) return true;
            offset += segment.Raw.Length;
        }
        return false;
    }

    /// <summary>F6〜F10 に変えたとき、打った綴りと違う単位 (％ にした percent) を、打った綴りの単位に戻す。</summary>
    private void RestoreTypedSpelling()
    {
        for (var i = _units.Count - 1; i >= 0; i--)
        {
            if (_units[i].Typed is not { } typed) continue;
            _units.RemoveAt(i);
            _units.InsertRange(i, SplitIntoUnits(typed));
        }
    }

    private bool _readingAfterPercent;

    /// <summary>
    /// ％ にした percent (要件 053) の後ろに英字を打ち足したら、打った綴りに戻して置き換えるかを決め直す
    /// (5percent|ru の時点では る が日本語でも、5percent|rule まで打てば英字の語)。
    /// </summary>
    private void ReopenPercentAfterNumber()
    {
        if (_readingAfterPercent) return;
        var last = _units.Count - 1;
        while (last >= 0 && IsLetters(_units[last].Raw)) last--;
        if (last < 1 || _units[last].Typed is not { } typed || last == _units.Count - 1 && _pending.Length == 0) return;
        var rest = string.Concat(_units.Skip(last + 1).Select(u => u.Raw)) + _pending;
        _units.RemoveRange(last, _units.Count - last);
        var text = new CompositionText(_detector);
        foreach (var c in typed + rest) text.Append(c);
        _units.AddRange(text.Units);
        _pending.Clear();
        _pending.Append(text.Pending);
    }

    /// <summary>数字の後ろの英字の並び (run) の頭を units に置き換え、残りを入力途中に戻す。</summary>
    private void ReplaceRunAfterNumber(int digit, string run, IEnumerable<CompositionUnit> units)
    {
        var list = units.ToList();
        var length = list.Sum(u => (u.Typed ?? u.Raw).Length);
        _units.RemoveRange(digit + 1, _units.Count - digit - 1);
        _units.AddRange(list);
        _pending.Clear();
        _pending.Append(run[length..]);
    }

    /// <summary>
    /// 数字 (_units[digit]) の前が日本語か: 同じ入力の中で数字の前の区間に日本語 (かな) があるか、
    /// 入力の頭の数字で、キャレットの前の確定済みの文字が日本語 (かな・漢字・。、) か。
    /// </summary>
    private bool JapaneseBeforeNumber(int digit)
    {
        var start = digit;
        while (start > 0 && _units[start - 1].Raw is [var c] && (char.IsAsciiDigit(c) || c is '.' or ',')) start--;
        if (start == 0) return PrecedingTail is { Length: > 0 } tail && (IsJapaneseLetter(tail[^1]) || tail[^1] is '。' or '、');
        var before = _units.Take(start).Sum(u => u.Raw.Length);
        var offset = 0;
        foreach (var segment in Segments(final: true))
        {
            if (offset >= before) break;
            if (!segment.IsEnglish && segment.Kana.Any(IsJapaneseLetter)) return true;
            offset += segment.Raw.Length;
        }
        return false;
    }

    /// <summary>
    /// 記号入りの表キーの途中 (;a に対する ; など) のまま確定するときの単位。記号は従来の記号の規則 (Symbol)、
    /// 記号の前後の英字は標準の綴りで読む。
    /// </summary>
    private List<(string Kana, string Raw)> PartialRestUnits(string rest)
    {
        var result = new List<(string, string)>();
        var letters = new StringBuilder();
        void FlushLetters()
        {
            if (letters.Length == 0) return;
            result.Add((_detector.Romaji.ConvertLenient(letters.ToString().ToLowerInvariant(), final: true), letters.ToString()));
            letters.Clear();
        }
        foreach (var ch in rest)
        {
            if (!Detection.RomajiTable.IsSymbolKeyChar(ch)) { letters.Append(ch); continue; }
            FlushLetters();
            result.Add((Symbol(ch).ToString(), ch.ToString()));
        }
        FlushLetters();
        return result;
    }

    /// <summary>Pending のうち、音として確定した部分を単位に移す。</summary>
    private void Normalize(bool final)
    {
        if (final) SplitUnitAfterNumber(final: true);
        var romaji = _detector.Romaji;
        while (_pending.Length > 0)
        {
            var original = _pending.ToString();
            // pending 全体が、より長い表キーの途中なら、解析結果に関係なく Raw を保留する。
            // 短い表キーがあると (ka と kaku)、標準の途中形 (ng) があると (n と ngh)、
            // 末尾のトークンだけを見る保留では長いキーに届かないため (査読 A-1)。
            // 表示は PendingText が短いキー (または標準の綴り) で作る。
            // 後続が来て長いキーに届かなければ接頭辞でなくなるため、従来どおり短いキーと標準で確定する。
            if (!final && romaji.CustomTable?.Invoke()?.IsPartial(original.ToLowerInvariant()) == true) return;

            var analysis = romaji.AnalyzeFragmentForKana(original.ToLowerInvariant());
            var position = 0;
            var tokens = analysis.Tokens;
            for (var i = 0; i < tokens.Count; i++)
            {
                var length = tokens[i].Romaji.Length;
                var raw = original.Substring(position, length);
                // ん (n 1 つ) の後の っ + 子音 (meeting|ga の ngga = ん + っが) は、っ と が を別の単位にする。
                // 日本語で ん の後に っ を打つことはまず無く、英単語の最後の g (meeting) が が とつながって、英単語の区切りが無くなっていた。
                if (tokens[i].Kana is ['っ', _, ..] && raw.Length >= 2 && char.ToLowerInvariant(raw[0]) == char.ToLowerInvariant(raw[1]) &&
                    _units.Count > 0 && _units[^1] is { Kana: "ん" } previous && previous.Raw.Length == 1)
                {
                    _units.Add(new CompositionUnit("っ", raw[..1]));
                    _units.Add(new CompositionUnit(tokens[i].Kana[1..], raw[1..]));
                }
                // 英単語の最後の n + や行 (corn|yori の nyo = にょ) は、n を英単語に残して よ と分ける
                // (n が にょ とつながって、英単語の区切りが無くなっていた。cornyori が 小r二より になっていた)。
                else if (raw.Length >= 3 && raw[..2].Equals("ny", StringComparison.OrdinalIgnoreCase) &&
                         LettersBefore(_units.Count) + raw[..1] is var word && EndsWithEnglishWord(word) && !romaji.Analyze(word.ToLowerInvariant()).IsValid &&
                         romaji.AnalyzeFragment(raw[1..].ToLowerInvariant()) is { IsValid: true, Partial: "" } rest)
                {
                    _units.Add(new CompositionUnit("ん", raw[..1]));
                    var offset = 1;
                    foreach (var token in rest.Tokens)
                    {
                        _units.Add(new CompositionUnit(token.Kana, raw.Substring(offset, token.Romaji.Length)));
                        offset += token.Romaji.Length;
                    }
                }
                // ローマ字として読めない略語の最後の c + h / y (vrc|ya、vc|ha、jc|ha の cya・cha = ちゃ) は、c を略語に残して や・は と分ける
                // (c が ちゃ とつながって、略語の区切りが無くなっていた。vrcyaranai が vrちゃらない になっていた)。
                // 読める語 (mac|hi = まち) は日本語のことが多いので分けない。
                else if (raw.Length >= 3 && char.ToLowerInvariant(raw[0]) == 'c' && char.ToLowerInvariant(raw[1]) is 'h' or 'y' &&
                         EndsWithListedAbbreviation(raw[..1]) &&
                         romaji.AnalyzeFragment(raw[1..].ToLowerInvariant()) is { IsValid: true, Partial: "" } after)
                {
                    _units.Add(new CompositionUnit(raw[..1], raw[..1]));
                    var offset = 1;
                    foreach (var token in after.Tokens)
                    {
                        _units.Add(new CompositionUnit(token.Kana, raw.Substring(offset, token.Romaji.Length)));
                        offset += token.Romaji.Length;
                    }
                }
                // 英単語の最後の k + を (back|wo の kwo) は、k を英単語に残して を と分ける
                // (くぉ = kwo を足したため、英単語の直後の を が くぉ とつながる)。前が英字 1 文字かどうかではなく、
                // そこまでの英字が英単語になるかで決める (akwo → あくぉ、ikwo → いくぉ。本家 #960・#965)。
                else if (raw.Length == 3 && raw.Equals("kwo", StringComparison.OrdinalIgnoreCase) && EndsWithEnglishWordBeforeKwo())
                {
                    _units.Add(new CompositionUnit(raw[..1], raw[..1]));
                    _units.Add(new CompositionUnit("を", raw[1..]));
                }
                else _units.Add(new CompositionUnit(tokens[i].Kana, raw));
                position += length;
            }

            if (analysis.IsValid)
            {
                var rest = original[position..];
                _pending.Clear();
                if (final && rest.Length > 0)
                {
                    // 確定時: 残った n / nn は ん、それ以外の子音は英字のまま。
                    if (rest.ToLowerInvariant() is "n" or "nn") _units.Add(new CompositionUnit("ん", rest));
                    else if (rest.Any(Detection.RomajiTable.IsSymbolKeyChar) && romaji.CustomTable?.Invoke()?.IsPartial(rest.ToLowerInvariant()) == true)
                    {
                        foreach (var (kana, typed) in PartialRestUnits(rest)) _units.Add(new CompositionUnit(kana, typed));
                    }
                    else if (romaji.CustomTable?.Invoke()?.IsPartial(rest.ToLowerInvariant()) == true)
                        _units.Add(new CompositionUnit(romaji.ConvertForDisplay(rest.ToLowerInvariant(), final: true), rest));
                    else foreach (var c in rest) _units.Add(new CompositionUnit(c.ToString(), c.ToString()));
                }
                else
                {
                    _pending.Append(rest);
                }
                return;
            }

            // ローマ字として読めない文字 (google の l など) は英字 1 文字の単位にして、続きを読み直す。
            // 表のキーの途中だった記号は、表に届かなかったので従来の記号の規則 (全角化など) で 1 文字の単位にする。
            var unreadable = original[position];
            _units.Add(new CompositionUnit(Detection.RomajiTable.IsSymbolKeyChar(unreadable) ? Symbol(unreadable).ToString() : unreadable.ToString(), unreadable.ToString()));
            _pending.Clear();
            _pending.Append(original[(position + 1)..]);
        }
    }

    /// <summary>数字だけ (と . , : - /) の入力か。数字は半角のまま、Space で確定して空白を入れる (英語と同じ扱い)。</summary>
    public bool IsNumeric =>
        !KanaInput && _pending.Length == 0 && _units.Count > 0 && _units.Any(u => u.Raw.Any(char.IsAsciiDigit)) &&
        _units.All(u => u.Raw.All(c => char.IsAsciiDigit(c) || c is '.' or ',' or ':' or '-' or '/'));

    /// <summary>今の表示が英字 (か数字) だけか (Space で「確定して空白」にするかどうか)。</summary>
    public bool IsAlphanumeric => IsAlphanumericAt(final: false);

    /// <summary>今の表示が英字 (か数字) だけか。final なら打ち終わったとみなして判定する (Space・Enter のとき)。</summary>
    public bool IsAlphanumericAt(bool final) => Mode switch
    {
        DisplayMode.HalfWidthAlphanumeric or DisplayMode.FullWidthAlphanumeric => true,
        DisplayMode.Auto => IsNumeric || Segments(final).All(s => s.IsEnglish),
        _ => false,
    };

    /// <summary>自動判定の区間分け (Mode が Auto のときに使う)。</summary>
    /// <param name="final">打ち終わった (Space・Enter で確定・変換する) ときは true。英単語の打ちかけ (amaz → amazon) を英語の根拠にしない。</param>
    public IReadOnlyList<CompositionSegment> Segments(bool final = false)
    {
        // 1 キーごとに、表示・打ち間違いの直し・Space の扱いなどで何度も呼ばれる。区間分けは重い (打った文字のあらゆる区間を調べる) ので、
        // 打った内容と判定の条件が同じなら前の結果を使い回す。鍵は文字列を作らず、単位の列の版と条件の組で比べる (要件 111)。
        var key = CurrentSegmentsKey(final);
        var slot = final ? 1 : 0;
        if (_segmentsCache[slot] is { } cached && cached.Key.SameAs(key) && _pending.Equals(cached.Pending.AsSpan()))
        {
            return cached.Segments;
        }
        var pending = _pending.ToString();
        var result = SegmentsWithoutCache(final);
        _segmentsCache[slot] = (key, pending, result);
        return result;
    }

    /// <summary>覚えを使わずに区間分けを計算する (<see cref="Segments"/> の中身。要件 111 の照合のテストも、覚えた結果と比べるために呼ぶ)。</summary>
    internal IReadOnlyList<CompositionSegment> SegmentsWithoutCache(bool final)
    {
        var result = ComputeSegments(final);
        if (LaughterAfterKana) result = SplitLaughter(result);
        return result;
    }

    /// <summary>
    /// 設定「かな + w を笑いにする」: 英語の区間が、1 つのかなの音 + w (new・saw) だけなら、かな (ね・さ) と笑いの w に分ける (本家 #799)。
    /// 前が日本語 (またはなにも無い) ときだけ。前が英語の文 (I saw) のときは、英単語のまま。
    /// </summary>
    private IReadOnlyList<CompositionSegment> SplitLaughter(IReadOnlyList<CompositionSegment> segments)
    {
        List<CompositionSegment>? changed = null;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (segment.IsEnglish && segment.Raw.Length == 3 && segment.Raw[2] is 'w' && !PrecededByEnglish(segments, i) &&
                char.IsAsciiLetterLower(segment.Raw[0]) && char.IsAsciiLetterLower(segment.Raw[1]) &&
                _detector.Romaji.Analyze(segment.Raw[..2]) is { IsValid: true, Partial: "" } reading && reading.Kana.Length == 1)
            {
                // 前の分割で要素が増えた分、元の i とずれる。ずれ込んだ位置で書き換える (2 つ目以降が別の区間を書き換えていた)
                changed ??= [.. segments];
                var at = i + (changed.Count - segments.Count);
                changed[at] = new CompositionSegment(false, reading.Kana, segment.Raw[..2]);
                changed.Insert(at + 1, new CompositionSegment(true, "w", "w"));
            }
        }
        return changed ?? segments;
    }

    /// <summary>
    /// この区間の直前が英語の文脈か。空白の区間は読み飛ばす (I saw の I と saw の間の空白で、
    /// 英文の中の saw を さw にしない)。空白以外の区間が無ければ、入力欄の前の文を見る。
    /// </summary>
    private bool PrecededByEnglish(IReadOnlyList<CompositionSegment> segments, int index)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            if (string.IsNullOrWhiteSpace(segments[i].Raw)) continue;
            return segments[i].IsEnglish;
        }
        // 空白で区切った 1 語 (I ) の後ろは、文とまでは判定されないことがある。
        // 直前が英語の語なら英語の文脈として扱う (I saw の saw を さw にしない)。
        return PrecedingEnglishSentence || PrecedingEnglish == true;
    }

    /// <summary>
    /// この単位を含む区間の、前の空白でない区間が英語か (KeepLaughterAt 用)。
    /// 区間の表示 (SplitLaughter 後) をそのまま使い、単位の位置から区間をたどる。
    /// </summary>
    private bool PreviousSegmentIsEnglish(int unitIndex)
    {
        var segments = Segments();
        var unit = 0;
        for (var s = 0; s < segments.Count; s++)
        {
            var first = unit;
            var remaining = segments[s].Raw.Length;
            while (unit < _units.Count && remaining > 0)
            {
                remaining -= _units[unit].Raw.Length;
                unit++;
            }
            if (unitIndex < first || unitIndex >= unit) continue;
            for (var p = s - 1; p >= 0; p--)
            {
                if (string.IsNullOrWhiteSpace(segments[p].Raw)) continue;
                return segments[p].IsEnglish;
            }
            return PrecedingEnglishSentence || PrecedingEnglish == true;
        }
        return PrecedingEnglishSentence || PrecedingEnglish == true;
    }

    /// <summary>区間分けの覚え (0: 打っている途中、1: 打ち終わり)。入力途中の子音は、鍵とは別に覚えた文字列と中身で比べる (StringBuilder のまま比べるので、当たったときは文字列を作らない)。</summary>
    private readonly (SegmentsCacheKey Key, string Pending, IReadOnlyList<CompositionSegment> Segments)?[] _segmentsCache = new (SegmentsCacheKey, string, IReadOnlyList<CompositionSegment>)?[2];

    /// <summary>
    /// 今の区間分けの鍵 (要件 111)。今までの文字列の鍵 (<see cref="LegacySegmentsKey"/>) に入っていたものを、次の形で全部持つ。
    /// ・打った単位 (読みと英字): 単位の列の版 (<see cref="UnitList.Version"/>。列を変えるたびに進む)
    /// ・1 音確定の固定 (先頭の単位の英語 / 日本語と、入力途中の子音の英語 / 日本語): 固定の一覧そのもの (差し替えるだけで中は変えない) と、入力途中の子音の固定の値
    /// ・入力途中の子音: 鍵の外で、覚えた文字列と中身で比べる (<see cref="Segments"/>)
    /// ・前後・判定の強さ・学習の版など: <see cref="SegmentsConditions"/>
    /// ・学習 (LanguageMemory) とスペルチェッカー: 今までどおり同じものか (参照) で比べる
    /// 文字列の鍵に無かったが区間分けの計算が読んでいる 3 つ (キャレットの前が数字か・記号の幅・句読点) も条件に足した (足すと覚えが外れることが増えるだけで、結果は覚えを使わない計算と同じ)。
    /// </summary>
    internal SegmentsCacheKey CurrentSegmentsKey(bool final) => new(
        _units.Version, _frozen, _frozenPending,
        new SegmentsConditions(
            final, PrecedingEnglish, FollowingEnglish, PrecedingEnglishSentence, PrecedingWordStart, CompositionDetector.IsNewlineAfter(PrecedingTail),
            PrecedingOpener, KanaInput, CodeApp(), LaughterAfterKana, EnglishContinuation, EffectiveLevel, _detector.Memory?.Version ?? -1,
            CompositionDetector.IsNumberAfter(PrecedingTail), SymbolWidth(), Punctuation(), AfterPlainArgument, PrecedingTail, AfterLetter),
        _detector.Memory, _detector.SpellChecker);

    /// <summary>
    /// 区間分けの結果を決める条件のうち、打った内容・学習とスペルチェッカーの参照以外のもの (要件 111)。値で比べる (record struct の ==)。
    /// Final から MemoryVersion までは、今までの文字列の鍵の後半 (前後・判定の強さ・学習の版) と同じ並び。
    /// AfterNumber・SymbolWidth・Punctuation は文字列の鍵に無かったもの (区間分けが読む: 数字の直後の判定・/ : などの幅・数字の後ろの , を読点にするときの字)。
    /// AfterPlainArgument は要件 139 で足した (後ろの語を英語に寄せるか)。
    /// PrecedingTail は要件 147 で足した (英単語のすぐ後ろの made・demo を、前の語で決める)。
    /// AfterLetter は要件 143 で足した (すぐ後ろの deno を での と読むか)。
    /// </summary>
    internal readonly record struct SegmentsConditions(
        bool Final, bool? PrecedingEnglish, bool? FollowingEnglish, bool PrecedingEnglishSentence, bool PrecedingWordStart, bool AfterNewline,
        string? PrecedingOpener, bool KanaInput, bool CodeApp, bool LaughterAfterKana, bool EnglishContinuation, DetectionLevel Level, int MemoryVersion,
        bool AfterNumber, SymbolWidthStyle SymbolWidth, PunctuationStyle Punctuation, bool AfterPlainArgument, string? PrecedingTail, bool AfterLetter);

    /// <summary>区間分けの覚えの鍵 (要件 111)。<see cref="SameAs"/> で比べる。入力途中の子音は入っていない (<see cref="Segments"/> が別に比べる)。</summary>
    internal readonly struct SegmentsCacheKey(
        long unitsVersion, List<(string Raw, bool English)>? frozen, (string Pending, bool English)? frozenPending,
        SegmentsConditions conditions, LanguageMemory? memory, Detection.IWordChecker? spellChecker)
    {
        public long UnitsVersion { get; } = unitsVersion;
        public List<(string Raw, bool English)>? Frozen { get; } = frozen;
        public (string Pending, bool English)? FrozenPending { get; } = frozenPending;
        public SegmentsConditions Conditions { get; } = conditions;
        public LanguageMemory? Memory { get; } = memory;
        public Detection.IWordChecker? SpellChecker { get; } = spellChecker;

        /// <summary>同じ鍵か。固定の一覧・学習・スペルチェッカーは同じもの (参照) かで比べる。</summary>
        public bool SameAs(SegmentsCacheKey other) =>
            UnitsVersion == other.UnitsVersion && ReferenceEquals(Frozen, other.Frozen) && Nullable.Equals(FrozenPending, other.FrozenPending) &&
            Conditions == other.Conditions && ReferenceEquals(Memory, other.Memory) && ReferenceEquals(SpellChecker, other.SpellChecker);
    }

    /// <summary>
    /// 要件 111 より前の、区間分けの結果を決めるもの (打った単位・入力途中の子音・前後・判定の強さ・学習した語の版) をつないだ文字列の鍵。
    /// 今の鍵 (<see cref="CurrentSegmentsKey"/>) が、これに入っていたものを 1 つも落としていないことを照合のテストで確かめるために残す (製品では呼ばない)。
    /// </summary>
    internal string LegacySegmentsKey(bool final)
    {
        var key = new StringBuilder();
        foreach (var unit in _units) key.Append(unit.Kana).Append('\u0001').Append(unit.Raw).Append('\u0002');
        var frozen = FrozenCount(_units);
        for (var i = 0; i < frozen; i++) key.Append(_frozen![i].English ? 'E' : 'J');
        if (PendingFrozen(frozen, _units.Count)) key.Append(_frozenPending!.Value.English ? 'e' : 'j');
        key.Append('\u0003').Append(_pending).Append('\u0003')
            .Append(PrecedingEnglish switch { true => 'E', false => 'J', null => '-' })
            .Append(FollowingEnglish switch { true => 'E', false => 'J', null => '-' })
            .Append(PrecedingEnglishSentence ? 'S' : '-').Append(PrecedingWordStart ? 'W' : '-').Append(CompositionDetector.IsNewlineAfter(PrecedingTail) ? 'N' : '-').Append(PrecedingOpener ?? "-").Append(KanaInput ? 'K' : '-').Append(CodeApp() ? 'C' : '-').Append(final ? 'F' : '-').Append(LaughterAfterKana ? 'L' : '-').Append(EnglishContinuation ? 'P' : '-')
            .Append((int)EffectiveLevel).Append(':').Append(_detector.Memory?.Version ?? -1);
        return key.ToString();
    }

    /// <summary>
    /// 単位の列 (要件 111)。中身を変える操作 (足す・差し込む・消す・置き換える・空にする) のたびに <see cref="Version"/> を進める。
    /// 区間分けの覚えの鍵はこの版を使うので、列を変える操作はすべてここを通す (List を直接持たないので、版の進め忘れが起きない)。
    /// 中身が同じに戻っても版は戻らない (覚えが外れて計算し直すだけで、結果は変わらない)。
    /// </summary>
    private sealed class UnitList : IReadOnlyList<CompositionUnit>
    {
        private readonly List<CompositionUnit> _items = [];

        /// <summary>中身を変えた回数。</summary>
        public long Version { get; private set; }

        public int Count => _items.Count;

        public CompositionUnit this[int index]
        {
            get => _items[index];
            set
            {
                _items[index] = value;
                Version++;
            }
        }

        public void Add(CompositionUnit unit)
        {
            _items.Add(unit);
            Version++;
        }

        public void AddRange(IEnumerable<CompositionUnit> units)
        {
            _items.AddRange(units);
            Version++;
        }

        public void Insert(int index, CompositionUnit unit)
        {
            _items.Insert(index, unit);
            Version++;
        }

        public void InsertRange(int index, IEnumerable<CompositionUnit> units)
        {
            _items.InsertRange(index, units);
            Version++;
        }

        public void RemoveAt(int index)
        {
            _items.RemoveAt(index);
            Version++;
        }

        public void RemoveRange(int index, int count)
        {
            _items.RemoveRange(index, count);
            Version++;
        }

        public void Clear()
        {
            _items.Clear();
            Version++;
        }

        /// <summary>foreach で割り当てを作らないよう、List の列挙子をそのまま返す。</summary>
        public List<CompositionUnit>.Enumerator GetEnumerator() => _items.GetEnumerator();

        IEnumerator<CompositionUnit> IEnumerable<CompositionUnit>.GetEnumerator() => _items.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }

    private IReadOnlyList<CompositionSegment> ComputeSegments(bool final)
    {
        var segments = SegmentUnits(_units, final);
        return TrailingNumberComma(HalfWidthOpeners(segments, final) is { } adjusted ? SegmentUnits(adjusted, final) : segments);
    }

    /// <summary>
    /// 数字のすぐ後ろで打ち終えた , (100,) を、英語の区間から切り離して日本語の区間の読点にする (要件 081)。
    /// 区間にしておくので、Enter・Space→確定・F6・変換のどの経路でも表示と同じ読点になる。対象でなければそのまま。
    /// </summary>
    private IReadOnlyList<CompositionSegment> TrailingNumberComma(IReadOnlyList<CompositionSegment> segments)
    {
        if (!EndsWithNumberComma || segments.Count == 0 || segments[^1] is not { Raw: [.., ','] } last) return segments;
        var result = segments.Take(segments.Count - 1).ToList();
        if (last.IsEnglish)
        {
            // 英語の区間 (100, や x64,): , だけを日本語の区間にする
            if (last.Raw.Length > 1) result.Add(last with { Raw = last.Raw[..^1] });
            result.Add(new CompositionSegment(false, Symbol(',').ToString(), ","));
        }
        else if (last.Kana.EndsWith(','))
        {
            // 日本語の区間の中の数字 (きょうは100,): 読みの末尾の , を読点にする
            result.Add(last with { Kana = last.Kana[..^1] + Symbol(',') });
        }
        else return segments;
        return result;
    }

    /// <summary>区間分け。1 音確定で固定した先頭の単位 (<see cref="_frozen"/>) はそのままの英語 / 日本語にし、残りだけを判定する。</summary>
    private IReadOnlyList<CompositionSegment> SegmentUnits(IReadOnlyList<CompositionUnit> units, bool final)
    {
        var frozen = FrozenCount(units);
        var pendingFrozen = PendingFrozen(frozen, units.Count);
        // コード系アプリの語の頭で、打った英字まるごとがコマンド名 (cd・ls・make) なら、打ち終わり (確定・Space・Tab・Enter) だけ英字にする (K79)。
        // 打っている間は今までの見え方。判定の強さ「手動」・かな入力・語の頭でない (日本語を確定した直後) ときは何も変えない。
        if (final && CommandNameInput(units, frozen, pendingFrozen) is { } command) return [new CompositionSegment(true, "", command)];
        if (frozen == 0 && !pendingFrozen)
        {
            // コマンドの後ろの n も、打ち終わりで ん に変えず、見えているとおり英字にする (rm n log。要件 139)
            if (final && IsLoneNArgument) return [new CompositionSegment(true, "", "n")];
            var segments = _detector.Segment(units, Pending, PrecedingEnglishFor(units), FollowingEnglish, EffectiveLevel, PrecedingEnglishSentence, KanaInput, final, PrecedingWordStart, PrecedingOpener, CompositionDetector.IsNewlineAfter(PrecedingTail), CompositionDetector.IsNumberAfter(PrecedingTail), CodeApp(), AfterCommand, PrecedingTail, AfterLetter);
            return NumberedRedirect(units, segments, final) ?? BySentence(units, segments, final);
        }
        var result = new List<CompositionSegment>();
        void Add(CompositionSegment segment)
        {
            // 同じ言語が続くなら 1 つの区間にする (変換で 1 つの読みとして扱うため)。英語の区間の Kana は空のまま。
            if (result.Count > 0 && result[^1].IsEnglish == segment.IsEnglish)
            {
                result[^1] = new CompositionSegment(segment.IsEnglish, result[^1].Kana + segment.Kana, result[^1].Raw + segment.Raw, result[^1].Protected && segment.Protected, result[^1].FileName && segment.FileName);
            }
            else result.Add(segment);
        }
        for (var i = 0; i < frozen; i++) Add(new CompositionSegment(_frozen![i].English, _frozen[i].English ? "" : units[i].Kana, units[i].Raw));
        if (pendingFrozen) Add(new CompositionSegment(_frozenPending!.Value.English, "", Pending));
        else if (frozen < units.Count || _pending.Length > 0)
        {
            var precedingEnglish = result[^1].IsEnglish;
            var precedingTail = PrecedingTail + string.Concat(result.Select(s => s.IsEnglish ? s.Raw : s.Kana));
            foreach (var segment in _detector.Segment([.. units.Skip(frozen)], Pending, precedingEnglish, FollowingEnglish, EffectiveLevel,
                         PrecedingEnglishSentence && precedingEnglish, KanaInput, final,
                         // 1 音確定のあとの続きは、直前の単位が空白・開きの記号のときだけ語の頭 (確定した 1 音の直後の /ashita は守らない)
                         CompositionDetector.IsWordBoundaryRaw(units[frozen - 1].Raw), codeApp: CodeApp(), precedingTail: precedingTail)) Add(segment);
        }
        return result;
    }

    /// <summary>
    /// コード系アプリ (ターミナル) の語の頭の、数字 1 つ + > &lt; で始まるリダイレクト (2>&amp;1・2>/dev/null・2> err.log) なら、数字と記号を打ったままの英語の区間に切り離した結果。違えば null (要件 136)。
    /// 変えるのは記号の幅と、記号のすぐ後ろのパス・変数を守ること (/dev/null) だけ。記号のすぐ後ろの語の英語 / 日本語は、今までの結果 (segments) のまま。
    /// 後ろの語が英語でない形 (2>りんご・2>すし) と、数字・ほかの記号・英字 1 文字が続く形 (2>1・2>=1・0&lt;x) は今までどおり。
    /// </summary>
    private IReadOnlyList<CompositionSegment>? NumberedRedirect(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments, bool final)
    {
        if (units.Count < 2 || units[0].Raw is not [>= '0' and <= '9'] || units[1].Raw is not (">" or "<")) return null;
        if (KanaInput || EffectiveLevel == DetectionLevel.Manual || !PrecedingWordStart || !CodeApp()) return null;
        // 設定「かな + w を笑いにする」が ON なら、分けた後の形 (new → ね + w) で後ろの語を見る。切り離した後では、数字と記号が前の英語に見えて分けられない
        if (LaughterAfterKana) segments = SplitLaughter(segments);
        string Raw(int i) => i < units.Count ? units[i].Raw : "";
        // 記号としての読みのままか。カスタムローマ字表で別のかなを割り当てた記号 (; → っ) は、シェルの記号と見ない。
        // 記号の幅の設定は読まない (区間の覚えの鍵に無い設定もあるので、読むと、入力の途中で設定を変えたときに見え方がずれる)
        bool IsSymbol(int i) => SymbolsToHalfWidth(units[i].Kana) == units[i].Raw || units[i] is { Raw: "-", Kana: "ー" };
        // end は、打ったまま残す数字と記号の終わり
        var end = 2;
        var joinsNumbers = Raw(2) == "&" && (Raw(3) is [>= '0' and <= '9'] || Raw(3) == "-" && IsSymbol(3) || units.Count == 3 && _pending.Length == 0);
        if (joinsNumbers)
        {
            // 番号どうしをつなぐ形 (2>&1・2>&-)。すぐ後ろに続くシェルの記号 (2>&1&・2>&1|less) と閉じの引用符 ("make 2>&1") も含める
            end = Math.Min(4, units.Count);
            while (Raw(end) is "&" or "|" or ";" or ")" or ">" or "<" or "\"" or "'" or "`" && IsSymbol(end)) end++;
        }
        else if (Raw(2) == Raw(1) || Raw(1) == ">" && Raw(2) == "|" || Raw(1) == "<" && Raw(2) == ">") end = 3;
        var head = new CompositionSegment(true, "", string.Concat(units.Take(end).Select(u => u.Raw)));
        if (end == units.Count && _pending.Length == 0) return [head];
        if (Raw(end) is "/" or "~" or "." or "$")
        {
            // 記号の後ろを語の頭として見て、パス・変数なら守る。打ち始め (2>/・2>~/・2>../) も、記号だけのうちから打ったまま見せる
            var starting = _pending.Length == 0 && units.Skip(end).All(u => u.Raw is "/" or "~" or "." or "$");
            var target = _detector.Segment([.. units.Skip(end)], Pending, precedingEnglish: starting, FollowingEnglish, EffectiveLevel, final: final, precedingOpener: PrecedingOpener);
            // ドットファイル (.zover|desu) は、先頭の区間でなくなるので、打ち間違いの直しから守る印を付ける (EnglishMask)
            if (target[0].IsEnglish) return [head, target[0] with { Protected = true }, .. target.Skip(1)];
        }
        // 数字と記号は、今までの結果の先頭の日本語の区間にある。ここまで届かなければ、数字が名前の一部 (1>&2log_file) なのでリダイレクトと見ない
        if (segments[0].IsEnglish || segments[0].Raw.Length < end) return null;
        if (!joinsNumbers && !EnglishWordAt(units, segments, end)) return null;
        // 数字と記号の単位は、読みも打った文字も 1 文字ずつ
        var first = segments[0] with { Raw = segments[0].Raw[end..], Kana = segments[0].Kana[end..] };
        return first.Raw.Length > 0 ? [head, first, .. segments.Skip(1)] : [head, .. segments.Skip(1)];
    }

    /// <summary>
    /// 先頭の区間が単位 start の手前で終わり、そこから続く英字の並び (2 文字以上) が全部、英語の区間か (2>|err|.log)。start より前は 1 文字ずつの単位。
    /// ファイル名 (2>|b.txt。要件 137) は、1 文字の名前でも英語の区間。
    /// </summary>
    private bool EnglishWordAt(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments, int start)
    {
        if (segments is [_, { FileName: true }, ..] && segments[0].Raw.Length == start) return true;
        var letters = 0;
        var i = start;
        for (; i < units.Count && IsLetters(units[i].Raw); i++) letters += units[i].Raw.Length;
        if (i == units.Count && IsLetters(Pending)) letters += _pending.Length;
        if (letters < 2 || segments[0].Raw.Length != start) return false;
        for (var s = 1; s < segments.Count && letters > 0; s++)
        {
            if (!segments[s].IsEnglish) return false;
            letters -= segments[s].Raw.Length;
        }
        return letters <= 0;
    }

    private string? CommandNameInput(IReadOnlyList<CompositionUnit> units, int frozen, bool pendingFrozen) =>
        frozen == 0 && !pendingFrozen && !KanaInput && EffectiveLevel != DetectionLevel.Manual && PrecedingWordStart && CodeApp() &&
        string.Concat(units.Select(u => u.Raw)) + Pending is var command && CompositionDetector.CommandNames.Contains(command) ? command : null;

    /// <summary>前の文字が、変換するかなの無い引数 (x・v2・gpg。<see cref="PlainArgument"/>) を空白つきで確定したものか。Controller が渡す (要件 139)。既定は false。</summary>
    public Func<string?, bool> EndsWithPlainArgument { get; set; } = _ => false;

    /// <summary>
    /// 変換するかなの無い引数を空白つきで確定した、そのすぐ後ろか (API v2 |)。
    /// 記号・オプション・ファイル名には英語の語 (コマンド) の後ろとして働くが、文字・数字で始まる語は、日本語の文の続きかもしれないので英語に寄せない
    /// (API v2 de kaku の で、API v2 a-kaibu の あー、API v2 60fpsmade の まで)。
    /// </summary>
    private bool AfterPlainArgument => EndsWithPlainArgument(PrecedingTail);

    private bool? PrecedingEnglishFor(IReadOnlyList<CompositionUnit> units) =>
        (units.Count > 0 ? units[0].Raw : Pending) is [var first, ..] && char.IsAsciiLetterOrDigit(first) && AfterPlainArgument ? null : PrecedingEnglish;

    /// <summary>コード系アプリで、同じ行の英語の語 (コマンド) と空白のすぐ後ろから打っているか (grep |x)。字下げした行の頭は含まない。</summary>
    private bool AfterCommandOnThisLine => AfterCommand && !CompositionDetector.IsNewlineAfter(PrecedingTail);

    /// <summary>コマンドの後ろに打った n 1 文字か (rm n log)。行の頭の n は、今までどおり ん。</summary>
    public bool IsLoneNArgument => Mode == DisplayMode.Auto && !KanaInput && EffectiveLevel != DetectionLevel.Manual && AfterCommandOnThisLine && Raw == "n";

    /// <summary>
    /// コード系アプリで、打ち終わりの形で見ても打ったままの半角で、変換するかなの無い語 (x・xf・file2・v1.0.0) なら、その文字。違えば null (要件 139)。
    /// 1 番目の候補は打ったままの文字なので、候補を選び直さずに続けて打ったら、Space は引数の区切りだったとみて空白を入れる (grep x log が grep xlog になっていた)。
    /// コマンドの後ろでは英字を含む語、行の頭などほかの語の頭では英字だけの語 (gpg・k)。英単語 + 数字 (iphone15) は、行の頭では今までどおり (要件 030)。
    /// 打っている途中の見え方では決めない: 途中だけ英字に見える de・no まで英字になる (Claude Code de kaku)。
    /// </summary>
    public string? PlainArgument()
    {
        if (Mode != DisplayMode.Auto || KanaInput || EffectiveLevel == DetectionLevel.Manual || !CodeApp()) return null;
        var raw = Raw;
        if (!raw.Any(char.IsAsciiLetter)) return null;
        var allowed = AfterCommandOnThisLine ? raw.All(c => c is > ' ' and <= '~') : PrecedingWordStart && raw.All(char.IsAsciiLetter);
        return allowed && Display(final: true) == raw ? raw : null;
    }

    /// <summary>打ち終わりの区分が、一覧のコマンド名 1 区間 (コード系アプリで英字に確定する) か。確定し直しの対象から除くために Controller が見る。</summary>
    public bool IsCommandName => Mode == DisplayMode.Auto && CommandNameInput(_units, FrozenCount(_units), PendingFrozen(FrozenCount(_units), _units.Count)) is not null;

    /// <summary>英数字以外の半角の記号 1 文字か (! . , ? など)。</summary>
    private static bool IsAsciiSymbol(string raw) => raw is [var c] && c is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(c);

    /// <summary>開きの記号と、その閉じの記号。</summary>
    // [ ] は日本語の入力では「」なので、英語の前後でも半角にしない
    private static readonly Dictionary<string, string> Openers = new() { ["("] = ")", ["{"] = "}", ["\""] = "\"", ["'"] = "'", ["`"] = "`" };

    /// <summary>
    /// 開きの記号 (「(」「"」) は打った時点ではまだ後ろが分からないので全角になる。後ろが分かったら、
    /// すぐ後ろが英語 ((Ooh) か、対になる閉じの記号が半角 ("…Go Through!") なら、開きの記号も半角にした単位の並びを返す。変えなければ null。
    /// ("打ち上げ話はGo Through!" の最初の " だけ全角 ” になっていた、(Ooh … wow…) の ( だけ全角 （ になっていた)
    /// </summary>
    private List<CompositionUnit>? HalfWidthOpeners(IReadOnlyList<CompositionSegment> segments, bool final = false)
    {
        var adjusted = HalfWidthOpenersCore(segments);
        if (HalfWidthWikiLinks(adjusted ?? (IReadOnlyList<CompositionUnit>)_units) is { } linked) adjusted = linked;
        if (HalfWidthMarkdownLinks(adjusted ?? (IReadOnlyList<CompositionUnit>)_units) is { } marked) adjusted = marked;
        if (HalfWidthAddressSymbols(adjusted ?? (IReadOnlyList<CompositionUnit>)_units, segments) is { } addressed) adjusted = addressed;
        return HalfWidthLeadingBang(adjusted ?? (IReadOnlyList<CompositionUnit>)_units, segments, final) is { } banged ? banged : adjusted;
    }

    /// <summary>URL・パス・時刻・日付で使う記号。「記号の幅」がすべて全角でも、英字・数字と隣り合うときは打ったままの半角にする (要件 069)。</summary>
    private static readonly HashSet<string> AddressSymbols = ["/", ":", "\\", "@", "#"];

    /// <summary>
    /// 「記号の幅」がすべて全角のとき、/ : \ @ # が英字 (英語の区間・打ったままの英字)・数字、または半角に戻した同じ記号と隣り合うなら、
    /// 打ったままの半角にした単位の並びを返す。変えなければ null (要件 069。https://…・10:30・2026/12/03・C:\Users・/usr/local が全角にならないように)。
    /// 未設定 (今までの動き) では、これらは初めから半角なので何もしない。
    /// </summary>
    private List<CompositionUnit>? HalfWidthAddressSymbols(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments)
    {
        if (SymbolWidth() != SymbolWidthStyle.FullWidth || !units.Any(u => AddressSymbols.Contains(u.Raw) && u.Kana != u.Raw)) return null;
        var english = new List<bool>();
        foreach (var segment in segments) foreach (var _ in segment.Raw) english.Add(segment.IsEnglish);
        var offsets = new int[units.Count];
        for (int i = 0, offset = 0; i < units.Count; offset += units[i].Raw.Length, i++) offsets[i] = offset;

        List<CompositionUnit>? adjusted = null;
        bool IsAsciiNeighbor(int k)
        {
            var u = (adjusted ?? units)[k];
            if (AddressSymbols.Contains(u.Raw)) return u.Kana == u.Raw;
            return u.Raw.Length > 0 && char.IsAsciiLetterOrDigit(u.Raw[0]) &&
                (u.Kana == u.Raw || (offsets[k] < english.Count && english[offsets[k]]));
        }
        // 後ろがまだ確定していない英字 (Pending) で、英語の区間なら、英字と隣り合うとみなす。
        var pendingEnglish = Pending.Length > 0 && segments.Count > 0 && segments[^1].IsEnglish;
        // :// のように続く記号は、1 つ半角に戻すと隣も戻るので、変わらなくなるまで繰り返す。
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 0; i < units.Count; i++)
            {
                var u = (adjusted ?? units)[i];
                if (!AddressSymbols.Contains(u.Raw) || u.Kana == u.Raw) continue;
                var next = i + 1 < units.Count ? IsAsciiNeighbor(i + 1) : pendingEnglish;
                if (!(i > 0 && IsAsciiNeighbor(i - 1)) && !next) continue;
                adjusted ??= [.. units];
                adjusted[i] = u with { Kana = u.Raw };
                changed = true;
            }
        }
        return adjusted;
    }

    /// <summary>
    /// 入力の頭 (語の頭) の ! のすぐ後ろが英語 (!git status・!ls。Claude Code・Jupyter の ! コマンド。本家 #2954) なら、! を半角にした単位の並びを返す。変えなければ null (要件 086)。
    /// 「すぐ後ろが英語」は、英字で始まる英語の区間か、かなに読めない英字だけが 2 文字以上、空白か入力の終わりまで続く形 (ls・cd)。後ろの英語が w だけ (笑いの www・!wwwnani) なら変えない。
    /// 後ろが日本語 (!chuui)・数字・記号、文の終わり (sugoi!)、語の途中 (yatta! google)、入力の途中の ! は今までどおり。
    /// </summary>
    private List<CompositionUnit>? HalfWidthLeadingBang(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments, bool final)
    {
        if (KanaInput || EffectiveLevel == DetectionLevel.Manual || !PrecedingWordStart || FrozenCount(units) > 0) return null;
        if (units.Count == 0 || units[0].Raw != "!" || units[0].Kana == "!") return null;
        if (!BangBeforeEnglishSegment(units, segments) && !BangBeforeUnreadableLetters(units, final)) return null;
        var adjusted = units.ToList();
        adjusted[0] = units[0] with { Kana = "!" };
        return adjusted;
    }

    /// <summary>! (先頭の 1 文字) のすぐ後ろの英字が、英語の区間にあるか。</summary>
    private bool BangBeforeEnglishSegment(IReadOnlyList<CompositionUnit> units, IReadOnlyList<CompositionSegment> segments)
    {
        var next = units.Count > 1 ? units[1].Raw : Pending;
        if (next.Length == 0 || !char.IsAsciiLetter(next[0])) return false;
        var offset = 0;
        foreach (var segment in segments)
        {
            // ! の次の文字 (打った並びの 2 文字目) を含む区間
            // 英語の区間でも、w だけ (笑いの www。後ろに日本語が続く !wwwnani も) なら変えない
            // 英字 1 文字だけの区間 (!A・!Iga の I) も変えない (かなに読めない英字と同じく 2 文字以上)
            if (offset + segment.Raw.Length > 1)
                return segment.IsEnglish && segment.Raw.TrimStart('!') is { Length: >= 2 } word && char.IsAsciiLetter(word[1]) && !IsLaughterOnly(word);
            offset += segment.Raw.Length;
        }
        return false;
    }

    /// <summary>! のすぐ後ろから空白か入力の終わりまでが、かなに読めない英字だけで 2 文字以上か (ls・cd)。打ちかけの子音は、打ち終わりで英字のまま残るときだけ数える。</summary>
    private bool BangBeforeUnreadableLetters(IReadOnlyList<CompositionUnit> units, bool final)
    {
        var letters = new StringBuilder();
        var i = 1;
        for (; i < units.Count && !units[i].Raw.All(char.IsWhiteSpace); i++)
        {
            if (units[i].Kana != units[i].Raw || !units[i].Raw.All(char.IsAsciiLetter)) return false;
            letters.Append(units[i].Raw);
        }
        if (i == units.Count && Pending.Length > 0)
        {
            if (!final || !Pending.All(char.IsAsciiLetter) || PendingText(final: true) != Pending) return false;
            letters.Append(Pending);
        }
        return letters.Length >= 2 && !IsLaughterOnly(letters.ToString());
    }

    private static bool IsLaughterOnly(string letters) => letters.All(c => c is 'w' or 'W');

    /// <summary>
    /// [[ と、あとに続く ]] (Obsidian のウィキリンク [[ノート名]]。本家 #1676) は、4 つとも半角にした単位の並びを返す。変えなければ null (要件 013)。
    /// [ が 1 つの「」と、閉じない [[・開かない ]] は今までどおり (日本語の入力では [ ] は「」)。
    /// </summary>
    private List<CompositionUnit>? HalfWidthWikiLinks(IReadOnlyList<CompositionUnit> units)
    {
        if (KanaInput) return null;
        List<CompositionUnit>? adjusted = null;
        for (var i = 0; i + 1 < units.Count; i++)
        {
            if (units[i].Raw != "[" || units[i + 1].Raw != "[") continue;
            // [ が 3 つ以上続くときは、閉じにいちばん近い [[ と組ませる (Shift+↓ で 1 音ずつ確定しても、見えていた形が変わらない)
            if (i + 2 < units.Count && units[i + 2].Raw == "[") continue;
            var closing = -1;
            for (var k = i + 2; k + 1 < units.Count; k++)
            {
                // 閉じの前に別の [[ があれば、その内側の [[ と組ませる (この [[ は組ませない)
                if (units[k].Raw == "[" && units[k + 1].Raw == "[") break;
                if (units[k].Raw == "]" && units[k + 1].Raw == "]") { closing = k; break; }
            }
            if (closing < 0) continue;
            adjusted ??= [.. units];
            foreach (var at in new[] { i, i + 1, closing, closing + 1 }) adjusted[at] = units[at] with { Kana = units[at].Raw };
            // 埋め込み (![[画像.png]]) の ! も半角 (要件 168)
            if (i > 0 && units[i - 1].Raw == "!") adjusted[i - 1] = units[i - 1] with { Kana = "!" };
            i = closing + 1;
        }
        return adjusted;
    }

    /// <summary>
    /// Markdown のリンク [文](行き先) と画像 ![文](行き先) は、記号を半角に、行き先を打ったままの英字にした単位の並びを返す。変えなければ null (要件 168)。
    /// 行き先が URL・パス・見出し (#…)・拡張子のある名前と分かるときだけ (<see cref="IsLinkTarget"/>)。[kagi](kagi) は今までどおり 「かぎ」(かぎ)。
    /// 文 ([ ] の中) は今の判定どおり (日本語はかな・漢字)。閉じていない・行き先に空白がある形も、今までどおり。
    /// </summary>
    private List<CompositionUnit>? HalfWidthMarkdownLinks(IReadOnlyList<CompositionUnit> units)
    {
        if (KanaInput) return null;
        List<CompositionUnit>? adjusted = null;
        for (var middle = 1; middle + 2 < units.Count; middle++)
        {
            if (units[middle].Raw != "]" || units[middle + 1].Raw != "(") continue;
            var open = middle - 1;
            while (open >= 0 && units[open].Raw is not ("[" or "]")) open--;
            if (open < 0 || units[open].Raw != "[" || open > 0 && units[open - 1].Raw == "[") continue;
            var target = new StringBuilder();
            var close = middle + 2;
            for (; close < units.Count && units[close].Raw != ")"; close++) target.Append(units[close].Raw);
            if (close == units.Count || !IsLinkTarget(target.ToString())) continue;
            adjusted ??= [.. units];
            var start = open > 0 && units[open - 1].Raw == "!" ? open - 1 : open;
            for (var at = start; at <= close; at++)
            {
                if (at <= open || at >= middle) adjusted[at] = units[at] with { Kana = units[at].Raw };
            }
            middle = close;
        }
        return adjusted;
    }

    /// <summary>リンクの行き先と分かる文字列か: https:// などの URL・/ ./ ../ # で始まる・半角の「名前.拡張子」(よくある拡張子・ドメインだけ)。空白と半角でない文字があれば違う。</summary>
    private static bool IsLinkTarget(string text)
    {
        if (text.Length < 2 || text.Any(c => c is <= ' ' or > '~')) return false;
        if (text[0] is '#' or '/' || text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)) return true;
        if (text.IndexOf("://", StringComparison.Ordinal) > 0 || text.StartsWith("mailto:", StringComparison.Ordinal)) return true;
        // 裸の名前 (a.png・example.com) は、後ろがよくある拡張子・ドメインのときだけ。文の区切り (kyou.hareta → きょう。はれた) を英字にしない
        // フォルダーつき (images/a.png) は最後の部分、ドメインつき (example.com/ka) は最初の部分で見る
        var parts = text.Split('#', '?')[0].Split('/');
        return HasLinkSuffix(parts[0]) || HasLinkSuffix(parts[^1]);

        static bool HasLinkSuffix(string name)
        {
            var dot = name.LastIndexOf('.');
            return dot > 0 && char.IsAsciiLetterOrDigit(name[dot - 1]) && LinkSuffixes.Contains(name[(dot + 1)..].ToLowerInvariant());
        }
    }

    /// <summary>
    /// リンクの行き先の、よくある拡張子とドメイン (要件 168)。ローマ字として読み切れるもの (io・me・co・ai・go・java) は、日本語の文と見分けられないので入れない
    /// (https:// や ./ を付ければ効く)。
    /// </summary>
    private static readonly HashSet<string> LinkSuffixes =
    [
        "md", "markdown", "txt", "pdf", "png", "jpg", "jpeg", "gif", "svg", "webp", "html", "htm", "css", "js", "ts", "tsx", "jsx", "json", "yaml", "yml", "csv", "tsv", "xml",
        "py", "rb", "rs", "swift", "cpp", "cs", "sh", "zip", "mp3", "mp4", "mov", "wav", "docx", "xlsx", "pptx", "com", "net", "org", "jp", "dev", "app",
    ];

    private List<CompositionUnit>? HalfWidthOpenersCore(IReadOnlyList<CompositionSegment> segments)
    {
        if (KanaInput || !_units.Any(u => Openers.ContainsKey(u.Raw) && u.Kana != u.Raw)) return null;
        // 打った英字の 1 文字ずつが英語の区間か
        var english = new List<bool>();
        foreach (var segment in segments) foreach (var _ in segment.Raw) english.Add(segment.IsEnglish);
        var offsets = new int[_units.Count];
        for (int i = 0, offset = 0; i < _units.Count; offset += _units[i].Raw.Length, i++) offsets[i] = offset;
        bool IsHalf(int i) => _units[i].Kana == _units[i].Raw || (offsets[i] < english.Count && english[offsets[i]]);

        List<CompositionUnit>? adjusted = null;
        for (var i = 0; i < _units.Count; i++)
        {
            if (!Openers.TryGetValue(_units[i].Raw, out var closer) || _units[i].Kana == _units[i].Raw) continue;
            // バッククォートが続く (```python のコードフェンス) ときは、その並びの次の文字を見る
            var after = i + 1;
            while (_units[i].Raw == "`" && after < _units.Count && _units[after].Raw == "`") after++;
            var nextIsEnglish = after < _units.Count ? offsets[after] < english.Count && english[offsets[after]] && char.IsAsciiLetter(_units[after].Raw[0])
                : Pending.Length > 0 && segments.Count > 0 && segments[^1].IsEnglish;
            var closing = Enumerable.Range(after, _units.Count - after).FirstOrDefault(k => _units[k].Raw == closer, -1);
            // 閉じの記号が英語の語のすぐ後ろ (間の記号 ! . は飛ばす: …Through!") なら、閉じも、間の記号も半角にする
            var afterEnglish = -1;
            if (closing > i)
            {
                var k = closing - 1;
                while (k > i && IsAsciiSymbol(_units[k].Raw)) k--;
                if (k > i && offsets[k] < english.Count && english[offsets[k]] && char.IsAsciiLetter(_units[k].Raw[^1])) afterEnglish = k;
            }
            // まだ閉じていない開きの記号の後ろに英語の語がある ("打ち上げ話はGo + Space で確定するとき) も半角 (英語の文を続けて打っている)
            var unclosedBeforeEnglish = closing < 0 && Enumerable.Range(i + 1, _units.Count - i - 1)
                .Any(k => offsets[k] < english.Count && english[offsets[k]] && char.IsAsciiLetter(_units[k].Raw[0]));
            if (!nextIsEnglish && !(closing >= 0 && IsHalf(closing)) && afterEnglish < 0 && !unclosedBeforeEnglish) continue;
            adjusted ??= [.. _units];
            adjusted[i] = _units[i] with { Kana = _units[i].Raw };
            for (var k = afterEnglish + 1; afterEnglish >= 0 && k <= closing; k++) adjusted[k] = _units[k] with { Kana = _units[k].Raw };
        }
        return adjusted;
    }

    /// <summary>判定の強さが「手動」のとき、標準の判定なら英字にする部分 (提案)。無ければ null。</summary>
    public string? Suggestion()
    {
        if (Mode != DisplayMode.Auto || EffectiveLevel != DetectionLevel.Manual || IsNumeric) return null;
        var suggested = _detector.Segment(_units, Pending, PrecedingEnglish, FollowingEnglish, DetectionLevel.Balanced, PrecedingEnglishSentence, KanaInput, startsWord: PrecedingWordStart, precedingOpener: PrecedingOpener, afterNewline: CompositionDetector.IsNewlineAfter(PrecedingTail), afterNumber: CompositionDetector.IsNumberAfter(PrecedingTail),
            codeApp: CodeApp(), afterCommand: AfterCommand, precedingTail: PrecedingTail, afterLetter: AfterLetter);
        if (!suggested.Any(s => s.IsEnglish) || suggested.SequenceEqual(Segments())) return null;
        return string.Join(" ", suggested.Where(s => s.IsEnglish).Select(s => s.Raw));
    }

    /// <summary>
    /// 入力欄のキャレットの前の確定済みの文字が英語なら true、日本語なら false、分からなければ null。
    /// 英語とも日本語とも読める語 (sushi など) の扱いを、後ろ (<see cref="FollowingEnglish"/>) と合わせて決める。
    /// </summary>
    public bool? PrecedingEnglish { get; set; }

    /// <summary>キャレットの前が英文の途中 ("I want ") か。日本語の文の中の英単語 (GitHub の) より強い英語の根拠。</summary>
    public bool PrecedingEnglishSentence { get; set; }

    /// <summary>
    /// キャレットの前の確定済みの文字列 (語の頭と開きの記号は、末尾の 1 文字で決める。要件 147 は最後の 2 語を見る)。無い・分からないなら null。
    /// 入力欄・自分の確定の記録から Controller が決める。
    /// </summary>
    public string? PrecedingTail { get; set; }

    /// <summary>今のアプリがコード系か (<see cref="CompositionOptions.CodeApp"/>)。Controller が渡す。既定は false (一般アプリ)。</summary>
    public Func<bool> CodeApp { get; set; } = () => false;

    /// <summary>コード系アプリで、英語の語 (コマンド) と空白のすぐ後ろから打っているか (cat |kekka.csv。要件 137)。</summary>
    private bool AfterCommand => CodeApp() && EnglishContinuation;

    /// <summary>
    /// 先頭が語の頭か: キャレットの前の文字が無い・分からない・空白・開きの記号なら true (<see cref="CompositionDetector.IsWordStartAfter"/>)。
    /// 保護区間 (パス・オプション・変数) は語の頭からだけ守る。日本語を確定した直後の /fuka は守らない。
    /// コード系アプリでは、前の文字が日本語 (ASCII 以外) でなければ語の頭 (Terminal.app は Enter を IME に渡さず、ls⏎ のあとも記録の末尾が ls のままなので)。
    /// </summary>
    public bool PrecedingWordStart => CompositionDetector.IsWordStartAfter(PrecedingTail, CodeApp());

    /// <summary>キャレットの前の文字が英字か (Zoom|deno。要件 143)。コード系アプリでは、前の行の語かもしれないので false (<see cref="PrecedingWordStart"/>)。</summary>
    private bool AfterLetter => !PrecedingWordStart && char.IsAsciiLetter(PrecedingTail![^1]);

    /// <summary>キャレットの前の文字が開きの記号なら、その記号 (保護区間の範囲を、対応する閉じの記号までにする)。無ければ null。</summary>
    public string? PrecedingOpener => CompositionDetector.OpenerBefore(PrecedingTail);

    /// <summary>キャレットの後ろの文字が英語なら true、日本語なら false、分からなければ null。</summary>
    public bool? FollowingEnglish { get; set; }

    /// <summary>変換用の区間分け。末尾の入力途中の子音は確定扱い (n → ん) にして日本語区間の読みに含める。</summary>
    public IReadOnlyList<CompositionSegment> ConversionSegments()
    {
        // コマンドの後ろの n (rm n log) は、確定では n のままだが、変換では今までどおり ん の候補を出す (要件 139)
        if (IsLoneNArgument) return [new CompositionSegment(false, PendingText(final: true), Raw)];
        var segments = Segments(final: true).ToList();
        if (segments.Count > 0 && !segments[^1].IsEnglish)
        {
            segments[^1] = segments[^1] with { Kana = segments[^1].Kana + PendingText(final: true) };
            // 数字の後ろの末尾の読点 (きょうは100、) は、変換に渡す読みでは , に戻す (数字と , は変換エンジンに渡さず、そのまま残すため。
            // 今日は100 が出る)。読点にするのは、変換した後 (CompositionController.StartConversion の TrailingNumberCommaMark)。
            if (EndsWithNumberComma && segments[^1].Kana.Length > Symbol(',').ToString().Length && segments[^1].Kana.EndsWith(Symbol(',')))
                segments[^1] = segments[^1] with { Kana = segments[^1].Kana[..^1] + "," };
        }
        return segments;
    }

    /// <summary>
    /// <see cref="ConversionSegments"/> の segmentIndex 番目 (日本語の区間) の読みのうち [start, start + length) に対応する、打った英字
    /// (あぴ → api)。変換の候補に「打ったままの英字」を出すのに使う。読みの区切りが 1 音の区切りと合わないときや、かな入力では null。
    /// </summary>
    public string? RawForReading(int segmentIndex, int start, int length)
    {
        if (KanaInput) return null;
        var segments = Segments(final: true);
        if (segmentIndex < 0 || segmentIndex >= segments.Count) return null;
        // 区間ごとに単位を割り当てる (区間の Raw の長さぶんの単位)。
        var unit = 0;
        for (var s = 0; s < segmentIndex; s++)
        {
            var remaining = segments[s].Raw.Length;
            while (unit < _units.Count && remaining > 0) remaining -= _units[unit++].Raw.Length;
        }
        var pieces = new List<(string Kana, string Raw)>();
        var rawLength = segments[segmentIndex].Raw.Length - (segmentIndex == segments.Count - 1 ? _pending.Length : 0);
        while (unit < _units.Count && rawLength > 0)
        {
            pieces.Add((_units[unit].Kana, _units[unit].Raw));
            rawLength -= _units[unit++].Raw.Length;
        }
        if (segmentIndex == segments.Count - 1 && _pending.Length > 0) pieces.Add((PendingText(final: true), Pending));

        var builder = new StringBuilder();
        var position = 0;
        foreach (var (kana, raw) in pieces)
        {
            var end = position + kana.Length;
            if (end > start && position < start + length)
            {
                // 1 音の途中で区切れているなら、打った英字に対応させられない。
                if (position < start || end > start + length) return null;
                builder.Append(raw);
            }
            position = end;
        }
        return builder.Length > 0 ? builder.ToString() : null;
    }

    /// <param name="final">確定・変換のときは true (語末の n を ん にする)。</param>
    /// <param name="convert">日本語の区間を漢字に変換する関数 (ライブ変換)。null ならかなのまま。</param>
    public string Display(bool final, Func<string, string>? convert = null) => Mode switch
    {
        DisplayMode.HalfWidthAlphanumeric => ApplyCase(Raw, Case),
        DisplayMode.FullWidthAlphanumeric => ToFullWidth(ApplyCase(Raw, Case)),
        DisplayMode.Hiragana => AllKana(final),
        DisplayMode.Katakana => ToKatakana(AllKana(final)),
        DisplayMode.HalfWidthKatakana => ToHalfWidthKatakana(AllKana(final)),
        _ => IsNumeric ? WithTrailingNumberComma(Raw) : RenderSegments(final, convert),
    };

    /// <summary>英文の続き (キャレットの前が空白で終わる英語。In 2020,) か。数字の後の , は半角のままにする (要件 081)。</summary>
    private bool EnglishContinuation => PrecedingEnglish == true && PrecedingTail is [.., ' '];

    /// <summary>数字のすぐ後ろで打ち終えた , (100,) か。桁区切り (1,000) は次に数字が来るので、末尾に残った , は読点 (要件 081)。小数点・英文の続きは対象外。</summary>
    private bool EndsWithNumberComma =>
        _pending.Length == 0 && _units.Count >= 2 && _units[^1] is { Raw: ",", Kana: "," } && _units[^2].Raw is [var digit] && char.IsAsciiDigit(digit) && !EnglishContinuation;

    /// <summary>変換の最後の文節の , (数字のすぐ後ろ) を置き換える読点。数字のすぐ後ろの , で終わっていなければ null (要件 081)。</summary>
    internal string? TrailingNumberCommaMark => EndsWithNumberComma ? Symbol(',').ToString() : null;

    private string WithTrailingNumberComma(string text) =>
        EndsWithNumberComma && text.EndsWith(',') ? text[..^1] + Symbol(',') : text;

    public static string ApplyCase(string text, LetterCase letterCase) => letterCase switch
    {
        LetterCase.Upper => text.ToUpperInvariant(),
        LetterCase.Capitalized => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant(),
        _ => text,
    };

    /// <summary>英語区間は英字のまま、日本語区間はかな (または漢字)。</summary>
    public string RenderSegments(bool final, Func<string, string>? convert)
    {
        var builder = new StringBuilder();
        var segments = Segments(final);
        var autoCase = ProperNounAutoCase();
        var caseState = autoCase ? ProperNounCase.ContextState.From(QuoteContext?.Invoke() ?? PrecedingTail) : default;
        var trailingAfter = autoCase ? TrailingContext?.Invoke() : null;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (segment.IsEnglish)
            {
                if (autoCase)
                {
                    if (!segment.Protected && !segment.FileName)
                    {
                        var after = NextSegmentPreview(segments, i, trailingAfter);
                        var recased = ProperNounCase.Apply(segment.Raw, _detector.ProperNouns, ref caseState, after.AsSpan());
                        builder.Append(recased);
                    }
                    else
                    {
                        caseState.Advance(segment.Raw.AsSpan());
                        builder.Append(segment.Raw);
                    }
                }
                else
                {
                    builder.Append(segment.Raw);
                }
                continue;
            }
            var isLast = i == segments.Count - 1;
            var kana = segment.Kana;
            var pending = isLast ? PendingText(final) : "";
            if (final && isLast && pending == "ん")
            {
                kana += pending;
                pending = "";
            }
            var startLen = builder.Length;
            if (convert is not null && kana.Length > 0)
            {
                // 後ろに別の区間 (英字など) が続くなら、変換する区間の右は入力欄の後ろの文字ではない (要件 051: 右文脈を渡さない)
                ConvertingBeforeMore = segments.Skip(i + 1).Any(s => s.IsEnglish ? s.Raw.Length > 0 : s.Kana.Length > 0);
                ConvertingAfterEnglish = i > 0 && segments[i - 1].IsEnglish;
                ConvertingAfter = builder.ToString();
                try { builder.Append(convert(kana)); }
                finally
                {
                    ConvertingBeforeMore = ConvertingAfterEnglish = false;
                    ConvertingAfter = "";
                }
            }
            else builder.Append(kana);
            builder.Append(pending);
            if (autoCase)
            {
                for (var k = startLen; k < builder.Length; k++) caseState.AdvanceChar(builder[k]);
            }
        }
        return builder.ToString();
    }

    /// <summary><see cref="RenderSegments"/> が区間を変換している最中で、その区間の後ろにまだ区間が続くとき true。</summary>
    internal bool ConvertingBeforeMore { get; private set; }

    /// <summary><see cref="RenderSegments"/> が区間を変換している最中で、その区間のすぐ前が英語の区間のとき true (要件 141)。</summary>
    internal bool ConvertingAfterEnglish { get; private set; }

    /// <summary><see cref="RenderSegments"/> が区間を変換している最中の、その区間より前の表示 (要件 144)。変換していないときは空。</summary>
    internal string ConvertingAfter { get; private set; } = "";

    /// <summary>
    /// 確定のときの区間分け (RenderSegments と同じ): 区間と、確定したときのかな (日本語の区間のみ。語末の n は ん にし、読み切れない子音は英字のまま後ろに付ける)。
    /// 再変換で、ローマ字の語を英語 / 日本語に分けるのに使う。
    /// </summary>
    internal List<(CompositionSegment Segment, string Kana)> FinalSegments()
    {
        var result = new List<(CompositionSegment, string)>();
        var segments = Segments(final: true);
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (segment.IsEnglish)
            {
                result.Add((segment, segment.Raw));
                continue;
            }
            // 最後の区間だけ、入力途中の子音 (語末の n → ん) が残っている
            result.Add((segment, segment.Kana + (i == segments.Count - 1 ? PendingText(final: true) : "")));
        }
        return result;
    }

    /// <summary>
    /// 打ち終えた単位のかなだけをつないだもの (入力途中の子音 (おうt の t) は含めない。クイック語句登録のダイアログの読みの既定値)。
    /// 英字を含む読み (50cc) も、単位のかなのまま返す。
    /// </summary>
    public string CompletedKana() => string.Concat(_units.Select(u => u.Kana));

    /// <summary>英語判定を無視してすべてかなにしたもの (F6)。</summary>
    public string AllKana(bool final) => string.Concat(_units.Select(u => u.Kana)) + PendingText(final);

    /// <summary>
    /// 予測変換で引く読み (要件 129): 見えているとおりの文字 (漢字にする前。英語の区間は打った英字、日本語の区間はかな) から、末尾に英字のまま残っている子音を除いたもの
    /// (windowsapuri → windowsあぷり、arigat → ありが。打ち間違いの k を消した後の ありがt も ありが)。
    /// 英単語をかなに直した読み (うぃんどwsあぷり) や子音の残った読み (ありがt) を変換エンジンに渡すと、崩れた候補 (ウィンドwsアプリ開発・有賀to) が返る。
    /// 除かないもの: かなで見えている打ちかけ (nn の ん)、数字のすぐ後ろに続く英字 (50c・5kg。単位の打ちかけなので、除くと 50 の続きになって別の単位が出る)。
    /// 最後の日本語の区間が子音だけ (windowsn の n) なら、除くと英単語で終わるので、英語で終わっているときと同じく予測しない (空を返す)。
    /// </summary>
    /// <param name="shown">子音を除く前の、見えているとおりの文字 (おk)。英字の入る読みの登録を引くのに使う。</param>
    internal string PredictionReading(out string shown)
    {
        shown = Display(final: false);
        // 除いてよいのは、最後の日本語の区間の中だけ (前の英単語の英字は除かない)。F6 のひらがなでは全体が 1 つの区間
        var start = 0;
        if (Mode == DisplayMode.Auto && Segments(final: false) is { Count: > 0 } segments)
        {
            if (segments[^1].IsEnglish) return shown;
            start = shown.Length - segments[^1].Kana.Length - PendingText(final: false).Length;
        }
        var end = shown.Length;
        while (end > start && char.IsAsciiLetter(shown[end - 1])) end--;
        if (end == shown.Length) return shown;
        if (end == start) return "";
        return char.IsAsciiDigit(shown[end - 1]) ? shown : shown[..end];
    }

    /// <summary>
    /// 日本語の部分の読みに書き間違い (ブレスレッド) があれば、その位置 (単位の範囲) と正しい読みを返す。
    /// 英語として見せている部分や、入力途中の子音は見ない。読みの区切りが単位の区切りと合わないときも null。
    /// </summary>
    public (int Start, int End, Misspelling Misspelling)? FindMisspelling(MisspellingDictionary dictionary)
    {
        if (Mode != DisplayMode.Auto || _units.Count == 0) return null;
        var english = UnitIsEnglish();
        // 日本語の単位が続く範囲ごとに探す。
        var start = 0;
        while (start < _units.Count)
        {
            if (english[start])
            {
                start++;
                continue;
            }
            var end = start;
            while (end < _units.Count && !english[end]) end++;
            var offsets = new List<int>();
            var reading = new StringBuilder();
            for (var i = start; i < end; i++)
            {
                offsets.Add(reading.Length);
                reading.Append(_units[i].Kana);
            }
            offsets.Add(reading.Length);
            // 語末の n (まだ ん になっていない) も ん として読む (しゅみれーしょn)。
            if (end == _units.Count && Pending.ToLowerInvariant() is "n" or "nn")
            {
                reading.Append('ん');
                offsets.Add(reading.Length);
            }
            if (dictionary.Find(reading.ToString()) is { } found)
            {
                var first = offsets.IndexOf(found.Start);
                var last = offsets.IndexOf(found.Start + found.Length);
                if (first >= 0 && last > first) return (start + first, start + last, found);
            }
            start = end;
        }
        return null;
    }

    /// <summary>ローマ字の打ち間違いを直すもの (null なら直さない)。</summary>
    public RomajiTypoCorrector? TypoCorrector { get; set; }

    /// <summary>ローマ字の打ち間違いを直すか (設定)。</summary>
    public Func<bool> CorrectTypos { get; set; } = () => true;

    /// <summary>日本語の中で打った , . の句読点の表記 (設定)。</summary>
    public Func<PunctuationStyle> Punctuation { get; set; } = () => PunctuationStyle.Japanese;

    /// <summary>! ? ~ などの記号を全角にするか (設定)。</summary>
    public Func<bool> FullWidthSymbols { get; set; } = () => true;

    /// <summary>記号の幅をまとめて決める設定 (要件 069)。Auto なら記号ごとの決まりと上の設定に従う。</summary>
    public Func<SymbolWidthStyle> SymbolWidth { get; set; } = () => SymbolWidthStyle.Auto;

    /// <summary>日本語の中で打った ( ) の幅 (設定)。</summary>
    public Func<ParenthesisWidth> Parentheses { get; set; } = () => ParenthesisWidth.HalfWidth;

    /// <summary>1 つのかなの音の後ろの w を笑いにするか (設定)。</summary>
    public bool LaughterAfterKana { get; set; }

    /// <summary>日本語の中で打った { } の幅 (設定)。</summary>
    public Func<BraceWidth> Braces { get; set; } = () => BraceWidth.FullWidth;

    /// <summary>z + 記号 (/ . , - [ ]) を ・ … ‥ ～ 『 』 にするか (設定、本家 #1008)。OFF なら打ったまま。</summary>
    public Func<bool> ZSymbolConversion { get; set; } = () => true;

    /// <summary>日本語を確定した直後に打った / を中黒 (・) にするか (設定、本家 #990)。既定は OFF (今までの挙動)。</summary>
    public Func<bool> SlashAsNakaguro { get; set; } = () => false;

    /// <summary>すべて小文字で打った英語の固有名詞を正しい大文字・小文字に整えるか (設定、要件 162)。既定は OFF。</summary>
    public Func<bool> ProperNounAutoCase { get; set; } = () => false;

    /// <summary>固有名詞補正の引用符・直前文字文脈に使う確定済み＋固定文節の文字列 (null のときは <see cref="PrecedingTail"/>)。</summary>
    public Func<string?>? QuoteContext { get; set; }

    /// <summary>固有名詞補正の直後文字文脈に使う、後ろに残した文節 (<c>SuffixText</c>) など。</summary>
    public Func<string?>? TrailingContext { get; set; }

    internal static string? NextSegmentPreview(IReadOnlyList<CompositionSegment> segments, int index, string? trailingAfter = null)
    {
        var collected = "";
        for (var j = index + 1; j < segments.Count && collected.Length < 2; j++)
        {
            var next = segments[j];
            var text = next.IsEnglish ? next.Raw : next.Kana;
            if (text.Length == 0) continue;
            if (collected.Length == 0 && text.Length >= 2) return text;
            collected += text;
        }
        if (collected.Length < 2 && !string.IsNullOrEmpty(trailingAfter))
        {
            if (collected.Length == 0) return trailingAfter;
            collected += trailingAfter;
        }
        return collected.Length > 0 ? collected : null;
    }

    /// <summary>
    /// 打ち間違いを fix のとおりに直すと、ファイル名が別の名前になるか (要件 137)。. - _ / は名前の中にも入る。
    /// どこでも、直すと名前になるもの (imager|.py → image.py) は直さない。
    /// コード系アプリのコマンドの後ろ (cat encoder|.py) では、打っている間は日本語になるものだけ直し、確定・変換のときに残りを直す。
    /// そこで名前の続き (tarfile|.vue) なら、直すと日本語の文になるもの (なおったよ|/だめ) だけにする。待ったために、Enter まで見えずに文字が変わるので。
    /// </summary>
    /// <param name="mark">今打った記号。確定・変換のときは '\0'。</param>
    /// <param name="afterLongVowel">綴りのすぐ前が - か。語の途中 (ka-|dhigna) なので、直した読みだけでは日本語か分からない。</param>
    /// <param name="rest">その綴りの後ろ (今打った記号も含む)。</param>
    private bool SpoilsName(RomajiFix fix, char mark, bool afterLongVowel, string rest)
    {
        if (!CompositionDetector.LooksForNames(EffectiveLevel, KanaInput) || _detector.DotIsRemapped) return false;
        if (IsNameMark(rest.FirstOrDefault()) && _detector.IsReadableName(fix.Right)) return true;
        if (!AfterCommand) return false;
        if (IsNameMark(mark)) return !_detector.IsJapaneseFix(fix.Right, mark);
        return !afterLongVowel && _detector.ContinuesName(rest) && TypoCorrector?.IsMadeOfWords(fix.Kana) != true;
    }

    private static bool IsNameMark(char c) => c is '.' or '-' or '_' or '/';

    /// <summary>
    /// 英字を続けて打った部分 (ローマ字) の打ち間違いを直す (onegaishimsu → onegaishimasu)。直したら true。
    /// 確定・変換の直前 (Space・Enter・記号) に呼ぶ。打っている途中は続きを打つと読めることがあり、
    /// 直し方も続きで変わる (futtemshi の時点では ふってんし、futtemshita まで打てば ふってました) ので直さない。
    /// 大文字を含む部分・英単語は直さない。
    /// </summary>
    /// <param name="mark">記号を打ったところなら、その記号 (まだ単位に入っていない)。</param>
    public bool FixTypos(bool correct = true, char mark = '\0')
    {
        // 確定・変換の前に、数字の後ろの単位を英字のままにする (5min を 5みん にしない)。打ち間違いを直す設定に関係なく
        SplitUnitAfterNumber(final: true);
        Normalize(final: false);
        // 英字の並びの最後の w の連続 (笑い) はそのまま残し、打ち間違いの直しの対象にもしない
        KeepLaughter();
        if (!correct || TypoCorrector is not { } corrector || !CorrectTypos() || Mode != DisplayMode.Auto || KanaInput) return false;
        var changed = false;
        // 今の表示で英字に見えている文字 (きょうは|meeting|です の meeting)。ここは直さない
        // (表示では英単語なのに、確定したら g が が に直されて めえちんがです になっていた)。
        var shownEnglish = EnglishMask();
        // 文全体で英単語まじりと読んだ並びは、直した文のほうがはっきり自然なときだけ直す (要件 183)。覚え (Segments) を使うと消えていることがあるので、ここで計算し直す
        SegmentsWithoutCache(final: true);
        var sentenceRuns = _sentenceRuns.ToList();
        var englishText = _englishTextRuns.ToList();
        // 1 音確定で見え方を固定した文字 (Google の g を確定したあとの oogle、10 を確定したあとの mm) を含む並びも直さない
        // (知っている語の一部でなくても、見えていたまま確定する。数字はもう確定していて、数字の後ろの単位とは分からないため)。
        var frozenChars = new List<bool>();
        var frozenCount = FrozenCount(_units);
        for (var i = 0; i < _units.Count; i++) foreach (var _ in _units[i].Raw) frozenChars.Add(i < frozenCount);
        if (PendingFrozen(frozenCount, _units.Count)) foreach (var _ in Pending) frozenChars.Add(true);
        var offset = 0;
        var start = 0;
        while (start < _units.Count)
        {
            if (!IsLetters(_units[start].Raw) || IsLaughter(_units[start]) || IsArrowUnit(_units[start]))
            {
                offset += _units[start].Raw.Length;
                start++;
                continue;
            }
            var end = start;
            while (end < _units.Count && IsLetters(_units[end].Raw) && !IsLaughter(_units[end]) && !IsArrowUnit(_units[end])) end++;
            var atEnd = end == _units.Count;
            var letters = string.Concat(_units.Skip(start).Take(end - start).Select(u => u.Raw)) + (atEnd ? Pending : "");
            var runOffset = offset;
            offset += letters.Length;
            // 数字のすぐ後ろの単位 (10|mm|で) は打ち間違いではない
            var unitAfterNumber = start > 0 && _units[start - 1].Raw is [var digit] && char.IsAsciiDigit(digit) &&
                UnitWords.Any(u => letters.StartsWith(u, StringComparison.OrdinalIgnoreCase));
            var frozenRun = Enumerable.Range(runOffset, letters.Length).Any(i => i < frozenChars.Count && frozenChars[i]);
            if (!unitAfterNumber && !frozenRun && !englishText.Any(r => r.Start < runOffset + letters.Length && r.End > runOffset) && letters.All(char.IsAsciiLetterLower) && !_detector.IsKnownEnglishWord(letters) &&
                corrector.FirstUnreadable(letters, final: true) is var first and > 0 &&
                !(runOffset + first < shownEnglish.Count && shownEnglish[runOffset + first]) &&
                // 数字のすぐ前の短い英字 (kaibunsyo|rta|2026 の rta) は略語。打ち間違いとして直さない
                !(end < _units.Count && _units[end].Raw is [var after] && char.IsAsciiDigit(after) && first >= letters.Length - 6) &&
                !(runOffset == 0 && ShownAsEnglishBeforeParticle(letters, first)) &&
                !ContainsEnglishWord(letters, first) &&
                corrector.Fix(letters, final: true) is { } fix &&
                (!sentenceRuns.Any(r => r.Start < runOffset + letters.Length && r.End > runOffset) || TypoIsNatural(letters, fix.Right)) && !SpoilsName(fix, mark, afterLongVowel: start > 0 && _units[start - 1].Raw == "-", rest: string.Concat(_units.Skip(end).Select(u => u.Raw)) + (atEnd ? "" : Pending) + (mark == '\0' ? "" : mark)))
            {
                Diagnostics.Log.Decision($"ローマ字の打ち間違いを直しました: {Diagnostics.Log.Text(fix.Wrong)}→{Diagnostics.Log.Text(fix.Right)}");
                var analysis = _detector.Romaji.AnalyzeFragment(fix.Right);
                var units = analysis.Tokens.Select(t => new CompositionUnit(t.Kana, t.Romaji)).ToList();
                // 後ろに @ が続く並び (sumimsen|@) の最後の n・読めない子音は、捨てずに単位にする (ん、または英字のまま。Normalize(final) と同じ)。
                // 入れないと sumimsen@ が すみませ@ になる (要件 071 で @ の直前では直さなくなり、確定のときに直すようになったため)。
                // コマンドの後ろで直しを確定まで待った並び (jikna|_memo → jikan_memo) も同じ (要件 137)。ほか (数字の前の otsukaresmadesun|1 など) は今までどおり
                if (!atEnd && analysis.Partial.Length > 0 && _units[end].Raw is [var sign] && (sign == '@' || IsNameMark(sign)))
                {
                    if (analysis.Partial is "n" or "N") units.Add(new CompositionUnit("ん", analysis.Partial));
                    else units.AddRange(analysis.Partial.Select(p => new CompositionUnit(p.ToString(), p.ToString())));
                }
                // 待っている間に読めない英字の後ろへ打った - (みたyp|-) は、直してかなの後ろになれば長音 (みたよー)
                else if (!atEnd && _units[end] is { Raw: "-", Kana: "-" }) _units[end] = _units[end] with { Kana = "ー" };
                _units.RemoveRange(start, end - start);
                _units.InsertRange(start, units);
                if (atEnd)
                {
                    _pending.Clear();
                    _pending.Append(analysis.Partial);
                    Normalize(final: true);
                }
                changed = true;
                end = start + units.Count;
            }
            start = end;
        }
        return changed;
    }

    /// <summary>
    /// 英字の並びの最後の w の連続は、チャットの笑い (きたw・だねww・www・ほんと？w)。ww を っw と読んだり、打ち間違いとして消したりせず、
    /// 1 文字ずつ w のまま残す (確定・変換・記号の直前に呼ぶ)。英単語の最後の w (new・aww) はそのまま。
    /// </summary>
    private void KeepLaughter()
    {
        if (KanaInput || Mode != DisplayMode.Auto) return;
        // 後ろの英字の並びから順に見る (前を入れ替えると後ろの位置がずれるので)
        var end = _units.Count;
        var withPending = _pending.Length > 0;
        while (end > 0 || withPending)
        {
            if (!withPending && !IsLetters(_units[end - 1].Raw))
            {
                end--;
                continue;
            }
            var runStart = end;
            while (runStart > 0 && IsLetters(_units[runStart - 1].Raw)) runStart--;
            KeepLaughterAt(end, withPending);
            withPending = false;
            end = runStart;
        }
    }

    /// <summary>笑いとして w のまま残した単位 (打ち間違いの直しの対象にしない)。</summary>
    private static bool IsLaughter(CompositionUnit unit) => unit.Raw is "w" or "W" && unit.Kana == unit.Raw;

    /// <summary>end の手前で終わる英字の並び (withPending なら入力途中の子音も) の最後の w の連続を、笑いなら w の単位にする。笑いの始まりを返す。</summary>
    private int KeepLaughterAt(int end, bool withPending)
    {
        var pending = withPending ? _pending.ToString() : "";
        if (!pending.All(c => c is 'w' or 'W')) return end;
        var start = end;
        while (start > 0 && _units[start - 1].Raw is [var c] && c is 'w' or 'W' && _units[start - 1].Kana is "っ" or "w" or "W") start--;
        var count = end - start + pending.Length;
        if (count == 0) return end;
        // 1 つだけの w は、日本語のかなの後ろ (きた + w) のときだけ笑いとみなす
        if (count == 1 && !(start > 0 && _units[start - 1].Kana is [var kana, ..] && kana is >= 'ぁ' and <= 'ヺ')) return end;
        // 直前の区間が英語なら、この w は英単語の一部 (I saw の saw)。空白を挟んでいても
        // 英文の続きなので、笑いの w にしない (SplitLaughter と同じ判定)。
        if (start > 0 && PreviousSegmentIsEnglish(start - 1)) return end;
        // 前から続く英単語の終わり (aww・new・show) なら笑いではない。英単語とみなすのは、英字の並びの頭から始まる語か、同梱の辞書の語だけ
        // (スペルチェッカーの短い語が音の途中から見つかる kiyagat|taw の taw で、笑いの w を英字にしていた)
        var letters = string.Concat(_units.Skip(start).Take(end - start).Select(u => u.Raw)) + pending;
        var laugh = letters;
        // 設定「かな + w を笑いにする」: 1 つのかなの音 (ね・さ) だけの後ろの w は、その 2 つで英単語 (new・saw) にしない (本家 #799)。
        var soleSyllable = LaughterAfterKana && start > 0 && _units[start - 1].Kana is [>= 'ぁ' and <= 'ん'] && _units[start - 1].Raw.All(char.IsAsciiLetter);
        for (var i = start - 1; i >= 0 && _units[i].Raw.Length > 0 && _units[i].Raw.All(char.IsAsciiLetter); i--)
        {
            letters = _units[i].Raw + letters;
            if (soleSyllable && i == start - 1) continue;
            var runStart = i == 0 || !IsLetters(_units[i - 1].Raw);
            if (letters.Length >= 3 && (runStart ? _detector.IsKnownEnglishWord(letters) : _detector.IsListedEnglishWord(letters.ToLowerInvariant()))) return end;
        }
        _units.RemoveRange(start, end - start);
        if (withPending) _pending.Clear();
        _units.InsertRange(start, laugh.Select(w => new CompositionUnit(w.ToString(), w.ToString())));
        return start;
    }

    /// <summary>区間 s のすぐ前が、\ か、\ から英字だけで続いている並びか (要件 079)。</summary>
    private static bool AfterBackslashLetters(IReadOnlyList<CompositionSegment> segments, int s)
    {
        for (var k = s - 1; k >= 0; k--)
        {
            var raw = segments[k].Raw;
            for (var i = raw.Length - 1; i >= 0; i--)
            {
                if (raw[i] == '\\') return true;
                if (!char.IsAsciiLetter(raw[i])) return false;
            }
        }
        return false;
    }

    /// <summary>
    /// 打った英字 (Raw) の 1 文字ずつが、今の表示で英単語 (5 文字以上の知っている語: meeting) の区間に入っているか。
    /// 短い語 (onegai|shim|su の shim) は、ローマ字の途中に偶然現れることが多いので含めない (打ち間違いとして直す)。
    /// </summary>
    private List<bool> EnglishMask()
    {
        var mask = new List<bool>();
        var segments = Segments(final: false);
        for (var s = 0; s < segments.Count; s++)
        {
            var segment = segments[s];
            // メールアドレス (onegaishimsu@example.com) の @ の前後と、@ の後ろの名前 (@kuraido) の英字も、表示のまま英字にする
            // (@ の前の onegaishimsu を onegaishimasu に直して、打っていない a が足されていた: 本家 #2801、要件 071)
            if (segment.IsEnglish && (segment.Raw.Contains('@') || s >= 1 && segments[s - 1].Raw.EndsWith('@')))
            {
                for (var i = 0; i < segment.Raw.Length; i++) mask.Add(true);
                continue;
            }
            // \ の後ろに続く英字の区間 (LaTeX のコマンド: \sinh、\dd|ots) も、表示のまま英字にする (要件 079。確定の直前の直しで \sin・\ddote になっていた)
            if (segment.IsEnglish && segment.Raw.All(char.IsAsciiLetter) && AfterBackslashLetters(segments, s))
            {
                for (var i = 0; i < segment.Raw.Length; i++) mask.Add(true);
                continue;
            }
            // 英語の語.の後ろの英字 (ドメイン・拡張子: Meltype.amr、MeltypeTip.dll) も、表示のまま英字にする (amr を あめ に直していた: 本家 issue #260)
            if (segment.IsEnglish && s >= 2 && segments[s - 1] is { IsEnglish: true, Raw: "." } && segments[s - 2].IsEnglish && segments[s - 2].Raw.Any(char.IsAsciiLetter))
            {
                for (var i = 0; i < segment.Raw.Length; i++) mask.Add(true);
                continue;
            }
            // 入力の先頭の . で始まる英字の区間 (ドットファイル: .gitignore、.zover|desu の .zover) も、表示のまま英字にする。
            // 入れないと、確定の直前の打ち間違いの直し (FixTypos) が、読めない並び (zover|desu の rd) の r を消した (表示は .zoverです なのに確定で .zoveです)。
            if (segment.IsEnglish && s == 0 && segment.Raw.Length >= 2 && segment.Raw[0] == '.')
            {
                for (var i = 0; i < segment.Raw.Length; i++) mask.Add(true);
                continue;
            }
            // 5 文字以上の知っている語 (meeting) か、同梱の英語の辞書の 2〜4 文字の語 (user・rta・av)
            // 4 文字の知っている語で、ローマ字として読めないもの (help・milk) も英語 (help|pe-ji → へおっぺーじ にしない)
            var lower = segment.Raw.ToLowerInvariant();
            var word = segment.IsEnglish && (segment.Protected || segment.FileName || segment.Raw.Length >= 5 && _detector.IsKnownEnglishWord(segment.Raw) || segment.Raw.Length is >= 2 and <= 4 && _detector.IsListedEnglishWord(lower) ||
                segment.Raw.Length == 4 && _detector.IsKnownEnglishWord(lower) && !_detector.Romaji.Analyze(lower).IsValid);
            for (var i = 0; i < segment.Raw.Length; i++) mask.Add(word);
        }
        return mask;
    }

    /// <summary>
    /// 読めない文字 (位置 first) が英単語の一部か。
    /// 先頭から打った英単語 (google|de、kotlin|ni、ok|no) と、同梱の辞書・固有名詞にある 5 文字以上の英単語 (…github|ni) は直さない。
    /// スペルチェッカーだけが知っている語は、先頭からの 5 文字以上のときだけ見る
    /// (日本語のローマ字の途中にも、shims や him のような英単語が偶然現れる)。
    /// </summary>
    private bool ContainsEnglishWord(string letters, int first)
    {
        for (var s = Math.Max(0, first - 12); s <= first; s++)
        {
            for (var e = Math.Min(letters.Length, s + 16); e > first; e--)
            {
                var word = letters[s..e];
                if (s == 0 && word.Length >= 5 && _detector.IsKnownEnglishWord(word)) return true;
                if ((s == 0 || word.Length >= 5) && _detector.IsListedEnglishWord(word)) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 入力の先頭の英字の並び letters の頭が、今の表示で 4 文字以上の英単語 + 助詞 (riot|wo・buff|kara) で、読めない所 (first) がその語の中か直後か。
    /// 英字に見えていたまま確定する (riotを が、確定で りとを に直されていた。要件 180)。5 文字以上で、読めない所を含む語は ContainsEnglishWord でも見る。
    /// </summary>
    private bool ShownAsEnglishBeforeParticle(string letters, int first)
    {
        if (Segments(final: false) is not [{ IsEnglish: true } head, var after, ..] || after.IsEnglish || head.Raw.Length < 4 || first > head.Raw.Length ||
            !letters.StartsWith(head.Raw, StringComparison.Ordinal) || !_detector.IsBundledEnglishWord(head.Raw)) return false;
        // です も同じ (fansです が、確定で ふぁんです に直されていた。要件 199)
        return StartsWithParticle(after.Kana, CaseParticles) || after.Kana.StartsWith("です", StringComparison.Ordinal);
    }

    private static bool IsLetters(string raw) => raw.Length > 0 && raw.All(char.IsAsciiLetter);

    /// <summary>単位 [start, end) の読みを、正しい読み (カタカナ) に置き換える。end が単位の数を超えるときは語末の n も含む。</summary>
    public void ReplaceReading(int start, int end, string rightKatakana)
    {
        var hiragana = new string(rightKatakana.Select(c => c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c).ToArray());
        if (end > _units.Count)
        {
            _pending.Clear();
            end = _units.Count;
        }
        _units.RemoveRange(start, end - start);
        // かなの単位にする (英字の Raw を持たないので、英語と判定されることはない)。
        _units.InsertRange(start, hiragana.Select(c => new CompositionUnit(c.ToString(), c.ToString())));
    }

    /// <summary>単位ごとに、英語として見せている区間に入っているか。</summary>
    private bool[] UnitIsEnglish()
    {
        var result = new bool[_units.Count];
        var unit = 0;
        foreach (var segment in Segments())
        {
            var remaining = segment.Raw.Length;
            while (unit < _units.Count && remaining > 0)
            {
                result[unit] = segment.IsEnglish;
                remaining -= _units[unit].Raw.Length;
                unit++;
            }
        }
        return result;
    }

    private string PendingText(bool final)
    {
        var pending = Pending;
        if (pending.Length == 0) return "";
        // 記号入りのキーの途中で確定するときは、Normalize と同じ規則 (記号は従来の Symbol、英字は標準の綴り) で読む。
        if (final && pending.Any(Detection.RomajiTable.IsSymbolKeyChar) && _detector.Romaji.CustomTable?.Invoke() is { } table)
        {
            var lower = pending.ToLowerInvariant();
            var analysis = _detector.Romaji.AnalyzeFragmentForKana(lower);
            if (analysis.IsValid && analysis.Partial.Length > 0 && table.IsPartial(analysis.Partial))
                return string.Concat(analysis.Tokens.Select(t => t.Kana)) + string.Concat(PartialRestUnits(analysis.Partial).Select(u => u.Kana));
        }
        return _detector.Romaji.ConvertForDisplay(pending.ToLowerInvariant(), final);
    }

    /// <summary>日本語の文字 (かな・漢字) か。日本語を確定した直後の / を中黒にするかの判定に使う (本家 #990)。</summary>
    private static bool IsJapaneseLetter(char c) =>
        c is (>= '\u3040' and <= '\u30FF') or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or (>= '\uF900' and <= '\uFAFF');

    /// <summary>日本語の中で打った記号 (Microsoft IME と同じく全角)。英語の区間では打ったままの半角で出す。数字と括弧は半角のまま。</summary>
    private char Symbol(char c)
    {
        // 「記号の幅」を すべて全角 / すべて半角 にしたときは、記号ごとの決まりより優先する (要件 069)。
        // 句読点 (, .)・「」 ([ ])・長音 (-) は幅の話ではないので、今までどおり下の決まりに従う。
        if (c is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(c) && c is not (',' or '.' or '-' or '[' or ']'))
        {
            switch (SymbolWidth())
            {
                case SymbolWidthStyle.HalfWidth: return c;
                case SymbolWidthStyle.FullWidth: return c switch { '\'' => '’', '"' => '”', _ => (char)(c + 0xFEE0) };
            }
        }
        return AutoSymbol(c);
    }

    /// <summary>「記号の幅」が未設定のときの記号 (今までどおり)。</summary>
    private char AutoSymbol(char c) => c switch
    {
        '-' => 'ー',
        // 表記は設定で変える (「，．」を求められる技術文書向け)。
        ',' => Punctuation() is PunctuationStyle.Japanese or PunctuationStyle.JapanesePeriod ? '、' : '，',
        '.' => Punctuation() is PunctuationStyle.Comma or PunctuationStyle.JapanesePeriod ? '．' : '。',
        '[' => '「',
        ']' => '」',
        // ( ) はチャット本文でもそのまま使われるため、既定は入力した幅 (半角)。設定で全角にできる。
        // 英語の区間や、すぐ後ろが英語のときは、HalfWidthOpeners などが半角に戻す。
        '(' => Parentheses() == ParenthesisWidth.FullWidth ? '（' : '(',
        ')' => Parentheses() == ParenthesisWidth.FullWidth ? '）' : ')',
        // { } は既定が全角 (従来は「記号を全角にする」に従っていた)。設定で半角にできる。
        '{' => Braces() == BraceWidth.FullWidth ? '｛' : '{',
        '}' => Braces() == BraceWidth.FullWidth ? '｝' : '}',
        // 設定で全角にしない場合は ! ? ~ を含め、下の「その他の記号」も打ったままの半角にする。
        _ when c is '!' or '?' or '~' && !FullWidthSymbols() => c,
        // ! ? は Microsoft IME と同じく全角 (テスターのチャットでも、日本語の後ろの ？ ！ は 96% が全角だった)。
        // : ; | はチャット本文でも半角で使うので、入力した幅を保つ。
        ':' => ':',
        ';' => ';',
        '|' => '|',
        '~' => '～',
        '\'' => '’',
        '"' => '”',
        // @ はメールアドレス・メンション、/ は URL・日付・パスで使うので、日本語の中でも半角のまま (Shift+Space で ＠ ／ ・。記号だけの Space は記号と空白で確定する: 要件 055)。
        '@' => '@',
        // # はハッシュタグ・チャンネル名 (Discord の #雑談) で使うので半角のまま (Shift+Space で ＃)。
        '#' => '#',
        '/' => '/',
        // \ は、パス・エスケープ・正規表現などで使うので、日本語の中でも半角のまま (US 配列の \ キーが \ を打つため)。
        // 以前は JIS キーボードの ￥ キー向けに ￥ にしていた。JIS の ￥ キーが Mac でどの文字を返すかは未確認 (docs/US_LAYOUT_PLAN.md の工程 1・実機確認)。
        '\\' => '\\',
        _ when c is >= '!' and <= '~' && !char.IsAsciiLetterOrDigit(c) && FullWidthSymbols() => (char)(c + 0xFEE0),
        _ => c,
    };

    /// <summary>全角の記号 (＃ （ ％ ’ ￥) を半角に戻す。かな・漢字・句読点 (、。「」ー) はそのまま。</summary>
    public static string SymbolsToHalfWidth(string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                '’' => '\'',
                '”' => '"',
                '￥' => '¥',
                >= '！' and <= '～' when !char.IsLetterOrDigit(chars[i]) => (char)(chars[i] - 0xFEE0),
                _ => chars[i],
            };
        }
        return new string(chars);
    }

    /// <summary>z + h/j/k/l で作った矢印の単位か。</summary>
    internal static bool IsArrowUnit(CompositionUnit u) =>
        u.Raw is ['z', var key] && ZArrow(key) is { } arrow && u.Kana == arrow.ToString();

    /// <summary>z + h/j/k/l (Apple の日本語入力と同じ): zh → ←、zj → ↓、zk → ↑、zl → →。</summary>
    private static char? ZArrow(char c) => c switch
    {
        'h' => '←',
        'j' => '↓',
        'k' => '↑',
        'l' => '→',
        _ => null,
    };

    /// <summary>z + 記号 (Microsoft IME と同じ): z/ → ・、z. → …、z, → ‥、z- → ～、z[ → 『、z] → 』。</summary>
    private static char? ZSymbol(char c) => c switch
    {
        '/' => '・',
        '.' => '…',
        ',' => '‥',
        '-' => '～',
        '[' => '『',
        ']' => '』',
        _ => null,
    };

    public static string ToKatakana(string hiragana)
    {
        var chars = hiragana.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= 'ぁ' and <= 'ゖ') chars[i] = (char)(chars[i] + 0x60);
        }
        return new string(chars);
    }

    /// <summary>半角カナの表。濁音・半濁音は基本文字 + ﾞ/ﾟ の 2 文字に分けて組み立てるので、ここには清音・小書き・記号だけを置く。</summary>
    private static readonly Dictionary<char, string> HalfWidthKatakanaMap = BuildHalfWidthKatakanaMap();

    private static Dictionary<char, string> BuildHalfWidthKatakanaMap()
    {
        var map = new Dictionary<char, string>();
        const string full = "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヲンァィゥェォャュョッー・、。「」";
        const string half = "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜｦﾝｧｨｩｪｫｬｭｮｯｰ･､｡｢｣";
        for (var i = 0; i < full.Length; i++) map[full[i]] = half[i].ToString();
        // 濁音 (ガ行〜ハ行・ヴ) と半濁音 (パ行)
        const string voicedFull = "ガギグゲゴザジズゼゾダヂヅデドバビブベボヴ";
        const string voicedBase = "ｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾊﾋﾌﾍﾎｳ";
        for (var i = 0; i < voicedFull.Length; i++) map[voicedFull[i]] = voicedBase[i] + "ﾞ";
        const string semiFull = "パピプペポ";
        const string semiBase = "ﾊﾋﾌﾍﾎ";
        for (var i = 0; i < semiFull.Length; i++) map[semiFull[i]] = semiBase[i] + "ﾟ";
        return map;
    }

    /// <summary>かなを半角カナにする (F8)。表に無い文字 (漢字・英数字) はそのまま。</summary>
    public static string ToHalfWidthKatakana(string kana)
    {
        var builder = new StringBuilder();
        foreach (var c in ToKatakana(kana))
        {
            builder.Append(HalfWidthKatakanaMap.TryGetValue(c, out var half) ? half : c.ToString());
        }
        return builder.ToString();
    }

    public static string ToFullWidth(string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '!' and <= '~') chars[i] = (char)(chars[i] + 0xFEE0);
            else if (chars[i] == ' ') chars[i] = '　';
        }
        return new string(chars);
    }
}
