// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 本体は、学習データの保存を少し待ってまとめる (要件 166)。待っている間に IME が止められても失わないよう、
/// 入力欄を離れるとき・スリープと電源を切る前・ふつうの終了・終了の合図 (SIGTERM。更新や `pkill -x Meltype`) で、待たずに書かせる。
/// 強制終了 (SIGKILL・クラッシュ) では間に合わない (最大 10 秒ぶんの学習が消える。ファイルは壊れない)。
enum LearningFlush {
    /// 終了の合図のとき、書き終わりを待つ上限 (秒)。書けなくても、ここまで待ったら終わる (止まらない IME にしない)。
    private static let exitWait = 1.0
    private static let queue = DispatchQueue(label: "Meltype.learningFlush", qos: .utility)
    private static var signalSource: DispatchSourceSignal?

    static func start() {
        // SIG_IGN にすると、IME が起動した子 (更新の install.sh など) まで合図を無視するので、何もしない関数を置く (子では既定に戻る)。
        signal(SIGTERM) { _ in }
        // 書いているスレッドやメインスレッドが止まっていても終われるよう、合図は別の列で受ける
        let source = DispatchSource.makeSignalSource(signal: SIGTERM, queue: DispatchQueue(label: "Meltype.sigterm", qos: .userInitiated))
        source.setEventHandler {
            let done = DispatchSemaphore(value: 0)
            DispatchQueue(label: "Meltype.exitFlush", qos: .userInitiated).async {
                NativeCore.shared.flushLearning()
                done.signal()
            }
            _ = done.wait(timeout: .now() + exitWait)
            // 合図を受けたときの、もとの終わり方をする (終了コードも同じ)
            signal(SIGTERM, SIG_DFL)
            kill(getpid(), SIGTERM)
        }
        source.resume()
        signalSource = source
        let center = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.willSleepNotification, NSWorkspace.willPowerOffNotification] {
            center.addObserver(forName: name, object: nil, queue: nil) { _ in NativeCore.shared.flushLearning() }
        }
        // ふつうの終了 (NSApp.terminate) でも、本体の ProcessExit は動かない (要件 166 の査読で確かめた)
        NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil, queue: nil) { _ in NativeCore.shared.flushLearning() }
    }

    /// 入力欄を離れたとき。書くものがあれば裏で書く (入力欄の切り替えを待たせない)。
    static func flushInBackground() {
        queue.async { NativeCore.shared.flushLearning() }
    }
}
