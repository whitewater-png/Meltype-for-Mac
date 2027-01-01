// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit
import MeltypeLook

/// 要件 190 第 4 段の画面の確認 (`MeltypeDictionary --self-test`)。窓は作るが、画面には出さない。
@MainActor enum IceSelfTest {
    /// 本体が無くても確かめられる部品: 記号・表の形・選んだ行の描き方と字の色。
    static func checkParts(_ check: (Bool, String) -> Void) {
        _ = NSApplication.shared
        let places = Sidebar.sections(groups: Array(Sidebar.settingSymbols.keys) + ["知らない見出し"]).flatMap(\.places)
        let missing = (places.map(\.symbolName) + MainToolbar.symbols).filter { NSImage(systemSymbolName: $0, accessibilityDescription: nil) == nil }
        check(missing.isEmpty, "左の一覧と上の帯の記号を、この macOS で出せる \(missing)")

        let table = NSTableView()
        UI.configure(list: table)
        checkShape(table, scroll: UI.scroll(table), rowHeight: 36, name: "表の形", check)

        for dark in [false, true] {
            let name = dark ? "ダーク" : "ライト"
            guard let appearance = NSAppearance(named: dark ? .darkAqua : .aqua) else {
                check(false, "見た目を作れない (\(name))")
                continue
            }
            let palette = PanelPalette.current(appearance)
            /// 行を 1 つ描く。セルは表と同じ作り方 (UI.cell) で、左から 16pt に置く。
            func row(selected: Bool, emphasized: Bool = true) -> (view: IceRowView, cell: IceCellView, image: NSBitmapImageRep?) {
                let view = IceRowView(frame: NSRect(x: 0, y: 0, width: 300, height: UI.rowHeight))
                view.appearance = appearance
                view.selectionHighlightStyle = .none
                view.backgroundColor = .clear
                let cell = UI.cell(in: table, identifier: NSUserInterfaceItemIdentifier("sample"))
                cell.frame = NSRect(x: 16, y: 0, width: 100, height: UI.rowHeight)
                cell.show("語")
                view.addSubview(cell)
                view.isEmphasized = emphasized
                view.isSelected = selected
                let image = view.bitmapImageRepForCachingDisplay(in: view.bounds)
                if let image { view.cacheDisplay(in: view.bounds, to: image) }
                return (view, cell, image)
            }
            /// 字の無い所 (右寄り・縦の真ん中) の色。
            func face(_ image: NSBitmapImageRep?) -> PanelColor? {
                image.flatMap { PanelColor($0, x: $0.pixelsWide * 2 / 3, y: $0.pixelsHigh / 2) }
            }
            func between(_ v: Double, _ a: Double, _ b: Double) -> Bool { v >= min(a, b) - 0.04 && v <= max(a, b) + 0.04 }
            let on = row(selected: true), off = row(selected: false)
            let top = palette.selectionTop, bottom = palette.selectionBottom
            check(face(on.image).map { between($0.red, top.red, bottom.red) && between($0.green, top.green, bottom.green) && between($0.blue, top.blue, bottom.blue) } == true,
                  "選んだ行は氷の選択の面 (\(name)): \(String(describing: face(on.image)))")
            check(face(off.image).map { $0.alpha < 0.02 } == true, "選んでいない行には、しまも面も無い (\(name)): \(String(describing: face(off.image)))")
            check(on.image?.tiffRepresentation != nil && on.image?.tiffRepresentation != row(selected: true, emphasized: false).image?.tiffRepresentation,
                  "キーボードの操作先でない表は、選択のふちがうすい (\(name))")
            check(on.view.interiorBackgroundStyle == .normal, "選んだ行でも、字やチェックの色をシステムに替えさせない (\(name))")
            check(on.cell.textField?.textColor == IceColor.selectedText && off.cell.textField?.textColor == IceColor.text, "選んだ行だけ、字も選択の色 (\(name))")
            on.view.isSelected = false
            check(on.cell.textField?.textColor == IceColor.text, "選択を外すと、字の色が戻る (\(name))")
            // 表の色と、窓の地の差。読めない組み合わせを作らない
            if let ground = PanelColor(NSColor.windowBackgroundColor, appearance: appearance) {
                let caution = PanelColor(IceColor.caution, appearance: appearance)
                let low = [palette.text, palette.number, palette.action, caution].map { $0?.contrast(ground) ?? 0 }.min() ?? 0
                check(low >= PanelPalette.minimumTextContrast, "表の字は、窓の地の上で読める (\(name)。いちばん低い比 \(low))")
            }
        }

        let orange = UI.cell(in: table, identifier: NSUserInterfaceItemIdentifier("sample"))
        orange.show("除外中", color: IceColor.caution)
        let before = orange.textField?.textColor
        orange.rowSelected = true
        check(before == IceColor.caution && orange.textField?.textColor == IceColor.selectedText, "注意の色の字も、選んだ行では読める色になる")
        orange.show("語", struck: true)
        let strike = orange.textField?.attributedStringValue.attribute(.strikethroughStyle, at: 0, effectiveRange: nil) as? Int
        orange.show("語")
        let after = orange.textField?.attributedStringValue.attribute(.strikethroughStyle, at: 0, effectiveRange: nil)
        check(strike == NSUnderlineStyle.single.rawValue && after == nil, "取り消し線は、セルを使い回しても残らない")
    }

    /// 窓: どの行を開いても、左の一覧・タイトル・上の帯がそろい、窓の大きさが変わらず、表の形がそろっている。
    static func checkWindow(_ controller: MainWindowController, dictionary: NativeDictionary, _ check: (Bool, String) -> Void) {
        guard let window = controller.window else {
            check(false, "窓を作れない")
            return
        }
        check(controller.place == .user && window.title == "ユーザー辞書", "窓: 覚えが無ければユーザー辞書から始まる (\(window.title))")
        let places = Sidebar.sections(groups: dictionary.settings()?.groups.map(\.name) ?? []).flatMap(\.places)
        // いちばん狭くして、左の一覧をいちばん広げ、どの画面を開いても広がらないことと、表の列が右にはみ出さないことを見る
        window.setContentSize(window.contentMinSize)
        window.layoutIfNeeded()
        let size = window.frame.size
        let split = (window.contentViewController as? NSSplitViewController)?.splitView
        split?.setPosition(MainWindowController.sidebarMaximumWidth, ofDividerAt: 0)
        window.layoutIfNeeded()
        let side = split?.arrangedSubviews.first?.frame.width ?? 0
        check(abs(side - MainWindowController.sidebarMaximumWidth) <= 1 && window.frame.size == size, "窓: いちばん狭い窓でも、左の一覧をいちばん広げられる (\(side)・\(window.frame.size))")
        /// 画面を替えても、左の一覧の幅が動かない (中身の幅の決まりが、仕切りを押さない)。
        func checkSide(_ name: String, _ expected: CGFloat) {
            let width = split?.arrangedSubviews.first?.frame.width ?? 0
            check(abs(width - expected) <= 1, "窓: \(name)を開いても、左の一覧の幅が変わらない (\(expected) → \(width))")
        }
        for place in places {
            controller.go(to: place)
            window.layoutIfNeeded()
            check(controller.place == place && window.title == place.title, "窓: 「\(place.title)」を開ける (\(window.title))")
            check(window.frame.size == size, "窓: 「\(place.title)」を開いても大きさが変わらない (\(size) → \(window.frame.size))")
            let tools = (window.toolbar?.items ?? []).map(\.itemIdentifier.rawValue).filter { $0.hasPrefix("\(place.pane.rawValue).") }
            let expected: [String]
            switch place.pane {
            case .user, .term, .learned: expected = ["search", "add", "more"]
            case .settings: expected = ["search"]
            case .judge: expected = []
            }
            check(tools == expected.map { "\(place.pane.rawValue).\($0)" }, "窓: 「\(place.title)」の上の帯 \(tools)")
            let others = (window.toolbar?.items ?? []).map(\.itemIdentifier.rawValue).filter { id in
                SidebarPane.allCases.contains { $0 != place.pane && id.hasPrefix("\($0.rawValue).") }
            }
            check(others.isEmpty, "窓: 「\(place.title)」の上の帯に、前の画面のものが残らない \(others)")
            checkSide("「\(place.title)」", MainWindowController.sidebarMaximumWidth)
        }
        // ⌘1〜⌘5 で画面を替えたら、キーボードの操作先も、その画面の中 (設定は左の一覧) に移る
        let menus: [(SidebarPane, (Any?) -> Void)] = [(.learned, controller.showLearnedWords), (.term, controller.showTermDictionary), (.judge, controller.showJudge),
                                                      (.settings, controller.showSettings), (.user, controller.showUserDictionary)]
        let sideTables = split?.arrangedSubviews.first.map { Self.tables(in: $0) } ?? []
        for (pane, open) in menus {
            open(nil)
            let responder = window.firstResponder
            let inSidebar = sideTables.contains { $0 === responder }
            let isPart = responder is NSTableView || (responder as? NSText)?.delegate is NSTextField || responder is NSTextField
            check(controller.place.pane == pane && isPart && inSidebar == (pane == .settings), "窓: ⌘ キーで開いた画面 (\(pane.rawValue)) に、キーボードの操作先が移る (\(String(describing: responder)))")
        }
        // 専門用語集の語は、裏のスレッドで読む。読み終わってから (注記の列を隠した後の幅も) 見る
        controller.go(to: .term)
        let deadline = Date(timeIntervalSinceNow: 10)
        func words() -> NSTableView? { window.contentView.flatMap { Self.tables(in: $0).first { $0.headerView != nil } } }
        while (words()?.numberOfRows ?? 0) == 0, Date() < deadline { RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02)) }
        check((words()?.numberOfRows ?? 0) > 0, "窓: 専門用語集の語を読める")
        for place in [SidebarPlace.user, .term, .learned] {
            controller.go(to: place)
            window.layoutIfNeeded()
            let tables = window.contentView.map { Self.tables(in: $0) } ?? []
            let lists = tables.filter { $0.headerView != nil }
            check(lists.count == 1, "窓: 「\(place.title)」の表は 1 つ (\(lists.count))")
            check(lists.allSatisfy { $0.headerView is IceHeaderView }, "窓: 「\(place.title)」の見出しは、地と同じ色で描く")
            for list in lists {
                checkShape(list, scroll: list.enclosingScrollView, rowHeight: 36, name: "「\(place.title)」の表", check)
                let room = list.enclosingScrollView?.contentView.bounds.width ?? 0
                check(room > 0 && list.frame.width <= room + 1, "窓: いちばん狭くしても「\(place.title)」の列が右にはみ出さない (\(list.frame.width) / \(room))")
            }
            checkSide("もう一度「\(place.title)」", MainWindowController.sidebarMaximumWidth)
            check(tables.allSatisfy { $0.selectionHighlightStyle == .none && !$0.usesAlternatingRowBackgroundColors }, "窓: 「\(place.title)」の一覧はどれも、選択を自分で描き、しまが無い")
        }
        // 初めの大きさでも、左の幅が動かず、列がはみ出さない
        window.setContentSize(MainWindowController.defaultSize)
        split?.setPosition(208, ofDividerAt: 0)
        window.layoutIfNeeded()
        for place in places {
            controller.go(to: place)
            window.layoutIfNeeded()
            checkSide("初めの大きさで「\(place.title)」", 208)
            guard let list = words(), place.pane != .settings, place.pane != .judge else { continue }
            let room = list.enclosingScrollView?.contentView.bounds.width ?? 0
            check(room > 0 && list.frame.width <= room + 1, "窓: 初めの大きさで「\(place.title)」の列が右にはみ出さない (\(list.frame.width) / \(room))")
            guard place == .term, let first = list.tableColumns.firstIndex(where: { !$0.isHidden }), let last = list.tableColumns.lastIndex(where: { !$0.isHidden }) else { continue }
            // 注記の列を隠した後も、残りの列が幅を分け合う (20 は、縦のスクロールバーの分)
            let spare = room - list.rect(ofColumn: first).minX - list.rect(ofColumn: last).maxX
            check(spare <= 20, "窓: 「\(place.title)」の列が、右を空けずに幅を使う (空き \(spare))")
            // 見出しは、いちばん上では塗らず (地がそのまま見える)、行が下にもぐったら塗る (字が重ならない)
            guard let header = list.headerView, let scroll = list.enclosingScrollView else { continue }
            func alpha(scrolledTo y: CGFloat) -> Double? {
                scroll.contentView.scroll(to: NSPoint(x: 0, y: y))
                scroll.reflectScrolledClipView(scroll.contentView)
                guard let image = header.bitmapImageRepForCachingDisplay(in: header.bounds) else { return nil }
                header.cacheDisplay(in: header.bounds, to: image)
                return PanelColor(image, x: 2, y: 4)?.alpha
            }
            let moved = alpha(scrolledTo: 50), top = alpha(scrolledTo: -scroll.contentView.contentInsets.top)
            check(moved == 1 && top == 0, "窓: 表の見出しは、行が下にもぐったときだけ塗る (もぐったとき \(String(describing: moved))・いちばん上 \(String(describing: top)))")
        }
    }

    private static func checkShape(_ table: NSTableView, scroll: NSScrollView?, rowHeight: CGFloat, name: String, _ check: (Bool, String) -> Void) {
        check(table.rowHeight == rowHeight && !table.usesAlternatingRowBackgroundColors && table.selectionHighlightStyle == .none && scroll?.borderType == .noBorder,
              "\(name): 行の高さ \(table.rowHeight)・しま \(table.usesAlternatingRowBackgroundColors)・枠 \(scroll?.borderType.rawValue ?? 99)・選択 \(table.selectionHighlightStyle.rawValue)")
    }

    private static func tables(in view: NSView) -> [NSTableView] {
        (view as? NSTableView).map { [$0] } ?? view.subviews.flatMap { tables(in: $0) }
    }
}
