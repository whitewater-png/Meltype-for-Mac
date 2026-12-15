// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 辞書の登録提案の 1 件。
struct SuggestionItem: Equatable {
    let reading: String
    let word: String
}

/// 辞書の登録提案を連続クリックで処理するための小さなフローティングパネル。
/// macOS の入力メニュー (NSMenu) は項目をクリックすると OS の仕様で必ず閉じるため、
/// 複数の提案を続けて処理できるよう、フォーカスを奪わないパネル (nonactivatingPanel) に並べる。
/// 1 件処理するたびに上端の位置を固定したままリストを更新し、0 件になったら自動で閉じる。
final class SuggestionPanel {
    static let shared = SuggestionPanel()

    static let panelWidth: CGFloat = 380
    static let headerHeight: CGFloat = 36
    static let rowHeight: CGFloat = 50
    static let errorHeight: CGFloat = 24
    static let padding: CGFloat = 12
    static let cornerRadius: CGFloat = 10
    static let maxDisplayWordLength = 20

    private var panel: NonActivatingPanel?
    private let maskImage = SuggestionPanel.roundedMask()
    private var items: [SuggestionItem] = []
    private var errorMessage: String?
    private var anchor: NSPoint = .zero
    private var topRight: NSPoint?
    private var ownerID: ObjectIdentifier?
    private var isHandlingClick = false
    private var onAccept: ((SuggestionItem) -> (error: String?, remaining: [SuggestionItem]))?
    private var onReject: ((SuggestionItem) -> [SuggestionItem])?
    private var mouseMonitor: Any?

    private init() {}

    /// パネルを表示する (すでに表示中なら内容を差し替える)。提案が空なら閉じる。
    func show(
        items: [SuggestionItem],
        at point: NSPoint,
        owner: ObjectIdentifier,
        onAccept: @escaping (SuggestionItem) -> (error: String?, remaining: [SuggestionItem]),
        onReject: @escaping (SuggestionItem) -> [SuggestionItem]
    ) {
        guard !items.isEmpty else {
            hide()
            return
        }
        self.items = items
        self.errorMessage = nil
        self.anchor = point
        self.topRight = nil
        self.ownerID = owner
        self.isHandlingClick = false
        self.onAccept = onAccept
        self.onReject = onReject
        rebuildContent()
        installMonitor()
    }

    /// 指定した所有者が開いたパネルであれば閉じる (コントローラーの deinit から呼ぶ)。
    func hide(ifOwner owner: ObjectIdentifier) {
        let close = { [weak self] in
            guard let self, self.ownerID == owner else { return }
            self.hide()
        }
        if Thread.isMainThread {
            close()
        } else {
            DispatchQueue.main.async(execute: close)
        }
    }

    /// パネルを閉じてイベント監視を解除する。
    func hide() {
        removeMonitor()
        panel?.orderOut(nil)
        items = []
        errorMessage = nil
        topRight = nil
        ownerID = nil
        isHandlingClick = false
        onAccept = nil
        onReject = nil
    }

    // ---- レイアウトの純粋な計算 (IMESelfTest で確かめる) ----

    /// 表示用の語。上限を超えたら先頭だけにして「…」を付ける (登録する語自体は省略しない)。
    static func displayWord(_ word: String) -> String {
        word.count > maxDisplayWordLength ? String(word.prefix(maxDisplayWordLength)) + "…" : word
    }

    /// 件数とエラー表示の有無からパネルの高さを計算する。
    static func panelHeight(itemCount: Int, hasError: Bool) -> CGFloat {
        let rows = max(1, itemCount)
        let separators = CGFloat(max(0, rows - 1))
        let errorBlock: CGFloat = hasError ? errorHeight + 4 : 0
        return padding * 2 + headerHeight + CGFloat(rows) * rowHeight + separators + errorBlock
    }

    /// パネルの表示枠 (画面座標) を計算する。
    /// 初回 (topRight == nil) はクリック位置付近に置き、更新時 (topRight != nil) は右上を固定して
    /// 上の行から連続クリックしたときに次の行が同じ位置へ繰り上がるようにする。
    static func panelFrame(size: NSSize, anchor: NSPoint, topRight: NSPoint?, visibleFrame: NSRect) -> NSRect {
        let margin: CGFloat = 8
        let rawX: CGFloat
        let rawY: CGFloat
        if let topRight {
            rawX = topRight.x - size.width
            rawY = topRight.y - size.height
        } else {
            rawX = anchor.x - size.width + 24
            rawY = anchor.y - size.height + 16
        }
        let x: CGFloat
        if size.width + margin * 2 <= visibleFrame.width {
            x = min(max(rawX, visibleFrame.minX + margin), visibleFrame.maxX - size.width - margin)
        } else {
            x = visibleFrame.minX
        }
        let y: CGFloat
        if size.height + margin * 2 <= visibleFrame.height {
            y = min(max(rawY, visibleFrame.minY + margin), visibleFrame.maxY - size.height - margin)
        } else {
            y = visibleFrame.minY
        }
        return NSRect(x: x, y: y, width: size.width, height: size.height)
    }

    // ---- 画面の組み立て ----

    private func rebuildContent() {
        let size = NSSize(width: Self.panelWidth, height: Self.panelHeight(itemCount: items.count, hasError: errorMessage != nil))
        let targetPoint = topRight ?? anchor
        let screen = NSScreen.screens.first { $0.frame.contains(targetPoint) } ?? NSScreen.main
        let visibleFrame = screen?.visibleFrame ?? NSRect(origin: .zero, size: NSSize(width: 1440, height: 900))
        let frame = Self.panelFrame(size: size, anchor: anchor, topRight: topRight, visibleFrame: visibleFrame)
        topRight = NSPoint(x: frame.maxX, y: frame.maxY)

        let effect = NSVisualEffectView(frame: NSRect(origin: .zero, size: size))
        effect.material = .popover
        effect.blendingMode = .behindWindow
        effect.state = .active
        effect.maskImage = maskImage

        let container = FlippedView(frame: NSRect(origin: .zero, size: size))
        var y = Self.padding

        // ヘッダー行
        let title = NSTextField(labelWithString: "辞書の登録提案")
        title.font = .systemFont(ofSize: 13, weight: .semibold)
        title.textColor = .labelColor
        title.frame = NSRect(x: Self.padding, y: y + 6, width: Self.panelWidth - Self.padding * 2 - 64, height: 20)
        container.addSubview(title)

        let closeButton = ClickThroughButton(title: "閉じる", target: self, action: #selector(closeClicked(_:)))
        closeButton.bezelStyle = .rounded
        closeButton.controlSize = .small
        closeButton.font = .systemFont(ofSize: 11)
        closeButton.frame = NSRect(x: Self.panelWidth - Self.padding - 58, y: y + 4, width: 58, height: 24)
        container.addSubview(closeButton)
        y += Self.headerHeight

        // 提案の行
        for (index, item) in items.enumerated() {
            if index > 0 {
                let divider = NSBox(frame: NSRect(x: Self.padding, y: y, width: Self.panelWidth - Self.padding * 2, height: 1))
                divider.boxType = .separator
                container.addSubview(divider)
                y += 1
            }

            let rejectWidth: CGFloat = 86
            let acceptWidth: CGFloat = 54
            let buttonGap: CGFloat = 6
            let rightEdge = Self.panelWidth - Self.padding
            let rejectX = rightEdge - rejectWidth
            let acceptX = rejectX - buttonGap - acceptWidth
            let textWidth = acceptX - Self.padding - 8

            let wordLabel = NSTextField(labelWithString: Self.displayWord(item.word))
            wordLabel.font = .systemFont(ofSize: 13, weight: .medium)
            wordLabel.textColor = .labelColor
            wordLabel.lineBreakMode = .byTruncatingTail
            wordLabel.toolTip = item.word
            wordLabel.frame = NSRect(x: Self.padding, y: y + 8, width: textWidth, height: 18)
            container.addSubview(wordLabel)

            let readingLabel = NSTextField(labelWithString: item.reading)
            readingLabel.font = .systemFont(ofSize: 11)
            readingLabel.textColor = .secondaryLabelColor
            readingLabel.lineBreakMode = .byTruncatingTail
            readingLabel.toolTip = item.reading
            readingLabel.frame = NSRect(x: Self.padding, y: y + 27, width: textWidth, height: 15)
            container.addSubview(readingLabel)

            let acceptButton = ClickThroughButton(title: "登録", target: self, action: #selector(acceptClicked(_:)))
            acceptButton.tag = index
            acceptButton.bezelStyle = .rounded
            acceptButton.controlSize = .small
            acceptButton.bezelColor = .controlAccentColor
            acceptButton.frame = NSRect(x: acceptX, y: y + 13, width: acceptWidth, height: 24)
            container.addSubview(acceptButton)

            let rejectButton = ClickThroughButton(title: "登録しない", target: self, action: #selector(rejectClicked(_:)))
            rejectButton.tag = index
            rejectButton.bezelStyle = .rounded
            rejectButton.controlSize = .small
            rejectButton.frame = NSRect(x: rejectX, y: y + 13, width: rejectWidth, height: 24)
            container.addSubview(rejectButton)

            y += Self.rowHeight
        }

        // 登録失敗時のエラーメッセージ (モーダルで操作を止めない)
        if let errorMessage {
            y += 4
            let errorLabel = NSTextField(labelWithString: errorMessage)
            errorLabel.font = .systemFont(ofSize: 11)
            errorLabel.textColor = .systemRed
            errorLabel.lineBreakMode = .byTruncatingTail
            errorLabel.toolTip = errorMessage
            errorLabel.frame = NSRect(x: Self.padding, y: y + 4, width: Self.panelWidth - Self.padding * 2, height: 16)
            container.addSubview(errorLabel)
        }

        effect.addSubview(container)

        let panel = self.panel ?? makePanel(frame: frame)
        panel.contentView = effect
        panel.setFrame(frame, display: true)
        panel.invalidateShadow()
        panel.orderFrontRegardless()
        self.panel = panel
    }

    private func makePanel(frame: NSRect) -> NonActivatingPanel {
        let panel = NonActivatingPanel(
            contentRect: frame,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.ignoresMouseEvents = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.level = .popUpMenu
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        return panel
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

    // ---- アクション ----

    @objc private func acceptClicked(_ sender: NSButton) {
        guard !isHandlingClick else { return }
        let index = sender.tag
        guard index >= 0, index < items.count else { return }
        isHandlingClick = true
        let item = items[index]
        guard let result = onAccept?(item) else {
            DispatchQueue.main.async { [weak self] in self?.hide() }
            return
        }
        errorMessage = result.error
        items = result.remaining
        // NSButton のアクション実行中に自分自身を含む contentView を破棄しないよう、次のターンで差し替える。
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.isHandlingClick = false
            if self.items.isEmpty {
                self.hide()
            } else {
                self.rebuildContent()
            }
        }
    }

    @objc private func rejectClicked(_ sender: NSButton) {
        guard !isHandlingClick else { return }
        let index = sender.tag
        guard index >= 0, index < items.count else { return }
        isHandlingClick = true
        let item = items[index]
        let remaining = onReject?(item) ?? []
        errorMessage = nil
        items = remaining
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.isHandlingClick = false
            if self.items.isEmpty {
                self.hide()
            } else {
                self.rebuildContent()
            }
        }
    }

    @objc private func closeClicked(_ sender: Any?) {
        DispatchQueue.main.async { [weak self] in self?.hide() }
    }

    // ---- パネル外クリックで閉じる (キー監視は入力監視権限を要求するため使わない) ----

    private func installMonitor() {
        removeMonitor()
        mouseMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            guard let self, let panel = self.panel, panel.isVisible else { return }
            if !panel.frame.contains(NSEvent.mouseLocation) {
                self.hide()
            }
        }
    }

    private func removeMonitor() {
        if let mouseMonitor {
            NSEvent.removeMonitor(mouseMonitor)
            self.mouseMonitor = nil
        }
    }
}

private final class NonActivatingPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

private final class ClickThroughButton: NSButton {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

private final class FlippedView: NSView {
    override var isFlipped: Bool { true }
}
