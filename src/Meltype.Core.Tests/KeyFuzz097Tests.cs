// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

// 要件 097: 打鍵の並びのファズテスト (改善案 Q3)。
// 種を固定した乱数で、英字・Space・BackSpace・矢印・Esc・Enter・Tab・F6〜F10・Ctrl+Z などを打ち、毎打鍵で次を確かめる。
//   ・例外が出ない。Mac の入口 (MeltypeSession) は例外を握りつぶしてログ (Error) に書くだけなので、ログの Error も 0 件であること。
//   ・表示 (CompositionView) が壊れていない: 文節をつなぐと表示の文字になる、選んでいる文節・候補・予測の番号が範囲内、変換していないときは候補が無い。
//   ・Swift に渡す結果の JSON (SessionResult.ToJson) が読めて、中身が元の値と同じ。
//   ・Mac の入口では、本体が「消す」と言った文字が入力欄 (確定した文字を順に当てた文字列) の末尾にある。
// 外れたら、設定の名前・種・打鍵の並び (と縮めた並びとその外れ) を出す。KeyFuzz097Tests.Replay で同じ並びを打ち直せる。
// あわせて、変換中・予測・文節の区切りなどの状態まで打鍵が届いたかを数え、届いていなければ外す (入口で跳ね返されたまま通るテストにしない)。
// 時間で振る舞いが変わる所 (確定の直後の何秒以内など) があるので、同じ並びでも通る道が変わることはある。

using System.Globalization;
using System.Text;
using System.Text.Json;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

internal static class KeyFuzz097Tests
{
    /// <summary>種ごとの打鍵の数 (語は 1 つと数える)。CI の時間を大きく増やさないよう小さめ (全体で数秒の見込み。未計測)。</summary>
    private const int KeysPerSeed = 120;

    /// <summary>設定ごとの種の数。</summary>
    private const int SeedsPerSetup = 8;

    // ---- 打鍵 ----

    /// <summary>本体に送る 1 打鍵。Ch は Mac が渡す文字 (矢印・F キーは macOS の機能キーの文字 U+F7xx)。</summary>
    private readonly record struct Stroke(int Vk, char? Ch, bool Shift = false, bool Control = false);

    /// <summary>並びの 1 つ。Label は表示と打ち直しに使う名前 (英字・数字・記号はそのまま、特別なキーは Space・BS・S-Enter・C-z など)。</summary>
    private sealed record FuzzKey(string Label, Stroke[] Strokes);

    private static readonly Dictionary<string, Stroke> Specials = new(StringComparer.Ordinal)
    {
        ["Space"] = new(VirtualKeys.Space, ' '),
        ["BS"] = new(VirtualKeys.Back, '\u007f'),
        ["Enter"] = new(VirtualKeys.Return, '\r'),
        ["S-Enter"] = new(VirtualKeys.Return, '\r', Shift: true),
        ["Tab"] = new(VirtualKeys.Tab, '\t'),
        ["Esc"] = new(VirtualKeys.Escape, '\u001b'),
        ["Left"] = new(VirtualKeys.Left, '\uF702'),
        ["Right"] = new(VirtualKeys.Right, '\uF703'),
        ["Up"] = new(VirtualKeys.Up, '\uF700'),
        ["Down"] = new(VirtualKeys.Down, '\uF701'),
        ["S-Left"] = new(VirtualKeys.Left, '\uF702', Shift: true),
        ["S-Right"] = new(VirtualKeys.Right, '\uF703', Shift: true),
        ["F6"] = new(VirtualKeys.F6, '\uF709'),
        ["F7"] = new(VirtualKeys.F7, '\uF70A'),
        ["F8"] = new(VirtualKeys.F8, '\uF70B'),
        ["F9"] = new(VirtualKeys.F9, '\uF70C'),
        ["F10"] = new(VirtualKeys.F10, '\uF70D'),
        ["Del"] = new(0x2E, '\uF728'),
        ["C-z"] = new(0x5A, '\u001a', Control: true),
        ["C-j"] = new(0x4A, '\n', Control: true),
        ["C-k"] = new(0x4B, '\u000b', Control: true),
        ["C-l"] = new(0x4C, '\u000c', Control: true),
    };

    private static FuzzKey Special(string label) => new(label, [Specials[label]]);

    /// <summary>英字・数字・記号 (, . - /) の並び。1 文字ずつ打つ。</summary>
    private static FuzzKey Text(string text) => new(text, [.. text.Select(CharStroke)]);

    private static Stroke CharStroke(char c)
    {
        if (char.IsAsciiLetter(c)) return new(char.ToUpperInvariant(c), c, Shift: char.IsAsciiLetterUpper(c));
        if (char.IsAsciiDigit(c)) return new(c, c);
        return c switch
        {
            ',' => new(VirtualKeys.OemComma, c),
            '.' => new(VirtualKeys.OemPeriod, c),
            '-' => new(VirtualKeys.OemMinus, c),
            '/' => new(VirtualKeys.Oem2, c),
            _ => throw new ArgumentException($"打鍵の並びに使えない文字: {c}"),
        };
    }

    private static readonly string[] Words =
    [
        "kawa", "kyouha", "nihongo", "tanniwotoru", "kigoutou", "atsui", "hiruka", "konnnichiha", "shiteiru", "sushigatabetai",
        "google", "meeting", "github", "api", "update", "nn", "xtu", "wwww",
    ];

    private const string Vowels = "aiueo";
    private const string Consonants = "kstnhmyrwgzdbpjcfvlqxn";

    private static FuzzKey Letter(SplitMix random)
    {
        var c = random.Next(100) < 45 ? Vowels[random.Next(Vowels.Length)] : Consonants[random.Next(Consonants.Length)];
        if (random.Next(100) < 8) c = char.ToUpperInvariant(c);
        return Text(c.ToString());
    }

    /// <summary>打鍵の種類と重み。足したら <see cref="Generator_CoversEveryKeyAndIsDeterministic"/> が全部出ることを確かめる。</summary>
    private static readonly (int Weight, Func<SplitMix, FuzzKey> Make)[] Table =
    [
        (40, Letter),
        (8, r => Text(Words[r.Next(Words.Length)])),
        (3, r => Text(((char)('0' + r.Next(10))).ToString())),
        (2, r => Text(",.-/"[r.Next(4)].ToString())),
        (9, _ => Special("Space")),
        (6, _ => Special("BS")),
        (4, _ => Special("Enter")),
        (1, _ => Special("S-Enter")),
        (4, _ => Special("Tab")),
        (3, _ => Special("Esc")),
        (3, _ => Special("Left")),
        (3, _ => Special("Right")),
        (3, _ => Special("Up")),
        (3, _ => Special("Down")),
        (2, _ => Special("S-Left")),
        (2, _ => Special("S-Right")),
        (2, _ => Special("F6")),
        (2, _ => Special("F7")),
        (2, _ => Special("F8")),
        (2, _ => Special("F9")),
        (2, _ => Special("F10")),
        (1, _ => Special("Del")),
        (2, _ => Special("C-z")),
        (1, _ => Special("C-j")),
        (1, _ => Special("C-k")),
        (1, _ => Special("C-l")),
    ];

    private static readonly int TotalWeight = Table.Sum(t => t.Weight);

    /// <summary>種から決まる乱数 (SplitMix64)。.NET の Random の版に左右されず、どの環境でも同じ並びになる。</summary>
    private sealed class SplitMix(ulong seed)
    {
        private ulong _state = seed;

        private ulong NextUInt64()
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Next(int max) => (int)(NextUInt64() % (ulong)max);
    }

    /// <summary>設定の名前と種から乱数の種を作る (文字列の GetHashCode は実行ごとに変わるので使わない)。</summary>
    private static ulong SeedOf(string setup, int seed)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in setup)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return hash ^ ((ulong)seed * 0x9E3779B97F4A7C15UL);
    }

    private static List<FuzzKey> Generate(string setup, int seed, int length)
    {
        var random = new SplitMix(SeedOf(setup, seed));
        var keys = new List<FuzzKey>(length);
        for (var i = 0; i < length; i++)
        {
            var roll = random.Next(TotalWeight);
            foreach (var (weight, make) in Table)
            {
                if (roll < weight)
                {
                    keys.Add(make(random));
                    break;
                }
                roll -= weight;
            }
        }
        return keys;
    }

    private static string Format(IEnumerable<FuzzKey> keys) => string.Join(" ", keys.Select(k => k.Label));

    /// <summary>Format の逆。Space で区切った名前の並び (特別なキーの名前以外は、英字・数字・記号をそのまま打つ)。</summary>
    private static List<FuzzKey> Parse(string keys) =>
        [.. keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(token => Specials.ContainsKey(token) ? Special(token) : Text(token))];

    // ---- 打ち込む先 ----

    private interface IFuzzTarget
    {
        /// <summary>1 打鍵を送り、不変条件を確かめる。外れたら AssertionException (本体の例外はそのまま) を投げる。reach があれば、届いた状態を数える。</summary>
        void Send(Stroke stroke, Reach? reach);
    }

    private sealed record FuzzSetup(string Name, Func<IFuzzTarget> Create);

    /// <summary>候補の一覧 (Tab の格子や ↓ で見る)。読みの長さで 2〜24 個。</summary>
    private static IReadOnlyList<string> More(string reading)
    {
        if (reading.Length == 0) return [];
        var count = 2 + reading.Length * 7 % 23;
        return [.. Enumerable.Range(1, count).Select(i => reading + i.ToString(CultureInfo.InvariantCulture))];
    }

    /// <summary>予測候補。2 文字以上の読みで 3 つ。</summary>
    private static IReadOnlyList<string> Predict(string reading)
    {
        if (reading.Length < 2) return [];
        return [reading + "ます", reading + "でした", reading + "ください"];
    }

    /// <summary>テストの変換ボックス (CompositionTests.Keyboard: 関所 + 本体 + 偽の変換エンジン)。本体の例外はそのまま上がる。</summary>
    private sealed class KeyboardTarget(CompositionTests.Keyboard keyboard) : IFuzzTarget
    {
        public void Send(Stroke stroke, Reach? reach)
        {
            Press(keyboard, stroke);
            var view = keyboard.Host.View;
            CheckView(view);
            CheckJson(new SessionResult(true, [], view));
            reach?.See(view);
        }

        private static void Press(CompositionTests.Keyboard k, Stroke s)
        {
            if (s.Control)
            {
                k.Key(VirtualKeys.LControl);
                k.Press(s.Vk);
                k.Key(VirtualKeys.LControl, up: true);
            }
            else if (s.Ch is { } c && (char.IsAsciiLetterOrDigit(c) || c is ',' or '.' or '-' or '/'))
            {
                k.Type(c.ToString()); // 大文字は Shift を押して打つ (Keyboard.Type と同じ)
            }
            else if (s.Shift)
            {
                k.Host.PhysicalShift = true;
                k.Key(VirtualKeys.LShift);
                k.Press(s.Vk);
                k.Key(VirtualKeys.LShift, up: true);
                k.Host.PhysicalShift = false;
            }
            else k.Press(s.Vk);
        }
    }

    /// <summary>
    /// Mac の入口 (MeltypeSession)。Swift と同じく、変換ボックスが空のときだけキャレットの前の文字 (最大 20 文字) を渡す。
    /// 入力欄は文字列で代え、本体が返した確定 (消す文字数 + 入れる文字) を順に当て、アプリに渡した文字のキー (Space・Enter・BackSpace など) も当てる。
    /// </summary>
    private sealed class SessionTarget(MeltypeSession session) : IFuzzTarget
    {
        private string _doc = "";

        public void Send(Stroke stroke, Reach? reach)
        {
            var before = session.IsComposing ? null : _doc.Length > 20 ? _doc[^20..] : _doc;
            var version = Diagnostics.Log.Version;
            var result = session.HandleKey(stroke.Vk, stroke.Ch, stroke.Shift, stroke.Control, false, false, before);
            if (SwallowedSince(version) is { } swallowed) throw new AssertionException("本体が例外を握りつぶした (MeltypeSession.Safely のログ): " + swallowed);
            CheckView(result.View);
            CheckJson(result);
            Apply(result, stroke);
            reach?.See(result);
        }

        private void Apply(SessionResult result, Stroke stroke)
        {
            foreach (var edit in result.Commits)
            {
                Assert.True(edit.DeleteBefore >= 0, $"消す文字数が負: {edit}");
                if (edit.DeleteBefore > 0)
                {
                    Assert.True(_doc.Length >= edit.DeleteBefore && (edit.Original is null || _doc.EndsWith(edit.Original, StringComparison.Ordinal)),
                        $"消す文字が入力欄と違う: 入力欄の末尾={Cut(_doc.Length > 20 ? _doc[^20..] : _doc)} edit={edit}");
                    _doc = _doc[..^edit.DeleteBefore];
                }
                _doc += edit.Text;
            }
            // アプリに渡したキーは、アプリが処理する (確定を入れた後で)。Ctrl つきはアプリの操作なので入力欄は変えない (何もしないアプリとみなす)。
            if (result.Consumed || stroke.Control) return;
            switch (stroke.Ch)
            {
                case '\u007f':
                    if (_doc.Length > 0) _doc = _doc[..^(_doc.Length >= 2 && char.IsLowSurrogate(_doc[^1]) && char.IsHighSurrogate(_doc[^2]) ? 2 : 1)];
                    break;
                case '\r':
                    _doc += "\n";
                    break;
                case { } c when !char.IsControl(c) && c is not (>= '\uF700' and <= '\uF8FF'):
                    _doc += c;
                    break;
            }
        }
    }

    /// <summary>version の後にログへ書かれた Error (MeltypeSession.Safely が例外を握りつぶしたときに書く) の最初の 1 件。無ければ null。</summary>
    private static string? SwallowedSince(long version)
    {
        var written = Diagnostics.Log.Version - version;
        if (written <= 0) return null;
        var error = Diagnostics.Log.Snapshot().TakeLast((int)Math.Min(written, int.MaxValue))
            .Where(e => e.Level == Diagnostics.LogLevel.Error).Select(e => e.Message).FirstOrDefault();
        return error is null ? null : string.Join("\n", error.Split('\n').Take(6));
    }

    private static readonly FuzzSetup[] ControllerSetups =
    [
        new("default", () => new KeyboardTarget(new CompositionTests.Keyboard(moreCandidates: More, predictions: Predict))),
        new("grid-tok", () => new KeyboardTarget(new CompositionTests.Keyboard(moreCandidates: More, predictions: Predict)
        {
            TabGrid = true, TokMode = true, DeleteClauseOnBackspace = true, DownSelectsPrediction = true, EscStepsBack = true,
        })),
        new("continue-live", () => new KeyboardTarget(new CompositionTests.Keyboard(live: true, moreCandidates: More, predictions: Predict)
        {
            Continue = true, TabConversion = true, TypeDigits = true, CtrlKeys = true, AlphanumericKeyStartsAsTyped = true,
            EnterCommitsAsShown = true, SpaceAroundEnglish = true,
        })),
    ];

    private static MeltypeSession MacSession(bool extra) => new(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions
    {
        History = new ConversionHistory(null),
        Languages = new LanguageMemory(null),
        TranslationHistory = new TranslationHistory(null),
        MoreCandidates = More,
        Predictions = Predict,
        TabGrid = () => extra,
        ToggleLastWordCtrlKeys = () => extra,
        DoubleSpaceToJapanese = () => extra,
        ContinueAfterConversion = () => extra,
        DeleteClauseOnBackspace = () => extra,
    }, () => new Settings());

    private static readonly FuzzSetup[] SessionSetups =
    [
        new("mac-default", () => new SessionTarget(MacSession(extra: false))),
        new("mac-extra", () => new SessionTarget(MacSession(extra: true))),
    ];

    // ---- 不変条件 ----

    /// <summary>表示が壊れていないか。どれも本体の作り方 (CompositionController.UpdateView) から必ず成り立つはずのもの。</summary>
    private static void CheckView(CompositionView? view)
    {
        if (view is null) return;
        var shown = Describe(view);
        if (view.Clauses is { } clauses) Assert.Equal(view.Text, string.Concat(clauses), "文節をつなぐと表示の文字になる " + shown);
        if (view.Converting)
        {
            Assert.True(view.Clauses is { Count: > 0 }, "変換中は文節がある " + shown);
            Assert.True(view.SelectedClause >= 0 && view.SelectedClause < view.Clauses!.Count, "選んでいる文節の番号が範囲内 " + shown);
            Assert.True(view.SelectedIndex >= 0 && view.SelectedIndex < view.Candidates.Count, "選んでいる候補の番号が範囲内 " + shown);
            Assert.Equal(-1, view.SelectedPrediction, "変換中は予測を選んでいない " + shown);
        }
        else
        {
            Assert.Equal(-1, view.SelectedIndex, "変換していないときは候補を選んでいない " + shown);
            Assert.Equal(0, view.Candidates.Count, "変換していないときは候補が無い " + shown);
            Assert.Equal(-1, view.SelectedClause, "変換していないときは文節を選んでいない " + shown);
            Assert.True(!view.Grid, "変換していないときは格子にしない " + shown);
            Assert.True(view.SelectedPrediction >= -1 && view.SelectedPrediction < (view.Predictions?.Count ?? 0), "選んでいる予測の番号が範囲内 " + shown);
        }
        Assert.True(view.Caret >= -1 && view.Caret <= view.Text.Length, "打つ位置が表示の範囲内 " + shown);
    }

    private static string Describe(CompositionView view) =>
        $"(表示: text={Cut(view.Text)} converting={view.Converting} selectedIndex={view.SelectedIndex}/{view.Candidates.Count} " +
        $"clauses={(view.Clauses is { } c ? string.Join("|", c) : "null")} selectedClause={view.SelectedClause} " +
        $"selectedPrediction={view.SelectedPrediction}/{view.Predictions?.Count ?? 0} grid={view.Grid} caret={view.Caret})";

    /// <summary>Swift に渡す JSON が読めて、中身が元の値と同じか。</summary>
    private static void CheckJson(SessionResult result)
    {
        var json = result.ToJson();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (Exception ex)
        {
            throw new AssertionException($"結果の JSON が読めない: {ex.GetType().Name}: {ex.Message} / {Cut(json)}");
        }
        using (document)
        {
            var root = document.RootElement;
            Assert.Equal(result.Consumed, root.GetProperty("consumed").GetBoolean(), "JSON の consumed");
            var commits = root.GetProperty("commits");
            Assert.Equal(result.Commits.Count, commits.GetArrayLength(), "JSON の確定の数");
            for (var i = 0; i < result.Commits.Count; i++)
            {
                Assert.Equal(result.Commits[i].Text, commits[i].GetProperty("text").GetString(), "JSON の確定の文字");
                Assert.Equal(result.Commits[i].DeleteBefore, commits[i].GetProperty("deleteBefore").GetInt32(), "JSON の消す文字数");
            }
            var view = root.GetProperty("view");
            if (result.View is not { } shown)
            {
                Assert.True(view.ValueKind == JsonValueKind.Null, "表示が無いときは view が null");
                return;
            }
            Assert.Equal(shown.Text, view.GetProperty("text").GetString(), "JSON の text");
            Assert.Equal(shown.Converting, view.GetProperty("converting").GetBoolean(), "JSON の converting");
            Assert.Equal(shown.SelectedIndex, view.GetProperty("selectedIndex").GetInt32(), "JSON の selectedIndex");
            Assert.Equal(shown.SelectedClause, view.GetProperty("selectedClause").GetInt32(), "JSON の selectedClause");
            Assert.Equal(shown.Candidates.Count, view.GetProperty("candidates").GetArrayLength(), "JSON の候補の数");
            Assert.Equal(shown.Clauses?.Count ?? 0, view.GetProperty("clauses").GetArrayLength(), "JSON の文節の数");
            Assert.Equal(shown.Predictions?.Count ?? 0, view.GetProperty("predictions").GetArrayLength(), "JSON の予測の数");
            Assert.Equal(shown.SelectedPrediction, view.GetProperty("selectedPrediction").GetInt32(), "JSON の selectedPrediction");
        }
    }

    private static string Cut(string text) => text.Length > 120 ? text[..120] + "…" : text;

    // ---- 届いた状態 ----
    // ファズが入口で跳ね返されていないか (例: 変換中・格子・予測に一度も入らずに通っていないか) を数える。不変条件の確かめとは別。

    private enum Reached { Converting, Grid, Prediction, Clauses, Retype, Toggle, DeleteBefore }

    private static readonly string[] ReachedNames = ["変換中", "格子", "予測を選んだ状態", "文節が 2 つ以上の変換中", "打ち直し", "確定後の直し", "消す文字数が 1 以上の確定"];

    /// <summary>状態ごとに、その状態の表示・結果を見た打鍵の数。</summary>
    private sealed class Reach
    {
        private readonly int[] _counts = new int[ReachedNames.Length];

        public int this[Reached state] => _counts[(int)state];

        public void See(CompositionView? view)
        {
            if (view is null) return;
            if (view.Converting) _counts[(int)Reached.Converting]++;
            if (view.Grid) _counts[(int)Reached.Grid]++;
            if (view.SelectedPrediction >= 0) _counts[(int)Reached.Prediction]++;
            if (view.Converting && view.Clauses is { Count: >= 2 }) _counts[(int)Reached.Clauses]++;
            if (view.Caret >= 0) _counts[(int)Reached.Retype]++;
        }

        public void See(SessionResult result)
        {
            See(result.View);
            if (result.Toggle) _counts[(int)Reached.Toggle]++;
            if (result.Commits.Any(c => c.DeleteBefore > 0)) _counts[(int)Reached.DeleteBefore]++;
        }

        /// <summary>その状態に届いていなければ外す。</summary>
        public void Expect(Reached state, string where) =>
            Assert.True(this[state] > 0, $"{where}: {ReachedNames[(int)state]}まで届いていない {this}");

        public override string ToString() =>
            "(届いた打鍵の数: " + string.Join("・", ReachedNames.Select((name, i) => $"{name} {_counts[i]}")) + ")";
    }

    // ---- 走らせる ----

    /// <summary>並びを打ち、最初に外れた所の説明を返す (外れなければ null)。failedAt は外れた打鍵の番号 (0 から)。reach があれば、届いた状態を数える。</summary>
    private static string? RunSequence(FuzzSetup setup, IReadOnlyList<FuzzKey> keys, out int failedAt, Reach? reach = null)
    {
        var target = setup.Create();
        for (var i = 0; i < keys.Count; i++)
        {
            foreach (var stroke in keys[i].Strokes)
            {
                try
                {
                    target.Send(stroke, reach);
                }
                catch (Exception ex)
                {
                    failedAt = i;
                    return ex is AssertionException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}\n{string.Join("\n", (ex.StackTrace ?? "").Split('\n').Take(6))}";
                }
            }
        }
        failedAt = -1;
        return null;
    }

    /// <summary>外れた並びを、外れたまま短くする (1 つずつ抜いてみる。打ち直しは最大 150 回)。</summary>
    private static List<FuzzKey> Shrink(FuzzSetup setup, List<FuzzKey> keys)
    {
        var budget = 150;
        var i = keys.Count - 2;
        while (i >= 0 && budget-- > 0)
        {
            if (i < keys.Count)
            {
                var candidate = keys.Where((_, j) => j != i).ToList();
                if (RunSequence(setup, candidate, out var at) is not null) keys = candidate.Take(at + 1).ToList();
            }
            i--;
        }
        return keys;
    }

    /// <summary>設定ごとに種を替えて打ち、外れをまとめて報告する。外れが無ければ、届いた状態の数を返す (縮める打ち直しは数えない)。</summary>
    private static Reach RunAll(IEnumerable<FuzzSetup> setups)
    {
        var reach = new Reach();
        var failures = new List<string>();
        foreach (var setup in setups)
        {
            for (var seed = 1; seed <= SeedsPerSetup && failures.Count < 5; seed++)
            {
                var keys = Generate(setup.Name, seed, KeysPerSeed);
                if (RunSequence(setup, keys, out var at, reach) is not { } message) continue;
                var failing = keys.Take(at + 1).ToList();
                var shortest = Shrink(setup, failing);
                // 縮めた並びは、元とは別の外れを再現していることがある (1 つ抜くと別の所で外れる)。打ち直して、その外れも出す。
                var shortMessage = RunSequence(setup, shortest, out _) ?? "(打ち直したら外れなかった。時間で通る道が変わったのかもしれない)";
                var report = new StringBuilder();
                report.Append($"設定 {setup.Name} 種 {seed} の {at + 1} 打目で外れた: {message}\n");
                report.Append($"  打鍵 ({failing.Count} 個): {Format(failing)}\n");
                report.Append($"  縮めた打鍵 ({shortest.Count} 個): {Format(shortest)}\n");
                report.Append($"  縮めた並びの外れ: {shortMessage}\n");
                report.Append($"  打ち直し: KeyFuzz097Tests.Replay(\"{setup.Name}\", \"{Format(shortest)}\")");
                failures.Add(report.ToString());
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        return reach;
    }

    private static FuzzSetup SetupNamed(string name) => ControllerSetups.Concat(SessionSetups).Single(s => s.Name == name);

    /// <summary>並び (Format の形) を打ち直す。外れたらその説明、外れなければ null (調べる用。見つかった並びは Regressions に残す)。</summary>
    internal static string? Replay(string setupName, string keys) =>
        RunSequence(SetupNamed(setupName), Parse(keys), out _);

    /// <summary>
    /// 手で選んだ並び (格子・トグル・Ctrl+Z・文節の伸び縮み・打ち直しが絡むもの)。ファズで外れた並びもここに足して残す。
    /// Expect = その並びで届くはずの状態 (届かなければ外れ)。ランダムな並びでは確実に届くと言えない状態 (格子・打ち直し・確定後の直し・消す確定) は、ここで確かめる。
    /// </summary>
    private static readonly (string Setup, string Keys, Reached[] Expect)[] Regressions =
    [
        // kawa Space で変換 (川)、Tab で格子 (TabGrid)
        ("grid-tok", "kawa Space Tab Down Right S-Right Tab F7 Esc BS Enter", [Reached.Converting, Reached.Grid]),
        // 単位を|取る の 2 文節、Tab で格子
        ("grid-tok", "tanniwotoru Space Right S-Left Tab Up Up BS ka Space Down Enter", [Reached.Converting, Reached.Clauses, Reached.Grid]),
        ("continue-live", "kyouha Space ta S-Left Left 12 Space Enter C-z", [Reached.Converting]),
        // 日本語 を確定した直後の F10 で nihongo に直す (入力欄の 日本語 を消して置き換える)
        ("mac-extra", "nihongo Space Enter F10 F6 C-z google Space Space Space kawa Space Tab Del Esc Esc", [Reached.Converting, Reached.Toggle, Reached.DeleteBefore]),
        // かわ の Tab で予測を選ぶ
        ("mac-default", "kawa Tab Tab Down Enter api F9 F9 F10 C-k Space C-l BS BS BS BS BS", [Reached.Prediction]),
        // え|、|知らん の真ん中を Shift+→ (ATOK スタイルの文節の移動) で選び、BackSpace で消して打ち直す (DeleteClauseOnBackspaceTests と同じ文)
        ("grid-tok", "e,shiran Space S-Right BS ka Space Enter", [Reached.Converting, Reached.Clauses, Reached.Retype]),
    ];

    // ---- テスト ----

    // ランダムな並びで確かめる「届いた」は、今の 5 設定 × 8 種 × 120 打鍵で確実に届くと見込めるものだけ (変えたら見直す)。
    // 格子・打ち直し・確定後の直し・消す確定は、ランダムでは届く並びが少なく確実と言えないので、Regressions の手で選んだ並びで確かめる。

    [Test]
    public static void Controller_RandomKeys_NoExceptionAndViewStaysConsistent()
    {
        var reach = RunAll(ControllerSetups);
        reach.Expect(Reached.Converting, "ランダムな並び");
        reach.Expect(Reached.Prediction, "ランダムな並び");
        reach.Expect(Reached.Clauses, "ランダムな並び");
    }

    [Test]
    public static void MacSession_RandomKeys_NoSwallowedExceptionAndJsonReadable()
    {
        var reach = RunAll(SessionSetups);
        reach.Expect(Reached.Converting, "ランダムな並び");
    }

    [Test]
    public static void Regressions_StillHold()
    {
        var failures = new List<string>();
        foreach (var (setup, keys, expected) in Regressions)
        {
            var reach = new Reach();
            var message = RunSequence(SetupNamed(setup), Parse(keys), out _, reach);
            if (message is null)
            {
                foreach (var state in expected.Where(s => reach[s] == 0))
                    message = (message is null ? "" : message + "\n  ") + $"{ReachedNames[(int)state]}まで届いていない {reach}";
            }
            if (message is not null) failures.Add($"{setup}: {keys}\n  {message}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Test]
    public static void Generator_CoversEveryKeyAndIsDeterministic()
    {
        // 同じ種なら同じ並び (環境によらない乱数)
        Assert.Equal(Format(Generate("default", 3, KeysPerSeed)), Format(Generate("default", 3, KeysPerSeed)), "同じ種なら同じ並び");
        Assert.True(Format(Generate("default", 3, KeysPerSeed)) != Format(Generate("default", 4, KeysPerSeed)), "種が違えば違う並び");
        // テストで打つ並びに、特別なキーがすべて出てくる (F6〜F10・Ctrl+Z などを打たずに通っていない)
        var labels = ControllerSetups.Concat(SessionSetups)
            .SelectMany(s => Enumerable.Range(1, SeedsPerSetup).SelectMany(seed => Generate(s.Name, seed, KeysPerSeed)))
            .Select(k => k.Label).ToHashSet(StringComparer.Ordinal);
        var missing = Specials.Keys.Where(k => !labels.Contains(k)).ToList();
        Assert.True(missing.Count == 0, "打っていないキー: " + string.Join(", ", missing));
        Assert.True(labels.Any(l => l.Length > 1 && l.All(char.IsAsciiLetterLower)), "語も打つ");
        Assert.True(labels.Any(l => l.Length == 1 && char.IsAsciiLetterUpper(l[0])), "大文字 (Shift) も打つ");
        Assert.True(labels.Any(l => l.Length == 1 && char.IsAsciiDigit(l[0])), "数字も打つ");
        // 書き出した並びを読み直すと同じ打鍵になる (打ち直しに使う)
        var keys = Generate("mac-extra", 5, KeysPerSeed);
        var parsed = Parse(Format(keys));
        Assert.True(keys.Count == parsed.Count && keys.Zip(parsed).All(p => p.First.Strokes.SequenceEqual(p.Second.Strokes)), "Format と Parse の往復");
    }

    /// <summary>確かめる仕組み自体が、壊れたものを外れとして拾えること (拾えないと、ファズが何も見ていなくても通ってしまう)。</summary>
    [Test]
    public static void Checks_CatchBrokenViewAndSwallowedException()
    {
        CheckView(new CompositionView("川", ["川", "河"], 1, true, "", ["川"], 0)); // 正しい表示は通る
        Assert.True(Fails(() => CheckView(new CompositionView("かわ", ["川"], 3, true, "", ["かわ"], 0))), "候補の番号が範囲の外なら外れる");
        Assert.True(Fails(() => CheckView(new CompositionView("かわ", ["川"], 0, true, "", ["川"], 0))), "文節をつないだ文字と表示が違えば外れる");
        Assert.True(Fails(() => CheckView(new CompositionView("かわ", [], -1, false, "", Predictions: ["かわいい"], SelectedPrediction: 1))), "予測の番号が範囲の外なら外れる");

        // 変換エンジンが例外を投げると、MeltypeSession は握りつぶしてログに書く。それをファズの外れとして拾う。
        var throwing = new FuzzSetup("throwing", () => new SessionTarget(new MeltypeSession(CompositionTests.Detector, new ThrowingConverter(), new CompositionOptions(), () => new Settings())));
        var failure = RunSequence(throwing, Parse("kawa Space Enter"), out _);
        Assert.True(failure is not null && failure.Contains("握りつぶした", StringComparison.Ordinal), "握りつぶした例外を拾う: " + (failure ?? "外れなかった"));
    }

    private static bool Fails(Action check)
    {
        try
        {
            check();
            return false;
        }
        catch (AssertionException)
        {
            return true;
        }
    }

    private sealed class ThrowingConverter : IKanjiConverter
    {
        public string? Convert(string hiragana) => throw new InvalidOperationException("要件 097 の検査用の例外");

        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null) => throw new InvalidOperationException("要件 097 の検査用の例外");
    }
}
