---
title: hostname・filename などの「〜name」の複合語に助詞が続いても、name を なめ に割らない (英語の辞書に 92 語)
status: approved (定期タスクによる自動承認 (定期タスクを設定したリョウさんの指示)。元: docs/voice/2026-12-19.md 候補 1)
source: docs/voice/2026-12-19.md 候補 1 (ブランチ voice/2026-12-19。X の利用者の投稿 `hostname` → `host舐め` から)
scope: dictionary
---

# 121 「〜name」の複合語に助詞が続いても、name を なめ に割らない

## 背景 (誰が、何に困っているか)
- X の利用者の投稿 (2026-12-18、作者がリポスト): `hostname` と打つと `host舐め` に変換された (OS・版は書かれていない。fxtwitter で読んだだけで、X 公式とは照合できていない)。
- 今の挙動 (Core の `--repro`・偽の変換エンジン・同梱の英単語の一覧、origin/main `08d66e6`、2026-12-19):
  - 単独の `hostname` → `hostname` (英字のまま)。
  - 助詞が付くと割れる: `hostnamewo` → `hostなめを`、`filenamewo` → `fileなめを`、`pathnamewo` → `pathなめを`、`classnamega` → `classなめが`。
  - `usernamewo` → `usernameを`、`nicknamewo` → `nicknameを` は期待どおり (`username` は `english.txt` の技術用語に、`nickname` は `english-words.txt` にある)。
- 同じ形の語を打つと、192 語のうち 103 語が崩れた (2026-12-19、Core の `--expect`)。192 語は、IT・仕事でよく使う英単語の前半 96 個 (`host`・`file`・`class`・`table`・`branch` など) のそれぞれに `name` と `names` を付けたもの。単数形は単独と `wo`・`ga`・`no`・`ha`・`mo`・`de`・`ni`・`toka` の 9 形、複数形は単独と `wo` の 2 形を打った。

## 今の動き (既に分かっていること)
- 関係する場所: `dictionaries/english.txt` (`CompositionDetector`・`ScoreEngine` が `EnglishDetector` に読む英語の辞書)。ここにある語は、後ろに助詞が続いても英字の語 + かなの助詞に分かれる (`usernamewo` の形)。
- 使い捨ての木で `english.txt` に 186 語を足して測ると、103 語のうち 92 語が直った。残る 11 語は直らなかった (下の非目標)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に同じ報告は見ていない (クラウドからは本家に届かない)。本家のコード・辞書は読んでいない・写していない。

## minimum の要件 (これだけは満たす)
1. `dictionaries/english.txt` の末尾に「〜name の複合語」の段落を作り、足して直ると測れた 92 語を足す:
   `hostname filename pathname dirname basenames classname typename servername tablename columnname keyname fieldname appname appnames devicename displayname firstname lastname fullname screenname codename nodenames tagname packagename varname funcname funcnames projectname modulename functionname methodname variablename propertyname attributename objectname instancename indexname schemaname bucketname branchname reponames repositoryname clustername servicename imagenames containername volumename networkname interfacename printername computername machinenames brandname productname companyname accountname teamname channelname groupname rolename labelname foldername sheetname layername elementname eventname commandname aliasname headername cookiename bundlename pluginname libraryname fontname colorname componentname stylename themename jobname taskname queuename topicname streamname zonenames entityname recordname viewname modelname pagenames sitenames orgname orgnames`
2. 足した語 + 助詞 (`wo`・`ga`・`no`・`desu`。単数形はさらに `ha`・`mo`・`de`・`ni`・`toka`) は、英字の語 + かなの助詞で確定する (`hostnamewo` → `hostnameを`)。
3. `name` だけの語 (`namewokaku` → `なめをかく`) と、日本語の語は今までどおり。
4. `node tools/check-dictionaries.mjs` が通る。

## 非目標 (今回はやらない)
- ローマ字で最後まで読める 8 語 (`basename`・`nodename`・`reponame`・`imagename`・`machinename`・`zonename`・`pagename`・`sitename`) と、`nn` を含む 3 語 (`domainname`・`databasename`・`regionname`)。辞書に足しても直らなかった (判定の規則の話になるので、別の要件にする)。複数形 (`basenames` など) は直るので足す。
- [要件 175 で直した] 複数形 + `ha` (`basenamesha` → `ばせなめしゃ`、`appnamesha` → `appnamesha`)。`names` + `ha` が `なめしゃ` と読めるため、base でも足した後でも崩れる (査読 1 周目で見つけた)。正解表に今の確定を固定する。
- `made` が続く形 (`hostnamemade`)。base は `hostなめまで`、足した後は `hostnamemade` (`made` を英単語と読むと思われる。推測)。足した後は `まで` も英字のまま確定する (`なめ` には割れない)。どちらも期待 (`hostnameまで`) と違う。足した 92 語すべてで同じ (査読 2 周目)。
- 判定のロジック (`src/Meltype.Core/Detection/`・`Composition/`) の変更。
- かなで打って英字の候補を出すこと (変換エンジンの話で測れない)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/name-compound-121.tsv` を作る。直す行 (`hostnamewo` → `hostnameを` など) は base (origin/main) で外れ、実装後は当たる。守る行 (`namewokaku`・`usernamewo`・`hostname`・`nameko`・直らない `basenamewo` の今の確定) は base でも実装後も当たる。
- [ ] テスト: `src/Meltype.Core.Tests/NameCompound121Tests.cs` を足す。
  - `Req121_NameCompounds_KeepEnglishBeforeParticle`: 足した 92 語のそれぞれに `wo`・`ga`・`no`・`desu` を付けて Enter → `語 + を/が/の/です`。打っている間の表示と確定が同じ。実装前は赤。
  - `Req121_NameAndJapanese_StayAsBefore`: `namewokaku` → `なめをかく`、`nameko` → `なめこ`、`usernamewo` → `usernameを` など、守る行が今までどおり。実装前も緑。
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- [ ] 損失なし: `tools/boundary-sweep.sh` (full) の日本語の損失 0・英語の損失 0。足した語の各文字を隣のキーにした形 (8848 入力) で、base で日本語の語として確定していたものが変わらない。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] `hostnamewo` + Enter → `hostnameを` — 2026-12-22 リョウさんが実機で確認 (main 58de85a。結果の文字の報告。どのアプリかは聞いていない)
- [ ] TextEdit: `filenamega` + Enter → `filenameが`
- [ ] ターミナル (zsh): `hostname` + Enter → `hostname` (今までどおり)
- [ ] Safari のフォーム: `namewokaku` + Enter → `なめをかく` (今までどおり)
- [ ] macOS のスペルチェッカーが有効なとき (実機の既定) も、上の 4 つが同じ

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 辞書に足すだけで直らず、判定の規則を変えたくなったとき (別の要件にする)。
- boundary-sweep で日本語の損失が 1 件でも出たとき (その語を外して測り直す。外しても残れば止める)。

## 記録 (ループが書く)
- 2026-12-19 クラウドの定期タスク。実装は 1 周 (上位のモデル)、査読は別エージェントで 2 周 (1 周目: 直す 1・任意 3、2 周目: 任意 2。どれも文書・正解表の範囲)。
- 赤の確認: 正解表の直す行 12 行が base で外れ、テスト `Req121_NameCompounds_KeepEnglishBeforeParticle` が辞書を足す前に FAIL (`hostnamewo` → `hostなめを`)。
- 数字: Core のテスト 1687/1687、eval-compare broken 0 / fixed 12、`check-dictionaries.mjs` エラー 0。
- boundary-sweep (full、684747 入力): 日本語の損失 0、「英語の損失」4、その他の変化 374。「英語の損失」4 件は `appnameswo`・`appnamesga`・`appnamesno`・`appnamesdesu` で、base は助詞まで英字 (`appnameswo`)、足した後は `appnamesを`。英字の語 + かなの助詞にするこの要件のねらいどおりの変化なので受け入れる (完成条件の「英語の損失 0」は、この 4 件を除いて満たす)。その他の変化 374 件はどれも足した語を含む入力。
- 隣のキーの打ち間違い (8848 入力): 変わったのは 77 件。どれも base で英字とかなが混ざって崩れていた形か、意味の無いかなの並び (`あっぷなめあ`・`いんでんあめ`) で、日本語の語が消えた形は無い。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/123
