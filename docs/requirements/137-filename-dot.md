---
title: 日本語入力中に打ったファイル名 (memo.txt・b.txt) の . を、。 にしない
status: approved   # draft | approved | done。approved にするのは人 (2026-12-25 リョウさんがチャットで承認)
source: 2026-12-25 要件 136 の調べで見つけた、今の main の動き (要件 136 とは原因が別)
scope: core
---

# 137 日本語入力中に打ったファイル名の . を、。 にしない

**決定 (2026-12-25 リョウさん「一般アプリでも直す」)**: 案 B。「ファイル名の . が 。 になる件を、どのアプリで直しますか？」への答え。許可は作業ブランチの push と PR 作成まで (main へのマージ・版の更新・公開・IME の入れ替えはしない)。

**承認の後に分かったこと**: 下の表は、同梱の英単語の一覧だけで測った数。macOS のスペルチェッカーの答えも使う実機に近い条件では、547 → 78 は 420 → 75、517 → 443 は 400 → 341、14 → 1 は 12 → 1 (「本物のスペルチェッカーと変換エンジンでの確認」)。今も正しい名前が多いぶん直る数は減るが、案の並びは変わらない。

**決めてもらったこと**: 日本語入力のまま `memo.txt` と打つと `めも。txt`、`cat b.txt` と打つと `cat b。txt` になる。これを直すか。直すなら、ターミナルなどのコード系アプリだけか、メールやメモなどの一般アプリでもか。

- **案 B (おすすめ): 一般アプリでも直す。** 案 A に加えて、一般アプリでも `memo.txtを開く`・`image.png`・`このimage.pngを見る` と打てる。
- **案 A: コード系アプリだけで直す。** `cat b.txt`・`vim note.md` と、Claude Code に打つ `image.pngを見て` が直る。一般アプリは 1 文字も変わらない。
- **案 C: 直さない。** `docs/KNOWN_LIMITS.md` に載せ、避け方 (Enter や Space の前に F10) を書く。

| | 今 (案 C) | 案 A | 案 B |
|---|---|---|---|
| コード系アプリの `cat ` の後ろ: 実在のファイル名 1,683 個のうち崩れる数 | 547 | 78 | 78 |
| 一般アプリの行の頭: 同じ 1,683 個のうち崩れる数 (残りのほとんどは、`installer.py` のように、同梱の英単語の一覧に無い語) | 517 | 517 | 443 |
| 一般アプリの行の頭: 仕事でよく送る英語の名前 60 個のうち崩れる数 | 14 | 14 | 1 |
| 損 1: 文の終わりが「メモ。」か英字 1 文字 (「答えは b。」) のとき、すぐ後ろに pdf・csv などを続けると、`memo.pdfを送る` のように名前になる | 無し | コード系だけ | 両方 |
| 損 2: 英語の語の後ろに、すし・でも のような、英単語でもある 1 語 (errorメモ も) と `.log ` を空白で区切って打つと、`sushi.log` になる | 無し | コード系だけ | コード系だけ |

**どちらの案でも直らないもの**
- ローマ字の日本語の名前 (`kekka.csv`・`shiryou.pdf`) と、日本語のすぐ後ろの memo・note (`しりょうはmemo.txt`)。文の終わり (「まとめも。」「子供の手。」) と綴りで見分けられず、広げると普通の文が壊れた。
- ターミナルの Claude Code に日本語を続けて打つときの、行の頭の `memo.txt`・`run.py`。ターミナルは前の行の中身を返さないので、「日本語のすぐ後ろ」と同じ扱いになる (`image.png`・`b.txt` と、`cat ` などの後ろは直る)。

おすすめが B の理由:
1. 一般アプリの日本語の文は、損 1 のほかはほとんど変わらない。辞書の日本語 30,204 語 (活用と長音の語を含む) を文の終わりに置いて変わったのは「メモ」だけ。決まりを作るのに使っていない、査読員の新しい材料でも、下の名前 81 で 0、県名・地名 64 で 0、文 50 行で 3 (「b。」の形が 2、「べえ。」が 1) だった。
2. 一般アプリでは日本語入力のまま英語も打つので、何も切り替えなくても起きる。コード系アプリは英数入力で始まる。ただし、一度日本語入力に切り替えると次からも日本語入力で始まるので、ターミナルで Claude Code に日本語を打つ人には A の場面も多い。
3. 新しい考え方ではない。`ok.pdfwookuru` は今も `ok.pdfをおくる` になる。これを、日本語の語と紛れない綴り (image・note・run・app・b) に広げる。

B に都合の悪い事実: 上の 60 個のうち 46 個 (report.pdf・photo.jpg など) は、今も正しい。B で直るのは 13 個 (image.png・memo.txt・note.txt・todo.md・menu.pdf など) で、うち icon と backup は、この 60 個を見てから名前の語に足した。どちらの案も、判定の決まりが注釈を除いて約 240 行 (語の一覧を含む。承認のときは約 220 行と書いた) 増える。

## 背景 (誰が、何に困っているか)
- ファイル名を、入力を切り替えずに打つ人。README と `docs/KNOWN_LIMITS.md` の K79 は、ターミナルを日本語入力のままでもコマンドを打てるとしている。
- 気づかずに進むと困る形がある。`cat a.txt >> b。txt` はエラーにならず、別の名前のファイルができる (要件 136 の調べで、zsh で確かめた)。
- この形そのものの声は見つかっていない (声の文書の全ブランチと、この fork の Issue 5 件を探した)。近い声は本家 #1987 (`CLAUDE.mdwohiraku`。この fork では今も正しい)。
- 今の避け方: Enter や Space の前に F10。`shiryou` を変換してから `.pdf` と打つ形 (`資料.pdf`) は、今も正しい。

今の動き (main `4cf66b92`。Core のテスト用キーボード、打鍵 + Enter。**実機は未確認**。`=` は今と同じ):

| 打鍵 | アプリ | 今 | 案 A | 案 B |
|---|---|---|---|---|
| `cat b.txt`・`cat a.txt >> b.txt` | コード系 | `cat b。txt`・`cat a.txt >> b。txt` | 打ったまま | 打ったまま |
| `mv memo.txt note.txt` | コード系 | `mv めも。txtのて。txt` (間の空白も消える) | 打ったまま | 打ったまま |
| `cat docs/note.md` | コード系 | `cat docs/のて。md` | 打ったまま | 打ったまま |
| `cat encoder.py` | コード系 | `cat encode.py` (`r` が消える。F10 でも戻らない) | 打ったまま | 打ったまま |
| `encoder.pywonaosu` | 一般 | `encode.pyをなおす` | = | `encoder.pyをなおす` |
| `memo.txtwoyonde` (前の行が日本語でないとき) | コード系 | `めも。txtwoよんで` | `memo.txtをよんで` | `memo.txtをよんで` |
| `image.png` | 一般 | `いまげ。png` | = | 打ったまま |
| `memo.txtwohiraku` | 一般 | `めも。txtwoひらく` | = | `memo.txtをひらく` |
| `memo.txttonote.txt` | 一般 | `めも。txっとのて。txt` | = | `memo.txtとnote.txt` |
| `memo.pdfwookuru` (損 1) | 一般 | `めも。pdfをおくる` | = | `memo.pdfをおくる` |
| `kotaehab.pdfwomite` (損 1) | 一般 | `こたえはb。pdfをみて` | = | `こたえはb.pdfをみて` |
| `API sushi.log wo` (損 2) | コード系 | `API すし。log を` | `API sushi.log を` | `API sushi.log を` |
| `desu.pdfwookuru`・`dekita.csvniidou`・`okurimasu.mdhaato` | どちらも | `です。pdfをおくる`・`できた。csvにいどう`・`おくります。mdはあと` | = | = |
| `sushi.pdfwookuru`・`u-n.pdfgahirakanai` | どちらも | `すし。pdfをおくる`・`うーん。pdfがひらかない` | = | = |
| `shiryouhamemo.txtdesu` | どちらも | `しりょうはめも。txtです` | = | = |
| `cat kekka.csv` | コード系 | `cat けっか。csv` | = | = |

## 数えた結果
「案 A」「案 B」は、承認の前に、使い捨ての作業場所に作った試作で測った。どれも Core のテスト用キーボードで、漢字にはならない。実装した製品のコードでも、実装の査読で直した後に全部取り直した。最初の表の 78 が 79 になったほかは、この節の 2 つの表のとおり (「英単語か略語に日本語をつないだ」と「日本語の名前のファイル」の行は、そのとき広げた・足した)。

得 (数字は崩れる数。新しく崩れる名前は、どの行でも 0):

| 何を打ったか | 今 | 案 A | 案 B |
|---|---|---|---|
| よくあるファイル名 69 個 (要件 136 の調べで作った。13 個は 1 文字の名前) を `cat ` の後ろに | 22 | 3 | 3 |
| 同じ 69 個を、コード系アプリの行の頭に | 30 | 4 | 4 |
| 同じ 69 個を、一般アプリの行の頭に | 30 | 30 | 4 |
| 仕事でよく送る英語の名前 60 個 (この調べで作った) を、一般アプリの行の頭に | 14 | 14 | 1 |
| 同じ 60 個を、一般アプリの「この」のすぐ後ろに | 18 | 18 | 13 |
| ローマ字の日本語の名前 15 個 (`shiryou.pdf` など) を、一般アプリの行の頭に | 15 | 15 | 15 |

- 実在のファイル名 1,683 個 (macOS と開発ツールに入っている、小文字の名前) の結果は、最初の表のとおり。
- 一覧に無い綴り (`msg.txt`・`installer.py`) は、語の頭では今のまま。コマンドの後ろでは打ったまま残る。そこでも残らない 78 個は、最後までローマ字で読める `datetime.py` や、日本語 + 英単語とも読める `coroutines.py` (こroutines)・`onepage-letter.pdf` (おねぱげーletter) など。
- コマンドの後ろの、ローマ字の日本語 + `-` + 英単語の名前 2,700 個 (`shiryou-final.pdf`・`test-kekka.md` など) のうち、打ったまま残るのは 2 → 2,696 個。
- 今も正しい名前で、新しく崩れるものは 0。この Mac の開発ツールにある、`.` が 2 つ以上の名前 10,324 個 (`webpack.common.js`・`common.py.jinja` など) を、コマンドの後ろと行の頭で打って比べた。拡張子と同じ綴りで始まる英単語 (`test.component`・`main.community`) の 10,400 通りでも 0。
- このリポジトリの文書にあるコマンド 428 行のうち、行ごと打ったままになるのは 289 → 305 行。悪くなった行は 0。
- 打ったのと 1 字違う名前 (今の `datas.csv` → `data.csv`) は、どちらの案でも新しく増えない (macOS の語 8,000 と、一覧の語に r・s などを付けた 12,660 で 0)。
- 拡張子 98 種 × 後ろ 16 種 (助詞・です・だけ など) の 1,568 通りのうち、1,477 で `memo.〜` が、今も正しい `test.〜` と同じ形になる。残り 91 は今のまま (`memo.jsha`・`memo.docxni` のように、拡張子の最後の字が後ろとくっつく形。K10)。

損と、守れたか (変わった数):

| 何を打ったか | 案 A (コード系) | 案 B (一般) |
|---|---|---|
| 依頼の 64 通り (です・した・ます など 8 種 × 拡張子と同じ綴りで始まる文 8 種) | 0 | 0 |
| 文の終わり 68 種 × 文頭 21 種と、その前に「きょうは」などを足した形 (計 4,692 通り) | 0 | 0 |
| 査読員が選んだ文の終わり 37 種 (うーん・でも・エラー・人の手・v2.0です など) × 文頭 10 種 | 10 (`めも。`) | 10 (`めも。`) |
| 辞書の日本語 28,254 語と長音の語 1,950 語を文の終わりに置き、行の頭に (名前から除く語を決めたのと同じ `readings.txt` なので、下の別の材料でも数えた) | 1 (`memo`) | 1 (`memo`) |
| 査読員の材料: 名字 106・チャットふうの文 105 行・議事録ふうの文 98 行・`readings.txt` に無い、ほかの辞書の読み 17,800 (ここで崩れた語を、除く語に足した後の数) | - | 0・0・1・8 |
| 決まりを作るのに使っていない、査読員の新しい材料: 下の名前 81・県名と地名 64・文 50 行 | - | 0・0・3 |
| 同じ 30,204 語を、「きょうは」の後ろと、「今日は」を確定した直後に | - | 0 |
| 辞書の語の後ろに も・の手・だよ を付けた 20,160 通り | - | 1 (`denote` 出の手) |
| 同じ 30,204 語を、英語の語 + 空白の後ろに、`〜.log ` と空白で区切って (損 2) | 165 | - |
| 英単語か略語に日本語をつないだ 17,866 通り (`commitshita`・`errorda`・`imabuildshita`・`prwodashita`・`testde-ta` = testデータ など。`readings.txt` に無い長音の語 375 も使った) を、同じ形で。今は正しい 13,123 通りのうち変わる数 | 27 (`no-took` = ノートok・`guro-test` = グローtest・`labda` = labだ など) | - |
| 日本語の名前のファイルを、コマンドの後ろに 31,500 通り (日本語の語 350 × 前後の型 30 を、語を替えて 3 回。`shiryouv2`・`gijirokudraft`・`testkekka`・`5gatsuno…` など)。今は正しい 14,757 通りのうち変わる数 | 76 (`memov2`・`sofa2` のように、英単語でもある語だけ) | - |
| 長音の語 390 に した・確認・が出た などを付けて、同じ形で | 0 | - |
| 文の終わり 68 種を、同じ形で `〜.pdf ` などと打つ 204 通り | 3 (`node` = ので) | - |
| 正解表と品質テストの打鍵 1,437 件 (そのまま・Space 終わり) | 0 | 0 |
| 打ち間違えた文 906 通り・長音の語 5,481 通り・辞書の語 2,958 通りを、英語の語 + 空白の後ろに、`〜.`・`〜.次の文` の形で (辞書の語は `〜-`・`〜_`・`〜/` の形でも)。今は正しく直るのに直らなくなる数 | 0 | - |
| 打ち間違えた辞書の語 6,000 通りを、行の頭に、`〜.`・`〜.次の文`・`〜.pdfをおくる`・`〜-`・`〜/` の 5 つの形で。今は正しく直るのに直らなくなる数 | 0 | 0 |

- 損 2 は、すし・アニメ・でも・ので のような、英単語でもある日本語 1 語だけのとき (`5fun` = 5分・`sushi1` = 寿司1・`an2` = 案2・`errormemo` = errorメモ も)。できた・確認した・だめ・commitした・errorだ と、日本語の名前のファイル (`5gatsunoreport.md` = 5月のreport.md・`kekka2.csv` = 結果2.csv) は守る。`cat demo.py`・`cat sushi.txt` が打ったままになるのと同じ決まりから来る。
- 上の 17,866 通りの残り (今も文字が崩れている形) には、名前に変わるものがある (`API cいがおちた。log` → `API cigaochita.log`)。
- 打ち間違えた日本語を、英語の語の後ろに空白で区切って打つと (`API 〜.log wo`)、正しく直る数が減る (文 173 → 162、長音の語 289 → 225)。打ち間違いを、名前の綴りと見るため。
- Core のテスト 1,760 件は、案 A・案 B とも全部通る。回帰ゲートは broken 0。境界例の一括比較 (light) は 35,892 入力で違い 0 (この入力には `.` が無いので、上の表がその代わり)。乱数の打鍵 3,000 本で例外 0。1 打鍵の重さは、`.` を含む 200 打鍵ほどの長い文で 0.1 ミリ秒ほど増える (コード系も一般も)。

### 本物のスペルチェッカーと変換エンジンでの確認 (承認の後に足した)
ここまでの数は、同梱の英単語の一覧だけで測ったもの。実機では macOS のスペルチェッカーも使うので、`installer.py`・`cat encoder.py`・`app.js` などは今も正しい。その答えを Core につないで、同じ材料を測り直した (入力欄は通していない)。

| 何を打ったか | 今 | 直した後 |
|---|---|---|
| コード系アプリの `cat ` の後ろ: 実在のファイル名 1,683 個のうち崩れる数 | 420 | 75 |
| 一般アプリの行の頭: 同じ 1,683 個のうち崩れる数 | 400 | 341 |
| よくあるファイル名 69 個を `cat ` の後ろに / 一般アプリの行の頭に | 18 / 26 | 3 / 4 |
| 仕事でよく送る英語の名前 60 個を、一般アプリの行の頭に | 12 | 1 |
| 辞書の日本語 4,500 語を文の終わりに (行の頭・コード系・「きょうは」の後ろ) | - | 変わった数 0・0・0 |
| 英単語・略語 + 日本語 2,348 通りを、英語の語の後ろに (今は正しい 1,838) | - | 変わった数 0 |

- この条件で、新しく崩れる名前は 0。1 つだけ、この条件でしか見えない崩れ方があり、直した: スペルチェッカーは `mtg` を英単語と答えるので、`API mtgshita.log wo` (mtgした。log を) が名前になっていた。
- 製品の経路 (`mac/build.sh --no-install` で作った版の写し。本体 + azooKey + スペルチェッカー、Zenzai OFF、入力欄は通さない) でも、94 行を直す前後で打ち比べた。`memo.txtを開く`・`このimage.pngを見る`・`cat a.txt >> b.txt` は直り、`寿司。pdfを送る`・`先生。pdfを送ります`・`子供の手。jpgで送ります`・`cat 資料v2.pdf`・`API 確認した。log をみて` は今までどおり。

## 今の動き (既に分かっていること)
- 原因: `CompositionDetector.FindSpans` は、`.` の前の名前だけを見て英語か日本語かを決め、その後で `.` の幅を決める。`memo`・`b` は日本語の区間になるので、`.` は `。` になる。`.` の後ろを見る決まり (`DotSuffixEnd` と、要件 050 の `NameAfterDot`) は、前が英語の区間のときだけ働く。`test.txt` が崩れないのはこのため。
- `encoder.py` → `encode.py` は別の仕組み。`.` を打った時点の「打ち間違いの直し」(`CompositionText.Append` から呼ぶ `FixTypos`) が、読めない `r` を消す。実在の 1,683 個のうち 33 個 (同梱の英単語の一覧での数。実機では減る見込み。未確認)。`-`・`_`・`/` を打った時点でも同じ (`cat encoder_main.py` → `cat encode_main.py`)。
- 並んでいた作業: 要件 135 (PR #144) と 136 (PR #143) は、実装の途中で main に入ったので取り込んだ。重なりは `CompositionText.cs` の 1 行。136 で直らない形とされた `cat memo.txt 2>&1`・`make 2>run.log` も打ったままになる。`make 2>b.txt` は、136 が 1 文字の語を除いているので、名前のときは通すようにした。133 はまだ文書だけ。
- 本家 (yksr-melt/Meltype) の扱い: 未確認。コードは読んでいない・写さない。

## minimum の要件 (これだけは満たす)
名前と見る綴りのほうを狭くし、迷う形は今のまま残す。

1. **語の頭** (行の頭、空白・開きの括弧の後ろ、英語の後ろの `,` と `/`。コード系アプリでは `>` `<` `|` `=` `:` の後ろも。同じ行の「。」の後ろは入らない) で、名前が次のどれかなら `名前.拡張子` を打ったまま残し、後ろの助詞からは日本語にする。
   - 子音 1 文字 (`b`)。かなになる 1 文字 (a・i・u・e・o・n) は、`a.txt` だけで区切れるときか、`a.txtとb.txt` のときだけ (「あ。pdfを…」を守る)
   - 同梱の一覧の英単語。ただし、日本語の語にもなる綴りは除く: よく使う日本語の読み (`readings.txt`) と同じ語 (すし・でも・先生・印)、一覧の「日本語由来」の段落の語 (鈴木・東京・ラーメン)、目で見て選んだ 41 語 (下の 4)。`memo.txt` だけは例外で名前と見る
   - 同梱の一覧に無いが、よく使う名前 (かなにすると意味を成さない語だけ): hoge・fuga・piyo・foo・app・apps・util・utils・func・funcs・impl・misc・calc・sync・libs・conf・cfg・consts・schemas・spec・specs・eval・img・imgs・icon・nav・navbar・sidebar・footer・signup・cron・doc・intro・demos・backup・changelog・metadata・wsgi・asgi・stdio。読み切れない綴りを広く名前と見ないのは、案b。(`anb`) やチャットの略語 (thx・wkwk) が崩れるから。後から語を足すときの決まりは 2 つ: かなにすると意味を成さない、足しても上の損の数が増えない
   - 上のものを数字・`-`・`_` でつないだ形 (`image2`・`my-note`)。`-` を長音と読むと最後まで読めるもの (うーん・レポート) と、`era-` (エラー) の付くものは除く
2. **コード系アプリの、英語の語 (コマンド) と空白のすぐ後ろ** (前の行の英語は数えない) で、空白か記号までが `名前.拡張子` だけなら、1 に加えて次も残す: 日本語の語にもなる英単語 (`demo`・`site`・`more`)、かなに読み切れない綴り (`encoder`・`msg`)、`-` や `_` でつないだローマ字 (`particle-atsu`)、数字の前の `-` (`memo-1`)。
   - 除く綴りは 3 つ (今のまま残す)
     - です・ます・ました・ません・ください などで終わるもの
     - 今の区切りで、英単語 (か、母音の無い 2 文字以上の略語。数字が付いてもよい。`tab`・`doc` のような 3 文字の語は、後ろが 2 文字以上の日本語か、前がよく使う 3 文字以上の語のときだけ) と日本語にきれいに分かれるもの: `commitshita`・`imabuildshita`・`prwodashita`・`5gatsunoreport`・`testde-ta` (testデータ)・`yu-za-list` (ユーザーlist)。日本語の側も英単語なら名前とみる (`basestring`・`errormemo`)
       - 日本語の語に版 (英字 1 文字・rev・ver と数字) が付いたものも同じ: `shiryouv2` (資料v2)・`gijirokur10`・`kekkarev2`・`shiryouver2`。英単語 + 版 (`memov2`) は名前とみる
       - このとき `-` は、かなの間か綴りの最後にあれば長音とみる。英単語のすぐ前にあれば、その前の綴りで決める: それだけで 1 つの語 (英単語か、よく使う日本語) なら名前の `-` (`man-config`・`shiryou-final`)、そうでなければ長音 (`tsuitta-test` = ツイッターtest)。`-` まで入れてよく使う語になるものは長音 (`era-script` = エラーscript)。英単語のすぐ後ろの `-` は名前の `-` (`test-kekka`)
     - `-` を長音と読むと最後まで読めるもの: `sa-ba-kakunin`・`no-do`。どの部分も英単語で、4 文字以上の語があれば名前とみる (`japanese-mode`)
   - 引用符の中は、閉じの引用符が来てから
   - ここでは、`.` `-` `_` `/` を打った時点の打ち間違いの直しを、確定まで待つ (名前の文字が変わるのを防ぐ)。直すと日本語になるもの (です・ます などで終わる文、よく使う 4 文字以上の語、`-` を長音と読むと よく使う語の頭になるもの) は、今までどおりその時点で直す
3. **日本語のすぐ後ろ** (確定した日本語のすぐ後ろか、同じ入力の中では助詞 の・は・を・に・で・が・と・も・へ のすぐ後ろ): `image`・`data`・`main`・`todo`・`info` の 5 語と、子音 1 文字 (`w` を除く) だけ。`atarashiiimage.png` (あたらしい + image) は今のまま。memo・note を入れない理由は、まとめも (`matomemo`)・子供の手 (`kodomonote`) と綴りが同じだから。英単語すべてに広げた試作では、28,254 語のうち 385 語が崩れた。
4. **除く語** (名前がその 1 語だけのとき)
   - 1 と 2 の両方で: no・to・ha・he・so・ya・yo・de・are・sore・dare・ore・dame・made・kana・nano・motto・douse・hobo・tame・wake・kawaii・akita・atone・butte・kite・mate・matte・mien・mite・suite・tome・tore・wakatte
   - 1 だけで (コマンドの後ろの `cat more.txt` は残す): akin・aside・bake・bandana・banjo・bare・fume・guru・hahaha・hehe・hide・hike・hinge・hose・mace・mango・maria・marina・maze・more・muse・noose・nose・nuke・omen・poncho・saga・sage・sari・shake・shame・shine・shire・sine・sire・taken・tendon・tire・toe・tone・yoke
5. **拡張子**: 小文字で打った、今の一覧 (`SplitStems`) の名前と、それに子音 1〜2 字か笑いの w が付いたもの (`jsonl`・`xlsm`・`mdx`・`pdfwww`) だけ。`.` の後ろがまるごと英単語 (`component`・`common`) なら、その頭の拡張子 (`.com`) では切らない。`.com` などのドメインも入る。日本語として読める `memo.go` (ご) と、一覧に無い `heic`・`key`・`pages`・`webm` は今のまま。`.` の後ろが日本語として最後まで読めるとき (`memo.tsuika`) と、っ で続けて読めるとき (`memo.nettode`) は今のまま。
6. 2 つ目の `.` へつなぐのは、手前が数字・拡張子・min・test・spec・tar・config・module・local のときだけ (`memo.test.ts`)。「v2.0にしました。logを…」と、間に別の語が入る `memo.v2.txt`・`memo.old.txt` はつながない。
7. 打ち間違いの直しで、名前を 1 字違いの別の名前にしない。直すと、ローマ字でも読める英単語か 1 の名前になるもの (`imager.py` → `image.py`・`encoder.py` → `encode.py`) は、`.` `-` `_` `/` の手前では直さない。日本語の打ち間違いは今までどおり直す。
8. 打っている途中は、拡張子まで打った所で `めも。tx` から `memo.txt` に変わり、続きを打っても戻らない。例外は、かなになる 1 文字 (`a.txtwo` で あ。txtwo に戻る)。拡張子が 1 文字 (`.c`) のときは確定で変わる (K79 のコマンド名と同じ)。ほかは、名前の後ろが打ちかけでも (`app.jsonl`・`memo.txtw`)、見えていたとおりに確定する。
9. **覚えた語を優先する**: 英字と覚えた語は名前とみる。かなと覚えた語 (英字になった語を、F6 でかなに直して確定すると覚える。辞書アプリの「学習した語」でも変えられる) は名前と見ない。
10. **今も打ったまま残る名前には手を出さない** (`webpack.common.js`・`common.py.jinja`)。例外は、名前の後ろに助詞と、日本語か次の名前が続くとき (`test.pyをじっこうして。…`・`a.txtとb.txt`) だけ。

案 A は 1〜10 をコード系アプリだけに、案 B は 1 と 3〜10 を一般アプリにも効かせる。名前らしい綴りかは、同梱の一覧と覚えた語で決める (実機のスペルチェッカーには聞かない。2 の「今の区切り」は今の判定そのものなので使い、そこで英語になった母音の無い略語 `mtg` だけは聞く)。「手動」・かな入力・カスタムローマ字表で `.` に別のかなを割り当てた人には、何も変えない。1 つだけ例外があり、「手動」の人が Tab を押したとき (今も標準の判定で英字にする) は、提案と結果が `memo.txt` になる。

## 受け入れる変化
- 損 1・損 2・打ち間違いの直し (上の「数えた結果」)。避け方は、Enter や Space の前に F6 (`めも。pdfをおくる` に戻る)。覚えないので、毎回押す。
- 英単語でもある日本語のうち、除く語の一覧に無いものも名前になる: アロマ (`aroma.pdfをおくる`)・ミニオン・褒め (`home`)・社で (`shade`)・ソファー + 英単語 (`sofa-photo.jpg`) など。見つかったら一覧に足す。
- コマンドの後ろで、伸ばした言い方のすぐ後ろに英単語を続ける形も名前になる (`API yabai-errorda.log wo` = やばいーerrorだ)。`shiryou-final.pdf` と綴りで見分けられない。間に読点か空白を打てば変わらない。
- memo の打ち間違いは `memo.txt` になる (`memop.txt`。今は「めも。txt」)。
- 英字だけの入力になるので、前後の記号も半角になる (`"memo.txt"`・`memo.txt!`)。後ろの Space は、変換ではなく空白つきの確定になる。どちらも `test.txt` と同じ。
- 今も正しい名前の後ろの区切りも変わる。`test.pywojikkoushite.logwomisete` は、`test.pywojikkoushite.logをみせて` から `test.pyをじっこうして。logをみせて` になる (良くなる)。
- `めも。ついか`・`めも。ねっと` などを打つ途中で、1 打鍵だけ `memo.ts`・`memo.net` と見える。
- 「あ。pdf」の後で空白を打つと `a.pdf ` になる (続けて `a.pdfwo` と打てば、あ。pdfを のまま)。
- 一覧に無い綴りの名前で、崩れ方が変わるものがある: `imager.py` は `いまげ。py` から `いまげr。py` に、`datas.csv` は `data.csv` から `datas。csv` になる。打った文字が残るので、F10 で `imager.py`・`datas.csv` に戻せる (今は `r`・`s` が消えていて戻らない)。

## 非目標 (今回はやらない)
- 最初の「直らないもの」の 2 つと、日本語のすぐ後ろの 5 語以外の名前 (`kyounotest.txt` → `きょうnotest。txt`)。ターミナルの行の頭の限界は、K79 と同じ理由。
- 大文字の拡張子 (`image.PNG`)。文では PDF を大文字で打つことが多いので、文の続きとみる。
- 語の頭の `memo2.txt`・`sushi1.jpg` (今は `めも2.txt`。`.` は半角で、変換すれば `メモ2.txt`・`寿司1.jpg` になる) と、数字で始まる名前 (`5万。pdfを` と見分けられない)。コマンドの後ろでは直る。
- 打ち間違いの直しで名前の文字が変わる件のうち、直した結果が 7 に当たらないもの (語の頭の `fix_execfile.py` → `fix_execafile.py`) と、日本語のすぐ後ろのもの (`konoencoder.py`)。コマンドの後ろでは直る。
- `@` の後ろの助詞 (`@memo.txtwoyonde` は今も全部英字)、`memo.txtmade` で終わる形。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/filename-137-code.tsv` (`# app: code`)。直す行は実装前に外れ、守る行は実装前も当たる → 23/37 から 37/37
  ```
  cat b.txt	cat b.txt	full	要件 137 (直す)
  cat a.txt >> b.txt	cat a.txt >> b.txt	full	要件 137 (直す)
  mv memo.txt note.txt	mv memo.txt note.txt	full	要件 137 (直す: 間の空白も残る)
  cat docs/note.md	cat docs/note.md	full	要件 137 (直す: パス)
  cat memo.txt|wc	cat memo.txt|wc	full	要件 137 (直す: 後ろが記号)
  cat encoder.py	cat encoder.py	full	要件 137 (直す: 名前の文字が消えない)
  cat encoder_main.py	cat encoder_main.py	full	要件 137 (直す: 名前の文字が消えない)
  cat demo.py	cat demo.py	full	要件 137 (直す: 日本語の読みと同じ英単語)
  cat man-config.html	cat man-config.html	full	要件 137 (直す: 名前の -)
  cat app.jsonl	cat app.jsonl	full	要件 137 (直す: 一覧の拡張子 + 子音)
  make 2>b.txt	make 2>b.txt	full	要件 137 (直す: 要件 136 との組み合わせ)
  cat shiryou-final.pdf	cat shiryou-final.pdf	full	要件 137 (直す: 日本語の語 + - + 英単語)
  memo.txtwoyonde	memo.txtをよんで	full	要件 137 (直す: 行の頭)
  API sushi.log wo	API sushi.log を	full	要件 137 (受け入れる変化。損 2)
  API dekita.log wo	API できた。log を	full	要件 137 (守る)
  API desu.pdf wo	API です。pdf を	full	要件 137 (守る)
  API konoreport.md wo mite	API このreport.md をみて	full	要件 137 (守る)
  cat 5gatsunoreport.md	cat 5がつのreport.md	full	要件 137 (守る: 日本語の名前のファイル)
  cat yu-za-list.csv	cat ゆーざーlist.csv	full	要件 137 (守る: 日本語の名前のファイル)
  cat shiryouv2.pdf	cat しりょうv2.pdf	full	要件 137 (守る: 日本語の名前のファイル)
  cat tabkakunin.txt	cat tabかくにん。txt	full	要件 137 (守る: 3 文字の英単語 + 日本語)
  cat webpack.common.js	cat webpack.common.js	full	要件 137 (守る: 今も正しい名前)
  this.component	this.component	full	要件 137 (守る: 今も正しい名前)
  cat common.py.jinja	cat common.py.jinja	full	要件 137 (守る: 今も正しい名前)
  API testde-ta.csv wo mite	API testでーた。csv をみて	full	要件 137 (守る: 英単語 + 長音の語)
  API testhandora-.log wo mite	API testはんどらー。log をみて	full	要件 137 (守る: 辞書に無い長音の語)
  API jikna_eigyou	API jikan_eigyou	full	要件 137 (守る: 打ち間違いの直しで ん が消えない)
  git commitshita.log wo mite	git commitした。log をみて	full	要件 137 (守る: 英単語 + 日本語)
  API errorda.log wo mite	API errorだ。log をみて	full	要件 137 (守る: 英単語 + 日本語)
  API imabuildshita.log wo mite	API いまbuildした。log をみて	full	要件 137 (守る: 日本語 + 英単語 + 日本語)
  API prwodashita.md wo mite	API prをだした。md をみて	full	要件 137 (守る: 略語 + 日本語)
  API ma-jishita.log wo mite	API まーじした。log をみて	full	要件 137 (守る: 長音)
  API ugokimsaen.	API うごきません。	full	要件 137 (守る: 打ち間違いの直し)
  cat onegaishimsu.	cat おねがいします。	full	要件 137 (守る: 打ち間違いの直し)
  era-.logwomite	えらー。logをみて	full	要件 137 (守る: 長音)
  desu.pdfwookuru	です。pdfをおくる	full	要件 137 (守る)
  cat kekka.csv	cat けっか。csv	full	要件 137 (守る: ローマ字の日本語の名前は今のまま)
  ```
- [x] 正解表: `eval/cases/filename-137.tsv` (一般アプリ) → 24/39 から 39/39
  ```
  memo.txt	memo.txt	full	要件 137 (直す)
  memo.txtwohiraku	memo.txtをひらく	full	要件 137 (直す)
  image.png	image.png	full	要件 137 (直す)
  b.txt	b.txt	full	要件 137 (直す: 1 文字)
  app.jswonaosu	app.jsをなおす	full	要件 137 (直す: かなに読み切れない綴り)
  my-note.md	my-note.md	full	要件 137 (直す)
  encoder.pywonaosu	encoder.pyをなおす	full	要件 137 (直す: 名前の文字が消えない)
  memo.test.ts	memo.test.ts	full	要件 137 (直す: . が 2 つ)
  [memo.txt]wohiraku	「memo.txt」をひらく	full	要件 137 (直す: 括弧の中)
  note.com	note.com	full	要件 137 (直す: ドメイン)
  memo.txttonote.txt	memo.txtとnote.txt	full	要件 137 (直す: 2 つの名前)
  konoimage.pngwomiru	このimage.pngをみる	full	要件 137 (直す: 日本語のすぐ後ろ)
  kyounob.txtwoyomu	きょうのb.txtをよむ	full	要件 137 (直す: 日本語のすぐ後ろの 1 文字)
  memo.pdfwookuru	memo.pdfをおくる	full	要件 137 (受け入れる変化。損 1)
  kotaehab.pdfwomite	こたえはb.pdfをみて	full	要件 137 (受け入れる変化。損 1)
  desu.pdfwookuru	です。pdfをおくる	full	要件 137 (守る)
  dekita.csvniidou	できた。csvにいどう	full	要件 137 (守る)
  okurimasu.mdhaato	おくります。mdはあと	full	要件 137 (守る)
  sushi.pdfwookuru	すし。pdfをおくる	full	要件 137 (守る: 英語とも読める語)
  demo.pdfgahirakanai	でも。pdfがひらかない	full	要件 137 (守る: 英語とも読める語)
  suzuki.pdfwosakusei	すずき。pdfをさくせい	full	要件 137 (守る: 日本語由来の語)
  more.csvwonaosu	もれ。csvをなおす	full	要件 137 (守る: 辞書に無い日本語)
  thx.pdfmimashita	thx。pdfみました	full	要件 137 (守る: チャットの略語)
  kyouha,sushi.csvnikaite	きょうは、すし。csvにかいて	full	要件 137 (守る: 読点の後ろ)
  matomemo.pdfdeokurimasu	まとめも。pdfでおくります	full	要件 137 (守る: まとめ + も)
  kodomonote.jpgdeokurimasu	こどものて。jpgでおくります	full	要件 137 (守る: 子供 + の手)
  matomete.pdfnisuru	まとめて。pdfにする	full	要件 137 (守る)
  korewomite.pdfnohou	これをみて。pdfのほう	full	要件 137 (守る)
  a.pdfwookurimasu	あ。pdfをおくります	full	要件 137 (守る: 1 文字の返事)
  u-n.pdfgahirakanai	うーん。pdfがひらかない	full	要件 137 (守る: 長音)
  kakunin.pdfwookuru	かくにん。pdfをおくる	full	要件 137 (守る: ん)
  5man.pdfwookuru	5まん。pdfをおくる	full	要件 137 (守る: 数字で始まる)
  v2.0nishimashita.logwomitekudasai	v2.0にしました。logをみてください	full	要件 137 (守る: 2 つ目の .)
  memo.PDFwookuru	めも。PDFをおくる	full	要件 137 (守る: 大文字)
  memo.nettodemita	めも。ねっとでみた	full	要件 137 (守る: 後ろが日本語)
  memo..pdfwookuru	めも。。pdfをおくる	full	要件 137 (守る: . が 2 つ続く)
  memo.tsuika	めも。ついか	full	要件 137 (守る: 後ろが日本語)
  https://github.com/foo	https://github.com/foo	full	要件 137 (守る: URL のパス)
  shiryouhamemo.txtdesu	しりょうはめも。txtです	full	要件 137 (守る: 日本語のすぐ後ろの memo は今のまま)
  ```
- [x] テスト: `src/Meltype.Core.Tests/FileNames137Tests.cs` (直すテストは実装前に赤) → 18 件。実装前のコードでは 13 件が赤、守る 5 件は緑
  - よくあるファイル名 69 個のうち、`cat ` の後ろで 66 個、行の頭で 65 個が打ったまま確定する
  - 文の終わり (上の 68 種と 37 種) × 文頭と、辞書の日本語 (`readings.txt`。長音の語も) を文の終わりに置いた形が、今と同じ
  - 打っている途中の見え方が、拡張子まで打った後にかなへ戻らない。BackSpace・F6・F10・Space
  - 打ち間違いの直しで、名前が 1 字違いの別の名前にならない (`imager.py`)。日本語の打ち間違いは今までどおり直る
  - 設定「Tab で変換」が ON のとき、名前の後ろの日本語の変換が今までどおり始まる。名前の後ろが打ちかけでも、見えていたとおりに確定する
  - 今も打ったまま残る名前 (`webpack.common.js`・`common.py.jinja`) が変わらない
  - かなと覚えた語は名前と見ない。実機のスペルチェッカーだけが知っている略語 (`mtg`) の後ろでも、日本語の文を変えない
  - 「手動」・かな入力・カスタムローマ字表・日本語を確定した直後・前の行の英語・打ち間違いの直し・コード系と一般の違い
  - 名前・拡張子・助詞・記号を混ぜた乱数の打鍵 3,000 本で、例外が出ずに確定する
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、`tools/boundary-sweep.sh` light で違い 0 → broken 0 / fixed 29 (1465 → 1494/1595)、1799/1799、35,892 入力で違い 0 (比べる相手は、135・136 が入った main `a477382c`)
- [ ] 査読員が、日本語の文の境界例を自分で作って base と比べる
- [x] 文書: `docs/KNOWN_LIMITS.md` に、直した範囲と残る形を 1 行 (K119)。README に 1 文足すかは、PR で聞く

案 C のときの完成条件は、`docs/KNOWN_LIMITS.md` の 1 行 (症状・避け方・理由) だけ。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
ターミナルは、先に英数入力で `cd /tmp` を実行し、日本語入力 (かなキー) にしてから打つ。最初の Enter で確定し、次の Enter で実行する。
- [ ] ターミナル: `touch b.txt memo.txt` → 打ったまま実行される (間の空白も残る)
- [ ] ターミナル: `ls b.txt memo.txt` → 2 つとも見える (`b。txt` ができていない。後で 2 つを消す)
- [ ] ターミナル: `cat docs/note.md` → 打ったまま実行される (ファイルが無いというエラーでよい)
- [ ] ターミナル (実行しない。確定したら Ctrl+C): `cat shiryouv2.pdf` → `cat 資料v2.pdf` (今までどおり)
- [ ] ターミナルの Claude Code の入力欄 (送信しない): `dekimashita.pdfwomitekudasai` → `できました。pdfを見てください` (`。` のまま)
- [ ] VS Code (日本語入力にしてから): `run.py` → 打ったまま
- [ ] テキストエディット (案 B): `memo.txtwohiraku` + Space → `memo.txtを開く`。打っている途中で名前がかなに戻らない
- [ ] テキストエディット (案 B): `kono` を変換して確定し、続けて `image.pngwomiru` → `このimage.pngを見る` か `このimage.pngをみる`
- [ ] テキストエディット: `desu.pdfwookuru` → `です。pdfを送る`、`u-n.pdfgahirakanai` → `うーん。pdfが開かない` (今までどおり)
- [ ] Safari のフォーム (案 B): `b.txt` → 打ったまま

## 測れていないこと
- 実機の入力欄での表示と確定。ライブ変換で、名前が漢字やカタカナ (`メモ。tx`) から英字に変わる見え方。
- 利用者がファイル名を日本語入力のままどのくらい打つか。上の数は名前の一覧で測ったもので、打つ頻度ではない。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 守る行が 1 つでも変わる。案 A を選んだとき、一般アプリの出力が 1 つでも変わる。
- 受け入れる変化に無い形の損が、日本語の文で見つかる。
- `mac/` (Swift) を変えないと成り立たない。

## 記録 (ループが書く)
- 2026-12-25 調べと試作 (使い捨ての作業場所。製品のコードは変えていない)。上位のモデル。
- 2026-12-25 査読 1 周目 (別のエージェント): 止める 6・直す 11・任意 6。最初の試作は、英単語を広く名前と見て、除く語を足していく形だったので、まとめも。・うーん。・v2.0にしました。・API うごきません。 などが崩れた。名前と見る綴りのほうを狭くして作り直し、数字を全部取り直した。代わりに、日本語のすぐ後ろの memo と `cat kekka.csv` は直らなくなった。
- 2026-12-25 査読 2 周目 (同じ査読員): 1 周目の 6 件は解消。止める 3・直す 4・任意 3。`git commitshita.log` のような英単語 + 日本語、辞書に無い日本語 (鈴木・漏れ・天丼)、チャットの略語 (thx。これは自分で見つけた) が崩れたので、規則をさらに狭めた。英字 1 文字の答え (「b。」) は、規則を変えず損 1 に書いた。
- 2026-12-25 査読 3 周目 (同じ査読員): 2 周目の 3 件は解消。止める 1・直す 2・任意 2。コマンドの後ろの `errorda.log`・`imabuildshita.log`・`no-do.log` が名前になっていたので、語尾を並べるのをやめ、今の区切りが英単語と日本語にきれいに分かれる綴りを守る形に変えた。あわせて自分で見つけた 4 つも直した: 略語 + 日本語 (`prwodashita`)、数字 + 日本語 + 英単語 (`5gatsunoreport.md`)、`-` や `_` を打った時点で名前の 1 文字が変わる形 (`sendable-types.md` → `sendanle-types.md`)、打ち間違いの直しで別の名前になる形 (`imager.py` → `image.py`)。
- 2026-12-25 査読 4 周目 (同じ査読員): 3 周目の止める 1 は解消。止める 2・直す 3・任意 1。英単語 + 長音の語 (`testde-ta` = testデータ) が名前になる形と、打ち間違いの直しを待つ間に「ん」が消える形 (`jikna_eigyou`) を直した。
- 2026-12-25 査読 5 周目 (同じ査読員): 4 周目の 6 件は解消。止める 0・直す 1・任意 0。`readings.txt` に無い長音の語 (ハンドラー・ルーター) を英単語とつなぐと名前になっていた。文の説明を足すだけでよいという指摘だったが、`-` の見分けを辞書に頼らない形に変えて直した。
- 2026-12-25 査読 6 周目 (同じ査読員): 止める 0・直す 0・任意 3。3 つとも反映した。うち、コマンドの後ろの `shiryou-final.pdf` は、例に足す代わりに直した (`-` の前がよく使う日本語の語なら名前とみる)。
- 2026-12-25 査読 7 周目 (同じ査読員): 止める 0・直す 1・任意 0。直す 1 は「受け入れる変化」に 1 行足すことで、足した後の査読は要らないとのこと。足した (やばいーerrorだ の行)。
- 2026-12-25 21:41 リョウさんの承認 (案 B) を受けて実装を始めた。main は `4cf66b92`。
- 2026-12-25 21:47 実装。先に正解表とテストを足して赤を確かめ (直す 27 行と 8 件)、案 B の試作を製品に移した。試作から変えたのは 2 つ: 測るための仮の切り替えを消した、「手動」の Tab の提案にもコード系アプリかどうかを渡した (`encoder.py` の提案が `encode r .py` になっていた)。
- 2026-12-25 22:23 実装の査読 1 周目 (要件書を見た人とは別の 2 人。うち 1 人は別の系統のモデル): 止める 2・直す 9・任意 7。直した主なもの:
  - 設定「Tab で変換」が ON のとき、名前の後ろの日本語が Tab で変換できなくなっていた (`test.txtwohiraku` も)。名前の区間に「保護区間」の印を使い回していたため。印を分けた。
  - `app.jsonl`・`menu.xlsm` が、画面では正しく見えるのに確定で崩れた。打っている間と打ち終わりの決まりをそろえた。
  - `cat shiryouv2.pdf` (資料v2.pdf) が英字のまま残った。版の付いた日本語の名前は今のままにした。
  - 「手動」とローマ字表で `.` を替えた人の `encoder.py` の直り方が変わっていた。何も変えない約束に戻した。「手動」の Tab の提案だけは標準の判定に合わせて変わる (承認のときの文に無かった例外なので、上に書き足した)。
  - `めも。。pdfを` が `memo..pdfを` になった。かなと覚えた語が無視されていた。どちらも直した。
  - 自分で見つけたもの: 実機のスペルチェッカーが `mtg` を英単語と答えるので、`mtgした。log` が名前になっていた。
- 2026-12-25 22:44 実装の査読 2 周目 (同じ 2 人): 1 周目の指摘は、ほぼ解消。止める 1・直す 6・任意 5。直した主なもの:
  - 今も正しい `cat webpack.common.js`・`this.component` が、途中の `.com` で切れていた。今も打ったまま残る名前には手を出さない決まり (10) を足した。`common.py.jinja` もこれで直った。
  - `cat tabkakunin.txt` (tab確認)・`cat shiryouver2.pdf` (資料ver2) が英字のまま残った。3 文字の英単語と ver も見分けるようにした (代わりに、一覧の名前が 1 つ戻って 78 → 79 個)。
  - 「かなと覚える」の説明、ローマ字表に `.` を「。」のまま書いた人、笑いの w (`memo.pdfwww`)、効き目を確かめていなかった条件のテスト。
