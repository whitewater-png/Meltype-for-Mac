---
title: 日本語のすぐ後ろの .NET の . が句点になる (kore.NETno → これ。NETの)
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-02.md 候補 1)
source: docs/voice/2026-12-02.md 候補 1 (voice/2026-12-02 ブランチ。本家 #2660)
scope: core
---

# 068 日本語のすぐ後ろの .NET の . が句点になる

## 背景 (誰が、何に困っているか)
- 本家 #2660 (2026-12-02) の報告: `imatukutteru.NETnoba-jonntte` と打つと `.` が句点になる。期待は `今作ってる.NETのバージョンって`。
- この fork でも起きる。今の挙動 (Core の `--repro`、main d173ff9、既定の設定、最後のキーは Enter。表示と確定は同じ):

  | 打鍵 | 今の確定 |
  |---|---|
  | `imatukutteru.NETno` | `いまつくってる。NETの` |
  | `kore.NETno` | `これ。NETの` |
  | `imatukutteru.NETnoba-jonntte` | `いまつくってる。NETのばーじょんって` |
  | `kore.NET` | `これ。NET` |
  | `kore.NET8de` | `これ。NET8で` |
  | `C#to.NETno` | `C#と。NETの` |
  | `dotto.NETha` | `どっと。NETは` |
- 崩れない形 (今のまま): 文頭の `.NETno` → `.NETの`、`ASP.NETde` → `ASP.NETで`、`Node.jsde` → `Node.jsで`。

## 今の動き (既に分かっていること)
- `--segments kore.NETno` は `JA:kore. | EN:NET | JA:no`。`NET` は英語の区間だが、`.` は前の日本語の区間に入り、句点になる。
- 文頭の `.` で始まる名前は `CompositionDetector.FindSpans` の「入力の先頭のドットファイル」の規則 (`i == 0` のときだけ) で英字のまま。途中の `.` には使わない (`です。` の `.` を守るため)。
- 文頭の英語の語のすぐ後ろの `.` (`ASP.NETde`・`Cargo.toml`) は、打ったときの規則 (`CompositionText.Append`) と要件 050 の規則で半角。日本語の後ろの `.` を半角にする規則は無い。
- 前に日本語がある英語の語の後ろ・記号の後ろでも崩れる (base の `--repro`): `korehaASP.NETde` → `これはASP。NETで`、`asp.NETno` → `asp。NETの`、`(.NETno` → `(。NETの`、`C#.NETno` → `C#。NETの`、`kore,.NETno` → `これ、。NETの`。これらは今回は直さない (非目標)。
- 正解表・`docs/KNOWN_LIMITS.md` に `.NET` の行は無い。
- 本家 (yksr-melt/Meltype) の扱い: 報告者が PR #2664 を出している (取り込まれたかは未確認)。その PR のコードは読んでいない・写していない (クラウドからは本家に届かない)。

## minimum の要件 (これだけは満たす)
1. 日本語のすぐ後ろ (空白なし) の `.NET` は、`.` を半角のまま残す (`これ.NETの`・`いまつくってる.NETの`)。後ろの助詞・日本語は今までどおり日本語。
   - 規則は「`.` のすぐ前の単位がかな + 大文字の `NET` + 後ろが大文字・`'`・`_` でない」。
2. 文の終わりの `.` → `。` は変えない (`kyouhaiitenki.ashitaha`・`sore.Itsu`・`owari.Next`・`kore.Net`・`kore.PDFwo`)。
3. 打っている間の表示と Enter の確定が同じ。

## 非目標 (今回はやらない)
- `.NET` 以外の `.` で始まる名前 (`.env`・`.gitignore` などが日本語の後ろに来た形)。対象を広げるかは人が決める (元の候補の注記)。
- 後ろに大文字が続く形 (`kore.NETFramework`・`ima.NETCorewo`)。別の語 (`NETWORK`) と見分けられないので、今までどおり句点。
- 文頭の `.NETsugoi` → `。NETすごい` (今も崩れる。文頭のドットファイルの規則の話で、別の要件の候補)。
- 英字の語・記号のすぐ後ろの `.NET` で、今も崩れる形 (`korehaASP.NETde` → `これはASP。NETで`、`C#.NETno` → `C#。NETの`、`(.NETno`・`kore,.NETno`・`kore..NETno`)。査読 1 周目の版は「入力の途中の `.` ならどこでも」でこれらも直していたが、英文の中の名前 (`I use ASP.NET's API` → `I use ASP.NET’sAPI`、`ASP.NET_no` → `ASP.NET＿の`) を壊すと査読 2 周目で分かり、前がかなのときだけに狭めた。別の要件の候補。
- `.NET` の後ろが `'`・`_` の形 (`kore.NET'sno` → `これ。NET'sの`、`kore.NET_no` → `これ。NET_no`)。今のまま。
- 小文字の `.net` (`kore.netno`)。ドメインの `.net` と同じ綴りで、今の規則のまま。
- 漢字の形 (変換エンジンの話。測れない)。

## 受け入れる変化 (人の判断が要る)
- 文の終わりの `.` のすぐ後ろ (空白なし) に、次の文が大文字の `NET` 1 語で始まる形は、句点でなく `.NET` になる (`owatta.NETnohanasi`: 今は `おわった。NETのはなし` → `おわった.NETのはなし`)。`NET` を大文字 3 文字で書く語はほぼ `.NET` なので、こちらを取る。
- `.NET` のすぐ後ろに小文字で続けた英語の語は、`NET` と 1 語にならず、後ろだけで判定される (査読 1 周目で見つかった)。表示と確定は同じ。

  | 打鍵 | 前 (確定) | 後 (確定) |
  |---|---|---|
  | `kore.NETflix` | `これ。NETflix` | `これ.NETfぃx` (悪くなる) |
  | `kore.NETapp` | `これ。NETapp` (表示は `これ。NETあっp`) | `これ.NETあっp` |
  | `kore.NETo` | `これ。NETo` | `これ.NETお` |
  | `kore.NETya` | `これ。NETya` | `これ.NETや` (良くなる) |
  | `kore.NETstandardno` | `これ。んETstandardの` | `これ.NETstandardの` (良くなる) |
  | `kore.NETwork` | `これ。NETwork` | `これ.NETwork` |

  `NET` だけ大文字で `NETflix` と打つ形はまれと見て (推測) 規則を狭めていない。狭める (後ろが英語の語なら規則を使わない) かは人が決める。テスト `Req068_LowercaseEnglishAfterDotNet_AcceptedChange` に今の値を置いた。
- `.` のすぐ前が長音の `ー`・中黒の `・` のときも半角になる (かなの範囲 ぁ〜ー に入るため。査読 3 周目の測定: `kore-.NETno` が `これー。NETの` → `これー.NETの`、`z/.NETno` が `・。NETの` → `・.NETの`。実装者は打っていない)。
- 設定「英語の前後に空白」が ON のとき、`.NET` の前にも空白が入る (査読員 2 人の測定: `kore.NETno` が `これ。NET の` → `これ .NET の`、`C#to.NETno` が `C# と。NET の` → `C# と .NET の`、`kore.NETflix` が `これ。NETflix` → `これ .NETf ぃ x`。実装者は打っていない)。
- 打っている途中の表示: `kore.N`・`kore.NE` までは今までどおり `これ。N`・`これ。NE` で、`T` を打ったところで `これ.NET` に変わる。続けて大文字を打つと (`kore.NETF`) 句点に戻る。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: 新しい表 `eval/cases/dotnet-068.tsv` に次の行を足す。「直す」8 行は実装前は外れ、実装後は当たる。「守る」行は前後とも当たる
  ```
  # 直す
  imatukutteru.NETno	いまつくってる.NETの	full
  kore.NETno	これ.NETの	full
  imatukutteru.NETnoba-jonntte	いまつくってる.NETのばーじょんって	full
  kore.NET	これ.NET	full
  kore.NETde	これ.NETで	full
  kore.NET8de	これ.NET8で	full
  C#to.NETno	C#と.NETの	full
  dotto.NETha	どっと.NETは	full
  # 守る (今の値)
  .NETno	.NETの	full
  ASP.NETde	ASP.NETで	full
  Node.jsde	Node.jsで	full
  oyayubisifuto.kananyu	おやゆびしふと。かなにゅ	full
  kyouhaiitenki.ashitaha	きょうはいいてんき。あしたは	full
  sore.Itsu	それ。Itsu	full
  owari.Next	おわり。Next	full
  kore.Net	これ。Net	full
  kore.NE	これ。NE	full
  kore.PDFwo	これ。PDFを	full
  sore.OKdesu	それ。OKです	full
  kore.NETWORK	これ。NETWORK	full
  kore.NETFramework	これ。NETFramework	full
  # 守る (査読 1 周目で足した)
  ikimasu.NTTno	いきます。NTTの	full
  yatta.NEW	やった。NEW	full
  ikimasu.NECno	いきます。NECの	full
  .NETsugoi	。NETすごい	full
  # 守る (査読 2 周目で足した)
  kore.GETno	これ。GETの	full
  kore.SETde	これ。SETで	full
  I use ASP.NET's API	I use ASP.NET's API	full
  ASP.NET_no	ASP.NET_no	full
  korehaASP.NETde	これはASP。NETで	full
  C#.NETno	C#。NETの	full
  kore.NET'sno	これ。NET'sの	full
  kore.NET_no	これ。NET_no	full
  ```
- [ ] テスト: `src/Meltype.Core.Tests/DotNetAfterJapanese068Tests.cs` に `Req068_...` を足す (要点: 直す形の確定、打っている間の表示 = 確定、守る形。守りのテストは、規則の条件 (大文字 3 文字の NET・後ろが大文字でない) を外した写しで落ちることを確かめる)
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過
- [ ] 判定を変えるので、別エージェントの査読が「かな + `.` + 大文字で始まる語」の境界例を自分で作って base と比べる
- [ ] 文書: `docs/KNOWN_LIMITS.md` は該当の記載なし (確認のみ)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `imatukutteru.NETnoba-jonntte` + Enter → `今作ってる.NETのバージョンって` (漢字はライブ変換の設定と azooKey による。見るのは `.` が半角のまま残ること)
- [ ] TextEdit: `kore.NETno` + Enter → `これ.NETの`。打っている間、`T` を打ったところで `。` が `.` に変わる
- [ ] TextEdit: `kyouhaiitenki.ashitaha` + Enter → `今日はいい天気。明日は` (句点のまま。漢字は設定による)
- [ ] ターミナル (zsh): `kore.NETno` + Enter → `これ.NETの`
- [ ] Safari のフォーム: `C#to.NETno` + Enter → `C#と.NETの`
- [ ] TextEdit: `I use ASP.NET's API` + Enter → そのまま (英文は変わらない)
- [ ] TextEdit: Space で変換したとき、`.NET` が候補や文節の区切りで崩れないか (変換エンジンに渡る形は Core では測れない)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 文の終わりの `.` (守る行) が、規則の狭め方で守れない。

## 記録 (ループが書く)
- 2026-12-03 定期タスクが docs/voice/2026-12-02.md の候補 1 から立てた。候補 2 (`zenz`) は、辞書に足すと `zenzrn` → `ぜんぜん` の打ち間違いの補正が効かなくなり (試して確かめた。007・012 と同じ型)、`zenz` 単独の表示も `ぜんz` のまま残るので選ばなかった。候補 3 (学習の効き方) は fork で起きるかが未確認で、完成を機械で判定できないので選ばなかった。
- 2026-12-03 実装 (ブランチ req/068-dotnet-after-japanese、PR https://github.com/whitewater-png/Meltype-for-Mac/pull/64)。実装の周回 3 (1 周目の版 → 査読 1 周目の直し → 査読 2 周目の直しで規則を狭めた)。実装は定期タスクのセッションが直接行い (上位のモデル)、査読は別エージェント 3 回 (毎回別の査読員)。所要時間は約 1 時間 40 分 (目安。時刻は記録していない)。
- 手戻りの原因: (1) 規則の「前が日本語」の条件を、12 入力で差が出なかったので外し、英文の `I use ASP.NET's API` を壊した (査読 2 周目が見つけた。`docs/LESSONS.md` 2026-12-03)。(2) 守りのテストが N・E・T の比較を 1 つずつ外す改造で落ちなかった (査読 1・2 周目)。
- 数字: Core 1418/1418 (base 1414 + 4。スキップ 8 行)、正解表 `eval/cases/dotnet-068.tsv` 33 行 (base 25/33 → 33/33)、eval-compare broken 0 / fixed 8、品質テスト base と同じ、境界例 light 35,862 入力で変化 0、査読の自作の境界例は 3 周目の版で 182 入力 (変わるのは かな + `.NET` の形だけ)。
- Mac 実機は未確認。
