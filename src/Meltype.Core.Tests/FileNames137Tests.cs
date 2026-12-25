// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;

namespace Meltype.Tests;

/// <summary>
/// 要件 137: ローマ字として読める名前 (memo・note・image) と 1 文字の名前 (b) のファイル名で、. を 。 にしない (めも。txt になっていた)。
/// 日本語の文の終わりの 。 (です。pdfをおくる・すし。pdfをおくる・うーん。pdfが…) は変えない。
/// </summary>
internal static class FileNames137Tests
{
    private static CompositionTests.Keyboard Keyboard(bool codeApp = false, string? before = null, DetectionLevel level = DetectionLevel.Balanced)
    {
        var k = new CompositionTests.Keyboard { CodeApp = codeApp, Level = level };
        k.Host.PrecedingText = before;
        return k;
    }

    private static string Commit(string typed, bool codeApp = false, string? before = null, DetectionLevel level = DetectionLevel.Balanced)
    {
        var k = Keyboard(codeApp, before, level);
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>要件書の「よくあるファイル名 69 個」。</summary>
    private static readonly string[] Names = ("a.txt b.txt c.txt x.txt memo.txt note.txt notes.txt test.txt log.txt in.txt out.txt data.txt list.txt todo.txt kekka.txt shiryou.txt " +
        "a.py b.py main.py test.py app.py run.py setup.py utils.py a.c x.c main.c index.html style.css app.js main.js index.ts a.sh run.sh build.sh test.sh deploy.sh README.md readme.md " +
        "memo.md note.md todo.md data.csv kekka.csv a.csv users.csv a.json data.json config.json package.json a.png image.png photo.jpg movie.mp4 a.zip data.zip error.log err.log " +
        "app.log access.log debug.log server.log config.yml docker-compose.yml .env .zshrc .gitignore Makefile Dockerfile").Split(' ');

    /// <summary>ローマ字として最後まで読める、英単語でない名前: 日本語の名前 (資料.pdf) や文の終わりと綴りで見分けられないので、今のまま。</summary>
    private static readonly string[] JapaneseNames = ["kekka.txt", "shiryou.txt", "kekka.csv"];

    /// <summary>行の頭では今のままの名前: 上の 3 つと、よく使う日本語の読み (いん) と同じ in。</summary>
    private static readonly string[] NotAtWordStart = [.. JapaneseNames, "in.txt"];

    /// <summary>文の終わり (要件書の 68 種のうち、今も `.` が半角になる node (固有名詞の Node) を除く)。</summary>
    private static readonly string[] Endings = ("desu desune desuyo desuka deshita masu masuka mashita masen mashou kudasai shita dekita owatta yonda mita kaita tsukatta kaeta okutta naotta suru miru aru iru naru " +
        "dekiru shiranai nai janai da dayo dane datta ne yo ka kana hai iie sou naruhodo ryoukai shouchi arigatou onegai gomen owari ijou kanryou made kara noni kedo sore kore are dame matte mite kite " +
        "shite kudasaine ii yokatta sugoi hayai").Split(' ');

    /// <summary>拡張子と同じ綴りで始まる文と、ふつうの文頭。</summary>
    private static readonly string[] Heads = ("pdfwookuru csvnisuru mdhaato zipdeokuru jsonwomiru htmlnihenkan txtdehozon pnghaokii logwomiru jpgnisuru pdfnosushi mdnonote csvtomemo tsuika hai mata shikashi " +
        "jaaato korede demo netto").Split(' ');

    [Test]
    public static void Req137_CodeApp_AfterCommand_NamesStayAsTyped()
    {
        foreach (var name in Names.Except(JapaneseNames)) Assert.Equal("cat " + name, Commit("cat " + name, codeApp: true), name);
        foreach (var typed in new[]
        {
            "mv memo.txt note.txt", "cat a.txt >> b.txt", "cat docs/note.md", "cat \"memo.txt\"", "cat memo.txt|wc", "cat my-note.md", "cat memo2.txt", "cat 2026memo.txt",
            "cat encoder.py", "cat package_finder.py", "cat memo.test.ts", "ls >run.log", "make 2>run.log", "make 2>b.txt", "make 2>>b.txt", "cat memo.txt 2>&1", "cat demo.py", "cat site.css", "cat 033-particle-atsu.md", "cat icon-1024.png", "cat memo-1.txt", "cat japanese-mode.txt", "cat basestring.py", "cat installer.py", "cat more.txt", "cat memo.txt.bak",
            // 記号を打った時点で綴りを直さない (encode_main.py・sendanle-types.md になっていた)
            "cat encoder_main.py", "cat encoder/main.py", "cat sendable-types.md", "cat imager.py", "cat webbrowser.py", "cd encoder/", "cat wsgi.py", "cat stdio.h", "cat man-config.html", "cat no-cache.txt", "cat test-kekka.csv", "cat gijiroku-2024.md", "cat make-pkg.sh", "cat untyped-throws.md", "cat shiryou-final.pdf", "cat kaigi-notes.md", "cat memov2.txt", "cat demov2.py", "cat howto.txt", "cat shutil.py", "cat zipfile.py", "cat minidom.py",
        }) Assert.Equal(typed, Commit(typed, codeApp: true), typed);
    }

    [Test]
    public static void Req137_AtWordStart_NamesStayAsTyped()
    {
        foreach (var codeApp in new[] { false, true })
        {
            foreach (var name in Names.Except(NotAtWordStart)) Assert.Equal(name, Commit(name, codeApp), $"{name} (コード系 {codeApp})");
            foreach (var (typed, expected) in new[]
            {
                ("memo.txtwohiraku", "memo.txtをひらく"), ("image.pngdesu", "image.pngです"), ("b.txtwoyomu", "b.txtをよむ"), ("app.jswonaosu", "app.jsをなおす"), ("my-note.md", "my-note.md"), ("image2.png", "image2.png"),
                ("docs/note.md", "docs/note.md"), ("memo.test.ts", "memo.test.ts"), ("note.min.js", "note.min.js"), ("note.com", "note.com"), ("hoge.txtwoyonde", "hoge.txtをよんで"), ("memo.txtmadeyomu", "memo.txtまでよむ"),
                ("(memo.txt)wohiraku", "(memo.txt)をひらく"), ("[memo.txt]wohiraku", "「memo.txt」をひらく"), ("memo.txt,note.txt", "memo.txt,note.txt"),
                ("memo.txttonote.txt", "memo.txtとnote.txt"), ("a.txttob.txtwokurabete", "a.txtとb.txtをくらべて"), ("test.txttotest.csv", "test.txtとtest.csv"),
                // 今も正しい名前 (webpack.common.js) と並ぶ形
                ("webpack.common.js,memo.txt", "webpack.common.js,memo.txt"), ("memo.txt,webpack.common.js", "memo.txt,webpack.common.js"), ("common.py.jinja(memo.txt)", "common.py.jinja(memo.txt)"), ("memo.txt,common.py.jinja", "memo.txt,common.py.jinja"),
                ("test.csvde-tawomiru", "test.csvでーたをみる"), ("test.txttomemo.txt,", "test.txtとmemo.txt、"),
            }) Assert.Equal(expected, Commit(typed, codeApp), $"{typed} (コード系 {codeApp})");
        }
    }

    /// <summary>今も打ったまま残る名前は、途中の拡張子 (.com・.py) で切らない。. の後ろがまるごと英単語 (component・common) の名前や、2 つ目の拡張子が日本語として読める名前 (.jinja) も同じ。</summary>
    [Test]
    public static void Req137_NamesThatAlreadyWork_StayTheSame()
    {
        foreach (var (typed, expected) in new[]
        {
            ("cat webpack.common.js", "cat webpack.common.js"), ("webpack.common.jswonaosu", "webpack.common.jsをなおす"), ("this.component", "this.component"), ("user.communitywohiraku", "user.communityをひらく"),
            ("cat common.py.jinja", "cat common.py.jinja"), ("index.html.mako", "index.html.mako"), ("README.mdwoyomu", "README.mdをよむ"),
            // フォルダーの後ろ (1 文字のフォルダーも)、まるごと英単語が続く形 (py|note を py の手 にしない)
            ("cat docs/common.py.jinja", "cat docs/common.py.jinja"), ("cat templates/index.html.jinja", "cat templates/index.html.jinja"), ("cat b/common.py.jinja", "cat b/common.py.jinja"), ("test.pynote.txt", "test.pynote.txt"),
            // 名前と見る綴りの後ろでも、英単語の頭の拡張子では切らない
            ("cat memo.common.js", "cat めも。common.js"),
        }) Assert.Equal(expected, Commit(typed, codeApp: true), typed);
    }

    /// <summary>
    /// コマンドの後ろでは、. や _ を打った時点の打ち間違いの直しを確定まで待つ。名前と見なかった綴り (一覧に無い拡張子・フォルダー) も、見えていた文字が Enter で消えない。
    /// 打ち間違えた日本語の文は、今までどおり確定で直る。
    /// </summary>
    [Test]
    public static void Req137_CodeApp_AfterCommand_SpellingDoesNotChangeOnlyAtCommit()
    {
        foreach (var typed in new[] { "cat tarfile.vue", "cat tarfile.common.js", "cat tarfile/main", "cd tarfile/", "cat punycode_main", "cat fix_execfile.vue" })
        {
            var k = Keyboard(codeApp: true);
            k.Type(typed);
            Assert.Equal(typed[(typed.IndexOf(' ') + 1)..], k.Showing, typed + " の見え方");
            k.Type("\n");
            Assert.Equal(typed, k.Host.Document, typed);
        }
        foreach (var (typed, expected) in new[]
        {
            ("API tsuikashtia.tsugihakorewo", "API ついかした。つぎはこれを"), ("API tsuikashtia.commitshite", "API ついかした。commitして"), ("API wakstta.logwomite", "API わかった。logをみて"), ("API tsugiwoystte.test", "API つぎをやって。test"),
            ("API keiakha/test", "API けいかは/test"), ("API jikna_memo", "API jikan_memo"), ("API naottayp/dame", "API なおったよ/だめ"), ("API suurka.ok", "API するか。ok"), ("API yondfene/test", "API よんでね/test"),
            ("API ka-dhigna.test", "API かーでぃがん。test"), ("API mitayp-kana", "API みたよーかな"), ("API rebyuuwokseu.commitshite", "API れびゅうをけす。commitして"),
        }) Assert.Equal(expected, Commit(typed, codeApp: true), typed);
    }

    /// <summary>打ち間違いの直しで、名前が 1 字違いの別の名前にならない (imager.py → image.py。見て分からないので)。日本語の打ち間違いは今までどおり直る。</summary>
    [Test]
    public static void Req137_TypoFix_DoesNotMakeAnotherName()
    {
        foreach (var codeApp in new[] { false, true })
        {
            foreach (var (typed, expected) in new[] { ("encoder.py", "encoder.py"), ("encoder.pywonaoshite", "encoder.pyをなおして"), ("imager.py", "いまげr。py"), ("noter.txt", "のてr。txt") })
                Assert.Equal(expected, Commit(typed, codeApp), $"{typed} (コード系 {codeApp})");
            foreach (var (typed, expected) in new[] { ("arigatpu.tsugi", "ありがとう。つぎ"), ("komynuithi-.pdfwomite", "こみゅにてぃー。pdfをみて"), ("onegaishimsu.pdfwookuru", "おねがいします。pdfをおくる") })
                Assert.Equal(expected, Commit(typed, codeApp), $"{typed} (コード系 {codeApp})");
        }
    }

    [Test]
    public static void Req137_RightAfterJapanese_OnlyListedNames()
    {
        foreach (var (typed, expected) in new[]
        {
            ("konoimage.pngwomiru", "このimage.pngをみる"), ("kyounomain.pywonaosu", "きょうのmain.pyをなおす"), ("kyounob.txtwoyomu", "きょうのb.txtをよむ"),
            // memo・note は、まとめ + も・子供 + の手 と綴りで見分けられない
            ("matomemo.pdfdeokurimasu", "まとめも。pdfでおくります"), ("kodomonote.jpgdeokurimasu", "こどものて。jpgでおくります"), ("kaiginomemo.pdfdeokurimasu", "かいぎのめも。pdfでおくります"),
            // 一覧に無い英単語は、日本語の語尾と重なるので今までどおり
            ("kyouhasushi.pdfwookuru", "きょうはすし。pdfをおくる"), ("matomete.pdfnisuru", "まとめて。pdfにする"), ("nigate.pdfdesu", "にがて。pdfです"), ("korewomite.pdfnohou", "これをみて。pdfのほう"),
            ("kakunin.pdfwookuru", "かくにん。pdfをおくる"),
        }) Assert.Equal(expected, Commit(typed), typed);
        Assert.Equal("image.pngをみる", Commit("image.pngwomiru", before: "今日の"), "日本語を確定した直後の image");
        Assert.Equal("2＞きょうはb.txt", Commit("2>kyouhab.txt", codeApp: true), "記号のすぐ後ろが日本語なら、リダイレクト (要件 136) と見ない");
        Assert.Equal("めも。pdfです", Commit("memo.pdfdesu", before: "2回"), "日本語を確定した直後の 目も。");
        Assert.Equal("すし。pdfをおくる", Commit("sushi.pdfwookuru", before: "今日は"), "日本語を確定した直後の すし。");
    }

    /// <summary>文の終わりの 。 は変えない。前に英語とも日本語とも読める語があっても同じ。</summary>
    [Test]
    public static void Req137_SentenceEnds_KeepTheFullStop()
    {
        foreach (var ending in Endings)
            foreach (var head in Heads)
            {
                var first = Commit(ending);
                foreach (var codeApp in new[] { false, true })
                    Assert.True(Commit($"{ending}.{head}", codeApp).StartsWith(first + "。", StringComparison.Ordinal), $"{ending}.{head} (コード系 {codeApp}) → {Commit($"{ending}.{head}", codeApp)}");
            }
        foreach (var (typed, expected) in new[]
        {
            ("memowokaita.pdfwookuru", "めもをかいた。pdfをおくる"), ("5man.pdfwookuru", "5まん。pdfをおくる"), ("memo.PDFwookuru", "めも。PDFをおくる"), ("memo.nettodemita", "めも。ねっとでみた"),
            ("memo.tsuika", "めも。ついか"), ("note.chotto", "のて。ちょっと"), ("shiryou.pdfwookuru", "しりょう。pdfをおくる"),
            // 英単語でもある日本語 (査読で見つけた形)
            ("sushi.pdfwookuru", "すし。pdfをおくる"), ("demo.pdfgahirakanai", "でも。pdfがひらかない"), ("sensei.pdfwookurimasu", "せんせい。pdfをおくります"), ("sensei1.pdfwookuru", "せんせい1.pdfをおくる"),
            // readings.txt に無い日本語
            ("suzuki.pdfwosakusei", "すずき。pdfをさくせい"), ("honda.pdfwoyomu", "ほんだ。pdfをよむ"), ("more.csvwonaosu", "もれ。csvをなおす"), ("hehe.pdfwomite", "へへ。pdfをみて"),
            ("kyouha,sushi.csvnikaite", "きょうは、すし。csvにかいて"), ("anime.nettodeYouTubewomiru", "あにめ。ねっとでYouTubeをみる"),
            // 1 文字の返事・長音・笑いの w
            ("a.pdfwookurimasu", "あ。pdfをおくります"), ("n.pdfwomita", "ん。pdfをみた"), ("u-n.pdfgahirakanai", "うーん。pdfがひらかない"), ("repo-to.pdfwookuru", "れぽーと。pdfをおくる"), ("haiw.pdfwookuru", "はいw。pdfをおくる"),
            // 案b。・チャットの略語
            ("anb.pdfwomite", "あんb。pdfをみて"), ("thx.pdfmimashita", "thx。pdfみました"), ("wkwk.pdfmadakana", "wkwk。pdfまだかな"),
            // 2 つ目の . へつながない
            ("v2.0nishimashita.logwomitekudasai", "v2.0にしました。logをみてください"), ("memo.hai.pdfwookurimasu", "めも。はい。pdfをおくります"), ("a.b.c", "あ。b。c"), ("memo..pdfwookuru", "めも。。pdfをおくる"), ("kotaehab..pdfwomite", "こたえはb。。pdfをみて"),
        }) foreach (var codeApp in new[] { false, true }) Assert.Equal(expected, Commit(typed, codeApp), $"{typed} (コード系 {codeApp})");
    }

    /// <summary>辞書の日本語 (readings.txt。長音の語・英単語でもある語も) を文の終わりに置いても、. は 。 のまま。変わるのは「めも」だけ。</summary>
    [Test]
    public static void Req137_DictionaryWords_AtSentenceEnd_StayJapanese()
    {
        var checkedWords = 0;
        foreach (var (kana, romaji) in Readings().Where((word, index) => index % 6 == 0 || CompositionTests.Detector.IsBundledEnglishWord(word.Romaji)))
        {
            // 今も英字になる語 (opera) と、名前と見ると決めた memo は除く
            if (kana == "めも" || Commit(romaji) != kana) continue;
            // 固有名詞でもある語 (bun・node) の . は、今も半角になる。見るのは、語がかなのまま残ること
            var committed = Commit(romaji + ".pdfwookuru");
            Assert.True(committed == kana + "。pdfをおくる" || committed == kana + ".pdfをおくる", $"{romaji} → {committed}");
            checkedWords++;
        }
        Assert.True(checkedWords > 900, $"調べた語が少ない: {checkedWords}");
    }

    /// <summary>readings.txt の語のうち、清音・濁音・ん・ー だけのもの (綴りは訓令式)。</summary>
    private static IEnumerable<(string Kana, string Romaji)> Readings()
    {
        var table = new Dictionary<char, string> { ['ー'] = "-", ['ん'] = "nn" };
        foreach (var (row, letter) in new[] { ("あいうえお", ""), ("かきくけこ", "k"), ("さしすせそ", "s"), ("たちつてと", "t"), ("なにぬねの", "n"), ("はひふへほ", "h"), ("まみむめも", "m"), ("らりるれろ", "r"), ("がぎぐげご", "g"), ("ばびぶべぼ", "b"), ("ぱぴぷぺぽ", "p") })
            for (var i = 0; i < 5; i++) table[row[i]] = letter + "aiueo"[i];
        foreach (var line in Detection.DictionarySource.ReadEmbedded("readings.txt").Split('\n'))
        {
            var kana = line.Split('\t')[0].Trim();
            if (kana.Length is < 2 or > 6 || kana[0] == '#' || !kana.All(table.ContainsKey)) continue;
            // 語の終わりの ん は n 1 つ
            var romaji = string.Concat(kana.Select(c => table[c]));
            yield return (kana, romaji.EndsWith("nn", StringComparison.Ordinal) ? romaji[..^1] : romaji);
        }
    }

    /// <summary>コマンドの後ろ (英語の語 + 空白) でも、日本語の文は今までどおり。打ち間違いの直しも変わらない。</summary>
    [Test]
    public static void Req137_CodeApp_AfterCommand_JapaneseSentences()
    {
        foreach (var (typed, expected) in new[]
        {
            ("API desu.pdf wo", "API です。pdf を"), ("API dekita.pdf wo", "API できた。pdf を"), ("API kakuninshita.log wo", "API かくにんした。log を"), ("API dekita.pdfwookuru", "API できた。pdfをおくる"), ("API dame.log wo", "API だめ。log を"),
            // 英単語 + 日本語・長音で読める語 (査読で見つけた形)
            ("git commitshita.log wo", "git commitした。log を"), ("npm errorgadeta.log wo", "npm errorがでた。log を"), ("API testha.log wo", "API testは。log を"), ("API errorda.log wo", "API errorだ。log を"), ("API testdame.log wo", "API testだめ。log を"), ("API prwodashita.log wo", "API prをだした。log を"), ("API dbwokoushin.log wo", "API dbをこうしん。log を"), ("API prshita.log wo", "API prした。log を"),
            // 英単語・略語と長音の語 (testデータ・dbサーバー・サーバーerror・エラーscript)
            ("API testde-ta.log wo", "API testでーた。log を"), ("API errormesse-ji.log wo", "API errorめっせーじ。log を"), ("API dbsa-ba-.log wo", "API dbさーばー。log を"), ("API sa-ba-error.log wo", "API さーばーerror.log を"),
            ("API era-script.log wo", "API えらーscript.log を"), ("API sa-ba-db.log wo", "API さーばーdb。log を"),
            // 3 文字の英単語と日本語 (tab確認・確認tab)
            ("cat tabkakunin.txt", "cat tabかくにん。txt"), ("git commit tabshita.log wo", "git commit tabした。log を"), ("cat kakunintab.txt", "cat かくにんtab.txt"), ("API tabwoshimeru.md wo", "API tabをしめる。md を"), ("API testwa-ka-.log wo", "API testわーかー。log を"), ("API tsuitta-test.log wo", "API ついったーtest.log を"), ("cat yu-za-list.csv", "cat ゆーざーlist.csv"),
            // 日本語の名前のファイル (5月のreport.md・資料_v2.pdf・結果2.csv)
            ("cat 5gatsunoreport.md", "cat 5がつのreport.md"), ("cat v2noerror.md", "cat v2のerror.md"), ("cat testnoreport.md", "cat testのreport.md"), ("cat kekka2.csv", "cat けっか2.csv"), ("cat shiryou_v2.pdf", "cat shiryou_v2.pdf"),
            ("cat shiryouv2.pdf", "cat しりょうv2.pdf"), ("cat gijirokur10.md", "cat ぎじろくr10.md"), ("cat kekkarev2.csv", "cat けっかrev2.csv"), ("cat mitsumoriv2.1.pdf", "cat みつもりv2.1.pdf"),
            ("API imabuildshita.log wo", "API いまbuildした。log を"), ("API no-do.log wo", "API のーど。log を"), ("API ma-jishita.log wo", "API まーじした。log を"),
            ("API sa-ba-kakunin.log wo", "API さーばーかくにん。log を"), ("cat era-1.log", "cat えらー1.log"), ("API konoreport.md wo", "API このreport.md を"),
            ("cat onegaishimsu.", "cat おねがいします。"), ("API komynuithi-wotsuika", "API こみゅにてぃーをついか"), ("API jikna_eigyou", "API jikan_eigyou"), ("API jiakn-eigyou", "API じかんーえいぎょう"), ("API oushn.tsugi", "API おうしん。つぎ"), ("API ugokimsaen.", "API うごきません。"), ("README hirakemsaen.naoshitekudasai", "README ひらけません。なおしてください"),
            ("git commit -m \"naoshita.md wo tsuika\"", "git commit -m \"なおした。md をついか”"), ("cat kekka.csv", "cat けっか。csv"), ("cat repo-to.pdf", "cat れぽーと。pdf"),
        }) Assert.Equal(expected, Commit(typed, codeApp: true), typed);
    }

    /// <summary>同梱の一覧に、macOS のスペルチェッカーが英単語と答える 3 文字までの語 (mtg・ver・doc) を足したもの。</summary>
    private sealed class MacAbbreviationsChecker : Detection.IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string lower) => lower is "mtg" or "ver" or "doc" or "til" || Detection.BuiltInWordChecker.Shared.IsWord(lower);
    }

    /// <summary>実機では mtg・ver・doc の前後で区切りが変わる (英語の区間になる)。それでも文や日本語の名前 (mtgした。log を・資料ver2.pdf) は変えない。shutil.py は名前。</summary>
    [Test]
    public static void Req137_AbbreviationsOnlyTheMacSpellCheckerKnows()
    {
        var detector = CompositionTests.Detector;
        var previous = detector.SpellChecker;
        detector.SpellChecker = new MacAbbreviationsChecker();
        try
        {
            foreach (var (typed, expected) in new[] { ("API mtgshita.log wo", "API mtgした。log を"), ("API mtgnokakunin.md wo", "API mtgのかくにん。md を"), ("cat shiryouver2.pdf", "cat しりょうver2.pdf"), ("API docshiryou.md wo", "API docしりょう。md を"), ("cat shiryoudoc.pdf", "cat しりょうdoc.pdf"), ("cat shutil.py", "cat shutil.py") })
                Assert.Equal(expected, Commit(typed, codeApp: true), typed);
        }
        finally { detector.SpellChecker = previous; }
    }

    /// <summary>要件書の「受け入れる変化」: 「メモ。」の後ろ (損 1)、コマンドの後ろの英単語でもある日本語 1 語 + 空白 (損 2)、名前の後ろの文との切れ目 (良くなる)。</summary>
    [Test]
    public static void Req137_AcceptedChanges()
    {
        Assert.Equal("memo.pdfをおくる", Commit("memo.pdfwookuru"), "損 1");
        Assert.Equal("API sushi.log を", Commit("API sushi.log wo", codeApp: true), "損 2");
        Assert.Equal("test.pyをじっこうして。logをみせて", Commit("test.pywojikkoushite.logwomisete", codeApp: true), "名前 + 文 + . + 次の文");
        Assert.Equal("report.pdfをさーばーにおくる", Commit("report.pdfwosa-ba-niokuru"), "名前 + 長音のある文");
    }

    /// <summary>拡張子まで打ったら、続きを打っても名前がかなに戻らない。</summary>
    [Test]
    public static void Req137_WhileTyping_NameDoesNotFlicker()
    {
        foreach (var (typed, name) in new[] { ("memo.txtwohiraku", "memo.txt"), ("note.mdhaato", "note.md"), ("b.csvnisuru", "b.csv"), ("memo.txttonote.txt", "memo.txt"), ("image.pngtonote.txt", "image.png"), ("run.pywonaoshite", "run.py"), ("report.pdfwosa-ba-niokuru", "report.pdf") })
        {
            var k = Keyboard();
            for (var i = 0; i < typed.Length; i++)
            {
                k.Type(typed[i].ToString());
                if (i + 1 >= name.Length) Assert.True(k.Showing!.StartsWith(name, StringComparison.Ordinal), $"{typed[..(i + 1)]} の見え方: {k.Showing}");
                // 長音のある文 (wo|sa-ba-ni) は、打ちかけの子音 (wo|sa-b) のときも、助詞の後ろが英字に戻らない
                if (typed.Contains('-') && i + 1 >= name.Length + "wosa".Length) Assert.True(k.Showing!.StartsWith(name + "を", StringComparison.Ordinal), $"{typed[..(i + 1)]} の見え方: {k.Showing}");
            }
            var shown = k.Showing;
            k.Type("\n");
            Assert.Equal(shown, k.Host.Document, typed + " の見え方と確定");
        }
    }

    [Test]
    public static void Req137_FunctionKeysAndBackspace()
    {
        foreach (var (key, expected) in new[] { (0x75, "めも。pdfをおくる"), (0x79, "memo.pdfwookuru") })
        {
            var k = Keyboard();
            k.Type("memo.pdfwookuru");
            k.Press(key);
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, $"F{key - 0x6F}");
        }
        var back = Keyboard();
        back.Type("memo.txt\b");
        Assert.Equal("めも。tx", back.Showing, "拡張子を消すと、かなに戻る");
        back.Type("t\n");
        Assert.Equal("memo.txt", back.Host.Document);
    }

    /// <summary>Space は、名前で終わっていれば空白つきの確定、日本語が続いていれば変換 (test.txt と同じ)。</summary>
    [Test]
    public static void Req137_Space_SameAsEnglishNames()
    {
        foreach (var tail in new[] { "", "wohiraku" })
        {
            var (memo, test) = (Keyboard(), Keyboard());
            memo.Type("memo.txt" + tail + " ");
            test.Type("test.txt" + tail + " ");
            Assert.Equal(test.Host.Document.Replace("test", "memo"), memo.Host.Document, tail);
            Assert.Equal(test.Showing?.Replace("test", "memo"), memo.Showing, tail);
        }
    }

    [Test]
    public static void Req137_ManualKanaInputAndCustomTable_StayAsBefore()
    {
        Assert.Equal("めも。txt", Commit("memo.txt", level: DetectionLevel.Manual), "手動");
        Assert.Equal("えんこで。py", Commit("encoder.py", level: DetectionLevel.Manual), "手動: 打ち間違いの直しも今までどおり");
        foreach (var (typed, before) in new[] { ("memo.txt", null), ("msg.txt", "cat ") })
        {
            // 手動の「Tab で英字に」の提案は、標準の判定と同じ
            var k = Keyboard(codeApp: before is not null, before, DetectionLevel.Manual);
            k.Type(typed);
            Assert.True(k.Host.View!.Hint.Contains($"Tab → {typed} "), $"手動の提案: {k.Host.View.Hint}");
            k.Press(0x09);
            k.Type("\n");
            Assert.Equal(typed, k.Host.Document, $"手動 + Tab: {typed}");
        }
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = Detection.RomajiTable.Parse(".\tる\n");
        romaji.CustomTable = () => table;
        try
        {
            Assert.Equal("めもるtxt", Commit("memo.txt"), "カスタムローマ字表の . → る");
            Assert.Equal("encode.py", Commit("encoder.py"), "カスタムローマ字表の . → る: 打ち間違いの直しも今までどおり");
        }
        finally { romaji.CustomTable = previous; }
        // . を 。 のまま書いた表は、割り当てを替えていないのと同じ
        var standard = Detection.RomajiTable.Parse(".\t。\n");
        romaji.CustomTable = () => standard;
        try { Assert.Equal("memo.txt", Commit("memo.txt"), "カスタムローマ字表の . → 。"); }
        finally { romaji.CustomTable = previous; }
    }

    /// <summary>設定「Tab で変換」が ON のとき、名前の後ろの日本語は今までどおり Tab で変換が始まる (test.txt と同じ)。</summary>
    [Test]
    public static void Req137_TabConversion_StillConvertsJapaneseAfterNames()
    {
        foreach (var (typed, shown) in new[] { ("test.txtwohiraku", "test.txtをひらく"), ("memo.txtwohiraku", "memo.txtをひらく"), ("konoimage.pngwomiru", "このimage.pngをみる") })
        {
            var k = Keyboard();
            k.TabConversion = true;
            k.Type(typed);
            k.Press(0x09);
            Assert.Equal("", k.Host.Document, typed + ": Tab で確定しない");
            Assert.Equal(shown, k.Showing, typed + ": 変換が始まる");
        }
    }

    /// <summary>名前の後ろが打ちかけでも (jsonl の l・xlsm の m・助詞の w)、Enter で見えていたとおりに確定する。</summary>
    [Test]
    public static void Req137_ShownIsWhatIsCommitted()
    {
        foreach (var name in new[] { "memo", "note", "app", "b", "main", "my-note" })
            foreach (var rest in new[] { "txt", "jsonl", "jsonlwohiraku", "xlsm", "mdx", "mdxwoyomu", "kts", "mts", "txtw", "txtww", "txtwoh", "txtn", "csvk", "hd", "pdfwww", "tar.gz", "md,b.txt" })
            {
                var k = Keyboard();
                k.Type($"{name}.{rest}");
                var shown = k.Showing!;
                Assert.True(shown.StartsWith(name + ".", StringComparison.Ordinal), $"{name}.{rest} の見え方: {shown}");
                k.Type("\n");
                Assert.Equal(shown, k.Host.Document, $"{name}.{rest} の見え方と確定");
            }
        // 拡張子の最後の字が っ になる形 (ねっと) は、打っている途中も名前と見ない
        var sokuon = Keyboard();
        sokuon.Type("memo.nett");
        Assert.Equal("めも。ねっt", sokuon.Showing, "memo.nett の見え方");
    }

    /// <summary>かなと覚えた語 (F6 で直して確定した home = 褒め) は、名前と見ない。</summary>
    [Test]
    public static void Req137_WordsLearnedAsKana_AreNotNames()
    {
        var detector = CompositionTests.Detector;
        var previous = detector.Memory;
        try
        {
            foreach (var (word, kana) in new[] { ("home", "ほめ。"), ("memo", "めも。"), ("app", "あっp。"), ("image", "いまげ。") })
            {
                detector.Memory = new LanguageMemory(null);
                Assert.Equal($"{word}.pdfをおくる", Commit(word + ".pdfwookuru"), "覚える前");
                detector.Memory.Remember(word, english: false, explicitChoice: true);
                Assert.Equal($"{kana}pdfをおくる", Commit(word + ".pdfwookuru"), "かなと覚えた後");
            }
            Assert.Equal("このいまげ。pngをみる", Commit("konoimage.pngwomiru"), "日本語のすぐ後ろでも");
        }
        finally { detector.Memory = previous; }
    }

    /// <summary>名前・拡張子・助詞・記号を混ぜた打鍵で、例外が出ずに確定する。</summary>
    [Test]
    public static void Req137_RandomKeys_DoNotThrow()
    {
        var random = new Random(137);
        string[] pieces = ["memo", "note", "b", "a", "n", "kekka", "app", "test", "desu", "kyou", "ha", "no", "wo", "to", ".", ".", ".", "txt", "md", "py", "ts", "c", "h", "csv", "7z", "mp4", "tar.gz", "-", "_", "/", "1", "20", "A",
            "README", "TXT", ",", "!", "[", "]", "(", ")", "\"", " ", "x", "q", "tt", "nn", "com", ">", "|", "\\", "@", ":", "w"];
        for (var i = 0; i < 3000; i++)
        {
            var typed = string.Concat(Enumerable.Range(0, random.Next(2, 9)).Select(_ => pieces[random.Next(pieces.Length)]));
            var k = Keyboard(codeApp: i % 2 == 0);
            try
            {
                foreach (var c in typed)
                {
                    k.Type(c.ToString());
                    if (random.Next(12) == 0) k.Type("\b");
                }
                k.Type("\n");
            }
            catch (Exception e) { throw new InvalidOperationException($"{typed} で例外: {e.Message}", e); }
        }
    }
}
