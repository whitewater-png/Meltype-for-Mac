// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import QuartzCore

/// 格子状 (5 列) の候補を出す自前のパネル。設定「Tab で候補を格子状に広げる」が ON のとき、変換中に Tab を押すと出る。
/// macOS 26 の IMKit は IMKCandidatePanelType を無視し、どの種別でも 1 行の候補バー (IMKUICandidateBarListView) で描く。
/// 右端の下向き三角 (IMKUICandidateArrowButton) を利用者が押したときだけ格子に広げるが、そのボタンを
/// performClick でプログラムから押すと IME が SIGTRAP で落ちる (実機の診断レポート)。なので格子は自前で描く。
/// キーは取らない (canBecomeKey = false)。キーは今までどおり IMK → MeltypeInputController に届き、
/// 選択の移動・確定は Core が決める。このパネルは Core の表示 (candidates / selectedIndex) を写すだけ。
final class GridCandidatePanel: NSPanel {
    /// セルが押されたときの候補の位置。InputController が candidateSelected の経路で確定する。
    var onSelect: ((Int) -> Void)?
    var onTrace: ((String) -> Void)?

    static let columns = 5
    static let cellHeight: CGFloat = 22
    private static let minCellWidth: CGFloat = 64
    private static let maxCellWidth: CGFloat = 120
    private static let inset: CGFloat = 4
    private static let cornerRadius: CGFloat = 6

    private let effect = NSVisualEffectView()
    private let gridView = GridCandidateView()
    private let maskImage = GridCandidatePanel.roundedMask()
    /// 出したときの左上 (画面座標)。中身が変わったときの置き直しに使う。
    private var topLeft: NSPoint?
    private var contentSize = NSSize(width: 100, height: 30)
    /// 出すときの短いフェード (要件 091)。消すときは今までどおりすぐ消す (確定の手応えを遅らせない)。
    private let fader = PanelFader()
    /// 前回の候補とマスの幅。選択を動かすだけ (候補が同じ) なら、全候補の幅を測り直さない (要件 091)。
    private var measuredCandidates: [String] = []
    private var measuredCellWidth: CGFloat = 0

    init() {
        super.init(contentRect: NSRect(x: 0, y: 0, width: 100, height: 30),
                   styleMask: [.borderless, .nonactivatingPanel],
                   backing: .buffered, defer: true)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = true
        // 候補をクリックで選ぶので、意味のパネル (AnnotationPanel) と違いマウスは受ける。キーは受けない。
        ignoresMouseEvents = false
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        // クリックしてもキーを奪わない (入力欄からフォーカスが離れない)。
        becomesKeyOnlyIfNeeded = true
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        // マウスを乗せたマスを薄く示すため (GridCandidateView の追跡領域)。キーは取らないまま。
        acceptsMouseMovedEvents = true

        effect.material = .popover
        effect.blendingMode = .behindWindow
        effect.state = .active
        effect.maskImage = maskImage
        gridView.onSelect = { [weak self] index in self?.onSelect?(index) }
        gridView.onTrace = { [weak self] message in self?.onTrace?(message) }
        effect.addSubview(gridView)
        contentView = effect
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    /// 候補と選択を差し替えて、大きさを合わせる。出し直しでも左上の位置は変えない (place で決めた位置に置き直す)。
    func update(candidates: [String], selected: Int) {
        let cellWidth: CGFloat
        if candidates == measuredCandidates, measuredCellWidth > 0 {
            cellWidth = measuredCellWidth
        } else {
            cellWidth = Self.cellWidth(for: candidates)
            measuredCandidates = candidates
            measuredCellWidth = cellWidth
        }
        let rows = max(1, (candidates.count + Self.columns - 1) / Self.columns)
        let gridSize = NSSize(width: cellWidth * CGFloat(Self.columns), height: Self.cellHeight * CGFloat(rows))
        contentSize = NSSize(width: gridSize.width + Self.inset * 2, height: gridSize.height + Self.inset * 2)
        gridView.frame = NSRect(origin: NSPoint(x: Self.inset, y: Self.inset), size: gridSize)
        gridView.update(candidates: candidates, selected: selected,
                        cellWidth: cellWidth, cellHeight: Self.cellHeight, columns: Self.columns,
                        animated: isVisible)
        if let topLeft { place(topLeft: topLeft) }
    }

    /// マスの幅: いちばん広い候補 + 余白 16pt を、64〜120pt に収める。
    static func cellWidth(for candidates: [String]) -> CGFloat {
        let font = GridCandidateView.font
        let widest = candidates.reduce(CGFloat(0)) { widest, text in
            max(widest, (text as NSString).size(withAttributes: [.font: font]).width)
        }
        return min(max(ceil(widest) + 16, minCellWidth), maxCellWidth)
    }

    /// 左上を point (画面座標。候補バーの左上) に合わせて出す。下に伸ばし、画面からはみ出す分は上へ寄せる。
    func place(topLeft point: NSPoint) {
        topLeft = point
        let size = contentSize
        let center = NSPoint(x: point.x + size.width / 2, y: point.y - size.height / 2)
        let screen = NSScreen.screens.first { $0.frame.contains(center) } ?? NSScreen.main
        let area = screen?.visibleFrame ?? NSRect(origin: point, size: size)
        // 下に伸ばす。入らなければ候補バーの上端より上に伸ばし、それでも入らなければ画面の下端にそろえる。
        var y = point.y - size.height
        if y < area.minY { y = min(point.y, area.maxY - size.height) }
        if y < area.minY { y = area.minY }
        var x = point.x
        if size.width <= area.width {
            x = min(max(x, area.minX), area.maxX - size.width)
        }
        // Spotlight (macOS 27) は layer 23 にあり、候補ウィンドウの既定のレベル (3) より上に来る。
        // 意味のパネルと同じく .popUpMenu (101) を下限にして、格子が裏に隠れないようにする。
        level = NSWindow.Level(rawValue: max(level.rawValue, NSWindow.Level.popUpMenu.rawValue))
        setFrame(NSRect(origin: NSPoint(x: x, y: y), size: size), display: true)
        invalidateShadow()
        fader.show(self)
    }

    func hide() {
        topLeft = nil
        gridView.clearHover()
        if isVisible { fader.hide(self, animated: false) }
    }

    /// 角丸の画像 (NSVisualEffectView.maskImage 用。角だけ固定して中は引き伸ばす)。
    private static func roundedMask() -> NSImage {
        let edge = cornerRadius * 2 + 1
        let image = NSImage(size: NSSize(width: edge, height: edge), flipped: false) { rect in
            NSColor.black.setFill()
            NSBezierPath(roundedRect: rect, xRadius: cornerRadius, yRadius: cornerRadius).fill()
            return true
        }
        image.capInsets = NSEdgeInsets(top: cornerRadius, left: cornerRadius, bottom: cornerRadius, right: cornerRadius)
        image.resizingMode = .stretch
        return image
    }
}

/// 格子の中身。座標は左上が原点 (isFlipped) なので、行は上から数える。
/// 選択中のマスは青系の角丸 (highlight。層で描き、選択が移ると隣のマスへすっと動く) + 白文字。フォントは本文と同じ 13pt。
/// マウスを乗せたマスは薄く塗る (クリックで確定する前に、どれを押すかが分かるように)。
/// 文字と薄い塗りは手前の textView が描く。クリックとマウスの動きはこのビューが受ける (hitTest で子のビューに渡さない)。
final class GridCandidateView: NSView {
    static let font = NSFont.systemFont(ofSize: 13)

    var onSelect: ((Int) -> Void)?
    /// 診断用 (クリックが届いたか)。
    var onTrace: ((String) -> Void)?

    private let highlight = GridHighlightView()
    private let textView = GridCandidateTextView()
    private var trackingArea: NSTrackingArea?
    /// 前に選択が移った時刻 (動かしても、すぐ置いても更新する)。
    /// キーリピートで移動が動きより早く続く間はすぐ置き、止まった後の最初の 1 回だけ動かす (遅れたり、ガタついたりしないように)。
    private var lastMoveTime: CFTimeInterval = 0

    private var candidates: [String] = []
    private var selected = 0
    private var hovered: Int?
    private var cellWidth: CGFloat = 64
    private var cellHeight: CGFloat = 22
    private var columns = 5

    override var isFlipped: Bool { true }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        highlight.isHidden = true
        textView.autoresizingMask = [.width, .height]
        // 窓全体がすりガラスのレイヤーで描かれる前提を明示する (角丸のレイヤーの手前に文字を重ねる)。
        textView.wantsLayer = true
        // 並びの順で、角丸が奥・文字が手前になる。
        addSubview(highlight)
        addSubview(textView)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    // ---- マスの位置の純粋な計算 (`Meltype --self-test` で確かめる) ----

    /// index 番目のマスの枠 (左上が原点)。
    static func cellRect(index: Int, columns: Int, cellWidth: CGFloat, cellHeight: CGFloat) -> NSRect {
        guard columns > 0, index >= 0 else { return .zero }
        return NSRect(x: CGFloat(index % columns) * cellWidth, y: CGFloat(index / columns) * cellHeight,
                      width: cellWidth, height: cellHeight)
    }

    /// 点 (左上が原点) にあるマスの番号。マスの外・候補の数を超えるところは nil。
    static func index(at point: NSPoint, count: Int, columns: Int, cellWidth: CGFloat, cellHeight: CGFloat) -> Int? {
        guard point.x >= 0, point.y >= 0, cellWidth > 0, cellHeight > 0, columns > 0 else { return nil }
        let column = Int(point.x / cellWidth)
        let row = Int(point.y / cellHeight)
        guard column < columns else { return nil }
        let index = row * columns + column
        return (0..<count).contains(index) ? index : nil
    }

    /// 選択の角丸の枠 (マスの 1pt 内側)。
    static func highlightRect(index: Int, columns: Int, cellWidth: CGFloat, cellHeight: CGFloat) -> NSRect {
        cellRect(index: index, columns: columns, cellWidth: cellWidth, cellHeight: cellHeight).insetBy(dx: 1, dy: 1)
    }

    // ---- 更新 ----

    /// animated: 出したまま選択だけが動いたときに true (選択の角丸を隣のマスへ動かす)。候補・マスの大きさが変われば動かさない。
    func update(candidates: [String], selected: Int, cellWidth: CGFloat, cellHeight: CGFloat, columns: Int, animated: Bool) {
        let sameLayout = candidates == self.candidates && cellWidth == self.cellWidth
            && cellHeight == self.cellHeight && columns == self.columns
        let previous = self.selected
        self.candidates = candidates
        self.selected = selected
        self.cellWidth = cellWidth
        self.cellHeight = cellHeight
        self.columns = columns
        if let hovered, !candidates.indices.contains(hovered) { self.hovered = nil }
        textView.frame = bounds
        textView.state = GridCandidateTextView.State(candidates: candidates, selected: selected, hovered: hovered,
                                                     cellWidth: cellWidth, cellHeight: cellHeight, columns: columns)
        moveHighlight(animated: animated && sameLayout && previous != selected)
        if sameLayout {
            // 選択だけが動いた: 前のマスと今のマスだけ描き直す (文字の色が変わる 2 マス)。
            if previous != selected {
                textView.setNeedsDisplay(cellRect(previous))
                textView.setNeedsDisplay(cellRect(selected))
            }
        } else {
            textView.needsDisplay = true
        }
    }

    /// マウスの薄い塗りを消す (格子を隠すとき)。
    func clearHover() {
        guard let old = hovered else { return }
        hovered = nil
        textView.state.hovered = nil
        textView.setNeedsDisplay(cellRect(old))
    }

    private func cellRect(_ index: Int) -> NSRect {
        Self.cellRect(index: index, columns: columns, cellWidth: cellWidth, cellHeight: cellHeight)
    }

    private func moveHighlight(animated: Bool) {
        guard candidates.indices.contains(selected), cellWidth > 0 else {
            highlight.isHidden = true
            return
        }
        let target = Self.highlightRect(index: selected, columns: columns, cellWidth: cellWidth, cellHeight: cellHeight)
        let now = CACurrentMediaTime()
        let base = PanelMotion.duration(PanelMotion.selectionSlideDuration, reduceMotion: PanelMotion.reduceMotion)
        let duration = animated && !highlight.isHidden && now - lastMoveTime >= base ? base : 0
        if animated { lastMoveTime = now }
        highlight.isHidden = false
        // 毎回アクセントカラーを読み直す (最初の表示で透明にならない・色を変えたら次のキーで直る)。色を 1 つ塗るだけなので軽い。
        highlight.needsDisplay = true
        if duration > 0 {
            NSAnimationContext.runAnimationGroup { context in
                context.duration = duration
                context.timingFunction = CAMediaTimingFunction(name: .easeOut)
                context.allowsImplicitAnimation = true
                highlight.animator().frame = target
            }
        } else {
            // 途中の動きが残っていると一瞬戻って見えるので、止めてから置く。
            highlight.layer?.removeAllAnimations()
            highlight.frame = target
        }
    }

    // ---- マウス ----

    /// 子のビュー (角丸・文字) にはクリックを渡さず、このビューで受ける。
    /// point は親のビューの座標 (frame と同じ座標)。
    override func hitTest(_ point: NSPoint) -> NSView? {
        frame.contains(point) ? self : nil
    }

    /// 1 回目のクリックでも選べるようにする (パネルはキーを取らないので、窓を前に出すためのクリックで消費させない)。
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        // パネルはキーにならないので、前面のアプリに関係なく追う (.activeAlways)。
        let area = NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways, .inVisibleRect],
                                  owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseMoved(with event: NSEvent) { updateHover(event) }
    override func mouseEntered(with event: NSEvent) { updateHover(event) }
    override func mouseExited(with event: NSEvent) { clearHover() }

    private func updateHover(_ event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        let index = Self.index(at: point, count: candidates.count, columns: columns, cellWidth: cellWidth, cellHeight: cellHeight)
        guard index != hovered else { return }
        let old = hovered
        hovered = index
        textView.state.hovered = index
        if let old { textView.setNeedsDisplay(cellRect(old)) }
        if let index { textView.setNeedsDisplay(cellRect(index)) }
    }

    override func mouseDown(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        onTrace?("grid mouseDown point=\(Int(point.x)),\(Int(point.y)) cell=\(Int(cellWidth))x\(Int(cellHeight))")
        guard let index = Self.index(at: point, count: candidates.count, columns: columns,
                                     cellWidth: cellWidth, cellHeight: cellHeight) else { return }
        onSelect?(index)
    }
}

/// 選択中のマスの青系の角丸。層で描くので、frame を動かすと隣のマスへすっと移る。
/// 色はアクセントカラー (システム設定で変えられる) を、見た目 (ライト・ダーク) が変わるたびに塗り直す。
private final class GridHighlightView: NSView {
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var wantsUpdateLayer: Bool { true }
    override var isFlipped: Bool { true }

    override func updateLayer() {
        layer?.backgroundColor = NSColor.controlAccentColor.cgColor
        layer?.cornerRadius = 4
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        needsDisplay = true
    }

    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

/// 候補の文字と、マウスを乗せたマスの薄い塗りを描く (選択の角丸の手前)。背景は透明。
private final class GridCandidateTextView: NSView {
    struct State {
        var candidates: [String] = []
        var selected = 0
        var hovered: Int?
        var cellWidth: CGFloat = 64
        var cellHeight: CGFloat = 22
        var columns = 5
    }

    var state = State()

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let state = self.state
        guard !state.candidates.isEmpty, state.cellWidth > 0 else { return }
        let font = GridCandidateView.font
        let lineHeight = ceil(font.ascender - font.descender + font.leading)
        let paragraph = NSMutableParagraphStyle()
        paragraph.alignment = .center
        paragraph.lineBreakMode = .byTruncatingTail
        for (index, text) in state.candidates.enumerated() {
            let cell = GridCandidateView.cellRect(index: index, columns: state.columns,
                                                  cellWidth: state.cellWidth, cellHeight: state.cellHeight)
            guard cell.intersects(dirtyRect) else { continue }
            if index == state.hovered, index != state.selected {
                NSColor.labelColor.withAlphaComponent(0.08).setFill()
                NSBezierPath(roundedRect: cell.insetBy(dx: 1, dy: 1), xRadius: 4, yRadius: 4).fill()
            }
            let attributes: [NSAttributedString.Key: Any] = [
                .font: font,
                .foregroundColor: index == state.selected ? NSColor.white : NSColor.labelColor,
                .paragraphStyle: paragraph,
            ]
            let textRect = NSRect(x: cell.minX + 4, y: cell.minY + (state.cellHeight - lineHeight) / 2,
                                  width: cell.width - 8, height: lineHeight)
            (text as NSString).draw(with: textRect, options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                                    attributes: attributes)
        }
    }
}
