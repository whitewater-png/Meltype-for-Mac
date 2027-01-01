---
title: 固有名詞の大文字自動補正を既定 OFF のオプトイン設定として追加する (T1-2)
status: done
source: 本家 #3433 / #3159 / #3616 / 2026-12-28 提案書 T1-2 (2026-12-28 リョウさん承認 A3: 既定 OFF のオプトイン設定)
scope: core
---

# 162 固有名詞の大文字自動補正を既定 OFF のオプトイン設定として追加する (T1-2)

> 2027-01-01: 要件 200 で既定を ON に変え、Google・NVIDIA なども対象にした。ターミナル・コードエディターでは効かせない。

## 背景 (誰が、何に困っているか)
- `iphone`・`github`・`macos`・`youtube`・`javascript`・`chatgpt` のように、語の途中に大文字を含む英語の固有名詞を打つたびに Shift を押し直すのは手間がかかる。
- 一方で、既存の評価表 (53 表 / `broken 0` ゲート) や小文字のまま打ちたい人との両立が必要であり、ユーザー決定 (A3) に従い **既定 OFF のオプトイン設定 (`ProperNounAutoCase`)** として導入する。
- また、ドメイン (`github.com`)・コード識別子 (`my_github` / `github-cli` / `iphone15`)・引用符/バッククォート内 (`"github"` / `` `github` ``)・保護区間 (URL・パス・オプション)・F9/F10 で英字にした入力を誤って書き換えない保護が必須である。

## 今の動き (既に分かっていること)
- `src/Meltype.Core/Detection/ProperNouns.cs` は `dictionaries/propernouns.txt` (およびユーザー辞書の `propernouns.txt`) から小文字→正式表記の辞書 (`Canonical`) を持っている。
- `CompositionController.EnglishCandidates` では Space で変換したときの候補 2 番目以降に `Canonical` を出しているが、入力中の表示・Enter/Space の自動確定・Space 変換の 1 番目には自動適用されない。

## minimum の要件 (これだけは満たす)
1. **オプトイン設定 `Settings.ProperNounAutoCase` (既定 `false`)**:
   - `Settings.cs` に追加し、`MacSettingsCatalog.cs` の「英語と日本語の判定」グループに要約・例つきで登録する。`config.schema.json` に自動反映される。
   - OFF のときは既存の表示・変換・確定・53 正解表・割り当て予算への影響をゼロにする。
2. **自動補正の対象ルール (`ProperNouns.AutoCanonical` & `ProperNounCase.Apply`)**:
   - すべて小文字で打った英語の固有名詞のうち、正式表記が「小文字を含み、かつ 2 文字目以降に大文字を含む語」(`iPhone`・`GitHub`・`macOS`・`YouTube`・`JavaScript`・`ChatGPT`・`OpenAI`・`TypeScript`・`PostgreSQL`・`uBlock` など) を自動で正しい大文字・小文字に整える。
   - 所有格 `'s` (`iphone's` → `iPhone's`) にも対応する。
   - 自分で大文字を混ぜて打った語 (`IPHONE`・`Github`)、先頭だけ大文字 (`Google`) や全大文字 (`LINE`) の語は自動補正しない (Space 変換の候補には従来どおり出る)。
3. **保護ルール (誤補正防止)**:
   - `segment.Protected`・`segment.FileName` は対象外。
   - 前後が `.` で英数字につながるドメイン・識別子 (`github.com`・`foo.github`・`docs.github.io`) は対象外。文末ピリオド (`github.`) は補正可。
   - `_`・`-`・`/`・`\`・`$`・`@`・`#`・英数字と直接連結した語 (`my_github`・`github-cli`・`iphone15`・`/github`・`@github`) は対象外。
   - 開いたままの `"`・`` ` `` の中、および直前が `"`・`` ` ``・開き `'` の引用符内 (`"github"`・`'github'`・`` `github` ``) は対象外。
4. **表示・変換・F9/F10 との整合**:
   - ON のとき、`DisplayMode.Auto` の変換ボックス表示・ライブ変換・Enter 確定・Space 確定 (英語終端)・Space 変換の 1 番目候補に適用する。Space 変換では 2 番目に打ったままの小文字を残す。
   - `DisplayMode != Auto` (F6〜F10) では適用しない。とくに `AlphanumericKeyStartsAsTyped` ON/OFF いずれでも F9 / F10 で英字にしたときは打ったままの小文字が優先される。

## 非目標 (今回はやらない)
- 既定値を ON にすること (既存 53 正解表との両立のため既定 OFF 固定)。
- 専用の学習抑止ファイル新設 (保存形式変更を避け、Space 候補 2 番目と F10 で打ったままを選べる形に留める)。
- `dictionaries/propernouns.txt` の大規模辞書同期 (Phase C / 要件 169 の本家辞書差分同期でまとめて扱う)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] `src/Meltype.Core.Tests/ProperNounAutoCase162Tests.cs` を追加し、ON/OFF・混合大文字のみ補正・`'s`・ユーザー大文字尊重・ドメイン/ドットファイル/識別子/引用符/バッククォート/保護区間除外・`ContinueAfterConversion`・Space 候補順・F9/F10 (`AlphanumericKeyStartsAsTyped` 併用含む)・設定既定値 OFF を網羅して全 PASS (7/7)
- [x] Core 全テスト通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`: 2095/2095 passed、`MacSettingsTests`・`AllocBudget103Tests` 含む)
- [x] 正解表の回帰ゲート (`tools/eval-compare.sh`) が broken 0 (2233/2334, broken 0 / fixed 0)
- [x] Mac ビルド (`mac/build.sh --no-install`) 成功、`Meltype --self-test` (381 PASS)・`MeltypeDictionary --self-test` (449 PASS) 全件 PASS、`tools/check-mac-aot-settings.py` FAIL 0 (刈り込み警告 0 件)
- [x] 独立査読員による査読で止める・直す指摘が 0 (2 周目 LGTM)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] Meltype 辞書 → 設定タブの「英語と日本語の判定」に「固有名詞の大文字を自動で整える」が既定 OFF で表示され、ON/OFF の切り替えが保存される
- [ ] 設定 OFF のとき `iphone` / `github` が従来どおり小文字のまま確定する
- [ ] 設定 ON のとき `iphone` → `iPhone`、`kyouha github ni push` → `今日はGitHubにpush`、`iphone's` → `iPhone's` になる
- [ ] 設定 ON のとき `github.com`・`.github`・`"github"`・`` `github` ``・`my_github`・`iphone15` は小文字のまま壊れない
- [ ] 設定 ON + 「F9 / F10 の 1 回目は打ったまま」ON のとき、`iphone` と打って F10 を 1 回押すと小文字 `iphone` に戻る

実機の結果 (2026-12-29、main 7baeaf88 の版): AI の画面操作 (テキストエディット、リョウさんのデータの写し、普段の設定)。設定ファイルで ON にして、`kyouhagithubnipush` → 今日はGitHubにpush、`github.com` は小文字のまま。設定の画面、`iphone`、`iphone's`、F10 は見ていない。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 既定 OFF 状態で正解表の `broken` が 1 件でも増えたら止める。
- `AllocBudget103Tests` が予算を超過したら止める。

## 記録 (ループが書く)
- 着手: 2026-12-28 (Phase B / T1-2 としてリョウさん承認 A3)
- 完了: 2026-12-28 (Core 2095/2095 / `eval-compare.sh` broken 0 / `Meltype --self-test` 381 PASS / `MeltypeDictionary --self-test` 449 PASS / `check-mac-aot-settings.py` 全 PASS・刈り込み警告 0 / 独立査読 2 周目 止める 0・直す 0)
