// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import CryptoKit
import Foundation
import MeltypeDictionaryKit

/// `MeltypeIME --zenzai-self-test`: Zenzai のモデルの取得 (ZenzaiModel) の 3 つの状態 (ダウンロード中・失敗・準備完了) を、
/// 一時フォルダーとローカルの file: URL で確かめる (通信しない・設定や導入済みの Meltype に触らない)。
/// `--network` を付けると、本物の URL から 1 回だけ取得し、サイズと SHA-256 が固定した値と合うことも確かめる (約 72 MB)。
enum ZenzaiSelfTest {
    private static var failures: [String] = []

    private static func check(_ condition: Bool, _ message: String) {
        print("[\(condition ? "PASS" : "FAIL")] \(message)")
        if !condition { failures.append(message) }
    }

    /// メインのループを回して、model の取得が終わる (isBusy が false になる) のを待つ。
    private static func wait(_ model: ZenzaiModel, seconds: TimeInterval) -> Bool {
        let limit = Date().addingTimeInterval(seconds)
        while model.isBusy && Date() < limit { RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.05)) }
        return !model.isBusy
    }

    /// メインのループを seconds 秒回す (自動で戻す予約を働かせる)。
    private static func pump(_ seconds: TimeInterval) {
        let limit = Date().addingTimeInterval(seconds)
        while Date() < limit { RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.05)) }
    }

    private static func status(_ model: ZenzaiModel) -> ZenzaiStatus? {
        (try? Data(contentsOf: model.statusFile)).flatMap { ZenzaiStatus(data: $0) }
    }

    private static func permissions(_ url: URL) -> Int? {
        ((try? FileManager.default.attributesOfItem(atPath: url.path))?[.posixPermissions] as? NSNumber)?.intValue
    }

    private static func hex(_ data: Data) -> String { SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined() }

    /// 設定を OFF に戻す処理が呼ばれた回数。
    private final class Counter { var count = 0 }

    private static func makeModel(_ directory: URL, source: ZenzaiModel.Source, offCalls: Counter) -> ZenzaiModel {
        ZenzaiModel(source: source, dataDirectory: { directory }, turnOffSetting: { offCalls.count += 1; return true })
    }

    private static func convertCheck(root: URL, weights: URL, cases: URL, offCalls: Counter) {
        guard let weightData = try? Data(contentsOf: weights), let table = try? String(contentsOfFile: cases.path, encoding: .utf8) else {
            check(false, "(変換) 重みか正解表を読めない")
            return
        }
        let dir = root.appendingPathComponent("convert", isDirectory: true)
        let source = ZenzaiModel.Source(url: weights, size: Int64(weightData.count), sha256: hex(weightData), allowedHost: { _ in false },
                                        allowedSchemes: ["file"], fileName: "zenz-test.gguf")
        let model = makeModel(dir, source: source, offCalls: offCalls)
        model.poll(enabled: true)
        check(wait(model, seconds: 120) && model.isUsable, "(変換) 重みを取得と同じ検査で用意できる")
        guard model.isUsable else { return }
        // 列: category reading expected left_context note accepted。先頭 (見出し) は飛ばす。accepted は | 区切りの別の正解 (あれば)
        let rows: [(reading: String, accepted: Set<String>, context: String)] = table.split(separator: "\n").dropFirst().compactMap { line in
            let columns = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            guard columns.count >= 4, !columns[1].isEmpty else { return nil }
            let extra = columns.count > 5 ? columns[5].split(separator: "|").map(String.init) : []
            return (columns[1], Set([columns[2]] + extra), String(columns[3].suffix(10)))
        }
        func run(zenzai: Bool) -> (hits: Int, p95: Double) {
            let memory = root.appendingPathComponent("memory-\(zenzai)", isDirectory: true)
            let converter = MeltypeConverter(dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
                                             memoryDirectory: memory, incremental: true, zenzai: zenzai ? model : nil, zenzaiEnabled: { zenzai })
            var hits = 0
            var times: [Double] = []
            for row in rows {
                converter.endComposition()
                let start = Date()
                let top = converter.clauses(for: row.reading, context: row.context.isEmpty ? nil : row.context).map(\.text).joined()
                times.append(Date().timeIntervalSince(start) * 1000)
                if row.accepted.contains(top) { hits += 1 }
            }
            times.sort()
            return (hits, times[min(times.count - 1, Int(Double(times.count) * 0.95))])
        }
        let off = run(zenzai: false)
        let on = run(zenzai: true)
        print("  変換 (\(rows.count) 文、第一候補の完全一致。1 回の変換の時間): Zenzai なし \(off.hits) 件 (p95 \(String(format: "%.1f", off.p95)) ms) → あり \(on.hits) 件 (p95 \(String(format: "%.1f", on.p95)) ms)")
        check(!rows.isEmpty && on.hits > off.hits, "(変換) Zenzai を ON にすると、第一候補の一致が増える (製品の経路で効いている)")
        check(model.isUsable, "(変換) 計測のあいだ、安全弁で止められていない")
        // 要件 195: 速さの確認は、同じ文をもう一度試しても、覚えた結果で速く見えない (毎回推論する)
        do {
            let trial = MeltypeConverter(dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
                                         memoryDirectory: root.appendingPathComponent("memory-trial", isDirectory: true), incremental: true,
                                         zenzai: model, zenzaiEnabled: { false })
            _ = trial.measureZenzaiIfIdle(ZenzaiTrial.loadingReading)
            func total() -> Double { ZenzaiTrial.readings.compactMap { trial.measureZenzaiIfIdle($0) }.reduce(0, +) }
            _ = total()   // 温まるまで
            let first = total()
            let second = total()
            print("  速さの確認の 20 文: 1 回目 \(Int(first)) ms、2 回目 \(Int(second)) ms")
            check(first > 0 && second > first * 0.4, "(変換) 速さの確認は、同じ文を試し直しても、覚えた結果で速く見えない (要件 195)")
        }
        // 要件 061: Zenzai を使えなくした直後に、同じ読みをもう一度変換しても落ちない (落ちるとこの自己テストごと止まる)。
        // 上の「安全弁で止められていない」の確認の後に置き、止めるのは設定の側 (zenzaiEnabled) だけにする (model は止めない)。
        var enabled = true
        let switcher = MeltypeConverter(dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
                                        memoryDirectory: root.appendingPathComponent("memory-switch", isDirectory: true), incremental: true,
                                        zenzai: model, zenzaiEnabled: { enabled })
        let switchRows = rows.prefix(40)
        var answered = 0
        for row in switchRows {
            switcher.endComposition()
            enabled = true
            _ = switcher.clauses(for: row.reading, context: nil)
            enabled = false
            if !switcher.rawMainResults(for: row.reading).isEmpty { answered += 1 }
            _ = switcher.predictions(for: row.reading)   // 予測の要求 (キャッシュを通らない) も同じ読みで
        }
        // 要件 164: 休む → 戻す を同じ読みのまま繰り返しても落ちない (組版は、切り替わるたびに要求の前に捨てる)
        enabled = true
        var cycled = 0
        for row in switchRows.prefix(20) {
            switcher.endComposition()
            var ok = true
            for _ in 0..<3 {
                if switcher.rawMainResults(for: row.reading).isEmpty { ok = false }
                let before = switcher.measurementEndCompositionCount
                model.suspend(reason: "変換が遅いため一時的に OFF")
                if switcher.rawMainResults(for: row.reading).isEmpty { ok = false }
                if switcher.measurementEndCompositionCount != before + 1 { ok = false }
                if !switcher.resumeZenzaiNow() { ok = false }
                if switcher.rawMainResults(for: row.reading).isEmpty { ok = false }
                if switcher.measurementEndCompositionCount != before + 2 { ok = false }
            }
            if ok { cycled += 1 }
        }
        check(!switchRows.isEmpty && cycled == switchRows.prefix(20).count, "(変換) 休む → 戻す を同じ読みで繰り返しても落ちず、切り替わるたびに組版を捨てる (\(cycled)/\(switchRows.prefix(20).count) 文。要件 164)")
        check(!switchRows.isEmpty && answered == switchRows.count, "(変換) Zenzai を使えなくした直後に同じ読みを変換しても落ちず、結果が出る (\(answered)/\(switchRows.count) 文。要件 061)")
    }

    // ---- 新しく入れた人だけ、最初から ON にする (ZenzaiSetup。要件 195) ----

    /// 1 回の IME の起動のつもり。設定 (config.json の代わり) と測る速さは、起動をまたいで残す (Shared)。
    private final class Launch {
        final class Shared {
            var setting = false
            var milliseconds: Double? = 10   // nil は、打っている途中
            var writes: [Bool] = []
            var measured = 0
            var canWrite = true   // config.json を書けるか
        }
        let setup: ZenzaiSetup
        let model: ZenzaiModel
        let shared: Shared
        let offCalls = Counter()

        init(_ directory: URL, source: ZenzaiModel.Source, bundled: URL?, shared: Shared) {
            self.shared = shared
            let setup = ZenzaiSetup(dataDirectory: { directory }, oldDirectory: directory.deletingLastPathComponent().appendingPathComponent(directory.lastPathComponent + "-old"),
                                    bundledModel: bundled,
                                    writeSetting: { if shared.canWrite { shared.setting = $0; shared.writes.append($0) }; return shared.canWrite },
                                    measure: { _ in
                                        guard let value = shared.milliseconds else { return nil }
                                        shared.measured += 1
                                        return value
                                    },
                                    timing: ZenzaiSetup.Timing(first: 0.05, retry: 0.3, step: 0.01, settleLimit: 0.5))
            self.setup = setup
            let calls = offCalls
            model = ZenzaiModel(source: source, dataDirectory: { directory }, turnOffSetting: { calls.count += 1; shared.setting = false; return true },
                                bundled: bundled, mayDownload: { setup.mayDownload })
            setup.prepare()
            setup.attach(to: model)
        }

        /// 設定の見張りの 1 回分 (ZenzaiModel.tick と同じ順)。
        func tick() { model.poll(enabled: setup.observe(shared.setting)) }

        /// condition になるまで、見張りを回しながら待つ。
        func run(seconds: TimeInterval = 15, until condition: () -> Bool) -> Bool {
            let limit = Date().addingTimeInterval(seconds)
            while Date() < limit {
                tick()
                if condition() { return true }
                RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.02))
            }
            return false
        }

        /// 自動で ON になる (設定を書く) まで進め、書いた値を見張りが見る前に止める。
        func runUntilWritten() -> Bool {
            guard run(until: { model.isReady }) else { return false }
            let limit = Date().addingTimeInterval(15)
            while shared.writes.isEmpty && Date() < limit { RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.01)) }
            return state == .on
        }

        func settle(_ seconds: TimeInterval) { _ = run(seconds: seconds) { false } }
        var state: ZenzaiSetup.State? { setup.record?.state }
    }

    private static func setupChecks(root: URL, payload: Data, source: ZenzaiModel.Source) {
        let manager = FileManager.default
        let bundled = root.appendingPathComponent("bundled.gguf")
        try? payload.write(to: bundled)
        let broken = root.appendingPathComponent("bundled-broken.gguf")
        try? Data(payload.reversed()).write(to: broken)
        func directory(_ name: String) -> URL { root.appendingPathComponent("setup-" + name, isDirectory: true) }
        func recordFile(_ dir: URL) -> URL { dir.appendingPathComponent(ZenzaiSetup.fileName) }

        // 新しい人かの見分け
        do {
            let dir = directory("eligible")
            let old = directory("eligible-old")
            func isNew(_ model: URL? = bundled) -> Bool { ZenzaiSetup.isNewUser(dataDirectory: dir, oldDirectory: old, bundledModel: model) }
            check(isNew(), "(新しい人) データフォルダーが無い")
            check(!isNew(nil) && !isNew(root.appendingPathComponent("none.gguf")), "(新しい人) モデルが同梱されていなければ、対象にしない")
            try? manager.createDirectory(at: dir, withIntermediateDirectories: true)
            check(isNew(), "(新しい人) データフォルダーが空")
            try? Data().write(to: dir.appendingPathComponent(".DS_Store"))
            check(isNew(), "(新しい人) Finder の .DS_Store だけなら空とみなす")
            try? Data("{}".utf8).write(to: dir.appendingPathComponent("config.json"))
            check(!isNew(), "(今の利用者) 何か 1 つでもあれば、対象にしない")
            try? manager.removeItem(at: dir)
            try? manager.createDirectory(at: old, withIntermediateDirectories: true)
            check(!isNew(), "(今の利用者) 旧名のフォルダーがあれば、対象にしない")
        }

        // 速い Mac: 自動で ON。通信しない
        do {
            let dir = directory("fast")
            let shared = Launch.Shared()
            let launch = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(launch.state == .checking && manager.fileExists(atPath: recordFile(dir).path) && permissions(recordFile(dir)) == 0o600 && permissions(dir) == 0o700, "(自動) 確認中の記録を残す (0600、フォルダーは 0700)")
            check(launch.run { launch.model.isReady }, "(自動) 同梱のモデルを用意できる")
            check(status(launch.model)?.state == .trial && !shared.setting, "(自動) 確かめ終わるまで、設定は OFF で『速さを確認中』")
            check((try? Data(contentsOf: launch.model.weightURL)) == payload && permissions(launch.model.weightURL) == 0o600 && permissions(launch.model.modelsDirectory) == 0o700, "(自動) 同梱のモデルを models へ写す (0600、フォルダーは 0700)")
            check(launch.run { launch.state == .on }, "(自動) 速ければ ON にする")
            launch.settle(0.1)
            check(shared.setting && shared.writes == [true] && status(launch.model)?.state == .ready && launch.model.isUsable, "(自動) 設定を 1 回だけ ON にし、『準備できました』")
            check(shared.measured == ZenzaiTrial.readings.count + 1, "(自動) 読み込みの 1 回と、決めた文の数だけ試す (\(shared.measured))")
            check(launch.model.downloadCount == 0 && launch.offCalls.count == 0, "(自動) 通信しない")
            // 起動し直しても、試し直さない・設定を書かない。同梱が消えても (更新) 使い続ける
            let again = Launch(dir, source: source, bundled: nil, shared: shared)
            check(again.run { again.model.isUsable } && again.state == .on && shared.writes == [true] && again.model.downloadCount == 0, "(自動) 起動し直しても ON のまま、写したモデルを使う")
            // 本人が OFF にした → 起動し直しても OFF のまま
            shared.setting = false
            again.tick()
            check(again.state == .user && status(again.model)?.state == .off, "(本人) 自動で ON のあと OFF にしたら、手を引く")
            let third = Launch(dir, source: source, bundled: bundled, shared: shared)
            third.settle(0.3)
            check(third.state == .user && !shared.setting && shared.writes == [true] && !third.model.isReady, "(本人) 起動し直しても OFF のまま")
        }

        // 設定の読み直しが遅れても、本人の変更と取り違えない
        do {
            let dir = directory("lag")
            let shared = Launch.Shared()
            let launch = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(launch.runUntilWritten(), "(遅れ) ON になる")
            check(launch.setup.observe(false) && launch.state == .on, "(遅れ) 書いた直後に古い値 (OFF) が見えても、ON とみなす")
            check(launch.setup.observe(true) && !launch.setup.observe(false) && launch.state == .user, "(遅れ) 書いた値が見えたあとの OFF は、本人の変更")
            let other = Launch(directory("lag-limit"), source: source, bundled: bundled, shared: Launch.Shared())
            check(other.runUntilWritten(), "(遅れ) ON になる (2)")
            pump(0.6)
            check(!other.setup.observe(false) && other.state == .user, "(遅れ) 書いた値が見えないまま時間がたったら、本人の変更とみなす")
        }

        // 設定・記録を書けない
        do {
            let shared = Launch.Shared()
            shared.canWrite = false
            let launch = Launch(directory("unwritable"), source: source, bundled: bundled, shared: shared)
            check(launch.run { shared.measured > ZenzaiTrial.readings.count }, "(書けない) 前提: 速さは足りる")
            launch.settle(0.1)
            check(launch.state == .checking && !shared.setting && status(launch.model)?.state == .trial, "(書けない) 設定を書けなければ、確認中のまま (『準備できました』と出さない)")
            shared.canWrite = true
            check(launch.run { launch.state == .on } && shared.setting && launch.model.downloadCount == 0, "(書けない) 書けるようになったら、やり直して ON にする")
            let dir = directory("damaged-record")
            try? manager.createDirectory(at: dir, withIntermediateDirectories: true)
            try? Data("{".utf8).write(to: recordFile(dir))
            let on = Launch.Shared()
            on.setting = true
            let damaged = Launch(dir, source: source, bundled: nil, shared: on)
            check(damaged.run { damaged.model.isMissing } && damaged.model.downloadCount == 0 && on.setting && on.writes.isEmpty, "(記録が壊れた) 設定に触らず、頼まれずに取得しない")
        }

        // 遅い Mac: 2 回とも遅ければ OFF のまま
        do {
            let dir = directory("slow")
            let shared = Launch.Shared()
            shared.milliseconds = ZenzaiTrial.limit * 3
            let launch = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(launch.run { launch.setup.record?.slowRuns == 1 } && launch.state == .checking, "(遅い) 1 回目は決めない")
            check(launch.run { launch.state == .slow }, "(遅い) 2 回目も遅ければやめる")
            launch.settle(0.1)
            check(!shared.setting && shared.writes.isEmpty && status(launch.model)?.state == .tooSlow, "(遅い) 設定は OFF のまま、理由が残る")
            let again = Launch(dir, source: source, bundled: bundled, shared: shared)
            let before = shared.measured
            again.settle(0.3)
            check(shared.measured == before && status(again.model)?.state == .tooSlow, "(遅い) 起動し直しても試さず、理由は残る")
            shared.setting = true
            check(again.run { again.model.isUsable && status(again.model)?.state == .ready } && again.state == .user, "(遅い) 自分で ON にすれば使える")
        }
        do {
            let shared = Launch.Shared()
            shared.milliseconds = ZenzaiTrial.limit * 3
            let launch = Launch(directory("slow-once"), source: source, bundled: bundled, shared: shared)
            _ = launch.run { launch.setup.record?.slowRuns == 1 }
            shared.milliseconds = 10
            check(launch.run { launch.state == .on } && shared.setting, "(遅い) 1 回目だけ遅ければ、2 回目で ON になる")
        }

        // 確認中に打つ・終わる・ほかの設定を変える
        do {
            let dir = directory("resume")
            let shared = Launch.Shared()
            shared.milliseconds = nil
            var launch: Launch? = Launch(dir, source: source, bundled: bundled, shared: shared)
            launch?.settle(0.4)
            check(launch?.state == .checking && shared.measured == 0, "(途中) 打っているあいだは試さない")
            launch = nil
            try? Data("{}".utf8).write(to: dir.appendingPathComponent("conversions.json"))   // 確定した語の学習が残った
            try? Data("{}".utf8).write(to: dir.appendingPathComponent("config.json"))        // ほかの設定を変えた (Zenzai は OFF のまま)
            shared.milliseconds = 10
            let again = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(again.state == .checking && again.run { again.state == .on } && shared.setting, "(途中) 終わっても、次の起動で続きから確かめて ON にする")
        }
        do {
            let shared = Launch.Shared()
            shared.milliseconds = nil
            let launch = Launch(directory("user-on"), source: source, bundled: bundled, shared: shared)
            _ = launch.run { launch.model.isReady }
            shared.setting = true
            launch.tick()
            shared.milliseconds = ZenzaiTrial.limit * 3
            launch.settle(0.3)
            check(launch.state == .user && shared.setting && shared.writes.isEmpty && status(launch.model)?.state == .ready && shared.measured == 0, "(本人) 確認中に自分で ON にしたら、確認をやめて ON のまま")
        }

        // 今の利用者・同梱なし・壊れた同梱
        do {
            let dir = directory("existing")
            try? manager.createDirectory(at: dir, withIntermediateDirectories: true)
            try? Data("{}".utf8).write(to: dir.appendingPathComponent("config.json"))
            let shared = Launch.Shared()
            let launch = Launch(dir, source: source, bundled: bundled, shared: shared)
            launch.settle(0.3)
            check(launch.state == nil && !manager.fileExists(atPath: recordFile(dir).path) && !shared.setting && shared.writes.isEmpty && !launch.model.isReady && !manager.fileExists(atPath: launch.model.modelsDirectory.path), "(今の利用者) 何も書かず、何も用意しない")
            let none = directory("no-bundle")
            let other = Launch(none, source: source, bundled: nil, shared: Launch.Shared())
            other.settle(0.3)
            check(other.state == nil && !other.shared.setting && !manager.fileExists(atPath: none.path), "(同梱なし) OFF のまま、フォルダーも作らない")
            let damaged = Launch(directory("broken"), source: source, bundled: broken, shared: Launch.Shared())
            check(damaged.run { damaged.state == .unavailable }, "(壊れた同梱) 使わない")
            damaged.settle(0.1)
            check(!damaged.shared.setting && damaged.model.downloadCount == 0 && !manager.fileExists(atPath: damaged.model.weightURL.path) && status(damaged.model)?.state == .off
                  && ((try? manager.contentsOfDirectory(atPath: damaged.model.modelsDirectory.path)) ?? []).isEmpty, "(壊れた同梱) OFF のまま、通信せず、何も残さない")
        }

        // 自動で ON の人で、合うモデルが無くなった (更新でモデルが替わった・models が消えた)
        do {
            let dir = directory("missing")
            let shared = Launch.Shared()
            let first = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(first.run { first.state == .on }, "(モデル無し) 前提: 自動で ON")
            // 新しい版: モデルの中身が替わった。前のモデルは retired で知っている
            let nextPayload = Data(payload.reversed())
            let nextFile = root.appendingPathComponent("next.gguf")
            try? nextPayload.write(to: nextFile)
            var next = ZenzaiModel.Source(url: nextFile, size: Int64(nextPayload.count), sha256: hex(nextPayload), allowedHost: { _ in false }, allowedSchemes: ["file"], fileName: "zenz-next.gguf")
            next.retired = [.init(fileName: source.fileName, size: source.size, sha256: source.sha256)]
            let updated = Launch(dir, source: next, bundled: nil, shared: shared)
            check(updated.run { updated.model.isMissing }, "(モデル無し) 取りに行かずに待つ")
            updated.settle(0.2)
            check(updated.model.downloadCount == 0 && shared.setting && updated.state == .on, "(モデル無し) 通信せず、設定も変えない")
            check(updated.model.isUsable && updated.model.activeWeightURL.lastPathComponent == source.fileName && status(updated.model)?.state == .previousModel && status(updated.model)?.offersFetch == true, "(モデル無し) 知っている前のモデルを使い続け、取得できることを出す")
            // 選んだら取得し、今の版に替わる
            updated.model.fetch()
            check(updated.model.downloadCount == 1 && updated.model.isUsable, "(モデル無し) 選んだら 1 回だけ取得する。そのあいだも前のモデルを使う")
            check(updated.run { !updated.model.isBusy } && !updated.model.isMissing && updated.model.activeWeightURL.lastPathComponent == "zenz-next.gguf" && status(updated.model)?.state == .ready, "(モデル無し) 取得したら、今の版のモデルを使う")

            // 前のモデルも無い: 使えないと知らせる (本体は OFF と同じに変換する)。取得に失敗しても、設定は変えない
            pump(0.5)   // 前のモデルの片付けが終わるのを待つ
            try? manager.removeItem(at: updated.model.modelsDirectory)
            var unreachable = next
            unreachable.url = root.appendingPathComponent("no-such-file.gguf")
            let empty = Launch(dir, source: unreachable, bundled: nil, shared: shared)
            var usable: [Bool] = []
            empty.model.onUsableChange = { usable.append($0) }
            check(empty.run { empty.model.isMissing } && !empty.model.isUsable && usable.isEmpty && empty.model.downloadCount == 0 && status(empty.model)?.state == .needsModel && shared.setting, "(モデル無し) 使えないまま、設定は ON で、取得できることを出す")
            empty.model.fetch()
            check(empty.run { !empty.model.isBusy } && status(empty.model)?.state == .failed && status(empty.model)?.offersFetch == true && shared.setting && empty.offCalls.count == 0 && empty.model.isMissing, "(モデル無し) 取得に失敗しても、設定は変えず、また選べる")
            // 本人が OFF → ON にし直したら、今までどおり取得する
            shared.setting = false
            empty.tick()
            check(empty.state == .user && status(empty.model)?.state == .off, "(モデル無し) OFF にしたら、失敗の表示を片付ける")
            shared.setting = true
            empty.tick()
            check(empty.run { empty.model.downloadCount == 2 }, "(モデル無し) 自分で ON にし直したら、今までどおり取得する")
        }

        // 自動で ON のあと、長い休みが続いた → OFF。自分で ON にした人では何もしない
        do {
            let dir = directory("demote")
            let shared = Launch.Shared()
            let launch = Launch(dir, source: source, bundled: bundled, shared: shared)
            check(launch.run { launch.state == .on }, "(長い休み) 前提: 自動で ON")
            launch.tick()
            launch.model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.2)
            check(!launch.model.isUsable && shared.setting, "(長い休み) 休むだけなら、設定は ON のまま")
            launch.model.whenTooSlow?()
            check(launch.state == .slow && !shared.setting && status(launch.model)?.state == .tooSlow, "(長い休み) 続いたら OFF にして、理由を出す")
            launch.settle(0.5)
            check(status(launch.model)?.state == .tooSlow && !shared.setting, "(長い休み) 休みが明けても、理由と OFF のまま")
            let own = Launch.Shared()
            own.setting = true
            let userDir = directory("demote-user")
            try? manager.createDirectory(at: userDir, withIntermediateDirectories: true)
            try? Data("{}".utf8).write(to: userDir.appendingPathComponent("config.json"))
            let user = Launch(userDir, source: source, bundled: nil, shared: own)
            check(user.run { user.model.isUsable } && user.model.downloadCount == 1, "(今の利用者) 自分で ON にした人は、今までどおり取得する")
            user.model.whenTooSlow?()
            check(own.setting && user.state == nil, "(今の利用者) 長い休みが続いても、設定は変えない")
        }
    }

    static func run(network: Bool) -> Bool {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("meltype-zenzai-test-\(UUID().uuidString)", isDirectory: true)
        try? FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // 取得元に見立てる、ローカルのファイル (1 MB)
        let payload = Data((0..<(1024 * 1024)).map { UInt8($0 % 251) })
        let origin = root.appendingPathComponent("origin.gguf")
        try? payload.write(to: origin)
        func local(size: Int64, sha256: String) -> ZenzaiModel.Source {
            ZenzaiModel.Source(url: origin, size: size, sha256: sha256, allowedHost: { _ in false }, allowedSchemes: ["file"], fileName: "zenz-test.gguf")
        }
        let offCalls = Counter()

        // 1. 準備完了: ダウンロード中の状態が先に書かれ、検査を通ると ready、権限は 0700 / 0600
        do {
            let dir = root.appendingPathComponent("ok", isDirectory: true)
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: false)
            check(!model.isBusy && status(model) == nil, "OFF のあいだは何もしない (状態ファイルも作らない)")
            model.poll(enabled: true)
            check(model.isBusy && !model.isUsable && status(model)?.state == .downloading, "ON にすると『ダウンロード中』になり、まだ使わない")
            check(wait(model, seconds: 20), "取得が終わる")
            check(model.isReady && model.isUsable && status(model)?.state == .ready, "検査を通ると『準備できました』")
            check(permissions(model.modelsDirectory) == 0o700 && permissions(model.weightURL) == 0o600, "models は 0700、ファイルは 0600")
            check((try? Data(contentsOf: model.weightURL)) == payload, "置かれたファイルが元と同じ")
            check(((try? FileManager.default.contentsOfDirectory(atPath: model.modelsDirectory.path)) ?? []).filter { $0.hasSuffix(".part") }.isEmpty, "一時ファイルが残らない")
            check(offCalls.count == 0, "成功のとき設定を OFF に戻さない")
            // 2 度目 (IME の再起動のつもり): 既にあるファイルが合っていれば取り直さない
            try? FileManager.default.removeItem(at: origin)
            let again = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            again.poll(enabled: true)
            check(wait(again, seconds: 20) && again.isReady, "既にある正しいファイルは、取得元が無くてもそのまま使える (通信しない)")
            try? payload.write(to: origin)
        }

        // 2. 失敗: SHA-256 が違う → ファイルを置かず、失敗の理由、設定を OFF に戻す。OFF → ON にし直すまで取り直さない
        do {
            let dir = root.appendingPathComponent("bad-sha", isDirectory: true)
            let before = offCalls.count
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: String(repeating: "0", count: 64)), offCalls: offCalls)
            model.poll(enabled: true)
            check(wait(model, seconds: 20), "(SHA-256 違い) 取得が終わる")
            let s = status(model)
            check(!model.isReady && s?.state == .failed && (s?.error ?? "").contains("SHA-256"), "SHA-256 が違うと『失敗: …』")
            check(!FileManager.default.fileExists(atPath: model.weightURL.path), "検査に通らないファイルは置かない")
            check(((try? FileManager.default.contentsOfDirectory(atPath: model.modelsDirectory.path)) ?? []).isEmpty, "検査に通らない一時ファイルは消す")
            check(offCalls.count == before + 1, "設定を OFF に戻す")
            model.poll(enabled: true)
            check(!model.isBusy, "ON のままでは取り直さない")
            model.poll(enabled: false)
            model.poll(enabled: true)
            check(model.isBusy, "OFF → ON にし直すと取り直す")
            _ = wait(model, seconds: 20)
        }

        // 3. 失敗: サイズが違う
        do {
            let dir = root.appendingPathComponent("bad-size", isDirectory: true)
            let model = makeModel(dir, source: local(size: Int64(payload.count) + 1, sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: true)
            check(wait(model, seconds: 20), "(サイズ違い) 取得が終わる")
            check(!model.isReady && status(model)?.state == .failed && !FileManager.default.fileExists(atPath: model.weightURL.path), "サイズが違うと失敗し、置かない")
        }

        // 4. 失敗: 取得元が無い (通信できない場合の代わり)
        do {
            let dir = root.appendingPathComponent("no-origin", isDirectory: true)
            var source = local(size: Int64(payload.count), sha256: hex(payload))
            source.url = root.appendingPathComponent("missing.gguf")
            let model = makeModel(dir, source: source, offCalls: offCalls)
            model.poll(enabled: true)
            check(wait(model, seconds: 20), "(取得元なし) 取得が終わる")
            check(!model.isReady && status(model)?.state == .failed, "取得できないと失敗")
        }

        // 5. https 以外の取得元は断る (本番と同じ許可スキームのとき)
        do {
            let dir = root.appendingPathComponent("scheme", isDirectory: true)
            var source = local(size: Int64(payload.count), sha256: hex(payload))
            source.allowedSchemes = ["https"]
            let model = makeModel(dir, source: source, offCalls: offCalls)
            model.poll(enabled: true)
            check(wait(model, seconds: 20) && status(model)?.state == .failed, "file: など https 以外の取得元は断る")
        }

        // 6. このプロセスだけ止める (遅い・読み込めない)
        do {
            let dir = root.appendingPathComponent("suspend", isDirectory: true)
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: true)
            _ = wait(model, seconds: 20)
            check(model.isUsable, "(止める前) 使える")
            model.suspend(reason: "変換が遅いため一時的に OFF")
            check(model.isReady && !model.isUsable && status(model)?.state == .slow, "止めると使わず、状態は『遅いため休止中』")

            // 要件 164: 長さを渡さなければ自動では戻らない。手で戻すと、すぐ使えて『準備できました』
            pump(0.5)
            check(!model.isUsable, "(休み) 長さを渡さなければ、自動では戻らない")
            check(model.resumeFromSlow() && model.isUsable && status(model)?.state == .ready, "(休み) 手で戻すと、すぐ使えて『準備できました』")
            check(!model.resumeFromSlow(), "(休み) 休んでいなければ何もしない")
            // 自動で戻る
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.3)
            check(!model.isUsable, "(休み) 休んでいる間は使わない")
            pump(1)
            check(model.isUsable && status(model)?.state == .ready, "(休み) 時間がたつと自動で戻る")
            // 手で戻したあと、前の予約が、次の休みを早く終わらせない
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.5)
            model.resumeFromSlow()
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 60)
            pump(1)
            check(!model.isUsable, "(休み) 前の休みの予約は、次の休みを終わらせない")
            model.resumeFromSlow()
            // 休んでいる間に設定が OFF: 戻っても表示は OFF のまま。ON にすると『準備できました』
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.3)
            model.poll(enabled: false)
            pump(1)
            check(model.isUsable && status(model)?.state == .off, "(休み) 設定が OFF の間に戻っても、表示は『OFF』のまま")
            model.poll(enabled: true)
            check(status(model)?.state == .ready, "(休み) ON にすると『準備できました』")
            // 休んでいる間に OFF → ON にしただけでは戻らず、表示も休止中に戻る
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 60)
            model.poll(enabled: false)
            model.poll(enabled: true)
            check(!model.isUsable && status(model)?.state == .slow, "(休み) 休んでいる間に OFF → ON にしても、休みは続く")
            // 遅さで休む予約があっても、読み込めないと分かったらそちらを優先し、自動では戻らない
            model.resumeFromSlow()
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.3)
            model.suspend(reason: "モデルを読み込めなかったため一時的に OFF", loadFailed: true)
            pump(1)
            check(!model.isUsable && model.suspension == .loadFailed && status(model)?.state == .loadFailed, "(休み) 休みの途中で読み込めないと分かったら、自動では戻らない")
        }

        // 6b. 読み込みの失敗は、遅いのとは別の状態で出す
        do {
            let dir = root.appendingPathComponent("load-failed", isDirectory: true)
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: true)
            _ = wait(model, seconds: 20)
            model.suspend(reason: "モデルを読み込めなかったため一時的に OFF", loadFailed: true)
            check(!model.isUsable && status(model)?.state == .loadFailed, "読み込めなかったときは、遅いときと別の状態 (loadFailed)")
            check(!model.resumeFromSlow() && !model.isUsable, "読み込めなかったときは、手でも戻さない (要件 164)")
            model.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: 0.1)
            pump(0.5)
            check(model.suspension == .loadFailed && status(model)?.state == .loadFailed, "読み込めなかったあとに、遅さの休みで上書きしない・自動で戻らない")
        }

        // 8a. OFF にしたら取得を中止する (一時ファイルを消し、状態は OFF。失敗とは扱わず、設定も触らない)。
        //     poll のあと、メインのループを回す前に OFF にするので、検査・取得の結果が届く前に中止される (どの順でも、届いた結果は捨てる)
        do {
            let dir = root.appendingPathComponent("cancel", isDirectory: true)
            let before = offCalls.count
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: true)
            check(model.isBusy && status(model)?.state == .downloading, "(中止) ON にすると取得が始まる")
            model.poll(enabled: false)
            check(!model.isBusy && status(model)?.state == .off, "(中止) OFF にすると取得をやめ、状態は『OFF』")
            let limit = Date().addingTimeInterval(1.5)
            while Date() < limit { RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.05)) }
            check(!model.isReady && status(model)?.state == .off && !FileManager.default.fileExists(atPath: model.weightURL.path), "(中止) 遅れて届く結果で、準備完了にならない・ファイルを置かない")
            check(((try? FileManager.default.contentsOfDirectory(atPath: model.modelsDirectory.path)) ?? []).filter { $0.hasSuffix(".part") }.isEmpty, "(中止) 一時ファイルが残らない")
            check(offCalls.count == before, "(中止) 失敗とは扱わず、設定を触らない")
            model.poll(enabled: true)
            check(model.isBusy, "(中止) ON にし直すと取り直す")
            _ = wait(model, seconds: 20)
            check(model.isReady && status(model)?.state == .ready, "(中止) 取り直して準備完了になる")
            // 準備完了のあと OFF → ON: 状態は OFF → 準備できましたに戻る (取り直さない)
            model.poll(enabled: false)
            check(status(model)?.state == .off && model.isReady, "(OFF) 準備完了のあと OFF にすると状態は『OFF』 (読み込み済みのモデルはそのまま)")
            model.poll(enabled: true)
            check(!model.isBusy && status(model)?.state == .ready, "(OFF) ON に戻すと『準備できました』に戻る (取り直さない)")
        }

        // 8b. 取得の失敗の記録は、設定を OFF に戻した後も残る (理由を読めるように)
        do {
            let dir = root.appendingPathComponent("failed-stays", isDirectory: true)
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: String(repeating: "0", count: 64)), offCalls: offCalls)
            model.poll(enabled: true)
            _ = wait(model, seconds: 20)
            model.poll(enabled: false)
            check(status(model)?.state == .failed, "(失敗) 設定が OFF に戻っても、失敗の記録は残る")
        }

        // 8c. 前の起動が残した一時ファイルは、取得の始めに消す。既にあるファイルの検査 (通信しない) は『確認中』
        do {
            let dir = root.appendingPathComponent("leftovers", isDirectory: true)
            let models = dir.appendingPathComponent("models", isDirectory: true)
            try? FileManager.default.createDirectory(at: models, withIntermediateDirectories: true)
            let staleParts = [models.appendingPathComponent("download.OLD.part"), dir.appendingPathComponent("zenzai.OLD.tmp")]
            for url in staleParts { try? Data("x".utf8).write(to: url) }
            try? Data("keep".utf8).write(to: models.appendingPathComponent("other.txt"))
            let model = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            model.poll(enabled: true)
            _ = wait(model, seconds: 20)
            check(staleParts.allSatisfy { !FileManager.default.fileExists(atPath: $0.path) }, "残っていた download.*.part と zenzai.*.tmp を消す")
            check(FileManager.default.fileExists(atPath: models.appendingPathComponent("other.txt").path), "関係のないファイルは消さない")
            let again = makeModel(dir, source: local(size: Int64(payload.count), sha256: hex(payload)), offCalls: offCalls)
            again.poll(enabled: true)
            check(again.isBusy && status(again)?.state == .checking, "既にあるファイルの検査中は『確認中』")
            _ = wait(again, seconds: 20)
            check(again.isReady && status(again)?.state == .ready, "検査を通ると『準備できました』")
        }

        // 8c2. 前の版のモデル (要件 047): 今のモデルの準備ができたあと、名前・サイズ・SHA-256 が合う通常のファイルだけを消す。失敗したときは消さない
        do {
            func waitGone(_ url: URL, seconds: TimeInterval) -> Bool {
                let limit = Date().addingTimeInterval(seconds)
                while FileManager.default.fileExists(atPath: url.path) && Date() < limit {
                    RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.1))
                }
                return !FileManager.default.fileExists(atPath: url.path)
            }
            let oldData = Data((0..<4096).map { UInt8($0 % 13) })
            func prepare(_ name: String) -> (dir: URL, models: URL, old: URL, mismatch: URL, longer: URL, link: URL, other: URL) {
                let dir = root.appendingPathComponent(name, isDirectory: true)
                let models = dir.appendingPathComponent("models", isDirectory: true)
                try? FileManager.default.createDirectory(at: models, withIntermediateDirectories: true)
                let old = models.appendingPathComponent("zenz-old.gguf")
                let mismatch = models.appendingPathComponent("zenz-old-changed.gguf")
                let longer = models.appendingPathComponent("zenz-old-longer.gguf")
                let link = models.appendingPathComponent("zenz-old-link.gguf")
                let other = models.appendingPathComponent("other.txt")
                try? oldData.write(to: old)
                // 同じ長さで 1 バイトだけ違う (SHA-256 の比較で外れる) ものと、1 バイト長い (サイズの比較で外れる) もの
                var changed = oldData
                changed[0] ^= 1
                try? changed.write(to: mismatch)
                try? (oldData + Data([1])).write(to: longer)
                let target = dir.appendingPathComponent("outside.gguf")
                try? oldData.write(to: target)
                try? FileManager.default.createSymbolicLink(at: link, withDestinationURL: target)
                try? Data("keep".utf8).write(to: other)
                return (dir, models, old, mismatch, longer, link, other)
            }
            // 消えるはずの zenz-old.gguf を最後に置く (それが消えた時点で、ほかの行の処理は終わっている)
            let retired = ["zenz-old-changed.gguf", "zenz-old-longer.gguf", "zenz-old-link.gguf", "zenz-old.gguf"].map {
                ZenzaiModel.Source.Retired(fileName: $0, size: Int64(oldData.count), sha256: hex(oldData))
            }
            // 失敗 (SHA-256 違い) のときは、前のモデルを消さない
            let failed = prepare("retired-failed")
            var badSource = local(size: Int64(payload.count), sha256: String(repeating: "0", count: 64))
            badSource.retired = retired
            let bad = makeModel(failed.dir, source: badSource, offCalls: offCalls)
            bad.poll(enabled: true)
            _ = wait(bad, seconds: 20)
            RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(1))
            check(!bad.isReady && FileManager.default.fileExists(atPath: failed.old.path), "(前のモデル) 今のモデルの用意に失敗したときは消さない")
            // 成功のときは、合うものだけを消す
            let ok = prepare("retired-ok")
            var goodSource = local(size: Int64(payload.count), sha256: hex(payload))
            goodSource.retired = retired
            let good = makeModel(ok.dir, source: goodSource, offCalls: offCalls)
            good.poll(enabled: true)
            check(wait(good, seconds: 20) && good.isReady, "(前のモデル) 今のモデルの準備ができる")
            check(waitGone(ok.old, seconds: 10), "(前のモデル) 名前・サイズ・SHA-256 が合う前のモデルを消す")
            check(FileManager.default.fileExists(atPath: ok.mismatch.path), "(前のモデル) 同じサイズで中身 (SHA-256) が違うファイルは消さない")
            check(FileManager.default.fileExists(atPath: ok.longer.path), "(前のモデル) サイズが違うファイルは消さない")
            check((try? FileManager.default.destinationOfSymbolicLink(atPath: ok.link.path)) != nil
                  && FileManager.default.fileExists(atPath: ok.dir.appendingPathComponent("outside.gguf").path), "(前のモデル) シンボリックリンクとその先は消さない")
            check(FileManager.default.fileExists(atPath: ok.other.path) && FileManager.default.fileExists(atPath: good.weightURL.path), "(前のモデル) ほかのファイルと今のモデルは残す")
            // 本番の固定値: 今のモデルの名前は消す対象に入っていない
            check(ZenzaiModel.Source.production.retired.allSatisfy { $0.fileName != ZenzaiModel.Source.production.fileName }, "(前のモデル) 本番で、今のモデルの名前を消す対象に入れていない")
        }

        // 9. 新しく入れた人だけ、最初から ON にする (要件 195)
        setupChecks(root: root, payload: payload, source: local(size: Int64(payload.count), sha256: hex(payload)))

        // 8d. 転送先の許可 (本番): github.com と *.githubusercontent.com だけ
        do {
            let allowed = ZenzaiModel.Source.production.allowedHost
            check(["github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"].allSatisfy(allowed), "転送先: github.com と *.githubusercontent.com は許す")
            check(["evilgithubusercontent.com", "github.com.evil.example", "evilgithub.com", "example.com", "huggingface.co"].allSatisfy { !allowed($0) }, "転送先: 似た名前・関係ないホストは許さない")
        }

        // 8e. 更新の最低 OS: 新しい版の LSMinimumSystemVersion が今の OS より新しければ断る
        do {
            func version(_ major: Int, _ minor: Int, _ patch: Int) -> OperatingSystemVersion { OperatingSystemVersion(majorVersion: major, minorVersion: minor, patchVersion: patch) }
            func blocked(_ required: String?, on current: OperatingSystemVersion) -> Bool {
                Updater.checkMinimumSystemVersion((required.map { ["LSMinimumSystemVersion": $0] } ?? [:]) as NSDictionary, current: current) != nil
            }
            check(blocked("13.3", on: version(13, 2, 1)) && blocked("14.0", on: version(13, 6, 0)) && blocked("13.3.1", on: version(13, 3, 0)), "最低 OS より古い Mac には更新を出さない")
            check(!blocked("13.3", on: version(13, 3, 0)) && !blocked("13.3", on: version(26, 0, 0)) && !blocked("13", on: version(13, 0, 0)), "最低 OS と同じ・新しい Mac は更新できる")
            check(!blocked(nil, on: version(13, 0, 0)) && !blocked("x.y", on: version(13, 0, 0)), "最低 OS が無い・読めないときは止めない")
        }

        // 7. 本物の URL (1 回だけ。サイズと SHA-256 が固定した値と合う)
        if network {
            let dir = root.appendingPathComponent("network", isDirectory: true)
            let model = makeModel(dir, source: .production, offCalls: offCalls)
            let start = Date()
            model.poll(enabled: true)
            check(model.isBusy && status(model)?.state == .downloading, "(本物の URL) ダウンロード中になる")
            var percents = Set<Int>()
            let limit = Date().addingTimeInterval(20 * 60)
            while model.isBusy && Date() < limit {
                RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.25))
                if let p = status(model)?.progress { percents.insert(p) }
            }
            let size = ((try? FileManager.default.attributesOfItem(atPath: model.weightURL.path))?[.size] as? NSNumber)?.int64Value
            let sha = Updater.sha256(of: model.weightURL)
            print("  本物の URL: \(String(format: "%.1f", Date().timeIntervalSince(start))) 秒、サイズ \(size.map(String.init) ?? "なし")、SHA-256 \(sha ?? "なし")、進みの値 \(percents.count) 種類")
            check(model.isReady && status(model)?.state == .ready, "(本物の URL) 取得できて、準備完了になる")
            check(size == ZenzaiModel.Source.production.size && sha == ZenzaiModel.Source.production.sha256, "(本物の URL) サイズと SHA-256 が固定した値と一致する")
            check(permissions(model.weightURL) == 0o600, "(本物の URL) ファイルは 0600")
        } else {
            print("[SKIP] 本物の URL からの取得 (--network を付けたときだけ)")
        }

        // 8. 製品の経路 (MeltypeConverter) で、Zenzai ON が効くか。--weights <gguf> --cases <kanji-cases.tsv> を付けたときだけ。
        //    重みは一時フォルダーにコピーして、取得と同じ検査 (サイズ・SHA-256) を通してから使う。精度の計測そのものは exp/zenzai-1-1 の ZenzaiEval の役目で、ここは配線の確認。
        let arguments = CommandLine.arguments
        if let weightsIndex = arguments.firstIndex(of: "--weights"), arguments.indices.contains(weightsIndex + 1),
           let casesIndex = arguments.firstIndex(of: "--cases"), arguments.indices.contains(casesIndex + 1) {
            convertCheck(root: root, weights: URL(fileURLWithPath: arguments[weightsIndex + 1]), cases: URL(fileURLWithPath: arguments[casesIndex + 1]), offCalls: offCalls)
        } else {
            print("[SKIP] 製品の経路での変換 (--weights と --cases を付けたときだけ)")
        }

        print(failures.isEmpty ? "zenzai self-test: すべて PASS" : "zenzai self-test: \(failures.count) 件 FAIL")
        return failures.isEmpty
    }
}
