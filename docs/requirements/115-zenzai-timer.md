---
title: Zenzai の設定の見張りを、データフォルダーの変更の知らせで拾い、タイマーに許容幅を付けて間隔を延ばす
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 O16)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧 docs/UX_IMPROVEMENTS_2026-12-16.md の O16
scope: swift
---

# 115 Zenzai の設定の見張り (2 秒ごとのタイマー) を軽くする

## 背景 (誰が、何に困っているか)
- 改善案 O16: 打っていない間の電池。
- 今の挙動 (コードを読んだ結果。実機では見ていない): `mac/Sources/MeltypeIME/ZenzaiModel.swift` の `start()` は、IME の起動から終わりまで、許容幅の無い 2 秒ごとのタイマーで起き、設定 (config.json) の Zenzai を読む。Zenzai は既定 OFF なので、ほとんどの人には仕事が無いのに 2 秒ごとに起きる。

## 今の動き (既に分かっていること)
- 関係する場所: `mac/Sources/MeltypeIME/ZenzaiModel.swift` (`start()`)、新しく `mac/Sources/MeltypeIME/ZenzaiPollTiming.swift`、self-test は `mac/Sources/MeltypeIME/IMESelfTest.swift`。
- config.json は別のプロセス (「Meltype 辞書」の設定タブ) も書く。書き方は Meltype.Core の `SafeFile.WriteAllBytes` (`config.json.<GUID>.tmp` に書いてから `File.Move(..., overwrite: true)` で置き換える。設定タブ・用語集の分野・IME の `setZenzaiEnabled` はどれも `Settings.Save` を通る)。置き換えるとファイルの実体 (inode) が変わるので、ファイルを見張ると 1 回目の置き換えで見失う。だからファイルではなく、置き場所のデータフォルダーを見る。
- 本体の `ConfigFileWatch` (`src/Meltype.Core/Config/SharedSettings.cs`) は config.json を 0.5 秒に 1 回までしか調べず、その間は前に読んだ値を返す。知らせを受けてすぐ読むと書き換える前の値が返ることがあるので、知らせから 0.5 秒より長く待ってから読む。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (Mac 版のフォーク側の仕組み。クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. タイマーに許容幅 (tolerance) を付ける。
2. データフォルダー (config.json の置き場所) の変更を `DispatchSource` のファイルの見張り (`O_EVTONLY` で開いたフォルダー、`.write` `.delete` `.rename`) で拾い、落ち着いてから (最後の知らせから 0.75 秒、続けて届いても最初の知らせから 3 秒まで) 1 回だけ、今までのタイマーと同じ処理 (設定を読んで poll、準備ができていれば `warmUpZenzaiIfIdle`) をする。
3. タイマーは保険にする: 見張りがあり Zenzai が OFF の間は 30 秒ごと (許容幅 6 秒)。Zenzai が ON の間と、見張りが作れない・フォルダーが消えた・名前が変わった間は今までどおり 2 秒ごと (許容幅 0.5 秒)。見張りが作れなかったときは、タイマーのたびに作り直しを試す。
4. 今の振る舞いは変えない: ON にしたら数秒で取得が始まる (知らせで約 0.75 秒。見張りが作れないときは今までどおり 2.5 秒以内。見張りがあるのに知らせを取りこぼしたときだけ、保険のタイマーで最大 36 秒)。準備ができたら入力の無いときに先読み (ON の間は 2 秒ごとのまま)。OFF にしたときの中止・一時ファイル消しは今までどおり `poll(enabled:)` が行う。
5. 間隔・許容幅の決め方 (`ZenzaiPollTiming.timing`) と知らせのまとめ方 (`ZenzaiWatchCoalescer`) を純粋な関数に分け、self-test を足す。

## 非目標 (今回はやらない)
- Zenzai が ON の間の間隔を延ばす (先読みが済んだかは変換エンジン `Converter.swift` の中にあり、変換の経路に触れないため)。
- Zenzai の再開・読み込みの流れ (直った落ちる件 K109 の周り)、変換の経路、`InputController.swift`、モデルの取得の通信のやり方、設定ファイルの形式。
- 知らせがどのファイルの変更かの区別 (フォルダーの見張りでは分からない。学習データの保存でも poll するが、poll は軽く、打っている間は CPU がもともと起きている)。
- 辞書アプリの 1.5 秒ごとの読み直し (改善案 O17。別の要件)。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] self-test: `Meltype --self-test` に群「Zenzai の設定の見張り」(`IMESelfTest.checkZenzaiPollTiming`) を足し、全件通る。要点: ON・見張り無しは 2 秒 / OFF で見張りありは長い間隔 / どれも許容幅 (間隔の 1 割以上) / 1 回の知らせ・保存 1 回分の 2 つの知らせ・続けて届く知らせは 1 回の poll / 間の空いた 2 回は 2 回 / 途切れなく届いても上限の時間に 1 回で、最後の知らせの後にも poll する / 期限より早い呼び出しでは poll しない。**Mac で確かめる (未確認。クラウドでは Swift をビルドできない)。**
- [ ] `mac/build.sh` が警告を増やさずに通る。**Mac で確かめる (未確認)。**
- [ ] `Meltype --zenzai-self-test` が今までどおり通る (`poll(enabled:)` は変えていない)。**Mac で確かめる (未確認)。**
- [ ] Core (C#) は変えないので、Core のテストと正解表は変わらない (この変更では流していない)。
- [ ] 別エージェントの査読で指摘が無い。

## 電池の効き目の測り方 (Mac。未確認)
1. Zenzai を OFF のまま (既定)、Meltype を入力ソースにして、何も打たずに 5 分置く。
2. アクティビティモニタの「エネルギー」タブで Meltype の「エネルギー影響」と「App Nap」の欄を、変更の前の版と比べる。
3. Instruments の「System Trace」(または `sudo powermetrics --samplers tasks -i 10000 -n 6`) で、Meltype の起床回数 (Idle Wake Ups) を比べる。前の版はおよそ 0.5 回/秒 (2 秒ごと) が下限、変更後は 30 秒ごと (許容幅でほかの起床とまとまる) になるはず。
4. 結果を PR と `docs/AGENT_STATE.md` に書く。測るまでは「未確認」とする。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] `mac/build.sh` が通り、`Meltype --self-test` の「Zenzai の設定の見張り」が全件 PASS
- [x] `Meltype --zenzai-self-test` が今までどおり PASS — 2026-12-22 AI が計測で確認 (main 2c4f1ae と同じコード)。PASS 52 / FAIL 0
- [ ] Zenzai OFF のまま「Meltype 辞書」の設定タブで Zenzai を ON にする → 数秒 (1 秒ほど) で設定タブの表示が「取得中」(既にモデルがあれば「確認中」→「準備完了」) になる
- [ ] 取得の途中で OFF にする → 取得が止まり、データフォルダーの `models/` に `download.*.part` が残らない
- [ ] 準備ができたあと、何も打たずに数秒待ってから TextEdit で打つ → 最初のキーで待たされない (先読みが効いている)
- [ ] OFF → ON に戻す → 取り直さずに「準備完了」の表示に戻る
- [ ] データフォルダー (`~/Library/Application Support/Meltype`) を Finder で別の名前にしてから元に戻す → その後も設定タブで ON / OFF が数秒で効く (見張りの作り直し。2 秒ごとに戻る)
- [ ] 上の「電池の効き目の測り方」で、OFF のまま置いたときの起床回数が減っている

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 実機で、ON / OFF の切り替えが今より遅れる・拾えないことがあれば、見張りをやめて、許容幅だけを付けた 2 秒ごとのタイマーに戻す。
- 変更が `poll(enabled:)` の中身・再開と読み込み (K109)・変換の経路・`InputController.swift`・通信・設定ファイルの形式に及ぶなら止める。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/115-zenzai-timer)。Swift はクラウドでビルドできず、コンパイル・self-test・実機・電池の効き目は**未確認**。まとめ方の流れは、同じ計算を Python に写して self-test と同じ並びで確かめた (1 回の知らせ → 1.75 秒に 1 回、0.5 秒ごとに 10 秒続く知らせ → 3・6・9・10.75 秒の 4 回)。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
