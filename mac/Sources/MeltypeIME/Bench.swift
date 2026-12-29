// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// `--bench` の出力オプションの解析結果 (純粋型、`--self-test` 対象)。
enum BenchOutputOption: Equatable {
    case text
    case jsonStdout
    case jsonFile(String)
    case invalid(String)
}

/// 速度計測の統計 (純粋関数、`--self-test` 対象)。
enum BenchStats {
    /// 昇順に並んだ配列からパーセンタイル (0.0〜1.0) を返す (nearest-rank)。空配列または非有限値は 0。
    static func percentile(sorted: [Double], p: Double) -> Double {
        guard !sorted.isEmpty, p.isFinite else { return 0 }
        let clamped = min(1.0, max(0.0, p))
        if clamped == 0 { return sorted[0] }
        let rank = Int(ceil(clamped * Double(sorted.count)))
        let index = min(sorted.count - 1, max(0, rank - 1))
        return sorted[index]
    }

    static func summarize(_ values: [Double]) -> (mean: Double, p50: Double, p95: Double, max: Double, total: Double) {
        let finite = values.filter(\.isFinite)
        guard !finite.isEmpty else { return (0, 0, 0, 0, 0) }
        let sorted = finite.sorted()
        let total = sorted.reduce(0, +)
        let mean = total / Double(sorted.count)
        return (
            mean: mean,
            p50: percentile(sorted: sorted, p: 0.50),
            p95: percentile(sorted: sorted, p: 0.95),
            max: sorted[sorted.count - 1],
            total: total
        )
    }

    /// 要件 167 の計測用の引数 (`--warm-first`・`--dump-predictions <path>`) を除く。残りを parseJsonOption が見る。
    static func withoutMeasureOptions(_ arguments: [String]) -> [String] {
        var rest: [String] = []
        var index = 0
        while index < arguments.count {
            switch arguments[index] {
            case "--warm-first": index += 1
            case "--dump-predictions": index += 2
            default:
                rest.append(arguments[index])
                index += 1
            }
        }
        return rest
    }

    /// `--bench` のコマンドライン引数から出力オプションを解析する (純粋関数)。
    /// 未知フラグ・空パス・余剰引数は `.invalid` を返す。
    static func parseJsonOption(_ arguments: [String]) -> BenchOutputOption {
        if arguments.isEmpty { return .text }
        if arguments.count == 1 {
            let arg = arguments[0]
            if arg == "--json" { return .jsonStdout }
            if arg.hasPrefix("--json=") {
                let path = String(arg.dropFirst("--json=".count))
                return path.isEmpty ? .invalid("--json= の出力先パスが空です") : .jsonFile(path)
            }
            return .invalid("不明な引数です: \(arg)")
        }
        if arguments.count == 2 && arguments[0] == "--json" {
            let path = arguments[1]
            if path.isEmpty || path.hasPrefix("-") {
                return .invalid("--json の出力先パスが不正です: \(path)")
            }
            return .jsonFile(path)
        }
        return .invalid("引数が多すぎます: \(arguments.joined(separator: " "))")
    }
}

/// `--bench --json` の出力形式 (`tools/bench-compare.py` が読む)。
struct BenchReport: Codable, Equatable {
    struct PerKeyEntry: Codable, Equatable {
        let chars: Int
        let mode: String
        let meanMs: Double
        let p50Ms: Double
        let p95Ms: Double
        let maxMs: Double
        let totalMs: Double
    }

    struct PathStats: Codable, Equatable {
        let allFreshMs: Double
        let changedMs: Double
        let noChangeMs: Double
        let samples: Int
    }

    struct CorrectnessStats: Codable, Equatable {
        let passed: Bool
        let conversionMismatches: Int
    }

    let schemaVersion: Int
    let converterInitMs: Double
    let coldFirstKeyMs: Double
    let perKey: [PerKeyEntry]
    let paths: PathStats
    let correctness: CorrectnessStats

    func encodedJson() -> String? {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(self) else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

/// `MeltypeIME --bench`: IMKServer を立てずに、変換の速度 (従来 = 毎回 stopComposition / 新 = 差分変換) と正しさを計測する。
/// `--bench --json [path]` を渡すと JSON (schemaVersion 1) を出力する。
/// 学習データは一時フォルダーを使う (利用者のデータには触れない)。
enum Bench {
    static let corpus: [String] = [
        "きょうはいいてんきですね",
        "あしたのかいぎはなんじからですか",
        "このほんはとてもおもしろいです",
        "いまからえきまであるいていきます",
        "わたしはまいあさろくじにおきます",
        "おくれてもうしわけございません",
        "ごかくにんのほどよろしくおねがいいたします",
        "ほうこくしょをきょうじゅうにていしゅつしてください",
        "らいしゅうのうちあわせのにっていをちょうせいしたいです",
        "けんとうしたけっかしさくをさいけっていたしました",
        "みなさまにはいつもたいへんおせわになっております",
        "あたらしいしょうひんのはつばいびがきまりました",
        "いただいたごいけんをふまえてけいかくをみなおします",
        "おおあめのためでんしゃがうんてんをみあわせています",
        "こどものころにすんでいたまちをひさしぶりにたずねた",
        "しゅうまつはかぞくでおんせんにいくよていです",
        "さいきんきんじょにあたらしいらーめんやがひらいた",
        "にほんごのにゅうりょくほうほうをかいぜんするけんきゅう",
        "このあぷりはそくどとせいどのりょうりつをめざしている",
        "きのうのばんはおそくまでともだちとはなしていました",
        "でんわをかけなおすのでしばらくおまちくださいませ",
        "にもつはらいしゅうのすいようびにとどくそうです",
        "かれはだれよりもはやくかいじょうにとうちゃくした",
        "ぼくのしゅみはどくしょとさんぽとおかしづくりです",
        "ごちゅうもんいただいたしなものはほんじつはっそういたしました",
        "しがつからあたらしいたいせいでぎょうむをすすめていきます",
        "せんじつはおいそがしいなかおじかんをいただきありがとうございました",
        "ふゆのあさはさむくてふとんからでるのがつらいです",
        "このもんだいのげんいんをとくていするためにろぐをかくにんした",
        "いつもごりよういただきまことにありがとうございます",
    ]

    private static func now() -> Double { Double(DispatchTime.now().uptimeNanoseconds) / 1_000_000 }

    private static func readings(of length: Int) -> String {
        var s = ""
        var i = 0
        while s.count < length { s += corpus[i % corpus.count]; i += 1 }
        return String(s.prefix(length))
    }

    private static func makeConverter(incremental: Bool, memory: URL) -> MeltypeConverter {
        MeltypeConverter(dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
                         memoryDirectory: memory, incremental: incremental)
    }

    /// 呼び出しの種類ごとの累計時間 (ms) と回数。
    struct Split { var p = 0.0, c = 0.0, d = 0.0, pn = 0, cn = 0, dn = 0 }

    /// 1 文字ずつ打つ模擬。Core の 1 キーと同じ 3 呼び出し:
    /// (1) 予測 (読み全体が 40 文字以下のとき) → (2) ライブ変換 (50 文字ごとの区切りの最後) → (3) 文節ごとの候補作成 (各文節の読みを変換。前の文節は resultCache に当たる)。
    private static func typeDown(_ reading: String, converter: MeltypeConverter, split: inout Split) -> [Double] {
        let chars = Array(reading)
        var times: [Double] = []
        for i in 1...chars.count {
            let start = ((i - 1) / 50) * 50
            let engine = String(chars[start..<i])
            let t0 = now()
            if i <= 40 { _ = converter.predictions(for: String(chars[0..<i])) }
            let t1 = now()
            let parts = converter.clauses(for: engine, context: nil)
            let t2 = now()
            for part in parts { _ = converter.clauses(for: part.reading, context: nil) }
            let t3 = now()
            if i <= 40 { split.p += t1 - t0; split.pn += 1 }
            split.c += t2 - t1; split.cn += 1
            split.d += t3 - t2; split.dn += 1
            times.append(t3 - t0)
        }
        return times
    }

    private static func format(_ v: Double) -> String { String(format: "%8.1f", v) }

    private static func top(_ c: MeltypeConverter, _ reading: String) -> [String] {
        c.rawMainResults(for: reading).prefix(10).map(\.text)
    }

    /// 要件 167 で比べる、数字の入った読み (差分変換の答えが、打ち足し方で変わりやすい) と、英字の入った読み。
    private static let mixedReadings = ["1234", "2026", "1000", "10000", "1234えん", "2026ねん12がつ", "3まい", "10じ30ぷん", "だい3かい", "100にんがさんか",
                                        "12がつ28にちのよてい", "iphoneをかう", "きょうはgoogleで", "PDFをおくる", "らーめん", "にい", "っっっ", "「きょう」は、"]

    /// 要件 167: 予測の要求の変換結果をライブ変換に使い回すのと、使い回さないのとで、(1) 候補の一覧・文節が同じか (2) 1 キーの時間を比べる。
    /// Core と同じく、予測は 2〜40 文字、ライブ変換は 4 文字から頼む。答えには、読み全体の候補の一覧と、文節ごとの候補も入れる (製品では Space のあとに頼むもの)。
    /// 返すのは、違った回数。
    private static func benchSharedResults(root: URL) -> Int {
        print("\n== shared prediction results (167): separate vs shared ==")
        let separate = makeConverter(incremental: true, memory: root.appendingPathComponent("shared-off"))
        separate.sharesPredictionResults = false
        let shared = makeConverter(incremental: true, memory: root.appendingPathComponent("shared-on"))
        // 予測の違いは失敗に数えず、数だけ出す。予測の要求と組版はこの変更で変わらないが、同じ点数の語の並びは、使い回さないものでもプロセスごとに変わる
        // (--dump-predictions で書き出して、何回か流した結果どうしを比べると分かる)。
        var checks = 0, mismatches = 0, predictionDiffs = 0
        var dump: [String] = []
        var examples: [String] = []
        for round in 0..<2 {
            for (index, sentence) in (corpus + mixedReadings + [readings(of: 45)]).enumerated() {
                // 打つ → 途中で 3 文字消して打ち直す
                var steps: [String] = (1...sentence.count).map { String(sentence.prefix($0)) }
                if sentence.count > 8 { steps.insert(contentsOf: (1...3).map { String(sentence.prefix(8 - $0)) }, at: 8) }
                for step in steps {
                    var answers = ["", ""], predicted: [[String]] = [[], []]
                    // 先に測る側を入れ替えて、順番の偏りをなくす
                    for side in (index + step.count) % 2 == 0 ? [0, 1] : [1, 0] {
                        let c = side == 0 ? separate : shared
                        let predictions = (2...40).contains(step.count) ? c.predictions(for: step) : []
                        let clauses = step.count >= 4 ? c.clauses(for: step, context: nil) : []
                        let parts = clauses.map { c.candidates(for: $0.reading).joined(separator: ",") }
                        predicted[side] = predictions
                        answers[side] = "\(clauses.map { $0.reading + "=" + $0.text }) / \(step.count >= 4 ? c.candidates(for: step) : []) / \(parts)"
                    }
                    if predicted[0] != predicted[1] { predictionDiffs += 1 }
                    dump.append("\(round) \(step)\t\(predicted[0].joined(separator: ","))\t\(predicted[1].joined(separator: ","))")
                    checks += 1
                    if answers[0] != answers[1] {
                        mismatches += 1
                        if examples.count < 5 { examples.append("  MISMATCH \(step)\n    separate: \(answers[0])\n    shared  : \(answers[1])") }
                    }
                }
                // 打ち終わりの候補の一覧 (3 文字以下の読みも)
                let ends = [separate, shared].map { $0.candidates(for: sentence) }
                checks += 1
                if ends[0] != ends[1] {
                    mismatches += 1
                    if examples.count < 5 { examples.append("  MISMATCH (打ち終わり) \(sentence)\n    separate: \(ends[0])\n    shared  : \(ends[1])") }
                }
                for (c, all) in zip([separate, shared], ends) {
                    // 2 周目は、学習が入った状態で比べる
                    if round == 0, index % 3 == 0, all.count > 1 { c.learn(context: nil, clauses: [(sentence, all[1])]) }
                    c.endComposition()
                }
            }
        }
        // 短い読みの打ち間違い: 1 文字目 → 違う 2 文字目 → 消す → 正しい 2 文字目。数を表す読みで、候補の終わりのほうが変わりやすい
        let heads = Array("にくごさしろいよはきじとせまひふみなむや"), tails = Array("いうえおかきくけこのもんっーょ")
        for head in heads {
            for tail in tails {
                let wrong = tail == "も" ? "の" : "も"
                let reading = String([head, tail])
                let lists = [separate, shared].map { c -> [String] in
                    c.endComposition()
                    for step in [String(head), String(head) + wrong, String(head), reading] where step.count >= 2 { _ = c.predictions(for: step) }
                    return c.candidates(for: reading)
                }
                checks += 1
                if lists[0] != lists[1] {
                    mismatches += 1
                    if examples.count < 8 { examples.append("  MISMATCH (短い読み) \(reading)\n    separate: \(lists[0])\n    shared  : \(lists[1])") }
                }
            }
        }
        // 速さは、候補の一覧を挟まない別の回で測る (一覧を頼むと、本変換のスロットが上書きされて、製品と違う値になる)
        for (name, c) in [("separate", separate), ("shared", shared)] {
            var times: [Double] = [], key41 = 0.0
            for sentence in corpus + mixedReadings + [readings(of: 45)] {
                c.endComposition()
                for count in 1...sentence.count {
                    let step = String(sentence.prefix(count))
                    let start = now()
                    if (2...40).contains(count) { _ = c.predictions(for: step) }
                    if count >= 4 { _ = c.clauses(for: step, context: nil) }
                    let took = now() - start
                    if count == 41 { key41 = took } else if count >= 4 { times.append(took) }
                }
            }
            c.endComposition()
            let s = times.sorted()
            print(String(format: "%@: prediction + live convert (4 chars and up), mean %.2f / median %.2f / p95 %.2f / max %.2f ms per key (n=%d); key 41: %.1f ms", name,
                         s.reduce(0, +) / Double(s.count), s[s.count / 2], s[Int(Double(s.count) * 0.95)], s[s.count - 1], s.count, key41))
        }
        print("checks=\(checks) mismatches=\(mismatches); prediction differences=\(predictionDiffs)")
        if let at = CommandLine.arguments.firstIndex(of: "--dump-predictions"), CommandLine.arguments.indices.contains(at + 1) {
            try? dump.joined(separator: "\n").write(toFile: CommandLine.arguments[at + 1], atomically: true, encoding: .utf8)
        }
        examples.forEach { print($0) }
        return mismatches
    }

    /// 計測と正しさの確認を流す。変換の食い違い (correctness 1 の不一致、correctness 2・3 の変換の mismatches) が 0 なら true。
    /// 予測の違い (predictMismatches・prediction only) は仕様として受け入れた違いを含むので、表示だけで失敗には数えない。
    /// `--json` 指定時は azooKey 内部の print を含めて標準出力を抑止し、JSON のみ標準出力へ出す (`--json <path>` なら指定ファイルへ書き出す)。
    @discardableResult
    static func run(arguments: [String] = []) -> Bool {
        let option = BenchStats.parseJsonOption(BenchStats.withoutMeasureOptions(arguments))
        let jsonEnabled: Bool
        let jsonOutputPath: String?
        switch option {
        case .text:
            jsonEnabled = false
            jsonOutputPath = nil
        case .jsonStdout:
            jsonEnabled = true
            jsonOutputPath = nil
        case .jsonFile(let path):
            let parent = (path as NSString).deletingLastPathComponent
            if !parent.isEmpty {
                var isDir: ObjCBool = false
                if !FileManager.default.fileExists(atPath: parent, isDirectory: &isDir) || !isDir.boolValue {
                    fputs("ERROR: 出力先の親フォルダーが存在しません: \(parent)\n", stderr)
                    return false
                }
            }
            jsonEnabled = true
            jsonOutputPath = path
        case .invalid(let reason):
            fputs("ERROR: \(reason)\nusage: Meltype --bench [--json [output.json]] [--warm-first] [--dump-predictions <path>]\n", stderr)
            return false
        }

        let quietText = option == .jsonStdout
        // stdout モードでは依存ライブラリ (azooKey) 内部の print が fd 1 に混入して JSON を壊すため、計測中のみ /dev/null へ退避する。
        var savedStdout: Int32 = -1
        if quietText {
            fflush(stdout)
            savedStdout = dup(STDOUT_FILENO)
            if savedStdout >= 0 {
                let devNull = open("/dev/null", O_WRONLY)
                if devNull >= 0 {
                    dup2(devNull, STDOUT_FILENO)
                    close(devNull)
                }
            }
        }
        func restoreStdout() {
            guard savedStdout >= 0 else { return }
            fflush(stdout)
            dup2(savedStdout, STDOUT_FILENO)
            close(savedStdout)
            savedStdout = -1
        }
        defer { restoreStdout() }

        func emit(_ line: String) {
            if !quietText { print(line) }
        }

        var failures = 0
        let memory = FileManager.default.temporaryDirectory.appendingPathComponent("meltype-bench-\(getpid())-\(UUID().uuidString)", isDirectory: true)
        try? FileManager.default.createDirectory(at: memory, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: memory) }

        // 冷えた状態の初期化時間と最初の 1 キーを計測し、old/new 作成前に解放する (メモリ同時常駐を抑える)
        let converterInitMs: Double
        let coldFirstKeyMs: Double
        do {
            let coldInitStart = now()
            let cold = makeConverter(incremental: true, memory: memory.appendingPathComponent("cold"))
            converterInitMs = now() - coldInitStart
            let coldKeyStart = now()
            _ = cold.predictions(for: "きょうは")
            let coldParts = cold.clauses(for: "きょうは", context: nil)
            for part in coldParts { _ = cold.clauses(for: part.reading, context: nil) }
            coldFirstKeyMs = now() - coldKeyStart
            cold.endComposition()
        }

        let old = makeConverter(incremental: false, memory: memory.appendingPathComponent("old"))
        let new = makeConverter(incremental: true, memory: memory.appendingPathComponent("new"))
        // 要件 167: 先に暖めた変換エンジンの、最初の 1 キー。暖めても、候補は変わらない (下の correctness と同じ new で確かめる)
        func firstKey(_ c: MeltypeConverter) -> Double {
            // 先読み (あ) と違う字で測る (キャッシュに当たった値にしない)
            let start = now()
            _ = c.predictions(for: "か")
            _ = c.clauses(for: "か", context: nil)
            return now() - start
        }
        if CommandLine.arguments.contains("--warm-first") {
            let start = now()
            new.warmUpIfUnused()
            print(String(format: "warm up: %.1f ms", now() - start))
            print(String(format: "first key after warm up: %.1f ms", firstKey(new)))
        }
        for c in [old, new] {   // ウォームアップ (辞書の読み込み)
            if !CommandLine.arguments.contains("--warm-first") { print(String(format: "first key (%@ engine): %.1f ms", c === old ? "1st" : "2nd", firstKey(c))) }
            _ = c.clauses(for: "きょうはいいてんき", context: nil)
            _ = c.predictions(for: "きょうは")
            c.endComposition()
        }

        var perKeyEntries: [BenchReport.PerKeyEntry] = []
        emit("== speed (ms per key; 3 calls per key: prediction(<=40 chars) -> live convert(last 50-char chunk) -> per-clause candidates) ==")
        for (orderIndex, order) in [[false, true], [true, false]].enumerated() {
            emit("\n-- order: \(order.map { $0 ? "new" : "old" }.joined(separator: " -> ")) --")
            emit("chars | mode | mean/key | slowest10% mean | key i=51 | total")
            for length in [10, 50, 100, 200, 400] {
                let reading = readings(of: length)
                for incremental in order {
                    let c = incremental ? new : old
                    c.endComposition()
                    var split = Split()
                    let times = typeDown(reading, converter: c, split: &split)
                    c.endComposition()
                    let stats = BenchStats.summarize(times)
                    let tailCount = max(1, times.count / 10)
                    let tailMean = times.sorted().suffix(tailCount).reduce(0, +) / Double(tailCount)
                    let k51 = times.count >= 51 ? format(times[50]) : "     n/a"
                    emit(String(format: "%5d | %@ | %@ | %@ | %@ | %@", length, incremental ? "new" : "old", format(stats.mean), format(tailMean), k51, format(stats.total)))
                    if length == 100 {
                        emit(String(format: "      per-call mean ms: P(%d keys)=%.2f  C=%.2f  clauses(3)=%.2f", split.pn, split.p / Double(max(1, split.pn)), split.c / Double(split.cn), split.d / Double(split.dn)))
                    }
                    // JSON の perKey には 2 周目 (new -> old 順の計測、または両方の中央ではなく代表的な 2 周目) を記録する
                    if orderIndex == 1 {
                        perKeyEntries.append(BenchReport.PerKeyEntry(
                            chars: length,
                            mode: incremental ? "new" : "old",
                            meanMs: stats.mean,
                            p50Ms: stats.p50,
                            p95Ms: stats.p95,
                            maxMs: stats.max,
                            totalMs: stats.total
                        ))
                    }
                }
            }
        }

        emit("\n== probe: azooKey path cost per call (new converter, ms, mean over corpus sentences >= 20 chars) ==")
        var pathStats = BenchReport.PathStats(allFreshMs: 0, changedMs: 0, noChangeMs: 0, samples: 0)
        do {
            var all = 0.0, changed = 0.0, same = 0.0, n = 0
            for sentence in corpus where sentence.count >= 20 && sentence.count <= 50 {
                let chars = Array(sentence)
                let prev = String(chars.dropLast()), full = sentence
                new.endComposition()
                _ = new.rawMainResults(for: prev)
                var t = now(); _ = new.rawMainResults(for: full); changed += now() - t          // 1 文字伸ばす (kana2lattice_changed)
                t = now(); _ = new.rawMainResults(for: full); same += now() - t                  // 同じ読みをもう 1 度 (kana2lattice_no_change)
                new.endComposition()
                t = now(); _ = new.rawMainResults(for: full); all += now() - t                   // 先頭から (kana2lattice_all)
                n += 1
            }
            new.endComposition()
            let denom = Double(max(1, n))
            pathStats = BenchReport.PathStats(allFreshMs: all / denom, changedMs: changed / denom, noChangeMs: same / denom, samples: n)
            emit(String(format: "all(fresh)=%.2f  changed(+1 char)=%.2f  no_change(same reading again)=%.2f   (n=%d)", pathStats.allFreshMs, pathStats.changedMs, pathStats.noChangeMs, n))
        }

        emit("\n== trace: per-key ms of P / C / clause-candidates for a 40-char reading (new converter) ==")
        do {
            let chars = Array(readings(of: 40))
            new.endComposition()
            var line = ""
            for i in 1...40 {
                let whole = String(chars[0..<i])
                let t0 = now(); _ = new.predictions(for: whole)
                let t1 = now(); let parts = new.clauses(for: whole, context: nil)
                let t2 = now(); for part in parts { _ = new.clauses(for: part.reading, context: nil) }
                let t3 = now()
                line += String(format: "%2d: %5.1f %5.1f %5.1f  [%@]\n", i, t1 - t0, t2 - t1, t3 - t2, parts.map(\.reading).joined(separator: "|"))
            }
            new.endComposition()
            emit(line)
        }

        emit("\n== correctness 1: one-shot vs typed one char at a time (top-10 texts of raw azooKey results, after endComposition) ==")
        for (name, c) in [("old", old), ("new", new)] {
            var ok = 0
            var report: [String] = []
            for sentence in corpus where sentence.count <= 50 {
                c.endComposition()
                let oneShot = top(c, sentence)
                c.endComposition()
                var typed: [String] = []
                var prefix = ""
                for ch in sentence { prefix.append(ch); typed = top(c, prefix) }
                if oneShot == typed { ok += 1 } else { report.append("  MISMATCH \(sentence)\n    one-shot: \(oneShot)\n    typed   : \(typed)") }
            }
            c.endComposition()
            emit("\(name): \(ok) / \(corpus.count) match")
            report.forEach { emit($0) }
            failures += report.count
        }

        emit("\n== correctness 2: random edits (seed fixed), new vs old(stopComposition every call), top-10 texts and predictions ==")
        var state: UInt64 = 0x2545F4914F6CDD1D
        func rand(_ n: Int) -> Int {
            state = state &* 6364136223846793005 &+ 1442695040888963407
            return Int((state >> 33) % UInt64(n))
        }
        let base = Array(corpus[2] + corpus[7] + corpus[12] + corpus[18])   // 50 文字の区切りをまたぐ
        var length = 1
        var requests = 0, mismatches = 0, predictChecks = 0, predictMismatches = 0
        var examples: [String] = []
        var crossed50 = false
        new.endComposition(); old.endComposition()
        for step in 0..<400 {
            if step == 200 { new.endComposition(); old.endComposition() }   // 確定して打ち直す
            let roll = rand(100)
            var reading: String? = nil
            if roll < 55 && length < base.count { length += 1 }
            else if roll < 75 && length > 1 { length -= 1 }
            else if roll < 90 && length > 1 {
                // 予測 (読み全体が 40 文字以下)
                let whole = String(base[0..<length])
                if length <= 40 {
                    predictChecks += 1
                    let a = new.predictions(for: whole), b = old.predictions(for: whole)
                    if a != b { predictMismatches += 1; if examples.count < 6 { examples.append("  PREDICT \(whole)\n    new: \(a)\n    old: \(b)") } }
                }
                continue
            }
            if length > 50 { crossed50 = true }
            // 要求する読み: 全体 / 50 文字区切りの最後 / 最後の文節らしい短い読み (末尾 1〜10 文字)
            let whole = Array(base[0..<length])
            switch rand(3) {
            case 0: reading = String(whole)
            case 1: reading = String(whole[(((length - 1) / 50) * 50)...])
            default: reading = String(whole[max(0, length - 1 - rand(10))...])
            }
            requests += 1
            let a = top(new, reading!), b = top(old, reading!)
            if a != b { mismatches += 1; if examples.count < 6 { examples.append("  MISMATCH \(reading!)\n    new: \(a)\n    old: \(b)") } }
        }
        emit("requests=\(requests) mismatches=\(mismatches); prediction checks=\(predictChecks) mismatches=\(predictMismatches); crossed 50 chars: \(crossed50)")
        failures += mismatches
        examples.forEach { emit($0) }

        emit("\n== prediction only (live conversion OFF): new vs old, keys 2...40 per sentence (predictions top 8) ==")
        do {
            var sentences = 0, keys = 0, sentencesDiff = 0, keysOrder = 0, keysContent = 0
            var examples: [String] = []
            for sentence in corpus {
                let chars = Array(sentence.prefix(40))
                guard chars.count >= 2 else { continue }
                new.endComposition(); old.endComposition()
                sentences += 1
                var differs = false
                for i in 2...chars.count {
                    let prefix = String(chars[0..<i])
                    let a = new.predictions(for: prefix), b = old.predictions(for: prefix)
                    keys += 1
                    if a == b { continue }
                    differs = true
                    let orderOnly = Set(a) == Set(b)
                    if orderOnly { keysOrder += 1 } else { keysContent += 1 }
                    if examples.count < 3 || (!orderOnly && !examples.contains { $0.contains("content") } && examples.count < 5) {
                        examples.append("  \(orderOnly ? "order-only" : "content") \(prefix)\n    new: \(a)\n    old: \(b)")
                    }
                }
                if differs { sentencesDiff += 1 }
            }
            new.endComposition(); old.endComposition()
            emit("sentences with any difference: \(sentencesDiff) / \(sentences); keys: \(keys), order-only differences: \(keysOrder), content differences: \(keysContent)")
            examples.forEach { emit($0) }
        }

        emit("\n== correctness 3: after learning (learn -> keep typing), new vs old top-10 ==")
        do {
            let learnSentences = [corpus[0], corpus[2], corpus[12]]
            var requests = 0, mismatches = 0
            var examples: [String] = []
            for c in [old, new] {
                c.endComposition()
                for sentence in learnSentences {
                    let candidates = c.candidates(for: sentence)
                    if candidates.count > 1 { c.learn(context: nil, clauses: [(sentence, candidates[1])]) }
                }
            }
            for sentence in corpus where sentence.count <= 50 {
                new.endComposition(); old.endComposition()
                var prefix = ""
                for ch in sentence {
                    prefix.append(ch)
                    requests += 1
                    let a = top(new, prefix), b = top(old, prefix)
                    if a != b { mismatches += 1; if examples.count < 3 { examples.append("  MISMATCH \(prefix)\n    new: \(a)\n    old: \(b)") } }
                }
            }
            new.endComposition(); old.endComposition()
            emit("learned \(learnSentences.count) readings; requests=\(requests) mismatches=\(mismatches)")
            examples.forEach { emit($0) }
            failures += mismatches
        }
        failures += benchSharedResults(root: memory)
        emit("\n== result: \(failures == 0 ? "PASS" : "FAIL") (conversion mismatches: \(failures)) ==")

        if jsonEnabled {
            let report = BenchReport(
                schemaVersion: 1,
                converterInitMs: converterInitMs,
                coldFirstKeyMs: coldFirstKeyMs,
                perKey: perKeyEntries,
                paths: pathStats,
                correctness: BenchReport.CorrectnessStats(passed: failures == 0, conversionMismatches: failures)
            )
            guard let json = report.encodedJson() else {
                restoreStdout()
                fputs("ERROR: BenchReport の JSON 化に失敗しました\n", stderr)
                return false
            }
            if let path = jsonOutputPath {
                do {
                    try json.write(toFile: path, atomically: true, encoding: .utf8)
                } catch {
                    fputs("ERROR: JSON を書き込めませんでした (\(path)): \(error.localizedDescription)\n", stderr)
                    return false
                }
            } else {
                restoreStdout()
                print(json)
            }
        }
        return failures == 0
    }
}
