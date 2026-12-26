---
title: 英単語の読み + `では`・`だった`・`にも` でも、同梱の候補 (Linuxでは) を Space の候補に出す
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-26.md 候補 1)
source: docs/voice/2026-12-26.md (ブランチ voice/2026-12-26) 候補 1 / 本家 #3585
scope: core
---

# 138 英単語の読み + `では`・`だった`・`にも` でも、同梱の候補 (Linuxでは) を Space の候補に出す

## 背景 (誰が、何に困っているか)
- 本家の報告 #3585: 英単語の読み (`りなっくす` など) に `では`・`だった`・`にも` が付くと、Space を押しても同梱の候補 (`Linux`) が出ない。
- 今の挙動 (Core の `--henkan`、変換エンジンなし、2026-12-26、`origin/main` 58235d7):
  - `rinakkusu` → 候補に `Linux`、`rinakkusuwo` → 候補に `Linuxを` が出る
  - `rinakkusudeha`・`rinakkusudatta`・`rinakkusunimo` → 候補に `Linux…` が出ない

## 今の動き (既に分かっていること)
- `CandidateDictionary.Lookup` は、読みが丸ごと一致するか、残りが `CandidateDictionary.Endings` (を・が・は・に・で … の 1 つ) のときだけ候補を返す。`では` のような 2 文字以上の形がほとんど無い。
- `Endings` は、登録語の後ろに付いてよいかな (`UserWordTrailers`)・専門用語集 (`TermDictionary.LookupCandidates`)・絵文字を学習しない判定 (要件 075) でも使っている。`Endings` に足すとそちらも変わるので、**足さずに別の表にする**。
- 本家の直し方は未確認 (クラウドから本家のコードに届かない)。

## minimum の要件 (これだけは満たす)
1. 同梱・利用者の補助辞書 (`candidates.txt`・`loanwords.txt`・`brands.txt`) の**英字を含む語**で、読みが 3 文字以上のものは、読みの後ろに `では`・`にも`・`には`・`とは`・`でも`・`だった`・`でした` が付いた文節でも、語 + 語尾を候補に足す。
2. 今までの語尾で当たる読みの結果は、中身も順番も変えない。最初の候補と Enter の確定も変えない (候補に足すだけ)。

## 非目標 (今回はやらない)
- 英字を含まない語 (橋 など) と絵文字。漢字は変換エンジンが出す。絵文字に広げると `あくまでも` に 😈 が出るなど、普通の語に余計な候補が増える。
- 登録語・専門用語集・英訳の語尾の表。
- ほかの語尾 (`だけ`・`からは`・`ですか` など)。
- 変換エンジンが文節を `りなっくす|では` と分けるか、どの順に並ぶか (Core では測れない)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/LoanwordEndings138Tests.cs`
  - `Req138_LoanwordPlusEnding_IsOffered`: 数語 × 7 つの語尾で、Space の候補に「英単語 + 語尾」が出る。最初の候補は今までどおり (実装前は赤)
  - `Req138_AllAsciiWords_AcceptEveryEnding`: 補助辞書の英字の語 (読みが 3 文字以上) すべてで同じことを `Lookup` で確かめる (実装前は赤)
  - `Req138_UserCandidates_AcceptNewEndings`: 利用者の補助辞書と同じ読み込みの語にも効く (実装前は赤)
  - `Req138_Guards_StayTheSame`: 今までの語尾の結果、語尾でない続き、絵文字・顔文字・漢字だけの語、2 文字以下の読み、Enter の確定が変わらない (実装前も後も緑)
- [x] 正解表: 足さない。正解表は確定した文字を比べるもので、候補の中身を書けない
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0・fixed 0、Core のテスト全件通過

## 損 (分かっていて受け入れるもの)
- **2 文字以下の読みには効かない**: `らんでは` → `LANでは`、`ろむでは` → `ROMでは`、`いめでは` → `IMEでは` は出ないまま (`LANを` は前から出る)。2 文字の読み (90 個) は普通の語と重なりやすく、`なんでも` に `NaNでも`、`たすには` に `TASには`、`ぴんとは` に `pingとは` が付くため。候補が増えるだけでなく、変換中の Delete (要件 072) で `何でも` を外せるようになり、次から `NaNでも` が先頭に出る (査読で見つかった)。
- 3 文字以上でも、普通の語に付くものが少し残る。読みの辞書 (`readings.txt`、20,181 語) とその後ろに助詞 12 種を付けた形で、語の区切りを取り違えて当たるのは 5 つの読み: `なんどでも` → `NANDでも`、`じゃすとは` → `JASとは`、`とろんとは` → `TRONとは`、`きゅーとは` → `Qとは`、`ふろすとは` → `FLOSSとは`。ほかに、普通の語と同じ読みの英単語 (`らいん` → `LINE`、`けーす` など 73 個) にも、語尾付きの候補が出る。
- 足した候補は変換エンジンの答えの後ろに付くので、そのままでは最初の候補にならない。ただし、変換エンジンの答えが 1 つだけの読みで、それを変換中の Delete で外すと、足した候補が先頭になる (`ケースでは` を外すと `CASEでは`、`何度でも` を外すと `NANDでも`)。今までの語尾 (`りなっくすを`) と同じ仕組み。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `rinakkusudeha` + Space を何度か押す → 候補に `Linuxでは` (または、文節が分かれて `Linux` + `では`) が出る
- [ ] TextEdit: `rinakkusudatta`・`rinakkusunimo` + Space → 同じく `Linuxだった`・`Linuxにも`
- [ ] TextEdit: `nandemo` + Space → 候補は今までどおりで、`NaNでも` が無い
- [ ] TextEdit: `rinakkusudeha` + Space のあと Delete → 1 番目を外したとき、残る候補がおかしくない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 登録語・学習の結果が変わる。

## 記録 (ループが書く)
- 赤の確認: 実装前は `Req138_LoanwordPlusEnding_IsOffered`・`Req138_AllAsciiWords_AcceptEveryEnding`・`Req138_UserCandidates_AcceptNewEndings` が FAIL、守りの `Req138_Guards_StayTheSame` は PASS。
- 査読 1 周目 (別エージェント。止める 0・直す 4・任意 2): 2 文字の読みで `何でも` などの Delete の挙動が変わる、テストをすり抜ける変異が 2 つ、「損」の数え漏れ、記録の文書が未更新。対応: 新しい語尾は 3 文字以上の読みだけにし、守りの行・損の節・文書を足した。
- 変異の確認 (直した後): 読みの長さの条件をゆるめる・英字の条件を外す・`IsPlainPair` を外す、のどれでも `Req138_Guards_StayTheSame` が FAIL。
- 検証 (クラウドの Linux、base origin/main 58235d7): Core 1819/1819、eval-compare broken 0 / fixed 0 (1703/1804)、`check-dictionaries`・`check-terms` エラー 0 (辞書は変えていない)。**実機と azooKey の変換は未確認。**
- 査読 2 周目 (止める 0・直す 1・任意 1): 守りのテストに新しい働きの確認が混ざり、実装前に緑でなくなっていた。別のテストに分け、守りの行に読みが 3 文字以上の漢字の語を足した。任意の指摘 (「損」の例) も反映。
