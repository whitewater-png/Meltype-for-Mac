---
title: 更新ダイアログに変更点の要約を出し、Homebrew 導入時は brew upgrade を案内する (P4・P6)
status: approved
source: docs/UX_IMPROVEMENTS_2026-12-16.md (P4・P6) / 2026-12-28 提案書 T0-1 (2026-12-28 リョウさん承認)
scope: swift
---

# 159 更新ダイアログに変更点の要約を出し、Homebrew 導入時は brew upgrade を案内する (P4・P6)

## 背景 (誰が、何に困っているか)
- 今の更新ダイアログ (`Updater.swift` の `promptUpdate`) は新しい版の番号だけを出しており、何が変わったのか分からずに「更新する」か判断しにくい (`UX_IMPROVEMENTS_2026-12-16.md` P4)。
- Homebrew (`whitewater-png/meltype-for-mac/meltype-for-mac`) で入れた環境でも「更新する」ボタンが出てしまい、アプリ内更新を行うと Homebrew の管理状態と実物の版が食い違うおそれがある (`mac/homebrew/Casks/meltype-for-mac.rb` の caveats にも注意書きがある。同 P6)。

## 今の動き (既に分かっていること)
- 関係する場所:
  - `src/Meltype.Core/Update/UpdateCheck.cs`: `UpdateCheck.Evaluate` が GitHub Release JSON を検証し、`UpdateInfo(Version, DownloadUrl, Sha256, Size, ReleaseUrl)` の 5 行を返す。Release の `body` は使っていない。
  - `mac/Sources/MeltypeIME/NativeCore.swift`: `evaluateUpdate` が `meltype_update_evaluate` の 5 行を読んで `UpdateOffer` を作る。
  - `mac/Sources/MeltypeIME/Updater.swift`: `canUpdateInPlace` は `~/Library/Input Methods/Meltype.app` とのパス一致だけを見ており、Homebrew 経由かどうかを判別していない。`promptUpdate` は版番号と固定文言だけを `osascript` に渡している。
- 本家 (meltype/Meltype) の扱い: v1.9.0-rc.1 (#3363) で、入れ方 (Homebrew など) に合った更新コマンドを案内する仕組みを取り入れている。

## minimum の要件 (これだけは満たす)
1. **P4 (変更点の要約表示・安全なサニタイズ)**:
   - `UpdateCheck.Evaluate` が GitHub Release JSON の `body` から、利用者向けの短い要約 (`Summary`) を抽出する。
   - 外から来る文字列のため、制御文字 (タブ・改行以外の C0/C1)・Bidi 制御文字 (U+202A〜U+202E, U+2066〜U+2069, U+200E〜U+200F, U+061C)・HTML タグ・URL (`https://...` / `http://...`)・Markdown 画像 (`![alt](url)`)・Markdown 装飾記号 (`#`, `*`, `` ` ``, `>` 等) を安全に取り除き、Markdown リンク `[表示名](URL)` は表示名だけを残す。
   - 最大 600 文字・最大 10 行以内に収め、切り詰めた場合は末尾に `…` を付ける。空なら省略する。
   - `UpdateInfo.ToLines()` は `Summary` が空のときは従来の 5 行のまま維持し、`Summary` があるときだけ 6 行目以降に要約行を出力する (FFI の既存 ABI 互換を維持)。
   - `Updater.swift` の更新ダイアログ (`promptUpdate`) に、要約があるときだけ「主な変更点:」として表示する (従来どおり `osascript` の `argv` で渡し、AppleScript ソースへ埋め込まない)。
2. **P6 (Homebrew 導入の判別と案内)**:
   - 実行中の `Meltype.app` が Homebrew Cask (`meltype-for-mac`) で入ったかを判別する純粋な関数 `InstallOrigin.detect` を `Updater.swift` に追加する。
   - 解決済みパスに `/Caskroom/meltype-for-mac/` を含む場合、または `~/Library/Input Methods/Meltype.app` から動いていて `/opt/homebrew/Caskroom/meltype-for-mac` もしくは `/usr/local/Caskroom/meltype-for-mac` にインストール済みディレクトリが存在する場合は `.homebrew` と判定する。
   - `.homebrew` のときは `promptUpdate` で「更新する」ボタンを出さず (`あとで` / `詳細` のみ)、`brew upgrade --cask meltype-for-mac` で更新するよう案内する。通知 (`notifyIfNew`) の本文も Homebrew 向けに合わせる。
3. **既存動作の不変**:
   - 判定・変換・学習・設定ファイルの形式・通信先 URL (GitHub `releases/latest` と資産 zip のみ) は変えない。

## 非目標 (今回はやらない)
- プレリリースチャンネルの追加や自動更新の実行。
- 1 世代ロールバック (P5)・初回ガイド (P3)・辞書アプリからのアンインストール (P7) (別の要件で扱う)。
- `meltype_update_evaluate` 以外の FFI 変更や ABI バージョン変更。

## 完成条件 (先に決める。機械で判定できる形)
- [x] Core テスト: `src/Meltype.Core.Tests/UpdateCheckTests.cs` に `ReleaseBody_Summary_IsSanitizedAndTruncated` 等を追加し、実装前は赤、実装後は緑になる (`UpdateCheckTests` 17/17 passed)
- [x] Swift 自己検査: `mac/Sources/MeltypeIME/IMESelfTest.swift` に `InstallOrigin.detect` (`.homebrew` シンボリックリンク / コピー / Intel Caskroom / `.inPlace` / `.external`) および `UpdatePrompt` 文面・ボタン生成 (要約あり/なし・Homebrew/通常/外部) のテストを追加し、`Meltype --self-test` 全件 PASS (405 件 PASS)
- [x] Core のテスト全件通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`: 2093/2093 passed)
- [x] 正解表の回帰ゲート (`tools/eval-compare.sh`) が broken 0
- [x] Mac ビルド (`mac/build.sh --no-install`) 成功、`Meltype --self-test` (405 件)・`MeltypeDictionary --self-test` (449 件) 全件 PASS、`tools/check-mac-aot-settings.py` FAIL 0 (刈り込み警告 0 件)
- [x] 独立査読員による査読で止める・直す指摘が 0 (2 周目で 止める 0 / 直す 0)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] zip / pkg で入れた環境で「今すぐ更新を確認する」を押したとき、新しい版があれば変更点の要約と「更新する」ボタンが表示される
- [ ] Homebrew で入れた環境 (または `/opt/homebrew/Caskroom/meltype-for-mac` が存在する状態) で更新ダイアログを開いたとき、「更新する」ボタンが出ず `brew upgrade --cask meltype-for-mac` が案内される
- [ ] 変更点の要約に長い本文・URL・Markdown 記号・引用符が含まれてもダイアログが崩れず、AppleScript エラーにならない
- [ ] 通常の入力・変換・辞書アプリ起動に影響がない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `UpdateCheck.Evaluate` の URL / SHA-256 / サイズ検証を緩める変更が必要になったら止める。
- 通信先が増える設計になったら止める。

## 記録 (ループが書く)
- 着手: 2026-12-28 (Phase A / T0-1 の先行 UX 要件としてリョウさん承認)
- 独立査読 1 周目: 止める 2 (`html_url` 改行インジェクション防止、装飾分割 URL 回避) / 直す 3 (真の O(N) 化、600 文字・サロゲート境界テスト、`InstallOrigin` 完全純粋化と Caskroom 隠しファイル除外) / 任意 5 → 全件修正
- 独立査読 2 周目: 止める 0 / 直す 0 (LGTM)
- 検証: Core 2093/2093 passed、`eval-compare.sh` broken 0、`Meltype --self-test` 405 件 PASS、`MeltypeDictionary --self-test` 449 件 PASS、`check-mac-aot-settings.py` FAIL 0
- 実機確認: 未確認 (チェックリスト 4 項目)
