// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 072: 変換中の Delete で、学習が無い (または学習を忘れても残る) 候補を、IME の起動中だけ候補から外す。
/// 外れることを確かめるには、別の非かな系の候補が要るので、同梱の補助辞書 (はし → 橋 箸 端) を使う (ForgetConversionTests の ShuuConverter は しゅう → 週 だけで、外すと先頭がかな系になる)。
/// </summary>
internal static class HideConversionTests
{
    /// <summary>「はしを」を はし | を に区切る偽のエンジン。はし は、いつも 橋 を返す (辞書の語。忘れても変わらない)。</summary>
    private sealed class BridgeConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "はし" ? "橋" : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "はしを" ? [new("はし", "橋"), new("を", "を")]
            : hiragana == "はしをみる" ? [new("はし", "橋"), new("をみる", "を見る")] // ライブ変換は 4 文字から (はしを は 3 文字)
            : null;
    }

    private static CompositionTests.Keyboard Bridge(ConversionHistory? history = null, bool live = false, Func<string, IReadOnlyList<string>>? more = null, UserDictionary? userDictionary = null, HiddenConversions? hidden = null)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history ?? new ConversionHistory(null), converter: new BridgeConverter(), moreCandidates: more, userDictionary: userDictionary, hidden: hidden);
        k.Type("hashiwo ");
        Assert.True(k.Host.View?.Converting == true, "前提: 変換中");
        Assert.Equal(0, k.Host.View!.SelectedClause, "前提: はし の文節を選んでいる");
        Assert.Equal("橋", k.Host.View.Candidates[0], "前提: 先頭は 橋");
        return k;
    }

    private static List<string> Candidates(CompositionTests.Keyboard k) => k.Host.View!.Candidates.ToList();

    [Test]
    public static void Delete_WhenNothingLearned_AndSameCandidateStays_HidesItAndShowsAnother()
    {
        var k = Bridge();
        k.Press(0x2E);
        var candidates = Candidates(k);
        Assert.True(k.Host.View?.Converting == true, "変換中のまま");
        Assert.True(!candidates.Contains("橋"), "橋 は候補から消える: " + string.Join("|", candidates));
        Assert.Equal("箸", candidates[0], "別の候補 (非かな系) が先頭");
        Assert.Equal(0, k.Host.View!.SelectedIndex, "先頭を選んでいる");
        Assert.True(k.Host.Output.Count == 0, "Delete はアプリに渡らない: " + string.Join("|", k.Host.Output));
    }

    [Test]
    public static void Delete_WhenLearnedExisted_DoesNotHideOnThatPress_ButHidesOnTheNext()
    {
        var history = new ConversionHistory(null);
        history.Remember("はし", "橋");
        var k = Bridge(history);
        k.Press(0x2E); // 1 回目: 履歴の学習を忘れるだけ。エンジンは 橋 を返し続けるので、先頭は 橋 のまま
        Assert.Equal(null, history.Get("はし"), "履歴からは消える");
        Assert.Equal("橋", Candidates(k)[0], "1 回目は語を外さない (学習があった押下)");
        k.Press(0x2E); // 2 回目: 学習が無いので、語を外す
        Assert.True(!Candidates(k).Contains("橋"), "2 回目で 橋 が外れる: " + string.Join("|", Candidates(k)));
        Assert.Equal("箸", Candidates(k)[0], "先頭は別の候補");
    }

    [Test]
    public static void Delete_WhenLearnedExisted_AndEngineForgets_NeverHides()
    {
        // エンジンが忘れて別の語 (習) を返す: 学習を消すだけ。元の語 (週) は外さない (忘れたあとに、別の変換で候補に出てよい)
        var history = new ConversionHistory(null);
        history.Remember("はし", "橋");
        var converter = new SwitchConverter();
        var k = new CompositionTests.Keyboard(history: history, converter: converter) { ForgetConversion = (_, _) => converter.Forgotten = true };
        k.Type("hashiwo ");
        Assert.Equal("橋", k.Host.View!.Candidates[0], "前提: 先頭は 橋");
        k.Press(0x2E);
        var candidates = Candidates(k);
        Assert.Equal("箸", candidates[0], "忘れたあとの先頭は別の語: " + string.Join("|", candidates));
        Assert.True(candidates.Contains("橋"), "橋 は外していない: " + string.Join("|", candidates));
    }

    /// <summary>忘れたあとに はし を 箸 と返す偽のエンジン。</summary>
    private sealed class SwitchConverter : IKanjiConverter
    {
        public bool Forgotten { get; set; }
        private string Word => Forgotten ? "箸" : "橋";
        public string? Convert(string hiragana) => hiragana == "はし" ? Word : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "はしを" ? [new("はし", Word), new("を", "を")] : null;
    }

    [Test]
    public static void HiddenCandidate_StaysHiddenInNextConversion_AndForOtherReadingsItIsNot()
    {
        var k = Bridge();
        k.Press(0x2E);
        k.Press(VirtualKeys.Return);
        // 同じ読みを打ち直しても、外した語は出ない
        k.Type("hashiwo ");
        Assert.True(!k.Host.View!.Candidates.Contains("橋"), "打ち直しても 橋 は出ない: " + string.Join("|", k.Host.View.Candidates));
        Assert.Equal("箸", k.Host.View.Candidates[0], "先頭は別の候補");
        k.Press(VirtualKeys.Escape);
        // 別の読み (はしる → 橋 を返す偽の読み) では、同じ文字は外れない
        var other = new CompositionTests.Keyboard(converter: new OtherReadingConverter());
        other.Type("hashiruwo ");
        Assert.Equal("橋", other.Host.View!.Candidates[0], "別の読みの 橋 は外れない (対照)");
    }

    private sealed class OtherReadingConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "はしる" ? "橋" : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "はしるを" ? [new("はしる", "橋"), new("を", "を")] : null;
    }

    [Test]
    public static void HiddenCandidate_DoesNotComeBack_ThroughExpandMoreCandidates()
    {
        var k = Bridge(more: reading => reading == "はし" ? ["橋", "箸", "端", "嘴"] : []);
        k.Press(0x2E);
        k.Press(VirtualKeys.Down); // 候補を広げる (Expand): エンジンの候補の一覧が混ざる
        var candidates = Candidates(k);
        Assert.True(!candidates.Contains("橋"), "広げても 橋 は戻らない: " + string.Join("|", candidates));
        Assert.True(candidates.Contains("嘴"), "エンジンの別の候補は混ざる (広げは働いている): " + string.Join("|", candidates));
        var shown = k.Host.View!.Candidates[k.Host.View.SelectedIndex];
        Assert.True(candidates.Contains(shown), "選んでいる候補は消えない: " + shown);
    }

    [Test]
    public static void HiddenCandidate_DoesNotComeBack_ThroughPrefer()
    {
        var history = new ConversionHistory(null);
        var k = Bridge(history);
        k.Press(0x2E);
        k.Press(VirtualKeys.Return);
        history.Remember("はし", "橋"); // 履歴 (History.Get → Prefer) が、外した語を選ぶ
        k.Type("hashiwo ");
        Assert.True(!k.Host.View!.Candidates.Contains("橋"), "履歴が選んでも 橋 は先頭に戻らない: " + string.Join("|", k.Host.View.Candidates));
        Assert.Equal("箸", k.Host.View.Candidates[0], "先頭は別の候補");
    }

    [Test]
    public static void Hide_IsRefused_WhenTheNewFirstWouldBeKana()
    {
        // しゅう → 週 だけの偽のエンジン (補助辞書に しゅう は無い)。週 を外すと先頭が しゅう (かな) になるので、外さない
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, converter: new OnlyShuuConverter());
        k.Type("shuuwo ");
        Assert.Equal("週", k.Host.View!.Candidates[0], "前提: 先頭は 週");
        k.Press(0x2E);
        k.Press(0x2E);
        Assert.Equal("週", k.Host.View.Candidates[0], "外すと先頭がかな系になるので、外さない");
        Assert.True(k.Host.View.Candidates.Contains("しゅう"), "かな系の候補は残る");
        Assert.True(k.Host.View?.Converting == true, "変換中のまま");
    }

    private sealed class OnlyShuuConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "しゅう" ? "週" : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "しゅうを" ? [new("しゅう", "週"), new("を", "を")] : null;
    }

    [Test]
    public static void Hide_NeverHidesAKanaCandidate_EvenWhenItIsTheFirst()
    {
        // エンジンが はし に はし (読みのままのひらがな) を返す: それは かな系なので、Delete で外さない (起動中ずっと戻らなくなるため)
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new KanaConverter());
        k.Type("hashiwo ");
        Assert.Equal("はし", k.Host.View!.Candidates[0], "前提: 先頭は読みのままの はし");
        k.Press(0x2E);
        k.Press(0x2E);
        Assert.True(k.Host.View!.Candidates.Contains("はし"), "かな系の候補は外れない: " + string.Join("|", k.Host.View.Candidates));
        Assert.Equal("はし", k.Host.View.Candidates[0], "先頭は はし のまま");
        k.Press(VirtualKeys.Return);
        k.Type("hashiwo ");
        Assert.True(k.Host.View!.Candidates.Contains("はし"), "打ち直しても はし は戻っている: " + string.Join("|", k.Host.View.Candidates));
    }

    private sealed class KanaConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => hiragana == "はし" ? "はし" : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) =>
            hiragana == "はしを" ? [new("はし", "はし"), new("を", "を")] : null;
    }

    [Test]
    public static void Hide_AppliesToLiveConversionDisplay()
    {
        var k = new CompositionTests.Keyboard(live: true, history: new ConversionHistory(null), converter: new BridgeConverter());
        k.Type("hashiwomiru");
        Assert.Equal("橋を見る", k.Showing, "前提: ライブ変換の表示");
        k.Press(VirtualKeys.Space);
        Assert.True(k.Host.View?.Converting == true, "前提: 変換中");
        k.Press(0x2E);
        k.Press(VirtualKeys.Back); // かなに戻る (ライブ変換の表示)
        Assert.True(k.Host.View?.Converting != true, "前提: かなに戻った");
        Assert.Equal("箸を見る", k.Showing, "ライブ変換の表示からも 橋 が消える");
    }

    [Test]
    public static void Hide_AlsoHidesUserDictionaryCandidate_KeepsEntry()
    {
        var dictionary = new UserDictionary(null);
        dictionary.Add("はし", "梯子");
        var k = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new BridgeConverter(), userDictionary: dictionary);
        k.Type("hashi ");
        Assert.Equal("梯子", k.Host.View!.Candidates[0], "前提: ユーザー辞書の語が先頭");
        k.Press(0x2E);
        var candidates = Candidates(k);
        Assert.True(!candidates.Contains("梯子"), "ユーザー辞書の語も候補から外れる: " + string.Join("|", candidates));
        Assert.True(dictionary.Lookup("はし").Contains("梯子"), "ユーザー辞書の登録は消さない");
    }

    [Test]
    public static void HiddenCandidate_IsSharedAcrossSessions_AndComesBackWithANewShare()
    {
        // 入力欄 (入力セッション) ごとに別の CompositionController でも、同じ共有 (本体のプロセスで 1 つ) なら、一方で外した候補は他方でも外れる
        var shared = new HiddenConversions();
        var first = Bridge(hidden: shared);
        first.Press(0x2E);
        Assert.True(!Candidates(first).Contains("橋"), "前提: 1 つ目のセッションで外れる");
        var second = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new BridgeConverter(), hidden: shared);
        second.Type("hashiwo ");
        Assert.True(!second.Host.View!.Candidates.Contains("橋"), "別のセッションでも外れたまま: " + string.Join("|", second.Host.View.Candidates));
        Assert.Equal("箸", second.Host.View.Candidates[0], "先頭は別の候補");
        // 共有を作り直す (= プロセスの再起動) と戻る
        var restarted = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new BridgeConverter(), hidden: new HiddenConversions());
        restarted.Type("hashiwo ");
        Assert.Equal("橋", restarted.Host.View!.Candidates[0], "共有を作り直すと戻る");
        // 共有を渡さない Keyboard は、その Keyboard だけ (ほかに漏れない)
        var alone = Bridge();
        alone.Press(0x2E);
        var other = new CompositionTests.Keyboard(history: new ConversionHistory(null), converter: new BridgeConverter());
        other.Type("hashiwo ");
        Assert.Equal("橋", other.Host.View!.Candidates[0], "共有しないものは漏れない");
    }

    [Test]
    public static void CreateDefault_SessionsShareTheHiddenConversions()
    {
        // 本体が組む入力セッション (MeltypeSession.CreateDefault) が、全部同じ HiddenConversions.Shared を見る。
        // 実機で見つかった食い違い (新しい書類で外した語が戻る) の本体は、CreateDefault が共有を渡す 1 行なので、ここで守る。
        // 保存場所は、テストの起動時に一時フォルダーにしてある (Program.Main)。
        var shared = HiddenConversions.Shared;
        var before = shared.Count;
        var first = MeltypeSession.CreateDefault(new BridgeConverter(), null, null);
        var second = MeltypeSession.CreateDefault(new BridgeConverter(), null, null);
        var candidates = TypeAndConvert(first);
        Assert.Equal("橋", candidates[0], "前提: 先頭は 橋");
        var afterDelete = first.HandleKey(0x2E, null, false, false, false, false).View!.Candidates;
        Assert.True(!afterDelete.Contains("橋"), "前提: 1 つ目のセッションで外れる: " + string.Join("|", afterDelete));
        Assert.True(shared.Contains("はし", "橋"), "外した組は HiddenConversions.Shared に入る");
        var other = TypeAndConvert(second);
        Assert.True(!other.Contains("橋"), "2 つ目のセッションでも外れたまま: " + string.Join("|", other));
        Assert.True(shared.Count > before, "共有の数が増えた");
    }

    private static IReadOnlyList<string> TypeAndConvert(MeltypeSession session)
    {
        SessionResult? last = null;
        foreach (var c in "hashiwo")
            last = session.HandleKey(char.ToUpperInvariant(c), c, false, false, false, false);
        last = session.HandleKey(VirtualKeys.Space, ' ', false, false, false, false);
        Assert.True(last.View?.Converting == true, "前提: 変換中");
        return last.View!.Candidates;
    }

    [Test]
    public static void HiddenConversions_IsSafeToUseFromManyThreads()
    {
        var hidden = new HiddenConversions();
        Parallel.For(0, 8, t =>
        {
            for (var i = 0; i < 500; i++)
            {
                hidden.Add("よみ" + t, "語" + i);
                hidden.Contains("よみ" + t, "語" + (i / 2));
                _ = hidden.Count;
            }
        });
        Assert.Equal(HiddenConversions.Capacity, hidden.Count, "並行に足しても上限を守る");
    }

    [Test]
    public static void Hide_StopsAtTheCap()
    {
        var hidden = new HiddenConversions();
        for (var i = 0; i <= HiddenConversions.Capacity; i++) hidden.Add("よみ", "語" + i);
        Assert.Equal(HiddenConversions.Capacity, hidden.Count, "上限を超えない");
        Assert.True(!hidden.Contains("よみ", "語0"), "最初に外したものから戻る");
        Assert.True(hidden.Contains("よみ", "語" + HiddenConversions.Capacity), "最後に外したものは残る");
        hidden.Add("よみ", "語" + HiddenConversions.Capacity);
        Assert.Equal(HiddenConversions.Capacity, hidden.Count, "同じ組を足しても数えない");
    }
}
