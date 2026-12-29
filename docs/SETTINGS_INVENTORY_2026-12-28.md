# 設定の棚卸し (要件 174)

2026-12-28 に main (7cfd3126) のコードを読んで調べた。**製品のコードは変えていない。** 実機では動かしていない (未確認)。

## 結論
- **画面に出ているのに、コードのどこにも使われていない設定は無い** (43 項目)。名前で探した結果で、1 つずつ ON・OFF して確かめたわけではない。
- **画面に無い 33 項目は、今は消さない。** Windows 版と同じ `config.json` の形を使っていて、消すと、共通のコードと本家との差が広がる。Mac の画面には出ていないので、利用者の手間は減らない。
- 引き算をするなら、画面の 43 項目を減らすより、**よく使うものだけを先に見せて、残りを「ほかの設定」にまとめる**ほうが安全。値も動きも変えずに作れる見込み。設定タブには今も、検索・「変更した項目だけ」・項目ごとの「詳しく」があるので、それで足りるなら要らない。画面 (Swift) の変更になる。やるかどうかは、リョウさんが決める。

## 画面に出ている 43 項目
| グループ | 数 | 項目 |
|---|---|---|
| 変換の基本 | 8 | ライブ変換、Zenzai、入力方式、カスタムローマ字表、予測変換、予測を出す文字数、↓ で予測を選ぶ、変換後も続けて入力 |
| 英語と日本語の判定 | 9 | 自動判定の強さ、一覧の語をかなで変換、英単語の後ろの名前、Space 2 回で日本語、英単語の前後に空白、文脈ごとの学習、確定後の直し、打ち間違いを直す、かな + w |
| キー操作 | 10 | ATOK スタイル、Tab で変換、Tab で格子、BackSpace で文節を消す、Shift+Enter、Esc で一段ずつ、Enter は見えているとおり、F9 / F10、変換直後の数字、Ctrl で直す |
| 記号・句読点 | 7 | 句読点、記号の幅、全角の記号、丸括弧、中括弧、z + 記号、/ を ・ に |
| 候補に出すもの | 5 | 英訳、計算、子音の略入力、クリップボード、意味 |
| 辞書 | 2 | 登録の提案、提案までの回数 |
| ログ | 2 | ファイルに書く、入力した文字を残す |

## 画面に無い 33 項目
| 分類 | 数 | 項目 | Mac での動き |
|---|---|---|---|
| Mac でも効く | 4 | `Enabled` (Meltype 全体の ON・OFF)、`AppRules`・`AppKinds` (アプリ別の決まり)、`EnabledTermDomains` (専門用語集の分野) | `MeltypeSession` と `TermDomains` が読む。`Enabled` を OFF にする画面は無い (入力ソースを切り替えれば足りる)。分野は辞書アプリの別の画面で選ぶ。**アプリ別の決まりは、画面が無く `config.json` を手で書くしかない。** `AppRules` は、Mac のアプリの識別名 (bundle ID) で書いた行だけが効く (既定の行は Windows のアプリ名)。`AppKinds` は、元にした種類 (コード・一般など) だけが効き (「最初は英数」は効かない見込み。下の 2)、アプリごとの判定の強さ・ライブ変換は Mac では読まれない |
| 保存の形の番号 | 1 | `SettingsVersion` | 古い設定の読み替えに使う |
| Windows 版のためのもの | 28 | `JapaneseKeyboardOnly`・`Mode`・`HankakuTogglesKeyboard`・`DirectModeAutoDetect`・`ConversionEngine`・`ShowModeIndicator`・`ShowModeIndicatorOnFocus`・`CompositionPlacement`・`CompositionSize`・`ShowNotifications`・`AutoUpdate`・`JapaneseThreshold`・`TypoEnabled`・`MaxPendingKeys`・`IdleFlushMs`・`MaxHoldMs`・`WelcomeShown`・`Profiles`・`ActiveProfile`・`SessionIdleMs`・`ContinueEnglishAfterSpace`・`LearningEnabled`・`FeedbackWindowMs`・`UseTsf`・`ImeTimeoutMs`・`PasteApps`・`ExcludeFullscreen`・`StopInGames` | 読むのは Windows 版の画面・常駐の部分と、Windows 版だけが作る `ScoreEngine`・`InputSession`。Mac では、読み込みのときに値を範囲に収めて保存し直すほかに、動きに使う所が見つからなかった |

## リョウさんに決めてほしいこと
1. 画面の 43 項目を「よく使うもの」と「ほかの設定」に分けるか。
2. アプリ別の決まり (このアプリでは Meltype を止める、コードとして扱う・一般として扱う) を、画面で選べるようにするか。今は `config.json` を手で書くしかない。
   - 「このアプリは英数から始める」は、Mac では今は効かない見込み (K75。未確認)。選べるようにするには、画面のほかに入力経路の変更が要る (要件 156 で見送った)。
   - アプリごとの判定の強さ・ライブ変換も、画面のほかに本体の変更が要る。
3. AZIK (ローマ字の拡張入力) の表を同梱するか。ライセンスと仕組みの調べは済んでいて (実際の表での確認はまだ。`docs/W9_ROMAJI_INVESTIGATION_2026-10-23.md`、`docs/W14_AZIK1021_2026-10-24.md`)、候補の表は GPL-2.0-or-later。同梱するなら、表記の追記と、「本家以外のコードを写さない」という決まりとの折り合いが要る。
4. Zenzai を既定で ON にするか。今は既定 OFF で、ON にすると Apple シリコンでは GPU で動く (GPU か CPU かはビルドで決まり、設定では選ばない)。M1・8 GB での速さは測っていない (K67)。既定 ON にすると、設定を保存したことのない人 (新しく入れた人など) に、約 74 MB のモデルの取得が起きる。OFF が保存されている人は、読み替えを足さない限り OFF のまま。引き継ぎ書には「Zenzai GPU 既定 ON は M1 8GB 実機計測完了まで保留」とあり、Zenzai そのものを指すと読んだ。
