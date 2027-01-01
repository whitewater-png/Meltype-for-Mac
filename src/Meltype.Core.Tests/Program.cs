// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// OS に依存しない部分 (Meltype.Core) のテスト。Windows 以外 (Mac・Linux) でも動く。
///   dotnet run --project src/Meltype.Core.Tests                 … すべてのテスト
///   dotnet run --project src/Meltype.Core.Tests -- Composition  … 名前に一致するテストだけ
///   dotnet run --project src/Meltype.Core.Tests -- --eval       … 品質テストの正解率と外れた例
///   dotnet run --project src/Meltype.Core.Tests -- --expect-all eval/cases out.json … 正解表 (eval/cases/*.tsv) の判定結果
///   dotnet run --project src/Meltype.Core.Tests -- --explain konnichiwa hello … 1 文字ずつの判定理由
///   dotnet run --project src/Meltype.Core.Tests -- --repro nihongowohanasu [enter|space|none] … 打ってみた結果の JSON (語を渡さなければ、標準入力から 1 行に 1 つ読む)
///   dotnet run -c Release --project src/Meltype.Core.Tests -- --time-candidates … 候補を 1 つ動かしたときに JSON を作り終えるまでの時間 (要件 190)
///   dotnet run --project src/Meltype.Core.Tests -- --self-check   … テストランナー自身の検査 (取りこぼしが FAIL になるか)
/// Windows では src/Meltype.Tests から実行すると、Windows のスペルチェッカーを使い、Windows 専用のテストもまとめて流す。
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        // 保存場所 (設定・学習・辞書) は、利用者の本物のフォルダーではなく一時フォルダーにする。MeltypeSession.CreateDefault を通すテスト (要件 072 の共有の確認) が、
        // 本物の学習データに触らないため。AppPaths は最初に使われたときに環境変数を読むので、何よりも先に決める。すでに指定があればそれに従う。
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MELTYPE_DATA_DIR")))
            Environment.SetEnvironmentVariable("MELTYPE_DATA_DIR", Path.Combine(Path.GetTempPath(), "meltype-tests-data"));
        // 専門用語集の分野の設定は、利用者の本物の config.json を読まない (有効な分野があると、ほかのテストや --eval・--repro の結果が変わる)。全モード共通。
        Meltype.Composition.TermDomains.ConfigPath = () => Path.Combine(Path.GetTempPath(), "meltype-tests-no-config", "config.json");
        // 除外した専門用語 (terms-excluded.txt) も、利用者の本物のファイルを読まない。
        Meltype.Composition.TermDomains.ExclusionPath = () => Path.Combine(Path.GetTempPath(), "meltype-tests-no-config", "terms-excluded.txt");
        // 自作の専門用語集 (terms/) も、利用者の本物のフォルダーを読まない。
        Meltype.Composition.TermDomains.UserDirectory = () => Path.Combine(Path.GetTempPath(), "meltype-tests-no-config", "terms");
        switch (args.FirstOrDefault())
        {
            case "--eval":
                // アプリ (と --repro) と同じく、同梱の英単語 (english-words.txt) をスペルチェッカーとして使う。
                // 本家 #965 と同じ。既定の 1292/1294 は変わらないが、英単語の判定を実際と同じ条件で測れる。
                CompositionTests.Detector.SpellChecker ??= Detection.BuiltInWordChecker.Shared;
                Quality.Print(Quality.Run());
                return 0;
            case "--repro":
                // 打ったキーをそのまま打ってみて、結果を JSON で返す (GitHub の bot が報告を再現するのに使う)。
                //   --repro nihongowohanasu [enter|space|none]
                //   --repro (語の引数なし) … 標準入力から 1 行に 1 つ「打つ文字 [Tab 最後のキー]」を読み、1 行ずつ返す (要件 126。何語も続けて試すとき)
                if (args.Length == 1)
                {
                    Console.InputEncoding = new System.Text.UTF8Encoding(false);
                    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                    Repro.Batch(Console.In, Console.Out);
                    return 0;
                }
                Repro.Type(args.ElementAtOrDefault(1) ?? "", args.ElementAtOrDefault(2) ?? "enter");
                return 0;
            case "--segments":
                // 調べる用: 打った文字の単位と、英語 / 日本語の区間分け (Enter の前)
                {
                    var text = new Meltype.Composition.CompositionText(CompositionTests.Detector);
                    foreach (var c in args.ElementAtOrDefault(1) ?? "") text.Append(c);
                    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                    Console.WriteLine("units: " + string.Join(" ", text.Units.Select(u => $"{u.Raw}={u.Kana}")) + (text.Pending.Length > 0 ? $" +{text.Pending}" : ""));
                    Console.WriteLine("segments: " + string.Join(" | ", text.Segments(final: true).Select(s => (s.IsEnglish ? "EN:" : "JA:") + s.Raw)));
                }
                return 0;
            case "--kanji":
                // 調べる用 (要件 185): 標準入力から 1 行に 1 つ「番号 [Tab] 読み [Tab] 変換エンジンの候補 (U+001F 区切り)」を読み、選び直した答えを文節ごとに返す
                {
                    Console.InputEncoding = Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                    var clock = new System.Diagnostics.Stopwatch();
                    while (Console.ReadLine() is { } line)
                    {
                        var f = line.Split('\t');
                        var candidates = f[2].Split('\u001f', StringSplitOptions.RemoveEmptyEntries);
                        clock.Start();
                        var chosen = Meltype.Composition.KanjiLattice.Shared?.Choose(f[1], candidates);
                        clock.Stop();
                        Console.WriteLine($"{f[0]}\t{(chosen is null ? candidates.FirstOrDefault() : string.Concat(chosen.Select(c => c.Text)))}\t{(chosen is null ? "" : string.Join("|", chosen.Select(c => c.Text)))}");
                    }
                    Console.Error.WriteLine($"{clock.ElapsedMilliseconds} ms");
                }
                return 0;
            case "--eval-json":
                Checks.EvalJson(args[1]);
                return 0;
            case "--expect":
                // --expect 入力ファイル 出力ファイル (Pull Request のチェック用)
                Checks.Expect(args[1], args[2]);
                return 0;
            case "--expect-all":
                // --expect-all 正解表のフォルダー 出力ファイル (eval/cases/*.tsv をすべて確かめ、file つきの 1 つの JSON にする)
                Checks.ExpectAll(args[1], args[2]);
                return 0;
            case "--henkan":
                Henkan.Run(string.Join(" ", args.Skip(1)));
                Henkan.Shutdown();
                return 0;
            case "--jht":
                // --jht 出てほしい文 [/ 読み] (japanese-henkan-test。精度の調べもの用)
                {
                    var text = string.Join(" ", args.Skip(1));
                    var slash = text.IndexOf(" / ", StringComparison.Ordinal);
                    Jht.Run(slash >= 0 ? text[..slash] : text, slash >= 0 ? text[(slash + 3)..] : null, null, Henkan.Keyboard, Henkan.EngineName);
                    Henkan.Shutdown();
                }
                return 0;
            case "--jht-batch":
                // 標準入力から 1 行に 1 つ「出てほしい文 [/ 読み]」を受け取り、1 行ずつ結果を返す (多くの文を続けて試すとき。起動の待ちを省く)
                Jht.Batch(null, Henkan.Keyboard, () => Henkan.EngineName);
                Henkan.Shutdown();
                return 0;
            case "--explain":
                if (Environment.GetEnvironmentVariable("MELTYPE_UTF8") == "1") Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                TestHost.Explain(args.Skip(1));
                return 0;
            case "--time-candidates":
                CandidateTiming.Run();
                return 0;
            case "--self-check":
                // テストランナー自身の検査 (static でない・引数つきの [Test]、0 件一致、呼び出しの失敗が FAIL として数えられるか)
                return RunnerSelfCheck.Run();
            default:
                return TestHost.Run([typeof(Program).Assembly], args.FirstOrDefault());
        }
    }
}
