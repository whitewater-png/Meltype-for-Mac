// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import CoreGraphics
import Foundation

/// 「Meltype 辞書」の窓の位置・大きさと、最後に開いたタブを覚える決まり (UserDefaults。入力欄の中身は残さない)。
/// 画面 (AppKit) から切り離して、--self-test で確かめられるようにしてある。
public enum WindowState {
    /// 窓の位置・大きさを覚える名前 (NSWindow.setFrameAutosaveName。UserDefaults の「NSWindow Frame <名前>」に入る)。
    public static let frameAutosaveName = "MeltypeDictionaryMainWindow"
    /// 最後に開いたタブの識別子を入れる UserDefaults の鍵。
    public static let selectedTabKey = "MeltypeDictionarySelectedTab"

    /// 覚えていたタブの識別子 → タブの位置。覚えていない・今は無いタブの識別子なら 0 (最初のタブ。今までどおり)。
    public static func tabIndex(saved: String?, identifiers: [String]) -> Int {
        guard let saved, let index = identifiers.firstIndex(of: saved) else { return 0 }
        return index
    }

    /// 覚えていた窓の位置で、タイトルバー (窓の上端の帯) がどれかの画面の見える範囲に十分出ているか。
    /// 外した画面の上の位置を覚えていたときに、見えない所へ窓を出さないため (そのときは今までどおり真ん中に出す)。
    /// 座標は AppKit と同じ (原点は左下、y は上へ増える)。帯の高さは titleBarHeight、見えている幅が minVisibleWidth (窓が狭ければ窓の幅) 以上なら true。
    public static func isReachable(frame: CGRect, screens: [CGRect], titleBarHeight: CGFloat = 22, minVisibleWidth: CGFloat = 80) -> Bool {
        guard frame.width > 0, frame.height > 0 else { return false }
        let titleBar = CGRect(x: frame.minX, y: frame.maxY - titleBarHeight, width: frame.width, height: titleBarHeight)
        let needed = min(minVisibleWidth, frame.width)
        return screens.contains { screen in
            let shown = titleBar.intersection(screen)
            return !shown.isNull && shown.width >= needed && shown.height >= titleBarHeight / 2
        }
    }

    /// 窓の大きさをタブで変えないための決まり (要件 106)。タブを切り替える前 (または覚えていた位置を使った直後) の窓の枠 expected と、
    /// 今の枠 actual から、窓を置き直す先の枠を返す (今のままでよければ nil = 何もしない)。
    /// 置き直す先は expected の大きさ。ただし minimum (今の窓の最小の枠の大きさ) より小さければ minimum まで広げ、
    /// そのときも窓の上端 (タイトルバーの位置) は expected のまま動かさない。今の大きさとの差が 0.5pt 未満なら丸めの違いとして nil。
    /// expected が分からない (大きさ 0) ときも nil。座標は AppKit と同じ (原点は左下、y は上へ増える)。
    public static func frameToKeep(expected: CGRect, actual: CGRect, minimum: CGSize) -> CGRect? {
        guard expected.width > 0, expected.height > 0 else { return nil }
        let width = max(expected.width, minimum.width)
        let height = max(expected.height, minimum.height)
        guard abs(width - actual.width) >= 0.5 || abs(height - actual.height) >= 0.5 else { return nil }
        return CGRect(x: expected.minX, y: expected.maxY - height, width: width, height: height)
    }
}
