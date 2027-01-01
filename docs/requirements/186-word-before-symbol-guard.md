---
title: 記号の後ろに英単語があっても、記号の前の日本語を英字に戻さない (本家 #3657)
status: approved (2026-12-30 リョウさん「はい、すすめて」。はじめは定期タスクによる自動承認。元: docs/voice/2026-12-29.md 候補 2)
source: docs/voice/2026-12-29.md (ブランチ voice/2026-12-29) 候補 2 / 本家 #3657
scope: core
---

# 186 記号の後ろに英単語があっても、記号の前の日本語を英字に戻さない

> 2026-12-30: もとは要件 176。main の別の要件 (176-readable-english-words) と番号が重なったので 186 に付け替えた。
> 要件 183・184 が main に入って `mite-linuxdayo` だけが `mite-linuxだよ` に崩れたので、判定も 1 か所直した (2026-12-30 リョウさん「はい、すすめて」)。下の「背景」「minimum の要件」「完成条件」は、守りの行だけを足した 7cfd3126 の時点の記録で、今の形は「記録」の最後にある。

## 背景 (誰が、何に困っているか)
- 本家 (1.9.0、Windows、メモ帳) の報告 #3657: `mite,linuxdayo` + Enter が `mite、linuxだよ` になる (期待 `見て、Linuxだよ`)。記号が `!`・`?`・`ー` でも、前の語が `あれ`・`それ` でも起き、`これ` では起きない。
- 今の挙動 (Core の `--repro`、最後のキーは Enter、2026-12-29、`origin/main` 7cfd3126): この fork では起きない。
  - `mite,linuxdayo` → `みて、linuxだよ`、`mite!linuxdayo` → `みて！linuxだよ`、`mite?linuxdayo` → `みて？linuxだよ`、`mite-linuxdayo` → `みてーlinuxだよ`
  - `are,linuxdayo` → `あれ、linuxだよ`、`sore,linuxdayo` → `それ、linuxだよ`
  - `are!linuxdayo` → `あれ！linuxだよ`、`sore?linuxdayo` → `それ？linuxだよ`、`kore,linuxdayo` → `これ、linuxだよ`
  - `mite,pythondayo` → `みて、pythonだよ`、`mite,linux` → `みて、linux`
  - 前が英語: `hello,world` → `hello,world`、`hello,linuxdayo` → `hello,linuxだよ`
- 正解表に、記号が `.` の行 (要件 068・137 の `sore.OKdesu`・`korewomite.pdfnohou` など) はあるが、英単語と同じ綴りの日本語 (みて・あれ・それ) の後ろに `,`・`!`・`?`・`-` と英単語が続く形の行は無い (`-` は `kyou-sale` があるが、`kyou` は一覧の英単語ではない)。後の変更 (本家への追従・判定ロジックの変更) でこの形だけが崩れると、回帰ゲートで気付けない。

## 今の動き (既に分かっていること)
- `mite`・`are`・`sore` は、同梱の英単語の一覧 (`dictionaries/english-words.txt`) にある綴りで、`kore` は無い。本家で `これ` だけ起きないことと合う (本家の原因は推測。クラウドから本家のコードに届かない)。
- 要件 019・020・022・023・025・120・128 と同じ「守りの行」の型。

## minimum の要件 (これだけは満たす)
1. 上の 13 形を、今の出力のまま正解表に守る行として足す。
2. 同じ行を Core のテストでも守る (Enter の確定を完全一致で比べる)。

## 非目標 (今回はやらない)
- 辞書の変更。判定の変更は、`mite-` の後ろの英単語だけ。`node-`・`site-`・`auto-`・`some-` のように英語の名前の頭にもなる語は、`node-linux` のまま英字にする (広げると崩れることを測って確かめた)。`mite-borne` のような英語の名前は みてーborne になる (183 の前と同じ)。
- `linux` を `Linux` と大文字にすること (要件 162 の設定の範囲)。
- 記号の後ろに空白がある形 (`mite, linux`。今は `みて、linux`) の期待。候補 2 は英字のまま残る例に挙げているが、今の出力は違う。英文のつもりかどうかは人が決めるので、どちらの期待も守らない。
- `mite-` の後ろの英単語が、かなでも読める語 (`youtube`・`code`・`api`・`data`・`node`) か短い略語 (`js`) の形。`mite-codeno` → mite-codeの のまま残る。かなでも読める語は、語ごとの判定に戻すと みてーこでの になるので直さない。`js` は今回は直さない。
- `dame-`・`kite-` + 英単語 (`dame-linuxdayo` → dame-linuxだよ)。同じ崩れ方だが、今回は報告のあった `mite-` だけを直す。
- 漢字の形 (`見て`。偽の変換エンジンでは測れない)。
- docs/voice/2026-12-29.md の候補 1 (秘匿入力。Swift の入力経路とセキュリティ) と候補 3 (Backspace の後の文脈。Swift の入力経路で、実機でしか確かめられない)。

## 完成条件 (先に決める。機械で判定できる形)
守りの行なので、今の main で最初から当たる。「先に赤」の代わりに、**わざと崩した木 (使い捨ての作業ツリー) で、足した行とテストが外れること**を確かめる。
- [x] 正解表: 新しい表 `eval/cases/word-before-symbol-186.tsv` に 13 行を足し、今の main でも当たる。
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req186_WordBeforeSymbolAndEnglish_StaysKana` を足す。
- [x] わざと崩した木で、13 行の全部がどれかの崩し方で外れ、テストが赤になる (崩し方と結果は記録欄)。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `mite,linuxdayo` + Enter → `見て、linuxだよ` (漢字は変換しだい。`mite` が英字で残らない)
- [x] TextEdit: `mite-linuxdayo` + Enter → `見てーlinuxだよ` (`mite-linux` が英字で残らない。かなでもよい)。みてーlinuxだよ (2026-12-31、AI の画面操作)
- [ ] TextEdit: `sore?linuxdayo` + Enter → `それ？linuxだよ`
- [ ] Safari のフォーム: `are!linuxdayo` + Enter → `あれ！linuxだよ`
- [ ] TextEdit: `hello,world` + Enter → `hello,world`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 足した行のどれかが今の main で外れる (守りではなく直す要件になるので、別に扱う)。→ 要件 183 の後に `mite-linuxdayo` で当てはまったので、いったん止めて聞き、リョウさんの承認で直す要件に変えた (2026-12-30)。

## 記録 (ループが書く)
- わざと崩した木 (2026-12-29。`origin/main` の使い捨ての作業ツリーに、足したテストだけを写して 1 か所ずつ変えた。どれもテストが赤):
  - `CompositionDetector.cs` の英語の区間の判定に「記号のすぐ前の、同梱の一覧の英単語はいつも英語」を足す: `mite`・`are`・`sore` で始まる 10 行が外れた (`mite,linuxdayo` → `mite,linuxだよ`、`are!linuxdayo` → `are!linuxだよ`)。`kore,linuxdayo` は当たったまま。本家 #3657 と似た形 (本家は記号が `、`)。
  - `RomajiDetector.cs` の `("れ", ["re"])` を `["req"]` に: `are`・`sore`・`kore` で始まる 5 行が外れた (`kore,linuxdayo` → `こえ、linuxだよ`)。
  - `CompositionDetector.cs` の「英語の後ろの記号は半角のまま」を止める: `hello,world` → `hello、world`、`hello,linuxdayo` → `hello、linuxだよ` の 2 行が外れた。
- 検証 (クラウドの Linux、base origin/main 7cfd3126): Core 2089/2089 (うち、この環境では中身をスキップするテストがある)、eval-compare broken 0 / fixed 0 (2246/2347。新しい表は比べ側の表の一覧にも入るので added には出ない)、`check-dictionaries`・`check-terms` エラー 0 (辞書は変えていない)。
- 別エージェントの査読 1 周目: 止める 0、直す 2 (「正解表に形が無い」の言い過ぎ、`docs/AGENT_STATE.md` の更新漏れ)、任意 2 (候補 2 の `mite, linux` の期待との違いを書く、`are,`・`sore,` の行を足す)。4 件とも直し、13 行で崩した木と検証をやり直した。
- 査読 2 周目: 止める 0、直す 1 (背景の「行は無い」に「英単語と同じ綴りの日本語」の限定が抜けていた)、任意 0。その 1 文を直した (査読員は、この直しだけなら 3 周目は要らないと判断)。
- 実装 1 周、査読 2 周。PR #194 (https://github.com/whitewater-png/Meltype-for-Mac/pull/194)。
- 2026-12-30 (Mac): 要件 183・184 の入った main a1ca219c を取り込むと `mite-linuxdayo` が `mite-linuxだよ` になった (足したテストが赤)。文全体の区切りが、長音を英単語をつなぐ - と読んでいた。`CompositionText.Sentence.cs` の `KeepsWords` で、`mite-` の後ろに英単語が続く形だけを、語ごとの判定のままにした。はじめ「前の語だけなら日本語のほうが自然なとき」と広くしたところ、`node-react`・`site-linux`・`auto-linux`・`some-linux` などが崩れたので、語を絞った。別エージェントの査読で、`Hermite-Gaussian` → HerみてーGaussian のように 〜mite で終わる英単語が崩れるのが見つかり、文全体の区切りの英語がちょうど `mite-` から始まるときだけに狭めた (損: `Slackmite-githubdayo` は英字のまま)。`これをみてー`・`node-`・`auto-`・`Hermite-`・`marmite-` の 5 行を正解表に足した (18 行。直す前の main では、`mite-linuxdayo`・`korewomite-linuxdayo` の 2 行が外れる)。
- 測った数字 (main a1ca219c と比較、Mac): Core 2196 / 2196、正解表 2655 → 2657 / 2738 (broken 0 / fixed 2)、境界例 light 35,907 入力で変化 0。
- 実機 (2026-12-30、テキストエディット、AI の画面操作。main 6e95fbbb + この PR の前の版 fe94f654 + PR #211 の版): `mite,linuxdayo` → みて、linuxだよ、`sore?linuxdayo` → それ?linuxだよ、`are!linuxdayo` → あれ!linuxだよ、`hello,world` → hello,world。記号が半角なのは設定による。**`mite-linuxdayo` の直しと Safari は未確認。**
- 要件 185 の入った main 111e8438 も取り込んで測り直した: Core 2206 / 2206、正解表 2655 → 2657 / 2738 (broken 0 / fixed 2)、境界例 light の変化 0。別エージェントの査読は 2 周で、止める・直すが 0。
- 実機 (2026-12-31、macOS 27.2、テキストエディット、AI の画面操作、データの写し。版は PR #219 の 703e8ba9 (main 97d27024 に、自前のパネルの見た目 (要件 190) を足した版。判定のコードは同じ)): `mite-linuxdayo` → みてーlinuxだよ。期待どおり。チェックの付いていないほかの TextEdit の項目は、この版では打っていない (2026-12-30 の前の版では期待どおり)。**Safari は未確認。**
