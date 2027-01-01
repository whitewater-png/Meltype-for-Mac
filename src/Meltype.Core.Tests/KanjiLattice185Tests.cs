// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 185: 変換エンジンの候補を、文全体のつながりの自然さで選び直す (Zenzai が OFF のとき)。候補の並びは、azooKey を Linux で動かした答えの写し。</summary>
internal static class KanjiLattice185Tests
{
    private static KanjiLattice Lattice => KanjiLattice.Shared ?? throw new InvalidOperationException("dictionaries/kanji.bin が読めない");

    /// <summary>選び直した答え。エンジンの 1 番目のままなら、その 1 番目。</summary>
    private static string Chosen(string reading, params string[] candidates) =>
        Lattice.Choose(reading, candidates) is { } clauses ? string.Concat(clauses.Select(c => c.Text)) : candidates[0];

    [Test]
    public static void ChoosesTheNaturalCandidate()
    {
        foreach (var (reading, expected, candidates) in new (string, string, string[])[]
        {
            ("ふうとうにきってをはった", "封筒に切手を貼った", ["封筒に切ってを貼った", "封筒に切手を貼った"]),
            ("おもいにもつをはこんでこしがいたくなった", "重い荷物を運んで腰が痛くなった", ["思い荷物を運んで腰が痛くなった", "想い荷物を運んで腰が痛くなった", "重い荷物を運んで腰が痛くなった"]),
            ("れいせんちゅうだったため", "冷戦中だったため", ["零戦中だったため", "冷戦中だったため"]),
        }) Assert.Equal(expected, Chosen(reading, candidates), reading);
    }

    /// <summary>エンジンの候補に無くても、辞書の語のつながりがはっきり自然なら、それを使う。</summary>
    [Test]
    public static void MakesItsOwnAnswerWhenClearlyBetter()
    {
        Assert.Equal("昨日の朝早く起きた", Chosen("きのうのあさはやくおきた", "昨日の朝は約沖田"));
        Assert.Equal("今晩早く帰れそうです", Chosen("こんばんはやくかえれそうです", "こんばんは約帰れそうです"));
    }

    [Test]
    public static void KeepsTheFirstCandidate()
    {
        foreach (var (reading, candidates) in new (string, string[])[]
        {
            // 字だけが違う同音の語は、はっきり自然なときだけ替える
            ("きのうのこうえんはおもしろかった", ["昨日の公園は面白かった", "機能の公園は面白かった"]),
            // かなのままの読みは、漢字にしない
            ("であっても", ["であっても", "出会っても"]),
            ("にしよう", ["にしよう", "に使用"]),
            // 漢字をひらがなにしただけの書き方には替えない
            ("いかのとおり", ["以下の通り", "以下のとおり"]),
            // 英字の名前・数の書き方
            ("ぎっとはぶにあげた", ["GitHubにあげた", "ギットハブに上げた"]),
            ("よんじゅうごかい", ["45回", "四十五回"]),
            // 算用数字の入った読み (数えることばは、数の後ろかどうかで重みが違う)
            ("35えん", ["35円", "35園"]),
            ("3かいめ", ["3回目", "3会目"]),
            // かなで打った時刻・人数
            ("じゅうじから", ["10時から", "従事から"]),
            ("さんじに", ["3時に", "惨事に", "3児に"]),
            ("じゅうにん", ["10人", "住人"]),
            // 挨拶・定型文。句読点で文が切れても同じ
            ("よろしくおねがいします", ["よろしくお願いします", "よろしくおねがいします", "ヨロシクオネガイシマス"]),
            ("よろしくおねがいします。", ["よろしくお願いします。", "よろしくおねがいします。", "ヨロシクオネガイシマス。"]),
            ("こんごともよろしくおねがいします", ["今後ともよろしくお願いします", "今後ともよろしくおねがいします"]),
            // 文のつなぎの動詞は、かなのまま (データを作り直したときの見張り)
            ("じかんがあれば", ["時間があれば", "時間が有れば"]),
            ("ごしつもんがあれば、おしらせください。", ["ご質問があれば、お知らせください。", "ご質問が有れば、お知らせください。"]),
            ("ともだちがいれば", ["友達がいれば", "友達が入れ歯", "友達が居れば"]),
            ("おとなになれば", ["大人になれば", "大人に鳴れば", "大人に成れば"]),
            ("ほうこくによれば", ["報告によれば", "報告に寄れば"]),
            ("かくにんしてみる", ["確認してみる", "確認して見る"]),
            ("かくにんしておけば", ["確認しておけば", "確認して置けば"]),
            ("かくにんしてくれば", ["確認してくれば", "確認して来れば", "確認してクレバ"]),
            ("つかいやすければ", ["使いやすければ", "使い安ければ"]),
            ("よみにくければ", ["読みにくければ", "読み悪ければ"]),
            // 区切りが同じで、同音の語だけが違う (要件 191)
            ("けんのよさん", ["県の予算", "件の予算"]),
            ("ごとうち", ["ご当地", "ご統治"]),
            // 記号は、かな・漢字から替えない (要件 191)
            ("さんぱーせんとをこえた", ["3パーセントを超えた", "3%を超えた"]),
            // 1 語だけの短い読み
            ("きのう", ["昨日", "機能", "帰納"]),
            ("よる", ["夜", "よる", "寄る"]),
            ("した", ["下", "した", "舌"]),
        }) Assert.Equal(candidates[0], Chosen(reading, candidates), reading);
    }

    [Test]
    public static void ClausesJoinToTheReading()
    {
        var clauses = Lattice.Choose("ふうとうにきってをはった", ["封筒に切ってを貼った", "封筒に切手を貼った"])!;
        Assert.Equal("ふうとうに|きってを|はった", string.Join("|", clauses.Select(c => c.Reading)));
        Assert.Equal("封筒に|切手を|貼った", string.Join("|", clauses.Select(c => c.Text)));
    }

    [Test]
    public static void OddInputsAreLeftAlone()
    {
        Assert.True(Lattice.Choose("", ["あ"]) is null, "読みが空");
        Assert.True(Lattice.Choose("あ", ["亜", "阿"]) is null, "1 字の読み");
        Assert.True(Lattice.Choose("あい", []) is null, "候補が無い");
        // 読みと合わない候補・途中で終わる候補・記号・長い読みでも落ちない
        Assert.Equal("愛", Chosen("あい", "愛", "", "合", "全然違う", "🙂"));
        foreach (var reading in new[] { "ーーー", "a1。、？", "ゔぁゔぁ", "ゝゞ", new string('あ', 120), new string('ん', 121), "\uD83D\uDE42あ" })
        {
            if (Lattice.Choose(reading, ["x", reading, "漢字"]) is { } clauses) Assert.Equal(reading, string.Concat(clauses.Select(c => c.Reading)), reading);
        }
    }

    [Test]
    public static void Numbers()
    {
        Assert.True(KanjiLattice.TryNumber("せんきゅうひゃくきゅうじゅういち", out var year) && year == 1991, "1991");
        Assert.True(KanjiLattice.TryNumber("さんびゃくご", out var number) && number == 305, "305");
        Assert.True(!KanjiLattice.TryNumber("いちに", out _), "桁の並びが数でない");
        Assert.True(!KanjiLattice.TryNumber("", out _), "空");
        Assert.Equal("千九百九十一", KanjiLattice.KanjiNumber(1991));
        Assert.Equal("〇", KanjiLattice.KanjiNumber(0));
    }

    [Test]
    public static void BrokenDataIsNotUsed()
    {
        Assert.True(!KanjiLattice.IsWhole([]), "空");
        Assert.True(!KanjiLattice.IsWhole(new byte[64]), "印が無い");
        var head = new byte[56];
        "MKJ1"u8.CopyTo(head);
        BitConverter.TryWriteBytes(head.AsSpan(12), 5);
        for (var i = 0; i < 5; i++) BitConverter.TryWriteBytes(head.AsSpan(16 + i * 8), 56);
        Assert.True(KanjiLattice.IsWhole(head), "前提: 中身が空の形");
        BitConverter.TryWriteBytes(head.AsSpan(20 + 8), 1);
        Assert.True(!KanjiLattice.IsWhole(head), "データの外を指す");
    }

    /// <summary>英単語・単位・数のすぐ後ろ (要件 191)。語の続きとだけみると の見・版 が軽くなる形。</summary>
    [Test]
    public static void KeepsTheFirstCandidateAfterAWord()
    {
        foreach (var (before, reading, candidates) in new (string, string, string[])[]
        {
            ("iphone", "のみ", ["飲み", "ノミ", "のみ", "の身", "の見"]),
            ("3", "じかんはんになった", ["時間半になった", "時間藩になった", "時間版になった"]),
        })
        {
            var chosen = Lattice.Choose(reading, candidates, before);
            Assert.True(chosen is null, $"{before}{reading} → {string.Concat(chosen?.Select(c => c.Text) ?? [])}");
        }
        // 前に語があっても、どちらとみても自然な方へは替える
        var better = Lattice.Choose("でふうとうにきってをはった", ["で封筒に切ってを貼った", "で封筒に切手を貼った"], "iphone");
        Assert.Equal("で封筒に切手を貼った", better is null ? null : string.Concat(better.Select(c => c.Text)), "iphone");
    }

    /// <summary>頼み直した答え (要件 144・152) は、選び直さない (のみの → の身の、用で → ようで)。</summary>
    [Test]
    public static void SessionKeepsParticlesAfterAWord()
    {
        foreach (var (keys, expected) in new[] { ("5kgnomino", "5kgのみの"), ("iphoneyoude", "iPhone用で"), ("iphonemadenaosu", "iPhoneまで直す"), ("5kgmadeokuru", "5kgまで送る") })
        {
            var session = MeltypeSession.CreateDefault(new AfterWordEngine(), AfterWordEngine.Candidates, null);
            foreach (var c in keys) session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
            session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
            var committed = session.HandleKey(VirtualKeys.Return, null, false, false, false, false);
            Assert.Equal(expected, string.Concat(committed.Commits.Select(c => c.Text)), keys);
        }
    }

    /// <summary>登録した語の後ろも同じ (香坂まで送る → 贈る にしない)。</summary>
    [Test]
    public static void KeepsParticlesAfterARegisteredWord()
    {
        var user = new UserDictionary(null);
        user.Add("こうさか", "香坂");
        var engine = new AfterWordEngine();
        var keyboard = new CompositionTests.Keyboard(converter: engine, moreCandidates: AfterWordEngine.Candidates, userDictionary: user,
            reorder: MeltypeSession.ReorderProvider(engine, AfterWordEngine.Candidates, () => false));
        keyboard.Type("kousakamadeokuru \n");
        Assert.Equal("香坂まで送る", string.Concat(keyboard.Host.Output), "確定");
    }

    private sealed class AfterWordEngine : IKanjiConverter
    {
        public static IReadOnlyList<string> Candidates(string reading) => reading switch
        {
            "のみの" => ["ノミの", "のみの", "蚤の", "飲みの", "の身の"],
            "ようで" => ["葉で", "用で", "陽で", "ようで"],
            "Aようで" => ["A用で"],
            "までなおす" => ["間で直す", "まで直す", "間で治す", "間でなおす", "まで治す"],
            "までおくる" => ["間で送る", "まで送る", "間で贈る", "まで贈る"],
            _ => [],
        };
        public string? Convert(string hiragana) => Candidates(hiragana).FirstOrDefault() ?? hiragana;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana.StartsWith("まで", StringComparison.Ordinal) ? [new("まで", "間で"), new(hiragana[2..], Convert(hiragana)![2..])] : [new(hiragana, Convert(hiragana)!)];
    }

    /// <summary>数字の後ろの頼み直し (要件 149) の答えも変えない。</summary>
    [Test]
    public static void SessionKeepsCounterAfterDigits()
    {
        var session = MeltypeSession.CreateDefault(new CounterEngine(), CounterEngine.Candidates, null);
        foreach (var c in "35ennno") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
        session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
        var committed = session.HandleKey(VirtualKeys.Return, null, false, false, false, false);
        Assert.Equal("35円の", string.Concat(committed.Commits.Select(c => c.Text)), "確定");
    }

    private sealed class CounterEngine : IKanjiConverter
    {
        public static IReadOnlyList<string> Candidates(string reading) => reading switch
        {
            "35えんの" => ["35円の", "35園の", "35縁の"],
            "えんの" => ["円の", "園の", "縁の"],
            _ => [],
        };
        public string? Convert(string hiragana) => Candidates(hiragana).FirstOrDefault();
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            Convert(hiragana) is { } text ? [new(hiragana, text)] : null;
    }

    private sealed class Engine : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "ふうとうにきってをはった" ? "封筒に切ってを貼った" : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "ふうとうにきってをはった" ? [new("ふうとうに", "封筒に"), new("きってを", "切ってを"), new("はった", "貼った")] : null;
    }

    private static IReadOnlyList<string> Candidates(string reading) => reading == "ふうとうにきってをはった" ? ["封筒に切ってを貼った", "封筒に切手を貼った"] : [];

    /// <summary>本体が組む入力セッションで、打って確定した字が変わる。</summary>
    [Test]
    public static void SessionCommitsTheChosenCandidate()
    {
        var session = MeltypeSession.CreateDefault(new Engine(), Candidates, null);
        foreach (var c in "fuutounikittewohatta") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
        var converted = session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
        Assert.Equal("封筒に切手を貼った", converted.View?.Text, "変換");
        var committed = session.HandleKey(VirtualKeys.Return, null, false, false, false, false);
        Assert.Equal("封筒に切手を貼った", string.Concat(committed.Commits.Select(c => c.Text)), "確定");
    }

    [Test]
    public static void NotUsedWithZenzaiOrMozcOrAStaleList()
    {
        IReadOnlyList<ConversionClause> parts = new Engine().ConvertClauses("ふうとうにきってをはった")!;
        var on = true;
        var reorder = MeltypeSession.ReorderProvider(new Engine(), Candidates, () => on)!;
        Assert.True(reorder("ふうとうにきってをはった", parts, "") is null, "Zenzai が ON");
        on = false;
        Assert.True(reorder("ふうとうにきってをはった", parts, "") is not null, "Zenzai が OFF");
        Assert.True(reorder("ふうとうにきってをはった", [new("ふうとうにきってをはった", "学習した答え")], "") is null, "一覧の 1 番目が、エンジンの答えと違う");
        Assert.True(MeltypeSession.ReorderProvider(new Engine(), null, () => false) is null, "一覧が無い");
    }

    /// <summary>
    /// 設定が ON でも、モデルが使えない (無い・準備中・遅くて休んでいる) と OS 側が知らせている間は、OFF と同じ答えにする (要件 195)。
    /// 製品と同じ作り方 (CreateDefault) のセッションで見る。知らせが無いときと、使えるときは、今までどおり選び直さない。
    /// </summary>
    [Test]
    public static void ZenzaiOnWithoutAModel_AnswersLikeOff()
    {
        static string Commit()
        {
            var session = MeltypeSession.CreateDefault(new Engine(), Candidates, null);
            foreach (var c in "fuutounikittewohatta") session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
            session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
            return string.Concat(session.HandleKey(VirtualKeys.Return, null, false, false, false, false).Commits.Select(c => c.Text));
        }
        var settings = Config.SharedSettings.Shared.Current;
        var before = settings.Zenzai;
        try
        {
            settings.Zenzai = false;
            Assert.Equal("封筒に切手を貼った", Commit(), "前提: OFF なら選び直す");
            settings.Zenzai = true;
            Assert.Equal("封筒に切ってを貼った", Commit(), "前提: ON で、知らせが無い (使える) なら選び直さない");
            ZenzaiUse.Available = false;
            Assert.Equal("封筒に切手を貼った", Commit(), "ON でも、モデルが使えない間は OFF と同じ");
            Assert.True(!ZenzaiUse.IsOn(true) && !ZenzaiUse.IsOn(false), "使えない間は、設定によらず使わない");
            ZenzaiUse.Available = true;
            Assert.Equal("封筒に切ってを貼った", Commit(), "使えるようになれば、また Zenzai の答えのまま");
            Assert.True(ZenzaiUse.IsOn(true) && !ZenzaiUse.IsOn(false), "使えるときは、設定で決まる");
            // 要件 201: 軽いモデルを使う間は、設定が OFF でも、ON で休んでいても、変換エンジンの答えのまま
            ZenzaiUse.Light = true;
            settings.Zenzai = false;
            Assert.Equal("封筒に切ってを貼った", Commit(), "軽いモデルを使う間は、OFF でも選び直さない");
            ZenzaiUse.Available = false;
            Assert.True(ZenzaiUse.IsOn(true) && ZenzaiUse.IsOn(false), "軽いモデルを使う間は、設定とモデルの有無によらない");
            ZenzaiUse.Light = false;
            Assert.Equal("封筒に切手を貼った", Commit(), "軽いモデルをやめたら、OFF の選び直しに戻る");
        }
        finally
        {
            settings.Zenzai = before;
            ZenzaiUse.Available = true;
            ZenzaiUse.Light = false;
        }
    }
}
