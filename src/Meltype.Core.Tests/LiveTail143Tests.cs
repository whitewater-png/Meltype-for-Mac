// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 143: 日本語を打ち終わった直後 (Space・Enter の前) の表示が、固有名詞の打ちかけとみなされて英字まじりになる (こんdoha・あnata・こーdoha) のを直す。
/// 見え方だけでなく、BackSpace で消える単位 (1 音でなく 1 文字) と 1 音確定も、見えている英字に引きずられていた。
/// </summary>
internal static class LiveTail143Tests
{
    /// <summary>かなのすぐ後ろの、固有名詞の頭と同じ綴り。(打鍵, 読み, 頭が同じ名前)</summary>
    private static readonly (string Typed, string Kana, string Name)[] Words =
    [
        ("konndoha", "こんどは", "Doha"), ("ko-doha", "こーどは", "Doha"), ("anata", "あなた", "Natalie"), ("tsumari", "つまり", "MariaDB"), ("amari", "あまり", "MariaDB"),
        ("asagohann", "あさごはん", "Hannah"), ("naosara", "なおさら", "Sarah"), ("karadani", "からだに", "Daniel"), ("aidano", "あいだの", "Danone"), ("sonomamani", "そのままに", "Manila"),
        ("asobide", "あそびで", "Biden"), ("nihondeno", "にほんでの", "Deno"), ("imamadeno", "いままでの", "Deno"), ("yagate", "やがて", "Gates"), ("maindo", "まいんど", "India"),
        ("zisinga", "じしんが", "Singapore"), ("tomodatida", "ともだちだ", "Tidal"), ("sizende", "しぜんで", "Zendesk"), ("jimanha", "じまんは", "Manhattan"), ("oshare", "おしゃれ", "SharePoint"), ("ki-singa", "きーしんが", "Singapore"),
        ("gohann", "ごはん", "Hannah"), ("iiyann", "いいやん", "Yann"), ("wasurena", "わすれな", "Renault"), ("kyouha,taiwa", "きょうは、たいわ", "Taiwan"),
    ];

    private static CompositionTests.Keyboard Typed(string typed, string? before = null, Action<CompositionTests.Keyboard>? setup = null)
    {
        var k = new CompositionTests.Keyboard();
        k.Host.PrecedingText = before;
        setup?.Invoke(k);
        k.Type(typed);
        return k;
    }

    /// <summary>打ち終わりの表示が、Enter で確定する文字と同じ。</summary>
    [Test]
    public static void Req143_AfterKana_ShowsWhatEnterCommits()
    {
        foreach (var (typed, kana, name) in Words)
        {
            var k = Typed(typed);
            Assert.Equal(kana, k.Showing, $"{typed} ({name} の頭と同じ綴り)");
            k.Type("\n");
            Assert.Equal(kana, k.Host.Document, typed + " + Enter");
        }
    }

    /// <summary>BackSpace 1 回で、かな 1 音が消える (英字 1 文字だけ消えて、こんdohが で確定していた)。</summary>
    [Test]
    public static void Req143_BackSpace_RemovesOneSound()
    {
        foreach (var (typed, expected) in new[] { ("konndoha\bga", "こんどが"), ("anata\bta", "あなた"), ("ko-doha\bwo", "こーどを"), ("nihondeno\bha", "にほんでは"), ("sonomamani\bno", "そのままの"), ("karadani\bga", "からだが") })
        {
            Assert.Equal(expected, Typed(typed + "\n").Host.Document, typed.Replace("\b", "⌫"));
        }
    }

    /// <summary>ATOK 風の 1 音確定 (Shift+↓) は、見えている英字を固定する。英字が見えていなければ、日本語で確定する。</summary>
    [Test]
    public static void Req143_OneSoundCommit_DoesNotFreezeEnglish()
    {
        foreach (var (typed, expected) in new[] { ("konndoha", "こんどは"), ("anata", "あなた"), ("nihondeno", "にほんでの") })
        {
            var k = Typed(typed, setup: x => x.TokMode = true);
            k.Host.PhysicalShift = true;
            k.Press(VirtualKeys.Down);
            k.Host.PhysicalShift = false;
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    [Test]
    public static void Req143_Predictions_StayWhileTheWordIsJapanese()
    {
        var k = new CompositionTests.Keyboard(predictions: reading => [reading + "の続き"]);
        k.Type("anata");
        Assert.Equal("あなたの続き", string.Join("|", k.Host.View?.Predictions ?? []));
    }

    /// <summary>語の途中の n は、ん になるか まだ分からなくても、日本語として見せる (電車n の shan を Shanghai にしない)。</summary>
    [Test]
    public static void Req143_AfterKana_PendingN()
    {
        foreach (var (typed, showing) in new[] { ("denshan", "でんしゃn"), ("ohan", "おはn"), ("kaishan", "かいしゃn"), ("sizendeno", "しぜんでの") }) Assert.Equal(showing, Typed(typed).Showing, typed);
    }

    /// <summary>日本語 (全角の記号も) を確定した、すぐ後ろに打つ語。同じ入力の中の数字・記号 (開きの記号のほか) の後ろも、日本語の側に数える。</summary>
    [Test]
    public static void Req143_AfterCommittedJapanese()
    {
        foreach (var (before, typed, kana) in new (string?, string, string)[] { ("今日は", "sara", "さら"), ("そうです。", "fuji", "ふじ"), ("今日は、", "taiwa", "たいわ"), ("コー", "doha", "どは"), ("・", "noti", "のち"), (null, "10noti", "10のち"), (null, "#noti", "#のち") })
        {
            Assert.Equal(kana, Typed(typed, before).Showing, $"[{before}] {typed}");
        }
    }

    /// <summary>守り: 名前の打ちかけは、日本語のすぐ後ろでも、日本語として読み切れなければ今までどおり 4 文字目から英字。BackSpace で消して打ち直しても、名前のまま。</summary>
    [Test]
    public static void Req143_Names_AreStillEnglish()
    {
        foreach (var (typed, showing) in new[]
        {
            ("kyouhaamaz", "きょうはamaz"), ("kyouhaamazo", "きょうはamazo"), ("kyouhayout", "きょうはyout"), ("kyouhayoutu", "きょうはyoutu"), ("kyouhagoog", "きょうはgoog"), ("kyouhaadob", "きょうはadob"),
            ("kyouhanotio", "きょうはnotio"), ("kyouhaindones", "きょうはindones"), ("4kgoog", "4kgoog"), ("GitHubmari", "GitHubmari"), ("docs/noti", "docs/noti"),
        })
        {
            Assert.Equal(showing, Typed(typed).Showing, typed);
        }
        foreach (var (typed, expected) in new[]
        {
            ("kyouhaamazonde", "きょうはamazonで"), ("kyouhanotionwo", "きょうはnotionを"), ("kyouhayoutu\bube", "きょうはyoutube"), ("kyouhaamazo\bon", "きょうはamazon"),
        })
        {
            Assert.Equal(expected, Typed(typed + "\n").Host.Document, typed.Replace("\b", "⌫"));
        }
    }

    /// <summary>守り: 語の頭 (前に何も無い所・空白・改行・開きの記号の後ろ) と、半角の数字・記号を確定した後ろは、今までどおり 4 文字目から英字。</summary>
    [Test]
    public static void Req143_WordStart_IsUnchanged()
    {
        foreach (var (before, typed, showing) in new[]
        {
            (null, "sara", "sara"), (null, "amazo", "amazo"), (null, "doha", "doha"), ("今日は ", "noti", "noti"), ("今日は\n", "noti", "noti"), ("「", "taiwa", "taiwa"), ("今日は10", "noti", "noti"), ("#", "noti", "noti"), ("I like ", "sara", "sara"),
            (null, "[sara", "「sara"), (null, "naosara[sara", "なおさら「sara"),
        })
        {
            Assert.Equal(showing, Typed(typed, before).Showing, $"[{before}] {typed}");
        }
    }

    /// <summary>受け入れる変化: 日本語としても読める 4 文字目では、名前でもかなで見え、BackSpace で 1 音消える (いまも 3 文字目までは同じ)。</summary>
    [Test]
    public static void Req143_Accepted_NameReadableAsJapanese()
    {
        Assert.Equal("きょうはのち", Typed("kyouhanoti").Showing, "notion の 4 文字目");
        Assert.Equal("きょうはの", Typed("kyouhanoti\b").Showing, "1 音 (ち) が消える");
        foreach (var (name, kana) in new[] { ("nike", "にけ"), ("jira", "じら"), ("ikea", "いけあ") }) Assert.Equal("きょうは" + kana, Typed("kyouha" + name).Showing, name + ": Enter で確定するとおり、かなで見える");
    }

    /// <summary>
    /// 一緒に変わる動き: 見えている文字を基準に働くキーも、ふつうの日本語の語 (nihon) と同じになる。英字に見えていたときは、
    /// Tab と矢印は確定してアプリに渡り (予測が出ず、変換も始まらない)、設定「Esc で一段ずつ戻す」の Esc は入力ごと消していた。
    /// </summary>
    [Test]
    public static void Req143_KeysActOnWhatIsShown()
    {
        static CompositionTests.Keyboard Press(string typed, string? before, int key, Action<CompositionTests.Keyboard>? setup = null)
        {
            var k = new CompositionTests.Keyboard(predictions: reading => [reading + "の続き"]);
            k.Host.PrecedingText = before;
            setup?.Invoke(k);
            k.Type(typed);
            k.Press(key);
            Assert.Equal("", k.Host.Document, $"[{before}] {typed} + {key:X2} は、確定しない");
            return k;
        }
        foreach (var (word, before) in new[] { ("nihon", null), ("anata", null), ("konndoha", null), ("nihon", "今日は"), ("fuji", "今日は") })
        {
            Assert.Equal(0, Press(word, before, VirtualKeys.Tab).Host.View!.SelectedPrediction, word + " + Tab で、予測を選ぶ");
            Assert.Equal(0, Press(word, before, VirtualKeys.Down, k => k.DownSelectsPrediction = true).Host.View!.SelectedPrediction, word + " + ↓ で、予測を選ぶ (設定「↓ で予測候補を選ぶ」)");
            Assert.Equal(word, Press(word, before, VirtualKeys.Escape, k => k.EscStepsBack = true).Showing, word + " + Esc で、打ったローマ字に戻る");
            foreach (var arrow in new[] { VirtualKeys.Left, VirtualKeys.Right, VirtualKeys.Up, VirtualKeys.Down })
            {
                Assert.True(Press(word, before, arrow).Host.View!.Converting, $"{word} + 矢印 {arrow:X2} で、変換を始める");
            }
        }
        // 判定の強さ「手動」で、英字に直す提案 (Tab → doha) は、日本語としても読める綴りでは出さない (選んでも、Enter で日本語に戻っていた)
        foreach (var (typed, offer) in new[] { ("ko-doha", null), ("kyouhajira", null), ("kyouhanoti", null), ("kyouhanotio", "notio"), ("kyouhanotion", "notion") })
        {
            var hint = Typed(typed, setup: k => k.Level = Meltype.Config.DetectionLevel.Manual).Host.View!.Hint;
            Assert.True(offer is null ? !hint.Contains("英字に)") : hint.Contains($"Tab → {offer} (英字に)"), $"{typed} の「手動」の提案: {hint}");
        }
    }

    /// <summary>英単語のすぐ後ろ (空白なし) の での は、Deno ではない。Enter でも Space でも英字のまま確定していた。</summary>
    [Test]
    public static void Req143_DenoAfterEnglishWord_IsParticles()
    {
        foreach (var (typed, before, expected) in new[]
        {
            ("Zoomdeno", null, "Zoomでの"), ("iphonedeno", null, "iphoneでの"), ("PDFdeno", null, "PDFでの"), ("readme.mddeno", null, "readme.mdでの"), ("win11deno", null, "win11での"),
            ("deno", "Zoom", "での"),
        })
        {
            var k = Typed(typed, before);
            Assert.Equal(expected, k.Showing, $"[{before}] {typed}");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, $"[{before}] {typed} + Enter");
            var space = Typed(typed + " ", before);
            Assert.True(space.Host.Document.Length == 0 && space.Host.View is { Converting: true }, $"[{before}] {typed} + Space は、確定せずに変換を始める: 「{space.Host.Document}」");
        }
        // 守り: 空白の後ろ・語だけ・名前の続きと、数字・記号を確定した、すぐ後ろ
        foreach (var (typed, before, expected) in new[]
        {
            ("deno", null, "deno"), ("deno", "I use ", "deno"), ("deno", "npx ", "deno"), ("deno.json", null, "deno.json"), ("GitHub/deno", null, "GitHub/deno"), ("npm:deno", null, "npm:deno"), ("Zoomdenokaigi", null, "Zoomでのかいぎ"),
            ("deno", "10", "deno"), ("deno", "win11", "deno"), ("deno", "#", "deno"), ("deno", "npm:", "deno"), ("deno", "GitHub/", "deno"), ("deno run", "https://", "deno run"),
        })
        {
            Assert.Equal(expected, Typed(typed + "\n", before).Host.Document, $"[{before}] {typed}");
        }
        // 守り: ターミナルは Enter を IME に渡さないので、前の行の語 (ls) が、すぐ前にあるように見える
        Assert.Equal("deno", Typed("deno\n", "ls", k => k.CodeApp = true).Host.Document, "ターミナルの行の頭");
        // 判定の強さ「手動」で、英字に直す提案 (Tab → deno) も出さない
        foreach (var (before, offered) in new[] { ("Zoom", false), ("npm:", true) })
        {
            Assert.Equal(offered, Typed("deno", before, k => k.Level = Meltype.Config.DetectionLevel.Manual).Host.View!.Hint.Contains("Tab → deno"), $"[{before}] 手動の提案");
        }
    }

    /// <summary>守り: かな入力 (JIS) は変えない。</summary>
    [Test]
    public static void Req143_KanaInput_IsUnchanged()
    {
        var k = new CompositionTests.Keyboard { Kana = true };
        k.Host.PrecedingText = "Zoom";
        k.TypeKanaKeys("deno");
        Assert.Equal("deno", k.Showing);
    }

    /// <summary>守り: 英字と覚えさせた語は、そのまま。deno で始まる別の語 (denon) を覚えた人も変えない。</summary>
    [Test]
    public static void Req143_LearnedEnglish_IsKept()
    {
        foreach (var (learned, typed, before, expected) in new (string, string, string?, string)[]
        {
            ("deno", "Zoomdeno", null, "Zoomdeno"), ("deno", "deno", "Zoom", "deno"),
            ("denon", "Zoomdenon", null, "Zoomdenon"), ("denon", "denon", "Zoom", "denon"), ("denon", "kyouhadenon", null, "きょうはdenon"),
        })
        {
            var memory = new LanguageMemory(null);
            for (var i = 0; i < 3; i++) memory.Remember(learned, true);
            CompositionTests.Detector.Memory = memory;
            try
            {
                var k = Typed(typed, before);
                Assert.Equal(expected, k.Showing, $"[{before}] {typed}");
                k.Type("\n");
                Assert.Equal(expected, k.Host.Document, $"[{before}] {typed} + Enter");
            }
            finally { CompositionTests.Detector.Memory = null; }
        }
    }

    /// <summary>よく使う読み (readings.txt) + 助詞を「きょうは」の後ろに打って、見えている英字が、Enter で確定する英字より多くないか。</summary>
    [Test]
    public static void Req143_CommonWords_ShowNoStrayEnglish()
    {
        static int English(IEnumerable<CompositionSegment> segments) => segments.Where(s => s.IsEnglish).Sum(s => s.Raw.Length);
        var readings = Detection.DictionarySource.ReadEmbedded("readings.txt").Split('\n').Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')[0].Trim()).ToList();
        var stray = new List<string>();
        var checkedWords = 0;
        for (var i = 0; i < readings.Count; i += 7)
        {
            if (Romaji(readings[i]) is not { } letters) continue;
            checkedWords++;
            foreach (var ending in new[] { "", "ha", "ni", "no", "de", "deno", "ya", "ne", "na" })
            {
                var text = new CompositionText(CompositionTests.Detector);
                foreach (var c in "kyouha" + letters + ending) text.Append(c);
                if (English(text.Segments(final: false)) > English(text.Segments(final: true))) stray.Add(text.Display(final: false));
            }
        }
        Assert.True(checkedWords > 2500, $"調べた語が少ない: {checkedWords}");
        Assert.Equal("", string.Join(",", stray.Take(20)), $"{stray.Count} 件");
    }

    /// <summary>読みを打つ綴り (ヘボン式。ん は nn) にする。表に無いかな (ふぁ・てぃ など) と、語末の っ があれば null。</summary>
    private static string? Romaji(string kana)
    {
        var builder = new System.Text.StringBuilder();
        for (var i = 0; i < kana.Length;)
        {
            if (kana[i] == 'っ')
            {
                if (Romaji(kana[(i + 1)..]) is not { Length: > 0 } rest || "aiueon-".Contains(rest[0])) return null;
                return builder.Append(rest.StartsWith("ch", StringComparison.Ordinal) ? 't' : rest[0]).Append(rest).ToString();
            }
            var length = i + 1 < kana.Length && Spellings.ContainsKey(kana.Substring(i, 2)) ? 2 : 1;
            if (!Spellings.TryGetValue(kana.Substring(i, length), out var letters)) return null;
            builder.Append(letters);
            i += length;
        }
        return builder.ToString();
    }

    private static readonly Dictionary<string, string> Spellings = BuildSpellings();

    private static Dictionary<string, string> BuildSpellings()
    {
        var spellings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (row, letters) in new[]
        {
            ("あいうえお", "a i u e o"), ("かきくけこ", "ka ki ku ke ko"), ("さしすせそ", "sa shi su se so"), ("たちつてと", "ta chi tsu te to"), ("なにぬねの", "na ni nu ne no"),
            ("はひふへほ", "ha hi fu he ho"), ("まみむめも", "ma mi mu me mo"), ("やゆよ", "ya yu yo"), ("らりるれろ", "ra ri ru re ro"), ("わをんー", "wa wo nn -"),
            ("がぎぐげご", "ga gi gu ge go"), ("ざじずぜぞ", "za ji zu ze zo"), ("だぢづでど", "da di du de do"), ("ばびぶべぼ", "ba bi bu be bo"), ("ぱぴぷぺぽ", "pa pi pu pe po"),
        })
        {
            foreach (var (kana, spelling) in row.Zip(letters.Split(' '))) spellings[kana.ToString()] = spelling;
        }
        foreach (var (head, letters) in new[] { ('き', "ky"), ('し', "sh"), ('ち', "ch"), ('に', "ny"), ('ひ', "hy"), ('み', "my"), ('り', "ry"), ('ぎ', "gy"), ('じ', "j"), ('び', "by"), ('ぴ', "py") })
        {
            foreach (var (small, vowel) in "ゃゅょ".Zip("auo")) spellings[$"{head}{small}"] = letters + vowel;
        }
        return spellings;
    }
}
