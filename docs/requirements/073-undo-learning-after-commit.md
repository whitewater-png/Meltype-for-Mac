---
title: 誤って確定した直後に、⌘Z でその確定による学習を残さない
status: draft   # draft | approved | done。approved にするのは人
source: 2026-12-05 リョウさん「Aは進めて」(Mozkey 取り込み。Mozkey の README「変換確定直後の取り消しによる学習削除」「変換キャンセル後のひらがな確定学習」)
scope: swift   # Core (C#) が中心。Swift は変更なしの見込みだが実機必須
---

# 073 誤って確定した直後に、⌘Z でその確定による学習を残さない

## 背景 (誰が、何に困っているか)
- 変換して Enter で確定した直後に「違った」と気づいて取り消しても、その誤った変換は学習に入ったまま残る。次から同じ読みで誤変換が先頭に出る (要件 031 の背景と同じ症状。031 は「学習してしまった後で忘れる」道)。
- 参考にした Mozkey の挙動 (README の該当節の要約):
  - 確定直後の短い取り消し可能期間、その確定による Mozc・Zenz の学習を「保留」で持つ。期間中に `Revert` / `Undo` が実際に実行されたら学習を削除する (設定「変換確定直後の取り消しによる学習削除」。初期値 ON)。
  - 削除はキーの物理的な名前ではなく、実際に実行されたコマンドに従う。`Undo` を実行できない入力先では、文字が残ったまま学習だけ消えることを避ける。
  - 取り消し可能期間を過ぎた学習・過去の任意の学習は消さない。アプリ側の Ctrl+Z が成功したかは判定できない (アプリの Undo と学習の削除は独立)。
  - 別の節: 変換中に Esc で読み (ひらがな) に戻して、そのまま Enter 等で確定すると、そのひらがなを「明示的に選んだ」ものとして学習する (今回の対象外。下の非目標)。
- 今の挙動 (実機は未確認。コードを読んだ結果): `Enter` で確定した瞬間に学習が書かれる。確定後に ⌘Z を押しても、Meltype は何もしない (アプリに素通しするだけ)。

## 今の動き (既に分かっていること) — 現状確認の結論: **部分的にある / 「確定後の取り消し」は無い**

| 場面 | 学習 | 根拠 (読んだ場所) |
|---|---|---|
| 変換中 (確定前) に Esc / BackSpace | 取り消しても**学習は起きない** (学習は確定の `Commit()` で初めて書く)。Esc は 変換中 → 読みに戻る → もう 1 回で入力を消す、の 2 段階 (「Esc で一段ずつ戻す」設定が ON のときは 漢字 → ひらがな → ローマ字 と、入力中も一段ずつ戻る) | `src/Meltype.Core/Composition/CompositionController.cs` の `HandleConversionKey` (`case VirtualKeys.Back: case VirtualKeys.Escape:` 1733 行付近)、入力中の Esc (1267〜1280 行付近)、`StepBack` (1809 行) |
| 変換中に Delete (fn+delete) | 選んでいる文節の (読み, 文字) を学習から忘れる (Core の履歴 + azooKey)。**確定前のみ** | 要件 031。`ForgetSelectedConversion` (3170 行付近)、`mac/Sources/MeltypeIME/Converter.swift` の `forgetConversionMemory` |
| **確定した後** に ⌘Z / BackSpace | **学習は残る**。⌘Z・BackSpace は Meltype を素通りし、アプリが消すだけ | `src/Meltype.Core/Composition/MeltypeSession.cs` の `HandleKeyCore`: 変換ボックスが無いとき、F10 / F6 (+ 設定が ON なら Ctrl+' / Ctrl+J) 以外は「アプリに渡す」。渡したキーは `ForgetLastCommit()` (確定し直しの記録を捨てるだけで、学習には触れない。`CompositionController.cs` の `ForgetLastCommit`) |
| 確定後の F10 / F6 | 英語 / 日本語の判定の学習 (`LanguageMemory`) だけ、書き換えを確かめられなかったときに戻す (`ToggleUndo.Learning` → `LanguageMemory.Undo`)。変換の学習 (履歴・azooKey) は戻さない | `CompositionController.cs` の `ToggleUndo` (3558 行)、`TryToggleLastWord`、`src/Meltype.Core/Composition/LanguageMemory.cs` の `RememberUndoable` / `Undo` |
| 確定からしばらくあと | 設定「学習した語」(辞書アプリ) で 1 語ずつ消せる。azooKey 側の学習は一覧に出ない (未確認: `LearnedWordsTests`・辞書アプリで要確認)。全消去もある | `docs/KNOWN_LIMITS.md` K15・K104、`src/Meltype.Core/Composition/LearningData.cs` の `ClearAll` |

- 学習の入口は 1 回の確定 `Commit()` → `Learn()` (`CompositionController.cs` 4132 行) の中に集まっている: 履歴 `ConversionHistory.Remember` (`conversions.json`)・英語 / 日本語の学習 `LanguageMemory.Remember`・英訳の記録 `TranslationHistory.Remember`・登録提案の回数 `RecordSuggestions`・使用回数 `TouchUsed`・変換エンジンの学習 `LearnConversion` (裏のスレッド → Swift `Converter.swift` の `learn` → azooKey `updateLearningData` + `commitUpdateLearningData`)。
- 取り消しの部品の有無: `LanguageMemory.RememberUndo` は既にある。`ConversionHistory` には (読み, 文字) の完全一致で消す `ForgetPair` があるが、**覚える前の項目へ戻す部品は無い** (同じ読みの前の語・回数が失われる)。azooKey には「直前の学習だけ取り消す」API が無い (`forgetMemory` は候補を作る語の表層形を長期記憶から消す。**以前の別の学習も巻き込み、取り消せない**。`DicdataStoreState.swift` / `LearningMemory.swift` で確認)。一方で `updateLearningData` は一時メモリに積むだけで、`commitUpdateLearningData` を呼ぶまで永続化されない (同ファイルの注記)。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドからは本家に届かない)。
- Mozkey のコードは写さない。考え方 (「確定を一定時間保留し、取り消し操作が来たら捨てる」) だけを使う。

## 実装案 (最小から)

### 案 1 (推奨): 確定の学習を短時間「保留」にし、確定直後の ⌘Z で捨てる。設定の新設なし
Core だけ。保存データの形式は変えない。

1. 取り消し用の控え `PendingLearning` を Core に 1 つ持つ (`CompositionController.cs`): 確定 1 回分の (a) `ConversionHistory` の覚える前の項目 (b) `LanguageMemory.RememberUndo` (c) `TranslationHistory` の覚える前の項目 (d) 変換エンジンへ渡すはずだった `(context, clauses)`、(e) 確定した文字列 (入力欄の末尾との照合用)・確定時刻。
2. 変換エンジン (azooKey) への学習 (`LearnConversion` の裏スレッドへの投入) だけは**投入を保留**する: 控え (d) に入れて、次のどれかで投入する — 次のキー (取り消しの ⌘Z 以外)・保留の期間 (3 秒。`LastWordTrustMs` と同じ値から始める) の経過・`CommitPending`・フォーカスの移動 (`commit` が呼ばれる)・マウス押下 (`ForgetLastCommit`)。これで azooKey の学習は「戻す」のではなく「そもそも書かない」になり、`forgetMemory` の巻き込みが起きない。
3. 履歴・日英・英訳 (a)(b)(c) は今までどおり確定の瞬間に書くが、控えに戻し方を持つ: `ConversionHistory` に内部用の `RememberUndoable` / `Undo` (覚える前の `Entry` の複製を返す・戻す。`LanguageMemory.RememberUndoable` と同じ作り。保存形式は変えない) を足す。
4. 取り消しの条件 (すべて満たすとき。1 つでも外れたら何もせず、キーはアプリに渡す):
   - 変換ボックスが無い (`!IsComposing`)、控えがあり、確定から保留の期間内、
   - キーが ⌘Z (Shift 無し。⇧⌘Z は「やり直し」なので対象外)、
   - 入力欄のキャレット前の文字列 (`before`) が読めて、末尾が控えの確定した文字列と一致する (`TryToggleLastWord` と同じ照合。まだアプリが取り消す前なので、末尾が残っているはず)。読めないアプリ (ターミナルなど) では何もしない = 学習は残る (安全側)。
5. 取り消すと、(a)(b)(c) を戻し、(d) は捨て、キーは**飲み込まずアプリに渡す** (アプリの ⌘Z が文字を消す)。診断ログに「確定直後の取り消しなので、学習を残しませんでした」と 1 行 (打った文字は書かない。`Diagnostics.Log.Text` を使う既存の決まり)。
6. Swift は変更なしの見込み (⌘Z は既に `NativeCore.handleKey` へ `command` つきで届く。`InputController.swift` の `handle`)。届かないことが分かれば、その差だけ足す。

得: 設定が増えない。azooKey の以前の学習を巻き込まない。変換エンジンの学習は「書かない」ので取り消せない書き込みが無い。Mozkey と同じく取り消せるのは直後だけ (過去の学習は触らない)。
損: (i) azooKey への学習が最大 3 秒遅れる (その間に同じ読みをもう一度変換すると、まだ効かない。次のキーで投入するので、続けて打つ通常の使い方では影響が小さい見込み。実測が要る)。(ii) 保留中にプロセスが落ちると、その 1 回分の azooKey 学習が失われる。(iii) 登録提案の回数 (`RecordSuggestions`)・使用回数 (`TouchUsed`) は戻さない (差は小さいが、取り消しても 1 回分数えたまま。戻すなら `DictionarySuggestions` にも取り消しを足す。判断事項 3)。(iv) アプリの ⌘Z が実際に効いたか (文字が消えたか) は検知しない。アプリが ⌘Z を無視しても学習は消える (Mozkey の README も同じ限界を書いている)。

### 案 2: 学習はそのまま書き、確定直後の ⌘Z で「確定した (読み, 文字)」を忘れる (要件 031 の道を流用)
確定した文節の (読み, 文字) について、`ConversionHistory.ForgetPair` と `ForgetConversion` (azooKey の `forgetMemory`) を呼ぶ。
得: 部品が既にあり、変更は小さい (控えは確定した文節の一覧だけ)。
損: 履歴は、同じ読みの以前の語・回数が戻らず消える。azooKey は表層形で消すため、**ほかの読みの、以前から正しく覚えていた学習も巻き込む** (要件 031 の測定で、関係ない読みの 2〜3 番目・第一候補が変わった)。取り消せない。「直前の確定の学習だけ」という約束を守れない。→ 推奨しない。

### 案 3: 何もしない
確定後は設定「学習した語」(辞書アプリ) や、変換中の Delete (要件 031) で直す。得: コード無し。損: 確定直後の「あっ違う」に使える道が無い (確定前の Delete は、確定してしまったら使えない)。

### 案 4 (別の入口。判断事項 1 の選択肢): ⌘Z 以外のキーも取り消しとみなす
- BackSpace: 確定直後の 1 文字削除は、確定語全体の取り消しとは限らない (末尾の打ち間違いの直しが多いと思われる)。学習を消すと、正しい変換まで学習し損ねる。入れない案を推奨。
- Esc: 確定後の Esc は、アプリに意味があることが多い (ダイアログを閉じる等)。入れない案を推奨。
- 専用キー (例: Ctrl+Z): 新しいキー割り当てで、設定 (割り当ての置き場) が増える。入れない案を推奨。

## minimum の要件 (これだけは満たす) — 案 1 の場合
1. 変換して Enter / Space+Enter で確定した直後 (保留の期間内) に ⌘Z を押し、キャレット前の文字列の末尾が確定した文字列と一致するとき、その確定による (読み → 文字) の履歴・日英の学習・英訳の記録が、確定する前の状態に戻る。⌘Z はアプリに渡る。
2. 同じとき、変換エンジンへの学習は投入されない (保留した分を捨てる)。
3. 保留の期間が過ぎた・次のキーを打った・マウスで動かした・フォーカスが移った場合は、保留した学習が (捨てられずに) 投入され、⌘Z は今までどおり素通り。
4. 取り消しの条件が外れたとき (キャレット前が読めない・末尾が違う・⇧⌘Z・変換ボックスが出ている) は何も起きず、学習は残る。
5. 変換中の Esc / BackSpace・変換中の Delete・確定後の F10 / F6・暗黙の確定 (学習しない確定)・パスワード欄の動きは変えない。
6. 保存データ (`conversions.json`・`language-memory`・azooKey の `memory.*`・設定) の形式は変えない。設定の新設なし。ネットワーク・プロセス起動なし。

## 非目標 (今回はやらない)
- 「変換をキャンセルしてひらがなに戻し、そのまま確定したら、ひらがなを選んだ学習として扱う」(Mozkey の別の節)。Meltype は今、Esc で読みに戻して確定しても学習しない (`Learn()` は `Changed` の文節だけを覚える。`c.Text == c.Reading` はそもそも覚えない)。ひらがな表記の好みを学習する別の機能で、履歴の形式 (読み → 文字だけで「ひらがなを選んだ」を区別できるか) に関わるので、リョウさんの判断なしには入れない (判断事項 2)。
- 取り消しのためだけの設定項目・新しいキー割り当て。
- 確定してから保留の期間を過ぎた学習の取り消し (設定「学習した語」と要件 031 の道に任せる)。
- azooKey 側の学習のうち、確定直後の ⌘Z 以外の経路 (予測候補の確定など。保留の対象は `LearnConversion` と同じ入口だけ。予測候補の確定の入口を別に持っていれば、実装時に同じ保留へ入れるかを確かめて報告する)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/UndoLearningTests.cs` を足す (偽の変換エンジンと `ILearningConverter` の偽で、`ForgetConversionTests.cs` の `CompositionTests.Keyboard` の使い方に合わせる)。要点:
  - `Undo_AfterConversionCommit_RestoresHistoryAndSkipsEngineLearning`: 「選び直して確定 → ⌘Z」で履歴が確定前の項目に戻り、偽のエンジンの `Learn` が呼ばれず、⌘Z がアプリに渡る。
  - `Undo_RestoresPreviousEntry_NotJustDeletes`: 同じ読みで前の語を学習済みのとき、取り消すと前の語・回数に戻る (`ForgetPair` のように消えない)。
  - `Undo_LanguageAndTranslation_AreRestored`: 日英の学習・英訳の記録も戻る。
  - `NoUndo_AfterWindow_OrAfterNextKey`: 期間超過 (時計を差し替える)・次のキー・`ForgetLastCommit`・`CommitPending` のあとは、保留した学習が投入され、⌘Z は素通り。
  - `NoUndo_WhenCaretTextDiffers_OrUnreadable`: `PrecedingText` が末尾不一致 / 読めない (null) のとき、学習は残る。
  - `NoUndo_ForShiftCmdZ_AndWhileComposing`: ⇧⌘Z・変換ボックスが出ているときは対象外。
  - `PendingEngineLearning_IsFlushedOnFocusLoss`: フォーカス移動 (`commit`) で保留が投入される (取りこぼさない)。
  - 機能を外すと (取り消しの分岐を無効にすると) 上の取り消しのテストが落ちることを、実装者が確かめて PR に書く。
- [ ] 正解表: **追加しない** (変換の判定は変えない。正解表の対象外)。代わりに回帰として、`tools/eval-compare.sh` の broken 0 と、品質テストの基準 (全体 95 %・各カテゴリー 80 %) を満たす。
- [ ] 回帰なし: `dotnet run -c Release --project src/Meltype.Core.Tests` が全件通る (基点の件数を実装の前に記録し、PR に最終の件数を書く)。
- [ ] Swift: Swift を変えない場合も `swift build -c release --package-path mac` が通り、`MeltypeIME --self-test` が終了コード 0。Swift を変えた場合は `--self-test` に該当の確認を足す。
- [ ] 保存形式が変わらないこと: `ConversionHistory` の保存の JSON のキー・`LanguageMemory` の保存の形がテストの前後で同じ (既存の `JsonCompatTests` / `LearnedWordsTests` が通ることに加え、取り消し後に保存したファイルが、確定前に保存したファイルとバイト単位で同じ、のテストを 1 件足す)。
- [ ] 文書: `docs/USAGE.md` に 1 行 (「確定した直後に ⌘Z で、その確定の学習も取り消せる」と、ターミナルなど入力欄の文字が読めないアプリでは効かない)。`docs/KNOWN_LIMITS.md` に限界 (損の (i)〜(iv)) を追記。

## 実装の手順 (ファイル・関数単位)
1. `src/Meltype.Core/Composition/ConversionPreferences.cs`: `ConversionHistory` に `internal RememberUndo? RememberUndoable(reading, text, fromPrediction)` と `internal void Undo(RememberUndo)` を足す。`RememberUndo` は覚える前の `Entry` の複製 (無ければ null) と読み。`Remember` は `RememberUndoable` を呼ぶ形に寄せ、既存の呼び出しの動きは同じにする。`Touch` の取り消しを控えに持つかは判断事項 3 に従う。`Undo` は `Version++`・`_usageCache = null`・`Save()` (`ForgetPair` と同じ後始末)。
2. `src/Meltype.Core/Composition/TranslationDictionary.cs` の `TranslationHistory` (106 行): 同じ作りの `RememberUndoable` / `Undo`。
3. `CompositionController.cs`:
   - `PendingLearning` (record) と `_pendingLearning` を足す。`Learn()` の `history.Remember` / `Languages.Remember` / `TranslationHistory.Remember` を `…Undoable` に替え、戻し方を `_pendingLearning` に集める。`LearnConversion()` の `ThreadPool.QueueUserWorkItem` の手前までを「投入の関数 `FlushEngineLearning()`」に切り出し、`Commit` からは控えに入れるだけにする (控えが無い経路 — 暗黙の確定など学習しない経路 — は今までどおり)。
   - `FlushEngineLearning()` を呼ぶ場所: `HandleKey` の先頭付近 (取り消しの ⌘Z を判定したあと)、`CommitPending`、`ForgetLastCommit`、`HandleMouse`。保留の期間は `Environment.TickCount64` との差で判定し、期間が過ぎたら次の呼び出しで投入する。**期間だけで投入するために、短いタイマー (または Swift 側からの呼び出し) が要る場合は、判断事項 4。** タイマー無しで済ませる (次のキー・フォーカス移動・マウスまで保留。期間を過ぎても最長で次のイベントまで) 簡易版を先に作り、実測で足りなければ足す。
   - 新しい `public bool TryUndoLastLearning(string? before)`: 取り消しの条件 (上の 4) を確かめ、戻して true。`TryToggleLastWord` の照合 (`NoBreakToSpace` で U+00A0 をそろえる) を再利用する。
4. `src/Meltype.Core/Composition/MeltypeSession.cs` `HandleKeyCore`: `ToggleDirection` の判定の隣に、`!_controller.IsComposing && command && !shift && !control && !alt && vk == 0x5A (Z)` のとき `_controller.TryUndoLastLearning(before)` を呼ぶ。結果にかかわらず **キーは消費せず** (`consumed: false`) アプリへ渡す。
5. `src/Meltype.Mac.Native/Exports.cs`・`mac/Sources/MeltypeIME/*`: 変更なしの見込み。⌘Z が `command` つきで `handleKey` に届き、`before` が渡ることを、実装前に `InputController.swift` の `handle` と `KeyMapping.swift` で読んで確かめ、違えば差分を要件書の記録に書く。
6. テストを足し、`docs/USAGE.md`・`docs/KNOWN_LIMITS.md` を直す。`docs/requirements/README.md` の行は 073 のまま。

## 機械検証の手順
1. 基点: `dotnet run -c Release --project src/Meltype.Core.Tests` の件数と結果を記録。
2. 実装後: 同じコマンドが全件通り、`UndoLearningTests` が追加の件数だけ増える。取り消しの分岐を一時的に無効にして、取り消しのテストが落ちることを確かめ、戻す。
3. `tools/eval-compare.sh` を基点と実装後で実行し、broken 0。
4. `swift build -c release --package-path mac` と、`MeltypeIME --self-test` (終了コード 0。`mac/Sources/MeltypeIME/main.swift` の `--self-test`)。
5. 保存形式: 取り消し後の `conversions.json` が、確定前と同じバイト列 (テスト内で比べる)。`git diff --stat` に、保存形式を決めるファイル (`LearningJson.cs` など) が含まれないこと。
6. データを触らない: 実機の `~/Library/Application Support/Meltype` は、テストでは使わず一時フォルダーで動かす (既存のテストの `path: null` / 一時パスの作りに合わせる)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
実機の動き (⌘Z が `handleKey` に届くか・入力欄の文字が読めるか・アプリの Undo が文字を消すか) は **未確認**。
- [ ] TextEdit: 学習の無い状態で `kyouhasamui` 等を打って Space で変換 → 候補を 1 つ選び直して Enter → すぐ ⌘Z。文字が消え、続けて同じ読みを変換すると、選び直した候補が先頭に**出ない**。
- [ ] 同じ手順で、⌘Z を押さずに別のキーを打ってから同じ読みを変換すると、選び直した候補が先頭に出る (学習は残る)。
- [ ] ⌘Z を、確定から 5 秒後に押す: 学習は残る。
- [ ] Hermes (チャット欄): 同じ手順。アプリの ⌘Z の効き方 (文字が消えるか・アプリが ⌘Z を別の動作にするか) を見て、学習と食い違わないか。
- [ ] LibreOffice Writer: 同じ手順。キャレット前の文字が読めない場合は学習が残ること (安全側の動き) を確かめる。
- [ ] ターミナル (zsh): ⌘Z が何も起こさず、学習が残ること。
- [ ] 日英の学習: `sushi` を F10 で英字にして確定 → ⌘Z → 同じ語が、次も今までどおり判定される (英語の学習が付かない)。
- [ ] 設定「学習した語」を開き、取り消した語が一覧に無い。学習データをすべて消去… は今までどおり。
- [ ] 確定後の F10 / F6 と、変換中の Delete・Esc・BackSpace が今までどおり。
- [ ] 取り消した確定の直後に、続けて別の語を変換して確定しても、その語の学習は普通に入る。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- azooKey の学習の保留で、続けて打ったときの変換の質が悪くなる (直前に確定した語が次の変換に効かない) と実機で分かった。
- ⌘Z が `handleKey` に届かない・`before` が渡らないなどで、Swift 側の大きな変更が要ると分かった (Swift・保存データの形式に触れる前に止めて、リョウさんに報告する)。
- 取り消しで、確定前より多くを消す (以前の正しい学習が消える) ことが分かった。

## リョウさんの判断が要る点
1. **取り消しの操作は ⌘Z だけでよいか** (推奨: ⌘Z だけ。BackSpace・Esc・専用キーは、誤って学習を消す/アプリの動作と衝突するので入れない)。他に入れたい操作があれば指定してください。
2. **「Esc でひらがなに戻して確定したら、ひらがなを選んだ学習にする」(Mozkey の別の節) は別の要件にするか** (推奨: 今回は入れない。履歴に「ひらがなを選んだ」を覚えるには、今の履歴が「文字がかな・カタカナのままなら覚えない」規則で守っている振る舞いを変える必要がある。学習データの形式を変える案が出た場合は、実装せず両案を書いて判断を仰ぐ)。
3. **登録提案の回数・使用回数 (`RecordSuggestions`・`TouchUsed`) も取り消しで戻すか** (推奨: 最初は戻さない。差は小さい。戻す場合は `DictionarySuggestions` と `ConversionHistory.Touch` にも取り消しの控えが要る)。
4. **azooKey への学習の保留の終わらせ方** (a: 次のキー・フォーカス移動・マウスまで保留する簡易版 — 推奨。タイマー無し / b: 3 秒のタイマーも足す。プロセス内のタイマーなので、プロセス起動・ネットワークは増えないが、動きが増える)。
5. **キャレット前の文字が読めないアプリ (ターミナルなど) で ⌘Z を押したとき、学習を残すか消すか** (推奨: 残す。実際に消えたか確かめられないのに学習だけ消すのを避ける。Mozkey も同じ考え)。

## 記録 (ループが書く)
- 周回数 / 上位・下位のどちらのモデルか (モデルの名前は書かない) / 所要時間 / 手戻りの原因 / PR の URL
- 計画段階 (2026-12-05): コード変更なし。上の「今の動き」はコードを読んだ結果で、ビルド・テスト・実機は実行していない。azooKey の API の確認は、依存の取得済みのソース (`DicdataStoreState.swift`・`LearningMemory.swift`・`KanaKanjiConverter.swift`) を読んだもの。
