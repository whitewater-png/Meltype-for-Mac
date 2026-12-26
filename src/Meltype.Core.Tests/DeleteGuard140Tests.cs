// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 140: 変換中の Delete (Mac は fn+delete) で、普通の語が英単語・絵文字・記号に置き換わらない。
/// 「赤」は実装前に落ちるテスト、「守り」は実装前も通るテスト。
/// </summary>
internal static class DeleteGuard140Tests
{
    /// <summary>表どおりに、文節を分けずに返す偽のエンジン。本物の変換エンジンも、何度も・時計を は 1 つの文節で返す。表に無い読みは変換できない (かなのまま)。</summary>
    private sealed class OneClauseConverter(params (string Reading, string Text)[] table) : IKanjiConverter
    {
        public string? Convert(string hiragana) => table.FirstOrDefault(x => x.Reading == hiragana).Text;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            Convert(hiragana) is { } text ? [new(hiragana, text)] : null;
    }

    private static List<string> Candidates(CompositionTests.Keyboard k) => k.Host.View!.Candidates.ToList();

    private static CompositionTests.Keyboard Keyboard(string reading, string text, UserDictionary? dictionary = null, bool live = false) =>
        new(live: live, history: new ConversionHistory(null), converter: new OneClauseConverter((reading, text)), userDictionary: dictionary);

    /// <summary>変換して Delete を 2 回押しても、候補も順番も変わらない。打ち直しても、押す前と同じ表示になる。</summary>
    private static void Keeps(string keys, string reading, string text, string remaining, UserDictionary? dictionary = null)
    {
        var k = Keyboard(reading, text, dictionary, live: true);
        k.Type(keys);
        var shown = k.Showing;
        k.Press(VirtualKeys.Space);
        var before = Candidates(k);
        Assert.Equal(text, before[0], "前提: 先頭 " + reading);
        Assert.True(before.Contains(remaining), $"前提: 残りに {remaining} がある: " + string.Join("|", before));
        k.Press(0x2E);
        k.Press(0x2E); // 続けて押しても同じ
        Assert.Equal(string.Join("|", before), string.Join("|", Candidates(k)), reading + ": Delete を押しても、候補も順番も変わらない");
        Assert.True(k.Host.View?.Converting == true && k.Host.View.SelectedIndex == 0, reading + ": 変換中のまま、先頭を選んでいる");
        for (var i = 0; i < 4; i++) k.Press(VirtualKeys.Escape);
        k.Type(keys);
        Assert.Equal(shown, k.Showing, reading + ": 打ち直しても、押す前と同じ表示");
    }

    private static readonly (string Kana, string Keys)[] Endings =
    [
        ("", ""), ("を", "wo"), ("が", "ga"), ("は", "ha"), ("に", "ni"), ("で", "de"), ("と", "to"), ("も", "mo"), ("へ", "he"), ("の", "no"), ("や", "ya"),
        ("な", "na"), ("だ", "da"), ("です", "desu"), ("から", "kara"), ("まで", "made"), ("より", "yori"), ("って", "tte"), ("とか", "toka"), ("さ", "sa"), ("ね", "ne"), ("よ", "yo"),
    ];

    // 専門用語集の偽の分野。英字だけの語と、読みが短い語は「候補に足すだけ」、ほかは「必ず使う」語になる
    private const string Terms = "# 名称: テスト\n# 出典: テスト\nくらす\tclass\nひだりくりっく\tleft click\nげた\t〓\nけっさい\tsettlement\nかいじょう\t階乗\n";

    private static void WithTerms(Action<UserDictionary> body)
    {
        var directory = Path.Combine(Path.GetTempPath(), "meltype-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var (path, exclusion, source) = (TermDomains.ConfigPath, TermDomains.ExclusionPath, TermDomains.Source);
        TermDomains.ConfigPath = () => Path.Combine(directory, "config.json");
        TermDomains.ExclusionPath = () => Path.Combine(directory, "terms-excluded.txt");
        TermDomains.Source = () => [("test", () => Terms)];
        TermDomains.Reset();
        try
        {
            Assert.True(TermDomains.Set("test", true), "前提: 分野を ON にできる");
            body(new UserDictionary(null));
        }
        finally
        {
            (TermDomains.ConfigPath, TermDomains.ExclusionPath, TermDomains.Source) = (path, exclusion, source);
            TermDomains.Reset();
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    // ---- 赤: 残りが英単語・絵文字・記号と、かなだけなら、外さない

    [Test]
    public static void Req140_Delete_KeepsTheWord_WhenOnlyBundledEnglishRemains()
    {
        Assert.Equal(CandidateDictionary.Endings.Count, Endings.Length, "前提: 補助辞書の語尾を全部見ている");
        foreach (var (kana, keys) in Endings)
            foreach (var (k, reading, text, english) in new[] { ("nanndo", "なんど", "何度", "NAND"), ("naiki", "ないき", "内規", "NIKE"), ("eta", "えた", "得た", "ETA"), ("nannpai", "なんぱい", "何杯", "NumPy") })
                Keeps(k + keys, reading + kana, text + kana, english + kana);
        Keeps("ke-suwo", "けーすを", "ケースを", "CASEを");
    }

    [Test]
    public static void Req140_Delete_KeepsTheWord_WhenOnlyEmojiOrSymbolsRemain()
    {
        foreach (var (keys, reading, text, symbol) in new[]
                 {
                     ("tokeiwo", "とけいを", "時計を", "⏰を"), ("dennsha", "でんしゃ", "電車", "🚃"),
                     ("hoshiwo", "ほしを", "星を", "★を"), ("chouonnwo", "ちょうおんを", "長音を", "ーを"), // 補助辞書の記号
                     ("tanni", "たんい", "単位", "µ"), // 絵文字の辞書の、文字に数えられる 1 文字の記号
                     ("oyasumi", "おやすみ", "お休み", "(´～｀)ｵﾔｽﾐ"), // かなの入った顔文字
                 }) Keeps(keys, reading, text, symbol);
    }

    [Test]
    public static void Req140_Delete_KeepsTheWord_WhenOnlyTermEnglishRemains() => WithTerms(dictionary =>
    {
        foreach (var (keys, reading, text, term) in new[]
                 {
                     ("kurasuwo", "くらすを", "クラスを", "classを"), ("hidarikurikku", "ひだりくりっく", "左クリック", "left click"), ("getawo", "げたを", "桁を", "〓を"),
                 }) Keeps(keys, reading, text, term, dictionary);
    });

    [Test]
    public static void Req140_Delete_KeepsTheWord_WhenOnlyABundledPhraseRemains()
    {
        // 同梱の語句 (phrases.txt) の英単語 (ぶいあーるちゃっと → VRChat。補助辞書には無い)。登録した語の後ろに残るのが、それと、かなだけのとき
        var dictionary = new UserDictionary(null);
        dictionary.Add("ぶいあーるちゃっと", "仮想空間");
        Keeps("buia-ruchatto", "ぶいあーるちゃっと", "仮想空間", "VRChat", dictionary);
    }

    /// <summary>「時計を見る」「新しい時計を買った」を、本物の変換エンジンと同じ所で文節に分ける。</summary>
    private sealed class ClockConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "とけい" ? "時計" : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => hiragana switch
        {
            "とけい" => [new("とけい", "時計")],
            "とけいをみる" => [new("とけい", "時計"), new("をみる", "を見る")],
            "あたらしいとけいをかった" => [new("あたらしい", "新しい"), new("とけい", "時計"), new("をかった", "を買った")],
            _ => null,
        };
    }

    [Test]
    public static void Req140_Delete_InsideASentence_OtherSentencesStillConvert()
    {
        var k = new CompositionTests.Keyboard(live: true, history: new ConversionHistory(null), converter: new ClockConverter());
        k.Type("tokeiwomiru");
        k.Press(VirtualKeys.Space);
        Assert.Equal("時計", Candidates(k)[0], "前提: 時計 の文節を選んでいる");
        k.Press(0x2E);
        for (var i = 0; i < 4; i++) k.Press(VirtualKeys.Escape);
        k.Type("atarashiitokeiwokatta");
        Assert.Equal("新しい時計を買った", k.Showing, "ほかの文の 時計 も、かなにならない");
    }

    [Test]
    public static void Req140_Delete_PutsTheFirstOrdinaryWordFirst()
    {
        // □ ■ が前に並んでいても、先頭には同じ読みの普通の語を出す
        var k = Keyboard("しかく", "資格");
        k.Type("shikaku ");
        Assert.True(Candidates(k).IndexOf("□") < Candidates(k).IndexOf("四角"), "前提: □ が 四角 より前: " + string.Join("|", Candidates(k)));
        k.Press(0x2E);
        Assert.Equal("四角", Candidates(k)[0], "□ を飛ばす: " + string.Join("|", Candidates(k)));
        Assert.True(!Candidates(k).Contains("資格"), "資格 は外れる");
        Assert.True(Candidates(k).Contains("□"), "飛ばした語も、一覧には残る");
        WithTerms(dictionary =>
        {
            var t = Keyboard("けっさい", "決済", dictionary);
            t.Type("kessai ");
            Assert.True(Candidates(t).IndexOf("settlement") < Candidates(t).IndexOf("決裁"), "前提: settlement が 決裁 より前: " + string.Join("|", Candidates(t)));
            t.Press(0x2E);
            Assert.Equal("決裁", Candidates(t)[0], "settlement を飛ばす: " + string.Join("|", Candidates(t)));
        });
    }

    [Test]
    public static void Req140_HiddenWord_ComesBack_WhenNoOrdinaryWordRemains()
    {
        // ほかに普通の語が残っていたときに外した後で、その語が無くなった (用語集を OFF にしたなど) 状態。残りが英単語・絵文字と、かなだけなら、外した語を戻す
        var hidden = new HiddenConversions();
        hidden.Add("なんども", "何度も");
        hidden.Add("とけい", "時計");
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new OneClauseConverter(("なんども", "何度も"), ("とけい", "時計")), hidden: hidden);
        k.Type("nanndomo ");
        Assert.Equal("何度も", Candidates(k)[0], "英単語を先頭にしない: " + string.Join("|", Candidates(k)));
        k.Press(VirtualKeys.Return);
        k.Type("tokei ");
        Assert.Equal("時計", Candidates(k)[0], "絵文字を先頭にしない: " + string.Join("|", Candidates(k)));
    }

    // ---- 普通の語が残るときは、今までどおり外す

    [Test]
    public static void Req140_RegisteredEnglishAndEmoji_AreCounted()
    {
        // 登録した語は、同梱の英単語・絵文字と同じ文字でも「残っている語」に数える (後から登録したほうが先に並ぶ)
        foreach (var (keys, reading, text, other) in new[] { ("nanndo", "なんど", "何度", "NAND"), ("sakura", "さくら", "桜", "🌸") })
        {
            var dictionary = new UserDictionary(null);
            dictionary.Add(reading, other);
            dictionary.Add(reading, text);
            var k = Keyboard(reading, text, dictionary);
            k.Type(keys + " ");
            Assert.Equal(text, Candidates(k)[0], "前提: " + string.Join("|", Candidates(k)));
            k.Press(0x2E);
            Assert.Equal(other, Candidates(k)[0], "登録した語が先頭に来る: " + string.Join("|", Candidates(k)));
        }
    }

    [Test]
    public static void Req140_RegisteredWord_StillHides_WhenTheEngineAnswerIsEnglish()
    {
        // 変換エンジンの 1 番目の答えは、同梱の英単語と同じ文字でも数える (登録した語を外せなくしない)
        var dictionary = new UserDictionary(null);
        dictionary.Add("あいえすおー", "国際標準");
        var k = Keyboard("あいえすおー", "ISO", dictionary);
        k.Type("aiesuo- ");
        Assert.Equal("国際標準", Candidates(k)[0], "前提: " + string.Join("|", Candidates(k)));
        k.Press(0x2E);
        Assert.Equal("ISO", Candidates(k)[0], "変換エンジンの答えが先頭に来る: " + string.Join("|", Candidates(k)));
    }

    [Test]
    public static void Req140_BundledWordWithKanji_IsCounted()
    {
        // 英字が入っていても、かなか漢字のある語 (DV防止法) は普通の語。語尾が付いても同じ
        foreach (var (keys, kana) in new[] { ("", ""), ("wo", "を") })
        {
            var k = Keyboard("でぃーぶいぼうしほう" + kana, "ディー部位防止方" + kana);
            k.Type("dhi-buiboushihou" + keys + " ");
            Assert.Equal("ディー部位防止方" + kana, Candidates(k)[0], "前提: " + string.Join("|", Candidates(k)));
            k.Press(0x2E);
            Assert.Equal("DV防止法" + kana, Candidates(k)[0], string.Join("|", Candidates(k)));
        }
    }

    [Test]
    public static void Req140_BundledWordWithKanji_IsCounted_WithLongEndings()
    {
        // 要件 138 の 7 つの語尾でも同じ (138 の守りは、英字の入った語を全部数えなかったので、外れなかった)
        var k = Keyboard("でぃーぶいぼうしほうでは", "ディー部位防止方では");
        k.Type("dhi-buiboushihoudeha ");
        Assert.Equal("ディー部位防止方では", Candidates(k)[0], "前提: " + string.Join("|", Candidates(k)));
        k.Press(0x2E);
        Assert.Equal("DV防止法では", Candidates(k)[0], string.Join("|", Candidates(k)));
    }

    [Test]
    public static void Req140_Delete_BetweenOrdinaryWords_StaysTheSame()
    {
        var k = Keyboard("はし", "橋");
        k.Type("hashi ");
        k.Press(0x2E);
        Assert.Equal("箸", Candidates(k)[0], "同音語: " + string.Join("|", Candidates(k)));
        WithTerms(dictionary =>
        {
            var t = Keyboard("かいじょうを", "会場を", dictionary);
            t.Type("kaijouwo ");
            t.Press(0x2E);
            Assert.Equal("階乗を", Candidates(t)[0], "専門用語集の日本語の語: " + string.Join("|", Candidates(t)));
        });
    }

    [Test]
    public static void Req140_Delete_IsRefused_WhenTheNextOrdinaryWordIsKana()
    {
        // 飛ばした後の次が、かな (変換エンジンの答え) なら、その後ろに普通の語があっても、今までどおり外さない
        var dictionary = new UserDictionary(null);
        dictionary.Add("しかく", "志覚");
        var k = Keyboard("しかく", "しかく", dictionary);
        k.Type("shikaku ");
        var before = Candidates(k);
        Assert.True(before[0] == "志覚" && before[1] == "しかく" && before.Contains("四角"), "前提: " + string.Join("|", before));
        k.Press(0x2E);
        Assert.Equal(string.Join("|", before), string.Join("|", Candidates(k)), "Delete を押しても変わらない");
    }

    [Test]
    public static void Req140_ChosenEnglish_StaysFirst_WhenAnotherWordIsHidden()
    {
        // 飛ばす語の後ろの語を先頭に出すのは、先頭の語を外したときだけ。利用者が選んで覚えた NAND は、ほかの語が外れていても先頭のまま
        var hidden = new HiddenConversions();
        hidden.Add("なんど", "何度");
        var dictionary = new UserDictionary(null);
        dictionary.Add("なんど", "難度");
        var history = new ConversionHistory(null);
        history.Remember("なんど", "NAND");
        var k = new CompositionTests.Keyboard(history: history, converter: new OneClauseConverter(("なんど", "何度")), userDictionary: dictionary, hidden: hidden,
            moreCandidates: reading => reading == "なんど" ? ["何度", "納戸"] : []);
        k.Type("nanndo ");
        Assert.Equal("NAND|難度|納戸", string.Join("|", Candidates(k).Take(3)), "覚えた語 → 登録した語 → エンジンの一覧: " + string.Join("|", Candidates(k)));
        Assert.Equal(0, k.Host.View!.SelectedIndex, "先頭を選んでいる");
    }

    [Test]
    public static void Req140_EnglishOrSymbol_LooksAtTheWordAndItsSource()
    {
        var dictionary = new CandidateDictionary();
        dictionary.AddText("てすと TEST 試験 𠮷 㐂 \uFA19 １２３ テ ｦ ﾝ ぁ ー ｰ 々 × (笑)");
        dictionary.AddTabText("てすと\t😀\t(´～｀)ｵﾔｽﾐ\t(笑)\nわらい\t(笑)");
        foreach (var word in new[] { "TEST", "１２３", "ー", "ｰ", "々", "×", "😀", "(´～｀)ｵﾔｽﾐ" }) Assert.True(dictionary.IsEnglishOrSymbol("てすと", word), word + " は、英単語か記号");
        foreach (var word in new[] { "試験", "𠮷", "㐂", "\uFA19", "テ", "ｦ", "ﾝ", "ぁ" }) Assert.True(!dictionary.IsEnglishOrSymbol("てすと", word), word + " は、普通の語");
        Assert.True(!dictionary.IsEnglishOrSymbol("てすと", "ABC"), "辞書に無い組は、見分けの外");
        Assert.True(dictionary.IsEnglishOrSymbol("わらい", "(笑)") && !dictionary.IsEnglishOrSymbol("てすと", "(笑)"), "絵文字の辞書の語でも、補助辞書に同じ組があれば普通の語 (要件 075 と同じ)");
    }
}
