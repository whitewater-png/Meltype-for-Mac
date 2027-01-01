// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Diagnostics;
using Meltype.Composition;
using Meltype.Config;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 測る口 (要件 190): 変換の候補を 1 つ動かす (↓) たびに、Core がキーを受け取ってから結果の JSON を作り終えるまでの時間。
///   dotnet run -c Release --project src/Meltype.Core.Tests -- --time-candidates
/// 意味の辞書は同梱の本物、変換エンジンはテスト用の偽物 (候補は下の決まった語)。画面に描く時間・漢字に変換する時間は入らない。
/// </summary>
internal static class CandidateTiming
{
    private const int Warmup = 2000, Samples = 5000;

    // 意味の辞書に載っている語・助詞の付いた語・載っていない語を混ぜる (長く一致する語から順に引くので、助詞付きのほうが手間がかかる)。
    private static readonly string[] Words =
    [
        "交渉", "高尚", "考証", "公証", "口承", "公称", "校章", "鉱床", "高唱", "哄笑", "工匠", "行賞", "厚相", "好尚", "公傷",
        "高校", "後悔", "公開", "航海", "公海", "更改", "紅海", "公会", "講会", "構成", "公正", "後世", "校正", "攻勢", "恒星",
        "厚生", "更生", "硬性", "後生", "抗生", "講習", "公衆", "口臭", "甲州", "講師", "行使", "公使", "格子", "孔子", "子牛",
        "公私", "工事", "後者", "校舎", "公社", "降車", "巧者", "講義", "抗議", "広義", "厚誼", "高技", "公儀", "工芸", "光景",
    ];

    public static void Run()
    {
        Console.WriteLine($"候補を 1 つ動かしてから JSON を作り終えるまで ({Samples} 回。マイクロ秒)");
        // 1 回目は捨てる (最初に測る条件だけ、実行時のコンパイルの分が遅く出るため)。
        foreach (var print in new[] { false, true })
            foreach (var particle in new[] { "", "を" })
                foreach (var count in new[] { 9, 60 })
                    foreach (var show in new[] { false, true })
                        Measure(count, show, particle, print);
    }

    private static void Measure(int count, bool show, string particle, bool print)
    {
        // 候補には、かな・カタカナ・英字も足される。全部で count 件になるように、渡す語の数を決める。
        var extra = Start(0, show, particle, out _);
        var session = Start(count - extra.Candidates.Count, show, particle, out var current);
        var ticks = new long[Samples];
        var bytes = 0;
        for (var i = -Warmup; i < Samples; i++)
        {
            var start = Stopwatch.GetTimestamp();
            bytes = current.HandleKey(VirtualKeys.Down, null, false, false, false, false).ToJson().Length;
            if (i >= 0) ticks[i] = Stopwatch.GetTimestamp() - start;
        }
        if (!print) return;
        Array.Sort(ticks);
        double At(double share) => ticks[(int)((Samples - 1) * share)] * 1_000_000.0 / Stopwatch.Frequency;
        Console.WriteLine($"  候補 {session.Candidates.Count,2} 件{(particle.Length > 0 ? " (助詞付き)" : "")}・意味 {(show ? "ON " : "OFF")}: 中央値 {At(0.5):F1}　95% {At(0.95):F1}　JSON {bytes} 文字");
    }

    private static CompositionView Start(int words, bool show, string particle, out MeltypeSession session)
    {
        session = new MeltypeSession(CompositionTests.Detector, new CompositionTests.FakeConverter(), new CompositionOptions
        {
            Meanings = MeaningDictionary.Load(),
            Translations = TranslationDictionary.Load(),
            MoreCandidates = _ => Words.Take(words).Select(w => w + particle).ToList(),
            CandidateMeanings = () => show,
        }, () => new Settings());
        SessionResult? last = null;
        foreach (var c in "kousyou" + (particle.Length > 0 ? "wo" : "") + " ")
            last = session.HandleKey(c == ' ' ? VirtualKeys.Space : char.ToUpperInvariant(c), c == ' ' ? null : c, false, false, false, false);
        return last!.View!;
    }
}
