// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// 左の一覧 (要件 190 第 4 段): 辞書・設定の見出し・困ったとき。中身の並びは Sidebar.sections が決める。
/// 選ぶと onSelect を呼ぶだけで、画面の切り替えは MainWindowController が行う。
final class SidebarViewController: NSViewController, NSTableViewDataSource, NSTableViewDelegate {
    private enum Row: Equatable {
        case caption(String)
        case place(SidebarPlace)
    }

    /// 行を選んだ (選んである行をもう一度押したときも。設定の見出しなら、その先頭へ戻る)。
    var onSelect: ((SidebarPlace) -> Void)?
    private var rows: [Row] = []
    private var groups: [String] = []
    /// 今開いている所。
    private(set) var current = SidebarPlace.user
    /// 設定の検索で一致が無い見出し。うすくして、選べなくする。
    private var unmatched: Set<String> = []
    private let tableView = NSTableView()
    /// プログラムから選び直している最中か (そのときは onSelect を呼ばない)。
    private var syncing = false

    init(groups: [String]) {
        super.init(nibName: nil, bundle: nil)
        setRows(groups)
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    override func loadView() {
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("place"))
        column.resizingMask = .autoresizingMask
        // 列は枠より狭く作って伸ばす (左右の余白の付く .sourceList では、枠に近い幅で作ると右端が切れる)
        column.width = 100
        tableView.addTableColumn(column)
        tableView.columnAutoresizingStyle = .uniformColumnAutoresizingStyle
        tableView.headerView = nil
        tableView.style = .sourceList
        // 選択は IceRowView が描く (style が変えるので、後に置く)
        tableView.selectionHighlightStyle = .none
        tableView.backgroundColor = .clear
        tableView.intercellSpacing = NSSize(width: 0, height: 2)
        tableView.dataSource = self
        tableView.delegate = self
        // 選んである行をもう一度押しても知らせる (選択が変わらないと tableViewSelectionDidChange は来ない)
        tableView.target = self
        tableView.action = #selector(clicked(_:))
        tableView.setAccessibilityLabel("辞書と設定の一覧")
        let scroll = NSScrollView()
        scroll.documentView = tableView
        scroll.drawsBackground = false
        scroll.borderType = .noBorder
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        view = scroll
        reload()
    }

    /// 設定の見出しを入れ替える (設定ファイルを読めるようになったとき)。
    func setGroups(_ groups: [String]) {
        guard groups != self.groups else { return }
        setRows(groups)
        reload()
    }

    /// 設定の検索で一致が無い見出しをうすくする。
    func setUnmatched(_ groups: Set<String>) {
        guard groups != unmatched else { return }
        unmatched = groups
        reload()
    }

    /// 開いている所に合わせて行を選ぶ (onSelect は呼ばない)。
    func select(_ place: SidebarPlace) {
        current = place
        guard isViewLoaded, let row = rows.firstIndex(of: .place(place)), tableView.selectedRow != row else { return }
        syncing = true
        tableView.selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false)
        syncing = false
        tableView.scrollRowToVisible(row)
    }

    /// キーボードの操作先を、この一覧にする。
    func focus() { view.window?.makeFirstResponder(tableView) }

    private func setRows(_ groups: [String]) {
        self.groups = groups
        rows = Sidebar.sections(groups: groups).flatMap { section in [.caption(section.title)] + section.places.map(Row.place) }
    }

    private func reload() {
        guard isViewLoaded else { return }
        syncing = true
        tableView.reloadData()
        syncing = false
        select(current)
    }

    private func place(at row: Int) -> SidebarPlace? {
        guard rows.indices.contains(row), case let .place(place) = rows[row] else { return nil }
        return place
    }

    private func isUnmatched(_ place: SidebarPlace) -> Bool {
        if case let .setting(group) = place { return unmatched.contains(group) }
        return false
    }

    @objc private func clicked(_ sender: NSTableView) {
        guard let place = place(at: sender.clickedRow), place == current, !isUnmatched(place) else { return }
        onSelect?(place)
    }

    // ---- 一覧 (NSTableView) ----

    func numberOfRows(in tableView: NSTableView) -> Int { rows.count }

    func tableView(_ tableView: NSTableView, heightOfRow row: Int) -> CGFloat { 30 }

    func tableView(_ tableView: NSTableView, shouldSelectRow row: Int) -> Bool {
        place(at: row).map { !isUnmatched($0) } ?? false
    }

    func tableView(_ tableView: NSTableView, rowViewForRow row: Int) -> NSTableRowView? {
        guard place(at: row) != nil else { return nil }
        let rowView = UI.row(in: tableView) { IceRowView() }
        rowView.alwaysEmphasized = true
        rowView.drawsSeparator = false
        return rowView
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        guard rows.indices.contains(row) else { return nil }
        switch rows[row] {
        case let .caption(title):
            let cell = UI.cell(in: tableView, identifier: NSUserInterfaceItemIdentifier("caption"))
            cell.textField?.font = .systemFont(ofSize: NSFont.smallSystemFontSize, weight: .semibold)
            cell.show(title, quiet: true)
            return cell
        case let .place(place):
            let identifier = NSUserInterfaceItemIdentifier("place")
            let cell = tableView.makeView(withIdentifier: identifier, owner: nil) as? SidebarCellView ?? SidebarCellView(identifier: identifier)
            cell.show(place, dimmed: isUnmatched(place))
            return cell
        }
    }

    func tableViewSelectionDidChange(_ notification: Notification) {
        guard !syncing else { return }
        guard let place = place(at: tableView.selectedRow) else {
            // 余白を押して選択が外れたら、今開いている所を選び直す (どこにいるか分からなくしない)
            select(current)
            return
        }
        guard place != current else { return }
        current = place
        onSelect?(place)
    }
}

/// 左の一覧の 1 行: アイコンと名前。
private final class SidebarCellView: NSTableCellView, IceSelectable {
    private let icon = NSImageView()
    private let name = NSTextField(labelWithString: "")
    private var dimmed = false

    var rowSelected = false {
        didSet { if rowSelected != oldValue { paint() } }
    }

    init(identifier: NSUserInterfaceItemIdentifier) {
        super.init(frame: .zero)
        self.identifier = identifier
        icon.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 14, weight: .regular)
        icon.imageScaling = .scaleProportionallyDown
        // 名前を読めば足りるので、絵は読み上げない
        icon.setAccessibilityElement(false)
        name.lineBreakMode = .byTruncatingTail
        name.allowsExpansionToolTips = true
        name.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        for view in [icon, name] as [NSView] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        textField = name
        NSLayoutConstraint.activate([
            icon.centerXAnchor.constraint(equalTo: leadingAnchor, constant: 12),
            icon.centerYAnchor.constraint(equalTo: centerYAnchor),
            // 幅の広い記号が、左で欠けたり名前に近づいたりしないように、同じ四角に収める
            icon.widthAnchor.constraint(equalToConstant: 20),
            icon.heightAnchor.constraint(equalToConstant: 20),
            name.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 28),
            name.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -2),
            name.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    /// dimmed: 設定の検索で一致が無い見出し (選べない)。
    func show(_ place: SidebarPlace, dimmed: Bool) {
        self.dimmed = dimmed
        name.stringValue = place.title
        // 記号の名前が見つからない版の macOS なら、アイコンなしで名前だけを出す
        icon.image = NSImage(systemSymbolName: place.symbolName, accessibilityDescription: nil)
        // 名前は、行の要素 (AXCell) と、その中の文字 (AXStaticText = 文字の欄のセル) の両方に付ける (どちらを読むかは読み上げの辿り方で変わる)
        let accessibilityName = dimmed ? "\(place.title) (一致なし)" : place.title
        setAccessibilityLabel(accessibilityName)
        name.cell?.setAccessibilityLabel(accessibilityName)
        paint()
    }

    private func paint() {
        name.textColor = rowSelected ? IceColor.selectedText : dimmed ? .tertiaryLabelColor : IceColor.text
        icon.contentTintColor = rowSelected ? IceColor.selectedNumber : dimmed ? .tertiaryLabelColor : IceColor.action
    }
}
