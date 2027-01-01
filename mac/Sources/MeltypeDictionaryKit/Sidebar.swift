// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 「Meltype 辞書」の右側に出す画面。並びは表示メニューの ⌘1〜⌘5 と同じ。
/// 識別子 (rawValue) は、最後に開いた所として覚える名前 (WindowState.selectedTabKey。上のタブだった前の版と同じ名前)。
public enum SidebarPane: String, CaseIterable {
    case user, term, learned, judge, settings
}

/// 左の一覧の 1 行が開く所 (要件 190 第 4 段)。設定だけは、本体の見出し (MacSettingsCatalog の group) ごとに 1 行になる。
public enum SidebarPlace: Hashable {
    case user, term, learned, judge
    case setting(String)

    /// 右側に出す画面。
    public var pane: SidebarPane {
        switch self {
        case .user: return .user
        case .term: return .term
        case .learned: return .learned
        case .judge: return .judge
        case .setting: return .settings
        }
    }

    /// 一覧と窓のタイトルに出す名前。
    public var title: String {
        switch self {
        case .user: return "ユーザー辞書"
        case .term: return "専門用語集(サンプル)"
        case .learned: return "学習した語"
        case .judge: return "判定を調べる"
        case let .setting(group): return Sidebar.settingTitle(group)
        }
    }

    /// 一覧に出す SF Symbols の名前 (macOS 13 までにあるもの)。
    public var symbolName: String {
        switch self {
        case .user: return "character.book.closed"
        case .term: return "books.vertical"
        case .learned: return "brain.head.profile"
        case .judge: return "text.magnifyingglass"
        case let .setting(group): return Sidebar.settingSymbols[group] ?? "gearshape"
        }
    }
}

/// 左の一覧の中身。画面 (AppKit) から切り離して、--self-test で「設定の見出しがどれも 1 回だけ出る」を確かめられるようにしてある。
public enum Sidebar {
    /// 本体の「辞書」の見出しは、登録提案の設定だけなので、上の「辞書」と紛れない名前で出す。
    static let dictionaryGroup = "辞書"
    /// ログの見出しは、設定ではなく「困ったとき」に置く。
    static let logGroup = "ログ"

    public static let settingSymbols = [
        "変換の基本": "slider.horizontal.3",
        "英語と日本語の判定": "arrow.left.arrow.right",
        "キー操作": "keyboard",
        "記号・句読点": "textformat.123",
        "候補に出すもの": "list.bullet.rectangle",
        dictionaryGroup: "text.badge.plus",
        logGroup: "doc.text",
    ]

    /// 設定の見出しの名前。見出しが分からないとき (設定ファイルを読めない) は「設定」。
    public static func settingTitle(_ group: String) -> String {
        if group.isEmpty { return "設定" }
        return group == dictionaryGroup ? "辞書の登録提案" : group
    }

    /// 一覧の区切りと、その中の行。groups は設定の見出し (本体の並び)。読めないとき (空) は「設定」の 1 行だけを出し、開けば理由が見える。
    public static func sections(groups: [String]) -> [(title: String, places: [SidebarPlace])] {
        let settings = groups.isEmpty ? [""] : groups.filter { $0 != logGroup }
        let logs = groups.filter { $0 == logGroup }
        return [
            ("辞書", [.user, .term, .learned]),
            ("設定", settings.map(SidebarPlace.setting)),
            ("困ったとき", [.judge] + logs.map(SidebarPlace.setting)),
        ]
    }

    /// 設定のいちばん上の見出し (⌘5・前の版が覚えた「設定」タブが開く所)。
    public static func firstSetting(groups: [String]) -> SidebarPlace {
        .setting(groups.first { $0 != logGroup } ?? groups.first ?? "")
    }
}
