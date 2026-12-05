---
title: 絵文字・顔文字の候補を選んでも、学習で第 1 候補に上がらないようにする
status: draft
source: 2026-12-05 リョウさん『Aは進めて』(Mozkey 取り込み。Mozkey の README「顔文字候補の第1候補抑制」「絵文字候補の第1候補抑制」の考え方)
scope: core
---

# 075 絵文字・顔文字の候補を選んでも、学習で第 1 候補に上がらないようにする

## 背景 (誰が、何に困っているか)
- Mozkey は、絵文字・顔文字の候補を第 1 候補にせず、第 2 候補以下に残す。ただし、ユーザー辞書に同じ表記を明示登録した語は優先する。
- Meltype は、絵文字・顔文字を変換エンジンの候補の後ろに足している (`docs/USAGE.md`「絵文字・顔文字」)。ふだんは第 1 候補にならない。
- ところが、一度でも選び直して確定すると学習され、次から第 1 候補になる。
  - Core で確かめた結果 (同梱の絵文字辞書・テスト用の変換器。選び直す → 確定 → 同じ読みをもう一度変換):

    | 打鍵 | 選んだ候補 | 1 回目の並び | 学習後の並び |
    |---|---|---|---|
    | `egao ` | 😊 | えがお / 😊 / 😄 … | **😊** / えがお / 😄 … |
    | `neko ` | 🐱 | ねこ / 🐱 / 🐈 … | **🐱** / ねこ / 🐈 … |
    | `egao ` | (^^) | えがお / 😊 / 😄 / ☺️ / (^^) … | **(^^)** / えがお / 😊 … |
  - 打ち間違いで選んだ絵文字が、次の「えがお」から先頭に出る。「えがお」を日本語として打ちたいときに邪魔になる。

## 今の動き (既に分かっていること)
- 絵文字・顔文字は `src/Meltype.Core/Composition/CandidateDictionary.cs` の `Load` が `dictionaries/emoji.txt`・`emoji-cldr.txt`・利用者の `emoji.txt` から読み (`AddTabText`)、`CompositionController.JapaneseCandidates` が変換エンジンの候補・ユーザー辞書・単独変換の後ろに足す。
- 確定時の学習は `CompositionController.Learn` (`src/Meltype.Core/Composition/CompositionController.cs` 4132 行〜)。選び直した文節 (`Changed`) の「読み → 語」を `history.Remember` する。除外は、かな・カタカナのまま、英訳、計算の記号、日付・時刻、数、単位、時候の挨拶、クリップボード (4166 行)。**絵文字・顔文字の除外は無い**。
- 次の変換では `ConvertWithEngine` が `History.Get(読み)` を第 1 候補にする (2515 行)。
- 同じ除外の並びが 3 か所ある: `Learn` (履歴)、`RecordSuggestions` (ユーザー辞書への登録提案。4192 行)、`LearnConversion` (変換エンジン azooKey の学習。4225 行付近)。Mac では `Converter.learn` が azooKey の候補だけを学習する。
- 既存の似た仕組み: 時候の挨拶 (`IsSeasonalChoice`、`SeasonalGreetingsIntegrationTests.Choice_IsNotLearned`) と同じ形で除外できる。
- Mac の azooKey は `TextReplacer` で絵文字の候補も出す (`mac/Sources/MeltypeIME/Converter.swift` 105 行付近)。その学習が第 1 候補を変えるかは未確認 (下の「未確認」)。
- 本家 (yksr-melt/Meltype) の扱い: 分からない (クラウドからは届かない)。

## minimum の要件 (これだけは満たす)
1. 絵文字・顔文字の候補 (同梱の辞書・利用者の `emoji.txt` にある語) を選んで確定しても、次の変換で第 1 候補に上がらない。選んだ候補は 2 番目以降に残る。
2. 履歴 (`ConversionHistory`)・登録提案・変換エンジンの学習の 3 つとも、この語を覚えない (3 か所で同じ判定を使う)。
3. 利用者がユーザー辞書に、同じ「読み → 表記」を登録していれば、これまでどおり優先する (除外しない)。
4. 設定・保存データの形式は増やさない・変えない。

## 非目標 (今回はやらない)
- すでに履歴に入っている絵文字の学習を消す・無視する (判断 2 を参照)。
- 絵文字・顔文字の並べ替え・追加・辞書の中身の変更。
- 設定の新設 (「絵文字を学習する」の ON/OFF など)。
- 配布物・保存形式・ネットワーク・プロセス起動に関わる変更。

## 実装案 (最小のものから)

### 案 1 (おすすめ): 学習の除外に 1 つ足す
`CandidateDictionary` に「絵文字・顔文字として読み込んだ語」の集合を持たせ、時候の挨拶と同じ形で学習から外す。設定は増やさない。

実装の手順 (ファイル・関数単位):
1. `src/Meltype.Core/Composition/CandidateDictionary.cs`
   - `HashSet<string> _emojiWords` を足す。`AddTabText` (絵文字・顔文字を読み込む唯一の入口。`AddText` は通常の補助辞書) で、`Add` に渡した語を `_emojiWords` にも入れる。`Load` は `emoji.txt`・`emoji-cldr.txt`・利用者の `emoji.txt` のすべてで `AddTabText` を呼ぶので、3 つとも入る。
   - `public bool IsEmoji(string word) => _emojiWords.Contains(word);` を足す。`UserDictionary.HasUnsafeText` に弾かれた語は入れない (`Add` 側で入った語だけ)。
   - 注意: `candidates.txt` など `AddText` 側にも同じ文字列が入りうる語 (「orz」のような英字だけの顔文字など) は、絵文字の集合に入ると通常の語まで学習から外れる。実装前に `dictionaries/emoji.txt` の語を `candidates.txt`・`loanwords.txt`・`brands.txt` と突き合わせ、重なる語が無いか数える (重なれば、その語は集合から外す)。
2. `src/Meltype.Core/Composition/CompositionController.cs`
   - `private bool IsEmojiChoice(Clause clause)` を足す (`IsSeasonalChoice` の隣)。真になる条件: `_options.Candidates?.IsEmoji(clause.Text) == true` かつ、`_options.UserDictionary?.Lookup(clause.Reading)` に `clause.Text` が含まれない (要件 3)。
   - `Learn` の除外の並び (4166 行)、`RecordSuggestions` の `Where` (4192 行)、`LearnConversion` の条件 (4225 行付近) の 3 か所に `IsEmojiChoice(...)` を足す。
3. Swift は変えない (Core が `ILearningConverter.Learn` に渡す文節から外れるため)。
4. `docs/USAGE.md` の「絵文字・顔文字」に 1 行: 「選んでも学習せず、次も候補の後ろに出ます (ユーザー辞書に登録した語は先頭に出せます)」。

得: 変更は Core の 2 ファイルと数行。設定・保存形式は変えない。時候の挨拶と同じ形なので読みやすい。Mozkey の「第 1 候補にしない」を、Meltype の構造 (もともと後ろに足す) に合わせた形で満たす。
損: 絵文字を毎回選ぶ人 (えがお → 😊 を毎回) は、毎回 Space で選び直す。逃げ道はユーザー辞書への登録 (今の機能のまま)。

### 案 2: 学習はそのままにして、読み出しで絵文字を第 1 候補にしない
`ConvertWithEngine` が `History.Get` の結果を `Prefer` する直前 (2515 行・2210 行・3160 行) で、絵文字なら使わない。
得: すでに入っている履歴の絵文字も効かなくなる (判断 2 の問いが消える)。
損: 3 か所を直す必要があり、履歴・予測 (`StartingWith`) には絵文字が残り続ける。学習の回数だけ増え続ける。

### 案 3: 設定に「絵文字を学習する」を足す
得: 好みで選べる。
損: 設定の新設は運用コスト (設定画面・文書・テストが増える)。この要件は設定なしで足りるので、先に入れない。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/EmojiNotLearnedTests.cs` を新設し、次の 5 つを足す (要点: `ClipboardCandidatesTests` と同じく `CompositionTests.Keyboard(history: history)` で打つ。選んで `\n` で確定 → 同じ `history` で打ち直す)。
  1. `EmojiChoice_IsNotLearned`: `egao ` → 😊 を選んで確定。`history.Get("えがお")` が null。打ち直した 1 番目の候補が 😊 ではなく、2 番目以降に 😊 がある。
  2. `KaomojiChoice_IsNotLearned`: `egao ` → `(^^)` を同様に。
  3. `EmojiChoice_IsNotSuggested`: `DictionarySuggestions` に数えられない (`suggestions.Count` が 0)。
  4. `EmojiChoice_IsNotLearnedByEngine`: `ILearningConverter` を実装した偽の変換器を渡し、`Learn` が呼ばれない。
  5. `EmojiInUserDictionary_StillLearned`: ユーザー辞書に「えがお → 😊」を登録していれば、これまでどおり第 1 候補 (除外されない)。
  - 実装前は 1〜4 が外れ、実装後は当たる (今は絵文字が学習される。この計画の確認で、学習前後の並びを実測済み)。
- [ ] 正解表: `eval/cases/` の表は「打鍵 → 確定結果」を測るもので、学習を挟めない (1 回の打鍵列で完結する)。そのため、この要件では表を足さず、上のテストで測る。ただし、絵文字が候補の後ろに残ることの回帰として、`eval/cases/mac-device.tsv` と同じ形で変更前後の `tools/eval-compare.sh` を回し、broken 0 を確かめる。
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`)。
- [ ] Mac: `mac` の Swift は変えないので `--self-test` の結果が変わらない (実装前後の出力を比べる)。
- [ ] 文書: `docs/USAGE.md` の「絵文字・顔文字」を直す。

## 機械検証の手順 (実装者・親が行う)
1. 実装前: 上のテストを足して実行し、1〜4 が外れることを確かめる (実行ログを残す)。
2. 実装後: `dotnet run -c Release --project src/Meltype.Core.Tests` を全件実行 (失敗 0)。
3. `tools/eval-compare.sh <基準の木> <作業木> eval/cases <出力先>` を実行し、`compare.md` の broken が 0。
4. `git diff --stat` で、変更が `CandidateDictionary.cs`・`CompositionController.cs`・テスト・文書だけであることを確かめる。保存データの形式 (`ConversionHistory` のファイル)・設定のファイルに差が無い。
5. 手で作った重なりの確認: 絵文字の集合と `candidates.txt` などの語の重なりを数え、0 であること (重なる場合は案 1 の注意どおり除く)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `egao` + Space → 候補を選んで 😊 を確定 → もう一度 `egao` + Space → 1 番目は「えがお」、😊 は 2 番目以降にある。
- [ ] TextEdit: 顔文字 `(^^)` も同様 (`egao` → `(^^)` を確定 → もう一度)。
- [ ] Hermes の入力欄: 同じ操作で、絵文字が 1 番目にならない。
- [ ] LibreOffice Writer: 同じ操作で、絵文字が 1 番目にならない。
- [ ] ユーザー辞書に「えがお → 😊」を登録した場合は、`egao` + Space で 1 番目が 😊 (辞書アプリ・ユーザー辞書の優先が保たれる)。
- [ ] 普通の変換 (例: 「きょうはいいてんき」) の学習は今までどおり (選び直すと次から 1 番目)。

## 止める条件 (この要件に固有のもの)
- 絵文字の集合が通常の語 (英字の顔文字 orz など) と重なり、通常の語の学習まで止まる場合は、実装を止めて、重なる語の扱いをリョウさんに確認する。
- Mac の azooKey が、Core の除外を通ったあとでも絵文字を第 1 候補にすると分かった場合は止めて、Swift 側 (`Converter.learn`) の変更をリョウさんの判断にする。

## リョウさんの判断が要る点
1. 実装案: **案 1 (おすすめ)** / 案 2 / 案 3 (設定を足す。おすすめしない)。
2. すでに履歴に入っている絵文字の学習: (a) そのまま残す (案 1。おすすめ。履歴ファイルの形式を触らない) / (b) 次の起動で消す・読み出しで無視する (案 2 の形。履歴を読み替える変更で、取り消せない場合は先に相談)。
3. この要件を進めるか。絵文字を毎回選ぶ使い方が主なら、効果より手間 (毎回 Space で選ぶ) が増える。

## 未確認
- Mac の azooKey が `TextReplacer` で出す絵文字の学習 (`Converter.learn`) が、実機で第 1 候補を変えるか。Core の `--repro` (テスト用の変換器) では測れない。
- Core の確認は、テスト用の変換器 (`FakeConverter`) と同梱の絵文字辞書で行った。本番の変換器の並びは、候補の後ろに足す順序が同じなので同じ結果になるはずだが、実機では未確認。

## 記録 (ループが書く)
- 計画段階。実装・コード変更なし。
