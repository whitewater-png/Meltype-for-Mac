// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// 増えた行を光らせられる一覧の行 (要件 107)。背景・選択の色の上、文字 (セルの view。この view の子) の下に、濃さ flashLevel の色を重ねる。
/// 行の view は NSTableView が使い回すので、濃さは行を出すたびに RowFlasher が語から決め直す (この view に語は覚えさせない)。
final class FlashRowView: NSTableRowView {
    static let identifier = NSUserInterfaceItemIdentifier("FlashRow")

    /// 使い回しの行の view を出す (無ければ作る)。NSTableViewDelegate の rowViewForRow から呼ぶ。
    static func make(in tableView: NSTableView) -> FlashRowView {
        if let reused = tableView.makeView(withIdentifier: identifier, owner: nil) as? FlashRowView { return reused }
        let rowView = FlashRowView()
        rowView.identifier = identifier
        return rowView
    }

    /// 0 = 光らない、1 = いちばん濃い。
    var flashLevel: Double = 0 {
        didSet { if flashLevel != oldValue { needsDisplay = true } }
    }

    override func prepareForReuse() {
        super.prepareForReuse()
        flashLevel = 0
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        guard flashLevel > 0 else { return }
        // 選んでいる行は、強調中 (一覧にキーボードの操作先がある) ならアクセントカラーで塗られていて、同じ色を重ねても見えないので白を重ねる
        let base: NSColor = isSelected && isEmphasized ? .white : .controlAccentColor
        base.withAlphaComponent(CGFloat(RowFlash.peakOpacity * min(1, flashLevel))).setFill()
        NSBezierPath(rect: bounds).fill()
    }
}

/// 一覧で増えた行を、背景の色で 0.6 秒ほど光らせて薄くしていく (要件 107)。メインスレッドだけで使う。
/// 光らせる語を覚え、時計の 1 刻みごとに、今の一覧の画面に出ている行のうちその語の行だけに濃さを渡す
/// (並べ替え・検索で行が動いても、行の view が使い回されても取り違えない。RowFlash.rows)。
/// シート (登録のシートが閉じる途中など) が付いている間は時計を動かさずに待ち (濃いまま)、シートが閉じてから薄くしていく。
/// macOS の「視差効果を減らす」が ON なら光らせない。
final class RowFlasher<Key: Hashable> {
    private weak var tableView: NSTableView?
    private let window: () -> NSWindow?
    private let rowCount: () -> Int
    private let key: (Int) -> Key?
    private var state = RowFlashState<Key>()
    private var timer: Timer?
    /// flash のたびに進める (前の flash のシート待ちの見直しを、新しい flash で止めるため)。
    private var generation = 0

    /// window: シートを確かめる窓 (タブを切り替えると view.window が nil になるので、関数で渡す)。rowCount・key: 今の一覧 (検索・並べ替えの後) の行の数と、行の番号 → 語。
    init(tableView: NSTableView, window: @escaping () -> NSWindow?, rowCount: @escaping () -> Int, key: @escaping (Int) -> Key?) {
        self.tableView = tableView
        self.window = window
        self.rowCount = rowCount
        self.key = key
    }

    deinit {
        timer?.invalidate()
    }

    /// 「視差効果を減らす」が ON か (IME のパネルの動き (要件 091) と同じ読み方)。
    private static var reduceMotion: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }

    private var now: TimeInterval { ProcessInfo.processInfo.systemUptime }

    /// 増えた語を光らせる (前の光りは止めて入れ替える)。画面に出ていない語は光らない。視差効果を減らすなら何もしない。
    func flash(_ keys: Set<Key>) {
        stopClock()
        generation &+= 1
        state.set(keys)
        if keys.isEmpty || Self.reduceMotion {
            state.clear()
            apply()
            return
        }
        apply()
        startWhenVisible()
    }

    /// 行の view を出したとき (スクロール・読み直し・使い回し) に、その行の濃さを決める。NSTableViewDelegate の didAdd から呼ぶ。
    func prepare(_ rowView: NSTableRowView, row: Int) {
        guard let rowView = rowView as? FlashRowView else { return }
        guard row >= 0, row < rowCount(), let rowKey = key(row) else {
            rowView.flashLevel = 0
            return
        }
        rowView.flashLevel = state.level(of: rowKey, at: now, reduceMotion: Self.reduceMotion)
    }

    // ---- 時計 ----

    /// シートが付いていなければ時計を動かす。付いていれば、閉じるまで 0.1 秒ごとに見直して待つ
    /// (シートが閉じた知らせを待つ形にすると、知らせの後に呼ばれたときに取りこぼして、ずっと待ってしまうため)。
    private func startWhenVisible() {
        if let window = window(), window.attachedSheet != nil {
            let current = generation
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { [weak self] in
                guard let self, self.generation == current, self.state.isWaiting else { return }
                self.startWhenVisible()
            }
            return
        }
        state.start(at: now)
        let timer = Timer(timeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in self?.tick() }
        // スクロールの間 (トラッキング) も進める
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    private func tick() {
        let time = now
        apply(at: time)
        guard state.isFinished(at: time) else { return }
        stopClock()
        state.clear()
        apply(at: time)
    }

    private func stopClock() {
        timer?.invalidate()
        timer = nil
    }

    /// 今ある行の view に濃さを渡す。画面に出ている光らせる語の行だけに濃さを渡し、ほかの行 (使い回された view を含む) は 0 に戻す。
    private func apply(at time: TimeInterval? = nil) {
        guard let tableView else { return }
        let level = state.level(at: time ?? now, reduceMotion: Self.reduceMotion)
        let shown = Range<Int>(tableView.rows(in: tableView.visibleRect)) ?? 0..<0
        let targets = level > 0 ? Set(RowFlash.rows(flashing: state.keys, shown: shown, rowCount: rowCount(), key: key)) : []
        tableView.enumerateAvailableRowViews { rowView, row in
            guard let rowView = rowView as? FlashRowView else { return }
            rowView.flashLevel = targets.contains(row) ? level : 0
        }
    }
}
