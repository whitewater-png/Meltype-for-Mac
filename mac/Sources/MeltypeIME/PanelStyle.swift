// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeLook

/// 自前のパネル (候補の一覧・格子・全文) の見た目 (要件 190)。形の値はこのファイルに、「氷」の色の値は MeltypeLook (Palette.swift。「Meltype 辞書」と共有) に置く。
/// classic: 今までの見た目。隠し設定 (MeltypeOwnCandidateList) が OFF のときの格子・全文は、いつもこちら。
/// ice: アイコンの氷の色。隠し設定が ON のとき。どちらで描くかは、InputController が出すたびに決めて渡す (窓の側では設定を読まない)。
/// 登録提案・「もしかして」・登録のヒントは、隠し設定に関わらず、いつも ice。
/// 見た目だけで、キーの処理・確定・学習には関わらない。
enum PanelLook: Equatable {
    case classic, ice

    private static let candidate13 = NSFont.systemFont(ofSize: 13)
    private static let candidate14 = NSFont.systemFont(ofSize: 14)
    private static let number10 = NSFont.monospacedDigitSystemFont(ofSize: 10, weight: .regular)
    private static let number11 = NSFont.monospacedDigitSystemFont(ofSize: 11, weight: .regular)

    /// 選択の角丸を、行・マスの内側へ縮める幅。
    static let rowMargin: CGFloat = 1

    /// 候補の字。
    var candidateFont: NSFont { self == .ice ? Self.candidate14 : Self.candidate13 }
    /// 番号と「7 / 24」の字 (数字の幅がそろう字)。
    var numberFont: NSFont { self == .ice ? Self.number11 : Self.number10 }
    /// 選択行のある窓 (一覧・格子) の丸み。ice では「窓の余白 4 + rowMargin 1 + 選択行の丸み 7」で、内と外の角の中心がそろう。
    var windowRadius: CGFloat { self == .ice ? 12 : 6 }
    /// 選択行・選んだマスの丸み。
    var rowRadius: CGFloat { self == .ice ? 7 : 4 }
    /// 格子の長い候補の全文のパネルの丸み。
    var tipRadius: CGFloat { self == .ice ? 8 : 4 }
    /// 格子の 1 マスの高さ。
    var gridCellHeight: CGFloat { self == .ice ? 28 : 22 }
    /// 格子の下の端の帯 (「7 / 24」) の高さ。
    var gridFooterHeight: CGFloat { self == .ice ? 16 : 14 }
}

/// 候補の行・マスを描く色の組。classic は今までの色のまま。
struct PanelPaint {
    var text: NSColor
    var number: NSColor
    var note: NSColor
    var hover: NSColor
    /// マウスを乗せた行の番号と注釈。
    var hoveredNumber: NSColor
    var hoveredNote: NSColor
    var selectedText: NSColor
    /// 選択行の番号と注釈。
    var selectedNumber: NSColor

    static func current(_ look: PanelLook, _ appearance: NSAppearance) -> PanelPaint {
        switch look {
        case .classic:
            let contrast = PanelDisplayOptions.increaseContrast
            let number = PanelDisplayOptions.numberColor(increaseContrast: contrast)
            return PanelPaint(text: .labelColor, number: number, note: number,
                              hover: NSColor.labelColor.withAlphaComponent(PanelDisplayOptions.hoverAlpha(increaseContrast: contrast)),
                              hoveredNumber: number, hoveredNote: number,
                              selectedText: .white, selectedNumber: NSColor.white.withAlphaComponent(0.8))
        case .ice:
            let palette = PanelPalette.current(appearance)
            return PanelPaint(text: palette.text.nsColor, number: palette.number.nsColor, note: palette.note.nsColor,
                              hover: palette.hover.nsColor, hoveredNumber: palette.text.nsColor, hoveredNote: palette.text.nsColor,
                              selectedText: palette.selectedText.nsColor, selectedNumber: palette.selectedNumber.nsColor)
        }
    }
}
