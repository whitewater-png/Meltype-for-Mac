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

## 受け入れる変化 (損。マージの前に人が判断する)
日本語の語 + `o` + 隣のキー `k` の打ち間違い (`かお` と打とうとして `kaok`) は、直らずに `かok` になる。前は `かお` に直っていた。査読員が境界例で数える (下の完成条件)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/trailing-ok-122.tsv` を足す。直す行 (`naraok`・`sorenaraok`・`sorehaok`・`desuok`・`kyouhaok`。期待 `ならok` など) は実装前は外れ、実装後は当たる。守る行 (`zenbuok`・`ok`・`okdesu`・`yoroshikuy`・`desuh`・`naraop`・`naraol`・`onegaishimsu`・`arigatpu`) は前後とも当たる。
- [ ] テスト: `src/Meltype.Core.Tests/TrailingOk122Tests.cs` に `Req122_...` を足す (Enter で `k` が消えない、Space の後ろでも消えない、守る形)。実装前に赤であることを確かめる。
- [ ] 回帰なし: `tools/eval-compare.sh` (base origin/main) の broken 0、Core のテスト全件通過。
- [ ] 境界例: 査読員が `o` + 隣のキー (`i p k l`) で終わる入力を自分で作り、base と比べて変わるのが `ok` で終わる形だけであることを確かめる。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `naraok` + Enter → `ならok` (`なら` は漢字になることがある。azooKey 次第)
- [ ] TextEdit: `sorehaok` + Enter → `それはok`
- [ ] TextEdit: `naraok` + Space → 変換候補に `k` が残る (`k` が消えない)
- [ ] TextEdit: `yoroshikuy` + Enter → `よろしく` (今までどおり)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `o` + `k` に絞った条件で、ほかの直し (`yoroshikuy` など) や英単語の判定が変わる。

## 記録 (ループが書く)
- (未記入)
