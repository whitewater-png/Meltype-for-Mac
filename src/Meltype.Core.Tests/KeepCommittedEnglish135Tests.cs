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
        }
        finally { romaji.CustomTable = previous; }
    }

    [Test]
    public static void Req135_LearningPerContext_UsesTheContextAtCommit()
    {
        // 設定「学習を前の文脈ごとに分ける」が ON だと、日本語の後ろで覚えた repo は、日本語の後ろでだけ英字。
        // 次の語を打つときは repo の後ろ (英語の後ろ) なので、そのときに学習を調べ直すと、覚えていない語に見えて書き換えてしまう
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
        // 判定の強さ「慎重」では office もひと続きでかなになるので、今までどおり直す (標準では英字のまま残す)
        foreach (var (level, expected) in new[] { (DetectionLevel.Conservative, "おっふぃせにいく"), (DetectionLevel.Balanced, "officeにいく") })
        {
            var k = new CompositionTests.Keyboard { Level = level };
            k.Type("office\n");
            Assert.Equal("office", k.Host.Document, $"前提: {level} でも、単独の Enter では英字");
            k.Type("niiku\n");
            Assert.Equal(expected, k.Host.Document, level.ToString());
        }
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
