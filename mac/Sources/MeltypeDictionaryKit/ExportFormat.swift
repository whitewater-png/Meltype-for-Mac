// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// ユーザー辞書の書き出しの形式 (要件 109)。「書き出す…」の保存パネルのポップアップで選ぶ。画面 (AppKit) から切り離して、--self-test で確かめる。
/// rawValue は本体 (C# の UserDictionaryExportFormat・meltype_userdict_export_format の format) に渡す数なので変えない。
public enum ExportFormat: Int32, CaseIterable {
    /// Microsoft IME の一覧の形式 (UTF-16、品詞はすべて名詞)。今までの書き出し。
    case msIme = 0
    /// Google 日本語入力の形式 (UTF-8、「読み<Tab>単語<Tab>名詞<Tab>」)。
    case google = 1
    /// macOS の「テキスト置換」の形式 (XML の plist。phrase = 語、shortcut = 読み)。
    case textSubstitution = 2

    /// ポップアップの項目の名前。
    public var title: String {
        switch self {
        case .msIme: return "Microsoft IME の形式 (UTF-16)"
        case .google: return "Google 日本語入力の形式 (UTF-8)"
        case .textSubstitution: return "macOS のテキスト置換 (plist)"
        }
    }

    /// 保存パネルの説明。
    public var panelMessage: String {
        switch self {
        case .msIme: return "Microsoft IME の形式 (UTF-16) で書き出します。Microsoft IME・Google 日本語入力・ATOK の辞書ツールで取り込めます。"
        case .google: return "Google 日本語入力の形式 (UTF-8、タブ区切り) で書き出します。Google 日本語入力の辞書ツールの「インポート」で取り込めます。"
        case .textSubstitution: return "macOS の「テキスト置換」の形式 (plist) で書き出します。システム設定の「テキスト置換」の一覧へドラッグすると取り込めます (読みが「入力」、単語が「変換」になります)。"
        }
    }

    /// ファイル名の拡張子 (点なし)。
    public var fileExtension: String {
        switch self {
        case .msIme, .google: return "txt"
        case .textSubstitution: return "plist"
        }
    }

    /// 状態の欄に出す、形式の短い名前。
    public var shortName: String {
        switch self {
        case .msIme: return "Microsoft IME の形式"
        case .google: return "Google 日本語入力の形式"
        case .textSubstitution: return "テキスト置換の形式"
        }
    }

    /// ファイル名の頭 (日付の前)。
    public static let baseName = "Meltype-ユーザー辞書"

    /// 保存パネルに最初に入れておく名前 (例: Meltype-ユーザー辞書-20261216.txt)。dateText は yyyyMMdd。
    public func defaultFileName(dateText: String) -> String {
        "\(Self.baseName)-\(dateText).\(fileExtension)"
    }

    /// 形式を切り替えたとき、入力済みの名前の拡張子を付け替える。.txt / .plist (大文字も) なら置き換え、ほかの拡張子・拡張子なしなら後ろに足す。
    /// 拡張子を除くと名前が空になる (「.txt」だけ・空) ときは baseName を使う (点で始まる見えないファイルにしないため)。
    public func renamed(_ name: String) -> String {
        var stem = name
        if let dot = name.lastIndex(of: ".") {
            let ext = name[name.index(after: dot)...].lowercased()
            if Self.allCases.contains(where: { $0.fileExtension == ext }) { stem = String(name[..<dot]) }
        }
        if stem.trimmingCharacters(in: .whitespaces).isEmpty { stem = Self.baseName }
        return "\(stem).\(fileExtension)"
    }

    /// 書き出したあとの状態の文。skipped はその形式で書けないため飛ばした語の数 (ふつうは 0)。
    public func summary(count: Int, skipped: Int, fileName: String) -> String {
        let head = "\(count) 語を書き出しました (\(shortName)): \(fileName)"
        return skipped > 0 ? head + " (\(skipped) 語は、この形式で書けない文字を含むため飛ばしました)" : head
    }
}
