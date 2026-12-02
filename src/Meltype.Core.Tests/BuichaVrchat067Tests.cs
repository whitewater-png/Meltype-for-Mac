using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 067: ぶいちゃ の変換の候補に VRChat を出す (本家 #2608)。
/// 補助辞書 (candidates.txt) に足す。同梱の語句 (phrases.txt) には入れない:
/// 語句は読みの途中にも当たるので、はぶいちゃった (省いちゃった) が はVRChatった になる。
/// </summary>
public static class BuichaVrchat067Tests
{
    /// <summary>ぶいちゃ を ぶい|ちゃ の 2 文節に分け、省いちゃった などは 1 文節で返す変換エンジン (分け方は作例。azooKey の実際の分け方は未確認)。</summary>
    private sealed class Converter : IKanjiConverter
    {
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } clauses ? string.Concat(clauses.Select(c => c.Text)) : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => hiragana switch
        {
            "ぶいちゃ" => [new("ぶい", "部位"), new("ちゃ", "茶")],
            "ぶいちゃをやる" => [new("ぶいちゃを", "部位茶を"), new("やる", "やる")],
            "はぶいちゃった" => [new("はぶいちゃった", "省いちゃった")],
            "はぶいちゃだめ" => [new("はぶいちゃ", "省いちゃ"), new("だめ", "だめ")],
            "さぶいちゃん" => [new("さぶいちゃん", "サブイちゃん")],
            _ => null,
        };
    }

    private static CompositionTests.Keyboard WithEngine(bool live) =>
        new(live: live, converter: new Converter(), userDictionary: new UserDictionary(null));

    private static IReadOnlyList<string> Candidates(CompositionTests.Keyboard keyboard, string keys)
    {
        keyboard.Type(keys);
        return [.. keyboard.Host.View?.Candidates ?? []];
    }

    [Test]
    public static void Req067_Buicha_OffersVrchatCandidate()
    {
        Assert.True(CandidateDictionary.Load(null).Lookup("ぶいちゃ").Contains("VRChat"), "補助辞書に ぶいちゃ → VRChat");

        // 変換エンジンなし: Space の候補に出る。最初の候補は今までどおり かな
        var plain = Candidates(new CompositionTests.Keyboard(), "buicha ");
        Assert.True(plain.Contains("VRChat"), $"buicha + Space の候補: {string.Join("|", plain)}");
        Assert.Equal("ぶいちゃ", plain[0], "最初の候補は変えない (エンジンなし)");

        // 変換エンジンが ぶい|ちゃ に分けても候補に出る。最初の候補はエンジンの答えのまま (強制しない)
        foreach (var live in new[] { true, false })
        {
            var split = Candidates(WithEngine(live), "buicha ");
            Assert.True(split.Contains("VRChat"), $"live={live} buicha + Space の候補: {string.Join("|", split)}");
            Assert.Equal("部位茶", split[0], $"live={live} 最初の候補は変換エンジンの答え");

            // 助詞つきの文節 (ぶいちゃを) でも選べる
            var particle = Candidates(WithEngine(live), "buichawoyaru ");
            Assert.True(particle.Contains("VRChatを"), $"live={live} buichawoyaru + Space の候補: {string.Join("|", particle)}");
        }

        // 候補から選んで確定できる (Space をもう 1 回 → Enter)
        var chosen = WithEngine(live: true);
        chosen.Type("buicha  \n");
        Assert.Equal("VRChat", chosen.Host.Document, "buicha + Space 2 回 + Enter");
    }

    [Test]
    public static void Req067_Buicha_IsNotBundledPhrase_OrdinaryJapaneseIsKept()
    {
        // 入れない理由の固定: 同梱の語句 (phrases.txt) に ぶいちゃ を入れると、読みの途中にも当たって普通の日本語を壊す
        var dictionary = new UserDictionary(null);
        foreach (var kana in new[] { "ぶいちゃ", "はぶいちゃった", "はぶいちゃう", "はぶいちゃだめ", "さぶいちゃん" })
            Assert.True(dictionary.Split(kana)?.Any(p => p.Word == "VRChat") != true, $"{kana} に同梱の語句 VRChat を当てない");

        foreach (var live in new[] { true, false })
        {
            foreach (var (keys, expected) in new[]
            {
                ("habuichatta \n", "省いちゃった"),
                ("habuichadame \n", "省いちゃだめ"),
                ("sabuichan \n", "サブイちゃん"),
                ("buicha \n", "部位茶"),
            })
            {
                var keyboard = WithEngine(live);
                keyboard.Type(keys);
                Assert.Equal(expected, keyboard.Host.Document, $"live={live} {keys.Trim()}");
            }
        }

        // ライブ変換のまま Enter でも、変換エンジンの答えのまま
        foreach (var (keys, expected) in new[] { ("habuichatta\n", "省いちゃった"), ("habuichadame\n", "省いちゃだめ"), ("buicha\n", "部位茶") })
        {
            var keyboard = WithEngine(live: true);
            keyboard.Type(keys);
            Assert.Equal(expected, keyboard.Host.Document, keys.Trim());
        }

        // 長い読みの同梱の語句は今までどおり (本家 #365)
        Assert.True(dictionary.Split("ぶいあーるちゃっと")?.Any(p => p.Word == "VRChat") == true, "ぶいあーるちゃっと → VRChat は残る");
    }
}
