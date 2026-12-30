---
title: CompositionController.cs を責務ごとに分ける (挙動は変えない)
status: approved   # 2026-12-28 リョウさんが提案書の T3-1 を一括承認 (引き継ぎ書 2026-12-28_1454 の §4、A4)
source: 提案書 T3-1a
scope: core
---

# 171 CompositionController.cs を責務ごとに分ける

## 背景 (誰が、何に困っているか)
- `src/Meltype.Core/Composition/CompositionController.cs` が 5,534 行の 1 ファイルで、直す場所を探すのも、差分を査読するのも手間がかかる。

## 今の動き (既に分かっていること)
- クラスは元から `partial` (`[GeneratedRegex]` のため)。`CompositionDetector` は既にファイルで分けている。
- 引き継ぎ書が挙げた責務: 状態機械・変換後ガード・候補と注記の整形・`CompositionView` の生成。
- 静的フィールドの初期化子が、このクラスの中のほかのメンバーを読むのは 1 か所 (`WordsBeforeAmbiguousWord` → `WordsBeforePronoun`)。partial の間では初期化の順が決まらないので、この 2 つは同じファイルに、同じ順で置く。

## minimum の要件 (これだけは満たす)
1. メンバーを、前の注釈ごと、責務ごとの `partial` のファイルへ移す。本体・注釈・名前・見え方は変えない。
2. `CompositionView`・`ICompositionHost`・`CompositionOptions` は、自分のファイルへ移す。

## 非目標 (今回はやらない)
- 型の切り出し (`Clause`・打ち直し・日付や単位の候補を作る静的な関数などを、別のクラスにする)。見え方と静的な初期化が変わり、移動だけでは確かめられなくなる。
- 長いメソッドを分ける (`HandleKey`・`StartConversion` など)。名前の変更。死んでいるコードの削除。
- `CompositionText.cs`・`CompositionDetector.cs` の分割。

## 完成条件 (先に決める。機械で判定できる形)
挙動を変えないので、「先に赤を確かめる」正解表の行とテストは足さない。
- [x] 移動だけ: 分割前の行の多重集合のうち、分割後に無い行が 0。足した行は `using`・`namespace`・クラス宣言・波かっこ・空行・注釈だけ
- [x] 移動だけ: 元の 374 メンバーの原文 (前の注釈ごと) が、分割後のファイルにそれぞれ 1 回ずつ、そのまま現れる
- [x] ビルドした `Meltype.Core.dll` の型・フィールド・メソッドの本体 (IL) が、分割前と同じ。コンパイラーが付ける連番と並び順は無視する。`.ctor` と `.cctor` は、フィールドごとの初期化の集まりが同じ
- [x] Core のテスト全件通過 (`ReferenceEquivalenceTests`・`AllocBudget103Tests` を含む)
- [x] `tools/eval-compare.sh` の broken 0 / fixed 0
- [x] `tools/boundary-sweep.sh light` の日本語の損失・英語の損失・その他の変化が 0
- [x] `src/Meltype.Mac.Native` のビルドの警告が増えない

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [x] 版を入れ替えたあと、ローマ字入力 → Space で変換 → Enter で確定ができる

実機の結果 (2026-12-29、main 7baeaf88 の版): AI の画面操作 (テキストエディット、リョウさんのデータの写し、普段の設定)。私は学校に行く を Space で変換し、→ で文節を移って Enter で確定した。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 本体を書き換えないと分けられない所があったら、そこは分けない。

## 記録 (ループが書く)
- 2026-12-29 実装。結果: 行の比較は消えた行 0、足した行 167。IL は 10,574 件のうち `.ctor` と `.cctor` の 2 件だけが初期化の順の違いで、中身の集まりは同じ (static 30 件・インスタンス 27 件の区切り)。Core 2148 / 2148、正解表 2329 / 2418 で broken 0 / fixed 0、境界例 light 35,907 入力で 0 / 0 / 0、Native の警告 0 → 0。
- 2026-12-29 査読 1 周 (別の査読員が、証拠を自分で作り直した): 止める 0・直す 1 (本体の先頭の注釈が「状態は全部ここ」と読めた)・任意 5。直すと任意 4 件を直した。直したのは注釈と文書だけ。見送り: `.Clauses` の見出し「変換後も続けて入力」の範囲の広さ (分割前から同じ)。
- 2026-12-29 `mac/build.sh --no-install` が通り、自己テスト 449・468 件、AOT の確認 7 件に合格、刈り込みの警告 0 (注釈を直す前の版)。実機は未確認。
