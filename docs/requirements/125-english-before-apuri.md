---
title: 英単語のすぐ後ろの apuri (アプリ) で、英単語の最後の子音をかなに取られない (windowsapuri → windowsあぷり)
status: approved
source: docs/voice/2026-12-20.md 候補 2 (ブランチ voice/2026-12-20。本家 yksr-melt/Meltype #3353)
scope: core
---

# 125 (旧 124) 英単語のすぐ後ろの apuri で、英単語を崩さない

## 背景 (誰が、何に困っているか)
- 本家 #3353 (Windows・本家 main): `windowsapuri` + Enter が `windowサプリ` になる (期待 `Windowsアプリ`)。docs/voice/2026-12-20.md の要約から (本家のコードは読んでいない)。
- この fork でも起きる。「Windows アプリ」「iOS アプリ」「Mac アプリ」は仕事でよく打つ形。
- 今の挙動 (origin/main `634e388`、Core の `--repro`・`--segments`、2026-12-22。偽の変換エンジン・一般アプリ・前後の文字なし・Enter):

| 打鍵 | 表示と確定 | 区切り | ねらい |
|---|---|---|---|
| `windowsapuri` | `windowさぷり` | EN:window / JA:sapuri | `windowsあぷり` |
| `iosapuri` | `いおさぷり` | JA:iosapuri | `iosあぷり` |
| `macapuri` | `まかぷり` | JA:macapuri | `macあぷり` |
| `webapuri` | `うぇばぷり` | JA:webapuri | `webあぷり` |
| `androidapuri` | `andろいだぷり` | EN:and / JA:roidapuri | `androidあぷり` |

- Space でも同じ (`windowsapuri`・`macapuri` は変換ボックスが `windowさぷり`・`まかぷり`)。

守る形の今の結果 (同じ条件):

| 打鍵 | 表示と確定 |
|---|---|
| `sapuri` / `kasapuri` / `apuri` | `さぷり` / `かさぷり` / `あぷり` |
| `windowsnoapuri` / `macnoapuri` | `windowsのあぷり` / `macのあぷり` |
| `studysapuri` / `proteinsapuri` / `dogsapuri` | `studyさぷり` / `proteinさぷり` / `dogさぷり` |
| `bitaminsapuri` / `shiosapuri` / `hanapuri` | `びたみんさぷり` / `しおさぷり` / `はなぷり` |
| `chromeapuri` / `linuxapuri` / `iOSapuri` | `chromeあぷり` / `linuxあぷり` / `iOSあぷり` |

## 今の動き (既に分かっていること)
- 原因: 打った時点で、英単語の最後の子音と `apuri` の `a` が 1 つのかな (さ・か・ば・だ) にまとまる。`windowsapuri` の単位は `うぃ|ん|ど|w|さ|ぷ|り`。
- 区切りは単位の境目にしか置けない。`src/Meltype.Core/Composition/CompositionDetector.cs` の `FindSpans` は、区間の終わりを単位の番号で探す (585 行目の `for (var j = ...)`。クラスの説明の「区間の区切りはかな 1 音の境目だけ」)。`windows` の終わりは `さ` の途中なので、候補にならない。
  - `windows`: 切れる中でいちばん長い `window` が英語になる。
  - `android`: `だ` の途中なので、`and` が英語になる。
  - `ios`・`mac`・`web`: 手前で切れる英語の区間が選ばれず、全体が日本語になる。
- `windowsnoapuri` が崩れないのは、`s` の次が `n` で、`s` が 1 単位で残るから。
- `apuri` は `dictionaries/japanese.txt` の 144 行目にある。語を足す直しでは変わらない。
- 近いお手本: `src/Meltype.Core/Composition/CompositionText.cs` の `SplitEnglishFinalN` (393 行目。`python` + `no` で、まとまった ん を打っている途中に割り直す)。単位を割り直す直しは、`CompositionDetector` ではなく `CompositionText` に入る。
- `docs/KNOWN_LIMITS.md` の K10: 区切りが単位の境目に限られることは、既知の制限として載っている。
- 開いている PR (#123・#124・#125。要件 121〜123) の差分に `CompositionText.cs` は入っていない (2026-12-22 に確認)。
- 本家 (yksr-melt/Meltype) の扱い: 本家の直し方は知らない (コードは読まない・写さない)。

## minimum の要件 (これだけは満たす)
1. `windows`・`ios`・`mac`・`web`・`android` のすぐ後ろに `apuri` を打つと、`英単語 + あぷり` になる。頭が大文字の形 (`Windowsapuri` など) と、後ろに日本語が続く形 (`windowsapuriwo`・`windowsapurike-shon`) も同じ。
2. 対象の語は、上の 5 語を一覧で持つ (下の「人の判断」の決定)。一覧の語でも、かな 1 音の途中から始まる形は対象にしない (`shiosapuri` の中の `ios`)。
3. それ以外の入力は今までどおり。

## 非目標 (今回はやらない)
- `apuri` 以外の、母音で始まる語 (`anke-to`・`appude-to` など) へ広げること。今の挙動の例: `windowsanke-to` → `windowさんけーと`、`webanke-to` → `うぇばんけーと`、`macadoresu` → `まかどれす`、`windowsappude` → `windowさっぷで`。
- 一覧に無い語で同じ割れ方をする形。今の挙動の例: `gitapuri` → `ぎたぷり`、`githubapuri` → `ぎてゅばぷり`、`zoomapuri` → `ぞおまぷり`、`testapuri` → `てsたぷり`、`teamsapuri` → `teamさぷり`、`newsapuri` → `newさぷり`、`kidsapuri` → `kidさぷり`。
- `apuri` と関係のない形で同じく崩れるもの (`desktopapuri` → `deskとぱぷり`、`discordapuri` → `discorだぷり`、`amazonapuri` → `あまぞなぷり` も一覧の外)。
- `lan`・`log` が小書きの `ぁ`・`ぉ` になる件 (別の要件の候補)。

## 受け入れる変化 (実装後に Core で測った。base は origin/main `c58b9152`。実機は未確認)
- 打っている途中の表示は、`apuri` の最後の `i` で切り替わる (`windowsapur` は `windowさぷr`、`i` で `windowsあぷり`)。`apuri` まで打たずに確定した形 (`windowsapu`) は今までどおり崩れたまま。
- 「〜い」のすぐ後ろに `macapuri` を打つと、「い」が英単語 `imac` に取られる。元から崩れていた入力が、別の崩れ方になる (`atarashiimacno` → `あたらしimacの` は base でも同じ)。`atarashii macapuri`・`atarashiiMacapuri` は `あたらしいmacあぷり`・`あたらしいMacあぷり`。

| 打鍵 + Enter | base | new |
|---|---|---|
| `atarashiimacapuri` | `あたらしいまかぷり` | `あたらしimacあぷり` |
| `ookiimacapuri` | `おおきいまかぷり` | `おおきimacあぷり` |
| `furuimacapuri` | `ふるいまかぷり` | `ふるimacあぷり` |

- かな 1 音の境目に `ios`・`mac`・`web` ができる日本語は、英単語になる (実際に打つ場面は思い当たらない。推測)。`apurimento` のような `apuri` で始まる語も割り直す。

| 打鍵 + Enter | base | new |
|---|---|---|
| `aiosapuri` | `あいおさぷり` | `あiosあぷり` |
| `kaiosapuri` | `かいおさぷり` | `かiosあぷり` |
| `kamacapuri` | `かまかぷり` | `かmacあぷり` |
| `iosapurimento` | `いおさぷりめんと` | `iosあぷりめんと` |
| `windowsapurimento` | `windowさぷりめんと` | `windowsあぷりめんと` |

- 確定する前の F6・F7・F8 は、割れた子音が英字のまま残る。F10 は打った英字に戻る (base と同じ)。

| 打鍵 | F6 (base → new) | F7 (base → new) |
|---|---|---|
| `macapuri` | `まかぷり` → `まcあぷり` | `マカプリ` → `マcアプリ` |
| `webapuri` | `うぇばぷり` → `うぇbあぷり` | `ウェバプリ` → `ウェbアプリ` |
| `iosapuri` | `いおさぷり` → `いおsあぷり` | `イオサプリ` → `イオsアプリ` |

- URL・ドメイン・ドライブ名と見る打った形 (`://`・`www.`・ドメインの末尾の一覧の `.com/` など・`:8080/` のようなポート番号・`C:/`) より後ろは割り直さない (査読で見つかった回帰を直した)。同じ入力の後ろのほうも割り直さないので、`C:/Usersniaruwebapuri` は base と同じ `C:/Usersにあるうぇばぷり`。
- 時刻や比の後ろ (`10:30/webapuri`) と `.ai/` の後ろ (`desu.ai/webapuri`) も割り直さない (base と同じ)。
- 上の形に当たらない打ち方は、base では英字のままだったものが割り直される (査読 2 周目が打った)。まれと見て残す。

| 打鍵 + Enter | base | new |
|---|---|---|
| `my.androidapuri` / `docs.androidapuri` | 打ったまま | `my.androidあぷり` / `docs.androidあぷり` |
| `192.168.0.1/Macapuri` | 打ったまま | `192.168.0.1/Macあぷり` |
| `src/main/Webapuri` | 打ったまま | `src/main/Webあぷり` |
| `C:Macapuri` | 打ったまま | `C:Macあぷり` |
| `twitch.tv/androidapuri` / `docs.rs/androidapuri` (一覧に無い末尾) | 打ったまま | `twitch.tv/androidあぷり` / `docs.rs/androidあぷり` |

- 後ろに `.com` などが続く形は、base でも崩れている (`Webapuri.com` は base `Weばぷり。こm` → new `Webあぷり。こm`)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/apuri-125.tsv` を足す。「直す」の行は実装前は外れ、実装後は当たる。「守る」の行は前後とも当たる (下の行は実装前に origin/main `634e388` の `--expect` で、直す 13 行が外れ・守る 14 行が当たることを確かめた。正解表には、査読の後で URL の守り 8 行と、割り直す 3 行 (`iosapuri/androidapuri`・`desu.webapuri/androidapuri`・`awww.webapuri`) も足した)
  ```
  # カテゴリ: 直す (要件 125)
  windowsapuri	windowsあぷり	full	要件 125
  iosapuri	iosあぷり	full	要件 125
  macapuri	macあぷり	full	要件 125
  webapuri	webあぷり	full	要件 125
  androidapuri	androidあぷり	full	要件 125
  windowsapuriwo	windowsあぷりを	full	要件 125
  kyouhawindowsapuri	きょうはwindowsあぷり	full	要件 125
  windowsapurike-shon	windowsあぷりけーしょん	full	要件 125
  webapurikaihatsu	webあぷりかいはつ	full	要件 125
  Windowsapuri	Windowsあぷり	full	要件 125
  Macapuri	Macあぷり	full	要件 125
  Webapuri	Webあぷり	full	要件 125
  Androidapuri	Androidあぷり	full	要件 125
  # カテゴリ: 守る (要件 125)
  sapuri	さぷり	full	要件 125 の守り
  kasapuri	かさぷり	full	要件 125 の守り
  apuri	あぷり	full	要件 125 の守り
  windowsnoapuri	windowsのあぷり	full	要件 125 の守り
  macnoapuri	macのあぷり	full	要件 125 の守り
  studysapuri	studyさぷり	full	要件 125 の守り
  proteinsapuri	proteinさぷり	full	要件 125 の守り
  dogsapuri	dogさぷり	full	要件 125 の守り
  bitaminsapuri	びたみんさぷり	full	要件 125 の守り
  shiosapuri	しおさぷり	full	要件 125 の守り
  chromeapuri	chromeあぷり	full	要件 125 の守り
  linuxapuri	linuxあぷり	full	要件 125 の守り
  iOSapuri	iOSあぷり	full	要件 125 の守り
  hanapuri	はなぷり	full	要件 125 の守り
  ```
- [x] テスト: `src/Meltype.Core.Tests/Apuri125Tests.cs` に `Req125_...` を足し、実装前に赤であることを確かめる。要点: Enter と Space、打っている途中の表示 (`windowsapur` まで今までどおり)、BackSpace、F10 で打った英字に戻る、かな入力・判定の強さ「手動」では変えない
- [x] 回帰なし: `tools/eval-compare.sh` (base origin/main) の broken 0、Core のテスト全件通過
- [x] 境界例: `tools/boundary-sweep.sh` の full で日本語の損失・英語の損失が 0 (出たら件数と形を「受け入れる変化」に書き、人が判断する)。査読員は、一覧の 5 語の綴りで終わる日本語 + `apuri` と、`X` + `sapuri` の形を自分で作り、base と比べる
- [x] 文書: `docs/KNOWN_LIMITS.md` の K10 に、この 5 語 + `apuri` は割り直すことを足す

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
`[ ]` の項目は未確認。`アプリ` のカタカナは azooKey の変換次第。
- [x] `windowsapuri` + Enter → `windowsあぷり` — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [x] `macapuri` + Enter → `macあぷり` — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `iosapuri`・`webapuri`・`androidapuri` + Enter → 英単語が崩れない
- [x] `windowsapuri` + Space → 英字の `windows` は変換されず、後ろだけ変換される (`windowsアプリ`) — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `windowsapuri` を 1 文字ずつ打つ → 最後の `i` で表示が切り替わるのが気にならない
- [x] `sapuri` + Space → `サプリ` が出る — 2026-12-22 リョウさんが実機で確認 (main c196dda。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `studysapuri` + Enter → `studyさぷり` (今までどおり)
- [ ] Safari のフォーム: `windowsapuri` + Enter → `windowsアプリ` か `windowsあぷり`
- [ ] ターミナル (zsh): `macapuri` + Enter → `macアプリ` か `macあぷり`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 割り直しが Swift・IMK の入力経路の変更を必要とする。
- 一覧の語に絞っても、守る行が崩れる、または boundary-sweep で想定していない形の損失が出る。

## 人の判断
### 決まったこと
- 2026-12-22 (リョウさん):「124 を承認」。次の確認への答え (まとめ役のセッション経由で受けた):「要件 124 をこの内容で承認して、実装と PR 作成まで進めていいですか？（マージの前に、もう一度確認します）」。示した内容は、対象は 5 語・「アプリ」以外の語には広げない・途中の表示は最後の `i` で「windowsあぷり」に切り替わる見込み、の 3 つ。許可は作業ブランチの push と PR 作成まで (マージ・版の更新・公開はしない)。下の「残り」の 2 つは、この承認で決まった。
- 2026-12-22 (リョウさん): 対象の語は `windows`・`ios`・`mac`・`web`・`android` の 5 語の一覧に絞る。辞書の英単語すべてには広げない。
  - 得: 影響が読める / 損: `github`・`zoom`・`git`・`teams`・`news`・`kids` などは崩れたまま。
  - 辞書の英単語すべてにしない理由: `proteinsapuri` (`proteins` も英単語) や `dogsapuri` が「アプリ」に化けうる。
- 2026-12-22 (リョウさん):「このまま進める」。「『新しいmacアプリ』を続けて打つと『あたらしimacあぷり』になる点は、このままでいいですか？」への答え。この要件では直さない。
- 2026-12-22 (リョウさん):「両方マージして」。PR #128 (要件 124) と PR #129 (この要件) を、CI の成功を確かめて main にマージしてよいかへの答え。
- `apuri` 以外の母音で始まる語へは広げない。
- 打っている途中の表示が最後の `i` で切り替わることを受け入れる。

## 測った結果 (2026-12-22、Core)
- `apuri-125.tsv`: base 22/38 → new 38/38。eval-compare (base origin/main `c58b9152`) は broken 0 / fixed 16。
- Core のテスト 1700/1700 (クラスごとに分けて流し、重複を除いて数えた。うち 2 件は実機データの写しを渡していないので中身をスキップ)。
- `tools/boundary-sweep.sh` full: 684,747 入力で、日本語の損失 0・英語の損失 0・その他の変化 0。流したのは `71c88c32` のコード。その後の直し (URL の見分け) は、URL の形と `apuri` の両方を含む入力だけに効き、比較の入力にそういう行は 0 件。比較の入力は 5 語 + `apuri` の形をほぼ踏まないので、ねらいの効き目はこの比較では測れない。

## 測れていないこと
- 漢字・カタカナの変換、実機の入力欄の挙動 (偽の変換エンジンのため)。
- 実機の NSSpellChecker による英単語の判定 (Core のテストは同梱の一覧を使う)。
- カスタムローマ字表 (AZIK など) との組み合わせ。

## 記録 (ループが書く)
- 2026-12-22 下書き 1 周 (別のエージェントの査読はしていない)。番号は全ブランチ・開いている PR を見て 124 を選んだ。
- 2026-12-22 実装。別のエージェントの査読 1 周目: 止める 0・直す 3 (URL の中が崩れる、K10 と AGENT_STATE が未更新、この文書が実装前のまま)。直した。2 周目: 止める 0・直す 2 (句点の後ろの 2 つ目の語を割り直さない、この文書の URL の説明が実測より広い)。直した。3 周目: 止める 0・直す 0 (任意 2 件はこの文書に足した)。
- 2026-12-22 番号を 124 → 125 に付け直した (push の前に、PR #128 の `124-la-english-words` が先に 124 を使っていた)。承認の言葉の「124」はこの要件を指す。コミット文の「124:」もこの要件。
