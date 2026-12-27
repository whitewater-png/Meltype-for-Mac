// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox
import Foundation

/// 同じ Mac の同じユーザー内で動く任意のローカル補助アプリと、疎結合・プライバシー優先で連携する汎用プロトコル定数と純粋ロジック。
/// 特定の補助アプリ名は一切ハードコードせず、相手が不在・終了したときは自動で通知と一時上書きをすべて止めて単体動作に戻る。
enum CompanionProtocol {
    static let eventNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.event")
    static let commandNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.command")
    static let pingNotification = Notification.Name("io.github.yksr-melt.Meltype.companion.ping")
    static let dictionaryCommandNotification = Notification.Name("io.github.yksr-melt.Meltype.dictionary.command")
    static let protocolVersion = 1
}

/// 相手アプリの生存管理 (ping の TTL + プロセス終了で即クリア)。純粋構造体 (`--self-test` 対象)。
struct CompanionPresence: Equatable {
    static let defaultTTL: TimeInterval = 45.0

    struct Peer: Equatable {
        var pid: Int32
        var bundleID: String
        var capabilities: Set<String>
        var lastPing: Date
    }

    private(set) var peers: [Int32: Peer] = [:]

    mutating func receivePing(pid: Int32, bundleID: String, capabilities: Set<String>, now: Date) {
        guard pid > 0 else { return }
        peers[pid] = Peer(pid: pid, bundleID: bundleID, capabilities: capabilities, lastPing: now)
    }

    /// 相手プロセスが終了したときに即座に取り除く。取り除いたら true。
    @discardableResult
    mutating func remove(pid: Int32) -> Bool {
        peers.removeValue(forKey: pid) != nil
    }

    /// TTL 切れの相手を掃除する。1 件以上消したら true。
    @discardableResult
    mutating func prune(now: Date, ttl: TimeInterval = defaultTTL) -> Bool {
        let before = peers.count
        peers = peers.filter { now.timeIntervalSince($0.value.lastPing) < ttl }
        return peers.count != before
    }

    func isAlive(now: Date, ttl: TimeInterval = defaultTTL) -> Bool {
        peers.values.contains { now.timeIntervalSince($0.lastPing) < ttl }
    }

    func hasCapability(_ capability: String, now: Date, ttl: TimeInterval = defaultTTL) -> Bool {
        peers.values.contains {
            now.timeIntervalSince($0.lastPing) < ttl && $0.capabilities.contains(capability)
        }
    }
}

/// 実行時のみの専門用語集一時上書き (TTL つき。config.json は書き換えない)。純粋構造体。
struct RuntimeDomainOverrideState: Equatable {
    static let maxTTL: TimeInterval = 180.0
    private(set) var domains: [String] = []
    private(set) var expiresAt: Date?

    /// 新しい一時追加分野を適用する。実効の分野一覧が変わったら true。
    mutating func set(domains raw: [String], ttl: TimeInterval, now: Date) -> Bool {
        let cleaned = Array(Set(raw.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty })).sorted()
        let clampedTTL = min(max(ttl, 0), Self.maxTTL)
        let prev = activeDomains(now: now)
        if cleaned.isEmpty || clampedTTL <= 0 {
            domains = []
            expiresAt = nil
        } else {
            domains = cleaned
            expiresAt = now.addingTimeInterval(clampedTTL)
        }
        return activeDomains(now: now) != prev
    }

    /// TTL 切れならクリアして true を返す。
    mutating func expireIfNeeded(now: Date) -> Bool {
        guard let exp = expiresAt, now >= exp else { return false }
        let had = !domains.isEmpty
        domains = []
        expiresAt = nil
        return had
    }

    mutating func clear() -> Bool {
        let had = !domains.isEmpty || expiresAt != nil
        domains = []
        expiresAt = nil
        return had
    }

    func activeDomains(now: Date) -> [String] {
        guard let exp = expiresAt, now < exp else { return [] }
        return domains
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

/// ペースト衝突ガードの一時学習抑制タイマー。純粋構造体。
struct PasteGuardState: Equatable {
    static let maxSuppressSeconds: TimeInterval = 5.0
    private(set) var until: Date?

    mutating func arm(seconds: TimeInterval, now: Date) {
        let clamped = min(max(seconds, 0), Self.maxSuppressSeconds)
        until = clamped > 0 ? now.addingTimeInterval(clamped) : nil
    }

    func isSuppressed(now: Date) -> Bool {
        guard let until else { return false }
        return now < until
    }
}

/// 矩形・ペイロードのサニタイズ純粋ヘルパー。
enum CompanionBridgeLogic {
    static func encodeRect(_ r: NSRect?) -> [Double]? {
        guard let r, r.origin.x.isFinite, r.origin.y.isFinite, r.width.isFinite, r.height.isFinite,
              r.width >= 0, r.height >= 0, r.width > 0 || r.height > 0 else { return nil }
        return [Double(r.origin.x), Double(r.origin.y), Double(r.width), Double(r.height)]
    }

    static func encodeRects(_ rects: [NSRect]) -> [[Double]] {
        rects.compactMap(encodeRect)
    }

    static func nextDetectionLevel(after current: String) -> String {
        let order = ["Aggressive", "Balanced", "Conservative", "Manual"]
        guard let idx = order.firstIndex(of: current) else { return "Balanced" }
        return order[(idx + 1) % order.count]
    }

    static func detectionLevelLabel(_ value: String) -> String {
        switch value {
        case "Aggressive": return "積極的"
        case "Balanced": return "標準"
        case "Conservative": return "慎重"
        case "Manual": return "手動"
        default: return value
        }
    }

    static func effectiveModeName(appKind: AppKind, currentMode: String?, kanaInput: Bool, romanModeID: String) -> String {
        if appKind == .disabled { return "disabled" }
        if currentMode == romanModeID {
            return appKind == .code ? "codeAutoRoman" : "roman"
        }
        return kanaInput ? "kana" : "jp"
    }
}

/// 汎用ローカル補助アプリ連携ブリッジ (シングルトン・メインスレッド専用)。
final class CompanionBridge: NSObject {
    static let shared = CompanionBridge()

    weak var activeController: MeltypeInputController?

    private var started = false
    private var presence = CompanionPresence()
    private var runtimeDomains = RuntimeDomainOverrideState()
    private var rhythm = WritingRhythmTracker()
    private var pasteGuard = PasteGuardState()
    private var maintenanceTimer: Timer?
    private var terminateObserver: NSObjectProtocol?
    private var pendingFallbacks: [String: DispatchWorkItem] = [:]
    private var lastCaretSentAt: TimeInterval = 0
    private var lastSuggestionsSignature = ""
    private var lastEffectiveMode = ""
    private var lastZenzaiState = ""
    private var lastBundleID = ""
    private var activeBundleID: String?

    private override init() { super.init() }

    var isPeerAlive: Bool {
        presence.isAlive(now: Date())
    }

    var isPasteSuppressed: Bool {
        pasteGuard.isSuppressed(now: Date())
    }

    var currentRuntimeDomains: [String] {
        runtimeDomains.activeDomains(now: Date())
    }

    func start() {
        guard !started else { return }
        started = true

        let dc = DistributedNotificationCenter.default()
        dc.addObserver(
            self,
            selector: #selector(onPing(_:)),
            name: CompanionProtocol.pingNotification,
            object: nil,
            suspensionBehavior: .deliverImmediately
        )
        dc.addObserver(
            self,
            selector: #selector(onCommand(_:)),
            name: CompanionProtocol.commandNotification,
            object: nil,
            suspensionBehavior: .deliverImmediately
        )

        // 補助アプリが終了・クラッシュしたら、実行時一時上書き（Zenzai バイパス・一時専門用語集）を即解除して単体状態へ戻す
        terminateObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didTerminateApplicationNotification,
            object: nil,
            queue: .main
        ) { [weak self] note in
            guard let self,
                  let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication else { return }
            if self.presence.remove(pid: app.processIdentifier), !self.isPeerAlive {
                self.clearTransientOverrides()
            }
        }

        // TTL の掃除と執筆リズムの pause 検出（相手がいるときだけ軽く走る）
        let timer = Timer(timeInterval: 3.0, repeats: true) { [weak self] _ in
            self?.maintenanceTick()
        }
        timer.tolerance = 0.5
        RunLoop.main.add(timer, forMode: .common)
        maintenanceTimer = timer

        MeltypeConverter.shared.onZenzaiInferring = { [weak self] inferring in
            self?.emitZenzaiInferring(inferring)
        }

        emitLifecycle("launch")
    }

    func stop() {
        guard started else { return }
        started = false
        emitLifecycle("terminate")
        clearTransientOverrides()
        maintenanceTimer?.invalidate()
        maintenanceTimer = nil
        if let terminateObserver {
            NSWorkspace.shared.notificationCenter.removeObserver(terminateObserver)
            self.terminateObserver = nil
        }
        DistributedNotificationCenter.default().removeObserver(self)
        for (_, work) in pendingFallbacks { work.cancel() }
        pendingFallbacks.removeAll()
    }

    // MARK: - 送信ヘルパー

    private func postEvent(_ kind: String, fields: [String: Any] = [:], requirePeer: Bool = true) {
        if requirePeer && !isPeerAlive { return }
        var payload = fields
        payload["v"] = CompanionProtocol.protocolVersion
        payload["kind"] = kind
        payload["pid"] = Int(ProcessInfo.processInfo.processIdentifier)
        payload["ts"] = Date().timeIntervalSince1970
        guard let data = try? JSONSerialization.data(withJSONObject: payload, options: []),
              let json = String(data: data, encoding: .utf8) else { return }
        DistributedNotificationCenter.default().postNotificationName(
            CompanionProtocol.eventNotification,
            object: nil,
            userInfo: ["json": json],
            deliverImmediately: true
        )
    }

    private func emitLifecycle(_ state: String) {
        let ver = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.5.0"
        postEvent("lifecycle", fields: ["state": state, "version": ver], requirePeer: false)
    }

    /// 秘匿入力（パスワード欄）中は一切の座標・状態を出さず、抑制合図のみ送る
    func emitSecureInput() {
        rhythm.reset()
        postEvent("secure", fields: ["active": true])
    }

    func emitSession(active: Bool, bundleID: String?, appKind: AppKind) {
        activeBundleID = active ? bundleID : nil
        if !active {
            lastCaretSentAt = 0
        }
        var fields: [String: Any] = ["active": active, "appKind": appKind.rawValue]
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("session", fields: fields)
    }

    func emitMode(effectiveMode: String, bundleID: String?, force: Bool = false) {
        let zState = currentZenzaiStateTag()
        let bid = bundleID ?? ""
        if !force, effectiveMode == lastEffectiveMode, zState == lastZenzaiState, bid == lastBundleID { return }
        lastEffectiveMode = effectiveMode
        lastZenzaiState = zState
        lastBundleID = bid
        var fields: [String: Any] = [
            "effectiveMode": effectiveMode,
            "zenzaiState": zState,
            "zenzaiBypassed": MeltypeConverter.shared.isZenzaiBypassed,
        ]
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("mode", fields: fields)
    }

    func emitZenzaiStatusChanged() {
        emitMode(effectiveMode: lastEffectiveMode.isEmpty ? "jp" : lastEffectiveMode, bundleID: activeBundleID, force: true)
    }

    func emitZenzaiInferring(_ inferring: Bool) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        postEvent("zenzai_inferring", fields: ["active": inferring])
    }

    /// キャレット座標・障害物矩形・変換中フラグを通知する（文字内容は一切含まない）。
    func emitCaret(rect: NSRect?, typing: Bool, composing: Bool, obstacles: [NSRect], bundleID: String?, force: Bool = false) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        let now = ProcessInfo.processInfo.systemUptime
        if !force && now - lastCaretSentAt < 0.08 { return }
        lastCaretSentAt = now
        var fields: [String: Any] = [
            "typing": typing,
            "composing": composing,
            "zenzaiActive": MeltypeConverter.shared.zenzaiActive,
            "obstacles": CompanionBridgeLogic.encodeRects(obstacles),
        ]
        if let encoded = CompanionBridgeLogic.encodeRect(rect) {
            fields["rect"] = encoded
        }
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("caret", fields: fields)
    }

    func emitRecommit(fromLength: Int, toLength: Int, bundleID: String?) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        var fields: [String: Any] = ["fromLen": fromLength, "toLen": toLength, "canUndo": true]
        if let bundleID { fields["bundleID"] = bundleID }
        postEvent("recommit", fields: fields)
    }

    func noteCommitted(charCount: Int) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        let res = rhythm.recordCommit(chars: charCount, now: Date())
        if res.changed || res.state == .flowing {
            postEvent("rhythm", fields: ["state": res.state.rawValue, "commits": res.commits, "chars": res.chars])
        }
    }

    func emitSuggestionsIfChanged(_ items: [SuggestionItem]) {
        guard isPeerAlive, !IsSecureEventInputEnabled() else { return }
        let top = Array(items.prefix(10))
        let sig = top.map { "\($0.reading)\t\($0.word)" }.joined(separator: "\n")
        guard sig != lastSuggestionsSignature else { return }
        lastSuggestionsSignature = sig
        let encoded = top.map { ["reading": $0.reading, "word": $0.word] }
        postEvent("suggestions_ready", fields: ["items": encoded])
    }

    func emitHintClear() {
        guard isPeerAlive else { return }
        postEvent("hint_clear")
    }

    func emitUpdateOffer(version: String, releaseUrl: String) {
        postEvent("update_offer", fields: ["version": version, "releaseUrl": releaseUrl])
    }

    // MARK: - Ack つき UI 委譲（不在・タイムアウト時は即座に Meltype 標準 UI へフォールバック）

    /// 候補の意味を補助アプリ吹き出しへ委譲する。相手が無効・180ms 以内に Ack 無しなら fallback() を実行する。
    func offerMeaning(_ text: String, fallback: @escaping () -> Void) {
        guard !IsSecureEventInputEnabled(),
              presence.hasCapability("bubbleHints", now: Date()) else {
            fallback()
            return
        }
        delegateWithAck(kind: "hint_meaning", fields: ["text": String(text.prefix(240))], timeout: 0.18, fallback: fallback)
    }

    /// 書き間違い（「もしかして」）を補助アプリ吹き出しへ委譲する。相手が無効・180ms 以内に Ack 無しなら fallback() を実行する。
    func offerMisspelling(_ text: String, fallback: @escaping () -> Void) {
        guard !IsSecureEventInputEnabled(),
              presence.hasCapability("bubbleHints", now: Date()) else {
            fallback()
            return
        }
        delegateWithAck(kind: "hint_misspelling", fields: ["text": String(text.prefix(240))], timeout: 0.18, fallback: fallback)
    }

    /// クイック語句登録を補助アプリのネイティブ小窓へ委譲する。相手が無効・200ms 以内に Ack 無しなら osascript fallback() を実行する。
    func offerQuickAdd(word: String, reading: String, fallback: @escaping () -> Void) {
        guard !IsSecureEventInputEnabled(),
              presence.hasCapability("quickAdd", now: Date()) else {
            fallback()
            return
        }
        let userDomains = NativeCore.shared.termDomains
            .filter { $0.isUser }
            .map { ["id": $0.id, "name": $0.name] }
        delegateWithAck(
            kind: "quick_add_request",
            fields: ["word": word, "reading": reading, "userDomains": userDomains],
            timeout: 0.20,
            fallback: fallback
        )
    }

    private func delegateWithAck(kind: String, fields: [String: Any], timeout: TimeInterval, fallback: @escaping () -> Void) {
        let reqID = UUID().uuidString
        var payload = fields
        payload["requestID"] = reqID
        let work = DispatchWorkItem { [weak self] in
            guard let self else { return }
            self.pendingFallbacks.removeValue(forKey: reqID)
            fallback()
        }
        pendingFallbacks[reqID] = work
        DispatchQueue.main.asyncAfter(deadline: .now() + timeout, execute: work)
        postEvent(kind, fields: payload)
    }

    // MARK: - 受信（ping / command）

    @objc private func onPing(_ note: Notification) {
        guard let json = decodePayload(note) else { return }
        DispatchQueue.main.async { [weak self] in
            self?.handlePing(json)
        }
    }

    @objc private func onCommand(_ note: Notification) {
        guard let json = decodePayload(note) else { return }
        DispatchQueue.main.async { [weak self] in
            self?.handleCommand(json)
        }
    }

    private func decodePayload(_ note: Notification) -> [String: Any]? {
        guard let str = note.userInfo?["json"] as? String,
              let data = str.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return nil }
        return obj
    }

    private func handlePing(_ json: [String: Any]) {
        let pid = Int32((json["pid"] as? Int) ?? 0)
        guard pid > 0 else { return }
        let bundleID = (json["bundleID"] as? String) ?? ""
        let caps = Set((json["capabilities"] as? [String]) ?? [])
        let wasAlive = isPeerAlive
        presence.receivePing(pid: pid, bundleID: bundleID, capabilities: caps, now: Date())
        if !wasAlive {
            emitLifecycle("alive")
            if let offer = UpdateManager.shared.offer {
                emitUpdateOffer(version: offer.version, releaseUrl: offer.releaseUrl.absoluteString)
            }
            if !lastEffectiveMode.isEmpty {
                emitMode(effectiveMode: lastEffectiveMode, bundleID: activeBundleID, force: true)
            }
        }
        if let reqID = json["requestID"] as? String {
            emitHealthReply(requestID: reqID)
        }
    }

    private func handleCommand(_ json: [String: Any]) {
        guard let action = json["action"] as? String else { return }
        let reqID = json["requestID"] as? String

        switch action {
        case "ack":
            if let reqID, let work = pendingFallbacks.removeValue(forKey: reqID) {
                work.cancel()
            }

        case "health_ping":
            emitHealthReply(requestID: reqID)

        case "zenzai_bypass":
            let ttl = (json["ttlSec"] as? Double) ?? 90.0
            MeltypeConverter.shared.setZenzaiBypass(ttlSeconds: ttl)
            emitZenzaiStatusChanged()

        case "zenzai_resume":
            MeltypeConverter.shared.setZenzaiBypass(ttlSeconds: 0)
            emitZenzaiStatusChanged()

        case "zenzai_warmup":
            if !IsSecureEventInputEnabled() {
                MeltypeConverter.shared.warmUpZenzaiIfIdle(force: true)
            }

        case "set_runtime_domains":
            let domains = (json["domains"] as? [String]) ?? []
            let ttl = (json["ttlSec"] as? Double) ?? 120.0
            if runtimeDomains.set(domains: domains, ttl: ttl, now: Date()) {
                NativeCore.shared.setRuntimeTermDomains(runtimeDomains.activeDomains(now: Date()))
            }

        case "quick_add_submit":
            let word = QuickAddWord.normalized((json["word"] as? String) ?? "")
            let reading = QuickAddWord.normalized((json["reading"] as? String) ?? "")
            let domainID = (json["domainID"] as? String) ?? ""
            let error: String?
            if !domainID.isEmpty {
                error = NativeCore.shared.addUserTermWord(domainID: domainID, reading: reading, word: word)
            } else {
                error = activeController?.handleBridgeAddUserWord(reading: reading, word: word)
                    ?? addUserWordWithoutSession(reading: reading, word: word)
            }
            sendCommandResult(requestID: reqID, action: action, ok: error == nil, message: error ?? "「\(word)」を登録しました。")

        case "suggestion_decision":
            let decision = (json["decision"] as? String) ?? ""
            let reading = (json["reading"] as? String) ?? ""
            let word = (json["word"] as? String) ?? ""
            guard !reading.isEmpty, !word.isEmpty else { return }
            if decision == "accept" {
                let err = activeController?.handleBridgeAcceptSuggestion(reading: reading, word: word)
                    ?? addUserWordWithoutSession(reading: reading, word: word)
                sendCommandResult(requestID: reqID, action: action, ok: err == nil, message: err ?? "「\(word)」を辞書に登録しました。")
            } else if decision == "reject" {
                activeController?.handleBridgeRejectSuggestion(reading: reading, word: word)
                sendCommandResult(requestID: reqID, action: action, ok: true, message: "「\(word)」を見送りました。")
            }

        case "open_suggestions":
            activeController?.handleBridgeOpenSuggestions()

        case "undo_recommit":
            let ok = activeController?.handleBridgeUndoRecommit() ?? false
            sendCommandResult(requestID: reqID, action: action, ok: ok, message: ok ? "直前の変換を戻しました。" : "戻せる変換がありません。")

        case "accept_misspelling":
            let ok = activeController?.handleBridgeAcceptMisspelling() ?? false
            sendCommandResult(requestID: reqID, action: action, ok: ok, message: ok ? "修正しました。" : "")

        case "learn_language":
            let word = ((json["word"] as? String) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            let english = (json["english"] as? Bool) ?? true
            guard !word.isEmpty else {
                sendCommandResult(requestID: reqID, action: action, ok: false, message: "学習する語が空です。")
                return
            }
            let err = NativeCore.shared.setLearnedWord(word, english: english)
            let label = english ? "英字のまま" : "かなにする"
            sendCommandResult(requestID: reqID, action: action, ok: err == nil, message: err ?? "「\(word)」を\(label)として覚えました。")

        case "open_judge":
            let word = (json["word"] as? String) ?? ""
            let before = (json["before"] as? String) ?? ""
            let after = (json["after"] as? String) ?? ""
            DictionaryApp.open(tab: "judge", word: word, before: before, after: after) { _ in }

        case "open_dict":
            let tab = json["tab"] as? String
            DictionaryApp.open(tab: tab) { _ in }

        case "quick_add":
            activeController?.handleBridgeQuickAddTrigger()

        case "reconvert":
            let ok = activeController?.handleBridgeReconvert() ?? false
            sendCommandResult(requestID: reqID, action: action, ok: ok, message: ok ? "再変換を開始しました。" : "再変換できる選択がありません。")

        case "toggle_live":
            let current = NativeCore.shared.settingBool(key: "LiveConversion", default: true)
            let next = !current
            let err = NativeCore.shared.setSetting(key: "LiveConversion", jsonLiteral: next ? "true" : "false")
            sendCommandResult(requestID: reqID, action: action, ok: err == nil,
                              message: err ?? "ライブ変換を \(next ? "ON" : "OFF") にしました。")

        case "toggle_zenzai":
            let current = NativeCore.shared.zenzaiEnabled
            let next = !current
            let ok = NativeCore.shared.setZenzaiEnabled(next)
            if ok { ZenzaiModel.shared.poll(enabled: next) }
            sendCommandResult(requestID: reqID, action: action, ok: ok,
                              message: ok ? "Zenzai を \(next ? "ON" : "OFF") にしました。" : "Zenzai の設定を変更できませんでした。")

        case "cycle_detection_level":
            let current = NativeCore.shared.settingString(key: "DetectionLevel", default: "Balanced")
            let next = CompanionBridgeLogic.nextDetectionLevel(after: current)
            let err = NativeCore.shared.setSetting(key: "DetectionLevel", jsonLiteral: "\"\(next)\"")
            sendCommandResult(requestID: reqID, action: action, ok: err == nil,
                              message: err ?? "自動判定の強さを「\(CompanionBridgeLogic.detectionLevelLabel(next))」にしました。")

        case "toggle_domain":
            guard let id = json["domainID"] as? String, !id.isEmpty else { return }
            let enabled = (json["enabled"] as? Bool) ?? true
            let ok = NativeCore.shared.setTermDomain(id, enabled: enabled)
            sendCommandResult(requestID: reqID, action: action, ok: ok,
                              message: ok ? "専門用語集（\(id)）を \(enabled ? "ON" : "OFF") にしました。" : "分野を切り替えられませんでした。")

        case "import_term_domain":
            guard let path = json["path"] as? String, !path.isEmpty else { return }
            let err = NativeCore.shared.importTermDomain(path: path)
            sendCommandResult(requestID: reqID, action: action, ok: err == nil,
                              message: err ?? "専門用語集を取り込みました。")

        case "prepare_paste":
            let suppress = (json["suppressSec"] as? Double) ?? 2.0
            pasteGuard.arm(seconds: suppress, now: Date())
            activeController?.handleBridgePreparePaste()
            if let reqID {
                postEvent("paste_ready", fields: ["requestID": reqID])
            }

        case "request_recent_text":
            guard let reqID else { return }
            if IsSecureEventInputEnabled() {
                postEvent("recent_text_reply", fields: ["requestID": reqID, "text": "", "source": "secure"])
                return
            }
            if let recent = activeController?.handleBridgeRecentText(), !recent.text.isEmpty {
                var fields: [String: Any] = [
                    "requestID": reqID,
                    "text": recent.text,
                    "source": recent.source,
                ]
                if let bid = activeBundleID { fields["bundleID"] = bid }
                postEvent("recent_text_reply", fields: fields)
            } else {
                postEvent("recent_text_reply", fields: ["requestID": reqID, "text": "", "source": "none"])
            }

        case "replace_recent_text":
            guard let reqID else { return }
            let original = (json["original"] as? String) ?? ""
            let replacement = (json["replacement"] as? String) ?? ""
            let source = (json["source"] as? String) ?? "committed"
            let ok = !IsSecureEventInputEnabled()
                && !original.isEmpty
                && !replacement.isEmpty
                && (activeController?.handleBridgeReplaceRecentText(original: original, replacement: replacement, source: source) ?? false)
            postEvent("replace_recent_result", fields: ["requestID": reqID, "ok": ok])

        case "check_update":
            UpdateManager.shared.checkNow()

        case "prompt_update":
            UpdateManager.shared.promptUpdate()

        default:
            break
        }
    }

    private func sendCommandResult(requestID: String?, action: String, ok: Bool, message: String) {
        var fields: [String: Any] = ["action": action, "ok": ok, "message": message]
        if let requestID { fields["requestID"] = requestID }
        postEvent("command_result", fields: fields)
    }

    private func addUserWordWithoutSession(reading: String, word: String) -> String? {
        guard let temp = NativeCore.shared.createSession() else { return "辞書を開けませんでした。" }
        defer { NativeCore.shared.destroySession(temp) }
        return NativeCore.shared.addUserWord(temp, reading: reading, word: word)
    }

    private func emitHealthReply(requestID: String?) {
        let ver = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.5.0"
        let domains = NativeCore.shared.termDomains
        var fields: [String: Any] = [
            "version": ver,
            "zenzaiEnabled": NativeCore.shared.zenzaiEnabled,
            "zenzaiReady": ZenzaiModel.shared.isReady,
            "zenzaiSuspended": ZenzaiModel.shared.isSuspended,
            "zenzaiBypassed": MeltypeConverter.shared.isZenzaiBypassed,
            "zenzaiState": currentZenzaiStateTag(),
            "liveConversion": NativeCore.shared.settingBool(key: "LiveConversion", default: true),
            "detectionLevel": NativeCore.shared.settingString(key: "DetectionLevel", default: "Balanced"),
            "enabledDomains": domains.filter { $0.enabled }.map { $0.id },
            "allDomains": domains.map { ["id": $0.id, "name": $0.name, "enabled": $0.enabled, "isUser": $0.isUser] },
            "runtimeDomains": currentRuntimeDomains,
            "suggestionsCount": activeController?.handleBridgeSuggestionsCount() ?? 0,
        ]
        if let requestID { fields["requestID"] = requestID }
        if let offer = UpdateManager.shared.offer { fields["updateVersion"] = offer.version }
        if let bid = activeBundleID { fields["activeBundleID"] = bid }
        postEvent("health_reply", fields: fields)
    }

    private func currentZenzaiStateTag() -> String {
        if !NativeCore.shared.zenzaiEnabled { return "off" }
        if ZenzaiModel.shared.isSuspended { return "suspended" }
        if MeltypeConverter.shared.isZenzaiBypassed { return "bypass" }
        if ZenzaiModel.shared.isReady { return "ready" }
        if ZenzaiModel.shared.isBusy { return "downloading" }
        return "off"
    }

    private func maintenanceTick() {
        let now = Date()
        let pruned = presence.prune(now: now)
        if pruned && !isPeerAlive {
            clearTransientOverrides()
        }
        if runtimeDomains.expireIfNeeded(now: now) {
            NativeCore.shared.setRuntimeTermDomains(runtimeDomains.activeDomains(now: now))
        }
        if isPeerAlive && !IsSecureEventInputEnabled() {
            let res = rhythm.tick(now: now)
            if res.changed {
                postEvent("rhythm", fields: ["state": res.state.rawValue, "commits": res.commits, "chars": res.chars])
            }
        }
    }

    private func clearTransientOverrides() {
        MeltypeConverter.shared.setZenzaiBypass(ttlSeconds: 0)
        if runtimeDomains.clear() {
            NativeCore.shared.setRuntimeTermDomains([])
        }
        rhythm.reset()
        lastSuggestionsSignature = ""
    }
}
