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
1. `lan`・`laos`・`lagos` を英単語の辞書 (`dictionaries/english.txt`) に足し、小書きの `ぁ` より英単語を選ぶ。
2. 次のときは今までどおり。
   - 小文字の綴りで、ア段のかな・`ゃ`・`ぁ`・`ふ`・`つ`・`ゔ` (長音を挟んでもよい) のすぐ後ろ (直前が英字の語なら対象外: `datalan` → `datalan`。`うわぁん`・`なぁんか`・`ふぁん`・`おとっつぁん`)。
   - 後ろの英字がローマ字としても同梱の英単語としても読めない (`langley`・`lanthanum`)。
3. 利用者が英語と覚えた語は、2 より覚えた英語を使う。
4. `la`・`mala`・`lab`・`lamp` は変えない。

`lanka` は辞書に足さない (査読 1 周目: `lankara` = LANから が `lankaら` になるため、声の案から外した)。`lanka` は `lanか` になる。

## 非目標 (今までどおりになる。打鍵だけでは分けられない、または別の守りに当たる)
- 泣き声と同じ形の後ろの LAN (`korehalan` → `これはぁん`・`kaishalan`)。大文字の `Lan`・`LAN` か、英語と覚えさせれば英字。
- 日本語の後ろで、後ろに日本語が続く LAN の多く (`musenlanwo` → `むせんぁんを`・`wifitolanwo`・`konolande`・`yuusenlanka-do`)。「無線 LAN を」の形は直らない。`IsEnglishSpanCore` の外来語の途中を守る条件が原因と推測 (未確認)。別の要件の候補。
- `lannotsunagu` (LAN の)。`nn` が `ん` と読まれて語の境目が打鍵の中に無い。
- `つ`・`ふ` で終わる語 + LAN は `ぁん` のまま。
- `く`・`ぐ` の後ろの小さい `ぁ` (`kulan`・`gulan`) は英字の lan になる (`tsunagulan` = つなぐlan を取った)。
- 大文字の `Lankaniiku` は `Lanかにいく` になる。
- ローマ字で読まれる英単語の後ろ (`agendalan` → `あげんだぁん`・`area-lan`)。前がかなで表示されるので泣き声の守りに当たる。
- `srilanka`・`sri lanka` (候補 2)。

## 完成条件
- [x] 正解表: `eval/cases/la-words-124.tsv` を足し、直す行は実装前に外れ、実装後は全行が当たる
- [x] テスト: `src/Meltype.Core.Tests/LaEnglishWords124Tests.cs` を足し、実装前は赤
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、`check-dictionaries.mjs`・`check-terms.mjs`
- [x] 境界例を査読員が作って base と比べる

## Mac 実機チェックリスト (人が確かめる)
- [x] `lan` Enter → `lan` — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [x] `uwalan` Enter → `うわぁん` — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `wifitolan` Enter → `wifiとlan`
- [ ] TextEdit: `laos` `lagos` Enter → 英字のまま
- [ ] ターミナル (zsh): `lanke-buru` Enter → `lanけーぶる`

## 止める条件
- Swift・IMK の入力経路、設定・学習データの形式に及ぶとき

## 記録 (ループが書く)
- 実装 1 周 + 直し 2 回、査読 3 周 (指摘は 1 周目 止める 3・直す 5、2 周目 直す 1、3 周目 なし)。モデルは実行時に選ばれたもの 1 つ (上位・下位の区別は不明)。
- 手戻りの原因: 辞書に語を足すだけの影響 (大文字・覚えた英語・ふぁ/つぁ・長い英単語の頭・`lanka` が「LAN か…」を食う) を、最初の正解表に入れていなかった。
- 数字: Core のテスト 1695/1695、eval-compare broken 0 / fixed 17 (合計 1283/1384)。
