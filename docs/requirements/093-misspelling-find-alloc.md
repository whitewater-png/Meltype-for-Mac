---
title: 「もしかして」探しで、毎キーの正規化と部分文字列の作成をなくす (結果は変えない)。1 キーあたりの割り当てをテストで比べる
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『おすすめの5つを順に』を選んだ (改善案 Q1・O8・O12)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の Q1・O8・O12
scope: core
---

# 093 「もしかして」探しの割り当てを減らす (Q1・O8・O12)

## 背景 (誰が、何に困っているか)
- リョウさんの依頼: 「改善、最適化、最高の使い心地」。改善案の一覧の 2 番目のおすすめ (Q1 → O8 → O12)。
- 今の挙動 (コードを読んだ結果。実機では測っていない):
  - 「もしかして」探し `MisspellingDictionary.Find` は、変換ボックスを表示するたびに 1 回 (`CompositionText.FindMisspelling` から)、加えて Tab のときにも呼ばれる。
  - 辞書の誤りの見出しで見つからないとき、読みの各位置から長さ 20〜4 の部分文字列を作り、そのたびに `Shape()` (中で `Normalize(FormD)` と `StringBuilder`) を呼ぶ。30 文字の読みで 1 回に数百回の文字列の作成と正規化が起きる。
  - 最初の入力欄を開いたときのセッション作りは、PR #84 の実測で 61.68 ms (2 回目から 0.08 ms)。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/MisspellingDictionary.cs` (`Find`・`IsInsideRight`・`Shape`)。呼び出し側 `CompositionController.cs`・`CompositionText.cs` は変えない。
- 最初のセッション作り: `src/Meltype.Core/Composition/MeltypeSession.cs` の `CreateDefault` (意味・訳語の辞書は `Lazy<T>` の既定のモード)。Mac の入口は `src/Meltype.Mac.Native/Exports.cs` の `meltype_init`・`meltype_create`。
- 本家 (yksr-melt/Meltype) の扱い: 本家にこの変更は無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. (O8) `Find` は、読みの文字ごとの形を 1 回だけ作り、部分の形はその並びの切り出し (`ReadOnlySpan<char>`) で辞書を引く (`Dictionary` / `HashSet` の `AlternateLookup<ReadOnlySpan<char>>`)。見つからないときは文字列を作らない (作業用の並びは 256 文字までスタック)。
2. (O8) **結果は変える前と完全に同じ** (判定を変えない)。文字ごとに分けると全体の正規化と変わりうる文字を含む読みは、今までどおり部分ごとに `Shape()` を呼ぶ道に戻す。
   - 分けてよい文字: ASCII の印字できる文字・U+3000〜U+3029・U+3030〜U+30FF・U+FF01〜U+FF9F。これらの正規分解に出てくる結合文字は U+3099・U+309A (結合クラス 8) だけで、結合クラスの違う結合文字が隣り合わないので、FormD の並べ替えが起きない。だから部分の形は 1 文字ずつの形をつないだものと同じ。
   - 分けない文字: U+302A〜U+302F (結合クラス 218〜232。U+3099 と並べ替わりうる)・サロゲート (絵文字)・漢字・ラテン文字の結合文字など、上の範囲の外の全部。
   - 1 文字の形の表は、手で書かずに最初に使うときに `Shape()` を 1 文字ずつ呼んで作る。
3. (O8) 直前の読み → 結果を 1 件だけ覚える (表示の直後の Tab など)。辞書に足したら (`Add`・`AddRight`) 忘れる。
4. (Q1) 決まった読みの列 (正解表の先頭 400 行を 1 キーずつ打った読み) で、`Find` の割り当てを変える前の実装 (テストの中の写し) と比べ、「今は変える前の半分以下」をテストにする。絶対のバイト数は固定しない。測った値はテストの出力に表示する。
5. (O12) 最初のセッション作りを裏のスレッドで先に済ませる案は、Core だけで安全に作れるときだけ作る (下の「記録」の結論: 作らない)。

## 非目標 (今回はやらない)
- 判定・辞書・正解表の期待を変えること。
- `CompositionController.cs`・`CompositionText.cs` の呼び出し方を変えること (読むだけ)。
- `IsInsideRight` の計算量 (見つかったときだけ呼ばれる) と、辞書の誤りの見出しの総当たり (`IndexOf` を 61 回) を減らすこと。
- O12 のために `src/Meltype.Mac.Native`・Swift の入口を変えること。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト `MisspellingFind093Tests.Find_MatchesLegacy_EmbeddedDictionary`・`Find_MatchesLegacy_WithUserEntries`: 変える前の実装の写し (`LegacyMisspellingDictionary`) と新しい `Find` を、約 2 万件の読み (正解表の打鍵を 1 キーずつかなにしたもの・正解表の期待・辞書の見出しと崩した形・ランダムなかな・濁点・半濁点・小書き・長音・カタカナ・英字・全角・半角カナ・漢字・結合文字・絵文字・単独のサロゲート、256 文字より長い読み) で比べ、全件一致 (例外の種類も)。続けて同じ読みで呼んでも一致。両方の道を十分に通ったこと (件数の下限) も確かめる。**CI で確かめる。**
- [ ] テスト `CharShape_IsShapeOfOneChar_ForAllChars`: U+0000〜U+FFFF の全文字で、表の値が `Shape(1 文字)` と同じ。**CI で確かめる。**
- [ ] テスト `Shape_EqualsConcatenatedCharShapes_ForByCharText`: 分けてよい文字だけのランダムな文字列 2 万件で、`Shape(全体)` = 1 文字ずつの形をつないだもの。**CI で確かめる。**
- [ ] テスト `Find_ForgetsLastResult_WhenEntriesAreAdded`: 覚えた直前の結果が、辞書に足した後に残らない。**CI で確かめる。**
- [ ] テスト `Find_AllocatesAtMostHalfOfLegacy` (Q1): 今の `Find` の割り当て × 2 ≤ 変える前の割り当て。値を表示する。**CI で確かめる。** 実装の前 (`Find` が変える前のままのとき) は、新旧の割り当てがほぼ同じなので外れる。
- [ ] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken 0。**CI で確かめる** (クラウドでは .NET SDK を取れず流していない)。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `buresuretto` の打ち間違い (`buresureddo`) で、「もしかして」の案内が今までどおり出る (ブレスレット)。直すと消える
- [ ] TextEdit: `shumire-shon` で「もしかして」(シミュレーション) が出る。`shimyure-shon` (正しい綴り) では出ない
- [ ] TextEdit: 長い文 (50 文字くらいのかな) を続けて打っても、今までより重くならない (できれば打鍵の遅れが減ったと感じるか)
- [ ] 「もしかして」の案内が出ているときの Tab が、今までどおり動く
- [ ] 絵文字・漢字を含む変換ボックス (再変換・ユーザー辞書の語の後ろなど) でも、落ちたり案内が変わったりしない

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 照合のテストで 1 件でも結果が違えば、その入力で今までの道に戻す範囲を広げる (判定は変えない)。直せなければ止めて報告する。
- O12 で、スレッドの安全が既存のコードではっきり保たれると読めない、または native・Swift の入口を変えないと効かないときは、作らずに理由を報告する。

## 記録 (ループが書く)
- 2026-12-16 クラウド (ブランチ req/093-misspelling-find-alloc): O8・Q1 を実装。.NET SDK を取れずビルド・テストは**未確認** (CI で確かめる)。同じ手順を Python (Unicode 15.1) に写した模擬で、新旧 6,000 件が一致することだけ見た (C# のコンパイル・.NET の正規化での一致は CI の照合テストで見る)。
- O12 は作らなかった。理由:
  - 意味・訳語の辞書は `Lazy<T>` の既定のモード (ExecutionAndPublication) で、裏のスレッドで先に `.Value` を読んでも安全に読める (ここは安全)。
  - しかし Core には、最初の `meltype_create` より前に必ず呼ばれる入口が無い。Mac の初期化 `meltype_init` は `src/Meltype.Mac.Native/Exports.cs` にあり、そこから先読みを始めるには native の入口を変える必要がある (今回は変えない決まり)。
  - Core だけで済ませる案は、どちらも怪しい: `MeltypeSession` の静的コンストラクターは最初の `meltype_create` と同じ時に走るので効き目が無い。`[ModuleInitializer]` はライブラリを読み込んだ時に Windows 版・テストも含めて裏のスレッドを立てることになり、範囲が広すぎる (テストの割り当ての計測にも混ざる)。
  - 61.68 ms のうち意味・訳語の辞書の分がどれだけかも測られていない (CandidateDictionary・UserDictionary・LanguageMemory なども最初に読む)。
  - 次の一手 (人の判断): `MeltypeSession.Prewarm()` (Core) を足して `meltype_init` から呼ぶ要件を別に立てる (native の変更なので承認が要る。Mac で 1 回目の `meltype_create` の時間を測る)。
