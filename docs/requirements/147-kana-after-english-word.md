---
title: 英単語のすぐ後ろの まで・でも・かな を、英字のまま確定しない (PDFmade → PDFまで、iPhone15kara → iPhone15から)
status: approved   # draft | approved | done。approved にするのは人 (2026-12-27 リョウさんがチャットで承認)
source: 2026-12-27、要件 143 の計測の中で見つけた (143 では「非目標」にした)。同じ症状は、2026-10-30 の実機確認 (`pptdemo`) でも見つかっていた
scope: core
---

# 147 英単語のすぐ後ろの まで・でも・かな を、英字のまま確定しない

**決定 (2026-12-27 リョウさん「案Aで承認」)**: 案 A。「要件147の直し方を、どの案で承認しますか？」への答え。許可は作業ブランチの push と PR 作成まで (main へのマージ・版の更新・公開・IME の入れ替えはしない)。

**いま起きること**: 「PDFまで」のつもりで `PDFmade` と打って Enter を押すと、「PDFmade」で確定する。Space を押しても変換は始まらず、「PDFmade 」(英字と空白) で確定する。確定のつもりで続けて Enter を押すと、その Enter はアプリに渡って改行になる (チャットなら送信になるはず。未確認)。

- でも・かな・ごと・だし も同じ。よく使う英単語と名前 477 語 × この 5 つの語尾 = 2,385 通りのうち、**2,213 通り (93 %) が英字のまま**残り、正しいのは 11 通りだった。
- 「iPhone15」「win11」のように数字で終わる名前の後ろでは、**から・だね** も残る (`iPhone15kara`)。でも だけは今も正しい。
- 崩れるのは、**英単語のすぐ後ろで打ち終えたときだけ**。`PDFmadeyomu` と続けて打てば、読みは「PDFまでよむ」になる。`made` だけを打っても「まで」になる。

**決めてもらったこと**: 直し方を 1 つ。

| 打つもの (+ Enter) | いま (= 案 D: 直さない) | **案 A (おすすめ)** | 案 B | 案 C |
|---|---|---|---|---|
| 5 つの語尾を日本語にする所 | | どの語の後ろでも (英文の途中・パス・コマンドの後ろは、名前だけ) | 名前の後ろだけ | 案 A の所で、日本語としても読める語を全部 |
| `PDFmade`・`iPhonedemo`・`iPhone15kara` | 英字のまま | PDFまで・iPhoneでも・iPhone15から | 案 A と同じ | 案 A と同じ |
| `webmade`・`serverdemo` (一般の語) | 英字のまま | webまで・serverでも | **英字のまま** | 案 A と同じ |
| `PDFtame` (ため)・`iPhoneyou` (用) | 英字のまま | 英字のまま | 英字のまま | PDFため・iPhoneよう |
| `livedemo`・`Livedemo` (くっつけた綴り) | 英字 (正しい) | **liveでも・Liveでも** | 英字 (正しい) | **案 A と同じ** |
| `livedemo is ready`・`Livedemo is ready` (英文の頭) | 英字 (正しい) | **liveでもis ready・Liveでもis ready** | 英字 (正しい) | **案 A と同じ** |
| `pythondemo` (名前をくっつけた綴り) | 英字 (正しい) | **pythonでも** | **pythonでも** | **pythonでも** |
| `darkmode`・`landingpage`・`childnode` | 英字 (正しい) | 英字 (正しい) | 英字 (正しい) | **darkもで・landingぱげ・childので** |
| 得: 上の 2,385 通りのうち正しい数 | 11 | **2,208** | 1,203 | 2,208 |
| 損: `livedemo` のような綴り 146 のうち、英字で残る数 | 98 | **45** | 92 | 5 |
| 損: 同じ 146 の頭を大文字にして (`Livedemo`) | 139 | **70** | 132 | 23 |
| 損: `darkmode` のような、ほかの綴り 114 のうち、英字で残る数 | 90 | 90 | 90 | 36 |

- **案 A (おすすめ)**
  - 得: 打ち終えたときも、続けて打ったときと同じ読み方になる。Space で変換が始まる。
  - 損: `livedemo`・`Custommade` のように、2 つの英単語をくっつけた綴りを、空白も `-` も付けずに打って、そこで **Enter か Space を押すと**、かなになる。英文でも、次の所では Space で変換が始まるので、空白が消え、前後の語まで崩れることがある。
    - 英文の頭: `livedemo is ready` → liveでもis ready
    - 英単語 1 つの後ろ: `run livedemo now` → るんliveでもnow (run まで「るん」になる)
    - 大文字で始まる語が、空白か `-` で続く形: `New Livedemo Available` → New LiveでもAvailable、`New-Livedemo` → New-Liveでも
  - 直し方: その場で F10 を押せば英字に戻る。覚えないので、次も F10 が要る。`live demo`・`live-demo`・`liveDemo` は今までどおり英字。
- **案 B**
  - 得: いま正しい英字が、ほとんど減らない (98 → 92、頭が大文字なら 139 → 132)。英文もほとんど崩れない。崩れるのは、名前をくっつけた綴り (`pythondemo is ready`) と、大文字で始まる語が続く形 (`New Livedemo Available`・`New-Livedemo`。案 A と同じ)。
  - 損: 「webまで」「serverでも」「releaseまで」は直らない。名前でも、固有名詞の一覧に無く、頭だけ大文字のもの (`Mac`・`Gmail`・`Honda`) と、小文字の `pdf`・`url` は直らない。前の語によって出方が変わるので、覚えにくい。
- **案 C**
  - 得: ため・だめ・用・版 まで直る。本家の読み方に近い。
  - 損: `darkmode`・`userdata`・`filesize` のような、いま正しい英語が大きく崩れる。すすめない。

案 B の「名前」は、大文字が途中にある語 (PDF・iPhone)、数字を含む語 (win11・GPT-4)、固有名詞の一覧にある語 (小文字の zoom・python も)、大文字で始まる語が続いた名前 (Visual Studio Code)、拡張子つきの名前 (readme.md)。

**選び方**: 直る数を取るなら A、いま正しい英字を減らさないことを取るなら B。**A をすすめる**。
1. いまの Meltype も、`made`・`demo` だけを打てば日本語、続けて打っても日本語と読む。英単語のすぐ後ろで止めたときだけが、食い違っている。
2. 実際の文で直る数が、A のほうがずっと多い。このリポジトリの文書で、英字の語 + でも・まで・ごと が文節の終わりに来る 289 か所を打つと、正しくなるのは、いま 27、A で 248、B で 138。A だけが直すのは main・Mac・fork・Space・Enter など。`livedemo` のような綴りは、文書にもコードにも 1 つも無かった (辞書・正解表・テストを除く)。普段の文章で同じかは、確かめていない。
3. A で崩れる綴りは、後ろに を・は などを続けた形では、いまも崩れている (`livedemowo` → liveでもを)。新しく失うのは打ち終えた形で、小文字なら 98 のうち 53、頭が大文字なら 139 のうち 69。
4. 本家の読み方も、A の側 (`PDFmade` → PDFまで、`livedemo` → liveでも)。

2 つの英単語をくっつけた綴りや、短い英文を、日本語入力のまま打つことが多いなら B。

**直るまでの避け方**
- 続けて打ってから変換する (`webmadeokuru` + Space → webまで送る)。すぐ後ろに 、 や ？ を打っても、かなになる。
- **F6 で直さない**。前の英単語までかなになり (`iphonemade` + F6 → いpほねまで)、その英単語を日本語と覚える。次から `iphonewo` が「いphoneを」になる (K73)。もう覚えたときは、「設定・辞書…」の「学習した語」から消せる。

## 背景 (誰が、何に困っているか)
- 文節ごとに Space で変換する人。「PDFまで」「iPhoneでも」が、英字と空白で確定する。
- 利用者からの報告は見つかっていない (Issue と `docs/voice/` を探した)。2026-10-30 に、リョウさんが実機で `pptdemo` が「pptでも」にならないのを確かめている (`docs/IMPROVEMENT_PLAN.md` の W18)。
- 英単語を辞書に足すたびに、この症状が「前からある限界」として残ってきた: `pragmamade` (要件 012)・`hostnamemade` (121)・`hwinfomade` (127)・`memo.txtmade` (137)・`adtechmade` (`KNOWN_LIMITS.md` の K88)・`windowsdemo` (133 の非目標)。W18 で `ppt`・`ffmpeg` を辞書に足さなかった理由の 1 つも、これだった。

## 今の動き (main `d8fc7114`)
製品の本体と変換エンジンを、**入力欄を通さずに**動かして見た。**実機の入力欄では未確認**。既定の設定と、リョウさんの設定とデータの写し (ライブ変換・Zenzai・学習 ON) の両方で見た。表は既定の設定のもの。

| 打鍵 | いま | 案 A の試作 |
|---|---|---|
| `PDFmade` Enter | PDFmade | PDFまで |
| `PDFmade` Space Enter | 「PDFmade 」で確定し、Enter はアプリに渡る | PDFまで (変換が始まり、Enter で確定) |
| `Googlekana` Space Enter | 同じ | Googleかな |
| `releasegoto` Space Enter | 同じ | release毎 (学習の入った写しでは releaseごと) |
| `Zoom` Enter `made` Space Enter | 「Zoommade 」で確定し、Enter はアプリに渡る | Zoomまで |
| `iPhone15made`・`step3kara` Space Enter | 英字と空白で確定 | iPhone15まで・step3から |
| `webmadeokuru` Space Enter (続けて打つ) | webまで送る | 同じ |
| `Zoom` Enter `made` Enter `yomu` Enter | Zoomまでよむ (確定した made を書き直す) | 同じ |
| `Zoom` Enter Enter (改行) `demo` Enter | 次の行に demo | 同じ |
| `this is a demo` (空白で区切る) Enter | this is a demo | 同じ |

続けて打った形は、かなは正しくても、変換エンジンが別の漢字を選ぶことがある (既定の設定の `PDFmadeyomu` は「PDF間で読む」。Zenzai ON の写しでは「PDFまで読む」)。前からの動きで、案 A でも同じ。

`demo` を日本語と覚えた人は、でも だけは今も正しく出る。代わりに、英文の demo も「でも」になる (`this is a demo` → this is a でも)。

### 原因 (コードで確かめた。行番号は `d8fc7114` の `src/Meltype.Core/Composition/CompositionDetector.cs`)
- 1528〜1554 行。英語とも日本語とも読める語は、前が英語なら +1、後ろが日本語なら −1 と数え、1 点以上なら英語にする。`PDF|made` は +1 で英語、`PDF|made|yomu` は 0 で日本語になる。英文の `I made` と、空白なしの `PDFmade` を区別していない。
- 数字で終わる名前は、別の決まり (`AlphanumericSuffixEnd`、2459 行)。`win11pro`・`part1026beta` のために、後ろが英単語なら英字にする。例外は、助詞 10 個 (の・が・を・に・で・と・は・も・わ・へ) で始まるときだけ。`kara`・`dane` は macOS のスペルチェッカーだけが英単語と答えるので、Core のテストでは起きない。
- 同じ直し方の前例: 数字 + 単位の後ろの made・demo・goto (要件 133 の `IsKanaWordAfterUnit`) と、英単語の後ろの して・した (`IsSuruForm`)。
- 本家 (meltype/Meltype): 日英の分け方が違う。手元の写し (`551583cf`、2026-12-13) を判定だけで動かすと、`PDFmade` → PDFまで、`livedemo` → liveでも、`custommade` → customまで、`childnode` → childので、`darkmode` → darkもで。案 C に近い。

## どれくらい起きるか
macOS のスペルチェッカーの本物の答えを、Core のテスト用キーボードにつないで測った (変換エンジンは通していない)。477 語は、名前 180 (Zoom・PDF)・小文字で打った名前 69 (zoom)・一般の語 174 (server・release)・一覧に無い語 54 (ppt・obs)。数字は「正しい / 英字のまま / ほか」。

| 打ち方 (5 つの語尾。2,385 通り) | いま | 案 A | 案 B | 案 C |
|---|---|---|---|---|
| Enter・Space (どちらも同じ数) | 11 / 2,213 / 161 | 2,208 / 19 / 158 | 1,203 / 1,024 / 158 | 2,208 / 19 / 158 |
| 語を確定してから語尾を打って Enter・Space | 5 / 2,280 / 100 | 2,285 / 0 / 100 | 1,235 / 1,050 / 100 | 2,285 / 0 / 100 |

- 語尾ごとの差はほとんど無い。英字のまま残る数は、477 語のうち まで 440・でも 445・かな 441・ごと 443・だし 444 (ので は 444)。
- 「ほか」は、前の語のほうが崩れる形 (`youtubemade` → ようつべまで)。原因が別で、どの案でもほとんど変わらない (減る 3 通りは、minimum 7 の `stdemo` と同じ原因のもの)。
- 続けて `yomu` か 、 を打った形は、いまも正しい (477 語から 3 語に 1 つ取った 159 語 × 5 語尾 = 795 通りのうち、どちらも 742)。
- 数字で終わる名前 50 × 6 語尾 (まで・かな・ごと・だし・から・だね) = 300 通り: いま 264 が英字のまま。案 A・B・C で 0。
- 自動判定の強さが「慎重」なら、いまもほぼ出ない (同じ 795 通りのうち 8)。ただし、数字で終わる名前では 300 通りのうち 258 が残る。「積極的」は「標準」と同じ。
- 使う場面: このリポジトリの文書 (日本語 約 108 万字) で、英字の語のすぐ後ろ (空白をはさむ形も) に来る日本語 28,980 か所を数えた。でも 252・まで 33・ごと 4 が、文節の終わりだった。3,700 字に 1 回ほど。かな・だし は 0 (会話の文は入っていない)。

## 英字のまま残すのが正しい形
2 つの英単語をくっつけた綴り 146 (`〜made` 30・`〜demo` 48・`〜node` 50・`〜kana` 12 など。作った標本) を打って、文がそのまま残る数。太字は、いまより 10 以上減る所。

| 打つ場面 | いま | 案 A | 案 B | 案 C |
|---|---|---|---|---|
| その語だけ (`livedemo`)。ターミナルなどでも同じ | 98 | **45** | 92 | **5** |
| その語だけ、頭が大文字 (`Livedemo`) | 139 | **70** | 132 | **23** |
| 英文の頭 (`livedemo is ready`) | 99 | **46** | 93 | **6** |
| 英文の頭、頭が大文字 (`Livedemo is ready`) | 139 | **70** | 132 | **23** |
| 英単語 1 つの後ろ (`run livedemo now`) | 94 | **43** | 89 | **6** |
| 英文の途中 (`the livedemo is ready`・`this is a livedemo of it`) | 99・104 | 99・104 | 99・104 | 99・104 |
| 英文の途中、頭が大文字 (`the Livedemo is ready`・`I like Livedemo things`) | 139 | 132 | 132 | 130 |
| 大文字で始まる語が、空白か `-` で続く (`New Livedemo Available`・`New-Livedemo`) | 139・138 | **70** | **70** | **23** |
| URL の中・小文字だけのパス (`docs/livedemo`)・大文字を含むパス (`Documents/livedemo`) | 144・98・98 | 減らない | 減らない | 減らない |
| パスの中で、頭が大文字 (`src/Livedemo`) | 138 | 132 | 132 | 130 |
| ターミナルなどで、コマンドの後ろ (`cd livedemo`・`docker run livedemo`) | 99・104 | 99・104 | 99・104 | 99・104 |
| 同じく、頭が大文字 (`cd Livedemo`) | 139 | 132 | 132 | 130 |
| 後ろに を を続ける (`livedemowo`) | 5 | 4 | 4 | 4 |

- 実装のときに足して数えた場面 (いま → 案 A): 点でつないだ名前 (`com.example.livedemo`) 144 → 133、文の区切りの後ろ (`I love Google. Livedemo is ready`) 139 → 132、数字や記号の入った英文 (`In 2026, livedemo is ready`) 99 → 46。
- 「英文の途中」は、英単語が 2 つ以上続いた後か、the・a・my などの後ろ。`go to`・`no`・`new` の後ろは、いまの Meltype が英文と見ないので (to は「と」になる)、英単語 1 つの後ろと同じに崩れる。
- 案 A で失う 53 の例: custommade・tailormade・selfmade・livedemo・webdemo・pythondemo・chatdemo。
- `handmade`・`Handmade`・`Homemade` のように、つなげて 1 語の英単語になるものは残る (同梱の一覧か、macOS のスペルチェッカーが知っている語)。小文字の `homemade` は、別の原因で今も「ほめまで」になる。
- いまも 48 は崩れている (`gamedemo` → がめでも、`inode` → いので)。
- どうしても残したい 1 語は、データフォルダー (`~/Library/Application Support/Meltype/`) の `dictionaries/english.txt` に書けば、英字のまま残る (反映には Meltype の再起動が要る)。`livedemowo` も livedemoを になる。

## minimum の要件 (これだけは満たす。案 A の場合)
実装する人向けの細かい決まり。案を選ぶときは、上の表だけでよい。
1. 英単語・名前・拡張子のすぐ後ろ (前の文字が英字か数字) の `made`・`demo`・`kana`・`goto`・`dashi` は、まで・でも・かな・ごと・だし と読む。Enter でも Space でも。下の 4・5 を除く。
2. 数字で終わる名前 (`iPhone15`・`GPT-4`・`PR#123`) の後ろでは、`kara`・`dane` も から・だね と読む。
3. 語を確定した、そのすぐ後ろでも同じ (`Zoom` Enter `made`)。コード系アプリでは働かせない (Terminal.app は Enter を IME に渡さないので、前の行の語とつながって見える)。
4. 次は、いつも今までどおり。
   - 英字と覚えた語 (日本語の後ろで覚えたものも)。つなげて 1 語の英単語 (`Handmade`。同梱の一覧か、macOS のスペルチェッカーが知っている語)。英文でしか使わない語のすぐ後ろ (`mydemo`・`thisdemo`・`itmade`)。
   - URL・メールアドレス・ハッシュタグ (`#livedemo`) の中。途中で確定しても同じ (`https://example.com/` Enter `livedemo`)。
5. 英語の綴りが続きやすい所では、前の語が**名前とはっきり分かる**ときだけ日本語にする。
   - 英語の綴りが続きやすい所: 英文の途中 (英単語が 2 つ以上続いて空白で終わった後か、the・a・my などと空白の後ろ)、`-` でつないだ名前、パスの中、コード系アプリのコマンドの後ろ、点でつないだ名前 (`com.example.web`。拡張子・ドメイン・番号の後ろは名前とみる)。
   - 名前とはっきり分かる語: 途中に大文字がある (`PDF`・`iPhone`)、大文字で始まる固有名詞 (`Zoom`)、拡張子つき (`readme.md`)、大文字で始まる語が続いた名前 (`Visual Studio Code`・`Hello-Work`)、大文字のある語 + `-` + 数字 (`GPT-4`)。`e-mail` のような、`-` の入った決まった語も。
   - 例: `Visual Studio Codemade` → Codeまで、`open PDFmade` → PDFまで。`I like selfmade things`・`The Livedemo is ready`・`my-livedemo`・`src/Livedemo`・`cd livedemo`・`git clone githubdemo` は英字のまま。
6. 上の 5 語と から・だね は、英単語のすぐ後ろで英字に直しても覚えない。F10 (Space の後も)、確定した直後の F10、変換の候補から英字を選ぶ、のどれでも。覚えると、`asitamade` が「あしたmade」になる。英単語の後ろでない所では、今までどおり覚える。
7. `testdemo`・`postdemo` も testでも・postでも にする (macOS のスペルチェッカーが `stdemo` を英単語と答えるので、test を捨てて全体を英字にしている)。英単語が 2 つ以上続いた後と、コマンドの後ろを除く。案 B なら、7 は要らない。
8. 続けて打った形 (7 を除く)、日本語だけの入力、設定・学習データの形式、Swift は変えない。

### 実装で足した決まり (2026-12-27。案 A の中身は同じ。試作で見ていなかった道を、上の決まりにそろえた)
- 確定した でも・まで を、次に確定した英単語に合わせて demo・made に書き戻さない: `Zoom` Enter `demo` Enter `Google` Enter → ZoomでもGoogle (いまは ZoomdemoGoogle)。確定した後に文脈で直す働き (確定し直し) が、せっかく日本語にした でも を英字に戻していた。日本語の後ろの でも (`kyouha` Enter `demo` Enter `Google` → きょうはdemoGoogle) は、前からある別の動きなので変えない。
- ローマ字の文を選んで再変換 (Shift+Space) するときも同じ: `webmade okuru` → webまで送る。ただし、前の語が何かまでは渡らないので、英単語の後ろの語は、名前とはっきり分かるときだけ。英文 (`I bought a custommade table`) は、いまと同じで候補を出さない。
- 1 音確定 (ATOK スタイルの Shift+↓) の後と、判定の強さ「手動」の Tab の提案 (`webdemo` + Tab → webでも) も同じ。

## 非目標 (今回はやらない)
- **ので (`node`)**: 英語の名詞のすぐ後ろでは「なので」が普通で、`PDFnanode` は今も正しい。「PDFので」と打ち終える形は、上の文書で 5 か所だけ。`childnode`・`rootnode` など 41 の綴りを残すほうを取る。
- **版 (`ban`)・用 (`you`)・ため・だめ**: 同じ原因。版 は上の文書で 546 か所と、でも より多い。ただし起きるのは、最後の ん を `n` 1 回で打つ人だけ (`Macban` は残る。`Macbann` は Macばん)。用 は、前の語の最後の子音と `yo` がくっつく崩れ (`windowsyou` → windowしょう) も混ざる。次の要件の候補。
- **minimum 5 のために残る、自然な日本語**: 小文字で打った製品名 (`visual studio codemade`)、`/` でつないだ小文字の語 (`html/cssmade`・`word/exceldemo`) と `Windows/Macmade`、一覧に無い `-` の語 (`front-endmade`・`gpt-4made`)、コマンドの後ろの一般の語 (`git pushmade`)、the・my や英文の後ろの、はっきりしない名前 (`my win11kara`・`I use Macmade`)。今のまま英字。
- **から も英字のまま残る名前**: `ThinkPadmade`・`Tanakamade`・`Type-Cmade`・`Bmade`。まで に限らず、大文字で始まる語の区切り方 (K05) の問題。
- **一覧に無い語の一部**: `ffmpegkana`・`vrewdashi` (まで・でも は直る)、`descriptmade`・`davincidemo`。`PayPaykana`・`WordPresskana`・`htmlkana`・`sqlkana` も。案 A で英字のまま残る 19 通りは、これ。
- **前の語のほうが崩れる形**: `youtubemade` → ようつべまで。`youtubekara`・`adobedake`・`safarinado` も同じで、まで に限らない。別の不具合。`memo.txtmade` は「めも。txtまで」と、語尾だけ直る。
- 大文字で始まる語 + か・だ・ね・よ (`Zoomda`・`PDFka`): 「大文字で始めた語は英語」(K05) の決まり。
- 空白をはさむ形 (`PDF made`): `I made` と区別できない。
- ドメイン + まで (`github.commade`): 2026-10-11 に英字のままと決めた形。でも・ごと などは日本語になる (`example.comdemo` → example.comでも)。
- 数字 + 1 文字の単位 (`4Kmade`・`100mmade`): 要件 146 (1 文字の単位) の範囲。
- までの (`PDFmadeno`) の打ち終わりの表示: 要件 143 の範囲。

## 受け入れる変化 (案 A の場合)
- くっつけた綴りが、上の表の太字の所で、かなになる。英文の頭と、英単語 1 つの後ろでは、空白が消えて前後の語も変わる: `livedemo video` → liveでもvideo、`run livedemo now` → るんliveでもnow、`a tailormade suit` → あtailorまでsuit (`a` を確定した時点では「あ」なので、英文と分からない)、`go to webdemo` → ごとwebでも。
- 英文の途中でも、くっつけた綴りの真ん中で確定すると守られない: `I like live` Enter `demo` → I like liveでも。
- 英文の途中とコマンドの後ろでも、名前とはっきり分かる語はかなになる: `I use Pythondemo today` → I use Pythonでもtoday、`cd Dockerdemo` → cd Dockerでも、`mkdir UIdemo` → mkdir UIでも。
- 大文字で始まる語が続く英文 (見出しの形): `New Livedemo Available` → New LiveでもAvailable、`Check Livedemo Now` → Check LiveでもNow。`-` でつないだ形も同じ (パスとコマンドの後ろでも): `New-Livedemo` → New-Liveでも。`Visual Studio Code`・`Claude Code` のような製品名と、形だけでは区別できない。
- `testdemopage`・`the testdemopage` → testでもぱげ (ほかの語では、いまもこうなる: `webdemopage` → webでもぱげ)。`letsgoto` → letsごと。
- `play 60fpsdemo` → play 60fpsでも (要件 133 では英字のままにした形。英単語 1 つの後ろだけ変わり、`ffmpeg -r 60fpsdemo` は変わらない)。
- F10 で英字に戻しても覚えないので、同じ綴りは毎回 F10 が要る。
- くっつけた綴りを途中で確定すると、次に英単語を確定しても英字に戻らない: `live` Enter `demo` Enter `Google` → liveでもGoogle (いまは livedemoGoogle)。
- 数字や記号の語をはさんだ英文は、英文の途中と見ない (前からの限界): `In 2026, livedemo is ready` → In 2026, liveでもis ready。
- the・my などの後ろで、綴りの前に記号が付いた形: `the key=livedemo is ready` → the key=liveでもis ready。
- 数字で終わる語 + Space + `made`: 英文の `iPhone15 made in China` は、いまの「iPhone15made in China」(空白が消える) から「iPhone15までいんChina」になる。どちらも正しくない。
- 長い URL を途中で確定して、続きを打つ形: 直前の文字は 20 文字までしか見ないので、URL と分からなくなる。`https://github.com/whitewater/iPhone` Enter `demo` → …iPhoneでも (名前とはっきり分かる語の後ろだけ)。
- 点でつないだ名前でも、最後の綴りが拡張子と同じか、知らない語なら、拡張子とみてかなになる: `com.example.appdemo` → com.example.appでも。
- ローマ字の文の再変換で、2 文字の語か `-` の入った語 + made があると、英文でも候補が出る: `usmade shoes are nice` → usまで shoes are nice (Esc で元に戻る)。
- 打っている途中で、`webdemon` のような綴りが一瞬「webでも」と見える。
- かなで見えるので、BackSpace は 1 文字でなく 1 音ずつ消える (から・だけ と同じ)。
- 要件 133 で崩れるのを受け入れた `1tbramdemo`・`3dlistmade` は、1tbramでも・3dlistまで に戻る。非目標にした `16gbramdemo`・`RAM16GBmade` も、16gbramでも・RAM16GBまで になる。
- 今あるテスト `P46_41_Adtech_FollowedByEnglishLookingWord_KnownLimit` の期待を 1 つ変える (`adtechmade` → adtechまで。直ったら変える、と書いてある)。同じテストの `adtechhanami`・`adtechhaha` は、限界のまま残る。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/KanaAfterEnglish147Tests.cs` に 14 件 (下書きの 11 件に、「実装で足した決まり」の 3 件を足した)。main で 13 件が赤、1 件は守り。この版で 14 件とも緑。区間分けの覚えの鍵の 1 件 (`SegmentsCacheKey111Tests`) も足した。
  - 英単語 15 × 語尾 5 が、表示・Enter とも日本語で、Space で変換が始まる。語を確定した後ろ・数字で終わる名前・3 語の製品名も。
  - 打ち終わりの読み方が、`yomu` を続けたときと同じ。
  - minimum 4・5 の英字 (辞書の 1 語・英文の頭と途中・URL・パス・記号・コマンドの後ろ・覚えた語) が変わらない。
  - 英字に直しても覚えない (F10・Space の後の F10・確定した直後の F10・候補から選ぶ 2 通り。その後の `sakanademo` が さかなでも)。英単語の後ろでない `demo` は、今までどおり 2 回で覚える。
- [x] 正解表: `eval/cases/kana-after-english-147.tsv` に 47 行 (main で外れる 24 行と、守り 23 行。外れる 24 のうち 2 行は、受け入れる変化)。この版で 47 行とも当たる。`#` で始まる打鍵は読み飛ばされるので、ハッシュタグはテストで見る。
  ```
  PDFmade	PDFまで	full	要件 147 (直す)
  iPhone15made	iPhone15まで	full	要件 147 (直す: 数字で終わる名前)
  made	まで	full	要件 147 (直す: 確定した語のすぐ後ろ)	"Zoom"
  Homemade cookies	Homemade cookies	full	要件 147 (守る: 英文の頭)
  The Livedemo is ready	The Livedemo is ready	full	要件 147 (守る: 英文の途中。頭が大文字)
  ```
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過 (上の 1 件の期待を変えた後)、`tools/boundary-sweep.sh` の full で日本語・英語の損失 0。品質テストの出力は main と全文同じ。
- [x] 前後の比較 (道具と一覧は共有メモの `147-tools/`)。どれも、上の表の案 A の列と同じ数だった
  - `lists/F1.txt` を打って `an10.py` で数え、Enter の正しい数が 2,385 通りのうち 2,208 以上。
  - `lists/KD.txt` の 20 の場面 (コマンドの後ろなどは、一覧の印でコード系アプリになる) を `an9.py` で数え、どの場面も、残る数が上の表の案 A より減らない。
  - `lists/K2.txt` で、英字で残る数が 114 のうち 90 以上。
  - `mk7.py` で作る日本語だけの入力 117,212 通りで、いま正しいものが崩れる数が 0。
- [x] 足した条件を 1 つずつ外した写しで、テストか正解表が必ず落ちる。74 通りすべてで落ちた。はじめは 8 通りが落ちず、要らない条件 2 つを消し、テストを足した。
- [x] 文書: `docs/KNOWN_LIMITS.md` に、残る形 (ので・版・用・一覧に無い語 + かな) と、くっつけた綴りの損を 1 行 (K125) 足し、K88 の (2) を `adtechmade` だけ直す。`docs/AGENT_STATE.md`。`docs/USAGE.md` にも、くっつけた綴りと「覚えない」ことを短く書いた。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
ライブ変換は ON (既定)。「→」の左を打って、右の表示を見る。確定と書いた項目のほかは、見終わったら Esc で消す (学習を増やさないため)。

直ったこと (いまは英字のまま)
- [x] テキストエディット: `PDFmade` + Space → PDFまで のまま変換の形。Enter で確定
- [x] テキストエディット: `Googlekana` → Googleかな、`projectgoto` → projectごと、`iPhonedashi` → iPhoneだし
- [x] テキストエディット: `Zoom` Enter `demo` Enter → Zoomでも。続けて `Google` Enter → ZoomでもGoogle (でも が demo に戻らない)
- [x] テキストエディット: `iPhone15kara` → iPhone15から
- [ ] Safari の入力欄: `webmade` + Space → webまで (2026-12-28: webまで と出たが、Space の変換をはさまずに確定していた。下の結果)
- [x] ターミナル (かなキーを押してから): `open PDFmade` → PDFまで

損 (案 A で受け入れた変化。見え方が許せるかを見る)
- [x] テキストエディット: `livedemo` + Space → liveでも (変換の形)。F10 で livedemo に戻り、Enter で確定
- [x] テキストエディット: `Livedemo` → Liveでも
- [x] テキストエディット: `livedemo` Space `is` → 「liveでも」が確定して、空白が入らない (2026-12-28: 「変換後も続けて入力」が ON なので、確定せずに `liveでもいs` と続いた。空白は入らない)

変わらないこと (直す前と同じ)
- [x] テキストエディット: `I made it`・`Homemade cookies`・`the custommade one`・`The Livedemo is ready` → 打ったまま
- [x] テキストエディット: `live-demo`・`childnode`・`#livedemo` → 打ったまま
- [x] ターミナル: `cd livedemo` → 打ったまま (2026-12-28: `cd fontmade` に替えて確認。下の結果)

実機の結果 (2026-12-28): 期待と違う字は無かった。
- テキストエディットの項目は、AI の画面操作 (リョウさんのデータの写し、main 45aa62b4 の版)。普段の設定 (Zenzai ON)。リョウさんは `demo` を日本語と覚えているので、写しからその覚えを外して打った。
- Safari とターミナルは、リョウさんの手打ち (普段のデータ)。返事は「期待通りの結果です」。Safari は main 4a35414e の版、ターミナルの 2 つは、補助アプリ連携を足した版 (45aa62b4 が元) で打たれていた (IME のログの時刻)。`cd livedemo` は、`demo` の覚えで答えが変わるので `cd fontmade` に替えた。
- Safari の `webmade` は、IME のログでは、7 打鍵 (文字の数と同じ) のすぐ後に確定していて、Space で変換の形になった跡が無い。ライブ変換の字が同じなので、見える字では区別できない。Safari での Space の変換は未確認。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 日本語だけの入力で、いま正しい確定が変わったとき。
- 英字の損が、上の表の案 A の列より増えるとき。
- 「受け入れる変化」に無い型で、いま正しい英字が崩れる形が見つかり、minimum 5 に条件を 2 つ以上足さないと守れないとき (継ぎ足しをやめて、案 B にするかを聞く)。
- 要件 143 が先に入り、英単語 + での の決まりと合わなくなったとき。実装どうしを合わせた写しで、Core のテストが全部通ることを確かめた (1908/1908)。同じ関数に引数を 1 つずつ、同じ場所に条件を 1 つずつ足すので 5 つのファイルでぶつかるが、どこも両方を残せばよい。後から入れるほうが合わせる。

## 測った結果 (査読の指摘を直し、main (要件 143・145・148) を取り込んだ版)
- はじめの実装 (5991e4ea) は、試作と打鍵 97,428 通りで 1 つずつ比べた。違ったのは「実装で足した決まり」の書き戻しの 10 通りだけ。その後、査読の指摘で点の後ろ・文の区切りの後ろ・日付の後ろなどを直した。
- 変えた所: 判定は新しいファイル `CompositionDetector.KanaAfterEnglish.cs`。`CompositionDetector.cs` (呼ぶ所)・`CompositionText.cs` (直前の文字列を渡す・覚えの鍵)・`CompositionController.cs` (覚えない・書き戻さない)。
- 回帰ゲート: broken 0 / fixed 24 (足した行。1872/1973)。Core のテスト: 1926/1926 (main 89c317dc は 1911)。
- 要件 148 (〜んって・〜んっす) と重なる打鍵 18,900 通り (`sumimasentteiPhonedemo`・`Zoom` Enter `made` Enter `sumimasentte` など): 147 だけ・148 だけ・両方の 3 つを比べた。片方の直しが消えたのは 2 通り (`raycastdemonssu`・`raycastdemonssuyo`。148 だけでも「rayかstdemoんっす」と崩れる) だけ。
- `tools/boundary-sweep.sh` の full: 684,772 入力で、日本語の損失 0・英語の損失 0。その他の変化 150 は、どれも打ち間違いの後ろの でも などが、英字からかなになったもの (`indexdemo` → indexでも)。
- 日本語だけの入力 117,212 通り (よく使う語 × 6 語尾、4 つの打ち方): いま正しいものが崩れた数 0。英単語が混ざる文 39,874 通りで変わったのは、狙った語尾だけ。
- 空白・`-`・`_`・大文字で区切った英文 7,200 通り: 変わったのは、語を Enter で確定してから空白を打つ形の 50 だけ。テスト用キーボードが、アプリに渡した空白を覚えないため。製品の経路では変わらない (`Zoom` Enter Space `made` で確かめた)。ターミナルの設定では 0。
- 下書きのときに別の査読員が作った標本 868 通り (人名・地名・型番・複数形・記号入り × 7 語尾): いま正しく日本語になるものが崩れた数 0。

## 測れていないこと
- チェックリストに無い形の、実機の入力欄での表示と変換。
- チャットで、2 回目の Enter が送信になるか。
- 会話の文で、かな・だし をどれくらい使うか。
- `livedemo` のような綴りを、実際にどれくらい打つか。146 の綴りは思いつくものを並べたもので、使う頻度は見ていない。

## 記録 (ループが書く)
- 2026-12-27: 下書き。計測の道具・試作の差分・テストの下書きは、セッションの共有メモ (リポジトリの外) の `147-tools/`。
- 2026-12-27 別のエージェント 2 名の査読 1 周目 (打ち比べと、文書の照合): 止める 4・直す 15。はじめの試作は、`Handmade` を「Handまで」、`docs/` を確定した後ろの `livedemo` を「liveでも」にし、確定した語の後ろで F10 を 2 回使うと `made` を英語と覚えて `asitamade` まで崩していた。英文の途中の損も、文末の形しか数えていなかった。決まりを minimum 4〜7 の形に作り直し、測り直した。
- 2026-12-27 同じ 2 名の査読 2 周目: 止める 1・直す 10。英文の途中で頭が大文字の綴り (`The Livedemo is ready`) が、案 A・B とも崩れ、表には「同じ」と書いていた。`GPT-4` のような名前が、足した条件のせいで直らなくなっていた。「名前とはっきり分かる語」の決め方を 1 つにまとめ (minimum 5)、案 B の「名前」にも同じものを使って、全部測り直した。`go to` の後ろなど、直さずに受け入れる形は「受け入れる変化」に書いた。
- 2026-12-27 同じ 2 名の査読 3 周目と、直した所の確認: 止める 0・直す 9。大文字で始まる語が続く形 (`New Livedemo Available`・`New-Livedemo`) は、製品名と形だけでは区別できないので、条件を足さずに「受け入れる変化」に書いた。すすめる理由の数字 (289 か所) も数え直した。案の選択と承認は、リョウさんの判断待ち。
- 2026-12-27 リョウさん「案Aで承認」。実装した (5991e4ea)。
- 2026-12-27 実装の査読 (差分と要件の照合。別のエージェント): 止める 0・直す 4・任意 9。点でつないだ名前 (`com.example.webdemo`) と、文の区切りの後ろ (`I love Google. Livedemo is ready`) が、要件に無い形で崩れていた。前後に空白を入れる設定のとき、確定直後の F10 で覚えていた。どれも直し、日付の後ろ (`10/5` Enter `made`)・`log-in`・再変換の英文・「判定を調べる」の見本も直した。直した後の再確認は、止める 0・直す 3 (どれも文書の数と説明)。
- 2026-12-27 実装の査読 (自分で標本を作った打ち比べ、約 39 万行。別のエージェント): 止める 0・直す 2・任意 3。`MyHandmade` → MyHandまで と、`It's Livedemo` → It's Liveでも を直した。どちらも今ある条件を狭めただけ。日本語の文は、期待をつけた標本のうち main で正しい 23,813 行で崩れ 0。実物の英文 12,017 行のうち main で打ったまま残る 6,085 行の崩れ 0、実物のコード 9,000 行 (コード系) は違い 0。
- 2026-12-27 PR #161 を作った。実機は未確認。
- 2026-12-27 18:02 main に統合 (2f3ca607)。2026-12-28 8:06 に、main 45aa62b4 の版を普段の IME に入れ (リョウさん「始めてよい」)、実機で 12 項目のうち 11 を確かめた (結果はチェックリストの下)。残りは、Safari での Space の変換。
