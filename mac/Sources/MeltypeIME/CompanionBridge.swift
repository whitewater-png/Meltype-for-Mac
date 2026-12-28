// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox
import Foundation

// 同じ Mac の補助アプリとの連携 (既定 OFF。入力メニューの「補助アプリとの連携」)。要件 157。
//
// 通り道は分散通知 (DistributedNotificationCenter)。送り主を確かめられず、送った中身は同じ利用者のほかのアプリも受け取れる。
// だから、ここでは次の 2 つを守る。
//   1. 打った文字・選んだ文字・登録した語を、1 文字も送らない。
//   2. 入力欄・辞書・学習・設定を変える命令を、1 つも受けない。
// 受けるものと送るものは CompanionPolicy の一覧だけで決まる。足すときは、上の 2 つに当たらないかを先に確かめる。

enum CompanionProtocol {
    static let eventNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.event")
    static let commandNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.command")
    static let pingNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.ping")
    static let protocolVersion = 1
}

/// 連携で受けてよい命令と、送ってよい知らせの一覧。純粋な関数 (`--self-test` 対象)。
enum CompanionPolicy {
    /// 受ける命令。ここに無い名前は、知らない名前も含めて全部捨てる。
    static let acceptedActions: Set<String> = ["health_ping"]

    /// 送る知らせと、その項目。ここに無い知らせは送らず、無い項目は落とす。どの項目にも、打った文字・選んだ文字・登録した語を入れない。
    static let eventFields: [String: Set<String>] = [
        "lifecycle": ["state", "version"],
        "secure": ["active"],
        "session": ["active", "appKind", "bundleID"],
        "mode": ["effectiveMode", "zenzaiState", "zenzaiBypassed", "bundleID"],
        "caret": ["rect", "typing", "composing", "zenzaiActive", "obstacles", "bundleID"],
        "rhythm": ["state", "commits", "chars"],
        "zenzai_inferring": ["active"],
        "health_reply": ["version", "zenzaiEnabled", "zenzaiReady", "zenzaiSuspended", "zenzaiBypassed",
                         "zenzaiState", "liveConversion", "detectionLevel"],
    ]

    static func accepts(action: String) -> Bool { acceptedActions.contains(action) }

    /// 送る中身。連携が OFF・一覧に無い知らせなら nil (送らない)。
    static func payload(kind: String, fields: [String: Any], enabled: Bool) -> [String: Any]? {
        guard enabled, let allowed = eventFields[kind] else { return nil }
        var payload = fields.filter { allowed.contains($0.key) }
        payload["kind"] = kind
        payload["v"] = CompanionProtocol.protocolVersion
        return payload
    }
}

/// companion.json の中身 (連携の ON / OFF)。保存場所は update.json と同じ Application Support/Meltype。
struct CompanionSettings: Equatable {
    /// 既定 OFF。ファイルが無い・読めない・壊れている・型が違うときも OFF。
    var enabled = false

    init(enabled: Bool = false) { self.enabled = enabled }

    init(data: Data?) {
        guard let data, let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let number = object["enabled"] as? NSNumber, CFGetTypeID(number) == CFBooleanGetTypeID() else { return }
        enabled = number.boolValue
    }

    func encoded() -> Data? {
        try? JSONSerialization.data(withJSONObject: ["enabled": enabled], options: [.prettyPrinted, .sortedKeys])
    }

    static func load(from file: URL) -> CompanionSettings { CompanionSettings(data: try? Data(contentsOf: file)) }

    /// 一時ファイルに書いてから置き換える (途中で止まっても元のファイルを壊さない)。フォルダーは 0700、ファイルは 0600。保存できたら true。
    func save(to file: URL) -> Bool {
        guard let data = encoded() else { return false }
        let manager = FileManager.default
        let directory = file.deletingLastPathComponent()
        let temp = directory.appendingPathComponent("companion.\(UUID().uuidString).tmp")
        do {
            try manager.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        } catch { return false }
        guard manager.createFile(atPath: temp.path, contents: data, attributes: [.posixPermissions: 0o600]) else { return false }
        guard rename(temp.path, file.path) == 0 else {
            try? manager.removeItem(at: temp)
            return false
        }
        return true
    }
}

/// 相手のアプリがいるか (ping から TTL の間、またはプロセスが終わるまで)。純粋な構造体 (`--self-test` 対象)。
/// ping は自己申告で、誰でも名乗れる。無駄な知らせを減らすためだけに使い、相手を信じてよいかの判断には使わない。
struct CompanionPresence: Equatable {
    static let defaultTTL: TimeInterval = 45.0
    static let maxPeers = 16

    private(set) var lastPing: [Int32: Date] = [:]

    mutating func receivePing(pid: Int32, now: Date) {
        guard pid > 0, lastPing[pid] != nil || lastPing.count < Self.maxPeers else { return }
        lastPing[pid] = now
    }

    mutating func remove(pid: Int32) { lastPing.removeValue(forKey: pid) }

    mutating func prune(now: Date, ttl: TimeInterval = defaultTTL) {
        lastPing = lastPing.filter { now.timeIntervalSince($0.value) < ttl }
    }

    mutating func removeAll() { lastPing.removeAll() }

    func isAlive(now: Date, ttl: TimeInterval = defaultTTL) -> Bool {
        lastPing.values.contains { now.timeIntervalSince($0) < ttl }
    }
}

/// 執筆リズムの判定 (確定の回数と文字数だけ。打った文字列は一切保持しない)。純粋構造体。
struct WritingRhythmTracker: Equatable {
    enum State: String, Equatable { case idle, flowing, paused }
    struct Sample: Equatable { let t: Date; let chars: Int }

    static let windowSeconds: TimeInterval = 12.0
    static let flowMinCommits = 3
    static let flowMinChars = 12
    static let pauseAfterSeconds: TimeInterval = 4.0

    private var samples: [Sample] = []
    private(set) var state: State = .idle
    private var lastCommitAt: Date?

    mutating func recordCommit(chars: Int, now: Date) -> (state: State, commits: Int, chars: Int, changed: Bool) {
        let n = max(0, min(chars, 500))
        if n > 0 {
            samples.append(Sample(t: now, chars: n))
            lastCommitAt = now
        }
        return evaluate(now: now)
    }

    mutating func tick(now: Date) -> (state: State, commits: Int, chars: Int, changed: Bool) {
        evaluate(now: now)
    }

    mutating func reset() {
        samples.removeAll()
        lastCommitAt = nil
        state = .idle
    }

    private mutating func evaluate(now: Date) -> (state: State, commits: Int, chars: Int, changed: Bool) {
        samples.removeAll { now.timeIntervalSince($0.t) > Self.windowSeconds }
        let commits = samples.count
        let totalChars = samples.reduce(0) { $0 + $1.chars }
        let prev = state
        if commits >= Self.flowMinCommits || totalChars >= Self.flowMinChars {
            state = .flowing
        } else if let last = lastCommitAt, now.timeIntervalSince(last) >= Self.pauseAfterSeconds {
            if prev == .flowing {
                state = .paused
            } else if now.timeIntervalSince(last) >= Self.windowSeconds {
                state = .idle
            }
        }
        return (state, commits, totalChars, state != prev)
    }
}

/// 矩形と入力モードの名前を作る純粋な関数。
enum CompanionBridgeLogic {
    static func encodeRect(_ r: NSRect?) -> [Double]? {
        guard let r, r.origin.x.isFinite, r.origin.y.isFinite, r.width.isFinite, r.height.isFinite,
              r.width >= 0, r.height >= 0, r.width > 0 || r.height > 0 else { return nil }
        return [Double(r.origin.x), Double(r.origin.y), Double(r.width), Double(r.height)]
    }

    static func encodeRects(_ rects: [NSRect]) -> [[Double]] {
        rects.compactMap(encodeRect)
    }

    static func effectiveModeName(appKind: AppKind, currentMode: String?, kanaInput: Bool, romanModeID: String) -> String {
        if appKind == .disabled { return "disabled" }
        if currentMode == romanModeID {
            return appKind == .code ? "codeAutoRoman" : "roman"
        }
        return kanaInput ? "kana" : "jp"
    }
}

/// 秘匿入力の知らせを、入ったときの 1 回だけにする。純粋な構造体。
struct SecureInputNotice: Equatable {
    private var reported = false

    /// 今の状態を渡す。知らせてよいとき (秘匿入力に入って初めて) だけ true。秘匿入力でなくなると戻る。
    mutating func shouldReport(secure: Bool) -> Bool {
        defer { reported = secure }
        return secure && !reported
    }
}

/// 状態の返事の間隔をあける。純粋な構造体。
struct ReplyLimiter: Equatable {
    static let interval: TimeInterval = 1.0
    private var last: Date?

    mutating func allow(now: Date) -> Bool {
        if let last, now.timeIntervalSince(last) >= 0, now.timeIntervalSince(last) < Self.interval { return false }
        last = now
        return true
    }
}

/// 補助アプリとの連携 (シングルトン・メインスレッド専用)。
final class CompanionBridge: NSObject {
    static let shared = CompanionBridge()

    private(set) var isEnabled = false
    private var presence = CompanionPresence()
    private var rhythm = WritingRhythmTracker()
    private var secureNotice = SecureInputNotice()
    private var replyLimiter = ReplyLimiter()
    /// 今の入力欄。相手が現れたときに、今の入力モードを知らせ直すために使う。
    weak var activeController: MeltypeInputController?
    private var maintenanceTimer: Timer?
    private var terminateObserver: NSObjectProtocol?
    private var lastCaretSentAt: TimeInterval = 0
    private var lastEffectiveMode = ""
    private var lastZenzaiState = ""
    private var lastBundleID = ""

    private override init() { super.init() }

    private var settingsFile: URL {
        let directory = NativeCore.shared.dataDirectory.map { URL(fileURLWithPath: $0, isDirectory: true) }
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/Meltype", isDirectory: true)
        return directory.appendingPathComponent("companion.json")
    }

    /// 連携が ON で、相手がいる。
    var isPeerAlive: Bool { isEnabled && presence.isAlive(now: Date()) }

    /// IME の起動時に 1 回呼ぶ。設定が ON のときだけ動き出す。
    func start() {
        if CompanionSettings.load(from: settingsFile).enabled { activate() }
    }

    /// ON / OFF を保存して切り替える。保存できなければ false (そのとき、必ず OFF になる)。
    func setEnabled(_ on: Bool) -> Bool {
        let saved = CompanionSettings(enabled: on).save(to: settingsFile)
        if on && saved { activate() } else { deactivate() }
        return saved
    }

    private func activate() {
        guard !isEnabled else { return }
        isEnabled = true
        let center = DistributedNotificationCenter.default()
        center.addObserver(self, selector: #selector(onPing(_:)), name: CompanionProtocol.pingNotification,
                           object: nil, suspensionBehavior: .deliverImmediately)
        center.addObserver(self, selector: #selector(onCommand(_:)), name: CompanionProtocol.commandNotification,
                           object: nil, suspensionBehavior: .deliverImmediately)
        terminateObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didTerminateApplicationNotification, object: nil, queue: .main
        ) { [weak self] note in
            guard let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication else { return }
            self?.presence.remove(pid: app.processIdentifier)
        }
        // 期限切れの相手の掃除と、執筆リズムの休止の検出
        let timer = Timer(timeInterval: 3.0, repeats: true) { [weak self] _ in self?.maintenanceTick() }
        timer.tolerance = 0.5
        RunLoop.main.add(timer, forMode: .common)
        maintenanceTimer = timer
        MeltypeConverter.shared.onZenzaiInferring = { [weak self] in self?.emitZenzaiInferring($0) }
        emitLifecycle("launch")
    }

    /// OFF にする。相手の表示が変換中のまま残らないよう、直前に 1 回だけ「入力欄を離れた」と知らせる (アプリの名前は入れない)。
    /// そのあとは何も送らない。相手は、知らせが来なくなったことで単体の動きに戻る。
    private func deactivate() {
        guard isEnabled else { return }
        postEvent("session", fields: ["active": false])
        isEnabled = false
        DistributedNotificationCenter.default().removeObserver(self)
        if let terminateObserver { NSWorkspace.shared.notificationCenter.removeObserver(terminateObserver) }
        terminateObserver = nil
        maintenanceTimer?.invalidate()
        maintenanceTimer = nil
        MeltypeConverter.shared.onZenzaiInferring = nil
        presence.removeAll()
        rhythm.reset()
        secureNotice = SecureInputNotice()
    }

    // MARK: - 送る (どれも文字を含まない。中身は CompanionPolicy が絞る)

    private func postEvent(_ kind: String, fields: [String: Any] = [:], requirePeer: Bool = true) {
        if requirePeer && !isPeerAlive { return }
        guard var payload = CompanionPolicy.payload(kind: kind, fields: fields, enabled: isEnabled) else { return }
        payload["pid"] = Int(ProcessInfo.processInfo.processIdentifier)
        payload["ts"] = Date().timeIntervalSince1970
        guard let data = try? JSONSerialization.data(withJSONObject: payload),
              let json = String(data: data, encoding: .utf8) else { return }
        DistributedNotificationCenter.default().postNotificationName(
            CompanionProtocol.eventNotification, object: nil, userInfo: ["json": json], deliverImmediately: true)
    }

    private var version: String { Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "" }

    private func emitLifecycle(_ state: String) {
        postEvent("lifecycle", fields: ["state": state, "version": version], requirePeer: false)
    }

    /// 秘匿入力 (パスワード欄など) の間は、隠していることだけを知らせる。
    func emitSecureInput() {
        guard isPeerAlive, secureNotice.shouldReport(secure: true) else { return }
        rhythm.reset()
        postEvent("secure", fields: ["active": true])
    }

    func emitSession(active: Bool, bundleID: String?, appKind: AppKind) {
        if !active { lastCaretSentAt = 0 }
        guard isPeerAlive else { return }
        // 秘匿入力の欄に入ったことは知らせない。離れたことは、アプリの種類と名前なしで知らせる (相手の表示を残さないため)。
        let secure = IsSecureEventInputEnabled()
        if !secure { _ = secureNotice.shouldReport(secure: false) }
        if active && secure { return }
        var fields: [String: Any] = ["active": active]
        if !secure {
            fields["appKind"] = appKind.rawValue
            if let bundleID { fields["bundleID"] = bundleID }
        }
        postEvent("session", fields: fields)
    }

    func emitMode(effectiveMode: String, bundleID: String?, force: Bool = false) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        let zenzai = zenzaiStateTag
        if !force, effectiveMode == lastEffectiveMode, zenzai == lastZenzaiState, bundleID ?? "" == lastBundleID { return }
        lastEffectiveMode = effectiveMode
        lastZenzaiState = zenzai
        lastBundleID = bundleID ?? ""
        var fields: [String: Any] = ["effectiveMode": effectiveMode, "zenzaiState": zenzai, "zenzaiBypassed": false]
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("mode", fields: fields)
    }

    func emitZenzaiStatusChanged() {
        activeController?.notifyCompanionMode(force: true)
    }

    private func emitZenzaiInferring(_ inferring: Bool) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        postEvent("zenzai_inferring", fields: ["active": inferring])
    }

    /// 入力位置を今知らせるか。入力欄のアプリに位置を聞く前に確かめる (捨てる分まで聞いて、打鍵を遅らせないため)。
    func wantsCaret(force: Bool) -> Bool {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return false }
        return force || ProcessInfo.processInfo.systemUptime - lastCaretSentAt >= 0.08
    }

    /// 入力位置・避けてほしい窓の枠・変換中かどうか。
    func emitCaret(rect: NSRect?, typing: Bool, composing: Bool, obstacles: [NSRect], bundleID: String?, force: Bool = false) {
        guard wantsCaret(force: force) else { return }
        lastCaretSentAt = ProcessInfo.processInfo.systemUptime
        var fields: [String: Any] = [
            "typing": typing,
            "composing": composing,
            "zenzaiActive": MeltypeConverter.shared.zenzaiActive,
            "obstacles": CompanionBridgeLogic.encodeRects(obstacles),
        ]
        if let encoded = CompanionBridgeLogic.encodeRect(rect) { fields["rect"] = encoded }
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("caret", fields: fields)
    }

    /// 確定した文字の数だけを受け取る (文字は受け取らない)。
    func noteCommitted(charCount: Int) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        let result = rhythm.recordCommit(chars: charCount, now: Date())
        if result.changed || result.state == .flowing { emitRhythm(result.state, commits: result.commits, chars: result.chars) }
    }

    private func emitRhythm(_ state: WritingRhythmTracker.State, commits: Int, chars: Int) {
        postEvent("rhythm", fields: ["state": state.rawValue, "commits": commits, "chars": chars])
    }

    /// 状態の返事。項目は CompanionPolicy の一覧だけ。
    private func emitHealthReply() {
        guard isPeerAlive, replyLimiter.allow(now: Date()) else { return }
        postEvent("health_reply", fields: [
            "version": version,
            "zenzaiEnabled": NativeCore.shared.zenzaiEnabled,
            "zenzaiReady": ZenzaiModel.shared.isReady,
            "zenzaiSuspended": ZenzaiModel.shared.isSuspended,
            "zenzaiBypassed": false,
            "zenzaiState": zenzaiStateTag,
            "liveConversion": NativeCore.shared.settingValue(key: "LiveConversion") as? Bool ?? true,
            "detectionLevel": NativeCore.shared.settingValue(key: "DetectionLevel") as? String ?? "Balanced",
        ])
    }

    private var zenzaiStateTag: String {
        if !NativeCore.shared.zenzaiEnabled { return "off" }
        if ZenzaiModel.shared.isSuspended { return "suspended" }
        if ZenzaiModel.shared.isReady { return "ready" }
        return ZenzaiModel.shared.isBusy ? "downloading" : "off"
    }

    // MARK: - 受ける

    @objc private func onPing(_ note: Notification) {
        guard let json = Self.decode(note) else { return }
        DispatchQueue.main.async { [weak self] in self?.handlePing(json) }
    }

    @objc private func onCommand(_ note: Notification) {
        guard let json = Self.decode(note), let action = json["action"] as? String, CompanionPolicy.accepts(action: action) else { return }
        // 受ける命令は health_ping だけ (CompanionPolicy.acceptedActions)。
        DispatchQueue.main.async { [weak self] in self?.emitHealthReply() }
    }

    private static func decode(_ note: Notification) -> [String: Any]? {
        guard let text = note.userInfo?["json"] as? String, text.utf8.count <= 4096 else { return nil }
        return (try? JSONSerialization.jsonObject(with: Data(text.utf8))) as? [String: Any]
    }

    private func handlePing(_ json: [String: Any]) {
        guard isEnabled, let number = json["pid"] as? Int, let pid = Int32(exactly: number) else { return }
        let wasAlive = isPeerAlive
        presence.receivePing(pid: pid, now: Date())
        if !wasAlive && isPeerAlive {
            emitLifecycle("alive")
            emitZenzaiStatusChanged()
        }
        if json["requestID"] != nil { emitHealthReply() }
    }

    private func maintenanceTick() {
        let now = Date()
        presence.prune(now: now)
        guard !IsSecureEventInputEnabled() else { return }
        _ = secureNotice.shouldReport(secure: false)
        guard isPeerAlive else { return }
        let result = rhythm.tick(now: now)
        if result.changed { emitRhythm(result.state, commits: result.commits, chars: result.chars) }
    }
}
