// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// Zenzai の設定の見張り (ZenzaiModel.start) の間隔と許容幅の決め方 (要件 115)。純粋な計算だけ (時計・ファイル・タイマーに触らない)。
/// 設定 (config.json) は別のプロセス (「Meltype 辞書」の設定タブ) が書くので、IME はデータフォルダーの変更の知らせ (DispatchSource) で拾い、
/// タイマーはその保険にする。知らせを受けられないとき (フォルダーが無い・開けない) は、今までどおり 2 秒ごとに見る。
enum ZenzaiPollTiming {
    /// 今までの間隔 (2 秒)。Zenzai が ON の間 (取得・検査・入力の無いときの先読みを待つ) と、知らせを受けられないときに使う。
    static let fastInterval: TimeInterval = 2
    /// 2 秒の許容幅。起き上がりをほかのタイマーとまとめられるようにする (遅れても 2.5 秒。「ON にしたら数秒で取得が始まる」は変わらない)。
    static let fastTolerance: TimeInterval = 0.5
    /// 知らせを受けられて、Zenzai が OFF のときの保険の間隔。知らせを取りこぼしたときだけ効く。
    static let slowInterval: TimeInterval = 30
    static let slowTolerance: TimeInterval = 6

    /// 次のタイマーの間隔と許容幅。enabled は最後に見た設定 (Zenzai が ON か)、watching はデータフォルダーの知らせを受けているか。
    static func timing(enabled: Bool, watching: Bool) -> (interval: TimeInterval, tolerance: TimeInterval) {
        if enabled || !watching { return (fastInterval, fastTolerance) }
        return (slowInterval, slowTolerance)
    }
}

/// データフォルダーの変更の知らせのまとめ方 (要件 115)。続けて何度届いても、落ち着いてから 1 回だけ poll する。純粋な計算だけ。
/// 時刻は単調な時計の秒 (呼ぶ側は DispatchTime の uptime を渡す)。
/// config.json は一時ファイルに書いてから置き換える (Meltype.Core の SafeFile.WriteAllBytes) ので、1 回の保存で知らせが 2 回 (作る・置き換える) 届く。
/// 学習データなど、同じフォルダーのほかのファイルの保存でも届く (どのファイルかは分からない。poll は軽いので、区別しない)。
struct ZenzaiWatchCoalescer {
    /// 最後の知らせから poll までの待ち。本体 (Meltype.Core の ConfigFileWatch) は config.json を 0.5 秒に 1 回までしか調べず、
    /// その間は前に読んだ値を返すので、0.5 秒より長く待つ (すぐ読むと、書き換える前の値が返ることがある)。
    static let settle: TimeInterval = 0.75
    /// 知らせが続いても (打っている間の学習データの保存など)、最初の知らせからこれ以上は待たずに 1 回 poll する。
    static let maxWait: TimeInterval = 3
    /// 時計の誤差 (DispatchQueue.asyncAfter の起き上がりと、ここに渡す時刻のずれ) の分だけ、期限の少し前でも poll してよい。
    static let slack: TimeInterval = 0.01

    private var first: TimeInterval?
    private var last: TimeInterval?

    /// 次に fire を呼ぶ時刻 (まとめている知らせが無ければ nil)。
    var deadline: TimeInterval? {
        guard let first, let last else { return nil }
        return min(first + Self.maxWait, last + Self.settle)
    }

    /// 知らせが届いた。次に fire を呼ぶ時刻を返す。
    mutating func note(at now: TimeInterval) -> TimeInterval {
        if first == nil { first = now }
        last = max(last ?? now, now)
        return deadline ?? now + Self.settle
    }

    /// 期限に呼ぶ。poll するなら poll が true。next は次に fire を呼ぶ時刻 (無ければ nil)。
    /// 期限より早ければ poll せず、同じ期限を返す。maxWait で打ち切ったとき、最後の知らせから settle たっていなければ、
    /// その知らせのためにもう 1 回待つ (最後の書き込みを読み落とさない)。
    mutating func fire(at now: TimeInterval) -> (poll: Bool, next: TimeInterval?) {
        guard let deadline else { return (false, nil) }
        guard now + Self.slack >= deadline else { return (false, deadline) }
        if let last, now + Self.slack < last + Self.settle {
            first = now
            return (true, self.deadline)
        }
        first = nil
        last = nil
        return (true, nil)
    }
}
