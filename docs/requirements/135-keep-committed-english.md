---
title: 確定した英単語 (data・main・issue など) が、次に日本語を打つとひらがなに書き換わるのを直す
status: approved   # draft | approved | done。approved にするのは人 (2026-12-25 リョウさんがチャットで承認)
source: 2026-12-25、PR #134 (要件 127) の査読中に見つかった、main に前からある不具合
scope: core
---

# 135 確定した英単語を、次の日本語でひらがなに書き換えない

**決定 (2026-12-25 リョウさん「案 A で承認」)**: 案 A。「要件 135 を、どちらの案で承認しますか？」への答え。許可は作業ブランチの push と PR 作成まで (main へのマージ・版の更新・公開・IME の入れ替えはしない)。

**追補の決定 (2026-12-25 リョウさん「直す」)**: 「覚えさせた repo が、英単語のすぐ後ろではまだ「れぽ」に書き換わります。これも直しますか？」への答え。中身は下の「追補」。許可は作業ブランチの push と PR 作成まで (main へのマージ・版の更新・公開・IME の入れ替えはしない)。

**決めてもらったこと**: どちらの案で直すか。

- **案 A (おすすめ)**: ひと続きに打つと英字のままになる語 (`data`・`issue` など 85 語) と、英字と覚えさせた語は、分けて打っても英字のまま残す。`data` Enter `wokakunin` Enter が「だたを確認」でなく「dataを確認」になる。`I love sushi` の後の「がすき」で「すし」に直る働きは残す。損は小さい: `nissan` が「にっさん」に戻らなくなる (確定した直後に F6 で「日産」に直せる)。
- 案 B (広げる): A に加えて、英単語のすぐ後ろに分けて打った `repo`・`token`・`mode` など 211 語も残す (`GitHub repo` + `wokakunin` が、今の「GitHub れぽを確認」でなく「GitHub repo を確認」になる)。代わりに、同じ場所で日本語のつもりで打った `saga` (さが) など 20 語ほども、英字のまま残る。ひと続きに打つ形 (今は「GitHub レポを確認」) は、B でも変わらない。A を入れた後からでも足せる。

直るまでの逃げ道: 設定「確定後も文脈に合わせて直す」を OFF にすれば、今の版でも書き換わらない。ただし、`I love sushi` の後の「がすき」だけでなく、`i want` を I want に、`New York no` を New York の に直す働きも止まる。

## 背景 (誰が、何に困っているか)
- 英単語を打って Enter (または Space) で確定し、続けて日本語を打つ人。画面に出ていた `data` が、次の確定で「だた」に変わる。確定した後の文字が変わるので、気づきにくい。
- 設定「確定後も文脈に合わせて直す」(既定 ON) の働き。英文の途中で英字になった `sushi` を、後ろの日本語を見て「すし」に直すためのもので、`data` のような語まで巻き込んでいる。
- 利用者からの報告は見つかっていない (Issue と `docs/voice` を探した)。

## 変わること (案 A)
「製品の経路」で見た。本体・azooKey・macOS のスペルチェッカーをつないだ製品のコード (ライブ変換 ON、Zenzai OFF) を、**入力欄を通さずに**動かしたもので、実機の確認ではない。`⏎` は Enter、`␣` は Space。「直した後」は、リポジトリの外の写しに入れた試作の結果。

| 打ち方 | いま | 直した後 |
|---|---|---|
| `data⏎wokakunin⏎` | だたを確認 | **dataを確認** |
| `data␣wokakunin⏎` | だたを確認 | **data を確認** (打った空白は残る。`google␣wokakunin⏎` が今も「google を確認」なのと同じ) |
| `main⏎nokaigi⏎`・`remote⏎dekaigi⏎` | まいんの会議・れもてで会議 | **mainの会議・remoteで会議** |
| `issue⏎wokakunin⏎`・`message⏎wookuru⏎` | いっすえを確認・めっさげを送る | **issueを確認・messageを送る** |
| `session⏎nokaishi⏎`・`office⏎niiku⏎` | せっしおんの開始・おっふぃせにいく | **sessionの開始・officeにいく** |
| 英字と覚えさせた `repo` で、`repo⏎wokakunin⏎` | れぽを確認 | **repoを確認** |
| `nissan⏎nokuruma⏎` | にっさんの車 | **nissanの車** |
| `datawokakunin⏎` (ひと続き) | dataを確認 | 同じ |
| `I␣love␣sushi␣gasuki⏎` | I love すしがすき | 同じ |
| `New␣York␣no␣tenki⏎`・`iPhone␣you␣nokesu⏎` | New York のてんき・iPhone ようのけす | 同じ |
| `matcha⏎wonomu⏎` | まっちゃをのむ | 同じ (ひと続きでもかなになる語) |
| `GitHub␣repo␣wokakunin⏎` (`repo` を覚えさせていない) | GitHub れぽを確認 | 同じ (「残る形」) |

どの語で起きるか (ローマ字入力): 英語の辞書 (`english.txt`) に、ローマ字としても最後まで読める語が 541 語ある。そのうち 87 語は、前に何も無くても英字で確定し、**87 語とも、続けて日本語を確定すると書き換わる** (Core でも、製品の経路でも)。ひと続きに打つとかなになる `matcha`・`tamagotchi` を除いた 85 語が、案 A の対象。語を覚えさせていない人では、この 85 語のほかは何も変わらない。

> abundance addon attention attitude before begin bizarre bounce button cease chance cheese choice choose dance data database domain dungeon dunno emotion face fake fashion feature fence figure finance future gamma gazette gimme gotta happen hence hindi hippo hope issue japanese juice kitchen kitten kyocera madison main mature media menace mention message mission mitten nature nissan notice nuance ocean office origin ounce outta paradise pause peace piece pizza radio reference region remote ribbon romance russian safe season session settee showauto sierra sudden tattoo teenage terrace undefine

設定「慎重」では、87 語でなく 64 語で起き、案 A で 60 語が止まる。残る 4 語 (`matcha`・`tamagotchi`・`office`・`terrace`) は、慎重ではひと続きでもかなになる (Core)。

起きない形 (今も、直した後も): 間で改行した・カーソルを動かした。英語の機能語のすぐ後ろ (`I love data gasuki`。ただし `radio`・`nissan`・`kyocera` は今は書き換わり、案 A で止まる)。2 語目が英語とも読める語 (`no`・`to`)。1 語目が大文字で始まる (`Data`)、固有名詞 (`google`)、ローマ字で読めない語 (`test`)。F10 で英字にして確定した、その 1 回。

## 今の動き (既に分かっていること)
- 原因: `src/Meltype.Core/Composition/CompositionController.cs` の `CorrectPreviousCommit` (4334 行)。前の確定が「英語とも日本語とも読める語」の英字で、次の確定がはっきり日本語なら、前の語をかなにして入れ直す。前の語が**文脈のおかげで英字になったのか (sushi)、文脈が無くても英字の語なのか (data) を見ていない**。
- 過去の決まり: `docs/IMPROVEMENT_PLAN.md` の P27・P35 で、英語の機能語のすぐ後ろ (`I want to go`・`Are you`) では書き換えない例外を足した。「単独でも英字になる語」の話は出てこない。`docs/KNOWN_LIMITS.md` にも載っていない。
- `docs/USAGE.md` は、覚えた語を「次からその語は英字にする」と説明している。今の書き換えは、この説明と逆になっている。
- 本家 (meltype/Meltype。yksr-melt/Meltype から移った): 2026-12-20 の PR #3379 で、この働きを**設定ごと削除**した。理由は「役に立つ場面が少なく、特別な場合分けが多い」(読んだだけで、動かしていない)。

## 直し方の案
同じ入力で比べた (Core、ローマ字入力、試作)。

| 案 | 止まる語 | 85 語で残る書き換え (8,256 入力中) | 守る形で変わる (3,312 入力中) | 覚えた語で残る書き換え (2,156 入力中) |
|---|---|---|---|---|
| 今 | — | 8,256 | — | 2,156 |
| **A (おすすめ)**: ひと続きで英字のままの語と、覚えた語は書き換えない | 85 | **0** | **0** | 12 (`to`・`no`・`he`。わざと残す) |
| B: A に加えて、かなにしても日本語の語にならない語も書き換えない | 296 | 0 | 6 (`dark mode kore…` が良くなる) | 12 |
| C: `english-readable.txt` の語だけ書き換えない (見つけた査読員の案) | 34 | 4,992 | 0 | 2,020 |
| D: Enter で確定した語は書き換えない | 538 | 4,128 | 1,320 | 1,078 |
| E: 英語をかなに直すのをやめる (本家と同じ向き) | 538 | 0 | 3,090 | 0 |

- 数え方: 8,256 は、541 語 × 前の文脈 8 通り × Enter・Space × 続き 8 通りの 69,248 入力のうち、85 語が書き換わる分。守る形は、英語の名前 + 助詞 (`New York no`・`Google Chrome to`) と日本由来の語 (`I love sushi`)。日本由来の語のうち 85 語に入る `radio`・`nissan`・`kyocera` は除いてあり、この 3 語の 72 入力は案 A で全部変わる (`I love nissan` + `gasuki` は「nissan がすき」)。2,156 は、どの語も 2 回覚えさせて打った入力のうち、今は書き換わる分。
- **A の得**: 今は崩れる 85 語が、分けて打っても英字のまま残る。覚えさせた語が書き戻されない。`wokakunin` を続けた形では、85 語ともひと続きに打ったときと同じになる (製品の経路)。ほかの続きでは、ひと続きのほうが崩れることがある (`button` + `nokaigi` は、ひと続きだと「ぶっとんお会議」、案 A は「buttonの会議」)。
- **A の損**:
  - 85 語をかなにしたかった人は、書き換えに頼れなくなる。かなの読みが日本語の語になるのは `nissan` (にっさん) だけ (同梱の読みの辞書で調べた)。確定した直後に F6 を押せば「日産」に直せて、次からも日産になる。
  - 英字と覚えさせた語は、日本語のつもりで打っても英字のまま残る。`sushi` を覚えさせた人の `sushi⏎gasuki⏎` は「すしがすき」から「sushiがすき」に、`made` を覚えさせた人の `Slack made iku` は「Slack までいく」から「Slack made いく」になる (ひと続きに打てば、今も英字)。戻すには、F6 で 1 度かなにする。
- **B の得**: 覚えさせなくても、英単語のすぐ後ろの 211 語が英字のまま残る。
- **B の損**: かなにしたときに日本語の語になるかを、同梱の辞書で決める。だから、辞書に無い日本語 (`saga` = 佐賀、`shake` = しゃけ、`raise` = 来世 など 20 語ほど。一覧を目で見た数) も、英単語のすぐ後ろでは英字のまま残る。ひと続きに打つ形は直らない (`GitHub repowokakunin` は「GitHub レポを確認」、`API tokenwosettei` は「API 都県を設定」のまま)。
- **A を先にする理由**: `repo` や `token` がひと続きでもかなになるのは、「ローマ字としても読める語は日本語にし、英字にしたければ覚えさせる」という、別の決まりのため。ひと続きの形と一緒に考えるほうがよく、B は A を入れた後からでも足せる。
- **C・D・E をすすめない理由**: C は `issue`・`message`・`office` など 51 語と、覚えた語が残る。D は Space で確定した形が残り、Enter で確定した `sushi` も直らなくなる。E は `I love すしがすき` も `New York のてんき` も直らなくなる。

## minimum の要件 (これだけは満たす)
1. 英字で確定した語が、**前に何も無いものとして**、ローマ字でその語に `wo` を続けて打ったとき (`datawo`) に英字のままになる語なら、次に日本語を確定しても書き換えない。Enter で確定したときも、Space で確定したときも同じ。前の文脈は、この判定に使わない (使っても結果がほとんど変わらなかったので、単純なほうにする)。
2. 利用者が英字と覚えさせた語も同じ。ただし助詞と同じ綴りの `to`・`no`・`he` は、覚えていても今までどおり書き換える (覚えた人の `Google Chrome to ringo` を「とりんご」のままにする)。`made`・`demo` は、この例外に入れない。
3. 1 と 2 に当たらない語の結果は、1 つも変えない (`I love sushi`・`New York no`・`iPhone you`・`matcha`・`GitHub repo`)。
4. 逆向きの直し (`i want` → I want、`make sure you have`) と、機能語の後ろの例外 (P27・P35) は変えない。
5. Space で確定したときに入った空白は、残す。
6. 決めるのは、その語を確定した時点の設定と学習。設定「英語 / 日本語の学習を前の文脈ごとに分ける」が ON だと、次の語を打つときには学習の答えが変わるため。
7. 語の一覧を新しく持たない (辞書を足せば、その語も守られる)。設定・学習データ・辞書の形式と、Swift は変えない。
8. かな入力 (JIS) でも、1 と 2 の同じ語を守る。それより広げない。
9. 説明を合わせる: `docs/USAGE.md` の「確定した後の自動修正」に、書き換えない語のことを 1 行足す。

## 非目標 (今回はやらない)
- **残る形 1**: 前の英単語のおかげで英字になった語は、今までどおり書き換わる。`GitHub repo wokakunin` → 「GitHub れぽを確認」、`API token wosettei` → 「API とけんを設定」。直す手: **前に何も無い所で `repo` だけを打ち、「れぽ」と出ているところで F10、Enter** (よく使う日本語と同じ綴りの `demo`・`name`・`make` などは、同じことを 2 回)。この要件が入れば、覚えた語は書き戻されない。はじめから英字で出ている所 (`GitHub repo` や、英字で終わる行の次の行) で F10 を押しても、覚えない。
- **残る形 2**: かな入力 (JIS。実験的) では 541 語のうち 519 語が単独で英字になり、今は全部書き換わる。この要件の後も 434 語が残る。しかも、ローマ字としての読みになる (`sushi` のキーを打った語が「すし」)。
- **残る形 3**: カスタムローマ字表 (既定 OFF) に `nw` のようなキーがあると、`n` で終わる 25 語 (`main`・`session` など) は、今までどおり書き換わる。覚えた語は残る。
- 残る形 1 と 2 は `docs/KNOWN_LIMITS.md` に、3 は `docs/CUSTOM_ROMAJI.md` に載せる。
- 後ろが日本語でも、打った空白を消すこと。`google`・`test` も含めて、全部の英単語の動きが変わる。
- `nissan` や `matcha` を、最初の確定の時点で日本語にすること。
- この働きをやめること、設定の既定を OFF にすること (案 E)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/committed-english-135.tsv` を足す。上の 8 行は実装前に外れ (`--repro` で確かめた)、下の 5 行は守り (今も当たる)
  ```
  data wokakunin	data をかくにん	full	要件 135
  main nokaigi	main のかいぎ	full	要件 135
  remote dekaigi	remote でかいぎ	full	要件 135
  issue wokakunin	issue をかくにん	full	要件 135
  message wookuru	message をおくる	full	要件 135
  session nokaishi	session のかいし	full	要件 135
  office niiku	office にいく	full	要件 135
  GitHub main wokakunin	GitHub main をかくにん	full	要件 135
  I love sushi gasuki	I love すしがすき	full	要件 135 (守り)
  New York no tenki	New York のてんき	full	要件 135 (守り)
  Google Chrome to ringo	Google Chrome とりんご	full	要件 135 (守り)
  matcha wonomu	まっちゃをのむ	full	要件 135 (守り)
  GitHub repo wokakunin	GitHub れぽをかくにん	full	要件 135 (守り。残る形)
  ```
- [x] テスト: `src/Meltype.Core.Tests/KeepCommittedEnglish135Tests.cs` に足した (10 件。実装前は赤 6・守り 4 が書いてあるとおり、実装後は 10 件とも通る) (赤 = 実装前に落ちる。守り = 実装前も通る。守りは、かっこの改造を写しに入れると落ちることを確かめる)
  - `Req135_EnglishByItself_IsNotRewritten` (赤): `data`・`main`・`remote`・`issue`・`message`・`session`・`office`・`button`・`media`・`radio` を、前に何も無い所・日本語の後ろ・英単語の後ろで、Enter と Space で。入力欄の文字を消す編集が 1 つも出ない。英単語の後ろだけ残さない改造でも落ちる
  - `Req135_EveryWord_MatchesTypingInOneGo` (赤): `english.txt` の、ローマ字としても読める語を全部打つ。単独の Enter で英字になった語は、`wokakunin` を続けると、ひと続きに打った結果と同じになる。語が 80 未満なら落とす
  - `Req135_LearnedEnglish_IsNotRewritten` (赤): F10 で覚えさせた `repo`、2 回覚えさせた `sushi`・`made` (`Slack made iku`)・`demo`
  - `Req135_CustomRomajiTable_KeepsLearnedWords` (赤。実装の査読で足した): カスタムローマ字表に `nw` のキーがあっても、覚えた `token` は残る
  - `Req135_LearningPerContext_UsesTheContextAtCommit` (赤): 学習を文脈で分ける設定が ON で、日本語の後ろで覚えた語。次の語を確定するときに調べる改造でも落ちる
  - `Req135_KanaInput_KeepsTheSameWords` (赤): かな入力でも `data`・`issue` は残り、`sushi` は今までどおり
  - `Req135_LearnedParticles_AreStillRewritten` (守り。助詞の例外を外す改造で落ちる)
  - `Req135_EnglishOnlyByContext_IsStillRewritten` (守り。英字で確定した語を全部残す改造で落ちる): `I love sushi`・`New York no`・`Google Chrome to`・`iPhone you`・`GitHub repo`
  - `Req135_JapaneseInOneGo_IsStillRewritten` (守り。単独で英字なら残す改造・判定の強さを渡さない改造で落ちる): `matcha`・`tamagotchi`、慎重での `office`
  - `Req135_ToEnglishDirection_Unchanged` (守り。日本語を英字に直す向きを止める改造で落ちる): `i want`・`make sure you have`
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過 (今あるテストの期待は変えない)
- [x] 前後の比較 (道具はリポジトリの外。結果を PR に貼る): 上の 69,248 入力で、変わるのは 85 語だけ、変わった入力はすべて「書き換えが止まった」もの。判定の強さ (慎重・積極的)、「一覧の語をかなで」、「英単語の前後に空白」、コード系アプリ、ライブ変換 ON、かな入力のどれでも、85 語の外に変化が無い。2 語目を予測の候補から確定しても、85 語は書き換わらない
- [x] 製品の経路での確認 (同じく PR に貼る): 「変わること」の表のとおり。`wokakunin` を続けた形で、85 語ともひと続きに打ったときと同じ
- [x] 文書: `docs/USAGE.md` (minimum の 9)、`docs/KNOWN_LIMITS.md` (残る形。K116・K117)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
始める前に: 「Meltype 辞書」の「学習した語」に、`data`・`main`・`issue`・`sushi`・`repo` が無いかを見る。ある語は、学習のほうが勝って結果が変わりうるので、その項目を飛ばす (消さない)。`data` があれば、代わりに `button`・`media` で打つ (`button` Enter、`wokakunin` Enter → 「buttonを確認」)。
- [ ] TextEdit: `data` Enter、`wokakunin` Enter → 「dataを確認」 (直す前は「だたを確認」)
- [ ] TextEdit: `data` Space、`wokakunin` Enter → 「data を確認」 (空白が残る)
- [ ] TextEdit: `issue` Enter、`wokakunin` Enter → 「issueを確認」。`main` Enter、`nokaigi` Enter → 「mainの会議」
- [ ] TextEdit: `I love sushi` Space、`gasuki` Enter → 「I love すしがすき」 (今までどおり)
- [ ] TextEdit: `New York no` Space、`tenki` Enter → 「New York のてんき」 (今までどおり。漢字になることもある)
- [ ] TextEdit: 新しい行で `repo` を打ち、「れぽ」と出ているところで F10 (キーボードによっては fn+F10)、Enter。改行してから `repo` Enter、`wokakunin` Enter → 「repoを確認」。**後に残るもの**: `repo` を英字と覚える。要らなければ「学習した語」で `repo` を消す
- [ ] ターミナル (zsh): かなキーを押してから `data` Enter、`wokakunin` Enter → 「dataを確認」。終わったら Ctrl+C で行を捨てる (もう 1 度 Enter を押すと、コマンドとして実行される)
- [ ] Safari のフォーム: `data` Enter、`wokakunin` Enter → 「dataを確認」 (送信しない)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 85 語と、覚えた語のほかで、確定する文字が変わる。
- `wokakunin` を続けた形で、85 語のどれかが、製品の経路でひと続きの結果と食い違う。
- 英語かどうかの判定 (`CompositionDetector.cs`) や辞書を変えないと直らない。

## ほかの要件との関係
- 要件 127 (PR #134。2026-12-25 に main に入った): 対象は `hwinfo`・`hyinfo` の 2 語だけになった。見送った `info` 単独は、この不具合が直ってから、あらためてリョウさんが決めることになっている。`info` を英字にすると決めたときは、この要件の働きで書き戻されない (見送った版の変更を試作に重ねて、Core で見た)。
- 要件 133 (`50ccbaiku`): 変えるファイルが重ならない見込み (こちらの製品コードは `CompositionController.cs` だけ)。

## 測った結果 (2026-12-25、実装したコード)
- 直し方: 英字で確定した時点で、その語に `wo` を続けて打った形を仮に判定し、英字のままなら確定の記録に印 (`CommitRecord.KeepEnglish`) を付ける (覚えた語は、判定しないで付ける)。次の確定で、印のある語は書き換えない。製品のコードで変えたのは `CompositionController.cs` だけ (21 行増・2 行減)。
- 前後の比較 (base origin/main `4cf66b92`、Core):

  | 条件 | 入力 | 直す前の書き換え | 止まった書き換え | 85 語の外の変化 |
  |---|---|---|---|---|
  | 標準 (541 語 × 文脈 8 × Enter・Space × 続き 8) | 69,248 | 33,328 | 8,256 (85 語) | 0 |
  | 慎重 | 8,656 | 1,040 | 960 (60 語) | 0 |
  | 積極的・「一覧の語をかなで」 ON・「英単語の前後に空白」 ON・コード系アプリ・ライブ変換 ON (それぞれ) | 8,656 | 4,824〜5,000 | 1,360 (85 語) | 0 |
  | 手動 (この働きが無い) | 8,656 | 0 | 0 | 0 |
  | かな入力 | 541 | 519 | 85 (85 語) | 0 |
  | 2 語目を予測の候補から確定 | 1,082 | 174 | 170 (85 語) | 0 |
  | 守る形 (英語の名前 + 助詞、日本由来の語) | 3,312 | 3,090 | 0 | 0 |
  | 2 回覚えさせた語 (541 語) | 2,164 | 2,156 | 2,144 (`to`・`no`・`he` の 12 は残る) | — |

  どの条件でも、「書き換えが止まった」以外の変化は 0。
- 回帰ゲート: broken 0 / fixed 8 (1383 → 1391 / 1492、40 表)。品質テスト 1295/1296 (直す前と同じ。外れは `my name is taro`)。Core のテスト 1770/1770 (main は 1760。うち 2 件は、実機データの写しを渡していないので中身をスキップ)。今あるテストの期待は変えていない。
- `tools/boundary-sweep.sh` の light: 1 回打って Enter する形は、35,892 入力で変化 0。
- 製品の経路 (実装した本体を組み込んだ版。入力欄は通さない): 「変わること」の表の行が全部、書いてあるとおり。85 語は、Enter でも Space でも、`今日は` の後でも、書き換えが 85 → 0。Enter の結果は 85 語ともひと続きと同じ、Space の結果は 85 語とも「語 を確認」。541 語を打って、変わったのはちょうど同じ 85 語 (`GitHub` の後ろで Space で区切っても同じ 85 語)。
- Mac のビルド: `mac/build.sh --no-install` 成功 (刈り込みの警告 0)。`Meltype --self-test` 293 件・`MeltypeDictionary --self-test` 449 件 (一時フォルダーのデータ) とも PASS。`tools/check-mac-aot-settings.py` は FAIL 0。入れ替えはしていない。
- カスタムローマ字表に `nw` → ねい がある形 (Core): 覚えていない 85 語の書き換えは 85 → 25 (残る形 3)。2 回覚えさせた 541 語では、`to`・`no`・`he` のほかは書き換わらない。
- テストの確認: 壊す改造 11 個 (助詞の例外を外す・`demo` も例外に入れる・覚えた語を先に残す行を外す・判定の強さを渡さない・確定した語を全部残す・単独で英字なら残す・次の語を確定するときに調べる・Enter で確定した語だけ残す・`english-readable.txt` の語だけ残す・英単語の後ろだけ残さない・日本語を英字に直す向きを止める) を 1 つずつ写しに入れ、どれも書いてあるテストが落ちた。

## 測れていないこと
- 実機の入力欄。Zenzai ON での表示 (書き換えは変換と関係が無いので、変わらない見込み)。
- ターミナルで、今この不具合が起きているか (`docs/HOST_COMPAT.md` の記録では、前の語を直す働きはターミナルでも効いた)。
- 利用者がどの語を覚えさせているか。利用者のデータは読んでいない。
- 実際の文で、この不具合がどのくらい起きているか。正解表と品質テストの文を英単語ごとに区切って打つと、240 文のうち 4 文 (どれも `main`) で起きた。
- Windows・Linux は対象外 (Core は共通)。

## 追補 (2026-12-25): 学習を文脈ごとに分ける人でも、覚えた語を残す
main に入れた版 (a477382c) を実機で確かめて見つけた形。設定「英語 / 日本語の学習を前の文脈ごとに分ける」(既定 OFF) が ON の人で起きる。リョウさんの設定は ON。

`repo` を、日本語の後ろで F10、Enter と覚えさせてある場合:

| 打ち方 | いま | 直した後 |
|---|---|---|
| `GitHub␣repo␣wokakunin⏎` | GitHub れぽを確認 | **GitHub repo を確認** |
| 英字で終わる行の、次の行で `repo⏎wokakunin⏎` | れぽを確認 | **repoを確認** |
| 日本語の後ろで `repo⏎wokakunin⏎` | repoを確認 | 同じ |
| 設定が OFF の人の、上の 3 つ | repo は英字のまま | 同じ |

- **原因**: 設定が ON だと、日本語の後ろで覚えた語は「日本語の後ろの語」としてだけ覚える。英単語のすぐ後ろで打つと、覚えていない語の扱いになり、「残る形 1」と同じ動きで書き換わる。`repo` は英単語の後ろでははじめから英字で出るので、そこで F10 を押しても覚えない。この設定の人には、残る形 1 の「直す手」が、前に何も無い所で覚えさせたときにしか効いていなかった。
- **直し方**: 英字で確定した時点で覚えた語かを見るとき、今の文脈の答えに加えて、**日本語の後ろの答え**も見る。書き換えるかどうかは「後ろが日本語のとき、その語は英字か」の話なので、日本語の後ろで覚えた答えが当たる。
- **今までどおりにするもの**: 覚えていない語 (残る形 1 のまま)。日本語の後ろで、かなと覚えた語。1 回だけで、まだ英字になっていない語 (`sushi` など)。英語の後ろでだけ英字と覚えた語を、日本語の後ろで打った形。助詞と同じ綴りの `to`・`no`・`he`。設定が OFF の人の結果。
- **損**: 日本語の後ろで `sushi` を英字と覚えさせた人は、`I love sushi gasuki` の `sushi` も「すし」に直らなくなる。設定が OFF の人では、今もそうなる (案 A の損と同じ)。
- 設定・学習データの形式・辞書・Swift は変えない。変えるのは `CompositionController.cs` と `LanguageMemory.cs`。

完成条件:
- [ ] テスト (正解表は学習を持てないので、テストだけで守る)
  - `Req135_LearningPerContext_KeepsWordsLearnedAfterJapanese` (赤): F10 で覚えさせた `repo`・`token`・`demo` を、英単語の後ろ (Space・Enter) と、英字で終わる確定の後で打つ。前に何も無い所の `matcha`
  - `Req135_LearningPerContext_OtherAnswers_AreStillRewritten` (守り): 「今までどおりにするもの」の 5 つ。かなと覚えた語も残す改造、英語の後ろの答えも見る改造で落ちる
  - `ContextualLearningTests` に、文脈を決めて学習を見る形の 1 件
- [ ] 回帰なし: 回帰ゲートの broken 0、Core のテスト全件通過 (今あるテストの期待は変えない)
- [ ] 前後の比較: 設定が OFF なら変化 0。ON でも、覚えさせていなければ変化 0。日本語の後ろで覚えさせた 541 語を英単語の後ろで打つと、書き換えは 439 語から 2 語 (`a`・`i`。1 文字なので覚えられない) に減る

## 記録 (ループが書く)
- 2026-12-25 下書き。番号は、全部のブランチ・開いている PR・隣の作業ツリーを見て 135 にし、共有メモで予約した。
- 試作は、リポジトリの外の写しに入れて測った (このブランチのコードは変えていない)。main `a6aa4862` の写しに案 A を入れても、今ある Core のテスト 1756 件・正解表 1422 行・品質テストの結果は、1 つも変わらない。
- 製品の経路の道具: `mac/build.sh --no-install` で作る版の写しに、打鍵を標準入力から読む計測の口 (Swift) を足したもの。返ってきた編集を、入力欄の代わりの文字列に当てる。設定・学習は、自分で作った一時フォルダーだけを使う。
- 2026-12-25 別のエージェントの査読 1 周目: 止める 1・直す 8・任意 10。数字は全部、査読員の打ち直しと一致した。main に入った要件 127 の最終形との食い違い、F10 で覚えさせる手順の誤り、「ひと続きと同じ」の言い過ぎ、かな入力、守る形から除いた 3 語、正解表とテストで見逃す実装、前の文脈を使わないこと、実機の手順 (前からある学習) を直した。
- 2026-12-25 査読 2 周目: 止める 0・直す 2・任意 8。案 B の得と、損の起きる場所、設定を OFF にしたときの損を足した。1 周目の「前の文脈を使うと `GitHub repo` まで残る」は、測り直すと成り立たなかった (査読員も打たずに書いたものだと認めた) ので、その文を消した。
- 2026-12-25 直した所の確認: 指摘なし。
- 2026-12-25 18:16 リョウさんの承認 (案 A) を受けて実装を始めた。main は `4cf66b92`。
- 2026-12-25 実装 (1 周)。先にテストと正解表を足して赤を確かめ、`CorrectPreviousCommit` に条件を足した。
- 2026-12-25 実装の査読 (要件書を見た人とは別のエージェント) 1 周目: 止める 0・直す 3・任意 4。判定の強さを渡さない実装を見つけるテストが無かったこと、USAGE と K116 の「前に何も無くても英字になる語は残る」が `matcha` に合わないこと、カスタムローマ字表に `nw` があると `n` で終わる語が外れることを直した (覚えた語はコードで、覚えていない 25 語は文書で)。任意は、`demo` のテスト・「2 回」の書き方・一覧の行を直した。設定が OFF でも判定する点 (1 回 0.09 ms) は、そのままにした。査読員は、設定を組み合わせたでたらめな打鍵 132,000 列 (Core) と 4,000 列 (製品の経路) を直す前と比べ、違いは「書き換えが止まった」だけだった (Core の 1 件だけ、偽の変換エンジンで 4 語目が は → ha になった。製品の経路では同じ)。
- 2026-12-25 実装の査読 2 周目: 止める 0・直す 0・任意 4 (どれも PR 本文への追記。全部入れた)。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/144
