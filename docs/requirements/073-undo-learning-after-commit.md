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

## 日英の学習の扱い (決定: 控えの対象に含める。リョウさんの確認を求める点 B)
確定 1 回で日英の学習を書く場所は 3 つあり、`Learn()` の外にもある (`CompositionController.cs`):
1. `Learn()` の中の `Languages.Remember` (変換の候補から打ったままの英字を選んだ / 英語と判定した語で日本語の候補を選んだ。4132 行付近)。
2. `LearnLanguage()` (3484 行付近。`Commit` の 3314 行から `Learn()` と別に呼ばれる。F10 / F6 / Tab で自分で直した確定。例: `sushi` を F10 で英字にして確定)。
3. `Commit` の F6 の変換ボックスの確定 (3328 行付近。`toggle.Previous.Raws.English` を日本語として覚える)。
- **おすすめ: 3 つとも控えの対象に含める。** 理由: (i) `LanguageMemory.RememberUndoable` / `Undo` が既にあり、呼び出しを置き換えるだけで済む (新しい部品が要らない)。(ii) 含めないと、「誤って F10 で英字にして確定した直後に ⌘Z」で、文字は戻るのに「その語は英語」という学習が残り、次の入力が英語に寄る (利用者が一番困る形)。(iii) 日英の学習は `explicitChoice: true` で強く効くので、取りこぼしの害が履歴より大きい。損: 呼び出しが 3 か所に広がる (`RememberLanguage(word, english, explicit)` の 1 つの補助に集めて、控えの配列に積む形にして、取りこぼしを防ぐ)。
- 含めない案: 実機チェックの「`sushi` を F10 → 確定 → ⌘Z」を外し、日英の学習は取り消さないと文書に書く。コードは小さいが、上の (ii) の害が残るので推奨しない。
- 確定後の F10 / F6 (`TryToggleLastWord`) の学習は、既存の `ToggleUndo.Learning` が別に持つので、この要件の控えには入れない (動きを変えない)。

## 戻しの限界 (履歴の取り消しは完全ではない。テストと文書に書く)
- `ConversionHistory` は 5000 件を超えると古い項目を削る (`Remember` の `MaxEntries`)。確定でその削りが起きていた場合、取り消しても**削られた分は戻らない** (戻すのは確定した読みの項目だけ)。
- `Touch` (そのまま確定したときの回数更新) は保存を 5 秒遅らせる (`TouchSaveDelayMs`)。この要件は `Touch` を戻さない (リョウさんの決定)。`Undo` が `Save()` するとき、遅らせていた `Touch` の保存も一緒に書かれるのは害が無い。戻す前の項目の複製は「`Remember` を呼ぶ直前」に取る。
- 取り消した確定の記録 (`_lastWord`・`_correctable`・`_lastCommitText`) は、取り消し後に捨てる (実装案 5)。
- 取り消しは、**⌘Z が IME に届いたときだけ**起きる。届かないアプリ・キー配列では、学習は常に残る (決定済みの「入力欄が読めないアプリでは残す」とは別の理由)。

## 実装案 (最小から)

### 案 1 (推奨): 確定の学習を短時間「保留」にし、確定直後の ⌘Z で捨てる。設定の新設なし
Core だけ。保存データの形式は変えない。

1. 取り消し用の控え `PendingLearning` を Core に持つ。**1 回の確定で `Learn()` は複数回走りうる** (`CompositionController.cs` の 591 行 = ↓ で選んだ文節までの部分確定、1995 行 = `TakeFixedClauses` (固定した文節を先に学習)、3309・3313 行 = `Commit` の変換中 / 固定した文節)。例: 固定した文節 + 残りを確定すると、1995 行と `Commit` で 2 回走る。そこで控えは 1 つの枠ではなく **配列 `_pendingLearning` (確定の順)** とし、「⌘Z の 1 回で、保留中の全部を逆順にまとめて戻す」。さらに **新しい確定の `Learn()` が始まる前に、前の確定の保留が (取り消されずに) 残っていれば先に投入して空にする** (部分確定を 1 文節ずつ続けたとき、取り消せるのは最後の 1 回分だけになる。それより前は確定済みとして学習を残す)。ただし同じ確定の中の複数回の `Learn()` (固定した文節 + 残り) は、確定の入口 (`Commit` / 部分確定 / `TakeFixedClauses` を呼ぶ側) で「確定の開始」を 1 回だけ宣言して同じ配列にまとめる。1 回分の控えの中身は、確定 1 回分の (a) `ConversionHistory` の覚える前の項目 (b) `LanguageMemory.RememberUndo` の配列 (`Learn()` の中の日英の記録、`LearnLanguage()`、F6 の変換ボックスの `Languages.Remember` のすべて。下の「日英の学習の扱い」) (c) `TranslationHistory` の覚える前の項目 (d) 変換エンジンへ渡すはずだった `(context, clauses)`、(e) 確定した文字列 (入力欄の末尾との照合用)・確定時刻。
2. 変換エンジン (azooKey) への学習 (`LearnConversion` の裏スレッドへの投入) だけは**投入を保留**する: 控え (d) に入れて、次のどれかで投入する — 次のキー (取り消しの ⌘Z 以外)・`CommitPending`・フォーカスの移動 (`commit` が呼ばれる)・マウス押下 (`ForgetLastCommit`)・次の確定の `Learn()` の前。**タイマーは使わない** (リョウさんの決定: 簡易版)。保留は時間では切らず、最長で次のイベントまで。取り消し (⌘Z) の有効期間だけは、確定の時刻から 3 秒 (`LastWordTrustMs` と同じ値) で切る (古い確定を、あとから ⌘Z で巻き戻さないため)。投入するとき (`FlushEngineLearning`) は、分割前の `LearnConversion` が行っていた **`_conversionCache.Clear()` / `_liveCache.Clear()`** と、裏スレッドの終了時の **`Interlocked.Increment(ref _learnGeneration)`** を、保留に合わせて動かす (投入の時点で捨てる・投入した学習が終わったときに世代を進める)。取り消して捨てたときは学習が起きないので、どちらも動かさない。これで azooKey の学習は「戻す」のではなく「そもそも書かない」になり、`forgetMemory` の巻き込みが起きない。
3. 保留の投入の置き場は、下の「投入 (`FlushEngineLearning`) を呼ぶ点」の表のとおり。**`Commit` / `Learn()` の中・末尾では呼ばない** (今の確定の控えを自分で空にするため)。履歴・日英・英訳 (a)(b)(c) は今までどおり確定の瞬間に書くが、控えに戻し方を持つ: `ConversionHistory` に内部用の `RememberUndoable` / `Undo` (覚える前の `Entry` の複製を返す・戻す。`LanguageMemory.RememberUndoable` と同じ作り。保存形式は変えない) を足す。
4. 取り消しの条件 (すべて満たすとき。1 つでも外れたら何もせず、キーはアプリに渡す):
   - 変換ボックスが無い (`!IsComposing`)、控えがあり、確定から 3 秒以内、
   - キーが ⌘Z (Shift 無し。⇧⌘Z は「やり直し」なので対象外)、
   - 入力欄のキャレット前の文字列 (`before`) が読めて、末尾が控えの確定した文字列と一致する (`TryToggleLastWord` と同じ照合。まだアプリが取り消す前なので、末尾が残っているはず)。読めないアプリ (ターミナルなど) では何もしない = 学習は残る (安全側)。
5. 取り消すと、(a)(b)(c) を戻し、(d) は捨て、**`ClearCorrectable()` と `_lastWord = null` を呼び** (確定し直し・確定後の F10 / F6 の記録を、消えた確定に残さない。`_lastCommitText` / `_lastCommitTime` も、取り消した確定の分を空にする。実装時に `CommitText` が何を更新するかを読んで戻す対象を決める)、キーは**飲み込まずアプリに渡す** (アプリの ⌘Z が文字を消す)。診断ログに「確定直後の取り消しなので、学習を残しませんでした」と 1 行 (打った文字は書かない。`Diagnostics.Log.Text` を使う既存の決まり)。
6. Swift は変更なしの見込み。ただし **⌘Z が IME の `handle` に届くかは未確認で、案 1 全体の前提** (下の「実装の手順 第 0 段階」)。コード上は、届けば `InputController.swift` の `handle` → `KeyMapping.virtualKey` (`kVK_ANSI_Z` → 0x5A) → `NativeCore.handleKey` へ `command` つきで渡る。しかし `docs/EXPERIMENT_2-2_HOST_CONTEXT.md` (145 行) は、Cocoa のアプリではメニュー (編集 → 取り消す) が先にキーを処理するので Cmd+V などは IME に届かない見込み (未確認) と書いている。⌘Z も同じ可能性がある。届かなければ案 1 は採れない。

得: 設定が増えない。azooKey の以前の学習を巻き込まない。変換エンジンの学習は「書かない」ので取り消せない書き込みが無い。Mozkey と同じく取り消せるのは直後だけ (過去の学習は触らない)。
損: (i) azooKey への学習が、次のキー・フォーカス移動・マウスまで遅れる (最長は、その後何もしない間)。続けて打つ通常の使い方では、次のキーで投入されるので影響が小さい見込み。実測が要る。(ii) 保留中にプロセスが落ちると、その分の azooKey 学習が失われる。(v) 履歴の戻しは完全ではない (下の「戻しの限界」)。(iii) 登録提案の回数 (`RecordSuggestions`)・使用回数 (`TouchUsed`) は戻さない (差は小さいが、取り消しても 1 回分数えたまま。リョウさんの決定で戻さない。戻すなら `DictionarySuggestions` にも取り消しを足す)。(iv) アプリの ⌘Z が実際に効いたか (文字が消えたか) は検知しない。アプリが ⌘Z を無視しても学習は消える (Mozkey の README も同じ限界を書いている)。

### 案 2: 学習はそのまま書き、確定直後の ⌘Z で「確定した (読み, 文字)」を忘れる (要件 031 の道を流用)
確定した文節の (読み, 文字) について、`ConversionHistory.ForgetPair` と `ForgetConversion` (azooKey の `forgetMemory`) を呼ぶ。
得: 部品が既にあり、変更は小さい (控えは確定した文節の一覧だけ)。
損: 履歴は、同じ読みの以前の語・回数が戻らず消える。azooKey は表層形で消すため、**ほかの読みの、以前から正しく覚えていた学習も巻き込む** (要件 031 の測定で、関係ない読みの 2〜3 番目・第一候補が変わった)。取り消せない。「直前の確定の学習だけ」という約束を守れない。→ 推奨しない。

### 案 3: 何もしない
確定後は設定「学習した語」(辞書アプリ) や、変換中の Delete (要件 031) で直す。得: コード無し。損: 確定直後の「あっ違う」に使える道が無い (確定前の Delete は、確定してしまったら使えない)。

### 案 4 (別の入口。⌘Z が届かないときは判断事項 A): ⌘Z 以外のキーも取り消しとみなす
- BackSpace: 確定直後の 1 文字削除は、確定語全体の取り消しとは限らない (末尾の打ち間違いの直しが多いと思われる)。学習を消すと、正しい変換まで学習し損ねる。入れない案を推奨。
- Esc: 確定後の Esc は、アプリに意味があることが多い (ダイアログを閉じる等)。入れない案を推奨。
- 専用キー (例: Ctrl+Z): 新しいキー割り当てで、設定 (割り当ての置き場) が増える。入れない案を推奨。

## minimum の要件 (これだけは満たす) — 案 1 の場合
1. 変換して Enter / Space+Enter で確定した直後 (3 秒以内) に ⌘Z を押し、キャレット前の文字列の末尾が確定した文字列と一致するとき、その確定による (読み → 文字) の履歴・日英の学習・英訳の記録が、確定する前の状態に戻る。⌘Z はアプリに渡る。
2. 同じとき、変換エンジンへの学習は投入されない (保留した分を捨てる)。
3. 確定から 3 秒が過ぎた・次のキーを打った・マウスで動かした・フォーカスが移った・次の確定が始まった場合は、保留した学習が (捨てられずに) 投入され、⌘Z は今までどおり素通り。
4. 取り消しの条件が外れたとき (キャレット前が読めない・末尾が違う・⇧⌘Z・変換ボックスが出ている) は何も起きず、学習は残る。
5. 変換中の Esc / BackSpace・変換中の Delete・確定後の F10 / F6・パスワード欄の動きは変えない。**暗黙の確定 (フォーカス移動・クリック・Ctrl ショートカット) も、変換中 (`converting`) なら `Learn()` が走る** (`Commit(implicitly: true)` でも `Learn()` は `implicitly` を見ない。3309 行)。暗黙の確定が学習しないのは `LearnLanguage` と F6 の箱の日英の学習だけ。なので暗黙の確定でも、`Learn()` が走れば控えは作る (その確定は、フォーカス移動・マウス・修飾キーつきのキーで起きるので、続く保留の投入で実際には取り消せないことが多い。それで構わない)。
6. 保存データ (`conversions.json`・`language-memory`・azooKey の `memory.*`・設定) の形式は変えない。設定の新設なし。ネットワーク・プロセス起動なし。

## 非目標 (今回はやらない)
- 「変換をキャンセルしてひらがなに戻し、そのまま確定したら、ひらがなを選んだ学習として扱う」(Mozkey の別の節)。Meltype は今、Esc で読みに戻して確定しても学習しない (`Learn()` は `Changed` の文節だけを覚える。`c.Text == c.Reading` はそもそも覚えない)。ひらがな表記の好みを学習する別の機能で、履歴の形式 (読み → 文字だけで「ひらがなを選んだ」を区別できるか) に関わるので、リョウさんの決定で今回は入れない)。
- 取り消しのためだけの設定項目・新しいキー割り当て。
- 確定してから 3 秒を過ぎた学習の取り消し (設定「学習した語」と要件 031 の道に任せる)。
- azooKey 側の学習のうち、確定直後の ⌘Z 以外の経路 (予測候補の確定など。保留の対象は `LearnConversion` と同じ入口だけ。予測候補の確定の入口を別に持っていれば、実装時に同じ保留へ入れるかを確かめて報告する)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/UndoLearningTests.cs` を足す (偽の変換エンジンと `ILearningConverter` の偽で、`ForgetConversionTests.cs` の `CompositionTests.Keyboard` の使い方に合わせる)。要点:
  - `Undo_AfterConversionCommit_RestoresHistoryAndSkipsEngineLearning`: 「選び直して確定 → ⌘Z」で履歴が確定前の項目に戻り、偽のエンジンの `Learn` が呼ばれず、⌘Z がアプリに渡る。
  - `Undo_RestoresPreviousEntry_NotJustDeletes`: 同じ読みで前の語を学習済みのとき、取り消すと前の語・回数に戻る (`ForgetPair` のように消えない)。
  - `Undo_LanguageAndTranslation_AreRestored`: 日英の学習・英訳の記録も戻る。日英は 3 つの入口それぞれで確かめる (`Learn()` 内の記録 / `LearnLanguage()` = `sushi` を F10 で英字にして確定 / F6 の変換ボックスの確定)。入口ごとに、⌘Z のあと `LanguageMemory.Get(語)` が確定前の値に戻る。
  - `NoUndo_AfterWindow_OrAfterNextKey`: 期間超過 (時計を差し替える)・次のキー・`ForgetLastCommit`・`CommitPending` のあとは、保留した学習が投入され、⌘Z は素通り。
  - `NoUndo_WhenCaretTextDiffers_OrUnreadable`: `PrecedingText` が末尾不一致 / 読めない (null) のとき、学習は残る。
  - `NoUndo_ForShiftCmdZ_AndWhileComposing`: ⇧⌘Z・変換ボックスが出ているときは対象外。
  - `Undo_Works_AfterEnterDownAndUp`: **押下と離しの両方を打つ** (`CompositionTests.Keyboard.Press` は下→離しの順。Session 経由のテストでは `MeltypeSession.HandleKey` を使う)。Enter で確定 → 次に ⌘Z。Enter の離しの後でも控えが残っていて、取り消せる。押下だけ打つテストにしない (離しの扱いの誤りを見逃すため)。
  - `Flush_IgnoresKeyUpAndModifierKeyDown`: 確定のあと、離し (`IsUp`)・Shift・Ctrl・Alt の押下だけでは控えが投入されない (偽のエンジンの `Learn` の呼び出し回数が 0 のまま)。通常のキーの押下で 1 回投入される。
  - `Flush_NotCalledInsideCommit`: 1 回の確定の直後に、その確定の控えが残っている (⌘Z で戻せる) ことと、同じ Enter の押下の中で投入されていないことを、偽のエンジンの `Learn` の呼び出し回数 0 で見る。
  - `Undo_FixedClausesPlusRest_RestoresBoth`: 変換後に続けて入力 (固定した文節 + 残り) を確定 → ⌘Z で、固定した文節の分と残りの分の両方が戻る (`Learn()` が 2 回走る経路)。
  - `Undo_PartialCommitOneClauseAtATime_RestoresOnlyTheLast`: ↓ で 1 文節ずつ確定したあと ⌘Z → 最後の 1 文節の分だけ戻り、前の文節の学習は残る (次の確定の前に前の保留を投入するため)。
  - `ImplicitCommitWhileConverting_LearnsAndFlushes`: 暗黙の確定 (変換中にフォーカス移動) でも `Learn()` は走る。直後に保留が投入されることを、偽のエンジンの `Learn` の呼び出し回数で見る。
  - `Undo_HistoryOverCapacity_DoesNotRestoreEvictedEntries`: 履歴が上限のとき、確定で削られた古い項目は取り消しても戻らず、確定した読みの項目だけが戻る (限界をテストで固定する)。
  - `Undo_ClearsCorrectableAndLastWord`: 取り消したあと、確定後の F10 / F6 (`TryToggleLastWord`) が効かない (記録が消えている)。
  - `Flush_ClearsConversionCacheAndAdvancesLearnGeneration`: 投入のとき `_conversionCache` / `_liveCache` が捨てられ、学習が終わると `_learnGeneration` が進む (分割前と同じ動き)。取り消したときは、どちらも動かない。
  - `PendingEngineLearning_IsFlushedOnFocusLoss`: フォーカス移動 (`commit`) で保留が投入される (取りこぼさない)。
  - **変異の確認は、機械で判定できる形でテストに残す**: 取り消しの分岐を無効にするテスト用の差し込み (内部用のフラグ 1 つ。例 `TryUndoLastLearning` の先頭の早期 return を切り替える) を用意し、`Undo_MutationCheck_FlagOffTurnsRed` で、フラグを無効にした手順では偽のエンジンの `Learn` の呼び出し回数が 1・`History.Get(読み)` が確定した語のまま、有効にした同じ手順では呼び出し回数が 0・`History.Get` が確定前の値 (null か前の語)、であることを**直接検査する**。1 つのテストが両方を比べるので、取り消しの実装を外す・壊すと必ず赤になる。「人が外して確かめた」と書くだけでは完成条件にしない。
- [ ] 正解表: **追加しない** (変換の判定は変えない。正解表の対象外)。代わりに回帰として、`tools/eval-compare.sh` の broken 0 と、品質テストの基準 (全体 95 %・各カテゴリー 80 %) を満たす。
- [ ] 回帰なし: `dotnet run -c Release --project src/Meltype.Core.Tests` が全件通る (基点の件数を実装の前に記録し、PR に最終の件数を書く)。
- [ ] Swift: Swift を変えない場合も `swift build -c release --package-path mac` が通り、`MeltypeIME --self-test` が終了コード 0。Swift を変えた場合は `--self-test` に該当の確認を足す。
- [ ] **第 0 段階の結果が記録されている** (要件書の記録に、TextEdit・Hermes・LibreOffice それぞれで ⌘Z が届いた / 届かなかった。届かなければ実装に進まず、判断事項 A へ)。
- [ ] 保存形式が変わらないこと: `ConversionHistory` の保存の JSON のキー・`LanguageMemory` の保存の形がテストの前後で同じ (既存の `JsonCompatTests` / `LearnedWordsTests` が通ることに加え、取り消し後に保存したファイルが、確定前に保存したファイルとバイト単位で同じ、のテストを 1 件足す)。
- [ ] 文書: `docs/USAGE.md` に 1 行 (「確定した直後に ⌘Z で、その確定の学習も取り消せる」と、ターミナルなど入力欄の文字が読めないアプリでは効かない)。`docs/KNOWN_LIMITS.md` に限界 (損の (i)〜(iv)) を追記。

## 実装の手順 (ファイル・関数単位)

### 第 0 段階 (実装の前。親が実機で行う。実装者は画面を使わない): ⌘Z が IME に届くかの確認
前提 (未確認): Cocoa のアプリはメニュー (編集 → 取り消す) が先に ⌘Z を処理するので、IME の `handle` に届かないかもしれない (`docs/EXPERIMENT_2-2_HOST_CONTEXT.md` 145 行は ⌘V について同じ見込みを書く)。届かなければ案 1 は成り立たない。
1. **取る前に、リョウさんの同意を取る** (トレースは、キーコードと周りの文字の一部をログに書くため。`InputController.swift` の `trace` の説明と `docs/B2-7_DEVICE_VERIFY.md` の手順を参照。確認が終わったら必ず OFF に戻す)。
2. `defaults write io.github.yksr-melt.inputmethod.Meltype MeltypeTraceIMK -bool true` で ON にし、IME を選び直す (反映の確実な手順は `docs/EXPERIMENT_2-2_HOST_CONTEXT.md` の「未確認」を参照)。
3. TextEdit・Hermes・LibreOffice Writer で、それぞれ日本語を 1 語確定したあと ⌘Z を押す。トレースのログに `handle keyCode=6 flags=…(command を含む)` の行が出るかを見る (keyCode=6 は Z)。**確定の直後・変換ボックスが無い状態で**押す。
4. 結果を表にして要件書の「記録」に書く (アプリ・届いた / 届かない・`before` の中身が読めたか)。確認後、`MeltypeTraceIMK` を `-bool false` に戻す。トレースのログは打った文字が入りうるので、文書・コミットには書かず、扱いはリョウさんが決める。
5. 判定: 3 つとも届く → 次へ。**全部届かない → 案 1 は採れず、実装に進まず判断事項 A (代替) をリョウさんが決める。** 一部だけ届く → 効くアプリ・効かないアプリを `docs/KNOWN_LIMITS.md` に書いて進めるかを、リョウさんが決める。

### 第 1 段階以降
1. `src/Meltype.Core/Composition/ConversionPreferences.cs`: `ConversionHistory` に `internal RememberUndo? RememberUndoable(reading, text, fromPrediction)` と `internal void Undo(RememberUndo)` を足す。`RememberUndo` は覚える前の `Entry` の複製 (無ければ null) と読み。`Remember` は `RememberUndoable` を呼ぶ形に寄せ、既存の呼び出しの動きは同じにする。`Touch` は戻さない (リョウさんの決定)。`Undo` は `Version++`・`_usageCache = null`・`Save()` (`ForgetPair` と同じ後始末)。
2. `src/Meltype.Core/Composition/TranslationDictionary.cs` の `TranslationHistory` (106 行): 同じ作りの `RememberUndoable` / `Undo`。
3. `CompositionController.cs`:
   - `PendingLearning` (record) と `_pendingLearning` を足す。`Learn()` の `history.Remember` / `Languages.Remember` / `TranslationHistory.Remember` を `…Undoable` に替え、戻し方を `_pendingLearning` に集める。`LearnConversion()` の `ThreadPool.QueueUserWorkItem` の手前までを「投入の関数 `FlushEngineLearning()`」に切り出し、`Commit` からは控えに入れるだけにする (控えが無い経路 — `Learn()` を呼ばない経路は今までどおり。暗黙の確定でも変換中なら `Learn()` は走るので控えは作る)。
   - `FlushEngineLearning()` の呼び出しは下の表の 5 か所だけ。タイマーは使わない (リョウさんの決定): 保留は次のイベントまで続き、取り消しの有効期間 (確定から 3 秒。`Environment.TickCount64` の差) だけを `TryUndoLastLearning` が見る。実測で足りなければ、タイマーの追加は新しい判断としてリョウさんに諮る。
   - **投入 (`FlushEngineLearning`) を呼ぶ点** (投入 = 控えの azooKey 学習を `LearnConversion` の裏スレッドへ渡し、日英・履歴・英訳の取り消し用の控えは確定済みとして捨てる。控えが空なら何もしない):

     | # | いつ | どこで | 何を投入するか |
     |---|---|---|---|
     | 1 | キー**押下** (`!e.IsUp`) で、修飾キー (Ctrl / Alt / Win / Shift。`VirtualKeys.IsModifier`・`IsShift`) **以外** | `CompositionController.HandleKey` の、`if (e.IsUp) {… return;}` の**後ろ**・`_capturedDown.Add(vk)` の付近・`_heldLetters` の処理より前。**キー離し (`IsUp`) では呼ばない** | 前の確定までの控え全部。この押下で新しく起きる確定の控えは、この呼び出しの後にできるので投入されない |
     | 2 | マウス押下 | `HandleMouse` と `ForgetLastCommit` (クリックでキャレットが動いた) | 全部 |
     | 3 | 暗黙の確定・フォーカス移動 | `CommitPending` の**入口** (中の `Commit(implicitly: true)` が作る控えは、その呼び出しの後に別の点で投入される。#1・#2・#4 のどれかが次に来るまで残る) | 呼び出しの時点の控え (それより前の確定の分) |
     | 4 | キーを経由しない確定の入口 (候補のクリック `SelectCandidate`、予測のクリックなど、`HandleKey` を通らず `Learn()` に至る公開メソッド) | それぞれの公開メソッドの**入口** | 前の確定までの控え |
     | 5 | 取り消し ⌘Z が条件を満たさないとき | `MeltypeSession.HandleKeyCore` の `TryUndoLastLearning` が false を返した後、通常どおり `Feed(down)` → #1 に進む | (#1 が投入するので別の呼び出しは不要) |

     `TryUndoLastLearning` は `MeltypeSession.HandleKeyCore` の中で **`Feed` より前**に呼ぶ (`ToggleDirection` の隣)。⌘Z が取り消せたときは控えが空になるので、続く `Feed(down)` の #1 は何も投入しない。取り消せなかったときは #1 が投入する。
     **キー離しを除く理由 (必須の注意)**: `MeltypeSession.HandleKeyCore` は 1 回のキー操作で `Feed(down)` のあとに `Feed(down with { IsUp = true })` を必ず送る。Enter で確定したあとの Enter の**離し**が `HandleKey` に入るので、`IsUp` の分岐より前に投入を置くと、確定の直後に控えが空になり、⌘Z の時点では何も戻せない。
   - 新しい `public bool TryUndoLastLearning(string? before)`: 取り消しの条件 (上の 4) を確かめ、戻して true。`TryToggleLastWord` の照合 (`NoBreakToSpace` で U+00A0 をそろえる) を再利用する。
4. `src/Meltype.Core/Composition/MeltypeSession.cs` `HandleKeyCore`: `ToggleDirection` の判定の隣に、`!_controller.IsComposing && command && !shift && !control && !alt && vk == 0x5A (Z)` のとき `_controller.TryUndoLastLearning(before)` を呼ぶ。結果にかかわらず **キーは消費せず** (`consumed: false`) アプリへ渡す。
5. `src/Meltype.Mac.Native/Exports.cs`・`mac/Sources/MeltypeIME/*`: 変更なしの見込み。ただし **第 0 段階で ⌘Z が届くと分かったときだけ**。届く場合も、`before` が渡る (読めるアプリ) ことを第 0 段階のトレースで確かめる。
6. テストを足し、`docs/USAGE.md`・`docs/KNOWN_LIMITS.md` を直す。`docs/requirements/README.md` の行は 073 のまま。

## 機械検証の手順
1. 基点: `dotnet run -c Release --project src/Meltype.Core.Tests` の件数と結果を記録。
2. 実装後: 同じコマンドが全件通り、`UndoLearningTests` が追加の件数だけ増える。`Undo_MutationCheck_FlagOffTurnsRed` を含む (取り消しの分岐を壊すと赤になる 1 ケースがテストに残っている)。
3. `tools/eval-compare.sh` を基点と実装後で実行し、broken 0。
4. `swift build -c release --package-path mac` と、`MeltypeIME --self-test` (終了コード 0。`mac/Sources/MeltypeIME/main.swift` の `--self-test`)。
5. 保存形式: 取り消し後の `conversions.json` が、確定前と同じバイト列 (テスト内で比べる)。`git diff --stat` に、保存形式を決めるファイル (`LearningJson.cs` など) が含まれないこと。
6. データを触らない: 実機の `~/Library/Application Support/Meltype` は、テストでは使わず一時フォルダーで動かす (既存のテストの `path: null` / 一時パスの作りに合わせる)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
実機の動きは **未確認**。まず第 0 段階 (⌘Z が IME に届くか) の結果が先で、届かなければ以下は実施しない。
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
- **第 0 段階で ⌘Z が IME に届かないと分かった (全部、または主要なアプリ)。案 1 は採れない。実装に進まず、判断事項 A の代替をリョウさんに判断してもらう。**
- `before` が渡らないなどで、Swift 側の大きな変更が要ると分かった (Swift・保存データの形式に触れる前に止めて、リョウさんに報告する)。
- 取り消しで、確定前より多くを消す (以前の正しい学習が消える) ことが分かった。

## リョウさんの判断が要る点
### 決定済み (2026-12-05 リョウさん。おすすめどおり)
- 取り消しの操作は ⌘Z だけ (BackSpace・Esc・専用キーは入れない)。ただし ⌘Z が届かなければ、下の判断事項 A を決める。
- 「Esc でひらがなに戻して確定したら、ひらがなを選んだ学習にする」(Mozkey の別の節) は今回入れない (別の要件)。
- 登録提案の回数・使用回数 (`RecordSuggestions`・`TouchUsed`) は戻さない。
- azooKey への学習の保留は簡易版 (次のキー・フォーカス移動・マウス・次の確定の前まで。タイマー無し)。
- 入力欄のキャレット前の文字が読めないアプリでは、⌘Z が届いても学習を残す (実際に消えたか確かめられないのに学習だけ消さない)。

### 判断事項 B (確認を求める): 日英の学習も取り消しの対象にするか
上の「日英の学習の扱い」。おすすめ: 対象に含める。リョウさんが「含めない」を選んだら、実機チェックの `sushi` の行を外し、`docs/KNOWN_LIMITS.md` に「日英の学習は取り消されない」と書く。

### 判断事項 A (第 0 段階で ⌘Z が IME に届かなかったときだけ。いまは未確定)
⌘Z が届かないと、案 1 の取り消しの入口が無い。入口の候補と、その問題:
- **BackSpace / Esc は入口にできない**: 確定済みの文字は入力欄の文字なので、BackSpace は 1 文字を消すだけ、確定後の Esc は文字を戻せない (どちらも確定した語まるごとを取り消す動きにならず、確定前の変換中の動きとも別)。入れても「誤って確定した文字を戻す」目的を満たさない。
- **A1 (推奨): Ctrl+Z を、既存の設定「確定した直後の語を Ctrl+' / Ctrl+J で直す」(`ToggleLastWordCtrlKeys`) が ON のときだけ取り消しの入口にする。** Meltype が自分で入力欄の確定した語を消し (`TryToggleLastWord` と同じ「消す前に末尾を確かめる」形。`_host.DeleteBackward`)、学習を残さない。新しい設定項目は作らない (既存の設定の意味を「確定直後の語を直すキー」に広げるだけ)。得: 届く。F6 / F10 と同じ形で作れる。損: 既存の設定の意味が広がる (設定タブの文・要約を直す必要がある。要件 066 の文と同じ場所)。ターミナルでは Ctrl+Z がジョブの停止なので、既定 OFF のままにすることで衝突を避ける。そもそも設定が OFF の人には何も起きない。
- **A2: 専用の設定を新設する** (取り消しのキーを選ぶ)。得: 意味がはっきりする。損: 設定の新設は運用の費用 (設定の画面・文書・テストが増える)。基本方針は「新設なしで入る案を先に」なので、A1 が通らないときだけ。
- **A3: 実装しない (案 3)**。確定後は設定「学習した語」と、確定前の Delete (要件 031) だけ。
おすすめ: ⌘Z が一部のアプリにだけ届くなら、届くアプリで案 1 を入れて限界を KNOWN_LIMITS に書く。全部届かなければ A1。

## 記録 (ループが書く)
- 周回数 / 上位・下位のどちらのモデルか (モデルの名前は書かない) / 所要時間 / 手戻りの原因 / PR の URL
- 計画段階 (2026-12-05): コード変更なし。上の「今の動き」はコードを読んだ結果で、ビルド・テスト・実機は実行していない。azooKey の API の確認は、依存の取得済みのソース (`DicdataStoreState.swift`・`LearningMemory.swift`・`KanaKanjiConverter.swift`) を読んだもの。
