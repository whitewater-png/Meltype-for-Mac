---
title: nvim・nvm・nmap の頭の n を ん にしない
status: approved   # approved (定期タスクによる自動承認。元: docs/voice/2026-12-30.md 候補 1)
source: docs/voice/2026-12-30.md 候補 1 (voice/2026-12-30 ブランチ。本家 #3720)
scope: core
---

# 181 nvim・nvm・nmap の頭の n を ん にしない

## 背景 (誰が、何に困っているか)
- 本家の報告 #3720: `nvim` が `んvim` になる。
- 今の挙動 (Core の `--repro`、main a2c6c941。実機は未確認):

| 打鍵 + Enter | 今 | 直した後 |
|---|---|---|
| `nvim` | んvim | nvim |
| `nvimwotsukau` | んゔぃまおつかう | nvimをつかう |
| `nvimdehiraku` | んゔぃまでひらく | nvimでひらく |
| `nvm use` | んvmうせ | nvm use |
| `nvm install 20` | んvminstall 20 | nvm install 20 |
| `nmap` | んmap | nmap |
| `nmapde` | んまおで | nmapで |

## 今の動き
- `npm`・`npx`・`nginx` が崩れないのは、`dictionaries/english.txt` にあるから。`nvim`・`nvm`・`nmap` は無い。
- 3 語とも、n を除いた残り (`vim`・`vm`・`map`) も英字として打つ語。そのため辞書に足すだけだと、ん を n 1 つで打って続ける `nihonmap` (にほんmap) が にほnmap に崩れる (試して確かめた。`npm` は、残りの `pm` で同じことが前から起きている: `nihonpm` → にほnpm)。
- 要件 042 で `nvm`・`nmap` は「別の要件」とした。本家の扱いは未確認。コードは写さない。

## minimum の要件 (これだけは満たす)
1. `nvim`・`nvm`・`nmap` は、入力の先頭・空白や記号の後ろ・英語の後ろで、n も含めて英字のまま。後ろに助詞・日本語・引数・数字が続いても同じ。
2. 日本語のすぐ後ろ (空白なし) では、`nihonmap` → にほんmap のように今までどおり。長音の後ろ (`re-nmap` → れーんmap) も同じ。ただし を の後ろ (`korewonvimdehiraku`) は、をん と続く日本語が無いので英字にする。
3. 語の頭の ん を打つ形 (`nmai` んまい・`nda` んだ・`nnde` んで) は今までどおり。

## 非目標 (今回はやらない)
- は・で・の など、を 以外の助詞のすぐ後ろ (`kyouhanvim` → きょうはんvim のまま)。`kouhanmap` (後半map)・`kakuninvm` (確認vm) と見分けられない。空白を入れれば英字になる。
- `nihonpm` → にほnpm (前からある限界)。
- `nvimmade` → んゔぃっまで のまま (`vimmade` → ゔぃっまで と同じ、前からある限界。`nvimkara` などは直る)。
- `nnvim`・`nnmap` (n を 2 回) は、ん を打つ形なので んvim・んmap のまま。
- 〜ん の途中で空白か確定をはさむ形 (`niho nmap`)。空白の後ろなので英字になる。
- 長音の ーん にファイル名が続く形 (`to-nvim.lua`・`e-nmap.lua`) は、ファイル名として英字になる (前は とーんvim.lua)。
- n + 子音で始まるほかの語。1 語ずつの判断が要る。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/nvim-181.tsv`。「直した」の行は実装前にすべて外れ、実装後は全行が当たる
- [x] テスト: `src/Meltype.Core.Tests/Nvim181Tests.cs`。直した形・確定した後に書き換わらない形・守る形
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、境界例 (`tools/boundary-sweep.sh` の light) の日本語の損失 0
- [x] `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` のエラー 0
- [x] 実装者とは別の査読員の指摘が無い

## Mac 実機チェックリスト (人が確かめる。すべて未確認)
- [ ] TextEdit: `nvimwotsukau` Enter → nvimを使う (かなでもよい)
- [ ] TextEdit: `nihonmap` Enter → 日本map (`日本` の部分はかなでもよい。にほnmap にならない)
- [ ] ターミナル (zsh、日本語入力のまま): `nvm use` Enter → `nvm use`
- [ ] Safari のフォーム: `nmap` Enter → `nmap`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 正しく打った日本語が英字に変わる。

## 記録 (ループが書く)
- 2026-12-30 定期タスク (クラウド)。`english.txt` に 3 語を足し、`CompositionDetector` に、〜ん + map・vm・vim を守る条件を足した。
- 測った数字 (main a2c6c941 と比較): Core 2178/2178、正解表 2516 → 2533 / 2621 (broken 0 / fixed 17。`nvim-181.tsv` は 32 → 49 / 49)、境界例 light 35,912 入力で日本語の損失 0・英語の損失 0・変化 5 (どれも `nmap` の直り)。境界例 full・品質テストの内訳・Mac のビルドは測っていない。
- 査読 1 周目 (別のエージェント、約 3.4 万入力を base と比較): 止める 1。長音の後ろの ん (`re-nmap` れーんmap・`co-nmap`・`e-nvim`) が、接頭辞 + `-` + 英単語とみなされて英字になっていた。正解表とテストに足して赤を確かめてから直した。文書の指摘も直した。
- 査読 2 周目 (同じ査読員): 止める 0・直す 0。任意 1 (上のファイル名の形) は、ファイル名を打つほうが多いとみて直さず、非目標に書いた。
- 2026-12-30 (Mac): 要件 183・184 の入った main a1ca219c を取り込んだ。文全体の区切り (183) が `korewonvimdehiraku` を これをんvimでひらく に戻し、`sorewonmapdesiraberu` も同じ形で崩れたので、n をどちらに付けるかは語ごとの判定に任せるようにした (`CompositionText.Sentence.cs` の `KeepsWords`)。`gamenwonvimnisuru` は がめんwonvimにする → がめんをnvimにする になった。正解表に 2 行足した (51 行)。
- 測った数字 (main a1ca219c と比較、Mac): Core 2199 / 2199、正解表 2680 → 2689 / 2771 (broken 0 / fixed 9)、境界例 light 35,912 入力で日本語の損失 0・英語の損失 0・変化 1 (`nmap`)。
- 実機 (2026-12-30、テキストエディット、AI の画面操作。main 6e95fbbb + この PR の前の版 638520a4 + PR #194 の版): `nvimwotsukau` → nvimを使う、`nihonmap` → にほんmap、`nmap` → nmap。`nvm use` は、テキストエディットをコード系アプリの扱いにして nvm use。**ターミナルと Safari そのもの、a1ca219c を取り込んだ後の版は未確認。**
