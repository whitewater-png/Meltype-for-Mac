---
title: lan・laos など la で始まる英単語を小書きの ぁ にしない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-22.md 候補 1)
source: docs/voice/2026-12-22.md 候補 1 (fork の調べもので見つけた)
scope: core
---

# 124 lan・laos など la で始まる英単語を小書きの ぁ にしない

## 背景 (誰が、何に困っているか)
- `LAN` は仕事でよく打つのに、`lan` → `ぁん`、`lanke-buru` → `ぁんけーぶる`、`wifitolan` → `wifiとぁん`、`laos` → `ぁos` になる (Core の `--repro`。実機は未確認)。

## 今の動き
- `la` はローマ字の `ぁ`。`lan`・`lanka`・`laos`・`lagos` は同梱の英単語の一覧に無く、`CompositionDetector.IsEnglishSpanCore` で日本語になる (`lab`・`lamp` は `english-words.txt` にある)。
- 正解表 `upstream-quality.tsv` が `la` → `ぁ`・`mala` → `まぁ` を守っている。
- 本家の扱い: 未確認 (クラウドから届かない)。コードは写さない。

## minimum の要件
1. `lan`・`lanka`・`laos`・`lagos` を英単語の辞書 (`dictionaries/english.txt`) に足し、小書きの `ぁ` より英単語を選ぶ。
2. ただし、ア段のかな・小書きの `ゃ` `ぁ` のすぐ後ろでは今までどおり (泣き声の `うわぁん`・`きゃぁん`、`なぁんか`)。この 4 語だけに掛ける。
3. `la`・`mala`・`lab`・`lamp` は変えない。

## 非目標
- ア段の後ろの LAN (`korehalan` → `これはぁん`・`kaishalan` など)。泣き声と同じ形で、打鍵だけでは分けられないため、今までどおりにする。
- `lannotsunagu` (LAN の)。`nn` が `ん` と読まれて語の境目が打鍵の中に無いため、今までどおり。
- `srilanka`・`sri lanka` (候補 2)。
- 利用者がかなに直して覚えた語の扱い (今までどおり)。

## 完成条件
- [ ] 正解表: `eval/cases/la-words-124.tsv` を足し、直す行は実装前に外れ、実装後は全行が当たる
- [ ] テスト: `src/Meltype.Core.Tests/LaEnglishWords124Tests.cs` を足し、実装前は赤
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、`check-dictionaries.mjs`・`check-terms.mjs`
- [ ] 境界例を査読員が作って base と比べる

## Mac 実機チェックリスト (人が確かめる)
- [ ] TextEdit: `lan` Enter → `lan`、`wifitolan` Enter → `wifiとlan`、`uwalan` Enter → `うわぁん`
- [ ] TextEdit: `laos` `lagos` Enter → 英字のまま
- [ ] ターミナル (zsh): `lanke-buru` Enter → `lanけーぶる`

## 止める条件
- Swift・IMK の入力経路、設定・学習データの形式に及ぶとき

## 記録 (ループが書く)
