// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeLook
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
    /// 今までの見た目のマスの高さ (「氷」は PanelLook.gridCellHeight)。
    static let cellHeight = PanelLook.classic.gridCellHeight
    /// 格子の下の端の帯 (「7 / 24」を出す。要件 095) の高さ。
    static let footerHeight = PanelLook.classic.gridFooterHeight
    /// 今の見た目 (要件 190)。隠し設定 (自前の候補一覧) が ON の変換では「氷」、OFF なら今まで。update で渡されたものに合わせる。
    private(set) var look = PanelLook.classic
    private static let minCellWidth: CGFloat = 64
    private static let maxCellWidth: CGFloat = 120
    static let inset: CGFloat = 4

    private let effect = NSVisualEffectView()
    /// すりガラスの上に重ねる背景 (要件 095・190)。今までの見た目では「透明度を下げる」が ON のときだけ見せる。
    private let backdrop = GridBackdropView()
    private let gridView = GridCandidateView()
    /// 下の端の「7 / 24」(選んでいる位置 / 全体の数。要件 095)。
    private let positionLabel = NSTextField(labelWithString: "")
    /// 出したときの場所 (要件 131)。中身が変わったときの置き直しに使う。
    private var placement: GridPlacement?
    private var contentSize = NSSize(width: 100, height: 30)
    /// 出すときの短いフェード (要件 091)。消すときは今までどおりすぐ消す (確定の手応えを遅らせない)。
    private let fader = PanelFader()
    /// 前回の候補とマスの幅。選択を動かすだけ (候補が同じ) なら、全候補の幅を測り直さない (要件 091)。
    private var measuredCandidates: [String] = []
    private var measuredCellWidth: CGFloat = 0
    /// 「…」で切れた長い候補の全文 (マウスを乗せて少し待ったら出す。要件 102)。いつ出すかは gridView が決める。
    private let fullTextTip = GridFullTextTip()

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
        gridView.onSelect = { [weak self] index in self?.onSelect?(index) }
        gridView.onTrace = { [weak self] message in self?.onTrace?(message) }
        gridView.onFullText = { [weak self] text, cell in self?.showFullText(text, cell: cell) ?? false }
        gridView.onFullTextHide = { [weak self] in self?.fullTextTip.hide() }
        positionLabel.alignment = .right
        positionLabel.lineBreakMode = .byClipping
        // 読み上げでは格子 (GridCandidateView) の値として同じ「7 / 24」を返すので、文字欄そのものは読ませない (二重に読まない)。
        positionLabel.setAccessibilityElement(false)
        // 並びの順で、不透明な背景が奥・格子と「7 / 24」が手前になる。
        effect.addSubview(backdrop)
        effect.addSubview(gridView)
        effect.addSubview(positionLabel)
        contentView = effect
        applyLook()
        // 「コントラストを上げる」「透明度を下げる」を切り替えたら描き直す (NSWorkspace の通知センターに届く)。
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(accessibilityDisplayOptionsChanged(_:)),
            name: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification, object: nil)
        // セレクターで登録した観察は、窓が解放されると外れる (macOS 10.11 以降)。窓は使い回すので解放されることはまず無い。
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    /// look に合わせて、角・背景・字を差し替える。同じ窓を使い回すので、前の見た目を 1 つも残さない (要件 190)。
    private func applyLook() {
        effect.maskImage = Self.roundedMask(radius: look.windowRadius)
        backdrop.apply(look, radius: look.windowRadius)
        gridView.look = look
        positionLabel.font = look.numberFont
        positionLabel.textColor = positionColor
        measuredCandidates = []
        measuredCellWidth = 0
    }

    private var positionColor: NSColor {
        look == .ice ? PanelPalette.labelColor(\.number) : PanelDisplayOptions.numberColor(increaseContrast: PanelDisplayOptions.increaseContrast)
    }

    /// 候補と選択を差し替えて、大きさを合わせる。出し直しでも場所は変えない (place で決めた場所に置き直す)。
    func update(candidates: [String], selected: Int, look: PanelLook) {
        if look != self.look {
            self.look = look
            applyLook()
        }
        let cellWidth: CGFloat
        if candidates == measuredCandidates, measuredCellWidth > 0 {
            cellWidth = measuredCellWidth
        } else {
            cellWidth = Self.cellWidth(for: candidates, look: look)
            measuredCandidates = candidates
            measuredCellWidth = cellWidth
        }
        let layout = Self.layout(count: candidates.count, cellWidth: cellWidth, look: look)
        contentSize = layout.contentSize
        // 枠は毎回ここで決める (自動の伸び縮み autoresizingMask は付けない。付けると窓の大きさの変化と二重に効く)。
        backdrop.frame = NSRect(origin: .zero, size: layout.contentSize)
        backdrop.displayOptionsChanged()
        gridView.frame = layout.gridFrame
        positionLabel.frame = layout.footerFrame
        let position = Self.positionText(selected: selected, count: candidates.count)
        if positionLabel.stringValue != position { positionLabel.stringValue = position }
        gridView.update(candidates: candidates, selected: selected,
                        cellWidth: cellWidth, cellHeight: look.gridCellHeight, columns: Self.columns,
                        animated: isVisible)
        if let placement { place(placement) }
    }

    /// マスの幅: いちばん広い候補 + 左右の余白 (番号の欄の幅 × 2) を、64〜120pt に収める。
    /// 番号の付いたマス (先頭の 9 個) でも、文字を真ん中にそろえたまま省略せずに収まるように、左右に同じ幅を空ける。
    static func cellWidth(for candidates: [String], look: PanelLook = .classic) -> CGFloat {
        let font = look.candidateFont
        let widest = candidates.reduce(CGFloat(0)) { widest, text in
            max(widest, (text as NSString).size(withAttributes: [.font: font]).width)
        }
        return min(max(ceil(widest) + GridCandidateView.numberGutter * 2, minCellWidth), maxCellWidth)
    }

    // ---- 大きさと「7 / 24」の純粋な計算 (`Meltype --self-test` で確かめる。要件 095) ----

    /// 中身の大きさと、格子・下の端の帯の枠。座標はすりガラス (NSVisualEffectView。左下が原点) のもの。
    struct Layout: Equatable {
        var contentSize: NSSize
        /// 格子 (下の端の帯の上)。
        var gridFrame: NSRect
        /// 「7 / 24」を出す帯 (いちばん下)。マスの文字と右端をそろえるため、左右を 4pt ずつ詰める。
        var footerFrame: NSRect
    }

    /// 候補の数とマスの幅から、大きさを決める。行の数は 5 列で割り上げ (候補が 0 でも 1 行)。
    static func layout(count: Int, cellWidth: CGFloat, look: PanelLook = .classic) -> Layout {
        let rows = max(1, (max(count, 0) + columns - 1) / columns)
        let gridSize = NSSize(width: cellWidth * CGFloat(columns), height: look.gridCellHeight * CGFloat(rows))
        let footerHeight = look.gridFooterHeight
        let contentSize = NSSize(width: gridSize.width + inset * 2,
                                 height: gridSize.height + footerHeight + inset * 2)
        return Layout(contentSize: contentSize,
                      gridFrame: NSRect(origin: NSPoint(x: inset, y: inset + footerHeight), size: gridSize),
                      footerFrame: NSRect(x: inset + 4, y: inset, width: max(0, gridSize.width - 8), height: footerHeight))
    }

    /// 「7 / 24」: 選んでいる位置 (1 から) / 全体の数。位置は範囲に収める。候補が無ければ空。
    static func positionText(selected: Int, count: Int) -> String {
        guard count > 0 else { return "" }
        return "\(min(max(selected, 0), count - 1) + 1) / \(count)"
    }

    /// placement (要件 131) の場所に出す。入力の行に近い方の端をそろえて、行から遠い方へ伸ばす (行の数が変わっても行から離れない)。
    func place(_ placement: GridPlacement) {
        self.placement = placement
        let area = placement.area(screens: NSScreen.screens.map { ($0.frame, $0.visibleFrame) })
            ?? NSScreen.main?.visibleFrame ?? NSRect(origin: placement.screenPoint, size: contentSize)
        // Spotlight (macOS 27) は layer 23 にあり、候補ウィンドウの既定のレベル (3) より上に来る。
        // 意味のパネルと同じく .popUpMenu (101) を下限にして、格子が裏に隠れないようにする。
        level = NSWindow.Level(rawValue: max(level.rawValue, NSWindow.Level.popUpMenu.rawValue))
        let newFrame = placement.frame(size: contentSize, visibleFrame: area)
        // 格子が動いた・大きさが変わったら、前の位置に出した全文 (要件 102) を消す (マウスを動かせば出し直す)。
        if newFrame != frame { gridView.cancelFullText() }
        setFrame(newFrame, display: true)
        invalidateShadow()
        fader.show(self)
    }

    func hide() {
        placement = nil
        gridView.clearHover()
        fullTextTip.hide()
        if isVisible { fader.hide(self, animated: false) }
    }

    /// マウスを乗せたマスの全文を出す (要件 102)。格子を出していないとき (隠した直後など) は出さずに false を返す。
    private func showFullText(_ text: String, cell: NSRect) -> Bool {
        guard fader.isShown(self) else { return false }
        fullTextTip.show(text: text, cell: cell, above: level, look: look)
        return true
    }

    /// 「コントラストを上げる」「透明度を下げる」が変わった。背景を差し替え、塗りと縁を描き直す (要件 095)。
    @objc private func accessibilityDisplayOptionsChanged(_ notification: Notification) {
        backdrop.displayOptionsChanged()
        positionLabel.textColor = positionColor
        gridView.displayOptionsChanged()
        invalidateShadow()
    }

    /// 角丸の画像 (NSVisualEffectView.maskImage 用。角だけ固定して中は引き伸ばす)。全文のパネル (要件 102) でも使う。
    static func roundedMask(radius: CGFloat) -> NSImage {
        let edge = radius * 2 + 1
        let image = NSImage(size: NSSize(width: edge, height: edge), flipped: false) { rect in
            NSColor.black.setFill()
            NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius).fill()
            return true
        }
        image.capInsets = NSEdgeInsets(top: radius, left: radius, bottom: radius, right: radius)
        image.resizingMode = .stretch
        return image
    }
}

/// 格子の中身。座標は左上が原点 (isFlipped) なので、行は上から数える。
/// 選択中のマスは青系の角丸 (highlight。層で描き、選択が移ると隣のマスへすっと動く) + 白文字。フォントは本文と同じ 13pt。
/// 色・丸み・字の大きさは look で変わる (要件 190)。
/// マウスを乗せたマスは薄く塗る (クリックで確定する前に、どれを押すかが分かるように)。
/// 文字と薄い塗りは手前の textView が描く。クリックとマウスの動きはこのビューが受ける (hitTest で子のビューに渡さない)。
/// 先頭の 9 マスには、数字キーで選べる番号 1〜9 を左に小さく出す (要件 095)。
/// VoiceOver には、このビューを候補の一覧として、マスごとに読み上げ用の要素 (ボタン) を返す (要件 095)。
/// 「…」で切れたマスにマウスを乗せて少し待つと、全文を出す (要件 102。出すのは GridCandidatePanel の GridFullTextTip)。
/// パネルはキーもフォーカスも取らないので、読み上げのための知らせ (通知) を出すだけで、キーの流れは変えない。
final class GridCandidateView: NSView {
    static let font = PanelLook.classic.candidateFont
    /// 番号の付いたマスで、文字の左右に空ける幅 (左に番号を置く。右も同じだけ空けて、文字を真ん中にそろえる)。
    static let numberGutter: CGFloat = 12
    /// 番号を出すマスの数 (数字キー 1〜9)。
    static let numberedCount = 9

    var onSelect: ((Int) -> Void)?
    /// 診断用 (クリックが届いたか)。
    var onTrace: ((String) -> Void)?
    /// 切れたマスの全文を出す (全文・マスの枠 (画面の座標))。出せたら true (格子を出していなければ false)。要件 102。
    var onFullText: ((String, NSRect) -> Bool)?
    /// 出した全文を消す。
    var onFullTextHide: (() -> Void)?

    /// 今の見た目 (要件 190)。
    var look = PanelLook.classic {
        didSet {
            highlight.look = look
            textView.look = look
            displayOptionsChanged()
        }
    }

    private let highlight = GridHighlightView()
    private let textView = GridCandidateTextView()
    private var trackingArea: NSTrackingArea?
    /// マスごとの読み上げ用の要素 (候補・マスの大きさが変わったときだけ作り直す)。
    private var cellElements: [GridCellAccessibilityElement] = []
    /// 前に選択が移った時刻 (動かしても、すぐ置いても更新する)。
    /// キーリピートで移動が動きより早く続く間はすぐ置き、止まった後の最初の 1 回だけ動かす (遅れたり、ガタついたりしないように)。
    private var lastMoveTime: CFTimeInterval = 0
    /// 全文を出すまでの待ち (マウスを乗せたマスが変わったら取り消す)。
    private var fullTextWork: DispatchWorkItem?
    /// 全文を出しているマス (出していなければ nil)。
    private var fullTextIndex: Int?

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

    // ---- 番号と読み上げの純粋な計算 (`Meltype --self-test` で確かめる。要件 095) ----

    /// index 番目のマスに出す番号 ("1"〜"9")。10 番目から先は nil (番号なし)。
    /// Core (CompositionController.HandleConversionKey) の数字キーは、選んでいるマスに関わらず、一覧の先頭から n 番目
    /// (Index = n - 1) を選んで確定する。格子は一覧を先頭から全部並べる (ページに分けない) ので、マスの番号は先頭からの順番になる。
    /// 格子は Tab で出し、Tab は「候補を動かす操作」なので、設定「変換直後の数字は入力として打つ」が ON でも格子の中の数字はいつも番号で選ぶ
    /// (Core のテスト GridNavigationTests.Digit_SelectsInGrid_EvenWhenTypeDigitsAfterConversionIsOn)。なので番号はいつも同じ濃さで出す。
    static func numberLabel(index: Int) -> String? {
        (0..<numberedCount).contains(index) ? String(index + 1) : nil
    }

    /// 文字を描く枠。番号の付いたマスは左右を numberGutter ずつ、それ以外は 4pt ずつ空ける (どちらも真ん中はマスの真ん中)。
    static func textRect(cell: NSRect, lineHeight: CGFloat, numbered: Bool) -> NSRect {
        let side: CGFloat = numbered ? numberGutter : 4
        return NSRect(x: cell.minX + side, y: cell.minY + (cell.height - lineHeight) / 2,
                      width: max(0, cell.width - side * 2), height: lineHeight)
    }

    /// 番号を描く枠 (マスの左の欄。上下は真ん中)。
    static func numberRect(cell: NSRect, lineHeight: CGFloat) -> NSRect {
        NSRect(x: cell.minX + 3, y: cell.minY + (cell.height - lineHeight) / 2, width: numberGutter - 3, height: lineHeight)
    }

    /// 読み上げのラベル: 候補の文字と番号 (「川、1 番」)。番号の無いマスは文字だけ。
    static func accessibilityLabel(text: String, index: Int) -> String {
        numberLabel(index: index).map { "\(text)、\($0) 番" } ?? text
    }

    // ---- 長い候補の全文の純粋な計算 (`Meltype --self-test` で確かめる。要件 102) ----

    /// 幅 textWidth の文字が、幅 cellWidth のマスの文字の枠 (textRect。番号のあるマスは狭い) に収まらず「…」で切れるか。
    static func isTruncated(textWidth: CGFloat, cellWidth: CGFloat, numbered: Bool) -> Bool {
        let cell = NSRect(x: 0, y: 0, width: max(cellWidth, 0), height: 0)
        return textWidth > textRect(cell: cell, lineHeight: 0, numbered: numbered).width
    }

    /// index 番目のマスで全文を出すなら、その文字 (候補そのもの)。切れていない・空白だけなら nil。
    /// 番号の有無は描くとき (GridCandidateTextView.draw) と同じく numberLabel で決め、幅は描くときと同じ字 (font) で測る。
    static func fullText(text: String, index: Int, cellWidth: CGFloat, look: PanelLook = .classic) -> String? {
        guard !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        let width = (text as NSString).size(withAttributes: [.font: look.candidateFont]).width
        return isTruncated(textWidth: width, cellWidth: cellWidth, numbered: numberLabel(index: index) != nil) ? text : nil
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
            rebuildCellElements()
            // 候補・マスの大きさが変わった: 前の候補の全文は消す (同じマスの中でマウスを動かせば待ち直す)。
            cancelFullText()
        }
        for (index, element) in cellElements.enumerated() { element.isSelectedCell = index == selected }
        // 候補が変わった・選択が動いた・隠れていた格子を出し直す (animated が false) ときに知らせる。
        if !sameLayout || previous != selected || !animated { announceSelection() }
    }

    /// 「コントラストを上げる」が変わった: 塗りの濃さと選択の縁を描き直す (値は描くときに読む)。
    func displayOptionsChanged() {
        highlight.needsDisplay = true
        textView.needsDisplay = true
    }

    /// マウスの薄い塗りと全文を消す (格子を隠すとき・マウスが格子の外へ出たとき)。
    func clearHover() {
        cancelFullText()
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
        guard index != hovered else {
            // 候補が変わって全文を取り消したあと、同じマスの中で動かしたら待ち直す。
            if index != nil, fullTextWork == nil, fullTextIndex == nil { scheduleFullText() }
            return
        }
        let old = hovered
        hovered = index
        textView.state.hovered = index
        if let old { textView.setNeedsDisplay(cellRect(old)) }
        if let index { textView.setNeedsDisplay(cellRect(index)) }
        scheduleFullText()
    }

    // ---- 長い候補の全文 (要件 102) ----

    /// マウスを乗せたマスが「…」で切れていれば、少し待ってから全文を出す。前の待ちは取り消す。
    /// 全文を出したまま隣の切れたマスへ動かしたときは、全文のパネルを消さずに、その場で中身と位置だけ替える
    /// (消して出し直すと PanelFader がまたフェードをかけてちらつく。見えている間の PanelFader.show は前に出し直すだけ)。
    /// 次のマスが切れていなければ (マスの外も) 全文を消す。
    private func scheduleFullText() {
        let wasShowing = fullTextIndex != nil
        fullTextWork?.cancel()
        fullTextWork = nil
        var truncated = false
        if let index = hovered, candidates.indices.contains(index) {
            truncated = Self.fullText(text: candidates[index], index: index, cellWidth: cellWidth, look: look) != nil
        }
        switch GridFullTextTip.hoverStep(wasShowing: wasShowing, nextTruncated: truncated) {
        case .hide:
            cancelFullText()
        case .replaceNow:
            // 出せなければ (格子を隠した直後など) 前のマスの全文を残さない。
            guard let index = hovered, showFullText(index) else {
                cancelFullText()
                return
            }
        case .showAfter(let delay):
            guard let index = hovered else { return }
            let work = DispatchWorkItem { [weak self] in
                guard let self else { return }
                self.fullTextWork = nil
                self.showFullText(index)
            }
            fullTextWork = work
            DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: work)
        }
    }

    /// 全文の待ちを取り消し、出していれば消す。
    func cancelFullText() {
        fullTextWork?.cancel()
        fullTextWork = nil
        guard fullTextIndex != nil else { return }
        fullTextIndex = nil
        onFullTextHide?()
    }

    /// まだ同じマスにマウスがあり、切れていれば、マスの枠を画面の座標に直して全文を出す。
    /// 出せたときだけ fullTextIndex を入れて true を返す (格子を出していないと出せない)。
    @discardableResult
    private func showFullText(_ index: Int) -> Bool {
        guard hovered == index, candidates.indices.contains(index), let window,
              let text = Self.fullText(text: candidates[index], index: index, cellWidth: cellWidth, look: look) else { return false }
        let cellOnScreen = window.convertToScreen(convert(cellRect(index), to: nil))
        guard onFullText?(text, cellOnScreen) == true else { return false }
        fullTextIndex = index
        return true
    }

    override func mouseDown(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        onTrace?("grid mouseDown point=\(Int(point.x)),\(Int(point.y)) cell=\(Int(cellWidth))x\(Int(cellHeight))")
        guard let index = Self.index(at: point, count: candidates.count, columns: columns,
                                     cellWidth: cellWidth, cellHeight: cellHeight) else { return }
        onSelect?(index)
    }

    // ---- 読み上げ (VoiceOver。要件 095) ----

    /// マスの要素を作り直す。枠は要素が読まれるたびにこのビューから測るので、窓が動いても作り直さなくてよい。
    private func rebuildCellElements() {
        cellElements = candidates.enumerated().map { index, text in
            let element = GridCellAccessibilityElement()
            element.owner = self
            element.cellFrame = cellRect(index)
            element.setAccessibilityRole(.button)
            element.setAccessibilityLabel(Self.accessibilityLabel(text: text, index: index))
            // VoiceOver の「押す」はクリックと同じ (その候補で確定する)。
            element.onPress = { [weak self] in self?.onSelect?(index) }
            return element
        }
    }

    /// 選択が動いた (または候補が変わった) ことを知らせる。
    /// パネルはフォーカスを取らないので、VoiceOver のカーソルは入力欄に残ったまま。一覧の選択の変化の通知だけでは読まれないことがあるので、
    /// VoiceOver が動いているときは、選んだ候補を読み上げの知らせ (announcement) でも伝える (辞書の管理画面の Views.announce と同じ形)。
    private func announceSelection() {
        guard cellElements.indices.contains(selected), candidates.indices.contains(selected) else { return }
        NSAccessibility.post(element: self, notification: .selectedChildrenChanged)
        guard NSWorkspace.shared.isVoiceOverEnabled else { return }
        // 知らせは窓を出す前 (update の中) にも出るので、窓が無いときの辞書の管理画面の Views.announce と同じくアプリ宛てに送る (窓がまだ画面に無くても捨てられない)
        NSAccessibility.post(element: NSApp as Any, notification: .announcementRequested, userInfo: [
            .announcement: Self.accessibilityLabel(text: candidates[selected], index: selected),
            .priority: NSAccessibilityPriorityLevel.high.rawValue,
        ])
    }

    override func isAccessibilityElement() -> Bool { true }
    override func accessibilityRole() -> NSAccessibility.Role? { .list }
    override func accessibilityLabel() -> String? { "変換候補" }
    /// 「7 / 24」(下の端に出す文字と同じ)。
    override func accessibilityValue() -> Any? {
        GridCandidatePanel.positionText(selected: selected, count: candidates.count)
    }
    override func accessibilityChildren() -> [Any]? { cellElements }
    override func accessibilitySelectedChildren() -> [Any]? {
        cellElements.indices.contains(selected) ? [cellElements[selected]] : []
    }

    /// VoiceOver の指で触れた点 (画面座標) にあるマスの要素。マスの外はこのビュー。
    override func accessibilityHitTest(_ point: NSPoint) -> Any? {
        guard let window else { return self }
        let local = convert(window.convertPoint(fromScreen: point), from: nil)
        guard let index = Self.index(at: local, count: candidates.count, columns: columns,
                                     cellWidth: cellWidth, cellHeight: cellHeight),
              cellElements.indices.contains(index) else { return self }
        return cellElements[index]
    }
}

/// 格子の 1 マスの読み上げ用の要素。枠は持ち主のビュー (左上が原点) の座標で持ち、読まれるたびに画面の座標へ直す。
final class GridCellAccessibilityElement: NSAccessibilityElement {
    weak var owner: NSView?
    var cellFrame: NSRect = .zero
    var isSelectedCell = false
    var onPress: (() -> Void)?

    override func isAccessibilityElement() -> Bool { true }
    override func accessibilityParent() -> Any? { owner }
    override func isAccessibilitySelected() -> Bool { isSelectedCell }

    override func accessibilityFrame() -> NSRect {
        guard let owner, let window = owner.window else { return .zero }
        return window.convertToScreen(owner.convert(cellFrame, to: nil))
    }

    override func accessibilityPerformPress() -> Bool {
        guard let onPress else { return false }
        onPress()
        return true
    }
}

/// すりガラスの上に重ねる背景。角はすりガラスの角丸にそろえる。自前の候補一覧 (要件 173) でも使う。
/// 今までの見た目では、「透明度を下げる」が ON のときだけ、不透明な窓の背景色で覆う。「氷」(要件 190) では、いつも幕と窓のふちを塗る。
final class GridBackdropView: NSView {
    private var look = PanelLook.classic
    private var cornerRadius: CGFloat = PanelLook.classic.windowRadius

    func apply(_ look: PanelLook, radius: CGFloat) {
        self.look = look
        cornerRadius = radius
        displayOptionsChanged()
    }

    /// 「透明度を下げる」「コントラストを上げる」を読み直す。
    func displayOptionsChanged() {
        isHidden = look == .classic && !PanelDisplayOptions.reduceTransparency
        needsDisplay = true
    }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var wantsUpdateLayer: Bool { true }

    override func updateLayer() {
        if look == .ice {
            PanelPalette.current(effectiveAppearance).paintWindow(layer, radius: cornerRadius)
            return
        }
        // ライト・ダークで変わる窓の背景色 (不透明)。
        layer?.backgroundColor = NSColor.windowBackgroundColor.cgColor
        layer?.borderWidth = 0
        layer?.cornerRadius = cornerRadius
        layer?.masksToBounds = true
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        needsDisplay = true
    }

    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}

/// 選択中のマスの青系の角丸。層で描くので、frame を動かすと隣のマスへすっと移る。
/// 色はアクセントカラー (システム設定で変えられる) を、見た目 (ライト・ダーク) が変わるたびに塗り直す。
/// 「氷」(要件 190) では、面が上下でぼけて内側にふちが付くので、層の色ではなく draw で描く。
private final class GridHighlightView: NSView {
    var look = PanelLook.classic {
        didSet { needsDisplay = true }
    }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var wantsUpdateLayer: Bool { look == .classic }
    override var isFlipped: Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        // 前に層へ塗った色・角・縁を消してから描く (同じ窓を「今まで」から「氷」へ使い回したとき)
        layer?.backgroundColor = nil
        layer?.cornerRadius = 0
        layer?.borderWidth = 0
        PanelPalette.current(effectiveAppearance).drawSelection(in: bounds, radius: look.rowRadius)
    }

    override func updateLayer() {
        layer?.contents = nil   // 「氷」で描いた絵を残さない
        layer?.backgroundColor = NSColor.controlAccentColor.cgColor
        layer?.cornerRadius = look.rowRadius
        // 「コントラストを上げる」なら、選んだマスに文字の色 (ライトは黒・ダークは白) の縁を付ける (要件 095)。
        let border = PanelDisplayOptions.selectionBorderWidth(increaseContrast: PanelDisplayOptions.increaseContrast)
        layer?.borderWidth = border
        layer?.borderColor = border > 0 ? NSColor.labelColor.cgColor : nil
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
    var look = PanelLook.classic {
        didSet { needsDisplay = true }
    }

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        let state = self.state
        guard !state.candidates.isEmpty, state.cellWidth > 0 else { return }
        let font = look.candidateFont
        let lineHeight = ceil(font.ascender - font.descender + font.leading)
        let numberFont = look.numberFont
        let numberLineHeight = ceil(numberFont.ascender - numberFont.descender + numberFont.leading)
        let paint = PanelPaint.current(look, effectiveAppearance)
        let paragraph = NSMutableParagraphStyle()
        paragraph.alignment = .center
        paragraph.lineBreakMode = .byTruncatingTail
        for (index, text) in state.candidates.enumerated() {
            let cell = GridCandidateView.cellRect(index: index, columns: state.columns,
                                                  cellWidth: state.cellWidth, cellHeight: state.cellHeight)
            guard cell.intersects(dirtyRect) else { continue }
            let isSelected = index == state.selected
            let isHovered = index == state.hovered && !isSelected
            if isHovered {
                paint.hover.setFill()
                NSBezierPath(roundedRect: cell.insetBy(dx: PanelLook.rowMargin, dy: PanelLook.rowMargin),
                             xRadius: look.rowRadius, yRadius: look.rowRadius).fill()
            }
            // 番号 (先頭の 9 マス。数字キーで選べる。要件 095)。選んだマスでは白をすこし透かし、ほかは控えめな文字の色。
            let number = GridCandidateView.numberLabel(index: index)
            if let number {
                let numberAttributes: [NSAttributedString.Key: Any] = [
                    .font: numberFont,
                    .foregroundColor: isSelected ? paint.selectedNumber : isHovered ? paint.hoveredNumber : paint.number,
                ]
                (number as NSString).draw(with: GridCandidateView.numberRect(cell: cell, lineHeight: numberLineHeight),
                                          options: [.usesLineFragmentOrigin], attributes: numberAttributes)
            }
            let attributes: [NSAttributedString.Key: Any] = [
                .font: font,
                .foregroundColor: isSelected ? paint.selectedText : paint.text,
                .paragraphStyle: paragraph,
            ]
            let textRect = GridCandidateView.textRect(cell: cell, lineHeight: lineHeight, numbered: number != nil)
            (text as NSString).draw(with: textRect, options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                                    attributes: attributes)
        }
    }
}
