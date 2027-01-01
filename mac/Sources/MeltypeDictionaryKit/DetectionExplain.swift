// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// 判定の強さ (C# の DetectionLevel の並びと同じ。meltype_explain_detection の level 引数はこの rawValue)。
public enum DetectionStrength: Int32, CaseIterable {
    case aggressive = 0
    case balanced
    case conservative
    case manual

    /// 設定 (config.json) での名前 (meltype_settings_get の DetectionLevel の値)。
    public var settingName: String {
        switch self {
        case .aggressive: return "Aggressive"
        case .balanced: return "Balanced"
        case .conservative: return "Conservative"
        case .manual: return "Manual"
        }
    }

    /// 設定の画面の選択肢の名前と同じ呼び方 (画面でどれのことか分かるように)。
    public var label: String {
        switch self {
        case .aggressive: return "積極的"
        case .balanced: return "標準"
        case .conservative: return "慎重"
        case .manual: return "手動"
        }
    }

    public init?(settingName: String) {
        guard let found = Self.allCases.first(where: { $0.settingName == settingName }) else { return nil }
        self = found
    }
}

/// 「判定を調べる」の操作 (本物は NativeDictionary。--self-test は偽物でも確かめる)。
public protocol DetectionExplainOperations: AnyObject {
    /// 打ったローマ字の区間分けと、条件を 1 つ変えたときの結果 (TSV。DetectionExplanation.parse が読む)。取れなければ nil。
    /// ローマ字入力としてだけ調べる (かな入力の判定は調べられない)。学習 (languages.json) は読むだけで変えない。メインスレッド専用。
    func explainDetection(typed: String, before: String, after: String, level: DetectionStrength) -> String?
}

/// 区間 1 つ (英語なら打った英字、日本語ならかな)。
public struct DetectionSegment: Hashable {
    public let isEnglish: Bool
    public let text: String

    public init(isEnglish: Bool, text: String) {
        self.isEnglish = isEnglish
        self.text = text
    }
}

/// 条件を 1 つだけ変えて判定し直した結果。
public struct DetectionVariant: Hashable {
    public let name: String
    public let segments: [DetectionSegment]
    public let changed: Bool

    public init(name: String, segments: [DetectionSegment], changed: Bool) {
        self.name = name
        self.segments = segments
        self.changed = changed
    }
}

/// 行の中の一続きの文字と、その見た目の種類 (画面が色を付ける。英語は [ ] ごと 1 つ)。
public struct ExplainRun: Hashable {
    public enum Style: Hashable {
        /// 見出し・矢印・区間の間の空白など (ふつうの色)。
        case plain
        /// 英語の区間 (アクセントカラーの背景)。text は「[英字]」。
        case english
        /// 日本語の区間 (灰色)。
        case japanese
    }

    public let text: String
    public let style: Style

    public init(_ text: String, _ style: Style = .plain) {
        self.text = text
        self.style = style
    }
}

/// 画面の 1 行。removableWord があれば、行の右に「この語を消す」を出す (「学習した語」の画面と同じ削除操作)。
public struct ExplainLine: Hashable {
    public let text: String
    public let removableWord: String?
    /// 学習した語の行が多いとき、先頭の 10 件より後ろは折りたたむ (画面が「残りを表示」で開く)。
    public let foldable: Bool
    /// 色を付けて出すための区切り。つなげると text と同じ文字になる (読み上げ・選んでコピーする文は text のまま = 英語は [ ] で囲む)。
    public let runs: [ExplainRun]

    public init(_ text: String, removableWord: String? = nil, foldable: Bool = false, runs: [ExplainRun]? = nil) {
        self.text = text
        self.removableWord = removableWord
        self.foldable = foldable
        self.runs = runs ?? [ExplainRun(text)]
    }

    /// 見出し (prefix) + 区間 (+ 後ろの添え書き suffix) の行。text は prefix + DetectionExplanation.render(segments) + suffix。
    init(prefix: String, segments: [DetectionSegment], removableWord: String? = nil, foldable: Bool = false, suffix: String? = nil) {
        var runs = [ExplainRun(prefix)] + DetectionExplanation.renderRuns(segments)
        if let suffix { runs.append(ExplainRun(suffix)) }
        self.init(runs.map(\.text).joined(), removableWord: removableWord, foldable: foldable, runs: runs)
    }
}

/// 「判定を調べる」の結果の区間を、学習した語に足して直す操作 (画面の「区間を直す」の 1 項目)。
/// 英語の区間 → 打った英字を「かなにする」、日本語の区間 → その区間の打った英字を「英字のまま」で、学習した語に足す。
public struct SegmentFix: Hashable {
    /// 学習した語に渡す語 (小文字の英字)。
    public let word: String
    /// true = 英字のまま覚える、false = かなにする。
    public let english: Bool
    /// もう学習した語にあるとき、その語 (setLearned の oldWord。足すのでなく、向きを直す)。無ければ nil。
    public let oldWord: String?
    /// 今の区間の見え方 (日本語の区間ならかな、英語の区間なら打った英字)。
    public let shown: String

    public init(word: String, english: Bool, oldWord: String?, shown: String) {
        self.word = word
        self.english = english
        self.oldWord = oldWord
        self.shown = shown
    }

    /// メニューの項目の文字。
    public var title: String {
        english ? "「\(word)」(\(shown)) を英字のまま覚える" : "「\(word)」をかなにする"
    }

    /// 足した・直したあとに出す 1 行 (「学習した語」の画面の言い方に合わせる)。
    public var doneMessage: String {
        let kind = english ? "英字のまま" : "かなにする"
        return oldWord == nil ? "「\(word)」を「\(kind)」で学習した語に追加しました" : "学習した語「\(word)」を「\(kind)」に直しました"
    }
}

/// meltype_explain_detection の結果。
/// 形は「segments Tab 区間」「variant Tab 条件 Tab 区間 Tab 変わったなら 1」「memory-pending Tab 語」「spellchecker-effect Tab 向き」
/// (区間は EN:英字 と JA:かな を | でつなぐ)。
public struct DetectionExplanation: Equatable {
    public let segments: [DetectionSegment]
    public let variants: [DetectionVariant]
    /// 学習したが 2 回目待ちで、まだ効いていない語。
    public let pending: [String]
    /// 「Mac のスペルチェッカーを使わない」(spellchecker-off) で区間が変わったときの向き (Core の SpellCheckerEffect: more-english・less-english・split)。
    /// 変わらない・試していないときは nil。
    public let spellCheckerEffect: String?

    public init(segments: [DetectionSegment], variants: [DetectionVariant], pending: [String], spellCheckerEffect: String? = nil) {
        self.segments = segments
        self.variants = variants
        self.pending = pending
        self.spellCheckerEffect = spellCheckerEffect
    }

    /// スペルチェッカーの代わりに同梱の英単語表で判定し直す条件の名前 (Core の DictionaryManagement.SpellCheckerOff と同じ)。
    static let spellCheckerOff = "spellchecker-off"

    /// spellchecker-off で区間が変わった向き → 行の後ろに添える理由 (知らない向きは nil = 添えない)。
    /// 向きは英語の区間の英字の数で決まる (Core が語ごとの原因を調べないので、ここも結果の違いの向きだけを言う)。
    static func spellCheckerNote(_ effect: String) -> String? {
        switch effect {
        case "more-english": return "Mac のスペルチェッカーが英単語と答えたため、今の結果は英字が多くなっています"
        case "less-english": return "Mac のスペルチェッカーが英単語と答えなかったため、今の結果は英字が少なくなっています"
        case "split": return "Mac のスペルチェッカーの答えで、今の結果の区切り方が変わっています"
        default: return nil
        }
    }

    /// 読めなければ (segments の行が無い) nil。知らない行・欄が足りない行は飛ばす (本体が新しくなって行が増えても読める)。
    public static func parse(_ text: String) -> DetectionExplanation? {
        var segments: [DetectionSegment]?
        var variants: [DetectionVariant] = []
        var pending: [String] = []
        var spellCheckerEffect: String?
        for line in text.split(separator: "\n", omittingEmptySubsequences: true) {
            let fields = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            switch fields.first {
            case "segments" where fields.count >= 2:
                segments = parseSegments(fields[1])
            case "variant" where fields.count >= 4 && !fields[1].isEmpty:
                variants.append(DetectionVariant(name: fields[1], segments: parseSegments(fields[2]), changed: fields[3] == "1"))
            case "memory-pending" where fields.count >= 2 && !fields[1].isEmpty:
                pending.append(fields[1])
            case "spellchecker-effect" where fields.count >= 2 && !fields[1].isEmpty:
                spellCheckerEffect = fields[1]
            default:
                break
            }
        }
        // 打った文字が空のとき、本体は「segments」の行だけを返す (欄は空)
        if segments == nil, text.hasPrefix("segments") { segments = [] }
        guard let segments else { return nil }
        return DetectionExplanation(segments: segments, variants: variants, pending: pending, spellCheckerEffect: spellCheckerEffect)
    }

    /// 「EN:api|JA:をつかう」→ 区間。| は打った英字にも入りうるので、EN: / JA: で始まらない断片は前の区間に続ける。
    static func parseSegments(_ text: String) -> [DetectionSegment] {
        var result: [DetectionSegment] = []
        for piece in text.split(separator: "|", omittingEmptySubsequences: false).map(String.init) {
            if piece.hasPrefix("EN:") {
                result.append(DetectionSegment(isEnglish: true, text: String(piece.dropFirst(3))))
            } else if piece.hasPrefix("JA:") {
                result.append(DetectionSegment(isEnglish: false, text: String(piece.dropFirst(3))))
            } else if let last = result.popLast() {
                result.append(DetectionSegment(isEnglish: last.isEnglish, text: last.text + "|" + piece))
            }
        }
        return result
    }

    /// 区間を 1 行の文にする: 英語は [ ] で囲み、区間の間は空白をあける (きょうは [sushi] です)。日本語だけなら空白は入らない。
    public static func render(_ segments: [DetectionSegment]) -> String {
        renderRuns(segments).map(\.text).joined()
    }

    /// render と同じ文を、区間ごとの見た目の種類に分けたもの (つなげると render と同じ)。
    public static func renderRuns(_ segments: [DetectionSegment]) -> [ExplainRun] {
        guard !segments.isEmpty else { return [ExplainRun("(なし)")] }
        var runs: [ExplainRun] = []
        for (index, segment) in segments.enumerated() {
            if index > 0 { runs.append(ExplainRun(" ")) }
            runs.append(segment.isEnglish ? ExplainRun("[\(segment.text)]", .english) : ExplainRun(segment.text, .japanese))
        }
        return runs
    }

    /// 学習した語を外す行を、折りたたまずに出す件数 (これより多い分は foldable)。
    public static let visibleWordRows = 10

    /// 条件の名前 → 画面の言い方 (知らない名前は nil = 出さない)。
    static func describe(_ name: String) -> String? {
        switch name {
        case "memory-off": return "学習した語をすべて外す"
        case "before-english": return "前の文字が英語"
        case "before-japanese": return "前の文字が日本語"
        case "before-none": return "前の文字が無い"
        case "after-english": return "後ろの文字が英語"
        case "after-none": return "後ろの文字が無い"
        case Self.spellCheckerOff: return "Mac のスペルチェッカーを使わない"
        default:
            if name.hasPrefix("memory-without:") { return "学習した語「\(name.dropFirst("memory-without:".count))」を外す" }
            if name.hasPrefix("level:"), let strength = DetectionStrength(settingName: String(name.dropFirst("level:".count))) {
                return "判定の強さを「\(strength.label)」に"
            }
            return nil
        }
    }

    /// 画面に出す行 (固定幅の文字で出す)。学習した語を外して結果が変わった行には、その語を消すボタン用の語を付ける。
    /// 語を外しても変わらない行は出さない (区間に含まれるだけで、効いていない語なので)。
    public var lines: [ExplainLine] {
        var result = [ExplainLine(prefix: "結果 (確定前の区間分け): ", segments: segments)]
        if !segments.isEmpty {
            result.append(ExplainLine("1 つだけ条件を変えた場合:"))
            var any = false
            var wordRows = 0
            for variant in variants {
                guard let label = Self.describe(variant.name) else { continue }
                let isWord = variant.name.hasPrefix("memory-without:")
                if isWord && !variant.changed { continue }
                any = true
                if isWord { wordRows += 1 }
                let word = isWord ? String(variant.name.dropFirst("memory-without:".count)) : nil
                let foldable = isWord && wordRows > Self.visibleWordRows
                if variant.changed {
                    // スペルチェッカーを使わずに変わったなら、今の結果がスペルチェッカーの答えによることを、同じ行の後ろに添える
                    let note = variant.name == Self.spellCheckerOff ? spellCheckerEffect.flatMap(Self.spellCheckerNote) : nil
                    result.append(ExplainLine(prefix: "  \(label) → ", segments: variant.segments, removableWord: word, foldable: foldable,
                                              suffix: note.map { "  (\($0))" }))
                } else {
                    result.append(ExplainLine("  \(label) → 変わりません", removableWord: word, foldable: foldable))
                }
            }
            if !any { result.append(ExplainLine("  (試せる条件がありません)")) }
        }
        if !pending.isEmpty {
            result.append(ExplainLine("まだ効いていない学習 (もう一度英字にすると効きます): " + pending.map { "「\($0)」" }.joined(separator: " ")))
        }
        return result
    }

    /// 学習した語に渡せる語の長さの上限 (Core の WordList.MaxWordLength と同じ。超える語は本体が断るので、項目を出さない)。
    public static let maxLearnedWordLength = 64

    /// 結果の区間 (segments) を直す項目 (区間の順。出せる区間が無ければ空)。typed は調べた打った文字、learned は今の学習した語。
    /// - 英語の区間: 打った英字 (小文字にする) を「かなにする」。
    /// - 日本語の区間: 本体はかなしか返さないので、英語の区間の位置を打った文字の中で決めて、その間の英字を「英字のまま」にする。
    ///   位置が 1 通りに決まらない・日本語の区間が続く・打った文字と合わないときは、日本語の区間には出さない (違う語を覚えさせないため)。
    /// - 語は英字 (a〜z) だけで 2〜64 文字 (学習した語の決まり)。同じ語が英語と日本語の両方の区間にあれば、どちらも出さない (どちらにすべきか決まらない)。
    /// - もう学習した語にある語は oldWord を付ける (足すと「もう一覧にあります」で断られるので、向きを直す)。
    public func fixes(typed: String, learned: [String]) -> [SegmentFix] {
        let texts = Self.typedTexts(of: segments, typed: typed)
        let existing = Set(learned.map { $0.lowercased() })
        var candidates: [SegmentFix] = []
        for (segment, text) in zip(segments, texts) {
            guard let word = text?.lowercased(), Self.isLearnableWord(word) else { continue }
            let fix = SegmentFix(word: word, english: !segment.isEnglish, oldWord: existing.contains(word) ? word : nil, shown: segment.text)
            if !candidates.contains(where: { $0.word == fix.word && $0.english == fix.english }) { candidates.append(fix) }
        }
        let conflicting = Set(candidates.filter { fix in candidates.contains { $0.word == fix.word && $0.english != fix.english } }.map(\.word))
        return candidates.filter { !conflicting.contains($0.word) }
    }

    /// 学習した語にできる形か (小文字の英字だけで 2〜64 文字)。
    static func isLearnableWord(_ word: String) -> Bool {
        (2...maxLearnedWordLength).contains(word.count) && word.unicodeScalars.allSatisfy { $0.value >= 0x61 && $0.value <= 0x7A }
    }

    /// 区間ごとの打った文字。英語の区間はその英字のまま、日本語の区間は前後の英語の区間の間の英字。
    /// 英語の区間の置き方が 1 通りに決まらない・打った文字と合わないときは、日本語の区間を全部 nil にする。続いた日本語の区間も nil。
    static func typedTexts(of segments: [DetectionSegment], typed: String) -> [String?] {
        let chars = Array(typed)
        var result: [String?] = segments.map { $0.isEnglish ? $0.text : nil }
        let reversed = segments.reversed().map { DetectionSegment(isEnglish: $0.isEnglish, text: String($0.text.reversed())) }
        guard let left = englishStarts(segments, chars), let right = englishStarts(reversed, Array(chars.reversed())) else { return result }
        // 後ろから決めた置き方を、前からの位置に戻す (後ろからの始まり + 英字の長さ = 前からの終わり)
        var mirrored = Array(repeating: -1, count: segments.count)
        for (offset, start) in right.enumerated() where start >= 0 {
            let index = segments.count - 1 - offset
            mirrored[index] = chars.count - start - Array(segments[index].text).count
        }
        guard left == mirrored else { return result }
        // 日本語の区間は、前の英語の区間の終わり (無ければ先頭) から、次の英語の区間の始まり (無ければ末尾) まで
        var index = 0
        while index < segments.count {
            guard !segments[index].isEnglish else { index += 1; continue }
            var end = index
            while end + 1 < segments.count, !segments[end + 1].isEnglish { end += 1 }
            if end == index {
                let from = index == 0 ? 0 : left[index - 1] + Array(segments[index - 1].text).count
                let to = index + 1 < segments.count ? left[index + 1] : chars.count
                if from < to { result[index] = String(chars[from..<to]) }
            }
            index = end + 1
        }
        return result
    }

    /// 英語の区間の、打った文字の中での始まり (前から一番早い置き方。日本語の区間は -1)。日本語の区間は 1 文字以上を取り、
    /// 英語の区間どうしが隣り合うときは間をあけない。置けなければ nil。前からも後ろからも同じ置き方になれば、置き方は 1 通り。
    private static func englishStarts(_ segments: [DetectionSegment], _ chars: [Character]) -> [Int]? {
        var starts = Array(repeating: -1, count: segments.count)
        var position = 0
        var gap = 0   // 直前に続いた日本語の区間の数 (それぞれ 1 文字以上)
        for (index, segment) in segments.enumerated() {
            guard segment.isEnglish else { gap += 1; continue }
            let word = Array(segment.text)
            guard !word.isEmpty else { return nil }
            var match: Int?
            var start = position + gap
            while start + word.count <= chars.count {
                if Array(chars[start..<(start + word.count)]) == word { match = start; break }
                if gap == 0 { break }   // 前が英語 (か先頭) なら、すぐ続いていないと合わない
                start += 1
            }
            guard let found = match else { return nil }
            starts[index] = found
            position = found + word.count
            gap = 0
        }
        return chars.count - position >= gap && (gap > 0 || position == chars.count) ? starts : nil
    }

    /// lines を 1 つの文にしたもの (--self-test・VoiceOver 用)。ボタンのある行には [この語を消す] を付ける。
    public var displayText: String {
        lines.map { $0.removableWord == nil ? $0.text : $0.text + "   [この語を消す]" }.joined(separator: "\n")
    }
}

/// 「判定を調べる」の、画面の外のきまり (--self-test で確かめる)。
public enum DetectionExplainInput {
    /// 前後の文字は IME が Core に渡す長さ (キャレットの前後 20 UTF-16 単位) に合わせて切る。前は末尾、後ろは先頭。
    public static let contextLength = 20

    /// 画面の下の案内。english.txt の読み直しの時期は、コードで確かめた事実 (Core の CompositionDetector.CreateDefault は
    /// MeltypeSession.CreateDefault = 入力欄ごとの入力のセッションを作るときに 1 回だけ辞書ファイルを読む。IME の InputController.init が作る。
    /// この画面の判定器も最初に調べるときに 1 回読む) のとおりに書く。
    public static let guidance =
        "ここに出るのは確定する前の区間分けです。確定のしかた (Space / Enter) や、確定したあとの自動の直しで変わることがあります。"
        + "「前の文字」が空のときは、入力欄の直前に何も無いときの判定です (IME は、自分が直前に確定した文字の向きを引き継ぐので、続けて打つと違う答えになることがあります)。"
        + "結果の右の「区間を直す」から、区間の語を「英字のまま」か「かなにする」で学習した語に足して、その場で判定し直せます。"
        + "英語にしたい語は『学習した語』に足すか、データフォルダの dictionaries/english.txt (固有名詞は propernouns.txt) に書きます (ユーザー辞書と専門用語集は日英の判定には効きません)。"
        + "english.txt・propernouns.txt は、IME が入力のセッションを作るとき (アプリや入力欄ごと。作り直しは macOS 任せ) に読み込むので、"
        + "直したあとは、Meltype を入れ直すかログインし直すまで、開いたままの入力欄に反映されないことがあります。"
        + "この画面は「Meltype 辞書」を開き直すと反映されます。"

    /// かな入力の設定が ON のときに結果欄の上に出す 1 行 (この画面の判定はローマ字入力だけ)。
    public static let kanaNotice = "かな入力の判定はこの画面では調べられません (ローマ字入力として調べています)"

    /// 打つローマ字に空白が入っていたときの理由 (入っていなければ nil)。Space は変換のキーなので、区間分けには現れない。
    public static func problem(typed: String) -> String? {
        typed.contains { $0.isWhitespace } ? "空白は打てません (Space は変換のキーです)" : nil
    }
    public static func clipBefore(_ text: String) -> String { clip(text, tail: true) }
    public static func clipAfter(_ text: String) -> String { clip(text, tail: false) }

    private static func clip(_ text: String, tail: Bool) -> String {
        // 改行は文脈にならない (次の行・前の行は別の文) ので、そのまま渡す。長さは UTF-16 で数え、文字の途中では切らない。
        var units = 0
        var kept: [Character] = []
        for character in (tail ? Array(text.reversed()) : Array(text)) {
            let size = String(character).utf16.count
            if units + size > contextLength { break }
            units += size
            kept.append(character)
        }
        return String(tail ? kept.reversed() : kept)
    }
}
