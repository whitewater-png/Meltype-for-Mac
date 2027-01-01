// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// `MeltypeIME --product-eval <tsv> --weights <gguf> ...` (要件 060 段階 1。計測だけ)。
/// 製品の経路 (Core のユーザー辞書と学習 + azooKey + Zenzai ON) で文を変換し、第一候補を出す。旗を付けないと何も動かない。
///
/// - 本体 (libMeltypeNative.dylib) は、アプリの Frameworks から読む。`mac/build.sh --no-install` の `build/Meltype.app/Contents/MacOS/Meltype` から起動する。
/// - Core の設定・ユーザー辞書・学習は、自分で作った一時フォルダー (`MELTYPE_DATA_DIR`) に置く。azooKey の学習も別の一時フォルダー。終わったら両方消す。
///   利用者の `~/Library/Application Support/Meltype` は読まない・書かない。
/// - キーは、製品の入力欄と同じ C ABI (`meltype_handle_key`) に送る。読みをローマ字にして 1 文字ずつ打ち、F6 (ひらがな) を押してから Space で変換する
///   (英字の判定を外し、漢字の変換だけを見るため)。変換の結果は Esc で取り消す (確定しないので、測る文は学習しない)。
/// - 条件 (`--condition`): a = そのまま / b = ユーザー辞書に登録 (`meltype_add_user_word`) / c = 1 回学習 / d = `--learn-times` 回学習 / e = 辞書 + 1 回学習。
///   学習は、登録する語の読みだけを打って変換し、候補の一覧から語を選んで Return で確定する (候補から選び直して確定する形)。
///   語がはじめから第一候補なら、選ばずに Return で確定する (ふつうの確定。Core の学習と登録提案は、選び直した文節だけを数える)。
///   確定のあと Core が裏のスレッドで azooKey に学習させ、Swift がメインスレッドで終えるので、`--learn-wait` 秒メインの RunLoop を回して待つ。
/// - `--register-all <tsv>`: その表の 6 列目の語をすべて登録してから測る (巻き込みの計測)。`--row <id>`: その行だけを測る。
///
/// 出力: 行ごとに `id \t 当たり(1/0) \t 第一候補 \t ms \t 目当ての語がすべて出たか(1/0)`。`# learn`・`# register`・`# suggest`・`# untypable` の行は情報。
enum ProductEval {
    /// 計測の口の「Zenzai の設定」(既定は ON)。`--repro-suspend off` だけが途中で OFF にする (要件 061)。
    static var zenzaiSetting = true

    struct Row {
        let id: String
        let reading: String
        let accepted: Set<String>
        let context: String
        let words: [(reading: String, word: String)]
    }

    static func parse(_ text: String) -> [Row] {
        var rows: [Row] = []
        for line in text.split(separator: "\n", omittingEmptySubsequences: false) {
            if line.isEmpty || line.hasPrefix("#") { continue }
            let columns = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            guard columns.count >= 3, !columns[1].isEmpty else { continue }
            let accepted = columns[2].split(separator: "|").map(String.init).filter { !$0.isEmpty }
            guard !accepted.isEmpty else { continue }
            var words: [(String, String)] = []
            if columns.count >= 6 {
                for pair in columns[5].split(separator: ";") {
                    let parts = pair.split(separator: "=", maxSplits: 1).map(String.init)
                    if parts.count == 2, !parts[0].isEmpty, !parts[1].isEmpty { words.append((parts[0], parts[1])) }
                }
            }
            rows.append(Row(id: columns[0], reading: columns[1], accepted: Set(accepted),
                            context: columns.count >= 4 ? columns[3] : "", words: words))
        }
        return rows
    }

    private static func value(_ arguments: [String], _ flag: String) -> String? {
        guard let index = arguments.firstIndex(of: flag), arguments.indices.contains(index + 1) else { return nil }
        return arguments[index + 1]
    }

    static func run(_ arguments: [String]) -> Bool {
        guard let path = value(arguments, "--product-eval"), let text = try? String(contentsOfFile: path, encoding: .utf8) else {
            print("--product-eval <tsv> の表が読めません")
            return false
        }
        // --zenzai: on (既定)・off (設定 OFF)・no-model (設定は ON だがモデルが無い)・suspended (設定は ON だが遅くて休んでいる)。要件 195 で、後ろの 3 つの答えが同じかを見る
        let zenzaiMode = value(arguments, "--zenzai") ?? "on"
        guard ["on", "off", "no-model", "suspended"].contains(zenzaiMode) else {
            print("--zenzai は on・off・no-model・suspended です")
            return false
        }
        let needsWeights = zenzaiMode == "on" || zenzaiMode == "suspended"
        let weights = value(arguments, "--weights")
        guard weights != nil || !needsWeights else {
            print("--weights <zenz の GGUF> が必要です (Zenzai ON で測る)")
            return false
        }
        zenzaiSetting = zenzaiMode != "off"
        let condition = value(arguments, "--condition") ?? "a"
        guard ["a", "b", "c", "d", "e"].contains(condition) else {
            print("--condition は a〜e です")
            return false
        }
        let learnTimes = condition == "d" ? max(Int(value(arguments, "--learn-times") ?? "3") ?? 3, 1) : 1
        let learnWait = Double(value(arguments, "--learn-wait") ?? "1.5") ?? 1.5
        var rows = parse(text)
        if let id = value(arguments, "--row") { rows = rows.filter { $0.id == id } }
        guard !rows.isEmpty else {
            print("測る行がありません")
            return false
        }
        var registerAll: [(reading: String, word: String)] = []
        if let allPath = value(arguments, "--register-all") {
            guard let allText = try? String(contentsOfFile: allPath, encoding: .utf8) else {
                print("--register-all の表が読めません: \(allPath)")
                return false
            }
            registerAll = parse(allText).flatMap(\.words)
        }

        // 一時フォルダー (Core の分と azooKey の分)。終わったら消す
        let base = FileManager.default.temporaryDirectory.appendingPathComponent("meltype-product-eval-\(getpid())", isDirectory: true)
        let dataDirectory = base.appendingPathComponent("data", isDirectory: true)
        let memoryDirectory = base.appendingPathComponent("azooKey", isDirectory: true)
        do {
            try FileManager.default.createDirectory(at: dataDirectory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            try FileManager.default.createDirectory(at: memoryDirectory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        } catch {
            print("一時フォルダーを作れません: \(error.localizedDescription)")
            return false
        }
        defer { try? FileManager.default.removeItem(at: base) }
        // 本体を読む前に置く (本体は最初に使うときに MELTYPE_DATA_DIR を読む)
        setenv("MELTYPE_DATA_DIR", dataDirectory.path, 1)

        // モデルなしのときは、用意を始めていない (使えない) 入れ物だけを作る。poll を呼ばないので通信しない
        let emptyDirectory = base.appendingPathComponent("no-model/data", isDirectory: true)
        guard let zenzai = needsWeights ? weights.flatMap({ ConvertEval.makeZenzai(weights: $0) })
            : ZenzaiModel(source: .production, dataDirectory: { emptyDirectory }, turnOffSetting: { false }) else {
            print("Zenzai のモデルの検査が通りませんでした (--weights のファイルを確認してください)")
            return false
        }
        defer { try? FileManager.default.removeItem(at: zenzai.modelsDirectory.deletingLastPathComponent()) }
        // --light <GGUF>: 軽いモデル (要件 201) を使う。検査は製品と同じ。遅くても休ませず (途中からモデルなしの数字が混ざらないように)、遅いキーの数を最後に出す
        let light = value(arguments, "--light").map { ZenzaiLightModel(url: URL(fileURLWithPath: $0), slowSeconds: .infinity) }
        MeltypeConverter.measurementShared = MeltypeConverter(
            dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
            memoryDirectory: memoryDirectory, incremental: true, zenzai: zenzai, zenzaiEnabled: { ProductEval.zenzaiSetting }, light: light)

        let core = NativeCore.shared
        // 保存場所は、初期化とセッションを作る前に確かめる (MELTYPE_DATA_DIR が効いていなければ、利用者のフォルダーを読む前に止める)
        guard core.dataDirectory.map({ URL(fileURLWithPath: $0).standardizedFileURL.path }) == dataDirectory.standardizedFileURL.path else {
            print("本体の保存場所が一時フォルダーになっていません (\(core.dataDirectory ?? "nil"))。測らずに終わります")
            return false
        }
        core.initialize()
        guard core.isCompatible, let session = core.createSession() else {
            print("本体 (libMeltypeNative.dylib) を使えません。build/Meltype.app/Contents/MacOS/Meltype から起動してください")
            return false
        }
        defer { core.destroySession(session) }
        guard core.setZenzaiEnabled(zenzaiSetting) else {
            print("一時フォルダーの設定で Zenzai を切り替えられませんでした")
            return false
        }
        // 製品 (main.swift) と同じく、使えるかを本体に知らせる
        zenzai.onUsableChange = { core.setZenzaiAvailable($0) }
        core.setZenzaiAvailable(zenzai.isUsable)
        if let light {
            light.onActiveChange = { core.setLightModelActive($0) }
            var checked = false
            light.start { checked = true }
            while !checked { RunLoop.main.run(until: Date().addingTimeInterval(0.05)) }
            guard light.isActive else {
                print("軽いモデルの検査が通りませんでした (--light のファイルを確認してください)")
                return false
            }
        }
        _ = core.setApp(session, bundleIdentifier: "com.apple.TextEdit")
        // 要件 164: 1 打鍵で操作の番号が 1 進む (進まないと、続けて打ったキーが 1 キーに見えて、遅さの休みが働かない)
        let serial = MeltypeConverter.keySerial
        _ = press(core, session, vk: vkEscape, character: 0x1B)
        guard MeltypeConverter.keySerial == serial + 1 else {
            print("1 打鍵で操作の番号が 1 進みませんでした (\(MeltypeConverter.keySerial - serial))")
            return false
        }
        _ = MeltypeConverter.shared.clauses(for: "きょうはいいてんき", context: nil)   // ウォームアップ
        MeltypeConverter.shared.endComposition()
        if zenzaiMode == "suspended" { zenzai.suspend(reason: "計測で止めた (要件 195)") }
        print("# summary 製品の経路 (Core + azooKey、Zenzai \(zenzaiMode))。条件 \(condition)\(condition == "d" ? " (学習 \(learnTimes) 回)" : "")")
        // 切り分け (計測だけ、2026-11-30 の落ちた件の調査): Zenzai がこのプロセスで止められたか (安全弁) を、操作のたびに出す
        let traceZenzai = arguments.contains("--trace-zenzai")
        func noteZenzai(_ label: String) {
            if traceZenzai { print("# zenzai \(label) usable=\(zenzai.isUsable)"); fflush(stdout) }   // 落ちても残るよう、すぐ書き出す
        }
        // 切り分け: 同じ読みを Zenzai ありで変換したあと、Zenzai を使えなくして、2 回目の要求を出す。
        // --repro-suspend suspend: 安全弁と同じ suspend で止めてすぐ / suspend-end: 止めたあと組版を終えてから /
        //   off: 計測の口の Zenzai の設定を OFF にしてすぐ / off-end: OFF にしたあと組版を終えてから / none: 止めない (対照)。
        // --repro-second (要件 061): 2 回目の要求。result = 結果の要求 (rawMainResults、既定) / predict = 予測の要求 (predictions) /
        //   key = 製品の 1 キーと同じ順番 (予測 → ライブ変換 (clauses)) / append = 読みを 1 文字 (あ) 足した結果の要求。
        //   cycle (要件 164): 止めて 2 回目の要求 → 戻して 2 回目の要求、を 3 回繰り返す (休みから自動・手動で戻るときと同じ順番)。
        // suspend は (cycle でなければ) 戻さないので、--row で 1 行ずつ別のプロセスで流す (表全体を流すと、2 行目からは 1 回目も Zenzai なしになる)
        if let mode = value(arguments, "--repro-suspend") {
            let second = value(arguments, "--repro-second") ?? "result"
            guard ["none", "suspend", "suspend-end", "off", "off-end", "cycle"].contains(mode), ["result", "predict", "key", "append"].contains(second) else {
                print("--repro-suspend は none / suspend / suspend-end / off / off-end / cycle、--repro-second は result / predict / key / append です")
                return false
            }
            let converter = MeltypeConverter.shared
            for row in rows {
                let first = converter.clauses(for: row.reading, context: nil).map(\.text).joined()
                print("# repro \(row.id) 1 回目 (Zenzai あり、usable=\(zenzai.isUsable)): \(first)")
                if mode.hasPrefix("suspend") { zenzai.suspend(reason: "計測で止めた (切り分け)") }
                if mode.hasPrefix("off") { ProductEval.zenzaiSetting = false }
                if mode.hasSuffix("-end") { converter.endComposition() }
                let before = converter.measurementEndCompositionCount
                fflush(stdout)
                func request() -> String {
                    switch second {
                    case "predict": return converter.predictions(for: row.reading).first ?? ""
                    case "key":
                        _ = converter.predictions(for: row.reading)
                        return converter.clauses(for: row.reading, context: nil).map(\.text).joined()
                    case "append": return converter.rawMainResults(for: row.reading + "あ").first?.text ?? ""
                    default: return converter.rawMainResults(for: row.reading).first?.text ?? ""
                    }
                }
                if mode == "cycle" {
                    for _ in 0..<3 {
                        zenzai.suspend(reason: "計測で止めた (切り分け)")
                        _ = request()
                        guard converter.resumeZenzaiNow() else {
                            print("# repro \(row.id) 戻せませんでした")
                            return false
                        }
                        _ = request()
                    }
                }
                let answer = request()
                print("# repro \(row.id) 2 回目 (\(mode)・\(second)、usable=\(zenzai.isUsable)、設定=\(ProductEval.zenzaiSetting ? "ON" : "OFF")、2 回目の間に組版を捨てた回数 \(converter.measurementEndCompositionCount - before)): \(answer)")
                converter.endComposition()
            }
            return true
        }

        for word in registerAll {
            let reason = core.addUserWord(session, reading: word.reading, word: word.word)
            print("# register \(word.reading)=\(word.word): \(reason ?? "登録した")")
        }

        // 要件 166: 1 語を学習してすぐ、自分に終了の合図 (SIGTERM) を送る。学習がファイルに残るかは、呼んだ側 (tools/check-learning-exit.sh) が見る
        if arguments.contains("--exit-after-learn"), let word = rows.first?.words.first {
            print("# exit-after-learn data=\(dataDirectory.path)")
            print("# learn \(learn(core: core, session: session, reading: word.reading, word: word.word)) \(word.reading)=\(word.word)")
            print("# before-signal conversions=\(FileManager.default.fileExists(atPath: dataDirectory.appendingPathComponent("conversions.json").path))")
            fflush(stdout)
            if !arguments.contains("--no-flush") { LearningFlush.start() }
            kill(getpid(), SIGTERM)
            RunLoop.main.run(until: Date().addingTimeInterval(5))
            print("# 終了の合図で終わりませんでした")
            return false
        }

        for row in rows {
            if condition == "b" || condition == "e" {
                for word in row.words {
                    let reason = core.addUserWord(session, reading: word.reading, word: word.word)
                    print("# register \(row.id) \(word.reading)=\(word.word): \(reason ?? "登録した")")
                }
            }
            if condition == "c" || condition == "d" || condition == "e" {
                for time in 1...learnTimes {
                    for word in row.words {
                        let result = learn(core: core, session: session, reading: word.reading, word: word.word)
                        print("# learn \(row.id) \(time) \(word.reading)=\(word.word): \(result)")
                        noteZenzai("学習のあと")
                        waitForLearning(seconds: learnWait)
                    }
                }
                let suggestions = core.suggestions(session).map { "\($0.reading)=\($0.word)" }
                print("# suggest \(row.id): \(suggestions.isEmpty ? "なし" : suggestions.joined(separator: " "))")
            }
            let start = Date()
            guard let top = convert(core: core, session: session, reading: row.reading, context: row.context) else {
                print("# untypable \(row.id)")
                continue
            }
            let ms = Date().timeIntervalSince(start) * 1000
            noteZenzai("変換のあと")
            let hit = row.accepted.contains(top)
            let wordsShown = !row.words.isEmpty && row.words.allSatisfy { top.contains($0.word) }
            print("\(row.id)\t\(hit ? 1 : 0)\t\(top.replacingOccurrences(of: "\t", with: " "))\t\(String(format: "%.1f", ms))\t\(wordsShown ? 1 : 0)")
        }
        let keys = keyMilliseconds.sorted()
        if !keys.isEmpty {
            print(String(format: "# summary 1 キーの時間 (ms) 中央 %.1f、95%% %.1f、最大 %.1f、0.1 秒を超えたキー %d / %d。軽いモデル %@", keys[keys.count / 2], keys[keys.count * 95 / 100],
                         keys[keys.count - 1], keys.filter { $0 > ZenzaiLightModel.slowSeconds * 1000 }.count, keys.count, light.map { $0.isActive ? "使った" : "途中で止まった" } ?? "なし"))
        }
        // 要件 061: 組版を捨てた回数と、終わりに Zenzai が使える状態か (止めたら戻らないので、true なら全部の行で使えた)
        print("# summary 組版を捨てた回数 \(MeltypeConverter.shared.measurementEndCompositionCount)、終わりに Zenzai が使える状態 \(zenzai.isUsable)")
        return true
    }

    // MARK: - キー

    private static let vkReturn: Int32 = 0x0D, vkEscape: Int32 = 0x1B, vkSpace: Int32 = 0x20, vkRight: Int32 = 0x27, vkF6: Int32 = 0x75
    private static let shiftModifier: Int32 = 1

    /// 1 キーごとの時間 (ミリ秒)。
    private static var keyMilliseconds: [Double] = []

    private static func press(_ core: NativeCore, _ session: UnsafeMutableRawPointer, vk: Int32, character: Int32 = 0, modifiers: Int32 = 0, before: String? = nil) -> SessionResult? {
        let start = Date()
        defer { keyMilliseconds.append(Date().timeIntervalSince(start) * 1000) }
        return core.handleKey(session, vk: vk, character: character, modifiers: modifiers, before: before, after: nil)
    }

    /// ローマ字の 1 文字を、製品のキーの値 (vk と文字) にする。
    private static func key(for character: Character) -> (vk: Int32, character: Int32, modifiers: Int32)? {
        guard let base = baseKey(for: character) else { return nil }
        let shifted = character.isUppercase || "?{}!()".contains(character)
        return (base.vk, base.character, shifted ? shiftModifier : 0)
    }

    private static func baseKey(for character: Character) -> (vk: Int32, character: Int32)? {
        guard let scalar = character.unicodeScalars.first, character.unicodeScalars.count == 1, scalar.isASCII else { return nil }
        let value = Int32(scalar.value)
        switch character {
        case "a"..."z": return (value - 0x20, value)
        case "A"..."Z": return (value, value)
        case "0"..."9": return (value, value)
        case "-": return (0xBD, value)
        case ",": return (0xBC, value)
        case ".": return (0xBE, value)
        case "/", "?": return (0xBF, value)
        case "[", "{": return (0xDB, value)
        case "]", "}": return (0xDD, value)
        case "!": return (0x31, value)
        case "(": return (0x38, value)
        case ")": return (0x39, value)
        default: return nil
        }
    }

    /// 読みを打って F6・Space で変換し、第一候補 (文節をつないだもの) を返す。そのあと Esc で取り消す。打てない文字があれば nil。
    private static func convert(core: NativeCore, session: UnsafeMutableRawPointer, reading: String, context: String) -> String? {
        guard let keys = typeable(reading) else { return nil }
        let before = context.isEmpty ? nil : context
        for k in keys { _ = press(core, session, vk: k.vk, character: k.character, modifiers: k.modifiers, before: before) }
        _ = press(core, session, vk: vkF6, before: before)
        let result = press(core, session, vk: vkSpace, character: 0x20, before: before)
        let top = result?.view.map { $0.clauses.isEmpty ? $0.text : $0.clauses.joined() }
        cancel(core: core, session: session)
        return top
    }

    /// 読みを打つキーの並び。打てない文字が 1 つでもあれば nil。
    private static func typeable(_ reading: String) -> [(vk: Int32, character: Int32, modifiers: Int32)]? {
        guard let chars = Romaji.keys(for: reading) else { return nil }
        let keys = chars.compactMap(key(for:))
        return keys.count == chars.count ? keys : nil
    }

    private static func cancel(core: NativeCore, session: UnsafeMutableRawPointer) {
        for _ in 0..<4 {
            guard let result = press(core, session, vk: vkEscape, character: 0x1B), result.view != nil else { return }
        }
        _ = core.commit(session)   // 取り消せなかったら確定して空にする (通常は起きない。起きたら測る文を学習しうるので知らせる)
        print("# warn Esc で取り消せず、確定して空にした (この行の後ろの結果は学習の影響を受けうる)")
    }

    /// 語の読みだけを打って変換し、文節を 1 つにまとめてから、候補の一覧で語を選んで Return で確定する。
    private static func learn(core: NativeCore, session: UnsafeMutableRawPointer, reading: String, word: String) -> String {
        guard let keys = typeable(reading) else { return "打てない読み" }
        for k in keys { _ = press(core, session, vk: k.vk, character: k.character, modifiers: k.modifiers) }
        _ = press(core, session, vk: vkF6)
        guard var view = press(core, session, vk: vkSpace, character: 0x20)?.view else {
            cancel(core: core, session: session)
            return "変換できなかった"
        }
        var tries = 0
        while view.clauses.count > 1 && tries < reading.count {
            guard let next = press(core, session, vk: vkRight, modifiers: shiftModifier)?.view else { break }
            view = next
            tries += 1
        }
        guard view.clauses.count == 1, let index = view.candidates.firstIndex(of: word) else {
            cancel(core: core, session: session)
            return view.clauses.count == 1 ? "候補に無い" : "文節を 1 つにできない"
        }
        // はじめから第一候補なら、候補を選ばずに Return で確定する (ふつうの確定と同じ。選ぶと Core は「選び直した」として数える)
        let first = index == 0 && view.clauses == [word]
        if !first { _ = core.selectCandidate(session, index: index) }
        let committed = press(core, session, vk: vkReturn, character: 0x0D)?.commits.map(\.text).joined() ?? ""
        if committed != word {
            cancel(core: core, session: session)
            return "確定した文字が違う (\(committed))"
        }
        return first ? "確定した (はじめから第一候補。選ばずに Return)" : "確定した (\(index + 1) 番目から選んだ)"
    }

    /// Core は確定のあと裏のスレッドで azooKey の学習を呼び、Swift はメインキューで終える。その間メインの RunLoop を回す。
    private static func waitForLearning(seconds: Double) {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end { RunLoop.main.run(until: Date().addingTimeInterval(0.05)) }
    }
}

/// ひらがなの読み → ローマ字 (計測で打つため)。製品のローマ字表で打てる形 (ん は nn、小さい字は x を付ける)。
enum Romaji {
    private static let table: [String: String] = {
        var t: [String: String] = [:]
        let rows: [(String, [String])] = [
            ("", ["a", "i", "u", "e", "o"]), ("k", ["a", "i", "u", "e", "o"]), ("s", ["a", "i", "u", "e", "o"]),
            ("t", ["a", "i", "u", "e", "o"]), ("n", ["a", "i", "u", "e", "o"]), ("h", ["a", "i", "u", "e", "o"]),
            ("m", ["a", "i", "u", "e", "o"]), ("r", ["a", "i", "u", "e", "o"]), ("g", ["a", "i", "u", "e", "o"]),
            ("z", ["a", "i", "u", "e", "o"]), ("d", ["a", "i", "u", "e", "o"]), ("b", ["a", "i", "u", "e", "o"]),
            ("p", ["a", "i", "u", "e", "o"]),
        ]
        let kana = ["あいうえお", "かきくけこ", "さしすせそ", "たちつてと", "なにぬねの", "はひふへほ", "まみむめも", "らりるれろ",
                    "がぎぐげご", "ざじずぜぞ", "だぢづでど", "ばびぶべぼ", "ぱぴぷぺぽ"]
        for (row, line) in zip(rows, kana) {
            for (vowel, ch) in zip(row.1, line) { t[String(ch)] = row.0 + vowel }
        }
        t["し"] = "si"; t["ち"] = "ti"; t["つ"] = "tu"; t["ふ"] = "hu"; t["じ"] = "zi"; t["ぢ"] = "di"; t["づ"] = "du"
        for (k, v) in [("や", "ya"), ("ゆ", "yu"), ("よ", "yo"), ("わ", "wa"), ("を", "wo"), ("ん", "nn"), ("ゔ", "vu"), ("ー", "-"),
                       ("ぁ", "xa"), ("ぃ", "xi"), ("ぅ", "xu"), ("ぇ", "xe"), ("ぉ", "xo"), ("ゃ", "xya"), ("ゅ", "xyu"), ("ょ", "xyo"),
                       ("っ", "xtu"), ("ゎ", "xwa"), ("、", ","), ("。", "."), ("「", "["), ("」", "]"), ("・", "/"), ("？", "?"),
                       ("！", "!"), ("（", "("), ("）", ")")] { t[k] = v }
        // 拗音・外来語の音 (2 文字で 1 音)
        let youon: [(String, String)] = [("き", "ky"), ("し", "sy"), ("ち", "ty"), ("に", "ny"), ("ひ", "hy"), ("み", "my"), ("り", "ry"),
                                         ("ぎ", "gy"), ("じ", "zy"), ("ぢ", "dy"), ("び", "by"), ("ぴ", "py")]
        for (head, roma) in youon {
            t[head + "ゃ"] = roma + "a"; t[head + "ゅ"] = roma + "u"; t[head + "ょ"] = roma + "o"
        }
        for (k, v) in [("しぇ", "sye"), ("ちぇ", "tye"), ("じぇ", "zye"), ("てぃ", "thi"), ("でぃ", "dhi"), ("とぅ", "twu"), ("どぅ", "dwu"),
                       ("ふぁ", "fa"), ("ふぃ", "fi"), ("ふぇ", "fe"), ("ふぉ", "fo"), ("うぃ", "wi"), ("うぇ", "we"), ("うぉ", "who"),
                       ("ゔぁ", "va"), ("ゔぃ", "vi"), ("ゔぇ", "ve"), ("ゔぉ", "vo"), ("てゅ", "thu"), ("でゅ", "dhu")] { t[k] = v }
        return t
    }()

    /// 読みを打つ文字の並びにする。表に無い文字があれば nil。数字・半角英字・ローマ字にした記号はそのまま。
    static func keys(for reading: String) -> [Character]? {
        let chars = Array(reading)
        var out = ""
        var index = 0
        while index < chars.count {
            let c = chars[index]
            if index + 1 < chars.count, let pair = table[String(chars[index]) + String(chars[index + 1])] {
                out += pair
                index += 2
                continue
            }
            if c == "っ", index + 1 < chars.count {
                // 次の音の頭の子音を重ねる (母音・ん・記号の前は xtu)
                let next = index + 2 < chars.count ? (table[String(chars[index + 1]) + String(chars[index + 2])] ?? table[String(chars[index + 1])]) : table[String(chars[index + 1])]
                if let next, let head = next.first, head.isLetter, !"aiueonx".contains(head) {
                    out.append(head)
                    index += 1
                    continue
                }
            }
            if let single = table[String(c)] {
                out += single
            } else if c.isASCII, c.isLetter || c.isNumber {
                out.append(c)
            } else if let digit = c.wholeNumberValue, ("０"..."９").contains(c) {
                out += String(digit)
            } else {
                return nil
            }
            index += 1
        }
        return Array(out)
    }
}
