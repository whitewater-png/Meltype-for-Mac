---
title: Zenzai の変換に右文脈 (カーソルの後ろの文字) を渡す
status: done   # draft | approved | done。approved にするのは人
source: 要件 049 の測定結果 (docs/ZENZAI_V32_RIGHT_CONTEXT_2026-11-26.md)。2026-11-26 リョウさんが「別の要件で進める」を選んだ
scope: swift (実機必須)
---

# 051 Zenzai の変換に右文脈を渡す

## 背景 (誰が、何に困っているか)
- 文の途中を書き直すとき、今の Zenzai は前の文字しか見ないので、後ろの文字で決まる同音異義語を取り違えうる。
- 要件 049 の測定 (Mac、v3.2-small、306 行): 右文脈なし 271 → あり 287 (McNemar p = 5.2e-3)。ただし:
  - 人が書いた 62 行 (70 文から作った行) では差が無い (4 対 5)。
  - 悪くなった行が 7 行ある (公園→講演、髪→紙 など)。
  - 表は文を機械的に切ったもので、実際の書き直しとは性質が違う。
- 文の最後に打ち足す場面 (いちばん多いと見ている。推測) では後ろに文字が無いので、変わらない。

## 今の動き (既に分かっていること)
- 入力欄の後ろの文字はもう読んでいる: `InputController.swift` の `surroundingText(of:)` がキャレットの前後 20 文字を読み、`NativeCore.handleKey(..., before:, after:)` で Core の `MeltypeSession.HandleKey` に渡す (未確定の文字があるときは読まない)。
- 変換エンジンへは左文脈だけ: Core → `src/Meltype.Mac.Native/Exports.cs` の `ConvertClauses(hiragana, context)` → Swift の `MeltypeConverter.clauses(for:context:)`。右文脈の引数は無い。
- 計測の口は要件 049 で足した `MeltypeConverter.measurementRightContext` (計測だけが入れる)。
- Core が変換エンジンを呼ぶ所は 1 つではない (`src/Meltype.Core/Composition/CompositionController.cs`):
  - `ConvertWithContext` は、左文脈ありとなしで文節の区切りが違えば、左文脈なしの結果を使う。
  - 50 文字を超える読みは区切って変換し (`_chunkContext`)、区切りの右に来るのは続きの読みで、入力欄の `after` ではない。
  - `EngineClauses` のキャッシュの鍵は `(kana, context)` で、右文脈が入っていない。
  - 広い文脈 (`WideContextOf`) は、左文脈の最後の改行より後ろだけを使う。
- FFI の版は `src/Meltype.Mac.Native/Exports.cs` の `AbiVersion = 13`。Swift と食い違うと `NativeCore.swift` が初期化を止める。
- `IKanjiConverter.ConvertClauses` は Windows 側 (`src/Meltype/Composition/KanjiConverter.cs`・Mozc・Hybrid) と共通。
- 本家 (yksr-melt/Meltype) の扱い: 未確認 (クラウドから届かない)。

## minimum の要件 (これだけは満たす) (案。人が直してよい)
1. Core が受け取った `after` を、変換の要求に右文脈として渡す (Core → FFI → Swift の `clauses`)。左文脈と同じく、Zenzai が ON のときだけ効く。
   - 渡すのは、読みの最後の区切り (長い読みを区切ったときは最後の区切りだけ) の要求。
   - `ConvertWithContext` の「左文脈あり / なし」の比べ合いでは、両方の要求に同じ右文脈を付ける (付けないと、049 の Z039「は市の → 橋の」のような区切りの変わる改善が消えうる。推測)。
   - `EngineClauses` のキャッシュの鍵に右文脈を入れる。
2. 右文脈が空 (文の最後に打つとき) は、今と同じ要求になる。
3. FFI は、Windows と共通の `IKanjiConverter` を変えずに、Mac 用の口 (Mac の変換エンジンだけが受け取る右文脈) にする。
   - 実装では `AbiVersion` を上げず、既存の `meltype_set_reader`・`meltype_set_forget_conversion` と同じ「別の入口 (`meltype_set_right_clauses`)」にした。古い dylib と新しい IME・新しい dylib と古い IME のどちらの組み合わせでも、右文脈を渡さないだけで今までどおり動くため (版を上げると、食い違ったときに入力が止まる)。
4. 設定で切れるようにするかは人が決める (判断事項 1)。

## 人が決めること (2026-11-26 リョウさんが「おすすめで始める」を選んだ)
1. 設定: 足さない。Zenzai ON (広い文脈 ON) なら使う (Zenzai を切れば元に戻る)。
2. 右文脈の長さと形: キャレットの後ろの先頭 20 単位で、最初の改行で切る。英字で始まる・空白だけのときは渡さない。
3. 人が書いた文での確認: マージ前に、リョウさんが実機で文の途中を 10 文ほど書き直して確かめる (リポジトリには入れない)。

4. (2026-12-01 追加) 右文脈を使う場面: 右文脈なしの答えがかな (ひらがな・カタカナ) だけのときにだけ使う。2026-12-01 リョウさんが選択カードで「かなの時だけ右文脈を使う」を選んだ (ほかの選択肢は「今のまま全部に使う」「右文脈はやめる」)。理由: 実機で 暑い → 熱い と悪くなり、049 の表でも悪くなった 7 行はどれも右文脈なしで漢字が当たっていた行だったため。

## 非目標 (今回はやらない)
- 入力欄から読む文字数を変えること
- 候補ウィンドウ (`candidates(for:)`) と予測 (`predictions`) に右文脈を渡すこと (049 で測っていない)
- Windows 側 (`src/Meltype`) の変換
- 打った文字をネットワークに送ること (変換は Mac の中だけ)

## 完成条件 (先に決める。機械で判定できる形)
- [x] 計測: AJIMEE 200・Flash 40 件 (右文脈なし) で、変更前と第一候補が全行同じ (4cf22f2 で確認。main に載せ直した後は未確認)
- [x] 計測: 049 の表を Swift の口 (`--convert-eval`。`measurementRightContext` ではなく、製品で足す `clauses` の右文脈の引数を通す) で流し、右文脈ありが 287/306 以上 (4cf22f2 で確認。2026-12-01 の「かなの時だけ」の後は下の追加の条件で測る)。Core の経路 (区切り・左文脈の比べ合い) の差はこの道具では測れないので、「測れていないこと」に書く
- [x] Core のテスト: `src/Meltype.Core.Tests/CompositionTests.cs` に足す。要点: (1) `after` が最後の区切りの変換の要求に右文脈として渡る、(2) 空なら渡らない (要求が今と同じ)、(3) 左文脈あり / なしの両方の要求に同じ右文脈が付く、(4) 右文脈が違えばキャッシュに当たらない
- [x] FFI: 別の入口 `meltype_set_right_clauses` を足し (`AbiVersion` は 13 のまま。minimum 3 の理由)、Mac で `mac/build.sh` と `tools/check-mac-aot-settings.py` が通る (4cf22f2 で確認。main に載せ直した後 (`Converter.swift` の衝突を手で解いた) は未確認。下の追加の条件)
- [x] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken 0
- [x] (2026-12-01 追加) Core のテスト: 右文脈なしの答え (左文脈あり / なしの比べ合いが済んだもの) がかなだけのときだけ右文脈つきの答えを使い、漢字・記号・数字・英字を含めば右文脈つきの要求をせずにその答えを使う (`RightContextTests` の `RightContext_NotUsedWhenThePlainAnswerHasKanji`・`RightContext_UsedWhenThePlainAnswerIsKanaOnly`・`RightContext_GateLooksAtTheFinalPlainAnswer_WithLeftContext`・`RightContext_NotUsedWhenThePlainAnswerIsSymbolsOrDigits`。実装前に赤を確認)
- [x] (2026-12-01 追加) Mac: 載せ直した後のブランチで `mac/build.sh` と `tools/check-mac-aot-settings.py` が通る
- [x] (2026-12-01 追加) 計測 (Mac): 049 の表を右文脈なし (`--ignore-right-context`) とありで流し、`tools/ajimee-eval.py --kana-gate` で組み立てた結果が、なしと比べて悪くなった行 0・合計 278/306 以上 (049 の記録からの試算値) → 達成: 278/306、悪化 0
- [x] (2026-12-01 追加) 計測 (Mac): AJIMEE 200 (右文脈の列なし) が 166/200 から下がらない (右文脈の列が無い表は、この変更の経路を通らない) → 達成: 166/200、main と第一候補が 200 行とも同じ

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: 「でご飯を食べる」の前にカーソルを置いて `hashi` → 箸 が出る (Zenzai ON。049 で良くなった形。外れても失敗にせず記録する)
- [ ] TextEdit: 文の最後に打つときの変換が今と変わらない
- [ ] ターミナル・Safari のフォームで、後ろの文字が読めないときも今と同じに動く

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- この要件は CLAUDE.md §5 (Swift の変換の経路 `Converter.swift`・`NativeCore.swift` と FFI) にかかる。approved にすること自体が、人がそれを認めたという意味
- Windows 側 (`src/Meltype`) を変えないと済まないとき
- `InputController.swift` (IMK の入力経路) を変えたくなったとき (読む範囲は今のままのはず)
- FFI の形 (`Exports.cs` の関数の引数) を変えるので、Swift と NativeAOT の両方のビルドが Mac で通るまで提出しない
- トレースログ (`MeltypeTraceIMK`) が要りそうになったとき (取る前に同意を得る)

## 記録 (ループが書く)
- 2026-12-01: PR #58 を main にマージ (リョウさんが選択カードで「マージする」)。リョウさんが入力欄で確かめた: 「夏の日が続く」の前の atsui は 暑い のまま、「が降ってきた」の前の ame は 雨 になった (「OKだった」)。リョウさんが「Doneで良い」と言ったので、status を done にした。
- 2026-12-01: Mac で測定 (リョウさんの依頼、Remote Control、head 1f3fa99・base a54df42)。Core 1411/1411、`mac/build.sh --no-install` 成功、`check-mac-aot-settings.py` 6 PASS (ほかの計測と重なり高負荷の中で流れた。機能の検査なので結果は有効と見ている)。049 の表 (Zenzai ON): なし 271/306・全部 287/306・かなだけ (`--kana-gate`) 278/306。なし比でかなだけのみ当たり 7 (K010・K014・K020・K102・K112・K122・Z040)・なしのみ 0 (p = 1.56e-2)。AJIMEE 200: 166/200 で main と第一候補が全行同じ (p50 31.9 / p95 125.3 ms、main 32.3 / 124.9 ms)。計測後に Meltype のクラッシュレポートなし。未確認: 実機の入力欄。
- 2026-12-01: 悪化の原因を調べた。azooKey (d59a28e) のプロンプトは、左文脈 `\uEE02`・右文脈 `\uEE07`・入力 `\uEE00` の順で、azooKey の文書 (`Docs/zenzai.md`。zenz-v3.2 は `\uEE07` の右文脈を考慮できる、右文脈は左文脈の後・入力の前) のとおり。渡し方の誤りではなく、小さいモデルの判断の誤りと見ている (推測)。リョウさんが「かなの時だけ右文脈を使う」を選び、Core の `ConvertWithEngineOnce` に入れた (最初は `EngineClauses` に入れたが、別エージェントの査読で、左文脈あり / なしの比べ合いのそれぞれで判定すると、右文脈なしの答えが漢字でも右文脈つきの答えに変わる形 (2 通り) が見つかり、比べ合いが済んだ答えで判定するように直した。記号・数字・英字だけの答えも右文脈を使わないようにした)。右文脈なしで失敗した (null) ときは右文脈つきで試す。判定は文節ごとなので、読点・句点・数字を含む文節が 1 つでもあると右文脈を使わない (読点ごと打つ形では効かない。査読 2 周目の指摘、決定どおり)。空の文節リストはかなだけとみなさない (道具の `--kana-gate` と同じ)。答えがかなだけのときは、変換エンジンへの要求が増える (左文脈なし +1 回、あり +2 回。Zenzai の推論が増え、遅さの安全弁にかかりやすくなるかは未計測)。049 の記録から試算すると 271 → 278/306、悪くなる行 0 (良くなった 23 行のうち、なしの答えがかなのままだった 7 行だけが残る。推定。Mac で未計測)。実機の 10 文 (2026-11-27) に当てはめると 3/10 (雨・講演・暑い。後ろに文字なし 2/10、変更前の右文脈あり 4/10。推定)。main (a54df42) に載せ直し、クラウドで Core 1411/1411、eval-compare broken 0。
- 2026-11-27: 実機確認 (リョウさんの依頼で Claude が画面操作。TextEdit、Zenzai ON、1 語だけ打つ形): 期待どおり 4/10 (後ろに文字が無いときは 2/10)。右文脈で 走→箸・アメ→雨・神→髪 にはなるが、同じ読みの言い分け (橋/箸・飴/雨・紙/髪) はできず、「夏の日が続く」の前の atsui は 暑い→熱い と悪くなった。Safari・ターミナルは未確認 (画面操作では打てない)。リョウさんの判断で**今はマージしない** (PR #42 は開けたまま)。
- 2026-11-27: Mac で確認 (head 4cf22f2、base 91fef24)。Core 1387/1387、`mac/build.sh --no-install` と `tools/check-mac-aot-settings.py` 合格、`--zenzai-self-test` PASS 51・FAIL 0・SKIP 2。右文脈の列が無い表: AJIMEE 166/200・Flash 39/40 で、base と全行の第一候補が同じ。049 の表: 右文脈あり 287/306・なし 271/306 (p = 5.22e-3。良くなった 23 行・悪くなった 7 行の id は 049 と同じ)。未確認: 実機の入力欄。
- 2026-11-26: 査読 1 周目の指摘で、登録語・英字の区間で割った途中の部分と再変換にも右文脈を渡さないようにした。クラウドで Core 1387/1387、eval-compare broken 0。
- 2026-11-26: リョウさんが承認 (「051 承認」)。status を approved にした。
- 2026-11-26: 人が決めること 1〜3 をおすすめで決定。実装: Core (`IRightContextConverter`・`RightConversionContext`)、FFI (`meltype_set_right_clauses`)、Swift (`clauses(for:context:rightContext:)`。049 の `measurementRightContext` は消し、`--convert-eval` も同じ口を使う)。クラウドで Core 1384/1384、eval-compare broken 0。Swift のビルドと測定は Mac で未確認。
- 2026-11-26: 下書き (要件 049 の結果から)。
