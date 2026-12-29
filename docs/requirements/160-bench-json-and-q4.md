---
title: --bench の JSON 出力・比較ツール (Q2) と最適化用の参照等価テスト基盤 (Q4) を足す
status: approved
source: docs/UX_IMPROVEMENTS_2026-12-16.md (Q2・Q4) / 2026-12-28 提案書 T0-2 (2026-12-28 リョウさん承認)
scope: swift
---

# 160 `--bench` の JSON 出力・比較ツール (Q2) と最適化用の参照等価テスト基盤 (Q4) を足す

## 背景 (誰が、何に困っているか)
- `Meltype --bench` (`Bench.swift`) は人間が読むテキスト出力のみで、1 キーの p50 / p95 / 最大値・冷えた初回キーの時間・前後の版との機械比較ができない (`UX_IMPROVEMENTS_2026-12-16.md` Q2)。
- 今後 Phase C (O10/O11/O13) や Phase D (CompositionController 分割) を進めるにあたり、速度の変化を JSON で定量比較できる道具と、「結果を変えずに速くする」最適化の完全一致を種固定乱数で確かめる参照等価テスト基盤 (`Q4`) が必要。

## 今の動き (既に分かっていること)
- 関係する場所:
  - `mac/Sources/MeltypeIME/Bench.swift`: 速度と正しさを標準出力に印刷する。引数オプションなし。
  - `mac/Sources/MeltypeIME/main.swift`: `--bench` を `Bench.run()` へ渡している。
  - `src/Meltype.Core.Tests/`: 割り当て予算 (`AllocBudget103Tests`) やファズ (`KeyFuzz097Tests`) はあるが、最適化の参照実装等価テスト (`Q4`) の共通ハーネスは未整備。

## minimum の要件 (これだけは満たす)
1. **Q2 (`--bench --json` 出力と比較スクリプト)**:
   - `Meltype --bench` の既存テキスト出力と終了コードは変えない。
   - `Meltype --bench --json`（または `--bench --json <path>`）で、1 キーの `meanMs` / `p50Ms` / `p95Ms` / `maxMs` / `totalMs`、冷えた状態の最初のキー (`coldFirstKeyMs`)、変換器初期化時間 (`converterInitMs`)、azooKey 経路別時間 (`allFreshMs` / `changedMs` / `noChangeMs`)、正しさの結果 (`passed`, `conversionMismatches`) を JSON (`schemaVersion: 1`) で出力する。すべて一時フォルダーのみを使い、利用者のデータには触れない。
   - 統計計算 (`BenchStats.percentile`) と `BenchReport` の JSON エンコード・デコードを純粋関数として切り出し、`IMESelfTest.swift` で検証する。
   - 2 つの JSON (`base`, `new`) を比較して Markdown 表（差分・変化率 %）を出す `tools/bench-compare.py` と、その単体テスト `tools/test_bench_compare.py` を追加する。
2. **Q4 (最適化用の参照等価テスト基盤)**:
   - `src/Meltype.Core.Tests/ReferenceEquivalenceTests.cs` を追加し、種固定の擬似乱数入力（500 件以上）で以下を検証する：
     - `MisspellingDictionary.Find`（O8 最適化後）と、ナイーブな全部分文字列探索の参照実装との完全一致。
     - `CompositionText` の区間キャッシュ (`Segments`、O21 最適化後) が、ランダム編集列（文字追加・BS・カーソル移動・確定）の各ステップで、同じ読み・同じ設定のまっさらな `CompositionText` の結果と完全一致すること。
3. **既存動作の不変**:
   - 通常の IME 入力経路・判定・変換・設定・学習データの形式は一切変えない。

## 非目標 (今回はやらない)
- M1 (8 GB) 級の実機計測そのもの (実機確保後に本ツールを使って人が計測する)。
- Zenzai ON モデルのベンチ計測 (既存の `tools/ajimee-eval.py` を使う)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] `tools/test_bench_compare.py` が全件 PASS (6/6 OK)
- [x] `src/Meltype.Core.Tests/ReferenceEquivalenceTests.cs` が全件 PASS (3/3 passed) し、Core 全テストが通過 (2091/2091 passed)
- [x] `mac/build.sh --no-install` 成功 (刈り込み警告 0 件)、`Meltype --self-test` (396 件)・`MeltypeDictionary --self-test` (449 件) 全件 PASS、`tools/check-mac-aot-settings.py` FAIL 0
- [x] `Meltype --bench --json` (stdout 隔離モード) および `--bench --json <path>` が終了コード 0 で有効な JSON を出力し、`python3 -m json.tool` と `python3 tools/bench-compare.py` が正常動作する
- [x] 正解表の回帰ゲート (`tools/eval-compare.sh`) が broken 0 (2233/2334)
- [x] 独立査読員による査読で止める・直す指摘が 0 (2 周目で 止める 0 / 直す 0)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] ビルド済みの `Meltype --bench --json /tmp/bench-base.json` が M1 級 Mac でも正常終了し、`tools/bench-compare.py` で比較表が出る
- [ ] 通常の入力・変換に影響がない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 利用者の `~/Library/Application Support/Meltype` に触れる経路が出たら止める。
- `InputController.swift` や変換本体のロジックに手を入れる必要が出たら止める。

## 記録 (ループが書く)
- 着手: 2026-12-28 (Phase A / T0-2 としてリョウさん承認)
- 独立査読 1 周目: 止める 3 (stdout JSON モードの azooKey `print` 混入隔離、`MisspellingDictionary` の `LegacyMisspellingDictionary` 参照比較化、`CompositionText` の `SegmentsWithoutCache` 全 5 フィールド比較化) / 直す 3 (`bench-compare.py` 厳格検証、`BenchOutputOption` 引数エラー処理、`ReadingPrefixIndex` 分布改善) / 任意 3 → 全 9 件修正
- 独立査読 2 周目: 止める 0 / 直す 0 (LGTM)
- 検証: `test_bench_compare.py` 6/6 OK、`ReferenceEquivalenceTests` 3/3 passed、Core 2091/2091 passed、`eval-compare.sh` broken 0、`Meltype --self-test` 396 件 PASS、`MeltypeDictionary --self-test` 449 件 PASS、`check-mac-aot-settings.py` FAIL 0、`--bench --json` stdout 隔離実測 PASS
- 実機確認: 未確認 (M1 級実機チェックリスト 2 項目)
