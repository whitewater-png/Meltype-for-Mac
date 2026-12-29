---
title: 候補の意味パネルの 1.5 秒待ちを撤廃し、候補ごとの注釈 (view.notes) を表示する (U4・U14・K80・O20)
status: done
source: docs/UX_IMPROVEMENTS_2026-12-16.md (U4・U14・O20) / docs/KNOWN_LIMITS.md (K80) / 本家 #3403 / 2026-12-28 提案書 T1-1 (2026-12-28 リョウさん承認)
scope: swift
---

# 161 候補の意味パネルの 1.5 秒待ちを撤廃し、候補ごとの注釈 (`view.notes`) を表示する (U4・U14・K80・O20)

## 背景 (誰が、何に困っているか)
- 今の意味パネル (`InputController.scheduleMeaning`) は、候補を選んでから **1.5 秒** 待たないと出ないため、同音異義語や英訳候補を素早く選び分けにくい (本家 v1.9.0-rc.2 #3403 でも 1.5 秒待ちを撤廃して即表示に変更)。
- Core はすでに候補ごとの注釈 (`view.notes`: `英訳`・`全角`・`半角`、P39) を JSON で返しているのに、Swift 側 (`NativeCore.CompositionView`) が読んでおらず画面に出ていない (`KNOWN_LIMITS.md` K80 / `UX_IMPROVEMENTS` U14)。
- また `DispatchQueue.main.asyncAfter` による待ちは取り消せない予約が積まれる構造だった (`UX_IMPROVEMENTS` O20)。

## 今の動き (既に分かっていること)
- `src/Meltype.Core/Composition/MeltypeSession.cs:85-97`: `AppendNotes` が `view.candidates` と同じ長さ・順で `notes` を出力済み (注釈が無ければキーごと省略)。
- `mac/Sources/MeltypeIME/NativeCore.swift:174-195`: `CompositionView` に `notes` フィールドが無い。
- `mac/Sources/MeltypeIME/InputController.swift:843-878`: 1.5 秒固定の `asyncAfter` で `view.meaning` / `CandidateDictionary.lookup` のみ表示している。

## minimum の要件 (これだけは満たす)
1. **候補ごとの注釈 (`view.notes`) の表示 (U14 / K80)**:
   - `NativeCore.CompositionView` に `let notes: [String?]?` を追加し、古い JSON (キーなし) も引き続きデコードできる。
   - 純粋ロジック `AnnotationContent` (`AnnotationPanel.swift`) で、選択中の注釈 (`notes[selectedIndex]`) と意味 (`meaning`) を結合する (`note` と `meaning` が両方あれば `"注釈\n意味"`、同一または先頭一致の重複時は 1 つにまとめる、片方のみならそちらだけ)。
2. **1.5 秒待ちの撤廃と取消可能タイマー化 (U4 / 本家 #3403 / O20)**:
   - 待ち時間を 1.5 秒から極小デバウンス (`AnnotationContent.showDelay = 0.08` 秒) に短縮し、体感即表示しつつ矢印キー長押し連打時の不要な描画・辞書引きを抑える。
   - 予約を `DispatchWorkItem` に変え、`meaningKey` 変更・`hideComposition`・`deactivateServer` で確実に `cancel()` する。
   - `note` があり `meaning == nil` で英字候補の場合、まず `note` を表示し、裏の `CandidateDictionary.lookup` が返ったら `note + summary` へ更新する。
3. **既存動作の不変**:
   - FFI の ABI バージョン・設定ファイルの形式・Core の判定/変換ロジック・格子の挙動は変えない。

## 非目標 (今回はやらない)
- 候補バー自体 (`IMKCandidates`) の完全自前化 (Phase D / T3-2 で扱う)。
- 待ち時間の設定項目新設 (設定数増を避け、極小デバウンス固定とする)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] `mac/Sources/MeltypeIME/IMESelfTest.swift` に `AnnotationContent` の単体テスト (注釈抽出・範囲外・空/空白・重複排除・結合・`CacheKey`・`CompositionView` の `notes` あり/なし JSON デコード) を追加し、`Meltype --self-test` 全件 PASS (399 件)
- [x] Core 全テスト通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`: 2088/2088 passed)
- [x] 正解表の回帰ゲート (`tools/eval-compare.sh`) が broken 0 (2233/2334, broken 0 / fixed 0)
- [x] Mac ビルド (`mac/build.sh --no-install`) 成功、`MeltypeDictionary --self-test` 全件 PASS (449 件)、`tools/check-mac-aot-settings.py` FAIL 0 (刈り込み警告 0 件)
- [x] 独立査読員による査読で止める・直す指摘が 0 (2 周目 LGTM)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] TextEdit で `hashi` + Space を押したとき、1.5 秒待たずにすぐ候補ウィンドウの横に意味パネルが出る
- [ ] 英訳候補や記号の全角/半角候補を選んだとき、注釈 (`英訳` / `全角` / `半角`) がパネルに出る (意味もある候補では注釈と意味が両方 3 行以内に収まる)
- [ ] ↓ キーを押しっぱなしで候補を素早く動かしても、パネルが激しく点滅せず、確定 (Enter) や取消 (Esc) ですぐ消える
- [ ] ダークモード・ライトモード・複数ディスプレイで表示が崩れない
- [ ] 格子表示 (Tab) や予測変換に切り替えたとき、意味パネルが残らない

実機の結果 (2026-12-29、main 7baeaf88 の版): AI の画面操作 (テキストエディット、リョウさんのデータの写し、普段の設定)。意味のパネルは、Space の 1 秒後に撮った画面で出ていた (それより短い時間は測っていない)。`nihongo` の Japanese で 英訳 と意味が一緒に出た。格子 (Tab) を出した画面に意味のパネルは無かったが、直前の候補にも出ていなかったので、消えるかは未確認。全角・半角の注釈、押しっぱなし、ライトモード、複数の画面は見ていない。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `IMKCandidates` のキー転送 (`sendKeyEventsToServerFirst`) や確定・学習経路に影響が出たら止める。
- 秘匿入力 (`IsSecureEventInputEnabled()`) でパネルが出る経路が生まれたら止める。

## 記録 (ループが書く)
- 着手: 2026-12-28 (Phase B / T1-1 としてリョウさん承認)
- 完了: 2026-12-28 (`Meltype --self-test` 399 PASS / `MeltypeDictionary --self-test` 449 PASS / Core 2088/2088 / `eval-compare.sh` broken 0 / `check-mac-aot-settings.py` 全 PASS / 独立査読 2 周目 止める 0・直す 0)
