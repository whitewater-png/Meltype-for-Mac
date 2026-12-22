---
title: Mac のキー操作を 1 枚にまとめ、USAGE.md の頭で Windows 版の説明を含むと断る。Issue テンプレートに非公開の報告への導線・入れた方法と配列の欄・インストール用のテンプレートを足す
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 P2・P9)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の P2・P9
scope: docs
---

# 101 Mac 向けのキー操作の早見表と、Issue テンプレートの整理

## 背景 (誰が、何に困っているか)
- P2: `docs/USAGE.md` は本家 (Windows 版) の説明が主で、タスクトレイ (`docs/USAGE.md:7`)・`%LOCALAPPDATA%` (`:72`・`:83`)・Direct2D (`:127`) など Mac に無いものが並ぶ。README (`README.md:158`) は「Windows 版の項目も含みます」と断ってここへ案内しているが、USAGE.md の側には何も書いていない。Mac の操作 (F6〜F10・Ctrl の代わりのキー・Shift+Space・Tab の格子・ATOK スタイルのキー) は README・`mac/README.md`・USAGE.md の表に散らばっていて、1 か所で見渡せない。
- P9: `.github/ISSUE_TEMPLATE/config.yml` は `blank_issues_enabled: true` の 1 行だけで、脆弱性を非公開で報告する道が Issue の画面に出ない (SECURITY.md には書いてある)。`1-bug.yml` には入れた方法 (pkg / dmg / zip / Homebrew)・キーボードの配列 (JIS / US) の欄が無い。インストール・更新の問題を報告するテンプレートが無い。

## 今の動き (既に分かっていること)
- 関係する場所: `docs/USAGE.md`、`README.md:158`、`.github/ISSUE_TEMPLATE/config.yml`・`1-bug.yml`、`SECURITY.md` の「脆弱性・問題の報告」。
- アプリの「不具合の報告・提案…」は `1-bug.yml` を `os`・`version`・`environment` の欄に値を入れて開く (`src/Meltype.Core/Config/ProjectInfo.cs:37-39`)。この 3 つの id は変えない。
- GitHub の非公開の報告 (private vulnerability reporting) は、このリポジトリで有効 (2026-12-16 に `gh api repos/whitewater-png/Meltype-for-Mac/private-vulnerability-reporting` が `{"enabled":true}` を返した)。SECURITY.md もこの方法と URL `https://github.com/whitewater-png/Meltype-for-Mac/security/advisories/new` を案内しているので、`contact_links` は同じ URL にする (矛盾しない)。
- ラベルは `bug`・`enhancement` などがあり、`install` のようなインストール用のラベルは無い (2026-12-16 に `gh api .../labels` で確かめた)。インストールのテンプレートは `bug` を付け、題の頭で分ける。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (この Mac 版リポジトリの文書とテンプレート)。本家の文章は写していない。

## minimum の要件 (これだけは満たす)
1. `docs/USAGE.md` の頭に、本家 (Windows 版) の説明を含むことと、Mac のキー操作の早見表への案内を 1〜2 行で書く。
2. Mac のキー操作を 1 枚にまとめた `docs/USAGE_MAC.md` を作る。書く操作は、下の「根拠」のどれかで裏付けが取れたものだけ。内部の仕組みの話は書かない。
3. README の USAGE.md への案内 (`README.md:158`) を、早見表も案内する 1 行に直す (最小限)。
4. `config.yml` に `contact_links` で非公開の報告への導線を足す (SECURITY.md と同じ URL)。
5. `1-bug.yml` に「入れた方法」「キーボードの配列」の欄 (dropdown) を足す。既存の欄の id は変えない。冒頭の案内に、悪用できそうな問題は非公開の報告へ、インストールの問題は専用のテンプレートへ、と 1 行ずつ足す。
6. インストール・更新用のテンプレート `3-install.yml` を、既存と同じ issue forms の書き方で足す。

## 非目標 (今回はやらない)
- USAGE.md の本文の Windows 向けの記述を書き換える・Mac 版に作り直す (本家と共通の文書なので、頭の断り書きだけ)。
- `blank_issues_enabled` を false にする (空の Issue を閉じるかは人の判断)。
- 新しいラベル (`install` など) を作る (GitHub の設定。公開行為に近いので人が行う)。
- アプリの「不具合の報告・提案…」が開く URL に、入れた方法・配列を自動で入れる (`ProjectInfo.cs` のコードの変更になる)。

## 根拠 (USAGE_MAC.md に書いた操作ごとの file:line)
| 操作 | 根拠 |
| --- | --- |
| Space で変換 / 変換中は次の候補 | `CompositionController.cs:1240`・`:1725` |
| 入力中の Shift+Space (英字と判定した語もローマ字で変換) | `CompositionController.cs:1226` |
| 変換中の ↓ / ↑ (次 / 前の候補) | `CompositionController.cs:1726`・`:1729` |
| ← → で文節、変換中の Shift+← → で区切り | `CompositionController.cs:1732-1757`、`mac/README.md:171` |
| 変換中の 1〜9 で確定 | `CompositionController.cs:1680-1690`、`README.md:47` |
| 変換中の PageUp / PageDown (9 個ずつ) | `CompositionController.cs:1698-1710`、`README.md:47` |
| 予測候補の Tab / Shift+Tab | `CompositionController.cs:1317-1322`、`README.md:46` |
| Enter / Esc | `CompositionController.cs:1220`・`:1758`・`:1302`・`:1779`、`mac/README.md:171` |
| Shift+Enter (確定してアプリに渡す。設定で OFF) | `CompositionController.cs:1203`、`Settings.cs:223`、`mac/README.md:48` |
| BackSpace / Ctrl+H (Ctrl+H は変換ボックスが出ているときだけ) | `MeltypeSession.cs:453`・`:552`、`mac/README.md:174` |
| 変換中の fn+delete で学習を忘れる | `CompositionController.cs:1691-1697`、`InputController.swift:234-241`、`docs/USAGE.md:29` |
| Ctrl+Shift+A で登録画面 (変換ボックスが出ているとき) | `InputController.swift:201-213`、`QuickAddWord.swift:12-15`、`docs/USAGE.md:163` |
| F6〜F10 (F8 は半角カナ) | `KeyMapping.swift:115-119`、`CompositionController.cs:1332-1338`、`mac/README.md:172` |
| Ctrl+J / K / ; / L / ' (JIS は :) を変換ボックスが出ているとき F キーの代わりに | `MeltypeSession.cs:453-457`・`:545-554`、`KeyMapping.swift:120-122`、`mac/README.md:173` |
| F キーが明るさ・音量のときは fn を押しながら | `MacSettingsCatalog.cs:96`、`mac/README.md:300` |
| 確定した直後の F10 / F6 (約 3 秒以内・次のキーの前・読めないアプリでは効かない) | `MeltypeSession.cs:480-488`・`:537-543`、`MacSettingsCatalog.cs:96`、`README.md:53` |
| 選んで Shift+Space の再変換 (Esc 2 回で戻る・ローマ字の文は日本語の所だけ・「あ」のときだけ) | `InputController.swift:215-232`、`README.md:55` |
| JIS の英数 / かなキー | `InputController.swift:165-181`、`mac/README.md:177` |
| Caps Lock・入力メニューで切り替え (US 配列はこの 2 つ。効かないときは入力メニュー) | `InputController.swift:266-279`、`mac/README.md:178` |
| 設定「Tab で変換」(既定 OFF) | `CompositionController.cs:1323-1327`・`:1767-1772`、`Settings.cs:231`、`mac/README.md:47` |
| 設定「Tab で候補を格子状に広げる」(既定 OFF。Tab / Shift+Tab・矢印・Enter・クリックで確定) | `CompositionController.cs:1711-1714`・`:1767-1772`、`Settings.cs:246-249`、`GridCandidatePanel.swift:149-159`、`InputController.swift:899-907` |
| 設定「ATOK スタイルのキー操作」(既定 OFF) | `CompositionController.cs:1716-1724`・`:1339-1343`、`MeltypeSession.cs:459-464`、`Settings.cs:225-227`、`mac/README.md:175` |
| 設定「確定した直後の語を Ctrl+' / Ctrl+J で直す」と Ctrl+Z (既定 OFF) | `MeltypeSession.cs:489-495`・`:537-543`、`Settings.cs:251-253`、`docs/USAGE.md:39` |

(`CompositionController.cs`・`MeltypeSession.cs` は `src/Meltype.Core/Composition/`、`Settings.cs`・`MacSettingsCatalog.cs` は `src/Meltype.Core/Config/`、Swift は `mac/Sources/MeltypeIME/`。行番号は main の be7db97 の時点。`docs/USAGE.md` の行番号は頭の断り書きを足す前のもの)

裏付けが取れず書かなかったもの: なし (案に挙がった操作はすべて裏付けが取れた)。半角/全角キー・タスクトレイ・一時停止のキーなど Windows だけの操作は書いていない。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] 文書: `docs/USAGE.md` の 5 行目までに `USAGE_MAC.md` への案内と「Windows 版」の語がある (`sed -n 1,5p docs/USAGE.md | grep -c USAGE_MAC.md` が 1)。クラウドで確かめる
- [ ] 文書: `docs/USAGE_MAC.md` があり、上の「根拠」の表の操作だけを書いている (人と査読員の読み合わせ)
- [ ] 文書: `README.md` から `docs/USAGE_MAC.md` へのリンクがある (`grep -c 'docs/USAGE_MAC.md' README.md` が 1 以上)。クラウドで確かめる
- [ ] テンプレート: `.github/ISSUE_TEMPLATE/*.yml` が `python3 -c 'import yaml; yaml.safe_load(open(f))'` で全部読め、各フォームの id が重ならず、dropdown の選択肢が空でない。クラウドで確かめる
- [ ] テンプレート: `config.yml` の `contact_links[0].url` が SECURITY.md の URL と同じ (`grep -c 'security/advisories/new' SECURITY.md .github/ISSUE_TEMPLATE/config.yml`)。クラウドで確かめる
- [ ] テンプレート: `1-bug.yml` の id に `os`・`version`・`environment` が残り、`install`・`keyboard` が増えている。クラウドで確かめる
- [ ] 回帰なし: コードは変えないので、Core のテスト・正解表は変わらない (この変更では流していない)。`node tools/check-terms.mjs` のエラー 0
- [ ] GitHub 上の表示 (Issue の「New issue」で 3 つのテンプレートと非公開の報告の行が並ぶ・ドロップダウンが出る) は、main に入ったあとでないと見えない。人が確かめる (未確認)
- [ ] 別エージェントの査読で指摘が無い

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
文書の内容は、実機のキーで次を確かめると裏が取れる (コードを読んで書いたもので、この変更では実機で見ていない)。
- [ ] TextEdit: 変換ボックスが出ているときに Ctrl+J / K / ; / L / ' (JIS は Ctrl+:) → ひらがな / カタカナ / 半角カナ / 全角英数 / 半角英数
- [ ] TextEdit: 変換中に 1〜9 で候補が確定する。PageDown で 9 個先へ
- [ ] TextEdit: 変換ボックスが出ているときに Ctrl+Shift+A → 読みが入った登録画面が開く
- [ ] TextEdit: 設定「Tab で候補を格子状に広げる」ON で、変換中に Tab → 格子が出る。矢印で動き、Enter かクリックで確定する
- [ ] TextEdit: 設定「ATOK スタイルのキー操作」ON で、変換中の Ctrl+→ で最後の文節へ、入力中の Shift+↓ で先頭の 1 音だけ確定する
- [ ] US 配列のキーボード: Caps Lock で英数 ⇔ 日本語が切り替わる
- GitHub (main に入ったあと):
- [ ] 「New issue」の画面に「不具合の報告」「提案・要望」「インストール・更新の問題」と、「脆弱性・セキュリティの問題 (非公開で報告)」の行が並ぶ。後者を押すと非公開の報告の画面が開く — 2026-12-22 一部だけ確認。4 行が並ぶ ✓。脆弱性の行の先は開いていない (AI がブラウザーで GitHub の画面で)
- [ ] Issue のテンプレートを選ぶ画面で、セキュリティの報告の行が重なって 2 つ見えたら (GitHub が SECURITY.md・非公開の報告の設定から自動で出す行と、`config.yml` の `contact_links` の行)、`contact_links` を外すか判断する — 2026-12-22 一部だけ確認。2 つ見える。外すかはリョウさんの判断待ち (AI がブラウザーで GitHub の画面で)
- [ ] アプリの「不具合の報告・提案…」で開いた不具合の報告に、OS・版・実行環境が今までどおり入り、「入れた方法」「キーボードの配列」の欄が出る

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 書きたい操作の裏付けがコードにも Mac 向けの文書にも無いときは、その操作を書かない。
- テンプレートの変更で、アプリが入れる欄 (`os`・`version`・`environment`) の id を変えなければならなくなったら止める。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと変更 (ブランチ req/101-docs-mac-usage-issues)。文書とテンプレートだけ。YAML は python3 (PyYAML) で読めることと、id の重なりが無いことを確かめた。`node tools/check-terms.mjs` エラー 0。GitHub 上の表示・実機のキーは**未確認**。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
