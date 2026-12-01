# Zenzai を GPU (Metal) で動かす計測 (要件 062、2026-12)

計測だけ。製品・main・動いている IME は変えていない。

## 段階 A (2026-12-01、作者の Mac: M4 Max、macOS 27.2.1、Xcode なしの CommandLineTools)

### 条件
- 使い捨ての worktree 3 つ (どれも main `a54df42` から):
  - base: azooKey `d59a28e`、trait `ZenzaiCPU` (今の製品と同じ)
  - newcpu: azooKey `6da8174`、trait `ZenzaiCPU`
  - new: azooKey `6da8174`、trait `Zenzai` (GPU)
- 改変は `mac/Package.swift` の 1 行 (revision と trait) だけ。`Package.resolved` は自動更新。`Converter.swift` などは無改変でビルドが通った。新しい azooKey では `llama.framework` の代わりに `ZenzBackend.framework` (zenz-backend-v4) が入る。
- モデル: zenz-v3.2-small Q5_K_M (製品に固定した SHA-256 と一致)。計測中の通信は 0 件 (lsof で 1 秒ごとに確認)。
- 正解表: AJIMEE 200 文 (`tools/ajimee-eval.py`)。各ビルド 3 回。ms は 1 行 (文全体の変換) の時間。

### 結果
- **GPU 版は落ちずに動いた。** Metal に 13/13 層を載せ、bf16 カーネルも読み込んだ。前回 (b4846、azooKey 出来合いの `llama.framework`) の落ち方は、azooKey 側の Metal のパッチで直ったと見られる (推定。パッチの有無だけを入れ替えた比較はしていない)。
- self-test: 3 ビルドとも `--self-test` 57/57 PASS、`--zenzai-self-test` 全 PASS。

| ビルド | 正解数 (3 回) | p50 / p95 / 最大 ms (3 回) | 最大 RSS (`time -l`) | phys_footprint_peak |
|---|---|---|---|---|
| base CPU | 166, 166, 166 | 33.7/135.0/236・32.6/119.9/260・31.2/127.0/246 | 321 MB | 220〜222 MB |
| newcpu | 166, 166, 166 | 76.7/331.8/5134・44.0/193.8/1471・35.5/116.0/280 | 318〜319 MB | 219〜220 MB |
| new GPU | 166, 166, 166 | 19.3/75.3/138・17.6/64.6/123・17.3/63.4/116 | 339〜344 MB | 368〜372 MB |
| OFF | base 88、newcpu 91、new 91 | 約 9〜11 / 33〜45 / 47〜70 | 107 / 93 / 94 MB | 54 / 47 / 48 MB |

- OFF との差 (最大 RSS・footprint): base +214・+167 MB、newcpu +225・+173 MB、new GPU +247・+322 MB。GPU は重みとバッファーが footprint に出る (予想どおり)。
- 3 回の結果は行ごとの第一候補まで同じ (決定的)。
- GPU は 1 行あたり CPU の約 1.7〜2 倍速い (p50 33 → 18 ms 前後)。正解数は同じ。

### 回帰 (`ajimee-eval.py --compare`)
- base → newcpu (ON): 166 → 166、McNemar p = 1.0。悪化 1 (2002: 末尾の「初め」が「初」)、改善 1 (2022: 損する → 存する)。
- base → newcpu (OFF): 88 → 91、p = 0.45。悪化 2 (1007 兼用 → 犬用、1966 惹かれる → ひかれる)、改善 5 (15、1272、1328、1824、2084)。既定の辞書の更新 (`acd5d3a`) による差と思われる (推定)。
- newcpu → new (CPU と GPU): ON・OFF とも正誤の差 0。両方外れの 2 行 (1300、1820) で崩れ方だけ違う。
- 要件 061 の負荷テスト (new、`tools/zenzai-suspend-crash.sh ... load 20`): 落ちたのは 0/80。

### 測り方の注意
- 計測中、ほかのアプリ (常駐のデバイス管理・セキュリティ・Spotlight の索引) が CPU を使い続けていて止められなかった。newcpu の 1・2 回目の最大 5.1 秒・1.5 秒は 3 回目と GPU で再現せず、負荷によるはずれ値の可能性がある (推定)。base の p95 が前回 (2026-10、61 ms の 1 キー) より高いのも、測る単位 (今回は文全体) と負荷の違いによる (推定)。
- 終わり際に別の作業の Meltype が CPU を使い始め、new の OFF 計測の最後の数秒だけ重なった。
- M4 Max 以外 (M1 8 GB 級など) は未計測。入力欄での打鍵は未確認。

### 段階 A の判断
- GPU が落ちないので、段階 B (zenz-v2.5-medium の変換と計測) に進める条件は満たした。
- v3.2-small のままでも、GPU 版は同じ正解数で約 2 倍速い。製品化するかは別の要件 (Package.swift の更新・同梱物の差し替え・M1 級での確認が要る)。

生データは作者の Mac の `/tmp/meltype-062/` (公開しない)。

## 段階 B (2026-12-01、同じ Mac・同じ new (GPU) のビルド)

### 条件
- zenz-v2.5-medium (safetensors、SHA-256 `0c6168ed…2397`) を、azooKey が使う llama.cpp (`azooKey/llama.cpp` の `10131b23`、b4846) の変換スクリプトで GGUF にし、Q5_K_M と Q8_0 を作った。
- 計測用の改変は worktree の中だけ (`ZenzaiModel.swift`・`Converter.swift` に、環境変数があるときだけ効く切り替え。プロンプトは `.v2`、左文脈つき)。変換・計測中の通信は 0 件。動いている IME は正常のまま。

### 結果 (途中で止めた)
| モデル (GPU) | 正解数 (3 回) | p50 / p95 / 最大 ms | 最大 RSS (OFF 比) | phys_footprint_peak |
|---|---|---|---|---|
| v2.5-medium Q5_K_M | 92, 92, 92 | 17.6 / 53 / 80 | 844〜849 MB (+750) | 714〜719 MB |
| v2.5-medium Q8_0 | 92, 92, 92 | 16.6 / 51 / 75 | 1131〜1132 MB (+1035) | 907 MB |
| (参考) Zenzai OFF | 91 | — | 98 MB | — |
| (参考) v3.2-small `.v3` | 166 | 段階 A | 段階 A | 段階 A |
| (参考) v3.2-small を `.v2` で | 153 | — | — | — |

- **v2.5-medium は落ちないが、出力が壊れていて OFF とほぼ同じ (92/200)。** 時間とメモリは壊れた出力のまま測った参考値。
- 原因 (llama-cli と llama-eval-callback で確認): b4846 では KV キャッシュの K が f16 のとき、層 1 の注意の点数 (Q×K) が f16 の範囲を超えて NaN になる (層 1 の Q は最大 423、K は最大 262。HF の fp32 で測定)。出力が `[UNK]` や文字化けになり、azooKey が捨てて辞書の候補だけが残る。
- 同じ GGUF に `-ctk f32` (K を f32) を付けると正しく変換する。HF の safetensors (fp32) でも正しい。なので変換は合っていて、壊れるのは推論のとき。v3.2-small では起きない。
- azooKey の推論 (`Sources/CZenzBackend/backend.c` の `create_context`) は K を既定の f16、`flash_attn = true` で動かす。CPU の flash attention は K が f32 だと使えない (assert で落ちる)。直すには azooKey 側の 2 行 (`type_k` を F32、`flash_attn` を false) を変える必要があり、計測用の改変の範囲の外なので止めた。

### 段階 B の判断 (途中。下の「測り直し」で確定)
- このままの azooKey では v2.5-medium は使えない。測り直すには、作業用フォルダーの中で azooKey の `backend.c` を差し替える必要がある (リョウさんの判断待ち)。
- Q5_K_M でもメモリは OFF 比 +750 MB で、go の目安 (+700 MB) を少し超えている (壊れた出力での値)。

## 段階 B の測り直し (2026-12-01、リョウさんの判断で azooKey を 2 行直したビルド)

### 条件
- azooKey `6da8174` の写しの `Sources/CZenzBackend/backend.c` の `create_context` だけを変えた: `params.type_k = GGML_TYPE_F32;` を足し、`flash_attn` を false に。
- `ZenzBackend` は出来合いの xcframework に入っているので作り直した。`build-xcframework.sh` は Xcode が要り、この Mac (CommandLineTools だけ) では走らないため、同じ CMakeLists・同じ llama.cpp (`10131b23`)・同じ Metal のパッチで macOS (arm64・x86_64) だけを cmake で作り、出来合いの写しの macOS 版と差し替えた (ad-hoc 署名、`AZK_LOCAL_ZENZ_FRAMEWORK=1`)。ログで `type_k = f32`・`flash_attn = 0`・Metal に 25/25 層を確認。self-test 57/57、zenzai-self-test 全 PASS。

### 結果 (GPU、各 3 回。3 回とも第一候補まで同じ)
| モデル | 正解数 | p50 / p95 / 最大 ms | 最大 RSS (OFF 比) | phys_footprint_peak (OFF 比) |
|---|---|---|---|---|
| v3.2-small (`.v3`、直したビルド) | 166 | 15〜16 / 58〜61 / 113〜115 | 349〜353 MB (+256〜260) | 387〜391 MB (+339〜343) |
| v2.5-medium Q5_K_M (`.v2`・左文脈) | 168 | 26 / 77〜79 / 156〜165 | 870〜871 MB (+777〜778) | 750〜751 MB (+702〜703) |
| v2.5-medium Q8_0 | 168 | 24 / 72〜76 / 149〜150 | 1158〜1159 MB (+1065〜1066) | 943〜944 MB (+895〜896) |
| OFF | 91 | 9 / 35 / 46 | 93 MB | 48 MB |

- 直したビルドの v3.2-small は、直していない new (166) と行ごとに同じ。K を f32 にして flash attention を切っても v3.2 の結果は変わらない。
- McNemar (直していない v3.2-small 166 と比べる): Q5_K_M 168 (+2、v2.5 だけ正解 11・v3.2 だけ正解 9、p = 0.82)、Q8_0 168 (+2、12・10、p = 0.83)。Q5 と Q8 の間は p = 1.0。
- v2.5 だけ当たった例: 大政翼賛会、歳差運動、裸一貫、MI6、舟盛り など。v3.2 だけ当たった例: 和訓、温情、讃歌、「大戦後10年」、得た など。

### go の目安との照合 (要件 062 minimum 5)
| 目安 | Q5_K_M | Q8_0 |
|---|---|---|
| 正解 +8 以上かつ p < 0.05 | 満たさない (+2、p = 0.82) | 満たさない (+2、p = 0.83) |
| p95 ≤ 80 ms | 満たす (77〜79、ぎりぎり) | 満たす (72〜76) |
| 最大 < 300 ms | 満たす | 満たす |
| メモリ +700 MB 以下 (最大 RSS の OFF 比) | 満たさない (+777) | 満たさない (+1065) |

### 結論
- **zenz-v2.5-medium は no-go。** 正解数は v3.2-small と区別できず (+2)、メモリは約 3 倍。製品で使うには azooKey 本体 (`backend.c`) の変更も要る。
- **GPU 化そのものは使える材料がある。** 新しい azooKey の GPU 版は、v3.2-small で同じ正解数のまま 1 行あたり約 2 倍速い (段階 A)。製品化するなら別の要件 (Package.swift の更新・同梱物の差し替え・M1 級での確認・入力欄での確認)。
- 計測中、ほかのアプリが CPU を使い続けていた。ms は文全体の変換時間で、1 キーの時間ではない。

## 要件 065 の製品化の計測 (2026-12-01、同じ Mac。main `a54df42` と、このブランチのビルドを比べた)

### 変えたもの
- `mac/Package.swift`: azooKey を `6da8174` に上げ、trait を Apple シリコンでは `Zenzai` (GPU)、`#if arch(x86_64)` (Intel の Mac でビルドしたとき) は `ZenzaiCPU` のまま。`Package.resolved` も更新。`Converter.swift`・`InputController.swift` は無改変。
- 同梱: `build.sh` は `otool -L` に出るフレームワークを入れる作りのままで `ZenzBackend.framework` が入る (説明の文だけ直した)。`tools/check-release.py` の第三者のビルド機のパスの例外を `ZenzBackend.framework` の `/Users/runner/` (24 件) に移した。
- 最低 OS: `ZenzBackend` の minos は 13.0 (`otool -l`)。決定どおり 13.3 のまま、理由の文だけ直した。
- 文書: `THIRD-PARTY-NOTICES.md`、`mac/README.md` (速さ・メモリ・ビルド)、Homebrew の cask のコメント。設定の説明 (`MacSettingsCatalog.cs`) と `README.md` は数字や CPU 版の話が無いので変えていない (メモリは footprint で +170 → +320 MB に増えたので、設定の説明に約 300 MB と書くかはリョウさんに聞く)。`mac/README.md` の先読みの「数百 ms〜数秒止まる」は、測った読み込み (0.16 秒前後) より長めの書き方のままで誤りではないので変えていない。

### 完成条件との照合
| 完成条件 | 結果 |
|---|---|
| 同梱: `ZenzBackend.framework` があり `llama.framework` が無い。arch 1 つ。`Resources/LLAMA-LICENSE`。同梱されていないライブラリ 0 | 満たす (arm64 だけ。`LLAMA-LICENSE` は `llama.cpp-LICENSE.txt` と同一。build.sh の検査も通った) |
| 検査 3 つ | `check-release.py` PASS 24 / FAIL 0 / SKIP 1 (zip が無いので cask の sha256 だけ SKIP)、`check-mac-aot-settings.py` PASS、`check-install-stop-ime.py` OK |
| 自己テスト | `--self-test` 57/57 PASS、`--zenzai-self-test` 全 PASS |
| 精度 (ON): AJIMEE 166 以上 | 166/200 ×3 (main も 166 ×3)。違う行は 2 (下) |
| 精度 (OFF): AJIMEE 88 以上 | 91/200 (main 88)。違う行は 7 (下) |
| 自作の表 (`eval/kanji/kanji-cases.tsv` 212 文、製品の経路) | ON 194 → 194 (行ごとに同じ)。**OFF 147 → 142 (悪化 5、下)** |
| 速さ: 交互に 3 回、新しい p95 の最大 < main の p95 の最小 | 新 63.2 ms < main 122.5 ms (満たす) |
| 読み込みの時間 (ON − OFF の実時間、新しいプロセス、3 回) | main 0.082〜0.091 秒、新 0.161〜0.163 秒 (流し直し: main 0.08 前後、新 0.16 前後で同じ傾向。査読員の流し直しも main 0.077〜0.085、新 0.155〜0.159)。新の最大 ≤ main の最大 + 1 秒 (満たす) |
| メモリ (OFF 比): 最大 RSS +350 MB 以下、footprint +400 MB 以下 | 最大 RSS +244〜250 MB、phys_footprint_peak +320〜326 MB (満たす) |
| 要件 061 の負荷テスト (load 20) | 落ちたのは 0/80 |
| Core のテスト・eval-compare | 1396/1396、broken 0 / fixed 0 |

### AJIMEE (200 文、交互に main → 新 を 3 回。ms は 1 文の変換)
| ビルド | 正解数 | p50 / p95 / 最大 ms | 最大 RSS | phys_footprint_peak |
|---|---|---|---|---|
| main (CPU) ON ×3 | 166・166・166 | 34.1/128.8/236・33.0/122.5/271・32.6/123.8/233 | 321〜322 MB | 223 MB |
| 新 (GPU) ON ×3 | 166・166・166 | 15.6/63.2/113・14.9/56.3/114・14.9/56.9/114 | 337〜343 MB | 368〜374 MB |
| main OFF | 88 | 10.6/44.9/73 | 105 MB | 53 MB |
| 新 OFF | 91 | 8.6/34.3/49 | 93 MB | 48 MB |

### 違った行
- AJIMEE ON (p = 1.0): 悪化 2002 (末尾の「初め」が「初」)、改善 2022 (損する → 存する)。062 と同じ。
- AJIMEE OFF (p = 0.45): 悪化 1007 (兼用 → 犬用)、1966 (惹かれる → ひかれる)。改善 15 (天 → 点)、1272 (水場 → 水上)、1328 (郡 → 軍)、1824 (光明 → 巧妙)、2084 (なくなった → 亡くなった)。062 と同じ。
- 自作の表 OFF (212 文): 悪化 5 = 31 (昨日の朝早く起きた → 昨日の朝は約沖田)、118 (貸してあげる → 化してあげる)、135 (帰れた → 変えれた)、176 (公開する → 後悔する)、194 (行って → いって)。ほかに両方外れの 111・202 で崩れ方が変わった。改善 0。azooKey の既定の辞書の更新 (`acd5d3a`) による差と思われる (推定)。ON では 5 行とも当たる。**受け入れるかはリョウさんが決める** (要件 065 の決定 2 は 062 の AJIMEE の 2 行を見てのもの)。

### 測れていないこと
- M1 (8 GB) 級・macOS 13・Intel の Mac。入力欄での打鍵、スリープ復帰・IME の再起動のときの Metal の後片付け、GPU をほかのアプリと取り合うとき。
- 読み込みの時間は、この Mac で既に何度も GPU 版を動かした後の値 (Metal のシェーダーのキャッシュが効いている可能性がある。初めての Mac での初回は未計測)。
- 計測中、ほかのアプリが CPU を使い続けていた。

## 要件 065: Zenzai OFF で悪化した 5 文の原因と修正案 (2026-12-01、計測だけ。製品は変えていない)

### 原因
- 5 文とも、main では正解が 1 位、新しいビルドでは 2 位以下 (`--convert-eval --top 10`)。「朝早く起きた」は上位 5 にも無く、「朝は約沖田」など区切りごと変わる。
- azooKey の写し (`6da8174`) の辞書 (`azooKey_dictionary_storage`) だけを前の `4d418525` に戻したビルドでは、自作の表 OFF 147・ON 194、AJIMEE OFF 88・ON 166 で、**main と行ごとに完全に同じ**。悪化は辞書の更新 (`acd5d3a`、v3.1.3-beta.3) による (確認済み)。
- 同じ辞書で、表に無い「いえにかえれた」も OFF で「家に変えれた」になる (main は「家に帰れた」)。5 文だけの問題ではない (どこまで広いかは未計測)。

### 案ごとの効果
| 案 | 5 文 (OFF) | 自作の表 OFF / ON | AJIMEE OFF / ON | 副作用 | 製品化に要る変更 |
|---|---|---|---|---|---|
| A そのまま受け入れる | 0/5 | 142 / 194 | 91 / 166 | 上の 5 文 + 「家に変えれた」など | 無し |
| B 辞書だけ前の版に戻す | 5/5 | 147 / 194 | 88 / 166 | AJIMEE OFF の改善 5 行 (点・水上・軍・巧妙・亡くなった) と悪化 2 行が main に戻る (差し引き −3)。今後の辞書の改善も入らない | azooKey を自前のフォークに替える (辞書は submodule で、SwiftPM から差し替えられない)。または辞書なしの部品 + 自前の辞書の同梱で、`Converter.swift` (入力経路) に触れる |
| C Meltype 側で語を補う (azooKey の動的ユーザー辞書、固有名詞・強さ −8) | 5/5 | 147 / 194 | 91 / 166 (どの行も変わらない) | 「こうかいする=公開する」を入れると「後悔する」が出にくくなる (自作の確認文の「あの時のことを後悔する」は無事。「後悔しても」は main でも「公開しても」)。語を足すほど、別の文で外れる心配が増える (もぐら叩き) | 製品の経路で語を入れる処理が要り、`Converter.swift` (入力経路) に触れる。利用者のユーザー辞書との関係も決める必要がある |
| D 上流 (azooKey の辞書) に報告 | — | — | — | 直るかと時期は上流次第 | 外への投稿なので、リョウさんの許可が要る (文面は下書きだけ) |

- 案 C の語 (5 つ): あさはやく=朝早く、かしてあげる=貸してあげる、かえれた=帰れた、かいものにいって=買い物に行って、こうかいする=公開する。強さ −10 (計測の口の既定) では「公開する」だけ直らず、−8 で 5/5。品詞は計測の口が固有名詞に固定のため、動詞の品詞では試していない。
- 実機での確認: 065 のビルドを入力メニューに入れた (2026-12-01)。TextEdit・Safari・ターミナルでの ON/OFF の打鍵、ON/OFF の切り替え、スリープ復帰、ログアウト / ログイン、動画の書き出し中・低電力モードは、リョウさんが確認して問題なし。メモリ (入力メニューの Meltype、Zenzai ON・モデル読み込み済み): phys_footprint 291 MB (peak 428 MB)、RSS 519 MB。入れ替える前の 1.3.0 (Zenzai OFF、1 日動いた後) は 561〜607 MB で、極端な増えは無い。クラッシュレポート 0 件。M1 (8 GB)・macOS 13 の Mac は未確認。
