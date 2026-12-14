---
title: 「かな + 大文字の名前.md」の形 (imanoAGENTS.md。fork ではかなと名前に分かれる) を正解表とテストで守る
status: approved (定期タスクによる自動承認。元: docs/voice/2026-11-29.md 候補 2)
source: docs/voice/2026-11-29.md (ブランチ voice/2026-11-29) 候補 2 / 本家 #2581
scope: core
---

# 061 「かな + 大文字の名前.md」の形 (imanoAGENTS.md。fork ではかなと名前に分かれる) を正解表とテストで守る

## 背景 (誰が、何に困っているか)
- 本家 (1.7.1、Linux・IBus、Zenzai ON) に 2026-11-29 に出た報告 (docs/voice/2026-11-29.md の要約。本文は WebFetch の要約を通したもので、細部は原文と違う可能性がある):
  - #2581 `imanoAGENTS.md` + Enter → 全部英字のまま `imanoAGENTS.md` (期待 `今のAGENTS.md`。本家の bot が main と 1.8.0-pre.2 で再現)
- 今の挙動 (Core の `--repro`、最後のキーは Enter、2026-11-30、`origin/main` cd791a2): この fork では、かなと名前に分かれて確定する。
  | 打鍵 | 確定 |
  |---|---|
  | `imanoAGENTS.md` | `いまのAGENTS.md` |
  | `imanoREADME.md` | `いまのREADME.md` |
  | `imanoCLAUDE.md` | `いまのCLAUDE.md` |
  | `imanoagents.md` | `いまのagents.md` |
  | `imanoAGENTS` | `いまのAGENTS` |
  | `konoAGENTS.mdni` | `このAGENTS.mdに` |
  | `kyouhaAGENTS.mdwoyomu` | `きょうはAGENTS.mdをよむ` |
  | `imanoAGENTS.mdwoyomu` | `いまのAGENTS.mdをよむ` |
- 正解表には、名前で始まる形 (`README.mdwo`・`README.mdtoLICENSE` など) はあるが、かなで始まり、すぐ後ろに `AGENTS.md`・`CLAUDE.md` が続く形が無い。後の変更 (本家への追従・要件 050・054 の規則の手直し・辞書への語の追加) で崩れても、回帰ゲートで気付けない (要件 019〜045 の守りと同じ考え)。

## 今の動き (既に分かっていること)
- `eval/cases/*.tsv` と `src/Meltype.Core.Tests` を `imano`・`AGENTS.md` で探すと (`grep -rn -i 'imano\|AGENTS\.md'`、2026-11-30)、`imano` は 0 件、`AGENTS.md` は 3 か所: `mac-terminal.tsv` の `AGENTS.md wo yomu`、`upstream-guards.tsv` の `AGENTS.mdwohiraku` (要件 019)、`FeedbackTests.cs` の `Req019` の `CLAUDE.mdwohiraku`・`AGENTS.mdwohiraku`。どれも名前で始まる形。
- かなで始まり `README.md` が続く行は 1 つある: `english-particles-050.tsv` の `kyouhaREADME.mdnoMac.ainiku` (要件 050 の査読の作例。声の文書の「かな + 大文字の名前.md で始まる行は無い」は、この 1 行を見落としている)。`AGENTS`・`CLAUDE` の行と、小文字の名前・拡張子なしの形は無い。
- 関係する場所: `src/Meltype.Core/Composition/CompositionDetector.cs` の `NameAfterDot` (英語の語の後ろの `.` に拡張子が続けば半角のまま。要件 050)。かなと名前の切れ目には、`IsEnglishSpanCore` の「小文字で始まって途中に大文字がある区間は、固有名詞の書き方でなければ 1 語ではない」が関わる (記録欄の崩し方 F)。`CapitalizedWordEnd` は関わらない (崩し方 A)。
- 本家 (yksr-melt/Meltype) の扱い: 本家では起きる (#2581、open かどうかは未確認)。クラウドからは本家に届かないので、本家の木では打っていない。

## minimum の要件 (これだけは満たす)
1. 上の 8 形を、今の出力 (Enter の確定) のまま正解表に守る行として足す。
2. 同じ行を Core のテストでも守る (Enter の確定を比べる)。

## 非目標 (今回はやらない)
- 判定ロジック・辞書の変更 (今は確定が崩れないので直すものが無い)。
- 漢字の形 (`今の`・`今日は`・`読む`。偽の変換エンジンでは測れない)。
- 打っている途中の表示。
- docs/voice/2026-11-29.md の候補 1 (`Kanazawa` → `Kanaざわ`・`Zenzai` → `Zenざい`)。英字にそろえるか、かなにそろえるかを人が決める必要があるので選ばない。

## 完成条件 (先に決める。機械で判定できる形)
守りの行なので、今の main で最初から当たる。「先に赤」の代わりに、**わざと崩した木 (作業ツリーで一時的に変えて戻す) で、足した行とテストが外れること**を一度確かめる (要件 041・045 と同じ)。
- [x] 正解表: 新しい表 `eval/cases/upstream-guards-1129.tsv` に次の行を足し、今の main でも当たる (019〜045 と同じく、日付ごとの別の表にする)
  ```
  imanoAGENTS.md	いまのAGENTS.md	full	本家 #2581
  imanoREADME.md	いまのREADME.md	full	要件 061 (声の文書で打った同じ形)
  imanoCLAUDE.md	いまのCLAUDE.md	full	要件 061 (声の文書で打った同じ形)
  imanoagents.md	いまのagents.md	full	要件 061 (声の文書で打った同じ形。小文字の名前)
  imanoAGENTS	いまのAGENTS	full	要件 061 (声の文書で打った同じ形。拡張子なし)
  konoAGENTS.mdni	このAGENTS.mdに	full	要件 061 (声の文書で打った同じ形。後ろに助詞)
  kyouhaAGENTS.mdwoyomu	きょうはAGENTS.mdをよむ	full	要件 061 (声の文書で打った同じ形。後ろに助詞 + 動詞)
  imanoAGENTS.mdwoyomu	いまのAGENTS.mdをよむ	full	要件 061 (要件の書き手の作例)
  ```
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req061_KanaThenCapitalizedFileName_SplitsIntoKanaAndName` を足す (要点: 上の行を打って Enter の確定を完全一致で比べる。テスト用の判定器で)。
- [x] わざと崩した木で、足した 8 行がどれも少なくとも 1 回は外れ、テストが赤になる (崩し方と結果を記録欄に書く)。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- [x] 文書: `docs/KNOWN_LIMITS.md` は該当の記載なし (確認のみ)。`eval/README.md` と `docs/requirements/README.md` の一覧には足さない (019〜045 と同じ扱い。一覧の末尾は、開いている PR #52・#53 が 056〜060 の行を足していて衝突する。一覧に足すのは、それらが main に入った後)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `imanoAGENTS.md` + Enter → `いまのAGENTS.md` か `今のAGENTS.md` (全部英字のままにならない。`.` が `。` にならない)
- [ ] TextEdit: `konoAGENTS.mdni` + Enter → `このAGENTS.mdに`
- [ ] TextEdit: `kyouhaAGENTS.mdwoyomu` + Enter → `きょうはAGENTS.mdをよむ` か `今日はAGENTS.mdを読む`
- [ ] ターミナル (zsh): `imanoAGENTS.md` + Enter → 上と同じ (コード系アプリとしては Core でも測っていない)
- [ ] Zenzai ON (本家の報告の条件): `imanoAGENTS.md` + Enter で、名前の部分が英字のまま残る

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 足した行のどれかが今の main で外れる (守りではなく直す要件になるので、判定ロジックの変更として別に扱う)。

## 記録 (ループが書く)
- わざと崩した木 (作業ツリーで一時的に変え、テスト `Req061` と新しい表だけを `--expect-all` で回し、`git checkout` で戻した。2026-11-30):
  | 崩し方 | 外れた行 → 確定 |
  |---|---|
  | B: `CompositionDetector.NameAfterDot` が常に false を返す | `.md` のある 7 行 (`imanoAGENTS.md` → `いまのAGENTS。md`、`konoAGENTS.mdni` → `このAGENTS。mdに`、`kyouhaAGENTS.mdwoyomu` → `きょうはAGENTS。mdをよむ` など)。`imanoAGENTS` は当たったまま |
  | C: `src/Meltype.Core/Detection/RomajiDetector.cs` の `("い", ["i", "yi"])` の `i` を `iq` に | `imano` で始まる 6 行 (`imanoAGENTS.md` → `iまのAGENTS.md`、`imanoAGENTS` → `iまのAGENTS` など) |
  | D: 同じファイルの `("こ", ["ko"])`・`("きょ", ["kyo"])` を `koq`・`kyoq` に | `konoAGENTS.mdni` → `kおのAGENTS.mdに`、`kyouhaAGENTS.mdwoyomu` → `kようはAGENTS.mdをよむ` |
  | F: `CompositionDetector.IsEnglishSpanCore` の「小文字で始まって途中に大文字がある区間」の行の前に、その区間を英語とする 1 行 (`return true`) を足す (査読 1 周目の案。自分でも打ち直した) | 7 行 (`imanoAGENTS.md` → `imanoAGENTS.md` (本家 #2581 と同じ、全部英字のまま)、`imanoAGENTS` → `imanoAGENTS`、`konoAGENTS.mdni` → `konoAGENTS.mdに`、`kyouhaAGENTS.mdwoyomu` → `kyouhaAGENTS.mdをよむ` など)。`imanoagents.md` は当たったまま |
  - B・C・D・F のどれでもテストは赤 (例: `imanoAGENTS.md 期待値: いまのAGENTS.md / 実際: いまのAGENTS。md`)、戻した後は緑。8 行とも少なくとも 1 つの崩し方で外れた (B と C で 8 行)。
  - 外れなかった崩し方 (行が守る範囲の注): A: `CompositionDetector.CapitalizedWordEnd` が常に -1 を返す (8 行とも当たったまま)。声の文書の完成条件の案 (「大文字の語の区切りを効かなくする改造で赤になる」) は、この関数では成り立たなかった。かなと大文字の名前の切れ目は、この関数とは別の場所で決まっている (崩し方 F の場所)。
  - 崩し方は「その行が実際に比べられていること」を確かめるためのもので、本家の原因 (未確認) を再現したものではない。崩し方 F は本家と同じ形 (全部英字のまま) になるが、本家の原因が同じ場所かは分からない。
- 数字 (2026-11-30、クラウド Linux): Core 1394/1394 (スキップ 8 件。`grep -c 'スキップ'` で出力全体を数えた: 権限で失敗させるテスト 5・ファイルシステムの条件 1・環境変数が無いもの 2)、eval-compare (origin/main cd791a2 と比較) broken 0 / fixed 0 / added 0 / removed 0 (935/1036。新しい表は 8/8。両方の木を同じ表で回すので base でも当たる)。`src/Meltype.Core`・`dictionaries`・`mac/` の差分 0 行 (辞書は変えていないので `check-dictionaries.mjs`・`check-terms.mjs` は対象外)。
- `docs/KNOWN_LIMITS.md` に `imano`・`AGENTS` の記載なし (確認のみ)。
- 査読 1 周目 (実装を見ていない別のエージェント。Core 1394/1394・スキップ 8 件・eval-compare broken 0 / fixed 0 / added 0 / removed 0 (935/1036) を再実行して記録と一致、8 形を HEAD と origin/main の `--repro` で打ち直して一致、崩し方 A〜D を写しの木で再現して記録と一致、近い境界例 70 形で HEAD と origin/main の違い 0、`src/Meltype.Core`・`dictionaries`・`mac/` の差分 0 行): [止める] なし。
  - [直す・対応] 「今の動き」の検索結果が誤り (`AGENTS.md` は `mac-terminal.tsv` だけと書いたが、`upstream-guards.tsv` と `Req019` にもある。語の一部だけで探していた) → 3 か所を並べて書き直した。`docs/LESSONS.md` に 1 行足した。
  - [任意・対応] 正解表の頭の注で、名前で始まる形のある表の挙げ方が欠けていた → `upstream-guards.tsv`・`mac-device.tsv` を足した。
  - [任意・対応] 本家と同じ形になる崩し方 F → 自分で打ち直して記録の表に足した。
  - [任意・範囲外] 今の main で崩れている近い形 (自分でも `--repro` で打ち直した、origin/main cd791a2): `imanoSPEC.md` → `いまのSPEC。md`、`imanoHOGE.md` → `いまのHOGE。md`、`imanoSPEC.mdwoyomu` → `いまのSPEC。mdをよむ` (かなの後ろの、同梱の一覧に無い大文字の名前では、拡張子の前の `.` が句点になる。名前で始まる `SPEC.mdwoyomu` → `SPEC.mdをよむ`、一覧にある `imanoTODO.md` → `いまのTODO.md` は崩れない)。原因は未確認。判定ロジックの変更が要るので、この要件では直さず、別の要件の候補に残す。
- 査読 2 周目 (1 周目とは別のエージェント。「今の動き」の検索結果・8 形と範囲外の候補の `--repro`・崩し方 A・B・F を打ち直して記録と一致、Core 1394/1394・スキップ 8 件・eval-compare broken 0 / fixed 0 / added 0 / removed 0 (935/1036) を再実行、`src/Meltype.Core`・`dictionaries`・`mac/` の差分 0 行、正解表の 8 行とテストの 8 組が同じ): [止める]・[直す] なし。
  - [任意・見送り] `docs/LESSONS.md` の 2026-11-30 の行が末尾でなく要件 016 の行の次にある → わざと。末尾は開いている PR #52 が行を足していて衝突する (`git merge-tree` で確かめた)。中身の近い 016 の行の隣に置いた。
  - [任意・見送り] 完成条件の正解表の 1 行目の出典が、表の出典 (本家での形の注つき) より短い → 判定に使う 3 列は同じで、要件 045 と同じ書き方なのでそのまま。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/54
