// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// メインのウインドウ: 「ユーザー辞書」「専門用語集」「学習した語」「判定を調べる」「設定」のタブ。メニューの独自の項目 (登録・取り込み・書き出し・検索・すべての辞書から探す・タブの切り替え) を受ける
/// (ウインドウの delegate はアクションの responder chain に入る)。取り消す (⌘Z) は、ユーザー辞書・専門用語集のタブで 1 つの NSUndoManager を共有する
/// (専門用語集の「直す」はユーザー辞書も変えるので、2 つのタブの変更は 1 本の履歴で戻す)。
/// 「学習した語」「設定」「判定を調べる」のタブは辞書の取り消しを積まないので、そのタブを選んでいる間はタブごとに別の NSUndoManager を返す
/// (⌘Z で隠れたタブの変更を取り消さないように)。設定のタブは、設定の変更の取り消しをそのタブ用の NSUndoManager に積む。
/// 窓の位置・大きさと、最後に開いたタブは UserDefaults に覚える (WindowState。入力欄の中身は残さない)。
/// タブは窓のツールバーに SF Symbols のアイコン付きで出す (要件 106)。窓の大きさはタブで変えない (MainTabViewController)。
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
    /// 「すべての辞書から探す…」(要件 108) で最後に入れた検索の文字 (次に開いたときに入れておく。メモリーだけで、アプリを終えれば残らない)。
    private var lastGlobalQuery = ""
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
        // 高さ約 476pt (タイトルバー込みの窓の枠) = 右の列 (説明・同梱の分野が OFF の案内・一覧の最小・ボタン・状態。自作の分野の名前がとても長いともう少し要る)。
        // 窓の最小より狭い中身のタブがあると、そのタブを選んだだけで窓が広がり、ほかのタブに戻っても広いままになる。
        // タブをツールバーに出すので (要件 106)、最小は窓の枠 (minSize) ではなく中身 (contentMinSize) で決める。
        // 枠で決めるとツールバーの高さの分だけタブの中身の場所が減り、最小の窓で専門用語集が窓を広げてしまう。
        // 中身の最小 780×452 は、前の枠の最小 780×480 からタイトルバー (28pt) を引いたもの。前はこの中にタブの切り替え (文字のボタンの列) もあったので、
        // タブの中身が使える場所は前より減らない (窓の枠の最小は、ツールバーの分だけ前より高くなる)。
        window.contentMinSize = NSSize(width: 780, height: 452)
        // ウインドウの状態を ~/Library/Saved Application State に残さない
        window.isRestorable = false
        // タブを出すツールバーは、設定アプリと同じ形にする (アイコンの下に名前、真ん中にそろえる。macOS 11 から。要件 106)
        window.toolbarStyle = .preference
        super.init(window: window)

        // 最後に開いたタブ。タブを足すと最初のタブが選ばれて知らせが来るので、足す前に読んでおく
        let savedTab = UserDefaults.standard.string(forKey: WindowState.selectedTabKey)
        // タブは窓のツールバーに、SF Symbols のアイコンと名前で出す (macOS の設定アプリと同じ見せ方。要件 106)。
        // ツールバーは NSTabViewController が作って持つ (窓の toolbar の delegate になる)。項目の名前はタブの label、アイコンは image。
        // 窓の大きさはタブで変えない: タブの中身は preferredContentSize を決めず (0 のまま)、MainTabViewController がタブの切り替えの前後で窓の枠を比べて戻す。
        tabs.tabStyle = .toolbar
        // タブは Tab の順 (= タブの位置。表示メニューの ⌘1〜⌘5・windowWillReturnUndoManager が使う) に足し、識別子は ToolbarTabs.identifiers の同じ位置から取る。
        // Tab の並びと ToolbarTabs.identifiers が食い違っていないかは、--self-test の画面の部品 (selfTestChecks) で確かめる。
        // 「設定」は右端 (ほかのアプリの設定と同じく、いちばん端に置く)
        assert(Tab.allCases.map(\.identifier) == ToolbarTabs.identifiers, "Tab の並びと ToolbarTabs.identifiers が合わない")
        for (tab, identifier) in zip(Tab.allCases, ToolbarTabs.identifiers) {
            let controller: NSViewController
            let label: String
            switch tab {
            case .user: controller = userController; label = "ユーザー辞書"
            case .term: controller = termController; label = "専門用語集(サンプル)"
            case .learned: controller = learnedController; label = "学習した語"
            case .judge: controller = judgeController; label = "判定を調べる"
            case .settings: controller = settingsController; label = "設定"
            }
            let item = NSTabViewItem(viewController: controller)
            item.label = label
            item.identifier = identifier
            item.toolTip = label
            // 記号の名前が見つからない版の macOS なら nil = アイコンを付けず、名前 (文字) だけで出す。
            // 読み上げの説明はタブの名前にする (ツールバーを「アイコンのみ」にしても、VoiceOver がタブの名前を読むように)
            item.image = ToolbarTabs.symbolName(for: identifier).flatMap { NSImage(systemSymbolName: $0, accessibilityDescription: label) }
            tabs.addTabViewItem(item)
        }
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
        // 覚えていた枠を使ったら、初めて出したときにその枠のままか確かめる (ツールバーが窓を出すときに付くと、その高さの分だけ窓が伸び、
        // 伸びた枠を覚えて、開くたびに伸びていくのを防ぐ。MainTabViewController.viewDidAppear)
        tabs.frameToKeepOnFirstShow = restored ? window.frame : nil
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

    // ---- 窓の大きさが変わる途中 (要件 106。タブの切り替えで窓の枠を戻す処理を、その間は止める。MainTabViewController) ----

    func windowWillEnterFullScreen(_ notification: Notification) { tabs.isFullScreenTransitioning = true }
    func windowDidEnterFullScreen(_ notification: Notification) { tabs.isFullScreenTransitioning = false }
    func windowDidFailToEnterFullScreen(_ window: NSWindow) { tabs.isFullScreenTransitioning = false }
    func windowWillExitFullScreen(_ notification: Notification) { tabs.isFullScreenTransitioning = true }
    func windowDidExitFullScreen(_ notification: Notification) { tabs.isFullScreenTransitioning = false }
    func windowDidFailToExitFullScreen(_ window: NSWindow) { tabs.isFullScreenTransitioning = false }

    /// ドラッグで大きさを変え始めたら、タブを選ぶ前に覚えた枠を捨てる (変えた後の大きさを前の枠に戻さない)。
    func windowWillStartLiveResize(_ notification: Notification) { tabs.forgetPendingFrames() }

    /// 拡大 (緑のボタン・タイトルバーのダブルクリック) のアニメーションの間は、窓の枠を戻さない。
    func windowShouldZoom(_ window: NSWindow, toFrame newFrame: NSRect) -> Bool {
        tabs.pauseFrameKeeping(for: window.animationResizeTime(newFrame) + 0.1)
        return true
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

    /// タブの位置 (表示メニューの ⌘1〜⌘5 と同じ順。init はこの順にタブを足す)。
    private enum Tab: Int, CaseIterable {
        case user = 0, term, learned, judge, settings

        /// タブの識別子 (WindowState が最後のタブとして覚える名前)。並びが ToolbarTabs.identifiers と同じかは selfTestChecks で確かめる。
        var identifier: String {
            switch self {
            case .user: return "user"
            case .term: return "term"
            case .learned: return "learned"
            case .judge: return "judge"
            case .settings: return "settings"
            }
        }
    }

    /// `--self-test` の画面の部品 (AppKit を読める側だけで確かめられること。main.swift が SelfTest.run の appChecks に渡す)。
    nonisolated static func selfTestChecks(_ check: (Bool, String) -> Void) {
        check(Tab.allCases.map(\.identifier) == ToolbarTabs.identifiers && Tab.allCases.map(\.rawValue) == Array(ToolbarTabs.identifiers.indices),
              "タブ: Tab の並び (⌘1〜⌘5・タブの位置) と ToolbarTabs.identifiers が同じ")
        let missing = ToolbarTabs.identifiers.filter { identifier in
            ToolbarTabs.symbolName(for: identifier).flatMap { NSImage(systemSymbolName: $0, accessibilityDescription: nil) } == nil
        }
        check(missing.isEmpty, "ツールバー: 全タブの記号をこの macOS の SF Symbols で読める (読めないタブ \(missing))")
        // 取り込む前の確認の長い詳細は、先頭から見える (末尾ではない。要件 113 の実機の確認で見つけた)
        let visible = MainActor.assumeIsolated {
            (UserDictionaryViewController.previewDetailsView((1...60).map { "\($0) 行目" }.joined(separator: "\n")) as? NSScrollView)?.documentVisibleRect
        }
        check(visible?.minY == 0 && visible?.height == 240, "取り込む前の確認: 長い詳細は高さ 240 のスクロールで、先頭から見える (\(visible.map { "\($0)" } ?? "スクロールにならない"))")
    }

    /// 判定を調べるのタブには検索が無い。
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        switch menuItem.action {
        case #selector(focusSearch(_:)): return tabs.selectedTabViewItemIndex != Tab.judge.rawValue
        // ほかのシート (登録・編集など) を出している間は出さない (シートは 1 枚ずつ)
        case #selector(searchAllDictionaries(_:)): return window?.attachedSheet == nil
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

    /// 「すべての辞書から探す…」(⇧⌘F。要件 108): ユーザー辞書・専門用語集のすべての分野・除外した語・学習した語を同時に探すシートを出す。
    /// 読むだけ。結果の行を開くと、その語のあるタブを開いてその語を選ぶ (reveal)。
    @objc func searchAllDictionaries(_ sender: Any?) {
        guard let window, window.attachedSheet == nil else { return }
        let sheet = GlobalSearchSheet(dictionary: dictionary, initialQuery: lastGlobalQuery,
                                      reveal: { [weak self] row in self?.reveal(row) },
                                      didClose: { [weak self] query in self?.lastGlobalQuery = query })
        sheet.begin(on: window)
    }

    /// 探した結果の行の語を、そのタブで選んで見せる (タブを選んでから、そのタブの reveal を呼ぶ。タブを選ぶと willSelect が読み直す)。
    private func reveal(_ row: GlobalSearchRow) {
        switch row.origin {
        case .user:
            tabs.selectedTabViewItemIndex = Tab.user.rawValue
            userController.reveal(row.key)
        case let .term(domainID, _, _, _, _):
            tabs.selectedTabViewItemIndex = Tab.term.rawValue
            termController.reveal(row.key, domainID: domainID)
        case .excluded:
            tabs.selectedTabViewItemIndex = Tab.term.rawValue
            termController.reveal(row.key, domainID: nil)
        case .learned:
            tabs.selectedTabViewItemIndex = Tab.learned.rawValue
            learnedController.reveal(word: row.word)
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

    /// 外部連携・起動引数から指定タブへ切り替え、必要なら「判定を調べる」へ初期語を入れる。
    func openExternal(tab: String?, word: String?, before: String?, after: String?) {
        switch tab {
        case "user": tabs.selectedTabViewItemIndex = Tab.user.rawValue
        case "term": tabs.selectedTabViewItemIndex = Tab.term.rawValue
        case "learned": tabs.selectedTabViewItemIndex = Tab.learned.rawValue
        case "judge": tabs.selectedTabViewItemIndex = Tab.judge.rawValue
        case "settings": tabs.selectedTabViewItemIndex = Tab.settings.rawValue
        default: break
        }
        if tab == "judge" || (word != nil && !(word?.isEmpty ?? true)) {
            tabs.selectedTabViewItemIndex = Tab.judge.rawValue
            judgeController.inspectExternal(typed: word ?? "", before: before, after: after)
        }
    }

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
/// タブはツールバーに出す (要件 106)。ツールバー形式の NSTabViewController は、タブの中身の preferredContentSize や Auto Layout の大きさに
/// 合わせて窓の大きさを変えることがあるので、窓の大きさはタブで変えない (Q31 の「窓が広がったまま戻らない」を再発させない):
///   1. 中身の preferredContentSize の変化を窓へ伝えない (preferredContentSizeDidChange を super に渡さない。今はどの中身も決めていない)。
///   2. タブを選ぶ前の窓の枠を覚え、選んだ後に大きさが変わっていたら前の枠に戻す (WindowState.frameToKeep)。
///      切り替えの見た目 (transitionOptions) は今までどおり。窓の枠を動かすアニメーションは、この経路では使わない。
///   3. 窓の大きさがユーザーや AppKit の動きで変わる途中は、覚えも戻しもしない (変わる途中の枠を前の枠に戻さないため):
///      全画面のとき・全画面に出入りしている途中 (MainWindowController が isFullScreenTransitioning を立てる)・
///      ドラッグで大きさを変えている途中 (inLiveResize。始まったら覚えていた枠を捨てる)・拡大 (zoom) のアニメーションの間 (pauseFrameKeeping)。
private final class MainTabViewController: NSTabViewController {
    var willSelect: ((NSTabViewItem?) -> Void)?
    var didSelect: ((NSTabViewItem?) -> Void)?
    /// 覚えていた窓の枠を使ったときの、その枠 (初めて窓を出したときに 1 回だけ確かめる)。
    var frameToKeepOnFirstShow: NSRect?
    /// 全画面に出入りしている途中 (windowWillEnterFullScreen〜windowDidEnterFullScreen、windowWillExitFullScreen〜windowDidExitFullScreen)。
    /// 立てたときは、覚えていた枠を捨てる。
    var isFullScreenTransitioning = false {
        didSet { if isFullScreenTransitioning { forgetPendingFrames() } }
    }
    /// タブを選ぶ直前の窓の枠 (選んだ後に大きさが変わっていたら戻す)。
    private var frameBeforeSelect: NSRect?
    /// 次の回り (run loop) でもう一度確かめる枠。その前に窓の大きさの変化が始まったら捨てる。
    private var frameToRecheck: NSRect?
    /// この時刻までは覚えも戻しもしない (拡大のアニメーションの間)。
    private var frameKeepingPausedUntil = Date.distantPast

    override func tabView(_ tabView: NSTabView, willSelect tabViewItem: NSTabViewItem?) {
        // 窓が見えていて、大きさが変わる途中でないときだけ覚える (窓を出す前の最初のタブの選択では、窓の大きさは init と viewDidAppear で決める)
        frameBeforeSelect = view.window.flatMap { $0.isVisible && canKeepFrame(of: $0) ? $0.frame : nil }
        super.tabView(tabView, willSelect: tabViewItem)
        willSelect?(tabViewItem)
    }

    override func tabView(_ tabView: NSTabView, didSelect tabViewItem: NSTabViewItem?) {
        super.tabView(tabView, didSelect: tabViewItem)
        if let expected = frameBeforeSelect {
            frameBeforeSelect = nil
            keepWindowFrame(expected)
            // 中身の大きさの計算 (Auto Layout) が次の回り (run loop) で窓を変えることもあるので、もう一度だけ確かめる
            // (その間に全画面・ドラッグ・拡大が始まっていたら、frameToRecheck が捨てられているか、keepWindowFrame が何もしない)
            frameToRecheck = expected
            DispatchQueue.main.async { [weak self] in
                guard let self, let expected = self.frameToRecheck else { return }
                self.frameToRecheck = nil
                self.keepWindowFrame(expected)
            }
        }
        didSelect?(tabViewItem)
    }

    /// 中身の preferredContentSize の変化を窓の大きさへ伝えない (super を呼ばない)。
    override func preferredContentSizeDidChange(for viewController: NSViewController) {}

    override func viewDidAppear() {
        super.viewDidAppear()
        guard let expected = frameToKeepOnFirstShow else { return }
        frameToKeepOnFirstShow = nil
        keepWindowFrame(expected)
    }

    /// 覚えていた枠 (タブを選ぶ前の枠・次の回りで確かめる枠) を捨てる。ドラッグで大きさを変え始めたとき・全画面に出入りし始めたときに呼ぶ。
    func forgetPendingFrames() {
        frameBeforeSelect = nil
        frameToRecheck = nil
    }

    /// 拡大 (zoom) のアニメーションの間 (seconds 秒)、覚えも戻しもしない。覚えていた枠も捨てる。
    func pauseFrameKeeping(for seconds: TimeInterval) {
        frameKeepingPausedUntil = Date().addingTimeInterval(seconds)
        forgetPendingFrames()
    }

    /// 窓の枠を覚えたり戻したりしてよいか。全画面・全画面に出入りしている途中・ドラッグで大きさを変えている途中・拡大のアニメーションの間は false。
    private func canKeepFrame(of window: NSWindow) -> Bool {
        !window.styleMask.contains(.fullScreen) && !isFullScreenTransitioning && !window.inLiveResize && Date() >= frameKeepingPausedUntil
    }

    /// 窓の大きさが expected から変わっていたら expected に戻す (今の窓の最小より小さくはしない)。窓の大きさが変わる途中なら何もしない (canKeepFrame)。
    private func keepWindowFrame(_ expected: NSRect) {
        guard let window = view.window, canKeepFrame(of: window) else { return }
        let minimum = window.frameRect(forContentRect: NSRect(origin: .zero, size: window.contentMinSize)).size
        if let frame = WindowState.frameToKeep(expected: expected, actual: window.frame, minimum: minimum) {
            window.setFrame(frame, display: true)
        }
    }
}
