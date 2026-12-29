// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import QuartzCore

/// 自前のパネル (意味のパネル・案内・格子) の出し入れと、格子の選択の動きの長さ (要件 091)。
/// macOS の「視差効果を減らす」(システム設定 > アクセシビリティ > ディスプレイ) が ON なら動かさず、今までどおりすぐに出し入れする。
/// 長さは純粋な関数 (duration) で決め、`Meltype --self-test` で確かめる。どれも見た目だけで、キーの処理・確定・学習には関わらない。
enum PanelMotion {
    /// 出すときのフェード。打つ速さを邪魔しないよう、目で追える下限に近い短さにする。
    static let fadeInDuration: TimeInterval = 0.12
    /// 消すときのフェード。出すより少し短くする (次の候補へ移るときに古い意味が残って見えないように)。
    static let fadeOutDuration: TimeInterval = 0.10
    /// 格子の選択 (青い角丸) が隣のマスへ移る動き。
    static let selectionSlideDuration: TimeInterval = 0.08

    /// 「視差効果を減らす」が ON か。メインスレッドで読む。
    static var reduceMotion: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }

    /// 動きの長さ。視差効果を減らすなら 0 (動かさない)。
    static func duration(_ base: TimeInterval, reduceMotion: Bool) -> TimeInterval {
        reduceMotion ? 0 : max(0, base)
    }
}

/// 格子の見た目を、macOS の「コントラストを上げる」「透明度を下げる」(システム設定 > アクセシビリティ > ディスプレイ) に合わせる (要件 095)。
/// reduceMotion と同じく、使うときに読む (設定が変わったら NSWorkspace.accessibilityDisplayOptionsDidChangeNotification で描き直す)。
/// 塗りの濃さと縁の太さは純粋な関数で決め、`Meltype --self-test` で確かめる。見た目だけで、キーの処理・確定・学習には関わらない。
enum PanelDisplayOptions {
    /// 「コントラストを上げる」が ON か。メインスレッドで読む。
    static var increaseContrast: Bool { NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast }
    /// 「透明度を下げる」が ON か。メインスレッドで読む。ON なら格子はすりガラスをやめて不透明な背景にする。
    static var reduceTransparency: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency }

    /// マウスを乗せたマスの塗りの濃さ (文字の色に掛ける不透明度)。ふだんは 091 のまま 0.08。
    static func hoverAlpha(increaseContrast: Bool) -> CGFloat { increaseContrast ? 0.22 : 0.08 }

    /// 番号と「7 / 24」の濃さ (文字の色に掛ける不透明度)。候補の字より控えめで、すりガラスが中くらいの灰色になっても読める濃さ。
    /// `secondaryLabelColor` は、すりガラスの上では透けない灰色 (0.49) になり、ダークモードで白い書類の上に出すと地の色と同じになって消える。
    /// ライトは、すりガラスの上の文字の色がもともと 0.7 なので、それより薄くする。
    static func numberAlpha(dark: Bool, increaseContrast: Bool) -> CGFloat {
        if dark { return increaseContrast ? 0.9 : 0.7 }
        return increaseContrast ? 0.7 : 0.55
    }
    /// 描くときの見た目 (ダーク・ライト) で決まる色。`withAlphaComponent` だけだと作ったときの見た目の色に固まり、切り替えた後の「7 / 24」が読めなくなる。
    static func numberColor(increaseContrast: Bool) -> NSColor {
        NSColor(name: nil) { appearance in
            let dark = [.darkAqua, .vibrantDark].contains(appearance.bestMatch(from: [.aqua, .darkAqua, .vibrantLight, .vibrantDark]))
            var color = NSColor.labelColor
            appearance.performAsCurrentDrawingAppearance {
                color = NSColor.labelColor.withAlphaComponent(numberAlpha(dark: dark, increaseContrast: increaseContrast))
            }
            return color
        }
    }

    /// 選んだマスの縁の太さ。ふだんは縁なし (091 のまま)。
    static func selectionBorderWidth(increaseContrast: Bool) -> CGFloat { increaseContrast ? 2 : 0 }

    /// 格子の長い候補の全文のパネル (要件 102) の縁の太さ。ふだんは縁なし (すりガラスだけ)。
    static func tipBorderWidth(increaseContrast: Bool) -> CGFloat { increaseContrast ? 1 : 0 }
}

/// 1 つのウインドウのフェードの出し入れ。メインスレッドだけで使う。
/// 消すフェードの途中に出し直しが来たら、世代 (generation) で古い orderOut を取り消す (出し直したのに消える、を防ぐ)。
/// フェードの間も isVisible は true のままなので、「出しているか」は isShown で見る (消えかけの窓を避けたり、置き直したりしない)。
final class PanelFader {
    private var generation = 0
    /// 消すフェードの途中なら true。
    private(set) var isFadingOut = false

    /// 出している (見えていて、消すフェードの途中でない) か。
    func isShown(_ window: NSWindow) -> Bool { window.isVisible && !isFadingOut }

    /// 前面に出す。隠れていれば透明から、消すフェードの途中なら今の濃さから、不透明へ戻す。出したままなら前面に置き直すだけ。
    func show(_ window: NSWindow) {
        let wasHidden = !window.isVisible
        let wasFadingOut = isFadingOut
        // 出したまま・不透明への出し直し (1 回の更新で 2 回呼ばれることがある) では世代を進めない。
        // 進めると、直前の show が仕掛けた後始末 (不透明にそろえる) を取り消してしまう。
        if wasHidden || wasFadingOut { generation &+= 1 }
        isFadingOut = false
        let duration = PanelMotion.duration(PanelMotion.fadeInDuration, reduceMotion: PanelMotion.reduceMotion)
        guard duration > 0 else {
            window.alphaValue = 1
            window.orderFrontRegardless()
            return
        }
        if wasHidden { window.alphaValue = 0 }
        window.orderFrontRegardless()
        // 消すフェードの途中なら、濃さの値 (アニメーションの行き先で 0 のことがある) を読まずに必ず濃くする。
        guard wasHidden || wasFadingOut || window.alphaValue < 1 else { return }
        NSAnimationContext.runAnimationGroup { context in
            context.duration = duration
            context.timingFunction = CAMediaTimingFunction(name: .easeOut)
            window.animator().alphaValue = 1
        }
        // 念のための後始末: 割り込んだ消すフェードが最後に濃さを書いても、出したままなら不透明にそろえる (透明のまま残らない)。
        let current = generation
        DispatchQueue.main.asyncAfter(deadline: .now() + duration + 0.05) { [weak self, weak window] in
            guard let self, let window, self.generation == current, window.isVisible, window.alphaValue < 1 else { return }
            window.alphaValue = 1
        }
    }

    /// 隠す。animated なら短くフェードしてから orderOut する (その間に show が来たら orderOut しない)。
    /// 既に消すフェードの途中なら何もしない (打つたびに呼ばれてもフェードを始め直さない)。
    func hide(_ window: NSWindow, animated: Bool = true) {
        guard window.isVisible else {
            // 打つたびに呼ばれる。隠れていれば、仕掛け中の後始末を取り消して、濃さだけ戻しておく。
            generation &+= 1
            isFadingOut = false
            if window.alphaValue != 1 { window.alphaValue = 1 }
            return
        }
        if isFadingOut && animated { return }
        generation &+= 1
        let duration = animated ? PanelMotion.duration(PanelMotion.fadeOutDuration, reduceMotion: PanelMotion.reduceMotion) : 0
        guard duration > 0 else {
            isFadingOut = false
            window.orderOut(nil)
            window.alphaValue = 1
            return
        }
        isFadingOut = true
        NSAnimationContext.runAnimationGroup { context in
            context.duration = duration
            context.timingFunction = CAMediaTimingFunction(name: .easeIn)
            window.animator().alphaValue = 0
        }
        let current = generation
        DispatchQueue.main.asyncAfter(deadline: .now() + duration + 0.02) { [weak self, weak window] in
            guard let self, let window, self.generation == current else { return }
            self.isFadingOut = false
            window.orderOut(nil)
            window.alphaValue = 1
        }
    }
}
