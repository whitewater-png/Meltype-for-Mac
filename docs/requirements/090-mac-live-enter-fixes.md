---
title: Mac 実機で 053 (#30b0e8)・056 (anm)・079 (\sin) が期待どおりにならない 3 件を直す
status: approved   # 2026-12-15 リョウさんの明示の承認（「問題ないです、作業を進めてください」）
source: 実機検証 (2026-12-15、v1.4.0-mac 以降のリリース前確認)
scope: core
---

# 090 Mac 実機で 053・056・079 が期待どおりにならない 3 件を直す

## 背景 (誰が、何に困っているか)
- v1.4.0-mac (2026-12-04) 以降のリリース前実機検証で、要件 053 (`#30b0e8`)・056 (`anm` / `sanm`)・079 (`\sin`) が macOS 実機 (TextEdit、既定設定・ライブ変換 ON) で期待どおりにならないことが分かった。
- 今の挙動 (2026-12-15、macOS 実機 TextEdit、origin/main `f040f89`):
  - `anm` + Enter → `あnm` (期待: `あんm`)、`sanm` + Enter → `さnm` (期待: `さんm`)
  - `\sin` (JIS キーボードの `Option + ¥` で `\`) + Enter → `\しn` → `\しん` (期待: `\sin`)
  - 直前の確定から 1.5 秒以内に `Cmd+A` → `BackSpace` 等で全消しして `#30b0e8` + Enter → `#30b0え8` (ライブ変換 ON で `#30b0絵8`、期待: `#30b0e8`)

## 今の動き (既に分かっていること)
1. **056 関連 (`anm` → `あnm`、`sanm` → `さnm`)**:
   - macOS の `NSSpellChecker` が 2 文字の `"nm"`・`"np"` を英単語と返す。
   - `src/Meltype.Core/Composition/CompositionDetector.cs` の `IsEnglishSpanCore` 末尾 (`return (atEnd && (exact || !conservative)) || span.Length >= 3;`) が、同梱辞書 (`inDictionary`) に無い 2 文字のスペルチェッカー語も日本語のすぐ後ろ (`before < 0`)・末尾 (`atEnd`) で英語区間にしてしまう (1172 行目の `lower.Length >= 3 || inDictionary` と不整合)。
2. **079 関連 (`\sin` → `\しn` → `\しん`)**:
   - JIS キーボードで `\` を打つと `Option + ¥` (`alt = true`) になる。
   - `src/Meltype.Core/Composition/MeltypeSession.cs` の `HandleKeyCore` が `var modifier = control || alt || command;` として `alt = true` を一律アプリのショートカット扱いするため、先頭では変換ボックスに入らず素通しされ、途中 (`kansuu\sin`) でも確定して素通しされる。
3. **053 関連 (確定直後に全消しして `#30b0e8` → `#30b0え8` / `#30b0絵8`)**:
   - 2 秒以上あけて空の入力欄に `#30b0e8` を単独で打つと `#30b0e8` になるが、直前の確定から 1.5 秒 (`OwnCommitTrustMs`) 以内に `Cmd+A` → `BackSpace` 等で消して打ち始めると、`MeltypeSession` / `CompositionController` が `_lastCommitTime` を維持したままにする。
   - その結果、`BeginComposition` がアプリから読んだ `before == ""` を無視して前の確定 (`_lastCommitText`) を `PrecedingTail` に使い、`startsWord == false` となって `#30b0e8` の保護区間が働かない。

## minimum の要件 (これだけは満たす)
1. 同梱辞書 (`inDictionary`) に無い 2 文字のスペルチェッカー語 (`nm`・`np` 等) を、日本語のすぐ後ろ (`before < 0`) で英語区間にしない (`anm` → `あんm`、`sanm` → `さんm`、`anp` → `あんp`)。同梱辞書にある 2 文字語 (`ok`・`pc`・`os` 等) と、先頭・英語の後ろの 2 文字語は今までどおり。
2. `control` / `command` 無しの `alt` (Option) で印刷可能な ASCII 記号 (`CompositionController.StartsWithSymbol` に当たる `\` 等) が来たときは、ショートカットではなく文字入力として変換ボックスに入れる (`Option + ¥` で打つ `\sin` → `\sin`、`kansuu\sin` → `かんすう\sin`)。`Option + 英字` や `Option + 矢印` 等のショートカットは今までどおり素通し・確定する。
3. 変換ボックスが空の状態で修飾キー付きのキー (`Cmd+A` 等) や、末尾の改行・タブ・空白以外を消す `BackSpace`、または Enter・Tab・Space・BackSpace 以外のキー (矢印・Delete 等) をアプリに渡したときは、`OwnCommitTrustMs` の優先期間を打ち切り、次の入力でアプリから読んだ `before` を正として使う。Enter・Tab・Space・改行/空白の直後の BackSpace (`I want ⏎⌫to go`、`日本語␣/tmp/foo`) は今までどおり。

## 非目標 (今回はやらない)
- Swift 側 (`mac/Sources/MeltypeIME/`) の入力経路や `NSSpellChecker` の呼び出し変更。
- `¥` (U+00A5) 自体を `\` として扱う変更 (要件 079 の非目標のまま)。
- `anm` のような 3 文字以上のスペルチェッカー語の扱い変更。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/MacLiveEnter090Tests.cs` に以下 3 系統のテストを足し、実装前に赤になることを確かめた (0/3 → 3/3)。
  - `nm`・`np` を英単語と返す偽の `IWordChecker` を使い、`anm` → `あんm`、`sanm` → `さんm`、`anp` → `あんp` (ライブ変換 ON/OFF 両方)、および同梱辞書 2 文字語 (`kyouhapc`) の守り。
  - `MeltypeSession.HandleKey` で `alt: true, ch: '\\'` を送る `\sin` → `\sin`、`kansuu\sin` → `かんすう\sin`、`Option + a` (`ch: 'å'`)・`Option + 1` (`ch: '1'`) 素通しの守り。
  - `MeltypeSession.HandleKey` で確定直後に `Cmd+A` → `BackSpace` (`before: ""` および Space 確定後の `before: null`)、`BackSpace` のみ (`before: null`)、`ForgetLastCommit()` (`before: null`) の各経路で `#30b0e8` → `#30b0e8`、かつ `Space` 素通し・`Enter` → `BackSpace` の既存挙動の守り。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0 (1180/1281)、Core のテスト全件通過 (1579/1579 passed)、辞書・スクリプト検査通過。
- [x] 査読: 実装者とは別の査読員による確認 (1 周目・2 周目・実機後追加修正 2 周) で最終指摘 0。
- [x] Mac 実機確認: `mac/build.sh` でビルド・インストールし、TextEdit (既定設定・ライブ変換 ON) で `anm` → `あんm`、`anm` 直後に `#30b0e8` → `#30b0e8`、`sanm` → `さんm`、`\sin` → `\sin`、`kansuu\sin` → `関数\sin`、守りの `anb` → `あんb`、`#cafe` → `#かふぇ` を確認。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] TextEdit (ライブ変換 ON・既定設定): `anm` + Enter → `あんm`、`sanm` + Enter → `さんm` (自動入力で確認済み)
- [x] TextEdit (ライブ変換 ON・既定設定): JIS の `Option + ¥` で `\sin` + Enter → `\sin`、`kansuu\sin` + Enter → `関数\sin` (自動入力で確認済み)
- [x] TextEdit (ライブ変換 ON・既定設定): `anm` 確定直後に `Cmd+A` → `Delete` → `#30b0e8` + Enter → `#30b0e8` (自動入力で確認済み)
- [x] TextEdit: 既存の `anb` + Enter → `あんb`、`#cafe` + Enter → `#かふぇ` が変わらない (自動入力で確認済み)
- [ ] Safari・ターミナル等、TextEdit 以外のアプリでの挙動 (未確認)

## 止める条件 (この要件に固有のもの。共通は AGENTS.md §5)
- Swift の入力経路 (`InputController.swift` 等) に変更が必要になる。
- `eval-compare.sh` で broken が 1 件でも出る。

## 記録 (ループが書く)
- 2026-12-15: `origin/main` (`f040f89`) から別 worktree (`req/090-live-conversion-enter`) で実装。Swift 側には触れず Core のみ (`CompositionDetector.cs`・`MeltypeSession.cs`・`CompositionController.cs`) で 3 件を修正。
- テスト: 先に `MacLiveEnter090Tests` を追加して 0/3 赤を確認 → 修正後に全件 1579/1579 passed、`tools/eval-compare.sh` broken 0 (1180/1281)、辞書・スクリプト検査・Mac 専用検査 PASS。
- 査読: 独立した別エージェントで 1 周目 (直す 3・任意 1) → 2 周目 (指摘 0) → 実機確認で TextEdit 空欄が `before: null` を返す事象を拾い `ResetContext()` に切り替え → 追加査読 2 周で最終指摘 0。
- 実機確認 (TextEdit、既定設定・ライブ変換 ON、自動入力): `anm` → `あんm`、`anm` 直後 `#30b0e8` → `#30b0e8`、`sanm` → `さんm`、`\sin` → `\sin`、`kansuu\sin` → `関数\sin`、`anb` → `あんb`、`#cafe` → `#かふぇ` の 7/7 を確認。Safari・ターミナル等は未確認。
