// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 103 (改善案 Q1): 1 打鍵あたりの割り当ての予算を CI で見る。
/// 偽の変換エンジン (CompositionTests.Keyboard) で決まった文を打ち、そのスレッドが割り当てたバイト数 (GC.GetAllocatedBytesForCurrentThread) を測る。
/// 時間と違って、割り当ては CI の機械の速さや混み具合でほとんどぶれない。
/// 文書: docs/requirements/103-alloc-budget.md
/// </summary>
internal static class AllocBudget103Tests
{
    /// <summary>
    /// 1 打鍵あたりの割り当ての予算 (バイト。決まった文の全体の平均)。
    /// 最初の版は、コードを読んで見積もった値 (約 50 KB/打鍵) の 3 倍を丸めた仮の値。CI の 1 回目の実測 (テストの出力の行) を見て、
    /// 実測の 1.5〜2 倍に詰める (要件定義書の「記録」)。割り当てを減らす変更が入ったら、そのつど詰め直してよい。
    /// 上げるのは、割り当てが増える理由を PR に書いたときだけ。
    /// </summary>
    internal const long BudgetBytesPerKey = 160 * 1024;

    /// <summary>
    /// 1 打鍵あたりの割り当ての下限 (バイト)。これを下回るなら、測り方が壊れているか、打鍵を処理していない。
    /// 査読でコードを読んだ見積もりは 1 打鍵 15〜40 KB なので、1 KB は十分に下。
    /// </summary>
    private const long MinBytesPerKey = 1024;

    /// <summary>わざと割り当てた分の差 (wasteful − baseline) が、わざと割り当てた量からずれてよい割合 (±10%)。</summary>
    private const double WasteTolerance = 0.10;

    /// <summary>測る前に、同じ文を打つ回数 (遅延の読み込み・静的な表・JIT の段階の切り替えを済ませる)。</summary>
    private const int WarmUpRounds = 3;

    /// <summary>予算超えを確かめるテストで、1 打鍵ごとにわざと足す割り当て (予算の 2 倍)。</summary>
    private const long WastePerKey = 2 * BudgetBytesPerKey;

    /// <summary>打つ文。Keys の 1 文字が 1 打鍵 (' ' = Space、'\n' = Enter、'\b' = BackSpace)。大文字は使わない (Shift の打鍵が混ざるため)。</summary>
    /// <param name="Live">ライブ変換で打つか。</param>
    /// <param name="Keys">打つキー。</param>
    /// <param name="Expected">確定した文字列を | でつないだもの。既存のテストで確かめてある形だけ書き、ほかは null (確定して閉じたことだけ確かめる)。</param>
    private sealed record Script(bool Live, string Keys, string? Expected);

    private static readonly Script[] Scripts =
    [
        // ローマ字の日本語 → Enter で確定 (CompositionTests.Romaji_IsShownAsKanaAndCommittedWithEnter)
        new(false, "konnnichiha\n", "こんにちは"),
        // 日本語の中の英単語
        new(false, "kyouhagoogledekensaku\n", null),
        new(false, "githubnipush\n", null),
        // Space で文節に区切って変換 → Enter で確定
        new(false, "tanniwotoru \n", null),
        // BackSpace で 1 音消してから変換 → 確定
        new(false, "nihongoo\b \n", null),
        // 英単語 + Space (空白つきで確定) (CompositionTests.Space_OnEnglish_CommitsWithSpace)
        new(false, "hello world\n", "hello |world"),
        // ライブ変換 (1 打鍵ごとに変換する) (CompositionTests の LiveConversion の例と同じ)
        new(true, "kyouhagoogledekensaku\n", "今日はgoogleで検索"),
    ];

    /// <summary>測った値。Bytes は全部の文の合計、Keys は打鍵の合計。</summary>
    internal sealed record Measurement(long Bytes, int Keys, IReadOnlyList<(string Keys, long Bytes)> PerScript)
    {
        public double BytesPerKey => Keys == 0 ? 0 : (double)Bytes / Keys;
    }

    /// <summary>
    /// 決まった文を、文ごとに新しい Keyboard で打って割り当てを測る。Keyboard を作る分は測る区間の外。
    /// <paramref name="extra"/> は、文を打った直後に測る区間の中で、その文の打鍵の数を渡して呼ぶ (予算超えを確かめるテストだけが使う)。
    /// </summary>
    private static Measurement Measure(Action<int>? extra = null)
    {
        var perScript = new List<(string, long)>();
        long total = 0;
        var keys = 0;
        foreach (var script in Scripts)
        {
            var k = new CompositionTests.Keyboard(live: script.Live);
            var before = GC.GetAllocatedBytesForCurrentThread();
            k.Type(script.Keys);
            extra?.Invoke(script.Keys.Length);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

            var name = Show(script.Keys) + (script.Live ? " (ライブ変換)" : "");
            if (script.Expected is { } expected) Assert.Equal(expected, string.Join("|", k.Host.Output), $"「{name}」の確定");
            Assert.True(k.Host.Output.Count > 0 && k.Showing is null,
                $"「{name}」を打ち終えたら確定して変換ボックスを閉じている (確定 {k.Host.Output.Count} 件 / 表示 {k.Showing ?? "なし"})");
            perScript.Add((name, bytes));
            total += bytes;
            keys += script.Keys.Length;
        }
        return new Measurement(total, keys, perScript);
    }

    /// <summary>予算を超えていれば理由の文、超えていなければ null。ちょうど予算は通す。</summary>
    internal static string? OverBudget(Measurement measured, long budgetPerKey) =>
        measured.Bytes > budgetPerKey * measured.Keys
            ? $"1 打鍵あたりの割り当て {measured.BytesPerKey:N0} B が予算 {budgetPerKey:N0} B を超えた (合計 {measured.Bytes:N0} B / {measured.Keys} 打鍵)。" +
              "割り当てを減らすか、増える理由を PR に書いて AllocBudget103Tests.BudgetBytesPerKey を上げる"
            : null;

    /// <summary>出力用: 打鍵の制御文字を見える形にする。</summary>
    private static string Show(string keys) => keys.Replace(" ", "␣").Replace("\n", "⏎").Replace("\b", "⌫");

    private static void Print(string label, Measurement measured)
    {
        Console.WriteLine($"        割り当て ({label}): 合計 {measured.Bytes:N0} B / {measured.Keys} 打鍵 = 1 打鍵 {measured.BytesPerKey:N0} B (予算 {BudgetBytesPerKey:N0} B)");
        foreach (var (keys, bytes) in measured.PerScript)
        {
            Console.WriteLine($"          {keys}: {bytes:N0} B");
        }
    }

    [Test]
    public static void TypingScripts_AllocationPerKeyWithinBudget()
    {
        for (var i = 0; i < WarmUpRounds; i++) Measure();
        // 2 回測って両方を出す (ぶれの大きさを CI の出力で見られるように)。予算は大きいほうで見る。
        var first = Measure();
        var second = Measure();
        Print("1 回目", first);
        Print("2 回目", second);
        var worse = first.Bytes >= second.Bytes ? first : second;
        Assert.True(worse.Bytes >= MinBytesPerKey * worse.Keys,
            $"割り当てを測れている: 1 打鍵 {worse.BytesPerKey:N0} B が下限 {MinBytesPerKey:N0} B 以上 (下回るなら測り方が壊れているか、打鍵を処理していない)");
        var over = OverBudget(worse, BudgetBytesPerKey);
        Assert.True(over is null, over ?? "");
    }

    [Test]
    public static void BudgetCheck_DetectsDeliberateExtraAllocation()
    {
        for (var i = 0; i < WarmUpRounds; i++) Measure(); // 暖機
        // 同じ文で、わざと割り当てない基準を測る
        var baseline = Measure();
        // 1 打鍵ごとに予算の 2 倍をわざと割り当てる。測った値にその分が入り、予算超えとして見つかること。
        var wasteful = Measure(static keys => Allocate(keys * WastePerKey));
        var waste = wasteful.Keys * WastePerKey;
        Assert.True(wasteful.Bytes >= waste,
            $"わざと割り当てた分 ({waste:N0} B) が測った値 ({wasteful.Bytes:N0} B) に入っている");
        // 足し算になっている: 基準との差が、わざと割り当てた分の ±10% に入る (二重に数える・数え漏らすなら外れる)
        var added = wasteful.Bytes - baseline.Bytes;
        Assert.True(Math.Abs(added - waste) <= waste * WasteTolerance,
            $"基準との差 ({added:N0} B = {wasteful.Bytes:N0} − {baseline.Bytes:N0}) が、わざと割り当てた分 ({waste:N0} B) の ±{WasteTolerance:P0} に入る");
        Assert.True(OverBudget(wasteful, BudgetBytesPerKey) is not null, "わざと割り当てた分を予算超えとして見つける");

        // 境目: ちょうど予算は通り、1 B でも超えたら落ちる
        Assert.True(OverBudget(new Measurement(100 * 10, 10, []), 100) is null, "ちょうど予算は通る");
        Assert.True(OverBudget(new Measurement(100 * 10 + 1, 10, []), 100) is not null, "1 B でも超えたら予算超え");
        Assert.True(OverBudget(new Measurement(0, 0, []), 100) is null, "打鍵 0・割り当て 0 は予算超えにしない");
    }

    /// <summary>わざと割り当てた配列の置き場 (使わない配列の割り当てを JIT が省けないように、静的なフィールドに入れる)。</summary>
    private static object? _sink;

    /// <summary>
    /// 少なくとも <paramref name="bytes"/> バイトを割り当てる。GetAllocatedBytesForCurrentThread は大きなオブジェクトのヒープ (LOH) も数えるが、
    /// ふつうの打鍵の割り当てに近い形にするため 32 KB に分ける。
    /// </summary>
    private static void Allocate(long bytes)
    {
        const int Chunk = 32 * 1024;
        for (long done = 0; done < bytes; done += Chunk) _sink = new byte[Chunk];
        GC.KeepAlive(_sink);
        _sink = null;
    }
}
