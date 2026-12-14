---
title: 設定「英単語の前後に半角スペース」で、々・〆・〇 の隣にも空白を入れる
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-09.md 候補 1)
source: docs/voice/2026-12-09.md 候補 1 (本家 #2930 と同じ形が、この fork の Core にもあった)
scope: core
---

# 080 設定「英単語の前後に半角スペース」で、々・〆・〇 の隣にも空白を入れる

## 背景 (誰が、何に困っているか)
- 設定「英単語の前後に半角スペース」(`SpaceAroundEnglish`、既定 OFF) を ON にしている人が困る。`日々GitHubを使う` のように `々` で終わる語の後ろだけ空白が入らず、ほかの漢字 (`今日は GitHub を`) とそろわない。
- 番号は 080。main の要件は 067 までだが、開いている PR が 068〜079 を使っているので、その次にした (2026-12-10 に全ブランチの `docs/requirements/` を見た)。
- 今の挙動 (2026-12-10、クラウドの Core、origin/main `c842b4d`。空白を入れる関数 `CompositionController.AddSpacesAroundEnglish` を、足したテストから直接呼んだ結果。`前|確定する文字|後ろ` は入力欄のキャレットの前後の文字):

| 前 | 確定する文字 | 後ろ | 今の結果 | 期待 |
|---|---|---|---|---|
| | `日々GitHubを使う` | | `日々GitHub を使う` | `日々 GitHub を使う` |
| | `色々APIを試す` | | `色々API を試す` | `色々 API を試す` |
| `日々` | `GitHub` | | `GitHub` | ` GitHub` |
| `GitHub` | `々` | | `々` | ` 々` |
| | `日々` | `GitHub` | `日々` | `日々 ` |
| | `Mac〆切` | | `Mac〆切` | `Mac 〆切` |
| | `一〇Mac` | | `一〇Mac` | `一〇 Mac` |
| | `今日はGitHubにpushした` (対照) | | `今日は GitHub に push した` | 同じ |

- 打つ経路でも同じ: 入力欄のキャレットの前が `日々` のとき、設定 ON で `GitHub` + Enter → `GitHub` (空白なし)。前が `今日` なら ` GitHub` (テスト用の入力欄で確かめた)。
- `--repro hibiGitHubwotukau` は `ひびGitHubをつかう`。Core のテストは偽の変換エンジンで動き、打った文字は漢字 (`々`) にならないので、正解表 (`eval/cases/`) と `--repro` ではこの形を作れない。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionController.cs` の `AddSpacesAroundEnglish` の中の `IsJapanese`。範囲は U+3040〜30FF (かな)・U+3400〜4DBF・U+4E00〜9FFF・U+F900〜FAFF (漢字) で、`々` (U+3005)・`〆` (U+3006)・`〇` (U+3007) が入っていない。この 3 字は「CJK の記号と句読点」の区画 (U+3000〜303F) にあるが、文字としては漢字と同じに使う。
- この関数を呼ぶのは確定の 3 か所 (同じファイルの `Commit` の経路)。Swift の側 (`mac/Sources`) に空白を入れる処理は無い (`SpaceAroundEnglish`・`IsJapanese` を検索して該当なし)。
- 既存のテスト `SpaceAroundEnglish_AddsHalfWidthSpaces` に `々` の行は無い。正解表に `々`・`〆`・`〇` を含む行は 0 件。`docs/KNOWN_LIMITS.md` にも無い。
- 本家 (yksr-melt/Meltype) の扱い: 本家 #2930 (bug。声の文書によると本家で PR #2934 が査読中)。本家のコード・PR は読んでいない (クラウドからは届かない。写していない)。

## minimum の要件 (これだけは満たす)
1. `AddSpacesAroundEnglish` の「日本語の文字か」の判定に U+3005〜3007 (`々` `〆` `〇`) を足す。文の中・キャレットの前・キャレットの後ろのどこでも、ほかの漢字と同じに空白が入る。
2. ほかの記号 (`、` `。` `「` `」` `〃` `〈` `〉` `〒` `〓`) の隣には、今どおり入れない。数字だけの語 (`3時`) の隣にも入れない。空白は二重にしない。
3. 設定 OFF (既定) では何も変わらない。

## 非目標 (今回はやらない)
- 判定 (英語か日本語か) は変えない。空白を入れる関数の文字の範囲だけ。
- ほかの文字を足す (半角カタカナ U+FF66〜FF9F、踊り字の記号 `〃`・`〱`、全角英数、拡張漢字 (サロゲート))。`ゝ`・`ヽ`・`ー` は今の範囲 (U+3040〜30FF) に入っている。
- 同じファイルの別の判定 (`IsJapaneseText`、再変換の英語の文節の見分け) や、`CompositionText.IsJapaneseLetter` は変えない。
- 設定の文・既定値・利用者向けの文書は変えない。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/CompositionTests.cs` に `SpaceAroundEnglish_IterationMarkCountsAsJapanese` を足す (関数を直接呼ぶ。直す 11 行と守る 11 行)。実装前は直す 11 行が外れ、守る行は当たる
  ```
  直す: 日々GitHubを使う → 日々 GitHub を使う / 色々APIを試す → 色々 API を試す / 色々API → 色々 API
        前「日々」+ GitHub → " GitHub" / GitHub + 後ろ「々」→ "GitHub " / 前「GitHub」+ 々 → " 々" / 日々 + 後ろ「GitHub」→ "日々 "
        Mac〆切 → Mac 〆切 / 〆API → 〆 API / 一〇Mac → 一〇 Mac / iPhone〇台 → iPhone 〇台
  守る: 〆切はFridayです → 〆切は Friday です / 二〇二六年はMacの年 → 二〇二六年は Mac の年
        GitHubで、pushした。 → GitHub で、push した。 / 3時に行く / 日々3時に行く / 日々 GitHub を使う (二重にしない)
        「GitHub」と〃API / 〈Mac〉〒API〓API / 〄API (記号の隣は今のまま) / 日々 + 後ろ「、」/ I want to go
  ```
- [x] テスト: 同じファイルに `SpaceAroundEnglish_IterationMarkBeforeCaret_WhenTyping` を足す (打つ経路。キャレットの前が `日々` で `GitHub` + Enter → ` GitHub`。対照: 前が `今日`、前が `日々、`、設定 OFF)。実装前は 1 行目が外れる
- [x] 正解表: 足さない。偽の変換エンジンでは `々` が出ないので、正解表の行ではこの形を測れない (上の「今の挙動」)
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過
- [x] 文書: `docs/KNOWN_LIMITS.md`・README は変えない (該当の記述が無い)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
設定タブで「英単語の前後に半角スペース」を ON にしてから打つ。
- [ ] TextEdit: `hibiGitHubwotukau` を変換して `日々GitHubを使う` の形で確定 → `日々 GitHub を使う` (azooKey が `日々` を出すかは未確認。出ないときは候補から選ぶ)
- [ ] TextEdit: `iroiroAPIwotamesu` を変換して確定 → `色々 API を試す`
- [ ] TextEdit: `日々` を確定したあと、続けて `GitHub` + Enter → `日々 GitHub`
- [ ] TextEdit: `kyouhaGitHubnipushshita` を変換して確定 → `今日は GitHub に push した` (今までどおり)
- [ ] Safari のフォーム: 1 行目と同じ (キャレットの前の文字を返さない入力欄では、別々に確定したときの空白が入らないことがある。今までどおり)
- [ ] 設定を OFF に戻すと、空白が入らない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `々`・`〆`・`〇` 以外の文字の隣で、空白の入り方が 1 つでも変わる。
- 設定のファイル形式や、Swift の入力経路の変更が要ると分かった。

## 記録 (ループが書く)
- 2026-12-10 定期タスクが `docs/voice/2026-12-09.md` の候補 1 から作った (自動承認)。`voice/2026-12-10` のブランチは無かったので、PR がまだ無い最新の `voice/2026-12-09` を対象にした。候補 2 (ユーザー辞書の語の前後の空白) は辞書ファイルの読み方 (データの形式) に及び人の判断が要る、候補 3 (変換中のクリック) は scope が swift で実機でしか確かめられないので選ばなかった。
- 2026-12-10 テスト 2 件を先に足し、origin/main `c842b4d` の実装のまま赤を確かめた (1 件目は直す 11 行が外れ、守る 10 行は当たる。2 件目は `日々|GitHub` の 1 行が外れる)。そのあと `IsJapanese` に U+3005〜3007 を足した (1 行)。
- 2026-12-10 査読 1 周目 (別のエージェント。境界例 14,532 入力を base と比べ、変わったのは `々`・`〆`・`〇` を含む 341 入力だけで、どれも空白が足されただけ。実装だけを戻した写しで 2 件が赤になることも確かめた): 止める 0・直す 0・任意 2。任意 1: 範囲を U+3004 から始める改造ではテストが落ちない → 守る行に `〄API` を足した (守る行は 10 → 11 行)。任意 2: テストのコメントの言い方 (〒・〓 は 〆 の前後ではない) → 直した。Core のテスト 1419/1419 (スキップ 8 件)、回帰ゲート broken 0 / fixed 0 / added 0 (927/1028 のまま)。Mac 実機は未確認。
- 2026-12-10 査読 2 周目 (別のエージェント): 止める 0・直す 0・任意 0。周回数 2、実装は 1 周 (手戻りなし)。PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/79
