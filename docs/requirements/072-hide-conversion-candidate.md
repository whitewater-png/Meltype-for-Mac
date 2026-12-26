---
title: 変換中の Delete で、学習から忘れても残る候補 (辞書の語) を、IME が動いている間だけ候補から外す
status: draft   # draft | approved | done。approved にするのは人
source: 2026-12-05 リョウさん「Aは進めて」(Mozkey 取り込み)。元の発想: Mozkey の README「候補の履歴削除・非表示」/ 要件 031
scope: core     # core (C#) | dictionary | swift (実機必須) | docs
---

# 072 変換中の Delete で、忘れても残る候補を、非表示にする

## 現状確認の結論: **部分的に済み** (「学習から消す」は 031 で済み。足りないのは「非表示」だけ)

| Mozkey の動き | Meltype の今 | 根拠 (実コード) |
|---|---|---|
| 変換中・予測の選択中に 1 キーで操作 | 済み。変換中は Delete (Mac は fn+delete)、予測は Delete | `src/Meltype.Core/Composition/CompositionController.cs` の `case 0x2E when !shift && !clause.IsEnglish && !_reconvertRomaji:` (約 1649 行)、予測は `case 0x2E when _predictionIndex >= 0:` (約 4532 行) |
| 先に履歴 (学習) の削除を試みる | 済み。`ForgetSelectedConversion` が `History.ForgetPair(読み, 文字)` と azooKey の `ForgetConversion` を呼ぶ | 同ファイル `ForgetSelectedConversion` (約 3174 行)、`ConversionPreferences.cs` の `ConversionHistory.ForgetPair`、`src/Meltype.Mac.Native/Exports.cs` の `ForgetConversion` |
| 履歴に無い候補は「非表示」 | **無い**。学習に無い候補 (辞書だけの語) で Delete しても、候補を引き直すだけで同じ候補が戻る | `ForgetSelectedConversion` は `Reconvert` で引き直すだけ。`JapaneseCandidates` (約 2743 行) に除外の仕組みは無い。`src/`・`mac/Sources` を `hidden`・`suppress`・`非表示` で grep し、候補の除外に当たるものは無し (予測の `_forgottenPredictions` だけが近い) |
| 非表示の保存 (ユーザー辞書「非表示候補」) | 無い | 保存の仕組みなし |
| 候補ウィンドウに操作案内を出す | 無い。031 が「UI の案内文の変更」を非目標にした | 031 の非目標 |

「学習した語」タブ (`mac/Sources/MeltypeDictionary/LearnedWordsViewController.swift`) との関係: このタブは **英字の扱い (`languages.json`) の一覧**で、変換の学習 (`conversions.json`)・azooKey の学習は載らない (031 も一覧からの削除は別の要件とした)。本要件はこのタブを触らない。

→ 031 の要件・実装は**そのまま使う**。本要件が足すのは、**Delete で忘れても残る候補を外す部分だけ**。

## 背景 (誰が、何に困っているか)
- 変換エンジンの辞書にだけある語 (学習ではない) が第 1 候補に出続けるとき、今の Delete では消せない。031 の限界にも「ユーザー辞書・専門用語集は消さない」とあるが、辞書側の語 (azooKey の既定辞書) は候補から外す手段も無い。
- 今の挙動: 学習の無い候補を選んで Delete → 候補が引き直されて、同じ候補が先頭に戻る (Core のテストで確認済みの 031 (e)。実機は未確認)。利用者には「何も起きない」と見える。

## 今の動き (既に分かっていること)
- 関係する場所: `CompositionController.cs` の `ForgetSelectedConversion` / `JapaneseCandidates` / `Reconvert` / `_forgottenPredictions` (予測だけ、IME の起動中だけ抑える前例。`docs/KNOWN_LIMITS.md` K94)、`src/Meltype.Core.Tests/ForgetConversionTests.cs`。
- Mozkey の挙動 (README「候補の履歴削除・非表示」の要約): 通常変換中・予測の表示中に `DeleteSelectedCandidate` (標準は Ctrl+Delete)。①まず選択候補の履歴削除を試す。成功ならそこで終わり (非表示にしない)。②履歴の対象でなく、非表示にできる候補なら、読み+文字の組を「非表示候補」(ユーザー辞書の抑制語) に保存。③同じ候補が辞書と履歴の両方から出ているときは、1 回目は履歴だけ消え、2 回目で非表示。④ユーザー辞書の候補も非表示にでき、元の登録は消えない。⑤候補が 1 件も残らなくなる場合・コマンド候補・無効な候補は非表示にしない。⑥候補ウィンドウの下に「Ctrl+Delで履歴削除/候補非表示」と案内。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドから本家に届かない)。

## 実装案 (リョウさんの決定 2026-12-05: 案 1 = IME のプロセスが動いている間だけの非表示。保存なし)

### 案 1 (決定): IME のプロセスが動いている間だけ非表示 (入力欄・書類をまたいで効く)。保存データ・設定は増やさない
**外す条件 (1 つに揃える。→ 要件 140 で、「先頭の候補」から、同梱の英単語・絵文字・記号を飛ばすように変えた)**: 候補を (読み, 文字) で外すのは、**外したあとの先頭の候補が、かな系でないときだけ**。かな系 = 読みそのもの・カタカナ・半角カタカナ。外すと先頭がかな系 (読みのままのひらがななど) になるときは、外さない。かな系の候補そのものは外さない (逃げ道)。外したあとの先頭が決める (一覧の途中にかな系があっても、先頭が非かな系なら外してよい。元から先頭がかな系の一覧は、外さない)。この判定を 1 つの関数 (`FilterHidden(reading, candidates, keep)`。外した語を 1 つずつ順に、外したあとの先頭を見て決める) にして、下のすべての経路が同じ関数を通る。

- 外した組は、入力セッション (入力欄ごとの `CompositionController`) より長生きする共有の持ち主 `HiddenConversions` (新規ファイル。lock で守る) に持つ。本体 (`MeltypeSession.CreateDefault`) が、履歴 `ConversionHistory.Shared` と同じく、全セッションに同じ `HiddenConversions.Shared` を `CompositionOptions.HiddenConversions` で渡す。IME のプロセスを再起動すると空に戻る。セッションごとに持つと、新しい書類で打ち直すと外した語が戻ってしまう (実機で見つかった食い違い)。共有を渡されないとき (テスト) は、そのセッションだけで持つ。上限は共有の集合に対して 30 まで (超えたら最初に外したものから戻す)。
- **押したときの順序 (Mozkey ③と同じ。履歴の削除が先、だめなら非表示)**: `ForgetSelectedConversion` は、`History.ForgetPair` を呼ぶ**前に**、`var hadLearned = History.Get(reading) == text` を覚える。
  - `hadLearned` が true の押下: 学習 (履歴・エンジン) を忘れるだけ。**非表示にしない**。引き直したあと同じ語が先頭に残っても、その押下では外さない。
  - `hadLearned` が false の押下 (履歴に学習が無い。エンジン側だけに学習があるときもここに入る): 学習を忘れ、引き直し、`clause.Text == text` のままなら `(reading, text)` を `_hiddenConversions` に足してもう一度引き直す。外したあとの先頭がかな系になるなど、`FilterHidden` の条件で外せないときは足さない (そのときは 031 のとおり、引き直すだけ)。
  - 理由 (査読の指摘): 引き直し後の `clause.Text == text` だけでは、「学習が無かった」と「学習を消しても同じ語が残った」を区別できない。後者でいきなり外すと、1 回目の Delete で学習も語も両方消えてしまう。
- **除外を入れる場所 (すべて、同じ `FilterHidden` を通す)**:
  1. `JapaneseCandidates` (約 2743 行) の `return candidates;` の前。ここは `ConvertWithEngine` (約 2508 行、エンジンの文節)・ユーザー辞書の語の文節 (約 2195 行)・`Reconvert` (約 3151 行)・ローマ字の再変換 (約 2983 行) が通る。
  2. `Expand` (約 3039 行): `MoreCandidates` (エンジンの候補一覧) を `merged` に混ぜる部分。ここを通さないと、↓ で候補を広げたとき、外した語が戻る。`merged` を作ったあと、`FilterHidden` を通す。ただし**今選んでいる候補 (`current`) は外さない** (選んでいるものを消さない)。
  3. `Prefer` (約 2732 行) を呼ぶ側: `ContextRules.Choose`・`History.Get` (約 2210・2515・3160 行) が返した語や、`Longer` (約 3083 行) が、外した語であれば `Prefer` で先頭に戻してしまう。`Prefer` の中で、`(clause.Reading, text)` が非表示なら、先頭に出さず何もしない。**`Prefer` は今 `static` で `_hiddenConversions` (インスタンスのフィールド) を見られないので、インスタンスメソッドにする** (呼び出しは `Prefer(clause, ...)` のまま変わらない。`static` の呼び出し元が他に無いことは実装時に確認する)。
- キャッシュ: 外したとき、`_conversionCache`・`_liveCache`・`_clauseCache` を 3 つとも `Clear()` する (031 と同じ)。`_liveCache` のキーに非表示の版を入れる必要は無い (外したときに必ず `Clear()` するため)。
- **ライブ変換の途中表示にも効く** (査読の指摘。コードを読んで確認): ライブ変換は `ConvertJapanese` → `ConvertWithEngine` → `JapaneseCandidates` を通るので、外した語は、ライブ変換の表示 (Space を押す前) からも消える。要件書の最初の案の「変わらない」は逆だった。テストで確かめる (完成条件)。
- ユーザー辞書の語 (`UserDictionary.Lookup`) も外す。元の登録は消さない。
- Swift・Native・設定・保存ファイル・キー (Delete) は変えない。

**得**: 利用者のデータ形式・設定が増えない。Core だけ。取り消しは IME の再起動 (プロセスが動いている間は、別の書類・入力欄でも外れたまま)。

**損 (うっかり Delete の被害を含む)**:
- 学習が無い候補で Delete を押すと、031 では「何も起きない」だったのが、その語がその間だけ候補から消える。案内文 (UI) は非目標なので、起きたことに気づきにくい。
- **連続して押すと、次々に外れる**: 1 回目で外れて次の候補が先頭になり、続けて押すと、その次も外れる (押しっぱなしの自動繰り返しは Swift が飲み込むので、1 回ずつ押したときだけ)。かな系だけになる手前で止まるが、辞書の語が何個も外れる。上限 30 (上記) で被害を抑える。
- IME のプロセスを再起動する (ログアウトなど) まで戻らない。別の書類・入力欄で打ち直しても外れたままなので、うっかり外した語を戻す手段が、再起動のほかに無い。
- 予測 (`_forgottenPredictions`) との食い違い: 変換で外した語は予測には効かず、予測で外した語は変換には効かない (別の集合)。
- 外すのは (読み, 文字) の組だけ。同じ文字の別の読みの候補は残る。
- **エンジン側だけに学習があるとき (履歴に無いので `hadLearned = false`)** は、1 回目の Delete で、エンジンの学習も語も両方消える (エンジンが忘れても同じ語を返すとき)。Core には、エンジンが学習していたかが分からないため。「1 回目は学習だけ」(Mozkey ③) になるのは、Core の履歴に学習があるときだけ。

### 案 2 (今回はやらない): 永続の非表示 (Mozkey と同じ)
- 新しい保存ファイル (例: `hidden-conversions.json`) か `userdict.txt` の抑制語の形式を足す。得: 再起動後も効く。損: 利用者の保存データの形式の新設 (旧版が読めない・書き戻しの競合・「学習データをすべて消去」の対象・取り消す画面)。リョウさんの決定で案 1 を先にし、実機で案 1 の効き目を見てから判断し直す。

### 案 3 (今回はやらない): 何もしない
- 031 で足りるとして変更しない。損: 辞書にだけある語は消せない。

## minimum の要件
1. 変換中 (文節ごとの候補を選べる状態) の Delete で、**学習が無かった (押す前に `History.Get(読み) != 表示していた語`)** のに同じ候補が先頭に残るとき、その (読み, 文字) を、IME のプロセスが動いている間 (入力セッションをまたいで) 候補から外し、別の候補を先頭にする。学習があった押下 (学習を忘れるだけ) では外さない。
2. 外すのは、外したあとの先頭の候補 (→ 要件 140 で、同梱の英単語・絵文字・記号は飛ばす) がかな系でないときだけ。かな系 (読み・カタカナ・半角カタカナ) は外さない。
3. 外した語は、`JapaneseCandidates`・`Expand` (↓ で広げた候補)・`Prefer` (文脈ルール・履歴・`Longer`) のどれからも戻らない。ライブ変換の表示からも消える。選んでいる候補は、↓ の広げで消えない。
4. 外せる数は 30 まで。
5. 英語の文節・ローマ字の再変換・Shift+Delete・予測の Delete・押しっぱなしの繰り返しは 031 のまま。保存ファイル・設定・Native・Swift は変えない。

## 非目標 (今回はやらない)
- 永続の非表示 (案 2)・候補ウィンドウの案内文・取り消しの画面・「学習した語」タブの変更・予測と変換の非表示の共有。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/HideConversionTests.cs` (新規。偽の変換エンジンは `ForgetConversionTests.cs` の `ShuuConverter` と同じ作り) に次を足し、実装前は外れ、実装後は当たる:
  - **外れることを確かめるテストは、別の非かな系の候補が出る仕掛けを使う** (`ShuuConverter` は使えない): 補助辞書 (`CandidateDictionary`。同梱の `はし 橋 箸 端`) が足す候補を使い、読み `はし` を、エンジンが 橋 と返す偽のエンジンで変換する。
  - `Delete_WhenNothingLearned_AndSameCandidateStays_HidesItAndShowsAnother`: 学習なし・第 1 候補 橋 で Delete → 別の候補 (箸) が先頭 (かな系ではない)、変換中、Delete はアプリに渡らない。
  - `Delete_WhenLearnedExisted_DoesNotHideOnThatPress_ButHidesOnTheNext`: 学習があり、エンジンが同じ語を返す (忘れない) とき、1 回目は履歴だけ消え 橋 は先頭に残る。2 回目で外れる。
  - `Delete_WhenLearnedExisted_AndEngineForgets_NeverHides`: 学習が消えて別の候補になったとき、外れていない。
  - `HiddenCandidate_StaysHiddenInNextConversion_AndForOtherReadingsItIsNot`: 同じ読みを打ち直しても出ず、別の読みの同じ語は出る。
  - `HiddenCandidate_DoesNotComeBack_ThroughExpandMoreCandidates`: ↓ で候補を広げても (`moreCandidates` が外した語を返しても) 出ない。選んでいる候補は消えない。
  - `HiddenCandidate_DoesNotComeBack_ThroughPrefer`: `History.Get`・`ContextRules.Choose` が外した語を返しても先頭に戻らない。
  - `Hide_NeverHidesAKanaCandidate_EvenWhenItIsTheFirst`: 外す語そのものがかな系 (偽のエンジンが はし に はし を返す) のとき、Delete を重ねても外れず、打ち直しても出る。外す条件は「外す語がかな系でない」かつ「外したあとの先頭がかな系でない」の 2 つ (実装前に赤を確認)。
  - `Hide_IsRefused_WhenTheNewFirstWouldBeKana`: 外したあとの先頭がかな系 (読みのままのひらがな) になるとき、外さない (`ShuuConverter` の しゅう は 週・しゅう・シュウ・ｼｭｳ だけなので、これに当たる)。かな系の候補は外れない。
  - `Hide_AppliesToLiveConversionDisplay`: ライブ変換 ON で、外した語がライブ変換の表示から消える (BackSpace でかなに戻した表示でも)。
  - `Hide_AlsoHidesUserDictionaryCandidate_KeepsEntry`: ユーザー辞書の語は候補から外れ、`UserDictionary` の項目は残る。
  - `Hide_StopsAtTheCap`: 30 を超えて外すと、最初のものから戻る。
- [ ] **031 の既存テストを守る** (書き直しは要らない):
  - `DeleteWhileConverting_WhenTheEngineStillReturnsTheSameWord_ForgetsTheHistoryAndKeepsTheWord` (355 行付近) と (e) `DeleteWhileConverting_WithNothingLearned_JustRedrawsWithoutError` (126 行付近): **書き直さない。変えずに通る** (実コードを確かめた。`ShuuConverter` の しゅう は、引き直すと候補が 週・しゅう・シュウ・ｼｭｳ だけで、週 を外すと先頭が「しゅう」(かな系) になるので、外す処理は拒否され、今までどおり 週 が先頭に残る)。2 回目の Delete も、外れずに変換中のまま。この 2 件が通ることが、「かな系が先頭になるときは外さない」の確認にもなる。
  - 031 のテスト 18 件 (ライブ変換の BackSpace のテスト 227 行付近を含む) は、すべて変えずに通る。通らなければ、031 の動きを変えているので実装を直す。直した理由はこの文書の記録に書く。
- [ ] 共有のテスト (実機で見つかった食い違い。入力セッションごとに持つと、新しい書類で戻る): `HiddenCandidate_IsSharedAcrossSessions_AndComesBackWithANewShare` (同じ共有を渡した 2 つの `CompositionController` で、一方で外した候補が他方でも外れる。共有を作り直すと戻る。共有を渡さないものには漏れない)、`HiddenConversions_IsSafeToUseFromManyThreads` (並行に足しても上限を守る)。`CreateDefault_SessionsShareTheHiddenConversions` (本体が組む `MeltypeSession.CreateDefault` の 2 つのセッションが同じ `HiddenConversions.Shared` を見る。一方で外した候補が他方でも外れる。保存場所はテストの起動時に一時フォルダーにして、利用者の本物のデータに触らない)。`CreateDefault` の `HiddenConversions = HiddenConversions.Shared,` の 1 行を消すと、このテストが赤になる (確認済み)。
- [ ] 回帰なし: `dotnet run -c Release --project src/Meltype.Core.Tests` 全件通過 (基点は実装前に数えて記録)。`tools/eval-compare.sh` の broken 0。
- [ ] Swift は変えないので、`swift build -c release --package-path mac` と `MeltypeIME --self-test` が基点と同じ件数で通る (回帰の確認だけ)。
- [ ] 文書: `docs/USAGE.md` の Delete の行 (29 行目) に「学習が無く辞書にだけある候補は、続けて押すと IME が動いている間だけ外れる (学習があるときは 1 回目は学習だけ忘れる)」を足す。`docs/KNOWN_LIMITS.md` に 1 行 (K94 と同じ形): 再起動で戻る・連続で押すと次々外れる (上限 30)・予測とは別の集合・外すのは (読み, 文字) だけ。

## 実装の手順 (ファイル・関数単位)
1. `HideConversionTests.cs` を書き (`CompositionTests.Keyboard` の補助辞書は同梱のものがそのまま入る)、`dotnet run -c Release --project src/Meltype.Core.Tests -- HideConversionTests` で外れることを確かめる。
2. `CompositionController.cs`: `_forgottenPredictions` (約 405 行) の隣に `_hiddenConversions` (上限 30、追加順を持つ `List` と `HashSet` の組か、`LinkedList`) を足す。
3. `FilterHidden(reading, candidates, keep)` を足す: 外した語を 1 つずつ、外したあとの先頭がかな系でないときだけ外す。`keep` は選んでいる候補 (外さない)。かな系は `{reading, ToKatakana(reading), ToHalfWidthKatakana(reading)}`。
4. `JapaneseCandidates` の `return candidates;` の前で `FilterHidden`。
5. `Expand`: `merged` を作ったあと (`clause.Candidates = merged` の前) に `FilterHidden(..., keep: current)`。`clause.Index` は `IndexOf(current)` のまま。
6. `Prefer`: `static` を外してインスタンスメソッドにし、`(clause.Reading, text)` が `_hiddenConversions` なら、何もしない。
7. `ForgetSelectedConversion`: `ForgetPair` の前に `hadLearned` を取る。引き直しのあと、`!hadLearned && clause.Text == text` なら `TryHide(reading, text)` (上限・`FilterHidden` の条件を見る) → 成功したら 3 つのキャッシュを `Clear()` → `Reconvert(clause)` → 既存の `AddOldKana`・`AddTranslations`・`AddRawCandidates`。XML コメントに得・損を足す。
8. 031 の 2 件のテストを直し、`docs/USAGE.md`・`docs/KNOWN_LIMITS.md` を直す。
9. 機械検証 (下)。

## 機械検証の手順
1. 実装前: `dotnet run -c Release --project src/Meltype.Core.Tests` の合格件数を記録。
2. 新しいテストだけ: `-- HideConversionTests` (実装前に外れ、実装後に当たる)。機能を外す (7 の `TryHide` を呼ばない) と、4 件以上外れることを確かめる。`Expand` と `Prefer` の除外を 1 つずつ外すと、対応するテストが外れることも確かめる。
3. 全件: 件数が「基点 + 新規」で、失敗 0。031 のテスト (`-- ForgetConversionTests`) も単独で通る。
4. `tools/eval-compare.sh <基点の木> . eval/cases <出力>` の `compare.md` で broken 0。
5. `swift build -c release --package-path mac` が通る。`MeltypeIME --self-test` が基点と同じ件数で通る。
6. `git diff --stat` に、`CompositionController.cs`・テスト・docs 以外が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
実機は**未確認**。
- [ ] TextEdit (ライブ変換 OFF): 学習の無い語 (辞書だけの語) の読みを打って Space → 第 1 候補で fn+delete → 別の候補が先頭になり、変換中のまま。Enter で確定し、同じ読みをもう一度打っても、外した語が先頭に出ない。
- [ ] TextEdit (ライブ変換 ON): 同じ読みを打つと、ライブ変換の表示にも外した語が出ない。Space で変換に入っても同じ。
- [ ] TextEdit: 学習した語 (031 の例) で fn+delete → 1 回目は学習だけ消える (別の候補になるか、同じ語のまま残る)。同じ語のまま残ったときの 2 回目で、外した後の先頭がかな系でなければ、語が外れる。
- [ ] ↓ で候補を広げても、外した語が出ない。選んでいる候補は消えない。
- [ ] 連続で fn+delete を何度か押す: 次々外れるが、外したあとの先頭がかな系 (ひらがな) になるところで止まる。
- [ ] Space で 2 番目以降の候補を選んで Delete: 何も外れず、先頭に戻るだけ (学習が無く、先頭の語ではないため)。
- [ ] 英語の文節・予測を選んでいる間の Delete・Shift+Delete は今までどおり。
- [ ] Hermes (Mac の入力欄)・LibreOffice: fn+delete が変換中の候補に効き、前方削除として届かない。
- [ ] 非表示にした語は、同じ書類で打ち直しても、**新しい書類・別の入力欄で打っても**外れたまま。IME を入れ直す (ログアウト) と戻る。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 031 のテスト (上の 2 件以外) が外れる。
- 実機で、うっかり Delete して外した語を、戻す方法が無くて困る報告が出る → 案 2 (取り消しの画面つき) と一緒に判断し直す。
- 実機で、外した語以外の候補の並びが変わる。
- ライブ変換の表示で、外した語の位置が空白になる、またはかな系が先頭になる。

## 人の判断 (リョウさん)
- **決定済み (2026-12-05 リョウさん、おすすめどおり)**: 案 1 (IME のプロセスが動いている間だけの非表示、保存なし)。ひらがな (読み) が先頭になる非表示はしない (かな系以外の候補が 1 件以上残る場合だけ)。うっかり Delete の被害は「損」に書く。
- 残る判断: 外せる数の上限 30 (本文の数。実機の様子で変えてよい) と、実機で案内文 (候補ウィンドウの下の一言) が要るか。案内文が要るなら別の要件。

## 記録 (実装するときに書く)
- 作業ブランチ: `plan/req-072-hide-candidate` (基点 origin/main bac5d95)。計画だけで、実装・実行はしていない。
- 2 回目の査読の指摘を反映: 031 のテスト 2 件は書き直さず通る (実コードに合わせて直した)・外す条件を「外したあとの先頭がかな系でない」に統一・`Prefer` のインスタンスメソッド化・エンジン側だけに学習があるときの損。
- 査読 (2026-12-05) の指摘を反映: `Expand` の除外・「学習があった押下」の判定・031 のテスト 2 件・ライブ変換にも効く・`Prefer` 側の除外・外す条件を 1 つに・連続 Delete の被害・予測との食い違い。
- 実装 (2026-12-05): `CompositionController.cs` (`_hiddenConversions`・`FilterHidden`・`CanHide`・`Prefer` のインスタンス化・`Expand`・`ForgetSelectedConversion`)、新規 `HiddenConversions.cs` (上限 30)、`HideConversionTests.cs` (10 件)。Core のテストは 1417 → 1427 全件通過。031 のテスト 18 件は変更なし。
- 赤の確認: 実装前の Core で `HideConversionTests` は 3/10 だけ通った (通った 3 件は守りのテスト: エンジンが忘れるときは外さない・先頭がかな系になるときは外さない・上限)。変異確認: 外す処理を消すと 7 件が外れる。`Expand` の除外だけ・`Prefer` の除外だけ・`hadLearned` の判定だけを消すと、それぞれ対応する 1 件が外れる。`_liveCache.Clear()` を消してもテストは通る (031 と同じ。ライブ変換の BackSpace などでほかにも捨てられるため、テストでは検出できない)。
- `eval-compare` (基準木 bac5d95 と比較): broken 0 / fixed 0。Swift・Native は変えていないので、Swift の build と `--self-test` は実行していない。
- 実機は未確認 (チェックリストのとおり)。
- 実機 (TextEdit) で、非表示にした語が、新しい書類で戻ると分かった: 外した組を入力セッションごとに持っていたため。共有の `HiddenConversions` (プロセスで 1 つ) に移し、複数セッションのテストを足した。
- 査読で、`CreateDefault` の共有の 1 行を消してもテストが緑のままと分かった。`CreateDefault` を通すテストを足し、1 行を消して赤を確認。テストの保存場所を一時フォルダーにする設定を `Program.Main` に足した (指定済みならそれに従う)。
