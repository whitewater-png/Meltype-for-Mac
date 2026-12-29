---
title: v1.7.1 比較の残存敗因 (数値入り略語・や+英単語・英単語+や・英字間のと) を副作用ゼロで解消する (T1-3)
status: done
source: /Users/ryo/Documents/Hermes/meltype-compare-v171.md / eval/cases/upstream-quality.tsv / 2026-12-28 提案書 T1-3
scope: core
---

# 163 v1.7.1 比較の残存敗因を副作用ゼロで解消する (T1-3)

## 背景 (誰が、何に困っているか)
- `eval/cases/upstream-quality.tsv` (216 件) には現在 17 件の外れが残っており、本家 Meltype と比べて以下の高頻度入力が崩れる:
  1. **数値入り技術略語・化学式 (3 件)**: `i18n` → `い18ん`、`l10n` → `l10ん`、`h2o` → `h2お` (ほか `a11y`・`k8s`・`e2e`・`n8n` など)。
  2. **助詞「や」+ 英単語 (6 件)**: `yapython`・`yacursor`・`yaslack`・`yastack`・`yaplay`・`yasync` が、`FindSpans` で `や + 英単語` に分かれた後に `Segment` 末尾の `IsUnknownEnglishWord(whole)` に丸ごと英字へ上書きされてしまう。
  3. **英単語 + 助詞「や」(1 件)**: `githubya` が `b` + `ya` → `びゃ` に合体して `ぎてゅびゃ` に崩れる。
  4. **英字間の助詞「と」(5 件)**: `devtoprod`・`edittopub`・`dottonet`・`rdstoredshift`・`uikittoswiftui`。
- なお、提案書で挙げた `Tell me more`〜`Why do we go`・`gpt-oss`・`npx create-next-app` は要件 038 で既に修正済み、`cd ~/Downloads` は一般アプリでは K79 仕様・コード系アプリでは修正済み。

## 今の動き (既に分かっていること)
- `dictionaries/propernouns.txt` に `i18n`・`l10n`・`h2o`・`a11y`・`k8s`・`e2e` 等の数値入り略語が入っておらず、`FindSpans` も数字を含む固有名詞を 1 区間として切り出さない。
- `CompositionDetector.Segment` (333 行) の `IsUnknownEnglishWord(whole)` が、`segments[0]` が助詞 1 語 (`ya` 等) で `segments[1]` が既知の英単語に分かれている場合まで全体を未知の英単語として上書きしている。
- `CompositionText.Append` (197-218 行) は英単語末尾の `l`/`x`/`t` の合体防止はあるが、英単語末尾子音 + `y` (`github` + `ya` → `bya` = `びゃ`) の分離がない。

## minimum の要件 (これだけは満たす)
1. **数値入り技術略語・化学式の英語判定**:
   - `dictionaries/propernouns.txt` に数値入り技術略語・化学式 (`i18n l10n g11n m17n p13n a11y o11y k8s e2e E2EE o2o p2p b2b b2c c2c m2m w3c h2o n8n`) および開発固有名詞 (`RDS Redshift`) を追加する。
   - `CompositionDetector.FindSpans` に `AlphanumericProperNounEnd` を追加し、数字を含む固有名詞に一致する英数字列 (末尾の `pending` を含む) を英語区間として切り出す。直前が非助詞のかな単位 (`mae2eki`・`ie2en`・`shio2oku`・`dai18n`) や別識別子 (`h2o2`・`hi18n`・`i18nx`)、利用者が日本語と学習した語 (`Memory == false`) は誤判定しない。また `ReconvertRomaji` の「数字入り語 (`k8sha`・`k8skara`) を日本語の証拠にしない」仕様を保つ。
2. **助詞「や」+ 英単語の保護 (`yapython` 群 6 件)**:
   - `dictionaries/english.txt` に不足していた基本開発語 `sync` を追加する。
   - `CompositionDetector.Segment` の `IsUnknownEnglishWord(whole)` 上書きから、`segments` がすでに「小文字の助詞 `ya` + 4 文字以上の小文字の同梱英単語」へ分かれているケースを除外する (`toString`・`nofollow`・`desync` 等の英語接頭辞や camelCase には触れない)。あわせて `yaplay` (`yap` + `lay`) の未登録 3 文字 `ya*` より 4 文字以上の同梱英単語 (`play`) を優先する。
3. **英単語末尾子音 + `y` の拗音合体防止 (`githubya` 1 件)**:
   - `CompositionText.Append` で、末尾 1 文字を除いても標準ローマ字として読めない 4 文字以上の同梱英単語/固有名詞の末尾子音 (`n` を除く) の直後に `y` を打ったとき、子音と `y` を拗音 (`bya` 等) に合体させず分離する (`shinya`・`shinyou`・`gendouryoku`・`touryuumon`・`houryou`・`souryou`・`backyard` を壊さない)。
4. **英字間の「と」の安全範囲での改善 (`devtoprod`・`rdstoredshift` 2 件)**:
   - 促音 (`っ + to = っと`)・camelCase・英文脈・学習 (`Memory == false`)・`CustomRomajiTable`・`KanaInJapaneseMode` をすべて除外し、小文字の同梱語同士 (`devtoprod`・`rdstoredshift`) だけを安全に 3 分割する。促音形 (`dottonet`・`edittopub`・`uikittoswiftui`) は日本語「きっと/ねっと/ちゃっと + 英単語」と打鍵が衝突するため非適用として見送る。

## 非目標 (今回はやらない)
- `K85` (`tabde` 等の 3 文字英字 + 助詞と打ち間違い補正の衝突) や `K79` (一般アプリの `cd ~/Downloads`) の仕様変更。
- 要件 038 で「既知の外れ」と確定済みの `gamewohajimeta`・`dockernoimagewotsukurinaosu`・`kyouhacodewokaita`・`kyouhacachewo`。

## 完成条件 (先に決める。機械で判定できる形)
- [x] `src/Meltype.Core.Tests/RemainingMisses163Tests.cs` を追加し、改善対象と守りケース (`mou1tu`・`dai1dan`・`mae2eki`・`ie2en`・`shio2oku`・`shinya`・`shinyou`・`gendouryoku`・`touryuumon`・`yahoo`・`backyard`・`h2o2`・`toString`・`kittopython`・`jsonToYaml`・`Memory` 学習等) が全 PASS (4/4)
- [x] `tools/eval-compare.sh` (vs `main`) で `broken 0` かつ `fixed 12` (`upstream-quality.tsv` 199/216 (92.1%) → 211/216 (97.7%)、全体 2233/2334 → 2245/2334)
- [x] `tools/boundary-sweep.sh` (`light` 35,892 件: 日本語の損失 0・英語の損失 0・変化 0 / `full` 684,777 件: `j1` 203,350 件・`j3` 196,735 件・`e` 14,582 件はすべて損失 0、`j2` 1 文字誤打鍵 270,110 件のみ 2 件 `ekisaithingyu`・`hakkestubyou` が `thing`+`yu` / `stub`+`you` に変化、0.0007% のため許容根拠として明記)
- [x] Core 全テスト通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`: 2092/2092 passed、`AllocBudget103Tests`・`ReconvertRomajiTests`・`UpstreamP46Tests` 含む)
- [x] Mac ビルド (`mac/build.sh --no-install`) 成功、`Meltype --self-test` (381 PASS)・`MeltypeDictionary --self-test` (449 PASS) 全件 PASS、`tools/check-mac-aot-settings.py` FAIL 0 (刈り込み警告 0 件)
- [x] 独立査読員による査読で止める・直す指摘が 0 (2 周目 LGTM)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit で `i18n`・`l10n`・`h2o`・`a11y`・`k8s`・`e2e` を打つとそのまま英字で確定する
- [ ] `yapython`・`yaslack`・`githubya`・`devtoprod`・`rdstoredshift` が `やpython`・`やslack`・`githubや`・`devとprod`・`rdsとredshift` になる
- [ ] `mae2eki` (前2駅)・`mou1tu` (もう1つ)・`kittopython` (きっとpython)・`toString`・`jsonToYaml`・`yahoo`・`backyard` が崩れない

実機の結果 (2026-12-29、main 7baeaf88 の版): AI の画面操作 (テキストエディット、リョウさんのデータの写し、普段の設定)。`devtoprod` → devとprod、`mae2eki` → 前2駅。ほかの語は、入力欄を通していない: `i18n`・`l10n`・`h2o`・`a11y`・`k8s`・`e2e`・`yapython`・`yaslack`・`githubya`・`rdstoredshift`・`mou1tu`・`kittopython`・`yahoo`・`backyard` は変換エンジンつきの打ち比べで、`toString`・`jsonToYaml` は Core だけ (変換エンジンなし) で、期待どおり。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `eval-compare.sh` で `broken >= 1` が出たら採用しない。
- `boundary-sweep.sh` で日本語の損失または英語の損失が出た変更は、原因を取り除くか許容根拠を明記する。

## 記録 (ループが書く)
- 着手: 2026-12-28 (Phase B / T1-3)
- 完了: 2026-12-28 (Core 2092/2092 / `eval-compare.sh` broken 0・fixed 12 [`upstream-quality.tsv` 199→211/216] / `boundary-sweep light` 損失 0/35,892 / `boundary-sweep full` `j1`/`j3`/`e` 損失 0/414,667・`j2` 誤打鍵 2/270,110 / `Meltype --self-test` 381 / `MeltypeDictionary --self-test` 449 / `check-mac-aot-settings.py` 全 PASS / 独立査読 2 周目 止める 0・直す 0)
