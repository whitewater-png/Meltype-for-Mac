// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox

/// `Meltype --self-test`: IME の Swift 側の純粋な関数を確かめる (辞書の管理画面の `MeltypeDictionary --self-test` と同じ形)。
/// コマンドライン ツールだけの環境では Swift のテスト (XCTest / swift-testing) が動かないので、実行ファイルに組み込んでおく。
/// IMKServer は立てず、本体 (libMeltypeNative.dylib) も macOS の辞書も読まず、通信もしない。
/// 利用者のデータ (保存場所のファイル) と設定 (UserDefaults) は読み書きしない。
/// 更新の確認 (Updater・UpdateSettings) と Zenzai (ZenzaiModel・ZenzaiSelfTest。こちらは `--zenzai-self-test`) は対象にしない。
///   1. キー対応 (KeyMapping): 特別なキー・英数字・記号・JIS かなの物理キー・修飾キーのビット
///   2. 候補の意味の整え (CandidateDictionary): 引く語の判定・定義からの 1 文の取り出し
///   3. 案内の置き直し (SuggestionHint): 候補ウィンドウを避ける位置 (右 → 上 → 下)
///   4. 本体の応答の読み取り (NativeCore): 結果の JSON・登録の提案・専門用語集の分野・設定の JSON
///   5. 入力モードの ID (InputSourceRegistration): 入力メニューの英数の辞書のキーを英数の ID にそろえる
///   6. クイック語句登録 (QuickAddWord): 登録キーの判定・読みの既定値の決め方 (要件 067)
///   7. 登録提案パネル (SuggestionPanel): 表示語の省略・高さ・表示枠の計算と上端固定
///   8. 登録提案パネルの畳み (SuggestionPanel): 処理した行の見つけ方・次に選ぶ行・行の位置と高さ・動きの長さ・読み上げの文 (要件 114)
enum IMESelfTest {
    /// すべて通れば true。出力は辞書の管理画面の self-test と同じ (群ごとの件数・FAIL の行・最後に合計)。
    static func run(log: (String) -> Void) -> Bool {
        var failures: [String] = []
        var checks = 0
        func check(_ condition: Bool, _ message: String) {
            checks += 1
            if !condition { failures.append(message) }
        }
        let groups: [(String, ((Bool, String) -> Void) -> Void)] = [
            ("キー対応", checkKeyMapping),
            ("候補の意味の整え", checkCandidateDictionary),
            ("案内の置き直し", checkSuggestionHint),
            ("本体の応答の読み取り", checkNativeCore),
            ("入力モードの ID", checkModeID),
            ("クイック語句登録", checkQuickAddWord),
            ("登録提案パネル", checkSuggestionPanel),
            ("登録提案パネルの畳み", checkSuggestionCollapse),
        ]
        for (name, body) in groups {
            let before = checks
            body(check)
            log("\(name): \(checks - before) 件")
        }
        for failure in failures { log("FAIL: \(failure)") }
        log(failures.isEmpty ? "PASS: \(checks) 件" : "FAIL: \(failures.count) / \(checks) 件")
        return failures.isEmpty
    }

    // ---- 6. クイック語句登録 (要件 067) ----

    static func checkQuickAddWord(_ check: (Bool, String) -> Void) {
        let cs: NSEvent.ModifierFlags = [.control, .shift]
        check(QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: cs, hasMarkedText: true), "Ctrl+Shift+A (変換ボックスあり) は登録キー")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: cs, hasMarkedText: false), "変換ボックスが無いときは触らない")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: [.control], hasMarkedText: true), "Ctrl だけ (Shift なし) は違う")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: [.shift], hasMarkedText: true), "Shift だけは違う")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: [.control, .shift, .option], hasMarkedText: true), "Option が付けば違う")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: [.control, .shift, .command], hasMarkedText: true), "Command が付けば違う")
        check(!QuickAddWord.isTrigger(keyCode: kVK_ANSI_B, flags: cs, hasMarkedText: true), "別のキーは違う")
        check(QuickAddWord.isTrigger(keyCode: kVK_ANSI_A, flags: [.control, .shift, .capsLock], hasMarkedText: true), "CapsLock は無視する")
        check(key(kVK_ANSI_A, "A", cs).map { QuickAddWord.isTrigger(keyCode: Int($0.keyCode), flags: $0.modifierFlags, hasMarkedText: true) } == true, "NSEvent から作っても登録キー")
        let none: (String) -> String? = { _ in nil }
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "きごうとう", converting: false, estimate: none) == "きごうとう", "変換前のひらがなはそのまま読みにする")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "らーめん", converting: false, estimate: { _ in "x" }) == "らーめん", "長音符もひらがな扱い")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "記号等", converting: true, estimate: { $0 == "記号等" ? "きごうとう" : nil }) == "きごうとう", "変換中は推定に頼る")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "きごうとう", converting: true, estimate: { _ in "ちがう" }) == "ちがう", "変換中は文字がひらがなでも推定を使う (ひらがなのままの候補は推定も同じ読みになる)")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "kigoutou", converting: false, estimate: none) == "", "英字で推定も無ければ空")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "  ", converting: false, estimate: { _ in "あ" }) == "", "空白だけは空")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "記号", converting: true, estimate: { _ in " きごう\n" }) == "きごう", "推定の前後の空白は取る")
        check(QuickAddWord.defaultReading(viewReading: nil, viewText: "語等", converting: true, estimate: { _ in "こ\u{3099}うとう" }) == "ごうとう"
              && QuickAddWord.isHiragana(QuickAddWord.defaultReading(viewReading: nil, viewText: "語等", converting: true, estimate: { _ in "こ\u{3099}うとう" })), "濁点が分かれた形の推定は合成した形にそろえる (実機の不具合)")
        check(QuickAddWord.defaultReading(viewReading: "きごうとう", viewText: "記号等", converting: true, estimate: { _ in "ちがう" }) == "きごうとう", "本体が読みを渡せば、変換中でもそれを使う (推定に頼らない)")
        check(QuickAddWord.defaultReading(viewReading: "こ\u{3099}うとう", viewText: "語等", converting: true, estimate: none) == "ごうとう", "本体の読みも合成した形にそろえる")
        check(QuickAddWord.defaultReading(viewReading: " ", viewText: "きごう", converting: false, estimate: none) == "きごう", "本体の読みが空なら今までの決め方に戻る")
        check(QuickAddWord.defaultWord(viewText: " 記号等 ", maxLength: 100) == "記号等", "語の既定値は見えている文字 (前後の空白は取る)")
        check(QuickAddWord.defaultWord(viewText: String(repeating: "あ", count: 101), maxLength: 100) == "" && QuickAddWord.defaultWord(viewText: "a\nb", maxLength: 100) == "", "長すぎる・改行を含む文字は語の既定値にしない")
        check(QuickAddWord.normalized("き\u{3053}\u{3099}う\n") == "きごう" && QuickAddWord.normalized("が\u{3099}") != "", "ダイアログから返った濁点が分かれた文字は合成した形にそろえる (実機の不具合)")
        check(QuickAddWord.isHiragana("あー") && !QuickAddWord.isHiragana("ア") && !QuickAddWord.isHiragana("a") && !QuickAddWord.isHiragana(""), "ひらがな判定")
    }

    // ---- 7. 登録提案パネル ----

    static func checkSuggestionPanel(_ check: (Bool, String) -> Void) {
        check(SuggestionPanel.displayWord("共有") == "共有", "20 文字以下はそのまま")
        let twenty = String(repeating: "あ", count: 20)
        check(SuggestionPanel.displayWord(twenty) == twenty, "ちょうど 20 文字は省略しない")
        check(SuggestionPanel.displayWord(twenty + "い") == twenty + "…", "21 文字以上は先頭 20 文字 + …")

        let h1 = SuggestionPanel.panelHeight(itemCount: 1, hasError: false)
        let h3 = SuggestionPanel.panelHeight(itemCount: 3, hasError: false)
        let h1Err = SuggestionPanel.panelHeight(itemCount: 1, hasError: true)
        check(h3 > h1, "件数が増えるとパネルが高くなる")
        check(h1Err > h1, "エラーがあるとパネルが高くなる")

        let screen = NSRect(x: 0, y: 0, width: 1440, height: 900)
        let size3 = NSSize(width: SuggestionPanel.panelWidth, height: h3)
        let first = SuggestionPanel.panelFrame(size: size3, anchor: NSPoint(x: 1380, y: 880), topRight: nil, visibleFrame: screen)
        check(screen.contains(first), "画面右上のクリックでも画面内に収まる")

        // 更新時は右上の位置 (maxX, maxY) を固定して下方向だけ縮む (連続クリックで次の行が同じ位置に来る)
        let size2 = NSSize(width: SuggestionPanel.panelWidth, height: SuggestionPanel.panelHeight(itemCount: 2, hasError: false))
        let topRight = NSPoint(x: first.maxX, y: first.maxY)
        let next = SuggestionPanel.panelFrame(size: size2, anchor: NSPoint(x: 100, y: 100), topRight: topRight, visibleFrame: screen)
        check(abs(next.maxX - topRight.x) < 0.01 && abs(next.maxY - topRight.y) < 0.01, "更新時は右上を固定する")
        check(next.minY > first.minY, "件数が減ると下端だけ上がる")

        let clamped = SuggestionPanel.panelFrame(size: size3, anchor: NSPoint(x: 10, y: 10), topRight: nil, visibleFrame: screen)
        check(screen.contains(clamped), "画面左下端のクリックでも画面内に収まる")
    }

    // ---- 8. 登録提案パネルの畳み (要件 114) ----

    static func checkSuggestionCollapse(_ check: (Bool, String) -> Void) {
        typealias P = SuggestionPanel
        let a = SuggestionItem(reading: "めるたいぷ", word: "Meltype")
        let b = SuggestionItem(reading: "きごうとう", word: "記号等")
        let c = SuggestionItem(reading: "ぎっと", word: "Git")
        let d = SuggestionItem(reading: "ぎっと", word: "git")
        // 処理した行の見つけ方 (抜いただけなら番号、そうでなければ nil で全部作り直す)
        check(P.removedIndices(old: [a, b, c], new: [a, c]) == [1], "真ん中の行を処理したら 1 番を抜く")
        check(P.removedIndices(old: [a, b, c], new: [b, c]) == [0] && P.removedIndices(old: [a, b, c], new: [a, b]) == [2], "先頭・最後の行も抜ける")
        check(P.removedIndices(old: [a, b, c], new: [a, b, c]) == [], "何も減らなければ空 (登録に失敗して行が残るとき)")
        check(P.removedIndices(old: [a, b, c], new: [c]) == [0, 1], "2 行いっぺんに減っても抜いた行を全部返す")
        check(P.removedIndices(old: [a], new: []) == [0], "最後の 1 件を抜く")
        check(P.removedIndices(old: [a, b], new: [a, b, c]) == nil, "新しい提案が加わったら作り直す")
        check(P.removedIndices(old: [a, b, c], new: [c, a]) == nil, "順番が変わったら作り直す")
        check(P.removedIndices(old: [c, b], new: [d]) == nil, "読みが同じでも語が違えば別の提案 (作り直す)")
        check(P.removedIndices(old: [a, a, b], new: [a, b]) == [1], "同じ提案が 2 つあれば後ろを抜く")
        // 次に選ぶ行 (残りの並びの中の番号)
        check(P.indexAfterRemoval(clickedIndex: 1, removed: [1], remainingCount: 2) == 1, "押した行が消えたら、その位置に繰り上がった次の行")
        check(P.indexAfterRemoval(clickedIndex: 0, removed: [0], remainingCount: 2) == 0, "先頭を押したら新しい先頭")
        check(P.indexAfterRemoval(clickedIndex: 2, removed: [2], remainingCount: 2) == 1, "最後の行を押したら新しい最後の行")
        check(P.indexAfterRemoval(clickedIndex: 1, removed: [], remainingCount: 3) == 1, "行が残れば (登録に失敗) 同じ行")
        check(P.indexAfterRemoval(clickedIndex: 2, removed: [0], remainingCount: 2) == 1, "上の行が消えれば、押した行の番号は 1 つ上がる")
        check(P.indexAfterRemoval(clickedIndex: 2, removed: [0, 2], remainingCount: 1) == 0, "押した行と上の行が消えたら、残った行")
        check(P.indexAfterRemoval(clickedIndex: 0, removed: [0], remainingCount: 0) == nil, "残りが 0 件なら選ぶ行は無い (パネルを閉じる)")
        // 行の位置とパネルの高さ (1 行消えると、パネルは 1 行分 = 行の高さ + 区切り線 1pt だけ縮む)
        for count in 1...5 {
            let rowsEnd = P.rowTop(index: count) - 1
            check(abs(rowsEnd + P.padding - P.panelHeight(itemCount: count, hasError: false)) < 0.01, "\(count) 件: 最後の行の下端 + 余白 = パネルの高さ")
            check(abs(rowsEnd + 4 + P.errorHeight + P.padding - P.panelHeight(itemCount: count, hasError: true)) < 0.01, "\(count) 件: エラーの枠を足した高さも合う")
            check(P.errorLabelTop(itemCount: count) > rowsEnd && P.errorLabelTop(itemCount: count) + 16 <= P.panelHeight(itemCount: count, hasError: true) - P.padding,
                  "\(count) 件: エラーの文は最後の行の下、パネルの中に収まる")
            check(abs((P.panelHeight(itemCount: count + 1, hasError: false) - P.panelHeight(itemCount: count, hasError: false))
                      - (P.rowTop(index: count) - P.rowTop(index: count - 1))) < 0.01, "\(count + 1) → \(count) 件: 縮む高さ = 行の間隔")
        }
        check(abs(P.rowTop(index: 0) - (P.padding + P.headerHeight)) < 0.01, "先頭の行はヘッダーのすぐ下")
        // 動きの長さ
        check(P.collapseDuration(reduceMotion: true) == 0, "視差効果を減らすなら動かさない")
        check(P.collapseDuration(reduceMotion: false) > 0 && P.collapseDuration(reduceMotion: false) <= 0.25, "畳む長さは 0.25 秒以下")
        // VoiceOver の読み上げ
        let accepted = P.announcement(word: "Meltype", accepted: true, error: nil, remaining: 2)
        check(accepted.contains("「Meltype」を登録しました") && accepted.contains("残り 2 件"), "登録したら語と残りの件数")
        check(P.announcement(word: "Git", accepted: false, error: nil, remaining: 1).contains("「Git」は登録しません")
              && P.announcement(word: "Git", accepted: false, error: nil, remaining: 1).contains("残り 1 件"), "登録しないときも残りの件数")
        check(P.announcement(word: "Git", accepted: true, error: nil, remaining: 0).contains("提案はもうありません"), "最後の 1 件なら、もう無いと伝える")
        let failed = P.announcement(word: "Git", accepted: true, error: "保存できません", remaining: 3)
        check(failed.contains("登録できませんでした") && failed.contains("保存できません") && !failed.contains("登録しました"), "失敗したらエラーの文を伝える")
        check(P.announcement(word: "Git", accepted: true, error: "", remaining: 1).contains("登録しました"), "空のエラーは失敗にしない")
        let long = String(repeating: "あ", count: 25)
        check(P.announcement(word: long, accepted: true, error: nil, remaining: 1).contains(String(repeating: "あ", count: 20) + "…」"), "長い語は表示と同じく省略して読む")
    }

    // ---- 5. 入力モードの ID (入力メニューから来るモードの文字列。fork issue #22) ----

    static func checkModeID(_ check: (Bool, String) -> Void) {
        let roman = InputSourceRegistration.romanModeID
        let japanese = InputSourceRegistration.modeID
        check(InputSourceRegistration.canonicalModeID("com.apple.inputmethod.Roman") == roman, "英数の辞書のキー (標準名) は英数の ID になる")
        check(InputSourceRegistration.canonicalModeID(roman) == roman, "英数の ID はそのまま")
        check(InputSourceRegistration.canonicalModeID(japanese) == japanese, "日本語の ID はそのまま")
        check(InputSourceRegistration.canonicalModeID("com.apple.inputmethod.Japanese") == "com.apple.inputmethod.Japanese", "知らない文字列はそのまま (日本語にも英数にもしない)")
        check(InputSourceRegistration.canonicalModeID("") == "", "空の文字列はそのまま")
    }

    // ---- 1. キー対応 ----

    /// キーを押したときの NSEvent を作る (画面・アプリは要らない)。
    private static func key(_ keyCode: Int, _ characters: String, _ flags: NSEvent.ModifierFlags = []) -> NSEvent? {
        NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: flags, timestamp: 0, windowNumber: 0, context: nil,
                         characters: characters, charactersIgnoringModifiers: characters, isARepeat: false, keyCode: UInt16(keyCode))
    }

    private static func vk(_ keyCode: Int, _ characters: String, _ flags: NSEvent.ModifierFlags = [], kana: Bool = false) -> Int32? {
        guard let event = key(keyCode, characters, flags) else { return -1 }   // 作れなければ、どの期待値とも合わない値
        return KeyMapping.virtualKey(for: event, kana: kana)
    }

    static func checkKeyMapping(_ check: (Bool, String) -> Void) {
        check(key(kVK_ANSI_A, "a") != nil, "キーの NSEvent を作れる")
        // 特別なキー (文字ではなくキーコードで決まる)
        check(vk(kVK_Return, "\r") == 0x0D && vk(kVK_ANSI_KeypadEnter, "\u{3}") == 0x0D, "Return・テンキーの Enter は 0x0D")
        check(vk(kVK_Delete, "\u{7F}") == 0x08 && vk(kVK_ForwardDelete, "\u{F728}") == 0x2E && vk(kVK_Escape, "\u{1B}") == 0x1B,
              "BackSpace 0x08・Delete 0x2E・Esc 0x1B")
        check(vk(kVK_LeftArrow, "\u{F702}") == 0x25 && vk(kVK_UpArrow, "\u{F700}") == 0x26
              && vk(kVK_RightArrow, "\u{F703}") == 0x27 && vk(kVK_DownArrow, "\u{F701}") == 0x28, "矢印は 0x25〜0x28")
        check(vk(kVK_F6, "\u{F709}") == 0x75 && vk(kVK_F7, "\u{F70A}") == 0x76 && vk(kVK_F10, "\u{F70D}") == 0x79, "F6 0x75・F7 0x76・F10 0x79")
        check(vk(kVK_Space, " ") == 0x20 && vk(kVK_Tab, "\t") == 0x09, "Space 0x20・Tab 0x09")
        // 英数字 (文字で決まる。大文字も同じキー)
        check(vk(kVK_ANSI_A, "a") == 0x41 && vk(kVK_ANSI_A, "A", .shift) == 0x41 && vk(kVK_ANSI_Z, "z") == 0x5A, "英字は大文字の ASCII (A 0x41・Z 0x5A)")
        check(vk(kVK_ANSI_5, "5") == 0x35 && vk(kVK_ANSI_0, "0") == 0x30, "数字は ASCII (5 0x35・0 0x30)")
        // 記号: US 配列・JIS 配列の代表キー
        check(vk(kVK_ANSI_Comma, ",") == 0xBC && vk(kVK_ANSI_Period, ".") == 0xBE && vk(kVK_ANSI_Minus, "-") == 0xBD && vk(kVK_ANSI_Slash, "/") == 0xBF,
              ", . - / は OEM のキーコード")
        check(vk(kVK_ANSI_LeftBracket, "[") == 0xDB && vk(kVK_ANSI_RightBracket, "]") == 0xDD, "US の [ ] は 0xDB・0xDD")
        check(vk(kVK_ANSI_LeftBracket, "@") == 0x07 && vk(kVK_ANSI_Equal, "^") == 0x07 && vk(kVK_JIS_Yen, "¥") == 0x07,
              "JIS の @ ^ ¥ (ローマ字入力) は「その他の文字」0x07")
        check(vk(kVK_ANSI_Quote, "'") == 0xDE && vk(kVK_ANSI_Quote, ":") == 0xDE && vk(kVK_ANSI_Semicolon, ";") == 0xBA,
              "Quote の位置は文字によらず 0xDE (US の ' も JIS の : も)、Semicolon は 0xBA")
        check(vk(200, "\u{10}") == nil && vk(200, "") == nil, "制御文字・文字の無いキーは nil (アプリに渡す)")
        // JIS かな入力: 物理キーの位置で決まる
        check(KeyMapping.kanaVirtualKey(for: kVK_JIS_Yen) == 0xDC && KeyMapping.kanaVirtualKey(for: kVK_JIS_Underscore) == 0xE2
              && KeyMapping.kanaVirtualKey(for: kVK_ANSI_Equal) == 0xDE, "かな: ¥ (ー) 0xDC・_ (ろ) 0xE2・^ (へ) 0xDE")
        check(KeyMapping.kanaVirtualKey(for: kVK_ANSI_0) == 0x30 && KeyMapping.kanaVirtualKey(for: kVK_Return) == nil
              && KeyMapping.kanaVirtualKey(for: kVK_Space) == nil, "かな: 0 は 0x30、Return・Space はかなのキーではない")
        check(vk(kVK_JIS_Yen, "¥", kana: true) == 0xDC && vk(kVK_Return, "\r", kana: true) == 0x0D, "かな入力でも、かなのキー以外は今までどおり")
        check(vk(kVK_ANSI_Equal, "^", .command, kana: true) == 0x07 && vk(kVK_ANSI_Equal, "^", .control, kana: true) == 0x07
              && vk(kVK_ANSI_Equal, "^", .shift, kana: true) == 0xDE, "かな入力で Command・Control を押したキーは文字で引く (Shift は物理キーのまま)")
        // 修飾キーのビット
        check(KeyMapping.modifierBits([]) == 0 && KeyMapping.modifierBits(.shift) == 1 && KeyMapping.modifierBits(.control) == 2
              && KeyMapping.modifierBits(.option) == 4 && KeyMapping.modifierBits(.command) == 8, "修飾キー: Shift 1・Control 2・Option 4・Command 8")
        check(KeyMapping.modifierBits([.shift, .control, .option, .command]) == 15 && KeyMapping.modifierBits([.control, .option]) == 6,
              "修飾キーの組み合わせはビットの和")
        check(KeyMapping.modifierBits([.capsLock, .function, .numericPad]) == 0 && KeyMapping.modifierBits([.capsLock, .shift]) == 1,
              "Caps Lock・fn・テンキーの印は渡さない")
    }

    // ---- 2. 候補の意味の整え ----

    static func checkCandidateDictionary(_ check: (Bool, String) -> Void) {
        typealias D = CandidateDictionary
        check(D.normalize("Ｄｏｎ’ｔ") == "Don't", "全角英字を半角に、’ を ' に")
        check(D.isLookupWord("meeting") && D.isLookupWord("Ｍｅｅｔｉｎｇ") && D.isLookupWord("don’t") && D.isLookupWord("run-up"),
              "英字 (全角・’・- を含む) は引く")
        check(!D.isLookupWord("a") && !D.isLookupWord("x1") && !D.isLookupWord("日本") && !D.isLookupWord("-ab") && !D.isLookupWord(""),
              "1 文字・数字入り・日本語・英字で始まらない語は引かない")
        // (A) 国語辞典の外来語
        check(D.summary(of: "ミーティング 0meeting打ち合わせや連絡のための会合。", word: "meeting") == "ミーティング：打ち合わせや連絡のための会合",
              "(A) meeting → 見出し：本文 (「。」で切る)")
        check(D.summary(of: "エラー 1error（名）スル ① やり損なうこと。② 野球で", word: "error") == "エラー：（名）スル ① やり損なうこと",
              "(A) error → 「。」の手前で切る")
        check(D.summary(of: "デプロイ 3deploy →デプロイメント", word: "deploy") == "デプロイ：→デプロイメント", "(A) deploy → 矢印の参照")
        // (A′) 発音つきの英英、(B) 英和
        check(D.summary(of: "Kyoto Kyo·to | kēˈ(y)ōdō | an industrial city in central Japan", word: "Kyoto") == "Kyoto：an industrial city in central Japan",
              "(A′) Kyoto → 発音の後ろだけ")
        check(D.summary(of: "To･ky･o | tóʊkiòʊ | 名詞東京.", word: "Tokyo") == "名詞東京." && D.summary(of: "To･ky･o | tóʊkiòʊ | 名詞東京.", word: "tokyo") == "名詞東京.",
              "(B) Tokyo / tokyo → 2 つ目の | の後ろ (先頭の大文字の違いは当てる)")
        // 別の語・略語を出さない
        check(D.summary(of: "ラン 1running走ること。", word: "run") == nil && D.summary(of: "ラン 1run-up助走。", word: "run") == nil
              && D.summary(of: "ドント 1don't…するな。", word: "don") == nil, "running・run-up・don't を run・don に当てない")
        check(D.summary(of: "エイズ 1AIDS後天性免疫不全症候群。", word: "aids") == nil
              && D.summary(of: "エイズ 1AIDS後天性免疫不全症候群。", word: "AIDS") == "エイズ：後天性免疫不全症候群", "略語の項目は、すべて大文字で選んだときだけ")
        check(D.summary(of: "R. ① 〖ratio〗数学で「比」", word: "river") == nil && D.summary(of: "API 〖American Petroleum Institute〗", word: "api") == nil,
              "どちらの形にも当たらなければ nil")
        check(D.summary(of: "ロング 1long" + String(repeating: "あ", count: 60), word: "long", maxLength: 10) == "ロング：ああああああ…",
              "maxLength 文字で切って「…」")
        check(D.summary(of: "ミーティング 0meeting  打ち合わせ  や\n連絡", word: "meeting") == "ミーティング：打ち合わせ や", "改行で切り、空白をつめる")
    }

    // ---- 3. 案内の置き直し ----

    static func checkSuggestionHint(_ check: (Bool, String) -> Void) {
        let screen = NSRect(x: 0, y: 0, width: 1000, height: 800)
        let frame = NSRect(x: 100, y: 100, width: 200, height: 20)
        func place(_ frame: NSRect, _ blocks: [NSRect], _ screen: NSRect = screen) -> NSRect {
            SuggestionHint.avoided(frame, blocks: blocks, screen: screen)
        }
        check(place(frame, []) == frame, "避ける窓が無ければそのまま")
        check(place(frame, [NSRect(x: 500, y: 500, width: 100, height: 100)]) == frame, "重ならなければそのまま")
        check(place(frame, [NSRect(x: 100, y: 100, width: 0, height: 50)]) == frame, "空の枠は無視する")
        check(place(frame, [NSRect(x: 90, y: 50, width: 300, height: 100)]) == NSRect(x: 394, y: 100, width: 200, height: 20),
              "まず候補ウィンドウの右 (行の高さのまま、4pt 空ける)")
        let nearRight = NSRect(x: 750, y: 100, width: 200, height: 20)
        let window = NSRect(x: 700, y: 50, width: 250, height: 100)
        check(place(nearRight, [window]) == NSRect(x: 750, y: 154, width: 200, height: 20), "右が画面からはみ出すなら上")
        check(place(nearRight, [window], NSRect(x: 0, y: 0, width: 1000, height: 170)) == NSRect(x: 750, y: 26, width: 200, height: 20),
              "上もはみ出すなら下")
        check(place(nearRight, [window], NSRect(x: 0, y: 40, width: 1000, height: 130)) == nearRight, "どこにも置けなければ元のまま")
        check(place(frame, [NSRect(x: 90, y: 50, width: 100, height: 100), NSRect(x: 150, y: 90, width: 150, height: 300)])
              == NSRect(x: 304, y: 100, width: 200, height: 20), "窓が複数なら、全部を合わせた枠の右")
    }

    // ---- 4. 本体の応答の読み取り ----

    private static func decode(_ json: String) -> SessionResult? {
        try? NativeCore.decodeResult(Data(json.utf8))
    }

    static func checkNativeCore(_ check: (Bool, String) -> Void) {
        // 結果の JSON (src/Meltype.Core/Composition/MeltypeSession.cs の SessionResult.ToJson と同じ形)
        let closed = decode(#"{"consumed":false,"commits":[],"view":null}"#)
        check(closed?.consumed == false && closed?.commits.isEmpty == true && closed?.view == nil && closed?.toggle == nil,
              "変換ボックスを閉じる結果 (view が null、toggle は無いキー)")
        let committed = decode(#"{"consumed":true,"commits":[{"deleteBefore":0,"text":"日本語"},{"deleteBefore":3,"text":"Meltype","original":"めるたいぷ"}],"toggle":true,"view":null}"#)
        check(committed?.commits.count == 2 && committed?.commits[0].text == "日本語" && committed?.commits[0].original == nil
              && committed?.commits[1].deleteBefore == 3 && committed?.commits[1].original == "めるたいぷ" && committed?.toggle == true,
              "確定の列 (消す文字数・確定し直しの元の文字列・toggle)")
        let viewJson = #"{"consumed":true,"commits":[],"view":{"text":"へんかん","converting":true,"selectedIndex":1,"selectedClause":0,"hint":"","candidates":["変換","返還"],"clauses":["変換"],"suggestion":null,"meaning":"convert","predictions":["変換する"],"selectedPrediction":-1,"grid":true,"caret":2,"notes":[null,"return"]}}"#
        let view = decode(viewJson)?.view
        check(view?.text == "へんかん" && view?.converting == true && view?.selectedIndex == 1 && view?.candidates == ["変換", "返還"]
              && view?.clauses == ["変換"] && view?.predictions == ["変換する"] && view?.selectedPrediction == -1,
              "変換ボックスの中身 (候補・文節・予測)")
        check(view?.meaning == "convert" && view?.suggestion == nil && view?.grid == true, "意味・もしかして (null)・格子")
        let minimalView = decode(#"{"consumed":true,"commits":[],"view":{"text":"a","converting":false,"selectedIndex":-1,"selectedClause":0,"hint":"","candidates":[],"clauses":[],"meaning":null,"predictions":[],"selectedPrediction":-1}}"#)?.view
        check(minimalView != nil && minimalView?.grid == nil && minimalView?.suggestion == nil, "grid・suggestion の無い古い形も読める")
        check(decode(#"{"consumed":true,"commits":[],"view":{"text":"a","converting":false}}"#) == nil
              && decode(#"{"consumed":true"#) == nil && decode("") == nil, "欠けた・壊れた JSON は nil")
        // 登録の提案 (読み Tab 語)
        let suggestions = NativeCore.parseSuggestions("めるたいぷ\tMeltype\nTab の無い行\n\nかな\t仮\t名\n")
        check(suggestions.map { $0.reading } == ["めるたいぷ", "かな"] && suggestions.map { $0.word } == ["Meltype", "仮\t名"],
              "登録の提案: Tab の無い行・空行は飛ばし、2 つ目の Tab からは語に含める")
        check(NativeCore.parseSuggestions("").isEmpty, "提案が無ければ空")
        // 専門用語集の分野 (ID Tab 名称 Tab 語数 Tab 有効 [Tab 自作])
        let domains = NativeCore.parseTermDomains("medical\t医療\t120\t1\t0\nit\tIT\t多い\t1\nlaw\t法律\t30\t0\nshort\t欄が足りない\t3\n")
        check(domains.map(\.id) == ["medical", "law"] && domains[0].name == "医療" && domains[0].count == 120 && domains[0].enabled
              && !domains[1].enabled, "専門用語集: 語数が数でない行・欄の足りない行は飛ばす")
        // 設定の JSON から「候補の意味を表示」
        check(!NativeCore.showCandidateMeanings(settingsJson: #"{"items":[{"key":"LiveConversion","value":true},{"key":"ShowCandidateMeanings","value":false}]}"#),
              "候補の意味: OFF を読める")
        check(NativeCore.showCandidateMeanings(settingsJson: #"{"items":[{"key":"LiveConversion","value":false}]}"#)
              && NativeCore.showCandidateMeanings(settingsJson: "{ 壊れた")
              && NativeCore.showCandidateMeanings(settingsJson: #"{"items":[{"key":"ShowCandidateMeanings","value":"no"}]}"#),
              "候補の意味: 項目が無い・壊れた・型が違うときは既定 (ON)")
    }
}
