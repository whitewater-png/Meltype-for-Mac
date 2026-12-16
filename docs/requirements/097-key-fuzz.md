---
title: 打鍵の並びのファズテスト (種を固定した乱数で打ち、例外・表示・JSON の壊れを拾う)
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 Q3)
source: docs/UX_IMPROVEMENTS_2026-12-16.md の Q3 (品質の仕組み)
scope: core
---

# 097 打鍵の並びのファズテスト

## 背景 (誰が、何に困っているか)
- Mac の入口 (`MeltypeSession`) は、入力の処理で例外が起きると `Safely` で握りつぶし、ログ (Error) に書いて入力をリセットするだけ。利用者には「打った文字が確定された・変換ボックスが消えた」としか見えず、不具合として報告されにくい。
- 今のテストは、人が考えた並びだけを打つ。矢印・F キー・Ctrl+Z・格子・予測などを混ぜた、考えていない並びでの壊れ (候補の番号が範囲の外・文節と表示がずれる・JSON が読めない) は見えない。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/MeltypeSession.cs` (`Safely`・`SessionResult.ToJson`)、`src/Meltype.Core/Composition/CompositionController.cs` (`UpdateView` が表示を作る唯一の所)、`src/Meltype.Core/Diagnostics/Log.cs`。
- 握りつぶした例外をテストで拾う仕組みは**既にある**: `Diagnostics.Log.Version` と `Log.Snapshot()` (`UpstreamP46Tests` が同じ使い方をしている)。`Safely` は `Log.Error` を書き、Core で `Log.Error` を書くのはここだけ。だから Core は変えない。
- テストの道具: `CompositionTests.Keyboard` (関所 + 本体 + 偽の変換エンジン。例外はそのまま上がる) と、`MeltypeSession` を偽の変換エンジンで作る形 (`SessionFacadeTests`・`UndoLearningTests` と同じ)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (テストだけ。クラウドからは本家に届かないので未確認)。

## minimum の要件 (これだけは満たす)
1. `src/Meltype.Core.Tests/KeyFuzz097Tests.cs` を足す。種を固定した乱数 (SplitMix64。.NET の `Random` の版に左右されない) で、英字 (大文字は Shift)・語・数字・記号・Space・BackSpace・Enter・Shift+Enter・Tab・Esc・矢印・Shift+←→・F6〜F10・Delete・Ctrl+Z・Ctrl+J/K/L を打つ。
2. 打ち込む先は 5 つの設定: `CompositionTests.Keyboard` の既定・格子 + ATOK スタイル・続けて入力 + ライブ変換、`MeltypeSession` の既定・格子 + トグル + 2 回目の Space など。
3. 毎打鍵で確かめる (どれも本体の作り方から必ず成り立つものだけ):
   - 例外が出ない。`MeltypeSession` では、その打鍵の間にログへ Error が書かれていない (握りつぶした例外が 0)。
   - 表示: 文節 (`Clauses`) をつなぐと表示の文字 (`Text`) になる。変換中は、選んでいる文節・候補の番号が範囲内で、予測は選んでいない。変換していないときは、候補が無く、候補・文節を選んでおらず、格子にせず、選んでいる予測の番号が範囲内。打つ位置 (`Caret`) が表示の範囲内。
   - `SessionResult.ToJson()` が `System.Text.Json` で読めて、consumed・確定 (文字・消す数)・表示 (text・番号・候補・文節・予測の数) が元の値と同じ。
   - `MeltypeSession` では、本体が消すと言った文字 (`DeleteBefore`・`Original`) が、確定を順に当てた入力欄の末尾にある (`LastWordToggleTests` などと同じ確かめ方)。
4. 外れたら、設定の名前・種・何打目か・打鍵の並びと、外れたまま縮めた並び・その並びを打ち直したときの外れ (元と別の外れのことがある) を出す。`KeyFuzz097Tests.Replay(設定, 並び)` で打ち直せる。見つかった並びは `Regressions` に足して残す。
5. 打鍵が状態まで届いたかを数え、届いていなければ外す (入口で跳ね返されたまま通るテストにしない)。ランダムな並びでは、確実に届くと見込めるもの (`Keyboard` 側: 変換中・予測を選んだ状態・文節が 2 つ以上の変換中、`MeltypeSession` 側: 変換中) だけを確かめる。ランダムでは届く並びが少ないもの (格子・打ち直し・確定後の直し (`SessionResult.Toggle`)・消す文字数が 1 以上の確定) は、`Regressions` の手で選んだ並びごとに「届くはずの状態」を書いて確かめる。
6. 確かめる仕組み自体が壊れたものを拾えることを、別のテストで確かめる (壊れた表示を外れにする・例外を投げる変換エンジンで `Safely` が握りつぶした例外を外れにする)。

## 非目標 (今回はやらない)
- 「変換の前後で読みが変わらない」(読みの連結) の不変条件。英語の区間・打ち直し・時間で変わる道があり、必ず成り立つと言い切れないので入れない。
- かな入力 (JIS)・英数 (直接入力)・コード系アプリの設定での打鍵 (次の段で足せる)。
- 候補のクリック (`SelectCandidate`・`SelectPrediction`)・再変換 (`Reconvert`) の乱打。
- Core の判定ロジックの変更。見つかった不具合は、小さく確実なものだけ直し、ほかは報告して判断を仰ぐ。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `KeyFuzz097Tests.Controller_RandomKeys_NoExceptionAndViewStaysConsistent` (3 設定 × 8 種 × 120 打鍵) が通る。**CI で確かめる** (クラウドに .NET が無く未実行)。
- [ ] テスト: `KeyFuzz097Tests.MacSession_RandomKeys_NoSwallowedExceptionAndJsonReadable` (2 設定 × 8 種 × 120 打鍵) が通る。**CI で確かめる**。
- [ ] テスト: `KeyFuzz097Tests.Regressions_StillHold` (手で選んだ 6 つの並び。各並びが書いた状態まで届く) が通る。**CI で確かめる**。
- [ ] テスト: `KeyFuzz097Tests.Generator_CoversEveryKeyAndIsDeterministic` (同じ種で同じ並び・特別なキーが全部出る・書き出しと読み直しの往復) が通る。**CI で確かめる**。
- [ ] テスト: `KeyFuzz097Tests.Checks_CatchBrokenViewAndSwallowedException` (壊れた表示・握りつぶした例外を外れとして拾う) が通る。**CI で確かめる**。
- [ ] 時間: このクラスで 5 秒以内を目安 (CI のログの全体時間で見る。未計測)。超えるなら `KeysPerSeed`・`SeedsPerSetup` を減らす。
- [ ] 回帰なし: Core のテスト全件通過 (テストを足すだけで Core は変えない。正解表は変わらない)。**CI で確かめる**。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] Mac で `dotnet run -c Release --project src/Meltype.Core.Tests -- KeyFuzz097` が通り、時間が数秒で収まる (未確認)
- [ ] (このテストは Core だけ。IME の画面・入力欄の挙動は変えていないので、実機の入力欄での確認項目は無い)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- ファズで見つかった不具合を直すのに、判定ロジック・入力の経路・設定や学習のファイル形式を変える必要があるとき (直さずに、再現の並びを報告する)。
- 不変条件が本体の作りとして成り立たないと分かったとき (その不変条件を外す。不具合として残すかは人が決める)。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きとテストを作った (ブランチ req/097-key-fuzz)。クラウドに .NET が無く、ビルド・実行・時間は**未確認** (CI で確かめる)。初回の CI で不具合が見つかったら、出力の「縮めた打鍵」を報告に写して判断を仰ぐ。
- 2026-12-16 クラウド: 査読 1 周目の指摘を直した (縮めた並びの外れも出す・届いた状態を数えて確かめる・私用領域の文字をエスケープで書く・Regressions に打ち直しの並びを足し、各並びの届くはずの状態を確かめる)。届く見込みはコードと並びを読んだ見積もりで、未実行 (CI で確かめる)。
