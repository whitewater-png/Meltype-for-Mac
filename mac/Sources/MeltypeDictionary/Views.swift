// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// キーボードで操作できる一覧: Delete (⌫ / ⌦、⌘ 付きも) で削除、Return / Enter で編集、Space で切り替え (専門用語集の分野)。
final class KeyTableView: NSTableView {
    var onDelete: (() -> Void)?
    var onActivate: (() -> Void)?
    var onSpace: (() -> Void)?
    /// 右クリックした行に合わせて出すメニュー (クリックした行が選ばれていなければ、その行だけを選び直す)。
    var contextMenu: (() -> NSMenu?)?

    override func keyDown(with event: NSEvent) {
        let modifiers = event.modifierFlags.intersection([.command, .option, .control, .shift])
        let key = Int(event.keyCode)
        // Delete (⌫)・Forward Delete (⌦)。⌘ 付きも (Finder と同じ)
        if [51, 117].contains(key), modifiers.isEmpty || modifiers == .command, let onDelete {
            onDelete()
            return
        }
        // Return・テンキーの Enter
        if [36, 76].contains(key), modifiers.isEmpty, let onActivate {
            onActivate()
            return
        }
        // Space
        if key == 49, modifiers.isEmpty, let onSpace {
            onSpace()
            return
        }
        super.keyDown(with: event)
    }

    override func menu(for event: NSEvent) -> NSMenu? {
        let row = self.row(at: convert(event.locationInWindow, from: nil))
        if row >= 0, !selectedRowIndexes.contains(row) {
            selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false)
        }
        return contextMenu?() ?? super.menu(for: event)
    }
}

/// 枠の無いボタン。字の左端を、上の行の字とそろえる (枠の無いボタンは、字の左に 2pt の余白を持つ)。
final class FlushButton: NSButton {
    override var alignmentRectInsets: NSEdgeInsets { NSEdgeInsets(top: 0, left: 2, bottom: 0, right: 0) }
}

/// ファイルを落とせる画面の地 (ユーザー辞書の一覧へ .txt を落として取り込む。要件 100 D5)。
/// 一覧 (NSTableView) ではなく、画面全体の地で受ける (一覧が空のときの案内は一覧の上に重ねてあり、一覧で受けると案内の上に落とせないため)。
/// 一覧・案内は落とし先として登録しないので、その上に落としたファイルも、親のこの view に届く。
final class FileDropView: NSView {
    /// 落としたファイルの URL のうち、受けるもの (受けないときは nil)。
    var acceptedFile: (([URL]) -> URL?)?
    /// 受けたファイル (落とし終わった後に、次の周回で呼ぶ)。
    var onDrop: ((URL) -> Void)?
    /// 重ねている間、この view の周りに枠を描く (落とせる場所を見せる)。
    weak var highlightTarget: NSView?
    private var highlighted = false {
        didSet { if highlighted != oldValue { needsDisplay = true } }
    }

    func enableFileDrop() {
        registerForDraggedTypes([.fileURL])
    }

    private func file(from info: NSDraggingInfo) -> URL? {
        let objects = info.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) ?? []
        return acceptedFile?(objects.compactMap { $0 as? URL })
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        highlighted = file(from: sender) != nil
        return highlighted ? .copy : []
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        highlighted ? .copy : []
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        highlighted = false
    }

    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool {
        file(from: sender) != nil
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        highlighted = false
        guard let url = file(from: sender) else { return false }
        // 取り込みの知らせ (シート) は、ドラッグを終えてから出す (落とした元の Finder を待たせない)
        DispatchQueue.main.async { [weak self] in self?.onDrop?(url) }
        return true
    }

    override func concludeDragOperation(_ sender: NSDraggingInfo?) {
        highlighted = false
    }

    /// ドラッグがどう終わっても (Esc で取りやめ・ほかの窓へ落とした・draggingExited が来なかった) 枠を消す。
    /// NSView 自体はこのメソッドを実装していないので super は呼ばない。
    override func draggingEnded(_ sender: NSDraggingInfo) {
        highlighted = false
    }

    override func draw(_ dirtyRect: NSRect) {
        super.draw(dirtyRect)
        guard highlighted, let target = highlightTarget, target.superview != nil else { return }
        let frame = target.convert(target.bounds, to: self).insetBy(dx: -3, dy: -3)
        let path = NSBezierPath(roundedRect: frame, xRadius: 8, yRadius: 8)
        path.lineWidth = 3
        NSColor.controlAccentColor.setStroke()
        path.stroke()
    }
}

/// 検索欄の設定と、入力のたびの絞り込み (Enter を待たない)。語数が多い (5000 語超) ときだけ 0.12 秒のデバウンスで、打鍵ごとの再計算を間引く。
final class SearchDebouncer {
    private var pending: DispatchWorkItem?
    func schedule(rowCount: Int, _ action: @escaping () -> Void) {
        pending?.cancel()
        guard rowCount > 5000 else { action(); return }
        let item = DispatchWorkItem(block: action)
        pending = item
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.12, execute: item)
    }
    func cancel() { pending?.cancel() }
}

enum UI {
    /// 取り込みに選んだものが普通のファイルか (FIFO・デバイスなどを選ぶと、読み込みが終わらずに画面が止まるため)。だめなら理由。
    static func regularFileProblem(_ url: URL) -> String? {
        let values = try? url.resolvingSymlinksInPath().resourceValues(forKeys: [.isRegularFileKey])
        return values?.isRegularFile == true ? nil : "普通のファイルではないため、取り込めません。"
    }

    static func configure(search field: NSSearchField) {
        field.sendsSearchStringImmediately = true
        field.sendsWholeSearchString = false
    }

    /// 一覧のセル (文字 1 つ)。作り直さずに使い回す。
    /// numberUnder: 数字の列。右にそろえ、見出しの字の右端に合わせる (列の右端に寄せると、次の列の字とくっついて見える)。
    @MainActor static func cell(in tableView: NSTableView, identifier: NSUserInterfaceItemIdentifier, numberUnder column: NSTableColumn? = nil) -> IceCellView {
        if let reused = tableView.makeView(withIdentifier: identifier, owner: nil) as? IceCellView { return reused }
        let cell = IceCellView()
        cell.identifier = identifier
        let text = NSTextField(labelWithString: "")
        text.lineBreakMode = .byTruncatingTail
        text.translatesAutoresizingMaskIntoConstraints = false
        text.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        cell.addSubview(text)
        cell.textField = text
        NSLayoutConstraint.activate([
            text.leadingAnchor.constraint(equalTo: cell.leadingAnchor, constant: 2),
            text.trailingAnchor.constraint(lessThanOrEqualTo: cell.trailingAnchor, constant: -2),
            text.centerYAnchor.constraint(equalTo: cell.centerYAnchor),
        ])
        let edge: NSLayoutConstraint
        if let column {
            text.alignment = .right
            // 見出しより長い数字は、右へ伸ばす (切らない)
            text.setContentCompressionResistancePriority(.defaultHigh, for: .horizontal)
            let title = (column.title as NSString).size(withAttributes: [.font: column.headerCell.font ?? .systemFont(ofSize: NSFont.smallSystemFontSize)])
            let digits = ("000" as NSString).size(withAttributes: [.font: text.font ?? .systemFont(ofSize: NSFont.systemFontSize)])
            edge = text.trailingAnchor.constraint(equalTo: cell.leadingAnchor, constant: max(title.width, digits.width).rounded(.up) + 4)
        } else {
            edge = text.trailingAnchor.constraint(equalTo: cell.trailingAnchor, constant: -2)
        }
        edge.priority = .init(600)
        edge.isActive = true
        return cell
    }

    /// 表の列。width は狭めに決めておき、窓の幅に合わせて伸ばす (広めに作ると、狭い窓で右の列がはみ出す)。fixed: 窓の幅で伸び縮みさせない (数字の列など)。
    static func column(_ id: String, title: String, width: CGFloat, sortKey: String?, ascending: Bool = true, fixed: Bool = false) -> NSTableColumn {
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier(id))
        column.title = title
        column.width = width
        column.minWidth = 50
        if fixed { column.resizingMask = .userResizingMask }
        if let sortKey { column.sortDescriptorPrototype = NSSortDescriptor(key: sortKey, ascending: ascending) }
        return column
    }

    /// メニューの項目。help はマウスを乗せたときの説明 (読み上げの補足にもなる)。
    @MainActor static func item(_ title: String, target: AnyObject, action: Selector, help: String? = nil) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = target
        item.toolTip = help
        return item
    }

    @MainActor static func menu(_ items: [NSMenuItem]) -> NSMenu {
        let menu = NSMenu()
        items.forEach(menu.addItem(_:))
        return menu
    }

    static func button(_ title: String, target: AnyObject, action: Selector) -> NSButton {
        let button = NSButton(title: title, target: target, action: action)
        button.bezelStyle = .rounded
        return button
    }

    static func label(_ text: String = "", secondary: Bool = false, size: CGFloat? = nil) -> NSTextField {
        let label = NSTextField(labelWithString: text)
        if secondary { label.textColor = .secondaryLabelColor }
        if let size { label.font = .systemFont(ofSize: size) }
        label.lineBreakMode = .byTruncatingTail
        return label
    }

    static func wrapping(_ text: String, secondary: Bool = true) -> NSTextField {
        let label = NSTextField(wrappingLabelWithString: text)
        if secondary { label.textColor = .secondaryLabelColor }
        label.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        return label
    }

    /// 中身の「できればこの幅」の強さ。窓の大きさ (windowSizeStayPut = 500) と、左の一覧の幅 (MainWindowController の holdingPriority) のどちらも動かさない。
    static let fillPriority = NSLayoutConstraint.Priority(480)

    /// view を container の右端 (余白 trailing) まで広げる制約。幅に上限 (lessThanOrEqualToConstant) がある中身に使う。
    /// 「右端まで」は窓の大きさを保つ強さ (windowSizeStayPut) より弱くする: 強いと、上限のある中身に合わせて窓のほうが縮み、
    /// 画面を選んだだけで窓が狭くなって、ほかの画面に戻っても狭いままになる (判定を調べる・設定で起きていた)。
    /// はみ出さないこと (右端より内側) は必須のままにする。
    static func fillWidth(_ view: NSView, in container: NSView, trailing: CGFloat) -> [NSLayoutConstraint] {
        let fill = view.trailingAnchor.constraint(equalTo: container.trailingAnchor, constant: -trailing)
        fill.priority = fillPriority
        return [fill, view.trailingAnchor.constraint(lessThanOrEqualTo: container.trailingAnchor, constant: -trailing)]
    }

    /// 件数・状態の 1 行の文字。長い文 (取り込みの結果など) は末尾を「…」で切り、窓を広げない
    /// (横に縮みにくい強さが既定の 750 のままだと、窓の大きさを保つ強さ 500 に勝ち、窓のほうが広がって戻らない)。
    /// 切れた文は、マウスを乗せると全文が出る。
    static func statusLabel() -> NSTextField {
        let label = UI.label(secondary: true)
        label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        label.allowsExpansionToolTips = true
        return label
    }

    /// 件数の文字 (右下)。状態の文が長いときは、そちらを先に切る (窓は広げない)。
    static func countLabel() -> NSTextField {
        let label = UI.statusLabel()
        label.alignment = .right
        label.setContentCompressionResistancePriority(fillPriority, for: .horizontal)
        return label
    }

    /// 一覧が空のときの案内 (一覧の真ん中に出す)。長い案内は折り返し、窓を広げない
    /// (1 行の文字のままだと、横に縮みにくい強さ 750 が窓の大きさを保つ強さ 500 に勝ち、窓が広がって、隠したあとも戻らない)。
    /// 幅の上限 (一覧の幅 - 余白) は使う側が付ける。
    static func emptyLabel() -> NSTextField {
        let label = NSTextField(wrappingLabelWithString: "")
        label.textColor = .secondaryLabelColor
        label.font = .systemFont(ofSize: 13)
        label.alignment = .center
        // 一覧の上に重ねるので、選べない文字にする (選べると I ビームのカーソルになり、クリックでキーボードの操作先を取る)
        label.isSelectable = false
        label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        return label
    }

    /// 一覧に 1 語も無いときに真ん中に出す案内: アイコン・見出し・1 行の説明・ボタン (最初の操作。無くてもよい)。
    /// emptyLabel と同じく、一覧 (NSScrollView) の外の親に置いて上に重ねる (置き方は center(_:over:))。初めは見えている (隠すのは使う側)。
    /// アイコンは SF Symbols (macOS 11 から)。名前が無い版の macOS なら、アイコンだけ出さない。
    static func emptyState(symbol: String, title: String, detail: String, buttons: [NSButton] = []) -> NSStackView {
        var views: [NSView] = []
        if let picture = NSImage(systemSymbolName: symbol, accessibilityDescription: nil) {
            let image = NSImageView(image: picture)
            image.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 40, weight: .light)
            image.contentTintColor = .tertiaryLabelColor
            // 飾りなので読み上げない (見出しの文で伝わる)
            image.setAccessibilityElement(false)
            views.append(image)
        }
        let heading = UI.emptyLabel()
        heading.stringValue = title
        heading.font = .boldSystemFont(ofSize: 13)
        let line = UI.emptyLabel()
        line.stringValue = detail
        line.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        views += [heading, line]
        if !buttons.isEmpty {
            let row = NSStackView(views: buttons)
            row.orientation = .horizontal
            row.spacing = 8
            views.append(row)
        }
        let stack = NSStackView(views: views)
        stack.orientation = .vertical
        stack.alignment = .centerX
        stack.spacing = 6
        if let image = views.first as? NSImageView { stack.setCustomSpacing(12, after: image) }
        stack.setCustomSpacing(14, after: line)
        stack.translatesAutoresizingMaskIntoConstraints = false
        // 文は案内の幅いっぱいで折り返す (幅は center(_:over:) が決める)
        for label in [heading, line] {
            label.translatesAutoresizingMaskIntoConstraints = false
            label.widthAnchor.constraint(equalTo: stack.widthAnchor).isActive = true
        }
        return stack
    }

    /// 案内 (emptyState) を一覧の真ん中に置く制約。幅はふだん 440pt、一覧が狭ければ一覧の幅 - 40pt まで縮む。
    /// 440pt の強さは、窓の大きさを保つ強さより弱く (窓を広げない)、文の横に縮みにくい強さ (250) より強くする (長い文を 1 行に伸ばさず折り返す)。
    static func center(_ view: NSView, over list: NSView) -> [NSLayoutConstraint] {
        let preferred = view.widthAnchor.constraint(equalToConstant: 440)
        preferred.priority = fillPriority
        return [
            view.centerXAnchor.constraint(equalTo: list.centerXAnchor),
            view.centerYAnchor.constraint(equalTo: list.centerYAnchor),
            view.widthAnchor.constraint(lessThanOrEqualTo: list.widthAnchor, constant: -40),
            preferred,
        ]
    }

    /// 表のある画面の部品を縦に並べて root に入れる (表の左右は狭く、ほかの部品は表の字の左端の近くにそろえる)。
    /// 隠した部品 (注意の文など) は場所を取らない。
    static func stack(_ views: [NSView], list: NSView, in root: NSView, from left: NSLayoutXAxisAnchor? = nil) {
        let stack = NSStackView(views: views)
        stack.orientation = .vertical
        stack.alignment = .centerX
        stack.spacing = 8
        stack.translatesAutoresizingMaskIntoConstraints = false
        root.addSubview(stack)
        for view in views {
            view.translatesAutoresizingMaskIntoConstraints = false
            view.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: view === list ? -2 * listMargin : -2 * textMargin).isActive = true
        }
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: left ?? root.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: root.trailingAnchor),
            stack.topAnchor.constraint(equalTo: root.topAnchor, constant: 8),
            stack.bottomAnchor.constraint(equalTo: root.bottomAnchor, constant: -10),
            list.heightAnchor.constraint(greaterThanOrEqualToConstant: 200),
        ])
        list.setContentHuggingPriority(.init(1), for: .vertical)
    }

    private static let listMargin: CGFloat = 6
    /// 表の字の左端とそろう余白 (設定と、判定を調べるも同じ)。
    static let textMargin: CGFloat = 24

    static func spacer() -> NSView {
        let view = NSView()
        view.setContentHuggingPriority(.init(1), for: .horizontal)
        return view
    }

    /// VoiceOver に知らせる (状態の表示が変わったとき・エラー)。
    static func announce(_ message: String, in window: NSWindow?) {
        guard !message.isEmpty else { return }
        let element: Any = window ?? NSApp as Any
        NSAccessibility.post(element: element, notification: .announcementRequested, userInfo: [
            .announcement: message,
            .priority: NSAccessibilityPriorityLevel.high.rawValue,
        ])
    }

    /// 理由を出す (ウインドウがあればシート、無ければモーダル)。
    static func showError(_ message: String, title: String, in window: NSWindow?) {
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = title
        alert.informativeText = message
        if let window { alert.beginSheetModal(for: window) } else { alert.runModal() }
    }

    /// 一覧の選択を、読み・語の組で選び直す (読み直したあとも同じ語を選んだままにする)。
    static func select<Key: Hashable>(_ keys: Set<Key>, in tableView: NSTableView, rows: [Key], scroll: Bool = false) {
        guard !keys.isEmpty else { return }
        var indexes = IndexSet()
        for (index, key) in rows.enumerated() where keys.contains(key) { indexes.insert(index) }
        tableView.selectRowIndexes(indexes, byExtendingSelection: false)
        if scroll, let first = indexes.first { tableView.scrollRowToVisible(first) }
    }
}
