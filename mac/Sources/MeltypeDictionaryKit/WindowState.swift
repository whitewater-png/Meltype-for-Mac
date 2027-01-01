// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import CoreGraphics
import Foundation

/// 「Meltype 辞書」の窓の位置・大きさと、最後に開いた所を覚える決まり (UserDefaults。入力欄の中身は残さない)。
/// 画面 (AppKit) から切り離して、--self-test で確かめられるようにしてある。
public enum WindowState {
    /// 窓の位置・大きさを覚える名前 (NSWindow.setFrameAutosaveName。UserDefaults の「NSWindow Frame <名前>」に入る)。
    public static let frameAutosaveName = "MeltypeDictionaryMainWindow"
    /// 最後に開いた画面の識別子 (SidebarPane) を入れる UserDefaults の鍵。名前と値は、上のタブだった前の版と同じ (前の版に戻しても、同じ画面が開く)。
    public static let selectedTabKey = "MeltypeDictionarySelectedTab"
    /// 設定で最後に見ていた見出しを入れる UserDefaults の鍵。前の版は書かない。
    public static let selectedSettingKey = "MeltypeDictionarySelectedSetting"

    /// 覚えていた画面と見出し → 開く所。覚えていない・今は無い画面ならユーザー辞書、設定で見出しが無ければ設定のいちばん上。
    public static func place(tab: String?, setting: String?, groups: [String]) -> SidebarPlace {
        switch tab.flatMap(SidebarPane.init(rawValue:)) {
        case .term: return .term
        case .learned: return .learned
        case .judge: return .judge
        case .settings:
            if let setting, groups.contains(setting) { return .setting(setting) }
            return Sidebar.firstSetting(groups: groups)
        case .user, nil: return .user
        }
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

    /// 窓の大きさを画面の切り替えで変えないための決まり (要件 106)。切り替える前 (または覚えていた位置を使った直後) の窓の枠 expected と、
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
