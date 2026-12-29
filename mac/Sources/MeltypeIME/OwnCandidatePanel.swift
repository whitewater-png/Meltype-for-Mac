// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 自前の候補一覧 (要件 173。変換の一覧と予測の一覧) の窓。隠し設定が ON のときだけ作る (全入力欄で 1 つを共有)。
/// キーもフォーカスも取らない。キーは今までどおり IMK → MeltypeInputController に届き、このパネルは本体の表示を写すだけ。
/// 持ち主 (出した入力欄) を覚え、違う入力欄の後始末では消さない。別のアプリや Space に移ったら自分で隠す。
final class OwnCandidatePanel: NSPanel {
    /// 一度でも作ったら入る。OFF のときは nil のまま (窓も通知の受け取りも作らない)。
    private(set) static var existing: OwnCandidatePanel?
    static var shared: OwnCandidatePanel {
        if let existing { return existing }
        let created = OwnCandidatePanel()
        existing = created
        return created
    }

    private var ownership = OwnCandidateList.Ownership()
    /// 持ち主の入力欄のアプリ (bundle ID)。
    private var ownerApp: String?
    /// 出している中身。隠したら nil。
    private var state: OwnCandidateList.State?
    /// ホイールの、1 行に足りない分。
    private var pendingWheel: CGFloat = 0
    private var onSelect: ((Int) -> Void)?
    private var onScroll: ((Int) -> Void)?
    private var onSystemHide: (() -> Void)?

    private let effect = NSVisualEffectView()
    /// 「透明度を下げる」が ON のときだけ見せる不透明な背景 (格子と同じ)。
    private let backdrop = GridBackdropView()
    private let listView = OwnCandidateListView()
    private let fader = PanelFader()

    init() {
        super.init(contentRect: NSRect(x: 0, y: 0, width: 100, height: 30),
                   styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
        isOpaque = false
        backgroundColor = .clear
        hasShadow = true
        ignoresMouseEvents = false
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        becomesKeyOnlyIfNeeded = true
        acceptsMouseMovedEvents = true
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        // Spotlight (macOS 27) は layer 23 にある。意味のパネル・格子と同じ .popUpMenu (101) にして裏に隠れないようにする。
        level = .popUpMenu

        effect.material = .popover
        effect.blendingMode = .behindWindow
        effect.state = .active
        effect.maskImage = GridCandidatePanel.roundedMask(radius: 6)
        backdrop.isHidden = true
        listView.onClick = { [weak self] index in self?.click(index) }
        listView.onWheel = { [weak self] event in self?.wheel(event) }
        effect.addSubview(backdrop)
        effect.addSubview(listView)
        contentView = effect

        let center = NSWorkspace.shared.notificationCenter
        center.addObserver(self, selector: #selector(switchedAway(_:)), name: NSWorkspace.didActivateApplicationNotification, object: nil)
        center.addObserver(self, selector: #selector(switchedAway(_:)), name: NSWorkspace.activeSpaceDidChangeNotification, object: nil)
        center.addObserver(self, selector: #selector(accessibilityDisplayOptionsChanged(_:)),
                           name: NSWorkspace.accessibilityDisplayOptionsDidChangeNotification, object: nil)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }

    /// これから候補を出す入力欄。前の持ち主の一覧が残っていれば隠す。
    /// app: その入力欄のアプリ (bundle ID)。onSelect: 行のクリック。onScroll: ホイールで見えている 1 行目が変わった。onSystemHide: 別のアプリ・Space に移った。
    func adopt(owner: ObjectIdentifier, app: String?, onSelect: @escaping (Int) -> Void, onScroll: @escaping (Int) -> Void,
               onSystemHide: @escaping () -> Void) {
        if ownership.adopt(owner) { hide() }
        ownerApp = app
        self.onSelect = onSelect
        self.onScroll = onScroll
        self.onSystemHide = onSystemHide
    }

    /// owner が出している中身。出していなければ nil。
    func state(for owner: ObjectIdentifier) -> OwnCandidateList.State? {
        ownership.owns(owner) && isVisible ? state : nil
    }

    /// owner が出している一覧の枠 (画面座標) とレベル。出していなければ nil。
    func host(for owner: ObjectIdentifier) -> (frame: NSRect, level: NSWindow.Level)? {
        state(for: owner) == nil ? nil : (frame, level)
    }

    /// next を出す。place が true のとき (出していない・中身が変わった) だけ、大きさと場所を line から決め直す。
    func present(_ next: OwnCandidateList.State, place: Bool, line: NSRect?) {
        let changed = state != next
        if place {
            let widest = next.candidates.reduce(CGFloat(0)) { widest, text in
                max(widest, (text as NSString).size(withAttributes: [.font: GridCandidateView.font]).width)
            }
            let size = OwnCandidateList.size(count: next.candidates.count, widestText: widest, predicting: next.predicting)
            let screens = NSScreen.screens.map { (frame: $0.frame, visibleFrame: $0.visibleFrame) }
            let newFrame = OwnCandidateList.frame(size: size, line: line, mouse: NSEvent.mouseLocation, predicting: next.predicting,
                                                  screens: screens, fallback: NSScreen.main?.visibleFrame ?? .zero)
            setFrame(newFrame, display: false)
            backdrop.frame = NSRect(origin: .zero, size: newFrame.size)
            backdrop.isHidden = !PanelDisplayOptions.reduceTransparency
            listView.frame = NSRect(origin: .zero, size: newFrame.size).insetBy(dx: OwnCandidateList.inset, dy: OwnCandidateList.inset)
            pendingWheel = 0
        }
        let announce = state == nil || state?.selected != next.selected || state?.candidates != next.candidates
        state = next
        if changed || place { listView.update(next, announce: announce) }
        if place {
            displayIfNeeded()
            invalidateShadow()
        }
        fader.show(self)
    }

    /// owner が出したものだけを隠す (前の入力欄の後始末が、次の入力欄の一覧を消さない)。
    func hide(ifOwner owner: ObjectIdentifier) {
        if ownership.owns(owner) { hide() }
    }

    private func hide() {
        state = nil
        pendingWheel = 0
        listView.clearHover()
        guard isVisible else { return }
        fader.hide(self, animated: false)
        // 意味のパネルは一覧の横に出しているので、一緒に消す (見張りのタイマーは使わない)。
        AnnotationPanel.shared.hide()
    }

    private func click(_ index: Int) {
        guard let current = state, current.candidates.indices.contains(index) else { return }
        state = OwnCandidateList.clicked(current, index: index)
        onSelect?(index)
    }

    private func wheel(_ event: NSEvent) {
        guard let current = state else { return }
        let step = OwnCandidateList.wheelRows(pending: pendingWheel, delta: event.scrollingDeltaY, precise: event.hasPreciseScrollingDeltas)
        pendingWheel = step.pending
        let next = OwnCandidateList.scrolled(current, by: step.rows)
        guard next.top != current.top else { return }
        state = next
        listView.update(next, announce: false)
        onScroll?(next.top)
    }

    /// 別のアプリが前に出た・Space が変わった。
    @objc private func switchedAway(_ notification: Notification) {
        if notification.name == NSWorkspace.didActivateApplicationNotification {
            let activated = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            guard OwnCandidateList.hidesOnActivation(activated: activated?.bundleIdentifier, owner: ownerApp) else { return }
        }
        hide()
        onSystemHide?()
    }

    @objc private func accessibilityDisplayOptionsChanged(_ notification: Notification) {
        backdrop.isHidden = !PanelDisplayOptions.reduceTransparency
        listView.needsDisplay = true
        invalidateShadow()
    }
}

/// 一覧の中身。座標は左上が原点。選んだ行は青系の角丸 + 白文字、マウスを乗せた行は薄く塗る (格子と同じ色)。
/// VoiceOver には候補の一覧として、見えている行ごとの要素を返し、選択が動いたら読み上げる (格子と同じ)。
private final class OwnCandidateListView: NSView {
    var onClick: ((Int) -> Void)?
    var onWheel: ((NSEvent) -> Void)?

    private var state: OwnCandidateList.State?
    private var rows: [OwnCandidateList.Row] = []
    /// マウスを乗せた行 (上から何行目か)。
    private var hovered: Int?
    private var trackingArea: NSTrackingArea?
    private var rowElements: [GridCellAccessibilityElement] = []

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }

    func update(_ next: OwnCandidateList.State, announce: Bool) {
        state = next
        rows = OwnCandidateList.rows(next)
        if let hovered, hovered >= rows.count { self.hovered = nil }
        rebuildElements()
        needsDisplay = true
        if announce { announceSelection() }
    }

    func clearHover() {
        guard hovered != nil else { return }
        hovered = nil
        needsDisplay = true
    }

    private func rowRect(_ row: Int) -> NSRect {
        NSRect(x: 0, y: CGFloat(row) * OwnCandidateList.rowHeight, width: bounds.width, height: OwnCandidateList.rowHeight)
    }

    private func row(at event: NSEvent) -> Int? {
        let point = convert(event.locationInWindow, from: nil)
        return rows.indices.first { rowRect($0).contains(point) }
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let state else { return }
        let font = GridCandidateView.font
        let lineHeight = ceil(font.ascender - font.descender + font.leading)
        let numberFont = GridCandidateView.numberFont
        let numberLineHeight = ceil(numberFont.ascender - numberFont.descender + numberFont.leading)
        let contrast = PanelDisplayOptions.increaseContrast
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = .byTruncatingTail
        let leading = OwnCandidateList.leading(predicting: state.predicting)
        for (position, row) in rows.enumerated() {
            let rect = rowRect(position)
            let isSelected = row.index == state.selected
            let highlight = NSBezierPath(roundedRect: rect.insetBy(dx: 1, dy: 1), xRadius: 4, yRadius: 4)
            if isSelected {
                NSColor.controlAccentColor.setFill()
                highlight.fill()
                let border = PanelDisplayOptions.selectionBorderWidth(increaseContrast: contrast)
                if border > 0 {
                    NSColor.labelColor.setStroke()
                    highlight.lineWidth = border
                    highlight.stroke()
                }
            } else if position == hovered {
                NSColor.labelColor.withAlphaComponent(PanelDisplayOptions.hoverAlpha(increaseContrast: contrast)).setFill()
                highlight.fill()
            }
            if let number = row.number {
                (String(number) as NSString).draw(
                    with: NSRect(x: 5, y: rect.minY + (rect.height - numberLineHeight) / 2, width: leading - 5, height: numberLineHeight),
                    options: [.usesLineFragmentOrigin],
                    attributes: [.font: numberFont,
                                 .foregroundColor: isSelected ? NSColor.white.withAlphaComponent(0.8) : PanelDisplayOptions.numberColor(increaseContrast: contrast)])
            }
            (state.candidates[row.index] as NSString).draw(
                with: NSRect(x: leading, y: rect.minY + (rect.height - lineHeight) / 2,
                             width: max(0, rect.width - leading - 2), height: lineHeight),
                options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                attributes: [.font: font, .paragraphStyle: paragraph,
                             .foregroundColor: isSelected ? NSColor.white : NSColor.labelColor])
        }
    }

    // ---- マウス ----

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let trackingArea { removeTrackingArea(trackingArea) }
        let area = NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways, .inVisibleRect],
                                  owner: self, userInfo: nil)
        addTrackingArea(area)
        trackingArea = area
    }

    override func mouseMoved(with event: NSEvent) { hover(row(at: event)) }
    override func mouseEntered(with event: NSEvent) { hover(row(at: event)) }
    override func mouseExited(with event: NSEvent) { clearHover() }

    private func hover(_ row: Int?) {
        guard row != hovered else { return }
        hovered = row
        needsDisplay = true
    }

    override func mouseDown(with event: NSEvent) {
        guard let row = row(at: event) else { return }
        onClick?(rows[row].index)
    }

    override func scrollWheel(with event: NSEvent) { onWheel?(event) }

    // ---- 読み上げ (VoiceOver) ----

    private func label(_ row: OwnCandidateList.Row) -> String {
        guard let state else { return "" }
        let text = state.candidates[row.index]
        return row.number.map { GridCandidateView.accessibilityLabel(text: text, index: $0 - 1) } ?? text
    }

    private func rebuildElements() {
        rowElements = rows.enumerated().map { position, row in
            let element = GridCellAccessibilityElement()
            element.owner = self
            element.cellFrame = rowRect(position)
            element.setAccessibilityRole(.button)
            element.setAccessibilityLabel(label(row))
            element.isSelectedCell = row.index == state?.selected
            element.onPress = { [weak self] in self?.onClick?(row.index) }
            return element
        }
    }

    /// パネルはフォーカスを取らないので、格子と同じく、一覧の選択の通知に加えて読み上げの知らせ (announcement) でも伝える。
    private func announceSelection() {
        guard let state, let row = rows.first(where: { $0.index == state.selected }) else { return }
        NSAccessibility.post(element: self, notification: .selectedChildrenChanged)
        guard NSWorkspace.shared.isVoiceOverEnabled else { return }
        NSAccessibility.post(element: NSApp as Any, notification: .announcementRequested, userInfo: [
            .announcement: label(row),
            .priority: NSAccessibilityPriorityLevel.high.rawValue,
        ])
    }

    override func isAccessibilityElement() -> Bool { true }
    override func accessibilityRole() -> NSAccessibility.Role? { .list }
    override func accessibilityLabel() -> String? { state?.predicting == true ? "予測候補" : "変換候補" }
    override func accessibilityValue() -> Any? {
        guard let state, state.selected >= 0 else { return nil }
        return GridCandidatePanel.positionText(selected: state.selected, count: state.candidates.count)
    }
    override func accessibilityChildren() -> [Any]? { rowElements }
    override func accessibilitySelectedChildren() -> [Any]? { rowElements.filter(\.isSelectedCell) }
}
