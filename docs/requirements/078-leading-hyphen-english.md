---
title: 語の頭の - + 英単語 (検索の除外 -sale・-tag) の - を、長音 ー にしない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-07.md 候補 1)
source: docs/voice/2026-12-07.md 候補 1 (本家 #2900 の確かめの途中で、この fork で見つけた)
scope: core
---

# 078 語の頭の - + 英単語の - を長音にしない

## 背景 (誰が、何に困っているか)
- 検索の除外 (`-sale`・`-tag`) を打つ人が困る。英単語は英字のままなのに、頭の `-` だけが長音 `ー` になる (`ーsale`)。
- 同じ形でも、ローマ字として読めない語 (`-filter`・`-test`・`-world`) は `-filter` のまま守られるので、そろわない。
- 今の挙動 (2026-12-08、クラウドの Core、origin/main `c842b4d`、`--repro`、偽の変換エンジン・同梱の英単語の一覧・既定の設定、最後のキーは Enter):

| 打鍵 | 表示 (Enter の直前) | 確定 |
|---|---|---|
| `-sale` | `ーsale` | `ーsale` |
| `-tag` | `ーtag` | `ーtag` |
| `-hello` | `ーhello` | `ーhello` |
| `-line` | `ーline` | `ーline` |
| `-mail` | `ーmail` | `ーmail` |
| `-salewo` | `ーsaleを` | `ーsaleを` |
| `-filter` (対照) | `-filter` | `-filter` |
| `-muted` (対照・今回は直さない) | `ーむted` | `ーむted` |
| `-ringo` (対照) | `ーりんご` | `ーりんご` |
| `- ringo` (対照) | `りんご` | `- りんご` |

## 今の動き (既に分かっていること)
- `--segments -sale` → `JA:- | EN:sale`。語 (`sale`) は英語の区間になるが、頭の `-` だけが日本語の区間に残り、長音 `ー` で表示される。
- 頭の `-` + 英字を英字のまま守るのは `CompositionDetector.ProtectedEnd` のオプションの規則 (Mac 独自)。1 本の `-` は「ローマ字として読めない (`-xzvf`)・大文字を含む (`-Wall`)・1〜2 文字 (`-la`)・直前が英語」のときだけ守る。`sale`・`tag`・`hello` はローマ字の打ちかけとして読めるので守られず、語の判定 (英単語) だけで英語の区間になる。
- `docs/KNOWN_LIMITS.md` の K09 (行頭の `- kyou wa`) と K78 (`--name` などローマ字で読めるオプション) が近いが、「頭の `-` + 英語と判定された語」は無い。正解表にも無い。
- 本家 (yksr-melt/Meltype) の扱い: 本家 #2900 (開発者の TODO) が `-` の区別の仕方を考えたいとしている。具体的な直し方は未確認 (クラウドからは本家に届かない。本家のコードは読んでいない)。

## minimum の要件 (これだけは満たす)
1. 語の頭 (入力の先頭で前の文字が空白・開きの記号・無し、または入力の中の空白・開きの記号の直後) の `-` 1 本のすぐ後ろが、英語の区間 (英字で始まる) と判定されたときは、`-` を長音にせず、英語の区間の頭に入れて半角の `-` のまま残す (`-sale` → `-sale`)。
2. 語の判定そのものは変えない。後ろが日本語の区間 (`-ringo`・`-kyou`・`-muted` の `mu`) のときは今までどおり `ー`。
3. 語の頭でない `-` (`kyou-sale`・`sa-ba-`・`kion-10do`)、`-` の後ろが空白・数字 (`- ringo`・`-10`) は今までどおり。

## 非目標 (今回はやらない)
- `-muted`・`-mute` のように、語の一部がローマ字として読めて日本語の区間に入る形 (`ーむted`)。語の判定の変更になり、K78 と同じ論点 (日本語のダッシュを壊さない) なので人が決める。
- `--muted` の表示 (`ーーむted`) と確定 (`--muted`) のずれ、`--sale` (`ーーsale`)。`--` は K78 の規則の範囲。
- 日本語の後ろの Space が変換になる今の決まり (`kensaku -sale` の空白)。
- 語の頭でない `-` (`kyou-sale` → `きょうーsale`)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 正解表: `eval/cases/leading-hyphen-078.tsv` に次の行を足し、直す行は実装前は外れ、実装後は当たる。守る行は前後とも当たる
  ```
  -sale	-sale	full	直す
  -tag	-tag	full	直す
  -hello	-hello	full	直す
  -salewo	-saleを	full	直す (後ろの助詞は日本語)
  - ringo	- りんご	full	守る
  sa-ba-	さーばー	full	守る
  -10	-10	full	守る
  -filter	-filter	full	守る
  -rf	-rf	full	守る
  kion-10do	きおんー10ど	full	守る (今の値)
  -ringo	ーりんご	full	守る
  -muted	ーむted	full	守る (今は直さない。非目標)
  kyou-sale	きょうーsale	full	守る (語の頭でない)
  ```
- [ ] テスト: `src/Meltype.Core.Tests/LeadingHyphen078Tests.cs` に、直す形・守る形・打っている途中の表示 (`-sale` を打ち終えた時点の表示が `-sale`) を足す。実装前に赤になることを確かめる。
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- [ ] 境界例: 語の頭の `-` + 日本語・英語の語 (約 100 入力。Enter・Space・確定なし) を base と比べ、変わった形を下の「受け入れる変化」に表で書く。

## 受け入れる変化 (実装後に base と並べて書く)
(実装後に記入)

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] Safari の検索欄 (Google など): `-sale` + Enter → `-sale`
- [ ] TextEdit: `-tag` + Enter → `-tag`、`-salewo` + Enter → `-saleを` (または漢字の `を`)
- [ ] TextEdit: `-ringo` + Enter → `ーりんご` (または漢字。頭は長音のまま)
- [ ] TextEdit: `- ringo` + Enter → `- りんご` (箇条書きは今までどおり)
- [ ] ターミナル (zsh): `grep -line` のような打ち方で `-line` が崩れない
- [ ] 実機の `NSSpellChecker` が `sale`・`tag` を英語と見るかで結果が変わる。英語と見ない語は今までどおり `ー` になる (この要件の外)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 日本語の文 (`-kyou`・`-sorekara` のような長音・ダッシュ + 日本語) が 1 つでも崩れ、規則の狭め方で戻せない。

## 記録 (ループが書く)
- 2026-12-08 定期タスクが `docs/voice/2026-12-07.md` の候補 1 から作った (自動承認)。
