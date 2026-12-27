---
title: 同梱の意味・英訳の辞書を、行ごとの文字列に広げず、読んだ文字列と書き方の索引だけで持つ
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 O23)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧 docs/UX_IMPROVEMENTS_2026-12-16.md の O23
scope: core
---

# 116 同梱の意味・英訳の辞書の常駐メモリを減らす (書き方の索引だけを持つ)

## 背景 (誰が、何に困っているか)
- IME はログインからずっと動き続けるので、常駐のメモリは少ないほうがよい。
- 今の挙動 (コードを読んだ結果): 同梱の意味の辞書 (`dictionaries/meanings.txt`、約 1.6 MB・29,238 行・15,812 語) と英訳の辞書 (`translations.txt`、約 0.9 MB・23,074 行・22,552 語) は、読むときに全部の行を UTF-16 の文字列・タプルのリスト・英訳の配列に広げ、プロセスが終わるまで持つ。引くのは選んでいる候補 1 つだけ。
- 見積もり (.NET の 64 ビットのオブジェクトの大きさで数えた。実測ではない): 今の形は 意味 約 4.7 MB・英訳 約 8.5 MB (英訳は 1 語ずつ別の文字列と配列になるので、ファイルの 10 倍近い)。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/MeaningDictionary.cs`・`TranslationDictionary.cs`。共有の 1 つ (`Load()`) は要件 112 の `SharedLoad<T>` で持ち、`SessionWarmup` が IME の初期化の直後に裏のスレッドで先読みする。
- 使う所 (全部読んだ):
  - `CompositionController.CandidateMeaning` → `MeaningDictionary.Lookup(text, reading)`、無ければ `TranslationDictionary.Meaning(text)` (意味のパネル)。
  - `CompositionController.AddTranslations` → `TranslationDictionary.Lookup(text, reading)` (英訳の候補)。
  - `MeltypeSession.ReadingOf` → `MeaningDictionary.ReadingOf(text)` (確定後の再変換で読みに戻す)。
  - `MeltypeSession.CreateDefault` (Mac・Linux)・Windows の `CompositionService` → `Load()`。テスト → `Parse(string)`・`Load()`・`Count`・`SharedLoadCount`。
- 今の公開の形 (この要件で 1 つも変えない):
  - `MeaningDictionary`: `Count` (書き方の数)、`Load()`、`Parse(string)`、`Lookup(string text, string? reading) : string?`、`ReadingOf(string text) : string?`、既定のコンストラクター (空の辞書)。
  - `TranslationDictionary`: `Count`、`Load()`、`Parse(string)`、`Lookup(string text, string reading) : IReadOnlyList<string>`、`Meaning(string text) : string?`、既定のコンストラクター。
  - 行の読み方: `'\n'` で分け、行末の `'\r'` を取り、空の行・`#` で始まる行・タブが 2 つ未満の行は飛ばす。4 列目から後ろは使わない。先頭の BOM は `ReadEmbedded` (StreamReader) が取る (`Parse` に渡した文字列の BOM は書き方の一部)。
  - 同じ書き方の行は、ファイルの中で離れていても (英訳の辞書は離れている) ファイルの順に並ぶ。比べ方は Ordinal (大文字小文字・全角半角を区別し、正規化しない)。
  - 語幹 (持つ → 持・美しい → 美し) は、語幹に漢字が入る う段・い で終わる語だけ。同じ語幹の語が複数あればファイルで先の語。語そのものが語幹より先。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. 意味の辞書・英訳の辞書は、読んだ文字列 (ファイルの中身そのもの) と、書き方の索引 (書き方の位置と長さ・行の頭の位置の整数の配列) だけを持つ。読み・意味・品詞・英訳は、引いたときに初めて文字列にする。
2. 引いた結果 (`Lookup`・`ReadingOf`・`Meaning`・`Count`) は 1 文字も変えない。公開のメソッド・戻り値の型・並び順・重複の扱い・大文字小文字・正規化をすべて今までどおりにする。
3. 要件 112 の `SharedLoad<T>`・`SessionWarmup` はそのまま使う (先読みするものが新しい形になるだけ)。`Load()` の読み方 (`Parse(ReadEmbedded(...))`) も同じ。
4. 同梱の辞書のファイルの形式・`tools/check-dictionaries.mjs` が見る形・設定と学習データの形式は変えない。Swift・入力の経路・FFI は触らない。
5. 1 回の引きは数十 µs 以内 (候補を選ぶたびに引くので)。
6. 引くのは読むだけ (状態を変えない) で、別々のスレッドから同時に引いてよいこと (今の Dictionary の読み出しと同じ)。

### 決めたこと (理由)
- 持つ中身は、UTF-8 のバイト列ではなく、読んだ UTF-16 の文字列そのものにした。
  - 意味の辞書はほとんど日本語なので、UTF-8 (1.6 MB) より UTF-16 (60 万字 × 2 = 1.2 MB) のほうが小さい。英訳の辞書は逆 (0.87 MB と 1.48 MB) で、2 つを足すとほぼ同じ (見積もり 約 4.1 MB と 約 4.5 MB)。
  - 文字列なら、今までと同じ文字列 (`ReadEmbedded` の結果・`Parse` に渡した文字列) の上で比べるので、BOM・壊れたバイト・ひとりのサロゲートの扱いが今までと完全に同じになる。UTF-8 だと、引くたびに候補を UTF-8 に直す手間と、その食い違いの場合分けが要る。
- 英訳の辞書も同じ仕組みで済んだので、今回まとめて変えた (分けると、索引の仕組みを 2 回査読することになる)。

## 非目標 (今回はやらない)
- ほかの同梱の辞書 (候補の補助辞書・判定の辞書・readings.txt など) を同じ形にすること。
- 同梱の辞書をメモリに読まず、アセンブリの中のバイト列を直に引くこと (unsafe のコードが要る)。
- 読み込みを速くすること (索引を作るのは今の解析より軽いはずだが、測っていない)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト (CI で確かめる): `src/Meltype.Core.Tests/BundledDictionaryIndex116Tests.cs` を足し、全件通る。比べる基準は、テストの中に写した今までの形 (`LegacyMeaningDictionary`・`LegacyTranslationDictionary`。要件 116 の前の実装と同じ文)。
  - `Meanings_EveryBundledKey_SameAsTheExpandedForm`: 同梱の意味の辞書のすべての書き方について、書き方・助詞付き・漢字やカタカナが続く形・語幹の形 (って・かった・ます)・大文字 / 小文字に変えた形と、読み (無し・空・各行の読み・読み+を) の組み合わせで `Lookup`・`ReadingOf` を引き、共有の辞書 (`Load()`) と今までの形が 1 件も違わない。
  - `Translations_EveryBundledKey_SameAsTheExpandedForm`: 同梱の英訳の辞書のすべての書き方について、そのまま・な・に・を・です・ます・漢字が続く形・1 文字短い形・大文字 / 小文字に変えた形で `Lookup`・`Meaning` を引き、読みで引く形 (1 回目の文字では当たらず、読みで当たる) も含めて、1 件も違わない。
  - `Compare_CatchesAChangedOrderOfTheSameKey` (対照): 同梱の辞書の同じ書き方の 2 行を入れ替えたものと元を比べると、上の比べ方が違いを出す (比べ方が、重複の順番の崩れを捕まえられる)。
  - `BundledCounts_SameAsTheExpandedForm`: `Count` が今までと同じ。既定のコンストラクターは空の辞書。
  - `Meanings_DuplicateKeys_KeepTheFileOrderEvenWhenApart`・`Meanings_MissingEmptyAndCase`・`Meanings_LineRules_SameAsTheOldParse`・`Meanings_Stems_FirstWordWins_AndWholeWordsComeFirst`・`Translations_DuplicatesMissingEmptyAndCase`: 小さい辞書で、離れた重複の順番・無い語・空・大文字小文字・全角半角・半角カタカナ・CRLF と行末の `\r` が 2 つ・`#` の行・タブの足りない行・4 列目・空の書き方・BOM・サロゲートペア・ひとりのサロゲート・意味が空の行・語幹の先勝ちと語そのものの優先を、期待する値と、今までの形との比較の両方で確かめる。
  - `BundledDictionaries_UseMuchLessResidentMemory`: 同梱のファイルを読んで作った辞書が GC の後に持ち続けるメモリ (`GC.GetTotalMemory(true)` の前後の差。ファイルを読むところから測る) が、今までの形の 6 割未満 (見積もりは 意味 約 4 割・英訳 約 3 割。ぶれに強いように緩くした)。数字は `[規模]` の行に出す。 (2026-12-27 から、測り方だけを `HeldMemory.BytesOf` (辞書から参照をたどって数える) に替えた。`GC.GetTotalMemory` の差は、先に走ったテストで値が動いて落ちることがあったため。上限の 6 割は変えていない。今の値は 意味 4.51 → 1.72 MB・英訳 8.22 → 2.18 MB)
  - `BundledDictionaries_EachLookupStaysFast`: 同梱の 2 つの辞書の全部の書き方で引いたときの 1 回の平均が 50 µs 未満 (目安は数 µs。CI の遅い機械でも通るように緩くした)。
  - 実装の前に外れること: `BundledDictionaries_UseMuchLessResidentMemory` は、実装の前は `MeaningDictionary`・`TranslationDictionary` が今までの形そのものなので、比がほぼ 1 になり外れる。結果を比べるテストは実装の前も通る (守りのテスト)。比べ方が違いを捕まえられることは対照のテストで示す。
- [ ] 要件 112 のテスト (`SessionWarmup112Tests`、先読みした辞書と今読んだ辞書で同じ打鍵の結果が同じ・読むのは 1 回) が今までどおり通る (CI で確かめる)。
- [ ] 回帰なし (CI で確かめる): Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (正解表 `eval/cases` は変えない)。
- [ ] Mac で確かめる (未確認): `mac/build.sh` (NativeAOT) が警告を増やさずに通り、`Meltype --self-test` が今までどおり通る。下のチェックリストの手順で、IME の常駐のメモリが減る。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] `mac/build.sh` が通り、`build/Meltype.app/Contents/MacOS/Meltype --self-test` が全件通る。
- [ ] TextEdit: `kawa` Space で止まる → 1.5 秒後に 川 の意味のパネルが出る。英訳の候補 (river) が候補の後ろに出る (今までどおり)。
- [ ] TextEdit: `hashi` Space → 橋 / 箸 / 端 を ↓ で順に選ぶ → それぞれ今までと同じ意味が出る (橋・端 は「はし」の読みの意味だけが出て、きょう・たん の意味は出ない)。
- [ ] TextEdit: `motte` Space → 持って の意味 (持つ の意味) が出る。`utsukushikatta` Space → 美しかった の意味が出る (語幹で引く)。
- [ ] TextEdit: `fukuzatsuna` Space → 英訳の候補が complex, complicated … の順 (今までどおり)。
- [ ] TextEdit: 変換の履歴に無い 橋 (ほかのアプリからコピーして貼ったもの) を選んで Shift + Space (再変換) → 読み はし に戻って変換し直される (意味の辞書の `ReadingOf`。今までどおり)。
- [ ] 常駐のメモリを比べる (同じ macOS・同じ手順で、この変更の前のビルドと後のビルド)。IME を入れ直し (またはログアウト・ログイン)、TextEdit で `kawa` Space → Enter を 1 回打って (辞書を読ませて) から 10 秒待ち、ターミナルで次を流す。 — 2026-12-22 一部だけ確認。ライブラリーだけを Python に読み込んで測ると、この変更の前 (263d6467) 48.0MB → 後 (b7da318e) 30.0MB。IME 本体での測定は残り (AI が計測)
  ```bash
  footprint -p "$(pgrep -x Meltype | head -1)" | grep -E 'phys_footprint|MALLOC'
  # footprint が無い・読めないとき
  ps -o rss= -p "$(pgrep -x Meltype | head -1)"
  ```
  期待: 後のビルドは前のビルドより phys_footprint (または RSS) が数 MB 小さい (見積もりでは 2 つの辞書で 約 13 MB → 約 4 MB。GC の都合で、そのまま全部は減って見えないことがある)。結果の数字を PR に書く。
- [ ] 起動の直後にすぐ入力欄へフォーカスしても (要件 112 の先読みと重なっても)、落ちない・固まらない。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 結果を比べるテストで 1 件でも違いが出て、その違いを無くせないとき (今までの結果を変えないことがこの要件の前提なので、取り込まない)。
- Mac で、常駐のメモリが減らない・増えるとき (見積もりが外れている)。そのときは理由を調べるまで取り込まない。
- NativeAOT で使えない API に当たったとき (使っているのは `string.GetHashCode(ReadOnlySpan<char>)`・`MemoryExtensions` の Span の操作だけなので、当たらないはず)。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/116-bundled-dict-index。要件 112 の上に積んだ)。クラウドに .NET SDK が無く、ビルド・Core のテスト・回帰ゲートは CI で確かめる (この環境では**未確認**)。メモリの数字は見積もりで、実測していない。Mac のビルド・self-test・メモリの測定は**未確認**。Windows・Linux は対象外。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
