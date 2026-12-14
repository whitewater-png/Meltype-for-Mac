---
title: ぶいちゃ の変換の候補に VRChat を出す (同梱の語句には入れない)
status: approved   # 定期タスクによる自動承認。元: docs/voice/2026-12-01.md 候補 2 (定期タスクを設定したリョウさんの指示)
source: docs/voice/2026-12-01.md 候補 2 (voice/2026-12-01 ブランチ。本家 #2608)
scope: dictionary
---

# 067 ぶいちゃ の変換の候補に VRChat を出す (同梱の語句には入れない)

## 背景 (誰が、何に困っているか)
- 本家 #2608 (2026-12-01、辞書の要望): 略した読み `ぶいちゃ` (`buicha`) の変換で `VRChat` を出してほしい (コメントで `VRC` も)。本家の作者は対応予定と投稿している。
- 今の挙動 (Core、main `d173ff9`、偽の変換エンジン): `buicha` + Space の候補は `ぶいちゃ|ブイチャ|ﾌﾞｲﾁｬ|buicha|ｂｕｉｃｈａ` で、`VRChat` は無い。`dictionaries/phrases.txt` には `ぶいあーるちゃっと → VRChat` だけがある。
- azooKey (実機の変換エンジン) が `ぶいちゃ` に何を返すかは**未確認**。

## 今の動き (既に分かっていること)
- 関係する場所: `dictionaries/candidates.txt` (補助辞書。Space の候補に足すだけで、最初の候補は変えない)、`dictionaries/phrases.txt` (同梱の語句。1 つの文節にして強制する。読みの途中にも当たる: `UserDictionary.Split`)。
- **声の候補の案 (phrases.txt に足す) は採らない。** main に 1 行足した写しで打って確かめた (2026-12-02、偽の変換エンジン、ライブ変換 ON):

  | 打鍵 | main | phrases.txt に `ぶいちゃ → VRChat` を足した写し |
  |---|---|---|
  | `habuichatta` + Enter | `省いちゃった` | `はVRChatった` |
  | `habuichadame` + Enter | `省いちゃだめ` | `はVRChatだめ` |
  | `sabuichan` + Space + Enter | `サブイちゃん` | `さVRChatん` |

  (main の列は、テストの変換エンジンが 1 文節で返す作例の値。) `省いちゃった`・`省いちゃう` は普通の言い方なので、phrases.txt の決まり (ほかの語の一部になりにくいものだけ) に合わない。
- candidates.txt に足した写しでは、打った読みの全体が `ぶいちゃ` なら、変換エンジンが `ぶい|ちゃ` の 2 文節に分けても 1 文節にまとまり (`CompositionController` の文節の合流。表示と確定の文字列は `部位茶` のまま)、`buicha` + Space の候補に `VRChat` が出る。`habuichatta` の候補・確定は変わらなかった。
- **限界**: 文の中では、変換エンジンが `ぶいちゃ` + 助詞 (`を`・`に`・`って` など補助辞書の語尾) を 1 文節にしたときだけ出る。`ぶい|ちゃに` のように分けると出ない (作例のエンジンで `buichanikiteru` + Space の候補に `VRChat` は無い。テストに記録)。azooKey がどう分けるかは未確認。
- `って` は補助辞書の語尾なので、文節の読みが `ぶいちゃって` ちょうどなら 2 番目以降の候補に `VRChatって` が出る (最初の候補は変わらない)。`ぶいちゃん` は語尾でないので `VRChatん` は出ない。
- 本家の扱い: 本家は辞書に足す予定 (PR は読んでいない。写していない)。クラウドからは本家に届かない。

## minimum の要件 (これだけは満たす)
1. `buicha` + Space の候補に `VRChat` が出る (最初の候補は今までどおり。強制しない)。
2. `ぶいちゃ` を読みの一部に含む日本語 (`はぶいちゃった`・`はぶいちゃだめ`・`さぶいちゃん`) の候補・確定を変えない。
3. `ぶいちゃ` を phrases.txt に入れない理由を、テストで固定する。

## 非目標 (今回はやらない)
- `VRChat` を最初の候補にする (強制)。巻き込みがあるので、やるなら人が決める。
- `VRC` を候補に足す (本家のコメントの提案。人が決める)。
- ライブ変換の表示や Enter だけの確定を変える。
- 判定ロジック・Swift・設定や学習データの形式の変更。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/BuichaVrchat067Tests.cs` に `Req067_Buicha_OffersVrchatCandidate` を足す (要点: 補助辞書に `ぶいちゃ → VRChat`。`buicha` + Space の候補に `VRChat`、最初の候補は かな / 変換エンジンの答えのまま。エンジンが `ぶい|ちゃ` に分けても出る。`buichawoyaru` + Space で `VRChatを` が選べる。Space 2 回 + Enter で `VRChat`)。実装前は外れ、実装後は当たる。
- [x] テスト (守り): `Req067_Buicha_IsNotBundledPhrase_OrdinaryJapaneseIsKept` (要点: `UserDictionary.Split` が `ぶいちゃ`・`はぶいちゃった`・`はぶいちゃう`・`はぶいちゃだめ`・`さぶいちゃん` に `VRChat` を当てない。ライブ変換 ON・OFF で `省いちゃった`・`省いちゃだめ`・`サブイちゃん` のまま確定する。`ぶいあーるちゃっと → VRChat` は残る)。phrases.txt に `ぶいちゃ` を足した写しで落ちることを確かめる。
- [x] 辞書: `node tools/check-dictionaries.mjs` がエラー 0。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- 正解表 (`eval/cases/*.tsv`) には行を足さない: 正解表は確定の文字列だけを比べ、Space の候補は書けない。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `buicha` + Space → 候補に `VRChat` が出る (何番目かも見る)。出ない場合は、azooKey の文節の分け方で補助辞書に届いていない
- [ ] TextEdit: `buichawoyaru` + Space → `ぶいちゃを` の文節の候補に `VRChatを` が出る (azooKey が `ぶいちゃを` を 1 文節にしないと出ない)
- [ ] TextEdit: `buichanikiteru` + Space → 候補に `VRChatに` が出るか (文節が `ぶい|ちゃに` に分かれると出ない。出なければ記録する)
- [ ] TextEdit: `habuichatta` + Space → `省いちゃった` (`VRChat` が混ざらない)
- [ ] TextEdit: `habuichatte` + Space → 最初の候補が `省いちゃって` (`VRChatって` が最初に来ない)
- [ ] TextEdit: `buia-rutyatto` + Space → `VRChat` (今までどおり)
- [ ] Zenzai ON でも上の 6 つが同じ

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 候補に足すだけで、`ぶいちゃ` を含まない読みの候補・確定が変わる。
- 候補に出すために判定ロジックや `UserDictionary`・`CompositionController` の変更が要る。

## 記録 (ループが書く)
- 2026-12-02 定期タスク (クラウド)。声の候補 2 の案 (phrases.txt) は、上の表の巻き込みが出たので採らず、補助辞書 (candidates.txt) に 1 行足す形にした。候補 1 (`u` で始まるコマンド名) は要件 064 (PR #60) の受け入れの判断待ちと `uname` の人の判断があるので選ばず、候補 3 (IT 用語集の候補の並び) は測ってから直し方を決める形で、完成条件が先に決まらないので選ばなかった。
- 赤の確認: テストだけ足した木で `Req067_Buicha_OffersVrchatCandidate` が FAIL (「補助辞書に ぶいちゃ → VRChat」)、守りのテストは PASS。candidates.txt に 1 行足して 2/2。phrases.txt にも足した写しでは 0/2 (守りが落ちる)。
- 数字: Core 1416/1416 (main は 1414。スキップ 8 件 = `grep -c 'スキップ'`)、eval-compare (base origin/main `d173ff9`) 927/1028 → 927/1028、broken 0 / fixed 0 / added 0 / removed 0。`check-dictionaries.mjs` エラー 0 (警告 1 は main と同じ `japanese-mode.txt`)。
- 測れていないこと: azooKey の `ぶいちゃ` の文節の分け方と候補、実機の候補ウィンドウの並び、Zenzai ON。実機は未確認。Windows・Linux は対象外。
- 査読 (別エージェント) 1 周目: 止める指摘なし。直す 2 件 (「2 文節に分けても出る」は読み全体が `ぶいちゃ` のときだけ、という限界の書き足しと実機チェックリストの行 / AGENT_STATE の更新) と任意 1 件 (`habuichatte` の守り) を入れた。任意 1 件 (候補のテストの先頭の assert で打鍵の部分の赤が個別に見えない) は、ほかに `VRChat` を出す経路が無いので直さない。査読員は境界例 22 打鍵 × 条件を base と比べ、差は `ぶいちゃ` (+ 語尾) の Space の候補に `VRChat` が入るものだけだった。
- PR の URL: `docs/AGENT_STATE.md` の 067 の行を参照。
