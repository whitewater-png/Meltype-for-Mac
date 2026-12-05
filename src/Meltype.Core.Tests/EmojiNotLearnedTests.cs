// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>要件 075: 絵文字・顔文字の候補を選んで確定しても、学習で第 1 候補に上がらない。1 文字の記号 (★ ° €) は今までどおり学習される。</summary>
internal static class EmojiNotLearnedTests
{
    private sealed class Probe : IKanjiConverter, ILearningConverter
    {
        private readonly CompositionTests.FakeConverter _inner = new();
        public List<string> Learned { get; } = [];
        public string? Convert(string hiragana) => _inner.Convert(hiragana);
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => _inner.ConvertClauses(hiragana, context);
        public void Learn(string? context, IReadOnlyList<ConversionClause> clauses)
        {
            lock (Learned) Learned.AddRange(clauses.Select(c => c.Text));
        }
    }

    /// <summary>打って Space で候補を出し、pick を選んで確定する。選んだ候補の番号 (出ていなければ -1) を返す。</summary>
    private static int Choose(CompositionTests.Keyboard k, string keys, string pick)
    {
        k.Type(keys + " ");
        var index = k.Host.View!.Candidates.ToList().IndexOf(pick);
        Assert.True(index >= 0, keys + ": 候補に " + pick + " がある: " + string.Join("|", k.Host.View.Candidates));
        k.Controller.SelectCandidate(index);
        k.Type("\n");
        return index;
    }

    private static List<string> Again(ConversionHistory history, string keys, Func<string, IReadOnlyList<string>>? more = null)
    {
        var k = new CompositionTests.Keyboard(history: history, moreCandidates: more);
        k.Type(keys + " ");
        return k.Host.View!.Candidates.ToList();
    }

    [Test]
    public static void EmojiChoice_IsNotLearned()
    {
        var history = new ConversionHistory(null);
        Choose(new CompositionTests.Keyboard(history: history), "egao", "😊");
        Assert.True(history.Get("えがお") is null, "履歴に覚えない: " + history.Get("えがお"));
        var next = Again(history, "egao");
        Assert.True(next[0] != "😊" && next.Contains("😊"), "1 番目にならず、候補には残る: " + string.Join("|", next.Take(6)));
    }

    [Test]
    public static void KaomojiChoice_IsNotLearned()
    {
        var history = new ConversionHistory(null);
        Choose(new CompositionTests.Keyboard(history: history), "egao", "(^^)");
        Assert.True(history.Get("えがお") is null, "履歴に覚えない: " + history.Get("えがお"));
        var next = Again(history, "egao");
        Assert.True(next[0] != "(^^)" && next.Contains("(^^)"), "1 番目にならない: " + string.Join("|", next.Take(6)));
    }

    [Test]
    public static void PlainSymbolChoice_IsStillLearned()
    {
        // 変更前から緑 (回帰の見張り): candidates.txt にも載っている記号 (ほし → ★) は今までどおり学習する
        foreach (var (keys, reading, pick) in new[] { ("hoshi", "ほし", "★"), ("hoshi", "ほし", "☆"), ("maru", "まる", "○") })
        {
            var history = new ConversionHistory(null);
            Choose(new CompositionTests.Keyboard(history: history), keys, pick);
            Assert.Equal(pick, history.Get(reading), keys + " → " + pick + " を学習する");
            Assert.Equal(pick, Again(history, keys)[0], keys + ": 次は 1 番目");
        }
    }

    [Test]
    public static void CldrOnlySymbol_IsStillLearned()
    {
        // 変更前から緑: candidates.txt に無く CLDR の絵文字辞書だけにある 1 文字の記号 (おんど → °、ゆーろ → €) も学習する
        foreach (var (keys, reading, pick) in new[] { ("ondo", "おんど", "°"), ("yu-ro", "ゆーろ", "€") })
        {
            var history = new ConversionHistory(null);
            Choose(new CompositionTests.Keyboard(history: history), keys, pick);
            Assert.Equal(pick, history.Get(reading), keys + " → " + pick + " を学習する");
            Assert.Equal(pick, Again(history, keys)[0], keys + ": 次は 1 番目");
        }
    }

    [Test]
    public static void EmojiPair_CountsMatchTheDictionary()
    {
        // 絵文字辞書の全組に当てて数える。1 文字の記号は 1 組も対象に入らない
        var dictionary = CandidateDictionary.Load(null);
        foreach (var file in new[] { "emoji.txt", "emoji-cldr.txt" })
        {
            foreach (var line in Detection.DictionarySource.ReadEmbedded(file).Split('\n'))
            {
                if (line.TrimStart().StartsWith('#')) continue;
                var parts = line.TrimEnd('\r').Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length < 2) continue;
                foreach (var word in parts.Skip(1))
                {
                    var single = word.EnumerateRunes().Count(r => r.Value is not (0xFE0E or 0xFE0F)) < 2;
                    var chosen = dictionary.IsEmojiChoice(parts[0], word);
                    if (single && !CandidateDictionary.ContainsEmoji(word)) Assert.True(!chosen, "1 文字の記号は対象外: " + parts[0] + " → " + word);
                    if (CandidateDictionary.ContainsEmoji(word) && !(dictionary.IsPlainPair(parts[0], word))) Assert.True(chosen, "絵文字は対象: " + parts[0] + " → " + word);
                }
            }
        }
    }

    [Test]
    public static void EmojiWithParticle_IsNotLearned()
    {
        foreach (var (keys, pick) in new[] { ("egaoga", "😊が"), ("egaoga", "(^^)が") })
        {
            var history = new ConversionHistory(null);
            Choose(new CompositionTests.Keyboard(history: history), keys, pick);
            Assert.True(history.Get("えがおが") is null, pick + ": 履歴に覚えない: " + history.Get("えがおが"));
            var next = Again(history, keys);
            Assert.True(next[0] != pick, pick + ": 1 番目にならない: " + string.Join("|", next.Take(6)));
        }
    }

    [Test]
    public static void EngineEmoji_IsNotLearned()
    {
        // 同梱辞書に無い絵文字 (変換エンジンの別辞書から出るもの) も学習しない
        Func<string, IReadOnlyList<string>> more = r => r == "えがお" ? ["🫠"] : [];
        var probe = new Probe();
        var history = new ConversionHistory(null);
        Choose(new CompositionTests.Keyboard(history: history, converter: probe, moreCandidates: more), "egao", "🫠");
        Thread.Sleep(100);
        Assert.True(history.Get("えがお") is null, "履歴に覚えない: " + history.Get("えがお"));
        lock (probe.Learned) Assert.Equal(0, probe.Learned.Count, "変換エンジンに渡さない: " + string.Join(",", probe.Learned));
    }

    [Test]
    public static void EmojiChoice_IsNotSuggested()
    {
        // 変更前から緑 (DictionarySuggestions.IsEligible が絵文字だけの語・顔文字をもともと弾く)。除外を足したあとも緑のままの見張り
        var suggestions = new DictionarySuggestions(null);
        var history = new ConversionHistory(null);
        for (var i = 0; i < 3; i++) Choose(new CompositionTests.Keyboard(history: history, suggestions: suggestions, suggestThreshold: 3), "egao", i % 2 == 0 ? "😊" : "(^^)");
        Assert.Equal(0, suggestions.Count, "登録提案に数えない");
    }

    [Test]
    public static void EmojiInUserDictionary_StillLearned()
    {
        // 変更前から緑: ユーザー辞書に同じ「読み → 絵文字」があれば除外しない (実装が例外を落とすと赤になる)
        var userDictionary = new UserDictionary(null);
        userDictionary.Add("えがお", "😊");
        userDictionary.Add("えがおが", "😊が");
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, userDictionary: userDictionary);
        k.Type("egao ");
        var index = k.Host.View!.Candidates.ToList().IndexOf("😊");
        Assert.True(index >= 0, "候補に 😊: " + string.Join("|", k.Host.View.Candidates));
        k.Controller.SelectCandidate(index);
        k.Type("\n");
        Assert.Equal("😊", history.Get("えがお"), "登録語は今までどおり学習する");
    }

    [Test]
    public static void EmojiInUserDictionary_WithParticle_ComesFirst()
    {
        // 登録は「えがお → 😊」だけ。egaoga は、登録語があると えがお + が の 2 文節に割れる (助詞つきの 1 文節 😊が は出ない) ので、
        // 登録語の 😊 が 1 番目に出て、そのまま確定できる (1 番目なので学習の対象にもならない)。
        // (IsEmojiChoice の「助詞を外した形の例外」は、Shift+→ で文節を広げると届く。EmojiInUserDictionary_WidenedWithParticle_StillLearned が見る)
        var userDictionary = new UserDictionary(null);
        userDictionary.Add("えがお", "😊");
        var k = new CompositionTests.Keyboard(userDictionary: userDictionary);
        k.Type("egaoga ");
        Assert.Equal("😊", k.Showing.Replace("が", ""), "登録語の 😊 が 1 番目: " + k.Showing);
        k.Type("\n");
        Assert.Equal("😊が", string.Concat(k.Host.Output), "確定");
    }

    [Test]
    public static void EmojiInUserDictionary_WidenedWithParticle_StillLearned()
    {
        // 登録語 えがお → 😊 があると egaoga は えがお + が に割れる。Shift+→ で えがおが の 1 文節にすると候補「😊が」が出る。
        // それを確定したときは、助詞を外した形 (えがお → 😊) がユーザー辞書にあるので、除外せず学習する。
        var userDictionary = new UserDictionary(null);
        userDictionary.Add("えがお", "😊");
        var history = new ConversionHistory(null);
        var k = new CompositionTests.Keyboard(history: history, userDictionary: userDictionary);
        k.Type("egaoga ");
        k.Key(VirtualKeys.LShift);
        k.Press(VirtualKeys.Right);
        k.Key(VirtualKeys.LShift, up: true);
        Assert.Equal("えがおが", k.Host.View!.Clauses is { Count: 1 } ? "えがおが" : "割れたまま: " + string.Join("|", k.Host.View.Clauses!), "Shift+→ で 1 文節にする");
        var candidates = k.Host.View.Candidates.ToList();
        Assert.True(candidates.Contains("😊が"), "候補に 😊が: " + string.Join("|", candidates));
        k.Controller.SelectCandidate(candidates.IndexOf("😊が"));
        k.Type("\n");
        Assert.Equal("😊が", string.Concat(k.Host.Output), "確定");
        Assert.Equal("😊が", history.Get("えがおが"), "助詞を外した形が登録語なので学習する");
    }

    [Test]
    public static void KaomojiInUserCandidatesFile_IsNotExcluded()
    {
        // 利用者の candidates.txt に、絵文字辞書と同じ組の顔文字を書いたら、普通の語として学習する (絵文字扱いにしない)
        var directory = Path.Combine(Path.GetTempPath(), "meltype-075-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "emoji.txt"), "ためしかお\t(^o^)\t(^_^)\n");
            File.WriteAllText(Path.Combine(directory, "candidates.txt"), "ためしかお (^o^)\n");
            var dictionary = CandidateDictionary.Load(directory);
            Assert.True(!dictionary.IsEmojiChoice("ためしかお", "(^o^)"), "candidates.txt にも書いた組は除外しない");
            Assert.True(dictionary.IsEmojiChoice("ためしかお", "(^_^)"), "絵文字辞書だけの顔文字は除外する");
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public static void ExistingHistory_IsUnchanged()
    {
        // 変更前から緑: 履歴に入っている「えがお → 😊」は、別の語を確定しても書き換わらない
        var history = new ConversionHistory(null);
        history.Remember("えがお", "😊");
        Choose(new CompositionTests.Keyboard(history: history), "hoshi", "★");
        Assert.Equal("😊", history.Get("えがお"), "既存の履歴は残る");
        Assert.Equal("★", history.Get("ほし"), "別の語は学習される");
    }
}
