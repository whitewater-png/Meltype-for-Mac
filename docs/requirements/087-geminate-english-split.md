---
title: 促音 (ss → っ) の 2 文字目から英単語を取らない (nissinspaou が にっsinsぱおう になる)
status: approved (定期タスクによる自動承認 (定期タスクを設定したリョウさんの指示)。元: docs/voice/2026-12-11.md 候補 1)
source: docs/voice/2026-12-11.md 候補 1 (本家 yksr-melt/Meltype #3038 の確認から見つけた)
scope: core
---

# 087 促音の 2 文字目から英単語を取らない (nissinspaou)

## 背景 (誰が、何に困っているか)
- 本家 #3038 (1.8.0): `nissinspaou` (日清 + spa + 王) が本家では `日進spa王` になる (期待 `日清spa王`)。
- この fork では本家より崩れる。今の挙動 (Core の `--repro`、origin/main `94b0e69`、2026-12-12):
  - `nissinspaou` → `にっsinsぱおう` (変換中の表示も Enter の確定も同じ)
  - `nissinspa` → `にっsinsぱ`、`nisshinspaou` → `にっshinsぱおう`
  - `nissinnspaou` (`n` を 2 つ) → `にっしんspaおう` (崩れない)
- `--segments nissinspaou` → `JA:nis | EN:sins | JA:paou`。`ss` の 1 文字目を `っ` と読んだあと、2 文字目の `s` から英単語 `sins` (`english-words.txt` にある) を取っている。`sins` の後ろの `s` は `spa` の頭の `s`。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionDetector.cs` の `FindSpans` (単位 i から始まる英語の区間を、長い順に `IsEnglishSpan` で探す)。単位は `に` `っ(s)` `し(si)` `ん(n)` `s` `ぱ(pa)` `お` `う`。読めない `s` を含む `si n s` が英語の区間の候補になる。
- 正解表に `nissin`・`spaou` を含む行は無い。
- 本家の扱い: 本家は `日進spa王` (区間は崩れず、漢字の形だけ違う)。本家のコードは読んでいない (クラウドから届かない)。

## minimum の要件 (これだけは満たす)
1. 一般アプリ・ローマ字入力で、英語の区間を、促音の単位 (重ねた子音の 1 文字目を `っ` と読んだもの) のすぐ後ろの、同じ子音で始まる位置からは始めない。`nissinspaou` → `にっしんspaおう` (`n` を 2 つ打った形と同じ)。
2. 促音の単位から始まる英単語、促音と関係ない位置の英単語の取り方は変えない。

## 非目標 (今回はやらない)
- 促音の無い形 (`sinspa` → `sinsぱ`) は直さない (語の頭からの英単語 `sins` との見分けは別の判断が要る)。
- 漢字の形 (`日清`) と、`spa` を英字にするかカタカナにするかは決めない (変換エンジンの領分。偽のエンジンでは測れない)。
- かな入力は変えない。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/geminate-english-087.tsv` を作り、次の行を足す。直す行は実装前に外れ、実装後に当たる。守る行は実装前も後も当たる。
  ```
  nissinspaou	にっしんspaおう	full	直す行
  nissinspa	にっしんspa	full	直す行
  nisshinspaou	にっしんspaおう	full	直す行
  nissinnspaou	にっしんspaおう	full	守る行
  nissinsupa	にっしんすぱ	full	守る行
  issinsuru	いっしんする	full	守る行
  sins	sins	full	守る行
  spa	spa	full	守る行
  ittesports	いってsports	full	守る行 (促音の後ろの、別の子音で始まる英単語)
  pushhash / pushhook / githubbranch / gitlabbranch / dockerrun / matchhash → 打ったまま (守る行。英単語 + 英単語のつなぎ目の子音が重なる形。1 周目の査読で足した)
  ```
- [ ] テスト: `src/Meltype.Core.Tests/GeminateEnglishTests.cs` を足す (要点: 上の直す行の確定と、変換中の表示 (`--repro` の showing と同じ) に `sins`・`shins` が出ないこと。守る行が今と同じこと)。実装前は赤。
- [ ] 回帰なし: `tools/eval-compare.sh` (base = origin/main) の broken 0、Core のテスト全件通過。
- [ ] 境界例: 査読員が、促音 + 英単語の境界例 (`sin`/`shin` + `s` で始まる英単語、`tt`・`kk`・`pp` + 英単語など) を自分で作り、base と比べる。悪化があれば理由を書いて受け入れるか直す。

## 得と損 (2026-12-12 に測った。偽の変換エンジン・同梱の英単語の一覧)
- 変えたのは `CompositionDetector.FindSpans` の 1 か所: 単位 i の直前が促音の単位 (`Kana` が `っ`、`Raw` が小文字の子音 1 文字) で、単位 i が同じ文字で始まり、i の前が英語の区間でないなら、i からの英語の区間を探さない (保護区間・ドメイン・大文字の名前などの先の判定は変えない)。
- 境界例の一括比較 (`tools/boundary-sweep.sh` full、base = origin/main `94b0e69`): 684,267 入力のうち、英語の損失 0、日本語の損失 2、その他の変化 397。**測った範囲は、単独の英単語 (e) と日本語の語・打ち間違い・連結 (j1〜j3) だけ**で、英単語 + 英単語の連結はこの道具に入っていない。
  - 日本語の損失 2 件は、どちらも余計な 1 文字を足した打ち間違い (j2): `ippoutfsuukou` `いっぽうつうこう` → `いっぽutfすうこう`、`yoppartai` `よっぱらい` → `よっぱrtai`。受け入れる (正しく打った `ippoutsuukou`・`yopparai` は変わらない)。
  - その他の変化 397 件のうち 388 件は、英字が減ってかなに寄った (`asatted` `あさっted` → `あさって`、`inputtop` `いんぷっtop` → `いんぷっと`、`issendersuru` `いっsenderする` → `いっせんでrする`)。英字が増えたのは 9 件で、どれも語の連結のつなぎ目に余計な 1 キーを足した形 (j3) の、前後とも崩れていた入力 (`ippondertabeta` `いっponderたべた` → `いっぽんでrtabeta`)。
- 英単語 + 英単語 (つなぎ目の文字が重なる形、`english-words.txt` の 3〜7 文字から無作為に 1,500 個。査読員の自作): 英字のまま確定するのは base・変更後とも 1221/1500 (変化なし)。1 周目の実装 (前の英語の区間を見ない条件) では 138/1500 に崩れていた。
- 受け入れる悪化 (査読員の境界例): `kyouhawebbrowser` `きょうはうぇっbrowser` → `きょうはうぇっべrowせr`。`web` を英語と取れていない時点で base も崩れている形。
- 既知の限界 K88 (2) の `adtechhanami`・`adtechhaha` は変わらない (1 周目では直っていたが、上の連結の崩れと同じ仕組みだったので戻した)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `nissinspaou` を打っている間に `sins` が英字の塊に見えない。Enter で `にっしんspaおう`、Space で `日清spa王` などの候補が出る (漢字は azooKey 次第)
- [ ] TextEdit: `nisshinspaou` も同じ
- [ ] TextEdit: `nissinnspaou`・`ittesports`・`sins` + Enter が今までどおり
- [ ] Safari のフォーム: `nissinspaou` + Enter
- [ ] ターミナル (zsh): `githubbranch`・`dockerrun` + Enter が打ったまま

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 直すために、英単語の一覧 (`english-words.txt`) から `sins` を外すなど、辞書の形・範囲を変える必要が出たら止める。

## 記録 (ループが書く)
-
