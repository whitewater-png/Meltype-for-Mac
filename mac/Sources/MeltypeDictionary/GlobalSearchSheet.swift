// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeDictionaryKit

/// 「すべての辞書から探す…」(⇧⌘F。要件 108) のシート: 検索欄と、結果の表 (読み・語・出どころ)。
/// ユーザー辞書・専門用語集のすべての分野 (OFF の分野も)・除外した語・学習した語を同時に探す。探す・並べる・出どころの文字は GlobalSearchIndex。
/// 読むだけ: このシートから辞書を変える操作は無い。行をダブルクリック (または Return・「タブで開く」) すると、シートを閉じて、
/// その語のあるタブを開いてその語を選ぶ (直すのはそのタブで)。
/// 開くたびに本体の既存の読み取りで読み直す (専門用語集の語は重いので、各タブと同じく裏のスレッドで読む)。探すのも裏のスレッドで行う。
final class GlobalSearchSheet: NSObject, NSTableViewDataSource, NSTableViewDelegate, NSSearchFieldDelegate {
    private let dictionary: NativeDictionary
    /// 行を開いたとき (シートを閉じた後に呼ぶ)。
    private let reveal: (GlobalSearchRow) -> Void
    /// シートを閉じるときの検索の文字 (次に開いたときに入れておく。アプリを終えれば残らない)。
    private let didClose: (String) -> Void
    private let sheet: NSWindow
    private let searchField = NSSearchField()
    private let tableView = KeyTableView()
    private let statusLabel = UI.statusLabel()
    private let noticeLabel = UI.statusLabel()
    private let emptyLabel = UI.emptyLabel()
    private let spinner = NSProgressIndicator()
    private let debouncer = SearchDebouncer()
    private var openButton: NSButton!
    private var index: GlobalSearchIndex?
    private var result = GlobalSearchResult.empty
    /// result を探したときの検索の文字。
    private var resultQuery = ""
    private var searchToken = 0
    /// 件数を読み上げる検索の文字 (Return・✕ボタン・読み込みの直後)。その文字の結果を出したときに 1 回だけ読み上げる
    /// (その後に打たれた文字の検索が先に追い越しても、同じ文字の結果なら読み上げる。違う文字の結果では読まない)。
    private var announceQuery: String?
    private weak var parent: NSWindow?
    /// シートを出している間、自分を持っておく (呼び出し側は持たなくてよい)。
    private var keepAlive: GlobalSearchSheet?

    init(dictionary: NativeDictionary, initialQuery: String, reveal: @escaping (GlobalSearchRow) -> Void, didClose: @escaping (String) -> Void) {
        self.dictionary = dictionary
        self.reveal = reveal
        self.didClose = didClose
        sheet = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 700, height: 480), styleMask: [.titled, .resizable], backing: .buffered, defer: true)
        super.init()
        sheet.title = "すべての辞書から探す"
        sheet.isRestorable = false
        sheet.contentMinSize = NSSize(width: 560, height: 340)
        build()
        searchField.stringValue = initialQuery
    }

    // ---- 画面 ----

    private func build() {
        let heading = NSTextField(labelWithString: "すべての辞書から探す")
        heading.font = .boldSystemFont(ofSize: NSFont.systemFontSize + 1)
        let explanation = UI.wrapping("ユーザー辞書・専門用語集 (OFF の分野も)・除外した語・学習した語をまとめて探します。ここでは変更しません。行をダブルクリックすると、その語のあるタブを開いて選びます。")

        searchField.placeholderString = "読み・語で検索"
        searchField.setAccessibilityLabel("すべての辞書から探す (読み・語)")
        searchField.target = self
        searchField.action = #selector(searchChanged(_:))
        searchField.delegate = self
        // 各タブの UI.configure(search:) (打つたびに action を送る設定) は使わない。打つたびの検索は controlTextDidChange で間引いて
        // 読み上げずに行い、action (= 件数を読み上げる検索) は Return と✕ボタン (Esc で消したときも) だけに来るようにする。
        // 欄から一覧へ移ったとき (編集の終わり) にも action を送らない (↓ で選んだ行を、読み上げ付きの検索が選び直さないように)
        searchField.sendsSearchStringImmediately = false
        searchField.sendsWholeSearchString = true
        searchField.cell?.sendsActionOnEndEditing = false
        spinner.style = .spinning
        spinner.controlSize = .small
        spinner.isDisplayedWhenStopped = false
        let top = NSStackView(views: [searchField, spinner])
        top.orientation = .horizontal
        top.spacing = 8

        tableView.usesAlternatingRowBackgroundColors = true
        tableView.style = .fullWidth
        tableView.allowsMultipleSelection = false
        // 並びは「合い方 → 出どころ」で決めてあるので、列で並べ替えない (sortKey なし)
        tableView.addTableColumn(UI.column("reading", title: "読み", width: 170, sortKey: nil))
        tableView.addTableColumn(UI.column("word", title: "語", width: 190, sortKey: nil))
        let originColumn = UI.column("origin", title: "出どころ", width: 260, sortKey: nil)
        originColumn.resizingMask = .autoresizingMask
        tableView.addTableColumn(originColumn)
        tableView.columnAutoresizingStyle = .lastColumnOnlyAutoresizingStyle
        tableView.dataSource = self
        tableView.delegate = self
        tableView.target = self
        tableView.doubleAction = #selector(openClicked(_:))
        tableView.onActivate = { [weak self] in self?.openSelected() }
        tableView.setAccessibilityLabel("見つけた語 (読み・語・出どころ)")
        let scroll = NSScrollView()
        scroll.documentView = tableView
        scroll.hasVerticalScroller = true
        scroll.borderType = .bezelBorder
        scroll.translatesAutoresizingMaskIntoConstraints = false
        scroll.heightAnchor.constraint(greaterThanOrEqualToConstant: 180).isActive = true
        scroll.setContentHuggingPriority(.defaultLow, for: .vertical)

        noticeLabel.textColor = .systemOrange
        noticeLabel.isHidden = true

        let close = UI.button("閉じる", target: self, action: #selector(closeSheet(_:)))
        close.keyEquivalent = "\u{1b}"
        openButton = UI.button("タブで開く", target: self, action: #selector(openButtonPressed(_:)))
        openButton.setAccessibilityHelp("選んだ語のあるタブを開いて、その語を選びます")
        let buttons = NSStackView(views: [statusLabel, UI.spacer(), close, openButton])
        buttons.orientation = .horizontal

        let stack = NSStackView(views: [heading, explanation, top, scroll, noticeLabel, buttons])
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 20, right: 20)
        stack.translatesAutoresizingMaskIntoConstraints = false
        let content = NSView()
        content.addSubview(stack)
        emptyLabel.translatesAutoresizingMaskIntoConstraints = false
        content.addSubview(emptyLabel)
        var constraints = [
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor),
            stack.topAnchor.constraint(equalTo: content.topAnchor),
            stack.bottomAnchor.constraint(equalTo: content.bottomAnchor),
            emptyLabel.centerXAnchor.constraint(equalTo: scroll.centerXAnchor),
            emptyLabel.centerYAnchor.constraint(equalTo: scroll.centerYAnchor),
            emptyLabel.widthAnchor.constraint(lessThanOrEqualTo: scroll.widthAnchor, constant: -40),
        ]
        for view in [explanation, top, scroll, noticeLabel, buttons] as [NSView] {
            view.translatesAutoresizingMaskIntoConstraints = false
            constraints.append(view.widthAnchor.constraint(equalTo: stack.widthAnchor, constant: -40))
        }
        NSLayoutConstraint.activate(constraints)
        sheet.contentView = content
        sheet.initialFirstResponder = searchField
        updateState()
    }

    func begin(on window: NSWindow) {
        parent = window
        keepAlive = self
        window.beginSheet(sheet) { [weak self] _ in
            guard let self else { return }
            self.debouncer.cancel()
            self.searchToken += 1   // 探している途中の結果を捨てる
            self.didClose(self.searchField.stringValue)
            self.keepAlive = nil
        }
        sheet.makeFirstResponder(searchField)
        // 前の検索の文字が入っていたら、全体を選んでおく (打てばそのまま置き換わる)
        searchField.currentEditor()?.selectAll(nil)
        load()
    }

    // ---- 読み込み・探す ----

    /// 各タブと同じ読み取りで、すべての辞書を読み直して索引を作る。軽い読み取り (ユーザー辞書・分野の一覧・除外した語・学習した語) は
    /// 各タブと同じくメインのスレッドで、専門用語集の分野ごとの語は専門用語集のタブと同じく裏のスレッドで読む。
    private func load() {
        let user = dictionary.userEntries()
        let domains = dictionary.termDomains()
        // 専門用語集のタブと同じ並び (同梱の分野 → 自作の分野)
        let ordered = domains.filter { !$0.isUser } + domains.filter(\.isUser)
        let excluded = dictionary.excludedTerms()
        let learned = dictionary.learnedWords()
        spinner.startAnimation(nil)
        updateState()
        let dictionary = self.dictionary
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            var terms: [(domain: TermDomainInfo, words: [TermWord])] = []
            var unreadable: [String] = []
            for domain in ordered {
                if let words = dictionary.termWords(domain: domain.id) {
                    terms.append((domain: domain, words: words))
                } else {
                    unreadable.append(domain.name.isEmpty ? domain.id : domain.name)
                }
            }
            let index = GlobalSearchIndex(user: user ?? [], terms: terms, excluded: excluded, learned: learned ?? [])
            DispatchQueue.main.async {
                guard let self else { return }
                self.spinner.stopAnimation(nil)
                var notices: [String] = []
                if user == nil { notices.append("ユーザー辞書") }
                if learned == nil { notices.append("学習した語") }
                notices += unreadable.map { "専門用語集「\($0)」" }
                if !notices.isEmpty {
                    let message = "読めなかったので探していないもの: \(notices.joined(separator: "、"))"
                    self.noticeLabel.stringValue = message
                    self.noticeLabel.isHidden = false
                    UI.announce(message, in: self.sheet)
                }
                self.index = index
                self.runSearch(announce: !self.searchField.stringValue.isEmpty)
            }
        }
    }

    /// 今の検索の文字で探す (裏のスレッド)。後から打った文字の結果だけを出す。
    /// announce なら、件数の文を VoiceOver に読ませる (Return・✕ボタン・読み込みの直後。1 文字ごとには読ませない。打った文字の読み上げと重なるため)。
    private func runSearch(announce: Bool = false) {
        guard let index else { updateState(); return }
        searchToken += 1
        let token = searchToken
        let query = searchField.stringValue
        // 読み上げの予約は、その文字の結果にだけ使う。別の文字で探し直したら捨てる (古い予約が後で BS して戻ったときに読まれないように)。
        if announce { announceQuery = query } else if announceQuery != query { announceQuery = nil }
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let result = index.search(query)
            DispatchQueue.main.async {
                guard let self, token == self.searchToken else { return }
                self.result = result
                self.resultQuery = query
                self.tableView.reloadData()
                self.tableView.deselectAll(nil)
                self.tableView.scrollRowToVisible(0)
                self.updateState()
                if self.announceQuery == query {
                    self.announceQuery = nil
                    UI.announce(GlobalSearch.summary(result, query: query), in: self.sheet)
                }
            }
        }
    }

    private func updateState() {
        let loading = index == nil
        statusLabel.stringValue = loading ? "読み込み中…" : GlobalSearch.summary(result, query: resultQuery)
        if loading {
            emptyLabel.stringValue = "読み込み中…"
        } else if RowList<UserEntry>.keywords(resultQuery).isEmpty {
            emptyLabel.stringValue = "読み・語を入れてください。"
        } else {
            emptyLabel.stringValue = "見つかりません"
        }
        emptyLabel.isHidden = !result.rows.isEmpty
        openButton.isEnabled = tableView.selectedRow >= 0 && tableView.selectedRow < result.rows.count
    }

    // ---- 一覧 (NSTableView) ----

    func numberOfRows(in tableView: NSTableView) -> Int { result.rows.count }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        guard let column = tableColumn, row < result.rows.count else { return nil }
        let item = result.rows[row]
        let cell = UI.cell(in: tableView, identifier: column.identifier)
        guard let text = cell.textField else { return cell }
        text.alignment = .left
        switch column.identifier.rawValue {
        case "reading":
            text.stringValue = GlobalSearch.readingText(item)
            text.textColor = item.reading.isEmpty ? .tertiaryLabelColor : .labelColor
            text.setAccessibilityLabel(item.reading.isEmpty ? "読みなし" : item.reading)
        case "word":
            text.stringValue = item.word
            text.textColor = .labelColor
            text.setAccessibilityLabel(nil)
            text.toolTip = item.note.isEmpty ? nil : "注記: \(item.note)"
        default:
            text.stringValue = item.origin.label
            text.textColor = .secondaryLabelColor
            text.setAccessibilityLabel(nil)
        }
        return cell
    }

    func tableViewSelectionDidChange(_ notification: Notification) { updateState() }

    // ---- 検索欄 ----

    /// 検索欄の Return・✕ボタン (Esc で消したときも)。打つたびには来ない (build の設定)。件数を読み上げる。
    @objc private func searchChanged(_ sender: Any?) {
        debouncer.cancel()
        runSearch(announce: true)
    }

    /// 1 文字打つたびに探す (Enter を待たない。5000 行を超えるときは 0.12 秒間引く)。件数は読み上げない (打った文字の読み上げと重なるため)。
    func controlTextDidChange(_ notification: Notification) {
        guard (notification.object as? NSSearchField) === searchField else { return }
        debouncer.schedule(rowCount: index?.count ?? 0) { [weak self] in self?.runSearch() }
    }

    /// 検索欄で ↓ を押したら一覧へ。
    func control(_ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
        // Esc: 検索の文字を消して件数の案内を読む (✕ボタンと同じ。各タブと同じく、空のときは何もせず、ほかの処理 = 閉じる に任せる)。
        // 日本語の変換中の Esc は、入力メソッドが先に受けて変換を取り消すはず (実機で未確認。要件 108 のチェックリスト)
        if control === searchField, commandSelector == #selector(NSResponder.cancelOperation(_:)), !searchField.stringValue.isEmpty {
            searchField.stringValue = ""
            searchChanged(nil)
            return true
        }
        guard control === searchField, commandSelector == #selector(NSResponder.moveDown(_:)), !result.rows.isEmpty else { return false }
        sheet.makeFirstResponder(tableView)
        if tableView.selectedRow < 0 { tableView.selectRowIndexes(IndexSet(integer: 0), byExtendingSelection: false) }
        return true
    }

    // ---- 開く・閉じる ----

    /// 行のダブルクリック (見出しのダブルクリックでは何もしない)。
    @objc private func openClicked(_ sender: Any?) {
        let row = tableView.clickedRow
        guard row >= 0, row < result.rows.count else { return }
        open(result.rows[row])
    }

    @objc private func openButtonPressed(_ sender: Any?) { openSelected() }

    private func openSelected() {
        let row = tableView.selectedRow
        guard row >= 0, row < result.rows.count else { return }
        open(result.rows[row])
    }

    /// シートを閉じてから、その語のあるタブを開いてその語を選ぶ。
    private func open(_ row: GlobalSearchRow) {
        // シートが閉じると keepAlive を手放すので、呼ぶものを先に取っておく
        let reveal = self.reveal
        parent?.endSheet(sheet)
        reveal(row)
    }

    @objc private func closeSheet(_ sender: Any?) {
        parent?.endSheet(sheet)
    }
}
