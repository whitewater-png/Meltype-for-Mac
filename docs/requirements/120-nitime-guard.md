---
title: 本家 #3237 の `nitime` (〜日目。fork では起きない) を正解表とテストで守る
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-17.md 候補 3)
source: docs/voice/2026-12-17.md (ブランチ voice/2026-12-17) 候補 3 / 本家 #3237
scope: core
---

# 120 本家 #3237 の `nitime` (〜日目。fork では起きない) を正解表とテストで守る

## 背景 (誰が、何に困っているか)
- 本家 (1.8.0、Windows、ブラウザー) の報告 #3237: `nitime` が `にtime` になる (期待 `日目`)。
- 今の挙動 (Core の `--repro`、最後のキーは Enter、2026-12-18、`origin/main` 08d66e6): この fork では起きない。
  - `nitime` → `にちめ`、`nitimeda` → `にちめだ`、`ichinitime` → `いちにちめ`、`kyouhanitimedesu` → `きょうはにちめです`、`mikkame` → `みっかめ`
  - `timeout` → `timeout` (英字の語は英字のまま)
- 正解表には数字つきの `2nitime`・`10nitime` (要件 022) しか無く、数字の無い形は、後の変更 (辞書への `time` 系の語の追加・判定ロジックの変更) で崩れても回帰ゲートで気付けない。

## 今の動き (既に分かっていること)
- 本家の扱いは未確認 (クラウドから本家に届かない)。要件 019・020・022・023 と同じ「守りの行」の型。

## minimum の要件 (これだけは満たす)
1. 上の形を、今の出力のまま正解表に守る行として足す。
2. 同じ行を Core のテストでも守る (Enter の確定を完全一致で比べる)。

## 非目標 (今回はやらない)
- 判定ロジック・辞書の変更 (今は起きないので直すものが無い)。
- 単独の `time` (今は `ちめ`) と `onetime` (今は `おねちめ`) の期待。英字にするかは人が決めるので守らない。
- 漢字の形 (`日目`。偽の変換エンジンでは測れない)。
- docs/voice/2026-12-17.md の候補 1 (設定の形式に及ぶ) と候補 2 (Swift・実機)。

## 完成条件 (先に決める。機械で判定できる形)
守りの行なので、今の main で最初から当たる。「先に赤」の代わりに、**わざと崩した木 (一時的に変えて戻す) で、足した行とテストが外れること**を確かめる。
- [x] 正解表: 新しい表 `eval/cases/upstream-guards-1217.tsv` に上の 6 形の行を足し、今の main でも当たる。
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req120_NitimeShapes_StayKana` を足す。
- [x] わざと崩した木で、`timeout` 以外の 5 行が外れ、テストが赤になる (「め」の崩しで 5 行、「ち」の崩しでは `mikkame` 以外の 4 行。崩し方と結果は記録欄。`timeout` は英字のまま確定する向きの守りで、外れる崩し方は見つけていない)。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] `nitime` + Enter → `にちめ` — 2026-12-22 リョウさんが実機で確認 (main 58de85a。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `nitime` + Space の候補に `日目` が出るか
- [ ] TextEdit: `kyouhanitimedesu` + Enter → `きょうはにちめです`
- [ ] Safari のフォーム: `timeout` + Enter → `timeout`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 足した行のどれかが今の main で外れる (守りではなく直す要件になるので、別に扱う)。

## 記録 (ループが書く)
- わざと崩した木 (`src/Meltype.Core/Detection/RomajiDetector.cs` の `("ち", ["chi", "ti"])` を `["chiq"]` に一時的に変え、`git checkout` で戻した。2026-12-18): `Req120_NitimeShapes_StayKana` が赤。`--repro` で `nitime` → `につめ`、`nitimeda` → `につめだ`、`ichinitime` → `ichinitime`、`kyouhanitimedesu` → `きょうはにtimeです` に崩れた (`mikkame`・`timeout` は変わらない)。
- 検証 (クラウド、base origin/main 08d66e6): Core 1686/1686、eval-compare broken 0 / fixed 0 (1192/1293。新しい表は比べ側の表の一覧にも入るので added には出ない)、`check-dictionaries` エラー 0 (辞書は変えていない)。
- 別の崩し方 (査読員。`RomajiDetector.cs` の `("め", ["me"])` を `["meq"]` に): `nitime` → `にtime` (本家 #3237 と同じ症状) など `mikkame` を含む 5 行が外れた。`timeout` は、辞書から `time` 系の語を消しても、3 通りの崩しでも変わらなかった (`--explain` では 3 文字目で英語に決まっている。仕組みの説明は推測)。
