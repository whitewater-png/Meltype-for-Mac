---
title: メールアドレスの @ の前を、打ち間違いの直しで書き換えない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-04.md 候補 1)
source: docs/voice/2026-12-04.md (ブランチ voice/2026-12-04) 候補 1 / 本家 #2801
scope: core
---

# 071 メールアドレスの @ の前を、打ち間違いの直しで書き換えない

番号について: main の最大は 066 だが、開いている PR が 067〜070 を使っているので、071 にした (LESSONS 2026-11-23)。

候補の選び方: 同じ文書の候補 2 (`e5489` を辞書に 1 行) は、`dictionaries/english.txt` に `e5489` を足しても `e5489` → `え5489` のまま変わらなかった (2026-12-05、作業ツリーで試して戻した。数字で区切られるので辞書の語として見られない)。辞書だけでは直らず判定ロジックの変更が要るので、今回は選ばなかった。候補 3 (`ww` の表示) は表示の経路の変更で、実機のライブ変換の見え方が完成条件の中心に近いので選ばなかった。

## 背景 (誰が、何に困っているか)
- 本家 #2801 (1.7.1、コードを読んだ報告。声の文書の要約を通したもの): メールアドレスの `@` の前が、打ち間違いの直しで書き換わる。
- この fork でも起きる。打っていない字が足されて、送り先の違うアドレスになる。表示も書き換わるので気づきにくい。
- 今の挙動 (Core の `--repro`、最後のキーは Enter、2026-12-05、`origin/main` 195b62a。実機は未確認):

  | 打鍵 | 表示 | 確定 |
  |---|---|---|
  | `onegaishimsu@example.com` | `onegaishimasu@example.com` | `onegaishimasu@example.com` |
  | `sumimsen@example.co.jp` | `sumimasen@example.co.jp` | `sumimasen@example.co.jp` |
  | `kochirani:onegaishimsu@example.com` | `こちらに:onegaishimasu@example.com` | `こちらに:onegaishimasu@example.com` |
  | `<onegaishimsu@example.com>` | `＜onegaishimasu@example.com>` | `＜onegaishimasu@example.com>` |
  | `user@onegaishimsu.com` | `user@onegaishimasu.com` | `user@onegaishimasu.com` |
  | `@onegaishimsu` | `@onegaishimsu` | `@onegaishimasu` |
  | `arigatou@example.com` | `arigatou@example.com` | `arigatou@example.com` (変わらない) |

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/CompositionText.cs`
  - 打ち間違いの直しは `FixTypos`。記号を打った時点 (`Append` の `else FixTypos();`) と、確定・変換の直前に呼ばれる。
  - `@` を打った時点では、まだドメインが無いので `onegaishimsu` は日本語の区間に見え、そこで `onegaishimasu` に直される。直した後は元の綴りが残らない。
  - 直さない文字は `EnglishMask` で決める (5 文字以上の知っている語・保護区間・`.` の後ろの名前など)。`@` の前後の名前 (`CompositionDetector.UserNameEnd` が英語にする区間) は入っていないので、ドメインの `.` を打った時点・確定の時点でも直される。
- 正解表のメールアドレスの行 (`eval/cases/upstream-quality.tsv` の 5 行・`mac-protected-spans.tsv`・`mac-terminal.tsv`・`upstream-guards-1122.tsv`) は、どれも直しの対象にならない綴り。
- `docs/KNOWN_LIMITS.md` の K88 (3) に、先頭が `_`・`@` の入力で表示と確定がずれる型が書かれている (`_zoverdesu` → 表示 `_zoverdesu`・確定 `_zovedesu`)。
- 本家の扱い: 協力者が本家の main で再現し、「その直しの仕組みは本家 PR #2588 で消した」として not planned で閉じた (声の文書による。コードは読んでいない・写さない)。

## minimum の要件 (これだけは満たす)
1. メールアドレスの形 (英字の名前 + `@` + 英字で始まるドメイン) の `@` の前は、打ったとおりの英字で確定する。表示と確定が同じになる。
   - 単独 (`onegaishimsu@example.com`・`sumimsen@example.co.jp`)
   - 前に日本語と `:` がある形 (`kochirani:onegaishimsu@example.com`)・`<` で囲んだ形
2. `@` の後ろの英字 (ドメイン・メンション) も、打ち間違いの直しで書き換えない (`user@onegaishimsu.com`・`@onegaishimsu`)。表示と確定が同じになる。
3. 次の形は今のまま守る:
   - `@` を含まない日本語の打ち間違いの直し: `onegaishimsu` → `おねがいします`、`sumimasne` → `すみません`
   - `@` の後ろがドメインでない形の確定: `onegaishimsu@` → `おねがいします@`、`sumimsen@` → `すみません@`、`sumimsen@3nin` → `すみません@3nin`
   - 正解表のメールアドレスの行 (`taro.yamada@example.com`・`tanaka@example.com` など) と `ato@hitori`・`@yksr_melt arigatou`

## 非目標 (今回はやらない)
- `@` の前に `.`・`-`・`+` がある名前 (`sumimsen.taro@example.com`・`sumimsen-taro@…`・`onegaishimsu+news@…`) の、記号より前の部分。`.` などを打った時点ではメールアドレスか日本語の文 (`sumimsen.` = すみません。) か分からず、そこで直される。今の値 (`sumimasen.taro@example.com` など) のまま変えない。
- 先頭が `_` の入力の表示と確定のずれ (K88 (3) の `_zoverdesu`)。
- 本家の `sumimasnewwww` の形と、打ち間違いの直しの仕組みそのものを消すこと。

## 受け入れる変化 (base と比べて分かったこと。受け入れてよいかは人が判断する)
実装者が自作の 413 入力 (打ち間違い 9 語・正しい語 9 語 × `@` の前後・ドメイン・メンション・句読点などの 25 形) と、査読員が自作の 2,593 入力 (`@` なし 1,841・`@` あり 752) を、base (`origin/main` 195b62a) とこのブランチで Core で比べた (2026-12-05、最後のキーは Enter と Space。実機は未確認)。
1. 確定が変わるのは `@` を含む入力だけで、どれも打ったとおりの英字になる向き (例: `onegaishimsu@hitori` onegaishimasu@hitori → onegaishimsu@hitori、`taro.sumimsen@example.com` taro.sumimasen@… → taro.sumimsen@…、`@arigtou arigatou` @arigatou ありがとう → @arigtou ありがとう)。日本語の部分 (ASCII 以外) が変わったものは 0。
   - `@` を含まない入力の確定の変化は 0 (査読 1 周目の直しの後に、査読員の 990 入力 (数字の前の打ち間違い + n の形) を打ち直して 0 を確かめた。境界例の一括比較 `tools/boundary-sweep.sh` は、直しの前の木の full 684,122 入力で変化 0、直した後の木の light 35,862 入力で変化 0 (査読 2 周目)。査読 2 周目の `@` なし 1,841 入力も、確定・表示とも変化 0)。
2. 日本語の打ち間違い + ドメインの無い `@` は、確定は base と同じだが、Enter の前の表示が変わり、表示と確定がずれる (打ち間違いを確定のときに直す、`@` の無い `onegaishimsu` と同じ見え方)。実装者の 413 入力で 36 入力。査読員の 1 周目の `@` あり 739 入力 (末尾が空白の 13 入力は除く) で新しくずれたもの 46・ずれなくなったもの 45、2 周目の `@` あり 3,129 入力で新しくずれたもの 140・ずれなくなったもの 140 (新しくずれたものは、どれも確定が base と同じ)。型は次の 2 つ。打っていない字が表示や確定に出る向きのものは無い。
   - 表示に打ち間違いが残る: `sumimsen@` 表示 すみません@ → すみmせん@ (確定 すみません@)。`sumimsen@3nin`・`sumimsen@1`・`sumimsen@@`、n + `@` の `onegaishimsun@` (表示 おねがいしmすん@・確定 おねがいしますん@) も同じ。打ち間違いと `@` の間に数字がある形も同じ (`otsukaresmadesu1@3nin` 表示 おつかれさまです1@3nin → おつかれsまです1@3nin、確定 おつかれさまです1@3nin。base は `@` を打った時点で前の打ち間違いを直していたため)。
   - 表示に出ていた子音が確定で消える: `tarok@` base は表示・確定とも たろ@、この要件の後は表示 たろk@・確定 たろ@ (査読 1 周目の指摘)。表示に出ていた ん が確定で消える形もある: `otsukaresmadesun1@1` base は表示・確定とも おつかれさまです1@1、この要件の後は表示 おつかれsまですん1@1・確定 おつかれさまです1@1 (`@` の無い `otsukaresmadesun1` の base の見え方と同じ。査読 2 周目の指摘)。
3. 表示と確定がずれていたメンション (`@sumimsen` 表示 @sumimsen・確定 @sumimasen) は、どちらも `@sumimsen` になってずれなくなる。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/mac-protected-spans.tsv` に次の行を足し、実装前は外れ、実装後は当たる
  ```
  onegaishimsu@example.com	onegaishimsu@example.com	full
  sumimsen@example.co.jp	sumimsen@example.co.jp	full
  kochirani:onegaishimsu@example.com	こちらに:onegaishimsu@example.com	full
  <onegaishimsu@example.com>	＜onegaishimsu@example.com>	full
  kyouhasumimsen@example.com	kyouhasumimsen@example.com	full
  user@onegaishimsu.com	user@onegaishimsu.com	full
  @onegaishimsu	@onegaishimsu	full
  ```
  (`kyouhasumimsen@example.com` は今 `kyouhasumimasen@example.com`。`<…>` の `＜` は今の挙動のまま)
  守る行 (今も当たる): `onegaishimsu` → `おねがいします`、`sumimasne` → `すみません`、`onegaishimsu@` → `おねがいします@`、`sumimsen@` → `すみません@`、`sumimsen@3nin` → `すみません@3nin`、`arigatou@example.com` → `arigatou@example.com`
- [x] テスト: `src/Meltype.Core.Tests/FeedbackTests.cs` の `RomajiTypoTests` に `Req071_EmailAddress_IsNotRewrittenByTypoCorrection` を足す。
  - 要点: 上の直す行を打ち、Enter の確定を完全一致で比べ、Enter の直前の表示 (確定済み + 変換中) と確定が同じことも比べる。守る行は確定だけを比べる。
  - 実装前は赤。
- [x] 回帰なし: `tools/eval-compare.sh` (base `origin/main`) の broken 0、Core のテスト全件通過。
- [x] 査読: 別エージェントが、`@` を含む境界例 (日本語の打ち間違い + `@` + 数字・空白・ドメイン、メンション、`@` の無い打ち間違い) を自分で作って base と比べ、`@` を含まない入力の確定が変わらないことを確かめる。
- [x] 文書: `docs/KNOWN_LIMITS.md` に、非目標 1 (記号の入った名前) を書く必要があるかを確認する。→ 書かない。base から同じ挙動で (この要件で悪くならない)、同じ系統の K88 (3) (記号の入った入力の打ち間違いの直し) が既にある。値はこの要件書の非目標に残した。直すかは人が決める。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す。すべて未確認)
- [ ] TextEdit: `onegaishimsu@example.com` + Enter → `onegaishimsu@example.com` (打っている間の表示も)
- [ ] Safari のフォーム (メールの入力欄): `sumimsen@example.co.jp` + Enter → `sumimsen@example.co.jp`
- [ ] ターミナル (zsh): `git config user.email onegaishimsu@example.com` + Enter → 打ったとおり
- [ ] TextEdit: `kochirani:onegaishimsu@example.com` + Enter → `こちらに:onegaishimsu@example.com` (漢字の形は azooKey による)
- [ ] TextEdit: `onegaishimsu` + Enter → `お願いします` (打ち間違いの直しは今までどおり効く)
- [ ] Discord など: `@onegaishimsu` + Enter → `@onegaishimsu`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `@` を含まない日本語の入力で、確定が 1 件でも変わったとき。
- 判定 (`CompositionDetector`) の区間分けを変えないと直らないとき (この要件は打ち間違いの直しの範囲だけを変える)。

## 記録 (ループが書く)
- 2026-12-05、クラウドの定期タスク。実装は上位のモデル、査読は査読員の定義どおり。
- 先に赤: 正解表の直す 7 行が外れ、`Req071_...` が落ちることを、直す前のコミット (fb227a4) で確かめた (査読員も自分の worktree で確かめた)。
- 直し: `CompositionText.Append` で `@` を打った時点では打ち間違いを直さない。`EnglishMask` で、`@` を含む英語の区間と `@` の直後の英語の区間を直さない。`@` の直前の並びを確定のときに直すとき、最後の n・子音を捨てない。
- 数字 (クラウド Linux、偽の変換エンジン): Core のテスト 1415/1415 passed (出力に「スキップ」8 行。`grep -c 'スキップ'`)。`tools/eval-compare.sh` (base `origin/main` 195b62a) broken 0 / fixed 7 / added 0 / removed 0、合計 933/1041 → 940/1041。
- 境界例の一括比較 (`tools/boundary-sweep.sh` full): 684,122 入力で、日本語の損失 0・英語の損失 0・その他の変化 0 (1 周目の直しの前の木で測った。直しは変化を減らす向きの絞り込みだけ)。
- 査読:
  - 1 周目: 止める 1 (最後の n を捨てない処理が、数字の前の打ち間違い (`otsukaresmadesun1` → base おつかれさまです1、直しの前 おつかれさまですん1) にも掛かり、`@` を含まない入力の確定が 70 件変わった)・直す 3 (KNOWN_LIMITS の判断の記録、AGENT_STATE、受け入れる変化に `tarok@` の型)・任意 1 (守る行の表示を固定していない。表示の変化はこの要件書に書いたので、テストでは固定しない)。止める 1 は、処理を「後ろが `@` の並び」だけに絞って直し、査読員の 990 入力で確定・表示の変化 0 を確かめた。
  - 2 周目: 止める 0・直す 2 (受け入れる変化 2 の範囲と型が実測より狭い、査読員の件数 56 は 46 の誤り)・任意 2 (一括比較が直しの前の木の値であること、コードのコメントの経緯)。4 件とも入れた。
- 手戻りの原因: 自作の境界例に、数字の前で打ち間違いを直す形が無かった。
- 測れていないこと: azooKey の漢字変換・実機の入力欄 (TextEdit・Safari・ターミナル)・macOS のスペルチェッカー。Windows・Linux は対象外。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/69
