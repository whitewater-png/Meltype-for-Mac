---
title: info・hwinfo・hyinfo を いんふぉ にしない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-24.md 候補 1)
source: docs/voice/2026-12-24.md 候補 1 (本家 #3535)
scope: core
---

# 127 info・hwinfo・hyinfo を いんふぉ にしない

(126 は open の PR #133 が使っているので 127 にした)

PR #134

## 背景 (誰が、何に困っているか)
- 本家 #3535: `hyinfo64` が `hyinふぉ64` になる。fork では `hyinfo64` → `hいんふぉ64`、`info` → `いんふぉ`、`info64` → `いんふぉ64`、`infowo` → `いんふぉを`、`hwinfo` → `hうぃんふぉ` (main `607838c` の Core の `--repro`・`--expect-all`。実機は未確認)。
- `sysinfo`・`cpuinfo`・`hwinfo64`・`hwinfowo`・`Info`・`INFO` は今も英字。

## 今の動き
- `info` は `english.txt` にあるが、ローマ字で最後まで読める。途中の表示は英語の語と一致していても、語としては前後の文脈で決まり、かなになる (`dictionaries/english-readable.txt` の頭の説明)。
- `いんふぉ` で始まる外来語 (インフォメーション・インフォグラフィック・インフォーマル) は、かなで打つ。
- `いん` で終わる日本語 + `ふぉ` で始まる語 (`kaiinfo-mu` = 会員フォーム、`shainforo-` = 社員フォロー、`dezainfonto` = デザインフォント) の途中にも `info` の綴りが出る。
- 本家の扱い: 未確認 (クラウドから届かない)。コードは写さない。

## minimum の要件
1. 入力の先頭と英語の後ろの小文字の `info` は英字のまま (`info`・`info64`・`infowo` → `infoを`)。
2. `hwinfo`・`hyinfo` は、単独・数字・助詞が続く形で英字のまま。
3. `いんふぉ` で始まる外来語 (インフォメーション・インフォグラフィック・インフォーマル・インフォーム(ド)・インフォマティクス・インフォデミック・インフォテインメント・インフォマーシャルなど、`CompositionDetector.InfoLoanwordTails` の一覧) は、かなのまま。
4. 日本語のすぐ後ろの `info` は今までどおりかな (`kaiinfo-mu`・`dezainfonto` を守る)。
5. 日本語と覚えた `info` は、覚えたほうを使う。

## 非目標 (今回はやらない)
- 日本語のすぐ後ろの `info` (`kyouhainfo` → `きょうはいんふぉ`・`gitnoinfo`)。4 と打鍵だけでは分けられない。かな側の記号の後ろ (`(info)`・`-info`) も今までどおり。
- ほかの英字 + `info` (`myinfo`・`meminfo`・`userinfo`・`getinfo`・`gitinfo`)。1 語ずつの判断が要るので別の要件の候補。
- `info` で始まる長い英単語 (`infotech`・`infosec`・`infotainment`)。今も崩れていて、崩れ方が変わるだけ (`いんふぉてく` → `infoてく`)。
- `info` + め で始まる語 (`infome-ru` = infoメール・`infomemo`・`infoMessage`) は今までどおり `いんふぉめ…` (いんふぉめーしょん の頭と、続く 1 音で分けられない)。
- `info-` + mu で始まる英単語 (`info-music`・`info-multi`・`info-mute`・`info-museum`) は今までどおり `いんふぉー…` (インフォーム (`info-mu`) を守るため)。
- `info-me-shon`・`info-meishon` (インフォーメーション という打ち間違い) は `info-めーしょん`・`info-めいしょん` になる (**今までの かな からは変わる損**。正しい綴りの `infome-shon` は守る)。
- 空白のあとの助詞 (`info ha` → `いんふぉは`) は今までどおり (`data ha` と同じ)。
- `info` + 英単語とも読める日本語 (`infomade`・`infokana`・`infodemo`・`infomatte`・`infotore` など) は全部英字になる (`datamade`・`datakana`・`datademo` と同じ)。**今までの `いんふぉまで` からは変わる損**。
- 外来語の一覧に無い インフォ〜 (社名など。`infoteria`・`infoshisu`・`infokomu`・`infotekku`・`infoba-n`) は `info` + かなになる (**今までからは変わる損**)。`info` を日本語と覚えさせれば戻るが、`info` 全体がかなになる。

## 完成条件
- [x] 正解表: `eval/cases/info-127.tsv` を足し、「直した」の行は実装前に外れ、実装後は全行が当たる
- [x] テスト: `src/Meltype.Core.Tests/InfoEnglish127Tests.cs` を足し、実装前は赤
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、`check-dictionaries.mjs`・`check-terms.mjs`
- [x] `tools/boundary-sweep.sh` の full で損失を数えて PR に書く
- [x] 境界例を査読員が作って base と比べる

## Mac 実機チェックリスト (人が確かめる)
- [ ] TextEdit: `info` Enter → `info`、`infowomiru` Enter → `infoをみる` (漢字変換の設定によっては `infoを見る`)
- [ ] TextEdit: `hyinfo64` Enter → `hyinfo64`
- [ ] TextEdit: `infome-shon` Space → `インフォメーション` が候補に出る
- [ ] TextEdit: `info-maru` Space → `インフォーマル` が候補に出る
- [ ] TextEdit: `kaiinfo-mu` Space → `会員フォーム` が候補に出る
- [ ] ターミナル (zsh): `info` Enter → `info`

## 止める条件
- Swift・IMK の入力経路、設定・学習データの形式に及ぶとき

## 記録 (ループが書く)
- 実装 1 周 + 直し 1 回 (+ 文書だけの直し 1 回)、査読 3 周 (別エージェント。1 周目 直す 4・任意 5、2 周目 直す 1・任意 2、3 周目 指摘なし)。上位・下位の区別は不明。
- 手戻りの原因: `いんふぉ` で始まる外来語の一覧を、1 項目ずつ「守る語」と「重なる普通の語」の両方で確かめずに書いた (`ーむど` が インフォーム を外し、`しす`・`ぼー` が infoシステム・infoボード をかなに残した)。LESSONS に 1 行足した。
- 数字: Core のテスト 1709/1709、eval-compare (base origin/main 607838c) broken 0 / fixed 24 (1363/1488 → 1387/1488)。
- 境界例の一括比較 full (684,772 入力): 日本語の損失 3・英語の損失 0・その他の変化 16。損失の 3 件はどれも `infome-shon` の打ち間違いで、base でも正しい語にはなっていない (`infoome-shon`・`infoe-shon`・`infomme-shon`: `いんふぉおめーしょん` → `infoおめーしょん` など)。
