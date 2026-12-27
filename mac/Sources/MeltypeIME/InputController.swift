// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Carbon.HIToolbox
import Cocoa
import InputMethodKit

/// 入力欄 (クライアント) ごとの IME。キーを本体 (libMeltypeNative.dylib) に渡し、
/// 返ってきた結果 (確定する文字・変換中の表示・候補) を入力欄に反映する。
/// Info.plist の InputMethodServerControllerClass に書いた名前で、Input Method Kit が作る。
@objc(MeltypeInputController)
final class MeltypeInputController: IMKInputController {
    private var session: UnsafeMutableRawPointer?
    private var candidateList: [String] = []
    /// 格子 (5 列) を出す自前のパネル。設定「Tab で候補を格子状に広げる」で格子を出すまで作らない (既定 OFF では作らない)。
    private var gridPanel: GridCandidatePanel?
    /// 格子を出したときの場所 (要件 131)。IMK の候補バーは隠すので、2 回目以降は測り直さずこの場所に置き直す。
    private var gridPlacement: GridPlacement?
    private var hasMarkedText = false
    /// 直前に本体から受け取った表示。候補ウィンドウのクリックが変換の候補か予測かを見分けるのに使う。
    private var lastView: CompositionView?
    /// 登録ダイアログを開いている間 true (Ctrl+Shift+A・メニューの二重起動を防ぐ)。
    private var isRegisteringWord = false
    /// 直前に確定した 1 文の揮発メモリ (最大 200 文字。秘匿入力・フォーカス喪失・クリックで即消去。保存・自動送信しない。利用者の明示要求時のみ使う)。
    private var lastCommittedSentence = ""

    private static let japaneseModeID = InputSourceRegistration.modeID
    private static let romanModeID = InputSourceRegistration.romanModeID

    /// 入力メニューで今選ばれているモードの ID。IMKTextInput に「今のモードを読む」API が無いので、setValue で受け取って覚える。
    private var currentMode: String?

    /// 再変換する選択の長さの上限 (Core の MeltypeSession.MaxReconvertLength と同じ値)。
    private static let maxReconvertLength = 200

    /// ユーザー辞書に登録する読み・語の長さの上限 (Core の UserDictionary.MaxLength と同じ値)。
    private static let maxWordLength = 100

    /// 今のアプリの種類 (activateServer で bundle ID から決める)。コードエディタ用の入力モードの記憶・無効アプリの判定に使う。
    private var appKind: AppKind = .general

    /// 今のアプリの bundle ID (activateServer で決める)。
    private var bundleID: String?

    /// コード系アプリで利用者が最後に選んだモードのモード ID (bundle ID ごと)。IME のプロセスが動いている間だけ覚える (保存しない)。
    /// 入力欄ごとのコントローラーをまたぐので static。覚えるのは利用者の操作 (英数/かなキー・入力メニュー・Caps Lock) だけ。
    private static var rememberedModes: [String: String] = [:]

    /// この入力欄に来てから (activateServer のあと)、利用者がキーを打ったか。setValue が利用者の操作か、システムの合わせ直しかを見分けるのに使う (査読 R51-M1)。
    private var userActedSinceActivation = false

    /// 利用者がモードを選んだとき、コード系アプリならそのアプリの分として覚える。日本語・英数の 2 つのモード ID だけ (R51-R3)。
    private func rememberMode(_ mode: String) {
        guard appKind == .code, let bundleID, mode == Self.romanModeID || mode == Self.japaneseModeID else { return }
        Self.rememberedModes[bundleID] = mode
    }

    override init!(server: IMKServer!, delegate: Any!, client inputClient: Any!) {
        super.init(server: server, delegate: delegate, client: inputClient)
        session = NativeCore.shared.createSession()
    }

    deinit {
        SuggestionPanel.shared.hide(ifOwner: ObjectIdentifier(self))
        NativeCore.shared.destroySession(session)
    }

    // ---- 原因調査用のトレース ----
    // `defaults write io.github.yksr-melt.inputmethod.Meltype MeltypeTraceIMK -bool true` で ON (起動時に 1 回読む)。出力は Application Support/Meltype/imk-trace.log。OFF のときは何も出さず、
    // 範囲の読み取り (selectedRange / markedRange) も呼ばない (呼び出し自体がアプリの状態を変える疑いがあるため)。

    private static let trace: Bool = {
        let on = UserDefaults.standard.bool(forKey: "MeltypeTraceIMK")
        if on {
            let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "?"
            appendTrace("trace start \(version) \(Bundle.main.bundleIdentifier ?? "?")")
        }
        return on
    }()

    private static func trace(_ message: @autoclosure () -> String) {
        // パスワード欄など秘匿入力の間は書かない (確定した文字・前後の文字がそのまま残るため。どの経路から呼ばれても効くよう、ここで止める)
        guard trace, !IsSecureEventInputEnabled() else { return }
        appendTrace(message())
    }

    /// ~/Library/Application Support/Meltype/imk-trace.log に 1 行追記する (毎回開いて閉じる。診断用なので簡単な実装)。
    private static func appendTrace(_ message: String) {
        let formatter = DateFormatter()
        formatter.dateFormat = "HH:mm:ss.SSS"
        let line = "\(formatter.string(from: Date())) \(message)\n"
        guard let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first else { return }
        let directory = base.appendingPathComponent("Meltype")
        let file = directory.appendingPathComponent("imk-trace.log")
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        guard let data = line.data(using: .utf8) else { return }
        // 大きくなりすぎないよう、5MB を超えたら .old に回す (Core のログ meltype.log と同じ)
        if let size = (try? FileManager.default.attributesOfItem(atPath: file.path))?[.size] as? NSNumber, size.int64Value > 5 * 1024 * 1024 {
            let old = directory.appendingPathComponent("imk-trace.log.old")
            try? FileManager.default.removeItem(at: old)
            try? FileManager.default.moveItem(at: file, to: old)
        }
        // 打った文字が残るので、自分だけが読める権限 (0600) にする (既存のファイルにも付ける)。
        if !FileManager.default.fileExists(atPath: file.path) {
            FileManager.default.createFile(atPath: file.path, contents: nil, attributes: [.posixPermissions: 0o600])
        } else {
            try? FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: file.path)
        }
        if let handle = try? FileHandle(forWritingTo: file) {
            defer { try? handle.close() }
            _ = try? handle.seekToEnd()
            try? handle.write(contentsOf: data)
        } else {
            try? data.write(to: file)
        }
    }

    /// 40 文字で切り、改行は見える形にする。
    private static func cut(_ text: String?) -> String {
        guard let text else { return "nil" }
        let escaped = text.replacingOccurrences(of: "\n", with: "\\n").replacingOccurrences(of: "\u{00A0}", with: "\\u00A0")
        return "\"" + String(escaped.prefix(40)) + (escaped.count > 40 ? "…" : "") + "\""
    }

    /// トレース用: 今の選択範囲と変換中の範囲 (trace が ON のときだけ呼ばれる)。
    private static func ranges(_ client: IMKTextInput) -> String {
        "selected=\(NSStringFromRange(client.selectedRange())) marked=\(NSStringFromRange(client.markedRange()))"
    }

    override func recognizedEvents(_ sender: Any!) -> Int {
        // マウスの押下も受ける: キャレットが動いたことを本体に伝え、直前の語を確定し直さないようにする (下の handle)。
        // IMK が実際にマウスのイベントを渡すかはアプリ次第 (未検証)。
        Int((NSEvent.EventTypeMask.keyDown.union(.leftMouseDown).union(.rightMouseDown).union(.otherMouseDown)).rawValue)
    }

    /// 辞書の管理画面のバンドル ID (Resources/Dictionary/Info.plist)。Tab の扱いを変えるのはこのアプリだけ。
    private static let dictionaryAppBundleID = "io.github.yksr-melt.Meltype.Dictionary"

    override func handle(_ event: NSEvent!, client sender: Any!) -> Bool {
        guard let event else { return false }
        // クリックでキャレットが別の場所へ移ったかもしれない。確定し直しの記録を捨てるだけ (変換中の文字の確定・取消はしない)。
        if event.type == .leftMouseDown || event.type == .rightMouseDown || event.type == .otherMouseDown {
            Self.trace("マウス押下: forgetLastCommit を呼ぶ type=\(event.type.rawValue)")
            lastCommittedSentence = ""
            NativeCore.shared.forgetLastCommit(session)
            return false
        }
        guard event.type == .keyDown, let client = sender as? IMKTextInput else { return false }

        // パスワード欄など、macOS が「秘匿入力」にしているとき (IsSecureEventInputEnabled) は、キーを一切扱わずアプリに素通しする。
        // 本体 (学習・提案・ログ) にも何も渡さず、周りの文字 (surroundingText) も読まない。未確定の文字が残っていれば先に確定する。
        // 注意: この判定はシステム全体の状態なので、ほかのアプリが秘匿入力を付けたままにしていると、そのあいだ Meltype はどこでも素通しになる。
        if IsSecureEventInputEnabled() {
            lastCommittedSentence = ""
            CompanionBridge.shared.emitSecureInput()
            if hasMarkedText { apply(NativeCore.shared.commit(session), to: client) }
            return false
        }

        // アプリ別設定で OFF・ゲームのアプリ (setApp の戻り値 .disabled) は、英数/かなキーも含めて全てアプリに素通しする。
        if appKind == .disabled { return false }

        // ペースト衝突ガード中は直前確定記録を捨てて誤学習・誤修正を防ぐ
        if CompanionBridge.shared.isPasteSuppressed {
            NativeCore.shared.forgetLastCommit(session)
        }

        // ここまで来たキーは利用者の操作 (秘匿入力・アプリ別 OFF は除く)。このあとの setValue でのモード変更を、利用者の選択として覚えてよい。
        userActedSinceActivation = true

        // トレースは、秘匿入力・アプリ別 OFF のときは記録しない (ここより後)。
        Self.trace("handle keyCode=\(event.keyCode) flags=\(event.modifierFlags.rawValue) hasMarkedText=\(hasMarkedText) \(Self.ranges(client)) bundle=\(client.bundleIdentifier() ?? "nil")")

        // JIS キーボードの「英数」「かな」キー: 英数 (直接入力) ⇔ 日本語。
        switch Int(event.keyCode) {
        case kVK_JIS_Eisu:
            apply(NativeCore.shared.commit(session), to: client)
            NativeCore.shared.setDirect(session, true)
            // 入力メニューの表示を追従させる。selectInputMode のあとに setValue が呼ばれるかは未確認なので、setDirect も呼んだままにする
            client.selectMode(Self.romanModeID)
            currentMode = Self.romanModeID
            rememberMode(Self.romanModeID)
            notifyCompanionMode()
            return true
        case kVK_JIS_Kana:
            NativeCore.shared.setDirect(session, false)
            client.selectMode(Self.japaneseModeID)
            currentMode = Self.japaneseModeID
            rememberMode(Self.japaneseModeID)
            notifyCompanionMode()
            return true
        default:
            break
        }

        // 設定が「かな入力 (JIS)」で、物理キーボードが JIS のときだけ、かなのキーを物理キーで本体に渡す (ローマ字入力・US 配列では今までどおり)。
        // 設定の確認は軽いので先に見て、OFF のとき (ふつう) は配列を調べない。
        let kana = NativeCore.shared.kanaInput && KeyMapping.isJISKeyboard
        guard let vk = KeyMapping.virtualKey(for: event, kana: kana) else { return false }
        let utf16 = Array((event.characters ?? "").utf16)
        // 矢印・Home などの機能キーの characters は Unicode 私用領域の文字 (U+F700〜U+F8FF。右矢印は U+F703) なので、文字としては渡さない。
        // 渡すと英数字だけの変換ボックス (「2」など) で矢印がその文字を変換ボックスに足し、Google ドキュメントが変換中の範囲を広げて後ろの文字を消す。
        let character: Int32 = utf16.count == 1 && !(0xF700...0xF8FF).contains(utf16[0]) ? Int32(utf16[0]) : 0
        let modifiers = KeyMapping.modifierBits(event.modifierFlags)

        // 辞書の管理画面 (Meltype 辞書) の登録シートでは、入力中の Tab は「次の欄へ」の意味なので、未確定の文字をそのまま確定してからアプリに渡す
        // (ふつうのアプリでは Tab は予測候補・格子に使うので変えない)。
        if Int(event.keyCode) == kVK_Tab, hasMarkedText, modifiers & ~1 == 0, client.bundleIdentifier() == Self.dictionaryAppBundleID {
            apply(NativeCore.shared.commit(session), to: client)
            return false
        }

        // クイック語句登録 (要件 067): 変換ボックスが出ている間の Ctrl+Shift+A で、打っていた読みを引き継いだ登録ダイアログを開く。
        // 変換ボックスが無いときは触らない (アプリに渡す)。押しっぱなしの繰り返しは飲み込む (Ctrl+A がアプリに届いて確定されるのを防ぐ)。
        if QuickAddWord.isTrigger(keyCode: Int(event.keyCode), flags: event.modifierFlags, hasMarkedText: hasMarkedText) {
            if !event.isARepeat, !isRegisteringWord {
                let initialReading = QuickAddWord.defaultReading(viewReading: lastView?.reading, viewText: lastView?.text ?? "", converting: lastView?.converting ?? false, estimate: { reading(of: $0) })
                let initialWord = QuickAddWord.defaultWord(viewText: lastView?.text ?? "", maxLength: Self.maxWordLength)
                // ダイアログが前に出ると、ホストが入力メソッドを非アクティブにして deactivateServer → commitComposition が走り、
                // 変換ボックスの文字がアプリにそのまま入ってしまう (実機で確かめた)。先に変換ボックスを取り消してから開く (読みは控えてある)。
                discardComposition(client)
                registerWord(defaultWord: initialWord, defaultReading: initialReading)
            }
            return true
        }

        // 確定済みの文字列を選択して Shift + Space: 読みに戻して再変換する (選択範囲を変換中の文字に置き換える)。読みに戻せなければ通常の処理へ。
        // 選択が長いとき (段落など) は読みに戻せないので、中身を読まずに通常の処理へ (本体の MaxReconvertLength と同じ 200 文字)。
        if Int(event.keyCode) == kVK_Space, modifiers == 1, !hasMarkedText {
            let selection = client.selectedRange()
            if selection.location != NSNotFound, selection.length > 0, selection.length <= Self.maxReconvertLength,
               let selected = client.attributedSubstring(from: selection)?.string,
               // 読めた長さが選択の長さと違うホスト (一部しか返さない) では、読んでいない後ろの文字まで置き換えてしまうので、何もしない
               (selected as NSString).length == selection.length {
                if let result = NativeCore.shared.reconvert(session, text: selected), result.consumed {
                    apply(result, to: client, replacing: selection)
                    return true
                }
                // 選んだ文字を読み直せなかった (英文など)。Shift+Space をそのままアプリへ渡すと、アプリは選択を空白で置き換えて選んだ文字が消えるので、
                // キーを飲み込んで何もしない (査読 R21 で NSTextView に直接送って確認)。
                Self.trace("再変換できない選択: Shift+Space を飲み込む (選択の長さ \(selection.length))")
                return true
            }
        }

        // 変換中の Delete (fn+delete) は、選んでいる文節の学習を忘れる (要件 031)。押しっぱなしの自動繰り返し (isARepeat) では忘れない:
        // 1 回目で候補を引き直したあと、繰り返しで次々に忘れて、意図しない語まで学習から消えるのを避ける。繰り返しは飲み込んで何もしない。
        // 変換中でなければ (1 回目が変換中の Delete でなかった・確定して Delete をアプリに渡したあと) 今までどおり通す。修飾キー (Shift・Control・Option・Command) つきは対象外 (Shift+Delete は Core が忘れずに確定して通し、Control・Option・Command つきは Core の手前の修飾キーの処理で確定して通る。どちらも飲み込まない)。
        // 損: 押しっぱなしで続けて忘れることはできない (1 語ずつ押し直す)。
        if event.isARepeat, Int(event.keyCode) == kVK_ForwardDelete, modifiers == 0, lastView?.converting == true {
            Self.trace("変換中の Delete の自動繰り返し: 飲み込む")
            return true
        }

        let (before, after) = hasMarkedText ? (nil, nil) : surroundingText(of: client)
        Self.trace("surroundingText before=\(Self.cut(before)) after=\(Self.cut(after))")
        guard let result = NativeCore.shared.handleKey(session, vk: vk, character: character, modifiers: modifiers, before: before, after: after) else {
            Self.trace("handleKey の結果なし")
            // 本体が結果を返せなかった (FFI の層で例外など) ときも、前の未確定の表示を残さない。キーはアプリに渡す。
            hideComposition(client: client)
            return false
        }
        Self.trace("handleKey consumed=\(result.consumed) commits=\(result.commits.map { "(del=\($0.deleteBefore) orig=\(Self.cut($0.original)) text=\(Self.cut($0.text)))" }.joined()) view=\(result.view.map { "text=\(Self.cut($0.text)) converting=\($0.converting) clauses=\($0.clauses.map { Self.cut($0) }) selectedClause=\($0.selectedClause) selectedPrediction=\($0.selectedPrediction) predictions=\($0.predictions.map { Self.cut($0) }) grid=\($0.grid == true)" } ?? "nil")")
        // 確定後の F10 / F6 の書き換えを飛ばして取り消したときは、キーを飲み込まずアプリに渡す
        let cancelledToggle = apply(result, to: client)
        return result.consumed && !cancelledToggle
    }

    /// フォーカスが外れた・クリックで別の場所に移ったときなど。未確定の内容をそのまま確定する。
    override func commitComposition(_ sender: Any!) {
        guard let client = (sender as? IMKTextInput) ?? (self.client() as? IMKTextInput) else { return }
        Self.trace("commitComposition が呼ばれた hasMarkedText=\(hasMarkedText) \(Self.ranges(client))")
        apply(NativeCore.shared.commit(session), to: client)
        // 確定する内容が無くても (変換ボックスが無くても) 組版の状態は終えておく。冪等。
        MeltypeConverter.shared.endComposition()
    }

    /// 入力メニューや Caps Lock でモードが切り替わったとき。英数なら直接入力、Meltype なら自動判定に合わせる。
    override func setValue(_ value: Any!, forTag tag: Int, client sender: Any!) {
        if tag == kTextServiceInputModePropertyTag, let rawMode = value as? String {
            // 入力メニューから英数を選ぶと、辞書のキー (com.apple.inputmethod.Roman) が来うる。ID にそろえてから比べる (fork issue #22)。
            let mode = InputSourceRegistration.canonicalModeID(rawMode)
            let changed = mode != currentMode
            Self.trace("setValue mode=\(mode) changed=\(changed) acted=\(userActedSinceActivation) bundle=\(bundleID ?? "nil")")
            applyMode(mode, client: (sender as? IMKTextInput) ?? (self.client() as? IMKTextInput))
            // 覚えるのは、この入力欄でキーを打ったあとに、モードが実際に変わったときだけ。入力欄・アプリの切り替えでシステムが呼ぶ setValue
            // (今のモードの合わせ直し) を、利用者の選択として覚えない (R51-M1)。損: 入力欄に来てすぐ、何も打たずに入力メニューで選んだときは覚えない。
            if userActedSinceActivation && changed { rememberMode(mode) }
        }
        super.setValue(value, forTag: tag, client: sender)
    }

    /// モード ID に合わせて直接入力かどうかを切り替える。英数へ切り替えるときは、未確定の文字を先に確定する。
    private func applyMode(_ mode: String, client: IMKTextInput?) {
        let direct = mode == Self.romanModeID
        guard direct || mode == Self.japaneseModeID else { return }
        currentMode = mode
        if direct, let client {
            apply(NativeCore.shared.commit(session), to: client)
        }
        NativeCore.shared.setDirect(session, direct)
        notifyCompanionMode()
    }

    /// 入力欄にフォーカスが来たとき。入力メニューで選ばれているモードに本体の状態を合わせる (別の入力欄で切り替えたあとなど)。
    override func activateServer(_ sender: Any!) {
        let mode = currentMode ?? currentInputSourceID()
        if let mode { applyMode(mode, client: nil) }
        // アプリ別設定を当てる。「コード」のアプリは英数から始まるので、入力メニューのモードに合わせたあとで呼ぶ。
        bundleID = (sender as? IMKTextInput)?.bundleIdentifier()
        appKind = NativeCore.shared.setApp(session, bundleIdentifier: bundleID)
        userActedSinceActivation = false
        lastCommittedSentence = ""
        CompanionBridge.shared.activeController = self
        // コード系アプリで前に利用者が選んだモードがあれば、英数から始める既定より優先する。
        // アプリ別 OFF・ゲーム (.disabled) はここに来ない。秘匿入力 (パスワード欄) はここに来うるが、handle の先頭で全キー素通しになる (R51-R1)。
        // 注意: ターミナルのパスワード入力 (sudo など) は、ターミナルが秘匿入力にしない限りふつうの入力。覚えた日本語のまま打つことがある (KNOWN_LIMITS)。
        if appKind == .code, let bundleID, let mode = Self.rememberedModes[bundleID] {
            applyMode(mode, client: nil)
            (sender as? IMKTextInput)?.selectMode(mode)
        } else if appKind == .code {
            // 覚えた記録の無いコード系アプリは、本体 (setApp) が英数にしている。currentMode もそれに合わせ、入力メニューで「Meltype」を
            // 選び直したとき (表示は Meltype・動きは英数の状態) に、モードが変わったとして覚えられるようにする (R53 推奨 1)。selectMode は呼ばない。
            currentMode = Self.romanModeID
        }
        Self.trace("activateServer bundle=\(bundleID ?? "nil") kind=\(appKind) mode=\(currentMode ?? "nil")")
        CompanionBridge.shared.emitSession(active: true, bundleID: bundleID, appKind: appKind)
        notifyCompanionMode(force: true)
        super.activateServer(sender)
    }

    /// 今選ばれている入力ソースの ID。取れなければ nil。
    private func currentInputSourceID() -> String? {
        guard let source = TISCopyCurrentKeyboardInputSource()?.takeRetainedValue(),
              let pointer = TISGetInputSourceProperty(source, kTISPropertyInputSourceID) else { return nil }
        return Unmanaged<CFString>.fromOpaque(pointer).takeUnretainedValue() as String
    }

    override func deactivateServer(_ sender: Any!) {
        // 入力欄を離れたら、利用者の操作の印も戻す。戻ってきたとき activateServer より前に来る setValue (システムの合わせ直し) を、
        // 前の入力欄で打ったキーのせいで利用者の選択と取り違えないため (R53 必須 1)。
        userActedSinceActivation = false
        lastCommittedSentence = ""
        // 候補の意味の待ちと出した意味も捨てる。commit が表示を返さない・client が取れないときは hideComposition を通らないため (R61 任意 1)。
        meaningKey = nil
        Self.trace("deactivateServer bundle=\(bundleID ?? "nil")")
        commitComposition(sender)
        hideCandidateWindows()
        SuggestionHint.misspelling.hide()
        AnnotationPanel.shared.hide()
        CompanionBridge.shared.emitHintClear()
        CompanionBridge.shared.emitSession(active: false, bundleID: bundleID, appKind: appKind)
        if CompanionBridge.shared.activeController === self {
            CompanionBridge.shared.activeController = nil
        }
        super.deactivateServer(sender)
    }

    // ---- 変換の候補の一覧 ----

    override func candidates(_ sender: Any!) -> [Any]! {
        candidateList
    }

    /// 候補ウィンドウを隠す (IMK の 1 行バーと、自前の格子のパネル)。
    /// 格子を出し直すときだけ includingGrid = false にして、自前のパネルはそのまま使い回す (点滅させない)。
    private func hideCandidateWindows(includingGrid: Bool = true) {
        candidatesWindow?.hide()
        if includingGrid {
            gridPanel?.hide()
            gridPlacement = nil
        }
    }

    /// 今 可視な候補ウィンドウ (IMK の 1 行バー)。見つからなければ nil。
    /// 候補の意味を出すタイマーは、このウィンドウが可視のあいだだけ出す (切り替えで隠れたら出さない)。
    /// 格子は自前のパネルで出していて、そのあいだ IMK のバーは隠している。意味のパネルは候補バーの
    /// 横に置くので、格子のあいだは意味を出さない (visible が nil になり、タイマーが止まる)。
    private func visibleCandidatesWindow() -> IMKCandidates? {
        if let column = candidatesWindow, column.isVisible() { return column }
        return nil
    }

    /// updateCandidates で候補ウィンドウの選択を合わせている間か (そのときの候補ウィンドウからの通知は無視する)。
    private var isSelectingProgrammatically = false

    /// 候補ウィンドウで今選ばれている (青いバーの) 候補の位置。
    private var shownIndex = 0

    /// 縦の候補一覧で、いま 1 行目に見えている候補の位置 (CandidateListTop で数える)。数字キーを画面の番号どおりに選ぶため、
    /// 変わるたびに本体へ知らせる (要件 119)。格子・予測候補では使わない。
    private var listTop = 0

    /// 見えている 1 行目を、選択の位置から数え直して本体へ知らせる。
    private func syncListTop() {
        listTop = CandidateListTop.after(top: listTop, selected: shownIndex)
        NativeCore.shared.setCandidateListTop(session, listTop)
    }

    override func candidateSelected(_ candidateString: NSAttributedString!) {
        guard !isSelectingProgrammatically,
              let client = self.client() as? IMKTextInput,
              let string = candidateString?.string,
              let index = candidateList.firstIndex(of: string) else { return }
        // マウスで選んだときは、青いバーはもうその候補にある
        shownIndex = index
        // 変換中でなければ予測候補のクリック
        if lastView?.converting == false {
            apply(NativeCore.shared.selectPrediction(session, index: index), to: client)
        } else {
            apply(NativeCore.shared.selectCandidate(session, index: index), to: client)
        }
    }

    /// 候補ウィンドウの中で選択が動いた (クリックなど)。青いバーの位置を覚え、Core の選択と食い違ったら意味を止める。
    override func candidateSelectionChanged(_ candidateString: NSAttributedString!) {
        guard !isSelectingProgrammatically,
              let string = candidateString?.string,
              let index = candidateList.firstIndex(of: string) else { return }
        shownIndex = index
        // クリックで見えている行を選んでも一覧はずれない (数え直しても変わらない)。変換中の一覧のときだけ知らせる
        if lastView?.converting == true, lastView?.grid != true { syncListTop() }
        Self.trace("candidateSelectionChanged: index=\(index) core=\(lastView?.selectedIndex.description ?? "nil")")
        // 利用者が選択を動かして Core の選択と食い違ったら、出している意味・待っているタイマー・辞書の completion を止める。
        // 同じなら何もしない (プログラムで動かした通知が遅れて届いても、正しいタイマーを消さない)。
        if index != lastView?.selectedIndex { meaningKey = nil }
    }

    // ---- メニュー (メニューバーの入力メニュー) ----

    override func menu() -> NSMenu! {
        let menu = NSMenu()
        // メニューを開いたとき、前の確認から 24 時間たっていれば裏で確認する (OFF のときは何もしない。メニューは待たせない)
        UpdateManager.shared.checkIfDue()
        // 新しい版が見つかっていれば先頭に出す (選ぶと確認のダイアログ。自動では入れない)
        if let offer = UpdateManager.shared.offer {
            menu.addItem(withTitle: "新しい版があります (v\(offer.version))…", action: #selector(startUpdate(_:)), keyEquivalent: "")
            menu.addItem(.separator())
        }
        // 何度も選び直した語の登録提案。入力メニューはクリックすると必ず閉じるため、連続で処理できるフローティングパネルを開く。
        let suggestions = NativeCore.shared.suggestions(session)
        if !suggestions.isEmpty {
            menu.addItem(withTitle: "辞書の登録提案を確認…", action: #selector(openSuggestionPanel(_:)), keyEquivalent: "")
            menu.addItem(.separator())
        }
        // 設定 (変換後も続けて入力・Shift+Enter など)・専門用語集の分野の ON/OFF・データフォルダは「設定・辞書」の画面にまとめた (メニューの項目を減らす)。
        // 画面は別のアプリ「Meltype 辞書」で開く。ユーザー辞書・専門用語集の一覧・登録・編集・削除もそこで行う
        menu.addItem(withTitle: "設定・辞書…", action: #selector(openDictionaryManager(_:)), keyEquivalent: "")
        menu.addItem(withTitle: "選択中の文字をユーザー辞書に登録…", action: #selector(registerWord(_:)), keyEquivalent: "")
        menu.addItem(withTitle: "辞書の登録提案の履歴を消去", action: #selector(clearSuggestions(_:)), keyEquivalent: "")
        menu.addItem(withTitle: "学習データをすべて消去…", action: #selector(clearLearningData(_:)), keyEquivalent: "")
        let updateToggle = menu.addItem(withTitle: "更新を確認する", action: #selector(toggleUpdateCheck(_:)), keyEquivalent: "")
        updateToggle.state = UpdateManager.shared.isEnabled ? .on : .off
        menu.addItem(withTitle: "今すぐ更新を確認する", action: #selector(checkUpdateNow(_:)), keyEquivalent: "")
        menu.addItem(withTitle: "不具合の報告・提案…", action: #selector(openReport(_:)), keyEquivalent: "")
        return menu
    }

    /// 「設定・辞書…」: 辞書の管理画面 (別のふつうのアプリ) を開いて前に出す。変更は画面がすぐ保存し、この IME はファイルの版を見て読み直す。
    @objc private func openDictionaryManager(_ sender: Any?) {
        DictionaryApp.open { error in
            guard let error else { return }
            let failure = NSAlert()
            failure.messageText = "辞書の管理画面を開けませんでした"
            failure.informativeText = error
            NSApp.activate(ignoringOtherApps: true)
            failure.runModal()
        }
    }

    @objc private func startUpdate(_ sender: Any?) {
        UpdateManager.shared.promptUpdate()
    }

    /// 「更新を確認する」の ON/OFF。OFF のあいだは、手動の「今すぐ更新を確認する」以外では一切通信しない。
    @objc private func toggleUpdateCheck(_ sender: Any?) {
        UpdateManager.shared.setEnabled(!UpdateManager.shared.isEnabled)
    }

    @objc private func checkUpdateNow(_ sender: Any?) {
        UpdateManager.shared.checkNow()
    }

    private func currentSuggestionItems() -> [SuggestionItem] {
        NativeCore.shared.suggestions(session).map { SuggestionItem(reading: $0.reading, word: $0.word) }
    }

    @objc private func openSuggestionPanel(_ sender: Any?) {
        let items = currentSuggestionItems()
        guard !items.isEmpty else { return }
        SuggestionPanel.shared.show(
            items: items,
            at: NSEvent.mouseLocation,
            owner: ObjectIdentifier(self),
            onAccept: { [weak self] item in
                guard let self else { return (nil, []) }
                let error = NativeCore.shared.acceptSuggestion(self.session, reading: item.reading, word: item.word)
                return (error, self.currentSuggestionItems())
            },
            onReject: { [weak self] item in
                guard let self else { return [] }
                NativeCore.shared.rejectSuggestion(self.session, reading: item.reading, word: item.word)
                return self.currentSuggestionItems()
            }
        )
    }

    @objc private func clearSuggestions(_ sender: Any?) {
        SuggestionPanel.shared.hide()
        NativeCore.shared.clearSuggestions(session)
    }

    /// 学習データをすべて消す (確認あり)。ユーザー辞書と設定は消さない。
    @objc private func clearLearningData(_ sender: Any?) {
        SuggestionPanel.shared.hide()
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "学習データをすべて消去しますか？"
        alert.informativeText = "変換の学習・辞書の登録提案の履歴・英語/日本語の学習・英訳の学習・azooKey の学習を消します。ログ (meltype.log・crash.log・原因調査用の imk-trace.log。回転して残った .old も) と、学習データの退避コピー (読めない・大きすぎるために残した .broken・.oversize) も消します。\n\n壊れている・読めないために Meltype が上書きを避けているファイルがあれば、それも中身ごと消します。中身を取り出したいときは、キャンセルして、先にデータフォルダー (~/Library/Application Support/Meltype) のコピーを取ってください (Finder の「移動」→「フォルダへ移動…」にこの場所を貼り付けると開けます)。\n\n元に戻せません。不具合を報告する予定があれば、先にデータフォルダーの meltype.log を保存してください。ユーザー辞書と設定は消えません。"
        // 取り消せない操作なので、Return で押される先頭のボタンはキャンセルにする。
        alert.addButton(withTitle: "キャンセル")
        alert.addButton(withTitle: "消去")
        // IME は背面のアプリなので、ダイアログを前に出す。
        NSApp.activate(ignoringOtherApps: true)
        guard alert.runModal() == .alertSecondButtonReturn else { return }
        let coreCleared = NativeCore.shared.clearLearning()
        MeltypeConverter.shared.resetLearning()
        let done = NSAlert()
        if NativeCore.shared.isCompatible {
            done.messageText = coreCleared ? "学習データを消去しました" : "消去できなかったものがあります"
            done.informativeText = coreCleared ? "ユーザー辞書と設定はそのままです。" : "Meltype のデータフォルダーの meltype.log (設定でログを ON にしたとき) を確認してください。"
        } else {
            // 本体 (libMeltypeNative.dylib) の版が合わず読み込んでいないので、本体側の学習データには触れていない。
            done.messageText = "azooKey の学習だけを消去しました"
            done.informativeText = "Meltype 本体の版が合わないため、変換・提案などの学習データは消せていません。Meltype を入れ直してから、もう一度実行してください。"
        }
        done.runModal()
    }

    /// 選択中の文字を語にして、読みを聞いてユーザー辞書に登録する。選択が無ければ語も空欄で開く。
    @objc private func registerWord(_ sender: Any?) {
        registerWord(defaultWord: nil, defaultReading: "")
    }

    /// 変換ボックスを、確定せずに取り消す (Esc を本体に渡して反映する。Esc は固定した文節を戻す・1 段戻る場合があるので、消えるまで最大 10 回送る。それでも消えなければダイアログは開くが、ホストによっては文字がアプリに入る)。
    private func discardComposition(_ client: IMKTextInput) {
        for _ in 0..<10 where hasMarkedText {
            guard let result = NativeCore.shared.handleKey(session, vk: 0x1B, character: 0x1B, modifiers: 0, before: nil, after: nil) else { break }
            apply(result, to: client)
        }
    }

    /// 登録ダイアログの本体。`defaultWord` が nil (入力メニュー) のときは選択中の文字を語の既定値にする。
    /// 値があれば (クイック語句登録) 選択は読まず、その値を使う。`defaultReading` は読みの既定値。
    private func registerWord(defaultWord: String?, defaultReading: String) {
        guard !isRegisteringWord else { return }
        var selected = defaultWord ?? ""
        if defaultWord == nil, let client = client() {
            let range = client.selectedRange()
            if range.location != NSNotFound, range.length > 0 {
                // 長い選択は中身を読む前に断る (段落全体が語として登録されるのを防ぐ)。
                if range.length > Self.maxWordLength {
                    showSelectionError("選択している文字が長すぎます (\(Self.maxWordLength) 文字まで)。短く選び直してください。")
                    return
                }
                selected = (client.attributedSubstring(from: range)?.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                if selected.contains(where: { $0.isNewline }) {
                    showSelectionError("選択している文字に改行が含まれているので登録できません。1 行で選び直してください。")
                    return
                }
            }
        }
        // ローカル補助アプリが quickAdd 対応かつ応答可能ならネイティブ登録小窓へ委譲し、不在・タイムアウト時は従来の osascript ダイアログへ自動フォールバックする。
        CompanionBridge.shared.offerQuickAdd(word: selected, reading: defaultReading) { [weak self] in
            guard let self, !self.isRegisteringWord else { return }
            self.isRegisteringWord = true
            self.askText(prompt: "登録する単語を入力してください", defaultText: selected) { [weak self] word in
                guard let self, let word, !word.isEmpty else { self?.isRegisteringWord = false; return }
                self.askText(prompt: "「\(word)」の読み (ひらがな 1 文字以上) を入力してください", defaultText: defaultReading) { [weak self] reading in
                    guard let self else { return }
                    self.isRegisteringWord = false
                    guard let reading else { return }
                    // osascript のダイアログは、渡した文字の濁点を分けた形 (こ + U+3099) で返す (実機で確かめた)。登録の検証は合成した形だけを通すので、そろえてから登録する。
                    if let error = NativeCore.shared.addUserWord(self.session, reading: QuickAddWord.normalized(reading), word: QuickAddWord.normalized(word)) {
                        self.showSelectionError(error)
                    }
                }
            }
        }
    }

    /// osascript のダイアログで 1 行の文字を聞く。キャンセル・失敗のときは nil。メインスレッドを止めずに、メインスレッドで completion を呼ぶ。
    /// 文字は AppleScript のソースに埋め込まず引数 (argv) で渡すので、入力した文字が命令として解釈されることはない。
    private func askText(prompt: String, defaultText: String, completion: @escaping (String?) -> Void) {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        process.arguments = [
            "-e", "on run argv",
            "-e", "set answer to display dialog (item 1 of argv) default answer (item 2 of argv) with title \"Meltype: ユーザー辞書に登録\" buttons {\"キャンセル\", \"登録\"} default button \"登録\" cancel button \"キャンセル\"",
            "-e", "return text returned of answer",
            "-e", "end run",
            "--", prompt, defaultText,
        ]
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        process.terminationHandler = { finished in
            let data = pipe.fileHandleForReading.readDataToEndOfFile()
            let text = String(data: data, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines)
            DispatchQueue.main.async { completion(finished.terminationStatus == 0 ? text : nil) }
        }
        do {
            try process.run()
        } catch {
            NSLog("Meltype: osascript を起動できませんでした")
            completion(nil)
        }
    }

    private func showSelectionError(_ message: String) {
        let failure = NSAlert()
        failure.messageText = "登録できませんでした"
        failure.informativeText = message
        NSApp.activate(ignoringOtherApps: true)
        failure.runModal()
    }

    @objc private func openReport(_ sender: Any?) {
        guard let url = NativeCore.shared.reportUrl else { return }
        NSWorkspace.shared.open(url)
    }

    // ---- 結果を入力欄に反映する ----

    /// 入力欄の文字列と記録の比較。Chrome・Safari は行末の空白を U+00A0 で持つことがあるので、半角空白に揃える。読めなければ false。
    private static func sameText(_ actual: String?, _ expected: String) -> Bool {
        guard let actual else { return false }
        return actual.replacingOccurrences(of: "\u{00A0}", with: " ") == expected.replacingOccurrences(of: "\u{00A0}", with: " ")
    }

    /// replacing: 再変換のとき、置き換える選択範囲 (確定する文字があればそこに、無ければ変換中の文字の表示に使う)。
    /// 戻り値: 確定した直後の語を F10 / F6 で直した結果 (toggle) で、入力欄の書き換えを確かめられず飛ばして取り消したなら true (呼び出し元はキーを通す)。
    @discardableResult
    private func apply(_ result: SessionResult?, to client: IMKTextInput, replacing replacement: NSRange? = nil) -> Bool {
        guard let result else { return false }
        var pendingReplacement = replacement
        // トグル由来の書き換えを飛ばした (入力欄の中身を確かめられなかった)。変換ボックスを出すと「sushiすし」のように二重になるので、出さずに本体へ取消を伝える。
        var skippedToggle = false
        for edit in result.commits {
            var range = NSRange(location: NSNotFound, length: NSNotFound)
            let pendingReplacementWasNil = pendingReplacement == nil
            if let replacement = pendingReplacement {
                range = replacement
                pendingReplacement = nil
            } else if edit.deleteBefore > 0 {
                // 確定し直し: キャレット (変換中の文字があればその先頭) の前の文字を置き換える。
                let marked = client.markedRange()
                let caret = marked.location != NSNotFound && marked.length > 0 ? marked.location : client.selectedRange().location
                // キャレットが分からないまま入れると、消さずに足すので文字が重複する。この edit 全体を飛ばす。
                if caret == NSNotFound {
                    Self.trace("apply: 確定し直しを飛ばす (キャレット不明)")
                    NSLog("Meltype: 確定し直しを飛ばしました (キャレットが分からない。消す予定 %d 文字)", edit.deleteBefore)
                    if result.toggle == true { skippedToggle = true }
                    continue
                }
                let length = min(edit.deleteBefore, caret)
                range = NSRange(location: caret - length, length: length)
                // 消す前に中身を確かめる。Google ドキュメントなどは selectedRange が不正確で (例: 「v1.1.2】Mel」の
                // 「2】Mel」が変換中の 1 文字に置き換わった)、キャレットが別の場所のまま確定し直すと
                // 確定済みの文字を消してしまう。違っていたら edit 全体を飛ばす (確定済みの文字はそのまま残る)。
                if let original = edit.original, Self.sameText(client.attributedSubstring(from: range)?.string, original) == false {
                    Self.trace("apply: 確定し直しを飛ばす (中身が違う) actual=\(Self.cut(client.attributedSubstring(from: range)?.string)) range=\(NSStringFromRange(range))")
                    NSLog("Meltype: 確定し直しを飛ばしました (入力欄の中身が記録と違う・読めない。消す予定 %d 文字)", original.count)
                    if result.toggle == true { skippedToggle = true }
                    continue
                }
            }
            // 確定し直しで、変換中の文字が残ったまま置き換え範囲 (その前の確定済みの文字) を渡すと、ホスト (TextEdit・Hermes など) は
            // 範囲を無視して変換中の範囲だけを置き換えることがある。古い英語が消えずに日本語が足される (I love sushi すしがすき)。
            // Core は確定し直し (CorrectPreviousCommit) の edit (deleteBefore > 0) の直後に、変換中の文字を運ぶ edit (deleteBefore = 0) を続けて返す
            // (CorrectPreviousCommit は CommitText の中で、変換中の文字の確定より前に呼ばれる。英数状態の純粋な削除は別で、そのとき変換中の文字は無い)。なので、変換中の文字は
            // 先に取り除いておいても消えない。取り除くのは、入力欄の変換中の範囲が、自分が出した変換中の文字と同じと確かめられたときだけ
            // (範囲が不正確なホストで、後ろの確定済みの文字まで消さないため)。違えば従来どおり。
            if edit.deleteBefore > 0, pendingReplacementWasNil {
                let marked = client.markedRange()
                if marked.location != NSNotFound, marked.length > 0, let shown = lastView?.text,
                   Self.sameText(client.attributedSubstring(from: marked)?.string, shown) {
                    Self.trace("apply: 確定し直しの前に変換中の文字を取り除く marked=\(NSStringFromRange(marked))")
                    // insertText("") では変換中の文字が消えなかった (実機のトレース: 直後も marked が残り、置き換え範囲が無視された)。
                    // hideComposition と同じ setMarkedText("") で消す。
                    client.setMarkedText("", selectionRange: NSRange(location: 0, length: 0), replacementRange: NSRange(location: NSNotFound, length: NSNotFound))
                    Self.trace("apply: 変換中の文字を取り除いた後 \(Self.ranges(client))")
                } else if marked.location != NSNotFound, marked.length > 0 {
                    // 変換中の文字を取り除けないまま範囲つきで置き換えると、アプリは範囲を無視して変換中の範囲に入れ、元の文字が消えずに二重になる
                    // (実機: 「今日はsushi」の後ろの「です」の確定で、`sushi` の確定し直し `すし` が `sushi` の後ろに入り「今日はsushiすしです」)。なので、この確定を丸ごと飛ばす
                    // (消す・入れるの両方をしない。確定済みの文字は元のまま残る)。確定し直し (自動) は、これまでの飛ばす経路 (キャレット不明・中身が違う) と同じく Core には伝えない
                    // (Core の記録は _correctable を空にした直後で、ずれても次の確定し直しの対象にならない)。トグル由来なら取消へ。
                    // self-test が無いのは、`apply` の確認に IMKTextInput の偽物 (変換中の範囲・置き換え範囲を無視する本物のアプリの動き) が要るため。確かめるのは実機のトレース。
                    let actual = client.attributedSubstring(from: marked)?.string
                    Self.trace("apply: 確定し直しを飛ばす (変換中の文字を取り除けない) marked=\(NSStringFromRange(marked)) actual=\(Self.cut(actual)) expected=\(Self.cut(lastView?.text))")
                    NSLog("Meltype: 確定し直しを飛ばしました (変換中の文字を取り除けない。消す予定 %d 文字)", edit.deleteBefore)
                    if result.toggle == true { skippedToggle = true }
                    continue
                }
            }
            Self.trace("apply: insertText text=\(Self.cut(edit.text)) replacementRange=\(NSStringFromRange(range)) 直前 \(Self.ranges(client))")
            client.insertText(edit.text, replacementRange: range)
            Self.trace("apply: insertText 直後 \(Self.ranges(client))")
            // 確定済みの文字を「空の文字」で置き換える (純粋な削除) と、TextEdit は範囲を無視して何もしないことがある
            // (実機のトレース: 文書の先頭の `can ` を消す edit で、直後も selected={4, 0} のまま `can ` が残った)。
            // 置き換えたはずの範囲にまだ元の文字があれば、変換中の文字として空に置き換える形で消し直す。
            if edit.text.isEmpty, edit.deleteBefore > 0, range.location != NSNotFound, range.length > 0,
               let original = edit.original,
               Self.sameText(client.attributedSubstring(from: NSRange(location: range.location, length: range.length))?.string, original) {
                Self.trace("apply: 空の置き換えでは消えなかった。変換中の文字として消し直す range=\(NSStringFromRange(range))")
                client.setMarkedText("", selectionRange: NSRange(location: 0, length: 0), replacementRange: range)
                Self.trace("apply: 消し直した後 \(Self.ranges(client))")
            }
            if hasMarkedText { MeltypeConverter.shared.endComposition() }
            hasMarkedText = false
        }
        if skippedToggle {
            // 本体の変換ボックス・記録・学習を直前に戻す。変換ボックスは出さず、キーはアプリに通す (確かめられなければ何もしない)。
            Self.trace("apply: トグルの書き換えを飛ばしたので取り消す")
            NativeCore.shared.cancelToggle(session)
            hideComposition(client: client)
            return true
        }
        // 登録提案ができた直後の確定なら、1 行のヒントを出す (1 日 1 回まで。出すかどうかは本体が決める)。
        // 確定後の F10 で 1 回目の学習が効かなかったときの案内も、同じ場所に出る (本体が先に返す)。
        if !result.commits.isEmpty {
            let committedChars = result.commits.reduce(0) { $0 + $1.text.count }
            if !IsSecureEventInputEnabled() {
                updateRecentCommitted(edits: result.commits)
                CompanionBridge.shared.noteCommitted(charCount: committedChars)
                if let recommit = result.commits.first(where: { $0.deleteBefore > 0 && result.toggle != true }) {
                    CompanionBridge.shared.emitRecommit(fromLength: recommit.deleteBefore, toLength: recommit.text.count, bundleID: bundleID)
                }
                let suggestions = currentSuggestionItems()
                if !suggestions.isEmpty {
                    CompanionBridge.shared.emitSuggestionsIfChanged(suggestions)
                }
            }
            if let hint = NativeCore.shared.suggestionHint(session) {
                SuggestionHint.shared.show(hint, near: client)
            }
        }
        if let view = result.view {
            showComposition(view, client: client, replacing: pendingReplacement)
        } else {
            hideComposition(client: client)
            emitCompanionCaret(client: client, typing: !result.commits.isEmpty, composing: false, force: true)
        }
        return false
    }

    /// 変換中の文字を入力欄に下線付きで出す (変換中は文節ごと、選んでいる文節は太い下線)。
    private func showComposition(_ view: CompositionView, client: IMKTextInput, replacing replacement: NSRange? = nil) {
        let text = NSMutableAttributedString(string: view.text)
        let length = (view.text as NSString).length
        if !view.converting && !view.clauses.isEmpty {
            // 変換後も続けて入力: 選んだ変換結果 (細い下線) + 未変換の文節 (最後の 1 つ。かなの下線)
            var location = 0
            for (index, clause) in view.clauses.enumerated() {
                let clauseLength = (clause as NSString).length
                let style = index == view.clauses.count - 1 ? kTSMHiliteRawText : kTSMHiliteConvertedText
                addMark(style, to: text, range: NSRange(location: location, length: clauseLength))
                location += clauseLength
            }
        } else if view.converting && !view.clauses.isEmpty {
            var location = 0
            for (index, clause) in view.clauses.enumerated() {
                let clauseLength = (clause as NSString).length
                let style = index == view.selectedClause ? kTSMHiliteSelectedConvertedText : kTSMHiliteConvertedText
                addMark(style, to: text, range: NSRange(location: location, length: clauseLength))
                location += clauseLength
            }
        } else {
            addMark(kTSMHiliteRawText, to: text, range: NSRange(location: 0, length: length))
        }
        Self.trace("showComposition: setMarkedText text=\(Self.cut(view.text)) selectionRange=\(NSStringFromRange(NSRange(location: length, length: 0))) replacementRange=\(NSStringFromRange(replacement ?? NSRange(location: NSNotFound, length: NSNotFound))) 直前 \(Self.ranges(client))")
        client.setMarkedText(text, selectionRange: NSRange(location: length, length: 0), replacementRange: replacement ?? NSRange(location: NSNotFound, length: NSNotFound))
        Self.trace("showComposition: setMarkedText 直後 \(Self.ranges(client))")
        hasMarkedText = length > 0
        updateCandidates(view)
        updateMisspellingHint(view, client: client)
        emitCompanionCaret(client: client, typing: true, composing: hasMarkedText)
        DispatchQueue.main.async { [weak self, weak clientObj = client as AnyObject] in
            guard let self, let c = clientObj as? IMKTextInput, self.hasMarkedText else { return }
            self.emitCompanionCaret(client: c, typing: true, composing: true, force: true)
        }
    }

    /// 「もしかして」の案内を、書き間違いがある間だけ入力位置の行の上に出す。変換中も出す (本体は変換中も案内を返し、
    /// 変換中の Tab も書き間違いの修正が最優先。案内が無いと Tab が予告なしに読みを直す)。行の上に出すので、ふつうは行の下の候補ウィンドウ・格子と重ならない。
    /// 画面の下端で候補ウィンドウ・格子が行の上に回ったとき (画面の上端で案内が行の下に回ったときも) は、SuggestionHint が候補ウィンドウの右などへ置き直す。
    /// IMK の候補ウィンドウは show の後で位置が決まることがあるので、次の回り (と少し後) にもう一度置き直す。
    private func updateMisspellingHint(_ view: CompositionView, client: IMKTextInput) {
        if let suggestion = view.suggestion, !suggestion.isEmpty {
            let showNative = { [weak self, weak clientObj = client as AnyObject] in
                guard let self, let client = clientObj as? IMKTextInput, self.lastView?.suggestion == suggestion else { return }
                let hint = SuggestionHint.misspelling
                // 入力欄ごとに InputController が違うので、毎回いまの格子を見るように付け直す。
                hint.obstacles = { [weak self] in
                    [Self.visibleCandidateBarFrame(),
                     (self?.gridPanel?.isVisible == true) ? self?.gridPanel?.frame : nil,
                     AnnotationPanel.shared.visibleFrame].compactMap { $0 }
                }
                hint.show(suggestion, near: client, duration: nil, characterIndex: self.hasMarkedText ? 0 : nil)
                DispatchQueue.main.async { hint.reposition() }
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) { hint.reposition() }
            }
            CompanionBridge.shared.offerMisspelling(suggestion, fallback: showNative)
        } else {
            SuggestionHint.misspelling.hide()
            CompanionBridge.shared.emitHintClear()
        }
    }

    private func hideComposition(client: IMKTextInput) {
        // 変換が終わったら、候補の意味の待ち (1.5 秒のタイマー・辞書の completion) を止め、出している意味のパネルも隠す (meaningKey の didSet)。
        // 別の入力欄の候補ウィンドウに前の語の意味が出る・同じ語を再変換したときに待たずに出る、を防ぐ (R55 推奨 1。deactivateServer も commitComposition でここを通る)。
        meaningKey = nil
        if hasMarkedText {
            Self.trace("hideComposition: setMarkedText(\"\") 直前 \(Self.ranges(client))")
            client.setMarkedText("", selectionRange: NSRange(location: 0, length: 0), replacementRange: NSRange(location: NSNotFound, length: NSNotFound))
            Self.trace("hideComposition: setMarkedText 直後 \(Self.ranges(client))")
            hasMarkedText = false
            // 変換ボックスが閉じたので、azooKey の差分変換の状態 (前回の入力) も終える。
            MeltypeConverter.shared.endComposition()
        }
        candidateList = []
        shownIndex = 0
        lastView = nil
        SuggestionHint.misspelling.hide()
        AnnotationPanel.shared.hide()
        CompanionBridge.shared.emitHintClear()
        hideCandidateWindows()
    }

    private func addMark(_ style: Int, to text: NSMutableAttributedString, range: NSRange) {
        guard range.length > 0, range.location + range.length <= text.length,
              let marks = mark(forStyle: style, at: range) else { return }
        var attributes: [NSAttributedString.Key: Any] = [:]
        for (key, value) in marks {
            if let name = key as? String {
                attributes[NSAttributedString.Key(name)] = value
            } else if let name = key as? NSAttributedString.Key {
                attributes[name] = value
            }
        }
        text.addAttributes(attributes, range: range)
    }

    /// 候補で少し (1.5 秒) 止まったら、その候補の意味を候補ウィンドウの横の自前のパネルに出す (Windows 版と同じ)。
    /// 書き換えるたびに世代を進めて隠す (待っているタイマー・辞書の completion も止まる)。
    private var meaningKey: String? {
        didSet {
            meaningGeneration &+= 1
            AnnotationPanel.shared.hide()
        }
    }
    /// meaningKey を書くたびに進める番号。タイマーと辞書の completion はこれで比べる。確定 (nil) → 同じ語の再変換で key が
    /// 同じに戻っても、確定前に仕掛けたタイマーが 1.5 秒を待たずに意味を出さないため (R56 任意 2)。
    private var meaningGeneration = 0

    private func scheduleMeaning(_ view: CompositionView) {
        // Core の意味が無く、選んでいる候補が英字の語なら、macOS の辞書で引く (端末内・通信なし)。
        let word = view.meaning == nil && view.candidates.indices.contains(view.selectedIndex) ? view.candidates[view.selectedIndex] : nil
        let dictionaryWord = word.flatMap { CandidateDictionary.isLookupWord($0) ? $0 : nil }
        let key = view.meaning.map { "\(view.selectedIndex):\($0)" } ?? dictionaryWord.map { "\(view.selectedIndex):dict:\($0)" }
        guard key != meaningKey else { return }
        meaningKey = key
        guard key != nil else { return }
        let generation = meaningGeneration
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in
            // 可視なのは格子か 1 列のどちらか 1 つ。切り替えで隠れたら意味を出さない (可視ウィンドウを基準にする)。
            guard let self, self.meaningGeneration == generation, self.visibleCandidatesWindow() != nil else { return }
            if let meaning = view.meaning {
                self.presentMeaning(meaning)
            } else if let dictionaryWord {
                // 辞書は別のキューで引く。戻ってきたとき候補が変わっていなければ (meaningGeneration が同じ) 出す。
                CandidateDictionary.lookup(dictionaryWord) { [weak self] summary in
                    guard let self, self.meaningGeneration == generation, let summary,
                          self.visibleCandidatesWindow() != nil else { return }
                    self.presentMeaning(summary)
                }
            }
        }
    }

    /// 候補の意味を、候補ウィンドウの横の自前のパネルに出す。IMKCandidates.showAnnotation は macOS 26 で注釈の窓が作られず
    /// 何も出ない (実機のトレースで確認) ので使わない。入力モード (「あ」) の表示もやめた。語・意味はログに書かない。
    private func presentMeaning(_ text: String) {
        guard !IsSecureEventInputEnabled() else { return }
        let generation = meaningGeneration
        CompanionBridge.shared.offerMeaning(text) { [weak self] in
            guard let self, self.meaningGeneration == generation, !IsSecureEventInputEnabled() else { return }
            switch AnnotationPanel.shared.show(text) {
            case .shown: break
            case .empty: Self.trace("意味のパネル: 文字が空")
            case .noCandidateWindow: Self.trace("意味のパネル: 候補ウィンドウが見つからない")
            case .noRoom: Self.trace("意味のパネル: 候補ウィンドウの左右どちらにも置けない")
            }
        }
    }

    /// IMKCandidates は既定ではキーを候補ウィンドウへ先に送る。Space・Tab・Enter・矢印・Delete を
    /// 本体 (Core) に処理させるため、キーをコントローラーへ先に送る属性を付ける。
    /// update() / show() で属性が既定に戻ることがあるので、ウィンドウを出し直した後にもう一度付ける。
    private func sendKeyEventsToServerFirst(_ window: IMKCandidates) {
        window.setAttributes([IMKCandidatesSendServerKeyEventFirst as String: true])
    }

    /// 可視の候補バー (IMK の IMKUIPanel) の frame (画面座標)。macOS 26 の IMK はここに 1 行のバーを出す。
    /// 格子はこの枠にそろえて自前で描くので、隠す前に控える。見つからなければ nil。
    private static func visibleCandidateBarFrame() -> NSRect? {
        NSApp.windows.first { $0.isVisible && String(describing: type(of: $0)).contains("IMKUIPanel") }?.frame
    }

    /// 入力の行 (変換中の文字の先頭) の矩形 (画面座標)。候補バーが行の上と下のどちらに出ているかを見分けて、
    /// 格子を同じ側に出すのに使う (要件 131)。取れなければ nil。
    private func lineRect(client: (any IMKTextInput)?) -> NSRect? {
        guard let client else { return nil }
        var rect = NSRect.zero
        client.attributes(forCharacterIndex: 0, lineHeightRectangle: &rect)
        guard rect.width > 0 || rect.height > 0 else { return nil }
        return rect
    }

    /// 格子 (5 列) を自前のパネルで出す。IMK の候補バーは隠す (バーと格子が二重に出ないように)。
    /// 場所は控えたバーと同じ側 (入力の行の上か下) の、行に近い方の端にそろえる (GridPlacement。要件 131)。
    /// 2 回目以降は同じ場所へ置き直す (バーを隠したあとは測り直せない)。
    private func showGrid(_ view: CompositionView) {
        // 隠す前に候補バーの位置を控える (隠したあとでは枠が残らない)。
        let barFrame = Self.visibleCandidateBarFrame()
        hideCandidateWindows(includingGrid: false)
        meaningKey = nil
        candidateList = view.candidates
        let selected = min(max(view.selectedIndex, 0), view.candidates.count - 1)
        shownIndex = selected
        // 格子の番号は先頭の 9 マスに固定 (本体も格子では見えている 1 行目を使わない)。縦の一覧に戻ると読み直すので 0 から
        listTop = 0
        let panel: GridCandidatePanel
        if let existing = gridPanel {
            panel = existing
        } else {
            let created = GridCandidatePanel()
            created.onSelect = { [weak self] index in self?.selectFromGrid(index) }
            created.onTrace = { message in Self.trace(message) }
            gridPanel = created
            panel = created
        }
        panel.update(candidates: view.candidates, selected: selected)
        let placement: GridPlacement
        if panel.isVisible, let existing = gridPlacement {
            placement = existing
        } else {
            placement = GridPlacement.beside(list: barFrame, line: lineRect(client: client()), mouse: NSEvent.mouseLocation)
        }
        gridPlacement = placement
        panel.place(placement)
        Self.trace("panel=custom count=\(view.candidates.count) rows=\((view.candidates.count + 4) / 5)")
    }

    /// 格子のセルが押された。候補ウィンドウのクリックと同じ経路 (candidateSelected) で確定する。
    private func selectFromGrid(_ index: Int) {
        Self.trace("selectFromGrid index=\(index) list=\(candidateList.count) programmatic=\(isSelectingProgrammatically)")
        guard candidateList.indices.contains(index),
              let client = self.client() as? IMKTextInput else { return }
        // 格子のセルは、クリックしたらその候補で確定する (選ぶだけで止めない)。
        let string = candidateList[index]
        candidateSelected(NSAttributedString(string: string))
        apply(NativeCore.shared.commit(session), to: client)
    }

    /// 候補ウィンドウの選択 (青いバー) を、本体 (Core) が選んでいる候補へ合わせる (1 列のとき上下だけ)。
    /// moveDown / moveUp は NSResponder の標準の動作メソッドで、IMKCandidates が受け取る。
    private func moveSelection(of window: IMKCandidates, from shown: inout Int, to target: Int) {
        guard shown != target else { return }
        while shown < target { window.moveDown(nil); shown += 1 }
        while shown > target { window.moveUp(nil); shown -= 1 }
    }

    private func updateCandidates(_ view: CompositionView) {
        lastView = view
        guard let columnWindow = candidatesWindow else { return }
        // 設定「Tab で候補を格子状に広げる」: 本体 (Core) が格子を求めているときだけ、自前のパネルで 5 列に描く。
        // macOS 26 の IMKit は IMKCandidatePanelType を無視して常に 1 行のバーで描き、右端の下向き三角
        // (IMKUICandidateArrowButton) をプログラムから押すと SIGTRAP で落ちるため、IMK の候補ウィンドウは使わない。
        // 変換が終わったとき・予測候補のときは今までどおり 1 行のバーに戻す。
        let wantGrid = view.converting && view.grid == true && view.candidates.count > 1
        if wantGrid {
            showGrid(view)
            return
        }
        // 格子から戻るとき (変換の終わり・Tab の解除) は、自前のパネルを隠す。
        gridPanel?.hide()
        gridPlacement = nil
        if !view.converting && !view.predictions.isEmpty {
            updatePredictions(view, window: columnWindow)
        } else if view.converting && view.candidates.count > 1 {
            // IMKCandidates は標準では Space を候補確定に使い、コントローラーに渡さない。
            // Space で本体の次候補処理を呼べるよう、キーイベントを先にコントローラーへ配送する。
            sendKeyEventsToServerFirst(columnWindow)
            if view.candidates != candidateList || !columnWindow.isVisible() {
                // 候補が変わったときだけ、IMKCandidates に候補一覧を再取得させる (選択は先頭に戻る)。
                // 候補ウィンドウを出し直すので、出していた意味は捨てる。
                meaningKey = nil
                candidateList = view.candidates
                // 本家 #1250: 画面を移った直後に候補が前の画面に出るのを避けるため、更新前に隠し、
                // 入力位置の更新後にもう一度 show して画面を選び直す。一覧が変わるとき・未表示のときだけなので、↑↓ では通らない。
                columnWindow.hide()
                columnWindow.update()
                columnWindow.show(kIMKLocateCandidatesBelowHint)
                columnWindow.show(kIMKLocateCandidatesBelowHint)
                sendKeyEventsToServerFirst(columnWindow)
                AnnotationPanel.raiseCandidateWindow()
                shownIndex = 0
                listTop = 0
            }
            // 本体側で選んでいる候補に、候補ウィンドウの選択 (青いバー) を合わせる。
            // candidateIdentifier(atLineNumber:) は 0 しか返さず使えないので、候補ウィンドウ自身の上下移動で動かす。
            // 動かすと候補ウィンドウから選択が変わった通知が来ることがあるので、その間の通知は無視する。
            let target = min(max(view.selectedIndex, 0), candidateList.count - 1)
            isSelectingProgrammatically = true
            defer { isSelectingProgrammatically = false }
            if target < shownIndex - target {
                // 先頭に近い候補へ戻るとき (最後の候補から先頭に戻ったときなど) は、上へ何十回も動かさずに一覧を読み直す
                columnWindow.update()
                shownIndex = 0
                listTop = 0
                sendKeyEventsToServerFirst(columnWindow)
            }
            moveSelection(of: columnWindow, from: &shownIndex, to: target)
            // 一覧を動かしたら、見えている 1 行目も数え直して本体へ知らせる (数字キーは見えている番号で選ぶ。要件 119)
            syncListTop()
            scheduleMeaning(view)
        } else {
            meaningKey = nil
            candidateList = []
            shownIndex = 0
            listTop = 0
            // 一覧を出さない文節 (候補が 1 つ以下) へ移ったときも、前の文節の値が本体に残らないよう 0 を知らせる
            if view.converting { NativeCore.shared.setCandidateListTop(session, 0) }
            AnnotationPanel.shared.hide()
            hideCandidateWindows()
        }
    }

    /// 予測候補を候補ウィンドウに出す。Tab で入るまで (selectedPrediction == -1) は一覧を出すだけで、選択は動かさない
    /// (IMKCandidates に「非選択」は無いので先頭に青いバーが乗る)。
    private func updatePredictions(_ view: CompositionView, window: IMKCandidates) {
        meaningKey = nil
        // 予測候補は 1 行のバーで出す (自前の格子のパネルは updateCandidates が先に隠す)。
        // Tab・Enter・矢印・Delete を、候補ウィンドウより先に本体へ渡す (変換中と同じ)。
        sendKeyEventsToServerFirst(window)
        if view.predictions != candidateList || !window.isVisible() {
            candidateList = view.predictions
            window.update()
            window.show(kIMKLocateCandidatesBelowHint)
            AnnotationPanel.raiseCandidateWindow()
            shownIndex = 0
            // update() / show() が属性を既定 (候補ウィンドウ優先) に戻すことがあるので、出し直した後にもう一度付ける。
            // これが無いと、直前の 1 文字で一覧を出し直した直後の Tab を候補ウィンドウが処理してしまい、
            // 本体が予測の選択 (_predicting) に入らない (Fn+Delete も届かない)。
            sendKeyEventsToServerFirst(window)
        }
        guard view.selectedPrediction >= 0 else { return }
        let target = min(view.selectedPrediction, candidateList.count - 1)
        isSelectingProgrammatically = true
        defer { isSelectingProgrammatically = false }
        if target < shownIndex - target {
            window.update()
            shownIndex = 0
            sendKeyEventsToServerFirst(window)
        }
        while shownIndex < target { window.moveDown(nil); shownIndex += 1 }
        while shownIndex > target { window.moveUp(nil); shownIndex -= 1 }
    }

    /// 入力欄のキャレットの前後の文字列 (それぞれ 20 文字まで)。取れなければ nil。
    private func surroundingText(of client: IMKTextInput) -> (String?, String?) {
        let selection = client.selectedRange()
        guard selection.location != NSNotFound else { return (nil, nil) }
        let start = max(0, selection.location - 20)
        let before = client.attributedSubstring(from: NSRange(location: start, length: selection.location - start))?.string
        let after = client.attributedSubstring(from: NSRange(location: selection.location + selection.length, length: 20))?.string
        return (before, after)
    }

    // ---- 汎用ローカル補助アプリ連携ブリッジ向けヘルパー ----

    private func notifyCompanionMode(force: Bool = false) {
        let mode = CompanionBridgeLogic.effectiveModeName(
            appKind: appKind,
            currentMode: currentMode,
            kanaInput: NativeCore.shared.kanaInput && KeyMapping.isJISKeyboard,
            romanModeID: Self.romanModeID
        )
        CompanionBridge.shared.emitMode(effectiveMode: mode, bundleID: bundleID, force: force)
    }

    private func currentObstacleFrames() -> [NSRect] {
        [
            Self.visibleCandidateBarFrame(),
            (gridPanel?.isVisible == true) ? gridPanel?.frame : nil,
            AnnotationPanel.shared.visibleFrame,
            SuggestionHint.misspelling.visibleFrame,
            SuggestionHint.shared.visibleFrame,
        ].compactMap { $0 }
    }

    private func emitCompanionCaret(client: IMKTextInput, typing: Bool, composing: Bool, force: Bool = false) {
        guard CompanionBridge.shared.isPeerAlive, !IsSecureEventInputEnabled() else { return }
        var rect = NSRect.zero
        let sel = client.selectedRange()
        let idx = hasMarkedText ? 0 : (sel.location == NSNotFound ? 0 : sel.location)
        _ = client.attributes(forCharacterIndex: idx, lineHeightRectangle: &rect)
        let validRect: NSRect? = (rect.width > 0 || rect.height > 0) ? rect : nil
        CompanionBridge.shared.emitCaret(
            rect: validRect,
            typing: typing,
            composing: composing,
            obstacles: currentObstacleFrames(),
            bundleID: bundleID,
            force: force
        )
    }

    private func updateRecentCommitted(edits: [TextEdit]) {
        for edit in edits {
            if edit.deleteBefore > 0 {
                let dropCount = min(edit.deleteBefore, lastCommittedSentence.count)
                lastCommittedSentence.removeLast(dropCount)
            }
            if edit.text.contains(where: { $0.isNewline }) {
                lastCommittedSentence = ""
            } else {
                lastCommittedSentence.append(edit.text)
                if lastCommittedSentence.count > Self.maxReconvertLength {
                    lastCommittedSentence = String(lastCommittedSentence.suffix(Self.maxReconvertLength))
                }
            }
        }
    }

    func handleBridgeAddUserWord(reading: String, word: String) -> String? {
        NativeCore.shared.addUserWord(session, reading: reading, word: word)
    }

    func handleBridgeAcceptSuggestion(reading: String, word: String) -> String? {
        NativeCore.shared.acceptSuggestion(session, reading: reading, word: word)
    }

    func handleBridgeRejectSuggestion(reading: String, word: String) {
        NativeCore.shared.rejectSuggestion(session, reading: reading, word: word)
    }

    func handleBridgeSuggestionsCount() -> Int {
        NativeCore.shared.suggestions(session).count
    }

    func handleBridgeOpenSuggestions() {
        openSuggestionPanel(nil)
    }

    func handleBridgeQuickAddTrigger() {
        guard !IsSecureEventInputEnabled() else { return }
        if hasMarkedText, let client = client() as? IMKTextInput {
            let initialReading = QuickAddWord.defaultReading(
                viewReading: lastView?.reading,
                viewText: lastView?.text ?? "",
                converting: lastView?.converting ?? false,
                estimate: { reading(of: $0) }
            )
            let initialWord = QuickAddWord.defaultWord(viewText: lastView?.text ?? "", maxLength: Self.maxWordLength)
            discardComposition(client)
            registerWord(defaultWord: initialWord, defaultReading: initialReading)
        } else {
            registerWord(defaultWord: nil, defaultReading: "")
        }
    }

    func handleBridgePreparePaste() {
        guard let client = client() as? IMKTextInput else { return }
        if hasMarkedText {
            apply(NativeCore.shared.commit(session), to: client)
        }
        NativeCore.shared.forgetLastCommit(session)
        lastCommittedSentence = ""
    }

    func handleBridgeRecentText() -> (text: String, source: String)? {
        guard !IsSecureEventInputEnabled() else { return nil }
        if hasMarkedText, let text = lastView?.text, !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return (String(text.prefix(Self.maxReconvertLength)), "marked")
        }
        let committed = lastCommittedSentence.trimmingCharacters(in: .whitespacesAndNewlines)
        if !committed.isEmpty {
            return (String(committed.prefix(Self.maxReconvertLength)), "committed")
        }
        return nil
    }

    func handleBridgeReplaceRecentText(original: String, replacement: String, source: String) -> Bool {
        guard !IsSecureEventInputEnabled(), let client = client() as? IMKTextInput else { return false }
        if source == "marked", hasMarkedText, let shown = lastView?.text, Self.sameText(shown, original) {
            discardComposition(client)
            client.insertText(replacement, replacementRange: NSRange(location: NSNotFound, length: NSNotFound))
            lastCommittedSentence = String(replacement.prefix(Self.maxReconvertLength))
            NativeCore.shared.forgetLastCommit(session)
            return true
        }
        if hasMarkedText {
            apply(NativeCore.shared.commit(session), to: client)
        }
        let sel = client.selectedRange()
        guard sel.location != NSNotFound, sel.length == 0 else { return false }
        let origLen = (original as NSString).length
        guard origLen > 0, sel.location >= origLen else { return false }
        let range = NSRange(location: sel.location - origLen, length: origLen)
        guard Self.sameText(client.attributedSubstring(from: range)?.string, original) else { return false }
        client.insertText(replacement, replacementRange: range)
        lastCommittedSentence = String(replacement.prefix(Self.maxReconvertLength))
        NativeCore.shared.forgetLastCommit(session)
        return true
    }

    func handleBridgeUndoRecommit() -> Bool {
        guard !IsSecureEventInputEnabled(), let client = client() as? IMKTextInput else { return false }
        // F10 (0x79) 相当の直前確定トグルを本体へ送って英⇔日を差し戻す
        guard let result = NativeCore.shared.handleKey(session, vk: 0x79, character: 0, modifiers: 0, before: nil, after: nil),
              result.consumed else { return false }
        let cancelled = apply(result, to: client)
        return !cancelled
    }

    func handleBridgeAcceptMisspelling() -> Bool {
        guard !IsSecureEventInputEnabled(), hasMarkedText, lastView?.suggestion != nil,
              let client = client() as? IMKTextInput else { return false }
        // Tab (0x09) で書き間違い修正を確定
        guard let result = NativeCore.shared.handleKey(session, vk: 0x09, character: 0x09, modifiers: 0, before: nil, after: nil),
              result.consumed else { return false }
        apply(result, to: client)
        return true
    }

    func handleBridgeReconvert() -> Bool {
        guard !IsSecureEventInputEnabled(), !hasMarkedText, let client = client() as? IMKTextInput else { return false }
        let selection = client.selectedRange()
        guard selection.location != NSNotFound, selection.length > 0, selection.length <= Self.maxReconvertLength,
              let selected = client.attributedSubstring(from: selection)?.string,
              (selected as NSString).length == selection.length,
              let result = NativeCore.shared.reconvert(session, text: selected), result.consumed else { return false }
        apply(result, to: client, replacing: selection)
        return true
    }
}
