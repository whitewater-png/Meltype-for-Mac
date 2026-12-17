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
