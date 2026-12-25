// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 格子 (GridCandidatePanel) を置く場所 (要件 131)。画面の座標 (左下が原点) で、窓も画面も見ない純粋な計算。`Meltype --self-test` で確かめる。
/// 縦の候補一覧 (IMKCandidates) は、入力の行の下に入らないと行の上に出る。格子は一覧の代わりに同じ側へ出し、
/// 行に近い方の端 (行の下なら上端、行の上なら下端) を一覧にそろえる。行の数が変わっても、この端は動かないので行から離れない。
/// 前は一覧の左上だけに合わせて下へ伸ばしていて、一覧が行の上に出ると、低い格子は行から離れ、高い格子は行を覆った。
struct GridPlacement: Equatable {
    /// 格子の左端。
    var x: CGFloat
    /// 行の下に出すときの、格子の上端。
    var below: CGFloat
    /// 行の上に出すときの、格子の下端。
    var above: CGFloat
    /// 行の上を先に試すか (一覧が行の上に出ていた)。
    var prefersAbove: Bool
    /// この点のある画面に出す。格子の真ん中で決めると、右の端の広い格子が隣の画面へ移るので、一覧の真ん中にする。
    var screenPoint: NSPoint
    /// 一覧が出ていた所。取れなければ nil。
    var list: NSRect?

    /// 一覧と反対の側に出すとき・一覧の枠が取れないときに、行との間に空ける幅。
    /// 一覧が行の上に出たときのすき間に合わせた (2026-12-25 に窓の枠どうしの関係から出した推定で、直接は測っていない)。
    static let lineGap: CGFloat = 1
    /// 一覧と行がこれより離れていたら、行の位置を信じない (矩形を正しく返さないアプリのため)。一覧の 1 行 (約 28pt) より狭くする。
    static let adjacentLimit: CGFloat = 24

    /// 隠す前の一覧の枠 list と、入力の行の矩形 line から決める。一覧が取れなければ行の隣、どちらも取れなければマウスの位置。
    static func beside(list: NSRect?, line: NSRect?, mouse: NSPoint) -> GridPlacement {
        guard let list else {
            guard let line else {
                return GridPlacement(x: mouse.x, below: mouse.y, above: mouse.y, prefersAbove: false, screenPoint: mouse)
            }
            return GridPlacement(x: line.minX, below: line.minY - lineGap, above: line.maxY + lineGap, prefersAbove: false,
                                 screenPoint: NSPoint(x: line.midX, y: line.midY))
        }
        // 行の位置が分からなければ、前と同じく一覧の上端から下へ伸ばす (入らなければ上へ)。
        var placement = GridPlacement(x: list.minX, below: list.maxY, above: list.maxY, prefersAbove: false,
                                      screenPoint: NSPoint(x: list.midX, y: list.midY), list: list)
        guard let line else { return placement }
        // 一覧が行の上・下にあるとしたときの、それぞれのすき間。狭い方が本当の側。
        let gapAbove = abs(list.minY - line.maxY)
        let gapBelow = abs(line.minY - list.maxY)
        guard min(gapAbove, gapBelow) <= adjacentLimit else { return placement }
        if gapAbove < gapBelow {
            // 一覧が行に重なっていたら (折り返した文の 2 行目に合わせて出たときなど)、行の上端まで上げて行を覆わない。
            placement.above = max(list.minY, line.maxY)
            placement.below = line.minY - lineGap
            placement.prefersAbove = true
        } else {
            placement.above = line.maxY + lineGap
        }
        return placement
    }

    /// 格子を置いてよい範囲: 出す画面 (screenPoint のある画面) の見える範囲と、一覧が出ていた所。どの画面にも無ければ nil。
    /// 全画面のアプリでは、Dock が隠れていても見える範囲 (visibleFrame) は Dock の分だけ狭いままで、macOS の一覧はその外にも出る
    /// (2026-12-25 に実機で確かめた)。見える範囲だけに収めると、いちばん下の行で、格子が Dock の分だけ行から離れる。
    func area(screens: [(frame: NSRect, visibleFrame: NSRect)]) -> NSRect? {
        guard let screen = screens.first(where: { $0.frame.contains(screenPoint) }) else { return nil }
        guard let list else { return screen.visibleFrame }
        return screen.visibleFrame.union(list.intersection(screen.frame))
    }

    /// 大きさ size の格子の枠。一覧と同じ側に入らなければ反対の側、どちらにも入らなければ画面 (area) からはみ出さない位置に寄せる。
    /// 左右は画面に収める (画面より広ければ左端を一覧にそろえたまま)。
    func frame(size: NSSize, visibleFrame area: NSRect) -> NSRect {
        let tries = prefersAbove ? [above, below - size.height] : [below - size.height, above]
        var y = tries.first { $0 >= area.minY && $0 + size.height <= area.maxY } ?? tries[1]
        y = max(min(y, area.maxY - size.height), area.minY)
        var x = self.x
        if size.width <= area.width {
            x = min(max(x, area.minX), area.maxX - size.width)
        }
        return NSRect(origin: NSPoint(x: x, y: y), size: size)
    }
}
