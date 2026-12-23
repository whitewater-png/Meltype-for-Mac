// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 126: --repro を語の引数なしで起動したら、標準入力から 1 行に 1 つ (打つ文字、任意で Tab + 最後のキー) を読み、
/// 1 行に 1 つの JSON を、引数で 1 語ずつ打ったときと同じ中身で返す。判定は変えない (開発用の道具)。
/// 文書: docs/requirements/126-repro-stdin.md
/// </summary>
internal static class ReproBatch126Tests
{
    /// <summary>打つ文字と最後のキー。声の文書 (docs/voice/2026-12-23.md) の語と、空白・記号・確定しない形。</summary>
    private static readonly (string Keys, string Last)[] Rows =
    [
        ("parao", "enter"), ("palau", "enter"), ("para", "enter"), ("mi=go", "enter"),
        ("git status", "space"), ("naraok", "none"), ("kyouhagoogledekensaku", "enter"), ("nihongo", "space"),
        ("hello world", "enter"), ("windowsapuri", "enter"), ("#30b0e8", "enter"), ("naraok", "enter"),
        ("Tokyo", "enter"), ("kyouhaWi-Fi", "enter"),
    ];

    /// <summary>--repro と同じ条件 (同梱の英単語の一覧をスペルチェッカーにする) で動かし、終わったら戻す。</summary>
    private static void WithBuiltInWords(Action body)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try { body(); }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    private static string[] Batch(string input)
    {
        var output = new StringWriter { NewLine = "\n" };
        Repro.Batch(new StringReader(input), output);
        var text = output.ToString();
        return text.Length == 0 ? [] : text.TrimEnd('\n').Split('\n');
    }

    private static string InputOf(IEnumerable<(string Keys, string Last)> rows) =>
        string.Concat(rows.Select(r => r.Last == "enter" ? r.Keys + "\n" : $"{r.Keys}\t{r.Last}\n"));

    [Test]
    public static void Req126_Batch_MatchesOneByOne() => WithBuiltInWords(() =>
    {
        var oneByOne = Rows.Select(r => Repro.Line(r.Keys, r.Last)).ToArray();
        var batch = Batch(InputOf(Rows));
        Assert.Equal(Rows.Length, batch.Length, "行数");
        for (var i = 0; i < Rows.Length; i++) Assert.Equal(oneByOne[i], batch[i], $"{i + 1} 行目 {Rows[i].Keys}");
    });

    [Test]
    public static void Req126_Batch_NoStateCarriesOver() => WithBuiltInWords(() =>
    {
        var forward = Batch(InputOf(Rows));
        var backward = Batch(InputOf(Rows.Reverse()));
        var twice = Batch(InputOf(Rows.Concat(Rows)));
        Assert.Equal(Rows.Length * 2, twice.Length, "2 回続けた行数");
        for (var i = 0; i < Rows.Length; i++)
        {
            Assert.Equal(forward[i], backward[Rows.Length - 1 - i], $"逆の順 {Rows[i].Keys}");
            Assert.Equal(forward[i], twice[i], $"2 回のうち 1 回目 {Rows[i].Keys}");
            Assert.Equal(forward[i], twice[Rows.Length + i], $"2 回のうち 2 回目 {Rows[i].Keys}");
        }
        // 確定しない行 (none) の後ろの行に、変換ボックスの残りが混ざらない
        var afterNone = Batch("naraok\tnone\nparao\n");
        Assert.Equal(Repro.Line("parao", "enter"), afterNone[1], "none の次の行");
    });

    [Test]
    public static void Req126_Batch_LineFormat() => WithBuiltInWords(() =>
    {
        // 最後のキーを省くと enter。Tab の後ろが最後のキー。CRLF も行の終わりとして読む。最後の行に改行が無くても読む
        var lines = Batch("parao\nparao\tspace\r\nparao\tnone\n\ngit status\r\nparao\t\npalau");
        Assert.Equal(7, lines.Length, "入力の 1 行が出力の 1 行");
        Assert.Equal(Repro.Line("parao", "enter"), lines[0], "省くと enter");
        Assert.Equal(Repro.Line("parao", "space"), lines[1], "Tab + space + CR");
        Assert.Equal(Repro.Line("parao", "none"), lines[2], "Tab + none");
        Assert.Equal(Repro.Line("", "enter"), lines[3], "空の行");
        Assert.Equal(Repro.Line("git status", "enter"), lines[4], "空白を含む打鍵 + CR");
        Assert.Equal(Repro.Line("parao", "enter"), lines[5], "Tab の後ろが空なら enter");
        Assert.Equal(Repro.Line("palau", "enter"), lines[6], "改行の無い最後の行");
        Assert.True(lines[1].Contains("\"last\":\"space\""), lines[1]);
        Assert.True(lines[2].Contains("\"last\":\"none\"") && lines[2].Contains("\"composing\":\"ぱらお\""), lines[2]);
        Assert.Equal(0, Batch("").Length, "入力が空なら何も返さない");
        // 最後のキーの前後の空白は捨てる。最初の Tab の後ろ全部が最後のキー (2 つ目の Tab で切らない。知らない値は、引数の形と同じく最後のキーを押さない)
        var odd = Batch("parao\t none \nparao\tnone\tx\n");
        Assert.Equal(Repro.Line("parao", "none"), odd[0], "最後のキーの前後の空白");
        Assert.Equal(Repro.Line("parao", "none\tx"), odd[1], "Tab が 2 つ");
    });

    /// <summary>次の行を読みに来た時点で、前の行の結果が書き出し先に届いているかを見る読み手。</summary>
    private sealed class WatchingReader(string[] lines, Func<int> written) : TextReader
    {
        private int _next;
        public List<int> WrittenAtRead { get; } = [];
        public override string? ReadLine()
        {
            WrittenAtRead.Add(written());
            return _next < lines.Length ? lines[_next++] : null;
        }
    }

    /// <summary>Flush されるまで中身を渡さない書き出し先 (1 行ごとに Flush しているかを見る)。</summary>
    private sealed class FlushCountingWriter : StringWriter
    {
        public int FlushedLines { get; private set; }
        public override void Flush() => FlushedLines = ToString().Count(c => c == '\n');
    }

    [Test]
    public static void Req126_Batch_WritesEachLineBeforeReadingNext() => WithBuiltInWords(() =>
    {
        // 手で 1 行ずつ打つ使い方: 2 行目を読みに行く前に、1 行目の結果が書き出されている (全部読んでから返さない・Flush を忘れない)
        var output = new FlushCountingWriter { NewLine = "\n" };
        var input = new WatchingReader(["parao", "palau", "para"], () => output.FlushedLines);
        Repro.Batch(input, output);
        Assert.Equal("0,1,2,3", string.Join(",", input.WrittenAtRead), "読みに来たときに書き出し済みの行数");
    });

    [Test]
    public static void Req126_ArgumentForm_Unchanged() => WithBuiltInWords(() =>
    {
        // main (607838c) で `--repro <打鍵> [最後のキー]` を打った出力そのまま
        Assert.Equal("""{"typed":"parao","last":"enter","showing":"ぱらお","committed":"ぱらお","spellChecker":true,"composing":null}""", Repro.Line("parao", "enter"));
        Assert.Equal("""{"typed":"mi=go","last":"enter","showing":"み＝ご","committed":"み＝ご","spellChecker":true,"composing":null}""", Repro.Line("mi=go", "enter"));
        Assert.Equal("""{"typed":"git status","last":"space","showing":"status","committed":"git status ","spellChecker":true,"composing":null}""", Repro.Line("git status", "space"));
        Assert.Equal("""{"typed":"naraok","last":"none","showing":"ならおk","committed":"","spellChecker":true,"composing":"ならおk"}""", Repro.Line("naraok", "none"));
        Assert.Equal("""{"typed":"","last":"enter","showing":null,"committed":"","spellChecker":true,"composing":null}""", Repro.Line("", "enter"));
    });
}
