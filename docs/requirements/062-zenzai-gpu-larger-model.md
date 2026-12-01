---
title: GPU (Metal) で Zenzai を動かし、大きめの zenz が使えるかを測る (計測だけ)
status: approved   # draft | approved | done。approved にするのは人
source: リョウさんの依頼 (2026-12-01「GPU を使えるようにして、大きめの zenz を使う」も進めてほしい)
scope: swift (実機必須)
---

# 062 GPU (Metal) で Zenzai を動かし、大きめの zenz が使えるかを測る (計測だけ)

## 背景 (誰が、何に困っているか)
- Zenzai ON の AJIMEE は 166/200。外れ 34 件は 同音異義語 18・固有名詞 9・切れ目の誤り・崩れた出力 4・表記ゆれ 3 (`docs/AJIMEE_MISSES_2026-11-29.md`)。
- 汎用 LLM を足す案 (要件 057・059) は全部効果が無かった。残る手の 1 つが「zenz 自体を大きくする」こと。
- 今の Zenzai は CPU だけで動く。大きいモデルは CPU では 1 キーが遅すぎる見込み (推定) なので、先に GPU を使える必要がある。

## 今の動き (既に分かっていること)
- `mac/Package.swift`: azooKey を `d59a28e` に固定し、trait は `ZenzaiCPU` だけ。GPU 版 (`Zenzai`) は llama.cpp b4846 の Metal 初期化 (bf16 カーネルの読み込み) で落ちた (`docs/ZENZAI_EXPERIMENT_2026-10.md`)。
- 遅さの安全弁: 1 キー 0.3 秒超が 3 キー続くと、入力プログラムが起動し直されるまで Zenzai を使わなくなる (`MacSettingsCatalog.cs` の Zenzai の説明)。
- 既定モデル: zenz-v3.2-small Q5_K_M (約 74 MB、95M パラメーター)。
- **azooKey 側の変化 (2026-12-01 にクラウドで azooKey の公開リポジトリを読んで確認)**:
  - 2026-11-29 に macOS・iOS の推論が `ZenzBackend.xcframework` (v4、署名済みの配布版) に統一された (コミット `5e5283e`・`6da8174`)。llama.cpp は今も b4846 のまま。
  - そのビルドに `Native/ZenzBackend/metal-language-version.patch` が当たっている。中身は「macOS 14 未満では bf16 を使わない」「bf16 を使うときは Metal Shading Language を 3.1 以上にする (古い SDK では 3.0 が既定になるため)」。**こちらの落ち方 (bf16 カーネルの読み込みで落ちる) と同じ所を直している可能性が高い (推定。Mac で動かすまで未確認)**。前回落ちたのは Xcode の無い Mac で、原因は推測のまま (`docs/ZENZAI_DESIGN_1-1.md`)。パッチの注記「古い SDK の環境では MSL 3.0 が既定になる」と合う (推測)。
  - GPU か CPU かは trait で決まる (`ZenzaiCPU` だと `n_gpu_layers = 0`)。`d59a28e` の azooKey の Package.swift の注記 (`6da8174` で削除) には「macOS の製品は GPU の経路を使っていて、b4846 で遅くならなかった」とある (「macOS の製品」が azooKey-Desktop を指すのは推測)。
  - ほかに、ユーザー辞書の語が Zenzai の結果に残らない問題の修正 (`25a6346`)、変換ごとの評価の分離 (`28e5960`)、既定の辞書の更新 (`acd5d3a`、v3.1.3-beta.3。Zenzai と関係なく AJIMEE の結果が変わりうる) なども入っている。`d59a28e` から 16 コミット。
- **大きめの zenz (2026-12-01 に Hugging Face のページを読んで確認)**:
  - v3 系 (今の形式) は small (95M) と xsmall (26M) しか無い。medium は無い。
  - 大きいのは zenz-v2.5-medium (310M、GPT-2、CC BY-SA 4.0) だけ。配布は safetensors (619 MB) だけで、GGUF は無い。プロンプトは v2 形式 (azooKey の `.v2` モードで左文脈も渡せる)。v3 の右文脈 (要件 049・051) は使えない。
  - v2.5-medium を試すには、Mac で llama.cpp の変換スクリプトを使って GGUF に変換・量子化する必要がある。新しい llama.cpp で変換すると b4846 で読めない形になるおそれがある (推測) ので、azooKey が使う版 (`azooKey/llama.cpp` の `10131b23`、b4846) の変換スクリプトを使う (変換物も CC BY-SA 4.0。手元の計測だけで配らない)。
- 計測の口: `--convert-eval --weights <gguf>` は、製品に固定したサイズ・SHA-256 と合わないファイルを断る (`ConvertEval.swift` の `makeZenzai`)。v2.5-medium を測るには、作業用フォルダーの中だけで (1) この検査、(2) `ZenzaiModel.Source` の固定値 (読み込み時の再検査に落ちると本物のモデルを取り直しに行くため)、(3) `.v3` 固定のプロンプト形式 (`Converter.swift` の `versionDependentMode`) を `.v2` に切り替える改変が要る (製品には入れない)。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドから届かない)。

## minimum の要件 (これだけは満たす)
1. **製品コードは変えない**。使い捨ての作業用フォルダー (git worktree) で azooKey を新しいコミットに上げ、trait を `Zenzai` (GPU) にしてビルドし、測るだけ。
2. 段階 A: 新しい azooKey で GPU が落ちずに動くか。動くなら zenz-v3.2-small を CPU と GPU で測り比べる (AJIMEE 200 文の正解数、1 キーの p50/p95/最大、メモリ)。
3. 段階 B (段階 A で GPU が動いたときだけ): zenz-v2.5-medium を GGUF (Q5_K_M と Q8_0) に変換し、GPU で同じ項目を測る。v3.2-small との差を McNemar で見る。
4. 結果を `docs/ZENZAI_GPU_2026-12.md` にまとめ、「製品に入れるか」の判断材料 (go / no-go と理由) を書く。
5. go の目安 (リョウさんが決める。下は提案): AJIMEE で v3.2-small より **+8 以上** (McNemar p < 0.05)、1 キー **p95 ≤ 80 ms・最大 < 300 ms** (安全弁に掛からない)、メモリの増え (Zenzai OFF の同じ計測との差) **+700 MB 以下** (重みの mmap 込みの値、`/usr/bin/time -l` の最大 RSS で判定)。

## 非目標 (今回はやらない)
- 製品の `Package.swift`・`Converter.swift`・設定の変更 (go なら別の要件にする)。
- 変換した GGUF の配布・アップロード。
- 汎用 LLM、学習・個人化。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 段階 A: 新しい azooKey + GPU trait でビルドが通り、`MeltypeIME --self-test` と `--zenzai-self-test` が全件 PASS し、`--convert-eval --weights <v3.2-small>` が最後まで落ちずに走る。落ちたら、落ちる場所 (クラッシュレポートの要点) を記録して止める。
- [ ] 段階 A: v3.2-small の CPU / GPU で AJIMEE の正解数と 1 キーの p50/p95/最大、メモリ (2 つ記録する: 重みの mmap 込みの `/usr/bin/time -l` の最大 RSS と、GPU のバッファーを含む `footprint` の phys_footprint_peak を走っている間に採ったもの。CPU は重みを mmap で読むので phys_footprint に出ず、GPU は出る可能性がある (推測) ため、片方だけでは比べられない) を表にする (ほかの重い処理を止めて、3 回)。
- [ ] 段階 A: 新しい azooKey (CPU) で、今の main の azooKey (`d59a28e`) と AJIMEE の正解数が同じか、違う行を列挙する (更新そのものの回帰を見る)。要件 061 の負荷テスト (`tools/zenzai-suspend-crash.sh`、落ちないこと) も 1 回流す。
- [ ] 段階 B: v2.5-medium (GPU) の AJIMEE 正解数・p95・メモリを同じ表に足す。
- [ ] `docs/ZENZAI_GPU_2026-12.md` に、各モデルの値と go の目安 (minimum 5) との照合 (満たす / 満たさない) を表で書く。
- [ ] 文書: `docs/ZENZAI_GPU_2026-12.md` と、この要件の記録欄。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- 計測だけなので、入力欄での確認は無し。go になったら製品化の要件で作る。

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 新しい azooKey の GPU 版も Metal 初期化で落ちる → 段階 B はやらず、落ち方を記録して終える。
- 新しい azooKey で、Meltype の変換の呼び出し方 (API) が大きく変わり、計測用の改変が `Converter.swift` の広い範囲に及ぶ → 規模を報告して止める。
- 計測中に動いている IME が落ちた・重くなった → すぐ止めて報告する (過去に負荷テストで IME が落ちた)。
- v2.5-medium の変換が通らない、または変換物が b4846 で読み込めない → 段階 B を止める。
- 計測用のビルドがモデルを取りに通信しようとした → 止める。

## 進め方の注意
- Mac での計測は重い (GPU・310M のモデル)。始める前にリョウさんに知らせ、作業用フォルダーは `/tmp` 下、終わったら消す。
- azooKey の新しい配布版は GitHub から取ってくる (SwiftPM)。v2.5-medium は Hugging Face から 619 MB 取る。打った文字は送らない。

## 記録 (ループが書く)
- 2026-12-01: 下書き。調査だけ (クラウドで azooKey の公開リポジトリと Hugging Face のページを読んだ。Mac では何も動かしていない)。
- 2026-12-01: リョウさんが承認 (段階 1 から始める)。
- 2026-12-01: 段階 A を Mac で測った。新しい azooKey (`6da8174`) の GPU 版は落ちずに動き、v3.2-small で AJIMEE 166/200 (CPU と同じ)、p95 63〜75 ms (CPU 116〜135 ms)、メモリ OFF 比 +247 MB (最大 RSS)。更新そのものの回帰は ON で 166→166 (p = 1.0)。061 の負荷テスト 0/80。`docs/ZENZAI_GPU_2026-12.md`。段階 B はリョウさんの判断待ち。
- 2026-12-01: 段階 B を途中で止めた。v2.5-medium は b4846 の GPU で読めるが、K キャッシュが f16 だと層 1 で NaN になり出力が壊れる (92/200、OFF 91)。直すには azooKey の `backend.c` の変更が要る。続けるかはリョウさんの判断待ち。
- 2026-12-01: リョウさんの判断で azooKey の `backend.c` を 2 行直したビルドで測り直した。v2.5-medium は正しく動くが 168/200 (v3.2-small 166 と比べて p = 0.82)、メモリ +777 MB (Q5) で、go の目安に届かない → no-go。GPU 化は v3.2-small で約 2 倍速い (段階 A)。製品化は別の要件。status を done にするかはリョウさんが決める。
