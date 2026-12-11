---
title: 入力の頭の ! のすぐ後ろが英語なら、! を半角のまま確定する (!git status)
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-10.md 候補 1)   # draft | approved | done。approved にするのは人
source: docs/voice/2026-12-10.md 候補 1 (voice/2026-12-10 ブランチ。本家 yksr-melt/Meltype #2954 の報告)
scope: core
---

# 086 入力の頭の ! のすぐ後ろが英語なら、! を半角のまま確定する (!git status)

## 背景 (誰が、何に困っているか)
- 本家 #2954 (Windows・1.8.0、提案): Claude Code・Jupyter Notebook で `!git status`・`!ls`・`!pip install` を打つと、頭の `!` が全角 `！` になり、シェルの実行として扱われない。打つたびに英数に切り替える必要がある。
- この fork でも同じ形になる。今の挙動 (Core の `--repro`、origin/main `94b0e69`、最後のキーは Enter。一般アプリ・コード系アプリとも同じ):

  | 打鍵 | 今 (base) | 直した後 |
  |---|---|---|
  | `!git status` | `！git status` | `!git status` |
  | `!ls` | `！ls` | `!ls` |
  | `!pip install` | `！pip install` | `!pip install` |
  | `!git` | `！git` | `!git` |
  | `!wget https://example.com` | `！wget https://example.com` | `!wget https://example.com` |

- 本家の報告が「今のままにしてほしい」とした形は、この fork でも今そのとおり: `!chuui` → `！ちゅうい`、`sugoi!` → `すごい！`、`yatta! google` → `やった！google`。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionText.cs` (記号の幅) と `CompositionController.cs` の `IsEnglishSentence` (確定済みの文字から英文の途中かを決める。感動詞の判定)。`!` は打った時点で `Symbol('!')` が全角 `！` にする (設定「記号を全角にする」が ON のとき。テスト用キーボード・`--repro` の既定)。開きの記号 (`(`・`"`) は、すぐ後ろが英語と分かったら `HalfWidthOpeners` が半角に戻すが、`!` には同じ仕組みが無い。
- 区間分け (`--segments`): `!git status` は `JA:! | EN:git | JA:(空白) | EN:status`。`!ls` は `JA:!ls` (l・s はかなに読めない英字として日本語の区間に残る。英語の区間にはならない)。
- 正解表には `!` 単独の行 (`upstream-quality.tsv` の 2 行) だけで、`!` + 英語の行は無い。
- 本家の扱い: 提案の Issue (#2954、担当者あり)。本家の直し (PR・コード) は読んでいない (クラウドからは届かない。コードは写していない)。

## minimum の要件 (これだけは満たす)
1. 入力の頭 (打ち始めの 1 文字目で、キャレットの前が無い・空白・改行・開きの記号 = 語の頭) の `!` は、すぐ後ろが英語なら半角 `!` にする。「すぐ後ろが英語」は次のどちらか:
   - (a) `!` の次の文字が英字で、英語と判定された区間にある (`!git`・`!pip install`)。
   - (b) `!` の後ろから空白か入力の終わりまでが、かなに読めない英字だけで 2 文字以上 (`!ls`・`!cd`)。打ちかけの子音は、打ち終わり (Enter など) で英字のまま残るときだけ数える。
2. 次の形は今までどおり全角 `！`: 後ろが日本語 (`!chuui`・`!sugoi`)、後ろが数字・記号 (`!1`・`!=`・`!!`)、`!` 単独、文の終わり (`sugoi!`)、語の途中 (`yatta! google`)、`!` の後ろの英字が w だけ (`!www`)。
3. 日本語を確定したすぐ後ろ (キャレットの前がかな・漢字) で打った `!git` は今までどおり全角 (語の頭でない)。
4. 判定の強さ「手動」・かな入力では何も変えない。設定「記号を全角にする」が OFF のときは、もともと半角で変わらない。

## 受け入れる変化 (base と作業ツリーの両方で打った)
`!` のすぐ後ろが英語なら、その後ろに日本語が続いても `!` は半角になる (候補の minimum 要件「すぐ後ろが英語と判定された区間なら半角」のとおり)。

| 打鍵 | base | 作業ツリー |
|---|---|---|
| `!gitwotukau` | `！gitをつかう` | `!gitをつかう` |
| `!stopsite` | `！stopして` | `!stopして` |
| `!ok desu` | `！ok です` | `!ok です` |
| `!Hello` | `！Hello` | `!Hello` |
| `!important` | `！important` | `!important` |
| `!Oh no` | `！Oh no` | `!Oh no` |

- 打っている間の表示も、英語と決まった時点で半角になる (`!g` → `！g`、`!gi` → `！ぎ`、`!git` → `!git`)。(b) の形 (`!ls`) は、打っている間は `！ls` のままで、打ち終わりで `!ls` になる。
- 全角の `！` + 英語にしたいときは、`!` だけを先に確定してから続きを打つ (`!` 単独は今までどおり `！`)。
- `!` が半角になると、確定済みの文字から「英文の途中か」を決める処理 (`CompositionController.IsEnglishSentence`) で、`!Oh` が感動詞 `Oh` と読まれなくなり、`!Oh no` の `no` が `の` になった (作業中に、`!` を頭に付けた入力の比較で見つけた)。感動詞の判定だけ、頭の半角の `!` を外して読むようにして、base と同じ `no` に戻した。

## 非目標 (今回はやらない)
- 入力の途中の `!` (`kore !ls` → `これ！ls`、`(!ls)` → `(！ls)`、`echo hi; !ls` → `echo ひ;！ls`)。今のまま (守る行にした)。本家の報告は「入力の頭か空白の後」だが、入力の途中の空白の後は、前が日本語の文のとき (`yatta !google`) と見分ける決まりが要るので別の要件にする。
- `!` の後ろのコマンドの引数が崩れる形 (`!python3 -m venv .venv` → `!python3ーmvenv .venv`、`!cd ..` → `!cd。。`、`!ls -la` → `!lsーぁ`)。`!` だけ半角になり、引数は base と同じ崩れ方のまま (一般アプリのコマンドの引数は `docs/AGENT_STATE.md` の「別の要件の候補」)。
- `!` の後ろが 1 文字の英字 (`!l` → `！l`、`!k` → `！k`) と、英語と判定されない語 (`!time` → `！ちめ`、`!make` → `！まけ`。語の判定は変えない)。
- `?` など、ほかの記号 (`?git status` → `？git status` のまま)。
- 履歴の展開 (`!!`・`!$`・`!-1`) と `!=`。
- Swift・設定・学習データの形式は変えない。設定も足さない。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/bang-command-086.tsv` (一般アプリ) と `eval/cases/bang-command-086-code.tsv` (コード系アプリ、`# app: code`) に、直す行 5・受け入れる変化 4・守る行 12 を足す (各 21 行)。直す行と受け入れる変化 (各表 9 行) は実装前は外れ、実装後は当たる。守る行は実装の前後とも当たる。
  ```
  !git status	!git status	full	要件 086 Core 2026-12-11 (本家 #2954)
  !ls	!ls	full	要件 086 Core 2026-12-11 (本家 #2954)
  !pip install	!pip install	full	要件 086 Core 2026-12-11 (本家 #2954)
  !chuui	！ちゅうい	full	要件 086 Core 2026-12-11 (守る: 後ろが日本語。本家 #2954)
  sugoi!	すごい！	full	要件 086 Core 2026-12-11 (守る: 文の終わり。本家 #2954)
  yatta! google	やった！google	full	要件 086 Core 2026-12-11 (守る: 語の途中。本家 #2954)
  ```
- [x] テスト: `src/Meltype.Core.Tests/BangCommand086Tests.cs` (7 件。直す形・守る形・受け入れる変化を一般アプリとコード系アプリで、打っている間の表示、日本語を確定したすぐ後ろ・空白と改行の後ろ、判定の強さ「手動」と記号を半角にする設定、空白をはさんだ確定と F10)。base では 7 件中 5 件が赤 (守りの 2 件は base でも通る)。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- [x] 境界例: `!` を含まない入力は変わらない (`tools/boundary-sweep.sh` の light で違い 0)。`!` を頭に付けた入力で変わるのは、頭の `！` が `!` になることだけ (ほかの文字は base と同じ)。
- [ ] 文書: 利用者向けの文書 (`README.md`・`docs/USAGE.md`) は直していない (`!` の幅を書いた行が無い)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
設定「記号を全角にする」は既定のまま。どれも**未確認**。
- [ ] ターミナル (zsh) の Claude Code の入力欄: `!git status` → `!git status` (Enter で確定。シェルの実行として扱われるか)
- [ ] ターミナル (zsh): `!ls` → `!ls`
- [ ] Safari の Jupyter Notebook のセル: `!pip install` → `!pip install`、行を変えて `!ls` → `!ls`
- [ ] TextEdit: `!git status` → `!git status`、`!chuui` → `！ちゅうい` (漢字に変換されても ！ は全角)、`sugoi!` → `すごい！`、`yatta! google` → `やった！google`
- [ ] TextEdit: `sugoi` を確定したすぐ後ろで `!git` → `！git` (全角のまま)
- [ ] TextEdit: `!git` を打っている間の表示が、`!gi` で `！ぎ`、`!git` で `!git` に変わる (ちらつきが気にならないか)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 守る行 (`!chuui`・`sugoi!`・`yatta! google`) のどれかが外れる直ししか無いとき。
- `!` を含まない入力が 1 件でも変わるとき。

## 記録 (ループが書く)
- (PR を作ったあとに書く)
