using Meltype.Composition;

namespace Meltype.Tests;

/// <summary>
/// 要件 203: はいか・でぃれくとりはいか の変換の候補に 配下・ディレクトリ配下 を出す (本家 #3812)。
/// 補助辞書 (candidates.txt) に足す。最初の候補と Enter の確定は変えない。
/// 同梱の語句 (phrases.txt) には入れない: 読みの途中にも当たるので、ディレクトリは以下の通り が ディレクトリ配下の通り になる。
/// </summary>
public static class Haika203Tests
{
    /// <summary>報告と同じ ディレクトリは以下 を返す変換エンジン (分け方は作例。azooKey の実際の分け方と答えは未確認)。</summary>
    private sealed class Converter : IKanjiConverter
    {
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } clauses ? string.Concat(clauses.Select(c => c.Text)) : null;

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => hiragana switch
        {
            "はいか" => [new("は", "は"), new("いか", "以下")],
            "でぃれくとりはいか" => [new("でぃれくとりは", "ディレクトリは"), new("いか", "以下")],
            "でぃれくとりはいかのとおり" => [new("でぃれくとりは", "ディレクトリは"), new("いかの", "以下の"), new("とおり", "通り")],
            "はいかにおく" => [new("はいかに", "排架に"), new("おく", "置く")],
            "はいかのとおり" => [new("は", "は"), new("いかの", "以下の"), new("とおり", "通り")],
            "きょうはいかない" => [new("きょうは", "今日は"), new("いかない", "行かない")],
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
    public static void Req203_Haika_OffersHaika()
    {
        // 変換エンジンなし: 候補に出る。最初の候補は今までどおり かな
        var plain = Candidates(new CompositionTests.Keyboard(), "haika ");
        Assert.True(plain.Contains("配下") && plain[0] == "はいか", $"haika + Space の候補: {string.Join("|", plain)}");

        foreach (var live in new[] { true, false })
        {
            // エンジンが は|以下 に分けても出る。最初の候補はエンジンの答えのまま
            var split = Candidates(WithEngine(live), "haika ");
            Assert.True(split.Contains("配下") && split[0] == "は以下", $"live={live} haika + Space の候補: {string.Join("|", split)}");

            // 助詞つきの文節 (はいかに) でも選べる
            var particle = Candidates(WithEngine(live), "haikanioku ");
            Assert.True(particle.Contains("配下に") && particle[0] == "排架に", $"live={live} haikanioku + Space の候補: {string.Join("|", particle)}");
        }
    }

    [Test]
    public static void Req203_DirectoryHaika_OffersDirectoryHaika()
    {
        foreach (var live in new[] { true, false })
        {
            var candidates = Candidates(WithEngine(live), "dhirekutorihaika ");
            Assert.True(candidates.Contains("ディレクトリ配下") && candidates[0] == "ディレクトリは以下",
                $"live={live} dhirekutorihaika + Space の候補: {string.Join("|", candidates)}");

            // 候補から選んで確定できる
            var chosen = WithEngine(live);
            chosen.Type("dhirekutorihaika" + new string(' ', candidates.ToList().IndexOf("ディレクトリ配下") + 1) + "\n");
            Assert.Equal("ディレクトリ配下", chosen.Host.Document, $"live={live} 候補から選んで Enter");
        }
    }

    [Test]
    public static void Req203_OrdinaryJapanese_IsKept()
    {
        // 入れない理由の固定: 同梱の語句 (phrases.txt) に入れると、読みの途中にも当たって は以下の通り を壊す
        var dictionary = new UserDictionary(null);
        foreach (var kana in new[] { "はいか", "はいかのとおり", "でぃれくとりはいか", "でぃれくとりはいかのとおり", "きょうはいかない" })
            Assert.True(dictionary.Split(kana)?.Any(p => p.Word?.Contains("配下") == true) != true, $"{kana} に同梱の語句の 配下 を当てない");

        // はいか だけは、ライブ変換のまま Enter だと、かなのまま (短い読み。今までの動き)
        var kanaOnly = WithEngine(live: true);
        kanaOnly.Type("haika\n");
        Assert.Equal("はいか", kanaOnly.Host.Document, "haika + Enter");

        // 自分で選ばない限り、確定する字は変換エンジンの答えのまま (Enter だけでも、Space + Enter でも)
        foreach (var (keys, expected) in new[]
        {
            ("dhirekutorihaika", "ディレクトリは以下"),
            ("haikanotoori", "は以下の通り"),
            ("dhirekutorihaikanotoori", "ディレクトリは以下の通り"),
            ("kyouhaikanai", "今日は行かない"),
            ("haikanioku", "排架に置く"),
        })
        {
            foreach (var (live, end) in new[] { (true, "\n"), (true, " \n"), (false, " \n") })
            {
                var keyboard = WithEngine(live);
                keyboard.Type(keys + end);
                Assert.Equal(expected, keyboard.Host.Document, $"live={live} {keys}{(end == "\n" ? "" : " + Space")} + Enter");
            }
        }
    }
}
