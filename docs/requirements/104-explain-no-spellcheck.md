---
title: 「判定を調べる」に「Mac のスペルチェッカーを使わない場合」の条件を足し、結果が変わればその旨を出す
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 D7)
source: docs/UX_IMPROVEMENTS_2026-12-16.md の D7
scope: core
---

# 104 「判定を調べる」に「Mac のスペルチェッカーを使わない場合」を足す

## 背景 (誰が、何に困っているか)
- 「Meltype 辞書」の「判定を調べる」で変えて試せる条件は、学習・前後の文字・判定の強さだけ (`DictionaryManagement.ExplainDetection`)。
- 実機の NSSpellChecker の答えが原因の外れ (`docs/KNOWN_LIMITS.md` の K82-K84。例 `kyounicity` → `きょunicity`、`residentsga` が英字のまま) は、画面を見ても原因が分からない。報告する人も「Mac のスペルチェッカーのせい」と書けない (D7)。
- 今の挙動 (コードを読んだ結果。実機では見ていない): 画面は NSSpellChecker を登録して判定する (`AppDelegate` → `meltype_set_word_checker`) が、それを外した場合と比べる行は無い。

## 今の動き (既に分かっていること)
- 関係する場所:
  - Core: `src/Meltype.Core/Composition/DictionaryManagement.cs` の `ExplainDetection` (条件を 1 つずつ変えて判定し直し、TSV で返す)。`CompositionDetector.IsSpellWord` が `SpellChecker` に聞く。IME も画面も、スペルチェッカーが無ければ同梱の英単語表 (`BuiltInWordChecker`) を使う (`MeltypeSession.CreateDefault`)。
  - ABI: `meltype_explain_detection` (戻りは TSV の文字列)、`meltype_set_word_checker`。辞書アプリだけが使う。IME (`InputController.swift`) は使わない。
  - 辞書アプリ: `mac/Sources/MeltypeDictionaryKit/DetectionExplain.swift` (`DetectionExplanation.parse`・`lines`)。`JudgeViewController.swift` は `lines` を 1 行ずつ出すだけ (PR #96 の色分け・「区間を直す」を含む)。
  - `DetectionExplanation.parse` は知らない行・知らない条件の名前を飛ばす (本体が新しくなって行が増えても読める)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (「判定を調べる」タブ自体がこのフォークのもの。クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. Core の `ExplainDetection` に条件 `spellchecker-off` を足す: 渡されたスペルチェッカーの代わりに同梱の英単語表で判定し直し、ほかの条件と同じ `variant` の行で返す。渡されたのが同梱の表そのものなら、比べるものが無いので試さない。
2. 区間が変わったときだけ、向きを 1 行 `spellchecker-effect Tab 向き` で返す。向きは英語の区間の英字の数で決める: スペルチェッカーの方が多い `more-english`、少ない `less-english`、同じで区切り方・かなだけが違う `split`。
3. 辞書アプリの「判定を調べる」に、その比較を 1 行出す: `Mac のスペルチェッカーを使わない → <区間>  (Mac のスペルチェッカーが英単語と答えたため、今の結果は英字が多くなっています)`。変わらなければ `Mac のスペルチェッカーを使わない → 変わりません`。理由はこの行にだけ添え、色分けは区間だけ (PR #96 の表示を壊さない)。
4. スイッチは足さない。ほかの条件と同じく常に比べて出す (画面の部品を増やさない。ほかの条件の出し方とそろう)。
5. 判定そのもの (英語か日本語かの結果・1 行目の区間) は変えない。回帰ゲートの正解表は変えない。学習データ・設定のファイル形式、IME の入力経路は変えない。
6. ABI の版は上げない: 関数の引数・戻りの型は同じで、TSV に行が増えるだけ (古い辞書アプリは知らない行を飛ばすので壊れない。IME はこの関数を使わない)。

## 非目標 (今回はやらない)
- 語ごとの原因 (どの語をスペルチェッカーが英単語と答えたか) を出す。判定は理由を持たないので、結果の違いの向きだけを言う。
- スペルチェッカーと同梱の英単語表の答えの違いを減らす (K83・K84 を直す)。調べる道だけ。
- かな入力の判定 (この画面はローマ字入力だけ)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト (CI で確かめる): `src/Meltype.Core.Tests/ExplainDetectionTests.cs` に次を足し、Core のテストが全件通る。
  - `SpellCheckerOff_AnswersWordForWholeInput_ChangesResult`: K84 の 6 入力で、スペルチェッカーが入力全体を英単語と答える場合、`spellchecker-off` の区間 = 同梱の表での 1 行目、変わった印・向きの行が区間の違いと合い、英字が多くなる入力が 1 つ以上ある (実装前は `spellchecker-off` の行が無いので外れる)。
  - `SpellCheckerOff_SameAnswersAsList_DoesNotChange`: スペルチェッカーが同梱の表と同じに答えるなら、変わった印 0・向きの行なし・1 行目は同梱の表と同じ (実装前は行が無いので外れる)。
  - `SpellCheckerOff_NotTriedWithTheBundledList`: 同梱の表そのものを渡したら試さない。
  - `SpellCheckerEffect_Direction`: 向きの決め方 (more-english・less-english・split・同じなら null)。
  - `SpellCheckerOff_RestoresDetectorChecker`: 判定器のスペルチェッカーは元に戻す。
- [ ] 回帰なし (CI で確かめる): 既存の `ExplainDetectionTests` が変わらず通る。`tools/eval-compare.sh` の broken 0 (判定は変えていない。正解表は変えない)。
- [ ] self-test (Mac で確かめる、未確認): `MeltypeDictionary --self-test` の「判定を調べる」に次を足し、全件通る。
  - ロジック: `スペルチェッカー: 向きと条件を読める`・`スペルチェッカーが英単語と答えた: 使わない場合の区間と理由を 1 行に出す`・`スペルチェッカー: 色分けは区間だけ、理由はふつうの色`・`スペルチェッカー: 理由はほかの条件の行には添えない`・`スペルチェッカーが英単語と答えなかった: 理由`・`スペルチェッカーの答えが同梱の英単語表と同じ: 「変わりません」だけ`・`スペルチェッカー: 知らない向きは理由を添えない`・`スペルチェッカーの条件が無ければ (登録していない・古い本体) 行を出さない`・`スペルチェッカー: 向きごとの理由`
  - 本体を通して (MELTYPE_DATA_DIR が一時フォルダーのとき): `スペルチェッカーを登録すると「使わない」条件がある`・`変わったときだけ向きがある`・`変わったら理由を添える`・`スペルチェッカーが同梱の英単語表と同じに答えるなら、変わらない`
  - 既存の項目 (色分け・区間を直す・案内文など) が変わらず通る。
- [ ] `mac/build.sh` が警告を増やさずに通る (Mac、未確認)。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] 「判定を調べる」に `kyouhagithubwotsukau` → 「1 つだけ条件を変えた場合」の最後に `Mac のスペルチェッカーを使わない → 変わりません` が出る — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [x] `kyounicity`・`residentsga`・`konosugarwo` (K83・K84 の例) を打つ → 実機のスペルチェッカーが答えを変えるなら `Mac のスペルチェッカーを使わない → <区間>  (Mac のスペルチェッカーが英単語と答えたため、今の結果は英字が多くなっています)` が出る (出なければ、その入力は実機で外れていない。どれで出たかを書き留める) — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認。kyounicity だけ行が出た。residentsga・konosugarwo は変わらない
- [x] その行の区間は色分け (英語はアクセントカラーの背景・日本語は灰色) で、後ろの理由はふつうの色 — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [ ] 結果の行の「区間を直す」(PR #96) は今までどおり出て、選ぶと判定し直される
- [ ] VoiceOver で結果を読む → スペルチェッカーの行も文として読まれる
- [x] 窓を狭くすると、理由の付いた長い行が折り返す (切れない) — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [x] 判定の強さ・前後の文字を変えても、スペルチェッカーの行が毎回出る — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- ABI の版を上げる必要があり、それが IME 側 (`InputController.swift` の入力経路) の変更を伴うと分かったら止める。今回は TSV に行を足すだけで、関数・引数は変えないので、上げずに済ませた。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 要件と実装 (ブランチ req/104-explain-no-spellcheck、土台は req/099-judge-highlight-fix)。このクラウドには .NET SDK・Swift が無く、Core のテスト・回帰ゲート・Swift のコンパイル・self-test・実機は**未確認** (Core は CI で確かめる)。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
