---
title: 開発・パソコン・ゲームのカタカナ語の候補に、英語のつづりを足す
status: approved (定期タスクによる自動承認。元: docs/voice/2027-01-01.md 候補 1)
source: docs/voice/2027-01-01.md 候補 1 (voice/2027-01-01 ブランチ。本家 #3757・v2.0.0)
scope: dictionary
---

# 196 開発・パソコン・ゲームのカタカナ語の候補に、英語のつづりを足す

## 背景 (誰が、何に困っているか)
- 本家 #3757 の提案: `えくすぽーと`・`こんぴゅーたー`・`さーばー`・`りすぽーん`・`でばっぐ` を変換したとき、候補の後ろの方に `export`・`computer`・`server`・`respawn`・`debug` を出してほしい。
- 今の挙動 (Core。main 632dcb65 の辞書で確かめた。実機は未確認): `さーばー`・`こんぴゅーたー`・`かめら` には英語が**もう出る**。`でばっぐ`・`えくすぽーと`・`りすぽーん`・`でぷろい` などには出ない。

## 今の動き (既に分かっていること)
- 声の文書は「英訳の辞書にカタカナの見出しがほぼ無い」と書いているが、見出しはカタカナでなく**ひらがな** (`さーばー	n	server,dispenser`) で入っていて、読みで引く (`TranslationDictionary.Lookup`)。仕組みは既にあり、足りないのは語だけ。
- `dictionaries/translations.txt` は JMdict の「よく使う語」だけから作るので、`debug`・`deploy`・`repository` のような語が入らない。
- 英訳の候補は、日本語の候補の後ろに出る (`AddTranslations`)。選んでも普通の変換の学習には入らない (要件 134)。設定「英訳の候補」で OFF にできる。
- 本家 (v2.0.0) の表・コードは見ていない・写していない。

## minimum の要件 (これだけは満たす)
1. JMdict 側に無い、よく使う開発・パソコン・ゲームのカタカナ語の英語のつづりを、英訳の候補に足す。表は手で書き、外の辞書や他のソフトの表を写さない。
2. 足す語の読みは 3 文字以上 (短い読みに英語を出さない)。
3. 1 番目の候補と、今ある英訳は変えない。
4. 英語を選んでも、日本語の変換としては学習しない (今の仕組みのまま)。
5. `translations.txt` を作り直しても足した語が消えない (元の表を `tools/translations-loanwords.tsv` に置き、生成スクリプトが末尾に足す)。

## 非目標 (今回はやらない)
- 候補の並びの変更。英訳は今までどおり日本語の候補の後ろに出る。絵文字のある語では、絵文字の後ろになる (本家の提案は絵文字の前)。
- JMdict 側に読みがある語の訳の追加・変更 (`こみっと` は committing・commitment のままで commit は無い。`そーす` の source、`ぱーす` の parse なども同じ)。
- `すきーま` (schema)。スキーまで が すきーま + で と読まれ、今ある ski の英訳が変わる (テスト 5 で見つけた)。
- 2 文字の語 (`ばぐ`・`ろぐ`・`たぐ`)、予測変換、判定 (日英の区切り)、Swift。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト `src/Meltype.Core.Tests/KatakanaEnglish196Tests.cs`。同梱の辞書で確かめ、1・2 は実装前に落ちる
  1. `debaggu`・`ekusupo-to`・`risupo-nn`・`depuroi` + Space の候補に `debug`・`export`・`respawn`・`deploy` が出る。1 番目はカタカナの変換のまま
  2. 助詞が付いても出る (`debagguwo` → `debugを`)
  3. `さーばー`・`こんぴゅーたー` は今までどおり `server`・`computer` が出る
  4. 足した語の読みはすべて 3 文字以上のひらがなで、今ある読みと重ならない
  5. 今ある語 × 後ろに付く助詞の全組み合わせで、英訳が足す前と同じ
  6. `debug` を選んでも、変換の学習に入らない
- [ ] `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` のエラー 0。`node tools/make-translations.mjs --loanwords` を流しても差分が出ない
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過
- [ ] 文書: `THIRD-PARTY-NOTICES.md` に、手で書いた語が入ることを書く

正解表 (`eval/cases`) には行を足さない。正解表は確定した文字だけを見る形で、候補の一覧を書けないため。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `debaggu` Space → 1 番目は デバッグ のまま、↓ で後ろに `debug` がある
- [ ] TextEdit: `ekusupo-to` Space → 後ろの候補に `export` がある
- [ ] Safari のフォーム: `depuroi` Space → 後ろの候補の `deploy` を選んで Enter → `deploy` が入る。もう一度 `depuroi` Space → 1 番目は カタカナのまま

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 1 番目の候補や、今ある英訳が変わる。外の表を写さないと語がそろわない。

## 記録 (ループが書く)
