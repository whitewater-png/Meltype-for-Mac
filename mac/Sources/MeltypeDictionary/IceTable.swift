// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeLook

// 表と左の一覧の「氷」の見た目 (要件 190 第 4 段)。色の値は MeltypeLook (Palette.swift) にある。

/// 文字欄に渡す「氷」の色 (ライト・ダーク・コントラストは、描くときに読み直す)。
enum IceColor {
    static let text = PanelPalette.labelColor(\.text)
    /// 控えめな字 (登録順・回数・注記など)。
    static let number = PanelPalette.labelColor(\.number)
    /// アイコンと、押せる字。
    static let action = PanelPalette.labelColor(\.action)
    /// 注意の字。システムのオレンジは、ライトの窓の地の上では読みにくい (差 2 ほど)。
    static let caution = NSColor(name: nil) { PanelColor(PanelPalette.isDark($0) ? 0xFFB454 : 0x9A4700).nsColor }
    static let selectedText = PanelPalette.labelColor(\.selectedText)
    static let selectedNumber = PanelPalette.labelColor(\.selectedNumber)
}

/// 行が選ばれているかを、行の view (IceRowView) から受け取るセル。
@MainActor protocol IceSelectable: AnyObject {
    var rowSelected: Bool { get set }
}

/// 表の 1 行。選んだ行を「氷」の選択の形 (うすい面・ふち・角の丸み) で描き、行の間に細い線を引く。
/// 選択は自分で描くので、表の selectionHighlightStyle は .none にする (UI.configure(list:))。システムの選択が重なると、字が白くなって読めない。
class IceRowView: NSTableRowView {
    static let selectionRadius: CGFloat = 8
    /// 選択の面の端から、字の左端まで。
    private static let textInset: CGFloat = 10
    /// キーボードの操作先でない表の、ふちの濃さ (Delete や Return がどの表に効くかを見分けるため)。
    private static let quietRingAlpha: CGFloat = 0.45

    /// いつも濃いふちで描くか (左の一覧。今いる所を示すので、操作先がどこにあっても同じにする)。
    var alwaysEmphasized = false
    /// 行の間に線を引くか。
    var drawsSeparator = true

    override var isSelected: Bool {
        didSet {
            for cell in subviews { (cell as? IceSelectable)?.rowSelected = isSelected }
            needsDisplay = true
        }
    }

    override var isEmphasized: Bool {
        didSet { if isEmphasized != oldValue { needsDisplay = true } }
    }

    override func didAddSubview(_ subview: NSView) {
        super.didAddSubview(subview)
        (subview as? IceSelectable)?.rowSelected = isSelected
    }

    /// 選択の面の枠。表の形 (style) で変わる左右の余白に合わせて、いちばん左のセルから決める。
    var selectionRect: NSRect {
        let left = subviews.compactMap { ($0 as? NSTableCellView)?.frame.minX }.min() ?? 0
        return bounds.insetBy(dx: max(1, left - Self.textInset), dy: 1)
    }

    override func drawBackground(in dirtyRect: NSRect) {
        super.drawBackground(in: dirtyRect)
        let palette = PanelPalette.current(effectiveAppearance)
        if isSelected {
            palette.drawSelection(in: selectionRect, radius: Self.selectionRadius, ringAlpha: isEmphasized || alwaysEmphasized ? 1 : Self.quietRingAlpha)
        } else if drawsSeparator {
            let line = selectionRect.insetBy(dx: Self.textInset, dy: 0)
            palette.edge.nsColor.setFill()
            NSRect(x: line.minX, y: isFlipped ? bounds.maxY - 0.5 : bounds.minY, width: max(0, line.width), height: 0.5).fill(using: .sourceOver)
        }
    }
}

/// 表の見出し。システムの見出しは、地と違う色の板になって浮いて見えるので、字だけを描き、下に行と同じ細い線を引く。
/// 地の色で塗っても、地には macOS が壁紙の色を混ぜるので、同じ色にならない。塗るのは、行が下にもぐって字が重なるときだけにする。
final class IceHeaderView: NSTableHeaderView {
    private var painted = false

    override var isOpaque: Bool { false }
    /// 字と塗りを、後ろと混ぜずに、決めた色のまま描く。
    override var allowsVibrancy: Bool { false }

    /// いちばん上の行が、見出しの下にもぐっているか。
    private var coversRows: Bool {
        guard let tableView, tableView.numberOfRows > 0 else { return false }
        return tableView.convert(bounds, from: self).maxY > tableView.rect(ofRow: 0).minY + 0.5
    }

    /// 表がスクロールしたとき (IceScrollView から呼ぶ)。塗るかどうかが変わるときだけ描き直す。
    func tableScrolled() {
        if coversRows != painted { needsDisplay = true }
    }

    override func draw(_ dirtyRect: NSRect) {
        // 列を動かしている間は、システムの絵に任せる (動いている列を描くため)
        guard let tableView, draggedColumn < 0 else { return super.draw(dirtyRect) }
        // 色は表と同じ見た目で読む (見出しの帯は、表と違う見た目になることがある)
        tableView.effectiveAppearance.performAsCurrentDrawingAppearance { self.paint(tableView) }
    }

    private func paint(_ tableView: NSTableView) {
        painted = coversRows
        if painted {
            tableView.backgroundColor.setFill()
            bounds.fill()
        }
        let sort = tableView.sortDescriptors.first
        for (index, column) in tableView.tableColumns.enumerated() where !column.isHidden {
            let frame = headerRect(ofColumn: index)
            // drawInterior は字を枠の上に寄せて描くので、字の高さの枠を真ん中に置いて渡す
            let font = column.headerCell.font ?? .systemFont(ofSize: NSFont.smallSystemFontSize)
            let height = (column.title as NSString).size(withAttributes: [.font: font]).height.rounded(.up)
            column.headerCell.drawInterior(withFrame: NSRect(x: frame.minX, y: (frame.midY - height / 2).rounded(), width: frame.width, height: height), in: self)
            if let sort, sort.key == column.sortDescriptorPrototype?.key {
                column.headerCell.drawSortIndicator(withFrame: frame, in: self, ascending: sort.ascending, priority: 0)
            }
        }
        PanelPalette.current(tableView.effectiveAppearance).edge.nsColor.setFill()
        NSRect(x: bounds.minX, y: isFlipped ? bounds.maxY - 0.5 : bounds.minY, width: bounds.width, height: 0.5).fill(using: .sourceOver)
    }
}

/// 表を入れるスクロール。スクロールしたことを、見出しに伝える。
final class IceScrollView: NSScrollView {
    override func reflectScrolledClipView(_ clipView: NSClipView) {
        super.reflectScrolledClipView(clipView)
        ((documentView as? NSTableView)?.headerView as? IceHeaderView)?.tableScrolled()
    }
}

/// 表のセル (文字 1 つ)。選んだ行では、字を選択の面の上で読める色に替える。
final class IceCellView: NSTableCellView, IceSelectable {
    private var string = ""
    private var quiet = false
    private var struck = false
    private var color: NSColor?

    var rowSelected = false {
        didSet { if rowSelected != oldValue { paint() } }
    }

    /// 字を出す。quiet: 控えめな字 (登録順・注記など)。color: ふだんの行だけで使う色 (注意のオレンジなど)。struck: 取り消し線 (除外した語)。
    func show(_ string: String, quiet: Bool = false, color: NSColor? = nil, struck: Bool = false) {
        self.string = string
        self.quiet = quiet
        self.color = color
        self.struck = struck
        paint()
    }

    private func paint() {
        guard let label = textField else { return }
        let ink = rowSelected ? (quiet ? IceColor.selectedNumber : IceColor.selectedText) : color ?? (quiet ? IceColor.number : IceColor.text)
        label.textColor = ink
        guard struck else {
            label.stringValue = string
            return
        }
        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = .byTruncatingTail
        label.attributedStringValue = NSAttributedString(string: string, attributes: [
            .strikethroughStyle: NSUnderlineStyle.single.rawValue, .foregroundColor: ink,
            .font: label.font ?? .systemFont(ofSize: NSFont.systemFontSize), .paragraphStyle: paragraph,
        ])
    }
}

extension UI {
    /// 表の行の高さ。
    static let rowHeight: CGFloat = 36

    /// 表の形をそろえる: 縦じま・枠なし、行の高さ 36、選んだ行は IceRowView が描く (rowViewForRow で返すこと)。
    static func configure(list tableView: NSTableView) {
        tableView.style = .inset
        // 選択は IceRowView が描く。style が変えるので、後に置く
        tableView.selectionHighlightStyle = .none
        tableView.usesAlternatingRowBackgroundColors = false
        // 下に見出しがかぶさる版の macOS で、透けて字が重ならないように、窓と同じ色で塗る (.clear にしない)
        tableView.backgroundColor = .windowBackgroundColor
        tableView.rowHeight = rowHeight
        tableView.headerView = IceHeaderView(frame: tableView.headerView?.frame ?? .zero)
        tableView.intercellSpacing = NSSize(width: 8, height: 0)
        // 窓の幅に合わせて、数字の列 (fixed) 以外を同じだけ伸び縮みさせる
        tableView.columnAutoresizingStyle = .uniformColumnAutoresizingStyle
    }

    /// 表を入れる、枠の無いスクロール。
    static func scroll(_ tableView: NSTableView) -> NSScrollView {
        let scroll = IceScrollView()
        scroll.documentView = tableView
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.borderType = .noBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false
        return scroll
    }

    /// 使い回しの行の view を出す (無ければ make で作る)。NSTableViewDelegate の rowViewForRow から呼ぶ。
    @MainActor static func row<Row: IceRowView>(in tableView: NSTableView, make: () -> Row) -> Row {
        let identifier = NSUserInterfaceItemIdentifier(String(describing: Row.self))
        if let reused = tableView.makeView(withIdentifier: identifier, owner: nil) as? Row { return reused }
        let row = make()
        row.identifier = identifier
        return row
    }
}
