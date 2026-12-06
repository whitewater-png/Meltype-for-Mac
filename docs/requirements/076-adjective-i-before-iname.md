---
title: 〜い + iOS・iMac・iPad・iPhone で、形容詞の い を名前に吸わせない (atarashiiOS が あたらしiOS になる)
status: approved   # 定期タスクによる自動承認。元: docs/voice/2026-12-05.md 候補 1 (voice/2026-12-05 ブランチ)
source: docs/voice/2026-12-05.md 候補 1 / 本家 #2836
scope: core
---

# 076 〜い + iOS・iMac・iPad・iPhone で、形容詞の い を名前に吸わせない

## 背景 (誰が、何に困っているか)
- 本家 #2836 (Windows 11、1.8.0-pre.3): `atarasiiOS` と打つと `新しiOS` になる (期待 `新しいOS`)。形容詞の最後の `い` が `iOS` に吸われる。
- 今の挙動 (Core の `--repro`、origin/main bac5d95、2026-12-06 クラウド): `atarashiiOS` → `あたらしiOS`、`kawaiiOS` → `かわいiOS`、`ookiiOSde` → `おおきiOSで`、`atarashiiMac` → `あたらしiMac`、`kawaiiPhone` → `かわいiPhone`、`atarashiiPad` → `あたらしiPad`。`atarashiiPC` → `あたらしいPC`、`atarashiiiOS` → `あたらしいiOS` は崩れない。
- 表示の時点で `い` が消え、別の語 (`iOS`) に変わるので打ち直しが要る。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionDetector.cs` の `FindSpans`。日本語の区間の途中の単位ごとに英語の区間を探すので、`atarashi|i|O|S` の 2 つ目の `i` から始まる `iOS` (固有名詞の一覧にある) が英語の区間になる。
- 同じ綴りでも `sugoiiPhone` (すごい + iPhone)・`yasuiiPadwokau` (やすい + iPad) は今のままが正しい。違いは、`い` を前に付けた形 (`kawaii`・`atarashii` と `sugoii`・`yasuii`) が日本語の語かどうかだけ。
- 本家の扱い: 本家 PR #2847 が査読中 (クラウドからは本家に届かないので読んでいない。コードは写さない)。

## minimum の要件 (これだけは満たす)
1. 日本語の区間の中で、`i` + 大文字で始まる知っている名前 (`iOS`・`iMac`・`iPad`・`iPhone` など) の頭の `i` を前のかなに付けると、同梱の日本語の語 (`dictionaries/japanese.txt` の `atarashii`・`kawaii`・`ookii` など、4 文字以上) で終わるなら、`i` は `い` にして、残り (`OS`) を英字にする。
2. `い` を付けても語にならない形 (`sugoiiPhone`・`yasuiiPad`・`maiiPhone`)、`i` を 3 つ打った形 (`atarashiiiOS`)、入力の頭の `iOS` (`iOSdesu`)、前が英語の区間の後ろは、今の値を変えない。

## 非目標 (今回はやらない)
- 小文字の `atarasiios` (今の値 `あたらしios`)。人が決める (候補の注記どおり)。
- `iiOS` (今の値 `いiOS`) など、前のかなが 3 文字に満たない形。
- 日本語の語の一覧 (`japanese.txt`) に語を足すこと。一覧に無い形容詞 (`hoshii` など) は今のまま (`い` が吸われる)。
- かな入力・手動の判定 (F10 など) の経路。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/adjective-i-before-iname-076.tsv` を足す。直す行 (`atarashiiOS`・`kawaiiOS`・`ookiiOSde`・`atarashiiMac`・`kawaiiPhone`・`atarashiiPad`・`atarashiiOSwo`・`iOSnoatarashiiOS`) は実装前は外れ、実装後は当たる。守る行 (`iOSdesu`・`atarashiiiOS`・`kawaiiiOS`・`atarashiiPC`・`sugoiiPhone`・`yasuiiPadwokau`・`maiiPhone`・`watashinoiPhone`・`iPhonegaii`・`atarasiios`) は前後とも当たる。
- [ ] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` に `Req076_AdjectiveI_IsNotSwallowedByIName` を足す。実装前は赤。
- [ ] 回帰なし: `tools/eval-compare.sh` (base origin/main) の broken 0、Core のテスト全件通過。
- [ ] 境界例: 査読員が自分で作った境界例を base と比べ、意図しない変化が無い (または受け入れる理由を記録に書く)。
- [ ] 文書: `docs/KNOWN_LIMITS.md` に該当の記載があれば直す (無ければ grep で確かめて記録に書く)。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `atarashiiOS` + Enter → `あたらしいOS` (漢字変換が入るなら `新しいOS`)
- [ ] TextEdit: `kawaiiPhone` + Enter → `かわいいPhone` (`可愛いPhone` など)
- [ ] TextEdit: `sugoiiPhone` + Enter → `すごいiPhone` (変わらない)
- [ ] TextEdit: `iOSdesu` + Enter → `iOSです` (変わらない)
- [ ] Safari のフォーム: `atarashiiMac` + Enter → `あたらしいMac`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 守る行・既存の正解表の行が 1 件でも崩れて、条件を狭めても直らない。

## 記録 (ループが書く)
- 定期タスクによる自動実行 (2026-12-06)。実装者 1 周、査読 2 周 (実装者とは別のエージェント)。
- 先に赤: 判定を変える前 (e91bbe6) は直す 8 行が全部外れ、守る 10 行は当たった。`Req076` は 0/1。
- 数字: Core のテスト 1418 / 1418。eval-compare (base origin/main bac5d95) は 937/1046 → 945/1046、broken 0 / fixed 8。境界例の一括比較 (light、35,862 入力) は違い 0。`--eval` は base と同じ。
- 査読の境界例 73 件: 意図しない変化は「ただし (但し) + iOS・iPhone」の 1 形だけ (`tadashiiOS17ijou` → `ただしいOS17いじょう`。前は `ただしiOS17いじょう`)。`tadashii` (正しい) が語なので「正しいOS」と区別できず、`tadashi` は辞書に無いので条件を狭めて直す道も無い。受け入れて `docs/KNOWN_LIMITS.md` の K110 に書いた。同じ形の `koohiiPhone` (`こおひいPhone`) は前も `こおひiPhone` で崩れていた。
- `docs/KNOWN_LIMITS.md`: 実装前は iOS・iPhone などの記載なし (grep で確認)。上の副作用を K110 として足した。
- 対象の辞書は `japanese.txt` (利用者辞書を含む)。一覧に無い形容詞 (`hoshii` など) は今のまま。
