---
title: efibootmgr のような efi で始まるコマンド名が、えふぃ + 英字に割れる
status: approved (定期タスクによる自動承認。元: docs/voice/2026-11-30.md 候補 1)
source: docs/voice/2026-11-30.md (ブランチ voice/2026-11-30) 候補 1 / 本家 #2607
scope: dictionary
---

# 064 efibootmgr のような efi で始まるコマンド名が、えふぃ + 英字に割れる

番号について: main の最大は 061 だが、開いている PR #57 が 062、PR #59 が 063 を使っているので、064 にした (LESSONS 2026-11-23)。

## 背景 (誰が、何に困っているか)
- 本家 #2607 (2026-11-30、Windows 11・1.7.1。声の文書の要約を通したもの): Codex の入力欄で `efibootmgr` + Space と打つと `エフィbootmgr` になる (期待 `efibootmgr`)。本家の bot は main と 1.8.0-pre.2 で再現した。
- この fork でも同じ型で起きる。今の挙動 (Core の `--repro`、最後のキーは Enter、2026-12-01、`origin/main` a54df42。実機は未確認):

  | 打鍵 | 表示 | 確定 |
  |---|---|---|
  | `efibootmgr` | `えふぃbootmgr` | `えふぃbootmgr` |
  | `efivar` | `えふぃvar` | `えふぃvar` |
  | `efistub` | `えふぃstub` | `えふぃstub` |
  | `efivars` | `えふぃゔぁrs` | `えふぃゔぁれ` |
  | `efibootmgrwotsukau` | `えふぃbootmgrをつかう` | `えふぃbootmgrをつかう` |
  | `efi` | `えふぃ` | `えふぃ` |
  | `uefi` | `うえふぃ` | `うえふぃ` |

  `ebpf`・`efsck` は今も英字のまま確定する。`efivarfs` は base では 表示・確定とも `えふぃvarfs` で、この要件の後は `efivarfs` になる (`efivar` が頭に付く形。査読 1 周目で実測)。

## 今の動き (既に分かっていること)
- 頭の `e`・`fi` が えふぃ と読めて、残りの `bootmgr`・`var`・`stub` だけが英字で残る。4 語は英単語の一覧 (`dictionaries/english.txt`・`english-words.txt`) に無い。要件 021 (`pazolite`)・014 (`pixiv`) と同じ型。
- 試しに `english.txt` に `efibootmgr efivar efistub` を足すと、3 語は単独でも助詞が続く形でも英字のまま確定した (2026-12-01、作業ツリーで試して戻した)。
  - `efivar` だけを足すと、`efivars` (`/sys/firmware/efi/efivars` の名前) は 表示・確定とも `えふぃゔぁrs` になる (base の確定は `えふぃゔぁれ`)。どちらも望ましい形ではないので、`efivars` も一緒に足す。
- `docs/KNOWN_LIMITS.md` に 4 語を名指しした記載は無い (K06 は一般的な書き方)。
- 本家の扱い: 未確認 (クラウドから本家に届かない)。

## minimum の要件 (これだけは満たす)
1. `efibootmgr`・`efivar`・`efivars`・`efistub` を英字のまま確定する。次のどの形でもそうなる:
   - 単独
   - 助詞 (`wo`・`de`・`no`) が続く形。助詞と後ろの日本語はかなになる
   - 前に日本語がある形 (`kyouhaefibootmgrwotsukau`)・前後に引数がある形 (`sudo efibootmgr -v`)

   表示と確定が同じになる。
2. 次の形は今のまま守る:
   - `efi` → `えふぃ`、`uefi` → `うえふぃ` (どうするかは人が決める。この要件では変えない)
   - かなのまま: `efumi`・`efiwo`・`fiewo`・`efude`・`ebifurai`

## 非目標 (今回はやらない)
- `efi`・`uefi` 単独を英字にすること (えふぃ と読める綴りで、人の判断が要る)。
- 「かなに読める頭 + 英単語」の型全般 (`antigravity` → `あんちgravity`・`sideload` → `しでload`。docs/voice/2026-11-22.md 候補 1)。判定ロジックは変えない。辞書 (`english.txt`) に 4 語足すだけ。
- 4 語自体の打ち間違い (`efibootmg`・`efivr` など) を直すこと。
- ほかの `efi` で始まる名前 (`efitools`・`efidisk` など) を先回りして足すこと。

## 受け入れる変化 (base と比べて分かったこと。受け入れてよいかは人が判断する)
査読 1 周目の査読員が、base (`origin/main` a54df42) とこのブランチを Core で比べた (2026-12-01、最後のキーは Enter。実機は未確認)。
1. 4 語を打ちかけて途中で Enter した形は、表示だけが英字に変わり、確定は base と同じ (表示と確定のずれ。要件 021 の `pazol` と同じ、辞書の語の接頭辞に前からある型)。

   | 打鍵 | base の表示 / 確定 | この要件の後の表示 / 確定 |
   |---|---|---|
   | `efiv` | えふぃv / えふぃv | efiv / えふぃv |
   | `efist` | えfist / えfist | efist / えfist |
   | `efistu` | えふぃsつ / えふぃsつ | efistu / えふぃsつ |
   | `efibootm` | えふぃぼおtm / えふぃぼおtm | efibootm / えふぃぼおtm |
   | `efibootmg` | えふぃbootmg / えふぃbootmg | efibootmg / えふぃbootmg |
   | `maefiv` | まえふぃv / まえふぃv | まefiv / まえふぃv |
   | `kyouhaefist` | きょうはえfist / きょうはえfist | きょうはefist / きょうはえfist |

   `efiva`・`efis`・`efib`・`efibo`・`efiboo`・`efiboot` と、日本語として打ちそうな `efiba`・`efibu`・`efisu`・`efisutabu`・`efibooru`・`maefiva`・`kyouhaefiboo` は、表示も確定も base と同じ。
2. `efistub` のすぐ後ろに母音が続く形は、確定で `s` が残る: `efistubu` えふぃつぶ → えふぃsつぶ、`efistuba` えふぃつば → えふぃsつば、`efistubo` えふぃつぼ → えふぃsつぼ (前に `ma`・`kyouha`、後ろに `wo`・`desu`・`e` が付く形を含めて、査読の境界例の中で 21 件)。base の確定も日本語の語ではなく、どちらも望ましい形ではない (日本語の損失ではないという見方は査読員の推測)。
3. 4 語を含む、ほかの打ち間違いの形も確定が変わる (査読の境界例で、base の確定がすべてかなだった 123 件。上の 21 件を含む)。例: `efivard` えふぃゔぁれ → えふぃゔぁrd、`efivarrs` えふぃゔぁっれ → efivarれ (表示は efivarrs で、表示と確定がずれる。base も えふぃゔぁっrs / えふぃゔぁっれ でずれていた)。日本語の語が壊れた例は無い。
4. `efivarfs` が えふぃvarfs → efivarfs になる (良くなる向き)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/short-words-in-english.tsv` に次の行を足し、実装前は外れ、実装後は当たる
  ```
  efibootmgr	efibootmgr	full
  efivar	efivar	full
  efistub	efistub	full
  efivars	efivars	full
  efibootmgrwotsukau	efibootmgrをつかう	full
  efibootmgrde	efibootmgrで	full
  efivarwo	efivarを	full
  efistubno	efistubの	full
  kyouhaefibootmgrwotsukau	きょうはefibootmgrをつかう	full
  sudo efibootmgr -v	sudo efibootmgr -v	full
  ```
  守る行 (今も当たる): `efumi` → `えふみ`、`efiwo` → `えふぃを`、`fiewo` → `ふぃえを`、`efude` → `えふで`、`ebifurai` → `えびふらい`
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req064_EfiCommands_StayEnglish_AndKanaSpellingsDoNot` を足す。
  - 要点: 上の行と `efi` → `えふぃ`・`uefi` → `うえふぃ` を `BuiltInWordChecker` で打ち、Enter の確定を完全一致で比べる。すべての行で、Enter の直前の表示と確定が同じことも比べる。
  - 実装前は赤。
- [x] 回帰なし: 次をすべて満たす。
  - `tools/eval-compare.sh` の broken 0
  - Core のテスト全件通過
  - `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` がエラー 0
- [x] 境界例: 辞書を足した後の木の `tools/boundary-sweep.sh` (full) で、日本語の損失・英語の損失が 0 件 (LESSONS 2026-11-25)
- [x] 査読: 別エージェントが、4 語の各文字を隣のキーに戻した形・4 語に近い日本語の綴り (語頭と母音の後) を自分で作って base と比べ、4 語を含まない入力で日本語の損失が 0 件 (LESSONS 2026-11-25 の `alma` の型)
- [x] 文書: `docs/KNOWN_LIMITS.md` に該当の記載なし (確認のみ)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す。すべて未確認)
- [ ] ターミナル (zsh): `sudo efibootmgr -v` + Enter → `sudo efibootmgr -v`
- [ ] TextEdit: `efibootmgr` + Enter → `efibootmgr` (変換ボックスの表示と確定が同じか)
- [ ] TextEdit: `efibootmgrwotsukau` + Enter → `efibootmgrを使う` (漢字の形は azooKey による)
- [ ] Safari のフォーム: `efivarwo` + Enter → `efivarを`、`efistub` + Enter → `efistub`
- [ ] TextEdit: `efi` → えふぃ、`efude` → えふで (筆)、`ebifurai` → えびふらい (変わらない)
- [ ] スペルチェッカー: 実機では macOS のスペルチェッカーが 4 語をどう扱うかで、結果が変わり得る。Core は同梱の一覧で測っている。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 辞書に語を足すだけでは直らず、判定ロジックの変更が要るとき。
- 境界例で、日本語の損失が見つかったとき (要件 007・012・042 の教訓)。日本語の損失とは、正しく打った日本語の形が崩れる、または 1 打鍵の打ち間違いの補正が効かなくなること。見つかった語は外し、入れない理由を正解表に固定する。

## 記録 (ループが書く)
- 2026-12-01、クラウドの定期タスク。実装は 1 周 (辞書に 4 語)。実装は上位のモデル、査読は査読員の定義どおり。
- 先に赤: 正解表の直す 10 行が外れ、`Req064_...` が落ちることを、辞書を足す前のコミットで確かめた (査読 1 周目の査読員も自分の worktree で確かめた)。
- 数字 (クラウド Linux、偽の変換エンジン): Core のテスト 1397/1397 passed (出力に「スキップ」8 行)。`tools/eval-compare.sh` (base `origin/main` a54df42) broken 0 / fixed 10 / added 0 / removed 0、合計 932/1043 → 942/1043。`check-dictionaries`・`check-terms` エラー 0。
- 境界例の一括比較 (`tools/boundary-sweep.sh` full、辞書を足した後の木から): 684,142 入力 (e の組 13,947)、日本語の損失 0・英語の損失 0・その他の変化 20 (どれも 4 語とその助詞つきの形が英字になった)。
- 査読:
  - 1 周目: 止める 0・直す 2 (`efivarfs` の記述の誤り、「受け入れる変化」の節が無い)・任意 1 (テストの `efiwo` の除外)。3 件とも入れた。査読員の自作の境界例 42,764 入力のうち、4 語を含まない 41,127 入力は確定の変化 0 件。
  - 2 周目: 止める 0・直す 1 (完成条件のテストの要点の文が、直したテストと合わない)・任意 (`efivarrs` の表示の 1 句、記録の更新)。入れた。
- 手戻りの原因: 要件書の `efivarfs` の挙動を、辞書を試しに足した木で測った値のまま base の値として書いた。
- 測れていないこと: azooKey の漢字変換・実機の入力欄 (TextEdit・Safari・ターミナル)・macOS のスペルチェッカー。Windows・Linux は対象外。
- 査読 3 周目: 止める 0・直す 1 (`docs/LESSONS.md` に足した行の列の数)。直した (この直しは再査読していない)。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/60
