---
title: 「Meltype 辞書」の設定タブで、既定から変えた項目に印を付け、変えた項目だけに絞れる
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 D9)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の D9
scope: dictionary
---

# 105 設定タブの「既定から変えた」印と「変更した項目だけ」

要件 100 (ブランチ req/100-dictionary-paste-drop = PR #97) の上に積む。その下は要件 094 (req/094-dictionary-app-small = PR #92)。094 の設定タブの ⌘Z (`SettingsUndo`)、100 の設定タブの読み直し (`FileChangeWatch`) は、そのまま使う。

## 背景 (誰が、何に困っているか)
- 改善案の一覧 (docs/UX_IMPROVEMENTS_2026-12-16.md) の D9。辞書アプリ (MeltypeDictionary.app) の設定タブと、本体が画面に渡す JSON だけで、入力の経路にも設定ファイルの形式にも触れない。
- 今の挙動 (コードを読んだ結果。実機では見ていない):
  - 設定タブには 43 項目が 7 つのグループに並ぶが、どれを既定から変えたかは画面で分からない。不具合の報告で「何を変えたか」を書くには、`config.json` を開いて既定値と見比べるしかない。
  - 本体が画面に渡す JSON (`MacSettingsCatalog.ToJson`) は今の値 (`value`) だけで、既定値が無い。画面の `SettingItem` (`mac/Sources/MeltypeDictionaryKit/Settings.swift`) にも既定値の欄が無い。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Config/MacSettingsCatalog.cs` (`ToJson`)、`src/Meltype.Core.Tests/MacSettingsTests.cs`、`mac/Sources/MeltypeDictionaryKit/Settings.swift` (`SettingItem`・`SettingsLayout`)・`SelfTest.swift`、`mac/Sources/MeltypeDictionary/SettingsViewController.swift`、`mac/README.md` (1 文)。
- 既定値は `new Settings()` の値。「既定値に戻す」(`MacSettingsCatalog.ResetToDefaults`) も同じ `new Settings()` を写すので、印の「既定」と「既定値に戻す」の結果は一致する。値の書き方は今の値と同じ関数 (`MacSettingItem.WriteValue`) で書くので、真偽・数・選択肢の名前の形もそろう。
- 本体との約束 (ABI): 関数の引数・意味は変えず、`meltype_settings_get` が返す JSON に欄を 1 つ足すだけ。要約・例 (`summary`・`example`) を足したときと同じく、ABI の版 (`Exports.AbiVersion` = 13) は上げない。古い画面は知らない欄を読み飛ばし (Swift の `Decodable` は余分な鍵を無視する)、新しい画面は欄が無ければ (古い本体) 印を付けず、「変更した項目だけ」を使えなくする。IME (`mac/Sources/MeltypeIME`) もこの JSON を読むが、読むのは「候補の意味を表示」(`ShowCandidateMeanings`) の項目の `value` だけ (`NativeCore.swift` の `showCandidateMeanings` が `JSONSerialization` で読む。`CandidateDictionary.swift` の `meaningsEnabled` から裏のキューで約 2 秒に 1 回)。鍵を足しても読み方は変わらないので、IME 側は何も変わらない。
- `config.json` の形式・中身は変えない (既定値は画面に渡す JSON にだけ書く。保存は今までどおり `Settings.Save`)。
- 入力の経路 (`InputController.swift`)・学習データ・ユーザー辞書の形式は変えない。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (Mac 版だけの辞書アプリ。クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. Core: 画面に渡す JSON の各項目に `defaultValue` (既定値。`value` と同じ形) を足す。全項目に付く。`config.json` には書かない。読むだけ (`Read`) では `config.json` を書かず、変えたときは今までと同じ中身を書く。
2. 画面の `SettingItem` が `defaultValue` を読む (無い JSON も今までどおり読める)。
3. 設定タブで、今の値が既定値と違う項目の名前の左に、小さな ● (アクセントカラー) を出す。VoiceOver では、部品 (スイッチ・選択・数の欄・ステッパー) の名前に「、既定から変更」を足して読む。マウスを ● に乗せると「既定から変更」と出る。
4. 印は、変更・⌘Z の取り消しとやり直し・「既定値に戻す」とその取り消し・入力メニュー (別のプロセス) の変更の読み直しのたびに合わせ直す。⌘Z で既定の値に戻したら印も消える。
5. 検索欄の下に「変更した項目だけ (n)」のチェックボックスを足す (n は今変えている項目の数)。ON のときは、検索に一致し、かつ既定から変えた項目だけを出す (変えた子の親は、既定のままでも出す。検索で子が一致したときと同じ)。出す項目が無いときの文は「既定から変えた設定はありません」(検索が空) / 「変更した項目に一致する設定はありません」(検索あり)。
6. 絞り込みを決め直すのは、検索を変えたとき・チェックボックスを切り替えたときだけ。「変更した項目だけ」で出しているあいだに既定の値へ戻した行は、印だけ消えて行は残る (押した部品が手元から消えないように)。
7. 既定値を返さない本体 (古い版) では、チェックボックスを使えなくし、印も出さない。
8. 判定 (変えたか・絞り込み・数・文・読み上げの名前) は、AppKit を使わない純粋な関数 (`SettingsLayout.isChanged`・`changedKeys`・`shownKeys(_:query:changedOnly:values:)`・`knowsDefaults`・`changedOnlyTitle`・`noMatchMessage`・`changedAccessibilityLabel`) にして、self-test で確かめる。

## 非目標 (今回はやらない)
- 「既定値に戻す…」を、変えた項目が無いときに押せなくすること・1 項目だけ既定に戻すボタン (右クリックのメニューなど)。
- 変えた項目の一覧を文字で書き出す (報告に貼る) 機能。
- 設定ファイルにあってタブに無い項目 (アプリ別設定・プロファイルなど) の印。
- IME の入力メニューの切り替えに印を付けること。
- 一覧に無い選択肢の値 (例: Windows で選んだ `InputStyle.Both`) に印を付けること。画面に渡す JSON では既定の選択肢の名前で書かれるので、既定から変えていても印が付かない (Mac ではほぼ起きない境目)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] Core のテスト: `src/Meltype.Core.Tests/MacSettingsTests.cs` に次の 3 つを足し、全件通る。**クラウドには .NET SDK が入らないので、CI (GitHub Actions、Linux) で確かめる。**
  - `Catalog_EveryItemHasDefaultValue`: 全項目に `defaultValue` があり、既定の設定では `value` と同じ。真偽・範囲の中の数・選択肢の名前の形。既定のままなら変えた項目は無い。
  - `Catalog_DefaultValue_OnlyChangedItemDiffers`: 自動判定の強さを変えたら、その項目だけ既定値と違い、既定値の欄は `Balanced` のまま。2 つ目を変えて戻すと、残りの 1 つだけ。既定値に戻すと 0。
  - `Catalog_DefaultValue_DoesNotChangeConfigJson`: 読むだけでは `config.json` を書かない。変えたときの `config.json` は、今までの道 (読み直した `Settings` を変えて `Normalize` して保存) と同じ中身で、`defaultValue` を含まず、Settings の項目だけ。
- [ ] 実装の前は外れる: 上の前 2 つは `defaultValue` の欄を読む (`GetProperty("defaultValue")`・`TryGetProperty`) ので、実装前の `ToJson` では外れる (`KeyNotFoundException` / 「defaultValue が無い」)。3 つ目は `config.json` を変えないことの見張りなので、実装前も通る。
- [ ] `MeltypeDictionary --self-test` のロジックの確認 (`checkChangedSettingsLogic`) に次の 12 項目を足し、全件通る。**クラウドでは Swift をビルドできないので、Mac で `mac/build.sh` と `--self-test` を流して確かめる (未確認)。**
  - 「変更の印: JSON の既定値 (defaultValue) を読む」「変更の印: 既定のままなら変更なし、値が違えば変更あり (真偽・数・選択肢)」「変更の印: 既定値の無い JSON (古い本体) も読め、印は付けない」「変更の印: 値が分からないときは変更なし・選択肢を変えたら変更あり」「変更の印: 今の値 (values) で決め、読んだときの一覧の値では決めない」「変更した項目だけ: 変えた項目と、変えた子の親 (親は既定のままでも) を出す」「変更した項目だけ: 検索と一緒に効く (両方に当てはまる項目だけ)」「変更した項目だけ: OFF なら今までどおり (検索だけ)」「変更の印: 取り消しで既定の値に戻すと、変えた項目でなくなる」「変更した項目だけ: 切り替えの名前に数を出す」「変更した項目だけ: 出す項目が無いときの文 (変えた項目が無い / 検索と合わせて一致なし / 検索だけ)」「変更の印: 読み上げの名前に「既定から変更」を足す」
- [ ] 本体を通した確認 (`checkNative`、MELTYPE_DATA_DIR が一時フォルダーのとき) に 4 項目: 「変更の印: 本体の一覧は全項目に既定値がある」「変更の印: 空の保存場所では、変えた項目が無い」「変更の印: 本体で変えた 3 項目だけが既定と違う」「変更の印: 既定値に戻すと、変えた項目は無い」。Mac で確かめる (未確認)。
- [ ] Swift の self-test の項目は、実装前の `MeltypeDictionaryKit` に無いもの (`SettingItem.defaultValue`・`SettingsLayout.isChanged` など) を使うので、実装前はビルドが通らない (= 外れる)。
- [ ] `mac/build.sh` が警告を増やさずに通る (Mac。未確認)。
- [ ] 回帰なし: Core のテスト全件通過 (CI)。判定のロジック・正解表は変えないので、回帰ゲート (`tools/eval-compare.sh`) は変わらない (この変更では流していない)。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] 初めて (空の `config.json`) 設定タブを開く → どの行にも ● が無く、左は「変更した項目だけ (0)」
- [ ] 「ライブ変換」を OFF → 名前の左に ● が出る。左が「変更した項目だけ (1)」。ON に戻す → ● が消え (0) に戻る
- [ ] 「自動判定の強さ」を「慎重」に → ●。⌘Z → 「標準」に戻り ● が消える。⇧⌘Z → 「慎重」に戻り ● が出る
- [ ] 「予測変換を出す最小の文字数」を 4 に (数の欄に打って Return・ステッパーの両方) → ●。2 に戻すと消える
- [ ] 3 項目ほど変えて「既定値に戻す…」→ ● が全部消える。⌘Z → 3 項目の ● が戻る
- [ ] 「変更した項目だけ」を ON → 変えた項目だけが出る (グループの見出しも、変えた項目のあるものだけ。左のグループの一覧は、ほかのグループが薄くなる)。OFF → 全部に戻る
- [ ] 「予測変換を出す最小の文字数」だけ変えて「変更した項目だけ」を ON → 親の「予測変換」も (既定のままでも) 出る
- [ ] 「変更した項目だけ」ON のまま検索欄に「句読点」→ 変えた項目のうち一致するものだけ。一致が無ければ「変更した項目に一致する設定はありません」。何も変えていないとき ON → 「既定から変えた設定はありません」
- [ ] 「変更した項目だけ」ON で出ている行のスイッチを既定の値へ戻す → ● だけ消え、行はその場に残る。チェックボックスを切り替え直すと消える
- [ ] 設定タブを開いたまま、入力メニューで「変換後も続けて入力できる」を切り替える → 2 秒ほどで ● が付く / 消える
- [ ] VoiceOver: 変えた項目のスイッチで「ライブ変換、既定から変更、スイッチ、オフ」のように読む。既定のままの項目は「既定から変更」を読まない。● 自体は読まない。チェックボックスは「変更した項目だけ (1)」と読み、ヘルプも読める
- [ ] ● にマウスを乗せると「既定から変更」と出る。ライト / ダーク・アクセントカラーを変えても ● が見える (アクセントカラーに付いてくる)
- [ ] 子の項目 (字下げした行) でも ● が名前の左に収まり、名前と重ならず、カードの左端で欠けない。窓を最小 (780×480) にしても崩れない
- [ ] 左の列: 検索欄・「変更した項目だけ (n)」・グループの一覧が重ならず、⌘F で検索欄に移る (今までどおり)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `config.json` の形式、本体との約束 (ABI の版) を変えないと満たせないと分かったら止める (今回は変えていない。JSON に欄を足すだけ)。
- 変更が IME の入力経路 (`mac/Sources/MeltypeIME`) に及ぶと分かったら止める (今回は及ばない。IME はこの JSON の「候補の意味を表示」の `value` だけを読み、鍵を足しても読み方は変わらない)。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/105-settings-changed-mark。req/100-dictionary-paste-drop の上)。C# はクラウドでビルド・テストできず CI で確かめる。Swift はクラウドでビルドできず、コンパイル・self-test・実機は**未確認**。
