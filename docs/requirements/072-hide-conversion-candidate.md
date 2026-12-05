---
title: 変換中の Delete で、学習から忘れても残る候補 (辞書の語) を、その入力の間だけ候補から外す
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

## 実装案 (最小のものから)

### 案 1 (おすすめ): その入力の間 (IME の起動中) だけ非表示。保存データ・設定は増やさない
- `CompositionController` に `HashSet<(string Reading, string Text)> _hiddenConversions` を足す (予測の `_forgottenPredictions` と同じ作り。IME を再起動すると空に戻る)。
- `ForgetSelectedConversion` の最後 (引き直しのあと): 引き直した `clause.Text` が忘れる前の `text` のままなら (= 学習を消しても、辞書の語として残った)、`(reading, text)` を `_hiddenConversions` に足し、もう一度 `Reconvert`。→ Mozkey の「履歴削除が先、だめなら非表示」と同じ順序になる。1 回目で学習が消えて別の候補になったときは、非表示にしない (Mozkey ③と同じ)。
- `JapaneseCandidates` の最後で、`_hiddenConversions` にある `(reading, 候補)` を除く。ただし **除かないもの**: 読みそのもの・カタカナ・半角カタカナ (逃げ道)、除くと候補が 1 件も残らないとき。`Reconvert`・文節の組み立て (約 2195・2508・2983 行) はすべて `JapaneseCandidates` を通るので、1 か所で効く。
- 変換結果のキャッシュ (`_conversionCache`・`_liveCache`・`_clauseCache`) の中身にも非表示にした語が残るので、非表示にしたとき既存の 031 と同じく 3 つとも `Clear()`。ライブ変換 (`LiveConvert`) の表示は、文全体の変換結果をそのまま使うので、**ライブ変換の途中の表示は変わらない** (Space で変換に入ると効く)。
- ユーザー辞書の語 (`UserDictionary.Lookup`) も外す。元の登録は消さない。
- Swift・Native・設定・保存ファイルは変えない。キー (Delete) も変えない。
- 得: 利用者のデータ形式・設定が増えない。実装は Core の 1 ファイル。取り消しは IME の再起動で済む。
- 損: 再起動 (ログアウト・IME の入れ直し) で戻る。ライブ変換の途中表示は変わらない。**学習が無い候補でうっかり Delete すると、その語がその間だけ消える** (031 では何も起きなかった動きが変わる)。案内が無いので、起きたことに気づきにくい (案内文は非目標)。

### 案 2: 永続の非表示 (Mozkey と同じ。リョウさんの判断が必要)
- 非表示にした (読み, 文字) を、新しい保存ファイル (例: `hidden-conversions.json`) に書く。または `userdict.txt` に抑制語の形式を足す。
- 得: 再起動後も効く。Mozkey と同じ使い方。
- 損: **利用者の保存データの形式を新設する** (旧版が読めない・書き戻しの競合・バックアップと「学習データをすべて消去」の対象にするか・Windows 版との共有を決める必要)。取り消す画面も要る (「学習した語」タブか辞書アプリの項目)。安全側の条件により、実装せず判断を仰ぐ。

### 案 3: 何もしない (031 で足りる)
- 得: 変更なし。「Delete は学習だけ消す」という説明が単純なまま。
- 損: 辞書にだけある語は、いつまでも消せない。

## minimum の要件 (案 1 を選んだ場合)
1. 変換中 (文節ごとの候補を選べる状態) の Delete が、学習を忘れても同じ候補が先頭に残るとき、その (読み, 文字) をその IME の起動中だけ候補から外し、別の候補を先頭にする。外れなかったとき (学習が消えて別の候補になった) は外さない。
2. 外さないもの: 読み・カタカナ・半角カタカナ・全候補を外すことになる場合。英語の文節・ローマ字の再変換・Shift+Delete・予測の Delete・押しっぱなしの繰り返しは 031 のまま。
3. 保存ファイル・設定・Native の入口・Swift は変えない。

## 非目標 (今回はやらない)
- 永続の非表示 (案 2)。候補ウィンドウの案内文。取り消しの画面。
- ライブ変換の途中表示から外すこと。予測候補の非表示 (`_forgottenPredictions` で既にある)。
- 「学習した語」タブの変更。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/HideConversionTests.cs` (新規。偽の変換エンジンを `ForgetConversionTests.cs` の `ShuuConverter` と同じ作りで) に次を足し、実装前は外れ、実装後は当たる:
  - `Delete_WhenForgetLeavesTheSameCandidate_HidesItAndShowsAnother`: 学習の無い第 1 候補で Delete → 次の候補が先頭、変換中のまま、Delete はアプリに渡らない。
  - `Delete_WhenForgetChangesTheCandidate_DoesNotHide`: 学習のある候補で Delete → 忘れて別の候補。元の語は、あとで別の変換で候補に出る (非表示になっていない)。
  - `HiddenCandidate_StaysHiddenInNextConversion` と `HiddenCandidate_IsNotHiddenForOtherReadings`: 同じ読みを打ち直しても出ない／別の読みの同じ語は出る。
  - `Hide_NeverRemovesLastCandidateOrKanaFallbacks`: 候補が 1 件しか残らない・読み・カタカナは外れない。
  - `Hide_AlsoHidesUserDictionaryCandidate_KeepsEntry`: ユーザー辞書の語は候補から外れ、`UserDictionary` の項目は残る。
- [ ] 031 の既存テストの (e) 「学習が無い語で Delete しても引き直すだけ」は、本要件で動きが変わる。期待を「引き直したあと、別の候補が先頭」に直し、直した理由をこの文書の記録に書く。それ以外の 031 のテスト (`ForgetConversionTests.cs` の他の 17 件) は変えずに通る。
- [ ] 回帰なし: `dotnet run -c Release --project src/Meltype.Core.Tests` 全件通過 (基点は実装前に数えて記録)。`tools/eval-compare.sh` の broken 0 (Delete を使わない正解表は変わらないはず)。
- [ ] Swift は変えないので `swift build -c release --package-path mac` と `MeltypeIME --self-test`・`--convert-eval` の結果が変わらない (回帰の確認だけ)。
- [ ] 文書: `docs/USAGE.md` の Delete の行 (29 行目) に「学習が無く辞書にだけある候補は、その入力の間だけ非表示にする」を足す。`docs/KNOWN_LIMITS.md` に 1 行 (K94 と同じ形: IME の再起動で戻る・ライブ変換の途中表示は変わらない)。

## 実装の手順 (ファイル・関数単位)
1. `src/Meltype.Core.Tests/HideConversionTests.cs` を書き、`dotnet run -c Release --project src/Meltype.Core.Tests -- HideConversionTests` で外れることを確かめる。
2. `CompositionController.cs`: `_forgottenPredictions` (約 405 行) の隣に `_hiddenConversions` を足す。
3. `JapaneseCandidates` (約 2743 行) の `return candidates;` の前に、除外を足す (読み・カタカナ・半角カタカナと、残りが 1 件になるときは除かない)。
4. `ForgetSelectedConversion` (約 3174 行): 引き直し前の `text` を持っておき、`Reconvert(clause)` のあと `clause.Text == text` なら `_hiddenConversions.Add((reading, text))`・3 つのキャッシュを `Clear()`・もう一度 `Reconvert(clause)`。そのあとの `AddOldKana`・`AddTranslations`・`AddRawCandidates` は今のまま。XML コメントに「得・損」を足す。
5. 031 の (e) のテストの期待を直し、`docs/USAGE.md`・`docs/KNOWN_LIMITS.md` を直す。
6. 機械検証 (下)。

## 機械検証の手順
1. 実装前: `dotnet run -c Release --project src/Meltype.Core.Tests` の合格件数を記録。
2. 新しいテストだけ: `-- HideConversionTests` (実装前に外れ、実装後に当たる)。機能を外す (4 の `Add` を消す) と 3 件以上外れることを確かめる。
3. 全件: 上と同じコマンドで、件数が「基点 + 新規」で、失敗 0。
4. `tools/eval-compare.sh <基点の木> . eval/cases <出力>` を実行し、`compare.md` の broken が 0。
5. `swift build -c release --package-path mac` が通る。`MeltypeIME --self-test` が基点と同じ件数で通る。(Swift のコードは変えないので、通るだけ確かめる。)
6. `git diff --stat` に、`CompositionController.cs`・テスト・docs 以外が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
実機は**未確認**。
- [ ] TextEdit: 学習の無い語 (辞書だけの語) の読みを打って Space → 第 1 候補を選んで fn+delete → 別の候補が先頭になり、変換中のまま。Enter で確定し、同じ読みをもう一度打っても、外した語が先頭に出ない。
- [ ] TextEdit: 学習した語 (031 の例) で fn+delete → 学習が消えて別の候補 (非表示にはならず、1 回目で止まる)。
- [ ] Hermes (Mac の入力欄): fn+delete が変換中の候補に効き、前方削除として届かない。
- [ ] LibreOffice: 同じ操作で、変換中のまま候補が変わる。
- [ ] 英語の文節・予測を選んでいる間の Delete・Shift+Delete は今までどおり。
- [ ] IME を入れ直す (ログアウト) と、外した語が戻る。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 031 の他のテストが外れる (031 の動きを変えてはいけない)。
- 実機で、うっかり Delete して外した語が戻せず困る報告が出る → 案 2 の取り消し画面と一緒に判断し直す。
- 実機で、外した語以外の候補の並びが変わる (関係ない第一候補が変わる)。

## 人の判断 (リョウさん)
1. **案 1 (その入力の間だけ非表示。おすすめ) / 案 2 (保存して永続。保存データ形式の新設) / 案 3 (何もしない) のどれにするか。** おすすめ: 案 1。保存データ・設定を増やさず、K94 (予測) の前例と同じ作りで、実機で効き目を見てから案 2 を判断できる。
2. 案 1 で「学習が無い候補でうっかり Delete したときに外れる」ことを許すか (031 では何も起きなかった)。許さない場合は、案内文 (UI) を先に別の要件で足す。

## 記録 (ループが書く)
- 作業ブランチ: `plan/req-072-hide-candidate` (基点 origin/main bac5d95)。計画だけで、実装・実行はしていない。
- 周回数 / 所要時間 / 手戻りの原因 / PR の URL: (実装時に書く)
