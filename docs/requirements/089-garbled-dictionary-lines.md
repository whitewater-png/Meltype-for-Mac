---
title: 辞書の検査で、文字化け (?? と置換文字 U+FFFD) を含む行をエラーにする
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-13.md 候補 3)
source: docs/voice/2026-12-13.md 候補 3 (本家 #3126 から)
scope: dictionary
---

# 089 辞書の検査で、文字化け (?? と置換文字 U+FFFD) を含む行をエラーにする

## 背景 (誰が、何に困っているか)
- 本家の辞書 (`dictionaries/words/domain-names.txt`) で、固有名詞の行 31 件の漢字の欄が `??` になっていたという報告がある (本家 #3126。環境依存の字が文字化けしたと見られる。推測)。
- この fork でも、本家の辞書の取り込み (要件 085 など) や外の一覧からの取り込みで、化けた行が入りうる。今の `tools/check-dictionaries.mjs` には `??`・置換文字 (U+FFFD) を見る決まりが無く、化けた行が入っても気づけない。
- 今の挙動: `dictionaries/` の中に `??` を含む行・U+FFFD を含む行は 0 件 (2026-12-14 に数えた)。化けた行を足しても検査は通る (形式が合っていれば)。

## 今の動き (既に分かっていること)
- 関係する場所: `tools/check-dictionaries.mjs` (`dictionaries/*.txt` の形式。`terms-*.txt` は飛ばす)、`tools/check-terms.mjs` (`terms-*.txt` の形式)、`.github/workflows/ci.yml` の「辞書の検査」、`docs/DICTIONARY.md` の §6。
- `check-dictionaries.mjs` は辞書の場所が `dictionaries/` に固定で、検査自身のテストが無い (`check-terms.mjs` には `--self-test` がある)。
- `fs.readFileSync(…, 'utf8')` は壊れた UTF-8 のバイトを U+FFFD に置き換えて読むので、U+FFFD を見れば壊れたバイトも見つけられる。
- `〓` (げた記号) は意味があって使う字で、`meanings.txt`・`terms-it.txt` に 1 件ずつある。対象にしない。
- 本家の扱い: 本家に同じ検査があるかは分からない (クラウドからは本家に届かない)。本家のコードは写さない。

## minimum の要件 (これだけは満たす)
1. `node tools/check-dictionaries.mjs` が、`dictionaries/` 直下の各 `.txt` (`terms-*.txt` を含む) の行のうち、コメント (`#` 以降。`terms-*.txt`・`emoji*.txt` は語に `#` が入る (`C#`・顔文字) ので、読み込む側と同じく行頭の `#` だけ) を除いた部分に U+FFFD か `??` があれば、その行をエラー (終了コード 1) にする。`terms-*.txt` はこの文字化けの検査だけで、形式の検査は今までどおり `check-terms.mjs`。
2. 絵文字の辞書 (`emoji*.txt`) は顔文字に `??` が入りうるので、`??` は見ず U+FFFD だけを見る。
3. 検査自身のテスト (`--self-test`) を足し、一時の辞書で次を確かめる: `??` の行・U+FFFD の行・壊れた UTF-8 の行がエラーになる、コメントの中の `??`・`〓`・1 文字の `?` はエラーにならない、正常な辞書はエラー 0 (コマンドの終了コードは、エラーが 1 件でもあれば 1)。自己テストは失敗があれば終了コード 1。CI の「辞書の検査」で流す。
4. 辞書の中身は変えない。今の `dictionaries/` で `node tools/check-dictionaries.mjs` が通る。

## 非目標 (今回はやらない)
- `dictionaries/sets/` の下の辞書の検査 (今の検査ツールはどちらも見ていない)。
- 読みの欄・語の欄の字の種類の検査を増やすこと (形式の決まりは変えない)。
- Core (C#) の辞書の読み込みで化けた行を捨てること。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `node tools/check-dictionaries.mjs --self-test` を足し、文字化けの検査を入れる前は文字化けの例が FAIL (赤)、入れた後は全件 PASS
- [ ] 今の辞書: `node tools/check-dictionaries.mjs` がエラー 0 で通る (警告の数は前と同じ)、`node tools/check-terms.mjs` も通る
- [ ] CI: `.github/workflows/ci.yml` の「辞書の検査」で `--self-test` を流す
- [ ] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (Core は変えないので変化なしのはず)
- [ ] 文書: `docs/DICTIONARY.md` に検査の内容と `--self-test` を書く

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] Mac のターミナルで `node tools/check-dictionaries.mjs` と `node tools/check-dictionaries.mjs --self-test` が通る (入力欄の挙動は変わらないので、IME の実機確認は要らない)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 今の辞書に `??`・U+FFFD を含む行が見つかり、辞書の中身を直す判断が要るとき。

## 記録 (ループが書く)
- (PR を作ったあとに書く)
