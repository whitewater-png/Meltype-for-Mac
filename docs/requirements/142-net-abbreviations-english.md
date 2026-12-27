---
title: ネットの略語 idk・lol・omg を いdk・ぉl・おmg に崩さない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-27.md 候補 1)
source: docs/voice/2026-12-27.md 候補 1 (本家 #3622 から。fork で崩れるのを確かめた)
scope: core
---

# 142 ネットの略語 idk・lol・omg を いdk・ぉl・おmg に崩さない

## 背景 (誰が、何に困っているか)
- 本家 #3622 は、英語の短縮語 (`rly`・`pls`・`idk`) を開く候補の提案。fork で打つと、開く以前に `idk`・`lol`・`omg` が半端な形に崩れる。チャットで使う語。
- 今の挙動 (Core の `--repro`、main 65938479。実機は未確認):

| 打鍵 + Enter | 今 | 直した後 |
|---|---|---|
| `idk` | いdk | idk |
| `lol` | ぉl | lol |
| `omg` | おmg | omg |
| `idk lol` | いdkぉl | idk lol |
| `idkwakaranai` | idくぁからない | idkわからない |
| `omgyabai` | おmぎゃばい | omgやばい |
| `sorehalol` | それはぉl | それはlol |

- `rly`・`pls`・`btw`・`tbh` と、大文字の `IDK`・`LOL`・`OMG` は、今も英字のまま。

## 今の動き (既に分かっていること)
- 3 語とも同梱の英単語の一覧 (`dictionaries/english.txt`) に無い。足すと単独・助詞の形は直る。
- 最後の子音が後ろの わ・や・か と 1 音 (`kwa` = くぁ、`gya` = ぎゃ、`lka` = ゕ) にまとまる形は、足すだけでは直らない。
- 本家の扱い: 開く候補は査読中 (声の文書による)。コードは見ていない・写さない。

## minimum の要件 (これだけは満たす)
1. `idk`・`lol`・`omg` は、単独・空白区切り・日本語のすぐ後ろ・日本語が続く形で、英字のまま。
2. 確定した後に日本語を打っても、かなに書き換わらない。
3. 日本語として読める語 (`imo`・`ido`・`omoi`) は今のまま。
4. 打ち間違いの直し (`omgaku` → おんがく、`teidk` → ていど) と、小書きの綴り (`uloltu` → うぉっ) は今のまま。
5. 前の英単語の一部 (`IDkyouyuu` = ID共有、`androidkyouyuu`、`zoomgyoumu`) と、URL の中は今のまま。
6. 利用者が英字・日本語と覚えた語は、覚えたほうを使う。

語は、声の文書に名前のある 3 語だけにした。

## 非目標 (今回はやらない)
- 略語を開く候補 (`idk` → I don't know)。別に相談する機能。
- ほかの略語 (`lmao`・`imo` など)、`lolol`。
- 後ろの日本語で終わりの語が英単語に見える形: `yabailol` → やbailおl (`bail` が先に見つかる。前からある動き)。
- `idk` + や・ゆ・よ (`idkyabai` → idきゃばい・`idkyo` → idきょ)。`idkyouyuu` (id共有) と打鍵だけでは分けられないので、割り直さない。空白を挟めば崩れない。
- 前の日本語とつながって英単語に見える `omg` (`daroomgwakaranai` → だroomぐぁからない)。`roomgyousha` を守ることと引き換え。
- ん・な行と重なる形: `honidk` → ほにど (打鍵の中に語の境目が無い)。
- `loltsukatta` → ぉっかった (`ltsu` は小書きの っ の綴り)。

## 受け入れる変化
- 日本語が続く形の一部は全部英字になる: `idkmade`・`idkdemo`・`idknode`・`omgmade`・`omgdemo`・`omgnode`・`idksore` (今は `idkまで`・`idkそれ` など)。`googledemo`・`googlesore` と同じ、前からある限界。`idkkana`・`lolkana`・`omgkawaii` も全部英字になる (今は `idっかな`・`ぉゕな`・`omgkaわいい` で、どちらも崩れている)。
- すぐ後ろの記号は半角になる: `lol!` → `lol!` (今は `ぉl！`)、`idk,` → `idk,` (今は `idk、`)。
- 日本語 + ど の ど を `dk` と打ち間違えた形は、よく使う語の読み (readings.txt・brands.txt) だけ今までどおり直る。読みの一覧に無い語 (`ju-nburaidk`・`kaidk`・`naidk`・`baidk`・`imaidk`・`yoidk`) は `じゅーんぶらidk`・`かidk` のように英字が残る。`soreidk` を それidk にするのと、打鍵だけでは分けられない。
- 英語のネット語 `lolwut` は `lolうt`、`omgwtfbbq` は `omgwtfっbq` になる (今は英字のまま)。まれな語なので受け入れる。`lolwhat`・`lolcat`・`omgwtf` は英字のまま。
- うぉ を `ulo` と打つ人が、余計な `l` を打った形 (`ulol-ku`) は `うlolーく` になる (今は `うぉlーく` で、どちらも崩れている)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/net-abbreviations-142.tsv`。直す 31 行は実装前に外れ、実装後は全 67 行が当たる
- [x] テスト: `src/Meltype.Core.Tests/NetAbbreviations142Tests.cs`。直す形・書き換わらない形・BackSpace は実装前に赤、守る形と覚えた語は前後とも緑
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、`check-dictionaries.mjs`・`check-terms.mjs`
- [x] 日本語の語の打ち間違いを打ち比べ、変わる形を「受け入れる変化」に書く

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `idk` Enter → `idk`、`lol` Enter → `lol`、`omg` Enter → `omg`
- [ ] TextEdit: `idkwakaranai` Space → 「idkわからない」(わからない は変換される)
- [ ] TextEdit: `sorehalol` Enter → 「それはlol」
- [ ] TextEdit: `omgaku` Space → 「音楽」が候補に出る (今までどおり)
- [ ] TextEdit: `omg` Enter、続けて `wokakunin` Enter → omg がかなに書き換わらない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- Swift・IMK の入力経路、設定・学習データの形式に及ぶとき

## 記録 (ループが書く)
- 数字 (クラウドの Linux、base main 65938479): Core 1867/1867 (クラスごとに分けて流し、重複を除いて数えた)、正解表 broken 0 / fixed 31 (1827/1928)、境界例 light 35,892 入力で変化 0 (full は流していない)。3 語の綴りを含む打ち間違い 798 件では 53 件が変わる。
- 査読 1 周目 (別のエージェント): 止める 1 (`IDkyouyuu` → IDkようゆう など、ID・android・zoom + きょ・ぎょ が崩れる)・直す 4 (URL の中・文書の誤り・書いていない変化・AGENT_STATE)・任意 4。直した後、id・ID・android・zoom・room・ROM などに readings.txt の か・や・わ・が行の読みを付けた 24,342 件を打ち、変わったのは `omg` + ぎゃ・ぎゅ・ぎょ の 66 件 (元から崩れていた形) だけ。
- 査読 2 周目: 止める 0・直す 1 (`sorehalolyabai` が、は + lo = halo を英単語と見て割り直されない)・任意 2。`lol` ではその守りを見ないようにした。
- 査読 3 周目: 止める 0・直す 1 (`lolwut`・`omgwtfbbq` が「受け入れる変化」に無い。文書に足した)・任意 1。
- 番号: はじめは 141。別のセッションの PR #155 と重なったので 142 に付け替えた (ブランチの名前は `req/141-net-abbreviations-english` のまま)。
- 手戻りの原因: 割り直しを足したとき、略語の綴りを含む側 (idk) だけを打ち、同じ綴りになる正しい入力 (ID + きょうゆう) を打っていなかった。
