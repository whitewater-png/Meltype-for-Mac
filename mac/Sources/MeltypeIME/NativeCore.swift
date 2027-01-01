// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Foundation

// libMeltypeNative.dylib (C# の Meltype.Core を NativeAOT にしたもの) の関数。src/Meltype.Mac.Native/Exports.cs と合わせる。
typealias ClausesCallback = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
typealias CandidatesCallback = @convention(c) (UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
typealias IsWordCallback = @convention(c) (UnsafePointer<CChar>?) -> Int32
typealias LearnCallback = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void
typealias PredictionsCallback = @convention(c) (UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
typealias ReadingCallback = @convention(c) (UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
typealias ClipboardCallback = @convention(c) () -> UnsafeMutablePointer<CChar>?
typealias ForgetCallback = @convention(c) (UnsafePointer<CChar>?) -> Void

private typealias InitFunction = @convention(c) (ClausesCallback, CandidatesCallback, IsWordCallback, LearnCallback, PredictionsCallback, ClipboardCallback, ForgetCallback) -> Int32
private typealias SetReaderFunction = @convention(c) (ReadingCallback) -> Void
/// 変換中の Delete: (読み, 文字) を azooKey の学習から消す (要件 031)。
typealias ForgetConversionCallback = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void
private typealias SetForgetConversionFunction = @convention(c) (ForgetConversionCallback) -> Void
/// (ひらがな, 左文脈, 右文脈) → 文節 (要件 051)。右文脈はキャレットの後ろの文字で、本体が広い文脈 ON のときだけ渡す。
typealias RightClausesCallback = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias SetRightClausesFunction = @convention(c) (RightClausesCallback) -> Void
private typealias CreateFunction = @convention(c) () -> UnsafeMutableRawPointer?
private typealias DestroyFunction = @convention(c) (UnsafeMutableRawPointer?) -> Void
private typealias HandleKeyFunction = @convention(c) (UnsafeMutableRawPointer?, Int32, Int32, Int32, UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias CommitFunction = @convention(c) (UnsafeMutableRawPointer?) -> UnsafeMutablePointer<CChar>?
private typealias SelectFunction = @convention(c) (UnsafeMutableRawPointer?, Int32) -> UnsafeMutablePointer<CChar>?
private typealias SessionFlagFunction = @convention(c) (UnsafeMutableRawPointer?) -> Int32
private typealias SetLineBeforeFunction = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?) -> Void
private typealias SetDirectFunction = @convention(c) (UnsafeMutableRawPointer?, Int32) -> Void
private typealias ForgetFunction = @convention(c) (UnsafeMutableRawPointer?) -> Void
private typealias CancelToggleFunction = @convention(c) (UnsafeMutableRawPointer?) -> UnsafeMutablePointer<CChar>?
private typealias ReconvertFunction = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias SetAppFunction = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?) -> Int32
private typealias AddUserWordFunction = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias SuggestionsFunction = @convention(c) (UnsafeMutableRawPointer?) -> UnsafeMutablePointer<CChar>?
private typealias SuggestRejectFunction = @convention(c) (UnsafeMutableRawPointer?, UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> Void
private typealias SuggestClearFunction = @convention(c) (UnsafeMutableRawPointer?) -> Void
private typealias DataDirectoryFunction = @convention(c) () -> UnsafeMutablePointer<CChar>?
private typealias ReportUrlFunction = @convention(c) (UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias FreeFunction = @convention(c) (UnsafeMutableRawPointer?) -> Void
private typealias AbiVersionFunction = @convention(c) () -> Int32
private typealias FlushFunction = @convention(c) () -> Void
private typealias ClearLearningFunction = @convention(c) () -> Int32
private typealias GetFlagFunction = @convention(c) () -> Int32
private typealias SetFlagFunction = @convention(c) (Int32) -> Int32
private typealias SettingsGetFunction = @convention(c) () -> UnsafeMutablePointer<CChar>?
private typealias SettingsSetFunction = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
private typealias TermDomainsFunction = @convention(c) () -> UnsafeMutablePointer<CChar>?
private typealias SetTermDomainFunction = @convention(c) (UnsafePointer<CChar>?, Int32) -> Int32
private typealias UpdateEvaluateFunction = @convention(c) (UnsafePointer<CChar>?, UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>?

// ---- 本体から呼ばれる関数 (文字列は strdup したものを返し、本体が free する) ----

/// (ひらがな, 文脈) → 「読み\t変換結果」を改行でつないだもの (文節ごと)。
private let clausesCallback: ClausesCallback = { hiragana, context in
    guard let hiragana else { return nil }
    let clauses = MeltypeConverter.shared.clauses(for: String(cString: hiragana), context: context.map { String(cString: $0) })
    guard !clauses.isEmpty else { return nil }
    return strdup(clauses.map { "\($0.reading)\t\($0.text)" }.joined(separator: "\n"))
}

/// (ひらがな, 左文脈, 右文脈) → 「読み\t変換結果」を改行でつないだもの (要件 051)。右文脈は Zenzai を使うときだけ効く。
private let rightClausesCallback: RightClausesCallback = { hiragana, context, right in
    guard let hiragana else { return nil }
    let clauses = MeltypeConverter.shared.clauses(for: String(cString: hiragana), context: context.map { String(cString: $0) },
                                                  rightContext: right.map { String(cString: $0) })
    guard !clauses.isEmpty else { return nil }
    return strdup(clauses.map { "\($0.reading)\t\($0.text)" }.joined(separator: "\n"))
}

/// 読み → 候補を改行でつないだもの。
private let candidatesCallback: CandidatesCallback = { reading in
    guard let reading else { return nil }
    let candidates = MeltypeConverter.shared.candidates(for: String(cString: reading))
    return strdup(candidates.joined(separator: "\n"))
}

/// 読み → 予測候補を改行でつないだもの (azooKey の予測)。
private let predictionsCallback: PredictionsCallback = { reading in
    guard let reading else { return nil }
    let predictions = MeltypeConverter.shared.predictions(for: String(cString: reading))
    return strdup(predictions.joined(separator: "\n"))
}

/// クリップボードの 1 行 (設定「クリップボードの文字を候補に出す」が ON のときだけ本体が呼ぶ)。
/// パスワード管理ソフトなど「履歴に残さない」印 (Concealed/Transient) があれば nil。
private let clipboardCallback: ClipboardCallback = {
    let pasteboard = NSPasteboard.general
    let types = pasteboard.types ?? []
    if types.contains(NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType")) ||
        types.contains(NSPasteboard.PasteboardType("org.nspasteboard.TransientType")) { return nil }
    guard let text = pasteboard.string(forType: .string) else { return nil }
    return strdup(text)
}

/// 予測候補を選んでいる間の Delete。azooKey の学習からも消す (本家 #788)。
private let forgetCallback: ForgetCallback = { text in
    guard let text else { return }
    MeltypeConverter.shared.forgetMemory(for: String(cString: text))
}

/// 変換中の文節の Delete。選んでいる文節の「読み → 候補の文字」を azooKey の学習から消す (要件 031)。
private let forgetConversionCallback: ForgetConversionCallback = { reading, text in
    guard let reading, let text else { return }
    MeltypeConverter.shared.forgetConversionMemory(reading: String(cString: reading), text: String(cString: text))
}

/// 漢字混じりの文字列 → 読み (ひらがな)。確定後の再変換用 (他の読みが分からなかったときの最後の手段)。
private let readingCallback: ReadingCallback = { text in
    guard let text, let reading = reading(of: String(cString: text)) else { return nil }
    return strdup(reading)
}

/// CFStringTokenizer のローマ字読みをひらがなにする。同音異義語は読み違えることがある。読めなければ nil。
func reading(of text: String) -> String? {
    let source = text as CFString
    let tokenizer = CFStringTokenizerCreate(kCFAllocatorDefault, source, CFRangeMake(0, CFStringGetLength(source)),
                                            kCFStringTokenizerUnitWord, Locale(identifier: "ja") as CFLocale)
    var latin = ""
    var type = CFStringTokenizerAdvanceToNextToken(tokenizer)
    while !type.isEmpty {
        guard let value = CFStringTokenizerCopyCurrentTokenAttribute(tokenizer, kCFStringTokenizerAttributeLatinTranscription) as? String else { return nil }
        latin += value
        type = CFStringTokenizerAdvanceToNextToken(tokenizer)
    }
    guard !latin.isEmpty else { return nil }
    let result = NSMutableString(string: latin)
    guard CFStringTransform(result, nil, kCFStringTransformLatinHiragana, false) else { return nil }
    return result as String
}

/// 英単語として正しい綴りか (macOS のスペルチェッカー、英語で調べる)。
/// 「Meltype 辞書」の「判定を調べる」(mac/Sources/MeltypeDictionary/WordChecker.swift の isEnglishWordCallback) と同じ判定にしておくこと
/// (違うと、画面の答えが IME とずれる)。
private let isWordCallback: IsWordCallback = { word in
    guard let word else { return 0 }
    let text = String(cString: word)
    let misspelled = NSSpellChecker.shared.checkSpelling(of: text, startingAt: 0, language: "en", wrap: false, inSpellDocumentWithTag: 0, wordCount: nil)
    return misspelled.location == NSNotFound ? 1 : 0
}

/// 確定した変換を azooKey に学習させる。(文脈 or NULL, 「読み\t文字列」を改行でつないだ文節の列)。
/// 本体の確定処理から裏のスレッドで呼ばれる。KanaKanjiConverter はスレッドセーフではないので、メインスレッドに移す。
/// 引数の C 文字列は呼び出しの間しか有効でないため、async の前に Swift の文字列にしておく。
private let learnCallback: LearnCallback = { context, clauses in
    guard let clauses else { return }
    let contextText = context.map { String(cString: $0) }
    let pairs: [(reading: String, text: String)] = String(cString: clauses)
        .split(separator: "\n", omittingEmptySubsequences: true)
        .compactMap { line in
            guard let tab = line.firstIndex(of: "\t") else { return nil }
            return (String(line[..<tab]), String(line[line.index(after: tab)...]))
        }
    guard !pairs.isEmpty else { return }
    DispatchQueue.main.async { MeltypeConverter.shared.learn(context: contextText, clauses: pairs) }
}

/// Swift 側で扱う結果 (本体の SessionResult.ToJson と同じ形)。
struct SessionResult: Decodable {
    let consumed: Bool
    let commits: [TextEdit]
    let view: CompositionView?
    /// 確定した直後の語を F10 / F6 で直した結果なら true (無ければ nil)。入力欄の書き換えを確かめられず飛ばしたら、変換ボックスを出さず meltype_cancel_toggle を呼ぶ。
    let toggle: Bool?
}

struct TextEdit: Decodable {
    let deleteBefore: Int
    let text: String
    /// 確定し直しで消すはずの文字列 (無ければ nil)。消す前に入力欄の中身と比べる。
    let original: String?
}

struct CompositionView: Decodable {
    let text: String
    let converting: Bool
    let selectedIndex: Int
    let selectedClause: Int
    let hint: String
    let candidates: [String]
    let clauses: [String]
    /// 選んでいる候補の意味 (無ければ nil)。macOS の候補ウィンドウの横のパネルに出す。
    let meaning: String?
    /// 候補ごとの注釈 (英訳・全角・半角。candidates と同じ順、注釈が無い候補は nil。キーごと省略されることもある)。
    let notes: [String?]?
    /// 候補ごとの意味 (candidates と同じ順、意味が無い候補は nil。要件 190)。設定「候補の意味を表示」が OFF ならキーごと無い (nil)。
    /// 自前の一覧 (OwnCandidatePanel) は、これが nil かで、行の中の意味と下の帯を出すかを決める。
    let meanings: [String?]?
    /// 予測変換の候補と、Tab で入って選んでいる位置 (入っていなければ -1)。
    let predictions: [String]
    let selectedPrediction: Int
    /// 候補の一覧を格子状 (5 列) に広げて出すか (設定「Tab で候補を格子状に広げる」で、変換中に Tab を押したとき)。
    /// 無いキーは nil として読み、false と同じに扱う (古い本体の JSON でも読める。本家 #1016)。
    let grid: Bool?
    /// 「もしかして」の案内 (読みに書き間違いがあれば「もしかして: ブレスレット　<Tab>で修正」。無ければ nil)。
    /// 無いキーも nil として読む (古い本体の JSON でも読める)。
    let suggestion: String?
    /// 打っていた読み (ひらがな。変換中は文節の読みをつないだもの。クイック語句登録の既定値)。無いキーも nil として読む (古い本体の JSON でも読める)。
    let reading: String?
}

/// 専門用語集の分野 (meltype_term_domains の 1 行: ID・名称・語数・有効か・自作か)。
struct TermDomain {
    let id: String
    let name: String
    let count: Int
    let enabled: Bool
}

/// 入力欄のアプリの種類 (meltype_set_app の戻り値)。
enum AppKind: Int {
    case general = 0
    /// コードエディター・ターミナル。英数から始める。
    case code = 1
    /// アプリ別設定で OFF にしたアプリ・ゲーム。Meltype はキーを触らない。
    case disabled = 2
}

/// libMeltypeNative.dylib を読み込んで呼ぶ。Meltype.app/Contents/Frameworks に置く (build.sh)。
final class NativeCore {
    static let shared = NativeCore()

    /// この Swift が前提にしている FFI の版数。src/Meltype.Mac.Native/Exports.cs の AbiVersion と、
    /// 辞書の管理画面の NativeDictionary.expectedAbiVersion (Sources/MeltypeDictionaryKit) と必ず同じにする。
    /// 食い違う dylib (別の版が混ざった) を読むと関数の引数が合わずに落ちるので、食い違ったら初期化を止める。
    static let expectedAbiVersion: Int32 = 13

    /// dylib の版数が expectedAbiVersion と合っているか (initialize で確かめる)。合わなければ入力を一切扱わない (キーはアプリに渡る)。
    private(set) var isCompatible = false

    private let library: UnsafeMutableRawPointer?
    private let initFunction: InitFunction?
    private let setReaderFunction: SetReaderFunction?
    /// 無い (古い dylib) ときは何もしない。ABI 版数は上げない (meltype_init の引数を変えず、別の入口にした)。
    private let setForgetConversionFunction: SetForgetConversionFunction?
    /// 無い (古い dylib) ときは右文脈を渡さない (要件 051)。ABI 版数は上げない (meltype_init の引数を変えず、別の入口にした)。
    private let setRightClausesFunction: SetRightClausesFunction?
    private let createFunction: CreateFunction?
    private let destroyFunction: DestroyFunction?
    private let handleKeyFunction: HandleKeyFunction?
    private let commitFunction: CommitFunction?
    private let selectFunction: SelectFunction?
    private let selectPredictionFunction: SelectFunction?
    private let setDirectFunction: SetDirectFunction?
    /// 縦の候補一覧の見えている 1 行目を知らせる (要件 119)。古い本体には無い (nil のときは呼ばない)。
    private let setCandidateListTopFunction: SetDirectFunction?
    /// 自前の候補一覧をホイールで回したことを知らせる (要件 178)。古い本体には無い (nil のときは見えている 1 行目だけを知らせる)。
    private let scrollCandidateListFunction: SetDirectFunction?
    /// 次のキーで前後の文字を見るか (要件 165)。古い本体には無い (nil のときは今までどおり読む)。
    private let needsSurroundingTextFunction: SessionFlagFunction?
    /// コードの行の文脈 (要件 168 の試作)。古い本体には無い (nil のときは今までどおり)。
    private let wantsLineBeforeFunction: SessionFlagFunction?
    private let setLineBeforeFunction: SetLineBeforeFunction?
    private let preferJapaneseLineFunction: ForgetFunction?
    /// 無い (古い dylib) ときは何もしない。ABI 版数は上げない。
    private let forgetLastCommitFunction: ForgetFunction?
    private let cancelToggleFunction: CancelToggleFunction?
    private let reconvertFunction: ReconvertFunction?
    private let setAppFunction: SetAppFunction?
    private let addUserWordFunction: AddUserWordFunction?
    private let suggestionsFunction: SuggestionsFunction?
    private let suggestAcceptFunction: AddUserWordFunction?
    private let suggestRejectFunction: SuggestRejectFunction?
    private let suggestClearFunction: SuggestClearFunction?
    private let suggestHintFunction: SuggestionsFunction?
    private let dataDirectoryFunction: DataDirectoryFunction?
    private let reportUrlFunction: ReportUrlFunction?
    private let freeFunction: FreeFunction?
    private let abiVersionFunction: AbiVersionFunction?
    private let clearLearningFunction: ClearLearningFunction?
    /// まとめている学習の保存を今書く (要件 166)。古い本体には無い (無ければ、確定のたびに書く版なので何もしなくてよい)。
    private let flushLearningFunction: FlushFunction?
    private let getContinueAfterConversionFunction: GetFlagFunction?
    private let setContinueAfterConversionFunction: SetFlagFunction?
    private let getShiftEnterNewlineFunction: GetFlagFunction?
    private let setShiftEnterNewlineFunction: SetFlagFunction?
    private let getKanaInputFunction: GetFlagFunction?
    /// ABI 版数は上げていない (古い本体には無い)。無ければ Zenzai は使わない。
    private let getZenzaiFunction: GetFlagFunction?
    /// Zenzai のモデルが今使えるかを本体に知らせる (要件 195)。古い本体には無い (無ければ、本体は設定だけを見る)。
    private let setZenzaiAvailableFunction: SetFlagFunction?
    private let setLightModelActiveFunction: SetFlagFunction?
    /// 「学習を一時停止」(要件 164)。ABI 版数は上げていない (古い本体には無い)。無ければメニューに項目を出さない。
    private let getLearningPausedFunction: GetFlagFunction?
    private let setLearningPausedFunction: SetFlagFunction?
    private let settingsGetFunction: SettingsGetFunction?
    private let settingsSetFunction: SettingsSetFunction?
    private let termDomainsFunction: TermDomainsFunction?
    private let setTermDomainFunction: SetTermDomainFunction?
    private let updateEvaluateFunction: UpdateEvaluateFunction?

    /// 本体を使えないこと (読み込めない・版の情報が無い・版が合わない) を、IME が動いているあいだ 1 回だけ利用者に知らせる。
    /// reason は理由の 1 文 (「〜ませんでした。」の形)。後ろに「日本語入力は無効のまま…入れ直してください。」を足して出す。
    /// IME は背面専用 (LSBackgroundOnly) で自前のダイアログを出せないので、UpdateManager と同じく osascript に任せる。
    /// init の中で同期的に UI を出さず、メインスレッドで後回しにする (初期化の順序を崩さない)。
    private static var didNotifyLoadFailure = false
    private static func notifyLoadFailureOnce(_ reason: String) {
        DispatchQueue.main.async {
            guard !didNotifyLoadFailure else { return }
            didNotifyLoadFailure = true
            UpdateManager.runOsascript([
                "-e", "on run argv",
                "-e", "display dialog (item 1 of argv) with title \"Meltype\" buttons {\"OK\"} default button \"OK\" giving up after 120",
                "-e", "end run",
                "--", reason + "日本語入力は無効のまま、キーはそのままアプリに渡します。Meltype を入れ直してください。",
            ]) { _, _ in }
        }
    }

    private init() {
        // Frameworks のパスが取れないときに "/libMeltypeNative.dylib" (ルート直下) を開きに行かないよう、nil なら dlopen せず失敗扱いにする
        let path = Bundle.main.privateFrameworksPath.map { $0 + "/libMeltypeNative.dylib" }
        // 初期化が終わるまで self のプロパティは使えないので、ローカルの handle から関数を探す。
        let handle = path.flatMap { dlopen($0, RTLD_NOW) }
        library = handle
        if handle == nil {
            if let path, let error = dlerror() {
                NSLog("Meltype: %@ を読み込めませんでした: %@", path, String(cString: error))
            } else {
                NSLog("Meltype: libMeltypeNative.dylib の場所 (Frameworks) が分かりません")
            }
            Self.notifyLoadFailureOnce("Meltype の判定エンジン (libMeltypeNative.dylib) を読み込めませんでした。")
        }
        func symbol<T>(_ name: String, as type: T.Type) -> T? {
            guard let handle, let pointer = dlsym(handle, name) else { return nil }
            return unsafeBitCast(pointer, to: type)
        }
        initFunction = symbol("meltype_init", as: InitFunction.self)
        setReaderFunction = symbol("meltype_set_reader", as: SetReaderFunction.self)
        setForgetConversionFunction = symbol("meltype_set_forget_conversion", as: SetForgetConversionFunction.self)
        setRightClausesFunction = symbol("meltype_set_right_clauses", as: SetRightClausesFunction.self)
        createFunction = symbol("meltype_create", as: CreateFunction.self)
        destroyFunction = symbol("meltype_destroy", as: DestroyFunction.self)
        handleKeyFunction = symbol("meltype_handle_key", as: HandleKeyFunction.self)
        commitFunction = symbol("meltype_commit", as: CommitFunction.self)
        selectFunction = symbol("meltype_select_candidate", as: SelectFunction.self)
        selectPredictionFunction = symbol("meltype_select_prediction", as: SelectFunction.self)
        setDirectFunction = symbol("meltype_set_direct", as: SetDirectFunction.self)
        // ABI 版数は上げていない (古い本体には無い)。無ければ数字キーは今までどおり一覧の先頭から数える
        setCandidateListTopFunction = symbol("meltype_set_candidate_list_top", as: SetDirectFunction.self)
        scrollCandidateListFunction = symbol("meltype_scroll_candidate_list", as: SetDirectFunction.self)
        needsSurroundingTextFunction = symbol("meltype_needs_surrounding_text", as: SessionFlagFunction.self)
        wantsLineBeforeFunction = symbol("meltype_wants_line_before", as: SessionFlagFunction.self)
        setLineBeforeFunction = symbol("meltype_set_line_before", as: SetLineBeforeFunction.self)
        preferJapaneseLineFunction = symbol("meltype_prefer_japanese_line", as: ForgetFunction.self)
        forgetLastCommitFunction = symbol("meltype_forget_last_commit", as: ForgetFunction.self)
        cancelToggleFunction = symbol("meltype_cancel_toggle", as: CancelToggleFunction.self)
        reconvertFunction = symbol("meltype_reconvert", as: ReconvertFunction.self)
        setAppFunction = symbol("meltype_set_app", as: SetAppFunction.self)
        addUserWordFunction = symbol("meltype_add_user_word", as: AddUserWordFunction.self)
        suggestionsFunction = symbol("meltype_suggestions", as: SuggestionsFunction.self)
        suggestAcceptFunction = symbol("meltype_suggest_accept", as: AddUserWordFunction.self)
        suggestRejectFunction = symbol("meltype_suggest_reject", as: SuggestRejectFunction.self)
        suggestClearFunction = symbol("meltype_suggest_clear", as: SuggestClearFunction.self)
        suggestHintFunction = symbol("meltype_suggest_hint", as: SuggestionsFunction.self)
        dataDirectoryFunction = symbol("meltype_data_directory", as: DataDirectoryFunction.self)
        reportUrlFunction = symbol("meltype_report_url", as: ReportUrlFunction.self)
        freeFunction = symbol("meltype_free", as: FreeFunction.self)
        abiVersionFunction = symbol("meltype_abi_version", as: AbiVersionFunction.self)
        flushLearningFunction = symbol("meltype_flush_learning", as: FlushFunction.self)
        clearLearningFunction = symbol("meltype_clear_learning", as: ClearLearningFunction.self)
        getContinueAfterConversionFunction = symbol("meltype_get_continue_after_conversion", as: GetFlagFunction.self)
        setContinueAfterConversionFunction = symbol("meltype_set_continue_after_conversion", as: SetFlagFunction.self)
        // ABI 版数は上げていない (古い本体には無い)。無ければ項目を出さず、本体の既定 (ON) と同じ扱いにする
        getShiftEnterNewlineFunction = symbol("meltype_get_shift_enter_newline", as: GetFlagFunction.self)
        setShiftEnterNewlineFunction = symbol("meltype_set_shift_enter_newline", as: SetFlagFunction.self)
        // これも ABI 版数は上げていない。無ければ (古い本体) かな入力は使わない
        getKanaInputFunction = symbol("meltype_get_kana_input", as: GetFlagFunction.self)
        getZenzaiFunction = symbol("meltype_get_zenzai", as: GetFlagFunction.self)
        setZenzaiAvailableFunction = symbol("meltype_set_zenzai_available", as: SetFlagFunction.self)
        setLightModelActiveFunction = symbol("meltype_set_light_model_active", as: SetFlagFunction.self)
        getLearningPausedFunction = symbol("meltype_get_learning_paused", as: GetFlagFunction.self)
        setLearningPausedFunction = symbol("meltype_set_learning_paused", as: SetFlagFunction.self)
        settingsGetFunction = symbol("meltype_settings_get", as: SettingsGetFunction.self)
        settingsSetFunction = symbol("meltype_settings_set", as: SettingsSetFunction.self)
        termDomainsFunction = symbol("meltype_term_domains", as: TermDomainsFunction.self)
        setTermDomainFunction = symbol("meltype_set_term_domain", as: SetTermDomainFunction.self)
        updateEvaluateFunction = symbol("meltype_update_evaluate", as: UpdateEvaluateFunction.self)
    }

    func initialize() {
        // 版数が合わないときはクラッシュさせず、ログを残して初期化しない (createSession も nil を返し、キーはアプリに素通しになる)。
        // 利用者にも 1 回だけ知らせる (dlopen の失敗と同じ経路。読み込めていないときは init で知らせているので、ここでは重ねない)。
        guard let abiVersionFunction else {
            NSLog("Meltype: libMeltypeNative.dylib に meltype_abi_version がありません (古い版か、読み込めていません)。初期化を中止します。")
            if library != nil {
                Self.notifyLoadFailureOnce("Meltype の判定エンジン (libMeltypeNative.dylib) に版の情報がありません (古い版です)。")
            }
            return
        }
        let actual = abiVersionFunction()
        guard actual == Self.expectedAbiVersion else {
            NSLog("Meltype: libMeltypeNative.dylib の版数が合いません (期待 %d / 実際 %d)。初期化を中止します。", Self.expectedAbiVersion, actual)
            Self.notifyLoadFailureOnce("Meltype の判定エンジン (libMeltypeNative.dylib) の版が合いません (期待 \(Self.expectedAbiVersion) / 実際 \(actual))。")
            return
        }
        isCompatible = true
        _ = initFunction?(clausesCallback, candidatesCallback, isWordCallback, learnCallback, predictionsCallback, clipboardCallback, forgetCallback)
        setReaderFunction?(readingCallback)
        setForgetConversionFunction?(forgetConversionCallback)
        setRightClausesFunction?(rightClausesCallback)
    }

    func createSession() -> UnsafeMutableRawPointer? { isCompatible ? createFunction?() : nil }

    func destroySession(_ session: UnsafeMutableRawPointer?) { destroyFunction?(session) }

    func handleKey(_ session: UnsafeMutableRawPointer?, vk: Int32, character: Int32, modifiers: Int32, before: String?, after: String?) -> SessionResult? {
        guard isCompatible, let handleKeyFunction else { return nil }
        MeltypeConverter.noteKeyStart()
        return withOptionalCString(before) { beforePointer in
            withOptionalCString(after) { afterPointer in
                decode(handleKeyFunction(session, vk, character, modifiers, beforePointer, afterPointer))
            }
        }
    }

    func commit(_ session: UnsafeMutableRawPointer?) -> SessionResult? {
        guard isCompatible, let commitFunction else { return nil }
        MeltypeConverter.noteKeyStart()
        return decode(commitFunction(session))
    }

    func selectCandidate(_ session: UnsafeMutableRawPointer?, index: Int) -> SessionResult? {
        guard isCompatible, let selectFunction else { return nil }
        MeltypeConverter.noteKeyStart()
        return decode(selectFunction(session, Int32(index)))
    }

    func selectPrediction(_ session: UnsafeMutableRawPointer?, index: Int) -> SessionResult? {
        guard isCompatible, let selectPredictionFunction else { return nil }
        MeltypeConverter.noteKeyStart()
        return decode(selectPredictionFunction(session, Int32(index)))
    }

    /// 確定済みの文字列を読みに戻して変換を始める。読みに戻せなければ consumed が false の結果 (または nil)。
    func reconvert(_ session: UnsafeMutableRawPointer?, text: String) -> SessionResult? {
        guard isCompatible, let reconvertFunction else { return nil }
        MeltypeConverter.noteKeyStart()
        return text.withCString { decode(reconvertFunction(session, $0)) }
    }

    /// 入力欄のアプリ (bundle ID) を本体に伝え、種類を受け取る。取れなければ .general (何も変えない)。
    func setApp(_ session: UnsafeMutableRawPointer?, bundleIdentifier: String?) -> AppKind {
        guard isCompatible, let setAppFunction else { return .general }
        let raw = withOptionalCString(bundleIdentifier) { setAppFunction(session, $0) }
        return AppKind(rawValue: Int(raw)) ?? .general
    }

    /// マウスのクリックなどでキャレットが動いたかもしれないとき。直前の語を確定し直さないようにする。
    func forgetLastCommit(_ session: UnsafeMutableRawPointer?) {
        guard isCompatible else { return }
        forgetLastCommitFunction?(session)
    }

    /// 確定した直後の語を F10 / F6 で直した結果 (toggle) の、入力欄の書き換えを確かめられず飛ばしたとき。本体の変換ボックス・記録・学習を直前に戻す。
    @discardableResult
    func cancelToggle(_ session: UnsafeMutableRawPointer?) -> SessionResult? {
        guard isCompatible, let cancelToggleFunction else { return nil }
        return decode(cancelToggleFunction(session))
    }

    /// 縦の候補一覧 (IMKCandidates) で、いま 1 行目に見えている候補の位置を本体に知らせる。数字キーはここから数える (要件 119)。
    func setCandidateListTop(_ session: UnsafeMutableRawPointer?, _ top: Int) {
        guard isCompatible else { return }
        setCandidateListTopFunction?(session, Int32(clamping: top))
    }

    /// 自前の候補一覧をホイールで回して、見えている 1 行目が top になった (要件 178)。以後の数字キーは、設定「変換直後の数字は入力として打つ」が ON でも、見えている番号で選ぶ。
    func scrollCandidateList(_ session: UnsafeMutableRawPointer?, _ top: Int) {
        guard isCompatible else { return }
        (scrollCandidateListFunction ?? setCandidateListTopFunction)?(session, Int32(clamping: top))
    }

    /// 次のキーで、本体がキャレットの前後の文字を見るか (要件 165)。英数・アプリ別 OFF では見ないので、相手のアプリに問い合わせずに済む。
    /// 本体が古い・合わないときは true (今までどおり読む)。
    func needsSurroundingText(_ session: UnsafeMutableRawPointer?) -> Bool {
        guard isCompatible, let needsSurroundingTextFunction else { return true }
        return needsSurroundingTextFunction(session) != 0
    }

    /// 次のキーで、本体がキャレットの前の長い文字列を使うか (要件 168 の試作。設定が OFF ならいつも false)。
    func wantsLineBefore(_ session: UnsafeMutableRawPointer?) -> Bool {
        guard isCompatible, let wantsLineBeforeFunction else { return false }
        return wantsLineBeforeFunction(session) == 1
    }

    /// 次の handleKey で使う、キャレットの前の長い文字列。読めなければ nil。
    func setLineBefore(_ session: UnsafeMutableRawPointer?, _ text: String?) {
        guard isCompatible, let setLineBeforeFunction else { return }
        withOptionalCString(text) { setLineBeforeFunction(session, $0) }
    }

    /// かなキーが押された。日本語入力のままなら、コードの行でも日本語にする (要件 168 の試作)。
    func preferJapaneseLine(_ session: UnsafeMutableRawPointer?) {
        guard isCompatible else { return }
        preferJapaneseLineFunction?(session)
    }

    func setDirect(_ session: UnsafeMutableRawPointer?, _ direct: Bool) {
        guard isCompatible else { return }
        setDirectFunction?(session, direct ? 1 : 0)
    }

    /// ユーザー辞書に登録する。登録できなければ理由を返し、できたら nil。
    func addUserWord(_ session: UnsafeMutableRawPointer?, reading: String, word: String) -> String? {
        guard isCompatible, let addUserWordFunction else { return "この版では登録に対応していません。" }
        let pointer = reading.withCString { readingPointer in
            word.withCString { addUserWordFunction(session, readingPointer, $0) }
        }
        guard let pointer else { return nil }
        defer { freeFunction?(pointer) }
        return String(cString: pointer)
    }

    /// 入力メニューに出す登録の提案 (読みと語。最大 3 件)。無ければ空。
    func suggestions(_ session: UnsafeMutableRawPointer?) -> [(reading: String, word: String)] {
        guard isCompatible, let pointer = suggestionsFunction?(session) else { return [] }
        defer { freeFunction?(pointer) }
        return Self.parseSuggestions(String(cString: pointer))
    }

    /// meltype_suggestions の文字列 (「読み\t語」を改行でつないだもの) を読む。Tab の無い行は飛ばす。
    static func parseSuggestions(_ text: String) -> [(reading: String, word: String)] {
        text.split(separator: "\n", omittingEmptySubsequences: true)
            .compactMap { (line: Substring) -> (reading: String, word: String)? in
                let parts = line.split(separator: "\t", maxSplits: 1, omittingEmptySubsequences: false)
                return parts.count == 2 ? (String(parts[0]), String(parts[1])) : nil
            }
    }

    /// 提案を受けてユーザー辞書に登録し、提案待ちから消す。登録できなければ理由を返し、できたら nil。
    func acceptSuggestion(_ session: UnsafeMutableRawPointer?, reading: String, word: String) -> String? {
        guard isCompatible, let suggestAcceptFunction else { return "この版では登録に対応していません。" }
        let pointer = reading.withCString { readingPointer in
            word.withCString { suggestAcceptFunction(session, readingPointer, $0) }
        }
        guard let pointer else { return nil }
        defer { freeFunction?(pointer) }
        return String(cString: pointer)
    }

    /// 提案を「登録しない」にする。
    func rejectSuggestion(_ session: UnsafeMutableRawPointer?, reading: String, word: String) {
        guard isCompatible else { return }
        reading.withCString { readingPointer in
            word.withCString { suggestRejectFunction?(session, readingPointer, $0) }
        }
    }

    /// 提案の履歴をすべて消す。
    func clearSuggestions(_ session: UnsafeMutableRawPointer?) {
        guard isCompatible else { return }
        suggestClearFunction?(session)
    }

    /// 提案待ちができた直後の 1 行のヒント (1 日 1 回まで)。出さないときは nil。
    func suggestionHint(_ session: UnsafeMutableRawPointer?) -> String? {
        guard isCompatible, let pointer = suggestHintFunction?(session) else { return nil }
        defer { freeFunction?(pointer) }
        return String(cString: pointer)
    }

    /// 学習データ (変換・登録提案・英語/日本語・英訳・ユーザーモデル) をすべて消す。ユーザー辞書と設定は消さない。全部消せたら true。
    func clearLearning() -> Bool {
        guard isCompatible, let clearLearningFunction else { return false }
        return clearLearningFunction() == 1
    }

    /// 本体がまとめている学習データの保存を、今書く (要件 166)。書くものが無ければすぐ戻る。どのスレッドからでも呼べる。
    func flushLearning() {
        guard isCompatible else { return }
        flushLearningFunction?()
    }

    /// 「変換後も続けて入力できる」が ON か。設定はすべての入力欄で共通 (本体が持つ)。本体が合わないときは false。
    var continueAfterConversion: Bool {
        guard isCompatible, let getContinueAfterConversionFunction else { return false }
        return getContinueAfterConversionFunction() == 1
    }

    /// 「変換後も続けて入力できる」を切り替えて config.json に保存する。すべての入力欄にすぐ反映される。保存できたら true。
    func setContinueAfterConversion(_ on: Bool) -> Bool {
        guard isCompatible, let setContinueAfterConversionFunction else { return false }
        return setContinueAfterConversionFunction(on ? 1 : 0) == 1
    }

    /// 「Shift+Enter で確定して改行」を切り替えられる本体か (古い本体には無い。その場合は入力メニューに出さない)。
    var supportsShiftEnterNewline: Bool {
        isCompatible && getShiftEnterNewlineFunction != nil && setShiftEnterNewlineFunction != nil
    }

    /// 「Shift+Enter で確定して改行」が ON か。設定はすべての入力欄で共通 (本体が持つ)。既定は ON。本体が古い・合わないときも true (従来の動作)。
    var shiftEnterNewline: Bool {
        guard isCompatible, let getShiftEnterNewlineFunction else { return true }
        return getShiftEnterNewlineFunction() == 1
    }

    /// 「Shift+Enter で確定して改行」を切り替えて config.json に保存する。すべての入力欄にすぐ反映される。保存できたら true。
    func setShiftEnterNewline(_ on: Bool) -> Bool {
        guard isCompatible, let setShiftEnterNewlineFunction else { return false }
        return setShiftEnterNewlineFunction(on ? 1 : 0) == 1
    }

    /// 設定の「入力方式」が「かな入力 (JIS)」か。設定は config.json (「Meltype 辞書」の「設定」タブで変える) が持ち、本体が変更を見て読み直す。
    /// 本体が古い・合わないときは false (ローマ字入力。従来の動作)。
    var kanaInput: Bool {
        guard isCompatible, let getKanaInputFunction else { return false }
        return getKanaInputFunction() == 1
    }

    /// 設定の「Zenzai (ニューラル変換、実験的)」が ON か。設定は config.json (「Meltype 辞書」の「設定」タブで変える) が持ち、本体が変更を見て読み直す。
    /// 既定は OFF。本体が古い・合わないときも false (今までの変換)。
    var zenzaiEnabled: Bool {
        guard isCompatible, let getZenzaiFunction else { return false }
        return getZenzaiFunction() == 1
    }

    /// Zenzai のモデルが今使えるかを、本体に知らせる (要件 195)。使えないあいだは、設定が ON でも、本体は OFF と同じに変換する。
    func setZenzaiAvailable(_ available: Bool) {
        guard isCompatible else { return }
        _ = setZenzaiAvailableFunction?(available ? 1 : 0)
    }

    /// 軽いモデルを使うかを、本体に知らせる (要件 201)。使うあいだは、設定の Zenzai が OFF でも、本体は前後の文脈を渡す。
    func setLightModelActive(_ active: Bool) {
        guard isCompatible else { return }
        _ = setLightModelActiveFunction?(active ? 1 : 0)
    }

    /// 「学習を一時停止」を切り替えられる本体か (古い本体には無い)。
    var supportsLearningPause: Bool { isCompatible && getLearningPausedFunction != nil && setLearningPausedFunction != nil }

    /// 学習を一時停止しているか (要件 164)。すべての入力欄で共通。ファイルには残らず、IME を起動し直すと false に戻る。
    var learningPaused: Bool {
        guard supportsLearningPause, let getLearningPausedFunction else { return false }
        return getLearningPausedFunction() == 1
    }

    /// 学習を一時停止する / 戻す。変換エンジン (azooKey) の学習も本体の確定処理から呼ばれるので、これだけで止まる。
    func setLearningPaused(_ on: Bool) {
        guard supportsLearningPause else { return }
        _ = setLearningPausedFunction?(on ? 1 : 0)
    }

    /// 設定の「候補の意味を表示」(ShowCandidateMeanings) が ON か。config.json を読むので、メインスレッドでは呼ばない。
    /// 読めない・項目が無いときは本体の既定 (ON) と同じ true。
    var showCandidateMeanings: Bool {
        guard isCompatible, let settingsGetFunction, let pointer = settingsGetFunction() else { return true }
        defer { freeFunction?(pointer) }
        return Self.showCandidateMeanings(settingsJson: String(cString: pointer))
    }

    /// meltype_settings_get の JSON から ShowCandidateMeanings の値を読む。読めない・項目が無いときは本体の既定 (ON) と同じ true。
    static func showCandidateMeanings(settingsJson: String) -> Bool {
        guard let object = try? JSONSerialization.jsonObject(with: Data(settingsJson.utf8)) as? [String: Any],
              let items = object["items"] as? [[String: Any]],
              let item = items.first(where: { $0["key"] as? String == "ShowCandidateMeanings" }),
              let value = item["value"] as? Bool else { return true }
        return value
    }

    /// 設定の Zenzai を切り替えて config.json に保存する (モデルの取得に失敗したとき、OFF に戻すのに使う)。保存できたら true。
    func setZenzaiEnabled(_ on: Bool) -> Bool {
        guard isCompatible, let settingsSetFunction else { return false }
        let reason = "Zenzai".withCString { key in (on ? "true" : "false").withCString { settingsSetFunction(key, $0) } }
        guard let reason else { return true }
        freeFunction?(reason)
        return false
    }

    /// 設定の値を 1 つ読む (meltype_settings_get の JSON から)。取れなければ nil。書き込みはしない。
    func settingValue(key: String) -> Any? {
        guard isCompatible, let settingsGetFunction, let pointer = settingsGetFunction() else { return nil }
        defer { freeFunction?(pointer) }
        guard let object = try? JSONSerialization.jsonObject(with: Data(String(cString: pointer).utf8)) as? [String: Any],
              let items = object["items"] as? [[String: Any]] else { return nil }
        return items.first { $0["key"] as? String == key }?["value"]
    }

    /// 専門用語集の分野の一覧 (ID・名称・語数・有効か)。設定はすべての入力欄で共通 (本体が持つ)。取れなければ空。
    var termDomains: [TermDomain] {
        guard isCompatible, let pointer = termDomainsFunction?() else { return [] }
        defer { freeFunction?(pointer) }
        return Self.parseTermDomains(String(cString: pointer))
    }

    /// meltype_term_domains の文字列 (1 行 = ID・名称・語数・有効か・自作か を Tab で区切ったもの) を読む。
    static func parseTermDomains(_ text: String) -> [TermDomain] {
        text.split(separator: "\n", omittingEmptySubsequences: true)
            .compactMap { (line: Substring) -> TermDomain? in
                let parts = line.split(separator: "\t", omittingEmptySubsequences: false)
                // 5 つ目の欄 (自作なら 1) は、このメニューでは使わない。欄が増えても読めるよう、4 つ以上あればよい。
                guard parts.count >= 4, let count = Int(parts[2]) else { return nil }
                return TermDomain(id: String(parts[0]), name: String(parts[1]), count: count, enabled: parts[3] == "1")
            }
    }

    /// 専門用語集の分野を有効/無効にして config.json に保存する。すべての入力欄にすぐ反映される。保存できたら true。
    func setTermDomain(_ id: String, enabled: Bool) -> Bool {
        guard isCompatible, let setTermDomainFunction else { return false }
        return id.withCString { setTermDomainFunction($0, enabled ? 1 : 0) } == 1
    }

    /// GitHub の最新 Release の JSON を本体で判定する (通信は Swift 側)。更新してよい新しい版があれば、その情報。無い・不正なら nil。
    /// 本体の関数は文字列を判定するだけでセッションを使わないので、任意のスレッドから呼べる。
    /// 本体 (meltype_update_evaluate) が返す改行区切りテキストから UpdateOffer を組み立てる純粋パーサー。
    static func parseUpdateOffer(_ text: String) -> UpdateOffer? {
        let lines = text.split(separator: "\n", omittingEmptySubsequences: false).map(String.init)
        guard lines.count >= 5, let size = Int64(lines[3]), let url = URL(string: lines[1]), let releaseUrl = URL(string: lines[4]) else { return nil }
        let summary = lines.count > 5 ? lines.dropFirst(5).joined(separator: "\n") : ""
        return UpdateOffer(version: lines[0], downloadUrl: url, sha256: lines[2], size: size, releaseUrl: releaseUrl, summary: summary)
    }

    func evaluateUpdate(releaseJson: String, currentVersion: String) -> UpdateOffer? {
        guard isCompatible, let updateEvaluateFunction else { return nil }
        let pointer = releaseJson.withCString { json in
            currentVersion.withCString { updateEvaluateFunction(json, $0) }
        }
        guard let pointer else { return nil }
        defer { freeFunction?(pointer) }
        return Self.parseUpdateOffer(String(cString: pointer))
    }

    /// 設定・学習データ・ユーザー辞書の保存場所。
    var dataDirectory: String? {
        guard let pointer = dataDirectoryFunction?() else { return nil }
        defer { freeFunction?(pointer) }
        return String(cString: pointer)
    }

    /// 不具合報告を開く URL (OS・版・実行環境を入れたもの)。
    var reportUrl: URL? {
        guard let pointer = "Mac".withCString({ reportUrlFunction?($0) }) else { return nil }
        defer { freeFunction?(pointer) }
        return URL(string: String(cString: pointer))
    }

    private func decode(_ pointer: UnsafeMutablePointer<CChar>?) -> SessionResult? {
        guard let pointer else { return nil }
        defer { freeFunction?(pointer) }
        let json = Data(bytes: pointer, count: strlen(pointer))
        do {
            return try Self.decodeResult(json)
        } catch {
            NSLog("Meltype: 結果を読めませんでした: %@", String(describing: error))
            return nil
        }
    }

    /// 結果を読む decoder。1 キーごとに作り直さない (設定は既定のまま変えない)。
    private static let resultDecoder = JSONDecoder()

    /// 本体の結果の JSON (SessionResult.ToJson) を読む。形が合わなければ投げる。
    static func decodeResult(_ json: Data) throws -> SessionResult {
        try resultDecoder.decode(SessionResult.self, from: json)
    }

    private func withOptionalCString<R>(_ text: String?, _ body: (UnsafePointer<CChar>?) -> R) -> R {
        guard let text else { return body(nil) }
        return text.withCString { body($0) }
    }
}
