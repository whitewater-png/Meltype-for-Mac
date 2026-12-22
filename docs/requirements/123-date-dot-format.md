---
title: 日付の候補にドット区切り (2026.12.21) を足す
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-21.md 候補 1)
source: docs/voice/2026-12-21.md 候補 1 (本家 #3386 から。要件 074 の続き)
scope: core
---

# 123 日付の候補にドット区切り (2026.12.21) を足す

## 背景 (誰が、何に困っているか)
- 本家 #3386 (macOS・提案): `kyou` + Space の日付の候補に `2026.12.19` のようなドット区切りが無い。
- 今の挙動: `kyou` → `2026年…`・`2026/12/21`・`2026-12-21`・`20261221` など。ドット区切りは無い (Core のテストで確認。実機は未確認)。

## 今の動き
- `src/Meltype.Core/Composition/CompositionController.cs` の `TimeCandidates`。要件 074 (`docs/requirements/074-date-weekday-candidates.md`) の候補の並び。日付の候補は `DateTimeTexts` との完全一致で学習から外れる。
- 本家の扱い: 未確認 (クラウドから届かない)。コードは写さない。

## minimum の要件
1. きょう・ひづけ・あす・あした・きのう・あさって の候補の `yyyy-MM-dd` のすぐ後ろに `yyyy.MM.dd` を 1 つ足す。
2. 既存の候補の並び・第 1 候補は変えない。`いま`・`なう`・`ようび` は変えない。
3. ドット区切りを確定しても学習しない (既存の仕組み)。

## 非目標
- 書式を設定で選ぶこと (設定のファイル形式に及ぶため)。

## 完成条件
- [x] テスト: `DateTimeCandidatesTests` の期待にドット区切りを足し (base で赤)、`Req123_DotDate_RightAfterHyphenDate_ForAllDateReadings`・学習しない行を足す
- [x] 回帰なし: Core のテスト 1686/1686 通過、`tools/eval-compare.sh` の broken 0
- [x] 文書: 不要 (利用者向け文書に候補の一覧は無い)

## Mac 実機チェックリスト
- [x] `kyou` Space で候補を送り、`yyyy-MM-dd` の次に `yyyy.MM.dd` が出る — 2026-12-22 リョウさんが実機で確認 (main 58de85a。画面の写しで、縦の候補一覧の `2026-12-22` のすぐ下に `2026.12.22` があり、選んで入力欄に入っている。入力欄は Claude のデスクトップアプリ)
- [ ] `ashita` Space でも同様

## 止める条件
- 設定・学習データの形式に及ぶとき

## 記録
- 周回数: 実装 1 周
