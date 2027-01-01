// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation
import MeltypeDictionaryKit
import os

/// Zenzai (ニューラル変換) のモデル (重み。GGUF) の取得と、使ってよいかの管理。IME のプロセスで 1 つだけ動く。
/// 設定の「Zenzai」が ON になったときだけ用意する。アプリに同梱されていればそれを写し (要件 195)、無ければ HTTPS で 1 回取得する。送るのは取得の要求だけで、打った内容は一切送らない。
/// 自動で ON になった人 (ZenzaiSetup) のところでは、頼まれずに取得しない。
/// 取得の作法は Updater.swift と同じ (使い捨てセッション・Cookie/認証/キャッシュ無し・転送先のホストを許可リストで制限)。
/// 取得したファイルは、サイズと SHA-256 がアプリに固定した値と合うことを確かめてから置く (別のファイルを native コードに読ませない)。
/// 状態 (isReady など) はメインスレッドだけで触る。通信・検査は裏のスレッドで行い、結果はメインスレッドに戻す (入力を止めない)。
final class ZenzaiModel {
    /// 取得元と、期待するサイズ・SHA-256。テストは、ここを差し替えた Source (ローカルの file: URL など) で動かす。
    struct Source {
        var url: URL
        var size: Int64
        var sha256: String
        /// 転送 (リダイレクト) 先として許すホスト。https 以外への転送は、ここに関係なく許さない (HostRestrictedDelegate)。
        var allowedHost: (String) -> Bool
        /// 取得元の URL に許すスキーム。本番は https だけ。
        var allowedSchemes: Set<String> = ["https"]
        var fileName: String
        /// 前の版のアプリが置いたモデル。今のモデルの準備ができたあと、名前・サイズ・SHA-256 がすべて合う通常のファイルだけを消す (要件 047)。
        var retired: [Retired] = []

        /// 消してよい前のモデル (models フォルダーの中の名前と、そのファイルの固定値)。
        struct Retired {
            var fileName: String
            var size: Int64
            var sha256: String
        }

        /// zenz-v3.2-small (Miwa Keita) 70% と genmai-90M v1.0.0 (subdiox) 30% の重みを平均した Q5_K_M (要件 193。作り方は tools/mix-zenz-model.py)。
        /// ライセンスは CC BY-SA 4.0。このリポジトリの Release (zenzai-model-1) に置いてある。サイズと SHA-256 は、Mac で測ったファイルそのものの値。
        static let production = Source(
            url: URL(string: "https://github.com/whitewater-png/Meltype-for-Mac/releases/download/zenzai-model-1/zenz-v3.2-small-genmai-90M-mix30-Q5_K_M.gguf")!,
            size: 72_465_344,
            sha256: "ed758d25057704200f7eb00f6e45a2a02ab6b2ec6530b4abf096c81f274bab87",
            // GitHub は Release のファイルを *.githubusercontent.com に転送する。更新の zip (Updater.swift) と同じ範囲を許す。
            // サイズと SHA-256 を固定して、合わないファイルは使わないので、許すホストの役目は、関係ないホストへ要求を送らないこと。
            allowedHost: { $0 == "github.com" || $0 == "githubusercontent.com" || $0.hasSuffix(".githubusercontent.com") },
            fileName: "zenz-v3.2-small-genmai-90M-mix30-Q5_K_M.gguf",
            // 前の版が Hugging Face から取得したもの。zenz-v3.2-small は 1.3.0 から、zenz-v3.1-small は 1.2.x まで
            retired: [Retired(fileName: "zenz-v3.2-small-Q5_K_M.gguf", size: 73_871_936,
                              sha256: "29c223d4c23327b80fd13ebb5ab2555057a46317997d5da391584ffbef0db673"),
                      Retired(fileName: "zenz-v3.1-small-Q5_K_M.gguf", size: 73_871_968,
                              sha256: "4de930c06bef8c263aa1aa40684af206db4ce1b96375b3b8ed0ea508e0b14f6c")]
        )
    }

    static let shared = ZenzaiModel(source: .production, dataDirectory: {
        if let path = NativeCore.shared.dataDirectory { return URL(fileURLWithPath: path, isDirectory: true) }
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/Meltype", isDirectory: true)
    }, bundled: bundledURL(.production), mayDownload: { ZenzaiSetup.shared.mayDownload })

    /// アプリに同梱したモデルの場所 (Contents/Resources/zenzai/<ファイル名>)。新しく入れる人のファイルにだけ入っている (要件 195)。あるかは見ない。
    static func bundledURL(_ source: Source) -> URL? {
        Bundle.main.resourceURL?.appendingPathComponent("zenzai", isDirectory: true).appendingPathComponent(source.fileName)
    }

    private static let logger = Logger(subsystem: "io.github.yksr-melt.inputmethod.Meltype", category: "zenzai")

    let source: Source
    private let dataDirectory: () -> URL
    /// 取得に失敗したとき、設定を OFF に戻す処理 (既定は config.json の Zenzai を false にする)。戻せたら true。
    private let turnOffSetting: () -> Bool
    /// アプリに同梱したモデル (無いこともある)。
    private let bundled: URL?
    /// 頼まれずに取りに行ってよいか。自動で ON になった人では false (要件 195)。
    private let mayDownload: () -> Bool

    /// モデルがあり、検査も通った (取得が終わった)。前の版のモデルを使い続けているとき (previousWeightURL) も true。
    private(set) var isReady = false { didSet { noteUsable() } }
    /// 今の版のモデルが手元に無く、頼まれるまで取りに行かないで待っている (要件 195)。
    private(set) var isMissing = false
    /// 今の版のモデルを取得するまで使い続ける、前の版のモデル (検査ずみ)。
    private var previousWeightURL: URL?
    /// 速さを確かめている途中 (ZenzaiSetup)。設定タブの文と、軽いモデルを使わないでおくこと (要件 201) に使う。
    var isTrying = false { didSet { if isTrying != oldValue { onTryingChange?() } } }
    var onTryingChange: (() -> Void)?
    /// 長い休みが続いた (Converter が呼ぶ)。自動で ON になった人では、設定を OFF に戻す (ZenzaiSetup が入れる)。
    var whenTooSlow: (() -> Void)?
    /// 使える・使えないが変わったとき。本体に知らせるのに使う (使えないあいだは、本体も OFF と同じに変換する)。
    var onUsableChange: ((Bool) -> Void)?
    private var lastUsable = false
    /// 取得を始めた回数 (テストが、通信しないことを確かめるのに使う)。
    private(set) var downloadCount = 0
    /// 取得 (または既にあるファイルの検査) をしている。同時に 2 つは走らせない。
    private(set) var isBusy = false
    /// 止めている理由。遅い (slow) ときは時間がたつか入力メニューから戻る。読み込めなかった (loadFailed) ときは、IME を起動し直すまで戻さない。
    enum Suspension { case slow, loadFailed }
    private(set) var suspension: Suspension? { didSet { noteUsable() } }
    /// 動かしたが遅い・読み込めなかったので、今は使わない。
    var isSuspended: Bool { suspension != nil }
    /// 遅さで休んでいるとき、自動で戻す予約 (要件 164)。メインスレッドだけ。
    private var resumeItem: DispatchWorkItem?
    /// 設定が ON のあいだに 1 度試した。失敗しても、設定を OFF → ON にし直すまで、取り直さない (通信を繰り返さない)。
    private var attempted = false
    private var timer: Timer?
    /// データフォルダー (config.json の置き場所) の変更の知らせ (要件 115)。作れないあいだは nil (2 秒ごとのタイマーだけで見る)。メインスレッドだけ。
    private var watcher: DispatchSourceFileSystemObject?
    /// 知らせのまとめ (続けて届いても、落ち着いてから 1 回だけ poll する)。メインスレッドだけ。
    private var coalescer = ZenzaiWatchCoalescer()
    private var pendingFire: DispatchWorkItem?
    /// 最後に見た設定 (Zenzai が ON か)。タイマーの間隔を決めるのに使う。メインスレッドだけ。
    private var lastEnabled = false
    /// 状態が変わったとき (メインスレッド)。テストが待つのに使う。
    var onChange: (() -> Void)?
    /// 取得・検査の世代。設定を OFF にして中止するたびに進め、古い世代の結果 (遅れて届く完了) は捨てる。メインスレッドだけ。
    private var generation = 0
    private var downloadTask: URLSessionDownloadTask?
    private var currentPart: URL?
    /// 止めたときの状態 (suspend)。戻したら nil。OFF → ON にし直したとき、状態ファイルに書き戻すのに使う。
    private var suspendedStatus: ZenzaiStatus?
    /// 状態ファイルの今の state (書いたもの。まだ書いていなければ、最初に 1 回だけファイルから読む)。メインスレッドだけ。
    private var knownState: ZenzaiStatus.State?
    private var knownStateLoaded = false
    private var statusOffersFetch = false

    init(source: Source, dataDirectory: @escaping () -> URL, turnOffSetting: (() -> Bool)? = nil,
         bundled: URL? = nil, mayDownload: @escaping () -> Bool = { true }) {
        self.bundled = bundled
        self.mayDownload = mayDownload
        self.source = source
        self.dataDirectory = dataDirectory
        self.turnOffSetting = turnOffSetting ?? { NativeCore.shared.setZenzaiEnabled(false) }
    }

    // ---- 保存場所 ----

    /// データフォルダー。場所は FFI で本体に尋ねるので、1 度だけ求めて覚える (変換のたびに尋ねない)。メインスレッドだけで触る。
    private lazy var dataDirectoryURL: URL = dataDirectory()
    var modelsDirectory: URL { dataDirectoryURL.appendingPathComponent("models", isDirectory: true) }
    var weightURL: URL { modelsDirectory.appendingPathComponent(source.fileName) }
    /// 変換に使うモデル。ふつうは weightURL、前の版のモデルを使い続けているあいだはそちら。
    var activeWeightURL: URL { previousWeightURL ?? weightURL }
    var statusFile: URL { dataDirectoryURL.appendingPathComponent("zenzai.json") }
    /// 取得する大きさ (MB。画面に出す)。
    var megabytes: Int { Int((Double(source.size) / 1_000_000).rounded()) }

    /// 変換に使ってよいか (モデルが準備でき、このプロセスで止められていない)。
    var isUsable: Bool { isReady && !isSuspended }

    private func noteUsable() {
        guard isUsable != lastUsable else { return }
        lastUsable = isUsable
        onUsableChange?(isUsable)
    }

    // ---- 取得を始める ----

    /// IME の起動時に 1 回呼ぶ。設定を見て、ON ならモデルを用意する (設定タブでの切り替えは、別のプロセスが config.json を書くので、それを拾う)。
    /// 拾い方 (要件 115): データフォルダーの変更の知らせ (config.json は置き換えで書かれるので、ファイルではなくフォルダーを見る) で、落ち着いてからすぐ見る。
    /// タイマーはその保険で、ON のあいだと、知らせを受けられないあいだは今までどおり 2 秒ごと。OFF で知らせを受けられるあいだは 30 秒ごと。どちらも許容幅を付ける。
    func start() {
        guard timer == nil else { return }
        startWatching()
        // 用意ができるまでは使えない、と本体に先に知らせる
        onUsableChange?(isUsable)
        lastEnabled = Self.wanted()
        poll(enabled: lastEnabled)
        reschedule()
    }

    /// モデルを用意すべきか (設定が ON か、速さの確認中)。本体を使えないときは設定も読めないので、本人の変更とは取らない。
    private static func wanted() -> Bool {
        let setting = NativeCore.shared.zenzaiEnabled
        return NativeCore.shared.isCompatible ? ZenzaiSetup.shared.observe(setting) : setting
    }

    /// タイマー・知らせの 1 回分 (メインスレッド)。設定を見て poll し、準備ができていれば先読みし、タイマーの間隔を合わせ直す。
    private func tick() {
        // フォルダーが後からできた・作り直されたときは、ここで見張りを作り直す (作れなければ 2 秒ごとのまま)
        if watcher == nil { startWatching() }
        lastEnabled = Self.wanted()
        poll(enabled: lastEnabled)
        takeFetchRequest()
        // 準備ができたら、入力の無いときにモデルを先に読み込む (最初のキーで止まらないように)。OFF のあいだは Zenzai を読まない (軽いモデルを使うなら、そちらを読む。要件 201)
        if isUsable { MeltypeConverter.shared.warmUpZenzaiIfIdle() }
        reschedule()
    }

    /// タイマーを、今の設定と見張りの有無に合った間隔・許容幅にする (同じなら作り直さない)。メインスレッド。
    private func reschedule() {
        let timing = ZenzaiPollTiming.timing(enabled: lastEnabled, watching: watcher != nil)
        if let timer, timer.isValid, timer.timeInterval == timing.interval {
            timer.tolerance = timing.tolerance
            return
        }
        timer?.invalidate()
        let next = Timer.scheduledTimer(withTimeInterval: timing.interval, repeats: true) { [weak self] _ in self?.tick() }
        next.tolerance = timing.tolerance
        timer = next
    }

    /// データフォルダーの変更の知らせを受け始める。フォルダーが無い・開けないときは何もしない (2 秒ごとのタイマーで見る)。メインスレッド。
    private func startWatching() {
        guard watcher == nil else { return }
        let descriptor = open(dataDirectoryURL.path, O_EVTONLY)
        guard descriptor >= 0 else { return }
        let source = DispatchSource.makeFileSystemObjectSource(fileDescriptor: descriptor, eventMask: [.write, .delete, .rename], queue: .main)
        // 知らせは今の見張り (self.watcher) から読む (取り替えるときは前のものを cancel するので、前の見張りの知らせはもう呼ばれない)
        source.setEventHandler { [weak self] in
            guard let self, let current = self.watcher else { return }
            if !current.data.isDisjoint(with: [.delete, .rename]) {
                // フォルダーそのものが消えた・名前が変わった。この見張りはもう当てにならないので、やめる。続く tick ですぐ作り直しを試し、作れなければ 2 秒ごとに戻す
                self.stopWatching()
                self.tick()
                return
            }
            self.noteDirectoryChange()
        }
        source.setCancelHandler { close(descriptor) }
        watcher = source
        source.resume()
    }

    private func stopWatching() {
        watcher?.cancel()
        watcher = nil
        pendingFire?.cancel()
        pendingFire = nil
        coalescer = ZenzaiWatchCoalescer()
    }

    /// 単調な時計の秒 (DispatchQueue.asyncAfter と同じ時計)。
    private static func uptime() -> TimeInterval { TimeInterval(DispatchTime.now().uptimeNanoseconds) / 1_000_000_000 }

    /// フォルダーが変わった知らせ。まとめて、落ち着いたら 1 回だけ tick する。メインスレッド。
    private func noteDirectoryChange() {
        let now = Self.uptime()
        scheduleFire(at: coalescer.note(at: now), now: now)
    }

    private func scheduleFire(at deadline: TimeInterval, now: TimeInterval) {
        pendingFire?.cancel()
        let item = DispatchWorkItem { [weak self] in self?.fireCoalesced() }
        pendingFire = item
        DispatchQueue.main.asyncAfter(deadline: .now() + max(0, deadline - now), execute: item)
    }

    private func fireCoalesced() {
        pendingFire = nil
        let now = Self.uptime()
        let result = coalescer.fire(at: now)
        if result.poll { tick() }
        if let next = result.next { scheduleFire(at: next, now: now) }
    }

    /// 設定の ON/OFF を渡す (メインスレッド)。ON で、まだ用意できていなければ取得を始める。
    /// OFF なら、取得の途中なら中止して (一時ファイルも消す)、状態を OFF にする。通信はしない。次に ON になったとき取り直せるようにする。
    /// OFF にしても、読み込み済みのモデルのメモリは、IME を起動し直すまで残る (azooKey が持っている)。
    func poll(enabled: Bool) {
        guard enabled else {
            attempted = false
            cancelDownload()
            markOff()
            return
        }
        // 前の版のモデルで動いていて、本人が設定を入れ直したときは、下へ進んで今の版を取得する
        if isReady, !(isMissing && mayDownload()) {
            // OFF にしていたあとに ON へ戻した。準備はできているので、状態の表示だけ戻す (休みから戻したときに書けず、slow のまま残った表示も直す)
            if needsReadyStatus { writeStatus(suspendedStatus ?? readyStatus) }
            return
        }
        guard !isBusy, !attempted else { return }
        attempted = true
        isBusy = true
        generation += 1
        let mine = generation
        let weight = weightURL
        // 既にファイルがあれば検査だけ (通信しない)。無ければ取得
        let existing = FileManager.default.fileExists(atPath: weight.path)
        let bundled = bundled.flatMap { FileManager.default.fileExists(atPath: $0.path) ? $0 : nil }
        let mayDownload = mayDownload()
        if !existing, bundled != nil { removeLeftovers() }
        writeStatus(isTrying ? ZenzaiStatus(state: .trial)
            : existing || bundled != nil || !mayDownload ? ZenzaiStatus(state: .checking) : ZenzaiStatus(state: .downloading, progress: 0))
        DispatchQueue.global(qos: .utility).async { [self] in
            // 既にあるファイルが合っていれば、通信しない (IME を起動し直すたびに取り直さない)
            if verify(weight) == nil {
                DispatchQueue.main.async { if self.generation == mine { self.finish(error: nil) } }
                return
            }
            // 同梱されていれば写して使う (通信しない。更新でアプリの中から消えても使い続けられる。要件 195)
            if let bundled, copyBundled(bundled, to: weight) == nil {
                DispatchQueue.main.async { if self.generation == mine { self.finish(error: nil) } }
                return
            }
            guard mayDownload else {
                // 頼まれるまで取りに行かない。アプリが知っている前の版のモデルが残っていれば、それを使い続ける
                let previous = source.retired.first { verify(modelsDirectory(file: $0.fileName, beside: weight), size: $0.size, sha256: $0.sha256) == nil }
                    .map { modelsDirectory(file: $0.fileName, beside: weight) }
                DispatchQueue.main.async { if self.generation == mine { self.finishWithoutModel(previous: previous) } }
                return
            }
            DispatchQueue.main.async { if self.generation == mine { self.download() } }
        }
    }

    /// weight と同じフォルダーの中のファイル (裏のスレッドから呼ぶので、dataDirectoryURL には触らない)。
    private func modelsDirectory(file: String, beside weight: URL) -> URL { weight.deletingLastPathComponent().appendingPathComponent(file) }

    /// 今の版のモデルが無く、取りにも行かないと決めた (メインスレッド)。設定は変えない。
    private func finishWithoutModel(previous: URL?) {
        isBusy = false
        isMissing = true
        previousWeightURL = previous
        isReady = previous != nil
        Self.logger.info("今の版の Zenzai のモデルがありません。頼まれるまで取得しません (前の版のモデル: \(previous == nil ? "なし" : "使う", privacy: .public))")
        writeStatus(previous == nil ? ZenzaiStatus(state: .needsModel, megabytes: megabytes) : readyStatus)
        onChange?()
    }

    /// 本人が「モデルを取得する」を選んだ (入力メニュー・設定タブ)。メインスレッド。
    func fetch() {
        guard isMissing, !isBusy else { return }
        isBusy = true
        generation += 1
        download()
    }

    /// 設定タブ (別のプロセス) が置いた「取得して」の印を見る。待っているとき (isMissing) だけ取得し、要らなくなった印は消す。
    private func takeFetchRequest() {
        let file = dataDirectoryURL.appendingPathComponent(ZenzaiStatus.fetchRequestName)
        guard !isBusy, isMissing || isReady || !lastEnabled, FileManager.default.fileExists(atPath: file.path) else { return }
        try? FileManager.default.removeItem(at: file)
        if lastEnabled { fetch() }
    }

    /// 設定を本人が変えたので、もう一度用意してよい (次の poll で始める)。メインスレッド。
    func allowPreparation() { attempted = false }

    /// 同梱のモデルを、models フォルダーへ写す。検査を通ったものだけを置く。だめなら理由 (裏のスレッドから呼ぶ)。
    /// FileManager.copyItem は、APFS では中身を共有する写し方 (clone) になり、場所をほとんど使わない。
    private func copyBundled(_ bundled: URL, to destination: URL) -> String? {
        let manager = FileManager.default
        let directory = destination.deletingLastPathComponent()
        let part = directory.appendingPathComponent("download.\(UUID().uuidString).part")
        do {
            try manager.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            try manager.setAttributes([.posixPermissions: 0o700], ofItemAtPath: directory.path)
            try manager.copyItem(at: bundled, to: part)
        } catch {
            try? manager.removeItem(at: part)
            Self.logger.error("同梱の Zenzai のモデルを写せませんでした")
            return "同梱のモデルを写せませんでした。"
        }
        guard let error = verify(part) ?? install(part, to: destination) else { return nil }
        try? manager.removeItem(at: part)
        Self.logger.error("同梱の Zenzai のモデルを使えません: \(error, privacy: .public)")
        return error
    }

    /// 取得・検査の途中なら中止する (メインスレッド)。通信を打ち切り、一時ファイルを消す。失敗とは扱わない (設定は利用者が OFF にしたもの)。
    private func cancelDownload() {
        guard isBusy else { return }
        generation += 1   // 動いている取得・検査の結果は、これ以降捨てる
        isBusy = false
        downloadTask?.cancel()
        downloadTask = nil
        if let part = currentPart { try? FileManager.default.removeItem(at: part) }
        currentPart = nil
        lastReported = (percent: -1, at: Date.distantPast)
        Self.logger.info("Zenzai が OFF になったので、モデルの取得を中止しました")
        onChange?()
    }

    // ---- 取得 ----

    /// 前の IME が途中で終わって残した一時ファイル (モデルの download.*.part と、状態の zenzai.*.tmp) を消す。
    private func removeLeftovers() {
        let manager = FileManager.default
        let leftovers: [(directory: URL, matches: (String) -> Bool)] = [
            (modelsDirectory, { $0.hasPrefix("download.") && $0.hasSuffix(".part") }),
            (dataDirectoryURL, { $0.hasPrefix("zenzai.") && $0.hasSuffix(".tmp") }),
        ]
        for (directory, matches) in leftovers {
            for name in (try? manager.contentsOfDirectory(atPath: directory.path)) ?? [] where matches(name) {
                try? manager.removeItem(at: directory.appendingPathComponent(name))
            }
        }
    }

    private func download() {
        downloadCount += 1
        removeLeftovers()
        guard let scheme = source.url.scheme?.lowercased(), source.allowedSchemes.contains(scheme) else {
            finish(error: "モデルの取得先が https ではありません。")
            return
        }
        // ファイルがあったが検査に通らなかったとき (確認中) も、ここから取得の状態にする
        writeStatus(ZenzaiStatus(state: .downloading, progress: 0))
        let mine = generation
        let destinationURL = weightURL
        let directory = modelsDirectory
        do {
            // モデルのフォルダーは本人だけが読める権限 (0700)。前の版が別の権限で作ったものも直す
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            try FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: directory.path)
        } catch {
            finish(error: "モデルを置くフォルダーを作れませんでした。")
            return
        }
        let part = directory.appendingPathComponent("download.\(UUID().uuidString).part")
        currentPart = part
        let delegate = ZenzaiDownloadDelegate(destination: part, limit: source.size, source: source) { [weak self] percent in
            DispatchQueue.main.async { if let self, self.generation == mine { self.reportProgress(percent) } }
        } completion: { [weak self] failure in
            guard let self else { return }
            DispatchQueue.global(qos: .utility).async {
                var error = failure
                if error == nil {
                    // 検査 → 権限 → 置き換え。途中で止まっても、検査前のファイルは weightURL に置かない
                    error = self.verify(part) ?? self.install(part, to: destinationURL)
                }
                if error != nil { try? FileManager.default.removeItem(at: part) }
                DispatchQueue.main.async {
                    // OFF にして中止したあとの完了 (中止の知らせ・遅れて届いた成功) は、状態に反映しない
                    guard self.generation == mine else { try? FileManager.default.removeItem(at: part); return }
                    self.currentPart = nil
                    self.downloadTask = nil
                    self.finish(error: error)
                }
            }
        }
        let configuration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 30
        configuration.timeoutIntervalForResource = 30 * 60
        configuration.httpCookieStorage = nil
        configuration.urlCache = nil
        configuration.httpShouldSetCookies = false
        let session = URLSession(configuration: configuration, delegate: delegate, delegateQueue: nil)
        var request = URLRequest(url: source.url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 30)
        request.setValue("Meltype/\(UpdateManager.shared.currentVersion)", forHTTPHeaderField: "User-Agent")
        let task = session.downloadTask(with: request)
        downloadTask = task
        task.resume()
        session.finishTasksAndInvalidate()
    }

    /// サイズと SHA-256 が固定した値と合うか。合えば nil、だめなら理由 (裏のスレッドから呼ぶ)。
    private func verify(_ file: URL) -> String? { verify(file, size: source.size, sha256: source.sha256) }

    private func verify(_ file: URL, size expected: Int64, sha256: String) -> String? {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: file.path),
              attributes[.type] as? FileAttributeType == .typeRegular,
              let size = attributes[.size] as? Int64 ?? (attributes[.size] as? NSNumber)?.int64Value else { return "モデルのファイルを読めませんでした。" }
        guard size == expected else { return "モデルのサイズが固定した値と一致しませんでした (\(size) バイト)。" }
        guard let actual = Updater.sha256(of: file) else { return "モデルのファイルを読めませんでした。" }
        guard actual == sha256 else { return "モデルの SHA-256 が固定した値と一致しませんでした。" }
        return nil
    }

    /// 検査を通した一時ファイルを、本人だけが読める権限 (0600) にして、本来の場所に置き換える。
    private func install(_ part: URL, to destination: URL) -> String? {
        let manager = FileManager.default
        do {
            try manager.setAttributes([.posixPermissions: 0o600], ofItemAtPath: part.path)
        } catch {
            return "モデルの権限を設定できませんでした。"
        }
        if rename(part.path, destination.path) != 0 { return "モデルを所定の場所に置けませんでした。" }
        return nil
    }

    private var lastReported = (percent: -1, at: Date.distantPast)

    /// 進みを状態ファイルに書く (百分率が変わり、前の書き込みから 1 秒以上たったときだけ)。メインスレッド。
    private func reportProgress(_ percent: Int) {
        guard isBusy, percent != lastReported.percent, Date().timeIntervalSince(lastReported.at) >= 1 else { return }
        lastReported = (percent, Date())
        writeStatus(ZenzaiStatus(state: .downloading, progress: percent))
    }

    /// 取得 (または検査) の終わり。error が nil なら準備完了。メインスレッド。
    private func finish(error: String?) {
        isBusy = false
        if let error {
            // 通信できない・値が合わない。OFF に戻して、理由を設定タブと os_log に出す (取り直しは、設定を ON にし直したとき)
            Self.logger.error("Zenzai のモデルを用意できませんでした: \(error, privacy: .public)")
            writeStatus(ZenzaiStatus(state: .failed, error: error, megabytes: isMissing && !mayDownload() ? megabytes : nil))
            // 自動で ON になった人が「取得する」を選んで失敗したときは、設定はそのまま (前の版のモデルか、OFF と同じ変換で続ける。また選べる)
            if mayDownload(), !turnOffSetting() { Self.logger.error("Zenzai の設定を OFF に戻せませんでした") }
        } else {
            isMissing = false
            previousWeightURL = nil
            isReady = true
            Self.logger.info("Zenzai のモデルの準備ができました")
            writeStatus(suspendedStatus ?? readyStatus)
            // 今のモデルが使えると分かってから、前の版のモデルを片付ける (裏のスレッド。消せなくても変換には関係しない)
            let retired = source.retired
            let directory = modelsDirectory
            let current = source.fileName
            if !retired.isEmpty {
                DispatchQueue.global(qos: .utility).async { [weak self] in
                    Self.removeRetired(retired, in: directory, keeping: current)
                    DispatchQueue.main.async { self?.onChange?() }
                }
            }
        }
        onChange?()
    }

    /// 前の版のモデルを消す。models フォルダーの直下にあり、通常のファイル (シンボリックリンクは追わない) で、
    /// サイズと SHA-256 が固定値とすべて合うものだけ。今のモデルと同じ名前は消さない。ほかのファイルには触らない。裏のスレッドから呼ぶ。
    /// retired の順に 1 つずつ処理する (並列にしない。自己テスト 8c2 が、最後の 1 つが消えた時点で前の判定が終わっていることを前提にしている)。
    static func removeRetired(_ retired: [Source.Retired], in directory: URL, keeping current: String) {
        let manager = FileManager.default
        for file in retired where file.fileName != current && !file.fileName.contains("/") {
            let url = directory.appendingPathComponent(file.fileName)
            // attributesOfItem は最後のシンボリックリンクを追わないので、リンクなら type が typeSymbolicLink になり、ここで外れる
            guard let attributes = try? manager.attributesOfItem(atPath: url.path),
                  attributes[.type] as? FileAttributeType == .typeRegular,
                  let size = (attributes[.size] as? NSNumber)?.int64Value, size == file.size,
                  Updater.sha256(of: url) == file.sha256 else { continue }
            do {
                try manager.removeItem(at: url)
                logger.info("前の版の Zenzai のモデルを消しました: \(file.fileName, privacy: .public)")
            } catch {
                logger.error("前の版の Zenzai のモデルを消せませんでした: \(file.fileName, privacy: .public)")
            }
        }
    }

    // ---- 止める・戻す ----

    /// 今は使わないことにする (設定は変えない)。メインスレッド。
    /// loadFailed (読み込めなかった) は、待っても直らないので IME を起動し直すまで戻さない。遅さで休んでいる間に分かったら、こちらに替える。
    /// 遅いとき (loadFailed でない) は、resumeAfter 秒たつと自動で戻す (nil なら自動では戻さない)。設定タブの文も分ける。
    func suspend(reason: String, loadFailed: Bool = false, resumeAfter: TimeInterval? = nil) {
        guard suspension == nil || (loadFailed && suspension == .slow) else { return }
        suspension = loadFailed ? .loadFailed : .slow
        resumeItem?.cancel()
        resumeItem = nil
        if !loadFailed, let resumeAfter {
            let item = DispatchWorkItem { [weak self] in self?.resumeFromSlow() }
            resumeItem = item
            DispatchQueue.main.asyncAfter(deadline: .now() + resumeAfter, execute: item)
        }
        Self.logger.error("Zenzai を止めます: \(reason, privacy: .public) (自動で戻すまで \(self.resumeItem == nil ? "なし" : "\(Int(resumeAfter ?? 0)) 秒", privacy: .public))")
        let status = ZenzaiStatus(state: loadFailed ? .loadFailed : .slow, error: reason)
        suspendedStatus = status
        writeStatus(status)
        onChange?()
    }

    /// 遅さで休んでいたのを戻す (時間がたったとき・入力メニューから)。読み込めなかったとき (loadFailed) は戻さない。戻したら true。メインスレッド。
    @discardableResult
    func resumeFromSlow() -> Bool {
        guard suspension == .slow else { return false }
        resumeItem?.cancel()
        resumeItem = nil
        suspension = nil
        suspendedStatus = nil
        Self.logger.info("休ませていた Zenzai を戻します")
        // 休んでいる間に設定が OFF になっていれば、表示は「OFF」のまま (次に ON にしたとき、poll が ready を書く)
        if currentState() == .slow { writeStatus(readyStatus) }
        onChange?()
        return true
    }

    // ---- 状態ファイル (zenzai.json) ----

    /// 使えるときの状態。確認中なら「速さを確認中」、前の版のモデルで動いているなら、取得できることも出す。
    private var readyStatus: ZenzaiStatus {
        isTrying ? ZenzaiStatus(state: .trial) : isMissing ? ZenzaiStatus(state: .previousModel, megabytes: megabytes) : ZenzaiStatus(state: .ready)
    }

    /// 使えるのに、表示が前の状態のまま残っている。
    private var needsReadyStatus: Bool {
        switch currentState() {
        case .off, .tooSlow: return true
        case .slow: return !isSuspended
        case .trial: return !isTrying
        default: return false
        }
    }

    /// 速さの確認の結果などを、設定タブに出す (ZenzaiSetup)。
    func showStatus(_ state: ZenzaiStatus.State) { writeStatus(ZenzaiStatus(state: state)) }

    /// 状態ファイルの今の state。書いたものを覚えていて、まだ書いていなければ、最初に 1 回だけファイルから読む (IME の前の起動が残したもの)。
    private func currentState() -> ZenzaiStatus.State? {
        if !knownStateLoaded {
            knownStateLoaded = true
            knownState = ZenzaiStatus.read(dataDirectory: dataDirectoryURL.path)?.state
        }
        return knownState
    }

    /// 設定が OFF のあいだの表示を「OFF」にする。状態ファイルがまだ無ければ作らない (使っていない人にファイルを増やさない)。
    /// 失敗 (failed) の記録は、設定を OFF に戻したこと自体が失敗の結果なので、理由を読めるよう、次に ON にするまで残す。
    /// 遅いので OFF にした (tooSlow) も、理由を読めるように残す。
    /// 「取得する」を出したままの失敗 (設定は ON のまま続けていたもの) は、本人が OFF にしたら片付ける。
    private func markOff() {
        guard let state = currentState(), state != .off, state != .failed || statusOffersFetch, state != .tooSlow else { return }
        writeStatus(ZenzaiStatus(state: .off))
    }

    /// 一時ファイルに書いてから置き換える (途中で止まっても元のファイルを壊さない)。フォルダーは 0700、ファイルは 0600。
    private func writeStatus(_ status: ZenzaiStatus) {
        guard let data = status.encoded() else { return }
        let manager = FileManager.default
        let directory = dataDirectoryURL
        do {
            try manager.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            let temp = directory.appendingPathComponent("zenzai.\(UUID().uuidString).tmp")
            guard manager.createFile(atPath: temp.path, contents: data, attributes: [.posixPermissions: 0o600]) else { return }
            if rename(temp.path, statusFile.path) != 0 { try? manager.removeItem(at: temp); return }
            knownState = status.state
            statusOffersFetch = status.offersFetch
            knownStateLoaded = true
            CompanionBridge.shared.emitZenzaiStatusChanged()
        } catch {
            Self.logger.error("Zenzai の状態を保存できませんでした")
        }
    }
}

/// モデルのダウンロード。サイズが固定した値を超えたら途中で中止する。転送先は source.allowedHost だけ (https のみ)。
/// 結果は completion に 1 回だけ (失敗の理由、成功は nil)。成功のとき、ファイルは destination にある (検査は呼んだ側)。
private final class ZenzaiDownloadDelegate: HostRestrictedDelegate, URLSessionDownloadDelegate {
    private let destination: URL
    private let limit: Int64
    private let source: ZenzaiModel.Source
    private let progress: (Int) -> Void
    private let completion: (String?) -> Void
    private let lock = NSLock()
    private var done = false

    init(destination: URL, limit: Int64, source: ZenzaiModel.Source, progress: @escaping (Int) -> Void, completion: @escaping (String?) -> Void) {
        self.destination = destination
        self.limit = limit
        self.source = source
        self.progress = progress
        self.completion = completion
        super.init(allowed: source.allowedHost)
    }

    private func complete(_ reason: String?) {
        lock.lock()
        let first = !done
        done = true
        lock.unlock()
        if first { completion(reason) }
    }

    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didWriteData bytesWritten: Int64,
                    totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64) {
        if totalBytesWritten > limit || totalBytesExpectedToWrite > limit {
            downloadTask.cancel()
            complete("ダウンロードのサイズが固定した値を超えたので中止しました。")
            return
        }
        progress(Int(min(100, totalBytesWritten * 100 / max(limit, 1))))
    }

    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo location: URL) {
        // file: は応答コードが無い (テスト用)。https は 200 だけ
        if let http = downloadTask.response as? HTTPURLResponse, http.statusCode != 200 {
            if rejectedRedirect {
                complete("ダウンロードの転送先が、許可したホスト (github.com と *.githubusercontent.com) ではなかったので中止しました (通信の失敗ではありません)。")
                return
            }
            complete("ダウンロードできませんでした (サーバーの応答: HTTP \(http.statusCode))。")
            return
        }
        // location はこの関数を出ると消えるので、ここで置き場所へ移す
        do {
            try FileManager.default.moveItem(at: location, to: destination)
            complete(nil)
        } catch {
            complete("ダウンロードしたファイルを保存できませんでした。")
        }
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        guard error != nil else { return }
        if rejectedRedirect {
            complete("ダウンロードの転送先が、許可したホスト (github.com と *.githubusercontent.com) ではなかったので中止しました (通信の失敗ではありません)。")
        } else {
            complete("ダウンロードできませんでした (ネットワークに接続できなかった可能性があります)。")
        }
    }
}
