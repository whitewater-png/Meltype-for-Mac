// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 自前の候補一覧 (要件 173) の純粋な計算。どの窓を出すか・見えている 1 行目と選択・番号・ホイール・大きさ・置き場所。
/// 窓も画面も設定も直接は見ない (`Meltype --self-test` で確かめる)。
enum OwnCandidateList {
    /// 隠し設定のキー。値が無ければ ON (第 3 段)。`defaults write io.github.yksr-melt.inputmethod.Meltype MeltypeOwnCandidateList -bool false` で macOS の窓に戻る。
    /// 読むのは変換ボックスを開いた最初の表示のとき (InputController.updateCandidates)。
    static let defaultsKey = "MeltypeOwnCandidateList"

    static let rowHeight: CGFloat = 22
    static let inset: CGFloat = 4
    /// 番号の欄の幅 (変換の一覧)。
    static let numberGutter: CGFloat = 18
    /// 番号の無い一覧 (予測) の、文字の左の余白。
    static let plainLeading: CGFloat = 6
    static let trailing: CGFloat = 8
    static let minWidth: CGFloat = 80
    static let maxWidth: CGFloat = 400

    /// 行の寸法 (要件 190)。classic は上の値のまま。窓 (OwnCandidatePanel) は ice で描く。
    struct Metrics: Equatable {
        var rowHeight: CGFloat
        var numberGutter: CGFloat

        static let classic = Metrics(rowHeight: OwnCandidateList.rowHeight, numberGutter: OwnCandidateList.numberGutter)
        static let ice = Metrics(rowHeight: 25, numberGutter: 20)
    }

    static func isEnabled(read: (String) -> Bool? = { UserDefaults.standard.object(forKey: $0) == nil ? nil : UserDefaults.standard.bool(forKey: $0) }) -> Bool {
        read(defaultsKey) ?? true
    }

    // ---- いつ隠すか・誰のものか ----

    /// アプリが前に出た知らせで隠すか。持ち主の入力欄のアプリの知らせは、遅れて届いたものなので隠さない (出したばかりの一覧を消さない)。
    /// どちらかのアプリが分からなければ隠す (残すより安全な方)。
    static func hidesOnActivation(activated: String?, owner: String?) -> Bool {
        guard let activated, let owner else { return true }
        return activated != owner
    }

    /// 一覧の持ち主 (出した入力欄)。前の入力欄の後始末が、次の入力欄の一覧を消さないために覚える。
    struct Ownership {
        private(set) var owner: ObjectIdentifier?

        /// next が出す。前の持ち主の一覧を隠す必要があれば true。
        mutating func adopt(_ next: ObjectIdentifier) -> Bool {
            defer { owner = next }
            return owner != next
        }

        /// requester のものか (中身を読める・隠せる)。
        func owns(_ requester: ObjectIdentifier) -> Bool { owner == requester }
    }

    // ---- どの窓を出すか ----

    enum Window: Equatable { case grid, imkPredictions, imkConversion, ownPredictions, ownConversion, none }

    /// InputController.updateCandidates の分かれ方を写したもの (self-test で全組み合わせを比べる)。OFF の経路は、この関数を使わず前のままの分岐で動く。
    static func window(own: Bool, converting: Bool, grid: Bool?, predictionCount: Int, candidateCount: Int) -> Window {
        if converting && grid == true && candidateCount > 1 { return .grid }
        if !converting && predictionCount > 0 { return own ? .ownPredictions : .imkPredictions }
        if converting && candidateCount > 1 { return own ? .ownConversion : .imkConversion }
        return .none
    }

    // ---- 見えている 1 行目と選択 ----

    struct State: Equatable {
        /// 予測の一覧か (番号を出さない)。
        var predicting: Bool
        var candidates: [String]
        /// 候補ごとの注釈 (英訳・全角・半角)。candidates と同じ順で、無い候補は nil。短ければ、足りない分は注釈なし (予測では空)。
        var notes: [String?] = []
        /// 候補ごとの意味 (要件 190)。candidates と同じ順で、無い候補は nil。並びごと nil なら、設定「候補の意味を表示」が OFF か予測で、行の中の意味も下の帯も無い。
        var meanings: [String?]? = nil
        /// 選んでいる文節 (予測では 0)。
        var clause: Int
        /// 選んでいる候補の位置。予測で Tab で入る前は -1。
        var selected: Int
        /// 1 行目に見えている候補の位置。
        var top: Int

        /// 行の右に出す注釈。無い・空・空白だけなら nil。
        func note(_ index: Int) -> String? { AnnotationContent.selectedNote(notes: notes, selectedIndex: index) }

        /// 行の中に出す意味。1 行に出すので、意味が 2 つあって改行が入るものは、空白に替えてつなぐ。無ければ nil。
        func rowMeaning(_ index: Int) -> String? {
            AnnotationContent.selectedNote(notes: meanings, selectedIndex: index)?
                .split(whereSeparator: \.isNewline).joined(separator: " ")
        }

        /// 下の帯に出す、選んでいる候補の意味。lookedUp: macOS の辞書から後で届いた意味 (Core に意味が無いときだけ使う)。無ければ nil (帯は空けておく)。
        func bandMeaning(lookedUp: String?) -> String? {
            guard meanings != nil else { return nil }
            return AnnotationContent.selectedNote(notes: meanings, selectedIndex: selected) ?? AnnotationContent.normalized(lookedUp)
        }
    }

    /// 一覧を置き直す (行の位置を聞き直す) か。出していない・候補か注釈か意味か文節が変わったとき。選択だけが動いたときは置き直さない。
    static func needsPlacement(_ previous: State?, predicting: Bool, candidates: [String], notes: [String?] = [], meanings: [String?]? = nil, clause: Int) -> Bool {
        guard let previous else { return true }
        return previous.predicting != predicting || previous.candidates != candidates || previous.notes != notes || previous.meanings != meanings
            || previous.clause != clause
    }

    /// 本体の表示を受けて、次の状態を決める。見えている 1 行目は、今の縦の一覧の数え方 (InputController.updateCandidates と CandidateListTop) と同じ:
    /// 候補が変われば先頭から、選択が大きく戻るとき (target < 前の選択 - target) は一覧を読み直して先頭から数え直す。
    /// ホイールで回した後は、次に本体の表示が来たら (キーを押したら) 選んだ行が見えるようにずらす。
    static func next(_ previous: State?, predicting: Bool, candidates: [String], notes: [String?] = [], meanings: [String?]? = nil, clause: Int, selected: Int) -> State {
        let last = candidates.count - 1
        let target = predicting ? (selected >= 0 ? min(selected, last) : -1) : min(max(selected, 0), last)
        let kept = previous.flatMap { $0.predicting == predicting && $0.candidates == candidates ? $0 : nil }
        var top = kept?.top ?? 0
        if target >= 0 {
            if target < max(kept?.selected ?? 0, 0) - target { top = 0 }
            top = CandidateListTop.after(top: top, selected: target)
        } else if (kept?.selected ?? -1) >= 0 {
            top = 0   // 予測の選択から抜けた
        }
        return State(predicting: predicting, candidates: candidates, notes: notes, meanings: meanings, clause: clause, selected: target, top: top)
    }

    struct Row: Equatable {
        /// 画面に出す番号 (1〜9)。予測では nil。
        var number: Int?
        /// 候補の位置。
        var index: Int
    }

    /// 見えている行 (上から)。番号 n の行は、いつも「1 行目 + n - 1」の候補 (本体の数字キーと同じ)。
    static func rows(_ state: State) -> [Row] {
        let count = min(state.candidates.count - state.top, CandidateListTop.visibleRows)
        guard count > 0 else { return [] }
        return (0..<count).map { Row(number: state.predicting ? nil : $0 + 1, index: state.top + $0) }
    }

    /// ホイールで rows 行ぶん回す (正は下へ)。選択は変えない。端で止まる。
    static func scrolled(_ state: State, by rows: Int) -> State {
        var next = state
        next.top = min(max(state.top + rows, 0), max(state.candidates.count - CandidateListTop.visibleRows, 0))
        return next
    }

    static func clicked(_ state: State, index: Int) -> State {
        var next = state
        next.selected = index
        return next
    }

    /// ホイールの動き (NSEvent.scrollingDeltaY) を行の数にする。precise (トラックパッド) は点の量をためて行の高さごとに 1 行、
    /// そうでない (マウスの目盛り) ものは、小さくても 1 行。
    static func wheelRows(pending: CGFloat, delta: CGFloat, precise: Bool, metrics: Metrics = .classic) -> (rows: Int, pending: CGFloat) {
        guard delta != 0 else { return (0, pending) }
        if precise {
            let total = pending - delta
            let rows = Int(total / metrics.rowHeight)
            return (rows, total - CGFloat(rows) * metrics.rowHeight)
        }
        let rows = max(1, Int(abs(delta).rounded()))
        return (delta < 0 ? rows : -rows, 0)
    }

    // ---- 行の右の注釈と色見本 (第 2 段) ----

    static let noteFont = NSFont.systemFont(ofSize: 11)
    /// 候補の文字と注釈・色見本のあいだ、注釈と色見本のあいだ。
    static let tailGap: CGFloat = 10
    static let swatchSize = NSSize(width: 20, height: 12)

    struct RGBA: Equatable {
        var red: UInt8, green: UInt8, blue: UInt8
        var alpha: UInt8 = 255
    }

    /// 候補の文字そのものが #rgb・#rrggbb・#rrggbbaa なら、その色。文の中の色・全角・ほかの桁数は nil。
    static func color(_ text: String) -> RGBA? {
        let bytes = Array(text.utf8)
        guard bytes.first == UInt8(ascii: "#"), [4, 7, 9].contains(bytes.count) else { return nil }
        var digits: [UInt8] = []
        for byte in bytes.dropFirst() {
            switch byte {
            case UInt8(ascii: "0")...UInt8(ascii: "9"): digits.append(byte - UInt8(ascii: "0"))
            case UInt8(ascii: "a")...UInt8(ascii: "f"): digits.append(byte - UInt8(ascii: "a") + 10)
            case UInt8(ascii: "A")...UInt8(ascii: "F"): digits.append(byte - UInt8(ascii: "A") + 10)
            default: return nil
            }
        }
        if digits.count == 3 { return RGBA(red: digits[0] * 17, green: digits[1] * 17, blue: digits[2] * 17) }
        func byte(_ index: Int) -> UInt8 { digits[index * 2] * 16 + digits[index * 2 + 1] }
        return RGBA(red: byte(0), green: byte(1), blue: byte(2), alpha: digits.count == 8 ? byte(3) : 255)
    }

    /// 行の右に取る幅 (候補の文字との間を含む)。注釈も色見本も無ければ 0。
    static func tailWidth(noteWidth: CGFloat?, swatch: Bool) -> CGFloat {
        (noteWidth.map { ceil($0) + tailGap } ?? 0) + (swatch ? swatchSize.width + tailGap : 0)
    }

    struct RowLayout: Equatable {
        var text: NSRect
        var meaning: NSRect?
        var note: NSRect?
        var swatch: NSRect?
    }

    /// 1 行の中の置き場所。候補の文字は左、注釈はその右、色見本はいちばん右 (右端にそろえる)。入らなければ候補の文字の方を縮める (「…」)。
    /// meaningAfter: 行の中に意味を出すときの、候補の文字の幅 (要件 190)。意味は候補の文字と注釈のあいだの残りに置き、minMeaningWidth 取れなければ置かない
    /// (候補の文字は、意味のためには縮めない)。
    static func rowLayout(_ row: NSRect, leading: CGFloat, noteWidth: CGFloat?, swatch: Bool, meaningAfter textWidth: CGFloat? = nil) -> RowLayout {
        let tail = tailWidth(noteWidth: noteWidth, swatch: swatch)
        var right = row.maxX - (tail > 0 ? trailing : 2)
        var layout = RowLayout(text: .zero)
        if swatch {
            layout.swatch = NSRect(x: right - swatchSize.width, y: row.midY - swatchSize.height / 2, width: swatchSize.width, height: swatchSize.height)
            right -= swatchSize.width + tailGap
        }
        if let noteWidth {
            let width = min(ceil(noteWidth), max(0, right - row.minX - leading))
            layout.note = NSRect(x: right - width, y: row.minY, width: width, height: row.height)
            right -= width + tailGap
        }
        layout.text = NSRect(x: row.minX + leading, y: row.minY, width: max(0, right - row.minX - leading), height: row.height)
        if let textWidth {
            let end = min(right, row.maxX - trailing)
            let start = layout.text.minX + max(ceil(textWidth), meaningColumn) + meaningGap
            if end - start >= minMeaningWidth {
                layout.meaning = NSRect(x: start, y: row.minY, width: end - start, height: row.height)
                layout.text.size.width = start - meaningGap - layout.text.minX
            }
        }
        return layout
    }

    // ---- 意味 (要件 190 の第 2 段) ----

    static let meaningFont = NSFont.systemFont(ofSize: 12)
    /// 候補の文字と意味のあいだ。
    static let meaningGap: CGFloat = 12
    /// 短い候補 (漢字 2 字まで) では、意味の始まりを縦にそろえる。候補の文字の欄の、いちばん狭い幅。
    static let meaningColumn: CGFloat = 30
    /// これだけ取れない行には、意味を出さない。
    static let minMeaningWidth: CGFloat = 60
    /// 意味を出す一覧の、いちばん狭い幅。
    static let meaningListWidth: CGFloat = 320
    /// 選んだ候補の意味を出す、下の帯の高さ (3 行分)。意味の有無・長さ・届く時期では変えない (候補を動かすたびに窓の高さが変わらないように)。
    static let bandHeight: CGFloat = 65
    /// 帯の字の、上と左右の余白。上は、3 行 (45pt) を出したときに下の余白とつり合う値。左は番号の左端にそろえる。
    static let bandTop: CGFloat = 10
    static let bandLeading: CGFloat = inset + 7
    static let bandTrailing: CGFloat = inset + trailing

    /// 窓の中の、一覧と帯の枠 (左下が原点)。
    static func parts(_ size: NSSize, meanings: Bool) -> (list: NSRect, band: NSRect?) {
        guard meanings else { return (NSRect(origin: .zero, size: size), nil) }
        return (NSRect(x: 0, y: bandHeight, width: size.width, height: size.height - bandHeight), NSRect(x: 0, y: 0, width: size.width, height: bandHeight))
    }

    // ---- 続きの印 (要件 190) ----

    /// 印の幅と、窓の右の端からの間。窓のふちと選択行のあいだ (余白 4 + PanelLook.rowMargin 1) に、どちらにも触れないように置く。
    static let markWidth: CGFloat = 2.5
    static let markGap: CGFloat = 1.5
    /// 印が動く範囲を、窓の上下の端から空ける幅。印の丸い端の中心が、窓の角の丸み (12) に掛からない幅
    /// (8 では、「コントラストを上げる」の 1pt のふちに、角の所で触れて見えた。要件 190 の実機の確認)。
    static let markInset: CGFloat = 11
    static let markMinHeight: CGFloat = 20

    /// 一覧の右の端に出す、続きと今いる所の印 (window の左上が原点。下に意味の帯があれば、帯を除いた一覧の部分)。全部見えていれば (9 件以下) nil。
    static func positionMark(count: Int, top: Int, window: NSSize) -> NSRect? {
        let hidden = count - CandidateListTop.visibleRows
        let track = window.height - markInset * 2
        guard hidden > 0, track > markMinHeight else { return nil }
        let height = max(markMinHeight, track * CGFloat(CandidateListTop.visibleRows) / CGFloat(count))
        let progress = CGFloat(min(max(top, 0), hidden)) / CGFloat(hidden)
        return NSRect(x: window.width - markGap - markWidth, y: markInset + (track - height) * progress, width: markWidth, height: height)
    }

    // ---- 大きさと置き場所 ----

    static func leading(predicting: Bool, metrics: Metrics = .classic) -> CGFloat { predicting ? plainLeading : metrics.numberGutter }

    /// 中身の大きさ。高さは行の数 (9 まで)、幅はいちばん広い行 (候補の文字 + 右の注釈と色見本。widestText) に合わせる。
    /// meanings: 意味を出す (要件 190)。幅は meaningListWidth から、高さは帯の分だけ増える。意味の中身は見ない。
    static func size(count: Int, widestText: CGFloat, predicting: Bool, metrics: Metrics = .classic, meanings: Bool = false) -> NSSize {
        let rows = min(max(count, 1), CandidateListTop.visibleRows)
        let width = ceil(widestText) + leading(predicting: predicting, metrics: metrics) + trailing + inset * 2
        return NSSize(width: min(max(width, meanings ? meaningListWidth : minWidth), maxWidth),
                      height: CGFloat(rows) * metrics.rowHeight + inset * 2 + (meanings ? bandHeight : 0))
    }

    /// 一覧の枠。行のすぐ下、入らなければすぐ上 (GridPlacement と同じ決め方)。候補の文字は、行の文字の左端にそろえる。
    /// 行の真ん中がある画面に出す。どの画面にも無ければ、重なりのいちばん大きい画面 (窓を画面の端からはみ出させたときも、行の近くに出す)。
    /// 行の位置が取れない・どの画面にも重ならないときは、格子と同じくマウスの位置。
    static func frame(size: NSSize, line: NSRect?, mouse: NSPoint, predicting: Bool, metrics: Metrics = .classic,
                      screens: [(frame: NSRect, visibleFrame: NSRect)], fallback: NSRect) -> NSRect {
        // 行 (キャレットは幅 0 のことがある) を 0.5pt ずつ広げて、画面との重なりを測る
        let overlaps: [(screen: NSRect, part: NSRect)] = line.map { line in
            screens.compactMap { screen in
                let part = line.insetBy(dx: -0.5, dy: -0.5).intersection(screen.frame)
                return part.isEmpty ? nil : (screen.frame, part)
            }
        } ?? []
        // 行の真ん中がある画面を先に選ぶ (画面の境目ちょうどの幅 0 の行は、広げると隣の画面にも同じだけ重なる)
        let middle = line.map { NSPoint(x: $0.midX, y: $0.midY) }
        let best = overlaps.first { overlap in middle.map { overlap.screen.contains($0) } ?? false }
            ?? overlaps.max { $0.part.width * $0.part.height < $1.part.width * $1.part.height }
        let line = best == nil ? nil : line
        var placement = GridPlacement.beside(list: nil, line: line, mouse: mouse)
        if let line, let best {
            placement.x = line.minX - inset - leading(predicting: predicting, metrics: metrics)
            placement.screenPoint = NSPoint(x: best.part.midX, y: best.part.midY)
        }
        var area = placement.area(screens: screens) ?? fallback
        // 全画面では、Dock やメニューバーが隠れていても visibleFrame はその分だけ狭い。行がそこにあれば、行のある所まで広げる (行から離さない)。
        if let line, let screen = best?.screen {
            let minX = min(area.minX, max(line.minX, screen.minX))
            let minY = min(area.minY, max(line.minY, screen.minY))
            let maxX = max(area.maxX, min(line.maxX, screen.maxX))
            let maxY = max(area.maxY, min(line.maxY, screen.maxY))
            area = NSRect(x: minX, y: minY, width: maxX - minX, height: maxY - minY)
        }
        return placement.frame(size: size, visibleFrame: area)
    }
}
