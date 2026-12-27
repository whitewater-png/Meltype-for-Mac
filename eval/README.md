# 評価基盤 (eval/)

同じ「正解表」で、本家 Meltype の Core と Mac 版の Core の判定結果を並べ、回帰 (前回や本家で当たっていたのに今は外れる例) をゼロにするための表と手順です。使い方の全体は [docs/DEVELOPMENT.md](../docs/DEVELOPMENT.md) の「評価基盤 (eval/)」にあります。

## 正解表の形式 (`eval/cases/*.tsv`)

1 行が 1 件で、Tab 区切りの 4 列 (任意で 5 列目に前の文字) です。UTF-8、改行は LF。`#` で始まる行と空行は読みません (カテゴリの区切りやメモに使います)。

```
打鍵<Tab>期待<Tab>比べ方<Tab>出典<Tab>前の文字 (任意)
```

| 列 | 意味 |
|---|---|
| 打鍵 | 本家の `--expect` と同じです。ローマ字と記号を打ち、Enter で確定した結果を見ます。 |
| 期待 | 確定後の文字列です。 |
| 比べ方 | `full` / `ascii` / `nojp` のどれか (下の表)。 |
| 出典 | 自由文です (例: `本家 QualityTests 2026-10-13 a4b6f1a`、`実機 TextEdit 2026-10-12`、`本家 #316`)。 |
| 前の文字 (5 列目、任意) | キャレットの前にある文字です。この文字を入れてから打ちます (本家の品質テストの `Before` と同じ)。前が `I like ` なら `sushi` は英字のまま、前が `今日は` なら `すし` になります。**行末の空白に意味があり、Trim しません。** 空白が編集やツールで消えないよう、`"I like "` のように二重引用符で囲んで書きます (囲みの引用符は読み込みで外します。囲まなくても読めますが、その場合も Trim しません)。無い行は、前に何も無い状態で打ちます。前の文字そのものが二重引用符で始まり二重引用符で終わる形 (例: `"hi"` という前の文字) は、囲みとして外されるので今の形式では書けません (要るときに規則を足します)。 |

### 比べ方 3 種

| 比べ方 | 合格の条件 | 使いどころ |
|---|---|---|
| `full` | 完全一致です (英字の大小も区別します。本家の `Expect` と同じ)。ただし、期待にカタカナがあるときだけ、カタカナをひらがなに直して比べ (`ホスティング` と `ほすてぃんぐ` が一致)、英字の大小も無視します (`OEM のホスティング` と `oem のほすてぃんぐ` が一致)。 | かなと英字の分かれ方まで確かめたいとき。期待が打鍵そのものの行 (コマンド・英語の名前) も `full` にします (1 文字も崩れないことを見られます) |
| `ascii` | 印字可能 ASCII の連続 (英字・数字・記号。`[!-~]+`) を語とし、小文字にして並びを比べます。`今日は google で検索` と `きょうは google で けんさく` は一致し、`google` が `ごおgle` になれば不一致です。`gemma4-27b` が `gemma4ー27b` になる崩れも見つけます。 | 実機の漢字変換の結果を期待にそのまま書きたいとき。テストには変換エンジンが無く漢字にならないので、日本語と英語の分かれ方だけを測ります。期待に語が 1 つも無い行は、何でも合格になるので、読み込みの時点でエラーにします。 |
| `nojp` | 実際の出力に日本語 (ひらがな・カタカナ・漢字・全角記号・半角カナ。U+3000〜30FF・U+3400〜9FFF・U+FF00〜FFEF) が 1 文字も無ければ合格です。 | 「英文が日本語に崩れないことだけ見たい」行用です。期待が打鍵そのものなら、`nojp` は `ー` 以外の崩れ (綴りの違いなど) を見逃すので `full` を使います。 |

`#` で始まらない空でない行に 4 列 (Tab 3 つ) か 5 列の行が 1 つも無い古い表 (Pull Request のチェックが使う) は、変更前の `--expect` と同じ挙動です: `#` の行も読み、2 列でない行 (見出し・3 列の行) は黙って捨てる (変更前と同じ)、期待に漢字があれば英字の語 (`[A-Za-z][A-Za-z'’-]*`) の並び、無ければ完全一致 (カタカナの正規化・大小無視なし) で比べます。4 列か 5 列の行が 1 つでもある表だけ、上の読み方 (`#` の行と空行を無視し、列の数 (4 か 5 以外)・比べ方の誤りを例外にする) です。`--expect-all` は常に 4 列の表として読みます。かなで打つ行 (候補を見る行) は比べ方を空にします。

### 表ごとの指定 (アプリの種類)

表の中に `# app: code` という行 (コメント行の形) が 1 つでもあれば、その表の行をコード系アプリ (ターミナル・エディターなど) として打ちます。無い表は今までどおり一般アプリとして打ちます。`cd`・`ls` などのコマンド名 (K79) や `python3`・`pip3` はコード系アプリでだけ効くので、ターミナルで打つ行の表 (`mac-terminal.tsv`) に使います。`#` の行なので、この指定を知らない古い木では読み飛ばされ、今までどおりに動きます (表の中でアプリの種類は切り替えられません。種類の違う行は別の表にします)。

指定は小文字だけで書き、同じ行に注を書きません。書き損じると (`# App: Code`・`# app: code # 注`・`# app : code` など)、黙って一般アプリとして打ちます (`mac-terminal.tsv` なら、K79 の守りの 5 行 (`cd ..` など) が外れるので気づけます)。

## ファイルの役割

| ファイル | 中身 |
|---|---|
| `cases/upstream-quality.tsv` | 本家 `src/Meltype.Core.Tests/QualityTests.cs` の `Typing` 配列 (コミット `a4b6f1a`、GPL-3.0) の写しです。216 件のうち、「直前の文字 (`Before`)」を持つ 13 件は、5 列目に前の文字を書いた行にして判定します (残り 203 件は 4 列の行)。すべて `full` で比べます。`full` は本家の `Expect` と同じ比べ方です (期待にカタカナがあるときだけ、カタカナ→ひらがなと英字の大小がゆるくなります)。 |
| `cases/mac-device.tsv` | Mac 実機で確かめた「打った → 結果」(`docs/IMPROVEMENT_PLAN.md` と `docs/HANDOFF-upstream-pr-next-session.md` の記録) と、計画書に期待だけが書いてある例です。出典に節の名前を書いています。打鍵が文書に書かれておらず期待から復元した行は、出典に「打鍵は復元」と書いています。 |
| `cases/mac-protected-spans.tsv` | パス・オプション・変数の保護区間 (`./src/main.ts`・`--no-install`・`$HOME` が崩れないこと、拡張子の後ろの助詞が日本語になること)。`docs/IMPROVEMENT_PLAN.md` の「追加項目 1-4a」。 |
| `cases/mac-terminal.tsv` | ターミナル・AI ツール名の形 (`Claude Code de kaku`・`git push origin main`・`ollama run gemma`・`gpt-oss wo tsukau` など) です。期待は今の Mac 版 Core の **望ましい** 出力で、今は外れると分かっているもの (`ollama run` が `るん`、`gemma4-27b` が `gemma4ー27b`、`gpt-oss` が `gpt-おっs`) も入れてあります。このうち `ollama run`→`るん` と `gemma4ー27b` は「実機で既知の外れ」で、Mac 版 Core のテスト用キーボードでは再現しません (`ollama run` は本家の Core でも再現せず、`gemma4ー27b` は本家の Core では再現します)。 |
| `cases/upstream-guards.tsv` | 本家に報告された誤判定のうち、Mac 版の Core では起きないものを守る行です (要件 019 から)。期待は今の Mac 版 Core の出力で、全部当たるのが正常です。後の変更で本家と同じ崩れ方をしたら、回帰ゲートで気付けます。本家での崩れ方は出典の欄に書いています。 |

実機の結果と、Core のテスト用キーボードの結果は別物です。この評価基盤は変換エンジン (azooKey) も Mac の入力欄も使わないので、「実機で確かめた」ことの代わりにはなりません。

## 実機の結果を足すとき

1. 実機 (TextEdit など) で打ち、結果を見ます。メンテナーが貼った `打った>結果` の形は、そのまま 1 行にできます。
   - `打った` を 1 列目、`結果` を 2 列目に、Tab で区切ります。
   - 結果に漢字が入っているときは 3 列目を `ascii` にします (漢字は測れず、印字可能 ASCII の連続 (空白で区切った並び) を比べます)。かな・英字だけなら `full` です。英語がそのまま残ることだけを見たいときは `nojp` です。
   - 4 列目に、いつ・どのアプリで確かめたか、計画書の節の名前を書きます (例: `実機 TextEdit 2026-10-13 Q11`)。
2. 手元で流して、いまの Core でどうなるかを見ます。

   ```bash
   cd src/Meltype.Core.Tests
   dotnet run -c Release -- --expect-all ../../eval/cases /tmp/eval.json
   ```

   外れたものは、直す前の記録として残しておく価値があります (今は外れると分かっている例は、そのまま入れて構いません)。
3. 注意:
   - **私的な文は入れません。** 名前・住所・メールアドレス・パスワード・社内の固有名詞・私信の一文など、公開されて困るものは入れず、似た形の例に書き換えます。
   - このリポジトリを push すれば、この表は公開されます。push しない作業でも、`git add` した時点で履歴に残るので、迷うものは入れないでください。
   - 打鍵を復元した行・実機で確かめていない行は、その旨を出典に書きます。

## 回帰ゲート

`tools/eval-compare.sh <base-tree> <new-tree> <cases-dir> <out-dir>` が、2 つの作業ツリーで同じ表を回します。`broken` (base で当たり、new で外れた) が 1 件でもあれば終了コード 1、dotnet や入力の失敗は 2、問題なしは 0 です。本家のゲートは broken + addedFailing ですが、こちらは broken のみです (同じフォルダーの表なら added は 0)。突き合わせの鍵は (ファイル, 打鍵, 前の文字, 何回目か) で、同じ打鍵で前の文字だけが違う行は別の行です。5 列目を読めない木 (前の文字に対応する前の Mac 版) には、5 列の行を除いた写しの表を渡すので、5 列の行は added になります。本家の木 (`tools/eval_legacy_base.py`) も 5 列の行は回さず飛ばします (標準エラーに件数を出す)。手順は [docs/DEVELOPMENT.md](../docs/DEVELOPMENT.md) を見てください。

## かな→漢字の正解表 (`eval/kanji/kanji-cases.tsv`)

Zenzai (ニューラル変換) の計測用の、かな → 漢字の正解表です (212 文。列: category / reading / expected / left_context / note / accepted。accepted は `|` 区切りの別の正解)。上の `cases/` (日英判定用) とは別物で、日英判定の `--expect-all` には読ませません。
計測は `exp/zenzai-1-1` ブランチの `ZenzaiEval` (結果は [docs/ZENZAI_EXPERIMENT_2026-10.md](../docs/ZENZAI_EXPERIMENT_2026-10.md))。製品の変換の経路での配線の確認は `MeltypeIME --zenzai-self-test --weights <gguf> --cases eval/kanji/kanji-cases.tsv` (`mac/README.md`)。

## 比較ベンチの正解表 (`eval/kanji/bench-*.tsv`、要件 034)

外部の比較ベンチ (xlsx) の 180 文を、出典 (本家 `meltype/Meltype` と `Serugu/Meltype-Zenzai-Vulkan`。どちらも GPL-3.0) の原文と照合して入れた表です。`MeltypeIME --convert-eval` が読む 4 列 (id / 読み / 正解 (`|` 区切りで複数許容) / 左文脈) で、表の頭に出典・コミット・変えたことを書いてあります。

- `bench-mixed.tsv`: 日英混在の 60 文を英単語の所で切った、日本語の部分 73 行 (左文脈 = その前の期待)。英単語は測らない。
- `bench-homophones.tsv`: かな漢字 120 文。**Zenzai の評価用で、同音異義語に偏っている。この表に合わせて辞書を足すと過学習になる**ので、`kanji-cases.tsv`・AJIMEE-Bench など表の外の文でも確かめる。
- `bench-baseline.json`: main 9ded846 の第一候補の記録 (OFF/ON、M4 Max)。
- 測り方: `python3 tools/kanji-bench.py --binary mac/.build/release/MeltypeIME [--weights <gguf>] [--baseline eval/kanji/bench-baseline.json] [--save <記録.json>] [--fail-on-regression]`。OFF (必ず) と ON (`--weights` のとき) を流し、表ごとの件数 (行・文、厳密一致・許容あり) と、前回の記録との差 (当たり → 外れの行) を出します。自己テストは `python3 tools/test_kanji_bench.py`。基準値・許容を足した行と理由は [docs/requirements/034-kanji-bench-cases.md](../docs/requirements/034-kanji-bench-cases.md)。

## 固有名詞の正解表 (`eval/kanji/proper-nouns.tsv`、要件 060)

固有名詞・まれな語を、ユーザー辞書と学習で当てられるかを測るための表です (39 行)。文は要件 060 のために作りました。AJIMEE・ほかのプロジェクトの文、打った文字・利用者の辞書は使っていません。人名は歴史上の人物と架空の名前だけです。
- 列は 7 つです: id / 読み / 正解 (`|` 区切りで複数許容) / 左文脈 / 右文脈 (この表では空) / 登録する語 (`読み=語`、`;` 区切りで複数) / 分野。1〜5 列目は `MeltypeIME --convert-eval` と同じ形なので、そのまま流せます (右文脈は空なので渡りません)。6・7 列目は、製品の経路を通る計測 (`--product-eval`) だけが読みます。
- 分野は人名・地名・団体名・製品名・動画編集とデザインの用語です。目当ての語のほかは、表記ゆれが起きにくい平易な文にしてあります。読みはひらがなと長音だけです。
- AJIMEE-Bench との重なりは、Mac で検査します。正解の表記どうしで、漢字かカタカナを含む 6 文字以上の同じ並びが無いことを確かめます。手順と結果は、計測の結果の文書 (`docs/PROPER_NOUNS_2026-11-29.md`、計測のあとに書く) に書きます。
- 製品名と略語は、登録する語の表記 (英字は半角) だけを正解にしています。
- 表は測る前に書き終えたもので、測った結果を見て書き換えません。

## 単位や英単語の後ろの助詞の正解表 (`eval/kanji/after-typed-word-144.tsv`、要件 144)

単位・英単語・登録した語のすぐ後ろの助詞 (5kgだけ・iPhoneしか・食事だけ) と、同じ読みで崩したくない普通の語 (MT歯科・500ml飲みたい) の表です (1,885 行)。打鍵と正解は要件 144 のために作りました。打った文字・利用者の辞書は使っていません。
- 列は 6 つです: 組 / 打鍵 / 正解 (`|` 区切りで複数許容) / 前の答え (要件 144 の前) / 今の答え / 条件 (登録した語・専門用語集)。前の答えと今の答えは、正解と同じなら空です。
- 答えは、製品の本体と azooKey を入力欄なしで動かし、打鍵の後に Space・Enter で確定した文字です (実機の記録ではありません)。Core のテストの偽の変換エンジンでは測れないので、`--expect-all` には読ませません。
- `TypedWordFollower` の決まりを変えたら、助詞の組と「守り」の組を必ず両方打ちます。片方だけ見ると、もう片方が崩れます。

## 数字の後ろの 円・人・個 の正解表 (`eval/kanji/counter-after-number-149.tsv`、要件 149)

記号つきの数字 (1,980・3.5・2-3) と確定した数字のすぐ後ろの数えることば (1,980円・3.5人) と、崩したくない普通の語 (12/25解散・2.1表の作成) の表です (3,820 行)。打鍵と正解は要件 149 のために作りました。打った文字・利用者の辞書は使っていません。
- 列は 5 つです: 組 / 打鍵 (`⏎` は Enter での確定) / 正解 (`|` 区切りで複数許容) / 前の答え (要件 149 の前) / 今の答え。前の答えと今の答えは、正解と同じなら空です。
- 答えの取り方と、`--expect-all` に読ませないことは、上の要件 144 の表と同じです。
- `CounterAfterNumber` の決まりを変えたら、数えることばの組と「守り」の組を必ず両方打ちます。「守り: 見出しの番号」の 20 行と「守り: 確定した数字」の 2 行は、受け入れた損です。

## 右文脈つきの正解表 (`eval/kanji/right-context-items.json`、要件 049)

Zenzai にカーソルの後ろの文字 (右文脈) を渡すと精度が上がるかを測るための表です。新しい文は書かず、`kanji-cases.tsv` と `bench-homophones.tsv` の文を `tools/make-right-context-items.py` が決まった手順で「左・真ん中・右」に分けて作ります (真ん中 = 漢字を含む最初の文節で、後ろにまだ文節があるもの)。読みとの対応が 1 通りに決まらない文などは飛ばします。
- 形は AJIMEE-Bench と同じ JSON (`index`・`input`・`expected_output`・`context_text`) に、`right_context`・`source` (出どころ: kanji-cases の人の 70 文 / LLM が作った文 / bench-homophones)・`original` (元の文) を足したもの。`bench-homophones.tsv` 由来の行は GPL-3.0 の派生物 (出典は `bench-homophones.tsv` の頭の注記)。
- 測り方 (Mac): `python3 tools/ajimee-eval.py --binary mac/.build/release/MeltypeIME --items eval/kanji/right-context-items.json --weights <gguf> --ignore-right-context --out <なし>` と、`--ignore-right-context` を外した `--out <あり>` を流し、`--compare <なし>/rows.tsv <あり>/rows.tsv --labels なし,あり` で McNemar (出どころごとにも出る)。右文脈は Zenzai ON のときだけ効きます。製品の変換も、要件 051 から同じ口 (`clauses(for:context:rightContext:)`) で右文脈を渡します (広い文脈が ON のとき)。
- 表は元の表から作り直せます。元の表を変えたら `python3 tools/make-right-context-items.py` で作り直す (自己テスト `python3 tools/test_right_context_items.py` が古い表を見つけます)。

## 前の文字つきの正解表 (`eval/context/`)

実験 2-2 (キャレット前 20 文字の英日比率を判定に使うか) の表です (列: 前の文字 / 打鍵 / 期待 / 種類 / メモ)。`context-cases.tsv` (68 件) は作者が、`review-cases.tsv` (56 件) は査読者が書いた作例で、期待は人の判断です (実機の記録ではありません。件数の配分も実際の利用の頻度ではありません)。上の `cases/` とは別物で、日英判定の `--expect-all` には読ませません。
読むのは実験ブランチ `exp/p2-2-2-on-main` (手元のみで公開していない) の `--ctx-experiment` だけで、main には無いので、このリポジトリだけでは測り直せません。結果は [docs/EXPERIMENT_2-2_RESULT.md](../docs/EXPERIMENT_2-2_RESULT.md) (no-go)。

## 言語モデルの採点の結果 (`eval/lm-judge/`)

実験 2-1 (Zenzai の言語モデルで迷ったときの最終判定) のデータです。`extra/extra-cases.tsv` は補足の 14 件 (`cases/` と同じ 4 列。作者が作った架空の例で、実機で確かめた値ではありません) で、`cases/` には入れていないので `--expect-all ../../eval/cases` には入りません (`--expect-all ../../eval/lm-judge/extra` と直接指せば読めます)。`results/` の jsonl・json は、`cases/` の表と補足の打鍵についての、今のルールの出力と言語モデルの採点の結果です (`main-54a2002/` は main 54a2002 で増えた 46 件の分)。
採点器 `tools/lm-judge/` は実験ブランチ `exp/p2-2-1` (手元のみで公開していない) にあり、main には無いので、このリポジトリだけでは採点し直せません。結果は [docs/EXPERIMENT_2-1_RESULT.md](../docs/EXPERIMENT_2-1_RESULT.md) (no-go)。

## Foundation Models の測定データ (`eval/p2-4/`)

実験 2-4 (Apple の Foundation Models で英語部分の整形・訳ができるか) の単体ツール `fmprobe` の出力 3 回分です (`run1`〜`run3` の `.json` と `.txt`。`run3.lsof.txt` はネットワーク接続を見た回数だけ)。入力 30 文は作者が書いた作例 (個人情報なし) で、正解表ではないので `--expect-all` には読ませません。
`fmprobe` は実験ブランチ `exp/p2-2-4` (手元のみで公開していない) にあり、main には無いので、このリポジトリだけでは測り直せません。結果は [docs/EXPERIMENT_2-4_RESULT.md](../docs/EXPERIMENT_2-4_RESULT.md)。
