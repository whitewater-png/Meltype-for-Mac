---
title: 区間分けの覚えの鍵を、毎回つなぐ文字列でなく「単位の列の版と条件の組」にする (結果は変えない)
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 O21・Q4)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の O21 (速さ) と Q4 (品質の仕組み) (この文書は main に無く、PR #88 のブランチ req/091-panel-motion にある)
scope: core
---

# 111 区間分けの覚えの鍵を版の番号の組にする (O21・Q4)

## 背景 (誰が、何に困っているか)
- リョウさんの依頼: 「改善、最適化、最高の使い心地」。改善案 O21 (速さ、優先度 低) と Q4 (品質の仕組み、優先度 中)。
- 今の挙動 (コードを読んだ結果。実機では見ていない): `CompositionText.Segments()` は 1 キーの間に表示・打ち間違いの直し・Space の扱いなどから何度も呼ばれる。
  区間分けそのものは前の結果を覚えて使い回すが、使い回せるかを調べる鍵として、**呼ぶたびに**全部の単位 (読みと英字) と条件をつないだ文字列を作っていた
  (`StringBuilder` と `string` を毎回作る。読みが長いほど大きい)。
- 効き目 (推定): 長い読みを打っている間の割り当てが減る。覚えに当たったときは文字列の鍵を作らない (前の文字の判定で `PrecedingTail` を読むなど、前からある割り当ては残る)。
- Q4: 「結果を変えずに速くする」変更では、旧い実装をテスト用の参照として残し、乱数の入力で完全一致を確かめる。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionText.cs` の `Segments()`・`SegmentsKey()` (この要件で `LegacySegmentsKey()` に名前を変えて、テスト用に残す)・`_units` (単位の列)。
- 今の文字列の鍵に入っているもの (1 つずつ洗い出した):
  1. 単位の列: 各単位の読み (Kana) と打った英字 (Raw)
  2. 1 音確定の固定: 固定が効いている先頭の単位ごとの英語 / 日本語、入力途中の子音の固定が効いているときの英語 / 日本語 (`_frozen`・`_frozenPending` から作る)
  3. 入力途中の子音 (`_pending`)
  4. キャレットの前が英語か (`PrecedingEnglish`)、後ろが英語か (`FollowingEnglish`)、前が英文の途中か (`PrecedingEnglishSentence`)
  5. 語の頭か (`PrecedingWordStart`。前の文字とコード系アプリかで決まる)、改行の直後か (`IsNewlineAfter(PrecedingTail)`)、前の開きの記号 (`PrecedingOpener`)
  6. かな入力か (`KanaInput`)、コード系アプリか (`CodeApp()`)、打ち終わりか (`final`)、かな + w を笑いにするか (`LaughterAfterKana`)、英文の続きか (`EnglishContinuation`)
  7. 判定の強さ (`EffectiveLevel`)、学習の版 (`Memory.Version`)
  8. 鍵の外で: 学習 (`LanguageMemory`) とスペルチェッカーが同じものか (参照)
- 文字列の鍵に入っていないが、区間分けの計算が読んでいるもの (コードを読んで見つけた): キャレットの前が数字か (`IsNumberAfter(PrecedingTail)`。`CompositionDetector.Segment` に渡す)、記号の幅 (`SymbolWidth()`。`HalfWidthAddressSymbols`)、句読点 (`Punctuation()`。`TrailingNumberComma` の読点の字)。
  どれも、入力の途中で変わることはほぼ無い (設定を変えたとき・部分確定などで前の文字が変わったとき) ので、今まで目立った不具合にはなっていない。
- 判定器の中の設定 (カスタムローマ字表・辞書・学習の文脈 `Memory.Context`) は、今までも鍵に入っていない。この要件でも変えない。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. 単位の列を、変える操作 (足す・差し込む・消す・置き換える・空にする) のたびに版の番号を進める小さな型 (`UnitList`) で持つ。単位を変える操作はすべてこの型を通す (List を直接持たないので、版の進め忘れが構造の上で起きない)。
2. 区間分けの覚えの鍵を、文字列でなく次の組にする (`CompositionText.CurrentSegmentsKey`):
   単位の列の版、1 音確定の固定の一覧 (参照。差し替えるだけで中は変えない)、入力途中の子音の固定の値、上の 4〜7 の条件 (`SegmentsConditions`、値で比べる)、学習とスペルチェッカー (参照)。
   入力途中の子音は、覚えた文字列と `StringBuilder` のまま中身で比べる (当たったときは文字列の鍵を作らない)。
3. 文字列の鍵に入っていた 1〜8 は、1 つも落とさない。文字列の鍵に無かった 3 つ (数字の直後・記号の幅・句読点) も条件に足す
   (足すと覚えが外れることが増えるだけで、結果は「覚えを使わない計算」と同じになる。今までの古い結果が返っていた場合だけ、正しい結果に変わる)。
4. 旧い文字列の鍵の作り方 (`LegacySegmentsKey`) と、覚えを使わない計算 (`SegmentsWithoutCache`) を internal で残し、照合のテストから呼ぶ (製品では呼ばない)。
5. 判定の結果・正解表 (`eval/cases`) は 1 件も変えない。

## 非目標 (今回はやらない)
- 判定器の中の設定を鍵に入れること。鍵に入っていないもの: `CompositionDetector` の `KanaInJapaneseMode`・`KeepEnglishNameAfterEnglish`・`IsCommonJapanese`・`KanaInJapaneseModeWords`・`ProperNouns`、`Romaji.CustomTable` (カスタムローマ字表)、`Memory.Context` (学習の文脈)。
  どれも旧い文字列の鍵にも前から入っておらず (この要件で落としたものではない)、`docs/CODE_REVIEW_2026-10.md` の L2-9 の件として別に扱う。
- 区間分けそのものの速さ (`CompositionDetector.Segment`) を変えること。
- 割り当てがどれだけ減ったかを数字で示すこと (下の「測れていないこと」)。
- 入力の経路の Swift (`mac/`) には触らない。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/SegmentsCacheKey111Tests.cs` を足し、全部通る (**CI で確かめる**。クラウドでは .NET を入れられないので未実行)
  - `TextFuzz_CachedSegmentsMatchRecomputed`: 種を固定した乱数で、CompositionText の公開の操作 (英字・ローマ字の語・数字・記号・BackSpace・1 音確定・部分確定 `RemoveLeading`・読みに戻す `SetKana`/`PrependReading`/`PrependUnits`・空にする・表示の形 F6〜F10 相当・打ち間違いの直し・読むだけの操作) と、条件の変更 (前後・前の文字・コード系アプリ・笑い・判定の強さ・記号の幅・句読点・学習の差し替えと学習・スペルチェッカー) を 160 通り × 50 手流す (8 通りに 1 つはかな入力)。各段階で、打っている途中・打ち終わりの両方について
    (a) 覚えた `Segments()` と `SegmentsWithoutCache()` が完全に一致する、(b) 何も変えずにもう一度呼ぶと覚えを使う (同じもの)、(c) 今の鍵が前の段階と同じなら旧い文字列の鍵も同じ (今の鍵が旧い鍵の条件を落としていない)。
    照合が空振りしていない (打った内容がある状態が半分以上・今の鍵が前と同じになる段階が 100 回以上) ことも確かめる (照合した回数そのものは手の数で決まるので判定に使わない)。
  - `KeyboardFuzz_CachedSegmentsMatchRecomputed`: Keyboard (CompositionController) に、英字・ローマ字の語・数字・記号・Space・BS・Enter・Esc・Tab・矢印・F6〜F10 を 40 通り × 60 打鍵流し (コード系アプリ・Tab で変換・変換後も続けて入力・笑いの設定を種ごとに変える)、中の CompositionText で (a)〜(c) を確かめる。
  - `EveryCondition_ChangesTheKey`: 上の 1〜8 と、足した 3 つの条件を 1 つずつ変えると、今の鍵が変わる (1〜7 は旧い鍵も変わる)。変えたあとの覚えが計算し直したものと同じ。
  - `UnchangedState_ReusesTheCachedSegments`: 何も変えなければ (同じ値を入れ直す・読むだけの操作) 覚えを使う。打ったら計算し直す。
  - `Punctuation_NotInLegacyKey_ChangesTheTrailingNumberComma`・`SymbolWidth_NotInLegacyKey_ChangesTheColonBetweenDigits`・`NumberBefore_NotInLegacyKey_ChangesTheLeadingComma`: 足した 3 つの条件を 1 つずつ変える
    (`100,` を打って句読点を「、」→「，」/ 記号の幅「すべて全角」で `kyouha10:30kara` を打って未設定に戻す / キャレットの前が英語のとき先頭の `,` を打って前の文字を `あx` → `あ1`) と、
    区間分けの結果が変わる (`100、` → `100，` / `10:30` → `10：30` / `,` → `、`) のに旧い鍵は同じ (旧い実装なら覚えから古い結果を返していた) こと、今の鍵は変わり覚えた `Segments()` も新しい結果を返すことを、打っている途中・打ち終わりの両方で確かめる。
  - `UnitsChangedWithoutVersion_IsCaughtByTheCheck`: 版を進めずに単位を変える (テストが中の List を直接変える、製品のコードには無い道) と、古い覚えが返り、照合 (Checker) がそれを外れとして見つける。
- [ ] 実装の前は外れる: 上のテストは、変える前のコードではビルドが通らない (`CurrentSegmentsKey`・`LegacySegmentsKey`・`SegmentsWithoutCache`・`SegmentsCacheKey` が無い)。`UnitsChangedWithoutVersion_IsCaughtByTheCheck` は `_units` の中の `_items` が無いので外れる。
- [ ] 回帰なし: Core のテスト全件通過 (既存の `CommandNameTests.SegmentsCache_DoesNotReuseAcrossAppKinds` を含む)、`tools/eval-compare.sh` の broken 0 (**CI / Mac で確かめる**。クラウドでは未実行)。
- [ ] `mac/build.sh` が通る (NativeAOT で Core を一緒にビルドする。**Mac で確かめる (未確認)**)。
- [ ] 別エージェントの査読で指摘が無い。

## 測れていないこと
- 割り当てがどれだけ減るか。割り当ての予算のテスト (要件 103 の `AllocBudget103Tests`、ブランチ `req/103-alloc-budget`) がまだ main に無いので、このブランチでは測れない。
  **103 が main に入ったら、`TypingScripts_AllocationPerKeyWithinBudget` の出力 (1 打鍵あたりのバイト数・文ごと) を、この変更の前と後で比べる** (長い読みの文で減るはず。予算の定数は、減ったのを確かめてから詰める)。
  そのときの注意: `UnitList` は `IList<T>` を実装しないので、`_units` に LINQ (`ToList`・`ToArray`・`Skip`・`[.. ]` など) を使う所は List 向けの速い道 (中の配列をまとめて写す) を通らず、列挙子で 1 つずつ写すようになる (割り当てが増える所があれば、そこを見る)。
- 時間 (ms) の効き目。Mac の `--bench` で見る (未計測)。
- azooKey の漢字変換・実機の入力欄の挙動は、Core のテストでは測れない (CLAUDE.md §6)。区間分けの結果は変えないので、実機の見え方も変わらないはず。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] `mac/build.sh` が警告を増やさずに通る
- [ ] `Meltype --self-test` が全部通る
- [ ] TextEdit: `kyouhagooglede` → `きょうはgoogleで` (打っている途中の見え方も今までと同じ。英語に切り替わるところ・戻るところ)
- [ ] TextEdit: 長い読み (例 `kyouhanihongonobunshouwonagakuutsutokinougokigaokuninarumonndaigaarunodeshirabetemimasu`) を打って BackSpace で 10 音ほど消し、打ち直す → 見え方が今までどおり、もたつきが増えていない
- [ ] TextEdit: `Hello` を打って Shift+↓ (1 音確定) を数回 → 残りの見え方が今までどおり
- [ ] ターミナル (zsh): `make` Space → 英字のまま (コード系アプリのコマンド名)
- [ ] Safari のフォーム: `100,` Enter → 今までと同じ (数字の後ろの `,` が読点になる。要件 081)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 照合のテストで、覚えた結果と計算し直した結果の違いが、足した 3 つの条件以外の理由で出たら (今の鍵が条件を落としている)、止めて報告する。
- 正解表・既存のテストの結果が 1 件でも変わったら、止めて報告する (この要件は結果を変えない)。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 要件定義書・実装・テストを作った (ブランチ `req/111-segment-cache-key`)。クラウドには .NET が無いので、ビルド・Core のテスト・回帰ゲートは**未実行** (CI で確かめる)。Mac 実機は**未確認**。査読はまだ。
- 2026-12-16 クラウド: 査読の任意の指摘を反映した。足した 3 つの条件について「旧い鍵なら古い結果を返していた」ことを示す振る舞いのテスト 3 件を足し、Keyboard の照合のリフレクションをテストの中のローカル変数にし、照合した回数を判定から外した。文書の言い回し (当たったときに作らないのは文字列の鍵)・非目標 (鍵に入っていない判定器の中の設定)・103 で測るときの注意を足した。.NET はクラウドに無いので、ビルド・テストは**未実行** (CI で確かめる)。
