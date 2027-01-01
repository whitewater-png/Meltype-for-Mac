// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import CoreGraphics
import Foundation

/// 「Meltype 辞書」の画面のロジックの確認 (`MeltypeDictionary --self-test`)。画面 (AppKit) は出さない。
/// コマンドライン ツールだけの環境では Swift のテスト (XCTest / swift-testing) が動かないので、実行ファイルに組み込んでおく。
///   1. ロジック: FFI の文字列の形式・検索のそろえ方・一覧の検索と並べ替え・元に戻す (偽の操作で)
///   2. 本体 (libMeltypeNative.dylib) を通した操作: 環境変数 MELTYPE_DATA_DIR が一時フォルダー (の中の空のフォルダー) を指すときだけ。
///      実際の ~/Library/Application Support/Meltype には書かない (保存場所が一時フォルダーでなければ、本体の確認は飛ばす)。
///   画面の部品: AppKit を読める側 (MeltypeDictionary の main.swift) が appChecks (本体なし) と windowChecks (2 と同じ条件で、本体を渡す) で渡す確認
///   (このモジュールは AppKit を読まない)。
public enum SelfTest {
    /// 失敗の一覧 (空なら成功) と、出力した行。appChecks は、画面の側から渡す確認 (渡されなければ 0 件で、その行は出さない)。
    public static func run(libraryPath: String?, environment: [String: String] = ProcessInfo.processInfo.environment,
                           appChecks: ((Bool, String) -> Void) -> Void = { _ in },
                           windowChecks: (NativeDictionary, (Bool, String) -> Void) -> Void = { _, _ in }, log: (String) -> Void) -> Bool {
        var failures: [String] = []
        var checks = 0
        func check(_ condition: Bool, _ message: String) {
            checks += 1
            if !condition { failures.append(message) }
        }
        checkLogic(check)
        checkLearnedLogic(check)
        checkExplainLogic(check)
        checkWindowAndUndoLogic(check)
        checkPasteAndPollingLogic(check)
        checkChangedSettingsLogic(check)
        checkSidebarLogic(check)
        checkRowFlashLogic(check)
        checkGlobalSearchLogic(check)
        checkExportFormatLogic(check)
        checkBackgroundLogic(check)
        checkImportPreviewLogic(check)
        log("ロジック: \(checks) 件")

        let beforeApp = checks
        appChecks(check)
        if checks > beforeApp { log("画面の部品 (AppKit): \(checks - beforeApp) 件") }

        let before = checks
        if let directory = environment["MELTYPE_DATA_DIR"], isSafeTemporary(directory) {
            do {
                let native = try NativeDictionary(libraryPath: libraryPath)
                checkNative(native, directory: directory, check)
                checkNativeLearned(native, directory: directory, check)
                checkNativeExplain(native, directory: directory, check)
                log("本体を通した操作: \(checks - before) 件 (保存場所 \(directory))")
                let beforeWindow = checks
                windowChecks(native, check)
                if checks > beforeWindow { log("窓 (AppKit。画面には出さない): \(checks - beforeWindow) 件") }
            } catch {
                failures.append("本体を読み込めない: \(error)")
            }
        } else {
            log("本体を通した操作: 飛ばした (MELTYPE_DATA_DIR に、一時フォルダーの中の空のフォルダーを指定すると確かめる)")
        }
        for failure in failures { log("FAIL: \(failure)") }
        log(failures.isEmpty ? "PASS: \(checks) 件" : "FAIL: \(failures.count) / \(checks) 件")
        return failures.isEmpty
    }

    /// 一時フォルダーの中で、まだ何も無い (か空の) フォルダーか。実際のデータに書かないための確認。
    static func isSafeTemporary(_ path: String) -> Bool {
        let resolved = URL(fileURLWithPath: path).resolvingSymlinksInPath().path
        let temporary = URL(fileURLWithPath: NSTemporaryDirectory()).resolvingSymlinksInPath().path
        let roots = [temporary, "/private/tmp", "/private/var/folders"]
        guard roots.contains(where: { resolved.hasPrefix($0.hasSuffix("/") ? $0 : $0 + "/") }) else { return false }
        let contents = (try? FileManager.default.contentsOfDirectory(atPath: resolved)) ?? []
        return contents.isEmpty
    }

    // ---- 1. ロジック ----

    static func checkLogic(_ check: (Bool, String) -> Void) {
        // FFI の形式
        let keys = [WordKey(reading: "きごう", word: "記号"), WordKey(reading: "めるたいぷ", word: "Meltype")]
        check(FfiFormat.parseKeys(FfiFormat.formatKeys(keys)) == keys, "読み Tab 語 の往復")
        // 設定の画面の JSON
        let settingsJson = """
        {"items":[{"key":"LiveConversion","label":"ライブ変換","description":"説明","group":"入力","kind":"bool","value":true},
        {"key":"DetectionLevel","label":"自動判定の強さ","description":"説明","group":"入力","kind":"choice","value":"Balanced","options":[{"value":"Balanced","label":"標準 (Balanced)"},{"value":"Manual","label":"手動 (提案のみ)"}]},
        {"key":"PredictionMinLength","label":"最小の文字数","description":"説明","group":"変換・候補","kind":"int","value":2,"min":1,"max":5}]}
        """
        let catalog = SettingsCatalog.parse(settingsJson)
        check(catalog?.items.count == 3, "設定の JSON を読める")
        check(catalog?.items[0].value == .bool(true) && catalog?.items[1].value == .string("Balanced") && catalog?.items[2].value == .int(2), "値の型 (真偽・文字列・数)")
        check(catalog?.items[1].options?.map(\.label) == ["標準 (Balanced)", "手動 (提案のみ)"] && catalog?.items[2].min == 1 && catalog?.items[2].max == 5, "選択肢・範囲")
        check(catalog?.groups.map(\.name) == ["入力", "変換・候補"] && catalog?.groups[0].items.count == 2, "グループは出てきた順")
        check(SettingsCatalog.parse("{ 壊れた") == nil, "壊れた JSON は nil")
        // 要約・例 (summary / example) は省略できる。無ければ説明の最初の文を要約にする (古い本体の JSON でも設定の画面を出せるように)
        let summaryJson = """
        {"items":[{"key":"A","label":"名前","description":"一文目です。二文目です。","group":"g","kind":"bool","value":true},
        {"key":"B","label":"Tab で変換","description":"全文の説明","summary":"要約だけの語","example":"例だけの語 → 結果","group":"g","kind":"bool","value":false},
        {"key":"C","label":"子","description":"句点の無い説明","group":"g","kind":"int","value":2,"min":1,"max":5}]}
        """
        let summaryCatalog = SettingsCatalog.parse(summaryJson)
        check(summaryCatalog?.items.count == 3 && summaryCatalog?.items[0].summary == nil && summaryCatalog?.items[0].example == nil, "要約・例の無い JSON も読める")
        check(summaryCatalog?.items[0].displaySummary == "一文目です。" && summaryCatalog?.items[2].displaySummary == "句点の無い説明", "要約が無ければ説明の最初の文 (無ければ全文)")
        check(summaryCatalog?.items[1].summary == "要約だけの語" && summaryCatalog?.items[1].example == "例だけの語 → 結果" && summaryCatalog?.items[1].displaySummary == "要約だけの語", "要約・例を読む")
        if let fixture = summaryCatalog?.items, fixture.count == 3 {
            let tab = fixture[1]
            check(SettingsLayout.matches(tab, query: "Tab で") && SettingsLayout.matches(tab, query: "tab"), "設定の検索: 名前 (大文字・小文字をそろえる)")
            check(SettingsLayout.matches(tab, query: "ｔａｂ") && SettingsLayout.matches(tab, query: "ＴＡＢ　変換"), "設定の検索: 全角の英字・全角の空白")
            check(SettingsLayout.matches(tab, query: "要約だけ") && SettingsLayout.matches(tab, query: "例だけ") && SettingsLayout.matches(tab, query: "全文"), "設定の検索: 要約・例・説明")
            check(!SettingsLayout.matches(tab, query: "一文目") && !SettingsLayout.matches(tab, query: "tab 一文目"), "設定の検索: 含まない語・キーワードはすべて含むときだけ")
            check(SettingsLayout.matches(tab, query: "") && SettingsLayout.matches(tab, query: " 　"), "設定の検索: 空なら全部")
            // 隠れている説明でだけ一致する行は、画面が説明を開く
            check(SettingsLayout.matchesOnlyInDescription(tab, query: "全文") && SettingsLayout.matchesOnlyInDescription(tab, query: "tab 全文"),
                  "設定の検索: 説明にしか無い語で一致 → 説明でだけ一致")
            check(!SettingsLayout.matchesOnlyInDescription(tab, query: "tab") && !SettingsLayout.matchesOnlyInDescription(tab, query: "要約だけ")
                  && !SettingsLayout.matchesOnlyInDescription(tab, query: "例だけ") && !SettingsLayout.matchesOnlyInDescription(tab, query: "ＴＡＢ　変換"),
                  "設定の検索: 名前・要約・例で一致 → 説明でだけ一致ではない")
            check(!SettingsLayout.matchesOnlyInDescription(tab, query: "") && !SettingsLayout.matchesOnlyInDescription(tab, query: " 　")
                  && !SettingsLayout.matchesOnlyInDescription(tab, query: "一文目"), "設定の検索: 空・一致しない語 → 説明でだけ一致ではない")
            // 要約の無い項目は説明の最初の文が見えている。説明が要約と同じ (「詳しく」が無い) 項目は説明が常に見えている
            check(!SettingsLayout.matchesOnlyInDescription(fixture[0], query: "一文目") && SettingsLayout.matchesOnlyInDescription(fixture[0], query: "二文目")
                  && !SettingsLayout.matchesOnlyInDescription(fixture[2], query: "句点"), "設定の検索: 見えている最初の文・「詳しく」の無い説明")
            check(SettingsLayout.isEmptyQuery(" 　") && !SettingsLayout.isEmptyQuery("ｔａｂ"), "設定の検索: 空白だけは空")
        }
        // 検索で子が一致したら、親も出す (親が OFF のとき、薄い子だけが出ないように)
        let parentChild = [
            SettingItem(key: "Prediction", label: "予測変換", description: "予測を出す。", group: "g", kind: .bool, value: .bool(false)),
            SettingItem(key: "PredictionMinLength", label: "予測変換を出す最小の文字数", description: "文字数。", group: "g", kind: .int, value: .int(2), min: 1, max: 5),
            SettingItem(key: "Other", label: "ほか", description: "別の項目。", group: "g", kind: .bool, value: .bool(true)),
        ]
        check(SettingsLayout.shownKeys(parentChild, query: "最小") == ["Prediction", "PredictionMinLength"], "設定の検索: 子が一致したら親も出す")
        check(SettingsLayout.shownKeys(parentChild, query: "予測を出す") == ["Prediction"] && SettingsLayout.shownKeys(parentChild, query: "別の") == ["Other"],
              "設定の検索: 親だけ・関係の無い項目だけの一致では、ほかを出さない")
        check(SettingsLayout.shownKeys(parentChild, query: "").count == 3 && SettingsLayout.shownKeys(Array(parentChild.dropFirst()), query: "最小") == ["PredictionMinLength"],
              "設定の検索: 空なら全部・一覧に無い親は足さない")
        check(SettingsLayout.isAvailable("PredictionMinLength", values: ["Prediction": .bool(false)]) == false
              && SettingsLayout.isAvailable("PredictionMinLength", values: ["Prediction": .bool(true)])
              && SettingsLayout.isAvailable("PredictionMinLength", values: [:])
              && SettingsLayout.isAvailable("Prediction", values: ["Prediction": .bool(false)]), "親が OFF の子だけ操作できない")
        check(SettingValue.bool(false).jsonLiteral == "false" && SettingValue.int(3).jsonLiteral == "3" && SettingValue.string("a\"b").jsonLiteral == "\"a\\\"b\"", "本体に渡す JSON の値")
        // Zenzai の状態ファイル (zenzai.json。IME が書き、設定の画面が読む)
        let now = Date()
        let zenzaiDownloading = ZenzaiStatus(state: .downloading, progress: 42, updatedAt: now)
        check(zenzaiDownloading.encoded().flatMap { ZenzaiStatus(data: $0) }?.state == .downloading, "Zenzai の状態の往復")
        check(zenzaiDownloading.displayText(now: now) == "ダウンロード中 (42%)", "ダウンロード中 (xx%)")
        check(zenzaiDownloading.displayText(now: now.addingTimeInterval(ZenzaiStatus.staleAfter + 1))?.hasPrefix("ダウンロードが止まっています") == true, "更新が止まったダウンロードは止まっていると出す")
        check(ZenzaiStatus(state: .failed, error: "ネットワークに接続できません", updatedAt: now).displayText(now: now) == "失敗: ネットワークに接続できません", "失敗: 理由")
        check(ZenzaiStatus(state: .ready, updatedAt: now).displayText(now: now) == "準備できました", "準備できました")
        check(ZenzaiStatus(state: .slow, error: "変換が遅い", updatedAt: now).displayText(now: now).map { $0.hasPrefix("変換が遅いため休止中") && $0.contains("自動で戻ります") && !$0.contains("起動し直す") } == true, "変換が遅いため休止中 (自動で戻る。要件 164)")
        check(ZenzaiStatus(state: .loadFailed, error: "読み込めない", updatedAt: now).displayText(now: now)?.hasPrefix("モデルを読み込めなかったため一時的に OFF") == true, "読み込み失敗は遅いと分けて出す")
        check(ZenzaiStatus(state: .checking, updatedAt: now).displayText(now: now) == "確認中", "起動時の検査は確認中")
        check(ZenzaiStatus(state: .checking, updatedAt: now).displayText(now: now.addingTimeInterval(ZenzaiStatus.staleAfter + 1)) == nil, "古い確認中は出さない")
        // 要件 195: 新しく入れた人の速さの確認・遅いので OFF・モデルを頼まれるまで取得しない
        for state in [ZenzaiStatus.State.trial, .tooSlow, .needsModel, .previousModel] {
            let restored = ZenzaiStatus(state: state, megabytes: 74, updatedAt: now).encoded().flatMap { ZenzaiStatus(data: $0) }
            check(restored?.state == state && restored?.megabytes == 74 && restored?.offersFetch == true && restored?.displayText(now: now)?.isEmpty == false, "Zenzai の状態の往復 (\(state.rawValue))")
        }
        check(ZenzaiStatus(state: .tooSlow, updatedAt: now).displayText(now: now)?.hasPrefix("この Mac では変換が遅くなるため OFF にしています") == true, "遅いので OFF にしたことを出す")
        check(!ZenzaiStatus(state: .ready, updatedAt: now).offersFetch, "ふつうは「モデルを取得する」を出さない")
        check(ZenzaiStatus(state: .off, updatedAt: now).displayText(now: now) == "OFF" && ZenzaiStatus(data: ZenzaiStatus(state: .off).encoded()!)?.state == .off, "OFF の状態")
        check(ZenzaiStatus(data: Data("{ 壊れた".utf8)) == nil && ZenzaiStatus(data: Data("{\"state\":\"unknown\"}".utf8)) == nil && ZenzaiStatus(data: Data("[]".utf8)) == nil, "壊れた・知らない状態は nil (OFF 扱い)")
        check(ZenzaiStatus(data: Data("{\"state\":\"downloading\",\"progress\":900,\"error\":1}".utf8))?.progress == 100, "百分率は 0〜100 に収める・型の違う項目は捨てる")
        // 専門用語集の一覧 (5 つ目の欄は無くてもよい)
        let domainsText = "ai\tAI\t10\t1\nuser-0123abcd\t自作\t3\t0\t1\nold\t古い形\t2\t0\nbad\tx\tn\t1\nfuture\t先の形\t5\t1\t0\t余分"
        let domains = FfiFormat.parseDomains(domainsText)
        check(domains.map(\.id) == ["ai", "user-0123abcd", "old", "future"], "専門用語集の一覧 (語数が数でない行は飛ばす・欄が増えても読める)")
        check(domains[0].enabled && !domains[0].isUser && !domains[1].enabled && domains[1].isUser && !domains[2].isUser, "有効・自作の欄")
        check(FfiFormat.parseRemovedTerms(FfiFormat.formatRemovedTerms([RemovedTerm(index: 2, key: keys[0], note: "注記")])) == [RemovedTerm(index: 2, key: keys[0], note: "注記")], "位置 Tab 読み Tab 語 Tab 注記 の往復")
        check(FfiFormat.parseSkipped("あ\tA\t理由\n欄なし").map(\.reason) == ["理由"], "入れられなかった語と理由")
        check(FfiFormat.parseDomainImportSummary("3\t1\t2\t名前", id: "user-0123abcd") == DomainImportSummary(id: "user-0123abcd", name: "名前", added: 3, skipped: 1, duplicates: 2), "専門用語集の取り込みの結果")
        check(FfiFormat.parseKeys("きごう\t記号\n\n欄なし\n\t空の読み\n").count == 1, "欄が足りない行・空の読みは飛ばす")
        check(FfiFormat.parseUserEntries("あ\tA\nい\tI").map(\.order) == [0, 1], "登録順はファイルの順")
        let removed = [RemovedEntry(index: 3, key: keys[0]), RemovedEntry(index: 10, key: keys[1])]
        check(FfiFormat.parseRemoved(FfiFormat.formatRemoved(removed)) == removed, "位置 Tab 読み Tab 語 の往復")
        check(FfiFormat.parseRemoved("x\tあ\tA\n-1\tい\tI").isEmpty, "位置が数でない・負なら飛ばす")
        check(FfiFormat.parseDomains("civil\t土木・建設\t2902\t1\nai\tAI\t1111\t0\n壊れた行") ==
              [TermDomainInfo(id: "civil", name: "土木・建設", count: 2902, enabled: true), TermDomainInfo(id: "ai", name: "AI", count: 1111, enabled: false)], "分野の一覧")
        let terms = FfiFormat.parseTermWords("こうぞうぶつ\t構造物\t\t0\nほそう\t舗装\t道路\t1\n欄が足りない\t語")
        check(terms.count == 2 && terms[1].note == "道路" && terms[1].excluded && !terms[0].excluded && terms[1].order == 1, "専門用語の一覧")
        check(FfiFormat.parseImportSummary("3\t1\t2\tUTF-16") == ImportSummary(added: 3, duplicates: 1, skipped: 2, encoding: "UTF-16"), "取り込みの結果")
        check(FfiFormat.parseImportSummary("壊れた") == nil, "取り込みの結果 (不正)")

        // 検索のそろえ方
        check(SearchText.normalize("カタカナＡＢＣabc") == "かたかなabcabc", "カタカナ → ひらがな、全角 → 半角、大文字 → 小文字")

        // 一覧の検索・並べ替え
        let rows = FfiFormat.parseUserEntries("かきくけこ\t書\nあいうえお\t愛\nさしすせそ\tSAS\nあいう\t藍")
        let list = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
        list.replace(rows)
        check(list.visible.map(\.word) == ["藍", "SAS", "愛", "書"], "既定は新しい順")
        list.sort = SortSpec(column: .reading, ascending: true)
        list.apply()
        check(list.visible.map(\.reading) == ["あいう", "あいうえお", "かきくけこ", "さしすせそ"], "読みの順 (五十音)")
        list.sort.ascending = false
        list.apply()
        check(list.visible.first?.reading == "さしすせそ", "読みの逆順")
        list.query = "アイウ"
        list.apply()
        check(list.visible.count == 2, "カタカナで探しても、ひらがなの読みが見つかる")
        list.query = "sas"
        list.apply()
        check(list.visible.map(\.word) == ["SAS"], "英字は大文字・小文字を区別しない")
        list.query = ""
        list.include = { $0.word != "書" }
        list.apply()
        check(list.visible.count == 3, "絞り込み")

        // 複数キーワード (AND)・関連度順・カタカナ/全角
        let search = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
        search.replace(FfiFormat.parseUserEntries("ほけんがいしゃ\t保険会社\nほけん\t保険\nしんほけん\t新保険\nほけんしょう\t保険証\nかいごほけん\t介護保険\nほご\t保護"))
        search.query = "ほけん"
        search.apply()
        check(search.visible.count == 5, "「ほけん」は 5 件 (保護は含まない)")
        check(search.visible.first?.word == "保険", "読みが完全一致する語が先頭")
        check(Set(search.visible.prefix(3).map(\.word)) == ["保険", "保険証", "保険会社"], "前方一致の 3 件が上位")
        check(Set(search.visible.suffix(2).map(\.word)) == ["新保険", "介護保険"], "途中だけの一致は後ろ")
        search.query = "ほけん 保険"
        search.apply()
        check(search.visible.count == 5 && search.visible.first?.word == "保険", "空白区切りは AND (半角)")
        search.query = "ほけん\u{3000}会社"
        search.apply()
        check(search.visible.map(\.word) == ["保険会社"], "全角の空白でも AND")
        search.query = "ホケン　ｶｲｺﾞ"
        search.apply()
        check(search.visible.isEmpty, "半角カナは対象外 (どれも含まない)")
        search.query = "ＨＯ　ほけん"
        search.apply()
        check(search.visible.isEmpty, "全角英字は半角にそろえるが、読みに無ければ 0 件")
        search.query = "ホケン 介護"
        search.apply()
        check(search.visible.map(\.word) == ["介護保険"], "カタカナ + 語の AND")
        search.query = "   "
        search.apply()
        check(search.visible.count == 6, "空白だけの検索は全部")
        search.query = "ほけん"
        search.sort = SortSpec(column: .word, ascending: true)
        search.apply()
        check(search.visible.map(\.word) == search.visible.map(\.word).sorted { Array($0.utf8).lexicographicallyPrecedes(Array($1.utf8)) }, "並べ替えの列を選んでいる間は、その指定を優先")
        check(RowList<UserEntry>.keywords(" ほけん\u{3000}ＡＢ  ") == ["ほけん", "ab"], "キーワードの分け方")
        let fullWidth = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
        fullWidth.replace(FfiFormat.parseUserEntries("えーびーしー\tABC\nえーびー\tAB"))
        fullWidth.query = "ＡＢ"
        fullWidth.apply()
        check(fullWidth.visible.map(\.word) == ["AB", "ABC"], "全角で探しても半角の語が見つかり、完全一致が先")

        let termList = RowList<TermWord>(sort: SortSpec(column: .state, ascending: false))
        termList.replace(terms)
        check(termList.visible.first?.excluded == true, "状態の列で並べると、除外中が先 (逆順)")
        termList.query = "道路"
        termList.apply()
        check(termList.visible.map(\.word) == ["舗装"], "注記でも探せる")

        // 大きな一覧 (専門用語集の IT は約 1.5 万語) でも軽いこと
        var big: [TermWord] = []
        for i in 0..<20000 { big.append(TermWord(key: WordKey(reading: "よみ\(i % 997)ばん\(i)", word: "語\(i)"), note: "", excluded: i % 7 == 0, order: i)) }
        let start = Date()
        let bigList = RowList<TermWord>(sort: SortSpec(column: .reading, ascending: true))
        bigList.replace(big)
        bigList.query = "ばん1"
        bigList.apply()
        bigList.sort = SortSpec(column: .word, ascending: false)
        bigList.apply()
        let elapsed = Date().timeIntervalSince(start)
        check(bigList.visible.count > 1000 && elapsed < 3.0, "2 万語の読み込み・検索・並べ替えが 3 秒以内 (実際 \(String(format: "%.2f", elapsed)) 秒)")

        // 元に戻す (偽の操作で)
        let fake = FakeOperations()
        let a = WordKey(reading: "えー", word: "A"), b = WordKey(reading: "びー", word: "B"), c = WordKey(reading: "しー", word: "C")
        for key in [a, b, c] { _ = DictionaryChange.add(key).perform(on: fake) }
        let removal = DictionaryChange.remove([b, WordKey(reading: "ない", word: "無")]).perform(on: fake)
        check(removal.error == nil && fake.words == [a, c], "削除")
        check(removal.undo == .restore([RemovedEntry(index: 1, key: b)]), "削除の取り消しは、元の位置への復元")
        let restore = removal.undo!.perform(on: fake)
        check(fake.words == [a, b, c], "取り消すと元の位置に戻る")
        check(restore.undo == .remove([b]), "やり直しは、もう一度の削除")
        let update = DictionaryChange.update(from: a, to: WordKey(reading: "えー", word: "Ａ")).perform(on: fake)
        check(fake.words.first?.word == "Ａ" && update.undo == .update(from: WordKey(reading: "えー", word: "Ａ"), to: a), "編集と、その取り消し")
        _ = update.undo!.perform(on: fake)
        check(fake.words.first == a, "編集の取り消し")
        let duplicate = DictionaryChange.add(a).perform(on: fake)
        check(duplicate.error != nil && duplicate.undo == nil, "だめなら理由を返し、取り消しを積まない")

        let original = WordKey(reading: "こうぞうぶつ", word: "構造物"), fixed = WordKey(reading: "こうぞうぶつ", word: "構造仏")
        let edit = DictionaryChange.editTerm(original: original, to: fixed, originalExcluded: false).perform(on: fake)
        check(fake.excluded.contains(original) && fake.words.contains(fixed), "専門用語の編集 = 元を除外 + ユーザー辞書に登録")
        _ = edit.undo!.perform(on: fake)
        check(!fake.excluded.contains(original) && !fake.words.contains(fixed), "専門用語の編集の取り消し")
        fake.excluded.insert(original)
        let editExcluded = DictionaryChange.editTerm(original: original, to: fixed, originalExcluded: true).perform(on: fake)
        _ = editExcluded.undo!.perform(on: fake)
        check(fake.excluded.contains(original), "直す前から除外していた語は、取り消しても除外のまま")
        fake.words.append(fixed)
        let editExisting = DictionaryChange.editTerm(original: WordKey(reading: "ほそう", word: "舗装"), to: fixed, originalExcluded: false).perform(on: fake)
        _ = editExisting.undo!.perform(on: fake)
        check(fake.words.contains(fixed), "前からユーザー辞書にあった語は、取り消しても消さない")
        let exclude = DictionaryChange.exclude([original, fixed]).perform(on: fake)
        check(exclude.undo == .include([original, fixed]), "除外の取り消しは、除外をやめること")
        let d = WordKey(reading: "でぃー", word: "D")
        let many = DictionaryChange.addMany([a, d]).perform(on: fake)
        check(many.undo == .remove([d]), "まとめての登録の取り消しは、新しく登録した語だけを消す")
        // 自作の専門用語集: 移す・取り消す・やり直す
        fake.domains["user-0000abcd"] = ("自作", [], true)
        fake.words = [a, b, c]
        let move = DictionaryChange.moveToDomain(id: "user-0000abcd", keys: [a, b]).perform(on: fake)
        check(move.error == nil && fake.words == [c] && fake.domains["user-0000abcd"]!.words == [a, b], "移すと、ユーザー辞書から消えて専門用語集に入る")
        guard let moveUndo = move.undo else { check(false, "移したら取り消しを返す"); return }
        let moveRedo = moveUndo.perform(on: fake)
        check(moveRedo.error == nil && fake.words == [a, b, c] && fake.domains["user-0000abcd"]!.words.isEmpty, "取り消すと、ユーザー辞書の元の位置に戻り、専門用語集から消える")
        check(moveRedo.undo == .moveToDomain(id: "user-0000abcd", keys: [a, b]), "取り消しの取り消しは、同じ語をもう一度移すこと")
        _ = moveRedo.undo?.perform(on: fake)
        check(fake.words == [c] && fake.domains["user-0000abcd"]!.words == [a, b], "やり直せる")
        let removeTerm = DictionaryChange.removeTerms(id: "user-0000abcd", keys: [a]).perform(on: fake)
        check(fake.domains["user-0000abcd"]!.words == [b] && removeTerm.undo?.actionName == "専門用語の削除", "専門用語を消す")
        _ = removeTerm.undo?.perform(on: fake)
        check(fake.domains["user-0000abcd"]!.words == [a, b], "消した専門用語を元の位置に戻せる")
        let deleted = DictionaryChange.deleteDomain(id: "user-0000abcd").perform(on: fake)
        check(fake.domains.isEmpty && deleted.undo != nil, "専門用語集を消す")
        _ = deleted.undo?.perform(on: fake)
        check(fake.domains["user-0000abcd"]?.words == [a, b] && fake.domains["user-0000abcd"]?.enabled == true, "消した専門用語集を、同じ中身で戻せる")
        let rename = DictionaryChange.renameDomain(id: "user-0000abcd", to: "新しい名前", from: "自作").perform(on: fake)
        check(fake.domains["user-0000abcd"]?.name == "新しい名前" && rename.undo == .renameDomain(id: "user-0000abcd", to: "自作", from: "新しい名前"), "名前の変更と、その取り消し")
        check(DictionaryChange.moveToDomain(id: "user-ffffffff", keys: [a]).perform(on: fake).error != nil, "無い専門用語集へは移せない")
        fake.words = [a]
        let none = DictionaryChange.addMany([a]).perform(on: fake)
        check(none.error == nil && none.undo == nil, "1 語も増えなければ、取り消しを積まない")
    }

    /// 学習した語: 行の形式・時刻の読み方・検索と並べ替え・偽の操作での足す/直す/消す。
    static func checkLearnedLogic(_ check: (Bool, String) -> Void) {
        let text = "xnotoukouha\tE\t3\t2026-10-12T03:04:05.1234567Z\t1\nkyouha\tJ\t1\t2026-10-11T00:00:00.0000000Z\t0\n"
            + "bad\tX\t1\t2026-10-11T00:00:00Z\t1\nshort\tE\t1\nnocount\tE\tn\t2026-10-11T00:00:00Z\t1\nwhen\tE\t2\t壊れた時刻\t1\nfuture\tJ\t4\t2026-10-10T00:00:00Z\t1\t余分"
        let words = FfiFormat.parseLearnedWords(text)
        check(words.map(\.word) == ["xnotoukouha", "kyouha", "when", "future"], "学習した語の行 (扱いが E/J でない・欄が足りない・回数が数でない行は飛ばす。欄が増えても読める) \(words.map(\.word))")
        check(words.first.map { $0.english && $0.count == 3 && $0.active } == true && words[1].english == false && words[1].active == false, "英字/かな・回数・有効の欄")
        check(words.count > 2 && words[2].used == .distantPast, "時刻が読めない行は残す (消せるように)")
        let expected = Date(timeIntervalSince1970: 1_791_774_245.1234567)   // 2026-10-12T03:04:05.1234567Z
        check(words.first.map { abs($0.used.timeIntervalSince(expected)) < 0.001 } == true, "C# の \"o\" 形式 (小数 7 桁・Z) を読める")
        check(FfiFormat.parseIsoDate("2026-10-12T03:04:05") == FfiFormat.parseIsoDate("2026-10-12T03:04:05Z"), "時差が無ければ UTC")
        check(FfiFormat.parseIsoDate("2026-10-12T12:04:05+09:00") == FfiFormat.parseIsoDate("2026-10-12T03:04:05Z"), "時差つきも読める")
        check(FfiFormat.parseLearnedWords("").isEmpty, "0 語は空の文字列")
        // 既定値 (C# の DateTime.MinValue) は「不明」
        check(FfiFormat.parseIsoDate("0001-01-01T00:00:00.0000000") == nil && FfiFormat.parseIsoDate("0001-01-01T00:00:00.0000000Z") == nil, "0001 年は読めない扱い (不明)")
        check(FfiFormat.parseLearnedWords("old\tE\t2\t0001-01-01T00:00:00.0000000\t1").first?.used == .distantPast, "0001 年の行は残して「不明」")
        check(FfiFormat.parseIsoDate("2026-13-01T00:00:00Z") == nil && FfiFormat.parseIsoDate("2026-02-29T00:00:00Z") == nil
              && FfiFormat.parseIsoDate("2026-10-12T03:04:05.Z") == nil && FfiFormat.parseIsoDate("2026-10-12T03:04:05Zx") == nil
              && FfiFormat.parseIsoDate("2026-10-12") == nil, "形の違う時刻は読まない")
        // 手で分けた結果が ISO8601DateFormatter と同じ (閏日・世紀の境・時差つき)
        let reference = ISO8601DateFormatter()
        let samples = ["1970-01-01T00:00:00Z", "2000-02-29T23:59:59Z", "2024-02-29T12:00:00Z", "2100-03-01T00:00:00Z", "1999-12-31T23:00:00-05:30", "2026-10-12T12:04:05+09:00"]
        check(samples.allSatisfy { FfiFormat.parseIsoDate($0) == reference.date(from: $0) }, "手で分けた時刻が ISO8601DateFormatter と同じ")
        check(FfiFormat.formatWords(["abc", "def"]) == "abc\ndef", "消す語は 1 行 1 語")

        let list = LearnedWordList()
        list.replace(words)
        check(list.visible.map(\.word) == ["xnotoukouha", "kyouha", "future", "when"], "既定は新しく使った順")
        list.query = "KOU"
        list.apply()
        check(list.visible.map(\.word) == ["xnotoukouha"], "大文字で探しても見つかる (語の途中でも)")
        list.query = "ｋｙｏ "
        list.apply()
        check(list.visible.map(\.word) == ["kyouha"], "全角・前後の空白はそろえる")
        list.query = "zzz"
        list.apply()
        check(list.visible.isEmpty, "見つからなければ 0 件")
        list.query = ""
        list.column = .word
        list.ascending = true
        list.apply()
        check(list.visible.map(\.word) == ["future", "kyouha", "when", "xnotoukouha"], "語の順")
        list.column = .count
        list.ascending = false
        list.apply()
        check(list.visible.first?.word == "future", "回数の多い順")
        list.column = .state
        list.ascending = true
        list.apply()
        check(list.visible.last?.word == "kyouha", "状態の列: 有効が先、2 回目を待っている語は後")
        list.column = .english
        list.apply()
        check(list.visible.map(\.english) == [true, true, false, false], "扱いの列: 英字が先")

        let fake = FakeLearnedWords()
        check(fake.setLearned("xnotoukouha", english: true, oldWord: nil) == nil && fake.words["xnotoukouha"]?.english == true, "偽の操作: 足す")
        check(fake.checkLearned("xnotoukouha", except: nil) != nil && fake.checkLearned("xnotoukouha", except: "xnotoukouha") == nil, "偽の操作: 重複 (編集中の元の語は除く)")
        check(fake.setLearned("xnotoukou", english: false, oldWord: "xnotoukouha") == nil && fake.words["xnotoukouha"] == nil && fake.words["xnotoukou"]?.english == false, "偽の操作: 直す (名前と扱い)")
        check(fake.removeLearned(["xnotoukou"]) == nil && fake.words.isEmpty && fake.learnedVersion() == 3, "偽の操作: 消す・版が進む")
        check(fake.setLearned("xnotoukouha", english: true, oldWord: "xnotoukou") != nil && fake.words.isEmpty, "偽の操作: 消された語は直せない (理由を返す)")

        // 扱いでの絞り込み (要件 094 D1)。words: xnotoukouha 英字・有効 / kyouha かな・2 回目待ち / when 英字・有効 / future かな・有効
        check(LearnedFilter.allCases.map(\.rawValue) == [0, 1, 2, 3] && LearnedFilter(rawValue: 3) == .waiting, "絞り込み: ポップアップの並び (すべて / 英字のまま / かなにする / 2 回目待ち)")
        let filtered = LearnedWordList()
        filtered.replace(words)
        filtered.filter = .english
        filtered.apply()
        check(filtered.visible.map(\.word) == ["xnotoukouha", "when"], "絞り込み: 英字のままの語だけ \(filtered.visible.map(\.word))")
        filtered.filter = .kana
        filtered.apply()
        check(filtered.visible.map(\.word) == ["kyouha", "future"], "絞り込み: かなにする語だけ (2 回目待ちも含む)")
        filtered.filter = .waiting
        filtered.apply()
        check(filtered.visible.map(\.word) == ["kyouha"], "絞り込み: 2 回目を待っている語だけ")
        filtered.filter = .kana
        filtered.query = "FUT"
        filtered.apply()
        check(filtered.visible.map(\.word) == ["future"], "絞り込み: 検索と同時に効く")
        filtered.filter = .all
        filtered.query = ""
        filtered.apply()
        // 本体で 2 回目を待つのは英字の語だけ (LanguageMemory.NeedsTwice)。その実際に起きる形でも確かめる
        let waitingEnglish = LearnedWord(word: "omw", english: true, count: 1, used: .distantPast, active: false)
        let withWaiting = LearnedWordList()
        withWaiting.replace(words + [waitingEnglish])
        withWaiting.filter = .english
        withWaiting.apply()
        check(withWaiting.visible.map(\.word).contains("omw"), "絞り込み: 英字のままの語には、2 回目を待っている英字の語も入る")
        withWaiting.filter = .waiting
        withWaiting.apply()
        check(Set(withWaiting.visible.map(\.word)) == ["kyouha", "omw"], "絞り込み: 2 回目待ちには英字の語も入る \(withWaiting.visible.map(\.word))")
        withWaiting.filter = .kana
        withWaiting.apply()
        check(!withWaiting.visible.map(\.word).contains("omw"), "絞り込み: 2 回目を待っている英字の語は、かなにする語には入らない")
        check(filtered.visible.count == 4 && filtered.all.count == 4, "絞り込み: すべての語に戻すと全部 (全部の行は絞り込みで変わらない)")
        check(LearnedFilter.waiting.includes(LearnedWord(word: "ab", english: true, count: 1, used: .distantPast, active: false))
              && !LearnedFilter.waiting.includes(LearnedWord(word: "ab", english: true, count: 2, used: .distantPast, active: true)), "絞り込み: 2 回目待ちは扱いに関係なく、効いていない語")

        // 選んだ語の扱いをまとめて切り替える (要件 094 D1)。もうその扱いの語は触らない
        check(LearnedBulk.wordsToSwitch(words, english: true) == ["kyouha", "future"], "まとめて切り替え: 英字のままにするのは、かなの語だけ")
        check(LearnedBulk.wordsToSwitch(words, english: false) == ["xnotoukouha", "when"], "まとめて切り替え: かなにするのは、英字の語だけ")
        check(LearnedBulk.wordsToSwitch([], english: true).isEmpty, "まとめて切り替え: 選んでいなければ何もしない")
        let bulk = FakeLearnedWords()
        _ = bulk.setLearned("github", english: false, oldWord: nil)
        _ = bulk.setLearned("slack", english: false, oldWord: nil)
        let switched = LearnedBulk.switchKind(["github", "nothere", "slack"], english: true, operations: bulk)
        check(switched.changed == ["github", "slack"] && bulk.words["github"]?.english == true && bulk.words["slack"]?.english == true, "まとめて切り替え: 1 語ずつ直す (語は同じまま)")
        check(switched.failures.map { $0.word } == ["nothere"] && bulk.words["nothere"] == nil, "まとめて切り替え: 一覧に無い語は理由を返し、残りは続ける (語は足さない)")
    }

    /// 設定の画面の取り消しで書き戻す値 (要件 094 D3) と、窓・開いた所を覚える決まり (要件 094 D8)。
    static func checkWindowAndUndoLogic(_ check: (Bool, String) -> Void) {
        let before: [String: SettingValue] = ["A": .bool(true), "B": .int(2), "C": .string("Balanced"), "Gone": .bool(true)]
        let after: [String: SettingValue] = ["A": .bool(false), "B": .int(2), "C": .string("Manual"), "New": .int(1)]
        let restoring = SettingsUndo.restoring(before: before, after: after)
        check(restoring.map { $0.key } == ["A", "C"] && restoring.map { $0.value } == [.bool(true), .string("Balanced")], "設定の取り消し: 変わった項目だけを前の値に (片方にしか無い項目は戻さない) \(restoring.map { $0.key })")
        var undone = after
        for change in restoring { undone[change.key] = change.value }
        check(undone["A"] == before["A"] && undone["B"] == before["B"] && undone["C"] == before["C"], "設定の取り消し: 書き戻すと前の値にそろう")
        let redo = SettingsUndo.restoring(before: after, after: undone)
        check(redo.map { $0.key } == ["A", "C"] && redo.map { $0.value } == [.bool(false), .string("Manual")], "設定の取り消し: 取り消しの取り消し (やり直し) も同じ形で作れる")
        check(SettingsUndo.restoring(before: before, after: before).isEmpty, "設定の取り消し: 何も変わっていなければ積まない")
        // 既定値に戻したとき: 親 (予測変換) と子 (最小の文字数) が両方変わったら、親を先に戻す
        let parents = SettingsUndo.restoring(before: ["PredictionMinLength": .int(3), "Prediction": .bool(true), "Zz": .bool(true)],
                                             after: ["PredictionMinLength": .int(2), "Prediction": .bool(false), "Zz": .bool(false)])
        check(parents.map { $0.key } == ["Prediction", "Zz", "PredictionMinLength"], "設定の取り消し: 親を子より先に書き戻す \(parents.map { $0.key })")

        let screen = CGRect(x: 0, y: 0, width: 1440, height: 875)
        let right = CGRect(x: 1440, y: 0, width: 1920, height: 1055)
        check(WindowState.isReachable(frame: CGRect(x: 270, y: 127, width: 900, height: 620), screens: [screen]), "窓: 画面の中の位置はそのまま")
        check(!WindowState.isReachable(frame: CGRect(x: 2000, y: 100, width: 900, height: 620), screens: [screen]), "窓: 外した画面の上の位置は使わない")
        check(WindowState.isReachable(frame: CGRect(x: 2000, y: 100, width: 900, height: 620), screens: [screen, right]), "窓: つながっている 2 枚目の画面の上なら使う")
        check(!WindowState.isReachable(frame: CGRect(x: 1400, y: 100, width: 900, height: 620), screens: [screen]), "窓: タイトルバーが 40pt しか見えない位置は使わない")
        check(!WindowState.isReachable(frame: CGRect(x: 100, y: 870, width: 900, height: 620), screens: [screen]), "窓: タイトルバーが画面の上にはみ出した位置は使わない")
        check(!WindowState.isReachable(frame: .zero, screens: [screen]) && !WindowState.isReachable(frame: CGRect(x: 0, y: 0, width: 900, height: 620), screens: []), "窓: 大きさ 0・画面が無いときは使わない")
    }

    /// 設定の画面の「既定から変えた」印と「変更した項目だけ」の絞り込み (要件 105 D9)。
    static func checkChangedSettingsLogic(_ check: (Bool, String) -> Void) {
        let json = """
        {"items":[{"key":"Prediction","label":"予測変換","description":"予測を出す。","group":"g","kind":"bool","value":false,"defaultValue":true},
        {"key":"PredictionMinLength","label":"予測変換を出す最小の文字数","description":"文字数。","group":"g","kind":"int","value":4,"defaultValue":2,"min":1,"max":5},
        {"key":"DetectionLevel","label":"自動判定の強さ","description":"強さ。","group":"g","kind":"choice","value":"Balanced","defaultValue":"Balanced","options":[{"value":"Balanced","label":"標準"},{"value":"Manual","label":"手動"}]},
        {"key":"Other","label":"ほか","description":"別の項目。","group":"g","kind":"bool","value":true,"defaultValue":true}]}
        """
        let items = SettingsCatalog.parse(json)?.items ?? []
        check(items.count == 4 && items.compactMap(\.defaultValue) == [.bool(true), .int(2), .string("Balanced"), .bool(true)], "変更の印: JSON の既定値 (defaultValue) を読む")
        check(SettingsLayout.knowsDefaults(items) && SettingsLayout.changedKeys(items, values: [:]) == ["Prediction", "PredictionMinLength"],
              "変更の印: 既定のままなら変更なし、値が違えば変更あり (真偽・数・選択肢)")
        let old = SettingsCatalog.parse("""
        {"items":[{"key":"A","label":"名前","description":"説明","group":"g","kind":"bool","value":false}]}
        """)?.items ?? []
        check(old.count == 1 && old[0].defaultValue == nil && !SettingsLayout.knowsDefaults(old) && SettingsLayout.changedKeys(old, values: ["A": .bool(true)]).isEmpty,
              "変更の印: 既定値の無い JSON (古い本体) も読め、印は付けない")
        if items.count == 4 {
            check(!SettingsLayout.isChanged(items[0], value: nil) && SettingsLayout.isChanged(items[2], value: .string("Manual")) && !SettingsLayout.isChanged(items[2], value: .string("Balanced")),
                  "変更の印: 値が分からないときは変更なし・選択肢を変えたら変更あり")
        } else {
            check(false, "変更の印: 値が分からないときは変更なし・選択肢を変えたら変更あり")
        }
        // 画面が持つ今の値 (values) で決める (一覧の値は読んだときのまま古い)
        let now: [String: SettingValue] = ["Prediction": .bool(true), "PredictionMinLength": .int(4), "DetectionLevel": .string("Manual"), "Other": .bool(true)]
        check(SettingsLayout.changedKeys(items, values: now) == ["PredictionMinLength", "DetectionLevel"], "変更の印: 今の値 (values) で決め、読んだときの一覧の値では決めない")
        check(SettingsLayout.shownKeys(items, query: "", changedOnly: true, values: now) == ["Prediction", "PredictionMinLength", "DetectionLevel"],
              "変更した項目だけ: 変えた項目と、変えた子の親 (親は既定のままでも) を出す")
        check(SettingsLayout.shownKeys(items, query: "強さ", changedOnly: true, values: now) == ["DetectionLevel"]
              && SettingsLayout.shownKeys(items, query: "別の", changedOnly: true, values: now).isEmpty,
              "変更した項目だけ: 検索と一緒に効く (両方に当てはまる項目だけ)")
        check(SettingsLayout.shownKeys(items, query: "", changedOnly: false, values: now).count == 4 && SettingsLayout.shownKeys(items, query: "別の", values: now) == ["Other"],
              "変更した項目だけ: OFF なら今までどおり (検索だけ)")
        // ⌘Z で既定の値に戻したら、変えた項目でなくなる (印が消える)
        var undone = now
        for change in SettingsUndo.restoring(before: ["DetectionLevel": .string("Balanced")], after: ["DetectionLevel": .string("Manual")]) { undone[change.key] = change.value }
        check(SettingsLayout.changedKeys(items, values: undone) == ["PredictionMinLength"] && SettingsLayout.shownKeys(items, query: "強さ", changedOnly: true, values: undone).isEmpty,
              "変更の印: 取り消しで既定の値に戻すと、変えた項目でなくなる")
        check(SettingsLayout.changedOnlyTitle(count: 3) == "変更した項目だけ (3)" && SettingsLayout.changedOnlyTitle(count: 0) == "変更した項目だけ (0)", "変更した項目だけ: 切り替えの名前に数を出す")
        check(SettingsLayout.noMatchMessage(query: " 　", changedOnly: true) == "既定から変えた設定はありません"
              && SettingsLayout.noMatchMessage(query: "強さ", changedOnly: true) == "変更した項目に一致する設定はありません"
              && SettingsLayout.noMatchMessage(query: "強さ", changedOnly: false) == "一致する設定はありません",
              "変更した項目だけ: 出す項目が無いときの文 (変えた項目が無い / 検索と合わせて一致なし / 検索だけ)")
        check(SettingsLayout.changedAccessibilityLabel("ライブ変換", changed: true) == "ライブ変換、既定から変更" && SettingsLayout.changedAccessibilityLabel("ライブ変換", changed: false) == "ライブ変換",
              "変更の印: 読み上げの名前に「既定から変更」を足す")
    }

    /// ユーザー辞書の貼り付け・ドロップ (要件 100 D5) と、読み直しを選んでいる画面・設定ファイルの変更に絞る決まり (要件 100 O17)。
    static func checkPasteAndPollingLogic(_ check: (Bool, String) -> Void) {
        let parsed = PastedWords.parse("きごう\t記号\t名詞\nめるたいぷ\tMeltype\n")
        check(parsed.keys == [WordKey(reading: "きごう", word: "記号"), WordKey(reading: "めるたいぷ", word: "Meltype")] && parsed.skippedLines == 0,
              "貼り付け: 読み Tab 語 (Tab 品詞) の行をまとめて読む")
        check(PastedWords.parse("あい\t愛\r\nかき\t柿\rさけ\t鮭").keys.map(\.word) == ["愛", "柿", "鮭"], "貼り付け: 改行は LF・CRLF・CR のどれでもよい")
        let commented = PastedWords.parse("!Microsoft IME Dictionary Tool\n# メモ\n\n   \nあい\t愛\n")
        check(commented.keys.map(\.word) == ["愛"] && commented.skippedLines == 0, "貼り付け: ! と # の行・空の行は飛ばし、数えない")
        let broken = PastedWords.parse("あい\n\t愛\nかき\t\nさけ\t鮭")
        check(broken.keys.map(\.word) == ["鮭"] && broken.skippedLines == 3, "貼り付け: 欄が足りない・読みか語が空の行は数えて飛ばす (\(broken.skippedLines))")
        check(PastedWords.parse(" あい \t\u{3000}愛 ").keys == [WordKey(reading: "あい", word: "愛")], "貼り付け: 読み・語の前後の空白 (全角も) を除く")
        let control = PastedWords.parse("あい\t愛\u{0}隠れた行\nかき\t柿\u{1B}")
        check(control.keys.isEmpty && control.skippedLines == 2, "貼り付け: 制御文字 (NUL・ESC) を含む行は飛ばす (本体へ渡すと NUL から後ろが切れるため)")
        let bom = PastedWords.parse("\u{FEFF}あい\t愛\nかき\t柿")
        check(bom.keys == [WordKey(reading: "あい", word: "愛"), WordKey(reading: "かき", word: "柿")] && bom.skippedLines == 0, "貼り付け: 先頭の BOM (U+FEFF) は落とす")
        let copied = [WordKey(reading: "きごう", word: "記号"), WordKey(reading: "かきくけこ", word: "柿")]
        check(PastedWords.parse(FfiFormat.formatKeys(copied)).keys == copied, "貼り付け: 一覧でコピーした行をそのまま貼り付けられる")
        check(!PastedWords.isTooLarge(String(repeating: "a", count: PastedWords.maxBytes)) && PastedWords.isTooLarge(String(repeating: "a", count: PastedWords.maxBytes + 1))
              && PastedWords.maxBytes == 20 * 1024 * 1024, "貼り付け: 取り込みと同じ 20 MB まで")

        let fake = FakeOperations()
        fake.words = [WordKey(reading: "まえから", word: "前から")]
        let pasted = PastedWords.parse("あい\t愛\nまえから\t前から\nかき\t柿\nかき\t柿\n")
        let added = fake.addMany(pasted.keys)
        check(added.added.map(\.word) == ["愛", "柿"] && fake.words.count == 3, "貼り付け: 登録済み・重ねて貼った語は飛ばし、新しい語だけ登録する")
        let undo = DictionaryChange.remove(added.added).perform(on: fake)
        check(undo.error == nil && fake.words == [WordKey(reading: "まえから", word: "前から")], "貼り付け: 1 回の取り消しで、貼り付けで登録した語だけが全部消える")
        let redo = undo.undo.map { $0.perform(on: fake) }
        check(redo?.error == nil && fake.words.map(\.word) == ["前から", "愛", "柿"], "貼り付け: やり直すと同じ位置に戻る")
        check(PastedWords.summary(pasted, added: 2) == "2 語を貼り付けて登録しました。2 語は登録済みか、登録できない語 (読みがかなでない・短すぎるなど) のため飛ばしました (⌘Z で元に戻せます)",
              "貼り付け: 状態の文 (登録した数・飛ばした語・⌘Z)")
        check(PastedWords.summary(broken, added: 1) == "1 語を貼り付けて登録しました。3 行は「読み [タブ] 単語」の形でないため飛ばしました (⌘Z で元に戻せます)", "貼り付け: 形でない行の数も出す")
        check(PastedWords.summary(pasted, added: 0).hasPrefix("貼り付けた 4 語は、どれも登録済みか") && !PastedWords.summary(pasted, added: 0).contains("⌘Z"), "貼り付け: 1 語も登録しなかったときは ⌘Z を案内しない")
        check(PastedWords.summary(PastedWords.parse("単語だけ\nもう1つ"), added: 0).hasPrefix("貼り付けられる行がありません"), "貼り付け: 読み Tab 語 の行が無いときの文")

        let txt = URL(fileURLWithPath: "/tmp/ime.txt")
        check(PastedWords.importableFile([txt]) == txt && PastedWords.importableFile([URL(fileURLWithPath: "/tmp/IME.TXT")]) != nil, "ドロップ: .txt のファイル 1 つは取り込む (大文字の拡張子も)")
        check(PastedWords.importableFile([]) == nil && PastedWords.importableFile([txt, URL(fileURLWithPath: "/tmp/b.txt")]) == nil
              && PastedWords.importableFile([URL(fileURLWithPath: "/tmp/dict.csv")]) == nil && PastedWords.importableFile([URL(string: "https://example.com/a.txt")!]) == nil,
              "ドロップ: 0 個・2 つ以上・.txt でない・ファイルでない URL は受けない")
        check(PastedWords.importableFile([URL(fileURLWithPath: "/tmp/words.txt", isDirectory: true)]) == nil && PastedWords.importableFile([URL(fileURLWithPath: "/tmp/words.txt/")]) == nil,
              "ドロップ: 名前が .txt のフォルダーは受けない")

        check(TabPolling.tabsToPoll(selected: 2, count: 5, windowVisible: true) == [2], "読み直し: 選んでいる画面だけ")
        check(TabPolling.tabsToPoll(selected: 2, count: 5, windowVisible: false).isEmpty && TabPolling.tabsToPoll(selected: 5, count: 5, windowVisible: true).isEmpty
              && TabPolling.tabsToPoll(selected: -1, count: 5, windowVisible: true).isEmpty, "読み直し: 窓が見えない・選んでいる画面が無いときは読まない")
        let stampA = FileStamp(modified: Date(timeIntervalSince1970: 100), size: 10, fileNumber: 1)
        let stampB = FileStamp(modified: Date(timeIntervalSince1970: 101), size: 10, fileNumber: 1)
        var watch = FileChangeWatch()
        let first = watch.changed(stampA)
        let same = watch.changed(stampA)
        let moved = watch.changed(stampB)
        check(first && !same && moved, "設定の読み直し: 初めては読み、印が同じなら読まず、変わったら読む")
        watch.invalidate()
        let reread = watch.changed(stampB)
        let settled = watch.changed(stampB)
        check(reread && !settled, "設定の読み直し: 反映しきれなかったときは、印が同じでも次にもう一度読む")
        var missing = FileChangeWatch()
        let missingFirst = missing.changed(nil)
        let missingAgain = missing.changed(nil)
        let appeared = missing.changed(stampA)
        let removed = missing.changed(nil)
        check(missingFirst && !missingAgain && appeared && removed, "設定の読み直し: ファイルが無いままなら読まず、できた・消えたら読む")

        // 印は実際のファイルで確かめる (一時フォルダーの中に作って消す)
        let folder = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("meltype-selftest-stamp-\(UUID().uuidString)")
        if (try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)) != nil {
            let file = folder.appendingPathComponent("config.json")
            let none = FileStamp.read(path: file.path)
            try? Data("{}".utf8).write(to: file)
            let written = FileStamp.read(path: file.path)
            let untouched = FileStamp.read(path: file.path)
            try? Data("{\"A\":1}".utf8).write(to: file)
            let grown = FileStamp.read(path: file.path)
            try? Data("{\"A\":2}".utf8).write(to: file, options: .atomic)
            let replaced = FileStamp.read(path: file.path)
            check(none == nil && written != nil && written == untouched, "ファイルの印: 無いときは nil、触らなければ同じ")
            check(grown != written && replaced != nil && replaced != grown, "ファイルの印: 書き換え (大きさが変わる)・置き換え (同じ大きさ) で変わる")
            try? FileManager.default.removeItem(at: folder)
        } else {
            // 作れたときと同じ数だけ数える (項目の数が環境で変わらないように)
            check(false, "ファイルの印: 一時フォルダーを作れない (無いときは nil、触らなければ同じ)")
            check(false, "ファイルの印: 一時フォルダーを作れない (書き換え・置き換えで変わる)")
        }
    }

    /// 左の一覧 (要件 190 第 4 段): 行の並び・記号・最後に開いた所と、窓の大きさを画面の切り替えで変えない決まり (要件 106)。
    static func checkSidebarLogic(_ check: (Bool, String) -> Void) {
        let groups = ["変換の基本", "英語と日本語の判定", "キー操作", "記号・句読点", "候補に出すもの", "辞書", "ログ"]
        let sections = Sidebar.sections(groups: groups)
        check(sections.map(\.title) == ["辞書", "設定", "困ったとき"], "左の一覧: 区切りは辞書・設定・困ったときの 3 つ")
        check(sections.map { $0.places.map(\.title) } == [
            ["ユーザー辞書", "専門用語集(サンプル)", "学習した語"],
            ["変換の基本", "英語と日本語の判定", "キー操作", "記号・句読点", "候補に出すもの", "辞書の登録提案"],
            ["判定を調べる", "ログ"],
        ], "左の一覧: 行の並び (ログは困ったときに置く) \(sections.map { $0.places.map(\.title) })")
        let places = sections.flatMap(\.places)
        check(Set(places.map(\.symbolName)).count == places.count && places.allSatisfy { $0.symbolName != "gearshape" }, "左の一覧: 記号は重ならず、設定の見出しは全部に専用の記号がある")
        // 本体に見出しが増えても落とさない (歯車で出す)
        let grown = Sidebar.sections(groups: groups + ["新しい見出し"])
        check(grown[1].places.last == .setting("新しい見出し") && SidebarPlace.setting("新しい見出し").symbolName == "gearshape", "左の一覧: 知らない見出しも設定に出す")
        let empty = Sidebar.sections(groups: [])
        check(empty[1].places == [.setting("")] && empty[1].places[0].title == "設定" && empty[2].places == [.judge], "左の一覧: 設定ファイルを読めないときは「設定」の 1 行だけ")

        // 前の版が覚えた「最後のタブ」(識別子だけ。設定の見出しは覚えていない) から、同じ画面が開く
        let old = ["user", "term", "learned", "judge", "settings"]
        check(SidebarPane.allCases.map(\.rawValue) == old, "最後に開いた所: 識別子と並び (⌘1〜⌘5) は前の版のタブと同じ")
        check(old.map { WindowState.place(tab: $0, setting: nil, groups: groups) } == [.user, .term, .learned, .judge, .setting("変換の基本")],
              "最後に開いた所: 前の版のタブから同じ画面が開く (設定はいちばん上の見出し)")
        check(places.allSatisfy { place in
            var setting: String?
            if case let .setting(group) = place { setting = group }
            return WindowState.place(tab: place.pane.rawValue, setting: setting, groups: groups) == place
        }, "最後に開いた所: どの行も、覚えて開き直すと同じ行に戻る")
        check(WindowState.place(tab: nil, setting: "キー操作", groups: groups) == .user && WindowState.place(tab: "removed", setting: nil, groups: groups) == .user
              && WindowState.place(tab: "settings", setting: "無くなった見出し", groups: groups) == .setting("変換の基本")
              && WindowState.place(tab: "settings", setting: "キー操作", groups: []) == .setting(""),
              "最後に開いた所: 覚えていない・今は無い画面ならユーザー辞書、無い見出しなら設定のいちばん上")

        let minimum = CGSize(width: 780, height: 532)
        let before = CGRect(x: 270, y: 127, width: 900, height: 700)
        check(WindowState.frameToKeep(expected: before, actual: before, minimum: minimum) == nil
              && WindowState.frameToKeep(expected: before, actual: CGRect(x: 270, y: 127, width: 900.3, height: 699.8), minimum: minimum) == nil,
              "窓の大きさ: 変わっていない・0.5pt 未満の差なら何もしない")
        check(WindowState.frameToKeep(expected: before, actual: CGRect(x: 270, y: 127, width: 768, height: 700), minimum: minimum) == before,
              "窓の大きさ: 画面を切り替えて窓が縮んだら、前の大きさに戻す")
        check(WindowState.frameToKeep(expected: before, actual: CGRect(x: 270, y: 75, width: 900, height: 752), minimum: minimum) == before,
              "窓の大きさ: ツールバーの分だけ下へ伸びたら、前の枠に戻す (開くたびに伸びない)")
        // 前の版で最小 (枠 780×480) にして覚えた枠: ツールバーの付いた今の最小より小さいので、最小まで広げる (広げた後はそのまま)
        let small = CGRect(x: 100, y: 300, width: 780, height: 480)
        let raised = WindowState.frameToKeep(expected: small, actual: small, minimum: minimum)
        check(raised == CGRect(x: 100, y: 248, width: 780, height: 532) && raised?.maxY == small.maxY
              && WindowState.frameToKeep(expected: small, actual: CGRect(x: 100, y: 248, width: 780, height: 532), minimum: minimum) == nil,
              "窓の大きさ: 前の枠が今の最小より小さければ最小まで (上端は動かさない)")
        check(WindowState.frameToKeep(expected: .zero, actual: before, minimum: minimum) == nil, "窓の大きさ: 前の枠が分からない (大きさ 0) なら何もしない")
    }

    /// 登録・取り込みで増えた行を光らせる決まり (要件 107): 経過時間 → 濃さ、光らせる語 → 画面に出ている行の番号。
    static func checkRowFlashLogic(_ check: (Bool, String) -> Void) {
        check(RowFlash.duration == 0.6 && RowFlash.level(elapsed: 0, reduceMotion: false) == 1
              && RowFlash.level(elapsed: 0.6, reduceMotion: false) == 0 && RowFlash.level(elapsed: 5, reduceMotion: false) == 0,
              "時間: 光りは始めがいちばん濃く、0.6 秒で透明になる")
        let samples = stride(from: 0.0, through: 0.6, by: 0.05).map { RowFlash.level(elapsed: $0, reduceMotion: false) }
        let middle = RowFlash.level(elapsed: 0.3, reduceMotion: false)
        check(zip(samples, samples.dropFirst()).allSatisfy { pair in pair.0 >= pair.1 } && middle > 0 && middle < 1
              && RowFlash.level(elapsed: 0.1, reduceMotion: false) > 0.8,
              "時間: 光りは時間とともに薄くなり (途中で濃くならない)、始めは濃さを保つ")
        check([0, 0.1, 0.3, 0.59].allSatisfy { RowFlash.level(elapsed: $0, reduceMotion: true) == 0 }, "時間: 視差効果を減らすなら、いつでも濃さ 0 (光らせない)")
        let odd = [RowFlash.level(elapsed: -1, reduceMotion: false), RowFlash.level(elapsed: .nan, reduceMotion: false),
                   RowFlash.level(elapsed: .infinity, reduceMotion: false), RowFlash.level(elapsed: 0.1, duration: 0, reduceMotion: false)]
        check(odd == [1, 0, 0, 0], "時間: 負の経過時間は 1、NaN・無限・長さ 0 は 0 (0〜1 に収める)")

        let letters = ["a", "b", "c", "d", "e"]
        check(RowFlash.rows(flashing: ["b", "d"], shown: 0..<5, rowCount: letters.count, key: { letters[$0] }) == [1, 3], "光り: 光らせる語の行の番号 (昇順)")
        // 式を 1 つずつ分けてから比べる (&& で長くつなぐと、型チェックが時間切れになることがある)
        let outside: [Int] = RowFlash.rows(flashing: ["a", "d"], shown: 2..<4, rowCount: letters.count, key: { letters[$0] })
        let overflow: [Int] = RowFlash.rows(flashing: ["e", "z"], shown: 3..<100, rowCount: letters.count, key: { letters[$0] })
        let noKeys: [Int] = RowFlash.rows(flashing: Set<String>(), shown: 0..<5, rowCount: letters.count, key: { letters[$0] })
        let noRows: [Int] = RowFlash.rows(flashing: ["a"], shown: 0..<5, rowCount: 0, key: { _ -> String? in "a" })
        check(outside == [3] && overflow == [4] && noKeys.isEmpty && noRows.isEmpty,
              "光り: 画面の外の行・一覧に無い語は数えず、範囲が一覧からはみ出しても一覧の中だけを見る")

        // 並べ替え・検索で行が動いても、同じ語の行を光らせる (行の番号でなく語で覚える)
        let list = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
        list.replace(FfiFormat.parseUserEntries("かきくけこ\t書\nあいうえお\t愛\nさしすせそ\tSAS\nあいう\t藍"))
        let added: Set<WordKey> = [WordKey(reading: "あいうえお", word: "愛"), WordKey(reading: "さしすせそ", word: "SAS")]
        func flashing() -> [String] {
            RowFlash.rows(flashing: added, shown: 0..<list.visible.count, rowCount: list.visible.count, key: { list.visible[$0].key }).map { list.visible[$0].word }
        }
        let byOrder = flashing()
        list.sort = SortSpec(column: .reading, ascending: true)
        list.apply()
        let byReading = flashing()
        let byReadingRows = RowFlash.rows(flashing: added, shown: 0..<list.visible.count, rowCount: list.visible.count, key: { list.visible[$0].key })
        list.query = "あいう"
        list.apply()
        let searched = flashing()
        check(byOrder == ["SAS", "愛"] && byReading == ["愛", "SAS"] && byReadingRows == [1, 3] && searched == ["愛"],
              "光り: 並べ替え・検索の絞り込みで行が動いても、増えた語の行だけを光らせる (隠れた語は光らない)")

        var state = RowFlashState<String>()
        check(state.level(of: "a", at: 0, reduceMotion: false) == 0 && state.isFinished(at: 0) && !state.isWaiting, "状態: 何も光らせていなければ濃さ 0・光り終えている")
        state.set(["a"])
        let waiting = state.level(of: "a", at: 100, reduceMotion: false)
        let waitingReduced = state.level(of: "a", at: 100, reduceMotion: true)
        check(state.isWaiting && waiting == 1 && waitingReduced == 0 && !state.isFinished(at: 100), "状態: 時計を動かすまで (シートの間) は濃いまま待つ (視差効果を減らすなら 0)")
        state.start(at: 10)
        let other = state.level(of: "b", at: 10.1, reduceMotion: false)
        check(!state.isWaiting && state.level(of: "a", at: 10.3, reduceMotion: false) == RowFlash.level(elapsed: 10.3 - 10, reduceMotion: false) && other == 0
              && !state.isFinished(at: 10.5) && state.isFinished(at: 10.75), "状態: 動かしてから 0.6 秒で光り終える (光らせる語でなければ 0)")
        state.set(["b"])
        state.start(at: 20)
        let replacedOld = state.level(of: "a", at: 20, reduceMotion: false)
        let replacedNew = state.level(of: "b", at: 20, reduceMotion: false)
        state.clear()
        check(replacedOld == 0 && replacedNew == 1 && state.keys.isEmpty && state.isFinished(at: 20), "状態: 入れ替えると前の語は濃さ 0、止めると光らせる語が無く光り終えている")
        var empty = RowFlashState<String>()
        empty.set([])
        empty.start(at: 0)
        check(!empty.isWaiting && empty.isFinished(at: 0) && empty.level(at: 0, reduceMotion: false) == 0, "状態: 光らせる語が無ければ時計を動かさない")
    }

    /// すべての辞書から探す (要件 108 D11): 出どころの文字・開く画面・探す・並べる・件数の上限。
    static func checkGlobalSearchLogic(_ check: (Bool, String) -> Void) {
        let it = TermDomainInfo(id: "it", name: "IT・情報処理", count: 3, enabled: true)
        let medical = TermDomainInfo(id: "medical", name: "医療", count: 1, enabled: false)
        let mine = TermDomainInfo(id: "user-1", name: "仕事", count: 1, enabled: true, isUser: true)
        let origins: [GlobalSearchOrigin] = [
            .user,
            .term(domainID: "it", domainName: "IT・情報処理", enabled: true, isUser: false, excluded: false),
            .term(domainID: "it", domainName: "IT・情報処理", enabled: false, isUser: false, excluded: true),
            .term(domainID: "user-1", domainName: "仕事", enabled: true, isUser: true, excluded: false),
            .term(domainID: "noname", domainName: "", enabled: true, isUser: false, excluded: true),
            .excluded,
            .learned(english: true, active: true),
            .learned(english: false, active: false),
        ]
        let labels = origins.map(\.label)
        check(labels == ["ユーザー辞書", "専門用語: IT・情報処理", "専門用語: IT・情報処理 (分野が OFF・除外中)", "自作の専門用語: 仕事", "専門用語: noname (除外中)",
                         "除外中 (今の分野には無い語)", "学習: 英字のまま", "学習: かなにする (2 回目待ち)"],
              "すべての辞書から探す: 出どころの文字 (分野の名前・OFF・除外中・自作・学習の扱い・2 回目待ち) \(labels)")
        check(origins.map(\.pane) == [.user, .term, .term, .term, .term, .term, .learned, .learned],
              "すべての辞書から探す: 行を開く画面は、ユーザー辞書・専門用語集 (除外した語も)・学習した語のどれか")

        let index = GlobalSearchIndex(
            user: [UserEntry(key: WordKey(reading: "ぎっとはぶ", word: "GitHub"), order: 0), UserEntry(key: WordKey(reading: "ぎっと", word: "Git"), order: 1),
                   UserEntry(key: WordKey(reading: "あいう", word: "愛宇"), order: 2)],
            terms: [
                (domain: it, words: [TermWord(key: WordKey(reading: "ぎっとはぶ", word: "GitHub"), note: "", excluded: true, order: 0),
                                     TermWord(key: WordKey(reading: "あぎっと", word: "アギット"), note: "", excluded: false, order: 1),
                                     TermWord(key: WordKey(reading: "りぽじとり", word: "リポジトリ"), note: "gitの置き場", excluded: false, order: 2)]),
                (domain: medical, words: [TermWord(key: WordKey(reading: "ぎっと", word: "ギット"), note: "", excluded: false, order: 0)]),
                (domain: mine, words: [TermWord(key: WordKey(reading: "ぎっとらぼ", word: "GitLab"), note: "", excluded: false, order: 0)]),
            ],
            excluded: [WordKey(reading: "ぎっとはぶ", word: "GitHub"), WordKey(reading: "ぎっとはぶ", word: "GitHub"), WordKey(reading: "ふるいご", word: "古い語")],
            learned: [LearnedWord(word: "git", english: true, count: 3, used: .distantPast, active: true),
                      LearnedWord(word: "gitto", english: false, count: 1, used: .distantPast, active: false)])
        check(index.count == 3 + 5 + 1 + 2, "すべての辞書から探す: 出どころごとに 1 行 (分野の語として出た除外中の語は、除外した語の一覧から重ねて出さない) \(index.count)")
        let git = index.search("ぎっと")
        check(git.rows.map(\.match) == [.exact, .exact, .prefix, .prefix, .prefix, .contains] && git.total == 6,
              "すべての辞書から探す: 完全一致 → 前方一致 → 部分一致の順 \(git.rows.map(\.word))")
        check(git.rows.map(\.word) == ["Git", "ギット", "GitHub", "GitHub", "GitLab", "アギット"],
              "すべての辞書から探す: 同じ合い方の中は出どころの順 (ユーザー辞書 → 専門用語集の分野の順)・同じ出どころは読みの順 \(git.rows.map(\.word))")
        check(git.rows.filter { $0.word == "GitHub" }.map(\.origin.label) == ["ユーザー辞書", "専門用語: IT・情報処理 (除外中)"],
              "すべての辞書から探す: ユーザー辞書と専門用語集の同じ語は 2 行で並び、除外中が分かる (「登録したのに出ない」の原因)")
        check(git.rows.contains { $0.origin.label == "専門用語: 医療 (分野が OFF)" }, "すべての辞書から探す: OFF の分野の語も探す (OFF と分かる)")
        check(index.search("ギット") == git,
              "すべての辞書から探す: カタカナで探してもひらがなの読みに当たる (各画面の検索と同じそろえ方)")
        let letters = index.search("ＧＩＴ")
        check(letters.rows.first?.word == "Git" && letters.rows.first?.match == .exact && letters.rows.contains { $0.origin == .learned(english: true, active: true) },
              "すべての辞書から探す: 全角・大文字の英字でも、語・学習した語 (小文字) に当たる \(letters.rows.map(\.word))")
        check(index.search("gitto").rows.map(\.origin.label) == ["学習: かなにする (2 回目待ち)"] && index.search("gitto").rows.first?.reading == ""
              && index.search("gitto").rows.first.map(GlobalSearch.readingText) == "—",
              "すべての辞書から探す: 学習した語は読みが無い (読みの列は「—」)")
        check(index.search("ふるいご").rows.map(\.origin) == [.excluded], "すべての辞書から探す: 今の分野に無い除外した語も出す (「除外中 (今の分野には無い語)」)")
        // 本体の除外は (読み, 語) の完全一致 (大文字小文字も区別) なので、大文字小文字だけ違う除外語は分野の語とは別の語として出す
        let caseIndex = GlobalSearchIndex(
            user: [],
            terms: [(domain: it, words: [TermWord(key: WordKey(reading: "ぎっとはぶ", word: "GitHub"), note: "", excluded: true, order: 0)])],
            excluded: [WordKey(reading: "ぎっとはぶ", word: "GitHub"), WordKey(reading: "ぎっとはぶ", word: "github")],
            learned: [])
        let caseRows = caseIndex.search("github").rows
        check(caseIndex.count == 2 && caseRows.map(\.word) == ["GitHub", "github"]
              && caseRows.map(\.origin.label) == ["専門用語: IT・情報処理 (除外中)", "除外中 (今の分野には無い語)"],
              "すべての辞書から探す: 大文字小文字だけ違う除外語 (github) は、分野の GitHub と別に「今の分野には無い語」として出る (本体と同じ完全一致) \(caseRows.map(\.word))")
        check(index.search("置き場").rows.map(\.word) == ["リポジトリ"] && index.search("置き場").rows.first?.match == .note,
              "すべての辞書から探す: 専門用語の注記だけに含む語は、いちばん下 (注記だけの一致)")
        check(index.search("ぎっと はぶ").rows.map(\.word) == ["GitHub", "GitHub"] && index.search("ぎっと ない").total == 0,
              "すべての辞書から探す: 空白で区切ると、すべてを含む語だけ (各画面の検索と同じ)")
        check(index.search("").total == 0 && index.search(" \u{3000} ").rows.isEmpty, "すべての辞書から探す: 検索の文字が空なら何も出さない")

        // 件数の上限: 何万語でも上から 200 件まで出し、残りは数だけ。完全一致の行は、出どころの順で後ろ (学習した語) にあっても先頭に来る
        let many = (0..<30_000).map { UserEntry(key: WordKey(reading: "かき\($0)", word: "柿\($0)"), order: $0) }
        let big = GlobalSearchIndex(user: many, terms: [], excluded: [], learned: [LearnedWord(word: "かき", english: false, count: 1, used: .distantPast, active: true)])
        let capped = big.search("かき")
        check(capped.rows.count == GlobalSearchIndex.defaultLimit && GlobalSearchIndex.defaultLimit == 200 && capped.total == 30_001 && capped.more == 29_801,
              "すべての辞書から探す: 数万語でも上から 200 件まで、残りは「さらに n 件」 (\(capped.rows.count) / \(capped.total))")
        check(capped.rows.first?.origin == .learned(english: false, active: true) && capped.rows.first?.match == .exact
              && capped.rows.dropFirst().allSatisfy { $0.match == .prefix && $0.origin == .user },
              "すべての辞書から探す: 上限で切っても、完全一致の行が先頭に残る")
        check(big.search("かき", limit: 3).rows.count == 3 && big.search("かき", limit: 0).rows.isEmpty, "すべての辞書から探す: 上限を変えられる (0 なら出さない)")

        check(GlobalSearch.summary(.empty, query: "").hasPrefix("読み・語を入れると") && GlobalSearch.summary(.empty, query: "ぎっと") == "見つかりません"
              && GlobalSearch.summary(git, query: "ぎっと") == "6 件"
              && GlobalSearch.summary(capped, query: "かき") == "30001 件のうち上から 200 件 (さらに 29801 件。語を足すと絞れます)",
              "すべての辞書から探す: 件数の文 (空・見つからない・n 件・さらに n 件)")

        let someUser = [UserEntry(key: WordKey(reading: "かき", word: "柿"), order: 0)]
        check(GlobalSearch.unreadableNotice(user: [], userProblem: nil, learned: [], domains: []) == nil
              && GlobalSearch.unreadableNotice(user: someUser, userProblem: nil, learned: [], domains: []) == nil,
              "すべての辞書から探す: 読めていれば (空でも) 「読めなかったので…」は出さない")
        check(GlobalSearch.unreadableNotice(user: [], userProblem: "読めない理由", learned: nil, domains: ["医療"])
              == "読めなかったので探していないもの: ユーザー辞書、学習した語、専門用語集「医療」"
              && GlobalSearch.unreadableNotice(user: nil, userProblem: nil, learned: [], domains: []) == "読めなかったので探していないもの: ユーザー辞書",
              "すべての辞書から探す: 読めなかったものを並べる (ユーザー辞書は、空で理由があるときも)")
        check(GlobalSearch.unreadableNotice(user: someUser, userProblem: "途中で読めなくなった", learned: [], domains: []) == nil,
              "すべての辞書から探す: 前に読めた語が残っていて探しているときは「探していない」と出さない")
    }

    /// ユーザー辞書の書き出しの形式 (要件 109): 本体に渡す数・拡張子・形式を選び直したときの名前・状態の文。
    static func checkExportFormatLogic(_ check: (Bool, String) -> Void) {
        check(ExportFormat.allCases.map(\.rawValue) == [0, 1, 2], "書き出しの形式: 本体 (C# の UserDictionaryExportFormat) に渡す数 0・1・2")
        check(ExportFormat.allCases.map(\.fileExtension) == ["txt", "txt", "plist"], "書き出しの形式: 拡張子は Microsoft IME・Google が .txt、テキスト置換が .plist")
        check(Set(ExportFormat.allCases.map(\.title)).count == 3 && ExportFormat.allCases.allSatisfy({ !$0.panelMessage.isEmpty }), "書き出しの形式: ポップアップの名前が重ならず、説明がある")
        check(ExportFormat.msIme.defaultFileName(dateText: "20261216") == "Meltype-ユーザー辞書-20261216.txt"
              && ExportFormat.textSubstitution.defaultFileName(dateText: "20261216") == "Meltype-ユーザー辞書-20261216.plist", "書き出しの形式: 最初の名前は今までと同じ (plist は拡張子だけ違う)")
        let name = "Meltype-ユーザー辞書-20261216.txt"
        check(ExportFormat.textSubstitution.renamed(name) == "Meltype-ユーザー辞書-20261216.plist"
              && ExportFormat.google.renamed(ExportFormat.textSubstitution.renamed(name)) == name && ExportFormat.msIme.renamed(name) == name,
              "書き出しの形式: 選び直すと .txt と .plist を付け替える (同じ拡張子ならそのまま)")
        check(ExportFormat.msIme.renamed("辞書.PLIST") == "辞書.txt" && ExportFormat.textSubstitution.renamed("辞書") == "辞書.plist"
              && ExportFormat.textSubstitution.renamed("辞書.v2.csv") == "辞書.v2.csv.plist", "書き出しの形式: 大文字の拡張子も付け替え、拡張子なし・ほかの拡張子は後ろに足す")
        check(ExportFormat.textSubstitution.renamed(".txt") == "Meltype-ユーザー辞書.plist" && ExportFormat.google.renamed("") == "Meltype-ユーザー辞書.txt",
              "書き出しの形式: 拡張子を除くと空になる名前は、頭の名前を使う (点で始まる見えないファイルにしない)")
        check(ExportFormat.google.summary(count: 2, skipped: 0, fileName: "a.txt") == "2 語を書き出しました (Google 日本語入力の形式): a.txt",
              "書き出しの形式: 状態の文 (語の数・形式・ファイル名)")
        check(ExportFormat.textSubstitution.summary(count: 1, skipped: 2, fileName: "b.plist").hasSuffix("(2 語は、この形式で書けない文字を含むため飛ばしました)"),
              "書き出しの形式: 飛ばした語があれば数を添える")
    }

    /// 裏のスレッドでの取り込み・大きな一覧の読み直しと、検索を軽くする決まり (要件 110)。
    /// 結果を変えずに速くする変更なので、前の計算 (referenceRowList・referenceLearned) を参照として残し、並びが同じことを確かめる。
    static func checkBackgroundLogic(_ check: (Bool, String) -> Void) {
        // 決まった乱数 (線形合同法) で、検索の語が当たったり外れたりする一覧を作る
        var seed: UInt64 = 0x110
        func next(_ bound: Int) -> Int {
            seed = seed &* 6_364_136_223_846_793_005 &+ 1_442_695_040_888_963_407
            return Int((seed >> 33) % UInt64(bound))
        }
        let readingParts = ["ほけん", "かい", "しゃ", "ほ", "けん", "ご", "あい", "う"]
        let wordParts = ["保険", "会社", "AB", "ab", "ＡＢ", "ホケン", "介護", "Sas", "証"]
        var userText: [String] = []
        for _ in 0..<400 {
            let reading = (0..<(1 + next(3))).map { _ in readingParts[next(readingParts.count)] }.joined()
            let word = (0..<(1 + next(2))).map { _ in wordParts[next(wordParts.count)] }.joined()
            userText.append("\(reading)\t\(word)")
        }
        let userRows = FfiFormat.parseUserEntries(userText.joined(separator: "\n"))
        let queries = ["", "ほけん", "ホケン", "ほ", "けん しゃ", "ＡＢ", "ab", "保険", "う", "ほけん\u{3000}会社", "zz", "  ", "ほけんかい"]
        var sorts: [SortSpec] = []
        for column in SortColumn.allCases { for ascending in [true, false] { sorts.append(SortSpec(column: column, ascending: ascending)) } }
        let userList = RowList<UserEntry>(sort: sorts[0])
        userList.replace(userRows)
        var mismatches: [String] = []
        var cases = 0
        for query in queries {
            for sort in sorts {
                userList.query = query
                userList.sort = sort
                userList.apply()
                cases += 1
                if userList.visible.map(\.order) != referenceRowList(userRows, query: query, sort: sort, include: nil).map(\.order) {
                    mismatches.append("\(query)/\(sort.column.rawValue)/\(sort.ascending)")
                }
            }
        }
        check(userRows.count == 400 && mismatches.isEmpty, "関連度: 絞った後の行だけで計算しても、並びが前の計算 (全部の行の関連度) と同じ (ユーザー辞書 \(cases) 通り) \(mismatches.prefix(3))")

        // 注記・除外・絞り込み (include) のある専門用語の一覧でも同じ
        let notes = ["", "道路", "保険の注記", "ab"]
        let termRows = userRows.prefix(200).enumerated().map { TermWord(key: $0.element.key, note: notes[$0.offset % notes.count], excluded: $0.offset % 5 == 0, order: $0.offset) }
        let termList = RowList<TermWord>(sort: sorts[0])
        termList.replace(Array(termRows))
        let include: (TermWord) -> Bool = { !$0.excluded }
        let filters: [((TermWord) -> Bool)?] = [nil, include]
        var termMismatches: [String] = []
        for query in queries + ["道路", "注記 ほ"] {
            for sort in sorts {
                for filter in filters {
                    termList.query = query
                    termList.sort = sort
                    termList.include = filter
                    termList.apply()
                    if termList.visible.map(\.order) != referenceRowList(Array(termRows), query: query, sort: sort, include: filter).map(\.order) {
                        termMismatches.append("\(query)/\(sort.column.rawValue)/\(sort.ascending)/\(filter == nil ? "全部" : "使う語")")
                    }
                }
            }
        }
        check(termMismatches.isEmpty, "関連度: 注記・絞り込みのある専門用語の一覧でも、並びが前の計算と同じ \(termMismatches.prefix(3))")

        // 関連度は渡した行だけを計算する (渡さない行は 0 のまま。前の計算なら 4 になる行)
        let readings = ["ほけん", "かいご", "ほけんしょう"], texts = ["保険", "介護", "保険証"]
        let partial = ListRelevance.scores(of: [0, 2], rowCount: 3, keywords: ["ほけん"], readings: readings, words: texts)
        let skipped = ListRelevance.score(reading: "かいご", word: "介護", keywords: ["ほけん"])
        let outOfRange = ListRelevance.scores(of: [-1, 5], rowCount: 2, keywords: ["ほけん"], readings: readings, words: texts)
        // 式を 1 つずつ分けてから比べる (&& で長くつなぐと、型チェックが時間切れになることがある)
        let expectedPartial: [Int] = [0, 0, 1]
        let expectedOutOfRange: [Int] = [0, 0]
        let partialOK = partial == expectedPartial
        let outOfRangeOK = outOfRange == expectedOutOfRange
        check(partialOK && skipped == 4 && outOfRangeOK, "関連度: 絞り込みで残った行だけを計算する (残らない行・範囲の外は計算しない)")
        check(ListRelevance.score(reading: "ほけん", word: "保険", keywords: ["ほけん", "保"]) == 2 && ListRelevance.score(reading: "かいご", word: "介護", keywords: []) == 0,
              "関連度: キーワードごとの値の合計 (完全一致 0 + 語の前方一致 2)")

        // 検索・並べ替えの鍵を先に作って (裏のスレッドで) 入れ替えても、同じ一覧になる
        // 裏のスレッドの結果は箱で受ける (閉包の中で外の var を書き換えると、並行処理の検査に掛かるため)
        final class PreparedBox { var value: RowList<UserEntry>.Prepared? }
        let box = PreparedBox()
        let done = DispatchSemaphore(value: 0)
        DispatchQueue.global(qos: .userInitiated).async {
            box.value = RowList<UserEntry>.prepare(userRows)
            done.signal()
        }
        let finished = done.wait(timeout: .now() + 10) == .success
        let prepared = box.value
        let fromPrepared = RowList<UserEntry>(sort: SortSpec(column: .order, ascending: false))
        if let prepared { fromPrepared.replace(prepared) }
        fromPrepared.query = "ほけん"
        fromPrepared.apply()
        userList.query = "ほけん"
        userList.sort = SortSpec(column: .order, ascending: false)
        userList.include = nil
        userList.apply()
        let preparedCount = prepared?.rows.count ?? -1
        let sameAll: Bool = fromPrepared.all.map(\.order) == userList.all.map(\.order)
        let sameVisible: Bool = fromPrepared.visible.map(\.order) == userList.visible.map(\.order)
        check(finished && preparedCount == userRows.count && sameAll && sameVisible && !userList.visible.isEmpty,
              "一覧: 裏のスレッドで作った鍵 (prepare) に入れ替えても、replace と同じ一覧・同じ並び")

        // 学習した語: そろえた語を replace のときだけ作っても、検索・絞り込み・並べ替えの結果が前の計算と同じ
        let base = Date(timeIntervalSince1970: 1_790_000_000)
        let letters = ["a", "B", "ｃ", "Ｄ", "ab", "kou", "KYO", "x"]
        var learned: [LearnedWord] = []
        var usedWords = Set<String>()
        while learned.count < 300 {
            let word = (0..<(2 + next(3))).map { _ in letters[next(letters.count)] }.joined() + "\(learned.count % 7)"
            guard usedWords.insert(word).inserted else { continue }
            // 使った時刻・回数はわざと重ねる (同じ値のときの並びも比べる)
            let used = next(10) == 0 ? Date.distantPast : base.addingTimeInterval(Double(next(40)) * 3600)
            learned.append(LearnedWord(word: word, english: next(2) == 0, count: 1 + next(5), used: used, active: next(4) != 0))
        }
        let learnedList = LearnedWordList()
        learnedList.replace(learned)
        var learnedMismatches: [String] = []
        var learnedCases = 0
        for query in ["", "a", "Ａ", " ab ", "KOU", "ｋｙｏ", "zz", "b3", "  "] {
            for filter in LearnedFilter.allCases {
                for column in LearnedSortColumn.allCases {
                    for ascending in [true, false] {
                        learnedList.query = query
                        learnedList.filter = filter
                        learnedList.column = column
                        learnedList.ascending = ascending
                        learnedList.apply()
                        learnedCases += 1
                        if learnedList.visible != referenceLearned(learned, query: query, filter: filter, column: column, ascending: ascending) {
                            learnedMismatches.append("\(query)/\(filter)/\(column.rawValue)/\(ascending)")
                        }
                    }
                }
            }
        }
        check(learned.count == 300 && learnedMismatches.isEmpty, "学習した語: そろえた語を一覧が変わったときだけ作っても、結果が前の計算と同じ (\(learnedCases) 通り) \(learnedMismatches.prefix(3))")
        // 違う行で 2 回目の replace をしても、そろえた語を作り直して結果が前の計算と同じ (作り直し忘れなら、前の行のそろえた語で検索してしまう)
        var replaced: [LearnedWord] = Array(learned.dropFirst(100).reversed())
        for (index, word) in ["ZZz1", "ｚｚ2", "KyouZZ"].enumerated() {
            replaced.insert(LearnedWord(word: word, english: true, count: 1, used: base, active: index != 1), at: index * 50)
        }
        learnedList.replace(replaced)
        var replacedMismatches: [String] = []
        for query in ["", "zz", "Ｚ", "a", " ab ", "KOU", "b3"] {
            for filter in LearnedFilter.allCases {
                learnedList.query = query
                learnedList.filter = filter
                learnedList.column = .word
                learnedList.ascending = true
                learnedList.apply()
                if learnedList.visible != referenceLearned(replaced, query: query, filter: filter, column: .word, ascending: true) {
                    replacedMismatches.append("\(query)/\(filter)")
                }
            }
        }
        learnedList.query = "zz"
        learnedList.filter = .all
        learnedList.apply()
        let zzCount = learnedList.visible.count
        check(replaced.count == 203 && zzCount == 3 && replacedMismatches.isEmpty,
              "学習した語: 違う行で 2 回目の replace をしても、結果が前の計算と同じ (そろえた語を作り直す) \(replacedMismatches.prefix(3))")
        let small = [LearnedWord(word: "ABC", english: true, count: 1, used: base, active: true), LearnedWord(word: "ｘｙ", english: false, count: 1, used: base, active: false)]
        let smallWords = LearnedWordList.searchWords(small)
        let byNeedle = LearnedWordList.matchingIndices(searchWords: smallWords, rows: small, query: " Ｂ ", filter: .all)
        let byFilter = LearnedWordList.matchingIndices(searchWords: smallWords, rows: small, query: "", filter: .waiting)
        let stale = LearnedWordList.matchingIndices(searchWords: [], rows: small, query: "a", filter: .all)
        let expectedWords: [String] = ["abc", "xy"]
        let wordsOK = smallWords == expectedWords
        let needleOK = byNeedle == [0]
        let filterOK = byFilter == [1]
        check(wordsOK && needleOK && filterOK && stale.isEmpty,
              "学習した語: そろえた語で検索・絞り込み (そろえた語が足りない行は検索に合わない扱い)")

        // 取り込みは 1 度に 1 つ・取り込みの途中の終了は終わるまで待つ
        var gate = ImportGate()
        let first = gate.begin()
        let second = gate.begin()
        let quitWhileRunning = gate.requestQuit()
        let waiting = gate.isQuitWaiting
        let endedForQuit = gate.end()
        check(first && !second && !quitWhileRunning && waiting && endedForQuit && !gate.isRunning && !gate.isQuitWaiting,
              "取り込み: 取り込み中は二重に始めない。終了を頼まれたら、終わったときに終了を進める")
        let quitIdle = gate.requestQuit()
        let again = gate.begin()
        let endedNormally = gate.end()
        check(quitIdle && again && !endedNormally && !gate.isRunning, "取り込み: 取り込み中でなければすぐ終えてよい。終われば次の取り込みを始められる")
    }

    /// 取り込む前の確認 (要件 113): 本体の JSON の読み取りと、シートの文。
    static func checkImportPreviewLogic(_ check: (Bool, String) -> Void) {
        let json = """
        {"new":8,"existing":2,"skipped":4,"encoding":"UTF-16",\
        "newWords":[{"line":1,"reading":"めるたいぷ","word":"Meltype"},{"line":3,"reading":"きごうとう","word":"記号等"}],\
        "skippedLines":[{"line":4,"reason":"形が合いません","text":"タブの無い行"},{"line":7,"reason":"単語が空です","text":"  "}]}
        """
        let parsed = ImportPreview.parse(json)
        let countsRead: Bool = parsed.map { $0.newCount == 8 && $0.existingCount == 2 && $0.skippedCount == 4 && $0.encoding == "UTF-16" } ?? false
        let firstWordRead: Bool = parsed?.newWords.first == ImportPreview.NewWord(line: 1, reading: "めるたいぷ", word: "Meltype")
        let skippedLinesRead: [Int] = parsed?.skippedLines.map { $0.line } ?? []
        let firstReason: String = parsed?.skippedLines.first?.reason ?? ""
        check(countsRead && firstWordRead && skippedLinesRead == [4, 7] && firstReason == "形が合いません",
              "取り込みの確認: 本体の JSON を読める (数・新しい語・飛ばす行と理由)")
        let broken = ImportPreview.parse("{ 壊れた")
        let negative = ImportPreview.parse("{\"new\":-1,\"existing\":0,\"skipped\":0,\"encoding\":\"UTF-8\",\"newWords\":[],\"skippedLines\":[]}")
        let tooMany = ImportPreview.parse("{\"new\":0,\"existing\":0,\"skipped\":0,\"encoding\":\"UTF-8\",\"newWords\":[{\"line\":1,\"reading\":\"あい\",\"word\":\"愛\"}],\"skippedLines\":[]}")
        let missingKey = ImportPreview.parse("{\"new\":1,\"existing\":0,\"skipped\":0,\"encoding\":\"UTF-8\"}")
        check(broken == nil && negative == nil && tooMany == nil && missingKey == nil, "取り込みの確認: 壊れた・数が負・先頭の行が数より多い・欄の足りない JSON は nil")
        guard let preview = parsed else { return }
        let title = preview.title(fileName: "辞書.txt")
        check(preview.canImport && title == "「辞書.txt」から 8 語を取り込みますか？", "取り込みの確認: 見出しにファイル名と新しく入る語の数 \(title)")
        let summaryLines = preview.summary.components(separatedBy: "\n")
        let expectedSummary: [String] = ["新しく入る語: 8", "すでに登録済みの語: 2", "飛ばす行: 4", "文字コード: UTF-16"]
        let summaryHead = Array(summaryLines.prefix(4)) == expectedSummary
        let saysUnchanged = preview.summary.contains("「取り込む」を押すまで、ユーザー辞書は変わりません。")
        let formNote = preview.summary.contains("文字コード (UTF-8 か UTF-16) と形")
        check(summaryHead && saysUnchanged && !formNote,
              "取り込みの確認: 説明に数・文字コード・押すまで変わらないこと (飛ばす行が少なければ形の注意は出さない) \(summaryLines)")
        // テキスト置換の plist は英字の置換を飛ばすのがふつうなので、飛ばす行が多くても形の注意は出さず、取り込む決まりを書く
        let substitution = ImportPreview.parse("{\"new\":1,\"existing\":0,\"skipped\":3,\"encoding\":\"UTF-8 (macOS のテキスト置換)\",\"newWords\":[],\"skippedLines\":[]}")
        let substitutionSummary: String = substitution?.summary ?? ""
        check(substitution?.isTextSubstitution == true && preview.isTextSubstitution == false
              && !substitutionSummary.contains("文字コード (UTF-8 か UTF-16) と形") && substitutionSummary.contains("ひらがなの置換だけを取り込みます"),
              "取り込みの確認: テキスト置換の plist で飛ばす件が多くても、形の注意でなく取り込む決まりを出す \(substitutionSummary)")
        let details = preview.details.components(separatedBy: "\n")
        let expectedDetails: [String] = ["新しく入る語 (先頭の 2 語):", "・1 行目: めるたいぷ → Meltype", "・3 行目: きごうとう → 記号等", "…ほか 6 語", "",
                               "飛ばす行 (先頭の 2 行):", "・4 行目: 形が合いません「タブの無い行」", "・7 行目: 単語が空です", "…ほか 2 行"]
        check(details == expectedDetails, "取り込みの確認: 新しく入る語と飛ばす行の先頭を行番号つきで (空白だけの中身は出さない) \(details)")

        let nothing = ImportPreview(newCount: 0, existingCount: 3, skippedCount: 5, encoding: "UTF-8", newWords: [],
                                    skippedLines: [ImportPreview.SkippedLine(line: 2, reason: "読みが空です", text: "⇥ 語")])
        let nothingTitle = nothing.title(fileName: "a.txt")
        let nothingSummary = nothing.summary
        let nothingTitleOK = !nothing.canImport && nothingTitle == "「a.txt」には、新しく入る語がありません"
        let nothingSummaryOK = nothingSummary.contains("ユーザー辞書は変えていません。") && nothingSummary.contains("文字コード (UTF-8 か UTF-16) と形")
        check(nothingTitleOK && nothingSummaryOK && !nothing.details.contains("新しく入る語 ("),
              "取り込みの確認: 新しい語が無ければ取り込めず、飛ばす行が多ければ文字コードと形の注意を出す")
        let empty = ImportPreview(newCount: 0, existingCount: 0, skippedCount: 0, encoding: "UTF-8", newWords: [], skippedLines: [])
        check(empty.details.isEmpty, "取り込みの確認: 先頭の行が無ければ、下の文は空")

        // 取り込んだ後の知らせ: 確認と同じ数なら確認の言葉で。違えば本体の数のまま、違うことを書き添える
        let same = preview.resultMessage(ImportSummary(added: 8, duplicates: 3, skipped: 3, encoding: "UTF-16"))
        check(same == "8 語を登録しました。\nすでに登録済みの語: 2\n飛ばした行: 4\n文字コード: UTF-16", "取り込みの確認: 取り込んだ後の知らせは、確認と同じ数なら確認の言葉 \(same)")
        let changedSummary = ImportSummary(added: 7, duplicates: 4, skipped: 3, encoding: "UTF-16")
        let changed = preview.resultMessage(changedSummary)
        check(changed.hasPrefix(changedSummary.message) && changed.hasSuffix("確認のときの数と違います。)"), "取り込みの確認: 確認の後に数が変われば、本体の数と、違うことを出す")
        check(preview.resultMessage(nil) == "取り込みました。", "取り込みの確認: 本体の数が無ければ短い知らせ")
    }

    /// 要件 110 より前の RowList.apply (全部の行の関連度を計算していた)。並びが同じことを確かめる参照。
    static func referenceRowList<Row: ListRow>(_ rows: [Row], query: String, sort: SortSpec, include: ((Row) -> Bool)?) -> [Row] {
        let searchKeys = rows.map { SearchText.normalize("\($0.reading)\u{1}\($0.word)\u{1}\($0.extraSearchText)") }
        let readingNorm = rows.map { SearchText.normalize($0.reading) }
        let wordNorm = rows.map { SearchText.normalize($0.word) }
        let readingKeys = readingNorm.map { Array($0.utf8) }
        let wordKeys = wordNorm.map { Array($0.utf8) }
        let noteKeys = rows.map { Array($0.extraSearchText.utf8) }
        func relevance(_ index: Int, _ words: [String]) -> Int {
            var total = 0
            for word in words {
                let reading = readingNorm[index], text = wordNorm[index]
                if reading == word || text == word { total += 0 }
                else if reading.hasPrefix(word) { total += 1 }
                else if text.hasPrefix(word) { total += 2 }
                else if reading.contains(word) || text.contains(word) { total += 3 }
                else { total += 4 }
            }
            return total
        }
        func compare(_ a: [UInt8], _ b: [UInt8]) -> Bool? {
            if a == b { return nil }
            return a.lexicographicallyPrecedes(b)
        }
        let words = RowList<Row>.keywords(query)
        var indices = rows.indices.filter { index in
            guard include?(rows[index]) ?? true else { return false }
            return words.allSatisfy { searchKeys[index].contains($0) }
        }
        let ascending = sort.ascending
        let column = sort.column
        let scores: [Int]? = (!words.isEmpty && column == .order) ? rows.indices.map { relevance($0, words) } : nil
        indices.sort { a, b in
            if let scores, scores[a] != scores[b] { return scores[a] < scores[b] }
            let order: Bool?
            switch column {
            case .order: order = nil
            case .reading: order = compare(readingKeys[a], readingKeys[b])
            case .word: order = compare(wordKeys[a], wordKeys[b])
            case .note: order = compare(noteKeys[a], noteKeys[b])
            case .state: order = rows[a].stateRank == rows[b].stateRank ? nil : rows[a].stateRank < rows[b].stateRank
            }
            guard let order else { return ascending ? rows[a].order < rows[b].order : rows[a].order > rows[b].order }
            return ascending ? order : !order
        }
        return indices.map { rows[$0] }
    }

    /// 要件 110 より前の LearnedWordList.apply (検索のたびに全語を SearchText でそろえ直していた)。結果が同じことを確かめる参照。
    static func referenceLearned(_ all: [LearnedWord], query: String, filter: LearnedFilter, column: LearnedSortColumn, ascending: Bool) -> [LearnedWord] {
        let needle = SearchText.normalize(query).trimmingCharacters(in: .whitespacesAndNewlines)
        let rows = all.filter { filter.includes($0) && (needle.isEmpty || SearchText.normalize($0.word).contains(needle)) }
        return rows.sorted { a, b in
            let order: Bool?
            switch column {
            case .word: order = a.word == b.word ? nil : a.word < b.word
            case .english: order = a.english == b.english ? nil : a.english && !b.english
            case .count: order = a.count == b.count ? nil : a.count < b.count
            case .used: order = a.used == b.used ? nil : a.used < b.used
            case .state: order = a.active == b.active ? nil : a.active && !b.active
            }
            guard let order else { return a.used != b.used ? a.used > b.used : a.word < b.word }
            return ascending ? order : !order
        }
    }

    // ---- 2. 本体を通した操作 ----

    static func checkNative(_ dictionary: NativeDictionary, directory: String, _ check: (Bool, String) -> Void) {
        let resolved = URL(fileURLWithPath: directory).resolvingSymlinksInPath().path
        let reported = dictionary.dataDirectory.map { URL(fileURLWithPath: $0).resolvingSymlinksInPath().path }
        check(reported == resolved, "本体の保存場所が MELTYPE_DATA_DIR (\(reported ?? "nil"))")
        guard reported == resolved else { return }   // 実際のデータには書かない

        check(dictionary.userEntries() == [], "最初は空")
        let version = dictionary.userVersion()
        let key = WordKey(reading: "きごうとう", word: "記号等")
        check(dictionary.add(key) == nil, "登録")
        check(dictionary.userVersion() != version, "版が進む")
        check(dictionary.add(key) != nil, "重複は理由を返す")
        check(dictionary.check(WordKey(reading: "き", word: "記"), except: nil) == nil, "1 文字の読みを登録できる")
        check(dictionary.check(WordKey(reading: "", word: "記"), except: nil) != nil, "空の読みは理由を返す")
        check(dictionary.check(key, except: key) == nil, "編集中の元の語は重複ではない")
        let changed = WordKey(reading: "きごうとう", word: "記号党")
        check(dictionary.update(from: key, to: changed) == nil, "編集")
        check(dictionary.userEntries()?.map(\.key) == [changed], "編集が保存される")
        _ = dictionary.add(WordKey(reading: "あたらしい", word: "新しい"))
        let removal = dictionary.remove([changed])
        check(removal.error == nil && removal.removed == [RemovedEntry(index: 0, key: changed)], "削除 (元の位置つき)")
        check(dictionary.restore(removal.removed) == nil && dictionary.userEntries()?.first?.key == changed, "元の位置に戻る")
        check(dictionary.toReading("kigoutou") == "きごうとう", "ローマ字の読みをひらがなに")
        check(FileManager.default.fileExists(atPath: resolved + "/userdict.txt.bak"), "削除の直前の内容が .bak に残る")

        let exported = resolved + "/export.txt"
        let export = dictionary.exportFile(path: exported)
        check(export.error == nil && export.count == 2, "書き出し")
        let imported = dictionary.importFile(path: exported)
        check(imported.error == nil && imported.summary?.added == 0 && imported.summary?.duplicates == 2 && imported.added.isEmpty, "取り込み (登録済みは増やさない)")
        // 書き出しの形式 (要件 109): Google の形式は取り込みで読め、テキスト置換の plist は macOS の plist として読める
        let googlePath = resolved + "/export-google.txt"
        let google = dictionary.exportFile(path: googlePath, format: .google)
        let googleText = (try? String(contentsOfFile: googlePath, encoding: .utf8)) ?? ""
        let googleBack = dictionary.importFile(path: googlePath)
        check(google.error == nil && google.count == 2 && google.skipped == 0 && googleText.contains("きごうとう\t記号党\t名詞\t\n")
              && googleBack.error == nil && googleBack.summary?.duplicates == 2 && googleBack.summary?.encoding == "UTF-8",
              "書き出し: Google 日本語入力の形式 (UTF-8 タブ区切り。取り込むと登録済み 2)")
        let plistPath = resolved + "/export.plist"
        let plist = dictionary.exportFile(path: plistPath, format: .textSubstitution)
        let plistItems = (try? Data(contentsOf: URL(fileURLWithPath: plistPath))).flatMap { (try? PropertyListSerialization.propertyList(from: $0, format: nil)) as? [[String: String]] }
        check(plist.error == nil && plist.count == 2 && plist.skipped == 0 && plistItems?.count == 2
              && plistItems?.contains(["phrase": "記号党", "shortcut": "きごうとう"]) == true,
              "書き出し: テキスト置換の plist (PropertyListSerialization で読め、各要素が phrase と shortcut) \(plistItems ?? [])")
        // リンクはデータフォルダーの外 (一時フォルダーの別の場所) に作る。中に作ると「データフォルダー内のファイルは上書きしない」でも断られ、
        // シンボリックリンクの判定を確かめたことにならないため。理由の文も本体 (CheckExportTarget) のシンボリックリンクの文言か確かめる
        let linkFolder = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("meltype-selftest-export-link-\(UUID().uuidString)")
        if (try? FileManager.default.createDirectory(at: linkFolder, withIntermediateDirectories: true)) != nil {
            let linkTarget = linkFolder.appendingPathComponent("export-victim.txt").path
            let linkPath = linkFolder.appendingPathComponent("export-link.plist").path
            try? Data("元の内容".utf8).write(to: URL(fileURLWithPath: linkTarget))
            try? FileManager.default.createSymbolicLink(atPath: linkPath, withDestinationPath: linkTarget)
            let linked = dictionary.exportFile(path: linkPath, format: .textSubstitution)
            check(linked.error?.contains("シンボリックリンク") == true && linked.count == 0
                  && (try? String(contentsOfFile: linkTarget, encoding: .utf8)) == "元の内容",
                  "書き出し: どの形式でも書き出し先の検めを通る (データフォルダーの外のシンボリックリンクへも書かない) \(linked.error ?? "nil")")
            try? FileManager.default.removeItem(at: linkFolder)
        } else {
            // 作れたときと同じ数だけ数える (項目の数が環境で変わらないように)
            check(false, "書き出し: 一時フォルダーを作れない (シンボリックリンクへは書かない)")
        }
        // 取り込む前の確認 (要件 113): 取り込みと同じ数え方で、確認ではユーザー辞書を変えない
        let previewPath = resolved + "/preview.txt"
        let previewText = "\(changed.reading)\t\(changed.word)\nかくにん\t確認\nかくにん\t確認\nだめな行\nき\t記\n\(String(repeating: "あ", count: 101))\t長い\n"
        let wrote = FileManager.default.createFile(atPath: previewPath, contents: Data(previewText.utf8))
        let beforePreview = dictionary.userEntries()?.map(\.key)
        let checked = dictionary.previewImport(path: previewPath)
        let checkedCounts: Bool = checked.preview.map { $0.newCount == 1 && $0.existingCount == 1 && $0.skippedCount == 4 } ?? false
        let checkedSkippedLines: [Int] = checked.preview?.skippedLines.map { $0.line } ?? []
        let checkedNewLines: [Int] = checked.preview?.newWords.map { $0.line } ?? []
        check(wrote && checked.error == nil && checkedCounts && checkedSkippedLines == [3, 4, 5, 6] && checkedNewLines == [2],
              "取り込みの確認: 本体でも新しい・登録済み・飛ばす行を数える (\(checked.error ?? "")\(String(describing: checked.preview)))")
        let afterPreview = dictionary.userEntries()?.map(\.key)
        check(afterPreview == beforePreview, "取り込みの確認: 確認ではユーザー辞書を変えない")
        let confirmed = dictionary.importFile(path: previewPath)
        let confirmedAdded: Int = confirmed.summary?.added ?? -1
        let confirmedTotal: Int = confirmedAdded + (confirmed.summary?.duplicates ?? 0) + (confirmed.summary?.skipped ?? 0)
        let confirmedMessage: String = checked.preview?.resultMessage(confirmed.summary) ?? ""
        let confirmedWords = confirmed.added == [WordKey(reading: "かくにん", word: "確認")]
        check(confirmed.error == nil && confirmedWords && confirmedAdded == 1 && confirmedTotal == 6 && confirmedMessage.hasPrefix("1 語を登録しました。\nすでに登録済みの語: 1"),
              "取り込みの確認: 取り込むと、確認と同じ数になる (\(confirmedMessage))")
        _ = DictionaryChange.remove(confirmed.added).perform(on: dictionary)
        check(dictionary.previewImport(path: resolved + "/none.txt").error != nil, "取り込みの確認: 無いファイルは理由を返す")
        let bulk = dictionary.addMany([WordKey(reading: "まとめて", word: "纏めて"), changed, WordKey(reading: "x", word: "短い")])
        check(bulk.error == nil && bulk.added == [WordKey(reading: "まとめて", word: "纏めて")], "まとめての登録は、新しい語だけを返す")
        // 貼り付け (要件 100 D5): 画面と同じく、読んだ行を addMany に渡し、取り消しは新しく登録した語の remove
        let beforePaste = dictionary.userEntries()?.map(\.key) ?? []
        let pastedText = PastedWords.parse("# 表計算ソフトから\nぺーすと\t貼付\t名詞\r\nまとめて\t纏めて\nx\t短い\nナマエ\t名前\nだめな行\n")
        let pastedResult = dictionary.addMany(pastedText.keys)
        check(pastedText.skippedLines == 1 && pastedResult.error == nil
              && pastedResult.added == [WordKey(reading: "ぺーすと", word: "貼付"), WordKey(reading: "なまえ", word: "名前")],
              "貼り付け: 本体でも新しい語だけ登録する (登録済み・読みがかなでない語は飛ばし、カタカナの読みはひらがなに) \(pastedResult.added)")
        let pasteUndo = DictionaryChange.remove(pastedResult.added).perform(on: dictionary)
        check(pasteUndo.error == nil && dictionary.userEntries()?.map(\.key) == beforePaste, "貼り付け: 本体でも 1 回の取り消しで元の一覧に戻る")
        check(dictionary.userProblem() == nil, "読めているときは問題なし")

        let domains = dictionary.termDomains()
        check(Set(domains.map(\.id)) == ["ai", "business", "civil", "it", "medical", "netslang", "video"], "同梱の分野 (\(domains.map(\.id)))")
        check(domains.allSatisfy { !$0.enabled }, "既定はすべて OFF")
        let revision = dictionary.termRevision()
        check(dictionary.setTermDomain(id: "civil", enabled: true), "分野を有効にできる")
        check(dictionary.termDomains().first { $0.id == "civil" }?.enabled == true, "有効になる")
        guard let words = dictionary.termWords(domain: "civil"), words.count > 1000 else {
            check(false, "土木の語を取れる")
            return
        }
        check(dictionary.termWords(domain: "nosuch") == nil, "未知の分野は nil")
        let first = words[0].key
        check(dictionary.setExcluded([first], excluded: true) == nil, "除外できる")
        check(dictionary.termRevision() != revision, "専門用語集の版が進む")
        check(dictionary.termWords(domain: "civil")?.first?.excluded == true, "一覧に除外の印")
        check(dictionary.excludedTerms() == [first], "除外の一覧")
        let fixed = WordKey(reading: words[1].reading, word: words[1].word + "（直し）")
        let edit = DictionaryChange.editTerm(original: words[1].key, to: fixed, originalExcluded: false).perform(on: dictionary)
        check(edit.error == nil && dictionary.userEntries()?.contains { $0.key == fixed } == true, "専門用語を直すと、ユーザー辞書に入る")
        check(dictionary.excludedTerms().contains(words[1].key), "元の語は除外")
        _ = edit.undo?.perform(on: dictionary)
        check(!dictionary.excludedTerms().contains(words[1].key) && dictionary.userEntries()?.contains { $0.key == fixed } == false, "専門用語の編集を取り消せる")
        check(dictionary.setExcluded([first], excluded: false) == nil && dictionary.excludedTerms().isEmpty, "除外をやめられる")
        check(dictionary.setTermDomain(id: "civil", enabled: false), "分野を無効に戻せる")

        // 自作の専門用語集 (ユーザー辞書の語を移す)
        let created = dictionary.createDomain(name: "自作の用語")
        guard created.error == nil, let domainId = created.id else {
            check(false, "自作の専門用語集を作れる (\(created.error ?? "ID なし"))")
            return
        }
        check(dictionary.termDomains().first { $0.id == domainId }.map { $0.isUser && $0.enabled && $0.name == "自作の用語" } == true, "一覧に自作・有効で出る")
        check(dictionary.createDomain(name: "自作の用語").error != nil && dictionary.createDomain(name: "").error != nil, "名前がかぶる・空は理由を返す")
        check(dictionary.termDomains().filter(\.isUser).count == 1 && dictionary.termDomains().filter { !$0.isUser }.count == 7, "同梱の 7 分野は自作ではない")
        _ = dictionary.add(WordKey(reading: "うつしたい", word: "移したい語"))
        let moved = DictionaryChange.moveToDomain(id: domainId, keys: [WordKey(reading: "うつしたい", word: "移したい語"), WordKey(reading: "x", word: "短い")]).perform(on: dictionary)
        check(moved.error == nil && dictionary.userEntries()?.contains { $0.word == "移したい語" } == false, "移した語はユーザー辞書から消える")
        check(dictionary.termWords(domain: domainId)?.map(\.word) == ["移したい語"], "専門用語集に入る")
        let move = dictionary.moveToDomain(id: domainId, keys: [WordKey(reading: "x", word: "短い")])
        check(move.error == nil && move.outcome.skipped.count == 1 && move.outcome.skipped[0].reason.count > 0, "入れられない語は理由つきで返る")
        check(dictionary.checkTerm(id: domainId, WordKey(reading: "うつしたい", word: "移したい語"), except: nil) != nil, "同じ専門用語集の中の重複は理由を返す")
        check(dictionary.updateTerm(id: domainId, from: WordKey(reading: "うつしたい", word: "移したい語"), to: WordKey(reading: "うつしたい", word: "移した語")) == nil, "専門用語を直せる")
        _ = moved.undo?.perform(on: dictionary)
        check(dictionary.userEntries()?.contains { $0.word == "移したい語" } == true, "取り消すとユーザー辞書に戻る (直した語は別なので専門用語集には残る)")
        let exportPath = resolved + "/domain-export.txt"
        _ = dictionary.addTerms(id: domainId, keys: [WordKey(reading: "ほかのよみ", word: "ほかの語")])
        let domainExport = dictionary.exportDomain(id: domainId, path: exportPath)
        check(domainExport.error == nil && domainExport.count == 2, "自作の専門用語集を書き出せる")
        let domainImport = dictionary.importDomain(path: exportPath)
        check(domainImport.error == nil && domainImport.summary?.added == 2 && domainImport.summary?.name == "自作の用語 (2)", "取り込むと新しい専門用語集 (名前は (2))")
        let deleted = DictionaryChange.deleteDomain(id: domainId).perform(on: dictionary)
        check(deleted.error == nil && dictionary.termDomains().contains { $0.id == domainId } == false, "専門用語集を消せる")
        _ = deleted.undo?.perform(on: dictionary)
        check(dictionary.termDomains().first { $0.id == domainId }?.count == 2, "消した専門用語集を、同じ中身で戻せる")
        if let importedId = domainImport.summary?.id { _ = dictionary.deleteDomain(id: importedId) }
        _ = dictionary.deleteDomain(id: domainId)

        // 設定の画面
        guard let catalog = dictionary.settings() else {
            check(false, "設定の一覧を取れる")
            return
        }
        check(catalog.items.count >= 15 && catalog.groups.map(\.name) == ["変換の基本", "英語と日本語の判定", "キー操作", "記号・句読点", "候補に出すもの", "辞書", "ログ"], "設定のグループ (\(catalog.groups.map(\.name)))")
        // 左の一覧 (要件 190 第 4 段): 設定の全項目が、どれか 1 つの見出しにあり、見出しは一覧に 1 回だけ出る
        let headings = Sidebar.sections(groups: catalog.groups.map(\.name)).flatMap(\.places).compactMap { place -> String? in
            if case let .setting(group) = place { return group } else { return nil }
        }
        let lost = catalog.items.filter { item in headings.filter { $0 == item.group }.count != 1 }.map(\.key)
        check(lost.isEmpty && Set(headings).count == catalog.groups.count, "左の一覧: 設定の全項目が、どれか 1 つの見出しにある (無い項目 \(lost))")
        check(headings.allSatisfy { SidebarPlace.setting($0).symbolName != "gearshape" }, "左の一覧: 本体の見出しは全部に専用の記号がある")
        func item(_ key: String) -> SettingItem? { dictionary.settings()?.items.first { $0.key == key } }
        // 親子の関係 (SettingsLayout.parents) は Swift に鍵を直に書いているので、本体の一覧にあり、親が真偽の項目であることを確かめる
        let byKey = Dictionary(catalog.items.map { ($0.key, $0) }, uniquingKeysWith: { first, _ in first })
        check(SettingsLayout.parents.count == 4, "親子の関係は 4 組 (\(SettingsLayout.parents.count))")
        for (child, parent) in SettingsLayout.parents.sorted(by: { $0.key < $1.key }) {
            check(byKey[child] != nil, "親子の子 \(child) が本体の一覧にある")
            check(byKey[parent]?.kind == .bool, "親子の親 \(parent) が本体の一覧にあり、真偽の項目")
            // 画面は子を親の下に字下げして出すので、子は親と同じグループで、親より後ろに並ぶ
            let childIndex = catalog.items.firstIndex { $0.key == child }, parentIndex = catalog.items.firstIndex { $0.key == parent }
            check(byKey[child]?.group == byKey[parent]?.group && (childIndex ?? -1) > (parentIndex ?? Int.max), "親子の子 \(child) は親 \(parent) と同じグループで、親より後ろ")
            // 子は親のすぐ後ろに続ける: 親と子のあいだにあるのは、同じ親の子だけ (別の項目が挟まると、字下げした子がその項目の子に見える)
            if let childIndex, let parentIndex, childIndex > parentIndex {
                let between = catalog.items[(parentIndex + 1)..<childIndex].map(\.key)
                check(between.allSatisfy { SettingsLayout.parents[$0] == parent }, "親子の子 \(child) は親 \(parent) のすぐ後ろ (あいだ: \(between))")
            }
        }
        check(catalog.items.allSatisfy { $0.summary?.isEmpty == false }, "本体の一覧は全項目に要約がある")
        check(catalog.items.allSatisfy { $0.defaultValue != nil }, "変更の印: 本体の一覧は全項目に既定値がある")
        check(SettingsLayout.changedKeys(catalog.items, values: [:]).isEmpty, "変更の印: 空の保存場所では、変えた項目が無い")
        if let tab = byKey["TabConversion"] {
            check(SettingsLayout.matches(tab, query: "ｔａｂ") && SettingsLayout.matches(tab, query: "Tab で変換"), "設定の検索: 全角の ｔａｂ で「Tab で変換」が見つかる")
        } else {
            check(false, "TabConversion が本体の一覧にある")
        }
        check(catalog.items.filter { SettingsLayout.matches($0, query: "") }.count == catalog.items.count, "設定の検索: 空なら全項目")
        check(SettingsLayout.isAvailable("LogTypedText", values: ["FileLog": .bool(false)]) == false
              && SettingsLayout.isAvailable("LogTypedText", values: ["FileLog": .bool(true)]), "本体の親 (FileLog) の値で子 (LogTypedText) の操作可否を決める")
        // 本体の一覧の値で、子の操作可否が親の値どおりになる (既定値に頼らず、親を両方の値にして確かめる)
        for parentValue in [false, true] {
            var values = Dictionary(catalog.items.map { ($0.key, $0.value) }, uniquingKeysWith: { first, _ in first })
            values["FileLog"] = .bool(parentValue)
            check(SettingsLayout.isAvailable("LogTypedText", values: values) == parentValue, "本体の一覧の値で、FileLog=\(parentValue) → LogTypedText の操作可否")
        }
        // 全文の ｔａｂ で「Tab で変換」が出るのは名前での一致なので、説明は開かない
        if let tab = byKey["TabConversion"] {
            check(!SettingsLayout.matchesOnlyInDescription(tab, query: "ｔａｂ"), "設定の検索: 「Tab で変換」は名前で一致 (説明を開かない)")
        }
        check(SettingsLayout.shownKeys(catalog.items, query: "最小").isSuperset(of: ["Prediction", "PredictionMinLength"]), "設定の検索: 本体の一覧で「最小」→ 予測変換と最小の文字数")
        check(item("LiveConversion")?.value == .bool(true), "ライブ変換は既定で ON")
        check(dictionary.setSetting(key: "LiveConversion", value: .bool(false)) == nil && item("LiveConversion")?.value == .bool(false), "設定(真偽)を変えられる")
        check(dictionary.setSetting(key: "DetectionLevel", value: .string("Conservative")) == nil && item("DetectionLevel")?.value == .string("Conservative"), "設定(選択肢)を変えられる")
        check(dictionary.setSetting(key: "PredictionMinLength", value: .int(4)) == nil && item("PredictionMinLength")?.value == .int(4), "設定(数)を変えられる")
        check(dictionary.setSetting(key: "PredictionMinLength", value: .int(9)) != nil && item("PredictionMinLength")?.value == .int(4), "範囲の外は理由を返して変えない")
        check(dictionary.setSetting(key: "DetectionLevel", value: .string("Nope")) != nil, "知らない選択肢は理由を返す")
        check(dictionary.setSetting(key: "NoSuchKey", value: .bool(true)) != nil, "知らない項目は理由を返す")
        check(dictionary.setSetting(key: "LiveConversion", value: .int(1)) != nil, "型の違う値は理由を返す")
        check((dictionary.settings().map { SettingsLayout.changedKeys($0.items, values: [:]) } ?? []) == ["LiveConversion", "DetectionLevel", "PredictionMinLength"],
              "変更の印: 本体で変えた 3 項目だけが既定と違う")
        check(dictionary.resetSettings() == nil && item("LiveConversion")?.value == .bool(true) && item("PredictionMinLength")?.value == .int(2), "既定値に戻せる")
        check(dictionary.settings().map { SettingsLayout.changedKeys($0.items, values: [:]).isEmpty } ?? false, "変更の印: 既定値に戻すと、変えた項目は無い")
    }

    /// 学習した語 (languages.json) を本体を通して。保存場所は checkNative と同じ一時フォルダー。
    static func checkNativeLearned(_ dictionary: NativeDictionary, directory: String, _ check: (Bool, String) -> Void) {
        let resolved = URL(fileURLWithPath: directory).resolvingSymlinksInPath().path
        guard dictionary.dataDirectory.map({ URL(fileURLWithPath: $0).resolvingSymlinksInPath().path }) == resolved else { return }   // 実際のデータには書かない
        check(dictionary.learnedWords() == [], "学習した語は最初は空")
        let version = dictionary.learnedVersion()
        check(version >= 0, "学習した語の版を取れる")
        check(dictionary.checkLearned("", except: nil) != nil, "空は理由を返す")
        check(dictionary.checkLearned("a", except: nil) != nil, "1 文字は理由を返す")
        check(dictionary.checkLearned("abc1", except: nil) != nil && dictionary.checkLearned("あいう", except: nil) != nil, "英字以外は理由を返す")
        check(dictionary.checkLearned("XnoTouKouha", except: nil) == nil, "大文字は小文字にそろえて受ける")
        check(dictionary.setLearned("xnotoukouha", english: true, oldWord: nil) == nil, "足す")
        check(dictionary.learnedVersion() != version, "学習した語の版が進む")
        let added = dictionary.learnedWords()?.first { $0.word == "xnotoukouha" }
        check(added.map { $0.english && $0.active && $0.count >= 2 } == true, "足した語は英字・すぐ有効 (\(String(describing: added)))")
        check(added.map { abs($0.used.timeIntervalSinceNow) < 120 } == true, "最後に使った時刻が今")
        check(dictionary.checkLearned("xnotoukouha", except: nil) != nil, "重複は理由を返す")
        check(dictionary.checkLearned("xnotoukouha", except: "xnotoukouha") == nil, "編集中の元の語は重複ではない")
        check(dictionary.setLearned("kyouha", english: true, oldWord: nil) == nil && dictionary.learnedWords()?.first { $0.word == "kyouha" }?.active == true, "よく使う日本語 (kyouha) も、手で足せばすぐ有効")
        check(dictionary.setLearned("xnotoukou", english: false, oldWord: "xnotoukouha") == nil, "直す (名前と扱い)")
        let words = dictionary.learnedWords() ?? []
        check(!words.contains { $0.word == "xnotoukouha" } && words.first { $0.word == "xnotoukou" }.map { !$0.english && $0.active } == true, "直した語だけが残る (かな・有効)")
        check(dictionary.setLearned("kyouha", english: false, oldWord: "xnotoukou") != nil, "直した先がほかの語と重なると理由を返す")
        // 扱いだけをまとめて切り替える (要件 094 D1。同じ語のまま setLearned を呼ぶ)
        let switched = LearnedBulk.switchKind(["xnotoukou", "kyouha"], english: true, operations: dictionary)
        let afterSwitch = dictionary.learnedWords() ?? []
        check(switched.failures.isEmpty && switched.changed == ["xnotoukou", "kyouha"], "まとめて切り替え: 本体でも理由なし (\(switched.failures.map { $0.reason }))")
        check(afterSwitch.first { $0.word == "xnotoukou" }.map { $0.english && $0.active } == true && afterSwitch.count == 2, "まとめて切り替え: 語は同じまま英字になる (増えも減りもしない)")
        check(FileManager.default.fileExists(atPath: resolved + "/languages.json"), "languages.json に保存される")
        check(dictionary.removeLearned(["xnotoukou", "kyouha"]) == nil && dictionary.learnedWords() == [], "まとめて消す")
        // 編集のシートを開いている間に、元の語がほかで (IME・別の画面で) 消されたとき
        check(dictionary.setLearned("xnotoukouha", english: true, oldWord: "xnotoukou") != nil, "消された語を直そうとすると理由を返す")
        check(dictionary.learnedWords() == [], "消された語を直そうとしても、新しい語は足されない")
        // 1 語も無いまま languages.json が壊れたら、「まだ無い」(空) ではなく「読めない」(nil)。版も進み、画面が読み直せる
        let file = resolved + "/languages.json"
        let emptyVersion = dictionary.learnedVersion()
        check((try? "{ broken".write(toFile: file, atomically: true, encoding: .utf8)) != nil && dictionary.learnedVersion() != emptyVersion && dictionary.learnedWords() == nil,
              "壊れた languages.json は、空ではなく読めない (nil) と分かる")
        check(dictionary.setLearned("xnotoukouha", english: true, oldWord: nil) == nil && dictionary.learnedWords()?.map(\.word) == ["xnotoukouha"]
              && (try? String(contentsOfFile: file + ".broken", encoding: .utf8)) == "{ broken",
              "壊れた後に足すと読める内容になり、元の中身は .broken に残る")
        check(dictionary.removeLearned(["xnotoukouha"]) == nil && dictionary.learnedWords() == [], "消した後は、読めない扱いではなく空")
    }

    // ---- 判定を調べる ----

    static func checkExplainLogic(_ check: (Bool, String) -> Void) {
        // 本体の返す TSV (DictionaryManagement.ExplainDetection の形) の読み取りと、画面の文の組み立て
        let tsv = [
            "segments\tJA:きょうは|EN:sushi|JA:です",
            "variant\tmemory-off\tJA:きょうはすしです\t1",
            "variant\tmemory-without:sushi\tJA:きょうはすしです\t1",
            "variant\tmemory-without:kyouha\tJA:きょうは|EN:sushi|JA:です\t0",
            "variant\tbefore-japanese\tJA:きょうは|EN:sushi|JA:です\t0",
            "variant\tlevel:Conservative\tJA:きょうはすしです\t1",
            "variant\tlevel:Unknown\tJA:あ\t1",
            "memory-pending\tgo",
        ].joined(separator: "\n")
        let explanation = DetectionExplanation.parse(tsv)
        check(explanation?.segments == [DetectionSegment(isEnglish: false, text: "きょうは"), DetectionSegment(isEnglish: true, text: "sushi"), DetectionSegment(isEnglish: false, text: "です")], "区間を読める")
        check(explanation?.variants.count == 6 && explanation?.pending == ["go"], "条件と 2 回目待ちを読める")
        let lines = explanation?.lines ?? []
        check(lines.first?.text == "結果 (確定前の区間分け): きょうは [sushi] です", "結果の行 (英語は [ ] で囲む): \(lines.first?.text ?? "nil")")
        check(lines.contains { $0.text == "  学習した語「sushi」を外す → きょうはすしです" && $0.removableWord == "sushi" && !$0.foldable }, "学習した語を外して変わる行には、消す語が付く")
        check(!lines.contains { $0.text.contains("「kyouha」") }, "外しても変わらない語の行は出さない")
        check(lines.contains(ExplainLine("  前の文字が日本語 → 変わりません")), "変わらない条件は「変わりません」")
        check(lines.contains { $0.text == "  判定の強さを「慎重」に → きょうはすしです" && $0.removableWord == nil && !$0.foldable }, "判定の強さは設定の画面の呼び方")
        check(!lines.contains { $0.text.contains("Unknown") || $0.text.contains("あ") }, "知らない条件の名前は出さない")
        check(lines.last?.text.hasPrefix("まだ効いていない学習") == true && lines.last?.text.contains("「go」") == true, "2 回目待ちの語")
        check(explanation?.displayText.contains("きょうはすしです   [この語を消す]") == true, "表示文には [この語を消す] が付く")
        check(DetectionExplanation.parse("segments\tEN:a|b|JA:あ")?.segments == [DetectionSegment(isEnglish: true, text: "a|b"), DetectionSegment(isEnglish: false, text: "あ")], "英字に | が入っても区間が崩れない")
        let empty = DetectionExplanation.parse("segments\t")
        check(empty?.segments == [] && empty?.lines.count == 1, "打った文字が空なら区間なし")
        check(DetectionExplanation.parse("") == nil && DetectionExplanation.parse("variant\tx\ty\t1") == nil, "segments の行が無ければ nil")
        check(DetectionExplanation.parse("segments\tEN:a\n\n壊れた\nvariant\tx\nfuture\t1")?.segments.count == 1, "知らない行・欄が足りない行は飛ばす")

        // 区間の色分け (R9): つなげると行の文と同じ (読み上げ・コピーの文は英語を [ ] で囲んだまま)。英語は [ ] ごと、日本語は灰色、間の空白はふつう
        check(lines.first?.runs == [ExplainRun("結果 (確定前の区間分け): "), ExplainRun("きょうは", .japanese), ExplainRun(" "), ExplainRun("[sushi]", .english),
                                    ExplainRun(" "), ExplainRun("です", .japanese)], "色分け: 結果の行")
        check(lines.allSatisfy { $0.runs.map(\.text).joined() == $0.text }, "色分け: つなげると行の文と同じ")
        check(lines.first { $0.text.hasPrefix("  判定の強さ") }?.runs == [ExplainRun("  判定の強さを「慎重」に → "), ExplainRun("きょうはすしです", .japanese)], "色分け: 条件を変えた行の区間")
        check(lines.first { $0.text.hasPrefix("  前の文字が日本語") }?.runs == [ExplainRun("  前の文字が日本語 → 変わりません")]
              && lines.first { $0.text.hasPrefix("まだ効いていない") }?.runs.count == 1, "色分け: 区間の無い行は色を付けない")
        check(DetectionExplanation.renderRuns([]) == [ExplainRun("(なし)")] && DetectionExplanation.render([]) == "(なし)"
              && DetectionExplanation.parse("segments\t")?.lines.first?.runs.contains { $0.style != .plain } == false, "色分け: 区間が無ければ (なし) だけ")
        check(DetectionExplanation.render([DetectionSegment(isEnglish: true, text: "api"), DetectionSegment(isEnglish: true, text: "key")]) == "[api] [key]", "色分け: 英語が続いても文は今までどおり")

        // 区間を直す (D2): 出す項目と、学習した語に渡す語
        func en(_ text: String) -> DetectionSegment { DetectionSegment(isEnglish: true, text: text) }
        func ja(_ text: String) -> DetectionSegment { DetectionSegment(isEnglish: false, text: text) }
        func fixWords(_ segments: [DetectionSegment], _ typed: String, learned: [String] = []) -> [String] {
            DetectionExplanation(segments: segments, variants: [], pending: []).fixes(typed: typed, learned: learned).map { "\($0.word):\($0.english ? "E" : "J")" }
        }
        let fixes = explanation?.fixes(typed: "kyouhasushidesu", learned: []) ?? []
        check(fixes == [SegmentFix(word: "kyouha", english: true, oldWord: nil, shown: "きょうは"), SegmentFix(word: "sushi", english: false, oldWord: nil, shown: "sushi"),
                        SegmentFix(word: "desu", english: true, oldWord: nil, shown: "です")], "区間を直す: 日本語の区間は打った英字を英字のまま、英語の区間はかなにする (\(fixes.map(\.word)))")
        check(fixes.map(\.title) == ["「kyouha」(きょうは) を英字のまま覚える", "「sushi」をかなにする", "「desu」(です) を英字のまま覚える"], "区間を直す: 項目の文字")
        check(explanation?.fixes(typed: "kyouhasushidesu", learned: ["Sushi", "other"]).first { $0.word == "sushi" }?.oldWord == "sushi"
              && fixes.allSatisfy { $0.oldWord == nil }, "区間を直す: もう学習した語にある語は oldWord を付ける (向きを直す)")
        check(fixWords([ja("きょうは"), en("sushi"), ja("です")], "kyouhasushi") == ["sushi:J"], "区間を直す: 打った文字と合わなければ日本語の区間には出さない")
        check(fixWords([ja("か"), en("ka"), ja("かか")], "kakakaka") == ["ka:J"], "区間を直す: 英語の区間の位置が 1 通りに決まらなければ日本語の区間には出さない")
        check(fixWords([ja("あ"), ja("い"), en("ok")], "aiok") == ["ok:J"], "区間を直す: 日本語の区間が続けば、その区間には出さない")
        check(fixWords([en("a"), ja("を"), en("c++")], "awoc++") == ["wo:E"], "区間を直す: 英字 (a〜z) だけで 2 文字以上の語だけ")
        check(fixWords([ja("きょうは"), en("GitHub")], "kyouhaGitHub") == ["kyouha:E", "github:J"], "区間を直す: 大文字は小文字にして渡す")
        check(fixWords([ja("すし"), en("sushi")], "sushisushi") == [], "区間を直す: 同じ語が英語と日本語の両方にあれば出さない")
        check(fixWords([en("api"), ja("を"), en("api")], "apiwoapi") == ["api:J", "wo:E"], "区間を直す: 同じ語・同じ向きは 1 つにまとめる")
        check(fixWords([en("x" + String(repeating: "a", count: 63))], "x" + String(repeating: "a", count: 63)) == ["x" + String(repeating: "a", count: 63) + ":J"], "区間を直す: ちょうど 64 文字の語は出す")
        check(fixWords([en("x" + String(repeating: "a", count: 64))], "x" + String(repeating: "a", count: 64)) == [] && fixWords([], "abc") == [], "区間を直す: 64 文字を超える語・区間なしは出さない")
        check(SegmentFix(word: "sushi", english: false, oldWord: nil, shown: "sushi").doneMessage == "「sushi」を「かなにする」で学習した語に追加しました"
              && SegmentFix(word: "kyouha", english: true, oldWord: "kyouha", shown: "きょうは").doneMessage == "学習した語「kyouha」を「英字のまま」に直しました", "区間を直す: 足したあとの 1 行")
        // 偽の学習で、画面と同じ呼び方 (setLearned に word・english・oldWord をそのまま渡す) が通る。oldWord が無いと「もうある」で断られる
        let fakeLearned = FakeLearnedWords()
        _ = fakeLearned.setLearned("sushi", english: true, oldWord: nil)
        if let toKana = explanation?.fixes(typed: "kyouhasushidesu", learned: fakeLearned.learnedWords()?.map(\.word) ?? []).first(where: { !$0.english }) {
            check(fakeLearned.setLearned(toKana.word, english: false, oldWord: nil) != nil, "区間を直す: もうある語を oldWord 無しで足すと断られる")
            check(fakeLearned.setLearned(toKana.word, english: toKana.english, oldWord: toKana.oldWord) == nil && fakeLearned.words["sushi"]?.english == false,
                  "区間を直す: もうある語は向きを直せる")
        } else {
            check(false, "区間を直す: 英語の区間の項目がある")
        }

        // 学習した語の行が 10 件を超えたら、超えた分は折りたたみ (foldable)
        let many = DetectionExplanation.parse((["segments\tEN:abc"] + (0..<12).map { "variant\tmemory-without:w\($0)\tJA:あ\t1" }).joined(separator: "\n"))
        check(many?.lines.filter(\.foldable).count == 2 && many?.lines.filter { $0.removableWord != nil }.count == 12, "学習した語の行は 10 件まで、残りは折りたたみ")
        check(explanation?.lines.contains { $0.foldable } == false, "少ないときは折りたたまない")

        // Mac のスペルチェッカーを使わない場合 (要件 104): 変わったら、今の結果がスペルチェッカーの答えによることを、同じ行の後ろに添える
        let spellNoteMore = "  (Mac のスペルチェッカーが英単語と答えたため、今の結果は英字が多くなっています)"
        let spellMore = DetectionExplanation.parse(["segments\tEN:residentsga", "variant\tspellchecker-off\tEN:residents|JA:が\t1",
                                                     "variant\tlevel:Manual\tJA:れしでんつが\t1", "spellchecker-effect\tmore-english"].joined(separator: "\n"))
        check(spellMore?.spellCheckerEffect == "more-english" && spellMore?.variants.count == 2, "スペルチェッカー: 向きと条件を読める")
        check(spellMore?.lines.contains { $0.text == "  Mac のスペルチェッカーを使わない → [residents] が" + spellNoteMore } == true,
              "スペルチェッカーが英単語と答えた: 使わない場合の区間と理由を 1 行に出す (\(spellMore?.lines.map(\.text) ?? []))")
        check(spellMore?.lines.first { $0.text.hasPrefix("  Mac のスペルチェッカー") }?.runs
              == [ExplainRun("  Mac のスペルチェッカーを使わない → "), ExplainRun("[residents]", .english), ExplainRun(" "), ExplainRun("が", .japanese), ExplainRun(spellNoteMore)],
              "スペルチェッカー: 色分けは区間だけ、理由はふつうの色")
        check(spellMore?.lines.first { $0.text.hasPrefix("  判定の強さ") }?.text == "  判定の強さを「手動」に → れしでんつが", "スペルチェッカー: 理由はほかの条件の行には添えない")
        let spellLess = DetectionExplanation.parse(["segments\tEN:residents|JA:が", "variant\tspellchecker-off\tEN:residentsga\t1", "spellchecker-effect\tless-english"].joined(separator: "\n"))
        check(spellLess?.lines.contains { $0.text == "  Mac のスペルチェッカーを使わない → [residentsga]  (Mac のスペルチェッカーが英単語と答えなかったため、今の結果は英字が少なくなっています)" } == true,
              "スペルチェッカーが英単語と答えなかった: 理由")
        let spellSame = DetectionExplanation.parse(["segments\tJA:きょうは|EN:github|JA:をつかう", "variant\tspellchecker-off\tJA:きょうは|EN:github|JA:をつかう\t0"].joined(separator: "\n"))
        check(spellSame?.spellCheckerEffect == nil && spellSame?.lines.contains(ExplainLine("  Mac のスペルチェッカーを使わない → 変わりません")) == true
              && spellSame?.lines.contains { $0.text.contains("答え") } == false, "スペルチェッカーの答えが同梱の英単語表と同じ: 「変わりません」だけ")
        let spellUnknown = DetectionExplanation.parse(["segments\tEN:residentsga", "variant\tspellchecker-off\tEN:residents|JA:が\t1", "spellchecker-effect\tfuture"].joined(separator: "\n"))
        check(spellUnknown?.lines.contains { $0.text == "  Mac のスペルチェッカーを使わない → [residents] が" } == true, "スペルチェッカー: 知らない向きは理由を添えない")
        check(explanation?.lines.contains { $0.text.contains("スペルチェッカー") } == false, "スペルチェッカーの条件が無ければ (登録していない・古い本体) 行を出さない")
        check(DetectionExplanation.spellCheckerNote("more-english") != nil && DetectionExplanation.spellCheckerNote("less-english") != nil
              && DetectionExplanation.spellCheckerNote("split") == "Mac のスペルチェッカーの答えで、今の結果の区切り方が変わっています"
              && DetectionExplanation.spellCheckerNote("") == nil, "スペルチェッカー: 向きごとの理由")

        // 前後の文字は IME と同じ 20 文字 (UTF-16) で切る
        let long = String(repeating: "あ", count: 30)
        check(DetectionExplainInput.clipBefore(long + "ab") == String(repeating: "あ", count: 18) + "ab", "前の文字は末尾の 20 文字")
        check(DetectionExplainInput.clipAfter("ab" + long) == "ab" + String(repeating: "あ", count: 18), "後ろの文字は先頭の 20 文字")
        check(DetectionExplainInput.clipBefore("😀😀😀😀😀😀😀😀😀😀😀").utf16.count == 20 && DetectionExplainInput.clipAfter("😀😀😀😀😀😀😀😀😀😀😀").utf16.count == 20, "絵文字は途中で切らない (UTF-16 で 20 まで)")
        check(DetectionExplainInput.clipBefore("") == "" && DetectionExplainInput.clipAfter("短い") == "短い", "短い・空はそのまま")
        check(DetectionStrength.allCases.map(\.rawValue) == [0, 1, 2, 3] && DetectionStrength(settingName: "Manual") == .manual && DetectionStrength(settingName: "x") == nil, "判定の強さの並びと設定の名前")

        // 偽の操作で、画面が渡す引数
        let fake = FakeDetectionExplain(response: tsv)
        let result = fake.explainDetection(typed: "kyouhasushidesu", before: "", after: "", level: .conservative)
        check(result == tsv && fake.calls.count == 1 && fake.calls[0].level == .conservative, "偽の操作: 引数をそのまま受ける")
        check(DetectionExplainInput.guidance.contains("english.txt") && DetectionExplainInput.guidance.contains("propernouns.txt")
              && DetectionExplainInput.guidance.contains("入力欄の直前に何も無いとき")
              && DetectionExplainInput.guidance.contains("ユーザー辞書と専門用語集は日英の判定には効きません")
              && DetectionExplainInput.guidance.contains("「区間を直す」"), "案内文")
        check(DetectionExplainInput.kanaNotice == "かな入力の判定はこの画面では調べられません (ローマ字入力として調べています)", "かな入力の案内")
        check(DetectionExplainInput.problem(typed: "kyou ha") == "空白は打てません (Space は変換のキーです)"
              && DetectionExplainInput.problem(typed: "kyou\tha") != nil && DetectionExplainInput.problem(typed: "kyouha") == nil, "空白が入っていたら判定しない")
    }

    /// 本体を通して。languages.json を変えないこと (読むだけ) も確かめる。
    static func checkNativeExplain(_ dictionary: NativeDictionary, directory: String, _ check: (Bool, String) -> Void) {
        let resolved = URL(fileURLWithPath: directory).resolvingSymlinksInPath().path
        guard dictionary.dataDirectory.map({ URL(fileURLWithPath: $0).resolvingSymlinksInPath().path }) == resolved else { return }   // 実際のデータには書かない
        let path = resolved + "/languages.json"
        check(dictionary.setLearned("github", english: true, oldWord: nil) == nil, "判定を調べる用の学習を足す")
        func stamp() -> (Date?, Data?) {
            ((try? FileManager.default.attributesOfItem(atPath: path))?[.modificationDate] as? Date, FileManager.default.contents(atPath: path))
        }
        let before = stamp()
        Thread.sleep(forTimeInterval: 1.1)   // 更新時刻が 1 秒単位でも、書き直せば変わって見えるように
        let text = dictionary.explainDetection(typed: "kyouhagithubwotsukau", before: "", after: "", level: .balanced)
        check(text?.hasPrefix("segments\t") == true, "explain が TSV を返す (\(text ?? "nil"))")
        let explanation = text.flatMap(DetectionExplanation.parse)
        check(explanation?.segments.contains { $0.isEnglish && $0.text == "github" } == true, "github が英語の区間になる")
        check(text?.contains("variant\tmemory-without:github\t") == true && text?.contains("variant\tmemory-off\t") == true, "学習した語を外した条件がある")
        check(text?.contains("variant\tlevel:Balanced\t") == false && text?.contains("variant\tlevel:Manual\t") == true, "今の強さ以外を試す")
        check(dictionary.explainDetection(typed: "", before: "", after: "", level: .balanced) == "segments\t", "空の入力は区間なし")
        _ = dictionary.explainDetection(typed: "sushi", before: String(repeating: "あ", count: 50), after: "😀", level: .manual)
        let after = stamp()
        check(before.0 != nil && before.0 == after.0 && before.1 == after.1, "languages.json は読むだけで変わらない (更新時刻・中身)")
        check(dictionary.learnedWords()?.map(\.word) == ["github"], "学習した語もそのまま")
        check(dictionary.removeLearned(["github"]) == nil, "後始末")

        // Mac のスペルチェッカーを使わない場合 (要件 104)。画面は NSSpellChecker を登録するが、ここでは residentsga だけを英単語と答える関数を登録する
        // (ほかの語は -1 = 本体が同梱の英単語表で答える)。登録を外す口は無いので、本体を通す確認の最後に置く。
        dictionary.setWordChecker(selfTestWordChecker)
        func spellCheckerOff(_ typed: String) -> (variant: DetectionVariant?, explanation: DetectionExplanation?) {
            let explanation = dictionary.explainDetection(typed: typed, before: "", after: "", level: .balanced).flatMap(DetectionExplanation.parse)
            return (explanation?.variants.first { $0.name == "spellchecker-off" }, explanation)
        }
        let answered = spellCheckerOff("residentsga")
        check(answered.variant != nil, "スペルチェッカーを登録すると「使わない」条件がある")
        check(answered.variant?.changed == (answered.explanation?.spellCheckerEffect != nil), "変わったときだけ向きがある")
        check(answered.variant?.changed != true || answered.explanation?.lines.contains { $0.text.contains("  (Mac のスペルチェッカーが") } == true, "変わったら理由を添える")
        let notAnswered = spellCheckerOff("kyouhagithubwotsukau")
        check(notAnswered.variant?.changed == false && notAnswered.explanation?.spellCheckerEffect == nil,
              "スペルチェッカーが同梱の英単語表と同じに答えるなら、変わらない")
    }
}

/// --self-test 用の英単語の関数 (要件 104): residentsga だけを英単語と答え、ほかは -1 (分からない = 本体が同梱の英単語表で答える)。
private let selfTestWordChecker: @convention(c) (UnsafePointer<CChar>?) -> Int32 = { word in
    guard let word else { return 0 }
    return String(cString: word) == "residentsga" ? 1 : -1
}

/// --self-test 用の、判定を調べるの偽の操作 (呼ばれた引数を覚えて、決めた文字列を返す)。
final class FakeDetectionExplain: DetectionExplainOperations {
    var calls: [(typed: String, before: String, after: String, level: DetectionStrength)] = []
    let response: String?

    init(response: String?) { self.response = response }

    func explainDetection(typed: String, before: String, after: String, level: DetectionStrength) -> String? {
        calls.append((typed, before, after, level))
        return response
    }
}

/// --self-test 用の、学習した語の偽の操作 (メモリの上だけ)。
final class FakeLearnedWords: LearnedWordOperations {
    var words: [String: LearnedWord] = [:]
    private var version: Int32 = 0

    func learnedWords() -> [LearnedWord]? { words.values.sorted { $0.used > $1.used } }
    func learnedVersion() -> Int32 { version }

    func checkLearned(_ word: String, except: String?) -> String? {
        let lower = word.lowercased()
        if lower.count < 2 { return "2 文字以上にしてください" }
        if !lower.allSatisfy({ ("a"..."z").contains($0) }) { return "英字 (a〜z) だけにしてください" }
        if lower != except, words[lower] != nil { return "すでにあります" }
        return nil
    }

    func setLearned(_ word: String, english: Bool, oldWord: String?) -> String? {
        if let error = checkLearned(word, except: oldWord) { return error }
        if let oldWord, words[oldWord] == nil { return "「\(oldWord)」は一覧にありません" }
        let old = oldWord.flatMap { words.removeValue(forKey: $0) }
        let lower = word.lowercased()
        words[lower] = LearnedWord(word: lower, english: english, count: max(old?.count ?? 0, 2), used: old?.used ?? Date(), active: true)
        version += 1
        return nil
    }

    func removeLearned(_ words: [String]) -> String? {
        for word in words { self.words.removeValue(forKey: word) }
        version += 1
        return nil
    }
}

/// --self-test 用の、メモリの上だけの偽の操作 (本体の UserDictionary・TermDomains と同じ決まり)。
final class FakeOperations: DictionaryOperations {
    var words: [WordKey] = []
    var excluded: Set<WordKey> = []

    func add(_ key: WordKey) -> String? {
        if words.contains(key) { return "同じ読みと単語が、すでに登録されています。" }
        words.append(key)
        return nil
    }

    func addMany(_ keys: [WordKey]) -> (error: String?, added: [WordKey]) {
        let added = keys.filter { add($0) == nil }
        return (nil, added)
    }

    func update(from old: WordKey, to new: WordKey) -> String? {
        guard let index = words.firstIndex(of: old) else { return "元の語が見つかりません" }
        if old != new && words.contains(new) { return "同じ読みと単語が、すでに登録されています。" }
        words[index] = new
        return nil
    }

    func remove(_ keys: [WordKey]) -> (error: String?, removed: [RemovedEntry]) {
        let targets = Set(keys)
        let removed = words.enumerated().filter { targets.contains($0.element) }.map { RemovedEntry(index: $0.offset, key: $0.element) }
        words.removeAll { targets.contains($0) }
        return (nil, removed)
    }

    func restore(_ entries: [RemovedEntry]) -> String? {
        for entry in entries.sorted(by: { $0.index < $1.index }) where !words.contains(entry.key) {
            words.insert(entry.key, at: min(entry.index, words.count))
        }
        return nil
    }

    func setExcluded(_ keys: [WordKey], excluded: Bool) -> String? {
        if excluded { self.excluded.formUnion(keys) } else { self.excluded.subtract(keys) }
        return nil
    }

    func editTerm(original: WordKey, to new: WordKey) -> (error: String?, added: Bool) {
        let added = add(new) == nil
        if original != new { excluded.insert(original) }
        return (nil, added)
    }

    // 自作の専門用語集 (メモリの上だけ)
    var domains: [String: (name: String, words: [WordKey], enabled: Bool)] = [:]

    func moveToDomain(id: String, keys: [WordKey]) -> (error: String?, outcome: MoveOutcome) {
        guard domains[id] != nil else { return ("その専門用語集が見つかりません", MoveOutcome()) }
        var outcome = MoveOutcome()
        let movable = keys.filter { $0.reading.count >= 2 }
        outcome.skipped = keys.filter { $0.reading.count < 2 }.map { SkippedWord(key: $0, reason: "読みが短い") }
        outcome.added = movable.filter { !domains[id]!.words.contains($0) }
        domains[id]!.words.append(contentsOf: outcome.added)
        outcome.removed = remove(movable).removed
        return (nil, outcome)
    }

    func addTerms(id: String, keys: [WordKey]) -> (error: String?, added: [WordKey], skipped: [SkippedWord]) {
        guard domains[id] != nil else { return ("その専門用語集が見つかりません", [], []) }
        let added = keys.filter { !domains[id]!.words.contains($0) }
        domains[id]!.words.append(contentsOf: added)
        return (nil, added, [])
    }

    func removeTerms(id: String, keys: [WordKey]) -> (error: String?, removed: [RemovedTerm]) {
        guard let domain = domains[id] else { return ("その専門用語集が見つかりません", []) }
        let targets = Set(keys)
        let removed = domain.words.enumerated().filter { targets.contains($0.element) }.map { RemovedTerm(index: $0.offset, key: $0.element) }
        domains[id]!.words.removeAll { targets.contains($0) }
        return (nil, removed)
    }

    func restoreTerms(id: String, entries: [RemovedTerm]) -> String? {
        guard domains[id] != nil else { return "その専門用語集が見つかりません" }
        for entry in entries.sorted(by: { $0.index < $1.index }) where !domains[id]!.words.contains(entry.key) {
            domains[id]!.words.insert(entry.key, at: min(entry.index, domains[id]!.words.count))
        }
        return nil
    }

    func updateTerm(id: String, from old: WordKey, to new: WordKey) -> String? {
        guard let index = domains[id]?.words.firstIndex(of: old) else { return "元の語が見つかりません" }
        domains[id]!.words[index] = new
        return nil
    }

    func deleteDomain(id: String) -> (error: String?, deleted: DeletedDomain?) {
        guard let domain = domains.removeValue(forKey: id) else { return ("その専門用語集が見つかりません", nil) }
        return (nil, DeletedDomain(id: id, name: domain.name, content: domain.words.map { "\($0.reading)\t\($0.word)" }.joined(separator: "\n"), wasEnabled: domain.enabled))
    }

    func restoreDomain(_ deleted: DeletedDomain) -> String? {
        domains[deleted.id] = (deleted.name, FfiFormat.parseKeys(deleted.content), deleted.wasEnabled)
        return nil
    }

    func renameDomain(id: String, name: String) -> String? {
        guard domains[id] != nil else { return "その専門用語集が見つかりません" }
        domains[id]!.name = name
        return nil
    }
}
