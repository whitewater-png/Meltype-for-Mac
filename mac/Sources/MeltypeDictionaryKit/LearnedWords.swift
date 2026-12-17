// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 学習した語 (languages.json の 1 語)。打った英字を、英字のまま (english) / かなにする と覚えた語。
/// active は今効いているか (よく使う日本語に見える語は、2 回目を待ってから効く)。
public struct LearnedWord: Hashable {
    public let word: String
    public let english: Bool
    public let count: Int
    /// 最後に使った時刻。読めなかったとき・既定値 (0001 年) のときは distantPast (画面では「不明」)。
    public let used: Date
    public let active: Bool

    public init(word: String, english: Bool, count: Int, used: Date, active: Bool) {
        self.word = word
        self.english = english
        self.count = count
        self.used = used
        self.active = active
    }
}

/// 学習した語の操作 (本物は NativeDictionary。--self-test は偽物でも確かめる)。理由の文字列は、だめなときだけ (画面にそのまま出す)。
public protocol LearnedWordOperations: AnyObject {
    /// 学習した語 (新しく使った順)。取れなければ nil。
    func learnedWords() -> [LearnedWord]?
    /// 学習した語の版 (IME が覚えた・消したときも変わる)。取れなければ -1。
    func learnedVersion() -> Int32
    /// 足してよいか・直してよいか (保存はしない)。except は編集中の元の語。
    func checkLearned(_ word: String, except: String?) -> String?
    /// 足す (oldWord が nil) か直す。手で足した語・直した語は、2 回目を待たずにすぐ効く。
    func setLearned(_ word: String, english: Bool, oldWord: String?) -> String?
    func removeLearned(_ words: [String]) -> String?
}

extension FfiFormat {
    /// 「語\tE|J\t回数\t最後に使った時刻 (ISO 8601)\t有効なら 1」の行 → 学習した語。欄が足りない・扱いが E/J でない・回数が数でない行は飛ばす。
    /// 時刻だけ読めない行は残す (その語を消せるように)。
    public static func parseLearnedWords(_ text: String) -> [LearnedWord] {
        text.split(separator: "\n", omittingEmptySubsequences: true).compactMap { line in
            let parts = line.split(separator: "\t", omittingEmptySubsequences: false)
            guard parts.count >= 5, !parts[0].isEmpty, parts[1] == "E" || parts[1] == "J", let count = Int(parts[2]) else { return nil }
            return LearnedWord(word: String(parts[0]), english: parts[1] == "E", count: count,
                               used: parseIsoDate(String(parts[3])) ?? .distantPast, active: parts[4] == "1")
        }
    }

    /// 消す語を 1 行 1 語にする。
    public static func formatWords(_ words: [String]) -> String {
        words.joined(separator: "\n")
    }

    /// C# の DateTime.ToString("o") (例 2026-10-12T03:04:05.1234567Z・2026-10-12T12:04:05.1234567+09:00) を読む。
    /// 一覧の行ごとに呼ぶ (多いと数千行) ので、Formatter は作らず手で分ける。小数の秒は何桁でもよい。時差が無ければ UTC とみなす。
    /// 年が 1 以下 (C# の既定値 0001-01-01) は「使った日が無い」として nil (画面では「不明」)。形が違えば nil。
    public static func parseIsoDate(_ text: String) -> Date? {
        let s = Array(text.trimmingCharacters(in: .whitespaces).utf8)
        guard s.count >= 19, s[4] == UInt8(ascii: "-"), s[7] == UInt8(ascii: "-"), s[10] == UInt8(ascii: "T"),
              s[13] == UInt8(ascii: ":"), s[16] == UInt8(ascii: ":") else { return nil }
        func number(_ start: Int, _ length: Int) -> Int? {
            var value = 0
            for index in start..<(start + length) {
                let byte = s[index]
                guard byte >= UInt8(ascii: "0"), byte <= UInt8(ascii: "9") else { return nil }
                value = value * 10 + Int(byte - UInt8(ascii: "0"))
            }
            return value
        }
        guard let year = number(0, 4), let month = number(5, 2), let day = number(8, 2),
              let hour = number(11, 2), let minute = number(14, 2), let second = number(17, 2),
              year > 1, (1...12).contains(month), day >= 1, day <= daysInMonth(year, month),
              hour < 24, minute < 60, second < 60 else { return nil }
        var index = 19
        var fraction = 0.0
        if index < s.count, s[index] == UInt8(ascii: ".") {
            index += 1
            var scale = 0.1
            let start = index
            while index < s.count, s[index] >= UInt8(ascii: "0"), s[index] <= UInt8(ascii: "9") {
                fraction += Double(s[index] - UInt8(ascii: "0")) * scale
                scale /= 10
                index += 1
            }
            guard index > start else { return nil }
        }
        var offset = 0
        if index < s.count {
            let sign = s[index]
            if sign == UInt8(ascii: "Z"), index + 1 == s.count {
                offset = 0
            } else if sign == UInt8(ascii: "+") || sign == UInt8(ascii: "-"), s.count == index + 6, s[index + 3] == UInt8(ascii: ":"),
                      let hours = number(index + 1, 2), let minutes = number(index + 4, 2), hours < 24, minutes < 60 {
                offset = (hours * 3600 + minutes * 60) * (sign == UInt8(ascii: "-") ? -1 : 1)
            } else {
                return nil
            }
        }
        let seconds = daysFromCivil(year, month, day) * 86_400 + hour * 3600 + minute * 60 + second - offset
        return Date(timeIntervalSince1970: Double(seconds) + fraction)
    }

    private static func daysInMonth(_ year: Int, _ month: Int) -> Int {
        switch month {
        case 2: return (year % 4 == 0 && year % 100 != 0) || year % 400 == 0 ? 29 : 28
        case 4, 6, 9, 11: return 30
        default: return 31
        }
    }

    /// 1970-01-01 からの日数 (グレゴリオ暦。H. Hinnant の days_from_civil)。
    private static func daysFromCivil(_ year: Int, _ month: Int, _ day: Int) -> Int {
        let y = month <= 2 ? year - 1 : year
        let era = (y >= 0 ? y : y - 399) / 400
        let yearOfEra = y - era * 400
        let dayOfYear = (153 * ((month + 9) % 12) + 2) / 5 + day - 1
        let dayOfEra = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear
        return era * 146_097 + dayOfEra - 719_468
    }
}

/// 学習した語の一覧の並べ替えの列。
public enum LearnedSortColumn: String, CaseIterable {
    case word, english, count, used, state
}

/// 学習した語の一覧の、扱いでの絞り込み (画面のポップアップの並び。rawValue はポップアップの位置)。
/// 「英字のまま」「かなにする」は扱いの列で分ける (2 回目を待っている語も含む)。「2 回目を待っている語」は、まだ効いていない語 (本体で 2 回目を待つのは英字の語だけ。LanguageMemory.NeedsTwice)。
public enum LearnedFilter: Int, CaseIterable {
    case all = 0, english, kana, waiting

    /// ポップアップに出す名前 (専門用語集の「すべての語」「使う語だけ」と同じ言い方)。
    public var title: String {
        switch self {
        case .all: return "すべての語"
        case .english: return "英字のままの語だけ"
        case .kana: return "かなにする語だけ"
        case .waiting: return "2 回目を待っている語だけ"
        }
    }

    public func includes(_ word: LearnedWord) -> Bool {
        switch self {
        case .all: return true
        case .english: return word.english
        case .kana: return !word.english
        case .waiting: return !word.active
        }
    }
}

/// 選んだ複数の語の扱い (英字のまま / かなにする) を、まとめて切り替える。学習データの形式は変えず、1 語ずつ setLearned を呼ぶだけ。
public enum LearnedBulk {
    /// 実際に直す語 (もうその扱いになっている語は触らない。回数・状態をそのままにするため)。順は words のまま。
    public static func wordsToSwitch(_ words: [LearnedWord], english: Bool) -> [String] {
        words.filter { $0.english != english }.map(\.word)
    }

    /// words を english の扱いに直す (同じ語のまま扱いだけを変える。本体は最後に使った日を残し、回数は 2 から数え直して、すぐ効かせる)。
    /// 1 語がだめでも残りは続ける。直せた語と、直せなかった語とその理由を返す。
    public static func switchKind(_ words: [String], english: Bool, operations: LearnedWordOperations) -> (changed: [String], failures: [(word: String, reason: String)]) {
        var changed: [String] = []
        var failures: [(word: String, reason: String)] = []
        for word in words {
            if let reason = operations.setLearned(word, english: english, oldWord: word) {
                failures.append((word: word, reason: reason))
            } else {
                changed.append(word)
            }
        }
        return (changed, failures)
    }
}

/// 学習した語の一覧: 全部の行と、検索・絞り込み・並べ替えをした見える行 (語は数百〜数千なので、毎回並べ直してよい)。
/// 検索のためにそろえた語 (SearchText) は、全部の行を入れ替えたとき (replace) だけ作り直す。前は検索の 1 文字ごとに全語をそろえ直していた (要件 110)。
public final class LearnedWordList {
    public private(set) var all: [LearnedWord] = []
    public private(set) var visible: [LearnedWord] = []
    /// 検索の文字 (語に含まれる行だけを見せる。大文字・全角は SearchText でそろえる)。
    public var query = ""
    /// 扱いでの絞り込み (画面のポップアップ)。
    public var filter: LearnedFilter = .all
    public var column: LearnedSortColumn
    public var ascending: Bool
    /// all と同じ並びの、検索用にそろえた語 (replace で作る)。
    private var normalizedWords: [String] = []

    public init(column: LearnedSortColumn = .used, ascending: Bool = false) {
        self.column = column
        self.ascending = ascending
    }

    public func replace(_ rows: [LearnedWord]) {
        all = rows
        normalizedWords = Self.searchWords(rows)
        apply()
    }

    public func apply() {
        let indices = Self.matchingIndices(searchWords: normalizedWords, rows: all, query: query, filter: filter)
        visible = Self.sorted(indices.map { all[$0] }, column: column, ascending: ascending)
    }

    // ---- 純粋な関数 (self-test で、前の計算と同じ結果になることを確かめる) ----

    /// 検索用にそろえた語 (rows と同じ並び)。
    public static func searchWords(_ rows: [LearnedWord]) -> [String] {
        rows.map { SearchText.normalize($0.word) }
    }

    /// 絞り込み (filter) と検索 (query を SearchText でそろえ、前後の空白を除いた文字を含む) に合う行の番号 (rows の順のまま)。
    /// searchWords は searchWords(rows) で作ったもの (長さが違えば、足りない行は検索に合わない扱い)。
    public static func matchingIndices(searchWords: [String], rows: [LearnedWord], query: String, filter: LearnedFilter) -> [Int] {
        let needle = SearchText.normalize(query).trimmingCharacters(in: .whitespacesAndNewlines)
        return rows.indices.filter { index in
            guard filter.includes(rows[index]) else { return false }
            if needle.isEmpty { return true }
            return index < searchWords.count && searchWords[index].contains(needle)
        }
    }

    /// 並べ替え (列が同じなら新しく使った順、それも同じなら語の順。並べ替えても順が揺れないように)。
    public static func sorted(_ rows: [LearnedWord], column: LearnedSortColumn, ascending: Bool) -> [LearnedWord] {
        rows.sorted { a, b in
            let order: Bool?
            switch column {
            case .word: order = a.word == b.word ? nil : a.word < b.word
            case .english: order = a.english == b.english ? nil : a.english && !b.english   // 英字が先
            case .count: order = a.count == b.count ? nil : a.count < b.count
            case .used: order = a.used == b.used ? nil : a.used < b.used
            case .state: order = a.active == b.active ? nil : a.active && !b.active        // 有効が先
            }
            guard let order else { return a.used != b.used ? a.used > b.used : a.word < b.word }
            return ascending ? order : !order
        }
    }
}
