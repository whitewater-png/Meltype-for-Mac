// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 「Meltype 辞書」のツールバーのタブ (要件 106)。タブの識別子と、ツールバーに出す SF Symbols の名前の表。
/// 画面 (AppKit) から切り離して、--self-test で「全タブに記号がある・重ならない」を確かめられるようにしてある。
/// 記号は macOS 11 (SF Symbols 2) からある名前だけを使う (このアプリは macOS 13.3 以降)。
/// それでも名前が見つからない版の macOS では、画面の側でアイコンを付けず、タブの名前 (文字) だけで出す。
public enum ToolbarTabs {
    /// タブの識別子 (左から順。表示メニューの ⌘1〜⌘5 と同じ順。WindowState が最後のタブとして覚えるのもこの識別子)。
    public static let identifiers = ["user", "term", "learned", "judge", "settings"]

    /// タブの識別子 → SF Symbols の名前。知らない識別子なら nil (アイコンを付けず、文字だけで出す)。
    /// ユーザー辞書・学習した語は、空の一覧の案内 (UI.emptyState) と同じ記号にそろえる。
    public static func symbolName(for identifier: String) -> String? {
        switch identifier {
        case "user": return "character.book.closed"
        case "term": return "books.vertical"
        case "learned": return "brain.head.profile"
        case "judge": return "text.magnifyingglass"
        case "settings": return "gearshape"
        default: return nil
        }
    }
}
