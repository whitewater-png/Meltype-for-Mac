---
title: ヘボン式の tsu が、前の「て」「から」などとつながって英単語になり崩れる (たべてあつい が たべteatすい、だからつくる が だkaratすくる になる)
status: approved   # draft | approved | done。approved にするのは人 (2026-12-27 リョウさん「案 B で承認」)
source: 要件 148 の計測で見つかった別件 (2026-12-27)
scope: core
---

# 153 「〜て + 熱い」「〜から + つ…」が英字まじりになる

## 背景 (誰が、何に困っているか)
- つ を `tsu` と打つ人 (ヘボン式) が、「食べて熱い」「だから作る」を続けて打つと英字まじりになる。`tu` と打つ人 (訓令式) では起きない。
- 今の挙動 (main f520a9e1 の Core を `--repro` で確認。**実機は未確認**):

| 打鍵 | 今の確定 | 正しい形 |
|---|---|---|
| `tabeteatsui` | たべteatすい | たべてあつい |
| `itteatsui` | いってatすい | いってあつい |
| `kaeteatsumaru` | かえteatすまる | かえてあつまる |
| `dakaratsukuru` | だkaratすくる | だからつくる |
| `kokokaratsuzuku` | ここkaratすずく | ここからつずく (`zu` は ず) |
| `tabemasuitsumo` | たべまsuitsumo | たべますいつも |
| `mitautsukushii` | みtautすくしい | みたうつくしい |
| `deshoutsumari` | でshoutすまり | でしょうつまり |
| `surebaitsumo` | すrebaitsumo | すればいつも |
| `sumimasentsumari` (ん を `n` 1 つ) | すみまsentすまり | すみませんつまり |
| `tabeteatui`・`dakaratukuru` (訓令式) | たべてあつい・だからつくる | 同じ (今も正しい) |

- 打っている途中の表示も同じ形で崩れる (`dakarats` で だkarats)。Enter でも直らない。

## 今の動き (既に分かっていること)
- 原因: `src/Meltype.Core/Composition/CompositionText.cs` の、英単語の最後の t と次の s を つ にまとめない決まり (`commitsuru` → commitする)。`EndsWithEnglishWordFromUnit(..., tsuFollows: true)` が、日本語の途中から始まる `teat`・`karat`・`suit`・`taut`・`shout` を英単語と見つけて、t と s を分ける。
- 日本語なら分けない例外 `ReadsAsJapaneseWithTsu` と `ReadsAsJapaneseAfterParticle` (要件 033・040) はある。ただし助詞の一覧 (も・は・が・を・に・で・と・の・へ・や) に て が無く、から・ます などの 2 音の言葉も見ていない。`totemoatsui`・`kyoumoatsui` が正しいのは、この例外のおかげ (`kyouhaatsui` は、haat が英単語ではないのでもともと当たる)。
- 本家 (meltype/Meltype) の扱い: 未確認 (要件 033 の調べでは、本家はこの決まりごと消している)。
- 似た件: `docs/KNOWN_LIMITS.md` の K86 (伸ばす音の後ろの `unit` など)。

## どの形で起きるか (総当たり)
自然な言い方の前半 92 通り (たべて・だから・たべます など) と、`dictionaries/readings.txt` で つ が 1 音目か 2 音目にある 597 語の全部の組 54,924 通り (ん は `nn` と打つ) のうち、**3,166 通り**が英字まじりになる。

| 前 | 後ろ | 崩れる数 | つながる英単語 |
|---|---|---|---|
| から | つ で始まる語 | 2,205 / 2,205 (全部) | karat |
| でしょう・ましょう | つ で始まる語 | 490 / 490 (全部) | shout |
| て | あつ (熱い・集める・扱う) | 143 / 143 (全部) | teat |
| て | ねつ (熱) | 77 / 77 (全部) | tenet |
| ます・です | いつ (いつも・五つ) | 84 / 84 (全部) | suit |
| た | うつ (美しい・移る) | 50 / 50 (全部) | taut |
| ば | いつ・あつ | 54 / 54 (全部) | bait・rebait・baat |
| から・たら・なら・ながら | ばつ | 26 / 26 (全部) | rabat |
| ね・な・また・より | あつ・うつ・おつ | 37 | neat・naut・taut・riot |

- 「きょうは・わたしが・これを・ここに・きみと・きょうも」など、要件 033 の助詞の後ろと、「まで・ので・けど・だけ・さむい・たべる」の後ろは 0 件。
- 「〜れば + いつ」は、すれば・なければ・できれば でも同じように崩れる。
- ん を `n` 1 つで打つと、「〜ません + つ…」も、つ で始まる 245 語の全部で崩れる (`se|n|t` を英単語 sent と見る。`nn` と打てば正しい)。
- 別に、辞書の全部の読み 20,181 語の後ろへ「つくる・あつい・いつも・うつくしい・ねつ」を続けると 100,905 通りのうち 3,006 通りが崩れる。多くは「あす + いつも → あsuitsumo」「いろ + うつくしい → いroutすくしい」のように、名詞のすぐ後ろへ助詞なしで続けた形。

## 直し方の案
どの案も、例外 (`ReadsAsJapaneseWithTsu` の側) を足すだけで、英単語の決まりそのものは変えない。英単語のすぐ前が かな のときだけ効くので、**語の頭の英単語 (`commitsuru`・`karatsuru`) は変わらない**。

- **案 A (狭い)**: て + 1 音 + つ と、から + つ だけを日本語として読む。
- **案 B (おすすめ)**: 案 A に、ます・です + いつ、た・な・ば + うつ・いつ・あつ、れば + いつ、から・なら・たら・より の途中から始まる形、でしょう・ましょう + つ、ません (`n` 1 つ) + つ を足す。
- **案 C (広い)**: 案 B に、「英単語の頭をまたぐ日本語の語 (3 音以上) があり、その後ろの つ… も読みの頭」のときを足す。この足した分では、`english.txt` の語 (reset・meet など) は除く。

| | 案 A | 案 B | 案 C |
|---|---|---|---|
| 自然な組 3,166 のうち直る | 2,425 | **3,151** | 3,153 |
| 全部の読み 3,006 のうち直る | 313 | 812 | 1,441 |
| 〜れば・〜ません などと、ん を `n` 1 つで打つ自然な組 900 のうち直る | 74 | **900** | 900 |
| ん を `n` 1 つで打つ全部の読み 927 のうち直る | 14 | 54 | 534 |
| 日本語で、変わったのに期待と違う形になったもの | 0 | 0 | 2 (さんでぃえごあつい → sandhiえごあつい など。前から崩れていた形) |
| 日本語の新しい崩れ | 0 | 0 | 0 |
| 英語の損 (27,027 通りのうち) | 155 | 438 | 647 |
| 損になる英単語 | karat・teat・tenet (と、て の後ろの nets) | 左 + bait・rebait・taut・rabat、で・ま の後ろの shout・suit、ま の後ろの sent、から・なら・たら の後ろの bats、ば の後ろの huts、macOS だけが英単語と答える baat・bahut・naut | 左 + caret・concat・cabinet・asset・emit・garret・uncut・rant など約 30 語 |
| Core のテスト (1902 件) | 全部通る | 全部通る | 全部通る |
| 正解表 48 個 | 変化 0 | 変化 0 | 変化 0 |

- 英語の材料: ローマ字としても読める t で終わる 3 文字以上の英単語 346 語と、sent・rent など 5 語 × 前 11 通り (語の頭・きょうは・これを・この・たべて・だから・あした・たべます・もう・あとで・いま) × 後ろ 7 通り (する・すれば・した・された・s・すみ・すぎる)。損は「今は英単語が残り、案では残らない」数。後ろが した・された のときは、打った例では変わらない。
- **`formatsuru`・`eventsuru`・`commitsuru`・`resetsuru` は、語の頭でも きょうは の後ろでも、3 案とも変わらない** (打って確認)。ローマ字として読めない t の英単語 2,646 語 (format・event・test など) × きょうは・だから × する・すみ = 10,584 通りでは、案 B の変化は 0、案 C は 12 (`kyouharantsuru` きょうはrantする → きょうはらんつる)。
- 大文字を含む綴り (`atodeShoutsuru` → あとでShoutする) は、どの案でも対象から外す。

### 損の形 (かなのすぐ後ろに、空白なしで英単語を続けたとき)
| 打鍵 | 今 | 案 A | 案 B |
|---|---|---|---|
| `kyouhakaratsuru` | きょうはkaratする | きょうはからつる | きょうはからつる |
| `kyouhakarats` | きょうはkarats | きょうはからts | きょうはからts |
| `kyouhateats` | きょうはteats | きょうはてあて | きょうはてあて |
| `kyouhatenets` | きょうはtenets | きょうはてねts | きょうはてねts |
| `tabetebaitsuru` | たべてbaitする | 今のまま | たべてばいつる |
| `kyouhabaits` | きょうはbaits | 今のまま | きょうはばits |
| `kyouharebaitsuru` | きょうはrebaitする | 今のまま | きょうはればいつる |
| `atodeshoutsuru` | あとでshoutする | 今のまま | あとでしょうつる |
| `atodeshouts` | あとでshouts | 今のまま | あとでしょうts |
| `imasuitsuru` | いまsuitする | 今のまま | いますいつる |
| `imasuits` | いまsuits | 今のまま | いますits |
| `dakarabats` | だからbats | 今のまま | だからばts |
| `taberebahuts` | たべればhuts | 今のまま | たべればふts |
| `imasentsuru` | いまsentする | 今のまま | いませんつる |

### 案 B をすすめる理由
- 案 A との差の 726 通りは、でしょう・ましょう + つ… (490)、ます・です + いつ (84)、ば + いつ・あつ (54)、た + うつ (50) と、残り 48 (ばつ・な・また・より)。普通の日本語が多い。ほかに「すみません + つまり」の形 (`n` 1 つ) も直る。
- 引き換えに、上の表の案 B の列の損が増える。よく使う英単語は shout・suit・sent で、で・ま のすぐ後ろ (sent は ま だけ) に空白なしで続けたときだけ崩れる。
- 案 C は、全部の読みでは 629 通り多く直るが、多くは名詞に助詞なしで続けた形。自然な組では 2 通りしか増えず、`concat`・`caret`・`asset`・`emit` のような開発で使う英単語を崩す。
- 損をいちばん小さくしたいなら案 A。

### 見送った案
- 案 C から `english.txt` の除外を外し、2 音の語でもまたげるようにした形: 全部の読みで 2,726 通り直るが、`reset`・`meet`・`robot`・`merit` まで崩し、使えない。
- 英単語の決まり (t と s を分ける) をやめる: `commitsuru` が崩れるので採らない。

## minimum の要件 (これだけは満たす。案 B のとき)
1. 上の「今の挙動」の表の 10 個 (訓令式の行を除く) が正しい形になる。
2. 語の頭の英単語と、かなの後ろの `commit`・`reset`・`edit`・`format`・`event` + する などは今のまま。
3. 大文字を含む綴り (`atodeShoutsuru`) は今のまま。
4. 新しい設定は作らない。

## 非目標 (今回はやらない)
- 語の頭で打った `karatsukuru`・`teatsui` (今のまま karatすくる・teatすい)。`karatsuru` (karatする) と打鍵では区別できない。「さむい」を確定してから `karatsukuru` と打ったときも同じ。
- 英字・数字のすぐ後ろの「から + つ…」(`AIkaratsukuru` → AIkaratすくる。今のまま)。
- 名詞のすぐ後ろへ助詞なしで続けた形 (あす + いつも など) と、`そうね + 熱い` (neat を守るため)。案 B で残る自然な組は 15 通り (ね + あつ 13・ながら + ばつ 2)。
- `tabemasentte` (たべませんって) は t + s ではないので別件。要件 148 で直った。
- `ここからつづく` を `tsuzuku` と打ったとき、つずく になること (`du` と打つ決まり。この件とは別)。

## 完成条件 (先に決める。機械で判定できる形。案 B のとき)
- [x] 正解表: `eval/cases/tsu-after-te-153.tsv` に次の行を足す。上の 14 行は実装前に外れ (`--repro` で確認済み)、実装後に当たる。下の 6 行は前後とも当たる (守り)
  ```
  tabeteatsui	たべてあつい	full	要件 153
  itteatsui	いってあつい	full	要件 153
  kaeteatsumaru	かえてあつまる	full	要件 153
  tabetenetsuru	たべてねつる	full	要件 153
  dakaratsukuru	だからつくる	full	要件 153
  sorekaratsukau	それからつかう	full	要件 153
  ashitakaratsukau	あしたからつかう	full	要件 153
  kokokaratsuzuku	ここからつずく	full	要件 153
  tabemasuitsumo	たべますいつも	full	要件 153
  oishiidesuitsumo	おいしいですいつも	full	要件 153
  mitautsukushii	みたうつくしい	full	要件 153
  deshoutsumari	でしょうつまり	full	要件 153
  surebaitsumo	すればいつも	full	要件 153
  sumimasentsumari	すみませんつまり	full	要件 153
  commitsuru	commitする	full	要件 153 (守る)
  kyouhacommitsuru	きょうはcommitする	full	要件 153 (守る)
  kyouharesetsuru	きょうはresetする	full	要件 153 (守る)
  kyouhaformatsuru	きょうはformatする	full	要件 153 (守る)
  kyouhaeventsuru	きょうはeventする	full	要件 153 (守る)
  karatsuru	karatする	full	要件 153 (守る)
  ```
- [x] テスト: `src/Meltype.Core.Tests/TsuAfterTe153Tests.cs` に 5 件 (直す形・守る英語・受け入れた損・打っている途中の表示 (`dakarats` で だkarats ではなく だからts)・macOS だけが英単語と答える綴り)。大文字の `atodeShoutsuru` も守りに入れた。英語の守りの 1 件は前後とも緑、ほかは実装前に赤
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。上の総当たりを実装した版でもう一度打ち、日本語の新しい崩れ 0・英語の損が表の数を超えない
- [x] 文書: `docs/KNOWN_LIMITS.md` の K128 に、残る形と受け入れた損を書いた

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `tabeteatsui` + Enter → 英字がまじらない
- [ ] TextEdit: `dakaratsukuru` + Enter → 英字がまじらない
- [ ] TextEdit: `tabemasuitsumo` + Enter → 英字がまじらない
- [ ] TextEdit: `commitsuru` + Enter → commitする
- [ ] ターミナル: `dakaratsukuru` + Enter → 英字がまじらない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- かなの後ろの `commit`・`reset`・`edit`・`format`・`event` + する のどれかが崩れたとき
- 日本語の新しい崩れが 1 件でも出たとき

## 測れていないこと
- 実機。macOS のスペルチェッカーには新しく聞かず、前の要件で聞いた答えの控えを使った。控えに無い綴りは「英単語でない」として数えたので、**実機では、崩れも英語の損も上の数より多いことがある** (t で終わる 6 文字以下の綴りで、控えに無いものが 763 個。材料の 4 分の 1 で数えた)。
- 漢字への変換と、実際に打たれる回数。数は組の数で、頻度ではない。
- 案 A〜C の数は使い捨ての試作で測った。実装した版は、案 B の試作と 37,620 打鍵で同じ結果になった。

## 人の判断
**決定 (2026-12-27 リョウさん「案 B で承認」): 案 B で直す。上の「損の形」の案 B の列も受け入れる。**

1. 案 A・B・C のどれにするか (おすすめは案 B)。
2. 上の「損の形」を受け入れるか。

## 記録 (ループが書く)
- 2026-12-27: 別の査読員が 1 周目で 12 件を指摘 (3 文字の英単語・で と ま の後ろ・`n` 1 つの打ち方・〜れば が材料に無かった、など)。材料を足して測り直し、案 B に「れば + いつ」と大文字の守りを足した。
- 2026-12-27: 2 周目で 3 件を指摘 (ません + つ を別の原因と書いたが同じ決まりだった・rebait を 2 回数えていた・huts の場所)。案 B に「ません + つ」を足して測り直した。
- 2026-12-27: 3 周目の査読は指摘なし。要件 148 が入った main 89c317dc でも、試作はそのまま当たり、比較の表の日本語・英語の数と正解表に足す行の結果は同じだった (Core のテストと正解表 48 個は f520a9e1 で流した)。
- 2026-12-27: テストを 3 つに分けて流すと `BundledDictionaries_UseMuchLessResidentMemory` が 1 件落ちるが、今の main でも同じ分け方で落ちる。分けずに流すと案 B・C とも 1902 / 1902。
- 2026-12-27: 下書き。計測は main f520a9e1。道具と試作の差分はリポジトリの外 (共有フォルダーの `153-tools/`) に置いた。
