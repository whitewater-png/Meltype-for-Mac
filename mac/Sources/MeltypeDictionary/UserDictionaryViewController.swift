// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit
import UniformTypeIdentifiers

/// 「ユーザー辞書」のタブ: 一覧 (読み・単語・登録順。検索・並べ替え・複数選択)、登録・編集・削除 (確認あり・⌘Z で元に戻す)、取り込み・書き出し。
/// 一覧での ⌘V は「読み<Tab>単語」の行をまとめて登録し、一覧へ落とした .txt は「取り込む…」と同じ道で取り込む (どちらも 1 回の ⌘Z で戻せる。要件 100 D5)。
/// 登録・取り込み・貼り付け・ドロップで増えた行は、背景を 0.6 秒ほど光らせて薄くしていく (視差効果を減らすなら出さない。要件 107)。
/// 変更はすぐ userdict.txt に保存され (本体がロックの中で読み直してから書く)、動いている IME にもすぐ反映される。
/// 取り込み (最大 20 MB) と、その後の大きな一覧の読み直しは裏のスレッドで行い、その間は「取り込んでいます…」と回して、取り込み・登録などの変更を止める (要件 110)。
final class UserDictionaryViewController: NSViewController, NSTableViewDataSource, NSTableViewDelegate, NSSearchFieldDelegate, NSMenuItemValidation {
    private let dictionary: NativeDictionary
    private let list = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
    private let searchField = NSSearchField()
    private let searchDebouncer = SearchDebouncer()
    private let tableView = KeyTableView()
    private let countLabel = UI.statusLabel()
    private let statusLabel = UI.statusLabel()
    private let emptyLabel = UI.emptyLabel()
    /// 1 語も無いときに一覧の真ん中に出す案内 (最初の操作のボタンつき。検索で 0 件のときは emptyLabel)。loadView で作る。
    private var emptyState: NSStackView!
    private var editButton: NSButton!
    private var deleteButton: NSButton!
    private var moveButton: NSButton!
    private var lastVersion: Int32 = .min
    private let problemLabel = UI.wrapping("", secondary: false)
    /// 取り込みの間だけ回す (要件 110)。
    private let importSpinner = NSProgressIndicator()
    private let importLabel = UI.statusLabel()
    private var importButton: NSButton!
    private var addButton: NSButton!
    /// 空の一覧の案内のボタン (登録・取り込み)。取り込みの間は押せなくする。
    private var emptyButtons: [NSButton] = []
    /// 取り込みは 1 度に 1 つ。取り込みの途中の終了は、終わるまで待つ (要件 110)。
    private var importGate = ImportGate()
    /// 取り込みの途中に終了を頼まれたとき、取り込みが終わってから呼ぶ (アプリの終了を進める)。
    private var quitAfterImport: (() -> Void)?
    /// ほかのタブにも変更を知らせる (専門用語集の「直す」でユーザー辞書が変わるなど)。
    var didChange: (() -> Void)?
    /// 取り込みを始めた・終えたことを知らせる (専門用語集のタブの「直す」「複製」のボタンを合わせる。要件 110)。
    var importingDidChange: (() -> Void)?
    /// このタブを入れているウインドウ (タブを切り替えると view.window が nil になるので、シート・取り消しはこちらを使う)。
    weak var hostWindow: NSWindow?
    private var window: NSWindow? { view.window ?? hostWindow }
    /// 辞書の変更を積む undoManager (MainWindowController が専門用語集のタブと共有のものを渡す)。
    /// window.undoManager は選んでいるタブで変わるので経由しない (隠れている間や別のタブを選んでいる間に積んでも同じ履歴に入る)。
    var dictionaryUndoManager: UndoManager?
    /// 増えた行を光らせる (要件 107)。語で覚えて、今の一覧 (検索・並べ替えの後) で画面に出ている行だけを光らせる。
    private lazy var flasher = RowFlasher<WordKey>(tableView: tableView, window: { [weak self] in self?.window },
                                                   rowCount: { [weak self] in self?.list.visible.count ?? 0 },
                                                   key: { [weak self] row in
                                                       guard let self, row >= 0, row < self.list.visible.count else { return nil }
                                                       return self.list.visible[row].key
                                                   })

    init(dictionary: NativeDictionary) {
        self.dictionary = dictionary
        super.init(nibName: nil, bundle: nil)
        title = "ユーザー辞書"
    }

    required init?(coder: NSCoder) { fatalError("init(coder:) is not supported") }

    // ---- 画面 ----

    override func loadView() {
        searchField.placeholderString = "読み・単語で検索"
        searchField.setAccessibilityLabel("ユーザー辞書を検索 (読み・単語)")
        searchField.target = self
        searchField.action = #selector(searchChanged(_:))
        searchField.delegate = self
        UI.configure(search: searchField)
        searchField.translatesAutoresizingMaskIntoConstraints = false
        searchField.widthAnchor.constraint(greaterThanOrEqualToConstant: 240).isActive = true
        countLabel.alignment = .right

        tableView.allowsMultipleSelection = true
        tableView.usesAlternatingRowBackgroundColors = true
        tableView.style = .fullWidth
        tableView.addTableColumn(UI.column("reading", title: "読み", width: 220, sortKey: "reading"))
        tableView.addTableColumn(UI.column("word", title: "単語", width: 320, sortKey: "word"))
        tableView.addTableColumn(UI.column("order", title: "登録順", width: 70, sortKey: "order", ascending: false))
        tableView.dataSource = self
        tableView.delegate = self
        tableView.target = self
        tableView.doubleAction = #selector(editSelected(_:))
        tableView.setAccessibilityLabel("ユーザー辞書の単語の一覧")
        tableView.onDelete = { [weak self] in self?.deleteSelected(nil) }
        tableView.onActivate = { [weak self] in self?.editSelected(nil) }
        tableView.contextMenu = { [weak self] in self?.rowMenu() }
        let scroll = NSScrollView()
        scroll.documentView = tableView
        scroll.hasVerticalScroller = true
        scroll.borderType = .bezelBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false

        emptyLabel.alignment = .center
        emptyLabel.translatesAutoresizingMaskIntoConstraints = false
        // 下のボタン・ファイルメニューと同じ処理を呼ぶ
        let emptyAdd = UI.button("単語を登録…", target: self, action: #selector(addWord(_:)))
        emptyAdd.setAccessibilityHelp("新しい単語をユーザー辞書に登録します (⌘N)")
        let emptyImport = UI.button("ほかの IME の辞書を取り込む…", target: self, action: #selector(importDictionary(_:)))
        emptyImport.setAccessibilityHelp("Microsoft IME・Google 日本語入力の書き出したファイルや、Meltype の userdict.txt を取り込みます")
        emptyButtons = [emptyAdd, emptyImport]
        emptyState = UI.emptyState(symbol: "character.book.closed", title: "まだ単語がありません",
                                   detail: "ほかの IME の辞書は、Microsoft IME なら「ユーザー辞書ツール」の「ツール」→「一覧の出力」、Google 日本語入力なら「辞書ツール」の「管理」→「選択した辞書をエクスポート」で書き出したファイルを取り込めます (UTF-8 か UTF-16。ここへドロップしても取り込めます)。表計算ソフトの「読み・単語」の 2 列は、コピーして ⌘V で貼り付けられます。",
                                   buttons: [emptyAdd, emptyImport])
        emptyState.isHidden = true

        let add = UI.button("登録…", target: self, action: #selector(addWord(_:)))
        add.setAccessibilityHelp("新しい単語をユーザー辞書に登録します (⌘N)")
        addButton = add
        editButton = UI.button("編集…", target: self, action: #selector(editSelected(_:)))
        editButton.setAccessibilityHelp("選んだ単語を直します (Return)")
        deleteButton = UI.button("削除…", target: self, action: #selector(deleteSelected(_:)))
        deleteButton.setAccessibilityHelp("選んだ単語を削除します (Delete。⌘Z で元に戻せます)")
        moveButton = UI.button("専門用語集へ移す…", target: self, action: #selector(moveToTermDomain(_:)))
        moveButton.setAccessibilityHelp("選んだ語を、自作の専門用語集へ移します (ユーザー辞書からは消えます。⌘Z で元に戻せます)")
        importButton = UI.button("取り込む…", target: self, action: #selector(importDictionary(_:)))
        importButton.setAccessibilityHelp("Microsoft IME・Google 日本語入力・macOS のテキスト置換の書き出したファイルや、Meltype の userdict.txt を取り込みます")
        let exportButton = UI.button("書き出す…", target: self, action: #selector(exportDictionary(_:)))
        exportButton.setAccessibilityHelp("ユーザー辞書を書き出します (Microsoft IME・Google 日本語入力・macOS のテキスト置換の形式から選べます)")

        // 取り込みの間だけ出す (専門用語集のタブの読み込みと同じ小さい回る印)
        importSpinner.style = .spinning
        importSpinner.controlSize = .small
        importSpinner.isDisplayedWhenStopped = false
        importSpinner.setAccessibilityLabel("取り込んでいます")
        importLabel.stringValue = "取り込んでいます…"
        importLabel.isHidden = true
        let top = NSStackView(views: [searchField, UI.spacer(), countLabel])
        let bottom = NSStackView(views: [add, editButton, deleteButton, moveButton, UI.spacer(), importSpinner, importLabel, importButton, exportButton])
        statusLabel.setAccessibilityLabel("状態")
        // userdict.txt を読めない (文字コード・権限)・大きすぎて読み込んでいないときの警告 (ふだんは隠す)
        problemLabel.textColor = .systemOrange
        problemLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        problemLabel.setAccessibilityLabel("ユーザー辞書の警告")
        problemLabel.isHidden = true
        let stack = NSStackView(views: [problemLabel, top, scroll, bottom, statusLabel])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 8
        stack.edgeInsets = NSEdgeInsets(top: 12, left: 16, bottom: 12, right: 16)
        stack.translatesAutoresizingMaskIntoConstraints = false
        // タブの地でファイルのドロップを受ける (一覧の上・空のときの案内の上に落としても届く)
        let root = FileDropView(frame: NSRect(x: 0, y: 0, width: 820, height: 540))
        root.highlightTarget = scroll
        root.acceptedFile = { [weak self] urls in
            // シート (登録・取り込みの知らせなど) を出している間は受けない (知らせのシートが重ならないように)
            // 取り込みの途中も受けない (二重に取り込まない。要件 110)
            guard let self, self.window?.attachedSheet == nil, !self.importGate.isRunning else { return nil }
            return PastedWords.importableFile(urls)
        }
        root.onDrop = { [weak self] url in
            guard let self, let window = self.window, window.attachedSheet == nil else { return }
            self.importFile(at: url, in: window)
        }
        root.enableFileDrop()
        root.addSubview(stack)
        // 一覧が空のときの案内は、一覧 (NSScrollView) の外の親に置いて上に重ねる。
        // NSScrollView の直下に足すと、制約の結果が位置と大きさに当てはまらず、作ったときの 4×16 のまま描かれなかった (Q32)
        root.addSubview(emptyLabel)
        root.addSubview(emptyState)
        for view in [problemLabel, top, scroll, bottom, statusLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            view.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -32).isActive = true
        }
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: root.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: root.trailingAnchor),
            stack.topAnchor.constraint(equalTo: root.topAnchor),
            stack.bottomAnchor.constraint(equalTo: root.bottomAnchor),
            scroll.heightAnchor.constraint(greaterThanOrEqualToConstant: 200),
            emptyLabel.centerXAnchor.constraint(equalTo: scroll.centerXAnchor),
            emptyLabel.centerYAnchor.constraint(equalTo: scroll.centerYAnchor),
            emptyLabel.widthAnchor.constraint(lessThanOrEqualTo: scroll.widthAnchor, constant: -40),
        ] + UI.center(emptyState, over: scroll))
        scroll.setContentHuggingPriority(.init(1), for: .vertical)
        view = root
        tableView.sortDescriptors = [NSSortDescriptor(key: "order", ascending: false)]
    }

    override func viewDidLoad() {
        super.viewDidLoad()
        reload()
    }

    /// ⌘F: 検索の欄へ。
    func focusSearch() {
        window?.makeFirstResponder(searchField)
    }

    /// 「すべての辞書から探す…」(要件 108) の結果から開いたとき: その語を選んで見せる。検索で隠れていたら検索の文字を消す。
    /// 探した後に消えていたら (ほかの画面・IME で消した)、読み直してから確かめ、無ければそう出す。
    func reveal(_ key: WordKey) {
        _ = view   // まだ作っていなければ作る (viewDidLoad で読む)
        if !list.all.contains(where: { $0.key == key }) { reload() }
        guard list.all.contains(where: { $0.key == key }) else {
            showStatus("「\(key.word)」(\(key.reading)) は、もうユーザー辞書にありません。")
            return
        }
        if !list.visible.contains(where: { $0.key == key }) {
            searchDebouncer.cancel()
            searchField.stringValue = ""
            list.query = ""
            applyList(keepSelection: false)
        }
        UI.select([key], in: tableView, rows: list.visible.map(\.key), scroll: true)
        window?.makeFirstResponder(tableView)
    }

    // ---- 読み込み ----

    /// IME などほかのプロセスが変えていたら読み直す (1.5 秒ごと・アプリが前に出たとき)。
    func pollChanges() {
        // 最後に開いたタブから始めると (要件 094 D8)、このタブの view がまだ作られていないことがある。開いたときに viewDidLoad の reload で拾う
        guard isViewLoaded else { return }
        // 取り込みの途中は読み直さない (本体が取り込みで書いている間、メインスレッドが本体のロックを待って固まらないように。終われば読み直す。要件 110)
        guard !importGate.isRunning else { return }
        if dictionary.userVersion() != lastVersion { reload() }
    }

    /// 一覧を読み直す。選んでいた語は選んだまま。
    func reload() {
        apply(UserListSnapshot.read(from: dictionary))
    }

    /// 読み直した一覧を画面に出す (reload と、裏のスレッドで読み直した取り込みの後で共通。要件 110)。
    private func apply(_ snapshot: UserListSnapshot) {
        guard let prepared = snapshot.prepared else {
            showStatus("ユーザー辞書を読めませんでした。データフォルダの userdict.txt を確認してください。")
            return
        }
        lastVersion = snapshot.version
        updateProblem(snapshot.problem)
        let selected = selectedKeys()
        list.replace(prepared)
        tableView.reloadData()
        UI.select(Set(selected), in: tableView, rows: list.visible.map(\.key))
        updateState()
    }

    /// 読めない・大きすぎるファイルなら警告を出す (一覧が 0 語に見えても、ファイルの中身が消えたわけではないことを伝える)。
    private func updateProblem(_ problem: String?) {
        let message = problem.map { "注意: \($0)" } ?? ""
        if message != problemLabel.stringValue, !message.isEmpty { UI.announce(problem ?? "", in: window) }
        problemLabel.stringValue = message
        problemLabel.isHidden = problem == nil
    }

    private func applyList(keepSelection: Bool = true) {
        let selected = keepSelection ? selectedKeys() : []
        list.apply()
        tableView.reloadData()
        UI.select(Set(selected), in: tableView, rows: list.visible.map(\.key))
        updateState()
    }

    private func updateState() {
        let total = list.all.count
        let shown = list.visible.count
        countLabel.stringValue = shown == total ? "全 \(total) 語" : "\(shown) / 全 \(total) 語"
        // 1 語も無いときは、最初の操作 (登録・取り込み) のボタンつきの案内を出す。
        // userdict.txt を読めない・大きすぎるとき (上に注意を出している) は、ファイルの語が消えたわけではないので、案内でなく今までの文にする
        let readable = problemLabel.isHidden
        emptyState.isHidden = !(total == 0 && readable)
        if total == 0 {
            emptyLabel.stringValue = "まだ単語がありません。「登録…」(⌘N) で登録できます。"
        } else if shown == 0 {
            emptyLabel.stringValue = "見つかりません"
        }
        emptyLabel.isHidden = shown > 0 || !emptyState.isHidden
        let count = tableView.selectedRowIndexes.count
        // 取り込みの間は、語を変える操作を止める (本体が取り込みで書き終えるまで、メインスレッドが本体のロックを待たないように。要件 110)
        let idle = !importGate.isRunning
        editButton.isEnabled = idle && count == 1
        deleteButton.isEnabled = idle && count > 0
        moveButton.isEnabled = idle && count > 0
        addButton.isEnabled = idle
        importButton.isEnabled = idle
        for button in emptyButtons { button.isEnabled = idle }
    }

    /// 取り込み中か (メニューの「単語を登録…」「ほかの辞書を取り込む…」を止める。要件 110)。
    var isImporting: Bool { importGate.isRunning }

    /// 語を選んでいるか (メニューの「専門用語集へ移す…」を使えるか)。
    var hasSelection: Bool { !tableView.selectedRowIndexes.isEmpty }

    private func selectedKeys() -> [WordKey] {
        tableView.selectedRowIndexes.compactMap { $0 < list.visible.count ? list.visible[$0].key : nil }
    }

    private func showStatus(_ message: String) {
        statusLabel.stringValue = message
        UI.announce(message, in: window)
    }

    // ---- 一覧 (NSTableView) ----

    func numberOfRows(in tableView: NSTableView) -> Int { list.visible.count }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        guard let column = tableColumn, row < list.visible.count else { return nil }
        let entry = list.visible[row]
        let cell = UI.cell(in: tableView, identifier: column.identifier)
        guard let text = cell.textField else { return cell }
        switch column.identifier.rawValue {
        case "reading":
            text.stringValue = entry.reading
            text.alignment = .left
            text.textColor = .labelColor
        case "word":
            text.stringValue = entry.word
            text.alignment = .left
            text.textColor = .labelColor
        default:
            text.stringValue = "\(entry.order + 1)"
            text.alignment = .right
            text.textColor = .secondaryLabelColor
            text.setAccessibilityLabel("登録順 \(entry.order + 1)")
        }
        return cell
    }

    /// 行の view は、増えた行を光らせられるもの (要件 107)。使い回すので、濃さは didAdd で語から決め直す。
    func tableView(_ tableView: NSTableView, rowViewForRow row: Int) -> NSTableRowView? {
        FlashRowView.make(in: tableView)
    }

    func tableView(_ tableView: NSTableView, didAdd rowView: NSTableRowView, forRow row: Int) {
        flasher.prepare(rowView, row: row)
    }

    func tableView(_ tableView: NSTableView, sortDescriptorsDidChange oldDescriptors: [NSSortDescriptor]) {
        guard let descriptor = tableView.sortDescriptors.first, let key = descriptor.key, let column = SortColumn(rawValue: key) else { return }
        list.sort = SortSpec(column: column, ascending: descriptor.ascending)
        applyList()
    }

    func tableViewSelectionDidChange(_ notification: Notification) { updateState() }

    /// 検索欄の✕ボタン・Return。入力途中の絞り込みは controlTextDidChange で済んでいるので、ここは確定として即反映する。
    @objc private func searchChanged(_ sender: Any?) {
        searchDebouncer.cancel()
        list.query = searchField.stringValue
        applyList()
        tableView.scrollRowToVisible(0)
    }

    /// 1 文字打つたびに絞り込む (Enter を待たない)。
    func controlTextDidChange(_ notification: Notification) {
        guard (notification.object as? NSSearchField) === searchField else { return }
        searchDebouncer.schedule(rowCount: list.all.count) { [weak self] in
            guard let self else { return }
            self.list.query = self.searchField.stringValue
            self.applyList()
            self.tableView.scrollRowToVisible(0)
        }
    }

    /// 検索の欄で ↓ を押したら一覧へ。
    func control(_ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
        // Esc: 検索の文字を消して全部の語に戻す (空のときは何もせず、ほかの処理に任せる)
        if control === searchField, commandSelector == #selector(NSResponder.cancelOperation(_:)), !searchField.stringValue.isEmpty {
            searchField.stringValue = ""
            searchChanged(nil)
            return true
        }
        guard control === searchField, commandSelector == #selector(NSResponder.moveDown(_:)), !list.visible.isEmpty else { return false }
        window?.makeFirstResponder(tableView)
        if tableView.selectedRowIndexes.isEmpty { tableView.selectRowIndexes(IndexSet(integer: 0), byExtendingSelection: false) }
        return true
    }

    private func rowMenu() -> NSMenu? {
        let menu = NSMenu()
        menu.addItem(withTitle: "編集…", action: #selector(editSelected(_:)), keyEquivalent: "").target = self
        menu.addItem(withTitle: "削除…", action: #selector(deleteSelected(_:)), keyEquivalent: "").target = self
        menu.addItem(withTitle: "専門用語集へ移す…", action: #selector(moveToTermDomain(_:)), keyEquivalent: "").target = self
        menu.addItem(withTitle: "コピー", action: #selector(copy(_:)), keyEquivalent: "").target = self
        return menu
    }

    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        let idle = !importGate.isRunning
        switch menuItem.action {
        case #selector(editSelected(_:)): return idle && tableView.selectedRowIndexes.count == 1
        case #selector(copy(_:)): return !tableView.selectedRowIndexes.isEmpty
        case #selector(deleteSelected(_:)), #selector(delete(_:)), #selector(moveToTermDomain(_:)): return idle && !tableView.selectedRowIndexes.isEmpty
        case #selector(addWord(_:)), #selector(importDictionary(_:)): return idle
        // 中身は読まない (大きな文字をメニューを開くたびに読まないように)。行の形でなければ、押したときに理由を出す
        case #selector(paste(_:)): return idle && NSPasteboard.general.availableType(from: [.string]) != nil
        default: return true
        }
    }

    // ---- 変更 (元に戻せる) ----

    /// 変更を行い、元に戻す操作を積む。だめなら理由を返す (呼び出し側が出す)。
    /// flash: 選んだ語 (select) の行を光らせる (登録で増えたとき。要件 107)。
    @discardableResult
    private func perform(_ change: DictionaryChange, message: String, hiddenMessage: String? = nil, select: [WordKey] = [], flash: Bool = false) -> String? {
        let result = change.perform(on: dictionary)
        if let error = result.error {
            reload()
            return error
        }
        if let undo = result.undo { registerUndo(undo, name: change.actionName) }
        reload()
        // 登録・編集した語を選んで、見える位置までスクロールする。検索で絞り込み中で表示対象外なら、絞り込みは解除せず、その旨を知らせる
        var shownMessage = message
        if !select.isEmpty {
            let visibleKeys = list.visible.map(\.key)
            if select.contains(where: visibleKeys.contains) {
                // 前の選択を残さず、登録した語だけを選ぶ
                tableView.deselectAll(nil)
                UI.select(Set(select), in: tableView, rows: visibleKeys, scroll: true)
                if flash { flasher.flash(Set(select)) }
            } else if let hiddenMessage {
                shownMessage = hiddenMessage
            }
        }
        showStatus(shownMessage)
        didChange?()
        return nil
    }

    /// 元に戻す操作を積む。undoManager は dictionaryUndoManager (タブを切り替えて、このタブの view がウインドウから外れていても同じものを使う。
    /// 取り消しの中でやり直しを積むときも、引数で渡された同じ undoManager に積む)。
    private func registerUndo(_ change: DictionaryChange, name: String, on manager: UndoManager? = nil) {
        guard let undoManager = manager ?? dictionaryUndoManager else { return }
        // undoManager は弱く持つ (積んだ操作が undoManager を持ち、undoManager が操作を持つ循環を作らない)
        undoManager.registerUndo(withTarget: self) { [weak undoManager] target in
            let undoing = undoManager?.isUndoing ?? true
            let result = change.perform(on: target.dictionary)
            if let redo = result.undo, let undoManager { target.registerUndo(redo, name: name, on: undoManager) }
            target.reload()
            target.didChange?()
            if let error = result.error {
                UI.showError(error, title: undoing ? "元に戻せませんでした" : "やり直せませんでした", in: target.window)
                return
            }
            target.showStatus(undoing ? "\(name)を取り消しました" : "\(name)をやり直しました")
        }
        undoManager.setActionName(name)
    }

    @objc func addWord(_ sender: Any?) {
        guard let window, !importGate.isRunning else { return }
        let editor = WordEditor(.init(title: "単語を登録", explanation: "登録した語は、専門用語集・変換エンジンの候補より先に出ます。同じ読みで前に選んだ語や、前後の語から決まる語があるときは、その次です (1 度選んで確定すると、ふつうは次から先頭に出ます)。ただし読みが 2 文字以下の語は、変換エンジンが文節の途中と判断した場所では使われません。", confirmTitle: "登録", key: WordKey(reading: "", word: "")),
                                validate: { [dictionary] in dictionary.check($0, except: nil) },
                                submit: { [weak self] key in self?.perform(.add(key), message: "「\(key.word)」(\(key.reading)) を登録しました", hiddenMessage: "登録しました (検索条件に合わないため表示されていません)", select: [key], flash: true) },
                                toReading: { [dictionary] in dictionary.toReading($0) })
        editor.begin(on: window)
    }

    @objc func editSelected(_ sender: Any?) {
        let keys = selectedKeys()
        guard keys.count == 1, let original = keys.first, let window, !importGate.isRunning else { return }
        let editor = WordEditor(.init(title: "単語を編集", explanation: nil, confirmTitle: "保存", key: original),
                                validate: { [dictionary] in dictionary.check($0, except: original) },
                                submit: { [weak self] key in self?.perform(.update(from: original, to: key), message: "「\(key.word)」(\(key.reading)) に直しました", hiddenMessage: "直しました (検索条件に合わないため表示されていません)", select: [key]) },
                                toReading: { [dictionary] in dictionary.toReading($0) })
        editor.begin(on: window)
    }

    /// 「編集」メニューの「削除」(一覧を選んでいるとき)。
    @objc func delete(_ sender: Any?) { deleteSelected(sender) }

    @objc func deleteSelected(_ sender: Any?) {
        let keys = selectedKeys()
        guard !keys.isEmpty, let window, !importGate.isRunning else { return }
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = keys.count == 1 ? "「\(keys[0].word)」(\(keys[0].reading)) を削除しますか？" : "選んだ \(keys.count) 語を削除しますか？"
        alert.informativeText = "「編集」→「取り消す」(⌘Z) で元に戻せます。削除の直前の内容は、データフォルダの userdict.txt.bak にも残ります。"
        // 取り消せなくなりうる操作なので、Return で押される先頭のボタンはキャンセルにする (入力メニューの「学習データをすべて消去」と同じ方針)。
        alert.addButton(withTitle: "キャンセル")
        let delete = alert.addButton(withTitle: "削除")
        delete.hasDestructiveAction = true
        delete.keyEquivalent = ""
        alert.beginSheetModal(for: window) { [weak self] response in
            guard let self, response == .alertSecondButtonReturn else { return }
            if let error = self.perform(.remove(keys), message: keys.count == 1 ? "「\(keys[0].word)」を削除しました (⌘Z で元に戻せます)" : "\(keys.count) 語を削除しました (⌘Z で元に戻せます)") {
                UI.showError(error, title: "削除できませんでした", in: window)
            }
        }
    }

    // ---- 専門用語集へ移す ----

    /// 選んだ語を、自作の専門用語集へ移す (先を選ぶシート → 本体が検めて移す。専門用語集に入れられない語はユーザー辞書に残して、あとで知らせる)。
    @objc func moveToTermDomain(_ sender: Any?) {
        let keys = selectedKeys()
        guard !keys.isEmpty, let window, !importGate.isRunning else { return }
        let domains = dictionary.termDomains().filter(\.isUser)
        TermSheets.chooseMoveTarget(count: keys.count, domains: domains, in: window) { [weak self] choice in
            guard let self else { return nil }
            let id: String
            let name: String
            var wasDisabled = false
            var newDomainId: String?
            switch choice {
            case let .existing(domain):
                id = domain.id
                name = domain.name
                wasDisabled = !domain.enabled
            case let .new(newName):
                let created = self.dictionary.createDomain(name: newName)
                if let error = created.error { return error }
                guard let createdId = created.id else { return "専門用語集を作れませんでした。" }
                id = createdId
                name = newName
                newDomainId = id
            }
            self.performMove(id: id, name: name, keys: keys, wasDisabled: wasDisabled, createdId: newDomainId)
            return nil
        }
    }

    /// createdId: 移すために新しく作った分野 (既存の分野へ移すときは nil)。1 語も入らなければ消し、入ったなら ⌘Z 1 回で語と一緒に消せるようにする。
    private func performMove(id: String, name: String, keys: [WordKey], wasDisabled: Bool, createdId: String? = nil) {
        let result = dictionary.moveToDomain(id: id, keys: keys)
        let outcome = result.outcome
        let actionName = DictionaryChange.moveToDomain(id: id, keys: keys).actionName
        // 専門用語集に書けたのにユーザー辞書から消せなかったとき (result.error) も、足した語を取り消せるようにしておく
        let undoable = !outcome.added.isEmpty || !outcome.removed.isEmpty
        if undoable {
            if let createdId, let undoManager = dictionaryUndoManager {
                // 取り消しは後に積んだものから戻る: 語を戻してから、作った分野を消す (1 回の ⌘Z にまとめる)
                undoManager.beginUndoGrouping()
                registerUndo(.deleteDomain(id: createdId), name: actionName, on: undoManager)
                registerUndo(.undoMove(id: id, added: outcome.added, removed: outcome.removed), name: actionName, on: undoManager)
                undoManager.endUndoGrouping()
            } else {
                registerUndo(.undoMove(id: id, added: outcome.added, removed: outcome.removed), name: actionName)
            }
        } else if let createdId {
            // 1 語も入らなかった (移せる語が無い・書けなかった) ので、移すために作った空の分野は残さない
            _ = dictionary.deleteDomain(id: createdId)
        }
        reload()
        didChange?()
        if let error = result.error {
            UI.showError(error, title: "移し終えられませんでした", in: window)
            return
        }
        // ⌘Z の案内は、取り消しを積んだときだけ出す
        var message = outcome.removed.isEmpty
            ? "専門用語集「\(name)」へ移せる語はありませんでした"
            : "\(outcome.removed.count) 語を専門用語集「\(name)」へ移しました\(undoable ? " (⌘Z で元に戻せます)" : "")"
        if wasDisabled && !outcome.removed.isEmpty { message += "。使わない設定だったので、使う設定にしました" }
        if !outcome.skipped.isEmpty { message += "。\(outcome.skipped.count) 語は移せずユーザー辞書に残しました" }
        showStatus(message)
        if !outcome.skipped.isEmpty, let window {
            let alert = NSAlert()
            alert.alertStyle = .warning
            alert.messageText = "\(outcome.skipped.count) 語は専門用語集に入れられないため、ユーザー辞書に残しました"
            alert.informativeText = TermSheets.skippedSummary(outcome.skipped)
            alert.beginSheetModal(for: window)
        }
    }

    /// 選んだ語を「読み<Tab>単語」の行でコピーする。
    @objc func copy(_ sender: Any?) {
        let keys = selectedKeys()
        guard !keys.isEmpty else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(FfiFormat.formatKeys(keys), forType: .string)
        showStatus("\(keys.count) 語をコピーしました")
    }

    /// 「編集」→「ペースト」(⌘V。一覧などを選んでいるとき): クリップボードの「読み<Tab>単語[<Tab>品詞]」の行を、まとめて登録する
    /// (表計算ソフトの 2 列・この一覧でコピーした行・ほかの IME の書き出しの中身)。登録済み・登録できない語は飛ばす (取り込みと同じ)。
    /// 1 回の ⌘Z で、貼り付けで新しく登録した語をまとめて消せる (取り込みと同じ取り消し)。検索欄などに入力中は、その欄への貼り付けになる (ここは呼ばれない)。
    @objc func paste(_ sender: Any?) {
        guard !importGate.isRunning, let text = NSPasteboard.general.string(forType: .string) else { return }
        if PastedWords.isTooLarge(text) {
            UI.showError("貼り付ける文字が大きすぎます (\(PastedWords.maxBytes / 1024 / 1024) MB まで)。ファイルに保存して「取り込む…」で取り込んでください。", title: "貼り付けられませんでした", in: window)
            return
        }
        let parsed = PastedWords.parse(text)
        guard !parsed.keys.isEmpty else {
            showStatus(PastedWords.summary(parsed, added: 0))
            return
        }
        let result = dictionary.addMany(parsed.keys)
        if let error = result.error {
            reload()
            UI.showError(error, title: "貼り付けられませんでした", in: window)
            return
        }
        reload()
        let added = result.added
        if !added.isEmpty {
            registerUndo(.remove(added), name: "貼り付け")
            // 登録した語を選んで見せる。検索で絞り込み中で見えなければ、絞り込みは解除しない
            let visibleKeys = list.visible.map(\.key)
            let addedSet = Set(added)
            if visibleKeys.contains(where: addedSet.contains) {
                tableView.deselectAll(nil)
                UI.select(addedSet, in: tableView, rows: visibleKeys, scroll: true)
                flasher.flash(addedSet)
            }
        }
        didChange?()
        showStatus(PastedWords.summary(parsed, added: added.count))
    }

    // ---- 取り込み・書き出し ----

    @objc func importDictionary(_ sender: Any?) {
        guard let window, !importGate.isRunning else { return }
        let panel = NSOpenPanel()
        panel.title = "ほかの辞書を取り込む"
        panel.message = "Microsoft IME・Google 日本語入力で書き出した辞書のファイル、macOS の「テキスト置換」の一覧をデスクトップへドラッグして書き出したファイル (Text Substitutions.plist)、または Meltype の userdict.txt を選んでください (UTF-8 か UTF-16)。"
        panel.prompt = "取り込む"
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.beginSheetModal(for: window) { [weak self] response in
            guard let self, response == .OK, let url = panel.url else { return }
            self.previewFile(at: url, in: window)
        }
    }

    /// 「取り込む…」で選んだファイルを、登録する前に確かめる (要件 113): 新しく入る語・登録済み・飛ばす行 (先頭の数行と理由) のシートを出し、
    /// 「取り込む」を押したら importFile で取り込む。「キャンセル」なら何も変えない。数え方は本体 (取り込みと同じ規則)。
    /// ファイルを読んで数える間は、取り込みと同じ門 (ImportGate) を閉じて裏のスレッドで行う (窓を固めない・二重に始めない・途中の終了は終わるまで待つ。要件 110)。
    /// ドロップ (.txt) は今までどおり確かめずに取り込む (importFile)。
    private func previewFile(at url: URL, in window: NSWindow) {
        if let problem = UI.regularFileProblem(url) {
            UI.showError(problem, title: "取り込めませんでした", in: window)
            return
        }
        guard importGate.begin() else { return }
        showImporting(true, label: "ファイルを確かめています…")
        let dictionary = self.dictionary
        let path = url.path
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let result = dictionary.previewImport(path: path)
            DispatchQueue.main.async {
                self?.finishPreview(result: result, url: url)
            }
        }
    }

    /// 取り込む前の確認の詳細: 新しく入る語と飛ばす行の先頭 (行番号と理由)。選んでコピーできる文字にする (VoiceOver はそのまま読む)。
    static func previewDetailsView(_ details: String) -> NSView {
        let label = NSTextField(wrappingLabelWithString: details)
        label.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        label.isSelectable = true
        let width: CGFloat = 400
        label.preferredMaxLayoutWidth = width
        let height = ceil(label.sizeThatFits(NSSize(width: width, height: CGFloat.greatestFiniteMagnitude)).height)
        label.frame = NSRect(x: 0, y: 0, width: width, height: height)
        let maxHeight: CGFloat = 240
        guard height > maxHeight else { return label }
        // 長い語が続くとシートが画面からはみ出すので、高さに上限を付けてスクロールにする (先頭から見せる)
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: width + 16, height: maxHeight))
        scroll.hasVerticalScroller = true
        scroll.drawsBackground = false
        scroll.borderType = .noBorder
        scroll.documentView = label
        // NSTextField は上が原点 (isFlipped) なので、先頭は y = 0 (height - maxHeight だと末尾が見える)
        scroll.contentView.scroll(to: .zero)
        scroll.reflectScrolledClipView(scroll.contentView)
        return scroll
    }

    /// 裏のスレッドの確認が終わった (メインスレッド)。確認のシートを、このタブを入れている窓に出す。
    private func finishPreview(result: (error: String?, preview: ImportPreview?), url: URL) {
        let quitting = importGate.end()
        showImporting(false)
        // 確かめている途中に終了を頼まれていたら、シートを出さずに終了を進める (まだ何も登録していない)
        if quitting {
            let quit = quitAfterImport
            quitAfterImport = nil
            quit?()
            return
        }
        guard let window else { return }
        guard result.error == nil, let preview = result.preview else {
            UI.showError(result.error ?? "ファイルを確かめられませんでした。", title: "取り込めませんでした", in: window)
            return
        }
        let alert = NSAlert()
        alert.messageText = preview.title(fileName: url.lastPathComponent)
        alert.informativeText = preview.summary
        let details = preview.details
        if !details.isEmpty {
            alert.accessoryView = Self.previewDetailsView(details)
        }
        if preview.canImport {
            alert.addButton(withTitle: "取り込む")
            let cancel = alert.addButton(withTitle: "キャンセル")
            cancel.keyEquivalent = "\u{1b}"
        } else {
            alert.addButton(withTitle: "閉じる")
        }
        alert.beginSheetModal(for: window) { [weak self] response in
            guard preview.canImport, response == .alertFirstButtonReturn else { return }
            // 確認のシートが閉じきってから取り込む (取り込みの知らせのシートと重ねない)
            DispatchQueue.main.async {
                guard let self, let window = self.window else { return }
                self.importFile(at: url, in: window, preview: preview)
            }
        }
    }

    /// ファイルを取り込む (「取り込む…」のパネルと、一覧へのドロップで共通。文字コードの判定・大きさの上限は本体の取り込みと同じ)。
    /// 本体の取り込み (ファイルの読み込み・解析・登録・保存) と、その後の一覧の読み直し (本体の一覧 → 行 → 検索の鍵) は裏のスレッドで行う (要件 110)。
    /// 本体の関数は C# 側でロックしているので、どのスレッドから呼んでもよい (NativeDictionary の注。UserDictionary は変更を _gate のロックの中で行う)。
    /// 終わったら、メインスレッドで今までと同じ順に: 一覧を出す → 取り消しを積む → ほかのタブに知らせる → 状態の行 → 知らせのシート → 閉じたら光らせる。
    /// preview は「取り込む…」の確認の結果 (要件 113。知らせの文を確認と同じ言葉にする)。ドロップでは nil。
    private func importFile(at url: URL, in window: NSWindow, preview: ImportPreview? = nil) {
        if let problem = UI.regularFileProblem(url) {
            UI.showError(problem, title: "取り込めませんでした", in: window)
            return
        }
        // 窓は裏のスレッドへ渡さない (終わったときに、このタブの window からもう一度取る)
        guard importGate.begin() else { return }
        showImporting(true)
        let dictionary = self.dictionary
        let path = url.path
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let result = dictionary.importFile(path: path)
            // 取り込めたら、大きくなった一覧もこのまま裏で読み直しておく (メインスレッドでは入れ替えるだけ)
            let snapshot = result.error == nil ? UserListSnapshot.read(from: dictionary) : nil
            DispatchQueue.main.async {
                self?.finishImport(result: result, snapshot: snapshot, preview: preview)
            }
        }
    }

    /// 裏のスレッドの取り込みが終わった (メインスレッド)。シート・知らせは、このタブを入れている窓 (window。タブを切り替えていても hostWindow) に出す。
    private func finishImport(result: (error: String?, summary: ImportSummary?, added: [WordKey]), snapshot: UserListSnapshot?, preview: ImportPreview?) {
        let quitting = importGate.end()
        showImporting(false)
        // 取り込みの途中に終了を頼まれていたら、知らせのシートは出さずに終了を進める (取り込みは本体が保存し終えている)
        defer {
            if quitting, let quit = quitAfterImport {
                quitAfterImport = nil
                quit()
            }
        }
        if let error = result.error {
            if !quitting { UI.showError(error, title: "取り込めませんでした", in: window) }
            return
        }
        // 裏で読んだ後に一覧が変わっていれば (IME の登録など)、読み直す
        if let snapshot, snapshot.version == dictionary.userVersion() {
            apply(snapshot)
        } else {
            reload()
        }
        // 取り込みで新しく登録した語 (本体が返したもの) を、まとめて取り消せるようにする
        let added = result.added
        if !added.isEmpty { registerUndo(.remove(added), name: "取り込み") }
        didChange?()
        let message = preview?.resultMessage(result.summary) ?? result.summary?.message ?? "取り込みました。"
        showStatus(message.replacingOccurrences(of: "\n", with: " / "))
        guard !quitting, let window else { return }
        let alert = NSAlert()
        alert.messageText = "辞書を取り込みました"
        alert.informativeText = message + (added.isEmpty ? "" : "\n\n「編集」→「取り消す」(⌘Z) で、取り込んだ語をまとめて消せます。")
        // 取り込んだ語の行は、知らせのシートを閉じてから光らせる (シートの下で光り終わらないように。画面に出ている行だけ。要件 107)
        alert.beginSheetModal(for: window) { [weak self] _ in
            guard !added.isEmpty else { return }
            DispatchQueue.main.async { self?.flasher.flash(Set(added)) }
        }
    }

    /// 取り込み中の印 (回る印と「取り込んでいます…」) を出す・消す。変更のボタンも合わせる。
    /// label は回る印の横の文 (取り込む前の確認の間は「ファイルを確かめています…」。要件 113)。
    private func showImporting(_ importing: Bool, label: String = "取り込んでいます…") {
        if importing {
            importLabel.stringValue = label
            importSpinner.setAccessibilityLabel(label)
            importSpinner.startAnimation(nil)
            // 状態の行は前の知らせのまま (回る印の横の文と重ねない)。VoiceOver には読み上げる
            UI.announce(label, in: window)
        } else {
            importSpinner.stopAnimation(nil)
        }
        importLabel.isHidden = !importing
        updateState()
        importingDidChange?()
    }

    /// アプリを終えてよいか (AppDelegate の applicationShouldTerminate から)。取り込み中なら false を返し、取り込みが終わってから quit を呼ぶ。
    func quitWhenIdle(_ quit: @escaping () -> Void) -> Bool {
        if importGate.requestQuit() { return true }
        quitAfterImport = quit
        return false
    }

    @objc func exportDictionary(_ sender: Any?) {
        guard let window else { return }
        let panel = NSSavePanel()
        panel.title = "ユーザー辞書を書き出す"
        panel.prompt = "書き出す"
        // 拡張子は見せておく (形式を選び直すと .txt / .plist を付け替えるので、隠すと名前の欄と実際の名前が食い違って見える)
        panel.isExtensionHidden = false
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyyMMdd"
        let initial = ExportFormat.msIme
        panel.nameFieldStringValue = initial.defaultFileName(dateText: formatter.string(from: Date()))
        // 形式のポップアップ (要件 109)。選び直すと、説明・選べる種類・名前の拡張子 (.txt / .plist) を合わせる
        let popup = NSPopUpButton(frame: .zero, pullsDown: false)
        for format in ExportFormat.allCases { popup.addItem(withTitle: format.title) }
        popup.selectItem(at: ExportFormat.allCases.firstIndex(of: initial) ?? 0)
        popup.setAccessibilityLabel("書き出す形式")
        let label = NSTextField(labelWithString: "形式:")
        let accessory = NSStackView(views: [label, popup])
        accessory.orientation = .horizontal
        accessory.spacing = 8
        accessory.edgeInsets = NSEdgeInsets(top: 8, left: 16, bottom: 8, right: 16)
        accessory.frame = NSRect(x: 0, y: 0, width: 420, height: 40)
        panel.accessoryView = accessory
        let watcher = ExportFormatWatcher()
        func selected() -> ExportFormat {
            let index = popup.indexOfSelectedItem
            return ExportFormat.allCases.indices.contains(index) ? ExportFormat.allCases[index] : initial
        }
        func apply(_ format: ExportFormat, rename: Bool) {
            panel.message = format.panelMessage
            panel.allowedContentTypes = [format == .textSubstitution ? UTType.propertyList : UTType.plainText]
            if rename { panel.nameFieldStringValue = format.renamed(panel.nameFieldStringValue) }
        }
        watcher.changed = { apply(selected(), rename: true) }
        popup.target = watcher
        popup.action = #selector(ExportFormatWatcher.popupChanged(_:))
        apply(initial, rename: false)
        panel.beginSheetModal(for: window) { [weak self] response in
            _ = watcher
            guard let self, response == .OK, let url = panel.url else { return }
            let format = selected()
            let result = self.dictionary.exportFile(path: url.path, format: format)
            if let error = result.error {
                UI.showError(error, title: "書き出せませんでした", in: window)
                return
            }
            self.showStatus(format.summary(count: result.count, skipped: result.skipped, fileName: url.lastPathComponent))
        }
    }
}

/// 書き出しの形式のポップアップの変更を受ける (NSPopUpButton の target は NSObject が要るため。保存パネルの間はパネルの完了の closure が持つ)。
private final class ExportFormatWatcher: NSObject {
    var changed: () -> Void = {}
    @objc func popupChanged(_ sender: Any?) { changed() }
}

/// ユーザー辞書の一覧を読み直した結果 (版・行と検索の鍵・警告)。read は本体を呼ぶだけで画面に触れないので、裏のスレッドで呼んでよい (要件 110)。
private struct UserListSnapshot {
    let version: Int32
    /// 行と検索・並べ替えの鍵。一覧を取れなければ nil。
    let prepared: RowList<UserEntry>.Prepared?
    let problem: String?

    static func read(from dictionary: NativeDictionary) -> UserListSnapshot {
        // 版を先に取る (取った後に変わっていれば、次の確かめで読み直す)
        let version = dictionary.userVersion()
        let prepared = dictionary.userEntries().map { RowList<UserEntry>.prepare($0) }
        return UserListSnapshot(version: version, prepared: prepared, problem: dictionary.userProblem())
    }
}
