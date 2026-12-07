---
title: ver / Ver の後ろに数字が続く形 (ver1.4・Ver1.4・ver3) を英字のまま確定する (ver1.4 が ゔぇr1.4 になる)
status: approved   # 定期タスクによる自動承認。元: docs/voice/2026-12-06.md 候補 1 (voice/2026-12-06 ブランチ)
source: docs/voice/2026-12-06.md 候補 1 (本家 #2871 の確かめの途中で見つけた。fork で起きる)
scope: dictionary   # dictionaries/english.txt に 1 語足すだけ。判定のコード・設定・学習データの形式は変えない
---

# 077 ver / Ver の後ろに数字が続く形を英字のまま確定する

## 背景 (誰が、何に困っているか)
- 版を書くときの `ver1.4` が `ゔぇr1.4` になる。大文字で打った `Ver1.4` も崩れるので、打ち方で避けられない。`v1.4`・`rev2`・`vol3` は英字のままなので、そろわない (docs/voice/2026-12-06.md 候補 1)。
- 今の挙動 (Core の `--repro`、origin/main c842b4d、2026-12-07 クラウド。表示と確定は同じ):
  - `ver1.4` → `ゔぇr1.4`、`Ver1.4` → `ゔぇr1.4`、`ver1.4.0` → `ゔぇr1.4.0`、`ver3` → `ゔぇr3`、`ver10` → `ゔぇr10`
  - `ver1.4deshuusei` → `ゔぇr1.4でしゅうせい`、`saishinver1.4` → `さいしんゔぇr1.4`、`kyouhaver1.4desu` → `きょうはゔぇr1.4です`、`ver2no` → `ゔぇr2の`、`ver.1.4` → `ゔぇr。1.4`
  - 英字のまま: `v1.4`・`rev2`・`vol3`・`build123`・`version1.4`・`VER1.4`・`server3`

## 今の動き (既に分かっていること)
- `--segments ver1.4` は `JA:ver1.4` (単位 `ve=ゔぇ r=r 1=1 .=. 4=4`)。`rev2` は `EN:rev | JA:2`、`vol3` は `EN:vol | JA:3`。
- `vol` は `dictionaries/english.txt` の「略語・ゲームの名前」の段落の次の行 (テスターのチャットで英字のまま打たれていた語) にあり、`rev` は `dictionaries/english-words.txt` にある。`ver` はどちらの一覧にも無い。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドからは本家に届かない)。

## minimum の要件 (これだけは満たす)
1. `ver` / `Ver` の直後に数字が続く形は、`ver` を英字のまま確定する (`ver1.4` → `ver1.4`、`Ver1.4` → `Ver1.4`、`ver1.4deshuusei` → `ver1.4でしゅうせい`、`saishinver1.4` → `さいしんver1.4`)。
2. ヴェ で始まる日本語の読み (`verusaiyu` → `ゔぇるさいゆ`、`verudhi` → `ゔぇるでぃ`、`veronika` → `ゔぇろにか`)・`verageru` (`ゔぇらげる`)・`ep3` (`えp3`)・`no3` (`の3`) と、今英字のままの形 (`v1.4`・`rev2`・`vol3`・`version1.4`・`server3`) は今の値を変えない。

## 直し方
- `dictionaries/english.txt` の「略語・ゲームの名前 (ローマ字として読めない英字を含むもの)」の段落に `ver` を足す (判定のコードは変えない)。`ver` は最後の `r` がローマ字として読めないので、段落の見出しの条件に合う。

## あわせて変わる形 (受け入れる)
`ver` を英単語として扱うので、数字が続かない `ver` も英字のままになる。いずれも前は `ゔぇ` + 英字 / かなの崩れた形で、日本語として正しい答えではなかった。
- `ver` → `ver` (前は `ゔぇr`)
- `ver` + 助詞: `verdeha` → `verでは` (前は表示 `verdeは`・確定 `ゔぇでは`。docs/voice/2026-11-21.md 候補 1 の、打ち間違いの直しで `r` が消える形)、`verwo` → `verを` (前は表示 `verwo`・確定 `ゔぇを`)、`verha` → `verは`、`verni` → `verに`
- かな + `ver`: `atogakiver` → `あとがきver` (前は `あとがきゔぇr`)、`memover` → `めもver` (前は `めmover`)
- `ver` + 英単語に読める続き: `vermade` → `vermade` (前は表示 `vermaで`・確定 `ゔぇまで`)、`kyouhavermade` → `きょうはvermade` (前は `きょうはゔぇまで`)。`made` が英単語なので英字が続く。
- `verde` → `verで` (前は `verde`)。`Verde` (スペイン語・ポルトガル語の「緑」) は同梱の英単語の一覧に無く、英文の中で打つことは少ないと見て受け入れる。

docs/voice/2026-11-21.md 候補 1 (`verdeha` の `r` が確定で消える) の「表示と確定のどちらを優先するか」は、打ち間違いの直し全体の話で、今回は決めていない。`ver` だけは知っている語になるので、直しの対象から外れて表示と確定がそろう。

## 非目標 (今回はやらない)
- `ver` を候補 (変換の候補) に Meltype の版を出すこと (本家 #2871 の依頼そのもの)。
- `verageru` などの `ver` + かなに読める続き (今の値 `ゔぇらげる`。docs/voice/2026-11-12.md の形)。
- `ep3` (`えp3`)・`no3` (`の3`)・`ch3`・`fig3` など、ほかの略語 + 数字。
- 打ち間違いの直し (`RomajiTypoCorrector`) の表示と確定のずれ全体。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/ver-number-077.tsv` を足す。直す行 10 件 (`ver1.4`・`Ver1.4`・`ver1.4.0`・`ver3`・`ver10`・`ver1.4deshuusei`・`saishinver1.4`・`kyouhaver1.4desu`・`ver2no`・`ver.1.4`) とあわせて変わる行 3 件 (`ver`・`verdeha`・`verwo`) は実装前は外れ、実装後は当たる。守る行 15 件 (`v1.4`・`rev2`・`vol3`・`build123`・`version1.4`・`VER1.4`・`server3`・`ep3`・`no3`・`verageru`・`verusaiyu`・`verudhi`・`veronika`・`kyouhaverusaiyu`・`averu`) は前後とも当たる。
- [ ] テスト: `src/Meltype.Core.Tests/VerNumber077Tests.cs` に `Req077_VerFollowedByNumber_StaysEnglish` (実装前は赤) と `Req077_OtherVersionShapesAndJapaneseVeReadings_DoNotChange` (前後とも緑) を足す。
- [ ] 回帰なし: `tools/eval-compare.sh` (base origin/main) の broken 0、Core のテスト全件通過、`node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` が通る。
- [ ] 境界例: `tools/boundary-sweep.sh` (full) で日本語の損失・英語の損失が 0。`ver` を含む入力を自分で作って base と比べ、日本語の読み・同梱の英単語に変化が無い (変化は上の「あわせて変わる形」だけ)。
- [ ] 既存のテストの例の差し替え: `UpstreamP46Tests.P46_42_LeadingDot_CommitKeepsTheShownText` の守りの例 `.zovermade` (表示が日本語になる入力でも打ち間違いの直しが効く) は、`ver` を英単語にすると表示が `。ぞvermade` (英字) になり、守りの中身を測れなくなる。同じ形 (表示 `。ぞめrまで`・確定 `。ぞめまで`。base と同じ値) の `.zomermade` に替える。期待の値を新しい答えに合わせて書き換えるのではなく、同じ仕組みを測る別の例にする。
- [ ] 文書: `docs/KNOWN_LIMITS.md` に `ver` の記載があれば直す (無ければ grep で確かめて記録に書く)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `ver1.4` + Enter → `ver1.4`
- [ ] TextEdit: `Ver1.4` + Enter → `Ver1.4`
- [ ] TextEdit: `saishinver1.4` + Enter → `さいしんver1.4` (漢字変換が入るなら `最新ver1.4`)
- [ ] TextEdit: `verusaiyu` + Enter → `ゔぇるさいゆ` (変換が入るなら `ヴェルサイユ`。英字にならない)
- [ ] ターミナル (zsh): `ver3` + Enter → `ver3`
- [ ] Safari のフォーム: `ver1.4deshuusei` + Enter → `ver1.4でしゅうせい` (`ver1.4で修正` など)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 守る行・既存の正解表の行が 1 件でも崩れ、辞書の 1 語では直らない (判定のコードを変える必要が出る)。

## 記録 (ループが書く)
- 定期タスクによる自動実行 (2026-12-07)。実装 1 周、査読 1 周 (実装者とは別のエージェント)。**止めた (PR は作らない)。**
- 先に赤: 5dad87f で直す 10 行とあわせて変わる 3 行が外れ、守る 15 行は当たった。`Req077_VerFollowedByNumber_StaysEnglish` は赤。
- 数字 (c6d81da): Core のテスト 1419 / 1419。eval-compare (base origin/main c842b4d) は 942/1056 → 955/1056、broken 0 / fixed 13。`--eval` は base と同じ。境界例の一括比較 (full、684,127 入力) は日本語の損失 0・英語の損失 0・その他 5 (`ver`・`verwo`・`verga`・`verno`・`verdesu`。受け入れる形)。`docs/KNOWN_LIMITS.md` に単語としての `ver` の記載は無い (grep で確認)。
- **止めた理由 (この要件の止める条件に当たった)**: 査読員が自分で作った境界例 1,984 件で、base では英字のままだった英語が `ver` + かなに崩れる形が見つかった。`ver` が辞書の語になり、先頭の `ver` だけが英語の区間として切り出されるため (`--segments Verbose` は base `EN:Verbose`、new `EN:Ver | JA:bose`)。
  - 頭が大文字の同梱の英単語: `Verbose` → `Verぼせ`、`Vermin` → `Verみん`、`Versatile` → `Verさちぇ`、`Verbiage` → `Verびあげ`、`Vertigo` → `Verちご` (小文字の `verbose` などは変わらない)
  - 同梱の一覧に無い実在の語: `versa` → `verさ` (`vice versa` も)、`vertex` → `verてx`、`vernal` → `verなl`、`verdant` → `verだんt`、`verso` → `verそ`、`versioning` → `verしおにんg`、`Vermont` → `Verもんt`、`Versace` → `Verさせ`、`Verde` → `Verで` など
  - full の境界例は小文字の同梱の語しか打たないので、この損失を拾えなかった。同じ型の弱さは base の `vol` にもある (`Volcano` → `Volかの`)。
  - 辞書の 1 語では直らず、守るには判定のコード (先頭の短い既知語で区間を切る所) を変える必要がある。上の損失を受け入れて辞書の 1 語で進めるか、判定のコードを変えるかは、人が決める。
- 作業はブランチ `req/077-ver-number` に残した (PR なし)。
