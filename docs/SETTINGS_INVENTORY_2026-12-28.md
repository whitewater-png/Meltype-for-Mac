# 設定の棚卸し (要件 174)

2026-12-28 に main (7cfd3126) のコードを読んで調べた。**製品のコードは変えていない。** 実機では動かしていない (未確認)。

## 結論
- **画面に出ているのに、コードのどこにも使われていない設定は無い** (43 項目)。名前で探した結果で、1 つずつ ON・OFF して確かめたわけではない。
- **画面に無い 33 項目は、今は消さない。** Windows 版と同じ `config.json` の形を使っていて、消すと、共通のコードと本家との差が広がる。Mac の画面には出ていないので、利用者の手間は減らない。
- 引き算をするなら、画面の 43 項目を減らすより、**よく使うものだけを先に見せて、残りを「詳しい設定」にまとめる**ほうが安全。値も動きも変わらない。やるかどうかは、リョウさんが決める。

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
| Mac でも効く | 4 | `Enabled` (Meltype 全体の ON・OFF)、`AppRules`・`AppKinds` (アプリ別の決まり)、`EnabledTermDomains` (専門用語集の分野) | `MeltypeSession` と `TermDomains` が読む。`Enabled` を OFF にする画面は無い (入力ソースを切り替えれば足りる)。分野は辞書アプリの別の画面で選ぶ。**アプリ別の決まりは、画面が無く `config.json` を手で書くしかない** |
| 保存の形の番号 | 1 | `SettingsVersion` | 古い設定の読み替えに使う |
| Windows 版のためのもの | 28 | `JapaneseKeyboardOnly`・`Mode`・`HankakuTogglesKeyboard`・`DirectModeAutoDetect`・`ConversionEngine`・`ShowModeIndicator`・`ShowModeIndicatorOnFocus`・`CompositionPlacement`・`CompositionSize`・`ShowNotifications`・`AutoUpdate`・`JapaneseThreshold`・`TypoEnabled`・`MaxPendingKeys`・`IdleFlushMs`・`MaxHoldMs`・`WelcomeShown`・`Profiles`・`ActiveProfile`・`SessionIdleMs`・`ContinueEnglishAfterSpace`・`LearningEnabled`・`FeedbackWindowMs`・`UseTsf`・`ImeTimeoutMs`・`PasteApps`・`ExcludeFullscreen`・`StopInGames` | 読むのは Windows 版の画面・常駐の部分と、Windows 版だけが作る `ScoreEngine`・`InputSession`。Mac では読む所が見つからなかった |

## リョウさんに決めてほしいこと
1. 画面の 43 項目を「よく使うもの」と「詳しい設定」に分けるか。
2. アプリ別の決まり (このアプリは英数から始める、など) を、画面で選べるようにするか。今は `config.json` を手で書くしかない。
3. AZIK (ローマ字の拡張入力) の表を同梱するか。ライセンスの判断が要るので、調べる前に確認する。
4. Zenzai の GPU を既定で ON にするかは、M1 8 GB の実機で測るまで保留 (引き継ぎ書のとおり)。
