// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// 右側に出す画面 1 つ。窓の上の帯に出すもの (検索の欄・「＋」・「…」) は、画面が持っているものを MainToolbar が並べる。
@MainActor protocol Pane: NSViewController {
    /// ほかのプロセスの変更を読み直す (選んでいる画面だけ)。まだ view が作られていなければ何もしない。
    func pollChanges()
    /// 検索の欄 (無い画面は nil)。
    var paneSearchField: NSSearchField? { get }
    /// 「＋」を押したときの動き (無い画面は nil)。
    var paneAdd: PaneAdd? { get }
    /// 「…」のメニュー (無い画面は nil)。
    var paneMenu: NSMenu? { get }
    /// メニュー (⌘1〜⌘5) で開いたときに、キーボードの操作先にする部品。nil なら左の一覧にする。
    var paneFocus: NSView? { get }
}

/// 「＋」の動き: 1 つなら押してすぐ、2 つ以上ならメニューから選ぶ。
enum PaneAdd {
    case action(title: String, help: String, target: AnyObject, action: Selector)
    case menu(title: String, NSMenu)
}

/// 窓の上の帯 (要件 190 第 4 段)。画面を切り替えるたびに、その画面の検索・「＋」・「…」に入れ替える。
/// 項目の識別子は画面ごとに分ける (同じ識別子だと、入れ替えたときに前の画面の項目が残りうる)。
@MainActor final class MainToolbar: NSObject, NSToolbarDelegate {
    private enum Kind: String, CaseIterable { case search, add, more }
    private static let addSymbol = "plus", moreSymbol = "ellipsis.circle"
    static let symbols = [addSymbol, moreSymbol]

    let toolbar = NSToolbar(identifier: "MeltypeDictionaryMain")
    private weak var pane: Pane?
    private var identifier = ""
    private var attached = false
    private var searchItem: NSSearchToolbarItem?

    override init() {
        super.init()
        toolbar.delegate = self
        toolbar.displayMode = .iconOnly
        toolbar.allowsUserCustomization = false
        toolbar.autosavesConfiguration = false
    }

    /// 窓に付ける。付けた後は、show のたびに中身を入れ替える (付ける前の show は、初めに並べるものを決めるだけ)。
    func attach(to window: NSWindow) {
        window.toolbar = toolbar
        attached = true
    }

    /// pane のものに入れ替える。identifier は画面の識別子 (SidebarPane)。pane の view は作ってあること (検索の欄の設定は loadView で行う)。
    func show(_ pane: Pane, identifier: String) {
        self.pane = pane
        self.identifier = identifier
        guard attached else { return }
        searchItem = nil
        for index in toolbar.items.indices.reversed() where kind(of: toolbar.items[index].itemIdentifier) != nil { toolbar.removeItem(at: index) }
        for id in paneItems { toolbar.insertItem(withItemIdentifier: id, at: toolbar.items.count) }
        toolbar.validateVisibleItems()
    }

    /// ⌘F: 検索の欄へ (窓が狭くて虫めがねだけになっていたら、広げてから移る)。
    func beginSearch() { searchItem?.beginSearchInteraction() }

    private var paneItems: [NSToolbarItem.Identifier] {
        guard let pane else { return [] }
        return Kind.allCases.filter { kind in
            switch kind {
            case .search: return pane.paneSearchField != nil
            case .add: return pane.paneAdd != nil
            case .more: return pane.paneMenu != nil
            }
        }.map { Self.itemIdentifier(identifier, $0) }
    }

    private static func itemIdentifier(_ pane: String, _ kind: Kind) -> NSToolbarItem.Identifier { .init("\(pane).\(kind.rawValue)") }

    private func kind(of item: NSToolbarItem.Identifier) -> Kind? {
        item.rawValue.split(separator: ".").last.flatMap { Kind(rawValue: String($0)) }
    }

    func toolbarDefaultItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] {
        [.sidebarTrackingSeparator, .flexibleSpace] + paneItems
    }

    func toolbarAllowedItemIdentifiers(_ toolbar: NSToolbar) -> [NSToolbarItem.Identifier] {
        [.sidebarTrackingSeparator, .flexibleSpace] + SidebarPane.allCases.flatMap { pane in Kind.allCases.map { Self.itemIdentifier(pane.rawValue, $0) } }
    }

    func toolbar(_ toolbar: NSToolbar, itemForItemIdentifier itemIdentifier: NSToolbarItem.Identifier, willBeInsertedIntoToolbar flag: Bool) -> NSToolbarItem? {
        guard let pane, let part = kind(of: itemIdentifier) else { return nil }
        switch part {
        case .search:
            guard let field = pane.paneSearchField else { return nil }
            let item = NSSearchToolbarItem(itemIdentifier: itemIdentifier)
            item.searchField = field
            item.preferredWidthForSearchField = 210
            // Esc と✕ボタンの動きは、今までどおり画面の側が決める (消しても、欄から出ない)
            item.resignsFirstResponderWithCancel = false
            item.label = "検索"
            searchItem = item
            return item
        case .add:
            guard let add = pane.paneAdd else { return nil }
            switch add {
            case let .action(title, help, target, action):
                let item = NSToolbarItem(itemIdentifier: itemIdentifier)
                configure(item, symbol: Self.addSymbol, title: title, help: help)
                item.target = target
                item.action = action
                return item
            case let .menu(title, menu):
                return menuItem(itemIdentifier, symbol: Self.addSymbol, title: title, menu: menu)
            }
        case .more:
            return pane.paneMenu.map { menuItem(itemIdentifier, symbol: Self.moreSymbol, title: "そのほかの操作", menu: $0) }
        }
    }

    private func menuItem(_ identifier: NSToolbarItem.Identifier, symbol: String, title: String, menu: NSMenu) -> NSToolbarItem {
        let item = NSMenuToolbarItem(itemIdentifier: identifier)
        configure(item, symbol: symbol, title: title, help: title)
        item.menu = menu
        item.showsIndicator = false
        return item
    }

    private func configure(_ item: NSToolbarItem, symbol: String, title: String, help: String) {
        item.image = NSImage(systemSymbolName: symbol, accessibilityDescription: title)
        item.label = title
        item.toolTip = help
        item.isBordered = true
    }
}
