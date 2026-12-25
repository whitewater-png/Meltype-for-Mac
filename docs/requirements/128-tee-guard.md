---
title: 本家 #3568・#3202 の `-てえ` (教えてえ・歌いてえ。fork のかなは合う) と `tee` コマンドを正解表とテストで守る
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-25.md 候補 2)
source: docs/voice/2026-12-25.md (ブランチ voice/2026-12-25) 候補 2 / docs/voice/2026-12-16.md 候補 3 / 本家 #3568・#3202
scope: core
---

# 128 本家 #3568・#3202 の `-てえ` (教えてえ・歌いてえ。fork のかなは合う) と `tee` コマンドを正解表とテストで守る

## 背景 (誰が、何に困っているか)
- 本家の報告 #3568: `oshietee`・`wasuretee`・`kimetee`・`benkyoushitee` が `教えて絵` のように `て` + `絵` に分かれる。
- 本家の報告 #3202: `utaitee`・`kakitee` が `うたいtee` のように英字の `tee` に割れる。`tee` を一律にかなにすると、Unix の `tee` コマンドもかなになる、という心配も書かれている。
- 今の挙動 (Core のテスト用キーボード、最後のキーは Enter、2026-12-25、`origin/main` 607838c): この fork では、かなと英字の分かれ方はどれも合う。
  - 一般アプリ: `oshietee` → `おしえてえ`、`wasuretee` → `わすれてえ`、`kimetee` → `きめてえ`、`benkyoushitee` → `べんきょうしてえ`、`utaitee` → `うたいてえ`、`kakitee` → `かきてえ`、`shitee` → `してえ`、`tabetee` → `たべてえ`
  - コード系アプリ: `tee` → `tee`、`tee -a log` → `tee -a log`
- 正解表に `-てえ` の行も `tee` コマンドの行も無く、後の変更で崩れても回帰ゲートで気付けない。

## 今の動き (既に分かっていること)
- コード系アプリの語の頭の `tee` は、コマンド名の一覧 `CompositionDetector.CommandNames` (K79) で英字のままになる。
- 本家の直し方は未確認 (クラウドから本家のコードに届かない)。要件 019・020・022・023・025・120 と同じ「守りの行」の型。

## minimum の要件 (これだけは満たす)
1. 上の 10 形を、今の出力のまま正解表に守る行として足す (一般アプリとコード系アプリで表を分ける)。
2. 同じ行を Core のテストでも守る (Enter の確定を完全一致で比べる)。

## 非目標 (今回はやらない)
- 判定ロジック・辞書の変更 (今は合うので直すものが無い)。
- 一般アプリの単独の `tee` (今は `てえ`) の期待。英字にするかは人が決めるので守らない。
- 漢字の区切り (`教えてえ` か `教えて絵` か)。azooKey の話で、偽の変換エンジンでは測れない。#3568 の症状そのものはここに当たるので、この要件では fork で起きないとは言えない (**未確認**)。
- docs/voice/2026-12-25.md の候補 1 (大文字の入力中の Shift+Space。`KA` + Shift+Space で `か` を出せなくなる損の扱いを人が決める必要がある) と候補 3 (実機でしか確かめられない)。

## 完成条件 (先に決める。機械で判定できる形)
守りの行なので、今の main で最初から当たる。「先に赤」の代わりに、**わざと崩した木 (使い捨ての作業ツリー) で、足した行とテストが外れること**を確かめる。
- [x] 正解表: 新しい表 `eval/cases/tee-128.tsv` (8 行) と `eval/cases/tee-128-code.tsv` (2 行、`# app: code`) を足し、今の main でも当たる。
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req128_TeeShapes_StayKana_AndTeeCommandStaysAscii` を足す。
- [x] わざと崩した木で、10 行の全部がどれかの崩し方で外れ、テストが赤になる (崩し方と結果は記録欄)。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `oshietee` + Space → `教えてえ` が出るか (`教えて絵` にならないか)
- [ ] TextEdit: `utaitee` + Enter → `うたいてえ` (ライブ変換が ON なら `歌いてえ` など、英字の `tee` が残らない)
- [ ] ターミナル (zsh): `tee -a log` + Enter → `tee -a log` (英字のまま)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 足した行のどれかが今の main で外れる (守りではなく直す要件になるので、別に扱う)。

## 記録 (ループが書く)
- わざと崩した木 (2026-12-25。`origin/main` の使い捨ての作業ツリーに、足したテストだけを写して 1 か所ずつ変えた):
  - `RomajiDetector.cs` の `("て", ["te"])` を `["teq"]` に: テストが赤、`tee-128.tsv` の 8 行が全部外れた。3 行 (`oshietee` → `おしえtee`、`wasuretee`、`shitee`) は本家 #3202 と似た `〜tee` の形、残り 5 行は別の崩れ方 (`utaitee` → `うたitええ`、`benkyoushitee` → `べんきょうしたええ` など)。
  - `CompositionDetector.CommandNames` から `tee` を外す: テストが赤、`tee-128-code.tsv` の 2 行が外れた (`tee` → `てえ`、`tee -a log` → `てえーあlog`)。
  - `dictionaries/english.txt`・`english-readable.txt` に `tee` を足す (別々に): どちらも 10 行とも当たったまま。辞書に `tee` を足すだけでは `-てえ` は崩れない。
  - (査読員が試した崩し。木はブランチの HEAD) `CompositionDetector.IsEnglishSpanCore` で `tee` をいつも英語にする: テストが赤、`tee-128.tsv` の 8 行が全部 `〜tee` に崩れた (`utaitee` → `うたいtee`。本家 #3202 と同じ形)。
- 検証 (クラウドの Linux、base origin/main 607838c): Core 1707/1707 (うち、この環境では中身をスキップするテストがある)、eval-compare broken 0 / fixed 0 (1331/1432。新しい表は比べ側の表の一覧にも入るので added には出ない)、`check-dictionaries`・`check-terms` エラー 0 (辞書は変えていない)。
- 実装 1 周、別エージェントの査読 2 周 (1 周目は文書の「直す」3 件、2 周目は止める・直すの指摘なし)。PR #135。
