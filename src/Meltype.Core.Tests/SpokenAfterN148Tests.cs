// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>要件 148: 「〜ん」を n 1 回で打っても、後ろの って・っす などの前で英単語 (sent・int・ins) に割らない。</summary>
internal static class SpokenAfterN148Tests
{
    /// <summary>macOS のスペルチェッカーだけが英単語と答える綴りを足す (同梱の一覧には無い)。</summary>
    private sealed class MacLike : IWordChecker
    {
        private static readonly HashSet<string> Extra = new(StringComparer.Ordinal) { "bunt", "ent", "ment", "nans", "kens", "uint", "tech" };
        public bool IsAvailable => true;
        public bool IsWord(string lower) => Extra.Contains(lower) || BuiltInWordChecker.Shared.IsWord(lower);
    }

    /// <summary>共有の判定器のスペルチェッカーを差し替えて、終わったら戻す。</summary>
    private sealed class Checker : IDisposable
    {
        private readonly IWordChecker? _saved = CompositionTests.Detector.SpellChecker;
        public Checker(IWordChecker checker) => CompositionTests.Detector.SpellChecker = checker;
        public void Dispose() => CompositionTests.Detector.SpellChecker = _saved;
    }

    private static void Commits(IWordChecker checker, params (string Typed, string Expected)[] cases)
    {
        using var scope = new Checker(checker);
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(expected, k.Showing, typed + " の表示");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, typed + " + Enter");
        }
    }

    [Test]
    public static void Req148_Tte_IsJapanese() => Commits(new MacLike(),
        ("sumimasentte", "すみませんって"), ("jibuntte", "じぶんって"), ("ningentte", "にんげんって"), ("byouintte", "びょういんって"), ("gamentte", "がめんって"),
        ("100entte", "100えんって"), ("yukichantte", "ゆきちゃんって"), ("kaferentte", "かふぇれんって"), ("wakaranttewake", "わからんってわけ"), ("siranttenjanai", "しらんってんじゃない"), ("saintte", "さいんって"),
        ("kafeintteiu", "かふぇいんっていう"), ("tabetaintteiu", "たべたいんっていう"), ("tigauntteba", "ちがうんってば"));

    /// <summary>って の後ろの語が、て まで合わせると英単語の後ろの語 (停止・テスト・適用・手錠・的に) と同じ頭でも、かなで読める英単語 (tenet・tease) と同じ打鍵でも、日本語。</summary>
    [Test]
    public static void Req148_WordAfterTte_IsJapanese() => Commits(new MacLike(),
        ("jibuntteigirisuno", "じぶんっていぎりすの"), ("siranttesuto-ka-", "しらんってすとーかー"), ("ikanainttejoudandesho", "いかないんってじょうだんでしょ"), ("takainttenettode", "たかいんってねっとで"), ("ikenainttenantokasite", "いけないんってなんとかして"), ("tabetaintteasette", "たべたいんってあせって"),
        ("siranttekininaru", "しらんってきになる"), ("sirantteisikiwo", "しらんっていしきを"), ("surunttetudukeru", "するんってつづける"), ("iwanttekiyouni", "いわんってきように"),
        ("tenttekininaru", "てんってきになる"), ("senttetyousi", "せんってちょうし"), ("menttejunbisite", "めんってじゅんびして"), ("100entteidousita", "100えんっていどうした"),
        ("jibunttesutoresuni", "じぶんってすとれすに"), ("ningentteisikiga", "にんげんっていしきが"), ("gamenttesutoresu", "がめんってすとれす"), ("byouintteisyaga", "びょういんっていしゃが"), ("yukichanttekiyouda", "ゆきちゃんってきようだ"), ("tabemasentteisyani", "たべませんっていしゃに"));

    [Test]
    public static void Req148_SpokenEndings_AreJapanese() => Commits(new MacLike(),
        ("iinssu", "いいんっす"), ("sounanssuyo", "そうなんっすよ"), ("kikenssukedo", "きけんっすけど"), ("yukichanttara", "ゆきちゃんったら"), ("sirimasenttatte", "しりませんったって"),
        ("iranttu-no", "いらんっつーの"), ("iranttsutte", "いらんっつって"), ("iinssho", "いいんっしょ"), ("iinssyone", "いいんっしょね"), ("iinssunode", "いいんっすので"), ("iinssukeredo", "いいんっすけれど"),
        ("siranttuttaro", "しらんっつったろ"), ("iinssuw", "いいんっすw"), ("iinssuwww", "いいんっすwww"), ("siranttu-koto", "しらんっつーこと"), ("iinssu-", "いいんっすー"), ("iinssyo-", "いいんっしょー"), ("iranttu-nda", "いらんっつーんだ"), ("siranttuukoto", "しらんっつうこと"), ("sounanssunde", "そうなんっすんで"), ("sounanssuyanka", "そうなんっすやんか"), ("iinssuya", "いいんっすや"), ("onrainssuyo", "おんらいんっすよ"),
        ("waruinssukedo", "わるいんっすけど"), ("ikitainssuyo", "いきたいんっすよ"), ("wasuretainssu", "わすれたいんっす"));

    /// <summary>「〜んって」の後ろに続きを打つ途中の 1 打鍵にも、その「〜ん」を英単語に見せない (って|ない・って|あまり・って|ちょっと)。</summary>
    [Test]
    public static void Req148_NoFlashWhileTyping()
    {
        using var scope = new Checker(new MacLike());
        foreach (var (head, rest) in new[] { ("jibuntte", "naini"), ("jibuntte", "aruno"), ("jibuntte", "ama"), ("jibuntte", "chotto"), ("iinssu", "kedo"), ("omoimasentte", "iukara"), ("yukichantta", "ra"), ("takaintte", "ama"), ("sirantte", "asita") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(head);
            for (var n = 0; ; n++)
            {
                Assert.True(!System.Text.RegularExpressions.Regex.IsMatch(k.Showing ?? "", "[a-z]{3,}"), $"{head}{rest[..n]}: {k.Showing}");
                if (n == rest.Length) break;
                k.Type(rest[n].ToString());
            }
        }
    }

    /// <summary>英単語のほうが自然な形は、今までどおり。</summary>
    [Test]
    public static void Req148_English_IsUnchanged() => Commits(new MacLike(),
        ("kyouhaeventto", "きょうはeventと"), ("konofontto", "このfontと"), ("agenttte", "agentって"), ("agentte", "agentて"), ("clientte", "clientて"), ("agentteikyou", "agentていきょう"),
        ("fonttekiyou", "fontてきよう"), ("fonttekini", "fontてきに"), ("fonttekunorozi-", "fontてくのろじー"), ("fonttejunwo", "fontてじゅんを"), ("fonttetuduki", "fontてつづき"), ("fonttekisetuna", "fontてきせつな"), ("inttekigousuru", "intてきごうする"), ("fonttesutorepo-to", "fontてすとれぽーと"), ("korehainttesutoraiburari", "これはintてすとらいぶらり"), ("hinttesutoapuri", "hintてすとあぷり"), ("fonttekitouni", "fontてきとうに"), ("intteiseisuru", "intていせいする"), ("intteisi", "intていし"), ("intteido", "intていど"), ("fontteiansuru", "fontていあんする"), ("fonttekinakanji", "fontてきなかんじ"), ("intteisuu", "intていすう"), ("hinttenpowo", "hintてんぽを"), ("hinttenji", "hintてんじ"), ("fontte-buru", "fontてーぶる"), ("fontte-mawo", "fontてーまを"), ("uintteigi", "uintていぎ"),
        ("fonttext", "fonttext"), ("fontTexture", "fontTexture"), ("fontthin", "fontthin"), ("fanssubdir", "fanssubdir"), ("fansSum", "fansSum"), ("snssuka", "snsすか"), ("fonttexture", "fonttexture"), ("fonttender", "fonttender"), ("fonttechde", "fonttechで"), ("linttestwo", "linttestを"), ("linttenaosu", "lintてなおす"),
        ("webfontte", "webfontて"), ("valueinttest", "valueinttest"), ("logosentte", "logosentて"), ("videomountteikyou", "videomountていきょう"), ("korehaintteisuu", "これはintていすう"), ("niintteisuuwo", "にintていすうを"), ("chantteisuu", "chantていすう"), ("ookinaintteigiwo", "おおきなintていぎを"), ("karaintteisuu", "からintていすう"), ("tocounttesuto", "とcountてすと"), ("konorenttender", "このrenttender"), ("konotaintte", "このtaintて"), ("tukaumounttext", "つかうmounttext"), ("korehaintteam", "これはintteam"), ("atarasiiintteam", "あたらしいintteam"), ("konorentteam", "このrentteam"), ("fontteam", "fontteam"), ("tukattaintteisuu", "つかったintていすう"), ("konorentteikyou", "このrentていきょう"), ("optionssum", "optionssum"), ("optionssuru", "optionsする"), ("optionssuka", "optionsすか"), ("tokenssuka", "tokensすか"), ("iconssuka", "iconsすか"), ("lenssuka", "lensすか"),
        ("konoplantte", "このplantて"), ("konomountainssuka", "このmountainsすか"), ("atarasiiintteisuu", "あたらしいintていすう"), ("kyouhalimitte", "きょうはlimitて"), ("konobandde", "このbandで"), ("konolinkkara", "このlinkから"));

    /// <summary>英字と覚えた語は、日本語の語の途中でないかぎり、英字のまま。</summary>
    [Test]
    public static void Req148_LearnedEnglish()
    {
        var memory = new LanguageMemory(null);
        foreach (var word in new[] { "font", "sent" }) memory.Remember(word, english: true, explicitChoice: true);
        var saved = CompositionTests.Detector.Memory;
        CompositionTests.Detector.Memory = memory;
        try
        {
            Commits(new MacLike(), ("fontte", "fontて"), ("tabemasentte", "たべませんって"));
        }
        finally { CompositionTests.Detector.Memory = saved; }
    }

    /// <summary>英単語 + する・処理・対応・ツール を打っている途中も、英単語をかなに見せない。</summary>
    [Test]
    public static void Req148_English_NoFlashWhileTyping()
    {
        using var scope = new Checker(new MacLike());
        foreach (var (typed, shown) in new[] { ("optionssu", "optionsす"), ("optionssur", "optionsすr"), ("columnssyo", "columnsしょ"), ("fontta", "fontた"), ("fonttu", "fontつ") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(shown, k.Showing, typed);
        }
    }

    /// <summary>語尾を打ち直しても、1 音ずつ消えて、日本語のまま確定する。</summary>
    [Test]
    public static void Req148_Retype()
    {
        using var scope = new Checker(new MacLike());
        foreach (var (typed, shown, rest, expected) in new[] { ("iinssuka", "いいんっす", "ne\n", "いいんっすね"), ("jibunttena", "じぶんって", "nani\n", "じぶんってなに") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\b");
            Assert.Equal(shown, k.Showing, typed + " BackSpace");
            k.Type(rest);
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    /// <summary>よく使う読みのうち ん で終わる語 + って・っす が、n 1 回でも、n 2 回と同じになる。</summary>
    [Test]
    public static void Req148_CommonReadings_SameAsDoubleN()
    {
        using var scope = new Checker(new MacLike());
        var checkedWords = 0;
        foreach (var stem in new[] { "se", "chi", "bu", "i", "te", "ge", "e", "ra", "cha", "ri", "me", "ta", "ki", "ke", "ma", "ka", "ha", "pa", "re", "mi" })
        {
            foreach (var head in new[] { "", "ko", "sai", "ichi", "zen" })
            {
                foreach (var ending in new[] { "tte", "tteiu", "ssu", "ssuka", "ttara" })
                {
                    string Commit(string typed) { var k = new CompositionTests.Keyboard(); k.Type(typed + "\n"); return k.Host.Document; }
                    Assert.Equal(Commit(head + stem + "nn" + ending), Commit(head + stem + "n" + ending), head + stem + "n" + ending);
                    checkedWords++;
                }
            }
        }
        Assert.Equal(500, checkedWords, "見た数");
    }
}
