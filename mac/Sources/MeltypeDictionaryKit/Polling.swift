// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

// 「Meltype 辞書」の 1.5 秒ごとの読み直しを軽くする決まり (要件 100 O17)。
// 読み直すのは選んでいるタブだけ (選んでいないタブは、選ばれたときに読み直す)。設定タブは config.json の印が変わったときだけ読み直す。

/// 読み直すタブを決める。
public enum TabPolling {
    /// 1.5 秒ごと・アプリが前に出たときに読み直すタブの位置。窓が見えていて、選んでいるタブが範囲の中なら、そのタブだけ。
    public static func tabsToPoll(selected: Int, count: Int, windowVisible: Bool) -> [Int] {
        guard windowVisible, (0..<count).contains(selected) else { return [] }
        return [selected]
    }
}

/// ファイルが書き換わったかを見分ける印 (更新時刻・大きさ・ファイルの番号)。中身は読まないので軽い。
/// 本体は設定を書くとき、別のファイルに書いてから置き換えることがある (そのときはファイルの番号が変わる)。
public struct FileStamp: Equatable {
    public let modified: Date?
    public let size: UInt64
    public let fileNumber: UInt64

    public init(modified: Date?, size: UInt64, fileNumber: UInt64) {
        self.modified = modified
        self.size = size
        self.fileNumber = fileNumber
    }

    /// path の印。無い・読めないときは nil (無いことも 1 つの状態として比べる)。
    public static func read(path: String) -> FileStamp? {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: path) else { return nil }
        return FileStamp(modified: attributes[.modificationDate] as? Date,
                         size: (attributes[.size] as? NSNumber)?.uint64Value ?? 0,
                         fileNumber: (attributes[.systemFileNumber] as? NSNumber)?.uint64Value ?? 0)
    }
}

/// ファイルの印を覚えて、前と変わったときだけ読み直させる。
public struct FileChangeWatch {
    private var last: FileStamp?
    private var known = false

    public init() {}

    /// 今の印を渡す。初めて・前と違うときは true を返し、今の印を覚える (同じなら false)。
    public mutating func changed(_ current: FileStamp?) -> Bool {
        if known && current == last { return false }
        last = current
        known = true
        return true
    }

    /// 次の changed を必ず true にする (読み直しで反映しきれなかった項目があるとき。印が同じでも、次の確認でもう一度読む)。
    public mutating func invalidate() {
        known = false
    }
}
