// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 146: 数字 + 1 文字の単位のすぐ後ろの日本語を、崩さない・英字のまま残さない (4Kmo → 4Kも、5Gtaiou → 5Gたいおう)。
/// 文書: docs/requirements/146-one-letter-unit.md。同梱の一覧で測れる形は eval/cases/one-letter-unit-146.tsv。
/// </summary>
internal static class OneLetterUnit146Tests
{
    /// <summary>macOS の NSSpellChecker が英単語と答える、同梱の一覧に無い綴り (2026-12-27、macOS 27.2.1 の答えから。下のテストの打鍵の中に出てくるもの)。</summary>
    private sealed class MacSpellCheckerStub : IWordChecker
    {
        private static readonly HashSet<string> Extra = new(StringComparer.Ordinal)
        {
            "ac", "ahi", "aka", "anat", "angu", "ani", "ante", "asa", "au", "bak", "bas", "bd", "bi", "bijou", "bo", "bp", "bps", "ch", "cha", "chan", "co", "coder",
            "da", "dat", "db", "dd", "de", "dem", "dh", "dk", "dl", "ek", "el", "emo", "en", "encoder", "eps", "er", "ere", "es", "et", "eta", "ew", "fu",
            "fugu", "gage", "gah", "gam", "gan", "gat", "gatt", "gbps", "gm", "gumi", "hd", "hir", "hod", "hon", "hr", "ida", "ie", "ii", "iii", "ima", "ing", "inga",
            "ini", "ira", "iri", "ish", "izou", "ja", "jan", "jana", "kai", "kara", "kb", "kei", "keno", "ket", "kg", "kip", "kk", "km", "ku", "kya", "lb", "lev",
            "li", "lo", "mahi", "mai", "mb", "mbps", "mg", "mi", "min", "mina", "mini", "mir", "mm", "mo", "mp", "na", "nat", "nom", "ob", "obo", "oder", "oki",
            "op", "ori", "otto", "ow", "pac", "pano", "ph", "pho", "phon", "pr", "psd", "psh", "psi", "pt", "ret", "rm", "ru", "saki", "san", "sats", "sb", "se",
            "sen", "sh", "shit", "shits", "sho", "sika", "situ", "ska", "sou", "su", "tai", "tam", "tat", "td", "ti", "tor", "tosh", "ua", "uh", "uk", "um", "un",
            "uno", "ur", "vi", "vm", "wha", "wi",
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

    private static string Commit(string keys, bool live = false, DetectionLevel level = DetectionLevel.Balanced)
    {
        var k = new CompositionTests.Keyboard(live: live) { Level = level };
        k.Type(keys + "\n");
        return k.Host.Document;
    }

    /// <summary>同梱の一覧と macOS の答えの両方、ライブ変換 OFF・ON の両方で打つ。</summary>
    private static void Check(params (string Typed, string Expected)[] table)
    {
        void Body()
        {
            foreach (var live in new[] { false, true })
            foreach (var (typed, expected) in table) Assert.Equal(expected, Commit(typed, live), $"{typed.Replace("\b", "⌫")} (live={live}, checker={CompositionTests.Detector.SpellChecker?.GetType().Name})");
        }
        Body();
        WithMacSpellChecker(Body);
    }

    /// <summary>崩れ方 1: 次の子音まで、2 文字の単位に取られていた (4Km + お、60pt + あいおう)。</summary>
    [Test]
    public static void Req146_NextConsonant_IsJapanese() => Check(
        ("4Kmo", "4Kも"), ("4kmo", "4kも"), ("100mmo", "100mも"), ("100mmade", "100mまで"), ("4kgazou", "4kがぞう"), ("4Kgashitsu", "4Kがしつ"), ("4Kgasitu", "4Kがしつ"),
        ("4Kmonita-", "4Kもにたー"), ("4Kmonita-wokau", "4Kもにたーをかう"), ("4Kbangumi", "4Kばんぐみ"), ("4Kmasuta-", "4Kますたー"), ("1080pto", "1080pと"), ("60ptaiou", "60pたいおう"), ("60pterebi", "60pてれび"),
        ("65Wha", "65Wは"), ("65whodo", "65wほど"), ("65Whakonomama", "65Wはこのまま"), ("10msaki", "10mさき"), ("100mshika", "100mしか"), ("100msou", "100mそう"), ("100mgoto", "100mごと"), ("100mmae", "100mまえ"), ("100msagasu", "100mさがす"),
        ("50mbakari", "50mばかり"), ("5gbando", "5gばんど"), ("5Gbando", "5Gばんど"), ("10tbun", "10tぶん"), ("3hzutsu", "3hずつ"), ("100mshihou", "100mしほう"));

    /// <summary>崩れ方 2: 大文字の 1 文字の後ろが、末尾まで英字になっていた (K05 の例外)。小文字で打ったときと同じ分け方にする。</summary>
    [Test]
    public static void Req146_CapitalLetterUnit_SplitsLikeLowerCase() => Check(
        ("5Gtaiou", "5Gたいおう"), ("5Gkaisen", "5Gかいせん"), ("5Gtsuushin", "5Gつうしん"), ("5Gsumaho", "5Gすまほ"), ("4Kdake", "4Kだけ"), ("4Kterebi", "4Kてれび"), ("4Ksatsuei", "4Kさつえい"), ("4Kdatta", "4Kだった"), ("4Kjanai", "4Kじゃない"),
        ("2Lpetto", "2Lぺっと"), ("2Lpettobotoru", "2Lぺっとぼとる"), ("1.5Lbotoru", "1.5Lぼとる"), ("65Wjuuden", "65Wじゅうでん"), ("100Vkara200V", "100Vから200V"), ("2Dkara3D", "2Dから3D"), ("3Fkaigishitsu", "3Fかいぎしつ"), ("24Hkara", "24Hから"),
        ("iPhone5Skara", "iPhone5Sから"), ("4K60Pkara", "4K60Pから"), ("30Akeiyaku", "30Aけいやく"), ("4Kkara", "4Kから"), ("8Kkaizoudo", "8Kかいぞうど"), ("4Kiranai", "4Kいらない"), ("4KmoHDRmo", "4KもHDRも"),
        // 知らない語でも、大文字の単位なら日本語
        ("4Kapukonn", "4Kあぷこん"));

    /// <summary>崩れ方 3〜5: 単位の字が、後ろの母音・同じ子音・y・h・w とつながって読まれていた (500ぎじょう、500っが、4Kwo)。</summary>
    [Test]
    public static void Req146_LetterJoinsVowelOrSameConsonant()
    {
        Check(
            ("500gijou", "500gいじょう"), ("100mijou", "100mいじょう"), ("100Vijou", "100Vいじょう"), ("65Wijou", "65Wいじょう"), ("2Lijou", "2Lいじょう"), ("100minai", "100mいない"), ("500gika", "500gいか"), ("100moki", "100mおき"), ("500gamari", "500gあまり"), ("1matari", "1mあたり"),
            ("3Deizou", "3Dえいぞう"), ("24heigyou", "24hえいぎょう"), ("5Gantena", "5Gあんてな"), ("3Danime", "3Dあにめ"), ("4Kippan", "4Kいっぱん"), ("2Lotya", "2Lおちゃ"), ("65Wosusume", "65Wおすすめ"), ("500giri", "500gいり"), ("500gireta", "500gいれた"), ("500gatta", "500gあった"),
            ("100maruita", "100mあるいた"), ("100mitta", "100mいった"), ("100moyoida", "100mおよいだ"), ("100mushironi", "100mうしろに"), ("24hiranai", "24hいらない"));
        Check(
            ("500gga", "500gが"), ("500ggurai", "500gぐらい"), ("500ggoto", "500gごと"), ("4kkara", "4kから"), ("10tto", "10tと"), ("10ttorakku", "10tとらっく"), ("3ddake", "3dだけ"), ("3dde", "3dで"), ("5sshika", "5sしか"),
            ("4Kwo", "4Kを"), ("4kwo", "4kを"), ("4Kwomiru", "4Kをみる"), ("10two", "10tを"), ("4Kya", "4Kや"), ("100mya", "100mや"), ("4Kyori", "4Kより"), ("100myori", "100mより"), ("100myoko", "100mよこ"), ("500gyori", "500gより"), ("5hyatta", "5hやった"), ("3dha", "3dは"));
    }

    /// <summary>リョウさんが 2026-12-27 に決めた、どちらとも読める形 (要件書の「決めてもらうこと」の 3)。</summary>
    [Test]
    public static void Req146_AmbiguousForms() => Check(
        ("5kmo", "5kも"), ("5mmo", "5mも"), ("10msaki", "10mさき"), ("600msagatta", "600mさがった"), ("100msika", "100msいか"), ("100msikanai", "100mしかない"), ("100mshika", "100mしか"),
        ("24ptotta", "24pとった"), ("60ptaiou", "60pたいおう"), ("4kmita", "4kみた"), ("4kmiru", "4kみる"), ("30mmukai", "30mむかい"), ("100maru", "100mある"), ("100maruita", "100mあるいた"),
        ("10minai", "10mいない"), ("500gijou", "500gいじょう"), ("10shinai", "10しない"), ("10sinai", "10sいない"), ("5sika", "5しか"), ("10tatta", "10たった"), ("4kyou", "4きょう"), ("4Kyou", "4Kよう"),
        // 続きを打てば、選び直す
        ("5kmoyogu", "5kmおよぐ"), ("5kmoki", "5kmおき"), ("5mmookii", "5mmおおきい"), ("3maruwotsukete", "3まるをつけて"));

    /// <summary>単位の後ろの英単語は英字のまま、その後ろの助詞は日本語。日本語として読むほうが自然なら日本語。</summary>
    [Test]
    public static void Req146_EnglishAfterUnit()
    {
        Check(
            ("4Kmonitorwo", "4Kmonitorを"), ("4Kmonitorwokau", "4Kmonitorをかう"), ("4Kaudiowo", "4Kaudioを"), ("4Kusbde", "4Kusbで"), ("5Gencoderwo", "5Gencoderを"), ("3Dlogowo", "3Dlogoを"), ("5Goutletde", "5Goutletで"),
            ("4kmovie", "4kmovie"), ("4kmoviewokau", "4kmovieをかう"), ("4kmoviesatsuei", "4kmovieさつえい"), ("4kgame2", "4kgame2"), ("4kbase", "4kbase"), ("4kgopro", "4kgopro"),
            ("3Ddemo", "3Dでも"), ("4kmade", "4kまで"), ("4Kkarate", "4Kからて"), ("5starrebyu-", "5starれびゅー"), ("10smattekara", "10sまってから"));
        // 大文字で始まる英単語・型番・名前・略語は英字のまま
        Check(
            ("1Take", "1Take"), ("1Takeno", "1Takeの"), ("10Stoneno", "10Stoneの"), ("7Eleven", "7Eleven"), ("3Dhome", "3Dhome"), ("5Pinga", "5Pinが"), ("1Shotto", "1Shotと"), ("1Vanwo", "1Vanを"), ("3Gen", "3Gen"),
            ("8Tama", "8Tama"), ("4Chan", "4Chan"), ("2Pac", "2Pac"), ("4KTV", "4KTV"), ("3DCGde", "3DCGで"));
    }

    /// <summary>単位 + 英単語の後ろに長い文が続いても、例外にならず、英単語がかなに倒れない (査読で見つけた)。</summary>
    [Test]
    public static void Req146_LongSentenceAfterEnglish() => Check(
        ("4Kanimewomitainarakonohousoukyokuga", "4Kあにめをみたいならこのほうそうきょくが"), ("3Danimenosaiseiniryouwotsukaunode", "3Dあにめのさいせいにりょうをつかうので"),
        ("4Kgamewomiteiruhitogaooi", "4Kgameをみているひとがおおい"), ("4Kgamegamirenai", "4Kgameがみれない"), ("4Kmodewokiteiru", "4Kmodeをきている"), ("4Kaudiowokikutamenokiki", "4Kaudioをきくためのきき"),
        // 英単語 + 助詞 とも読める日本語の語 (しん|が|た) は、日本語のまま
        ("5Gshingatagaooi", "5Gしんがたがおおい"), ("5Gshingatawokau", "5Gしんがたをかう"), ("3Dshinhatsubaigaooi", "3Dしんはつばいがおおい"), ("4Ktakenokogaooi", "4Kたけのこがおおい"), ("2Ltomeganewomiteiru", "2Lとめがねをみている"));

    /// <summary>min・sec を単位と決めた後に続きを打って、単位でなくなったら戻る (iPhone 13 mini から)。</summary>
    [Test]
    public static void Req146_MiniAfterNumber() => Check(
        ("iPhone13minikara", "iPhone13みにから"), ("iPhone13minikatta", "iPhone13みにかった"), ("iPhone13minijouhou", "iPhone13みにじょうほう"), ("3minikamera", "3みにかめら"), ("5minikakugen", "5みにかくげん"),
        ("5minijou", "5minいじょう"), ("5minikano", "5minいかの"));

    /// <summary>F7・F8 で見せる字は、確定する字と同じ (5kmo は 5kmお と見えて 5kも で確定する)。</summary>
    [Test]
    public static void Req146_KatakanaKey_ShowsWhatIsCommitted()
    {
        foreach (var (typed, shown) in new[] { ("5kmo", "5kモ"), ("4Kgazou", "4Kガゾウ"), ("5kmoyogu", "5kmオヨグ") })
        {
            var text = new CompositionText(CompositionTests.Detector);
            foreach (var c in typed) text.Append(c);
            text.Mode = DisplayMode.Katakana;
            Assert.Equal(shown, text.Display(final: true), typed);
            text.FixTypos(correct: false);
            Assert.Equal(shown, text.Display(final: true), typed);
        }
    }

    /// <summary>カタカナの単位と数えることば + 助詞 は、4k・24p のような決まった数字の後ろでも日本語 (査読で見つけた)。</summary>
    [Test]
    public static void Req146_SpelledUnitsAndCountersWithParticles_Stay()
    {
        CheckUnchanged("カタカナの単位", from number in new[] { "3", "4", "5", "8", "10", "24", "30", "60", "100" } select (number, ""),
            [.. from unit in Words("ぎが めが てら きろ ぺいじ") from tail in Words("いった いける いれた いいよ いくら いきたい いどう いんすとーる いじょう いらない が の で から がほしい") select unit + tail]);
        CheckUnchanged("数えることば + 助詞", from number in new[] { "2", "3", "4", "5", "8", "24", "30", "60", "100", "1080" } select (number, ""),
            [.. from counter in Counters where counter.Length >= 2 from tail in Words("が の は も に で を から まで がすき がない のしけん しか だけ") select counter + tail]);
    }

    /// <summary>数字 + 大文字で始まる名前 + 日本語 (iPhone 16 Pro 買った・5 Page 使う)。名前は英字のまま。助詞だけでなく、動詞・名詞が続いても。</summary>
    [Test]
    public static void Req146_CapitalNamesAfterNumber_StayEnglish()
    {
        var bad = new List<string>();
        var count = 0;
        WithMacSpellChecker(() =>
        {
            foreach (var number in new[] { "2", "3", "5", "7", "9", "13", "16", "iPhone 16" })
            foreach (var name in Words("Pro Pack Runner Page Phase Photo Phone Stage Station Scene Space Game Studio Mini Train Tree Free Frame Grade Green"))
            foreach (var tail in Words("かった つかう ほしい さつえい つくる みる を は の で"))
            {
                count++;
                var typed = number + name + Romaji(tail, Kana);
                if (Commit(typed) is var actual && actual != number + name + tail) bad.Add($"{typed} → {actual}");
            }
        });
        Assert.True(bad.Count == 0, $"{count} のうち {bad.Count} 件: {string.Join("、", bad.Take(20))}");
    }

    [Test]
    public static void Req146_ModelNamesAndUrls()
    {
        Check(
            ("A7Siii", "A7Siii"), ("A17Prode", "A17Proで"), ("RTX4070Tikara", "RTX4070Tikara"), ("ps5wokaitai", "ps5をかいたい"), ("RTX4090gahoshii", "RTX4090がほしい"), ("Chrome131defuguai", "Chrome131でふぐあい"),
            ("2lion", "2lion"), ("3steps", "3steps"), ("2pageswo", "2pagesを"), ("5chde", "5chで"));
        foreach (var typed in new[] { "https://example.jp/4Kmade", "https://example.com/5Gtaiou", "C:/work/5Gkaisen", "/tmp/100mmade" }) Assert.Equal(typed, Commit(typed), typed);
        // Mini・Vita は同梱の一覧に無いので、macOS の答えがあるときだけ助詞と分かれる
        WithMacSpellChecker(() =>
        {
            foreach (var (typed, expected) in new[] { ("iPhone13Minide", "iPhone13Miniで"), ("M4Minito", "M4Miniと"), ("RS3Minitaiou", "RS3Miniたいおう") }) Assert.Equal(expected, Commit(typed), typed);
        });
        // 名前 + 数字の後ろの英単語は、後ろに かな・だし・買った が続いても英字 (要件 147 と重なる形)
        foreach (var (typed, expected) in new[]
        {
            ("iPhone16Prokana", "iPhone16Proかな"), ("iPhone16prokana", "iPhone16proかな"), ("M4Prodatte", "M4Proだって"), ("PS5Prokana", "PS5Proかな"), ("M2Studiokana", "M2Studioかな"), ("S23Penkana", "S23Penかな"),
            ("4Kmodekana", "4Kmodeかな"), ("4Kmodedashi", "4Kmodeだし"), ("4Kkana", "4Kかな"), ("GH5Skara", "GH5Sから"), ("GH5Shatakai", "GH5Sはたかい"), ("GH5Sshika", "GH5Sしか"), ("LTE4Gpurann", "LTE4Gぷらん"), ("R5Careba", "R5Cあれば"), ("demo3Danime", "でも3Dあにめ"), ("demo100mareba", "でも100mあれば"), ("kyouha4Kgamewo", "きょうは4Kgameを"),
        }) Assert.Equal(expected, Commit(typed), typed);
        WithMacSpellChecker(() =>
        {
            foreach (var (typed, expected) in new[] { ("iPhone16Prokatta", "iPhone16Proかった"), ("16Prokatta", "16Proかった"), ("5Scorekudasai", "5Scoreください"), ("3Datekudasai", "3Dateください"), ("5Scoremedayo", "5Scoreめだよ"), ("5Pagemenikaku", "5Pageめにかく"), ("3Stagemekara", "3Stageめから"), ("5Scorekara", "5Scoreから"), ("5Scoremade", "5Scoreまで"), ("4K60Prokuga", "4K60Pろくが"), ("FHD60Prokuga", "FHD60Pろくが"), ("HD60Prokatta", "HD60Proかった"), ("3Dcadde", "3Dcadで"), ("3dcadde", "3dcadで"), ("3Dcaddeseizusuru", "3Dcadでせいずする"), ("3Dcaddatta", "3Dcadだった"), ("3Dbeddono", "3Dべっどの"), ("iPhone16Prokuga", "iPhone16Proくが"), ("5Skinnisuru", "5Skinにする"), ("4Khakirei", "4Kはきれい"), ("2Penkatta", "2Penかった"), ("5Prosatsuei", "5Proさつえい"), ("15prokatta", "15proかった"), ("60Prokuga", "60Pろくが"), ("30prokuga", "30pろくが"), ("iPhone16Minikana", "iPhone16Miniかな") }) Assert.Equal(expected, Commit(typed), typed);
        });
        // カラーコード・タグは単位ではない
        Assert.Equal("#1っふぁ", Commit("#1ffa"));
        Assert.Equal("#4Kmお", Commit("#4Kmo"));
    }

    [Test]
    public static void Req146_AddedUnits() => Check(
        ("100Mbpsha", "100Mbpsは"), ("100mbpsha", "100mbpsは"), ("100Mbpsmade", "100Mbpsまで"), ("1Gbpsijou", "1Gbpsいじょう"), ("500mAno", "500mAの"), ("500mAijou", "500mAいじょう"), ("10kWha", "10kWは"), ("10kWijou", "10kWいじょう"), ("100kVkara", "100kVから"),
        ("60dBijou", "60dBいじょう"), ("1013hPano", "1013hPaの"), ("10MPaijou", "10MPaいじょう"), ("100psino", "100psiの"), ("60psika", "60pしか"), ("5minijou", "5minいじょう"), ("5000mAhijou", "5000mAhいじょう"), ("10kWhijou", "10kWhいじょう"),
        // 小文字の ma は「万」の頭、kw + o は「くぉ」なので、足した単位にしない
        ("500maijou", "500まいじょう"), ("5mannen", "5まんえん"));

    /// <summary>英字と覚えさせた語は、単位の後ろでも英字。</summary>
    [Test]
    public static void Req146_LearnedEnglish_IsKept()
    {
        Assert.Equal("4kみたい", Commit("4kmitai"));
        var memory = new LanguageMemory(null);
        CompositionTests.Detector.Memory = memory;
        try
        {
            foreach (var word in new[] { "demo", "anime", "mitai" }) memory.Remember(word, english: true, explicitChoice: true);
            foreach (var (typed, expected) in new[] { ("3Ddemo", "3Ddemo"), ("4Kdemowo", "4Kdemoを"), ("4Kanime", "4Kanime"), ("4kmitai", "4kmitai"), ("4Kmo", "4Kも") }) Assert.Equal(expected, Commit(typed), typed);
        }
        finally { CompositionTests.Detector.Memory = null; }
    }

    /// <summary>判定の強さが「手動」のとき、小文字の英単語は、今までどおり英字にしない。日本語の区切りは直る。</summary>
    [Test]
    public static void Req146_ManualLevel()
    {
        foreach (var (typed, expected) in new[] { ("4Kmo", "4Kも"), ("4kgazou", "4kがぞう"), ("100mmade", "100mまで"), ("5Gtaiou", "5Gたいおう"), ("500gijou", "500gいじょう"), ("4kmoviewo", "4kもゔぃえを") })
        {
            Assert.Equal(expected, Commit(typed, level: DetectionLevel.Manual), typed);
        }
    }

    /// <summary>続きを打って区切りが戻る形は、はじめから打った形と同じになる。⌫ で消した形は、見えている文字のとおりになる。</summary>
    [Test]
    public static void Req146_Retype_AfterSplit()
    {
        Check(("8kasanatte", "8かさなって"), ("2lionno", "2lionの"), ("8syoku", "8しょく"), ("4kyoku", "4きょく"), ("8kgageta", "8kgあげた"), ("5kga\botoshita", "5kgおとした"), ("5kma\boyogu", "5kmおよぐ"), ("4kgg\ba", "4kが"), ("4Kmp\bo", "4Kも"), ("4Kmo\bmo", "4Kも"), ("65Wh\bha", "65Wは"),
            ("5chh\baku", "5ちゃく"), ("3dchizu", "3dちず"), ("4Kmo3dchizu", "4Kも3dちず"), ("2vchade", "2vcはで"));
        // 4k・8k は「8kが」と見えるので、が が消えて 8k (要件書の「受け入れる変化」)
        Check(("8kga\b", "8k"), ("4Kmo\b", "4K"), ("5kga\b", "5kg"), ("100mijou\b\b\b", "100m"));
    }

    [Test]
    public static void Req146_TypingShowsKana()
    {
        foreach (var (typed, expected) in new[]
        {
            ("4Kmonita-", "4 4K 4Km 4Kも 4Kもn 4Kもに 4Kもにt 4Kもにた 4Kもにたー"),
            ("100mijouno", "1 10 100 100m 100み 100みj 100みじょ 100mいじょう 100mいじょうn 100mいじょうの"),
            ("8syoku", "8 8s 8sy 8しょ 8しょk 8しょく"),
            ("8kasanatte", "8 8k 8か 8かs 8かさ 8かさn 8かさな 8かさなt 8かさなっt 8かさなって"),
            ("5kmoyogu", "5 5k 5km 5kmお 5kmおy 5kmおよ 5kmおよg 5kmおよぐ"),
            ("3byougo", "3 3b 3by 3びょ 3びょう 3びょうg 3びょうご"),
            ("100Vmap", "1 10 100 100V 100Vm 100Vま 100Vmap"),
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
    }

    /// <summary>記号・数字・大文字の語が続くとき。最後の ん・子音が記号の後ろへ回らない (要件 133 と同じ)。</summary>
    [Test]
    public static void Req146_SymbolOrDigitAfterRun_KeepsOrder() => Check(
        ("100mmade.", "100mまで。"), ("4Kmo,5Gmo", "4Kも、5Gも"), ("(4Kgazou)", "(4Kがぞう)"), ("100mhashirimasen.", "100mはしりません。"), ("4Kkara60p", "4Kから60p"), ("100mmade2kai", "100mまで2かい"), ("1080p60fpsde", "1080p60fpsで"), ("1.5kgto100MB", "1.5kgと100MB"),
        ("4KdePC", "4KでPC"), ("65WnoPC", "65WのPC"), ("kyouha4Kmonita-wokau", "きょうは4Kもにたーをかう"), ("5GtaiounoiPhone", "5GたいおうのiPhone"));

    [Test]
    public static void Req146_KanaInput_IsUnchanged()
    {
        // 3 = あ、4 = う、5 = え。続くキーは k = の、g = き、m = も、t = か、o = ら
        foreach (var live in new[] { false, true })
        foreach (var (keys, expected) in new[] { ("4k", "うの"), ("5g", "えき"), ("4mo", "うもら"), ("5gt", "えきか"), ("3kb", "あのこ") })
        {
            var k = new CompositionTests.Keyboard(live: live) { Kana = true };
            k.TypeKanaKeys(keys);
            Assert.Equal(expected, k.Showing, $"{keys} (live={live})");
        }
    }

    /// <summary>単位の区切りの条件を 1 つずつ外したときに、変わる打鍵 (道具で選んだので、ふだん打たない組も入っている)。条件を消すときは、ここが落ちないかを見る。</summary>
    [Test]
    public static void Req146_EachCondition_IsNeeded()
    {
        foreach (var (typed, expected) in new[]
        {
            ("720ptokurabete", "720pとくらべて"), ("2Pinchde", "2Pinchで"), ("800mhasiru", "800mはしる"), ("8kyahatike-", "8kやはちけー"), ("2duturu", "2dうつる"), ("45Lnohukuro", "45Lのふくろ"),
            ("100gooi", "100gおおい"), ("4Kwhat", "4Kwhat"), ("4tchou", "4tちょう"), ("5taitai", "5たいたい"), ("5gyouma", "5ぎょうま"), ("40Anisita", "40Aにした"), ("4Kgurabo", "4Kぐらぼ"),
            ("50mimport", "50mimport"), ("200vinputto", "200vいんぷっと"), ("500gglasseswo", "500gglassesを"), ("24ptosusowake", "24ptおすそわけ"), ("10tni", "10tに"), ("4kka", "4kか"),
            ("2Atte", "2Aって"), ("100Vvrha", "100Vvrは"), ("5myane", "5mやね"), ("2zyanai", "2じゃない"), ("3daisou", "3だいそう"), ("3gbaito", "3gばいと"), ("50mokini", "50mおきに"), ("24hokure", "24hおくれ"),
            ("6Kmakuro", "6Kまくろ"), ("60Wadaputa", "60Wあだぷた"), ("1080Pplandesu", "1080Pplanです"), ("4Tyasusugi", "4Tやすすぎ"), ("3Peatwonerau", "3Peatをねらう"),
            ("4tsyagahairenaimiti", "4tしゃがはいれないみち"), ("2Xno", "2Xの"), ("200mue", "200mうえ"), ("1Two", "1Tを"), ("3cwo", "3cを"), ("10Hop", "10Hop"), ("8xno", "8xの"), ("30Cya", "30Cや"),
            ("10xda", "10xだ"), ("2Line", "2Line"), ("2Date", "2Date"), ("10Tijou", "10Tいじょう"), ("10waro-", "10わろー"), ("4tyori", "4tより"), ("10tscan", "10tscan"), ("3doops", "3doops"),
            ("5sijou", "5sいじょう"), ("60wharu", "60whある"), ("48hhare", "48hはれ"), ("4ttumu", "4tつむ"), ("1080Psika", "1080Pしか"), ("2Msika", "2Mしか"), ("4Ksika", "4Kしか"), ("1Tauto", "1Tauto"),
            ("8kigai", "8kいがい"), ("10twind", "10twind"), ("4kanime", "4kあにめ"), ("720ptodou", "720pとどう"), ("3Atones", "3Atones"), ("200gareba", "200gあれば"), ("60Wtaipu", "60Wたいぷ"),
            ("5.7keizou", "5.7kえいぞう"), ("8kureru", "8くれる"), ("1080ppunch", "1080ppunch"), ("500mmonai", "500mもない"), ("200gizyou", "200gいじょう"), ("300ghetta", "300gへった"),
            ("24haiteru", "24hあいてる"), ("100forowa-", "100ふぉろわー"), ("65Whodono", "65Wほどの"), ("1Theatha", "1Theatは"), ("8kkomede", "8っこめで"), ("12ptonabe", "12ptおなべ"), ("3dlensde", "3dlensで"),
            ("10msiikamo", "10msいいかも"), ("2lexpelwo", "2lexpelを"), ("10ttunerwo", "10ttunerを"), ("8hyatteru", "8hやってる"), ("5cmiseebi", "5cmいせえび"), ("10minokigae", "10minおきがえ"),
            ("30ptohatike-", "30pとはちけー"), ("8Kmoudeteru", "8Kもうでてる"), ("24ptukaisuru", "24ptうかいする"), ("4Kbulbwokau", "4Kbulbをかう"), ("100moverridesde", "100moverridesで"),
            ("60ptimelapsewo", "60ptimelapseを"), ("3dabstractionno", "3dabstractionの"), ("8khamadairanaikana", "8kはまだいらないかな")
        })
        {
            Assert.Equal(expected, Commit(typed), typed);
        }
    }

    // ---- 大きな表: 今も正しい形が、単位の区切りのせいで変わらないこと ----
    // 1 件ずつ入力欄まで打つと時間がかかるので、CompositionText に 1 文字ずつ入れて、確定のときの単位 (英字のまま残す字と、かな) を見る。

    /// <summary>打って確定したときの、単位のかなをつないだもの (英語の区間は見ない)。</summary>
    private static string Units(string typed)
    {
        var text = new CompositionText(CompositionTests.Detector);
        foreach (var c in typed) text.Append(c);
        text.FixTypos(correct: false);
        return text.AllKana(final: true);
    }

    private static readonly Dictionary<string, string> Kana = Table("""
        あ a い i う u え e お o か ka き ki く ku け ke こ ko さ sa し shi す su せ se そ so た ta ち chi つ tsu て te と to な na に ni ぬ nu ね ne の no は ha ひ hi ふ fu へ he ほ ho
        ま ma み mi む mu め me も mo や ya ゆ yu よ yo ら ra り ri る ru れ re ろ ro わ wa を wo が ga ぎ gi ぐ gu げ ge ご go ざ za じ ji ず zu ぜ ze ぞ zo だ da ぢ di づ du で de ど do
        ば ba び bi ぶ bu べ be ぼ bo ぱ pa ぴ pi ぷ pu ぺ pe ぽ po ー - きゃ kya きゅ kyu きょ kyo しゃ sha しゅ shu しょ sho ちゃ cha ちゅ chu ちょ cho にゃ nya にゅ nyu にょ nyo ひゃ hya ひゅ hyu ひょ hyo
        みゃ mya みゅ myu みょ myo りゃ rya りゅ ryu りょ ryo ぎゃ gya ぎゅ gyu ぎょ gyo じゃ ja じゅ ju じょ jo びゃ bya びゅ byu びょ byo ぴゃ pya ぴゅ pyu ぴょ pyo ふぁ fa ふぃ fi ふぇ fe ふぉ fo てぃ thi でぃ dhi うぃ wi うぇ we ゔぁ va ゔぃ vi ゔぇ ve ゔぉ vo くぉ kuxo
        """);

    // し si・ち ti・つ tu・ふ hu・じ zi と打つ人の綴り
    private static readonly Dictionary<string, string> Kunrei = new(Kana.Concat(Table("し si ち ti つ tu ふ hu じ zi しゃ sya しゅ syu しょ syo ちゃ tya ちゅ tyu ちょ tyo じゃ zya じゅ zyu じょ zyo")).GroupBy(p => p.Key).Select(g => g.Last()));

    private static Dictionary<string, string> Table(string text)
    {
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Enumerable.Range(0, parts.Length / 2).ToDictionary(i => parts[2 * i], i => parts[2 * i + 1]);
    }

    /// <summary>かなの、打つ綴り。</summary>
    private static string Romaji(string kana, Dictionary<string, string> table)
    {
        var typed = new StringBuilder();
        for (var i = 0; i < kana.Length;)
        {
            if (kana[i] == 'ん')
            {
                // 後ろが母音・な行・や行か終わりなら nn
                typed.Append(i + 1 == kana.Length || "あいうえおなにぬねのやゆよん".Contains(kana[i + 1]) ? "nn" : "n");
                i++;
                continue;
            }
            if (kana[i] == 'っ')
            {
                var next = Romaji(kana[(i + 1)..], table);
                return typed.Append(next.StartsWith("ch", StringComparison.Ordinal) ? 't' : next[0]).Append(next).ToString();
            }
            var length = i + 1 < kana.Length && table.ContainsKey(kana.Substring(i, 2)) ? 2 : 1;
            typed.Append(table[kana.Substring(i, length)]);
            i += length;
        }
        return typed.ToString();
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>数字 + 単位 + 語 を全部打って、変わったものを集める。allowed は、変わってよい形 (単位 + 語 か、数字 + 単位 + 語)。</summary>
    private static void CheckUnchanged(string name, IEnumerable<(string Number, string Unit)> heads, IReadOnlyList<string> words, HashSet<string>? allowed = null)
    {
        var bad = new List<string>();
        var count = 0;
        foreach (var (number, unit) in heads)
        foreach (var word in words)
        {
            var spellings = new[] { Romaji(word, Kana), Romaji(word, Kunrei) };
            foreach (var spelling in spellings[0] == spellings[1] ? spellings[..1] : spellings)
            {
                count++;
                var typed = number + unit + spelling;
                var expected = number + unit + word;
                if (Units(typed) is var actual && actual != expected && allowed?.Contains(unit + word) != true && allowed?.Contains(number + unit + word) != true) bad.Add($"{typed} → {actual}");
            }
        }
        Assert.True(count > 0 && bad.Count == 0, $"{name}: {count} のうち {bad.Count} 件: {string.Join("、", bad.Take(20))}");
    }

    private static readonly string[] AfterLongUnits = Words("""
        おとした おとす およぐ およいだ およげる いれる いれた あげた あげる あげたい あける あけた あけにくい あるく あるいた おいた おく おきたい おした おりる おわった あった あれば ある あまる いる いれば いくら いれやすい いどう いどうする いじょう いか いない いがい
        うえ うえに うち うちがわ うしろ うすい うすめ うすすぎる うすがた うすで うすぎり うめる うる うった うごく うごいた うかい えらぶ えらんだ えぐる えぐれた えんちょう おおい おおめ おおきい おおきすぎる おもい おもく おもすぎる おき おきに おくれ おくれた おそい おうとう
        おくに おまけ おーばー おもちかえり おなべ おさんぽした おにぎり いた あつすぎる あな あき あたり あと いらない いい よゆう よこ より よりも やく やま やすい ゆずる ゆれた ようい やばい
        """);

    /// <summary>2 文字以上の単位 + 母音・や行で始まる語は、変わらない。1 文字の単位が多い数字 (4・8・24・60) でも。</summary>
    [Test]
    public static void Req146_TwoLetterUnits_KeepWords()
    {
        string[] numbers = ["4", "5", "8", "10", "24", "30", "60", "100", "500"];
        // 要件書の「受け入れる変化」: 後ろがどちらとも読める形
        HashSet<string> allowed = ["4kmいる", "4kmいた", "8kmいる", "8kmいた", "kmうすぎり", "mmうかい", "msいた", "msうえに", "msうすめ", "msうかい", "msあき", "ptおくに", "ptおなべ", "ptおさんぽした", "ptおもちかえり"];
        CheckUnchanged("2 文字以上の単位", from unit in new[] { "km", "kg", "mm", "cm", "ml", "mg", "ms", "GB", "MB", "pt" } from number in numbers select (number, unit), AfterLongUnits, allowed);
    }

    /// <summary>一覧に無い活用 (〜できる・〜たい・〜すぎる …) も、変わらない。</summary>
    [Test]
    public static void Req146_InflectedForms_KeepUnit()
    {
        var words = new List<string>();
        // 五段: 語幹 + (あ段・い段・え段)
        foreach (var verb in Words("およ:が:ぎ:げ ある:か:き:け うご:か:き:け お:か:き:け おと:さ:し:せ お:さ:し:せ うつ:さ:し:せ おく:ら:り:れ あが:ら:り:れ えら:ば:び:べ あそ:ば:び:べ やす:ま:み:め"))
        {
            var p = verb.Split(':');
            words.AddRange([p[0] + p[1] + "ない", p[0] + p[1] + "れる", p[0] + p[2] + "たい", p[0] + p[2] + "やすい", p[0] + p[2] + "にくい", p[0] + p[2] + "すぎる", p[0] + p[2] + "そう", p[0] + p[3] + "る", p[0] + p[3] + "ない", p[0] + p[3] + "ば"]);
        }
        foreach (var stem in Words("いれ あげ あけ うめ おくれ おちつけ うけつけ ゆるめ"))
        {
            words.AddRange([stem + "ない", stem + "たい", stem + "やすい", stem + "にくい", stem + "すぎる", stem + "られる", stem + "れば"]);
        }
        foreach (var stem in Words("おおき うす あつ おも おそ あさ あら ゆる やす うま")) words.AddRange([stem + "すぎる", stem + "すぎた", stem + "ければ", stem + "そう"]);
        CheckUnchanged("一覧に無い活用", [("5", "km"), ("10", "kg"), ("30", "cm"), ("500", "ml"), ("16", "GB")], words);
        CheckUnchanged("一覧に無い活用 (mm)", [("5", "mm")], words.Where(w => !w.StartsWith("おちつ") && !w.StartsWith("おちつけ")).ToList());
    }

    private static readonly string[] Counters = Words("""
        つ こ にん めい かい ばん ど ほん ぼん ぽん まい さつ だい ひき びき ぴき わ とう けん げん そく ちゃく つう てん もん く じ じかん ふん ぷん びょう にち しゅう しゅうかん かげつ がつ ねん せいき さい ちょうめ ばんち ごう しつ せき せん ほ ぽ はく ぱく はつ ぱつ そう つい かいてん
        ばい はい ぱい たく ごうしつ さら ぜん きれ つぶ はこ くみ せっと ぺーじ ぎょう れつ だん しゅるい とおり かこく かしょ きょく さく まく しょう へん かん じょう こう もじ しゅ けた わり ぶ えん どる まん おく ちょう ひゃく ぽいんと しゃ きろ ぐらむ とん りっとる わっと めーとる せんち みり
        しょく ひょう ぱーせんと せい ぐみ ぐち ぐん げつ だて どおり どり ばこ ぶくろ びん ぞく べん たい きゃく びょうかん きょう けい ふくろ たば へや
        がい ば まんにん だーす てき ぱこ ぺん ご ぶんのいち ぶんかつ りん びゃく ぴゃく めが ぎが てら ぼると いんち ぷく ひょうさ ぴょう がっき き ばしら ぞう ますめ ぴん きゅう
        """);

    /// <summary>数えることばと、その続き (3秒後・3個送った・2度来て) は、変わらない。</summary>
    [Test]
    public static void Req146_CountersStay()
    {
        string[] after = ["", .. Words("""
            め ご まえ あと さき かん ぶん いじょう いか いない いこう ずつ ごと だけ しか も は が を に で から まで くらい おくった おくる おいた おく おとした もらった もらう あげた かった かう たべた のんだ きた きて きてくれた いった ください とった とって した する
            みた みて みる よんだ ならべた ある あった いる いらない たりない のこった でた だした うった ひいた はしった まわった まった おわった くれた
            """)];
        string[] numbers = ["2", "3", "5", "7", "10", "24", "100"];
        // 2 つの語をつないだ綴りで数える。変換の途中 (っ・ん) をまたぐ組は、後ろの語の頭だけで決まる
        var i = 0;
        var words = (from counter in Counters from tail in after select counter + tail).Where(w => !w.Contains("んん")).ToList();
        // 数字は、組ごとにずらして 1 つずつ当てる (全部の組 × 全部の数字だと、テストが長くなる)
        var bad = new List<string>();
        foreach (var word in words)
        foreach (var table in new[] { Kana, Kunrei })
        {
            var number = numbers[i++ % numbers.Length];
            var typed = number + Romaji(word, table);
            // 要件書の「受け入れる変化」: 2ほくれた は 2h遅れた とも読める
            if (Units(typed) is var actual && actual != number + word && word != "ほくれた") bad.Add($"{typed} → {actual}");
        }
        Assert.True(words.Count > 8000 && bad.Count == 0, $"{words.Count * 2} のうち {bad.Count} 件: {string.Join("、", bad.Take(20))}");
        // っ の数えることば (1個・8歳・10分・3日目)。1ppiki (1匹) は、ppi が単位の一覧にあるので、前から 1ppiき になる
        CheckUnchanged("っ の数えることば", [("1", ""), ("6", ""), ("8", ""), ("10", "")],
            (from counter in Words("っこ っかい っさい っさつ っしゅう っしゅうねん っしょく っせん っそく っちゃく っとう っぷん っぽん っぱつ っぺーじ っけん っかげつ っかしょ") from tail in new[] { "", "は", "も", "め", "まえ", "いじょう", "ください" } select counter + tail).ToList());
        CheckUnchanged("3 日・3 つ", [("3", "")], Words("っか っかめ っつ っつめ っつの"));
    }

    /// <summary>
    /// 2 文字目が ー のカタカナ語 (3フェーズ・24ホール・3ヴァージョン) は、変わらない。ー を打った所で決めるので、続き (ず・る) を見ても戻らない。
    /// 24h オープン (24ho-punn) は 24ホール と区別できないので、今までどおり 24ほーぷん。
    /// </summary>
    [Test]
    public static void Req146_LoanwordsStay() => CheckUnchanged("数字 + カタカナ語", from number in new[] { "1", "2", "3", "4", "5", "8", "10", "24", "30", "60", "100" } select (number, ""), Words("""
        ふぇーず ふぇーずいこう ふぇーど ふぇーす ふぇーん ふぁーむ ふぁーすと ふぉーむ ふぉーく ふぉーす ふぃーと ふぃーるど ふーど ふーぷ ゔぁーじょん ゔぇーる ゔぃーがん ほーる ほーるめ ほーむらん ほーす へーぜる ひーたー ひーろー はーと はーふ はーどる
        ぼーる ぼーど ぼーなす ぼーと ばー ばーこーど ばーじょん ばーがー びーる びーむ びーず ぶーす ぶーつ べーす べーこん ぺーぱー ぺーじ ぱーつ ぱーてぃー ぱーせんと ぴーす ぷーる ぽーと ぽーず かーど かーぶ かーとん きー くーる くーぽん けーす けーぶる けーき こーす こーど こーなー こーひー
        がーど がーる げーと げーむ ごーる ごーるど ぎーく ぐーぐる さーばー さーびす しーと しーずん しーん すーぷ せーる せーぶ そーす そーと たーん ちーむ ちーず つーる てーぶる てーぷ てーま とーくん とーすと とーん でーた でーと どーる どーむ どーなつ だーす だーつ
        まーく めーかー めーとる めーる もーど もーる みーる むーぶ わーど くぉーたー ちゃーと じゅーす しょーと びゅー みゅーと
        """));

    /// <summary>単位を打っていない、数字 + 日本語は、変わらない。よく使う語の一覧に無い語 (足りない・フォント) も。</summary>
    [Test]
    public static void Req146_PlainNumbersStay() => CheckUnchanged("数字だけの文", from number in new[] { "1", "2", "3", "5", "7", "10", "100" } select (number, ""), Words("""
        たりない たりる たりてる たりた たりません たすと だけだと だけじゃ だけじゃだめ だけでも だけど だけなら だった でした です でもいい とか との とは には にも しかない しかいない まで までに からは からの をたす がすき がいい はいらない はだめ もいらない もいい ぐらい くらいかな
        ちがう ちがい でてくる できた しらない した してみた すき すくない ふえた へった ひく ほしい もらう もっと わる わかる ばかり つかう つけて てきとう ことしも
        ふぉんと ぱすた ぱっく ぴざ ぷらす ぷりん ぽいんと ばーじょん ばっぐ びーる ぶろっく べっど ぼーる でーた どーなつ とまと たおる ちーず ちょこ てすと てれび がむ ぎふと ぐらす ごーる かめら くっきー けーき こーひー さいず さらだ すてーじ そふと はんばーがー ひんと ふぁいる へっど みかん むーびー もにたー
        """));
}
