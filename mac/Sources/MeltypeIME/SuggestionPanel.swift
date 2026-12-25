// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import QuartzCore

/// 辞書の登録提案の 1 件。
struct SuggestionItem: Equatable {
    let reading: String
    let word: String
}

/// 辞書の登録提案を連続クリックで処理するための小さなフローティングパネル。
/// macOS の入力メニュー (NSMenu) は項目をクリックすると OS の仕様で必ず閉じるため、
/// 複数の提案を続けて処理できるよう、フォーカスを奪わないパネル (nonactivatingPanel) に並べる。
/// 1 件処理するたびに上端の位置を固定したまま、処理した行だけを短く畳んで消し (要件 114)、0 件になったら自動で閉じる。
/// 残りの行は作り直さない。「視差効果を減らす」が ON なら畳む動きを付けずにすぐ消す。
/// 提案が 4 件以上たまっていれば、次の提案を下から入れる。処理した直後の 0.3 秒は次の処理を受けない (要件 132)。
final class SuggestionPanel {
    static let shared = SuggestionPanel()

    static let panelWidth: CGFloat = 380
    static let headerHeight: CGFloat = 36
    static let rowHeight: CGFloat = 50
    static let errorHeight: CGFloat = 24
    static let padding: CGFloat = 12
    static let cornerRadius: CGFloat = 10
    static let maxDisplayWordLength = 20
    /// 処理した行を畳む長さ (要件 114)。目で追えて、続けて押すのを待たせない短さ。
    static let collapseBaseDuration: TimeInterval = 0.2
    /// 1 件処理した後、次の「登録」「登録しない」を受けない長さ (要件 132)。並びを替えた時 (登録に失敗したらエラーの文を出した時) から数える。
    /// ダブルクリックの 2 回目が、繰り上がった次の語の同じボタンに当たって 2 件処理されるのを防ぐ。
    /// 続けて押す人を待たせないよう、macOS がダブルクリックと見なす間隔 (既定で 0.5 秒) までは延ばさない。
    static let clickGuardInterval: TimeInterval = 0.3

    private var panel: NonActivatingPanel?
    private let maskImage = SuggestionPanel.roundedMask()
    private var items: [SuggestionItem] = []
    private var errorMessage: String?
    private var anchor: NSPoint = .zero
    private var topRight: NSPoint?
    private var ownerID: ObjectIdentifier?
    private var isHandlingClick = false
    /// 前の処理で並びを替えた時刻 (ProcessInfo.systemUptime。合わせ直しで戻らない時計)。閉じたら消す。
    private var lastAppliedAt: TimeInterval?
    private var onAccept: ((SuggestionItem) -> (error: String?, remaining: [SuggestionItem]))?
    private var onReject: ((SuggestionItem) -> [SuggestionItem])?
    private var mouseMonitor: Any?

    // 画面の部品 (行は items と同じ順に並ぶ。1 件処理しても残りの行は作り直さない)
    private var container: SuggestionFlippedView?
    private var closeButton: NSButton?
    private var rows: [SuggestionRowView] = []
    private var errorLabel: NSTextField?
    /// 畳む動きの世代。閉じた・作り直したら進め、古い動きの後始末を取り消す。
    private var layoutGeneration = 0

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
        self.lastAppliedAt = nil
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
        layoutGeneration &+= 1
        panel?.orderOut(nil)
        items = []
        errorMessage = nil
        topRight = nil
        ownerID = nil
        isHandlingClick = false
        lastAppliedAt = nil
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

    /// index 番目の行の上端 (パネルの上からの距離)。行の間には 1pt の区切り線が入る。
    static func rowTop(index: Int) -> CGFloat {
        padding + headerHeight + CGFloat(max(0, index)) * (rowHeight + 1)
    }

    /// エラーの文の上端 (パネルの上からの距離)。最後の行の下に 4pt 空けた枠の中に、さらに 4pt 下げて置く。
    static func errorLabelTop(itemCount: Int) -> CGFloat {
        rowTop(index: max(1, itemCount)) - 1 + 8
    }

    /// 処理の後に残った提案 (new) が、前の並び (old) から何行かを抜いただけの並びなら、抜いた行の番号 (old の中、小さい順) を返す。
    /// 何も抜いていなければ空。新しい提案が加わった・順番が変わったなど、抜いただけでないなら nil (末尾に足しただけかどうかは rowChange が見る)。
    static func removedIndices(old: [SuggestionItem], new: [SuggestionItem]) -> [Int]? {
        guard new.count <= old.count else { return nil }
        var removed: [Int] = []
        var next = 0
        for (index, item) in old.enumerated() {
            if next < new.count, new[next] == item {
                next += 1
            } else {
                removed.append(index)
            }
        }
        return next == new.count ? removed : nil
    }

    /// 処理の後に残った提案 (new) が、前の並び (old) から行を抜き、末尾に次の提案を足しただけなら、抜いた行の番号と足した数を返す (要件 132)。
    /// 一度に出す提案は 3 件までなので、4 件以上たまっていると、1 件処理するたびに次の提案が末尾に入る。
    /// 足した行があるときは、1 行以上抜けていて、残る行が 1 つ以上あり、足した行が前の並びに無いことも確かめる。
    /// この形でなければ (新しい提案が先頭や途中に入った・順番が変わったなど) nil。そのときは全部作り直す。
    static func rowChange(old: [SuggestionItem], new: [SuggestionItem]) -> (removed: [Int], appended: Int)? {
        for appended in 0...new.count {
            let kept = Array(new.dropLast(appended))
            guard let removed = removedIndices(old: old, new: kept) else { continue }
            if appended == 0 { return (removed, 0) }
            let isRefill = !removed.isEmpty && !kept.isEmpty && !new.suffix(appended).contains(where: old.contains)
            return isRefill ? (removed, appended) : nil
        }
        return nil
    }

    /// 末尾に足す行の、始めの上端 (offset は足す行の中の番号)。今のパネルの下端のすぐ外に置き、そこから上へ入れる (要件 132)。
    /// 最後の行の 1 行下から始めると、エラーの文が出ていた (パネルが伸びていた) ときに、行がその場所に急に現れる。
    static func appendedRowStartTop(offset: Int, oldCount: Int, hadError: Bool) -> CGFloat {
        panelHeight(itemCount: oldCount, hasError: hadError) + CGFloat(offset) * (rowHeight + 1)
    }

    /// 次の「登録」「登録しない」を受けてよいか (要件 132)。appliedAt は、前の処理で並びを替えた時刻 (まだ処理していなければ nil)。
    static func acceptsClick(now: TimeInterval, appliedAt: TimeInterval?) -> Bool {
        guard let appliedAt else { return true }
        return now - appliedAt >= clickGuardInterval
    }

    /// 行を抜いた後、押した行 (clickedIndex、old の番号) の代わりに選ぶ行の番号 (残りの並びの中)。
    /// 押した行が残っていればその行、消えていれば、その位置に繰り上がった次の行 (最後の行だったなら新しい最後の行)。残りが 0 件なら nil。
    static func indexAfterRemoval(clickedIndex: Int, removed: [Int], remainingCount: Int) -> Int? {
        guard remainingCount > 0 else { return nil }
        let removedBefore = removed.filter { $0 < clickedIndex }.count
        let index = max(0, clickedIndex - removedBefore)
        return min(index, remainingCount - 1)
    }

    /// 畳む動きの長さ。「視差効果を減らす」なら 0 (動かさずにすぐ消す)。
    static func collapseDuration(reduceMotion: Bool) -> TimeInterval {
        reduceMotion ? 0 : collapseBaseDuration
    }

    /// 処理したあとに VoiceOver で読み上げる文。登録できなかったときはエラーの文を、そうでなければ残りの件数を伝える。
    static func announcement(word: String, accepted: Bool, error: String?, remaining: Int) -> String {
        let shown = displayWord(word)
        if let error, !error.isEmpty {
            return "「\(shown)」を登録できませんでした。\(error)"
        }
        let done = accepted ? "「\(shown)」を登録しました。" : "「\(shown)」は登録しません。"
        return done + (remaining > 0 ? "残り \(remaining) 件。" : "提案はもうありません。")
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

    /// 今の items と errorMessage に合わせた表示枠 (右上を固定する)。topRight も更新する。
    private func nextFrame() -> NSRect {
        let size = NSSize(width: Self.panelWidth, height: Self.panelHeight(itemCount: items.count, hasError: errorMessage != nil))
        let targetPoint = topRight ?? anchor
        let screen = NSScreen.screens.first { $0.frame.contains(targetPoint) } ?? NSScreen.main
        let visibleFrame = screen?.visibleFrame ?? NSRect(origin: .zero, size: NSSize(width: 1440, height: 900))
        let frame = Self.panelFrame(size: size, anchor: anchor, topRight: topRight, visibleFrame: visibleFrame)
        topRight = NSPoint(x: frame.maxX, y: frame.maxY)
        return frame
    }

    /// 中身を全部作る (初めて出すとき・処理の後の並びが「行を抜いて末尾に足しただけ」でないとき)。
    private func rebuildContent() {
        layoutGeneration &+= 1
        let frame = nextFrame()
        let size = frame.size

        let effect = NSVisualEffectView(frame: NSRect(origin: .zero, size: size))
        effect.material = .popover
        effect.blendingMode = .behindWindow
        effect.state = .active
        effect.maskImage = maskImage

        // パネルの高さが変わっても、上端からの位置を保つ (反転した座標なので、行は上から並んだまま)。
        let container = SuggestionFlippedView(frame: NSRect(origin: .zero, size: size))
        container.autoresizingMask = [.width, .height]

        // ヘッダー行
        let y = Self.padding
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

        // 提案の行 (1 行 = 1 つのビュー。区切り線は行の下端に持ち、最後の行では隠す)
        var rows: [SuggestionRowView] = []
        for (index, item) in items.enumerated() {
            let row = makeRow(item)
            row.frame = Self.rowFrame(index: index)
            container.addSubview(row)
            rows.append(row)
        }

        effect.addSubview(container)
        self.container = container
        self.closeButton = closeButton
        self.rows = rows
        self.errorLabel = nil
        updateErrorLabel(placeAtTarget: true)
        updateDividers()
        updateKeyViewLoop()

        let panel = self.panel ?? makePanel(frame: frame)
        panel.contentView = effect
        panel.setFrame(frame, display: true)
        panel.invalidateShadow()
        panel.orderFrontRegardless()
        self.panel = panel
    }

    private func makeRow(_ item: SuggestionItem) -> SuggestionRowView {
        SuggestionRowView(item: item, target: self, accept: #selector(acceptClicked(_:)), reject: #selector(rejectClicked(_:)))
    }

    /// index 番目の行のビューの枠 (コンテナーの中)。高さは区切り線の 1pt を含む。
    private static func rowFrame(index: Int) -> NSRect {
        NSRect(x: 0, y: rowTop(index: index), width: panelWidth, height: rowHeight + 1)
    }

    /// 今の行の数でのエラーの文の枠 (コンテナーの中)。
    private func errorLabelFrame() -> NSRect {
        NSRect(x: Self.padding, y: Self.errorLabelTop(itemCount: rows.count), width: Self.panelWidth - Self.padding * 2, height: 16)
    }

    /// エラーの文を出す・消す。placeAtTarget なら今の行の数での位置に置く (false なら、もう出ている文は今の位置のままにする)。
    private func updateErrorLabel(placeAtTarget: Bool) {
        guard let container else { return }
        guard let errorMessage else {
            errorLabel?.removeFromSuperview()
            errorLabel = nil
            return
        }
        // 登録失敗時のエラーメッセージ (モーダルで操作を止めない)
        let isNew = errorLabel == nil
        let label = errorLabel ?? {
            let label = NSTextField(labelWithString: "")
            label.font = .systemFont(ofSize: 11)
            label.textColor = .systemRed
            label.lineBreakMode = .byTruncatingTail
            container.addSubview(label)
            return label
        }()
        label.stringValue = errorMessage
        label.toolTip = errorMessage
        if placeAtTarget || isNew { label.frame = errorLabelFrame() }
        errorLabel = label
    }

    /// 最後の行だけ区切り線を隠す。
    private func updateDividers() {
        for (index, row) in rows.enumerated() {
            row.divider.isHidden = index == rows.count - 1
        }
    }

    /// キーボードで移る順番 (閉じる → 各行の「登録」→「登録しない」→ 閉じる) を、今の行に合わせてつなぎ直す。
    private func updateKeyViewLoop() {
        guard let closeButton else { return }
        var previous: NSView = closeButton
        for row in rows {
            previous.nextKeyView = row.acceptButton
            row.acceptButton.nextKeyView = row.rejectButton
            previous = row.rejectButton
        }
        previous.nextKeyView = closeButton
    }

    /// 処理の後の並びに合わせて画面を直す。行を抜いて末尾に足しただけなら、抜いた行だけを畳んで消し、足した行を下から入れ、残りの行は作り直さない。
    /// focusReject: 押したのが「登録しない」なら true (次に選ぶ行でも同じ列のボタンを選ぶ)。
    private func applyRemaining(_ remaining: [SuggestionItem], error: String?, clickedIndex: Int, focusReject: Bool, message: String) {
        // 押してから次のターンまでの間に閉じられた (パネルの外をクリックした・入力メニューから消した) なら、出し直さない。
        guard ownerID != nil else { return }
        let old = items
        let hadError = errorMessage != nil
        items = remaining
        errorMessage = error
        if remaining.isEmpty {
            // 最後の 1 件: 今までどおりすぐ閉じる。
            hide()
            announce(message, element: NSApp as Any)
            return
        }
        guard let panel, let container, panel.isVisible, rows.count == old.count,
              let (removed, appended) = Self.rowChange(old: old, new: remaining) else {
            rebuildContent()
            lastAppliedAt = ProcessInfo.processInfo.systemUptime
            isHandlingClick = false
            moveFocus(clickedIndex: clickedIndex, removed: [], focusReject: focusReject, message: message)
            return
        }

        layoutGeneration &+= 1
        let generation = layoutGeneration
        let removedSet = Set(removed)
        let removedRows = removed.map { rows[$0] }
        var keptBefore = 0
        var collapseTops: [CGFloat] = []   // 抜く行が縮んでいく先 (次に残る行の上端)
        for index in old.indices {
            if removedSet.contains(index) {
                collapseTops.append(Self.rowTop(index: keptBefore))
            } else {
                keptBefore += 1
            }
        }
        rows = rows.enumerated().filter { !removedSet.contains($0.offset) }.map { $0.element }
        for row in removedRows { row.setButtonsEnabled(false) }   // 畳んでいる間に押せない・VoiceOver で選べないように
        // 末尾に入った次の提案 (要件 132)。パネルの下端の外に置いてから、残りの行といっしょに上げる。
        // 半透明にはしない (行を半透明にすると、語と読みの文字が見えなくなる)。
        for (offset, item) in remaining.suffix(appended).enumerated() {
            let row = makeRow(item)
            row.frame = NSRect(x: 0, y: Self.appendedRowStartTop(offset: offset, oldCount: old.count, hadError: hadError),
                               width: Self.panelWidth, height: Self.rowHeight + 1)
            container.addSubview(row)
            rows.append(row)
        }
        updateDividers()
        updateKeyViewLoop()
        // エラーの文: 無くなったならすぐ消す。出ている文はパネルの下端といっしょに動かし、新しい文は行き先に置く。
        updateErrorLabel(placeAtTarget: false)

        let frame = nextFrame()
        let duration = Self.collapseDuration(reduceMotion: NSWorkspace.shared.accessibilityDisplayShouldReduceMotion)
        let currentRows = rows
        let errorTarget = errorLabelFrame()
        let applyLayout = { (animated: Bool) in
            for (index, row) in currentRows.enumerated() {
                let target = Self.rowFrame(index: index)
                if animated { row.animator().frame = target } else { row.frame = target }
            }
            for (row, top) in zip(removedRows, collapseTops) {
                let target = NSRect(x: 0, y: top, width: Self.panelWidth, height: 0)
                if animated {
                    row.animator().frame = target
                    row.animator().alphaValue = 0
                } else {
                    row.frame = target
                    row.alphaValue = 0
                }
            }
            if let label = self.errorLabel {
                if animated { label.animator().frame = errorTarget } else { label.frame = errorTarget }
            }
        }
        let finish = { [weak self] in
            guard let self, self.layoutGeneration == generation else { return }
            for row in removedRows { row.removeFromSuperview() }
            self.panel?.invalidateShadow()
            self.isHandlingClick = false
            self.moveFocus(clickedIndex: clickedIndex, removed: removed, focusReject: focusReject, message: message)
        }

        lastAppliedAt = ProcessInfo.processInfo.systemUptime
        if duration > 0 {
            NSAnimationContext.runAnimationGroup({ context in
                context.duration = duration
                context.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
                applyLayout(true)
                panel.animator().setFrame(frame, display: true)
            }, completionHandler: finish)
        } else {
            applyLayout(false)
            panel.setFrame(frame, display: true)
            finish()
        }
    }

    /// 次に選ぶ行へフォーカスを移し、VoiceOver に消えたことと残りの件数を知らせる。
    private func moveFocus(clickedIndex: Int, removed: [Int], focusReject: Bool, message: String) {
        guard let panel,
              let index = Self.indexAfterRemoval(clickedIndex: clickedIndex, removed: removed, remainingCount: rows.count),
              index < rows.count else {
            let element: Any = self.panel ?? NSApp as Any
            announce(message, element: element)
            return
        }
        let row = rows[index]
        let target: NSButton = focusReject ? row.rejectButton : row.acceptButton
        panel.makeFirstResponder(target)
        // VoiceOver のカーソルを次の行のボタンへ寄せる (画面の並びが変わったことを伝える)。
        NSAccessibility.post(element: panel, notification: .layoutChanged, userInfo: [.uiElements: [target]])
        announce(message, element: panel)
    }

    /// VoiceOver に読み上げてもらう (辞書の管理画面の Views.announce と同じ形)。
    private func announce(_ message: String, element: Any) {
        guard !message.isEmpty else { return }
        NSAccessibility.post(element: element, notification: .announcementRequested, userInfo: [
            .announcement: message,
            .priority: NSAccessibilityPriorityLevel.high.rawValue,
        ])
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

    /// 押されたボタンの行の番号 (今の並びの中)。行は作り直さないので、番号はボタンの tag ではなく行の並びから引く。
    private func rowIndex(of sender: NSButton) -> Int? {
        guard let row = sender.superview as? SuggestionRowView,
              let index = rows.firstIndex(where: { $0 === row }),
              index < items.count else { return nil }
        return index
    }

    /// 今「登録」「登録しない」を受けてよいか。前の処理の途中と、並びを替えてから 0.3 秒の間は受けない (捨てる)。
    private var canHandleClick: Bool {
        !isHandlingClick && Self.acceptsClick(now: ProcessInfo.processInfo.systemUptime, appliedAt: lastAppliedAt)
    }

    @objc private func acceptClicked(_ sender: NSButton) {
        guard canHandleClick, let index = rowIndex(of: sender) else { return }
        isHandlingClick = true
        let item = items[index]
        guard let result = onAccept?(item) else {
            DispatchQueue.main.async { [weak self] in self?.hide() }
            return
        }
        let message = Self.announcement(word: item.word, accepted: true, error: result.error, remaining: result.remaining.count)
        // NSButton のアクション実行中に自分自身を含むビューを外さないよう、次のターンで直す。
        DispatchQueue.main.async { [weak self] in
            self?.applyRemaining(result.remaining, error: result.error, clickedIndex: index, focusReject: false, message: message)
        }
    }

    @objc private func rejectClicked(_ sender: NSButton) {
        guard canHandleClick, let index = rowIndex(of: sender) else { return }
        isHandlingClick = true
        let item = items[index]
        let remaining = onReject?(item) ?? []
        let message = Self.announcement(word: item.word, accepted: false, error: nil, remaining: remaining.count)
        DispatchQueue.main.async { [weak self] in
            self?.applyRemaining(remaining, error: nil, clickedIndex: index, focusReject: true, message: message)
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

/// 提案の 1 行 (語・読み・「登録」「登録しない」・下端の区切り線)。処理するまで作り直さない。
/// 畳むときに中身が行の外へはみ出さないよう、レイヤーで切り抜く。
private final class SuggestionRowView: SuggestionFlippedView {
    let acceptButton: NSButton
    let rejectButton: NSButton
    let divider: NSBox

    init(item: SuggestionItem, target: AnyObject, accept: Selector, reject: Selector) {
        let width = SuggestionPanel.panelWidth
        let padding = SuggestionPanel.padding
        let rejectWidth: CGFloat = 86
        let acceptWidth: CGFloat = 54
        let buttonGap: CGFloat = 6
        let rightEdge = width - padding
        let rejectX = rightEdge - rejectWidth
        let acceptX = rejectX - buttonGap - acceptWidth
        let textWidth = acceptX - padding - 8
        let shown = SuggestionPanel.displayWord(item.word)

        acceptButton = ClickThroughButton(title: "登録", target: target, action: accept)
        rejectButton = ClickThroughButton(title: "登録しない", target: target, action: reject)
        divider = NSBox(frame: NSRect(x: padding, y: SuggestionPanel.rowHeight, width: width - padding * 2, height: 1))
        super.init(frame: NSRect(x: 0, y: 0, width: width, height: SuggestionPanel.rowHeight + 1))
        // 畳む途中の行の文字が、繰り上がる下の行に重ならないよう切り抜く。macOS 14 以降の SDK では NSView は既定で切り抜かないので clipsToBounds を立てる (13.x は既定で切り抜く)。レイヤーの切り抜きは保険
        if #available(macOS 14, *) { clipsToBounds = true }
        wantsLayer = true
        layer?.masksToBounds = true

        let wordLabel = NSTextField(labelWithString: shown)
        wordLabel.font = .systemFont(ofSize: 13, weight: .medium)
        wordLabel.textColor = .labelColor
        wordLabel.lineBreakMode = .byTruncatingTail
        wordLabel.toolTip = item.word
        wordLabel.frame = NSRect(x: padding, y: 8, width: textWidth, height: 18)
        addSubview(wordLabel)

        let readingLabel = NSTextField(labelWithString: item.reading)
        readingLabel.font = .systemFont(ofSize: 11)
        readingLabel.textColor = .secondaryLabelColor
        readingLabel.lineBreakMode = .byTruncatingTail
        readingLabel.toolTip = item.reading
        readingLabel.frame = NSRect(x: padding, y: 27, width: textWidth, height: 15)
        addSubview(readingLabel)

        acceptButton.bezelStyle = .rounded
        acceptButton.controlSize = .small
        acceptButton.bezelColor = .controlAccentColor
        acceptButton.frame = NSRect(x: acceptX, y: 13, width: acceptWidth, height: 24)
        // 「登録」がどの語のボタンかを VoiceOver で分かるようにする (見た目の文字は変えない)。
        acceptButton.setAccessibilityLabel("「\(shown)」を登録")
        addSubview(acceptButton)

        rejectButton.bezelStyle = .rounded
        rejectButton.controlSize = .small
        rejectButton.frame = NSRect(x: rejectX, y: 13, width: rejectWidth, height: 24)
        rejectButton.setAccessibilityLabel("「\(shown)」を登録しない")
        addSubview(rejectButton)

        divider.boxType = .separator
        addSubview(divider)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("init(coder:) is not used")
    }

    func setButtonsEnabled(_ enabled: Bool) {
        acceptButton.isEnabled = enabled
        rejectButton.isEnabled = enabled
    }
}

private final class NonActivatingPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

private final class ClickThroughButton: NSButton {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

private class SuggestionFlippedView: NSView {
    override var isFlipped: Bool { true }
}
