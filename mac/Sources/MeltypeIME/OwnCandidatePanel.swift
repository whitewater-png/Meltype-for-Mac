// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeLook

/// 自前の候補一覧 (要件 173。変換の一覧と予測の一覧) の窓。隠し設定を OFF にしていなければ使う (全入力欄で 1 つを共有)。
/// キーもフォーカスも取らない。キーは今までどおり IMK → MeltypeInputController に届き、このパネルは本体の表示を写すだけ。
/// 持ち主 (出した入力欄) を覚え、違う入力欄の後始末では消さない。別のアプリや Space に移ったら自分で隠す。
/// 見た目はいつも「氷」(要件 190)。
final class OwnCandidatePanel: NSPanel {
    fileprivate static let look = PanelLook.ice
    fileprivate static let metrics = OwnCandidateList.Metrics.ice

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
    /// すりガラスの上に重ねる幕 (格子と同じ)。
    private let backdrop = GridBackdropView()
    private let listView = OwnCandidateListView()
    /// 続きの印 (10 件目より先があるときだけ)。
    private let markView = OwnCandidateMarkView()
    /// 選んだ候補の意味の帯 (要件 190)。設定「候補の意味を表示」が ON の変換の一覧だけ。
    private let bandView = OwnCandidateBandView()
    /// 選んでいる候補の意味のうち、macOS の辞書から後で届いたもの。選択か中身が変われば捨てる。
    private var lookedUp: String?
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
        effect.maskImage = GridCandidatePanel.roundedMask(radius: Self.look.windowRadius)
        backdrop.apply(Self.look, radius: Self.look.windowRadius)
        listView.onClick = { [weak self] index in self?.click(index) }
        listView.onWheel = { [weak self] event in self?.wheel(event) }
        effect.addSubview(backdrop)
        effect.addSubview(listView)
        effect.addSubview(markView)
        effect.addSubview(bandView)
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

    /// owner が出している一覧の枠 (画面座標。下の意味の帯を含む)。出していなければ nil。
    func shownFrame(for owner: ObjectIdentifier) -> NSRect? {
        state(for: owner) == nil ? nil : frame
    }

    /// next を出す。place が true のとき (出していない・中身が変わった) だけ、大きさと場所を line から決め直す。
    func present(_ next: OwnCandidateList.State, place: Bool, line: NSRect?) {
        if place {
            let screens = NSScreen.screens.map { (frame: $0.frame, visibleFrame: $0.visibleFrame) }
            let newFrame = OwnCandidateList.frame(size: Self.size(of: next), line: line, mouse: NSEvent.mouseLocation, predicting: next.predicting,
                                                  metrics: Self.metrics, screens: screens, fallback: NSScreen.main?.visibleFrame ?? .zero)
            setFrame(newFrame, display: false)
            fill(next, size: newFrame.size)
            displayIfNeeded()
            invalidateShadow()
        } else {
            fill(next, size: nil)
        }
        fader.show(self)
    }

    /// state を出すときの窓の大きさ。選択・見えている 1 行目・意味の中身では変わらない (要件 190)。
    static func size(of state: OwnCandidateList.State) -> NSSize {
        let widest = state.candidates.indices.reduce(CGFloat(0)) { widest, index in
            let text = state.candidates[index]
            let tail = OwnCandidateList.tailWidth(noteWidth: OwnCandidateListView.noteWidth(state.note(index)), swatch: OwnCandidateList.color(text) != nil)
            return max(widest, ceil(OwnCandidateListView.textWidth(text)) + tail)
        }
        return OwnCandidateList.size(count: state.candidates.count, widestText: widest, predicting: state.predicting, metrics: metrics,
                                     meanings: state.meanings != nil)
    }

    /// 窓の中身を next にする (窓は出さない・動かさない。`--self-test` でも使う)。size は、中身の大きさも決め直すときだけ渡す。
    func fill(_ next: OwnCandidateList.State, size: NSSize?) {
        // 比べる相手は、いま描いてある中身。クリックでは state だけが先に進んでいる (click)
        let drawn = listView.state
        if let size {
            let parts = OwnCandidateList.parts(size, meanings: next.meanings != nil)
            backdrop.frame = NSRect(origin: .zero, size: size)
            listView.frame = parts.list.insetBy(dx: OwnCandidateList.inset, dy: OwnCandidateList.inset)
            markView.frame = parts.list
            bandView.isHidden = parts.band == nil
            if let band = parts.band { bandView.place(band) }
            pendingWheel = 0
        }
        if size != nil || drawn?.selected != next.selected { lookedUp = nil }
        let announce = state == nil || state?.selected != next.selected || state?.candidates != next.candidates
        state = next
        if size != nil || drawn != next {
            listView.update(next, announce: announce)
            markView.update(count: next.candidates.count, top: next.top)
        }
        bandView.update(next.bandMeaning(lookedUp: lookedUp))
    }

    /// 窓の中の、一覧・印・帯の枠 (帯が無ければ 3 つ目は大きさ 0。`--self-test` で、動かないことを見る)。
    var partFrames: [NSRect] { [listView.frame, markView.frame, bandView.isHidden ? .zero : bandView.frame] }

    /// 選んでいる候補の意味が、macOS の辞書から後で届いた。owner の一覧の帯に出す (窓の大きさは変えない)。
    func showLookedUp(_ text: String, ifOwner owner: ObjectIdentifier) {
        guard state(for: owner) != nil else { return }
        setLookedUp(text)
    }

    func setLookedUp(_ text: String) {
        guard let state else { return }
        lookedUp = text
        bandView.update(state.bandMeaning(lookedUp: text))
    }

    /// owner が出したものだけを隠す (前の入力欄の後始末が、次の入力欄の一覧を消さない)。
    func hide(ifOwner owner: ObjectIdentifier) {
        if ownership.owns(owner) { hide() }
    }

    private func hide() {
        state = nil
        lookedUp = nil
        pendingWheel = 0
        listView.clearHover()
        guard isVisible else { return }
        fader.hide(self, animated: false)
    }

    /// 行が押された。state を先に進めておくのは、本体の返事で選択が戻ったと数えて一覧が先頭へ動かないようにするため (OwnCandidateList.next)。
    /// 描き直しは、本体の返事を受けた fill がする。
    func click(_ index: Int) {
        guard let current = state, current.candidates.indices.contains(index) else { return }
        state = OwnCandidateList.clicked(current, index: index)
        onSelect?(index)
    }

    private func wheel(_ event: NSEvent) {
        guard let current = state else { return }
        let step = OwnCandidateList.wheelRows(pending: pendingWheel, delta: event.scrollingDeltaY, precise: event.hasPreciseScrollingDeltas,
                                              metrics: Self.metrics)
        pendingWheel = step.pending
        let next = OwnCandidateList.scrolled(current, by: step.rows)
        guard next.top != current.top else { return }
        state = next
        listView.update(next, announce: false)
        markView.update(count: next.candidates.count, top: next.top)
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
        backdrop.needsDisplay = true
        listView.needsDisplay = true
        markView.needsDisplay = true
        bandView.displayOptionsChanged()
        invalidateShadow()
    }
}

/// 選んだ候補の意味の帯 (要件 190)。一覧の下に、細い線で分けて 3 行まで出す。高さはいつも同じで、意味の無い候補では空けておく。クリックは受けない。
private final class OwnCandidateBandView: NSView {
    private let label = MeaningLabel.make(width: 0)

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        addSubview(label)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    /// 帯の枠を決める。字の欄はいつも 3 行分の高さで、上からつめて出る。
    func place(_ rect: NSRect) {
        frame = rect
        let width = max(0, rect.width - OwnCandidateList.bandLeading - OwnCandidateList.bandTrailing)
        label.preferredMaxLayoutWidth = width
        label.frame = NSRect(x: OwnCandidateList.bandLeading, y: OwnCandidateList.bandTop, width: width, height: MeaningLabel.maxHeight)
    }

    func update(_ text: String?) {
        let text = text ?? ""
        if label.stringValue != text { label.stringValue = text }
        displayOptionsChanged()
    }

    /// 字と線の色は「コントラストを上げる」などで変わるので、出すたびに読み直す。
    func displayOptionsChanged() {
        label.textColor = PanelPalette.labelColor(\.number)
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        let palette = PanelPalette.current(effectiveAppearance)
        palette.edge.nsColor.setFill()
        NSRect(x: 0, y: 0, width: bounds.width, height: CGFloat(palette.edgeWidth)).fill(using: .sourceOver)
    }
}

/// 続きの印 (要件 190)。窓の、一覧の部分と同じ大きさで、右の端に細い棒を 1 本だけ描く。クリックもホイールも一覧に通す。読み上げは一覧の値 (「7 / 24」) に任せる。
private final class OwnCandidateMarkView: NSView {
    private var count = 0
    private var top = 0

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }
    override func isAccessibilityElement() -> Bool { false }

    func update(count: Int, top: Int) {
        self.count = count
        self.top = top
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let mark = OwnCandidateList.positionMark(count: count, top: top, window: bounds.size) else { return }
        PanelPalette.current(effectiveAppearance).number.nsColor.setFill()
        NSBezierPath(roundedRect: mark, xRadius: mark.width / 2, yRadius: mark.width / 2).fill()
    }
}

/// 一覧の中身。座標は左上が原点。選んだ行は角丸の面とふち、マウスを乗せた行は薄く塗る (格子の「氷」と同じ色)。
/// 行の中に意味を 1 行で (要件 190)、行の右に、注釈 (英訳・全角・半角) と、候補が #rrggbb などのときの色見本を出す (要件 173 第 2 段)。読み上げは候補の文字のまま。
/// VoiceOver には候補の一覧として、見えている行ごとの要素を返し、選択が動いたら読み上げる (格子と同じ)。
private final class OwnCandidateListView: NSView {
    var onClick: ((Int) -> Void)?
    var onWheel: ((NSEvent) -> Void)?

    /// いま描いてある中身。
    private(set) var state: OwnCandidateList.State?
    private var rows: [OwnCandidateList.Row] = []
    /// マウスを乗せた行 (上から何行目か)。
    private var hovered: Int?
    private var trackingArea: NSTrackingArea?
    private var rowElements: [GridCellAccessibilityElement] = []

    override var isFlipped: Bool { true }
    override var isOpaque: Bool { false }

    static func noteWidth(_ note: String?) -> CGFloat? {
        note.map { ($0 as NSString).size(withAttributes: [.font: OwnCandidateList.noteFont]).width }
    }

    static func textWidth(_ text: String) -> CGFloat {
        (text as NSString).size(withAttributes: [.font: OwnCandidatePanel.look.candidateFont]).width
    }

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
        let height = OwnCandidatePanel.metrics.rowHeight
        return NSRect(x: 0, y: CGFloat(row) * height, width: bounds.width, height: height)
    }

    private func row(at event: NSEvent) -> Int? {
        let point = convert(event.locationInWindow, from: nil)
        return rows.indices.first { rowRect($0).contains(point) }
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let state else { return }
        let look = OwnCandidatePanel.look
        let font = look.candidateFont
        let lineHeight = ceil(font.ascender - font.descender + font.leading)
        let numberFont = look.numberFont
        let numberLineHeight = ceil(numberFont.ascender - numberFont.descender + numberFont.leading)
        let noteFont = OwnCandidateList.noteFont
        let noteLineHeight = ceil(noteFont.ascender - noteFont.descender + noteFont.leading)
        let meaningFont = OwnCandidateList.meaningFont
        let meaningLineHeight = ceil(meaningFont.ascender - meaningFont.descender + meaningFont.leading)
        let palette = PanelPalette.current(effectiveAppearance)
        let paint = PanelPaint.current(look, effectiveAppearance)
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = .byTruncatingTail
        let leading = OwnCandidateList.leading(predicting: state.predicting, metrics: OwnCandidatePanel.metrics)
        for (position, row) in rows.enumerated() {
            let rect = rowRect(position)
            let isSelected = row.index == state.selected
            let isHovered = !isSelected && position == hovered
            let highlight = rect.insetBy(dx: PanelLook.rowMargin, dy: PanelLook.rowMargin)
            if isSelected {
                palette.drawSelection(in: highlight, radius: look.rowRadius)
            } else if isHovered {
                paint.hover.setFill()
                NSBezierPath(roundedRect: highlight, xRadius: look.rowRadius, yRadius: look.rowRadius).fill()
            }
            if let number = row.number {
                (String(number) as NSString).draw(
                    with: NSRect(x: 7, y: rect.minY + (rect.height - numberLineHeight) / 2, width: leading - 7, height: numberLineHeight),
                    options: [.usesLineFragmentOrigin],
                    attributes: [.font: numberFont,
                                 .foregroundColor: isSelected ? paint.selectedNumber : isHovered ? paint.hoveredNumber : paint.number])
            }
            let text = state.candidates[row.index]
            let note = state.note(row.index)
            let color = OwnCandidateList.color(text)
            let meaning = state.rowMeaning(row.index)
            let layout = OwnCandidateList.rowLayout(rect, leading: leading, noteWidth: Self.noteWidth(note), swatch: color != nil,
                                                    meaningAfter: meaning == nil ? nil : Self.textWidth(text))
            (text as NSString).draw(
                with: NSRect(x: layout.text.minX, y: rect.minY + (rect.height - lineHeight) / 2, width: layout.text.width, height: lineHeight),
                options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                attributes: [.font: font, .paragraphStyle: paragraph,
                             .foregroundColor: isSelected ? paint.selectedText : paint.text])
            if let meaning, let meaningRect = layout.meaning {
                (meaning as NSString).draw(
                    with: NSRect(x: meaningRect.minX, y: rect.minY + (rect.height - meaningLineHeight) / 2, width: meaningRect.width, height: meaningLineHeight),
                    options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                    attributes: [.font: meaningFont, .paragraphStyle: paragraph,
                                 .foregroundColor: isSelected ? paint.selectedNumber : isHovered ? paint.hoveredNumber : paint.number])
            }
            if let note, let noteRect = layout.note {
                (note as NSString).draw(
                    with: NSRect(x: noteRect.minX, y: rect.minY + (rect.height - noteLineHeight) / 2, width: noteRect.width, height: noteLineHeight),
                    options: [.usesLineFragmentOrigin, .truncatesLastVisibleLine],
                    attributes: [.font: noteFont, .paragraphStyle: paragraph,
                                 .foregroundColor: isSelected ? paint.selectedNumber : isHovered ? paint.hoveredNote : paint.note])
            }
            if let color, let swatchRect = layout.swatch { drawSwatch(color, in: swatchRect, edge: isSelected ? paint.selectedText : paint.number) }
        }
    }

    /// 色見本。透ける色は市松の上に重ねる。白・黒・透明でも、ライトとダークのどちらでも形が分かるように縁を付ける。
    private func drawSwatch(_ color: OwnCandidateList.RGBA, in rect: NSRect, edge: NSColor) {
        let shape = NSBezierPath(roundedRect: rect, xRadius: 3, yRadius: 3)
        NSGraphicsContext.saveGraphicsState()
        shape.addClip()
        if color.alpha < 255 {
            NSColor.white.setFill()
            rect.fill()
            NSColor(white: 0.75, alpha: 1).setFill()
            let side = rect.height / 3
            for row in 0..<3 {
                for column in 0...Int(rect.width / side) where (row + column) % 2 == 0 {
                    NSRect(x: rect.minX + CGFloat(column) * side, y: rect.minY + CGFloat(row) * side, width: side, height: side).fill()
                }
            }
        }
        NSColor(srgbRed: CGFloat(color.red) / 255, green: CGFloat(color.green) / 255, blue: CGFloat(color.blue) / 255,
                alpha: CGFloat(color.alpha) / 255).setFill()
        rect.fill(using: .sourceOver)
        NSGraphicsContext.restoreGraphicsState()
        edge.setStroke()
        let border = NSBezierPath(roundedRect: rect.insetBy(dx: 0.5, dy: 0.5), xRadius: 2.5, yRadius: 2.5)
        border.lineWidth = 1
        border.stroke()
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
