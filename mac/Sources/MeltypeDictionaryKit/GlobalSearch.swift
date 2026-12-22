// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 「すべての辞書から探す…」(⇧⌘F。要件 108) の、探す・並べる・出どころの名前。画面 (AppKit) から切り離して --self-test で確かめる。
/// ユーザー辞書・専門用語集のすべての分野 (OFF の分野も)・除外した語・学習した語を 1 つの一覧にして探す。
/// 読むだけ: ここで作った一覧から辞書を変える操作は無い (語を直すときは、結果の行からそのタブを開いて、そのタブで直す)。
/// 本体の既存の読み取り (userEntries・termDomains・termWords・excludedTerms・learnedWords) の結果だけを使う (本体との約束 = ABI は増やさない)。

/// どれだけ合ったか (小さいほど上)。完全一致 → 前方一致 → 部分一致 → 注記だけに含む。
public enum GlobalSearchMatch: Int, Comparable, CaseIterable {
    /// 読みか語が、探す文字と同じ。
    case exact = 0
    /// 読みか語が、探す文字で始まる。
    case prefix
    /// 読みか語の途中に含む。
    case contains
    /// 専門用語の注記だけに含む。
    case note

    public static func < (lhs: GlobalSearchMatch, rhs: GlobalSearchMatch) -> Bool { lhs.rawValue < rhs.rawValue }
}

/// 見つけた語の出どころ。
public enum GlobalSearchOrigin: Hashable {
    /// ユーザー辞書。
    case user
    /// 専門用語集のある分野の語。enabled は分野が ON か、isUser は自作の分野か、excluded は利用者が除外した語か。
    case term(domainID: String, domainName: String, enabled: Bool, isUser: Bool, excluded: Bool)
    /// 除外した語のうち、今の分野のどれにも無い語 (分野の語として見つかった除外中の語は、その分野の行に「除外中」と付けて出す)。
    case excluded
    /// 学習した語 (英字のまま / かなにする。active でなければ 2 回目を待っている)。
    case learned(english: Bool, active: Bool)

    /// 一覧の「出どころ」の列に出す文字 (読み上げもこの文字)。
    /// 例: 「ユーザー辞書」「専門用語: IT・情報処理」「専門用語: IT・情報処理 (分野が OFF・除外中)」「自作の専門用語: 仕事」「学習: 英字のまま (2 回目待ち)」。
    public var label: String {
        switch self {
        case .user:
            return "ユーザー辞書"
        case let .term(domainID, domainName, enabled, isUser, excluded):
            let name = domainName.isEmpty ? domainID : domainName
            let head = isUser ? "自作の専門用語: \(name)" : "専門用語: \(name)"
            var notes: [String] = []
            if !enabled { notes.append("分野が OFF") }
            if excluded { notes.append("除外中") }
            return notes.isEmpty ? head : "\(head) (\(notes.joined(separator: "・")))"
        case .excluded:
            return "除外中 (今の分野には無い語)"
        case let .learned(english, active):
            let head = english ? "学習: 英字のまま" : "学習: かなにする"
            return active ? head : "\(head) (2 回目待ち)"
        }
    }

    /// 結果の行を開くときのタブ (ToolbarTabs.identifiers の 1 つ)。
    public var tabIdentifier: String {
        switch self {
        case .user: return "user"
        case .term, .excluded: return "term"
        case .learned: return "learned"
        }
    }
}

/// 結果の 1 行。学習した語には読みが無い (reading は空)。
public struct GlobalSearchRow: Hashable {
    public let reading: String
    public let word: String
    /// 専門用語の注記 (無ければ空)。
    public let note: String
    public let origin: GlobalSearchOrigin
    public let match: GlobalSearchMatch

    public init(reading: String, word: String, note: String, origin: GlobalSearchOrigin, match: GlobalSearchMatch) {
        self.reading = reading
        self.word = word
        self.note = note
        self.origin = origin
        self.match = match
    }

    /// 読みと語の組 (結果の行を開いたタブで、その語を選ぶ鍵)。
    public var key: WordKey { WordKey(reading: reading, word: word) }
}

/// 探した結果。rows は上から limit 件まで、total は合った件数のすべて。
public struct GlobalSearchResult: Equatable {
    public let rows: [GlobalSearchRow]
    public let total: Int

    public init(rows: [GlobalSearchRow], total: Int) {
        self.rows = rows
        self.total = total
    }

    public static var empty: GlobalSearchResult { GlobalSearchResult(rows: [], total: 0) }

    /// 出しきれなかった件数 (「さらに n 件」)。
    public var more: Int { max(0, total - rows.count) }
}

/// すべての辞書の語をまとめた、探すための索引。作るときに 1 回だけ、検索用にそろえた文字と並びを作る (何万語でも 1 回の検索は 1 周だけ)。
/// 作った後は変えない (裏のスレッドで探してもよい)。辞書が変わったら作り直す。
public final class GlobalSearchIndex {
    /// 一度に出す行の数の既定 (超えた分は「さらに n 件」と数だけ出す)。
    public static let defaultLimit = 200

    private struct Entry {
        let reading: String
        let word: String
        let note: String
        let origin: GlobalSearchOrigin
        /// 並べる順の組 (ユーザー辞書 = 0、専門用語集の分野 = 1 + 分野の位置、除外した語、学習した語の順)。
        let group: Int
        let readingNorm: String
        let wordNorm: String
        let noteNorm: String
        /// 読み・語・注記をつないだもの (どれにも含まれない行を 1 回の contains で飛ばす)。
        let searchKey: String
    }

    private let entries: [Entry]

    /// 索引に入っている行の数 (出どころごとに 1 行。同じ語がユーザー辞書と専門用語集にあれば 2 行)。
    public var count: Int { entries.count }

    /// terms は分野と、その分野の語 (並べたい順。画面は同梱の分野 → 自作の分野)。excluded は除外した語 (すべての分野)。
    public init(user: [UserEntry], terms: [(domain: TermDomainInfo, words: [TermWord])], excluded: [WordKey], learned: [LearnedWord]) {
        var entries: [Entry] = []
        entries.reserveCapacity(user.count + terms.reduce(0) { $0 + $1.words.count } + excluded.count + learned.count)
        func append(reading: String, word: String, note: String, origin: GlobalSearchOrigin, group: Int) {
            let readingNorm = SearchText.normalize(reading)
            let wordNorm = SearchText.normalize(word)
            let noteNorm = SearchText.normalize(note)
            entries.append(Entry(reading: reading, word: word, note: note, origin: origin, group: group,
                                 readingNorm: readingNorm, wordNorm: wordNorm, noteNorm: noteNorm,
                                 searchKey: "\(readingNorm)\u{1}\(wordNorm)\u{1}\(noteNorm)"))
        }
        for entry in user {
            append(reading: entry.reading, word: entry.word, note: "", origin: .user, group: 0)
        }
        // 分野の語として見つかった除外中の語。除外した語の一覧のうち、これに入っている語は分野の行で出すので、もう 1 行は出さない。
        // 本体 (TermDomains) の除外は (読み, 語) の完全一致 (大文字小文字も区別) なので、ここも検索用にそろえずに生の (読み, 語) で比べる
        // (除外した「github」は、分野の「GitHub」とは別の語として「今の分野には無い語」に出る)
        var excludedInDomains = Set<WordKey>()
        for (position, item) in terms.enumerated() {
            let domain = item.domain
            for term in item.words {
                append(reading: term.reading, word: term.word, note: term.note,
                       origin: .term(domainID: domain.id, domainName: domain.name, enabled: domain.enabled, isUser: domain.isUser, excluded: term.excluded),
                       group: 1 + position)
                if term.excluded { excludedInDomains.insert(term.key) }
            }
        }
        var seenExcluded = excludedInDomains
        for key in excluded {
            guard seenExcluded.insert(key).inserted else { continue }
            append(reading: key.reading, word: key.word, note: "", origin: .excluded, group: 1 + terms.count)
        }
        for word in learned {
            append(reading: "", word: word.word, note: "", origin: .learned(english: word.english, active: word.active), group: 2 + terms.count)
        }
        // 出どころの順 → 読み → 語 (そろえた文字の UTF-8 の順。ひらがなの読みは五十音順になる)。同じなら元の順のまま
        let order = entries.indices.sorted { a, b in
            let x = entries[a], y = entries[b]
            if x.group != y.group { return x.group < y.group }
            if x.readingNorm != y.readingNorm { return x.readingNorm.utf8.lexicographicallyPrecedes(y.readingNorm.utf8) }
            if x.wordNorm != y.wordNorm { return x.wordNorm.utf8.lexicographicallyPrecedes(y.wordNorm.utf8) }
            return a < b
        }
        self.entries = order.map { entries[$0] }
    }

    /// 探す。検索の文字は各タブの検索と同じそろえ方 (カタカナ → ひらがな、全角英数 → 半角、英字は小文字。RowList.keywords) で、
    /// 空白で区切ったキーワードをすべて含む行だけを残す (AND)。並びは 合い方 (完全一致 → 前方一致 → 部分一致 → 注記だけ) → 出どころ → 読み → 語。
    /// キーワードが複数なら、いちばん弱い合い方で並べる。検索の文字が空なら何も出さない。
    public func search(_ query: String, limit: Int = GlobalSearchIndex.defaultLimit) -> GlobalSearchResult {
        let words = RowList<UserEntry>.keywords(query)
        guard !words.isEmpty, limit > 0 else { return .empty }
        // 合い方ごとに、上から limit 件までを覚える (entries は出どころ・読み・語の順に並べてあるので、並べ直さなくてよい)
        var buckets = Array(repeating: [Int](), count: GlobalSearchMatch.allCases.count)
        var total = 0
        for index in entries.indices {
            let entry = entries[index]
            guard words.allSatisfy({ entry.searchKey.contains($0) }), let match = Self.match(entry, words) else { continue }
            total += 1
            if buckets[match.rawValue].count < limit { buckets[match.rawValue].append(index) }
        }
        var rows: [GlobalSearchRow] = []
        rows.reserveCapacity(min(limit, total))
        for match in GlobalSearchMatch.allCases {
            for index in buckets[match.rawValue] {
                guard rows.count < limit else { break }
                let entry = entries[index]
                rows.append(GlobalSearchRow(reading: entry.reading, word: entry.word, note: entry.note, origin: entry.origin, match: match))
            }
        }
        return GlobalSearchResult(rows: rows, total: total)
    }

    /// 1 行の合い方 (キーワードのうち、いちばん弱いもの)。どれかのキーワードがどこにも無ければ nil。
    private static func match(_ entry: Entry, _ words: [String]) -> GlobalSearchMatch? {
        var weakest = GlobalSearchMatch.exact
        for word in words {
            let match: GlobalSearchMatch
            if entry.readingNorm == word || entry.wordNorm == word { match = .exact }
            else if entry.readingNorm.hasPrefix(word) || entry.wordNorm.hasPrefix(word) { match = .prefix }
            else if entry.readingNorm.contains(word) || entry.wordNorm.contains(word) { match = .contains }
            else if entry.noteNorm.contains(word) { match = .note }
            else { return nil }   // searchKey で絞った後なので、ふつうは来ない
            weakest = max(weakest, match)
        }
        return weakest
    }
}

/// 「すべての辞書から探す…」の画面に出す文。
public enum GlobalSearch {
    /// 一覧の下に出す件数の文 (読み上げにも使う)。検索の文字が空なら案内。
    public static func summary(_ result: GlobalSearchResult, query: String) -> String {
        if RowList<UserEntry>.keywords(query).isEmpty {
            return "読み・語を入れると、ユーザー辞書・専門用語集 (すべての分野)・除外した語・学習した語をまとめて探します。"
        }
        if result.total == 0 { return "見つかりません" }
        if result.more > 0 { return "\(result.total) 件のうち上から \(result.rows.count) 件 (さらに \(result.more) 件。語を足すと絞れます)" }
        return "\(result.total) 件"
    }

    /// 「読めなかったので探していないもの」の文。無ければ nil。domains は読めなかった専門用語集の分野の名前。
    /// ユーザー辞書は、読めなくても空の一覧が返り、理由が userProblem に入る (NativeDictionary.userProblem)。
    /// 使っている途中で読めなくなったときは、前に読めた語が残っていてそれを探すので、ここには出さない (理由はユーザー辞書のタブに出る)。
    public static func unreadableNotice(user: [UserEntry]?, userProblem: String?, learned: [LearnedWord]?, domains: [String]) -> String? {
        var names: [String] = []
        if user == nil || (user?.isEmpty == true && userProblem != nil) { names.append("ユーザー辞書") }
        if learned == nil { names.append("学習した語") }
        names += domains.map { "専門用語集「\($0)」" }
        return names.isEmpty ? nil : "読めなかったので探していないもの: \(names.joined(separator: "、"))"
    }

    /// 読みの列に出す文字 (学習した語は読みが無いので「—」)。
    public static func readingText(_ row: GlobalSearchRow) -> String {
        row.reading.isEmpty ? "—" : row.reading
    }
}
