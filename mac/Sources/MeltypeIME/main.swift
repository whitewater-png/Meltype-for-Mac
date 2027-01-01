// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Cocoa
import InputMethodKit

// `Meltype --register`: 入力ソースとして登録するだけで終わる (build.sh / install.sh が初めて入れたときに呼ぶ)。
// `--register-check` / `--register-add` / `--register-enable` は、--register が新しいプロセスで確かめる・登録する・
// 有効にするのに使う (Registration.swift)。`--unregister` は uninstall.sh が入力ソースを外すのに使う。
switch CommandLine.arguments.dropFirst().first {
case "--register": exit(InputSourceRegistration.register() ? 0 : 1)
case "--register-check": exit(InputSourceRegistration.check())
case "--register-add": exit(InputSourceRegistration.add())
case "--register-enable": exit(InputSourceRegistration.enable())
case "--unregister": exit(InputSourceRegistration.disable())
case "--self-test": exit(IMESelfTest.run { print($0) } ? 0 : 1)   // 純粋な関数の確認 (IMKServer・本体・通信・設定を使わない。IMESelfTest.swift)。失敗があれば終了コード 1
case "--bench": exit(Bench.run(arguments: Array(CommandLine.arguments.dropFirst(2))) ? 0 : 1)   // 変換の速度と正しさの計測 (IMKServer は立てない。Bench.swift)。変換の食い違いがあれば終了コード 1
case "--zenzai-self-test": exit(ZenzaiSelfTest.run(network: CommandLine.arguments.contains("--network")) ? 0 : 1)   // Zenzai のモデルの取得の 3 状態 (一時フォルダー。--network で本物の URL から 1 回だけ)
case "--convert-eval": exit(ConvertEval.run(CommandLine.arguments) ? 0 : 1)   // かな → 漢字の正解表を製品の経路で流し、第一候補の一致を出す (ConvertEval.swift。tools/ajimee-eval.py が呼ぶ)
case "--product-eval": exit(ProductEval.run(CommandLine.arguments) ? 0 : 1)   // 計測だけ (要件 060): 製品の経路 (Core のユーザー辞書と学習 + azooKey + Zenzai ON) で正解表を流す。一時フォルダーだけを使う (ProductEval.swift)
default: break
}

// Input Method Kit のサーバーを起動する。入力欄 (クライアント) ごとに MeltypeInputController が作られる。
let connectionName = Bundle.main.object(forInfoDictionaryKey: "InputMethodConnectionName") as? String ?? "Meltype_Connection"
guard let bundleIdentifier = Bundle.main.bundleIdentifier,
      let server = IMKServer(name: connectionName, bundleIdentifier: bundleIdentifier) else {
    NSLog("Meltype: IMKServer を起動できませんでした (Meltype.app から起動してください)")
    exit(1)
}

/// 格子の候補ウィンドウを作るときにも使う (main.swift の外から参照できるようにする)。
/// トップレベル関数から guard の束縛 (server) を直接つかむと、ほかのファイルから呼んだときに
/// 「closure captures 'server' before it is declared」になるため、モジュール全体で見える変数に入れる。
let candidatesServer: IMKServer = server

/// 変換の候補の一覧 (すべての入力欄で共有する)。1 行の候補バー。
/// 格子 (設定「Tab で候補を格子状に広げる」) は、macOS 26 の IMKit が IMKCandidatePanelType を無視して
/// 常に 1 行で描くため、IMKCandidates ではなく自前の NSPanel (GridCandidatePanel) で出す。
var candidatesWindow: IMKCandidates? = IMKCandidates(server: candidatesServer, panelType: kIMKSingleColumnScrollingCandidatePanel)

// 新しく入れた人か (データがまだ何も無いか) を、本体が何かを書く前に見る (要件 195)。
ZenzaiSetup.shared.prepare()

// 本体 (libMeltypeNative.dylib) を読み込み、漢字変換・英単語の判定の関数を登録しておく。
NativeCore.shared.initialize()

// まとめている学習の保存を、終了・スリープの前に書く (要件 166)。
LearningFlush.start()

// Zenzai (ニューラル変換) のモデル。設定が ON のときだけ、必要なら取得する (既定 OFF のあいだは通信しない)。
// 新しく入れた人では、同梱のモデルで速さを確かめてから ON にする。モデルが使えるかは、変わるたびに本体へ知らせる (要件 195)。
ZenzaiModel.shared.onUsableChange = {
    NativeCore.shared.setZenzaiAvailable($0)
    ZenzaiLightModel.shared.refresh()
}
ZenzaiModel.shared.onTryingChange = { ZenzaiLightModel.shared.refresh() }
ZenzaiSetup.shared.attach(to: ZenzaiModel.shared)
ZenzaiModel.shared.start()

// Zenzai を使わないときの、同梱の軽いモデル (要件 201)。確かめ終わったら、入力の無いときに先に読み込む (最初のキーで待たせない)。
if ZenzaiLightModel.isEnabled() {
    ZenzaiLightModel.shared.onActiveChange = { active in
        NativeCore.shared.setLightModelActive(active)
        guard active else { return }
        for seconds in [2.0, 5, 10, 20] {
            DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { MeltypeConverter.shared.warmUpZenzaiIfIdle() }
        }
    }
    ZenzaiLightModel.shared.start()
}

// 変換エンジンの辞書を、最初のキーより先に読んでおく (要件 167)。起動の処理が落ち着いてから 1 回だけ。先に打ち始めていれば何もしない。
DispatchQueue.main.asyncAfter(deadline: .now() + 1) { MeltypeConverter.shared.warmUpIfUnused() }

// 新しい版の確認 (既定 ON。起動 5 分後から、24 時間に 1 回。OFF のときは通信しない)。
UpdateManager.shared.start()

// 同じ Mac の補助アプリとの連携 (既定 OFF。OFF の間は何も受けず、何も送らない。文字は渡さない)。
CompanionBridge.shared.start()

NSApplication.shared.run()
