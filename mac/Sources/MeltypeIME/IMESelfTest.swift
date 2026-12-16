// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox

/// `Meltype --self-test`: IME の Swift 側の純粋な関数を確かめる (辞書の管理画面の `MeltypeDictionary --self-test` と同じ形)。
/// コマンドライン ツールだけの環境では Swift のテスト (XCTest / swift-testing) が動かないので、実行ファイルに組み込んでおく。
/// IMKServer は立てず、本体 (libMeltypeNative.dylib) も macOS の辞書も読まず、通信もしない。
/// 利用者のデータ (保存場所のファイル) と設定 (UserDefaults) は読み書きしない。
/// 更新の確認 (Updater・UpdateSettings) と Zenzai (ZenzaiModel・ZenzaiSelfTest。こちらは `--zenzai-self-test`) は対象にしない
/// (ただし 8 の、Zenzai の設定の見張りの間隔と知らせのまとめ方は、時計・ファイルに触らない純粋な計算なのでここで見る)。
///   1. キー対応 (KeyMapping): 特別なキー・英数字・記号・JIS かなの物理キー・修飾キーのビット
///   2. 候補の意味の整え (CandidateDictionary): 引く語の判定・定義からの 1 文の取り出し
///   3. 案内の置き直し (SuggestionHint): 候補ウィンドウを避ける位置 (右 → 上 → 下)
///   4. 本体の応答の読み取り (NativeCore): 結果の JSON・登録の提案・専門用語集の分野・設定の JSON
///   5. 入力モードの ID (InputSourceRegistration): 入力メニューの英数の辞書のキーを英数の ID にそろえる
///   6. クイック語句登録 (QuickAddWord): 登録キーの判定・読みの既定値の決め方 (要件 067)
///   7. 登録提案パネル (SuggestionPanel): 表示語の省略・高さ・表示枠の計算と上端固定
///   8. Zenzai の設定の見張り (ZenzaiPollTiming・ZenzaiWatchCoalescer): タイマーの間隔と許容幅・続けて届く知らせを 1 回にまとめる (要件 115)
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
            ("Zenzai の設定の見張り", checkZenzaiPollTiming),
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

    // ---- 8. Zenzai の設定の見張り (要件 115) ----

    /// 知らせの時刻の並びを流し、poll した時刻を返す (期限が来たら fire を呼ぶ。end まで)。
    private static func coalescedPolls(events: [TimeInterval], until end: TimeInterval) -> [TimeInterval] {
        var coalescer = ZenzaiWatchCoalescer()
        var polls: [TimeInterval] = []
        var next: TimeInterval?
        var pending = events.sorted()
        while true {
            let upcoming = pending.first
            if let due = next, due <= end, upcoming.map({ due < $0 }) ?? true {
                let result = coalescer.fire(at: due)
                if result.poll { polls.append(due) }
                next = result.next
                continue
            }
            guard let event = upcoming, event <= end else { break }
            pending.removeFirst()
            next = coalescer.note(at: event)
        }
        return polls
    }

    static func checkZenzaiPollTiming(_ check: (Bool, String) -> Void) {
        let off = ZenzaiPollTiming.timing(enabled: false, watching: true)
        let on = ZenzaiPollTiming.timing(enabled: true, watching: true)
        let offBlind = ZenzaiPollTiming.timing(enabled: false, watching: false)
        let onBlind = ZenzaiPollTiming.timing(enabled: true, watching: false)
        check(on.interval == 2 && onBlind.interval == 2, "ON のあいだは今までどおり 2 秒ごと (取得・先読みを待つ)")
        check(offBlind.interval == 2, "知らせを受けられないときは今までどおり 2 秒ごと")
        check(off.interval > on.interval && off.interval <= 60, "OFF で知らせを受けられるときは、保険として長い間隔 (60 秒以下)")
        check([off, on, offBlind, onBlind].allSatisfy { $0.tolerance > 0 && $0.tolerance >= $0.interval * 0.1 && $0.tolerance < $0.interval },
              "どの間隔にも許容幅を付ける (間隔の 1 割以上、間隔より短い)")
        check(on.interval + on.tolerance <= 3 && offBlind.interval + offBlind.tolerance <= 3, "ON のあいだ・見張りが無いあいだは 3 秒以内に見直す (準備ができてからの先読み・見張りが無いときの ON の拾いは今と同じ)")
        check(ZenzaiWatchCoalescer.settle > 0.5, "知らせから poll まで、本体が config.json を調べ直す間隔 (0.5 秒) より長く待つ")
        check(ZenzaiWatchCoalescer.settle + ZenzaiWatchCoalescer.slack < ZenzaiWatchCoalescer.maxWait && ZenzaiWatchCoalescer.maxWait <= 5,
              "まとめる上限は落ち着くまでの待ちより長く、5 秒以下")

        var empty = ZenzaiWatchCoalescer()
        let none = empty.fire(at: 10)
        check(empty.deadline == nil && !none.poll && none.next == nil, "知らせが無ければ poll しない")
        let settle = ZenzaiWatchCoalescer.settle
        let maxWait = ZenzaiWatchCoalescer.maxWait
        check(coalescedPolls(events: [1], until: 100) == [1 + settle], "1 回の知らせは、落ち着いてから 1 回 poll する")
        check(coalescedPolls(events: [1, 1.001], until: 100) == [1.001 + settle], "保存 1 回分の 2 つの知らせ (一時ファイルを作る・置き換える) は 1 回にまとめる")
        check(coalescedPolls(events: [1, 1.2, 1.4, 1.6], until: 100) == [1.6 + settle], "続けて届く知らせは、最後の知らせから落ち着いてから 1 回だけ poll する")
        check(coalescedPolls(events: [1, 1 + settle + 1], until: 100).count == 2, "間の空いた 2 回の知らせは 2 回 poll する")
        let stream = stride(from: 0.0, through: 10.0, by: 0.5).map { $0 }
        let streamPolls = coalescedPolls(events: stream, until: 100)
        check(streamPolls.first.map { abs($0 - maxWait) < 0.0001 } == true, "知らせが途切れなくても、最初から上限の時間で 1 回 poll する")
        check(streamPolls.last.map { abs($0 - (10 + settle)) < 0.0001 } == true, "途切れなく届いた最後の知らせも、落ち着いてから poll する (最後の書き込みを読み落とさない)")
        check(streamPolls.count <= Int(10 / maxWait) + 2, "途切れなく届いても poll は上限の時間に 1 回ほど")
        check(zip(streamPolls, streamPolls.dropFirst()).allSatisfy { $1 - $0 > settle / 2 }, "poll が続けて起きない")

        var early = ZenzaiWatchCoalescer()
        let due = early.note(at: 5)
        let tooEarly = early.fire(at: due - 0.2)
        check(!tooEarly.poll && tooEarly.next == due, "期限より早く呼ばれたら poll せず、同じ期限を返す")
        let onTime = early.fire(at: due - ZenzaiWatchCoalescer.slack / 2)
        check(onTime.poll && onTime.next == nil && early.deadline == nil, "期限のわずか前 (時計の誤差の内) なら poll して、まとめを空にする")
        var late = ZenzaiWatchCoalescer()
        _ = late.note(at: 5)
        _ = late.note(at: 4)
        check(late.deadline == 5 + settle, "時刻が戻った知らせが来ても、最後の知らせは戻さない")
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
