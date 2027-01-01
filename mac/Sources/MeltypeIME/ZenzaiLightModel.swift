// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation
import os

/// 設定の「Zenzai」が OFF のとき (と、Zenzai のモデルを用意できていないとき) に使う、アプリに同梱した軽い変換モデル (約 20 MB。要件 201)。
/// 通信はしない。ファイルへは何も書かない。動かしてみて遅ければ自分で休み、続けば IME を起動し直すまで使わない (そのあいだは、モデルなしの今までの変換)。
/// メインスレッドだけで触る (検査だけ裏で行う)。
final class ZenzaiLightModel {
    /// zenz-v3.2-xsmall (Miwa Keita。CC BY-SA 4.0)。配布元のファイルのまま (mac/Resources/zenzai-light/NOTICE.txt)。
    static let fileName = "zenz-v3.2-xsmall-Q5_K_M.gguf"
    static let size: Int64 = 20_970_304
    static let sha256 = "00c64b3d318045a708d0cad5434faccab10f5481a49e6362864551fd0995fa58"
    /// 隠し設定。`defaults write io.github.yksr-melt.inputmethod.Meltype MeltypeLightModel -bool false` で使わない (IME を起動し直すと効く)。
    static let defaultsKey = "MeltypeLightModel"
    /// 遅いキーと数える時間 (秒)。利用者が選んで ON にする Zenzai (0.3 秒) より短くする。
    static let slowSeconds = 0.1

    static let shared = ZenzaiLightModel(url: bundledURL, isBlocked: {
        // Zenzai が遅くて休んでいるあいだは、使わない: モデルを載せ替えると、戻すときにまた読み込みで待たせる。
        // Zenzai の速さを確かめているあいだ (要件 195) も使わない: 載せ替えの時間が混ざると、速い Mac でも遅いと決まる
        ZenzaiModel.shared.isTrying || NativeCore.shared.zenzaiEnabled && ZenzaiModel.shared.suspension == .slow
    })

    static var bundledURL: URL? {
        Bundle.main.resourceURL?.appendingPathComponent("zenzai-light", isDirectory: true).appendingPathComponent(fileName)
    }

    private static let logger = Logger(subsystem: "io.github.yksr-melt.inputmethod.Meltype", category: "zenzai")

    let url: URL?
    private let isBlocked: () -> Bool
    /// 使う・使わないが変わったとき (本体に知らせる)。
    var onActiveChange: ((Bool) -> Void)?
    var overload: ZenzaiOverloadGuard
    /// 今の変換に使うか。refresh だけが変える (本体に知らせた値と、変換エンジンが使う値をそろえるため)。
    private(set) var isActive = false
    private var isReady = false
    private var isStopped = false
    private var restUntil: DispatchTime?

    /// slowSeconds: 計測では、休ませない値 (.infinity) を渡す。
    init(url: URL?, slowSeconds: TimeInterval = ZenzaiLightModel.slowSeconds, isBlocked: @escaping () -> Bool = { false }) {
        overload = ZenzaiOverloadGuard(limit: slowSeconds)
        self.url = url
        self.isBlocked = isBlocked
    }

    static func isEnabled(_ defaults: UserDefaults = .standard) -> Bool { defaults.object(forKey: defaultsKey) as? Bool ?? true }

    /// ファイルを確かめて、使えるようにする。done は、確かめ終わったときにメインスレッドで呼ぶ。
    func start(size: Int64 = ZenzaiLightModel.size, sha256: String = ZenzaiLightModel.sha256, done: (() -> Void)? = nil) {
        guard let url else { done?(); return }
        DispatchQueue.global(qos: .utility).async {
            let attributes = try? FileManager.default.attributesOfItem(atPath: url.path)
            let fits = attributes?[.type] as? FileAttributeType == .typeRegular && (attributes?[.size] as? NSNumber)?.int64Value == size
                && Updater.sha256(of: url) == sha256
            DispatchQueue.main.async {
                if !fits { Self.logger.error("同梱の軽いモデルが無いか、中身が合わないので使いません") }
                self.isReady = fits
                self.refresh()
                done?()
            }
        }
    }

    /// 使うかを決め直し、変わっていれば知らせる。キーを処理する前に毎回呼ぶ。
    func refresh() {
        if let until = restUntil, DispatchTime.now() >= until { restUntil = nil }
        let next = isReady && !isStopped && restUntil == nil && !isBlocked()
        guard next != isActive else { return }
        isActive = next
        onActiveChange?(next)
    }

    /// 遅いので、しばらく使わない。
    func rest(for seconds: TimeInterval) {
        Self.logger.info("軽いモデルの変換が遅いので、\(Int(seconds), privacy: .public) 秒休みます")
        restUntil = .now() + seconds
        refresh()
    }

    /// IME を起動し直すまで使わない。
    func stop(reason: String) {
        Self.logger.error("軽いモデルを使うのをやめます: \(reason, privacy: .public)")
        isStopped = true
        refresh()
    }
}
