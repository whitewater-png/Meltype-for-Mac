// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 登録・取り込み・貼り付け・ドロップで増えた一覧の行を、背景の色で短く光らせる決まり (要件 107)。画面 (AppKit) から切り離して、--self-test で確かめる。
/// 光らせる行は語 (鍵) で覚え、描くたびに「今の一覧で何行目か」を数え直す。だから並べ替え・検索の絞り込みで行が動いても取り違えず、
/// NSTableView が行の view を使い回しても、別の行が光らない (行の view には語を覚えさせない)。
/// macOS の「視差効果を減らす」が ON なら光らせない (IME のパネルの動き (要件 091 の PanelMotion) と同じ扱い)。
public enum RowFlash {
    /// 光ってから透明になるまでの長さ。
    public static let duration: TimeInterval = 0.6
    /// いちばん濃いときの色の不透明度 (アクセントカラーに掛ける。濃さ 1 のときこの値)。
    public static let peakOpacity: Double = 0.3

    /// 経過時間 → 濃さ (1 = いちばん濃い、0 = 透明)。視差効果を減らすなら常に 0 (光らせない)。
    /// 始めは濃さを保ち、なめらかに薄くなって duration で透明になる (1 - smoothstep)。途中で濃くなることはない。
    /// 経過時間が負 (始める前) なら 1、NaN・無限・長さ 0 以下なら 0 (どんな値でも 0〜1 に収める)。
    public static func level(elapsed: TimeInterval, duration: TimeInterval = RowFlash.duration, reduceMotion: Bool) -> Double {
        guard !reduceMotion, duration > 0, !elapsed.isNaN, elapsed < duration else { return 0 }
        guard elapsed > 0 else { return 1 }
        let t = elapsed / duration
        return 1 - t * t * (3 - 2 * t)
    }

    /// 光らせる語 → 画面に出ている行のうち、光らせる行の番号 (昇順)。
    /// shown は画面に出ている行の範囲 (NSTableView.rows(in: visibleRect))、rowCount は今の一覧 (検索・並べ替えの後) の行の数、key は行の番号 → 語。
    /// 画面の外の行・一覧に無い語 (検索で隠れている) は数えない。範囲が一覧からはみ出していても、一覧の中だけを見る (画面に出ている行の数だけ調べる)。
    public static func rows<Key: Hashable>(flashing keys: Set<Key>, shown: Range<Int>, rowCount: Int, key: (Int) -> Key?) -> [Int] {
        guard !keys.isEmpty, rowCount > 0 else { return [] }
        return shown.clamped(to: 0..<rowCount).filter { row in
            guard let rowKey = key(row) else { return false }
            return keys.contains(rowKey)
        }
    }
}

/// 光らせている語と、光り始めた時刻 (単調に増える時計の秒。ProcessInfo.systemUptime)。
/// 光らせる語を決めてから時計を動かすまでは「待っている」(シートの下で行が隠れている間など)。待っている間は濃いまま。
public struct RowFlashState<Key: Hashable> {
    public private(set) var keys: Set<Key> = []
    private var startedAt: TimeInterval?

    public init() {}

    /// 光らせる語を入れ替える (前の光りは止める)。時計はまだ動かさない (start で動かす)。
    public mutating func set(_ keys: Set<Key>) {
        self.keys = keys
        startedAt = nil
    }

    /// 時計を動かす (行が見えるようになった時刻)。光らせる語が無ければ何もしない。
    public mutating func start(at now: TimeInterval) {
        guard !keys.isEmpty else { return }
        startedAt = now
    }

    /// 光りを止める。
    public mutating func clear() {
        keys = []
        startedAt = nil
    }

    /// 光らせる語を決めたが、時計をまだ動かしていない。
    public var isWaiting: Bool { !keys.isEmpty && startedAt == nil }

    /// 光り終えた (光らせる語が無い・時計を動かしてから duration 経った)。待っている間は false。
    public func isFinished(at now: TimeInterval) -> Bool {
        guard !keys.isEmpty else { return true }
        guard let startedAt else { return false }
        return now - startedAt >= RowFlash.duration
    }

    /// 光らせる語の今の濃さ。待っている間は 1 (視差効果を減らすなら 0)。
    public func level(at now: TimeInterval, reduceMotion: Bool) -> Double {
        guard !keys.isEmpty else { return 0 }
        guard let startedAt else { return reduceMotion ? 0 : 1 }
        return RowFlash.level(elapsed: now - startedAt, reduceMotion: reduceMotion)
    }

    /// 1 つの語の今の濃さ (光らせる語でなければ 0)。
    public func level(of key: Key, at now: TimeInterval, reduceMotion: Bool) -> Double {
        keys.contains(key) ? level(at: now, reduceMotion: reduceMotion) : 0
    }
}
