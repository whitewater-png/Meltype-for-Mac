// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// メインのウインドウ: 左の一覧 (辞書・設定の見出し・困ったとき。要件 190 第 4 段) と、選んだ画面。メニューの独自の項目 (登録・取り込み・書き出し・検索・すべての辞書から探す・画面の切り替え) を受ける
/// (ウインドウの delegate はアクションの responder chain に入る)。取り消す (⌘Z) は、ユーザー辞書・専門用語集で 1 つの NSUndoManager を共有する
/// (専門用語集の「直す」はユーザー辞書も変えるので、2 つの画面の変更は 1 本の履歴で戻す)。
/// 「学習した語」「設定」「判定を調べる」は辞書の取り消しを積まないので、その画面を選んでいる間は画面ごとに別の NSUndoManager を返す
/// (⌘Z で隠れた画面の変更を取り消さないように)。設定の変更の取り消しは、設定用の NSUndoManager に積む。
/// 窓の位置・大きさと、最後に開いた所は UserDefaults に覚える (WindowState。入力欄の中身は残さない)。
/// 検索の欄・「＋」・「…」は窓の上の帯に出す (MainToolbar)。窓の大きさは画面の切り替えで変えない (PaneContainer)。
/// ほかのプロセス (IME) の変更は、選んでいる画面だけを読み直す。選んでいない画面は、選ばれる直前に読み直す (要件 100 O17)。
final class MainWindowController: NSWindowController, NSWindowDelegate, NSMenuItemValidation {
    private let dictionary: NativeDictionary
    private let split = NSSplitViewController()
    private let sidebar: SidebarViewController
    private let container = PaneContainer()
    private let toolbar = MainToolbar()
    /// 最後に開いた所を覚える場所。nil なら何も覚えず、窓の位置も使わない (--self-test。利用者が覚えさせたものを書き換えない)。
    private let defaults: UserDefaults?
    private let userController: UserDictionaryViewController
    private let termController: TermDictionaryViewController
    private let learnedController: LearnedWordsViewController
    private let settingsController: SettingsViewController
    private let judgeController: JudgeViewController
    /// 今開いている所。
    private(set) var place = SidebarPlace.user
    /// 設定の見出し (本体の並び)。設定ファイルを読めないあいだは空。
    private var groups: [String]
    /// ユーザー辞書・専門用語集の取り消し (windowWillReturnUndoManager で返すほか、2 つの画面の registerUndo はウインドウを経由せず直接これに積む)。
    private let sharedUndoManager = UndoManager()
    /// 学習した語・設定・判定を調べるを選んでいる間に返す (辞書の操作は積まれない)。
    private let learnedUndoManager = UndoManager()
    private let settingsUndoManager = UndoManager()
    private let judgeUndoManager = UndoManager()
    /// 「すべての辞書から探す…」(要件 108) で最後に入れた検索の文字 (次に開いたときに入れておく。メモリーだけで、アプリを終えれば残らない)。
    private var lastGlobalQuery = ""
    /// 覚えていた窓の位置・大きさを使ったか (使っていなければ、初めて出すときに真ん中に置く。AppDelegate.showMainWindow)。
    private(set) var restoredFrame = false

    init(dictionary: NativeDictionary, defaults: UserDefaults? = .standard) {
        self.dictionary = dictionary
        self.defaults = defaults
        userController = UserDictionaryViewController(dictionary: dictionary)
        termController = TermDictionaryViewController(dictionary: dictionary)
        learnedController = LearnedWordsViewController(operations: dictionary)
        settingsController = SettingsViewController(dictionary: dictionary)
        judgeController = JudgeViewController(dictionary: dictionary)
        groups = dictionary.settings()?.groups.map(\.name) ?? []
        sidebar = SidebarViewController(groups: groups)
        let window = NSWindow(contentRect: NSRect(origin: .zero, size: Self.defaultSize),
                              styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        // 保存場所を小さく出す (MELTYPE_DATA_DIR で別の場所を使っているときに分かるように)
        if let directory = dictionary.dataDirectory {
            window.subtitle = (directory as NSString).abbreviatingWithTildeInPath
        }
        // 最小の大きさは、いちばん場所の要る画面 (専門用語集) に合わせる。中身は窓の上の帯の下まである (.fullSizeContentView) ので、帯の高さ (約 52pt) を含む。
        // 窓の最小より狭い中身の画面があると、その画面を選んだだけで窓が広がり、ほかの画面に戻っても広いままになる。
        // 前の版の最小 (枠で約 780×532) より小さくして、前の版が覚えた枠をそのまま使えるようにする
        window.contentMinSize = NSSize(width: 780, height: 530)
        // ウインドウの状態を ~/Library/Saved Application State に残さない
        window.isRestorable = false
        window.toolbarStyle = .unified
        super.init(window: window)

        // 左の一覧は畳めないようにする (畳むと、今いる所と行き先が見えなくなる)
        let sidebarItem = NSSplitViewItem(sidebarWithViewController: sidebar)
        sidebarItem.canCollapse = false
        sidebarItem.minimumThickness = 190
        // 窓がいちばん狭いとき、専門用語集の列が入りきる幅まで
        sidebarItem.maximumThickness = Self.sidebarMaximumWidth
        // 画面を替えても幅が動かないように、中身の「できればこの幅」より強く保つ (仕切りのドラッグの 490 よりは弱く)
        sidebarItem.holdingPriority = .init(UI.fillPriority.rawValue + 5)
        let contentItem = NSSplitViewItem(viewController: container)
        contentItem.minimumThickness = 500
        split.addSplitViewItem(sidebarItem)
        split.addSplitViewItem(contentItem)
        window.contentViewController = split
        // 選んでいない間は読み直していないので、出す直前に読み直す (古い一覧を一瞬でも見せない)
        container.willShow = { ($0 as? Pane)?.pollChanges() }
        window.setContentSize(Self.defaultSize)
        split.view.layoutSubtreeIfNeeded()
        split.splitView.setPosition(Self.sidebarWidth, ofDividerAt: 0)
        sidebar.onSelect = { [weak self] place in self?.go(to: place) }
        settingsController.groupDidChange = { [weak self] group in
            guard let self, self.place.pane == .settings else { return }
            self.moved(to: .setting(group))
        }
        settingsController.groupsDidChange = { [weak self] names, unmatched in
            guard let self else { return }
            self.groups = names
            self.sidebar.setGroups(names)
            self.updateUnmatched(unmatched)
        }
        go(to: WindowState.place(tab: defaults?.string(forKey: WindowState.selectedTabKey), setting: defaults?.string(forKey: WindowState.selectedSettingKey), groups: groups))
        toolbar.attach(to: window)
        // 窓の位置・大きさを覚える (UserDefaults の「NSWindow Frame …」。動かす・大きさを変えるたびに AppKit が保存する)。
        // 覚えた位置が、外した画面の上などで見えないときは使わず、初めて開いたときの大きさで真ん中に出す
        var restored = defaults != nil && window.setFrameUsingName(WindowState.frameAutosaveName)
        if restored, !WindowState.isReachable(frame: window.frame, screens: NSScreen.screens.map(\.visibleFrame)) {
            NSWindow.removeFrame(usingName: WindowState.frameAutosaveName)
            window.setContentSize(Self.defaultSize)
            restored = false
        }
        if defaults != nil { window.setFrameAutosaveName(WindowState.frameAutosaveName) }
        // 覚えていた枠を使ったら、初めて出したときにその枠のままか確かめる (窓を出すときに中身に合わせて伸び、
        // 伸びた枠を覚えて、開くたびに伸びていくのを防ぐ。PaneContainer.viewDidAppear)
        container.frameToKeepOnFirstShow = restored ? window.frame : nil
        window.delegate = self
        // 隠れている画面の view は window が nil になるので、シートのためにウインドウを渡しておく
        userController.hostWindow = window
        termController.hostWindow = window
        learnedController.hostWindow = window
        settingsController.hostWindow = window
        judgeController.hostWindow = window
        // 辞書の取り消しは共有の undoManager に直接積む (window.undoManager は選んでいる画面で変わるので経由しない)
        userController.dictionaryUndoManager = sharedUndoManager
        termController.dictionaryUndoManager = sharedUndoManager
        // 設定の変更の取り消しは、設定を選んでいる間の undoManager に直接積む
        settingsController.settingsUndoManager = settingsUndoManager
        // 片方の画面の変更 (専門用語の「直す」でユーザー辞書が変わるなど) を、もう片方にもすぐ反映する
        userController.didChange = { [weak self] in self?.termController.pollChanges() }
        termController.didChange = { [weak self] in self?.userController.pollChanges() }
        // ユーザー辞書の取り込み中は、専門用語集の画面からユーザー辞書へ書く操作 (直す・複製) も止める。
        // 本体が取り込みで書き終えるまで、メインスレッドが本体のロックを待って固まらないように (要件 110)
        termController.isUserImporting = { [weak self] in self?.userController.isImporting ?? false }
        userController.importingDidChange = { [weak self] in self?.toolbar.toolbar.validateVisibleItems() }
        restoredFrame = restored
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    private static let sidebarWidth: CGFloat = 208
    static let sidebarMaximumWidth: CGFloat = 240
    /// 初めて開いたときの大きさ。窓の上の帯を含む (高さは、前の版の、帯を除いて 620 とだいたい同じ枠になる)。幅は、左の一覧が増えた分だけ広げる。
    static let defaultSize = NSSize(width: 980, height: 700)

    // ---- 画面の切り替え ----

    private func controller(for pane: SidebarPane) -> Pane {
        switch pane {
        case .user: return userController
        case .term: return termController
        case .learned: return learnedController
        case .judge: return judgeController
        case .settings: return settingsController
        }
    }

    /// 左の一覧・メニュー (⌘1〜⌘5)・検索の結果から開く。設定は、その見出しの先頭までスクロールする。
    func go(to place: SidebarPlace) {
        let pane = controller(for: place.pane)
        if container.shown !== pane {
            container.show(pane)
            toolbar.show(pane, identifier: place.pane.rawValue)
            updateUnmatched(settingsController.unmatchedGroups)
        }
        // 設定ファイルが読めるようになって見出しがそろったら (出す直前の読み直し)、読めないあいだの行はもう無いので、いちばん上にする
        var place = place
        if case let .setting(group) = place, !groups.isEmpty, !groups.contains(group) { place = Sidebar.firstSetting(groups: groups) }
        moved(to: place)
        if case let .setting(group) = place { settingsController.show(group: group) }
    }

    /// メニュー (⌘1〜⌘5) から開く。画面が替わったら、キーボードの操作先も移す (すぐに上下キーや文字の入力ができるように)。
    private func open(_ place: SidebarPlace) {
        let old = container.shown
        go(to: place)
        guard container.shown !== old else { return }
        if let view = controller(for: self.place.pane).paneFocus { window?.makeFirstResponder(view) } else { sidebar.focus() }
    }

    /// 今いる所が変わった: 左の一覧・窓のタイトルを合わせ、覚える (アプリが落ちても、最後に開いた所は残る)。
    private func moved(to place: SidebarPlace) {
        self.place = place
        sidebar.select(place)
        window?.title = place.title
        defaults?.set(place.pane.rawValue, forKey: WindowState.selectedTabKey)
        if case let .setting(group) = place { defaults?.set(group, forKey: WindowState.selectedSettingKey) }
    }

    /// 設定の検索で一致が無い見出しは、設定を見ている間だけうすくする (ほかの画面からは、どの見出しも開ける)。
    private func updateUnmatched(_ names: Set<String>) {
        sidebar.setUnmatched(container.shown === settingsController ? names : [])
    }

    /// NSWindow の undo:/redo: (⌘Z / ⇧⌘Z) と、テキスト欄の文字の取り消しが使う undoManager はここで決まる。
    /// ユーザー辞書・専門用語集を選んでいる間だけ共有の undoManager を返す。ほかの画面では、その画面専用の undoManager を返すので、
    /// ⌘Z で隠れた画面の辞書の変更が取り消されることはない (辞書の変更を積む側は window.undoManager を経由せず sharedUndoManager に直接積む)。
    /// 設定の undoManager には、設定の変更の取り消しが積まれる (SettingsViewController が settingsUndoManager に直接積む)。
    func windowWillReturnUndoManager(_ window: NSWindow) -> UndoManager? {
        switch place.pane {
        case .learned: return learnedUndoManager
        case .settings: return settingsUndoManager
        case .judge: return judgeUndoManager
        case .user, .term: return sharedUndoManager
        }
    }

    // ---- 窓の大きさが変わる途中 (要件 106。画面の切り替えで窓の枠を戻す処理を、その間は止める。PaneContainer) ----

    func windowWillEnterFullScreen(_ notification: Notification) { container.isFullScreenTransitioning = true }
    func windowDidEnterFullScreen(_ notification: Notification) { container.isFullScreenTransitioning = false }
    func windowDidFailToEnterFullScreen(_ window: NSWindow) { container.isFullScreenTransitioning = false }
    func windowWillExitFullScreen(_ notification: Notification) { container.isFullScreenTransitioning = true }
    func windowDidExitFullScreen(_ notification: Notification) { container.isFullScreenTransitioning = false }
    func windowDidFailToExitFullScreen(_ window: NSWindow) { container.isFullScreenTransitioning = false }

    /// ドラッグで大きさを変え始めたら、画面を選ぶ前に覚えた枠を捨てる (変えた後の大きさを前の枠に戻さない)。
    func windowWillStartLiveResize(_ notification: Notification) { container.forgetPendingFrames() }

    /// 拡大 (緑のボタン・タイトルバーのダブルクリック) のアニメーションの間は、窓の枠を戻さない。
    func windowShouldZoom(_ window: NSWindow, toFrame newFrame: NSRect) -> Bool {
        container.pauseFrameKeeping(for: window.animationResizeTime(newFrame) + 0.1)
        return true
    }

    /// ほかのプロセス (IME) の変更を拾う (1.5 秒ごと・アプリが前に出たとき)。窓が見えている間、選んでいる画面だけを読み直す。
    func pollChanges() {
        let panes = SidebarPane.allCases
        let selected = panes.firstIndex(of: place.pane) ?? -1
        for index in TabPolling.tabsToPoll(selected: selected, count: panes.count, windowVisible: window?.isVisible == true) {
            controller(for: panes[index]).pollChanges()
        }
    }

    /// アプリを終えてよいか。ユーザー辞書の取り込みの途中なら false を返し、取り込みが終わってから quit を呼ぶ (要件 110)。
    func quitWhenIdle(_ quit: @escaping () -> Void) -> Bool {
        userController.quitWhenIdle(quit)
    }

    // ---- メニュー ----

    /// 判定を調べるには検索が無い。
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        switch menuItem.action {
        case #selector(focusSearch(_:)): return controller(for: place.pane).paneSearchField != nil
        // ほかのシート (登録・編集など) を出している間は出さない (シートは 1 枚ずつ)
        case #selector(searchAllDictionaries(_:)): return window?.attachedSheet == nil
        // ユーザー辞書の取り込みの途中は、取り込み・登録・専門用語集へ移すを始めない (要件 110)
        case #selector(moveToTermDomain(_:)): return place == .user && userController.hasSelection && !userController.isImporting
        case #selector(exportTermDomain(_:)): return place == .term && termController.hasUserDomainSelected
        case #selector(importDictionary(_:)), #selector(addWord(_:)): return !userController.isImporting
        default: return true
        }
    }

    @objc func addWord(_ sender: Any?) {
        go(to: .user)
        userController.addWord(sender)
    }

    @objc func importDictionary(_ sender: Any?) {
        go(to: .user)
        userController.importDictionary(sender)
    }

    @objc func exportDictionary(_ sender: Any?) {
        go(to: .user)
        userController.exportDictionary(sender)
    }

    @objc func focusSearch(_ sender: Any?) { toolbar.beginSearch() }

    /// `--self-test` の画面の部品 (AppKit を読める側だけで確かめられること。main.swift が SelfTest.run の appChecks に渡す)。
    nonisolated static func selfTestChecks(_ check: (Bool, String) -> Void) {
        MainActor.assumeIsolated { IceSelfTest.checkParts(check) }
        // 取り込む前の確認の長い詳細は、先頭から見える (末尾ではない。要件 113 の実機の確認で見つけた)
        let visible = MainActor.assumeIsolated {
            (UserDictionaryViewController.previewDetailsView((1...60).map { "\($0) 行目" }.joined(separator: "\n")) as? NSScrollView)?.documentVisibleRect
        }
        check(visible?.minY == 0 && visible?.height == 240, "取り込む前の確認: 長い詳細は高さ 240 のスクロールで、先頭から見える (\(visible.map { "\($0)" } ?? "スクロールにならない"))")
    }

    /// `--self-test` の窓 (本体を一時フォルダーで読めるときだけ。画面には出さず、利用者の覚えも書き換えない)。
    nonisolated static func selfTestWindowChecks(_ dictionary: NativeDictionary, _ check: (Bool, String) -> Void) {
        MainActor.assumeIsolated { IceSelfTest.checkWindow(MainWindowController(dictionary: dictionary, defaults: nil), dictionary: dictionary, check) }
    }

    /// 「すべての辞書から探す…」(⇧⌘F。要件 108): ユーザー辞書・専門用語集のすべての分野・除外した語・学習した語を同時に探すシートを出す。
    /// 読むだけ。結果の行を開くと、その語のある画面を開いてその語を選ぶ (reveal)。
    @objc func searchAllDictionaries(_ sender: Any?) {
        guard let window, window.attachedSheet == nil else { return }
        let sheet = GlobalSearchSheet(dictionary: dictionary, initialQuery: lastGlobalQuery,
                                      reveal: { [weak self] row in self?.reveal(row) },
                                      didClose: { [weak self] query in self?.lastGlobalQuery = query })
        sheet.begin(on: window)
    }

    /// 探した結果の行の語を、その画面で選んで見せる (画面を開いてから、その画面の reveal を呼ぶ。開くときに読み直す)。
    private func reveal(_ row: GlobalSearchRow) {
        switch row.origin {
        case .user:
            go(to: .user)
            userController.reveal(row.key)
        case let .term(domainID, _, _, _, _):
            go(to: .term)
            termController.reveal(row.key, domainID: domainID)
        case .excluded:
            go(to: .term)
            termController.reveal(row.key, domainID: nil)
        case .learned:
            go(to: .learned)
            learnedController.reveal(word: row.word)
        }
    }

    /// ユーザー辞書で選んだ語を、自作の専門用語集へ移す。
    @objc func moveToTermDomain(_ sender: Any?) {
        go(to: .user)
        userController.moveToTermDomain(sender)
    }

    @objc func newTermDomain(_ sender: Any?) {
        go(to: .term)
        termController.newDomain(sender)
    }

    @objc func importTermDomain(_ sender: Any?) {
        go(to: .term)
        termController.importDomain(sender)
    }

    @objc func exportTermDomain(_ sender: Any?) {
        go(to: .term)
        termController.exportDomain(sender)
    }

    @objc func showUserDictionary(_ sender: Any?) { open(.user) }

    @objc func showTermDictionary(_ sender: Any?) { open(.term) }

    @objc func showLearnedWords(_ sender: Any?) { open(.learned) }

    /// ⌘5: 設定のいちばん上の見出し。検索しているときは、一致のある見出しのうちいちばん上 (一致の無い見出しを開くと、検索が外れる)。
    @objc func showSettings(_ sender: Any?) {
        let matched = groups.filter { !settingsController.unmatchedGroups.contains($0) }
        open(Sidebar.firstSetting(groups: matched.isEmpty ? groups : matched))
    }

    @objc func showJudge(_ sender: Any?) { open(.judge) }

    @objc func openDataFolder(_ sender: Any?) {
        guard let directory = dictionary.dataDirectory else { return }
        NSWorkspace.shared.open(URL(fileURLWithPath: directory, isDirectory: true))
    }
}

/// 選んだ画面を 1 つだけ出す入れ物 (右側)。
/// 窓の大きさは画面の切り替えで変えない (Q31 の「窓が広がったまま戻らない」を再発させない):
///   1. 中身の preferredContentSize の変化を窓へ伝えない (preferredContentSizeDidChange を super に渡さない。今はどの中身も決めていない)。
///   2. 画面を選ぶ前の窓の枠を覚え、選んだ後に大きさが変わっていたら前の枠に戻す (WindowState.frameToKeep)。
///   3. 窓の大きさがユーザーや AppKit の動きで変わる途中は、覚えも戻しもしない (変わる途中の枠を前の枠に戻さないため):
///      全画面のとき・全画面に出入りしている途中 (MainWindowController が isFullScreenTransitioning を立てる)・
///      ドラッグで大きさを変えている途中 (inLiveResize。始まったら覚えていた枠を捨てる)・拡大 (zoom) のアニメーションの間 (pauseFrameKeeping)。
private final class PaneContainer: NSViewController {
    /// 画面を出す直前に呼ぶ (選んでいない間は読み直していないので、ここで読み直す)。
    var willShow: ((NSViewController) -> Void)?
    /// 今出している画面。
    private(set) var shown: NSViewController?
    /// 覚えていた窓の枠を使ったときの、その枠 (初めて窓を出したときに 1 回だけ確かめる)。
    var frameToKeepOnFirstShow: NSRect?
    /// 全画面に出入りしている途中 (windowWillEnterFullScreen〜windowDidEnterFullScreen、windowWillExitFullScreen〜windowDidExitFullScreen)。
    /// 立てたときは、覚えていた枠を捨てる。
    var isFullScreenTransitioning = false {
        didSet { if isFullScreenTransitioning { forgetPendingFrames() } }
    }
    /// 次の回り (run loop) でもう一度確かめる枠。その前に窓の大きさの変化が始まったら捨てる。
    private var frameToRecheck: NSRect?
    /// この時刻までは覚えも戻しもしない (拡大のアニメーションの間)。
    private var frameKeepingPausedUntil = Date.distantPast

    override func loadView() { view = NSView(frame: NSRect(x: 0, y: 0, width: 690, height: 620)) }

    /// controller の画面に入れ替える。中身は窓の上の帯の下に置く (窓は .fullSizeContentView なので、そのままだと帯の裏に入る)。
    func show(_ controller: NSViewController) {
        guard controller !== shown else { return }
        // 窓が見えていて、大きさが変わる途中でないときだけ覚える (窓を出す前の最初の画面では、窓の大きさは init と viewDidAppear で決める)
        let expected = view.window.flatMap { $0.isVisible && canKeepFrame(of: $0) ? $0.frame : nil }
        willShow?(controller)
        if let old = shown {
            // 前の画面で入力中なら、先に確定する (数の設定など。view を外してからだと、変更が保存されない)
            if let window = view.window, let responder = (window.firstResponder as? NSText)?.delegate as? NSView ?? window.firstResponder as? NSView,
               responder.isDescendant(of: old.view) {
                window.makeFirstResponder(nil)
            }
            old.view.removeFromSuperview()
            old.removeFromParent()
        }
        shown = controller
        addChild(controller)
        let pane = controller.view
        pane.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(pane)
        NSLayoutConstraint.activate([
            pane.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
            pane.bottomAnchor.constraint(equalTo: view.bottomAnchor),
            pane.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            pane.trailingAnchor.constraint(equalTo: view.trailingAnchor),
        ])
        guard let expected else { return }
        view.window?.layoutIfNeeded()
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

    /// 中身の preferredContentSize の変化を窓の大きさへ伝えない (super を呼ばない)。
    override func preferredContentSizeDidChange(for viewController: NSViewController) {}

    override func viewDidAppear() {
        super.viewDidAppear()
        guard let expected = frameToKeepOnFirstShow else { return }
        frameToKeepOnFirstShow = nil
        keepWindowFrame(expected)
    }

    /// 覚えていた枠を捨てる (窓の大きさの変化が始まったとき。変わった後の大きさを前の枠に戻さない)。
    func forgetPendingFrames() { frameToRecheck = nil }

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
