// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// メインのウインドウ: 「ユーザー辞書」「専門用語集」「学習した語」「判定を調べる」「設定」のタブ。メニューの独自の項目 (登録・取り込み・書き出し・検索・タブの切り替え) を受ける
/// (ウインドウの delegate はアクションの responder chain に入る)。取り消す (⌘Z) は、ユーザー辞書・専門用語集のタブで 1 つの NSUndoManager を共有する
/// (専門用語集の「直す」はユーザー辞書も変えるので、2 つのタブの変更は 1 本の履歴で戻す)。
/// 「学習した語」「設定」「判定を調べる」のタブは辞書の取り消しを積まないので、そのタブを選んでいる間はタブごとに別の NSUndoManager を返す
/// (⌘Z で隠れたタブの変更を取り消さないように)。設定のタブは、設定の変更の取り消しをそのタブ用の NSUndoManager に積む。
/// 窓の位置・大きさと、最後に開いたタブは UserDefaults に覚える (WindowState。入力欄の中身は残さない)。
/// ほかのプロセス (IME) の変更は、選んでいるタブだけを読み直す。選んでいないタブは、選ばれる直前に読み直す (要件 100 O17)。
final class MainWindowController: NSWindowController, NSWindowDelegate, NSMenuItemValidation {
    private let dictionary: NativeDictionary
    private let tabs = MainTabViewController()
    private let userController: UserDictionaryViewController
    private let termController: TermDictionaryViewController
    private let learnedController: LearnedWordsViewController
    private let settingsController: SettingsViewController
    private let judgeController: JudgeViewController
    /// ユーザー辞書・専門用語集の取り消し (windowWillReturnUndoManager で返すほか、2 つのタブの registerUndo はウインドウを経由せず直接これに積む)。
    private let sharedUndoManager = UndoManager()
    /// 学習した語・設定・判定を調べるのタブを選んでいる間に返す (辞書の操作は積まれない)。
    private let learnedUndoManager = UndoManager()
    private let settingsUndoManager = UndoManager()
    private let judgeUndoManager = UndoManager()
    /// 覚えていた窓の位置・大きさを使ったか (使っていなければ、初めて出すときに真ん中に置く。AppDelegate.showMainWindow)。
    private(set) var restoredFrame = false

    init(dictionary: NativeDictionary) {
        self.dictionary = dictionary
        userController = UserDictionaryViewController(dictionary: dictionary)
        termController = TermDictionaryViewController(dictionary: dictionary)
        learnedController = LearnedWordsViewController(operations: dictionary)
        settingsController = SettingsViewController(dictionary: dictionary)
        judgeController = JudgeViewController(dictionary: dictionary)
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 900, height: 620),
                              styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.title = MainMenu.appName
        // 保存場所を小さく出す (MELTYPE_DATA_DIR で別の場所を使っているときに分かるように)
        if let directory = dictionary.dataDirectory {
            window.subtitle = (directory as NSString).abbreviatingWithTildeInPath
        }
        // 最小の大きさは、いちばん場所の要るタブ (専門用語集) に合わせる。幅約 778pt = 分野の一覧 + 右の列の下のボタンの列、
        // 高さ約 476pt = 右の列 (説明・同梱の分野が OFF の案内・一覧の最小・ボタン・状態。自作の分野の名前がとても長いともう少し要る)。
        // 窓の最小より狭い中身のタブがあると、そのタブを選んだだけで窓が広がり、ほかのタブに戻っても広いままになる。
        window.minSize = NSSize(width: 780, height: 480)
        // ウインドウの状態を ~/Library/Saved Application State に残さない
        window.isRestorable = false
        super.init(window: window)

        // 最後に開いたタブ。タブを足すと最初のタブが選ばれて知らせが来るので、足す前に読んでおく
        let savedTab = UserDefaults.standard.string(forKey: WindowState.selectedTabKey)
        tabs.tabStyle = .segmentedControlOnTop
        let userTab = NSTabViewItem(viewController: userController)
        userTab.label = "ユーザー辞書"
        userTab.identifier = "user"
        let termTab = NSTabViewItem(viewController: termController)
        termTab.label = "専門用語集(サンプル)"
        termTab.identifier = "term"
        tabs.addTabViewItem(userTab)
        tabs.addTabViewItem(termTab)
        let learnedTab = NSTabViewItem(viewController: learnedController)
        learnedTab.label = "学習した語"
        learnedTab.identifier = "learned"
        tabs.addTabViewItem(learnedTab)
        // 「設定」は右端 (ほかのアプリの設定と同じく、いちばん端に置く)
        let judgeTab = NSTabViewItem(viewController: judgeController)
        judgeTab.label = "判定を調べる"
        judgeTab.identifier = "judge"
        tabs.addTabViewItem(judgeTab)
        let settingsTab = NSTabViewItem(viewController: settingsController)
        settingsTab.label = "設定"
        settingsTab.identifier = "settings"
        tabs.addTabViewItem(settingsTab)
        window.contentViewController = tabs
        tabs.selectedTabViewItemIndex = WindowState.tabIndex(saved: savedTab, identifiers: tabs.tabViewItems.map { ($0.identifier as? String) ?? "" })
        // 以後、タブを切り替えるたびに覚える (アプリが落ちても、最後に開いたタブは残る)
        tabs.didSelect = { item in
            guard let identifier = item?.identifier as? String else { return }
            UserDefaults.standard.set(identifier, forKey: WindowState.selectedTabKey)
        }
        // 選んでいない間は読み直していないので、選ばれる直前に読み直す (古い一覧を一瞬でも見せない)。
        // まだ作られていないタブは何もしない (pollChanges の isViewLoaded の確かめ)。作るときに viewDidLoad などで読む
        tabs.willSelect = { item in
            (item?.viewController as? PollingTab)?.pollChanges()
        }
        window.setContentSize(NSSize(width: 900, height: 620))
        // 窓の位置・大きさを覚える (UserDefaults の「NSWindow Frame …」。動かす・大きさを変えるたびに AppKit が保存する)。
        // 覚えた位置が、外した画面の上などで見えないときは使わず、今までどおり 900×620 で真ん中に出す
        var restored = window.setFrameUsingName(WindowState.frameAutosaveName)
        if restored, !WindowState.isReachable(frame: window.frame, screens: NSScreen.screens.map(\.visibleFrame)) {
            NSWindow.removeFrame(usingName: WindowState.frameAutosaveName)
            window.setContentSize(NSSize(width: 900, height: 620))
            restored = false
        }
        window.setFrameAutosaveName(WindowState.frameAutosaveName)
        window.delegate = self
        // 隠れているタブの view は window が nil になるので、シートのためにウインドウを渡しておく
        userController.hostWindow = window
        termController.hostWindow = window
        learnedController.hostWindow = window
        settingsController.hostWindow = window
        judgeController.hostWindow = window
        // 辞書の取り消しは共有の undoManager に直接積む (window.undoManager は選んでいるタブで変わるので経由しない)
        userController.dictionaryUndoManager = sharedUndoManager
        termController.dictionaryUndoManager = sharedUndoManager
        // 設定の変更の取り消しは、設定のタブを選んでいる間の undoManager に直接積む
        settingsController.settingsUndoManager = settingsUndoManager
        // 片方のタブの変更 (専門用語の「直す」でユーザー辞書が変わるなど) を、もう片方にもすぐ反映する
        userController.didChange = { [weak self] in self?.termController.pollChanges() }
        termController.didChange = { [weak self] in self?.userController.pollChanges() }
        // ユーザー辞書の取り込み中は、専門用語集のタブからユーザー辞書へ書く操作 (直す・複製) も止める。
        // 本体が取り込みで書き終えるまで、メインスレッドが本体のロックを待って固まらないように (要件 110)
        termController.isUserImporting = { [weak self] in self?.userController.isImporting ?? false }
        userController.importingDidChange = { [weak self] in self?.termController.userImportingChanged() }
        restoredFrame = restored
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    /// NSWindow の undo:/redo: (⌘Z / ⇧⌘Z) と、テキスト欄の文字の取り消しが使う undoManager はここで決まる。
    /// ユーザー辞書・専門用語集のタブを選んでいる間だけ共有の undoManager を返す。ほかのタブでは、そのタブ専用の undoManager を返すので、
    /// ⌘Z で隠れたタブの辞書の変更が取り消されることはない (辞書の変更を積む側は window.undoManager を経由せず sharedUndoManager に直接積む)。
    /// 設定のタブの undoManager には、設定の変更の取り消しが積まれる (SettingsViewController が settingsUndoManager に直接積む)。
    func windowWillReturnUndoManager(_ window: NSWindow) -> UndoManager? {
        switch Tab(rawValue: tabs.selectedTabViewItemIndex) {
        case .learned: return learnedUndoManager
        case .settings: return settingsUndoManager
        case .judge: return judgeUndoManager
        case .user, .term, nil: return sharedUndoManager
        }
    }

    /// ほかのプロセス (IME) の変更を拾う (1.5 秒ごと・アプリが前に出たとき)。窓が見えている間、選んでいるタブだけを読み直す。
    func pollChanges() {
        let items = tabs.tabViewItems
        for index in TabPolling.tabsToPoll(selected: tabs.selectedTabViewItemIndex, count: items.count, windowVisible: window?.isVisible == true) {
            (items[index].viewController as? PollingTab)?.pollChanges()
        }
    }

    /// アプリを終えてよいか。ユーザー辞書の取り込みの途中なら false を返し、取り込みが終わってから quit を呼ぶ (要件 110)。
    func quitWhenIdle(_ quit: @escaping () -> Void) -> Bool {
        userController.quitWhenIdle(quit)
    }

    // ---- メニュー ----

    /// タブの位置 (表示メニューの ⌘1〜⌘5 と同じ順)。
    private enum Tab: Int { case user = 0, term, learned, judge, settings }

    /// 判定を調べるのタブには検索が無い。
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        switch menuItem.action {
        case #selector(focusSearch(_:)): return tabs.selectedTabViewItemIndex != Tab.judge.rawValue
        // ユーザー辞書の取り込みの途中は、取り込み・登録・専門用語集へ移すを始めない (要件 110)
        case #selector(moveToTermDomain(_:)): return tabs.selectedTabViewItemIndex == 0 && userController.hasSelection && !userController.isImporting
        case #selector(exportTermDomain(_:)): return tabs.selectedTabViewItemIndex == 1 && termController.hasUserDomainSelected
        case #selector(importDictionary(_:)), #selector(addWord(_:)): return !userController.isImporting
        default: return true
        }
    }

    @objc func addWord(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 0
        userController.addWord(sender)
    }

    @objc func importDictionary(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 0
        userController.importDictionary(sender)
    }

    @objc func exportDictionary(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 0
        userController.exportDictionary(sender)
    }

    @objc func focusSearch(_ sender: Any?) {
        switch tabs.selectedTabViewItemIndex {
        case 0: userController.focusSearch()
        case 1: termController.focusSearch()
        case Tab.learned.rawValue: learnedController.focusSearch()
        case Tab.settings.rawValue: settingsController.focusSearch()
        default: break   // 判定を調べるのタブに検索は無い
        }
    }

    /// ユーザー辞書で選んだ語を、自作の専門用語集へ移す。
    @objc func moveToTermDomain(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 0
        userController.moveToTermDomain(sender)
    }

    @objc func newTermDomain(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 1
        termController.newDomain(sender)
    }

    @objc func importTermDomain(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 1
        termController.importDomain(sender)
    }

    @objc func exportTermDomain(_ sender: Any?) {
        tabs.selectedTabViewItemIndex = 1
        termController.exportDomain(sender)
    }

    @objc func showUserDictionary(_ sender: Any?) { tabs.selectedTabViewItemIndex = 0 }

    @objc func showTermDictionary(_ sender: Any?) { tabs.selectedTabViewItemIndex = 1 }

    @objc func showLearnedWords(_ sender: Any?) { tabs.selectedTabViewItemIndex = Tab.learned.rawValue }

    @objc func showSettings(_ sender: Any?) { tabs.selectedTabViewItemIndex = Tab.settings.rawValue }

    @objc func showJudge(_ sender: Any?) { tabs.selectedTabViewItemIndex = Tab.judge.rawValue }

    @objc func openDataFolder(_ sender: Any?) {
        guard let directory = dictionary.dataDirectory else { return }
        NSWorkspace.shared.open(URL(fileURLWithPath: directory, isDirectory: true))
    }
}

/// ほかのプロセスの変更を読み直せるタブ (選んでいるタブだけを読み直すため)。どれも、まだ view が作られていなければ何もしない。
protocol PollingTab: AnyObject {
    func pollChanges()
}

extension UserDictionaryViewController: PollingTab {}
extension TermDictionaryViewController: PollingTab {}
extension LearnedWordsViewController: PollingTab {}
extension JudgeViewController: PollingTab {}
extension SettingsViewController: PollingTab {}

/// タブを切り替えたら知らせる NSTabViewController (最後に開いたタブを覚えるため・選ばれるタブを読み直すため)。
private final class MainTabViewController: NSTabViewController {
    var willSelect: ((NSTabViewItem?) -> Void)?
    var didSelect: ((NSTabViewItem?) -> Void)?

    override func tabView(_ tabView: NSTabView, willSelect tabViewItem: NSTabViewItem?) {
        super.tabView(tabView, willSelect: tabViewItem)
        willSelect?(tabViewItem)
    }

    override func tabView(_ tabView: NSTabView, didSelect tabViewItem: NSTabViewItem?) {
        super.tabView(tabView, didSelect: tabViewItem)
        didSelect?(tabViewItem)
    }
}
