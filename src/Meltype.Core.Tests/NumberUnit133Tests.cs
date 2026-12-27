// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 133: 数字 + 単位のすぐ後ろの日本語を、英字のまま残さない・崩さない (50ccbaiku → 50ccbaいく、60Hzno → 60Hzno)。
/// 文書: docs/requirements/133-number-unit-japanese.md。同梱の一覧で測れる形は eval/cases/number-unit-133.tsv。
/// </summary>
internal static class NumberUnit133Tests
{
    /// <summary>
    /// macOS の NSSpellChecker が英単語と答える、同梱の一覧に無い綴り (2026-12-25、macOS 27.2.1 の答えから。下のテストの打鍵で聞かれるもの)。
    /// </summary>
    private sealed class MacSpellCheckerStub : IWordChecker
    {
        private static readonly HashSet<string> Extra = new(StringComparer.Ordinal)
        {
            "backup", "bata", "bi", "bijou", "blu", "cc", "ccba", "ccd", "ccde", "cm", "cmi", "cmm", "cmmi", "crake", "dem", "dl", "dli", "dliv", "et", "eta", "gf", "gfu", "hod", "ji",
            "kbit", "kg", "km", "kmh", "ku", "mb", "mg", "mho", "mi", "min", "mina", "minke", "mli", "mo", "msec", "na", "pt", "ret", "secs", "sika", "sinai", "su", "tai", "tbs", "tho", "thon", "uh", "yas",
        };

        public bool IsAvailable => true;
        public bool IsWord(string word) => Extra.Contains(word) || BuiltInWordChecker.Shared.IsWord(word);
    }

    private static void WithMacSpellChecker(Action body)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = new MacSpellCheckerStub();
        try { body(); }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static string Commit(string keys, bool live = false)
    {
        var k = new CompositionTests.Keyboard(live: live);
        k.Type(keys + "\n");
        return k.Host.Document;
    }

    [Test]
    public static void Req133_SpellCheckerFragment_StaysJapanese() => WithMacSpellChecker(() =>
    {
        foreach (var live in new[] { false, true })
        foreach (var (typed, expected) in new[]
        {
            ("50ccbaiku", "50ccばいく"), ("125ccbaiku", "125ccばいく"), ("5ccbaiku", "5ccばいく"), ("50ccbaikuwo", "50ccばいくを"),
            ("50ccde", "50ccで"), ("50ccdesu", "50ccです"), ("50ccdemo", "50ccでも"), ("50ccraketto", "50ccらけっと"),
            ("100mlijou", "100mlいじょう"), ("100mlika", "100mlいか"), ("100mlirete", "100mlいれて"),
            ("5cmijou", "5cmいじょう"), ("5cmhodo", "5cmほど"), ("5cmmijikaku", "5cmみじかく"),
            ("30mbijou", "30mbいじょう"), ("1tbijou", "1tbいじょう"), ("30mbatari", "30mbあたり"),
            ("3kgfueta", "3kgふえた"), ("5kgfutotta", "5kgふとった"), ("10mgfuyasu", "10mgふやす"),
            ("10msinai", "10msいない"), ("10msika", "10msいか"), ("10kminai", "10kmいない"), ("12pthontai", "12ptほんたい"), ("5minkeika", "5minけいか"),
        })
        {
            Assert.Equal(expected, Commit(typed, live), $"{typed} (live={live})");
        }
    });

    [Test]
    public static void Req133_SpellCheckerFragment_KeepsEnglish() => WithMacSpellChecker(() =>
    {
        foreach (var (typed, expected) in new[]
        {
            // dl|i を英単語 (dli) にしないので、後ろの英単語 (live・line) が英字に戻る
            ("3dlive", "3dlive"), ("3dlinewo", "3dlineを"),
            // 同梱の一覧に無くても、単位の後ろに読めない英字 (backup の c・k・p) があれば英単語
            ("5gbackup", "5gbackup"), ("5gbackupwo", "5gbackupを"),
            // 小さいかなで始まる日本語は無いので、b|lu (ぅ) は日本語にしない
            ("4kbluray", "4kbluray"), ("4kbluraywo", "4kblurayを"),
            // 単位の続きの英字 (kmh の h、secs の s、kbit の t) は、同じ子音で始まる日本語が続くと っ に読まれるが、英字のまま
            ("60kmhhodo", "60kmhほど"), ("60kmhha", "60kmhは"), ("30secsshita", "30secsした"), ("10kbitto", "10kbitと"), ("1.5kbittekisetsu", "1.5kbitてきせつ"), ("100mbitchoudo", "100mbitちょうど"),
            ("4kmovie", "4kmovie"), ("4kmoviewo", "4kmovieを"), ("3dlogo", "3dlogo"), ("5mins", "5mins"), ("3dlcwo", "3dlcを"), ("100mbpsno", "100mbpsの"),
            ("mp4wo", "mp4を"), ("usb3no", "usb3の"),
            // 一覧の英単語のすぐ後ろに、数字か大文字の語が続く形
            ("4kgame2", "4kgame2"), ("60hzgame2", "60hzgame2"), ("4kgame60fps", "4kgame60fps"), ("10mbikeAir", "10mbikeAir"),
        })
        {
            Assert.Equal(expected, Commit(typed), typed);
        }
    });

    private static readonly string[] Units =
    [
        "mmol", "kcal", "mhz", "ghz", "khz", "kwh", "mah", "mol", "min", "sec", "rem", "dpi", "ppi", "fps", "bpm", "rpm", "mph", "kph", "ppm", "ppb", "cal", "pp", "cc",
        "mm", "cm", "km", "nm", "um", "mg", "kg", "ml", "dl", "ms", "ns", "hz", "kb", "mb", "gb", "tb", "px", "pt", "em", "wh",
        "Hz", "kHz", "KHz", "MHz", "GHz", "Wh", "kWh", "KWh", "mAh", "mL", "dL", "Kg", "Km", "Kb", "Mb", "Gb", "Tb", "KB", "MB", "GB", "TB", "CC", "CM", "KM", "KG",
    ];

    private static readonly (string Typed, string Kana)[] ShortWords =
    [
        ("wo", "を"), ("no", "の"), ("de", "で"), ("ha", "は"), ("ga", "が"), ("ni", "に"), ("to", "と"), ("mo", "も"), ("he", "へ"), ("ya", "や"), ("ka", "か"), ("da", "だ"),
        ("kara", "から"), ("made", "まで"), ("yori", "より"), ("desu", "です"), ("dake", "だけ"), ("shika", "しか"), ("nara", "なら"), ("deha", "では"), ("demo", "でも"),
        ("tte", "って"), ("kurai", "くらい"), ("gurai", "ぐらい"), ("hodo", "ほど"), ("zutsu", "ずつ"), ("goto", "ごと"), ("miman", "みまん"), ("nado", "など"), ("toka", "とか"),
    ];

    [Test]
    public static void Req133_UnitWithParticles()
    {
        // pp + も・まで・みまん は、ppm + お・あで・いまん と区別できない
        HashSet<string> ambiguous = ["ppmo", "ppmade", "ppmiman"];
        void Check()
        {
            var bad = new List<string>();
            foreach (var unit in Units)
            foreach (var (typed, kana) in ShortWords)
            {
                if (ambiguous.Contains(unit + typed)) continue;
                var actual = Commit("50" + unit + typed);
                if (actual != "50" + unit + kana) bad.Add($"50{unit}{typed} → {actual}");
            }
            Assert.True(bad.Count == 0, $"{bad.Count} 件: {string.Join("、", bad.Take(12))}");
        }
        Check();
        WithMacSpellChecker(Check);
    }

    [Test]
    public static void Req133_TypingShowsKana() => WithMacSpellChecker(() =>
    {
        foreach (var (typed, expected) in new[]
        {
            ("50ccbaiku", "5 50 50c 50cc 50ccb 50ccば 50ccばい 50ccばいk 50ccばいく"),
            ("100mlijou", "1 10 100 100m 100ml 100mlい 100mlいj 100mlいじょ 100mlいじょう"),
            // 5kgoto まで打った時点では goto とも読めるので一度英字に見え、次の音で日本語になる
            ("5kgotosu", "5 5k 5kg 5kgお 5kgot 5kgoto 5kgおとs 5kgおとす"),
            // 打ち終わりの子音は英字として数えるので、見えているとおりに確定する (10msえc と見えて 10msec と確定していた)
            ("10msec", "1 10 10m 10ms 10msえ 10msec"),
            // 守り: 固有名詞の打ちかけ (goog) は、語を打ち終える前から英字に見える
            ("4kgoogle", "4 4k 4kg 4kgお 4kgおお 4kgoog 4kgoogl 4kgoogle"),
            ("60Hzde", "6 60 60H 60Hz 60Hzd 60Hzで"),
            // 大文字の単位の後ろも、打っている途中から日本語に見える
            ("16GBijouno", "1 16 16G 16GB 16GBい 16GBいj 16GBいじょ 16GBいじょう 16GBいじょうn 16GBいじょうの"),
        })
        {
            var k = new CompositionTests.Keyboard();
            var shown = new List<string?>();
            foreach (var c in typed)
            {
                k.Type(c.ToString());
                shown.Add(k.Showing);
            }
            Assert.Equal(expected, string.Join(" ", shown), typed);
        }
    });

    [Test]
    public static void Req133_LearnedEnglish_IsKept()
    {
        // 覚えさせていなければ日本語
        Assert.Equal("5kgおとした", Commit("5kgotoshita"));
        var memory = new LanguageMemory(null);
        CompositionTests.Detector.Memory = memory;
        try
        {
            memory.Remember("goto", english: true, explicitChoice: true);
            memory.Remember("demo", english: true, explicitChoice: true);
            Assert.Equal("5kgotoした", Commit("5kgotoshita"), "4 文字以上の覚えた英語は、単位の後ろでも英字のまま");
            Assert.Equal("60fpsdemo", Commit("60fpsdemo"), "覚えた demo は でも にしない");
        }
        finally { CompositionTests.Detector.Memory = null; }
    }

    /// <summary>大文字の入った単位は、小文字で打ったときと同じ分け方になる (16GBijounoMacBook)。読めない英字が残る名前と、一覧の英単語は英字のまま。</summary>
    [Test]
    public static void Req133_CapitalUnit_SplitsLikeLowerCase()
    {
        void Check()
        {
            foreach (var live in new[] { false, true })
            foreach (var (typed, expected) in new[]
            {
                ("16GBijounoMacBook", "16GBいじょうのMacBook"), ("60HzijounoTV", "60HzいじょうのTV"), ("120HztaiounoiPhone", "120HzたいおうのiPhone"), ("500mLnopet", "500mLのpet"),
                ("60Hzmonitorwokau", "60Hzmonitorをかう"), ("1TBssdwokau", "1TBssdをかう"), ("60HzkaraTV", "60HzからTV"), ("3Dlogosakusei", "3Dlogoさくせい"), ("60Hzsakestudio", "60Hzさけstudio"),
                ("60HznoTV,16GBijounoMacBook", "60HzのTV、16GBいじょうのMacBook"),
                // 2 つの単位のうち、片方だけが分けられる
                ("16GBijounoTVto60GHzmosfet", "16GBいじょうのTVと60GHzmosfet"),
                ("60Hztteiu", "60Hzっていう"), ("60Hzppoi", "60Hzっぽい"), ("50TBe-jento", "50TBえーじぇんと"), ("60Hzdesuw", "60Hzですw"), ("50mLureshii", "50mLうれしい"), ("500mLaketara", "500mLあけたら"),
                // 守り: 読めない英字が残る名前、一覧の英単語、大文字 1 文字 + 英単語、もっと長い単位
                ("60GHzmosfet", "60GHzmosfet"), ("60Hzgarmin", "60Hzgarmin"), ("60Hznotepad", "60Hznotepad"), ("60Hzlogicool", "60Hzlogicool"), ("60Hzoled", "60Hzoled"), ("60Hzmotionblur", "60Hzmotionblur"),
                ("4KMiniLED", "4KMiniLED"), ("4KGameTV", "4KGameTV"), ("C:/work/60Hzno", "C:/work/60Hzno"), ("C:\\work\\60Hzno", "C:\\work\\60Hzno"),
                ("60Hzgame", "60Hzgame"), ("4Kgamega", "4Kgameが"), ("4kMoviewo", "4kMovieを"), ("100mLine", "100mLine"), ("10Gbe", "10Gbe"), ("60KMHhodo", "60KMHほど"), ("100Mbpsde", "100Mbpsで"),
                // 守り: 英単語のすぐ後ろに、大文字の語か英単語が続く形 (monitor の r と IPS の I が り に読まれる)。日本語の後ろなら分ける
                ("4KmonitorIPS", "4KmonitorIPS"), ("16GBramUSB", "16GBramUSB"), ("4KgameTV", "4KgameTV"), ("4KgamePCwokau", "4KgamePCをかう"), ("10GbaseT", "10GbaseT"),
                ("4Gbasemonitor", "4Gbasemonitor"), ("2Dlogocase", "2Dlogocase"), ("1WhiteUSB", "1WhiteUSB"), ("10MStoneTV", "10MStoneTV"), ("60HznoIPS", "60HzのIPS"), ("60Hzmonitorgamen", "60Hzmonitorがめん"), ("60Hzsakemonitor", "60Hzさけmonitor"),
                // 守り: 今も正しい日本語
                ("60HzmoStereo", "60HzもStereo"), ("60GBUnithahayai", "60GBUnitははやい"), ("1TBundefinedga", "1TBundefinedが"), ("50KBanka", "50KBあんか"),
            })
            {
                Assert.Equal(expected, Commit(typed, live), $"{typed} (live={live})");
            }
        }
        Check();
        WithMacSpellChecker(Check);
        // URL の中は、今までどおり英字のまま
        Assert.Equal("https://example.jp/60Hzmade", Commit("https://example.jp/60Hzmade"));
    }

    [Test]
    public static void Req133_CcBeforeVowel_IsUnit()
    {
        foreach (var (typed, expected) in new[]
        {
            ("125ccijou", "125ccいじょう"), ("50ccika", "50ccいか"), ("125ccenjin", "125ccえんじん"), ("50ccoiru", "50ccおいる"), ("50ccatari", "50ccあたり"), ("50ccuridashi", "50ccうりだし"),
            // pp は っぷ のまま (1分 = 1ppun)。数字の後ろでなければ cc も今までどおり
            ("1ppun", "1っぷん"), ("10ppun", "10っぷん"), ("5ppo", "5っぽ"), ("cca", "っか"),
            // 大文字の CC は、今までどおり
            ("50CCijou", "50CCいじょう"), ("1CCintelkara", "1CCintelから"),
        })
        {
            Assert.Equal(expected, Commit(typed), typed);
        }
        // cc は打った時点で単位と分かるので、50っc と見せない
        var k = new CompositionTests.Keyboard();
        k.Type("50cc");
        Assert.Equal("50cc", k.Showing, "打った時点で 50cc");
        k.Press(VirtualKeys.Back);
        Assert.Equal("50c", k.Showing, "BackSpace で 1 文字消える");
    }

    [Test]
    public static void Req133_MmBeforeO_AndMah_AreUnits()
    {
        foreach (var (typed, expected) in new[]
        {
            ("5mmookii", "5mmおおきい"), ("3mmokure", "3mmおくれ"), ("5mmofusetto", "5mmおふせっと"),
            // 5mmo だけは、要件 146 で 5mも に変えた (リョウさんが 2026-12-27 に決めた)。続きを打てば (5mmookii) 今までどおり
            ("5mmo", "5mも"), ("2mmol", "2mmol"), ("2mmolno", "2mmolの"), ("5mmolijou", "5mmolいじょう"),
            // 10M + m で始まる英単語と も は、ミリメートルにしない。大文字の MM は今までどおり
            ("10Mmodelkara", "10Mmodelから"), ("10Mmo", "10Mも"), ("10Mmo.", "10Mも。"), ("10Mmo-do", "10Mもーど"), ("5MMookii", "5MMおおきい"),
            // 途中に大文字がある単位は、後ろが母音でも単位。小文字の 5000mahijou も、要件 146 で 5000mah以上 に変えた (まひじょう は日本語の語にならない。5000mahi は今までどおり)
            ("5000mAhijou", "5000mAhいじょう"), ("5000mAhika", "5000mAhいか"), ("5000mahijou", "5000mahいじょう"), ("5000mahi", "5000まひ"),
            // mAh のほかの大文字の入った単位は、今までどおり
            ("5mOLEDireru", "5mOLEDいれる"), ("10MINOLED.", "10MINOLED。"), ("30SECinaiLUT.", "30SECいないLUT。"), ("5000MAHijou", "5000MAHいじょう"),
        })
        {
            Assert.Equal(expected, Commit(typed), typed);
        }
    }

    /// <summary>数字 + 単位で始まる英字の並びの後ろに記号を打つと、最後の ん・子音が記号の後ろへ回っていた (10kmhashirimasen. → 10kmはしりませ。ん)。</summary>
    [Test]
    public static void Req133_SymbolAfterUnitRun_KeepsOrder()
    {
        foreach (var live in new[] { false, true })
        foreach (var (typed, expected) in new[]
        {
            ("10kmhashirimasen.", "10kmはしりません。"), ("10kmhashirimasen.ashitamo", "10kmはしりません。あしたも"), ("125ccenjin,kaimasu", "125ccえんじん、かいます"),
            ("100Mbps.", "100Mbps。"), ("16GBRAM.", "16GBRAM."), ("5mins,", "5mins、"), ("(10kmmarason)", "(10kmまらそん)"), ("5kgpan!", "5kgぱん！"),
            ("10ccon@example.com", "10ccon@example.com"),
            // 守り: 数字の前 (要件 050) と、単位の無い並びは今までどおり
            ("1.5kgto100MB", "1.5kgと100MB"), ("hashirimasen.", "はしりません。"), ("onegaishimsu.", "おねがいします。"),
        })
        {
            Assert.Equal(expected, Commit(typed, live), $"{typed} (live={live})");
        }
    }

    /// <summary>かな入力の数字のキーは かな なので、続くキーを単位にしない (あのこ = 3kb が あkb、おまえももらった の 5mmo が 5mm + お になっていた)。</summary>
    [Test]
    public static void Req133_KanaInput_HasNoUnits()
    {
        foreach (var live in new[] { false, true })
        foreach (var (keys, expected) in new[] { ("3kb", "あのこ"), ("5kg", "えのき"), ("66ml", "おおもり"), ("6j5mmoZq", "おまえももらった"), ("t3kb", "かあのこ") })
        {
            var k = new CompositionTests.Keyboard(live: live) { Kana = true };
            k.TypeKanaKeys(keys);
            Assert.Equal(expected, k.Showing, $"{keys} の見え方 (live={live})");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, $"{keys} (live={live})");
        }
    }

    /// <summary>まで・でも・ごと と読むのは、日本語の文の中だけ。URL・パス・コマンドの中の 60fpsdemo は英字のまま。</summary>
    [Test]
    public static void Req133_UrlAndCommand_KeepsEnglish()
    {
        foreach (var typed in new[]
        {
            "https://example.com/60fpsdemo", "C:/work/60fpsdemo", "/tmp/60fpsdemo", "ffmpeg -r 60fpsdemo", "https://example.com/5mins", "https://example.com/60Hzgame",
        })
        {
            Assert.Equal(typed, Commit(typed), typed);
        }
        Assert.Equal("きょうは60fpsまで", Commit("kyouha60fpsmade"), "日本語の後ろ");
        Assert.Equal("4k60fpsまで", Commit("4k60fpsmade"), "前が数字 + 1 文字");
    }
}
