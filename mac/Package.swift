// swift-tools-version:6.1
// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro
//
// Meltype の Mac 版 (Input Method Kit の IME)。ビルドとインストールは build.sh で行う。
// 漢字変換には azooKey の変換エンジン (AzooKeyKanaKanjiConverter, MIT License) を使う。
// 英語 / 日本語の判定などの本体は、C# の Meltype.Core を NativeAOT で libMeltypeNative.dylib にしたものを dlopen で読み込む。

import PackageDescription

// Zenzai (ニューラル変換) の推論の場所。trait はビルド時に決まる (設定では切り替えない)。
// Apple シリコンの Mac は GPU 版 (Zenzai。Metal)。Intel の Mac は GPU 版を確かめていないので CPU 版 (ZenzaiCPU) のまま (要件 065)。
// この判定は Package.swift を読むマシン (ビルドするマシン) の CPU で決まる (Apple シリコンで x86_64 向けに作っても GPU 版になる。build.sh はその場の CPU 向けにしか作らない)。
#if arch(x86_64)
let zenzaiTrait = "ZenzaiCPU"
#else
let zenzaiTrait = "Zenzai"
#endif

let package = Package(
    name: "MeltypeIME",
    // 最低 OS は 13.3 (前の版のまま)。azooKey の ZenzBackend.framework (Zenzai 用。起動時にリンクされる) の minos は 13.0 だが、
    // 13.0〜13.2 に下げて確かめる手段が無いので下げない (macOS 13 の Mac での動作そのものも未確認。要件 065)。Info.plist (2 つ)・pkg の Distribution・README と揃えること。
    platforms: [.macOS("13.3")],
    dependencies: [
        // main は API がよく変わるので、確かめたコミットに固定する (更新するときは Converter.swift も合わせて直す)。
        // 6da8174 から、推論は azooKey が配る ZenzBackend.framework (llama.cpp b4846 に Metal のパッチを当てたもの) になった。
        // 前の版の GPU 版は Metal の初期化で落ちたが、この版では落ちず、CPU 版と同じ正解数で約 2 倍速い (docs/ZENZAI_GPU_2026-12.md)。
        .package(url: "https://github.com/azooKey/AzooKeyKanaKanjiConverter", revision: "6da817432df43103904332a237a424a1ff015d14", traits: [.init(name: zenzaiTrait)]),
    ],
    targets: [
        .executableTarget(
            name: "MeltypeIME",
            dependencies: [
                .product(name: "KanaKanjiConverterModuleWithDefaultDictionary", package: "AzooKeyKanaKanjiConverter"),
                // Zenzai の状態ファイル (zenzai.json) の形を、辞書の管理画面と共有する (ZenzaiStatus)
                "MeltypeDictionaryKit",
                "MeltypeLook",
            ],
            path: "Sources/MeltypeIME",
            // azooKey を Zenzai 付きで使うと、公開される C++ のヘッダー (llama.cpp・marisa) を読むために必要 (azooKey 側の Package.swift と同じ設定)。
            swiftSettings: [.interoperabilityMode(.Cxx)],
            linkerSettings: [
                .linkedFramework("InputMethodKit"),
                .linkedFramework("Carbon"),
            ]
        ),
        // 「氷」の色の組 (要件 190)。IME のパネルと「Meltype 辞書」が同じ色を使うため、ここだけに置く (AppKit だけを使う)。
        .target(
            name: "MeltypeLook",
            path: "Sources/MeltypeLook"
        ),
        // 辞書の管理画面「Meltype 辞書」(MeltypeDictionary.app。build.sh が Meltype.app/Contents/Helpers に入れる) のロジック。
        // AppKit を使わない部分 (FFI・一覧の検索と並べ替え・元に戻す) をここに分け、`MeltypeDictionary --self-test` で確かめる。
        .target(
            name: "MeltypeDictionaryKit",
            path: "Sources/MeltypeDictionaryKit"
        ),
        // 辞書の管理画面 (AppKit)。IME (背面専用) のウインドウはキーボード入力を受けられないので、別のふつうのアプリにしている。
        .executableTarget(
            name: "MeltypeDictionary",
            dependencies: ["MeltypeDictionaryKit", "MeltypeLook"],
            path: "Sources/MeltypeDictionary",
            linkerSettings: [
                .linkedFramework("AppKit"),
            ]
        ),
    ],
    swiftLanguageVersions: [.v5]
)
