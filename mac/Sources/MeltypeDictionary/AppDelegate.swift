// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// アプリ全体: 多重起動の防止、本体 (libMeltypeNative.dylib) の読み込み、メインのウインドウ、ほかのプロセス (IME) の変更の確認。
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var windowController: MainWindowController?
    private var pollTimer: Timer?

    func applicationWillFinishLaunching(_ notification: Notification) {
        // 多重起動しない: すでに動いていれば、そちらを前に出して終わる
        // (入力メニューから開くときは LaunchServices が既存のものを前に出すので、ここに来るのは実行ファイルを直接起動したときなど)。
        if let identifier = Bundle.main.bundleIdentifier {
            let me = ProcessInfo.processInfo.processIdentifier
            if let other = NSRunningApplication.runningApplications(withBundleIdentifier: identifier).first(where: { $0.processIdentifier != me }) {
                other.activate(options: [.activateAllWindows])
                exit(0)
            }
        }
        NSApp.mainMenu = MainMenu.build()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let dictionary: NativeDictionary
        do {
            dictionary = try NativeDictionary(libraryPath: NativeDictionary.defaultLibraryPath())
        } catch {
            NSApp.activate(ignoringOtherApps: true)
            let alert = NSAlert()
            alert.alertStyle = .critical
            alert.messageText = "辞書を開けませんでした"
            alert.informativeText = "\(error)"
            alert.runModal()
            NSApp.terminate(nil)
            return
        }
        // 「判定を調べる」が IME と同じ英単語の判定 (NSSpellChecker) を使えるようにする
        dictionary.setWordChecker(isEnglishWordCallback)
        let controller = MainWindowController(dictionary: dictionary)
        windowController = controller
        applyLaunchCommand(CommandLine.arguments)
        DistributedNotificationCenter.default().addObserver(
            self,
            selector: #selector(handleExternalCommand(_:)),
            name: Notification.Name("io.github.yksr-melt.Meltype.dictionary.command"),
            object: nil,
            suspensionBehavior: .deliverImmediately
        )
        showMainWindow()
        // IME (別のプロセス) が登録・分野の切り替えをしたら、一覧に反映する (本体は版を比べるだけなので軽い)。
        // 読み直すのは、窓が見えている間の、選んでいるタブだけ (MainWindowController.pollChanges。要件 100 O17)。
        let timer = Timer(timeInterval: 1.5, repeats: true) { [weak self] _ in self?.windowController?.pollChanges() }
        RunLoop.main.add(timer, forMode: .common)
        pollTimer = timer
    }

    /// ウインドウを前に出す (入力メニューから開いたとき・Dock から開き直したとき)。
    /// 初めて出すときは真ん中に置く。ただし前に閉じたときの位置・大きさを覚えていれば、そこに出す (MainWindowController)。
    private func showMainWindow() {
        guard let controller = windowController, let window = controller.window else { return }
        if !window.isVisible && !controller.restoredFrame { window.center() }
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationDidBecomeActive(_ notification: Notification) {
        windowController?.pollChanges()
        if let window = windowController?.window, !window.isVisible || window.isMiniaturized {
            window.deminiaturize(nil)
            window.makeKeyAndOrderFront(nil)
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showMainWindow()
        return true
    }

    /// ウインドウを閉じたら終わる (設定アプリと同じ。次に開くときは入力メニューから)。
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }

    /// ユーザー辞書の取り込み (裏のスレッド) の途中なら、終わるまで待ってから終える (窓を閉じた・⌘Q。取り込んだ語を、知らせずに失わないため。要件 110)。
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard let controller = windowController else { return .terminateNow }
        let now = controller.quitWhenIdle { NSApp.reply(toApplicationShouldTerminate: true) }
        return now ? .terminateNow : .terminateLater
    }

    func applicationWillTerminate(_ notification: Notification) {
        DistributedNotificationCenter.default().removeObserver(self)
        pollTimer?.invalidate()
    }

    private func applyLaunchCommand(_ args: [String]) {
        func value(after flag: String) -> String? {
            guard let i = args.firstIndex(of: flag), i + 1 < args.count else { return nil }
            return args[i + 1]
        }
        let tab = value(after: "--tab")
        let word = value(after: "--word")
        let before = value(after: "--before")
        let after = value(after: "--after")
        if tab != nil || word != nil {
            windowController?.openExternal(tab: tab, word: word, before: before, after: after)
        }
    }

    @objc private func handleExternalCommand(_ note: Notification) {
        guard let str = note.userInfo?["json"] as? String,
              let data = str.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return }
        DispatchQueue.main.async { [weak self] in
            self?.windowController?.openExternal(
                tab: obj["tab"] as? String,
                word: obj["word"] as? String,
                before: obj["before"] as? String,
                after: obj["after"] as? String
            )
            self?.showMainWindow()
        }
    }
}
