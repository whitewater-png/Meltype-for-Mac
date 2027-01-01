// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation
import MeltypeDictionaryKit
import os

/// Zenzai を、新しく入れた人だけ最初から ON にする (要件 195)。今の利用者の設定には触らない。
/// 新しい人かは、本体が何かを書く前 (main.swift の NativeCore.initialize の前) に 1 回だけ見て、専用の小さなファイル (zenzai-setup.json) に残す。
/// そのあと、入力の無いときにこの Mac で短い文を変換して速さを試し、間に合えば設定を ON にする。遅ければ OFF のままにして、理由を設定タブに出す。
/// ここで ON にした人のところでは、頼まれずにモデルを取りに行かない (mayDownload)。本人が設定を変えたら、以後は何もしない。
/// メインスレッドだけで使う。通信はしない。打った文字は見ない・残さない。
final class ZenzaiSetup {
    enum State: String {
        /// 新しい人。速さを確かめている途中 (IME が終わっても、次の起動で続ける)。
        case checking
        /// 速かったので、自動で ON にした。
        case on
        /// 遅かったので、OFF のままにした (または、自動で ON にしたあとに遅さが続いたので OFF に戻した)。
        case slow
        /// 同梱のモデルが壊れている・読み込めないので、何もしなかった。
        case unavailable
        /// 本人が設定を変えた。以後は自動で何もしない。
        case user
    }

    struct Record: Equatable {
        var state: State
        /// IME が最後に書いた (書いていなければ、最初の) Zenzai の設定の値。今の値がこれと違えば、本人が変えたもの。
        var wrote: Bool
        /// 遅いと分かった回数 (2 回で OFF のままに決める)。
        var slowRuns: Int

        init(state: State, wrote: Bool = false, slowRuns: Int = 0) {
            self.state = state
            self.wrote = wrote
            self.slowRuns = slowRuns
        }

        init?(data: Data) {
            guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                  let name = object["state"] as? String, let state = State(rawValue: name) else { return nil }
            self.init(state: state, wrote: object["wrote"] as? Bool ?? (state == .on), slowRuns: max(object["slowRuns"] as? Int ?? 0, 0))
        }

        func encoded() -> Data? {
            try? JSONSerialization.data(withJSONObject: ["state": state.rawValue, "wrote": wrote, "slowRuns": slowRuns], options: [.prettyPrinted, .sortedKeys])
        }
    }

    /// 待ち時間 (秒)。テストは短くする。
    struct Timing {
        /// 起動してから試し始めるまで。入れた直後の、ほかの処理で重いときを避ける。
        var first: TimeInterval = 10
        /// 遅かったとき、もう 1 回試すまで。
        var retry: TimeInterval = 600
        /// 1 文ごとの間。
        var step: TimeInterval = 0.5
        /// 自分で書いた設定が、読み直しで見えるまで待つ上限。見張りの間隔 (2 秒) より長くする。
        var settleLimit: TimeInterval = 5
    }

    static let fileName = "zenzai-setup.json"
    private static let logger = Logger(subsystem: "io.github.yksr-melt.inputmethod.Meltype", category: "zenzai")

    static let shared = ZenzaiSetup(
        dataDirectory: { NativeCore.shared.dataDirectory.map { URL(fileURLWithPath: $0, isDirectory: true) } },
        oldDirectory: FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/AutoIME", isDirectory: true),
        bundledModel: ZenzaiModel.bundledURL(.production),
        writeSetting: { NativeCore.shared.setZenzaiEnabled($0) },
        // 未確定の文字が出ているあいだ (考えているとき) も試さない
        measure: { CompanionBridge.shared.activeController?.hasMarkedText == true ? nil : MeltypeConverter.shared.measureZenzaiIfIdle($0) })

    private let dataDirectory: () -> URL?
    private let oldDirectory: URL
    private let bundledModel: URL?
    private let writeSetting: (Bool) -> Bool
    /// 1 文の変換にかかった時間 (ミリ秒)。打っている途中などで今は測れなければ nil。
    private let measure: (String) -> Double?
    private let timing: Timing

    private(set) var record: Record?
    private weak var model: ZenzaiModel?
    /// 自分で設定を書いたあと、読み直しが追いついたか。追いつく前の古い値を、本人の変更と取り違えないため。
    /// 追いつくのは 0.5 秒ほどなので、settleLimit を過ぎたら待たない (そのあいだに本人が切り替えたとき、古い値とみなし続けないため)。
    private var settled = true
    private var wroteAt = Date.distantPast
    /// 記録のファイルはあるが読めない。設定には触らず、頼まれずに取りに行くこともしない。
    private(set) var isDamaged = false
    private var timer: Timer?
    private var trial = ZenzaiTrial()

    init(dataDirectory: @escaping () -> URL?, oldDirectory: URL, bundledModel: URL?, writeSetting: @escaping (Bool) -> Bool,
         measure: @escaping (String) -> Double?, timing: Timing = Timing()) {
        self.dataDirectory = dataDirectory
        self.oldDirectory = oldDirectory
        self.bundledModel = bundledModel
        self.writeSetting = writeSetting
        self.measure = measure
        self.timing = timing
    }

    // ---- 新しい人か ----

    /// 起動時に 1 回、本体が何かを書く前に呼ぶ。記録があれば読み、無ければ新しい人かを見て、新しい人なら「確認中」を残す。
    /// 新しい人でなければ、何も書かない (旧名のフォルダーがあるときに書くと、本体の引っ越し AppPaths.MigrateFromOldName が止まる)。
    func prepare() {
        guard record == nil, let directory = dataDirectory() else { return }
        let file = directory.appendingPathComponent(Self.fileName)
        if FileManager.default.fileExists(atPath: file.path) {
            record = (try? Data(contentsOf: file)).flatMap { Record(data: $0) }
            isDamaged = record == nil
            if isDamaged { Self.logger.error("Zenzai の自動の ON / OFF の記録を読めません。設定には触らず、モデルも自動では取得しません") }
            return
        }
        guard Self.isNewUser(dataDirectory: directory, oldDirectory: oldDirectory, bundledModel: bundledModel) else { return }
        // 残せなければ、次の起動で続きができないので始めない (今の利用者と同じ扱い)
        if !save(Record(state: .checking)) { record = nil }
    }

    /// データフォルダーが無いか空で、旧名のフォルダーも無く、モデルが同梱されている。中を見られないときは、新しい人としない。
    static func isNewUser(dataDirectory: URL, oldDirectory: URL, bundledModel: URL?) -> Bool {
        let manager = FileManager.default
        guard let bundledModel, manager.fileExists(atPath: bundledModel.path), !manager.fileExists(atPath: oldDirectory.path) else { return false }
        // fileExists はリンクの先を見る。先の無いリンクも「ある」とみなすため、属性で見る
        guard (try? manager.attributesOfItem(atPath: dataDirectory.path)) != nil else { return true }
        guard let names = try? manager.contentsOfDirectory(atPath: dataDirectory.path) else { return false }
        return names.allSatisfy { $0 == ".DS_Store" }   // Finder が作るだけのファイル
    }

    // ---- 設定の見張り ----

    /// 頼まれずにモデルを取りに行ってよいか。確認中と、自動で ON・OFF にした人では、いけない。
    var mayDownload: Bool {
        switch record?.state {
        case .checking, .on, .slow: return false
        case .unavailable, .user: return true
        case nil: return !isDamaged
        }
    }

    /// ZenzaiModel とつなぎ、確認中なら速さの確認を予約する (ZenzaiModel.start の前に呼ぶ)。
    func attach(to model: ZenzaiModel) {
        self.model = model
        model.whenTooSlow = { [weak self] in self?.turnOffForSlowness() }
        guard let record, record.state == .checking else { return }
        model.isTrying = true
        schedule(after: record.slowRuns > 0 ? timing.retry : timing.first)
    }

    /// 今の設定の値を受けて、モデルを用意すべきか (設定が ON か、確認中) を返す。本人が変えていたら、以後は手を引く。
    func observe(_ setting: Bool) -> Bool {
        guard let record, record.state != .user, record.state != .unavailable else { return setting }
        let checking = record.state == .checking
        if setting == record.wrote {
            settled = true
            return setting || checking
        }
        guard settled || Date().timeIntervalSince(wroteAt) >= timing.settleLimit else { return record.wrote || checking }
        Self.logger.info("Zenzai の設定を本人が変えたので、自動の ON / OFF をやめます")
        end(.user, wrote: setting)
        model?.allowPreparation()
        return setting
    }

    // ---- 速さの確認 ----

    private func schedule(after delay: TimeInterval) {
        timer?.invalidate()
        trial = ZenzaiTrial()
        timer = Timer.scheduledTimer(withTimeInterval: delay, repeats: false) { [weak self] _ in
            guard let self else { return }
            self.timer = Timer.scheduledTimer(withTimeInterval: self.timing.step, repeats: true) { [weak self] _ in self?.step() }
        }
    }

    /// 1 文だけ試す。打っている途中 (measure が nil) なら何もせず、次の回に続きから。
    private func step() {
        guard record?.state == .checking, let model else { return }
        if model.isMissing || model.suspension == .loadFailed {
            Self.logger.error("同梱の Zenzai のモデルを使えないので、OFF のままにします")
            end(.unavailable, wrote: false)
            model.showStatus(.off)
            return
        }
        guard model.isUsable, let milliseconds = measure(trial.nextReading) else { return }
        switch trial.note(milliseconds) {
        case nil: return
        case .fast?: turnOn()
        case .slow?: noteSlow()
        }
    }

    private func turnOn() {
        guard let before = record else { return }
        // 記録を先に書く (設定だけが ON になると、次の起動で「本人が ON にした」と取り違え、頼まれずに取得するようになる)
        guard end(.on, wrote: true), write(true) else {
            Self.logger.error("Zenzai の設定を ON にできませんでした。時間を置いてやり直します")
            save(before)
            model?.isTrying = true
            model?.showStatus(.trial)
            schedule(after: timing.retry)
            return
        }
        Self.logger.info("この Mac では速さが足りるので、Zenzai を ON にしました")
        model?.showStatus(.ready)
    }

    private func noteSlow() {
        guard var next = record else { return }
        next.slowRuns += 1
        if next.slowRuns < 2 {
            Self.logger.info("Zenzai の変換が遅かったので、時間を置いてもう 1 回試します")
            save(next)
            schedule(after: timing.retry)
            return
        }
        Self.logger.info("この Mac では Zenzai の変換が遅いので、OFF のままにします")
        end(.slow, wrote: false, slowRuns: next.slowRuns)
        model?.showStatus(.tooSlow)
    }

    /// 自動で ON にしたあとに、長い休みが続いた (要件 164 の安全弁)。OFF に戻す。本人が ON にした人では何もしない。
    private func turnOffForSlowness() {
        guard let before = record, before.state == .on else { return }
        guard end(.slow, wrote: false, slowRuns: before.slowRuns), write(false) else {
            Self.logger.error("Zenzai の設定を OFF に戻せませんでした")
            save(before)
            return
        }
        Self.logger.info("Zenzai の変換が遅い状態が続いたので、OFF に戻しました")
        model?.showStatus(.tooSlow)
    }

    private func write(_ setting: Bool) -> Bool {
        guard writeSetting(setting) else { return false }
        settled = false
        wroteAt = Date()
        return true
    }

    /// 確認を終えて、結果を残す。残せたら true。
    @discardableResult
    private func end(_ state: State, wrote: Bool, slowRuns: Int? = nil) -> Bool {
        timer?.invalidate()
        timer = nil
        model?.isTrying = false
        return save(Record(state: state, wrote: wrote, slowRuns: slowRuns ?? record?.slowRuns ?? 0))
    }

    /// 一時ファイルに書いてから置き換える。フォルダーは 0700、ファイルは 0600。書けたら true。
    @discardableResult
    private func save(_ next: Record) -> Bool {
        record = next
        guard let data = next.encoded(), let directory = dataDirectory() else { return false }
        let manager = FileManager.default
        do {
            try manager.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        } catch {
            Self.logger.error("Zenzai の自動の ON / OFF の記録を置くフォルダーを作れませんでした")
            return false
        }
        // 名前は zenzai.*.tmp にする (途中で終わって残っても、ZenzaiModel が片付ける)
        let temp = directory.appendingPathComponent("zenzai.\(UUID().uuidString).tmp")
        guard manager.createFile(atPath: temp.path, contents: data, attributes: [.posixPermissions: 0o600]),
              rename(temp.path, directory.appendingPathComponent(Self.fileName).path) == 0 else {
            try? manager.removeItem(at: temp)
            Self.logger.error("Zenzai の自動の ON / OFF の記録を保存できませんでした")
            return false
        }
        return true
    }
}

/// 速さの確認の、文と判定だけ (時計・ファイル・変換エンジンに触らない。`--self-test` で確かめる)。
struct ZenzaiTrial {
    enum Result { case fast, slow }

    /// 1 回の変換がこの時間 (ミリ秒) 以下なら間に合うとみなす。
    /// 要件 115 などの「1 キーの 95% が 80 ms 以下」の目安に合わせた値 (要件 195。2027-01-01 に決めた)。本物の M1〜M2 級の Mac では測れていない。
    static let limit = 80.0
    /// 遅くてもよい文の割合の残り (95% が limit 以下なら速い)。
    static let quantile = 0.95

    /// 試す文 (決めた短い文。利用者の文字は使わない)。
    static let readings = [
        "きょうはてんきがいい", "あしたのかいぎはじゅうじからです", "しりょうをおくってください", "でんしゃがおくれています",
        "あたらしいぱそこんをかった", "ふうとうにきってをはる", "えきまでむかえにいきます", "らいしゅうのよていをおしえてください",
        "このほんはとてもおもしろい", "かぜをひいたのでやすみます", "いしをひろってなげた", "へやのそうじがおわりました",
        "でんわばんごうをまちがえた", "はしのうえからかわをみる", "ゆうがたからあめがふるそうです", "さっそくのごへんじありがとうございます",
        "あたまがいたいのではやくねる", "しゃしんをとってともだちにみせた", "かんじのよみかたがわからない", "つぎのえきでのりかえます",
    ]

    /// 最初の 1 回はモデルの読み込みを含むので、数えない。
    private var loaded = false
    private(set) var samples: [Double] = []

    var nextReading: String { loaded ? Self.readings[samples.count % Self.readings.count] : Self.loadingReading }
    /// モデルを読み込むための 1 回に使う読み (試す文とは別にする)。
    static let loadingReading = "あ"

    /// 遅い文がこの数までなら速いとする。
    static var allowedSlow: Int { readings.count - Int((Double(readings.count) * quantile).rounded(.up)) }

    /// 1 文の時間を足す。決まれば結果を返す (遅い文が多すぎると分かった時点で、残りは試さない)。
    mutating func note(_ milliseconds: Double) -> Result? {
        guard loaded else {
            loaded = true
            return nil
        }
        samples.append(milliseconds)
        if samples.filter({ $0 > Self.limit }).count > Self.allowedSlow { return .slow }
        return samples.count >= Self.readings.count ? .fast : nil
    }
}
