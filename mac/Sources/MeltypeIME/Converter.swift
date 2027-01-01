// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation
import KanaKanjiConverterModuleWithDefaultDictionary

/// azooKey の変換エンジン (AzooKeyKanaKanjiConverter) で、ひらがなを漢字かな混じりに変換する。
/// azooKey の API が変わったときは、このファイルだけ直せばよいようにしてある。
final class MeltypeConverter {
    static let shared = measurementShared ?? MeltypeConverter()
    /// 計測だけ (要件 060 の `--product-eval`): `shared` を初めて使う前に入れると、そちらを `shared` にする (一時フォルダーの学習・Zenzai ON)。
    /// 製品の経路 (IME) は入れない (nil のまま) ので、`shared` は今までどおり `MeltypeConverter()`。
    static var measurementShared: MeltypeConverter?

    // 同梱の辞書 (KanaKanjiConverterModuleWithDefaultDictionary) を使う変換エンジン。
    // azooKey の withDefaultDictionary() は辞書を Bundle.module で探すが、Bundle.module は Meltype.app の直下か
    // ビルドしたマシンのフォルダーしか見ない。辞書のバンドルは Contents/Resources に入れているので、見つからずに落ちていた (#26)。
    // (Meltype.app の直下には置けない: 署名が通らない)。なので、辞書の場所をこちらで渡す。
    private let converter: KanaKanjiConverter
    /// Zenzai を使わない (.off) 基本の変換オプション。Zenzai を使うときは、要求ごとに zenzaiMode (左文脈を含む) だけ差し替えた複製を使う (requestCandidates)。
    private let options: ConvertRequestOptions

    /// 直近の予測候補 (語 → azooKey の候補)。予測の Delete で、azooKey の学習から消すのに使う。
    private var predictionCandidates: [String: Candidate] = [:]

    /// true のとき、変換のたびに azooKey の組版 (stopComposition) を終えず、差分変換 (kana2lattice_changed / no_change) を使う。
    /// 毎回 stopComposition すると、1 キーごとに読み全体を全計算してしまう (false は従来の動き。ベンチの比較用)。
    private let incremental: Bool

    /// azooKey のセッション (読みの系列ごとに previousInputData・lattice・予測キャッシュが独立する)。
    /// Meltype の Core は 1 キーのうちに、(1) 予測 (読み全体) → (2) ライブ変換 (読み全体の最後の区切り) →
    /// (3) 文節ごとの候補作成 (最後の文節の読み) と、読みの違う要求を続けて出す。1 つのセッションで受けると、(3) が前回の入力を上書きして
    /// 次のキーの (1) の差分が効かない。なので、要求の読みと共通接頭辞が最も長い前回の読みを持つセッションに振り分け、系列ごとに 1 文字ずつ伸ばす。
    private struct Slot {
        let id: KanaKanjiConverter.ConversionSessionID
        var lastReading = ""
        var used = 0
    }
    private var slots: [Slot] = []
    /// 予測変換 (`predictions(for:)`) 専用のセッション。常に Zenzai OFF の要求だけを受けるため、
    /// Zenzai の lattice が混入せず (要件 061)、本変換用スロット (`slots`) の差分変換キャッシュも圧迫しない。
    private var predictionSlot: KanaKanjiConverter.ConversionSessionID?
    private var useClock = 0
    private static let sessionCount = 3

    /// 同梱の辞書のバンドル (Contents/Resources に入れている) の中のフォルダー。
    static func resource(_ name: String) -> URL {
        let bundleName = "AzooKeyKanaKanjiConverter_KanaKanjiConverterModuleWithDefaultDictionary.bundle"
        let url = (Bundle.main.resourceURL ?? Bundle.main.bundleURL).appendingPathComponent(bundleName, isDirectory: true)
        return (Bundle(url: url)?.resourceURL ?? url).appendingPathComponent(name, isDirectory: true)
    }

    /// 絵文字の辞書 (azooKey の withDefaultEmojiDictionary() と同じ選び方。こちらも Bundle.module を使わない)。
    static func emojiDictionary() -> URL {
        let directory = resource("EmojiDictionary")
        if #available(macOS 15.3, *) { return directory.appendingPathComponent("emoji_all_E16.0.txt", isDirectory: false) }
        if #available(macOS 14.4, *) { return directory.appendingPathComponent("emoji_all_E15.1.txt", isDirectory: false) }
        return directory.appendingPathComponent("emoji_all_E15.0.txt", isDirectory: false)
    }

    /// azooKey の学習データ・ユーザー辞書の既定の置き場所 (学習は確定のたびに learn で書き、再起動しても残る)。
    private static var defaultMemoryDirectory: URL {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Meltype/azooKey", isDirectory: true)
    }

    private convenience init() {
        self.init(dictionaryURL: MeltypeConverter.resource("Dictionary"), emojiDictionaryURL: MeltypeConverter.emojiDictionary(),
                  memoryDirectory: MeltypeConverter.defaultMemoryDirectory, incremental: true,
                  zenzai: ZenzaiModel.shared, zenzaiEnabled: { NativeCore.shared.zenzaiEnabled }, light: ZenzaiLightModel.shared)
    }

    /// Zenzai (ニューラル変換) のモデルの管理と、設定が ON か。zenzai が nil なら、常に使わない (ベンチなど)。
    private let zenzai: ZenzaiModel?
    private let zenzaiEnabled: () -> Bool
    /// Zenzai を使わないときに使う、同梱の軽いモデル (要件 201)。nil なら使わない。
    private let light: ZenzaiLightModel?

    /// Zenzai の推論の上限。実験 (docs/ZENZAI_EXPERIMENT_2026-10.md) で 3 で頭打ち (5 でも増えない) だった。
    private static let zenzaiInferenceLimit = 3
    /// 読み込みずみのモデル (最初の 1 回は読み込みを含むので、遅さに数えない)。モデルが替わったら、また最初から。
    private var warmedWeight: URL?
    private var zenzaiWarmedUp: Bool { warmedWeight != nil && warmedWeight == neuralWeight }
    /// 利用者の操作 (キー・候補のクリックなど) の番号。操作ごとに NativeCore が進める。1 回の操作の中の変換の時間を合わせて数えるために使う (要件 164)。
    /// 番号だけを static に置くのは、ここを触っても変換エンジン (shared) を作らないようにするため。メインスレッドだけ。
    private(set) static var keySerial = 0
    static func noteKeyStart() {
        keySerial &+= 1
        // 本体がキーを処理する前に、軽いモデルを使うかを合わせる (設定の ON / OFF や、Zenzai の休みで変わる。要件 201)
        ZenzaiLightModel.shared.refresh()
        noteInput()
    }
    /// 最後にキーを押した・操作した時刻 (要件 195)。英数モードのキーや候補の移動のように、変換を頼まない操作も含む。文字は残さない。
    private static var lastInputAt = Date.distantPast
    static func noteInput() { lastInputAt = Date() }
    /// 遅い変換が続いたら、しばらく休ませる (要件 164)。
    private var zenzaiOverload = ZenzaiOverloadGuard()

    /// 辞書・学習データの場所と、差分変換を使うかを指定して作る (ベンチが従来・新の 2 つを比べるのに使う。通常は shared)。
    init(dictionaryURL: URL, emojiDictionaryURL: URL, memoryDirectory directory: URL, incremental: Bool,
         zenzai: ZenzaiModel? = nil, zenzaiEnabled: @escaping () -> Bool = { false }, light: ZenzaiLightModel? = nil) {
        self.light = light
        self.zenzai = zenzai
        self.zenzaiEnabled = zenzaiEnabled
        self.incremental = incremental
        let engine = KanaKanjiConverter(dicdataStore: DicdataStore(dictionaryURL: dictionaryURL))
        converter = engine
        if incremental {
            slots = (0..<MeltypeConverter.sessionCount).map { _ in Slot(id: engine.createSession()) }
            predictionSlot = engine.createSession()
        }
        // 学習データには打った語が入るので、本人だけが読める権限 (0700) にする。前の版が 0755 で作ったフォルダーも直す。
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        try? FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: directory.path)
        options = ConvertRequestOptions(
            requireJapanesePrediction: .disabled,
            requireEnglishPrediction: .disabled,
            keyboardLanguage: .ja_JP,
            learningType: .inputAndOutput,
            memoryDirectoryURL: directory,
            sharedContainerURL: directory,
            textReplacer: TextReplacer(emojiDataProvider: { emojiDictionaryURL }),
            specialCandidateProviders: KanaKanjiConverter.defaultSpecialCandidateProviders,
            metadata: .init(versionString: "Meltype 1.6.0")
        )
    }

    /// 直近に変換した読み → 候補。確定した文字列に対応する Candidate を、学習のときに取り出すために覚えておく。
    private var recentCandidates: [String: [Candidate]] = [:]
    /// recentCandidates に入れた順 (古いものから捨てる)。
    private var recentOrder: [String] = []
    private static let recentLimit = 10

    private func remember(_ candidates: [Candidate], for reading: String) {
        if recentCandidates[reading] == nil {
            recentOrder.append(reading)
            if recentOrder.count > MeltypeConverter.recentLimit {
                recentCandidates.removeValue(forKey: recentOrder.removeFirst())
            }
        }
        recentCandidates[reading] = candidates
    }

    /// 直近に変換した読み → 変換結果。同じ読みを続けて変換するとき (文脈付きと文脈なしで同じ読みを 2 度渡す、変換のあとの候補の一覧など)
    /// に azooKey を呼び直さない。azooKey の変換は読みの長さに比例して時間がかかるので、同じ読みの 2 度目を省く。
    /// 学習 (updateLearningData) や学習の消去で結果が変わるので、そのときは捨てる。
    private var resultCache: [String: [Candidate]] = [:]
    private var resultCacheOrder: [String] = []
    private static let resultCacheLimit = 16

    /// 直近の予測結果のキャッシュ (同じ読みへ Backspace で戻ったときや繰り返し入力で azooKey / Zenzai を呼び直さない)。
    /// 学習・忘却・リセットで結果が変わるので、そのときは捨てる。
    private var predictionCache: [String: (list: [String], candidates: [String: Candidate])] = [:]
    private var predictionCacheOrder: [String] = []
    private static let predictionCacheLimit = 16

    private func clearCaches() {
        resultCache.removeAll()
        resultCacheOrder.removeAll()
        predictionCache.removeAll()
        predictionCacheOrder.removeAll()
    }

    /// ひらがな全体に対する変換結果 (入力をすべて使ったものだけ、よい順)。
    /// Zenzai を使うときは、結果が左文脈で変わるので、左文脈もキャッシュの鍵に入れる (同じ読みを文脈ありとなしで続けて変換して、
    /// 2 度目が 1 度目の結果に当たらないように)。Zenzai を使わないときの鍵は、今までどおり読みだけ。
    private func results(for hiragana: String, context: String? = nil, rightContext: String? = nil) -> [Candidate] {
        let leftContext = neuralWeight == nil ? nil : (context ?? "")
        // 軽いモデルの答えを、Zenzai の答えと取り違えない (要件 201)
        let zenzaiAnswers = zenzaiActive   // この要求のあいだに Zenzai が休みに入っても、変えない
        let mark = zenzaiAnswers ? "Z\u{1}" : "L\u{1}"
        var key = leftContext.map { mark + $0 + "\u{1}" + hiragana } ?? hiragana
        // 右文脈 (要件 051) があるときだけ、鍵に足す。無いとき (文の最後に打つとき) の鍵は今までどおり
        if leftContext != nil, let right = rightContext, !right.isEmpty { key += "\u{1}R" + right }
        if let cached = resultCache[key] {
            remember(cached, for: hiragana)
            return cached
        }
        var filtered = rawMainResults(for: hiragana, context: context, rightContext: rightContext)
        if leftContext != nil, !zenzaiAnswers {
            filtered = Self.preferringKatakana(filtered)
            remember(filtered, for: hiragana)   // 確定したときに、作り替えた候補も学習できるように
        }
        store(filtered, key: key)
        return filtered
    }

    /// 軽いモデル (要件 201) が英字で答えるが、ふつうはカタカナで書く語。確かめた語だけを入れる (https・pixiv のように、小文字の英字が正しい語もある)。
    private static let writtenInKatakana: Set<String> = ["note"]

    /// 第一候補の writtenInKatakana の語をカタカナにし、英字のほうは 2 番目に残す (のーとにかく → ノートに書く、noteに書く)。利用者が選んで学習した語・登録した語は変えない。
    static func preferringKatakana(_ results: [Candidate]) -> [Candidate] {
        guard let first = results.first else { return results }
        var changed = first
        for (index, element) in first.data.enumerated()
        where writtenInKatakana.contains(element.word) && element.metadata.isDisjoint(with: [.isLearned, .isFromUserDictionary]) {
            changed.data[index].word = element.ruby
        }
        changed.text = changed.data.map(\.word).joined()
        guard changed.data != first.data, first.data.map(\.word).joined() == first.text else { return results }
        let same = results.first { $0.text == changed.text }
        return [same ?? changed] + results.filter { $0.text != changed.text }
    }

    private func store(_ results: [Candidate], key: String) {
        if resultCache.updateValue(results, forKey: key) != nil { return }
        resultCacheOrder.append(key)
        if resultCacheOrder.count > MeltypeConverter.resultCacheLimit {
            resultCache.removeValue(forKey: resultCacheOrder.removeFirst())
        }
    }

    /// 予測の要求の答えに入っているふつうの変換結果を、同じ読みのライブ変換に使い回すか (要件 167)。計測が、使い回さない動きと比べるときだけ false にする。
    var sharesPredictionResults = true
    /// 使い回す読みの長さの下限 (Core がライブ変換を始める長さと同じ)。
    private static let sharedReadingLength = 4

    /// Zenzai の推論の始まりと終わりを、連携のブリッジへ伝える (文字は渡さない)。
    var onZenzaiInferring: ((Bool) -> Void)?

    /// Zenzai を、今の要求に使うか: 設定が ON で、モデルが準備でき、このプロセスで止められていない。
    var zenzaiActive: Bool {
        guard let zenzai, zenzai.isUsable else { return false }
        return zenzaiEnabled()
    }

    /// 今の要求に使うモデル: Zenzai を使うならそのモデル、使わないなら軽いモデル (要件 201)。どちらも使えなければ nil (モデルなしの変換)。
    private var neuralWeight: URL? {
        if zenzaiActive { return zenzai?.activeWeightURL }
        guard let light, light.isActive else { return nil }
        return light.url
    }

    /// azooKey に変換を要求する。Zenzai を使うときは、この要求の左文脈を入れたオプションにする (context が空なら左文脈なし)。
    /// ConvertRequestOptions は値型で、複製は軽い (重いのは辞書や学習データの参照ではなく、Zenzai のモデルを読む最初の 1 回だけ)。
    /// prediction が true なら、予測も要求する (通常の変換結果が変わらないよう、予測は予測変換のときだけ .manualMix で要求する)。
    private func requestCandidates(_ composing: ComposingText, reading: String, context: String?, rightContext: String? = nil, prediction: Bool = false) -> ConversionResult {
        var request = options
        lastRequestAt = Date()
        if prediction {
            request.requireJapanesePrediction = .manualMix
            // 予測変換は常に Zenzai OFF とし、専用のセッション (predictionSlot) で実行する。
            // Zenzai の lattice が predictionSlot に入らないため要件 061 のクラッシュが構造上起きず、
            // 本変換の精度に影響せずに毎キーの予測変換を高速化できる。
            return inPredictionSession { converter.requestCandidates(composing, options: request) }
        }
        // 要件 061: Zenzai を使う / 使わないが前の要求 (どのスロットでも) と違えば、要求の前に全部のスロットの組版を捨てる。
        // azooKey は Zenzai の変換で作った lattice を session に残し、次の Zenzai なしの要求で入力が同じだと、
        // 差分変換 (kana2lattice_no_change) がそれを読んで落ちる (docs/CONVERTER_CRASH_2026-11-30.md)。
        // 遅さの安全弁・設定の OFF / ON・モデルの状態の変化のどれで変わっても効く。プロセスで初めての要求 (前が無い) では捨てない。
        // 途中でモデルが替わったとき (前の版のモデル → 取得した今の版。要件 195) も、同じように捨てる。
        let weight = neuralWeight
        if let previous = lastRequestWeight, previous != weight {
            endComposition()
            if previous != nil, weight != nil { clearCaches() }
        }
        lastRequestWeight = .some(weight)
        guard let weight else {
            return inSession(for: reading) { converter.requestCandidates(composing, options: request) }
        }
        request.zenzaiMode = zenzaiMode(weight: weight, context: context, rightContext: rightContext)
        // 終わりの知らせは、この要求のあとで Zenzai が休みに入っても必ず送る
        let inferring = zenzaiActive
        if inferring { onZenzaiInferring?(true) }
        defer { if inferring { onZenzaiInferring?(false) } }
        let start = Date()
        let result = inSession(for: reading) { converter.requestCandidates(composing, options: request) }
        noteZenzaiRequest(from: start, weight: weight)
        return result
    }

    /// 計測だけで使う、Zenzai の `requestRichCandidates` (要件 057 の追加計測)。`--convert-eval --rich-candidates` が入れる。
    /// 製品の経路 (IME) は入れない (false のまま) ので、製品の変換は今までどおり `requestRichCandidates: false`。
    var measurementRichCandidates = false

    /// Zenzai の設定。personalizationMode は既定値が無いので明記する。profile も空 (個人の情報は渡さない)。
    /// rightContext はキャレットの後ろの文字 (要件 051。Core が広い文脈 ON のときだけ渡す)。azooKey は右文脈が空ならプロンプトに何も足さないので、nil・空は今までと同じ要求になる。
    private func zenzaiMode(weight: URL, context: String?, rightContext: String? = nil) -> ConvertRequestOptions.ZenzaiMode {
        .on(weight: weight, inferenceLimit: Self.zenzaiInferenceLimit, requestRichCandidates: measurementRichCandidates,
            personalizationMode: nil, versionDependentMode: .v3(.init(profile: "", leftSideContext: context ?? "",
                                                                      rightSideContext: rightContext ?? "")))
    }

    /// 前の azooKey への要求で使った Zenzai のモデル (要件 061)。使わなかったら .some(nil)、まだ要求していなければ nil。
    private var lastRequestWeight: URL??

    /// 直近の変換要求の時刻 (Zenzai の先読みが、入力中を避けるのに使う)。
    private var lastRequestAt = Date.distantPast
    /// 先読みは、最後の変換要求からこの時間 (秒) 以上たっているときだけ (入力の無いとき)。
    private static let zenzaiIdleSeconds = 1.5

    /// 起動のあと、まだ 1 回も変換していなければ、辞書を読む最初の 1 回を先に済ませる (要件 167)。変換エンジンは最初の変換で辞書を読むので、
    /// そのままだと最初のキーが待つ。1 回でも変換の要求が来ていれば何もしない (打っている途中の組版に触らない)。
    /// Zenzai の設定に関係なく、Zenzai なしの要求だけをする (Zenzai の lattice を作らない。要件 061)。メインスレッドから呼ぶ。
    func warmUpIfUnused() {
        guard lastRequestAt == .distantPast else { return }
        _ = predictions(for: "あ")
        endComposition()
        clearCaches()
        predictionCandidates.removeAll()
        // 利用者の変換ではないので、Zenzai の先読み (最後の要求から間が空くのを待つ) を遅らせない
        lastRequestAt = .distantPast
    }

    /// Zenzai の準備ができたあと、モデルの読み込み (数百 ms〜数秒、最初の 1 回) を、入力の無いときに先に済ませる。
    /// 読み込みはメインスレッドで起きる (KanaKanjiConverter はスレッドセーフではない) ので、最初のキーの変換で起きると、そのキーが待たされる。
    /// 1 回だけ、最後の変換から zenzaiIdleSeconds 以上あいているときに、ほかのセッションに触れない既定のセッションで 1 語を要求する。
    /// 先読みの要求も noteZenzaiRequest を通るので、読み込めなかったときは同じ安全弁 (このプロセスでは使わない) が働く。
    func warmUpZenzaiIfIdle() {
        guard !zenzaiWarmedUp, let weight = neuralWeight,
              Date().timeIntervalSince(lastRequestAt) >= Self.zenzaiIdleSeconds else { return }
        let start = Date()
        requestOutsideSessions("あ", weight: weight)
        noteZenzaiRequest(from: start, weight: weight)
    }

    /// 既定のセッション (入力には使わない) で、Zenzai ありの変換を 1 回する。
    private func requestOutsideSessions(_ reading: String, weight: URL) {
        var composing = ComposingText()
        composing.insertAtCursorPosition(reading, inputStyle: .direct)
        var request = options
        request.zenzaiMode = zenzaiMode(weight: weight, context: nil)
        _ = converter.requestCandidates(composing, options: request)
        converter.stopComposition()
    }

    /// 新しく入れた人の、速さの確認 (要件 195)。設定が OFF でも、決めた文を 1 つ、Zenzai ありで変換して、かかった時間 (ミリ秒) を返す。
    /// 打っている途中 (最後の変換・操作から間が無い)・モデルが使えないときは、何もせず nil。遅さの安全弁には数えない。
    func measureZenzaiIfIdle(_ reading: String) -> Double? {
        guard let zenzai, zenzai.isUsable,
              Date().timeIntervalSince(max(lastRequestAt, Self.lastInputAt)) >= Self.zenzaiIdleSeconds else { return nil }
        // azooKey は、同じ文の推論の結果を覚えていて、2 回目は推論せずに答える。覚えたままだと、試し直しで遅い Mac が速く見える
        converter.purgeZenzaiMemoizationCache()
        let weight = zenzai.activeWeightURL
        let start = Date()
        requestOutsideSessions(reading, weight: weight)
        let seconds = Date().timeIntervalSince(start)
        guard !suspendIfLoadFailed(zenzai) else { return nil }
        warmedWeight = weight
        return seconds * 1000
    }

    /// 遅さで休んでいる Zenzai を、待たずに戻す (入力メニューから)。利用者が選んだので、休む長さの段も最初からにする。
    /// 読み込めなかったとき・休んでいないときは何もしない (false)。戻したあとの最初の要求は、requestCandidates が組版を捨ててから出す (要件 061)。
    @discardableResult
    func resumeZenzaiNow() -> Bool {
        guard let zenzai, zenzai.resumeFromSlow() else { return false }
        zenzaiOverload = ZenzaiOverloadGuard()
        return true
    }

    /// Zenzai を使った 1 回の要求の安全弁。モデルを読み込めなかったとき (azooKey は黙って Zenzai なしの変換に落ちる) は、このプロセスでは
    /// Zenzai を使わない (IME を起動し直すと戻る)。1 キーの変換が遅いことが続いたときは、しばらく休ませて自動で戻す (要件 164)。
    private func noteZenzaiRequest(from start: Date, weight: URL) {
        if let light, weight == light.url {
            noteLightRequest(light, seconds: Date().timeIntervalSince(start), weight: weight)
            return
        }
        guard let zenzai else { return }
        let seconds = Date().timeIntervalSince(start)
        // 読み込みに失敗すると、azooKey は zenzStatus に理由を足す ("load <URL>    <理由>")。成功のときは足さない。
        // これは azooKey の内部の文字列 (空白 4 つ) に頼った判定で、公開された API ではない。
        // azooKey の版 (Package.swift の revision) を上げたときは、azooKey の KanaKanjiConverter.swift の zenzStatus の組み立て ("load <URL>    <理由>" の行) を見て、今も合うか確かめること。
        if suspendIfLoadFailed(zenzai) { return }
        // 最初の 1 回はモデルの読み込み (数百 ms〜数秒、1 回だけ) を含むので、遅さの数には入れない
        guard zenzaiWarmedUp else {
            warmedWeight = zenzai.activeWeightURL
            return
        }
        if let pause = zenzaiOverload.note(key: Self.keySerial, seconds: seconds) {
            zenzai.suspend(reason: "変換が遅いため一時的に OFF", resumeAfter: pause)
            if zenzaiOverload.isHopeless { zenzai.whenTooSlow?() }
        }
    }

    /// 軽いモデルの安全弁 (要件 201)。読み込めなければ、このプロセスでは使わない。遅いキーが続いたら休ませ、長い休みが続いたら、もう使わない。
    private func noteLightRequest(_ light: ZenzaiLightModel, seconds: TimeInterval, weight: URL) {
        if converter.zenzStatus.contains("    ") {
            light.stop(reason: "モデルを読み込めない")
            return
        }
        guard warmedWeight == weight else {
            warmedWeight = weight
            return
        }
        guard let pause = light.overload.note(key: Self.keySerial, seconds: seconds) else { return }
        light.overload.isHopeless ? light.stop(reason: "変換が遅い") : light.rest(for: pause)
    }

    private func suspendIfLoadFailed(_ zenzai: ZenzaiModel) -> Bool {
        guard converter.zenzStatus.contains("    ") else { return false }
        zenzai.suspend(reason: "モデルを読み込めなかったため一時的に OFF", loadFailed: true)
        return true
    }

    /// 予測変換専用のセッションで body を実行する。従来モードは既定セッションで実行し都度 stopComposition する。
    private func inPredictionSession<T>(_ body: () -> T) -> T {
        guard incremental, let slot = predictionSlot else {
            defer { converter.stopComposition() }
            return body()
        }
        do {
            return try converter.withSession(slot, operation: body)
        } catch {
            return body()
        }
    }

    /// 要求の読みに合うセッションを選んで body を実行する。読みの共通接頭辞が最長のセッション (同点は最近使った方)、
    /// 共通接頭辞が無ければ空のセッション、無ければ最も古く使ったセッション。従来モードは既定セッションで body を実行する。
    private func inSession<T>(for reading: String, _ body: () -> T) -> T {
        guard incremental else {
            defer { converter.stopComposition() }
            return body()
        }
        let target = Array(reading)
        // 直前に使ったスロットの読みの真の接頭辞 (短くて先頭が同じ) が来たら、そのスロットは避ける。
        // 同じキーの中で、読み全体の変換のあとに先頭の文節の変換が来ると、読み全体のスロットが短い読みで上書きされ、
        // 次のキーの予測で後ろ半分を計算し直すことになる。Backspace は直前に使ったのが文節のスロットなので、読み全体のスロットがそのまま選ばれる。
        let latest = slots.indices.max(by: { slots[$0].used < slots[$1].used })!
        let latestReading = Array(slots[latest].lastReading)
        let avoid: Int? = slots[latest].used > 0 && target.count < latestReading.count && Array(latestReading[0..<target.count]) == target ? latest : nil
        var best = -1
        var bestPrefix = -1
        for (index, slot) in slots.enumerated() where index != avoid {
            var common = 0
            for (a, b) in zip(target, slot.lastReading) { if a == b { common += 1 } else { break } }
            if common > bestPrefix || (common == bestPrefix && slot.used > slots[best].used) { best = index; bestPrefix = common }
        }
        if bestPrefix == 0 {
            let others = slots.indices.filter { $0 != avoid }
            best = others.first(where: { slots[$0].lastReading.isEmpty }) ?? others.min(by: { slots[$0].used < slots[$1].used })!
        }
        useClock += 1
        slots[best].lastReading = reading
        slots[best].used = useClock
        // withSession が投げるのは未知のセッションのときだけ (起きない)。そのときは既定セッションで実行する。
        do {
            return try converter.withSession(slots[best].id, operation: body)
        } catch {
            return body()
        }
    }

    /// キャッシュ (resultCache) を通さずに azooKey を呼んだ、入力をすべて使った変換結果 (よい順)。
    func rawMainResults(for hiragana: String, context: String? = nil, rightContext: String? = nil) -> [Candidate] {
        var composing = ComposingText()
        composing.insertAtCursorPosition(hiragana, inputStyle: .direct)
        let results = requestCandidates(composing, reading: hiragana, context: context, rightContext: rightContext)
        let filtered = Self.wholeResults(results, count: hiragana.count)
        remember(filtered, for: hiragana)
        return filtered
    }

    /// 入力 (ひらがな) をすべて使った候補だけ (.direct で入れたので、入力の文字数 = ひらがなの文字数)
    private static func wholeResults(_ results: ConversionResult, count: Int) -> [Candidate] {
        results.mainResults.filter { $0.composingCount == .inputCount(count) || $0.composingCount == .surfaceCount(count) }
    }

    /// azooKey の学習データ (メモリ上と学習のファイル) をすべて消す (メインスレッドから呼ぶ)。azooKey 側のユーザー辞書は消さない。
    func resetLearning() {
        converter.resetMemory()
        endComposition()
        clearCaches()
        predictionCandidates.removeAll()
        recentCandidates.removeAll()
        recentOrder.removeAll()
    }

    /// 確定した文節を azooKey に学習させる (メインスレッドから呼ぶ。KanaKanjiConverter はスレッドセーフではない)。
    /// キャッシュに一致する Candidate が無い文節 (ユーザー辞書など azooKey の候補以外から選んだもの) は飛ばす。
    func learn(context: String?, clauses: [(reading: String, text: String)]) {
        var learned = false
        for clause in clauses {
            // 文節ごとの読みで変換した候補が残っていなければ、文全体の候補は文節の単位が違うので使えない。
            guard let candidate = recentCandidates[clause.reading]?.first(where: { $0.text == clause.text }) else { continue }
            converter.updateLearningData(candidate)
            learned = true
        }
        // commitUpdateLearningData を呼ぶまで保存されない。
        if learned {
            converter.commitUpdateLearningData()
            // 学習で候補の並びが変わるので、覚えていた変換・予測結果は捨てる。
            clearCaches()
        }
        // 学習で辞書側の重みが変わるので、覚えていた lattice も捨てる (直前の endComposition のあとなので通常は空)。
        endComposition()
    }

    /// 計測だけ (要件 061): 組版を捨てた回数 (`endComposition` を呼んだ回数)。数えるだけで、動きは変えない。`--product-eval` が出す。
    private(set) var measurementEndCompositionCount = 0

    /// azooKey の組版の状態 (すべてのセッションの前回の入力と lattice) を捨てる。次の変換は全計算から始まる。
    /// 変換ボックスが閉じたとき・学習したとき・学習を消したときに呼ぶ (冪等)。1 キーごとには呼ばないこと: 差分変換が効かなくなる。
    func endComposition() {
        measurementEndCompositionCount += 1
        converter.stopComposition()
        for index in slots.indices {
            _ = try? converter.withSession(slots[index].id) { converter.stopComposition() }
            slots[index].lastReading = ""
        }
        if let slot = predictionSlot {
            _ = try? converter.withSession(slot) { converter.stopComposition() }
        }
    }

    /// 文節に区切った変換結果 (読みをつなげると元のひらがなになる)。変換できなければ空。
    /// rightContext はキャレットの後ろの文字 (要件 051)。Zenzai を使うときだけ効く。候補ウィンドウ・予測には渡さない。
    func clauses(for hiragana: String, context: String?, rightContext: String? = nil) -> [(reading: String, text: String)] {
        guard let best = results(for: hiragana, context: context, rightContext: rightContext).first else { return [] }
        var clauses: [(reading: String, text: String)] = []
        for element in best.data {
            let reading = element.ruby.applyingTransform(.hiraganaToKatakana, reverse: true) ?? element.ruby
            // 助詞・助動詞 (ひらがなだけの短い語) は前の文節にくっつける (今日|は → 今日は)。
            if let last = clauses.last, element.word == reading, element.word.count <= 3 {
                clauses[clauses.count - 1] = (last.reading + reading, last.text + element.word)
            } else {
                clauses.append((reading, element.word))
            }
        }
        // 読みがずれた (長音などの扱いの違い) ときは、文節に分けずに全体で返す。
        if clauses.map(\.reading).joined() != hiragana {
            return [(hiragana, best.text)]
        }
        return clauses
    }

    /// 読みに対する予測候補 (読みそのままのものは除き、重複なし、8 個まで)。
    func predictions(for hiragana: String) -> [String] {
        // 予測は常に Zenzai OFF の専用セッションで実行するため、キャッシュ鍵は読みだけでよい。
        if let cached = predictionCache[hiragana] {
            predictionCandidates = cached.candidates
            return cached.list
        }
        var composing = ComposingText()
        composing.insertAtCursorPosition(hiragana, inputStyle: .direct)
        let results = requestCandidates(composing, reading: hiragana, context: nil, prediction: true)
        // Core は 1 キーのうちに、同じ読みを予測 → ライブ変換の順で頼む。azooKey は予測 (.manualMix) を mainResults に混ぜないので、Zenzai を使わないときは、
        // ここの変換結果を覚えておいて 2 回目の要求を省く (要件 167)。Zenzai を使うときは答えが違うので使わない (鍵も別)。
        // 次の 2 つは除く。差分変換の答えが、それまでの打ち方で変わるため (要件 167 の査読で見つかった。どちらも第一候補は同じ):
        // 数字の入った読み (1234 の 3 番目以降) と、3 文字までの読み (「にも」と打って消し、「にい」と打ったときの 13 番目以降)。
        // Core のライブ変換は 4 文字からなので、短い読みを除いても、省ける要求はほとんど減らない。
        if sharesPredictionResults, neuralWeight == nil, hiragana.count >= Self.sharedReadingLength, !hiragana.contains(where: \.isNumber) {
            store(Self.wholeResults(results, count: hiragana.count), key: hiragana)
        }
        var seen = Set<String>()
        var list: [String] = []
        var candidates: [String: Candidate] = [:]
        for candidate in results.predictionResults where candidate.text != hiragana && seen.insert(candidate.text).inserted {
            list.append(candidate.text)
            candidates[candidate.text] = candidate
            if list.count >= 8 { break }
        }
        predictionCandidates = candidates
        if predictionCacheOrder.count >= MeltypeConverter.predictionCacheLimit {
            predictionCache.removeValue(forKey: predictionCacheOrder.removeFirst())
        }
        predictionCacheOrder.append(hiragana)
        predictionCache[hiragana] = (list, candidates)
        return list
    }

    /// 予測候補を選んでいる間の Delete。azooKey の学習からその語を消す (本家 #788)。
    func forgetMemory(for text: String) {
        guard let candidate = predictionCandidates[text] else { return }
        converter.forgetMemory(candidate)
        clearCaches()
        endComposition()
    }

    /// 変換中の文節の Delete (要件 031)。読み (reading) を変換した直近の候補のうち、文字 (text) が一致するものを azooKey の学習から消す
    /// (`remember(_:for:)` が覚えた候補を使う。確定のときの `learn` と同じ候補の引き方)。
    /// 覚えた候補に無ければ、その読みを変換し直して探す (10 読みを超える長い文で、古い読みが捨てられていることがある)。それでも無ければ何もしない (戻り値 false。評価の口 `--forget` が見つかったかを出す)。
    /// 変換結果のキャッシュ (resultCache) は、忘れる前の並びのままなので捨てる (忘れたかどうかによらず。引き直すだけで害は無い)。
    /// azooKey の forgetMemory は、候補を作っている語 (data の各語) の表層形を集め、長期記憶から表層形が一致する項目を消す (読みは見ない。取り消せない)。
    /// なので、候補を作っている語の別の読みの学習も消えることがある。学習した単位 (がく週 など 1 つの語) と違う区切りの候補では、その単位は消えない。
    /// 実測は docs/requirements/031-forget-conversion-candidate.md。
    /// メインスレッドから呼ぶ (KanaKanjiConverter はスレッドセーフではない)。
    @discardableResult
    func forgetConversionMemory(reading: String, text: String) -> Bool {
        var candidate = recentCandidates[reading]?.first(where: { $0.text == text })
        if candidate == nil {
            candidate = rawMainResults(for: reading).first(where: { $0.text == text })
        }
        if let candidate {
            converter.forgetMemory(candidate)
        }
        clearCaches()
        // 忘れたので、覚えていた lattice も捨てる (次の変換は全計算から)。
        endComposition()
        return candidate != nil
    }

    /// 計測だけ (要件 058): azooKey の動的ユーザー辞書に語を入れる (`--convert-eval --user-word`)。製品の経路は呼ばない。
    /// 形は azooKey の AncoSession と同じ (固有名詞・一般・-10)。ファイルには書かない (メモリの上だけ)。
    func measurementImportUserWords(_ pairs: [(reading: String, word: String)]) {
        let elements = pairs.map {
            DicdataElement(word: $0.word, ruby: $0.reading.applyingTransform(.hiraganaToKatakana, reverse: false) ?? $0.reading,
                           cid: CIDData.固有名詞.cid, mid: MIDData.一般.mid, value: -10)
        }
        converter.importDynamicUserDictionary(elements)
        clearCaches()
        endComposition()
    }

    /// 計測だけ (要件 058): 読みを変換して、語の候補を 1 回確定したときと同じく azooKey に学習させる (`--convert-eval --learn`)。
    /// 候補は製品の候補ウィンドウと同じ経路 (`candidates(for:)`) から探す。製品の経路は呼ばない。見つからなければ false。
    func measurementLearnOnce(reading: String, word: String) -> Bool {
        _ = candidates(for: reading)
        var candidate = recentCandidates[reading]?.first(where: { $0.text == word })
        if candidate == nil {
            candidate = rawMainResults(for: reading).first(where: { $0.text == word })
        }
        if let candidate {
            converter.updateLearningData(candidate)
            converter.commitUpdateLearningData()
        }
        clearCaches()
        endComposition()
        return candidate != nil
    }

    /// 読みに対する候補の一覧 (重複なし、30 個まで)。
    /// 読みの末尾が助詞 1 文字 (かいぎで・しりょうを) のときは、azooKey の辞書語の一覧 (同音異義語) が
    /// 語 + 助詞の形では出ないので、語幹でも引いて「語幹の候補 + 助詞」を後ろに足す (Q27)。
    func candidates(for reading: String) -> [String] {
        var seen = Set<String>()
        var list: [String] = []
        for candidate in results(for: reading) where seen.insert(candidate.text).inserted {
            list.append(candidate.text)
            if list.count >= 30 { break }
        }
        if list.count < 30, let particle = reading.last, MeltypeConverter.trailingParticles.contains(particle),
           let first = list.first, first.last == particle, reading.count >= 3 {
            let stem = String(reading.dropLast())
            for candidate in results(for: stem) {
                let text = candidate.text + String(particle)
                guard seen.insert(text).inserted else { continue }
                list.append(text)
                if list.count >= 30 { break }
            }
        }
        return list
    }

    /// 文節の末尾に付くことの多い助詞 (1 文字)。語幹の候補を足す判定にだけ使う。
    private static let trailingParticles: Set<Character> = ["を", "で", "に", "の", "は", "が", "と", "も", "へ"]
}
