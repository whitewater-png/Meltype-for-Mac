---
title: Zenzai を GPU (Metal) で動かす (今のモデルのまま、azooKey を更新する)
status: done   # draft | approved | done。approved にするのは人
source: 要件 062 の計測結果 (docs/ZENZAI_GPU_2026-12.md) と、リョウさんの判断 (2026-12-01「要件を下書きする」)
scope: swift (実機必須)
---

# 065 Zenzai を GPU (Metal) で動かす (今のモデルのまま、azooKey を更新する)

## 背景 (誰が、何に困っているか)
- Zenzai ON の変換は CPU だけで動いていて、重い文では遅い。遅さの安全弁 (1 キー 0.3 秒超が 3 キー続くと、入力プログラムが起動し直されるまで Zenzai を使わない) に掛かると、その後は精度が OFF 並みに落ちる。
- 要件 062 で、新しい azooKey (`6da8174`、推論部品 ZenzBackend v4) の GPU 版が落ちずに動き、zenz-v3.2-small のまま **同じ正解数 (AJIMEE 166/200) で 1 文あたり約 1.7〜2 倍速い** ことを Mac (M4 Max) で測った。
- 大きいモデル (zenz-v2.5-medium) は no-go (062)。この要件はモデルを変えない。
- **注意: azooKey を上げると既定の辞書も変わる (`acd5d3a`) ので、Zenzai OFF (既定) の人の変換も変わる。** 062 では OFF の AJIMEE が 88 → 91 (悪化 2: 兼用→犬用、惹かれる→ひかれる / 改善 5)。

## 今の動き (既に分かっていること)
- `mac/Package.swift`: azooKey `d59a28e`、trait `ZenzaiCPU`。
- 最低 OS 13.3 は azooKey の `llama.framework` の minos から来ている。書いている場所: `mac/Package.swift` (13〜15 行目)、`mac/build.sh` (8 行目)、`mac/README.md` (21 行目)、`mac/Resources/Info.plist`、`mac/Resources/Dictionary/Info.plist`、`mac/pkg/Distribution.xml`、`mac/pkg/resources/welcome.html`、`mac/INSTALL.txt`、`mac/homebrew/Casks/meltype-for-mac.rb`、`mac/homebrew/README.md`、`README.md` (95 行目)。
- `mac/build.sh`: `otool -L` で参照される `@rpath/*.framework` だけを同梱し、`lipo -thin` で 1 つの CPU 用にする。llama.cpp の MIT 許諾文は `mac/Resources/Licenses/llama.cpp-LICENSE.txt` から入れる。`tools/check-release.py` は `Contents/Frameworks/llama.framework/` を前提にした検査 (第三者のビルド機のパスの例外など) を持つ。
- `THIRD-PARTY-NOTICES.md` は「azooKey が配る出来合いの `llama.framework` (b4846) をそのまま使う」と書いている。
- 上流 (2026-12-01 にクラウドで読んだ): ZenzBackend は azooKey の `backend.c` (MIT) を llama.cpp のフォーク `azooKey/llama.cpp` `10131b23` (b4846) と静的にリンクし、Metal のパッチ (`metal-language-version.patch`) を当てたもの。`GGML_METAL_EMBED_LIBRARY ON`。macOS 版は deployment target 13.0、arm64 + x86_64。フレームワークの中の `Resources/LLAMA-LICENSE` は、今の `llama.cpp-LICENSE.txt` と 1 バイトも違わない。CPU か GPU かは trait だけで決まる (フレームワークは同じ)。
- 062 の計測 (`docs/ZENZAI_GPU_2026-12.md`、他のアプリが CPU を使っている中での値):
  - 変更は `Package.swift` の 1 行 (revision と trait) だけでビルドが通り、`Converter.swift` などは無改変。`llama.framework` の代わりに `ZenzBackend.framework` が入る。
  - 1 文の p50 / p95: CPU 約 31〜34 / 約 120〜135 ms → GPU 約 17〜19 / 63〜75 ms。
  - メモリの OFF 比: 最大 RSS +214 → +247 MB、phys_footprint_peak +167 → +322 MB (GPU は重みとバッファーが footprint に出る)。
  - 更新の回帰: Zenzai ON 166 → 166 (p = 1.0、入れ替わり 2 行)。OFF 88 → 91 (辞書の更新による差と思われる、推定)。
  - 要件 061 の負荷テスト 0/80。self-test 57/57、zenzai-self-test 全 PASS。
- **分かっていないこと (未確認)**: M1 (8 GB) 級での速さとメモリ、macOS 13 の Mac で GPU の経路が動くか (パッチは macOS 14 未満で bf16 を切る)、Intel の Mac の GPU で動くか、出来合いの ZenzBackend の minos (`otool -l` 未確認。13.0 に下がる可能性がある、推測)、モデルの最初の読み込みの時間 (Metal のシェーダーを読み込み時にコンパイルするはずで延びる可能性がある、推測)、入力欄での打鍵、スリープ復帰・IME の再起動のときの Metal の後片付け、GPU を他のアプリと取り合うとき。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドから届かない)。

## 承認前にリョウさんに決めてもらうこと (2026-12-01 リョウさんが決定: 1 は案 A、2 は受け入れる、3 は 13.3 のまま)
1. **Intel の Mac (ソースからのビルド)**: trait はビルド時に決まるので、そのままだと Intel のビルドも GPU になる (動くか未確認)。案 A (推奨): `Package.swift` で `#if arch(x86_64)` なら `ZenzaiCPU` のままにする。案 B: Intel も GPU にして、README に未確認と書く。
2. **Zenzai OFF の変換が変わること**: 辞書の更新で悪化する行 (062 で 2 行) を受け入れるか。
3. **最低 OS**: ZenzBackend の minos が 13.3 より下がった場合も 13.3 のままにするか (推奨: 13.3 のまま。理由の文だけ直す)。上がった場合は、その時点で改めて相談する。

## minimum の要件 (これだけは満たす)
1. `mac/Package.swift` の azooKey を `6da8174` (またはその時点で確かめたコミット) に上げ、trait を `Zenzai` (GPU) にする (Intel の扱いは上の 1 の決定に従う)。`Package.resolved` も更新する。
2. 配布物を `ZenzBackend.framework` に合わせる: `mac/build.sh` (同梱・薄くする・署名) と `tools/check-release.py` (llama.framework 前提の検査)。llama.cpp の許諾文は今の `llama.cpp-LICENSE.txt` を残す (2026-12-01 に `LLAMA-LICENSE` と同一と確認)。`THIRD-PARTY-NOTICES.md` を「azooKey の `backend.c` (MIT) と llama.cpp のフォーク (`10131b23`、b4846、Metal のパッチ入り) を静的にリンクした `ZenzBackend.framework`」に書き直す。
3. 最低 OS: ZenzBackend の minos を `otool -l` で確かめ、上の 3 の決定に従って、上に挙げた全部の場所の数字と理由の文を揃える。
4. 説明の文言: 設定の Zenzai の説明 (`src/Meltype.Core/Config/MacSettingsCatalog.cs`)、`README.md` (31 行目付近)、`mac/README.md` (67・70・71・77 行目付近: 速さ・メモリ・先読みの時間・「GPU 版は使わない」) を、測った値に合わせて揃える。利用者向けの文書に GPU の仕組みの話を膨らませない。
5. 遅さの安全弁・Zenzai の ON/OFF・モデルの取得の動きは変えない。入力経路の Swift (`Converter.swift`・`InputController.swift` など) は変えない。

## 非目標 (今回はやらない)
- モデルの変更・大きいモデル (062 で no-go)。
- CPU / GPU を設定で選べるようにすること (trait はビルド時に決まる。要るなら別の要件)。
- 右文脈 (要件 051、PR #42) の変更。
- 版の更新・リリース (公開はリョウさんの許可が要る)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 同梱: `build/Meltype.app/Contents/Frameworks/ZenzBackend.framework` があり、`llama.framework` が無い。その実行ファイルの `lipo -archs` がビルドした機械の CPU 1 つだけ。フレームワークの中に `Resources/LLAMA-LICENSE` がある。`build.sh` の「同梱されていないライブラリ」が 0。
- [ ] 検査: `tools/check-release.py` (minos・RPATH など)、`tools/check-mac-aot-settings.py`、`tools/check-install-stop-ime.py` が通る。
- [ ] 自己テスト: `MeltypeIME --self-test` と `--zenzai-self-test` が全件 PASS。
- [ ] 精度 (ON): AJIMEE 200 文 (`tools/ajimee-eval.py --weights <v3.2-small>`) が 166/200 以上。今の main との `--compare` の違う行を PR に列挙する。
- [ ] 精度 (OFF): AJIMEE の OFF が 88/200 以上。違う行を PR に列挙する。製品の経路の自作の表 (`eval/kanji/` の表) でも OFF・ON の一致数を main と比べて PR に書く。悪化した行を受け入れるかは人が決める。
- [ ] 速さ: 同じ Mac・同じ時間帯に main と新しいビルドを交互に 3 回ずつ流し、新しいビルドの p95 の最大が main の p95 の最小より小さい。
- [ ] モデルの読み込みの時間: 1 行だけの表を `--convert-eval --weights <v3.2-small>` で新しいプロセスとして流し、`/usr/bin/time` の実時間から同じ表の OFF の実時間を引いた値を、main と新しいビルドで 3 回ずつ測る (初回は Metal のシェーダーの用意を含む)。新しいビルドの最大が main の最大 + 1 秒以内。
- [ ] メモリ (OFF 比): 最大 RSS +350 MB 以下、phys_footprint_peak +400 MB 以下。
- [ ] 落ちない: 要件 061 の負荷テスト (`tools/zenzai-suspend-crash.sh ... load 20`) で 0 件。
- [ ] Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (設定の文言を変えるため)。
- [ ] 文書: `THIRD-PARTY-NOTICES.md`、最低 OS の全部の場所、`README.md`・`mac/README.md` の該当。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: Zenzai ON で長めの文 (例: 「きのうはこうえんでこうえんをきいた」) を打ち、変換が今までどおりか、もたつかないか
- [ ] ターミナル (zsh) と Safari のフォームで、同じく Zenzai ON の変換
- [ ] Zenzai OFF でもいつもの文を打ち、変換がおかしくなっていないか (辞書が変わるため)
- [ ] 設定で Zenzai を OFF → ON → OFF と切り替えても落ちない。ON にした直後の最初の変換で、固まる時間が長くないか
- [ ] Mac をスリープ → 復帰した後、続けて変換できる
- [ ] 入力プログラムを再起動 (ログアウト / ログイン) しても落ちない。クラッシュレポートが 0 件
- [ ] 動画の書き出しなど GPU を使う作業の最中・低電力モードのときに、Zenzai ON で打っても遅さの安全弁に掛からないか
- [ ] アクティビティモニタで Meltype のメモリが、Zenzai ON で極端に増えていない
- [ ] M1 (8 GB) 級の Mac・macOS 13 の Mac (手元に無ければ「未確認」と書く)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- この要件の承認で許す変更は、`mac/Package.swift`・`Package.resolved`・`mac/build.sh`・`tools/check-release.py`・文書・Core の設定の文言まで。入力経路の Swift (`Converter.swift`・`InputController.swift` など) の変更が要るとわかったら、規模を報告して止める。
- 「承認前に決めてもらうこと」が決まっていない → 実装しない。
- ZenzBackend の minos が 13.3 より上がる → 対象の Mac が減るので、リョウさんに判断を仰ぐ。
- 精度 (ON) が 166 を下回る、061 の負荷テストで落ちる、メモリ・読み込みの時間が完成条件を超える → 止めて報告。
- 実機チェックリストが完成条件の中心なので、PR を作ったらリョウさんに渡して止める。

## 進め方の注意
- 計測は 062 と同じく Mac の `/tmp` の使い捨ての作業用フォルダーで行い、動いている IME は入れ替えない。重い計測の前にリョウさんに知らせる。

## 記録 (ループが書く)
- 2026-12-01: 下書き。062 の結果から作った。Mac では、この要件の変更はまだ何もしていない。
- 2026-12-01: リョウさんが承認 (「おすすめで進めて」)。Intel は CPU のまま (`#if arch(x86_64)`)、OFF の変換の変化は受け入れる、最低 OS は 13.3 のまま。
- 2026-12-01: Mac で実装・計測 (6 コミット + 査読の直し)。完成条件の計測はすべて満たした (`docs/ZENZAI_GPU_2026-12.md` の末尾)。ただし Zenzai OFF の自作の表 (212 文) で 147 → 142 (悪化 5、改善 0) で、決定 2 で見た 062 の AJIMEE の 2 行より多いので、受け入れるかを改めてリョウさんに聞く。実機チェックリストは未確認。status は approved のまま。
- 2026-12-01: 065 のビルドを入力メニューに入れ、実機チェックリストの 1〜7 をリョウさんが確認 (問題なし)。メモリは AI が測った: Zenzai ON・モデル読み込み済みで phys_footprint 291 MB (peak 428 MB)、RSS 519 MB。入れ替える前の 1.3.0 (Zenzai OFF、1 日動いた後) は 561〜607 MB。065 を入れた後のクラッシュレポートは 0 件。M1 (8 GB)・macOS 13 の Mac は未確認。Zenzai OFF の 5 文の悪化 (辞書の更新が原因と確認) の扱いは判断待ち。
- 2026-12-03: リョウさんが「おすすめで対応して」と答え、status を done にした (1.4.0 のリリースの準備で)。Zenzai OFF の自作の表の 5 文の悪化 (azooKey の辞書の更新による) は、2026-12-01 に main にマージした時点で案 A (そのまま受け入れる) とした (リョウさんの選択。Claude の作業メモによる)。
