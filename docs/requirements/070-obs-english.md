---
title: obs (配信ソフトの OBS の小文字) が Enter で おば と確定する。辞書には入れず、入れない理由を固定する (直し方は人の判断が要る)
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-03.md 候補 1)
source: docs/voice/2026-12-03.md (ブランチ voice/2026-12-03) 候補 1 / 本家 #2709
scope: dictionary
---

# 070 obs (配信ソフトの OBS の小文字) が Enter で おば と確定する。辞書には入れず、入れない理由を固定する (直し方は人の判断が要る)

番号について: main の要件は 066 まで。開いている PR に 067 (#63)・068 (#64)・069 (#66) があるので、070 にした (2026-12-04 に `git fetch origin` して全ブランチの `docs/requirements/` を見た)。

範囲を変えた経緯: 最初は `obs` を `dictionaries/english.txt` に足す要件として書き始めた (候補 1 の minimum 要件)。足した木で測ると、狙った形は直るが、語頭の `おば…`・`おべ…`・`おんし…` を 1 打鍵だけ打ち間違えた形 (`obske` = おばけ、`obsha` = おんしゃ) の補正が効かなくなり、境界例の一括比較も日本語の損失 3 件で終了コード 1 になった。これは、これまでの要件 (012 の `undef`・042 の `alma`、W18 の `oss`・`app`) が「日本語の損失」として語を入れなかった型と同じ。そこで要件 042 の `alma` と同じ扱いにした: **`obs` は辞書に入れず、入れない理由を正解表とテストで固定する**。`obs` が おば になること自体は、この要件では直らない。

**人の判断が 1 件要る**: `obs` をどうするか。下の「選べる道」の 3 つ (損失を受け入れて辞書に足す / 今のまま / 判定ロジックを変えて両立させる) から人が選ぶ。

## 背景 (誰が、何に困っているか)
- 本家 #2709 (2026-12-02、Windows、1.7.1): 検索欄・Chrome のアドレスバー・メモ帳で `obs` と打つと `祖母` になる (期待 `obs`。配信ソフトの OBS と読める)。本家の main・1.8.0-pre.2 では直っていて閉じた (`docs/voice/2026-12-03.md` から。本家の直し方は未確認)。
- この fork でも起きる。しかも、打っている間の表示と Enter で入る文字がずれる (`obswotsukau` は `obsをつかう` と見えているのに `おばをつかう` が入る)。
- 今の挙動 (Core の `--repro`、表示は最後のキーなし・確定は最後のキーが Enter、2026-12-04、`origin/main` d173ff9):

  | 打鍵 | 表示 | 確定 |
  |---|---|---|
  | `obs` | `おbs` | `おば` |
  | `obswotsukau` | `obsをつかう` | `おばをつかう` |
  | `obsde` | `obsで` | `おばで` |
  | `obsnohaishin` | `obsのはいしn` | `おばのはいしん` |
  | `obsga` | `obsが` | `おばが` |
  | `kyouhaobsdehaishin` | `きょうはおbsではいしn` | `きょうはおばではいしん` |
  | `obs studio` | (確定だけ測った) | `おばstudio` |

  次の形は、今も崩れない: `OBS` → `OBS`、`OBSde` → `OBSで`、`obsidian`・`obsidianwo` (要件 016)、`obsstudio` → `obsstudio`、`jobs`・`observe`。

## 今の動き (既に分かっていること)
- 確定の直前に、打ち間違いの補正 (`CompositionText.FixTypos`) が働く。補正は、英単語の一覧 (`dictionaries/english.txt`) に無い英字の区間を、隣のキーの打ち間違いとして読み直す (`s` → `a`。`obs` → `oba` = おば)。
- `obs` は `dictionaries/english.txt` にも `dictionaries/english-words.txt` にも無いので、補正から守られない。要件 016 (`obsidian`)・042 (`vuln`) と同じ型。
- 違い: `vuln` の補正の先 (`ゔおん`) は日本語の語ではなかった。`obs` の補正の先 (`おば` = 叔母・伯母) は日本語の語で、`obske` (おばけ)・`obsha` (おんしゃ) のように、今は補正が効いている形が実際にある。
- `docs/KNOWN_LIMITS.md` に `obs` の記載なし。表示と確定のずれ全般は K88 (3) と同じ系統 (`docs/voice/2026-12-03.md` の推測)。
- 本家の扱い: 本家の main では直っている (Issue の記載)。直し方 (辞書か判定か) は未確認。クラウドから本家に届かないため。

## minimum の要件 (これだけは満たす)
1. `obs` を辞書に入れない理由を、正解表とテストで固定する。`obs` を `dictionaries/english.txt` に足すと外れる行を入れる:
   - `obske` → `おばけ`、`obskega` → `おばけが`、`kyouhaobske` → `きょうはおばけ`
   - `obsasan` → `おばあさん`、`obsachan` → `おばあちゃん`、`obsntou` → `おべんとう`
   - `obsha` → `おんしゃ`、`obshawo` → `おんしゃを`、`obshitsu` → `おんしつ`、`obsei` → `おんせい`、`obsenga` → `おんせんが`
   - `hyakutoobsnwo` → `ひゃくとおばんを`
2. 次の形は今のまま守る (今も当たる。`obs` を足しても変わらない):
   - 英字のまま: `OBS`・`OBSde`・`OBSwotsukau`・`obsidianwo`・`jobs`・`observe`
   - かなのまま: `oba`・`obake`・`obasan`・`obaasan`・`obon`・`obentou`・`onsha`・`onsen`
   - 語の途中の `a` を `s` と打った形の補正: `kotobswo` → `ことばを`、`tobsu` → `とばす`、`kobsnashi` → `こばなし`
3. 辞書・判定ロジックの挙動は変えない (`dictionaries/english.txt` は、入れない理由のコメントを 1 行足すだけ)。
4. 人が選べるように、`obs` を足した場合の得と損を、base と足した木の両方で測って書く (下の「obs を辞書に足した場合」)。

## 非目標 (今回はやらない)
- `obs` を英字のまま確定させること (候補 1 の minimum 要件)。辞書に 1 語足す方法では日本語の損失が出るので、この要件では直さない。今の `obs` → `おば`・`obswotsukau` → 表示 `obsをつかう`・確定 `おばをつかう` は残る。大文字の `OBS` は崩れない。
- 「表示は英字・確定はかな」のずれ全般を直すこと (11-13 の候補 3 の `birudoha`・`altwoosu`)。判定ロジックは変えない。
- `obs` + `ha` を `obsは` にすること。`sha` が しゃ と読めるので、`obs` を足した木でも `obsha` は `おbしゃ` になる (`s` で終わる英単語に共通の今の動き。辞書にある `aws` も `awsha` → `あwしゃ`)。
- `obsmade` (`obsまで` のつもり) を直すこと。今は表示 `obsまで`・確定 `obamaで`。`obs` を足した木では、`made` が英単語なので `obsmade` と英字のまま確定する。
- 候補 2 (英単語の一覧を広げる計測。`interrobang`)・候補 3 (入力中の ← →) は別の要件。
- `obs` を打ちかけた形・`obs` 自体の打ち間違い (`obd`・`ibs`) を直すこと。

## obs を辞書に足した場合 (base と比べて分かったこと。足すかどうかは人が判断する。この PR では足していない)
Core で、base (`origin/main` d173ff9) と、`dictionaries/english.txt` の末尾に `obs` を 1 語足した使い捨ての木を比べた (2026-12-04。表示 / 確定。実機は未確認)。

### 1. 効かなくなる打ち間違いの補正 (日本語の損失)
語頭 (入力の先頭、または日本語の後ろ) で、1 打鍵の置き換えで `obs` の綴りができる形。base は Enter で狙いの日本語に直していた。

| 打鍵 | 狙い (打ち間違い) | base | 足した後 |
|---|---|---|---|
| `obske` | おばけ (`a` → `s`) | `obske` / `おばけ` | `obsけ` / `obsけ` |
| `kyouhaobske` | きょうはおばけ | `きょうはおbsけ` / `きょうはおばけ` | `きょうはobsけ` / `きょうはobsけ` |
| `obsasan` | おばあさん (`a` → `s`) | `おbささn` / `おばあさん` | `おbささn` / `おbささん` |
| `obsachan` | おばあちゃん (`a` → `s`) | `おbさちゃn` / `おばあちゃん` | `おbさちゃn` / `おbさちゃん` |
| `obsntou` | おべんとう (`e` → `s`) | `obsnとう` / `おべんとう` | `obsんとう` / `obsんとう` |
| `obsha` | おんしゃ (`n` → `b`) | `おbしゃ` / `おんしゃ` | `おbしゃ` / `おbしゃ` |
| `obshitsu` | おんしつ (`n` → `b`) | `おbしつ` / `おんしつ` | `おbしつ` / `おbしつ` |
| `obsei` | おんせい (`n` → `b`) | `おbせい` / `おんせい` | `おbせい` / `おbせい` |
| `obsen` | おんせん (`n` → `b`) | `おbせn` / `おんせん` | `おbせn` / `おbせん` |
| `hyakutoobsnwo` | ひゃくとおばんを (`a` → `s`) | `ひゃくとおbsんを` / `ひゃくとおばんを` | `ひゃくとobsんを` / `ひゃくとobsんを` |
| `obs`・`obswo`・`obsga` | おば・おばを・おばが (`a` → `s`) | 確定 `おば`・`おばを`・`おばが` | `obs`・`obsを`・`obsが` (候補 1 の狙いそのもの。同じ打鍵なので両立しない) |

- 数え方: `dictionaries/readings.txt` の読み (ヘボン式のローマ字) のうち、1 文字の置き換え (`o`・`b`・`s` のそれぞれを隣のキーに戻す) で `obs` の綴りができる語を全部作り、単独と助詞 (`wo`・`ga`・`desu`) つき、語頭の語は前に `ma`・`kyouha`・`sono` を付けた形も足した 1,194 入力。
  - 語頭の 200 入力のうち 77 入力で、base は狙いの日本語に直していたのに、足した後は直らない。語は 13 語: おば・おばあさん・おばあちゃん・おばけ・おべんとう・おんし・おんしつ・おんしゃ・おんしょう・おんしらず・おんす・おんせい・おんせん (おんし・おんしょう・おんす・おんせん は、助詞つきの形だけで起きる)。
  - 語の途中の 994 入力 (`kotobs` = ことば、`sobs` = そば、`tobsu` = とばす など) は、984 入力が base と同じ。変わった 10 入力は `maaobs…` (`ma` + あおば の `a` → `s`。base は `まあおば`、足した後は `まあobs`。4 入力) と `hyakutoobsn…` (ひゃくとおばん。6 入力) で、base は狙いの日本語に直していた。
- 上の 1,194 入力は「読みの語 + 助詞」だけで作った。複合語・ほかの語の後ろ・空白の後でも、同じ型の損失が出る (査読 1 周目の査読員が見つけ、書き手が打ち直した。base → 足した木の確定): `obskeyashiki` おばけやしき → obsけやしき、`obsenryokou` おんせんりょこう → おbせんりょこう、`obseininshiki` おんせいにんしき → おbせいにんしき、`kowaiobske` こわいおばけ → こわいobsけ、`kyounoobsntou` きょうのおべんとう → きょうのobsんとう、`kyou obske` (空白の後) 今日おばけ → 今日obsけ。件数は数えていない。
- 1 文字落とし (`ob?s` の 1 文字を落として `obs` ができる形) 174 入力は、すべて base と同じ。
- 境界例の一括比較 (`tools/boundary-sweep.sh` の full。base d173ff9 と、`obs` を足した木。入力の一覧は足した木から作った): 684,127 入力 (e の組 13,932) で、**日本語の損失 3**・英語の損失 0・その他の変化 5、終了コード 1。
  - 日本語の損失 (j2 の組): `obsei` おんせい → おbせい (`onsei` の `n` → `b`)、`obsuton` おんすとん → おbすとん、`obsanoba` おぼさのば → おbさのば (後ろの 2 件は base の確定も日本語の語ではない)。
  - その他の変化 (e の組): `obs`・`obswo`・`obsga`・`obsno`・`obsdesu` が英字で確定する (狙いの形)。
  - 一括比較は 1 文字の置き換えの打ち間違いを作らない (LESSONS 2026-11-25) ので、上の 77 入力のほとんどは一括比較には出ない。
- base でも狙いどおりに直っていなかった形 (損失には数えない): `os` の間に `b` を足した形 (`obshi` = おし は base で `おんし`、`obssan` = おっさん は base で `おばさん`)。足した後は `おbし`・`obsさん` になる (語頭の 118 入力のうち 46 入力が変わる。どちらの木でも狙いの語にはならない。語の途中の 978 入力は、すべて base と同じ)。

### 2. 良くなる形・その他の変化
| 打鍵 | base | 足した後 | 向き |
|---|---|---|---|
| `obsto`・`obsmo`・`obsdesu`・`obsnado`・`obstoka` | 確定 `おばと`・`おばも`・`おばです`・`おばなど`・`おばとか` | `obsと`・`obsも`・`obsです`・`obsなど`・`obsとか` | 良くなる |
| `kinouobs`・`watashihaobswo`・`sorewoobsde` | 確定 `きのうおば`・`わたしはおばを`・`それをおばで` | `きのうobs`・`わたしはobsを`・`それをobsで` | 良くなる |
| `obstozoom` | `obstozoom` / `obstozoom` | `obsとzoom` / `obsとzoom` | 良くなる |
| `obs1`・`obs_`・`obs-` | `おbs1`・`oba_`・`おばー` | `obs1`・`obs_`・`obs-` | 良くなる |
| `zoom to obs`・`obs studio`・`obs.exe`・`obs-studio`・`1obs`・`(obs)`・`obs!` (確定だけ測った) | `zoom とおば`・`おばstudio`・`おば。exe`・`おばーstudio`・`1おば`・`(おば)`・`おば！` | `zoom to obs`・`obs studio`・`obs.exe`・`obs-studio`・`1obs`・`(obs)`・`obs!` | 良くなる (空白で区切った英文・ファイル名・記号と数字の前後。査読 1 周目の査読員が見つけ、書き手が打ち直した) |
| `obs.`・`obs,` | `おば。`・`おば、` | `obs.`・`obs,` | 英単語の後ろの句読点は半角のまま (ほかの英単語と同じ) |
| `obsa`・`obsi`・`obsu` | `obsa` / `おば`・`obsi` / `おんし`・`obsu` / `おんす` | 表示と確定が同じ (`obsa`・`obsi`・`obsu`) | ずれが消える。base の確定が狙いだった人には損失 (上の 1 と同じ型) |
| `obsmade` | `obsまで` / `obamaで` | `obsmade` / `obsmade` | どちらも狙い (`obsまで`) ではない。非目標 |
| `obsma` | `obsma` / `obama` | `obsま` / `obsま` | `obama` の打ち間違いの補正が効かなくなる |
| `obsidi` (打ちかけ) | `obsidi` / `おんしぢ` | `obsidi` / `おbしぢ` | どちらも崩れた形 |

- 変わらない形: `oba`・`obake`・`obasan`・`obon`・`obi`・`obu`・`obe`・`obsidian`・`obsidianwo`・`OBS`・`OBSde`・`obsstudio`・`jobs`・`jobswo`・`mobs`・`robs`・`snobs`・`obss`・`obse`・`obso`・`obd`・`obz`・`obw`・`ibs`・`pbs`・`ons`・`ogs`・`obsan`・`obsid`・`ob`。
- 英単語の一覧 (`english-words.txt`・`english.txt`) の `obs` を含む語 (単独と `wo`・`de`・`no` つき) 300 入力は、`obsde`・`obsno` の 2 件 (狙いの形) だけが変わった。
- `obs` + かなの 1 音・1 音 + `ru` の 215 入力は、200 入力が変わった。ほとんどが、base の確定 `おば` + かな が `obs` + かな になる形 (`obska` おばか → obsか)。

### 3. 選べる道 (人が選ぶ)
- **A. 今のまま (この PR の形)**: `obs` は辞書に入れない。`obs` → `おば` のずれ (表示 `obsをつかう`・確定 `おばをつかう`) は残る。`OBS` と大文字で打てば崩れない。これまでの要件 (012・042・W18) と同じ基準。
- **B. 損失を受け入れて辞書に足す**: `dictionaries/english.txt` に `obs` を 1 語足す。`obs`・`obsをつかう` が見えたまま確定する。代わりに、上の 1 の打ち間違いの補正 (語頭の 13 語・77 入力など) を失う。失った形は、打っている間から `obsけ` のように見えたまま確定する (表示と確定はずれない)。このときは、この要件で足した正解表とテストの「打ち間違いの補正」の組の期待を決め直す。
- **C. 判定ロジックを変えて両立させる**: 例えば、後ろが助詞・語末のときだけ `obs` を英字として守る。`obsga` (obsが / おばが) のように同じ打鍵でどちらとも読める形は残る。`CompositionText.FixTypos`・`EnglishMask` に触るので、別の要件にして境界例の一括比較と別エージェントの査読が要る (11-13 の候補 3「表示と確定のずれ」と同じ系統)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/obs-070.tsv` (新しい表、29 行) を足す。base (`origin/main` d173ff9) で全行が当たり、`obs` を辞書に足した木では「打ち間違いの補正 (入れない理由の固定)」の 12 行が外れる
  ```
  obske	おばけ	full
  obskega	おばけが	full
  kyouhaobske	きょうはおばけ	full
  obsasan	おばあさん	full
  obsachan	おばあちゃん	full
  obsntou	おべんとう	full
  obsha	おんしゃ	full
  obshawo	おんしゃを	full
  obshitsu	おんしつ	full
  obsei	おんせい	full
  obsenga	おんせんが	full
  hyakutoobsnwo	ひゃくとおばんを	full
  ```
  - 守る行 (今も当たる。`obs` を足しても当たる): minimum の要件 2 の 17 行
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req070_ObsIsNotListed_SoObaAndOnshaTyposStillCorrected` を足す。
  - 要点: 上の 29 行を `BuiltInWordChecker` で打ち、Enter の確定を比べる。
  - 守りのテストなので、今の木では通る。`obs` を辞書に足した木では落ちる (`obske` 期待値 おばけ / 実際 obsけ) ことを確かめる (LESSONS 2026-11-22: 守りを外した写しで落ちること)。
- [x] 回帰なし: 次をすべて満たす。
  - `tools/eval-compare.sh` の broken 0。`obs-070.tsv` は base・このブランチとも 29/29 (同じ表を両方の木で回すので、added にはならない)
  - Core のテスト全件通過
  - `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` がエラー 0 (辞書にコメントを足したため)
- [x] 辞書の語は変えない: `dictionaries/english.txt` の差分はコメント 1 行だけ
- [x] 文書: `docs/KNOWN_LIMITS.md` に `obs` の記載なし (確認のみ。足すかどうかは、人が道を選んだ後)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す。すべて未確認)
この PR は挙動を変えないので、確かめるのは「今の動き」と、道を選ぶための材料。
- [ ] TextEdit: `obs` + Enter → 今は `おば` (または 叔母 などの漢字) になるか。変換ボックスの表示は `おbs` か
- [ ] TextEdit: `obswotsukau` + Enter → 表示は `obsを使う` なのに、確定が `おばを…` になるか (Core と同じずれが実機でも出るか)
- [ ] TextEdit: `OBSwotsukau` + Enter → `OBSを使う` (大文字なら崩れない)
- [ ] TextEdit: `obske` + Enter → `おばけ` (お化け)、`obsha` + Enter → `おんしゃ` (御社)。打ち間違いの補正が今も効いているか
- [ ] スペルチェッカー: 実機では macOS のスペルチェッカーが `obs` を英単語と見るかで、結果が変わり得る。Core は同梱の一覧で測っている。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 辞書に語を足すだけでは直らず、判定ロジックの変更が要るとき。
- 境界例で、日本語の損失が見つかったとき (要件 007・012・042 の教訓)。日本語の損失とは、正しく打った日本語の形が崩れる、または 1 打鍵の打ち間違いの補正が効かなくなること。見つかった語は外し、入れない理由を正解表に固定する。
  - → `obs` で当たったので、`obs` を外した (上の「範囲を変えた経緯」)。

## 記録 (ループが書く)
- 2026-12-04、クラウドの定期タスク。実装は 1 周 (正解表 29 行・テスト 1 件・辞書のコメント 1 行。辞書の語と判定ロジックは変えていない)。実装は上位のモデル、査読は査読員の定義どおり。
- 手順の記録: 最初に `obs` を辞書に足した木を作って測り、損失を見つけてから、要件を「入れない理由の固定」に書き直した。守りの正解表とテストは、base で当たり (29/29)、`obs` を足した木で外れる (17/29、テストは `obske` で落ちる) ことを確かめた。
- 数字: Core のテスト 1415/1415 passed (スキップの行は `grep -c スキップ` で 8)。eval-compare は broken 0 / fixed 0 / added 0 / removed 0 (956/1057。`obs-070.tsv` は両方の木で 29/29)。`check-dictionaries.mjs` エラー 0・警告 1 (`japanese-mode.txt`。base にもある)、`check-terms.mjs` エラー 0。
- 査読 (別エージェント):
  - 1 周目: 止める 0・直す 2 (完成条件の eval-compare の書き方が出力と違う / 「obs を辞書に足した場合」に複合語・空白の後の損失と、英文・記号の前後の得の例が無い)・任意 4。直す 2 件と、任意のうち文の 2 件を入れた。査読員は `obs` を足した木を自分で作り、3,024 入力・自作の 183 入力・一括比較の full を回し直して、要件書の数字と一致することを確かめた。
  - 2 周目: 止める 0・直す 0・任意 1 (`obsnashi` の例は狙いの語がはっきりしない → 例から外した。この 1 句の削除は再査読していない)。
  - 見送った任意: `dictionaries/english.txt` のコメントを独立した節にすること (末尾に動かすと、開いている req/064-efi-commands の追記と同じ場所になるため、`obsidian` の節の中に置いた)。
- 手戻りの原因: 候補の「完成条件の案」(obake・obasan を守る行) は、打ち間違いの無い形だけだった。辞書に足す前に、足す語の各文字を隣のキーに戻した形 (LESSONS 2026-11-25) を先に打てば、要件を書き直さずに済んだ。
- 測れていないこと: azooKey の漢字変換・実機の入力欄 (TextEdit・Safari・ターミナル)・macOS のスペルチェッカーが `obs` を英単語と見るか。Windows・Linux は対象外。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/67
