---
title: 略語 + 日本語 + 英字を続けて打つと、全部ローマ字になるのを直す (AWS資格もってますgithub → AWSsikakumottemasugithub)
status: draft   # draft | approved | done。approved にするのは人
source: 2026-12-27、要件 150 の計測の途中で見つかった (前からある動き)
scope: core
---

# 151 略語 + 日本語 + 英字を続けて打つと、全部ローマ字になるのを直す

**いま起きること**: 大文字の略語や名前 (AWS・IT・Google) のすぐ後ろに日本語を打ち、続けて英字の語を打つと、日本語までローマ字になる。Enter でも Space でも同じ。
- **表示は正しいのに、確定で崩れる**: `AWSsikakumottemasugithub` は、AWS資格もってますgithub と見えていて、確定すると AWSsikakumottemasugithub。github・test・zoom のように、語の最後だけがローマ字にならない語で起きる。
- **表示の時点から崩れている** (調べて分かった。こちらのほうが多い): `AWSsikakuiphone`・`AWSsikakugoogle`・`AWSsikakuslack`。
- **英字の後ろに日本語が続いても崩れる**: `AWSsikakugithubwomiru`。

略語のすぐ後ろが助詞なら崩れない (AWSの設定github・PDFを開くiphone)。英字の語で終わらない形 (AWS資格もってます) も正しい。

**決めてもらうこと**: どこまで直すか。

| | いま | 案 A | 案 B | **案 C (おすすめ)** |
|---|---|---|---|---|
| 直す形 | — | 表示と確定が違う形だけ | A と、表示から崩れる形 | B と、後ろに日本語が続く形 |
| `AWSsikakumottemasugithub` | 全部ローマ字 | AWS資格もってますgithub | A と同じ | A と同じ |
| `AWSsikakugoogle` | 全部ローマ字 | いまと同じ | AWS資格google | B と同じ |
| `AWSsikakugithubwomiru` | 全部ローマ字 | いまと同じ | いまと同じ | AWS資格githubを見る |
| 正しく確定した数 (英字で終わる 6,885 通り) | 2,429 (35 %) | 3,167 (46 %) | 6,585 (96 %) | 6,585 (96 %) |
| 正しく確定した数 (後ろに日本語 2,115 通り) | 502 (24 %) | 502 | 502 | 1,910 (90 %) |
| 表示と確定が違う数 (同じ 9,000 通り) | 762 | 24 | 23 | 21 |
| **損**: 英単語をつなげた綴りが崩れた数 (27,860 通り) | — | 65 (0.2 %) | 170 (0.6 %) | 171 (0.6 %) |

- 数は、よくありそうな組 (略語・名前 38 × 日本語 53 × 英字の語 33) から選んだもので、ふだんの文章での割合ではない。「助詞で始まらない日本語」を多く入れたので、いまの正しい割合は低めに出ている。
- 案の差は、試作で 1 つの決まりに条件を足すかどうかだけ。案 C の試作は、差し引き 42 行。

**損** (どの案でも種類は同じ。案 A は少ない): 略語や名前に、英単語を 2 つ以上、小文字のままつなげて打つと、前の語がかなになることがある。前の語がローマ字として読めるときだけ。
- `SQLnamebehind` → SQLナメbehind、`JRsurepaid` → JRすれpaid、`OSYoupixel` → OSYおうpixel。
- 崩れない: 略語 + 英単語 1 つ (`PDFdocument`・`URLparam`・`APIdoc`。2,860 語で 0)、語の頭を大文字にした綴り (`AWSSettings`・`NETFramework`。10,000 通りで 0)、用語集などに載っている大文字で始まる語 (1,717 語で 0)。
- 崩れたときは、F10 で英字にできる。

**選び方**: C をすすめる。A だけだと、同じ「AWS資格」の後ろが github なら直り、google なら直らない。損は B と C でほとんど変わらない。

## 背景 (誰が、何に困っているか)
- 略語の後ろに日本語と英字を、変換を挟まずに続けて打つ人。確定した文字がローマ字になるので、打ち直しになる。表示が正しい形では、確定するまで気づけない。
- 利用者からの報告ではなく、計測で見つけた。
- **直るまでの避け方**: 英字の語を打つ前に、いちど確定する。または略語を小文字で打つ (`awssikakumottemasugithub` は正しい)。

## 今の動き (main `f520a9e1`)
変換エンジンつきで、入力欄を通さずに動かした (既定の設定、Zenzai OFF、学習なし)。**実機の入力欄では未確認。**

| 打鍵 | いまの表示 | いまの確定 | 案 C の試作の確定 |
|---|---|---|---|
| `AWSsikakumottemasugithub` | AWS資格もってますgithub | AWSsikakumottemasugithub | AWS資格もってますgithub |
| `AWSsikakuwotorugithub` | AWS資格を取るgithub | AWSsikakuwotorugithub | AWS資格を取るgithub |
| `ITankengithub` | IT案件github | ITankengithub | IT案件github |
| `Anisiyoukagithub` | Aにしようかgithub | Anisiyoukagithub | Aにしようかgithub |
| `OBSsetteigamennslack` | 全部ローマ字 | 全部ローマ字 | OBS設定画面slack |
| `AWSsikakugithubwomiru` | 全部ローマ字 | 全部ローマ字 | AWS資格githubを見る |
| `Googlekaigisiryouword` | 全部ローマ字 | 全部ローマ字 | Google海技士量word (区切りは正しい。漢字は変換エンジンの答え) |

### 原因 (コードで確かめた)
場所は `src/Meltype.Core/Composition/CompositionDetector.cs` の `CapitalizedWordEnd` (1659 行から)。大文字で始まる語が、どこで終わって日本語になるかを探す所。
1. 1691 行: 後ろ全体を 1 つのローマ字として読み、読めなければ区切らない。google・slack・iphone は読めないので、ここで落ちる。
2. 同じ行: **確定のときだけ**、最後に子音が余っても区切らない。github は b が余る。打っている間は「まだ続きを打つかもしれない」とみて通すので、表示だけ正しい。
3. 区切れないと、「大文字で始まる語は末尾まで英字」の決まりで、全部が英字になる。
- 助詞で始まる形が崩れないのは、1 より前に「略語 + 助詞なら区切る」決まり (1689 行) があるから。
- 2 の条件は、Mac 版の最初のコミット `c3c247fe` からあり、理由の説明は残っていない。外すと `APIdoc` が APIどc になる (試して確かめた) ので、残す必要がある。

## minimum の要件 (案 C の場合)
1. `CapitalizedWordEnd` で 1・2 に当たったとき、後ろが「最後まで読める日本語 (2 文字以上) + 同梱の一覧の英単語 (4 文字以上)」なら、区切る。英単語の後ろに、助詞で始まる日本語が続いてもよい。
2. 頭は、大文字で終わる略語・固有名詞 (地名の Tokyo も)・大文字 1 文字 + 助詞 だけ。ふつうの英単語 (Company) では使わない。
3. 次の形は、いまのまま区切らない: 全体か後ろ全体が 1 つの英単語、日本語とみた部分が英単語で始まる (`PDFimageconverter`)、頭の最後の大文字から英単語が始まる (NET|Framework の Framework)、頭を少し伸ばすと 知っている語 + 英単語 になる (Windows|asleep)。
4. 打っている間は、英単語の打ちかけ (3 文字以上。`…goog`) でも区切ったまま見せる。
5. いま区切れている形の区切り方は変えない。設定・学習データの形式・辞書・Swift は変えない。

案 B は 1 の「後ろに続く日本語」を除く。案 A は、さらに「確定で子音が余ったとき」だけに絞る。

## 非目標 (今回はやらない)
- **同梱の一覧に無い英字の語** (`…wordpress`)。いまと同じ、全部ローマ字のまま。語を一覧に足せば直る。
- **`5percentnowaribikiiphone`** (表示 5％の割引iphone、確定 5percentの割引iphone)。症状は似ているが、場所が違う (`CompositionText.SplitPercentAfterNumber`)。
- **`--sorekaragithub`** (表示 ーーそれからgithub、確定はローマ字)。`--no-edit` のようなオプションを確定で英字にするための、意図した決まり (`ProtectedEnd` の説明にある)。
- 打ち終わりが英単語でない形 (`AWSsikak` の表示 AWSしかk、確定 AWSsikak)。
- 途中の 1〜2 打鍵の見え方。`AWSsikakusl` の所だけ、全部ローマ字に見える (いまは、その後もずっとローマ字)。
- `ん` を n 1 回にして、な行・母音の英字を続けた形 (`ITankennetflix`)。全部ローマ字から ITあんけんえtfぃx に変わる。どちらも正しくない。

## ほかの要件との重なりと順番
- 要件 144・146・147・148 の枝の差分を読んだ (143 は main に入っている)。**どれも `CapitalizedWordEnd` を変えていない。** 146・147・148 は同じファイルの `FindSpans` を変える。行はぶつからない見込み。合わせた動きは未確認。
- 順番はどちらが先でもよい。後から入れる側で、147・148 の正解表も流す。
- 要件 150 (Space で確定した字が表示と違う) とは別の原因。150 が直っても、この件は残る。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/acronym-japanese-english-151.tsv` を作り、上の 7 行は実装前に外れ、実装後に当たる。下の 5 行は前も後も当たる (守り)
  ```
  AWSsikakumottemasugithub	AWSしかくもってますgithub	full	要件 151
  AWSsikakuwotorugithub	AWSしかくをとるgithub	full	要件 151
  Anisiyoukagithub	Aにしようかgithub	full	要件 151 (大文字 1 文字)
  AWSsikakugoogle	AWSしかくgoogle	full	要件 151 (案 B・C)
  AWSsikakuiphone	AWSしかくiphone	full	要件 151 (案 B・C)
  OBSsetteigamennslack	OBSせっていがめんslack	full	要件 151 (案 B・C)
  AWSsikakugithubwomiru	AWSしかくgithubをみる	full	要件 151 (案 C)
  PDFdocument	PDFdocument	full	要件 151 (守る)
  URLparam	URLparam	full	要件 151 (守る)
  APIdoc	APIdoc	full	要件 151 (守る)
  Windowsasleep	Windowsasleep	full	要件 151 (守る)
  kore.NETFramework	これ。NETFramework	full	要件 151 (守る)
  ```
- [ ] テスト: `src/Meltype.Core.Tests/AcronymJapaneseEnglish151Tests.cs`。上の形で、確定の直前の表示と、Enter・Space の後の文字が同じ。守りの形は、いまと同じ
- [ ] 足した条件を 1 つずつ外すと、テストか正解表が必ず落ちる
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過 (案 C の試作では broken 0、1902/1902)
- [ ] 前後の比較: 上の材料で、損の数がこの文書の数を超えない。長い行を打つ時間が、いまと変わらない
- [ ] 文書: `docs/KNOWN_LIMITS.md` に損を 1 行 (番号は実装のときに空きを取る)、`docs/AGENT_STATE.md`

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
漢字は学習で変わることがある。見るのは、日本語の部分がローマ字に戻らないこと。
- [ ] テキストエディット: `AWSsikakumottemasugithub` + Enter → AWS資格もってますgithub
- [ ] テキストエディット: 同じ打鍵 + Space + Enter → 同じ
- [ ] テキストエディット: `AWSsikakugoogle` + Enter → AWS資格google (案 B・C)
- [ ] テキストエディット: `AWSsikakugithubwomiru` + Enter → AWS資格githubを見る (案 C)
- [ ] Safari の入力欄: `PDFdocument` + Enter → PDFdocument (いまと同じ)
- [ ] ターミナル: `URLparam` + Enter → URLparam (いまと同じ)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- いま正しく確定している日本語の入力で、崩れる形が見つかったとき
- 要件 147・148 と合わせたときに、どちらかの正解表が外れたとき

## 測り方と、測れていないこと
- 主な数は、Core のテスト用キーボードで、同梱の英単語の一覧を使って測った (変換エンジンなし)。
- macOS のスペルチェッカーの答えでも一部を測った (正しい確定 1,000 通りのうち 346 → 950)。普段の IME と共用なので聞く数に上限を付けてあり、聞けなかった綴りは「英単語ではない」として数えた。実装のときに測り直す。
- **実機の入力欄、Zenzai ON、学習した語がある状態、コード系アプリは未確認。** この下書きは、別の査読員の確認をまだ受けていない。

## 記録 (ループが書く)
- 2026-12-27 下書き。試作は測定用で、製品のコードには入れていない。
