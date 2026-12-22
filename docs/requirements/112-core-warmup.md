---
title: 最初の入力欄で読む同梱の辞書 (意味・英訳) を、IME の初期化の直後に裏のスレッドで先に読み始める
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 O12)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧 docs/UX_IMPROVEMENTS_2026-12-16.md の O12
scope: core
---

# 112 最初の入力欄の待ちを減らす (同梱の辞書の先読み)

## 背景 (誰が、何に困っているか)
- PR #84 の実測で、IME を起動して 1 回目の `meltype_create` (最初の入力欄の入力の本体を作る) は 61.68 ms、2 回目からは 0.08 ms。最初の入力欄にフォーカスしたときだけ、その分だけ待つ。
- 今の挙動 (コードを読んだ結果): `MeltypeSession.CreateDefault` が、同梱の意味の辞書 (`MeaningDictionary.Load()`、dictionaries/meanings.txt 約 1.6 MB・29,000 行) と英訳の辞書 (`TranslationDictionary.Load()`、translations.txt 約 0.9 MB・23,000 行) を、最初の 1 回だけ読んで解析する (どちらも `Lazy<T>` でプロセスに 1 つ)。CreateDefault が読む同梱のファイルの中で、この 2 つが飛び抜けて大きい。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/MeltypeSession.cs` の `CreateDefault` (`Translations = TranslationDictionary.Load()`・`Meanings = MeaningDictionary.Load()`)、`MeaningDictionary.cs`・`TranslationDictionary.cs` の共有の `Lazy<T>` (既定の `LazyThreadSafetyMode.ExecutionAndPublication`)、`src/Meltype.Mac.Native/Exports.cs` の `meltype_init` (Swift の `main.swift` が IME の起動時に 1 回呼ぶ) と `meltype_create` (入力欄ごと)。
- Linux 版 (`meltype_init_mozc`) は、すでに初期化で Mozc の変換ヘルパーを裏のスレッドで温めている (`MozcConverter.WarmUp`、スレッドプール)。同じ流儀に合わせる。
- 「Meltype 辞書」の画面 (`MeltypeDictionaryKit`) は `meltype_init` を呼ばないので、そちらでは先読みしない (使わない辞書をメモリに載せない)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. `meltype_init` の中 (関数の登録のあと) で、意味の辞書と英訳の辞書を裏のスレッド (スレッドプール) で読み始める。`meltype_init` は読み終わりを待たずに戻る。
2. 先読みと最初の `meltype_create` が重なっても、辞書を二重に読まない・壊れない・待ちが増えない (作る側は、先読みが読んでいる最中の同じ読み込みを待つだけ。共有の入れ物 `SharedLoad<T>` は `Lazy<T>` の `ExecutionAndPublication`)。待ちが増えないことは Mac の測定 (`race`) で確かめる。
3. 先読みの例外は握って `Diagnostics.Log` (Warn) に出すだけ。裏のスレッドの例外で IME を落とさない。読み込みの例外の扱い (Lazy が覚えて、最初の入力欄でも同じ例外になり、`meltype_create` がログを出して NULL を返す) は今までと同じ。
4. 結果 (候補・判定・意味・英訳) は変えない。先読みするのは `MeaningDictionary.Load()`・`TranslationDictionary.Load()` と同じ共有のもので、CreateDefault が設定によらず必ず読むものだけ (利用者のファイル・学習データは裏のスレッドで読まない)。
5. Swift・入力の経路 (`InputController.swift`)・FFI の版数 (13)・関数の引数は変えない。新しい export も足さない。
6. Linux 版 (`meltype_init_mozc`) も、初期化に成功したときに同じ先読みを始める (既存の Mozc の温めと同じ流儀)。Linux は対象外 (実機では確かめない)。

## 非目標 (今回はやらない)
- 意味・英訳のほかの、CreateDefault が初めて読む同梱のもの (ローマ字の打ち間違いの語 readings.txt・判定の辞書・候補の補助辞書など) の先読み。小さいので後回し。Mac で測って残りが大きければ、次の要件で `SessionWarmup.DefaultLoads` に足す。
- 設定・学習データ・ユーザー辞書の先読み (利用者のファイルを裏のスレッドで読むと、メインスレッドとの順番の決まりが増えるので)。
- Windows 版 (`src/Meltype` の `CompositionService`)。
- 辞書の解析そのものを速くすること。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト (CI で確かめる): `src/Meltype.Core.Tests/SessionWarmup112Tests.cs` に次を足し、全件通る。
  - `Warmup_WarmedDictionariesGiveTheSameResultsAsAFreshLoad`: 先読みした共有の辞書のセッションと、同梱のファイルから今読んだ辞書 (先読みなしの最初の入力欄と同じもの) のセッションで、同じ打鍵 (`kawa ` → 次の候補 → 取消、`hashiwo ` → ↓ → 確定、`atsui ` → 確定) の 1 キーごとの結果の JSON が同じ。意味と英訳 (river) が実際に出る打鍵であることも確かめる。
  - `Warmup_RacingTheFirstSession_LoadsEachDictionaryOnce`: 先読みの直後に、待たずに `MeltypeSession.CreateDefault` を作る。例外が出ず、先読みは失敗の状態にならず、`MeaningDictionary.SharedLoadCount`・`TranslationDictionary.SharedLoadCount` がともに 1。
  - `SharedLoad_FirstUseFromTwoThreads_LoadsOnceAndTheLaterCallerWaits`: 先読みが読んでいる最中 (止め具で止める) に別のスレッドが同じ辞書を求めると、その側は読み始めずに待ち、読み終わると同じものを受け取る。読んだ回数は 1。対照として、同時なら両方が読む `Lazy` (PublicationOnly) では同じ手順で 2 回読むことを示す (数え方が二重の読み込みを捕まえられる)。
  - `Warmup_ExceptionIsOnlyLogged_AndTheRestStillLoads`: 先読みの 1 つが例外を投げても、先読みは失敗の状態にならず、残りを読み、Warn のログが残る。
  - `Warmup_StartTwice_ReturnsTheSameWarmup`: `SessionWarmup.Start()` を 2 回呼んでも同じ先読みを返し、読むのは 1 回。
  - `Exports_InitStartsTheWarmup_AndCreateDoesNotWaitForIt`: Exports.cs の `meltype_init`・`meltype_init_mozc` が `SessionWarmup.Start();` を呼び、`meltype_create` は先読みに触らない (ソースの文として確かめる)。
  - 実装の前に外れること: 上のテストは `SessionWarmup`・`SharedLoad`・`SharedLoadCount` を使うので、実装の前はビルドが通らない。`Exports_InitStartsTheWarmup_AndCreateDoesNotWaitForIt` は、Exports.cs を前に戻すと外れる。
- [ ] `ExportsGuardTests.Exports_EveryEntryPointIsGuarded` が通る (CI で確かめる)。`meltype_init` は本体を try/catch で包んだので、包まなくてよい入口の一覧から外した。
- [ ] 回帰なし (CI で確かめる): Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (正解表 `eval/cases` は変えない。結果は変わらないはず)。
- [ ] Mac で確かめる (未確認): `mac/build.sh` が警告を増やさずに通り、`Meltype --self-test` が今までどおり通る。1 回目の `meltype_create` の時間が減る (下のチェックリストの手順で測る)。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] `mac/build.sh` が通り、`build/Meltype.app/Contents/MacOS/Meltype --self-test` が全件通る。
- [ ] 時間を測る (同じビルドで、先読みなし・先読みを待った後・先読みと重ねた場合を比べる。保存場所は一時フォルダー)。`none` は `meltype_init` を呼ばない (今までの 1 回目と同じ)、`wait` は呼んで 1 秒待つ、`race` は呼んですぐ作る。それぞれ 3 回ずつ流す。 — 2026-12-22 一部だけ確認。手順どおり (`time.sleep(1)`) だと、`wait` は期待と逆に `none` より遅かった (8 回の中央値: none 34.2・wait 44.2・race 27.7 ms。wait は 8 回中 6 回遅い)。眠る代わりに CPU を回して 1 秒待ち、`none` も同じだけ待つ形に変えると、期待どおり減る (8 回の中央値: none 35.4・wait 24.7・race 25.7 ms)。眠った直後は CPU の速さが落ちているためと思われる (推測)。手順の書き直しは残り (AI が計測 (main 2c4f1ae と同じコード))
  ```bash
  for mode in none wait race none wait race none wait race; do
  MELTYPE_DATA_DIR=$(mktemp -d) python3 - "$mode" <<'EOF'
  import ctypes, sys, time
  lib = ctypes.CDLL("build/Meltype.app/Contents/Frameworks/libMeltypeNative.dylib")
  lib.meltype_init.argtypes = [ctypes.c_void_p] * 7
  lib.meltype_init.restype = ctypes.c_int
  lib.meltype_create.restype = ctypes.c_void_p
  mode = sys.argv[1]
  if mode != "none": lib.meltype_init(*([None] * 7))
  if mode == "wait": time.sleep(1)
  t = time.perf_counter(); first = lib.meltype_create(); ms1 = (time.perf_counter() - t) * 1000
  t = time.perf_counter(); second = lib.meltype_create(); ms2 = (time.perf_counter() - t) * 1000
  print(f"{mode}: 1 回目 {ms1:.2f} ms / 2 回目 {ms2:.2f} ms / 作れた {bool(first) and bool(second)}")
  EOF
  done
  ```
  注意: ここでは Swift の関数 (英単語の判定など) を登録しないので、本体は代わりに同梱の英単語の一覧 (english-words.txt) を読む。その分だけ、どの場合も実際の IME より少し長く出る。
  期待: `none` は PR #84 の 61.68 ms に近い (上の分だけ長くてよい)。`wait` の 1 回目は `none` より大きく減る (残りは先読みしていない小さい辞書の分)。`race` の 1 回目は `none` を超えない。2 回目はどれも 0.08 ms 前後。結果の数字を PR に書く。
- [ ] 実際の使い方で: IME を入れ直す (またはログアウト・ログイン) → 数秒待つ → TextEdit の新しい書類にフォーカスして、最初の打鍵がもたつかないか (体感。数字は上の手順で取る)。
- [ ] 起動の直後にすぐ入力欄へフォーカスしても (先読みと重なっても)、落ちない・固まらない。`kawa` Space で 川 の意味のパネル (1.5 秒後) と英訳 (river) の候補が出る。
- [ ] TextEdit: `hashiwo` Space → 橋を、↓ で次の候補、Enter で確定 (今までどおり)。
- [x] Meltype のログ (設定「ファイルにログを書く」ON のとき meltype.log) に「先読みできませんでした」も、meltype_create の「初期化できませんでした」も出ていない (起動直後はまだファイルに書き出していないことがあるので、先読みの失敗は Lazy が覚えて、最初の入力欄の「初期化できませんでした」として残る)。 — 2026-12-22 AI が計測で確認 (main 2c4f1ae と同じコード)
- [x] 「Meltype 辞書」の画面が今までどおり開く (先読みはしない)。 — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [ ] アクティビティモニタで、IME (Meltype) のメモリが起動の直後から最初の入力欄の後と同じくらいになる (先読みの分が前に来るだけで、増えない)。 — 2026-12-22 一部だけ確認。ライブラリー単体は 21MB → 29〜30MB。IME 本体の比較は残り (AI が計測 (main 2c4f1ae と同じコード))

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 実機で、起動の直後に入力欄が固まる・落ちることがあれば、先読みを外して今までの読み方に戻す。
- Swift の側を変えないと先読みを始められないと分かったら、止めて報告する (今回は C# だけで済む)。
- 測定の `race` (先読みと最初の入力欄が重なる) の 1 回目が、`none` (先読みなし) よりはっきり長いとき (裏のスレッドが遅いコアに回され、作る側がその読み終わりを待つため。理屈では起こりうるが、クラウドでは測れない): 先読みのやり方 (スレッドの優先度など) を考え直すまで、取り込まない。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/112-core-warmup)。クラウドに .NET SDK が無く、ビルド・Core のテスト・回帰ゲートは CI で確かめる (この環境では**未確認**)。Mac のビルド・self-test・時間の測定は**未確認**。Linux 版は対象外。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
