// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 入力メニューにいつも出す項目 (要件 190 第 3 段)。まとまりと並びを決めるだけで、働きは InputController が持つ。
enum InputMenuItem: CaseIterable {
    case openDictionary, registerWord, characterPalette
    case pauseLearning, companion
    case updateCheck, checkUpdateNow, report
    case clearSuggestions, clearLearning

    var title: String {
        switch self {
        case .openDictionary: return "設定・辞書…"
        case .registerWord: return "選択中の文字をユーザー辞書に登録…"
        case .characterPalette: return "絵文字と記号…"
        case .pauseLearning: return "学習を一時停止"
        case .companion: return "補助アプリとの連携"
        case .updateCheck: return "更新を確認する"
        case .checkUpdateNow: return "今すぐ更新を確認する"
        case .report: return "不具合の報告・提案…"
        case .clearSuggestions: return "辞書の登録提案の履歴を消去…"
        case .clearLearning: return "学習データをすべて消去…"
        }
    }

    /// 使うもの・切り替え・更新と報告・消去。まとまりの間に区切り線を入れる。取り消せない消去は、いちばん下。
    static func groups(supportsLearningPause: Bool) -> [[InputMenuItem]] {
        [[.openDictionary, .registerWord, .characterPalette],
         supportsLearningPause ? [.pauseLearning, .companion] : [.companion],
         [.updateCheck, .checkUpdateNow, .report],
         [.clearSuggestions, .clearLearning]]
    }
}

/// 入力メニューの先頭に出す、今の状態の行 (要件 164)。文を決めるだけで、画面にも設定にも触れない (`--self-test` で確かめる)。
enum InputMenuStatus {
    /// 行を選んだときにすること。none は押せない行 (知らせるだけ)。
    enum Action { case none, resumeZenzai, resumeLearning, fetchModel }

    struct Line: Equatable {
        let title: String
        let action: Action
    }

    /// Zenzai の状態 (設定が ON のときだけ見る)。
    enum Zenzai { case off, preparing, ready, slow, loadFailed, needsModel, previousModel }

    /// missing は、今の版のモデルが無く、頼まれるまで取得しないで待っていること (要件 195)。
    static func zenzai(enabled: Bool, suspension: ZenzaiModel.Suspension?, ready: Bool, busy: Bool, missing: Bool = false) -> Zenzai {
        guard enabled else { return .off }
        switch suspension {
        case .slow: return .slow
        case .loadFailed: return .loadFailed
        case nil:
            if missing, !busy { return ready ? .previousModel : .needsModel }
            return ready ? .ready : busy ? .preparing : .off
        }
    }

    static func lines(zenzai: Zenzai, learningPaused: Bool, megabytes: Int = 0) -> [Line] {
        var lines: [Line] = []
        if learningPaused { lines.append(Line(title: "学習を一時停止中 (選ぶと再開)", action: .resumeLearning)) }
        switch zenzai {
        case .off: break
        case .preparing: lines.append(Line(title: "Zenzai: モデルを準備中", action: .none))
        case .ready: lines.append(Line(title: "Zenzai: 使用中", action: .none))
        case .slow: lines.append(Line(title: "Zenzai: 変換が遅いため休止中 (選ぶとすぐ再開)", action: .resumeZenzai))
        case .needsModel: lines.append(Line(title: "Zenzai: モデルを取得する (約 \(megabytes) MB)", action: .fetchModel))
        case .previousModel: lines.append(Line(title: "Zenzai: 前のモデルを使用中。新しいモデルを取得する (約 \(megabytes) MB)", action: .fetchModel))
        case .loadFailed: lines.append(Line(title: "Zenzai: モデルを読み込めないため停止中", action: .none))
        }
        return lines
    }
}
