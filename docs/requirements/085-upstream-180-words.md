---
title: 本家 v1.8.0 の辞書追加を、Mac で安全だと測れた語だけ取り込む
status: draft   # draft | approved | done。approved にするのは人
source: 本家 (yksr-melt/Meltype) v1.8.0 の辞書追加 PR #2497・#2495・#2770・#2791・#2622・#2540・#2846・#2873・#2314・#2354・#2773 (本家 v1.8.0 との精査)
scope: dictionary   # dictionaries/*.txt と正解のテストだけ。製品のコードは変えない
---

# 085 本家 v1.8.0 の辞書追加の取り込み

## 背景 (誰が、何に困っているか)
- 本家が 2026-12-08 に v1.8.0 を出した。辞書の追加 PR の語のうち、Mac 版で外れて本家で当たるものがある。
- 例 (Mac `--repro`、取り込み前): `cos` → `こs`、`zenz` → `ぜんz`、`zenzwotukau` → `ぜんじをつかう`、`korehangrok` → `これはんgrok`、`autoremove` → `あうとremove`、`sorehawikininotteru` → `それはうぃきにのってる`。
- 本家は Mozc + 新しい Core、Mac 版は azooKey + 分岐した古い Core。差分はそのまま当たらないので、語ごとに Mac で打って確かめ、安全だと測れたものだけを足した。

## 今の動き (既に分かっていること)
- 辞書は `src/Meltype.Core/Meltype.Core.csproj` が埋め込む `dictionaries/*.txt`。`english.txt` の語は英語として扱う (ローマ字として最後まで読める語は前後の文脈で決める)。`english-readable.txt` は、ローマ字として最後まで読める語を英語にする (Mac は 4 文字以上だけ。確定直前の打ち間違いの補正は `english.txt` の語しか守らないので、両方に置く)。
- `candidates.txt`・`brands.txt` の行は、変換エンジンの結果の後ろに候補として足される (`CompositionController.JapaneseCandidates`)。先頭候補は変わらない。
- 本家の `phrases.txt` の 3 列目 (品詞) は Mac 版に無いので、2 列にした。
- 本家の `readings-extra.txt`・`domain-greek-letters.txt` は Mac 版に無い (置き場所なし)。

## 取り込んだもの (本家 PR 番号)
| 本家 | 足した語 | 置き場所 | 打ち比べの結果 |
|---|---|---|---|
| #2497 | `cos` | english.txt | `cos` → `cos`。`cosupure` → `こすぷれ` は今までどおり |
| #2495 | apt・rpm のサブコマンド・オプション 24 語 (`autoremove autopurge autoclean dep gencaches rdepends madison unhold showauto unmarkauto del checksig delsign setugids nodeps nosignature nodigest docfiles noscripts notriggers noplugins nofiledigest nobuild undefine`) | english.txt。`showauto`・`undefine` は読み切れるので english-readable.txt にも | 本家の逆向きテスト 21 入力 (`autoninaru` など) は取り込み前後で同じ |
| #2770 | `zenz` | english.txt | `zenz`・`zenzwotukau` が英字。`zenzenn`・`zenzai` は日本語のまま |
| #2791 | `ngrok`、`ぷるりく`・`ぷるりくえすと` → `PR` | english.txt、brands.txt | `korehangrok` → `これはngrok` |
| #2540 | `addon wiki` (`ops`・`infra` は入れない) | english.txt。`wiki` は english-readable.txt にも (`それはwikiに` が `それはうぃきに` になるため) | `appuru`・`kappa`・`kuron`・`uiki` など逆向きは今までどおり |
| #2622 (Issue #2621) | `uBlock` | propernouns.txt (変換中の候補の正しい形) | 確定は `github` と同じく打ったとおりの `ublockを` のまま (本家は確定で直す。Mac は直さない) |
| #2846 | `VIVANT`・`brainux`・`chokudai`・`yukicoder`、`imos法`・`二分探索`(にぶたんさく)・`セグ木`・`セグメント木`・`Union-Find`、`ビッグカメラ`→`ビックカメラ` | brands.txt・candidates.txt・misspellings.txt | `keke`・`baba`・`jiji`・`joi` などは入れない |
| #2873 | `メスガキ口調` | phrases.txt (2 列) | `UserDictionary.Split` で 1 文節 |
| #2773 | `歯厚`・`弦歯厚`・`またぎ歯厚` | candidates.txt | 小原歯車工業「歯車技術資料」の 2 ページで表記を確認した語だけ |

## 入れなかったもの (理由)
- **`sin`・`tan`** (#2497): 辞書だけでは変化なし (単独では `しん`・`たん` のまま、ローマ字として読み切れる)。本家は `sin(30)` の「関数名 + 開き括弧」の規則 (`WordJudge.MathFunctionNameEnd`・`ReadingLattice` の新規則) で英字にしている。Mac にはその仕組みが無く、コードの変更になる。また `sin` を english.txt に足すと、今は `れーしんぐかー` の `re-singuka-` が `re-sinぐかー` に崩れる (本家も同じ。測定済み、悪化 3 入力)。→ **別の要件 (コードの規則) で `sin(` だけ英字にするかを決める。辞書だけでは足さない。**
- **`ops`・`infra`** (#2540): `opsyon(n)` (オプション) が `おぷしょん` → `おpしょん`、`infra` を入れると、u を落として打った `いんふら` (`infra`) が英字の `infra` になってしまうので入れなかった (母音を 1 つ落とした日本語の補正が効かなくなるため。`app` と同じ理由。english.txt の「入れない」に記載)。
- **`歯たけ`** (#2773): `はたけ` は畑の読みで、畑を変換するたびに候補に出るので入れない。
- **`app`**: `english.txt` の「入れない」の行 (`appwo` → `あっぷを` の打ち間違いの補正を守る) に従う。`cron` は取り込み前から `cronを` で、足す必要がない。
- **`efibootmgr`**: fork の別の要件 (064、#60) が扱う。**VRChat・`ぶいちゃ`**: 別の要件 (067、#63) が扱う。
- **`keke`・`baba`・`jiji`・`joi`・`fofo`・`codon`** (#2846): 日本語と同じ綴りの短い語は入れない方針 (brands.txt・propernouns.txt)。`keke` は `けけ` (笑い) を潰す。
- **`readings-extra` の行** (#2622: `ばぐ`・`ばるく`・`ぱるま`・`ぐらにゅらー`)、**ギリシャ文字** (#2774)、**`違くない`** (#2792): 置き場所がない、または別件。
- **保留 (表記の正誤を確かめられない漢字の行・名前)**:
  - #2314・#2354 の合成音声キャラクター名 107 行 (`鏡音リン` など。表記の正誤を Mac では確かめられない。本家の PR の行をそのまま移す前に、公式の表記との照合が要る)。
  - #2846 の `鹿本` (人名)・`遅延伝搬反転可能乱択平衡二分木`・`ShareOJ`・`NoviSteps` (大文字小文字)・`emojicode` (本来の綴りが `Emojicode`)。
  - #2773 の `円弧歯厚`・`歯先円`・`歯幅` (参照ページには載っておらず、確かめられなかった)。

## 得と損
- 得: 上の語が打っている間も確定でも英字 (または候補) になる。逆向き (`tanoshii`・`appuru`・`kuron`・`uiki`・`autoninaru`・`deppa` など) は変わらない。
- 損 (測定済み):
  - `zenzwo` が `ぜんじを` (`zenzi` の 1 文字落としの補正) から `zenzを` に変わる。`zenz` は Zenzai の語で、`zenzi` と打つ人はほぼいないと見て受け入れた (本家も同じ)。
  - `cosmo` が `こすも` から `cosも` に変わる (`cos` + `mo`。`cosmo` は日本語のローマ字としては標準の綴りでない)。
  - `cosha` は Mac では `こしゃ` のまま (`cosは` にならない。本家は `cosは`)。`s` + `ha` が `しゃ` と読めるため。辞書では直せない。
  - 母音を 1 つ落とすなどの珍しい打ち間違いが変わる: `depna` → `depな` (でんぱ。`depnou` (でんぽう)・`depnyou` (でんぴょう) も同じ原因で変わる)、`zenzha` → `zenzは` (ぜんしゃ)、`zenzs` → `ぜんzs` (ぜんぜ)。
  - `ビッグカメラ` → `ビックカメラ` は「もしかして」の提案が出るだけで、自動では直らない (`びっぐかめら` をカタカナにしたときだけ)。
- 日本語のローマ字 (readings・loanwords・brands・candidates・phrases・terms-it の読み、7,122 入力 + 語 + ha/wo/mo・de・ni 等) を取り込み前後で打ち比べ、日本語が英字になった入力は 0 件。

## minimum の要件 (これだけは満たす)
1. 日本語のローマ字が 1 つも英字にならない (悪化 0)。
2. 日本語と同じ綴りの短い語・表記が確かめられない語は入れない。
3. 既存テストの期待値を書き換えない。

## 非目標 (今回はやらない)
- `sin(30)` の規則 (コード)。キャラクター名の取り込み。`readings-extra`・ギリシャ文字。

## 完成条件
- [x] テスト: `src/Meltype.Core.Tests/Upstream180DICTTests.cs` (取り込み前は 7/8 が赤、取り込み後は 8/8)
- [x] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken が基準と同じ、`tools/check-dictionaries.mjs` のエラー 0

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `zenz` + Enter → `zenz`、`korehangrok` + Enter → `これはngrok`
- [ ] TextEdit: `uBlock` を打って Space で候補に `uBlock` が出る (`ublock`)
- [ ] TextEdit: `ぷるりく` → Space で候補に `PR` が出る
- [ ] ターミナル (zsh): `autoremove`・`nodeps`・`wiki` が英字のまま

## 止める条件 (この要件に固有のもの)
- 日本語のローマ字が英字になる入力が 1 つでも見つかったら、その語を外す。

## 記録 (ループが書く)
- 本家 PR: #2497・#2495・#2770・#2791・#2622・#2540・#2846・#2873・#2773 (#2314・#2354 は保留)
