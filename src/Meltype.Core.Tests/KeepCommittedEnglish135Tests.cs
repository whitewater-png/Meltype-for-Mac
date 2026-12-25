// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 135: 確定した英単語 (data・issue) が、次に日本語を確定するとかなに書き換わっていた (data Enter wokakunin Enter → だたを確認)。
/// ひと続きに打つと英字のままの語 (dataを確認) と、英字と覚えた語は書き換えない。文脈のおかげで英字になった語 (I love の後の sushi) は、今までどおり直す。
/// 文書: docs/requirements/135-keep-committed-english.md
/// </summary>
internal static class KeepCommittedEnglish135Tests
{
    private static CompositionTests.Keyboard Typed(string keys)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(keys);
        return k;
    }

    /// <summary>入力欄の文字を消して入れ直したか (確定し直し)。</summary>
    private static bool Rewrote(CompositionTests.Keyboard k) => k.Host.Events.Any(e => e.StartsWith("bs:", StringComparison.Ordinal));

    /// <summary>共有の判定器に学習を付けて試し、終わったら外す。</summary>
    private static void WithMemory(Action<LanguageMemory> action)
    {
        var memory = new LanguageMemory(null);
        CompositionTests.Detector.Memory = memory;
        try { action(memory); }
        finally { CompositionTests.Detector.Memory = null; }
    }

    [Test]
    public static void Req135_EnglishByItself_IsNotRewritten()
    {
        foreach (var (word, japanese, kana) in new[]
        {
            ("data", "wokakunin", "をかくにん"), ("main", "nokaigi", "のかいぎ"), ("remote", "dekaigi", "でかいぎ"),
            ("issue", "wokakunin", "をかくにん"), ("message", "wookuru", "をおくる"), ("session", "nokaishi", "のかいし"),
            ("office", "niiku", "にいく"), ("button", "woosu", "をおす"), ("media", "nitaiou", "にたいおう"), ("radio", "wokiku", "をきく"),
            // 続きが ひと続きでは語にくっつく形 (main + do = まいんど) でも、分けて打ったなら英字のまま
            ("main", "dousuru", "どうする"),
        })
        {
            foreach (var before in new[] { "", "kyouha\n", "Google ", "the " })
            {
                var start = Typed(before).Host.Document;
                var enter = Typed(before + word + "\n" + japanese + "\n");
                Assert.Equal(start + word + kana, enter.Host.Document, $"「{before.Trim()}」の後の {word} Enter {japanese} Enter");
                Assert.True(!Rewrote(enter), $"{word}: 確定した文字を消さない: " + string.Join("|", enter.Host.Events));
                // Space で確定したときの空白は残す (google Space wokakunin が google をかくにん になるのと同じ)
                var space = Typed(before + word + " " + japanese + "\n");
                Assert.Equal(start + word + " " + kana, space.Host.Document, $"「{before.Trim()}」の後の {word} Space {japanese} Enter");
                Assert.True(!Rewrote(space), $"{word}: 確定した文字を消さない: " + string.Join("|", space.Host.Events));
            }
        }
    }

    [Test]
    public static void Req135_EveryWord_MatchesTypingInOneGo()
    {
        // 英語の辞書の、ローマ字としても読める語を全部打つ。単独の Enter で英字になった語は、続けて日本語を確定しても、ひと続きに打ったときと同じ結果になる
        var words = DictionarySource.ReadEmbedded("english.txt").Split('\n').Where(l => !l.StartsWith('#'))
            .SelectMany(l => l.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries)).Distinct()
            .Where(CompositionTests.Detector.IsAmbiguousWord).ToList();
        var english = 0;
        var kept = 0;
        var wrong = new List<string>();
        foreach (var word in words)
        {
            var k = Typed(word + "\n");
            if (k.Host.Document != word) continue;
            english++;
            k.Type("wokakunin\n");
            if (!Rewrote(k)) kept++;
            var once = Typed(word + "wokakunin\n").Host.Document;
            if (k.Host.Document != once) wrong.Add($"{word}: {k.Host.Document} (ひと続きは {once})");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} 語がひと続きと違う: " + string.Join("、", wrong.Take(10)));
        // 確かめたことになっているか (辞書や読み方が変わって、1 語も見ていないのに通らないように)
        Assert.True(english >= 80 && kept >= 80, $"単独で英字になった語 {english}、書き換えなかった語 {kept} (対象 {words.Count} 語)");
    }

    [Test]
    public static void Req135_LearnedEnglish_IsNotRewritten()
    {
        // F10 で英字にして確定した語は、次から英字にする (docs/USAGE.md)。次の日本語でも、覚えたとおりにする
        WithMemory(memory =>
        {
            var before = new CompositionTests.Keyboard(languages: memory);
            before.Type("repo\nwotsukau\n");
            Assert.Equal("れぽをつかう", before.Host.Document, "前提: 覚える前の repo は れぽ");
            var teach = new CompositionTests.Keyboard(languages: memory);
            teach.Type("repo");
            teach.Press(VirtualKeys.F10);
            teach.Type("\n");
            Assert.True(memory.Get("repo") == true, "前提: F10 で英字と覚えた");
            foreach (var (typed, expected) in new[]
            {
                ("repo\nwotsukau\n", "repoをつかう"), ("repo wotsukau\n", "repo をつかう"), ("repowotsukau\n", "repoをつかう"),
                ("GitHub repo wotsukau\n", "GitHub repo をつかう"), ("kyouha\nrepo\nwotsukau\n", "きょうはrepoをつかう"),
            })
            {
                var k = new CompositionTests.Keyboard(languages: memory);
                k.Type(typed);
                Assert.Equal(expected, k.Host.Document, typed.Replace("\n", "⏎"));
            }
        });
        // よく使う日本語と同じ綴り (すし・まで・でも) は 2 回で覚える。1 回では今までどおり直し、2 回目からは英字のまま (助詞の例外は to・no・he だけで、made・demo は入れない)
        foreach (var (word, typed, once, twice) in new[]
        {
            ("sushi", "I love sushi gasuki\n", "I love すしがすき", "I love sushi がすき"),
            ("made", "Slack made iku\n", "Slack までいく", "Slack made いく"),
            ("demo", "GitHub demo wotsukuru\n", "GitHub でもをつくる", "GitHub demo をつくる"),
        })
        {
            WithMemory(memory =>
            {
                foreach (var expected in new[] { once, twice })
                {
                    memory.Remember(word, english: true, explicitChoice: true);
                    var k = new CompositionTests.Keyboard(languages: memory);
                    k.Type(typed);
                    Assert.Equal(expected, k.Host.Document, $"{word} を英字にして確定 {(expected == once ? 1 : 2)} 回");
                }
            });
        }
    }

    [Test]
    public static void Req135_CustomRomajiTable_KeepsLearnedWords()
    {
        // カスタムローマ字表に n + w のキーがあると、語の最後の n と、判定のために続けて打つ wo の w が 1 つのかなになる。それでも、覚えた語は残す
        var romaji = CompositionTests.Detector.Romaji;
        var previous = romaji.CustomTable;
        var table = RomajiTable.Parse("nw\tねい\n");
        romaji.CustomTable = () => table;
        try
        {
            WithMemory(memory =>
            {
                memory.Remember("token", english: true, explicitChoice: true);
                var k = new CompositionTests.Keyboard(languages: memory);
                k.Type("token\n");
                Assert.Equal("token", k.Host.Document, "前提: 覚えたとおり英字");
                k.Type("wotsukau\n");
                Assert.Equal("tokenをつかう", k.Host.Document);
            });
            // 学習を文脈ごとに分ける設定で、英語の後ろで覚えた語を英語の後ろで打っても残る (日本語の後ろの答えだけを見る形にすると、ここで書き換わる)
            WithMemory(memory =>
            {
                Learn(memory, afterEnglish: true, "token", english: true, times: 1);
                var k = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
                k.Type("GitHub token wotsukau\n");
                Assert.Equal("GitHub token をつかう", k.Host.Document);
                // 日本語の後ろでは かな と覚えていても、英語の後ろの答え (今の文脈の答え) が英字なら残す
                Learn(memory, afterEnglish: false, "token", english: false, times: 1);
                var both = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
                both.Type("GitHub token wotsukau\n");
                Assert.Equal("GitHub token をつかう", both.Host.Document, "日本語の後ろでは かな と覚えた");
            });
        }
        finally { romaji.CustomTable = previous; }
    }

    [Test]
    public static void Req135_LearningPerContext_UsesTheContextAtCommit()
    {
        // 設定「学習を前の文脈ごとに分ける」が ON だと、日本語の後ろで覚えた repo は、日本語の後ろでだけ英字。
        // 次の語を打つときは repo の後ろ (英語の後ろ) に変わっているので、残すかどうかは repo を確定した時点で決める。
        // 次の語を確定するときに調べ直す形は、下の OtherAnswers の「英語の後ろでだけ覚えた matcha」で見つかる (日本語の後ろの答えも見るようにしたので、repo では差が出ない)
        WithMemory(memory =>
        {
            var teach = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
            teach.Type("kyouha\nrepo");
            teach.Press(VirtualKeys.F10);
            teach.Type("\n");
            Assert.Equal("きょうはrepo", teach.Host.Document, "前提: 日本語の後ろで、英字にして確定した");
            var k = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
            k.Type("kyouha\nrepo\n");
            Assert.Equal("きょうはrepo", k.Host.Document, "前提: 日本語の後ろの repo は、覚えたとおり英字");
            k.Type("wotsukau\n");
            Assert.Equal("きょうはrepoをつかう", k.Host.Document);
        });
    }

    /// <summary>設定「学習を前の文脈ごとに分ける」が ON のとき、英語の後ろ (afterEnglish) か日本語の後ろで、語を英字 (かな) と覚えさせる。</summary>
    private static void Learn(LanguageMemory memory, bool afterEnglish, string word, bool english, int times)
    {
        memory.ContextSensitive = true;
        memory.Context = afterEnglish;
        for (var i = 0; i < times; i++) memory.Remember(word, english, explicitChoice: true);
    }

    [Test]
    public static void Req135_LearningPerContext_KeepsWordsLearnedAfterJapanese()
    {
        // 書き換えるかは「後ろが日本語のとき、その語は英字か」の話なので、日本語の後ろで覚えた答えも見る。
        // 実機の確認で、日本語の行の後で覚えさせた repo が、英字で終わる行の次の行では れぽ に書き換わった (英語の後ろでは、覚えていない語の扱いだった)
        foreach (var (word, times) in new[] { ("repo", 1), ("token", 1), ("demo", 2) })
        {
            WithMemory(memory =>
            {
                for (var i = 0; i < times; i++)
                {
                    var teach = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
                    teach.Type("kyouha\n" + word);
                    teach.Press(VirtualKeys.F10);
                    teach.Type("\n");
                    Assert.Equal("きょうは" + word, teach.Host.Document, "前提: 日本語の後ろで、英字にして確定した");
                }
                foreach (var (typed, expected) in new[]
                {
                    ($"GitHub {word} wotsukau\n", $"GitHub {word} をつかう"), ($"GitHub {word}\nwotsukau\n", $"GitHub {word}をつかう"),
                    ($"main\n{word}\nwotsukau\n", $"main{word}をつかう"), ($"kyouha\n{word}\nwotsukau\n", $"きょうは{word}をつかう"),
                })
                {
                    var k = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
                    k.Type(typed);
                    Assert.Equal(expected, k.Host.Document, typed.Replace("\n", "⏎"));
                    Assert.True(!Rewrote(k), $"{word}: 確定した文字を消さない: " + string.Join("|", k.Host.Events));
                }
            });
        }
        // 前に何も無い所 (文脈が分からない) で打った語も同じ。matcha は、単独の Enter では英字でも、ひと続きではかなになる語
        WithMemory(memory =>
        {
            Learn(memory, afterEnglish: false, "matcha", english: true, times: 2);
            var k = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
            k.Type("matcha\nwonomu\n");
            Assert.Equal("matchaをのむ", k.Host.Document);
        });
    }

    [Test]
    public static void Req135_LearningPerContext_OtherAnswers_AreStillRewritten()
    {
        // 文脈ごとの学習が ON でも、日本語の後ろで英字と覚えた語のほかは、今までどおり直す
        foreach (var (what, learn, typed, expected) in new (string, Action<LanguageMemory>, string, string)[]
        {
            ("覚えていない", _ => { }, "GitHub repo wotsukau\n", "GitHub れぽをつかう"),
            ("日本語の後ろで、かなと覚えた", m => Learn(m, afterEnglish: false, "repo", english: false, times: 1), "GitHub repo wotsukau\n", "GitHub れぽをつかう"),
            ("1 回だけで、まだ英字になっていない", m => Learn(m, afterEnglish: false, "sushi", english: true, times: 1), "I love sushi gasuki\n", "I love すしがすき"),
            ("英語の後ろでだけ覚えた", m => Learn(m, afterEnglish: true, "matcha", english: true, times: 2), "kyouha\nmatcha\nwonomu\n", "きょうはまっちゃをのむ"),
            ("助詞と同じ綴り", m => Learn(m, afterEnglish: false, "no", english: true, times: 2), "New York no tenki\n", "New York のてんき"),
        })
        {
            WithMemory(memory =>
            {
                learn(memory);
                var k = new CompositionTests.Keyboard(languages: memory) { ContextualLearning = true };
                k.Type(typed);
                Assert.Equal(expected, k.Host.Document, what);
                Assert.True(Rewrote(k), what + ": いったん英字で確定した語を直している: " + string.Join("|", k.Host.Events));
            });
        }
    }

    [Test]
    public static void Req135_KanaInput_KeepsTheSameWords()
    {
        // かな入力 (JIS) でも同じ語を残す (判定は、ローマ字でひと続きに打った形で決める)。かなのキーは t = か・q = た・b = こ
        foreach (var (word, expected) in new[] { ("data", "dataかたこ"), ("issue", "issueかたこ"), ("sushi", "すしかたこ") })
        {
            var k = new CompositionTests.Keyboard { Kana = true };
            k.Type(word + "\n");
            Assert.Equal(word, k.Host.Document, "前提: かな入力では、英単語のキーを打つと英字で確定する");
            k.Type("tqb\n");
            Assert.Equal(expected, k.Host.Document, word);
        }
    }

    [Test]
    public static void Req135_LearnedParticles_AreStillRewritten()
    {
        // 助詞と同じ綴りの to・no・he は、英字と覚えていても、英語の名前の後ろでは助詞のつもりのことが多い (要件 054 と同じ考え方)
        WithMemory(memory =>
        {
            foreach (var word in new[] { "to", "no", "he" })
            {
                for (var i = 0; i < 2; i++) memory.Remember(word, english: true, explicitChoice: true);
                Assert.True(memory.Get(word) == true, "前提: 英字と覚えた " + word);
            }
            foreach (var (typed, expected) in new[]
            {
                ("Google Chrome to ringo\n", "Google Chrome とりんご"), ("New York no tenki\n", "New York のてんき"), ("New York he iku\n", "New York へいく"),
            })
            {
                var k = new CompositionTests.Keyboard(languages: memory);
                k.Type(typed);
                Assert.Equal(expected, k.Host.Document, typed);
                Assert.True(Rewrote(k), "前提: いったん英字で確定した語を直している: " + string.Join("|", k.Host.Events));
            }
        });
    }

    [Test]
    public static void Req135_EnglishOnlyByContext_IsStillRewritten()
    {
        // 前の英語のおかげで英字になった語は、今までどおり、後ろの日本語に合わせて直す
        foreach (var (typed, expected) in new[]
        {
            ("I love sushi gasuki\n", "I love すしがすき"), ("I love sushi\ngasuki\n", "I love すしがすき"), ("I like ramen daisuki\n", "I like らめんだいすき"),
            ("New York no tenki\n", "New York のてんき"), ("Google Chrome to ringo\n", "Google Chrome とりんご"), ("iPhone you nokesu\n", "iPhone ようのけす"),
            // 残る形 (docs/KNOWN_LIMITS.md): repo はひと続きでも れぽ になる語なので、覚えさせていなければ今までどおり
            ("GitHub repo wokakunin\n", "GitHub れぽをかくにん"),
        })
        {
            var k = Typed(typed);
            Assert.Equal(expected, k.Host.Document, typed.Replace("\n", "⏎"));
            Assert.True(Rewrote(k), "いったん英字で確定した語を直している: " + string.Join("|", k.Host.Events));
        }
    }

    [Test]
    public static void Req135_JapaneseInOneGo_IsStillRewritten()
    {
        // 単独では英字でも、ひと続きに打つとかなになる語 (matchawonomu → まっちゃをのむ) は、今までどおり直す
        foreach (var (word, kana) in new[] { ("matcha", "まっちゃ"), ("tamagotchi", "たまごっち") })
        {
            Assert.Equal(word, Typed(word + "\n").Host.Document, "前提: 単独の Enter では英字");
            Assert.Equal(kana + "をかう", Typed(word + "wokau\n").Host.Document, "前提: ひと続きでは かな");
            Assert.Equal(kana + "をかう", Typed(word + "\nwokau\n").Host.Document, word);
        }
        // 判定の強さ「慎重」では office もひと続きでかなになるので、今までどおり直す (標準では残す。Req135_EnglishByItself_IsNotRewritten)
        var conservative = new CompositionTests.Keyboard { Level = DetectionLevel.Conservative };
        conservative.Type("office\n");
        Assert.Equal("office", conservative.Host.Document, "前提: 慎重でも、単独の Enter では英字");
        conservative.Type("niiku\n");
        Assert.Equal("おっふぃせにいく", conservative.Host.Document, "慎重の office");
    }

    [Test]
    public static void Req135_ToEnglishDirection_Unchanged()
    {
        // 日本語で確定した語を、後ろの英語に合わせて英字に直す向きと、P27・P35 の例外 (機能語の後ろは英字のまま) は変えない
        foreach (var (typed, expected) in new[]
        {
            ("i want ", "I want "), ("make sure you have ", "make sure you have "), ("I want to go susi\n", "I want to go すし"), ("Are you susi?\n", "Are you すし？"),
        })
        {
            Assert.Equal(expected, Typed(typed).Host.Document, typed);
        }
    }
}
