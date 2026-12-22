---
title: 日本語の後ろに打った ok の k を、余計な 1 文字として消さない (naraok → ならok)
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-20.md 候補 1)
source: docs/voice/2026-12-20.md 候補 1 (ブランチ voice/2026-12-20。本家 yksr-melt/Meltype #3350)
scope: core
---

# 122 日本語の後ろの ok の k が Enter で消える

## 背景 (誰が、何に困っているか)
- 本家 #3350 (Windows・本家 main): `naraok` + Enter が `奈良尾k` になる (期待 `ならok`)。docs/voice/2026-12-20.md の要約から (本家のコードは読んでいない)。
- この fork ではもっと悪く、打った `k` が確定で消える。今の挙動 (この fork の origin/main `08d66e6`、Core の `--repro`、2026-12-20 に打った):

| 打鍵 | 表示 | Enter の確定 |
|---|---|---|
| `naraok` | `ならおk` | `ならお` |
| `sorenaraok` | `それならおk` | `それならお` |
| `sorehaok` | `それはおk` | `それはお` |
| `desuok` | `ですおk` | `ですお` |
| `kyouhaok` | `きょうはおk` | `きょうはお` |
| `zenbuok` (対照) | `ぜんぶおk` | `ぜんぶok` |
| `ok` (対照) | `おk` | `ok` |
| `okdesu` (対照) | `okです` | `okです` |
| `yoroshikuy` (対照) | `よろしくy` | `よろしく` |
| `naraop` (対照) | `ならおp` | `ならお` |

- Space でも `naraok` は変換ボックスが `ならお` になる (`k` が消える)。

## 今の動き (既に分かっていること)
- 原因 (コードを読み、上の表で確かめた): `src/Meltype.Core/Composition/RomajiTypoCorrector.cs` の `Fix` の「語末に子音が 1 つ残っただけ (yoroshikuy)」の枝。最後の子音が、その前の文字の QWERTY の隣のキーなら「一緒に押した余計な 1 文字」として消す。`o` の隣は `i p k l` なので、`〜ok` の `k` が消える。`zenbuok` は `u` の隣に `k` が無いのでこの枝に入らず、確定で `ok` が英単語として残る。
- 要件 056 は同じ枝で「ん の後ろ」を除いた。`yoroshikuy` 型の直し全般をやめるかは 056 の非目標のまま。この要件は `ok` という英単語が消える点で別の話として、`o` + `k` で終わる形だけを除く。
- 本家 (yksr-melt/Meltype) の扱い: 本家の直し方は知らない (クラウドから本家に届かない。コードは読まない・写さない)。

## minimum の要件 (これだけは満たす)
1. 2 音以上の日本語の後ろに `ok` を打って Enter で確定すると、`k` を消さない。`naraok` → `ならok` (`zenbuok` → `ぜんぶok` と同じ形)。
2. `o` の後ろの `k` 以外 (`i`・`p`・`l`) と、`o` 以外の後ろの余計な 1 文字の直し (`yoroshikuy` → `よろしく`、`desuh` → `です`)、ほかの打ち間違いの直し (`onegaishimsu`・`arigatpu`) は今までどおり。

## 非目標 (今回はやらない)
- `yoroshikuy` 型の「語末の余計な 1 文字を消す」直し全般をやめるか (056 と同じく人が決める)。
- `ok` 以外の英単語 (`〜ox`・`〜up` など) の語末。この枝で消えるのは「前の文字の隣のキー 1 文字」だけなので、2 文字の英単語で当たるのは `ok`・`ui` などに限られる。広げるかは境界例を見て人が決める。
- 本家の `奈良尾k` (漢字の割り方)。漢字の変換は測れない。

## 受け入れる変化 (損。2026-12-22 に受け入れ済み: 損 402 件を示した確認に、リョウさんが「両方マージして」と答えた)
この要件は、`yoroshikuy` 型の「語末の余計な 1 文字を消す」直しを、`o` + `k` で終わる形に限ってやめる。打ち間違いで `o` の後ろに `k` を一緒に押した形は、直らなくなる (表示どおり、`k` が 1 文字残る)。査読員が 2026-12-20 に base (origin/main `08d66e6`) と作業ツリーの両方で測った。

- `tools/boundary-sweep.sh` の full (684,287 入力): 日本語の損失 402 件 (全部 j2 = 打ち間違いの組)、英語の損失 0、その他の変化 0。402 件とも英字の並びが `ok` で終わる形 (語末 383 件、`-` の直前 19 件)。light (35,867 入力) は日本語の損失 17・英語の損失 0。要件 056 の 1,413 件 (ん + b・h・j・m) と同じ型の損。
- 型 1 (多い。384 件): お段で終わる語 + 余計な `k` → 語の後ろに `k` が残る。`tokok` とこ → `とこk`、`konok` この → `このk`、`dokok` どこ → `どこk`、`kedok` けど → `けどk`、`asokok` あそこ → `あそこk`。`-` の直前 (`shatok-` しゃとー → `しゃとkー`、`monorok-gu` ものろーぐ → `ものろkーぐ`) もこの型。ん で終わる語 + `ok` (`nihonok` にほの → `にほのk`) も同じく `k` が残る。
- 型 2 (18 件): 語 + お の打ち間違い → `ok` になる。`kaok` かお → `かok`、`sook` そお → `そok`、`ook` おお → `おok`。
- `tokok`・`konok`・`kaok`・`nihonok` などの例は、査読員が full とは別に作った境界例の入力 (結果の型と同じ)。
- 文の中: `naraok hello` は base では `ならおhello`、122 では `ならok hello` (後ろの語の判定と空白も変わる)。`zenbuok tokyo` → `ぜんぶok tokyo` は base でも同じ形。
- Space: `naraok` + Space は、base では変換ボックスが `ならお`、122 では変換ボックスを出さずに `ならok ` が確定する。`tokok` + Space は変換ボックスが `とこk` (base は `とこ`)。
- 品質テスト (`--eval`) は base と同じ (査読員が出力を diff で比べた)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/trailing-ok-122.tsv` を足す。直す行 (`naraok`・`sorenaraok`・`sorehaok`・`desuok`・`kyouhaok`。期待 `ならok` など) は実装前は外れ、実装後は当たる。守る行 (`zenbuok`・`ok`・`okdesu`・`yoroshikuy`・`desuh`・`naraop`・`naraol`・`naraik`・`sorehaik`・`onegaishimsu`・`arigatpu`) は前後とも当たる。
- [x] テスト: `src/Meltype.Core.Tests/TrailingOk122Tests.cs` に `Req122_...` を足す (Enter で `k` が消えない、Space の後ろでも消えない、守る形)。実装前に赤であることを確かめる。
- [x] 回帰なし: `tools/eval-compare.sh` (base origin/main) の broken 0、Core のテスト全件通過。
- [x] 境界例: 査読員が `o` + 隣のキー (`i p k l`) で終わる入力を自分で作り、base と比べて変わるのが `ok` で終わる形だけであることを確かめる。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `naraok` + Enter → `ならok` (`なら` は漢字になることがある。azooKey 次第)
- [ ] TextEdit: `sorehaok` + Enter → `それはok`
- [ ] TextEdit: `naraok` + Space → `ならok` と空白が確定する (`k` が消えない。変換候補は出ない)
- [ ] TextEdit: `tokok` + Space → 変換ボックスが `とこk` になる (受け入れる変化の型 1。前は `とこ`)
- [ ] TextEdit: `yoroshikuy` + Enter → `よろしく` (今までどおり)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `o` + `k` に絞った条件で、ほかの直し (`yoroshikuy` など) や英単語の判定が変わる。

## 記録 (ループが書く)
- 2026-12-20 定期タスク (クラウド)。実装は上位のモデル 1 周、査読は別エージェント (上位のモデル) 2 周。1 周目の指摘: 受け入れる変化の数が足りない・実機チェックリストの Space の記述・守りに o 以外 + k が無い (直した)。2 周目は指摘なし (任意 1 件は反映)。
- Core 1688/1688 passed、eval-compare (base origin/main 08d66e6) broken 0 / fixed 5 (1197/1303 → 1202/1303)。境界例 full 684,287 入力で日本語の損失 402・英語の損失 0。Mac 実機は未確認。
- 2026-12-22 損 402 件を示した確認に、リョウさんが「両方マージして」と答えた。main 37bfb1e に合わせたコードで、Core 1692/1692 passed、eval-compare broken 0 / fixed 5 (1227/1333 → 1232/1333)。損の 402 件は base 08d66e6 での数で、要件 121 の語を足した main では測り直していない。
