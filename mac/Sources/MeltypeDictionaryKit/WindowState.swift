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
}
