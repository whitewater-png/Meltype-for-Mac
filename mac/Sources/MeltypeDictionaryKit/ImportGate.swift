// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 裏のスレッドで動かす取り込みの見張り (要件 110)。メインスレッドだけで使う値。
/// - 取り込みは 1 度に 1 つ (二重に取り込まない)。
/// - 取り込みの途中でアプリを終えるとき (窓を閉じる・⌘Q) は、取り込みが終わるまで待ってから終える (取り込んだ語を、知らせずに失わないため)。
public struct ImportGate {
    public private(set) var isRunning = false
    /// 取り込みの途中に終了を頼まれ、終わるのを待っているか。
    public private(set) var isQuitWaiting = false

    public init() {}

    /// 取り込みを始めてよいか。よければ始めた印を付けて true。すでに取り込み中なら何もせず false。
    public mutating func begin() -> Bool {
        guard !isRunning else { return false }
        isRunning = true
        return true
    }

    /// 取り込みが終わった。終了を待っていたなら true (呼び出し側は、知らせのシートを出さずにアプリの終了を進める)。
    public mutating func end() -> Bool {
        isRunning = false
        let quit = isQuitWaiting
        isQuitWaiting = false
        return quit
    }

    /// アプリを終えてよいか。取り込み中でなければ true (すぐ終えてよい)。取り込み中なら、終わるのを待つ印を付けて false。
    public mutating func requestQuit() -> Bool {
        guard isRunning else { return true }
        isQuitWaiting = true
        return false
    }
}
