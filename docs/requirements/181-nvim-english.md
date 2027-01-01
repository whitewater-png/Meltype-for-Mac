---
title: nvim・nvm・nmap の頭の n を ん にしない
status: approved (2026-12-30 リョウさん「はい、すすめて」。はじめは定期タスクによる自動承認。元: docs/voice/2026-12-30.md 候補 1)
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
- `nvimdefileshaooi` → nvimdefileしゃおおい (英単語が助詞で始まるように見える形。`npmdefileshaooi` も同じ)。
- `korewonvimmotukau` → これをんvimもつかう のまま。`re-nvmrc` は re-nvmrc (前は れーんvmrc)。途中だけ大文字の `nVim` は、後ろの data が だた になる。`nvmlsde`・`reactwonvimkemacs` は、んvmlsで・reactをnvimけまcs になる (珍しい綴り)。
- `nvimmade` → んゔぃっまで のまま (`vimmade` → ゔぃっまで と同じ、前からある限界。`nvimkara` などは直る)。
- `nnvim`・`nnmap` (n を 2 回) は、ん を打つ形なので んvim・んmap のまま。
- 〜ん の途中で空白か確定をはさむ形 (`niho nmap`)。空白の後ろなので英字になる。
- 長音の ーん にファイル名が続く形 (`to-nvim.lua`・`e-nmap.lua`) は、ファイル名として英字になる (前は とーんvim.lua)。
- n + 子音で始まるほかの語。1 語ずつの判断が要る。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/nvim-181.tsv`。「直した」の行は実装前 (main a2c6c941) にすべて外れ、実装後は全行が当たる (`sa-ba-nvm` の期待は、要件 183 の後の さーばーnvm に直した)
- [x] テスト: `src/Meltype.Core.Tests/Nvim181Tests.cs`。直した形・確定した後に書き換わらない形・守る形
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過、境界例 (`tools/boundary-sweep.sh` の light) の日本語の損失 0
- [x] `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` のエラー 0
- [x] 実装者とは別の査読員の指摘が無い

## Mac 実機チェックリスト (人が確かめる。くわしい結果は「記録」。ターミナルと Safari は未確認)
- [ ] TextEdit: `nvimwotsukau` Enter → nvimを使う (かなでもよい)。PR #211 の途中の版 (638520a4) では期待どおり (2026-12-30)。main に入った後の版では、この打鍵は未確認
- [x] TextEdit: `nihonmap` Enter → 日本map (`日本` の部分はかなでもよい。にほnmap にならない)。にほんmap (2026-12-31、AI の画面操作)
- [ ] ターミナル (zsh、日本語入力のまま): `nvm use` Enter → `nvm use`
- [ ] Safari のフォーム: `nmap` Enter → `nmap`

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 正しく打った日本語が英字に変わる。

## 記録 (ループが書く)
- 2026-12-30 定期タスク (クラウド)。`english.txt` に 3 語を足し、`CompositionDetector` に、〜ん + map・vm・vim を守る条件を足した。
- 測った数字 (main a2c6c941 と比較): Core 2178/2178、正解表 2516 → 2533 / 2621 (broken 0 / fixed 17。`nvim-181.tsv` は 32 → 49 / 49)、境界例 light 35,912 入力で日本語の損失 0・英語の損失 0・変化 5 (どれも `nmap` の直り)。境界例 full・品質テストの内訳・Mac のビルドは測っていない。
- 査読 1 周目 (別のエージェント、約 3.4 万入力を base と比較): 止める 1。長音の後ろの ん (`re-nmap` れーんmap・`co-nmap`・`e-nvim`) が、接頭辞 + `-` + 英単語とみなされて英字になっていた。正解表とテストに足して赤を確かめてから直した。文書の指摘も直した。
- 査読 2 周目 (同じ査読員): 止める 0・直す 0。任意 1 (上のファイル名の形) は、ファイル名を打つほうが多いとみて直さず、非目標に書いた。
- 2026-12-30 (Mac): 要件 183・184 の入った main を取り込んだ。文全体の区切り (183) の重みの一覧 (`lattice.bin`) に `nvim`・`nmap` が無いので、`korewonvimdehiraku` が これをんvimでひらく に戻った。はじめは、この形だけ語ごとの判定のままにした。
- 査読 3 周目 (別のエージェント、約 5.5 万入力): 止める 1。その直し方だと、同じ文のほかの英単語が崩れた (`nvimdeuriagenodatawomiru` → nvimでうりあげのだたをみる)。直し方を替え、語ごとの判定が `nvim`・`nmap` とした所の重みを、一覧にある同じ長さの `nvme` の綴りで読むようにした (`CompositionText.WithListedNames`)。一覧に足す案は、にほん|map が にほ|nmap になるので採らない。`tools/make-lattice.py` にも、この 2 語を入れない行を足した。英単語 + を + nvim (`podwonvimdehiraku`)、`nvmrc` の後ろの空白も直した。
- 査読 4 周目 (同じ査読員): 止める 0、直す 1 (今の版の数字が無い。下に書いた)、任意 4 (生成の道具・残る形・説明に反映)。
- 正解表の 343 文の前・中・後ろに `nvim` をつないだ文の正解 (ん の境目の違いは数えない): main 298・321・327 → 316・323・330 で、`npm` につないだ同じ文と同じ数。〜ん + map・vm・vim の 4,176 入力は変化 0。
- 測った数字 (main 495e40a8 と比較、Mac): Core 2210 / 2210、正解表 2702 → 2718 / 2799 (broken 0 / fixed 16。`nvim-181.tsv` は 61 / 61)、境界例 light 35,912 入力で損失 0・変化 1 (`nmap`)。
- 実機 (2026-12-30、テキストエディット、AI の画面操作。main 6e95fbbb + この PR の前の版 638520a4 + PR #194 の版): `nvimwotsukau` → nvimを使う、`nihonmap` → にほんmap、`nmap` → nmap。`nvm use` は、テキストエディットをコード系アプリの扱いにして nvm use。**ターミナルと Safari そのもの、a1ca219c を取り込んだ後の版は未確認。**
- 実機 (2026-12-31、macOS 27.2、テキストエディット、AI の画面操作、データの写し。版は PR #219 の 703e8ba9 (main 97d27024 に、自前のパネルの見た目 (要件 190) を足した版。判定のコードは同じ)): `nihonmap` → にほんmap、`korewonvimdehiraku` → これをnvimで開く、`nvimdeuriagenodatawomiru` → nvimで売り上げのdataをみる。英単語まじりの文 (要件 183) の `podwosakujosuru` → podを削除する。どれも期待どおり。**ターミナルと Safari は未確認。**
