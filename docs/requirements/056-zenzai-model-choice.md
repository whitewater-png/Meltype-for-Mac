---
title: Zenzai のモデルを zenz 系の数本から選べるようにする (既定は zenz-v3.2-small)
status: draft   # draft | approved | done。approved にするのは人
source: リョウさんの相談 (2026-11-29、「基本は zenz で、ほかも対応できるように。できれば軽量化」)。段階 1 (zenz 系から選ぶ) だけをやると決定
scope: swift (実機必須)
---

# 056 Zenzai のモデルを zenz 系の数本から選べるようにする

## 背景 (誰が、何に困っているか)
- 今の Zenzai は、モデルが 1 本 (zenz-v3.2-small Q5_K_M、約 74 MB) に固定されている (`mac/Sources/MeltypeIME/ZenzaiModel.swift` の `Source.production`)。
- 「速さを取りたい (古い Mac・メモリが少ない)」「前のモデルのほうが合う」人が、モデルを選べない。
- アプリ本体は軽いまま保ちたい (モデルは同梱しない今の配り方を変えない)。

## 今の動き (既に分かっていること)
- 関係する場所:
  - `mac/Sources/MeltypeIME/ZenzaiModel.swift`: `Source` (URL・サイズ・SHA-256・ファイル名・`retired`)。`weightURL` は `source.fileName` から決まる。取得・検査・前の版の削除 (`retired` に一致するファイルだけ) をここで行う。
  - `mac/Sources/MeltypeIME/Converter.swift` 181 行目付近: `zenzaiMode` が `versionDependentMode: .v3(...)` を固定で渡す。
  - `src/Meltype.Core/Config/Settings.cs` の `Zenzai` (bool、既定 OFF)、`src/Meltype.Core/Config/MacSettingsCatalog.cs` の Zenzai の行 (説明文に「約 74 MB」)。
  - `mac/Sources/MeltypeIME/ConvertEval.swift` (`--weights` は固定値と合う重みだけ受け付ける)、`ZenzaiSelfTest.swift`。
  - `THIRD-PARTY-NOTICES.md` の zenz の行、`mac/README.md` の Zenzai の節。
- azooKey (d59a28e) の Zenzai が扱えるのは zenz 形式のモデルだけ (`Docs/zenzai.md`: v1 は `<カタカナ><出力>`、v2 は左文脈を `` で、v3 は文脈を前置・プロフィール ``、v3.2 は右文脈 ``)。汎用の LLM は対象外 (非目標)。
- 計測 (2026-11-26、Mac M4 Max、`docs/requirements/047-zenz-v32-small.md`): AJIMEE 200 で v3.1-small 165・v3.2-small 166・v3.2-xsmall (21 MB) 142 (v3.2-small との McNemar p = 1.9e-4、有意に悪い)。p95 は v3.2-small 127 ms・xsmall 71 ms (load average 8〜9 で揺れが大きい)。
- 自動停止: 1 キーの変換が 0.3 秒を超えることが 3 キー続くと、入力プログラムが起動し直されるまで Zenzai を使わない (`MacSettingsCatalog.cs` の説明)。大きいモデルほど当たりやすい (推定)。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドから届かない)。Meltype-Flash もモデルを選べるが、コードは写さない (CLAUDE.md §1)。モデルの URL・サイズ・SHA-256 は配布元 (Hugging Face) で確かめた値だけを使う。

## 人に決めてほしいこと (approved にする前に)
1. **選べるモデル** (案。xsmall 以外は配布元で中身・サイズ・SHA-256・ライセンスを確かめてから固定する):
   - zenz-v3.2-small Q5_K_M (既定。今と同じ、約 74 MB)
   - zenz-v3.2-xsmall (軽量。約 21 MB。精度は 166 → 142/200 に下がる。速さ優先の人向けと明記する)
   - zenz-v3.1-small Q5_K_M (前の既定、約 74 MB)
   - これ以外 (v3 系の大きいモデルなど) は、この要件では足さない (推奨)。
2. **モデルを切り替えたとき、前のモデルのファイルをどうするか**: (a) 新しいモデルの取得と検査が通ったら、一覧に載っているほかのモデルのファイル (名前・サイズ・SHA-256 が一致するものだけ) をアプリが消す (推奨。容量が増えない。戻すときは取り直し) / (b) 残す (戻すときに通信が要らない。最大で約 170 MB 置かれる)。利用者のフォルダーのファイルを消すのは取り消せない操作なので人が決める。
3. **設定の形**: config.json に項目 (例: `ZenzaiModel`、値はモデルの ID の文字列) を 1 つ足す。今の `Zenzai` (ON/OFF) はそのまま。設定ファイルの形式の変更 (CLAUDE.md §5) なので、承認をもらう。
4. Zenzai 自体の既定は OFF のまま (2026-11-26 の決定を変えない)。

## minimum の要件 (これだけは満たす)
1. モデルの一覧 (ID・表示名・URL (リビジョン固定)・サイズ・SHA-256・ファイル名・プロンプトの版・ライセンス) をコードに固定で持つ。一覧に無いモデルは読み込まない。
2. 設定に「Zenzai のモデル」を足す。既定は zenz-v3.2-small。知らない値・壊れた値は既定として扱う (変換は止めない)。
3. 選んだモデルだけを、Zenzai が ON のときにだけ取得する (今と同じ。OFF のあいだは通信しない)。取得が終わるまでは今までの変換。
4. モデルを切り替えたら、新しいモデルの準備ができるまでは Zenzai を使わない (前のモデルで変換を続けるかは実装で決めてよいが、取り違えない)。
5. プロンプトの版は一覧の値で渡す (今の 3 本はすべて `.v3`)。
6. 切り替え後の前のファイルの扱いは、「人に決めてほしいこと」2 の決定どおり。消すときは一覧の固定値と一致する通常のファイルだけ。ほかのファイル・フォルダー・シンボリックリンクには触らない。
7. `THIRD-PARTY-NOTICES.md` に、選べるモデルごとの行 (著作者・配布元・ライセンス・同梱しないこと) を書く。v3.2 系は今と同じく CC BY-SA 4.0 として扱う。

## 非目標 (今回はやらない)
- 汎用の LLM (zenz 形式でないモデル) に対応すること
- 手元の GGUF ファイルを指定する設定 (段階 2。検査していないファイルを llama.cpp に読ませることになり、セキュリティの判断が要る)
- モデルの同梱・Zenzai の既定 ON
- GPU (Metal) 版への切り替え (`mac/Package.swift` の trait は CPU 版のまま)
- 右文脈 (要件 049・051)

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト (Core): `MacSettingsTests` に、モデルの設定の既定値が zenz-v3.2-small であること、知らない値を既定として読むこと、config.json の往復で値が保たれることを足す
- [ ] 検査 (Mac): `tools/check-mac-aot-settings.py` が新しい設定を含めて通る
- [ ] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (判定ロジックは変えない想定なので、変わらないことの確認)
- [ ] `--zenzai-self-test` (Mac): 一覧の各モデルで、サイズか SHA-256 の違うファイルを渡すと通信せずに止まる。選んだモデルの取得が 1 回だけ起きる
- [ ] 計測 (Mac): `tools/ajimee-eval.py` で 3 本の AJIMEE 200 の acc@1 と p50 / p95 を取り、2026-11-26 の数字から大きく外れない (v3.2-small 166・v3.1-small 165・xsmall 142 の ±3 件) ことを記録する
- [ ] 前のファイルの扱い: 決定 2 が (a) なら、一致するファイルだけが消え、名前が同じでも中身の違うファイル・ほかのファイルは残る
- [ ] 文書: 設定の説明文 (`MacSettingsCatalog.cs`)・`mac/README.md`・`THIRD-PARTY-NOTICES.md` のサイズとモデル名が一覧と合う

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] 設定で Zenzai ON・モデル既定のまま: 今と同じく v3.2-small が使われ、取り直しが起きない (既に取得済みの Mac)
- [ ] モデルを xsmall に切り替える: 1 回だけ取得され、状態の表示が「準備できました」になり、TextEdit で変換が出る
- [ ] v3.1-small に切り替えて戻す: 決定 2 どおりにファイルが残る / 消える
- [ ] Zenzai OFF のまま モデルだけ切り替える: 通信が起きない
- [ ] 遅い Mac (あれば M1 級) で、xsmall のほうが自動停止に当たりにくい

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 一覧に入れるモデルのライセンスが確かめられないとき (そのモデルは外して人に聞く)
- 前のファイルを、決定 2 の条件より広く消したくなったとき
- プロンプトの版が `.v3` 以外のモデルを足したくなったとき (振る舞いが変わるので人に聞く)

## 記録 (ループが書く)
- 2026-11-29: 下書き。リョウさんが「段階 1 だけ (zenz 系から選ぶ)」を選んだ。
