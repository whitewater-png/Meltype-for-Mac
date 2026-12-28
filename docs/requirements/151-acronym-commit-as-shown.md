---
title: 略語 + 日本語 + 英字を続けて打つと、全部ローマ字になるのを直す (AWS資格もってますgithub → AWSsikakumottemasugithub)
status: approved   # draft | approved | done。approved にするのは人 (2026-12-27 リョウさんがチャットで「案 C で承認」)
source: 2026-12-27、要件 150 の計測の途中で見つかった (前からある動き)
scope: core
---

# 151 略語 + 日本語 + 英字を続けて打つと、全部ローマ字になるのを直す

**いま起きること**: 大文字の略語や製品名 (AWS・IT・Google) のすぐ後ろに日本語を打ち、続けて英字の語を打つと、日本語までローマ字になる。Enter でも Space でも同じ。
- **表示は正しいのに、確定で崩れる**: `AWSsikakumottemasugithub` は、AWS資格もってますgithub と見えていて、確定すると AWSsikakumottemasugithub。github・test・zoom のように、最後に子音が余る語で起きる。
- **表示の時点から崩れている** (調べて分かった。こちらのほうが多い): `AWSsikakuiphone`・`AWSsikakugoogle`・`AWSsikakuslack`。
- **英字の後ろに日本語が続いても崩れる**: `AWSsikakugithubwomiru`。

2 文字以上の略語のすぐ後ろが助詞なら崩れない (AWSの設定github・PDFを開くiphone)。英字の語で終わらない形 (AWS資格もってます) も正しい。

**決めてもらうこと**: どこまで直すか。

| | いま | 案 A | 案 B | **案 C (おすすめ)** |
|---|---|---|---|---|
| 直す形 | — | 表示と確定が違う形だけ | A と、表示から崩れる形 | B と、英字の後ろに日本語が続く形 |
| `AWSsikakumottemasugithub` | 全部ローマ字 | AWS資格もってますgithub | A と同じ | A と同じ |
| `AWSsikakugoogle` | 全部ローマ字 | いまと同じ | AWS資格google | B と同じ |
| `AWSsikakugithubwomiru` | 全部ローマ字 | いまと同じ | いまと同じ | AWS資格githubを見る |
| **正しく確定した割合** | | | | |
| 4 文字以上の英字の語で終わる (3,000 通り) | 23 % | 37 % | 99 % | 99 % |
| その後ろに日本語が続く (3,250 通り) | 22 % | 22 % | 22 % | 93 % |
| 3 文字の語 (pdf・csv・web …) で終わる (1,500 通り) | 7 % | いまと同じ | いまと同じ | いまと同じ |
| **損** (いま英字のまま正しく出る綴りが崩れた数) | | | | |
| ほんとうに打ちそうな綴り (製品名・関数名・ファイル名など、手で書いた 1,263) | — | 0 | 0 | 0 |
| 略語 + 一覧に無さそうな新しめの語 (手で書いた 347) | — | 1 | 1 | 1 |
| 英単語を機械的につなげた綴り (27,860) | — | 40 (0.1 %) | 109 (0.4 %) | 113 (0.4 %)。実装では 92 (0.3 %) |
| 略語 + 一覧に無い珍しい英単語 (20,000) | — | 108 (0.5 %) | 268 (1.3 %) | 270 (1.4 %) |

- 「いま」と案 A・B・C は、承認の前の試作の数。実装 (案 C) は、直る割合が同じで、損は表に書いた 1 行だけ減った。
- どの割合も、計測用に組み合わせた綴りでの数で、**ふだんの文章での割合ではない**。崩れる形 (助詞で始まらない日本語) を狙って集めたので、「いま」は低めに出ている。上の 2 行 (99 %・93 %) の材料には、下の「直しても残る形」を**1 つも入れていない**。残る形を混ぜた査読員の材料では、案 C で 79 % (英字で終わる 9,792 通り)・77 % (後ろに日本語 3,264 通り) だった。

**損** (案 A で崩れるのは、このうち最後に子音が余る形だけ)
略語や名前のすぐ後ろに、**ローマ字として かな 3 文字以上に読める英字**を小文字で続け、その後ろが英単語になるとき、前の部分がかなになる。
- 英単語をつなげた形: `NETkawaiianomaly` → NET可愛いanomaly、`URLsobarestart` → URLそばrestart、`SQLnamebehind` → SQLナメbehind。
- 一覧に無い 1 語: `AIinpainting` → AIいんぱいんちんg、`DBautoindent` → DBあうとindent、`AIcentigram` → AIせんちgram。
- **日本の地名・人名のローマ字 + 英単語** (実際に打ちそうな形。承認の後の査読で分かった): `JALokinawacard` → JALおきなわcard、`IKEAshibuyastore` → IKEAしぶやstore、`Igarashidesign` → Iがらしdesign、`Ogasawaratravel` → Oがさわらtravel。この形を狙って手で書くと、略語の後ろで 184 のうち 14、大文字で始まる名前で 79 のうち 10。名前だけ (`Igarashi`) なら崩れない (1,308 件で 0)。
- `SQLnamebehind`・`NETkawaiianomaly`・`AIinpainting`・`DBautoindent` は、いまも打っている間の表示は崩れていて、確定だけ正しい。直した後は、見えたとおりに崩れて確定する。
- よく使う短い英単語ばかりをつなげると多くなる (2〜3 語の 27,000 通りで、A 0.9 %・B 2.5 %・C 2.5 %)。
- 崩れない: `PDFdocument`・`URLparams`・`PCreboot`・`APIdoc`・`NETFramework`・`Unilever`。
- いまも、後ろに記号が付くと崩れる形がある (`URLparams/`)。それは変わらない。
- 崩れたときは F10 で英字にできる。ただし覚えないので、次も崩れる。その語を英字と覚えた状態なら崩れない。

**直しても残る形** (略称の行のほかは、どの案でも、いまと同じ。`Tokyokaigigithub` と `AWSsikakuweb` は、表示は正しいのに確定で崩れるのも残る)

| 形 | 例 | 理由 |
|---|---|---|
| 3 文字の英字の語 | `AWSsikakupdf`・`AWSsikakuweb` | 区切ると、別の不具合で しりょupdf のように崩れる (下の「見つけた別件」) |
| 地名・ふつうの英単語の後ろ | `Tokyokaigigithub` | 頭に認めると、英単語をつなげた綴りの損が増える |
| 日本語が かな 2 文字以下 | `JRhonslack` (本) | `PCreboot` を PCれboot にしないため |
| 一覧に無い英字の語 | `AWSsikakuwordpress` | 語を英字と覚えるか、一覧に足せば直る |
| 一覧の語の頭と同じ綴りの略称 | `AWSsikakuinsta`・`Googlekaigispec`・`…illust` | **ここだけは、いまより 1 つ悪くなる**: いまは表示も確定もローマ字。直した後は、表示が AWSしかくinsta になり、確定でローマ字に戻る。打ちかけ (instagram) と見分けられないため。打ちかけで見せるのをやめると、photoshop などを打つ間ずっと全部ローマ字に見える |
| 英字の後ろが、決めた続き方 (助詞・する・使う など) でない | `AWSsikakugithubmitai`・`AWSsikakugithubsite` (して) | どこまでが英字の語か決められない。して は英単語の site と同じ綴り |
| 子音で終わる製品名 + 母音で始まる日本語 | `Slackatarasiikinou` | 子音と母音がつながって 1 つの音 (ka) になる。前からある別の動き |
| 後ろの語が大文字 | `AWSsikakuGithub` | 別の決まりで読む |

**選び方**: C をすすめる。
- A だけだと、同じ「AWS資格」の後ろが github なら直り、google なら直らない。
- B と C の差は、「AWS資格githubを見る」のように、英字の後ろへ文を続けられるか。損はほとんど変わらない。引き換えに、C は条件が 1 つ多く、長い行 (363 文字) を打つ時間が、いまの 2 倍あまりになる (約 0.5 秒 → 約 1.1 秒。1 打鍵あたり約 1.7 ミリ秒増える)。いまは全部を英字とみて区切りを調べないので速いだけで、略語を小文字で打ったときと同じ時間。
- 損をいちばん小さくしたいなら A。

## 背景 (誰が、何に困っているか)
- 略語の後ろに日本語と英字を、変換を挟まずに続けて打つ人。確定した文字がローマ字になるので、打ち直しになる。表示が正しい形では、確定するまで気づけない。
- 利用者からの報告ではなく、計測で見つけた。
- **直るまでの避け方**: 英字の語を打つ前に、いちど確定する。または略語を小文字で打つ (`awssikakumottemasugithub` は正しい)。

## 今の動き (main `8f15df34`)
変換エンジンつきで、入力欄を通さずに動かした (既定の設定、Zenzai OFF、学習なし)。**実機の入力欄では未確認。** 確定は Space のあと。

| 打鍵 | いまの表示 | いまの確定 | 案 C の試作の確定 |
|---|---|---|---|
| `AWSsikakumottemasugithub` | AWS資格もってますgithub | AWSsikakumottemasugithub | AWS資格もってますgithub |
| `AWSsikakuwotorugithub` | AWS資格を取るgithub | AWSsikakuwotorugithub | AWS資格を取るgithub |
| `ITankengithub` | IT案件github | ITankengithub | IT案件github |
| `Anisiyoukagithub` | Aにしようかgithub | Anisiyoukagithub | Aにしようかgithub |
| `OBSsetteigamennslack` | 全部ローマ字 | 全部ローマ字 | OBS設定画面slack |
| `AWSsikakugithubwomiru` | 全部ローマ字 | 全部ローマ字 | AWS資格githubを見る |
| `AWSsikakuslackkaraokuru` | 全部ローマ字 | 全部ローマ字 | AWS資格slackから送る |
| `Googlekaigisiryouword` | 全部ローマ字 | 全部ローマ字 | Google海技士量word (区切りは正しい。漢字は変換エンジンの答え) |

### 原因 (コードで確かめた)
場所は `src/Meltype.Core/Composition/CompositionDetector.cs` の `CapitalizedWordEnd` (1670 行から)。大文字で始まる語が、どこで終わって日本語になるかを探す所。
1. 1702 行: 後ろ全体を 1 つのローマ字として読み、読めなければ区切らない。google・slack・iphone は読めないので、ここで落ちる。
2. 同じ行: **確定のときだけ**、最後に子音が余っても区切らない。github は b が余る。打っている間は続きを待って通すので、表示だけ正しい。
3. 区切れないと、「大文字で始まる語は末尾まで英字」の決まりで、全部が英字になる。
- 助詞で始まる形が崩れないのは、1 より前に「略語 + 助詞なら区切る」決まり (1700 行) があるから。
- 2 の条件は、Mac 版の最初のコミット `c3c247fe` からあり、理由の説明は残っていない。外すと `APIdoc` が APIどc になる (試して確かめた) ので、残す。

## minimum の要件 (案 C の場合)
1. 1702 行で「区切らない」となったとき、後ろが「日本語 + 英単語」なら区切る。
   - 日本語は、小書き専用の綴り (`xa`・`la`) を使わずに最後まで読めて (きょ・しょ と、ん の n は可)、かな 3 文字以上。
   - 英単語は、同梱の一覧 (`english.txt`・固有名詞・`english-words.txt`) の 4 文字以上。
   - 英単語の後ろは、終わりか、助詞 (の・が・を・に・で・と・は・も・わ・へ)、から・まで・など・なら・なんて・より・だけ・しか・ばかり・くらい・ぐらい・かな・って・する・した・します・しない・使う・使って・だった・じゃない。だ・か・な・ね・よ・や・じゃ・じゃん・し は、そこで終わるときだけ。y で始まる続き (より・よ・や) は、英単語が母音か n で終わるときだけ (`slackyo` は、区切ると しかくsぁcきょ と崩れる)。そこから先は、区切った後の判定に任せる。同じ所を何度も調べない。
2. 頭は、大文字で終わる略語・固有名詞の一覧の語 (Google・Zoom)・大文字 1 文字。大文字 1 文字は、後ろが助詞で始まり (X だけは から・など も。前からの決まり)、日本語が かな 4 文字以上のときだけ。
3. 次のどれかなら、いまのまま区切らない。
   - 入力した語の全体が、1 つの英単語 (スペルチェッカーでも見る)。
   - 日本語とみた部分が、ちょうど 1 つの英単語 (日本語の辞書の語は除く)。
   - 頭の後ろが、5 文字以上の英単語で始まる (`PDFimageconverter`。日本語の語の頭になる綴りは除く: `AWSkaizengithub` → AWSかいぜんgithub)。
   - 略語か大文字 1 文字の頭で、その最後の大文字から英単語が始まる (NET|Framework)。5 文字以上の語か、4 文字の語。4 文字の語は、残りも英単語のときだけ (IT|anken の tank は止めない)。
4. 打っている間は、英単語の打ちかけ (4 文字以上。`…goog`。`english.txt` と固有名詞で見る) と、その後ろの日本語の打ちかけ (2 文字以上。`…slackkar`) でも区切ったまま見せる。3 文字で切り替えると、`…pdf` で表示と確定が食い違う。
5. いま区切れている形の区切り方は変えない。設定・学習データの形式・辞書・Swift は変えない。

案 B は 1 の「英単語の後ろは終わり」だけにする。案 A は、さらに「確定で子音が余ったとき」だけに絞る。

## 非目標 (今回はやらない)
- 上の「直しても残る形」。
- 途中の 1〜3 打鍵の見え方。`AWSsikakusl`・`…sla` で全部ローマ字に、`AWSsikakuslackw`・`AWSsikakugithubw` のように英単語の後ろに 1 文字だけ続けた所でも、全部ローマ字に見え、次の打鍵で直る。英単語を打つ途中で、かなが見えることもある (`URLrewrite` など)。
- `ん` を n 1 回にして、な行・母音の英字を続けた形。`ITankennetflix` は、全部ローマ字から IT案件絵tflix に変わる (excel・iphone も同じ: `AWSkakuninexcel`)。
- 英字の部分の読み違い。`AWSsetteifree` は AWSせってifレエ になる (いまは全部ローマ字)。「…い + free・mac」の形で、略語の無い `setteifree` と同じ決まり。
- `AWSsikakugithubtopdf` は、全部ローマ字から AWSしかくgithubtopdf に変わる (と + 3 文字の語)。`…nopdf` は のpdf と正しく出る。
- `5percentnowaribikiiphone` (表示 5％の割引iphone、確定 5percentの割引iphone)。症状は似ているが、場所が違う (`CompositionText.SplitPercentAfterNumber`)。
- `--sorekaragithub` (表示 ーーそれからgithub、確定はローマ字)。`--no-edit` のようなオプションを確定で英字にするための、意図した決まり。
- 打ち終わりが英単語でない形 (`AWSsikak` の表示 AWSしかk、確定 AWSsikak)。
- **見つけた別件**: 略語が無くても、日本語 + 3 文字の語が崩れる (`siryoupdf` → しりょupdf、`setteipng` → せってipんg、`kounyuusql` → こうにゅusql)。前の母音と英字の頭が、2 文字の英単語 (up・us) に見えるため。これが直れば、151 の決まりを 3 文字の語へ広げられる。

## ほかの要件との重なりと順番
- 要件 143・144・147・148・152・153・154 は main に入っている。実装は、それらを取り込んで全テストと正解表を流した。
- 147 と合わせた動き: `AWSsikakugithubmade` → AWSしかくgithubまで。
- 要件 146 の枝は `CapitalizedWordEnd` を変えていない。146 は同じファイルの別の行を変える。合わせた動きは未確認。どちらが先でもよく、後から入れる側で、相手の正解表も流す。
- 要件 149・150 は変換の件で、枝には文書だけがある。150 が直っても、この件は残る。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表 (実装前 29/48、実装後 48/48。下の行に、査読で見つけた形などを足した): `eval/cases/acronym-japanese-english-151.tsv` を作り、「直る」の行は実装前に外れ、実装後に当たる。「守る」の行は前も後も当たる
  ```
  AWSsikakumottemasugithub	AWSしかくもってますgithub	full	要件 151 (直る)
  AWSsikakuwotorugithub	AWSしかくをとるgithub	full	要件 151 (直る)
  Anisiyoukagithub	Aにしようかgithub	full	要件 151 (直る。大文字 1 文字)
  kyouhaAWSsikakugithub	きょうはAWSしかくgithub	full	要件 151 (直る。文の途中)
  AWSsikakugoogle	AWSしかくgoogle	full	要件 151 (直る。案 B・C)
  AWSsikakuiphone	AWSしかくiphone	full	要件 151 (直る。案 B・C)
  OBSsetteigamennslack	OBSせっていがめんslack	full	要件 151 (直る。案 B・C)
  Zoomkaigislack	Zoomかいぎslack	full	要件 151 (直る。案 B・C。固有名詞の頭)
  AWSsikakugithubwomiru	AWSしかくgithubをみる	full	要件 151 (直る。案 C)
  AWSsikakuslackkaraokuru	AWSしかくslackからおくる	full	要件 151 (直る。案 C)
  AWSsikakuslackda	AWSしかくslackだ	full	要件 151 (直る。案 C。文の終わり)
  PDFdocument	PDFdocument	full	要件 151 (守る)
  URLparams	URLparams	full	要件 151 (守る)
  PCreboot	PCreboot	full	要件 151 (守る)
  NVIDIAgeforce	NVIDIAgeforce	full	要件 151 (守る)
  Unilever	Unilever	full	要件 151 (守る)
  Unicharm	Unicharm	full	要件 151 (守る)
  APIdoc	APIdoc	full	要件 151 (守る)
  PDFimageconverter	PDFimageconverter	full	要件 151 (守る)
  Windowsasleep	Windowsasleep	full	要件 151 (守る)
  kore.NETFramework	これ。NETFramework	full	要件 151 (守る)
  AWSsikakupdf	AWSsikakupdf	full	要件 151 (いまのまま。3 文字の語)
  AWSnosetteigithub	AWSのせっていgithub	full	要件 151 (守る)
  awssikakumottemasugithub	awsしかくもってますgithub	full	要件 151 (守る)
  ```
- [x] テスト (12 件): `src/Meltype.Core.Tests/AcronymJapaneseEnglish151Tests.cs`。「直る」の行で、確定の直前の表示と、Enter・Space の後の文字が同じ。`AWSsikaku` + 3 文字の語 (pdf・csv・png・url・sql) で、表示と確定が同じ
- [x] 足した条件を 1 つずつ外すと、テストか正解表が必ず落ちる (条件と語を外した 55 通りで、すべて落ちた)
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0 / fixed 19、Core のテスト 1995/1995 (要件 154 までの main を取り込んだ版)。境界例の一括比較 (light 35,892 入力) は変化 0
- [x] 前後の比較 (英単語をつなげた綴り 27,860 で 92、珍しい語 20,000 で 270、手で書いた 1,263 で 0・347 で 1): 上の表と同じ材料で、損の数がこの文書の数を超えない。材料は、リポジトリの外の共有メモ (`151-tools/`) にある
- [x] 速さ (実行した命令の数を 5 回ずつ測って、前者は 1.03 倍、後者は 1.04 倍): `AWSsikaku` + `modewo` を 20 回 + `wordpress` は、いまの 2 倍以内。`AWS` + `sikakugithubwomiru` を 20 回 は、略語を小文字 (`aws`) で打ったときの 1.2 倍以内。はじめの試作では、前者が 24 秒かかった (査読で見つかり、直した)
- [x] 文書: `docs/KNOWN_LIMITS.md` の K130 に損と残る形、`docs/AGENT_STATE.md`

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
漢字は学習で変わることがある。見るのは、日本語の部分がローマ字に戻らないこと。打っている途中の見え方は問わない。
- [x] テキストエディット: `AWSsikakumottemasugithub` + Enter → AWS資格もってますgithub
- [x] テキストエディット: 同じ打鍵 + Space + Enter → 同じ
- [x] テキストエディット: `AWSsikakugoogle` + Enter → AWS資格google (案 B・C)
- [x] テキストエディット: `AWSsikakugithubwomiru` + Enter → AWS資格githubを見る (案 C)
- [x] Safari の入力欄: `PDFdocument` + Enter → PDFdocument (いまと同じ)
- [x] ターミナル: `URLparams` + Enter → URLparams (いまと同じ)

実機の結果 (2026-12-28): 期待と違うものは無かった。ただし、`AWSsikakugoogle` は打つ場所で変わる (下)。
- テキストエディットの 4 つは、AI の画面操作 (リョウさんのデータの写し、main 45aa62b4 の版)。普段の設定 (Zenzai ON)。資格 は「しかく」とかなで出ることがあった。
- `AWSsikakugoogle` は、「今日は」を確定した後では、改行した先でも、本文を空にした所でも AWSしかくgoogle (1 回ずつ)。`…github` と空白を確定した直後に本文を空にして打った 1 回は、`AWSsikakugoogle` のままだった。直前に英字の語と空白を確定していると、英文の続きとみるため (前からある決まり。製品の本体に同じ打鍵を入れても同じ)。`docs/KNOWN_LIMITS.md` の K130 に足した。
- Safari とターミナルは、リョウさんの手打ち (普段のデータ、main 4a35414e の版)。返事は「期待通りの結果です」。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- いま正しく確定している日本語の入力で、崩れる形が見つかったとき (はじめの試作では、査読員の 16,184 通りで 0)
- 要件 144・146・147・148 と合わせたときに、どれかの正解表が外れたとき

## 測り方と、測れていないこと
- 表の数は、Core のテスト用キーボードで、同梱の英単語の一覧を使って測った (変換エンジンなし)。
- macOS のスペルチェッカーの答えでは、実装の一部 (1,249 通り) を測った。直る割合は 139 のうち 28 → 122、新しく崩れたのは、この文書に書いた種類の綴りだけ。普段の IME と共用なので聞く数に上限があり、上限の影響が疑われた行は、答えをそろえて確かめ直した。
- チェックリストに無い形の、実機の入力欄・Zenzai ON・146 と合わせた動きは未確認。学習した語がある状態・コード系アプリ・ライブ変換は、はじめの試作で一部を測った (崩れ方は変わらない)。

## 記録 (ループが書く)
- 2026-12-27 下書き。別の査読員 2 人が確認し、「止める」は合わせて 3 種類。試作を直した: 長い入力で固まる・3 文字の語で表示と確定の食い違いが新しくできる・`URLparams` や `PCreboot` が崩れる。試作は測定用で、製品のコードには入れていない。
- 2026-12-27 リョウさん「案 C で承認」。
- 2026-12-27 承認の後の見直し (査読 2 回目) で「止める」1 件: 英字の後ろが だ・か・な で終わる形 (`AWSsikakuslackda`) で、表示だけ日本語になり、確定でローマ字に戻った。文の終わりの 1 音を足して直した。損は増えなかった (約 12 万通りで変化 0)。
- 2026-12-27 実装。条件を 1 つずつ外して比べ、材料の上で何も変わらない 4 つの条件 (頭を伸ばして見る など) は消した。日本語の部分を かな 3 文字以上にしたことで要らなくなっていた。
- 2026-12-27 実装の査読: 「止める」なし、「直す」4 件。じゃん・じゃ・し で終わる形の食い違いを直し、効いていない条件をさらに 4 つ消し、守りの打鍵を足した。`AWSsikakuinsta` のような略称の食い違いは、残る形として書いた。再確認で「止める・直す なし」。
- 2026-12-27 21:57 main に統合 (779173c7)。2026-12-28 8:06 に、main 45aa62b4 の版を普段の IME に入れ (リョウさん「始めてよい」)、実機のチェックリストを全部確かめた (結果はチェックリストの下)。
