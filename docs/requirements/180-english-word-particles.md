---
title: 英単語 + は 以外の助詞 (sedanninaru・bikewo・exammo) を分ける
status: approved   # 2026-12-29 リョウさん「続けてそこも直したいわ」(は のほかの助詞の形が残っている、という報告への返事)
source: 要件 179 の「非目標」に残した形、本家との比較 (2026-12-29)、リョウさんの依頼 (2026-12-29)
scope: core
---

# 180 英単語 + は 以外の助詞 (sedanninaru・bikewo・exammo) を分ける

## 背景 (誰が、何に困っているか)
- 「英単語 + 助詞の組み合わせで本家の精度を超えたい」(リョウさん、2026-12-28)。
- 要件 179 の後の 6 万問 (3,000 語 × 助詞 10 種 × 続きの有無) で、外れは 1,110 問。本家 V1 (`551583cf`) は、そのうち 939 問が当たる。
- 外れの約 7 割は、語が丸ごとかなになる形 (`bikewo` → びけを、`piratega` → ぴらてが)。約 40 語に集まっていた。

## 今の動き (既に分かっていること)
- ローマ字として最後まで読める英単語は、`english-readable.txt` (どこでも英語)・`english-readable-head.txt` (入力の先頭と英語の後ろ。要件 176) に載せた語だけ英語になる。日本語と重なる語は載せていない。
- 最後の子音が助詞の頭と同じだと っ にまとまる (`exammo` → えぁっも)。に・の の前の n は ん + 母音 になる (`lotionni` → ぉちおんい)。
- 打っている間は riotを と見えているのに、Enter で打ち間違いとして直され りとを になる語がある (`riotwo`・`acedwo`)。

## minimum の要件 (これだけは満たす)
1. 新しい一覧 `english-readable-particle.txt` の語は、**入力の先頭 (か英語のすぐ後ろ) で、すぐ後ろに助詞が続くときだけ**英語にする。語だけ (`bike`)、日本語の後ろ (`kyounobikewo`)、助詞でない続きの前 (`imagenzai`) は今までどおりかな。
2. 一覧に入れるのは、読みが日本語の語にならず、語 + 助詞 の綴りも日本語になりにくい語だけ。
3. 綴りの頭が助詞に読める語 (`gate` = が手、`note` = の手、`noun` = の運、`dean` = で案 など全部) は、日本語や英語を確定したすぐ後ろでは英語にしない (彼 → `gateniireta` = が手に入れた)。
4. m + も、w + を、t + と、d + で、k + から (入力の先頭だけ)、n + に・の (5 文字以上の語と、l を含む 4 文字の語) の、子音がくっつく形を分ける。
5. 入力の先頭の 4 文字以上の英単語 + 助詞 が英字に見えているなら、確定で打ち間違いとして直さない。

## 非目標 (今回はやらない)
- 日本語とも読める語を文脈で決めること。一覧に入れなかった語の例: `sake`・`hide`・`date`・`shin`・`china`・`sage`・`papa`・`shake`・`roman`・`waken`・`maria`・`raisin` (らいしん = 来診)・`human` (ふまん = 不満)・`demote`・`name`・`hero`・`pure`・`memento`・`site`・`node`・`side`・`iron` (異論)・`home` (褒め)・`suite` (空いて)・`inside` (印紙で)・`urine` (売値)。
- か行を c で打つとよく使う語になるもの (`core` = これ、`care`・`come`・`came`・`cafe`)。
- 日本語の後ろの語 (`kyouhabikewo`)。
- 日本語とも読める綴りの複数形 + は (`sonsha`・`tubasha`・`hiresha`)。

## 残る形
- 日本語とも読める語は、かなのまま (「非目標」の語)。助詞 10 種の 6 万問の外れのうち、多くはこの語。
- 日本語が英単語 + 助詞 になる形 (変換辞書の読みとの総当たりで見つけた、まれな名前・商品名): `sedanmoderu` (セダンモデル) → sedanもでる、`horizonto` (ホリゾント)、`redomondo` (レドモンド)、`goretou` (ゴレ島)、`adorenokuromu` (アドレノクロム)、`resumetorinn`、`risenosutaffu`、`donegarutsui-do` (ドネガルツイード)、`runedekaruto` (ルネ・デカルト)、`ropedebega`、`pinehasu`、`herenosu`、`rotenonn`、`moangawa`、`minionkara-` (ミニオンカラー)、`modemo` (モデモ)、`pogoto`、`notegamiyama`・`sudotoyama` (山の名)。
- 同じくカタカナ語: `infotoppu` (インフォトップ)、`finegann` (フィネガン)、`ninegaidete` (に願い出て)、`meredexisu` (メレディス)、`infonia`、`heredexitari-`。
- `mousegatakai` (もう背が高い)・`mouseto` (申せと)・`tokenwo` (と券を)・`tireto` (散れと)・`cakewosuru` (c で打つ 賭けをする)・`gameni` (がめ煮) は、入力の先頭だけ英字になる。英語としてよく使うので残した。
- 語 + ので は、全部が英字になる (`gamenode`・`imagenode`)。main の `usersnode`・`filenode` と同じで、`node` が英単語のため。
- `ouchde` (おうちで の打ち間違い) → ouchで。main でも打っている間は ouchで と見えていて、確定だけ おうちで だった。
- `riotto` は りおっと → riotと (境界例 light で日本語の損失 1 件に数えられる)。
- 前に確定した文字が分からないアプリでは、`gateniireta` (彼 を確定した続き) が gateにいれた になる。前の行が日本語のときの行頭の `gamewo` は がめを のまま。
- 頭が助詞に読める語 (`token`・`mouse`・`mode`・`note`・`game`・`motion` など) は、**行の頭でだけ**英語になる。日本語や英語の後ろでは今までどおりかな (`accesstokenwo` → accessとけんを、「昨日の」を確定した後の `mouseno` → もうせの。`mouse` だけは要件 182 で直した)。頭が助詞に読めない語 (`machine`・`bike`) は、確定した文字の後ろでも英語になる。
- `infode`・`infodesu` は いんふぉで のまま (インフォデミックを守るため)。
- 打っている途中は `bike` が びけ、助詞を打つと bikeを と変わる。

## 測った結果 (2026-12-29。Core の `--repro`、変換エンジンなし、クラウド。main は a81672f)
| 測ったもの | main | この変更 | 本家 V1 | 本家 V2 |
|---|---|---|---|---|
| 助詞 10 種 (3 万問) | 98.18% | 99.34% | 99.72% | 99.28% |
| 助詞 10 種 + 続きの言葉 (3 万問) | 98.12% | 99.37% | 99.69% | 99.58% |
| 上の問題に無い 3,000 語 × 助詞 10 種 (3 万問) | 96.84% | 97.77% | 97.81% | 測っていない |

- 上の 2 行は、外れを見ながら直した問題。3 行目は同梱の英単語 30,920 語から無作為に選んだ 3,000 語で、直しの途中で 1 回測って外れの例を見ていて、査読の直しの後にも測り直したので、まったく見ていない問題とは言えない。ただし、一覧の語はかなになる 734 語の全部から選んだので、3 行目の語の中にも一覧の語が入っている。
- どの問題でも、main で当たっていて外れた問題は 0。
- 本家 V2 は 419986ef、V1 は 551583cf。V1 の答えは要件 179 と同じ値を使った。
- 守る日本語 (main との比較): 要件 179 で作った約 8.5 万問で変化 0。変換辞書 (mozc の公開辞書。測定だけに使い、リポジトリに入れていない) の読みのうち、一覧の語 + 助詞 で始まるもの全部では、変わったのは「残る形」に書いたもの。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表 `eval/cases/english-particles-180.tsv`、テスト `EnglishParticles180Tests` (直す前は 22 行が外れ)
- [x] 3 万問 2 種と、別の 3,000 語で、main より悪くなった問題 0。別の 3,000 語で main より 0.5 ポイント以上よい
- [x] 守る日本語の総当たりで、崩れは「残る形」に書いたものだけ
- [x] `tools/eval-compare.sh` で broken 0。境界例 light の日本語の損失は「残る形」に書いたものだけ
- [x] Core のテスト全件通過
- [x] 独立した査読で、止める・直すの指摘が 0 → 2 周目は 止める 0・直す 2。2 つとも直した

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] TextEdit: `irongaaru` → 異論がある、`suitemo` → 空いても
- [ ] TextEdit: 「昨日の」を確定してから `mouseno`・`machinede` を打ち、行頭とのちがい (かな / machineで) が気にならない (`mouseno` は要件 182 で直した)
- [x] TextEdit: `sedanninaru` + Enter → sedanになる、`bikewo` + Enter → bikeを、`imageni` → imageに
- [x] TextEdit: 「彼」を確定してから `gateniireta` → が手に入れた
- [x] TextEdit: `gamennniutsuru` → 画面に映る、`siteha` → しては、`sakewonomu` → 酒を飲む
- [ ] TextEdit: `bikewo` をゆっくり打って、びけ → bikeを と変わる見え方が気にならない

実機の結果 (2026-12-30。main a2c6c941、macOS 27.2、ライトモード、テキストエディット、リョウさんのデータの写し、AI の画面操作):
- 印を付けた項目は、書いてあるとおりになった (`suitemo` は 空いても、`gateniireta` は 彼が手に入れた)。
- 「昨日の」の後ろの `mouseno` は 昨日の申せの、`machinede` は 昨日のmachineで。`mouseno` は、まっさらな書類の頭では mouseの になるが (この 1 回だけ、自前の一覧を OFF にして打った)、前の行が日本語だと行の頭でも もうセの になる。「残る形」に書いた `gamewo` と同じ。`mouse` は要件 182 で直した。
- `bike` まで打つと びけ と出て、`bikewo` まで打って Enter で確定すると bikeを (助詞を打った瞬間の表示は見ていない)。見え方が気になるかどうかも、リョウさんの返事待ち。
- 同じ版の `mac/build.sh --no-install` と自己テスト (568・449) も通った。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- よく使う自然な日本語が英字に変わる。

## 記録 (ループが書く)
- 着手: 2026-12-29
- 変えた古い期待: `imagewo`・`menunoupdate`・`devotewo`・`devisewo` (どれも「かなのまま」を限界として固定していた行)。要件 038 で既知の外れとした `gamewohajimeta` も当たるようになった (そのとき問題になった `gamenwomiru`・`gametsui`・`gameru` は変わらないことをテストにした)
- 査読 1 周目: 止める 1 (`suitemo` = 空いても、`irongaaru` = 異論がある、`homenikui` = 褒めにくい、`buttekara` = ぶってから などが英字になる)・直す 6 (助詞から打ち始める続きの表の抜け、残る形の書き漏れ、っと のカタカナ語、テスト・文書の抜け)。一覧から 17 語を外し、表をやめて「頭が助詞に読める語 全部」にした
- 査読 2 周目: 止める 0・直す 2 (`muse`・`bore`・`gone` が動詞の むせ・ぼれ・ごね と同じ読み、頭が助詞に読める語が行頭でしか効かないことの説明)。両方直し、`coke` (こけ)・`cone` (こね) も外した。3 周目は流していない (語を外したのと、文書だけのため)
- 一覧に入れた後で外した語: 査読の 17 語 (`suite`・`butte`・`urine`・`inside`・`iron`・`home`・`onsite`・`daze`・`fore`・`fare`・`boon`・`mange`・`fungi`・`tirade`・`suede`・`wade`・`wane`) と、 `name` (滑川・なめをかく)、`memento` (メメント・モリ)、`hero`・`pure`・`bare`・`sure`・`pain`・`pout`・`bode`・`mime`・`bani`・`pane`・`pare`
