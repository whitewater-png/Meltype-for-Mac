---
title: Antigravity IDE を、コード系アプリの一覧に加える
status: approved   # draft | approved | done。approved にするのは人 (2026-12-27 リョウさんがチャットで承認)
source: 2026-12-27 の実機の確認 (要件 145)。Antigravity IDE で打つと、ふつうのアプリの動きだった
scope: core
---

# 154 Antigravity IDE を、コード系アプリの一覧に加える

**決定 (2026-12-27 リョウさん「加える」)**: 「Antigravity IDE も、コード向けアプリの一覧に加えますか？」への答え。許可は作業ブランチの push と PR 作成まで (main へのマージ・版の更新・公開・IME の入れ替えはしない)。

聞くときに伝えたこと: Cursor と同じ動きになる。引数の後の Space で候補の窓が開かず、打った空白も残る。チャット欄も含めて英数から始まるので、日本語はかなキーを押してから打つ。確定した `to` が残る件は変わらない。

## 背景 (誰が、何に困っているか)
- Antigravity IDE は、Cursor と同じく VS Code を元にしたエディター。Cursor や VS Code は一覧にあるのに、これだけ無いので、日本語入力から始まり、コマンドやコードを打つと変換が始まる。
- 見つけたきっかけ: 要件 145 の実機の確認で、`cp file3 file4` などを Antigravity IDE で打っていた (macOS のログ)。

- 前と後の動き (main `2f3ca607` と、この変更。製品の本体と変換エンジンを、入力欄を通さずに動かした。リョウさんの設定とデータの写し。1 行目のほかは、かなキーを押した後):

| 打鍵 (アプリは Antigravity IDE) | 今 | 直した後 | Cursor |
|---|---|---|---|
| 開いてすぐ `hello` | 日本語入力の打ちかけになる | そのまま入る (英数) | 直した後と同じ |
| `cp file3 file4` + Enter | `cp file3file4` (空白が消える) | `cp file3 file4` | 同じ |
| `echo x log` + Enter | `echo xlog` | `echo x log` | 同じ |
| `make` + Space、`kyouhaiitenki` + Enter | 負け今日はいい天気 | make 今日はいい天気 | 同じ |
| `kyouhaiitenki` + Enter | 今日はいい天気 | 今日はいい天気 | 同じ |

## 今の動き (コードで確かめた。main `2f3ca607`)
- 一覧は `MeltypeSession.MacCodeApps` (bundle ID。大文字小文字は区別しない)。`SetApp` が、アプリ別設定に行が無いときだけ見る。当たると種類が「コード」になり、英数から始まり、コード系アプリの決まり (コマンド・引数・半角の記号) が効く。Swift の側に、別の一覧は無い。
- bundle ID は `com.google.antigravity-ide`。手元の 2.10.0 の Info.plist と、Homebrew cask `antigravity-ide` (「AI Coding Agent IDE」) の `uninstall quit:` で確かめた。
- 本家 (meltype/Meltype) の扱い: 未確認。Mac の一覧は fork のもの。Windows の一覧 (`Settings.CodeApps`) は対象外。

## minimum の要件 (これだけは満たす)
1. `com.google.antigravity-ide` を、アプリ別設定に行が無くても「コード」として扱う。
2. アプリ別設定に行があれば、そちらが優先 (今までどおり)。
3. ほかのアプリの扱いは変えない。

## 非目標 (今回はやらない)
- **Antigravity** (`com.google.antigravity`。Homebrew cask では「Agent orchestration platform」)。名前は似ているが、VS Code を元にした作りではない別のアプリで、エージェントへの指示を書く画面が中心とみて、一般のままにする。
- Space で確定した `to` が、後ろに日本語を続けても と に直らない件 (K31)。加えても直らないとみている (推測。一覧にある Cursor でも残った)。
- エディターの中のチャット欄だけを、日本語から始めること (Mac では、Cursor や VS Code でも入力欄を見分けていない)。

## 受け入れる変化 (Cursor と同じ)
- 日本語入力からでなく、英数から始まる。かなキーで日本語にすると、Meltype が動いている間は覚えていて、ほかのアプリから戻っても日本語のまま。
- 英数の間は、選んだ文字の Shift + Space (再変換) が働かない (コードで確認)。かなキーで日本語にすれば使える。
- 日本語入力中に、打ったままの半角で見えている語 (コマンドの後ろの `x`・`file3`、行の頭の `gpg` など) の後の Space は、候補の窓を開かず、空白になる (要件 139・145。窓は、もう 1 回の Space で開く)。
- 日本語で書くときの読み方も「コード」になる。`make`・`more`・`go`・`date` のようにコマンド名と同じつづりの語は、行の頭や空白の後に単独で打つと英字のまま確定する (README の説明と同じ)。リダイレクト・ファイル名・引数を打ったまま残す決まりも効く (残る形は `docs/KNOWN_LIMITS.md` の K118・K121・K122)。
- 元に戻すには、`config.json` の `AppRules` に、`com.google.antigravity-ide` を「一般」(`General`) とする行を足す。Mac の設定画面には、アプリ別設定が無い。

**追記 (2026-12-28、要件 156)**: 上の「英数から始まる」は、実際の動きと違っていた。コード系アプリに入っても英数には切り替わらず、覚えたモードが無ければ今選んでいる入力モードのまま。チェックリストの 1 番は、要件 156 の実機チェックリスト (第 1 段の 4) に置き換える。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `SessionFacadeTests.SetApp_AddedMacCodeAppsAreCode` に `com.google.antigravity-ide` を足す (実装の前は赤、後は緑)。同じテストに、`com.google.antigravity` は一般で日本語から、の守りを足す
- [x] 正解表: 足さない (アプリの種類は表ごとに決めていて、bundle ID は通らない)
- [x] 回帰なし: `tools/eval-compare.sh` は broken 0 / fixed 0 (1892/1993)。品質テストの出力は main と同じ。Core のテストは 1933/1933 (main 4dc98a37 を取り込んだ後)
- [x] 前後の比較: 製品の経路 (Mac の本体。入力欄は通さない) で、`com.google.antigravity-ide` として同じ打鍵を main と比べる (上の表。直した後は、同じ打鍵の Cursor と全部一致)
- [x] Mac のビルドと自己検査: `mac/build.sh --no-install` 成功。`Meltype --self-test` 293 件・`MeltypeDictionary --self-test` 449 件 PASS、`tools/check-mac-aot-settings.py` は FAIL 0
- [x] 文書: `docs/USAGE.md` のコード系アプリの一覧

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
Antigravity IDE (名前の似た Antigravity ではない) の、新しい無題のファイルで打つ。
1. - [ ] Antigravity IDE を開いて、何も押さずに `hello` → 下線が出ずに、そのまま入る (英数から始まる) (2026-12-28: `hello` と入ったが、英数でなく日本語入力で入っていた。前からの別の件とみられる。下の結果)
2. - [x] かなキーを押して `cp file3 file4` + Enter → 途中で候補の窓が開かず、打ったまま
3. - [x] 続けて `kyouhaiitenki` + Enter → 日本語になる
4. - [x] ほかのアプリに移って戻り、`kyou` → 日本語のまま始まる (Esc で消す)

実機の結果 (2026-12-28、Antigravity IDE 2.10.0): リョウさんの手打ち (普段のデータ、main 4a35414e の版)。返事は「期待通りの結果です」。Antigravity IDE で打ったことは macOS のログで確かめた。
- 1 は空きのままにした。IME のログでは、`hello` の 5 文字が、英数の直接入力ではなく未確定の文字 (下線つき) として入り、Enter で確定していた。`hello` は英単語と判定されるので、見える字は同じになる。入力欄に入ってから 1 ミリ秒以内に、macOS から入力モードの合わせ直しが来ていて、これで日本語入力に戻るとみている。ターミナルと VS Code でも同じ並びで、`docs/AGENT_STATE.md` の「ターミナルに入ったとき、英数から始まらず」の件と同じとみられる。一覧に足すだけのこの要件では直らない。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- ほかのアプリの種類が 1 つでも変わる。
- `mac/` (Swift) を変えないと成り立たない。

## 記録 (ループが書く)
- 2026-12-27 要件書を書いてから、テスト (赤) → 一覧に 1 つ。上位のモデル。1 周。変えたコードは `MeltypeSession.cs` の 1 行だけ。
- 査読 (別のエージェント、下位のモデル) 1 周目: 止める 0・直す 1・任意 3。直すは、Space の後で候補の窓が開かなくなることが「受け入れる変化」に無かったこと。任意も全部入れた (元に戻す方法は、Mac の設定画面に無いので `config.json`。英数の間は再変換が働かない)。2 周目は指摘なし。
- main が 2 回進んだ (要件 153、PR #163) ので取り込んだ。ぶつかったのは文書の表の行だけで、両方を残した。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/164 。main へのマージ: リョウさん「PRができて、通ったらマージ」(2026-12-27)。実機は「マージできたら2回目とまとめて実機で確認して」。
- 2026-12-28 9:03 に、main 4a35414e の版を普段の IME に入れ (リョウさん「始めてよい」)、実機で 4 項目のうち 3 を確かめた。残りは 1 (チェックリストの下)。
