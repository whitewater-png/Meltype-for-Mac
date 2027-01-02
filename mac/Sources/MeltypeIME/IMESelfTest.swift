// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox
import KanaKanjiConverterModuleWithDefaultDictionary
import MeltypeLook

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
///   8. パネルの動きと格子 (PanelMotion・GridCandidateView): 視差効果を減らすときの長さ・マスの位置と番号 (要件 091)
///   9. 格子の番号・位置・見やすさ (GridCandidateView・GridCandidatePanel・PanelDisplayOptions): マスの番号 1〜9 と文字の枠・「7 / 24」・高さ・コントラストを上げるときの塗り・読み上げのラベル (要件 095)
///  10. 格子の長い候補の全文 (GridCandidateView・GridFullTextTip): 省略されたかの判定・出す文字列・待ち時間・全文のパネルの置き場所・読み上げは全文 (要件 102)
///  11. 登録提案パネルの畳み (SuggestionPanel): 処理した行の見つけ方・次に選ぶ行・行の位置と高さ・動きの長さ・読み上げの文 (要件 114)・末尾に入る次の提案と、続けて押せない時間 (要件 132)
///  12. Zenzai の設定の見張り (ZenzaiPollTiming・ZenzaiWatchCoalescer): タイマーの間隔と許容幅・続けて届く知らせを 1 回にまとめる (要件 115)
///  13. 縦の候補一覧の見えている先頭 (CandidateListTop): 範囲の中の移動・下へ出る・上へ出る・1 つずつ動かしたときと同じ (要件 119)
///  14. 格子の置き場所 (GridPlacement): 縦の一覧と同じ側の、入力の行のすぐ隣・行を覆わない・画面からはみ出さない・行の位置が分からないとき (要件 131)
///  15. Zenzai の遅さの休み (ZenzaiOverloadGuard): 休むまでの回数・休む長さの段と上限・落ち着いたら最初に戻る (要件 164)
///  16. 入力メニューの状態の行 (InputMenuStatus)・登録できたときの知らせ (QuickAddWord) (要件 164)・いつも出す項目のまとまり (InputMenuItem。要件 190)
///  17. 自前の候補一覧 (OwnCandidateList・OwnCandidatePanel): 切り替え・どの窓を出すか・見える 1 行目と番号・置き直し・置き場所・キーを取らない (要件 173)・行の中の意味と下の帯の大きさ (要件 190)
///  18. Zenzai の速さの確認 (ZenzaiTrial): 遅い文をいくつまで許すか・最初の読み込みを数えない (要件 195)
///  19. 氷の見た目 (PanelLook・PanelPalette・OwnCandidateList.positionMark): 今までの値が変わらない・字とふちの読みやすさ・アクセントカラー・角の丸み・続きの印・同じ窓の使い回し・意味の帯・登録提案と案内 (要件 190。
///      窓を描いて比べるので、macOS の全体の設定 AppleAccentColor だけは読む)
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
            ("パネルの動きと格子", checkPanelMotion),
            ("格子の番号と位置", checkGridNumbers),
            ("格子の長い候補の全文", checkGridFullText),
            ("登録提案パネルの畳み", checkSuggestionCollapse),
            ("Zenzai の設定の見張り", checkZenzaiPollTiming),
            ("縦の候補一覧の見えている先頭", checkCandidateListTop),
            ("格子の置き場所", checkGridPlacement),
            ("補助アプリとの連携", checkCompanionBridge),
            ("Zenzai の遅さの休み", checkZenzaiOverload),
            ("Zenzai の速さの確認", checkZenzaiTrial),
            ("入力メニューの状態の行", checkInputMenuStatus),
            ("自前の候補一覧", checkOwnCandidateList),
            ("氷の見た目", checkIceLook),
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

    // ---- 17. 自前の候補一覧 (要件 173) ----

    private static func checkOwnCandidateList(_ check: (Bool, String) -> Void) {
        typealias L = OwnCandidateList

        // 切り替え: 値が無い・ON → 自前 (第 3 段)。OFF → macOS の窓
        var keys: [String] = []
        check(L.isEnabled(read: { keys.append($0); return nil }), "切り替えの値が無ければ、自前の一覧")
        check(!L.isEnabled(read: { keys.append($0); return false }) && L.isEnabled(read: { keys.append($0); return true }), "切り替えの値があれば、そのとおり (OFF なら macOS の窓)")
        check(keys == Array(repeating: "MeltypeOwnCandidateList", count: 3), "読むキーは MeltypeOwnCandidateList")

        // どの窓を出すか: 今の updateCandidates の分かれ方を書き写したものと、全組み合わせで比べる
        var wrongOff = 0, wrongOn = 0
        for converting in [false, true] {
            for grid in [nil, false, true] as [Bool?] {
                for predictions in [0, 1, 2, 9] {
                    for count in [0, 1, 2, 9, 10, 50] {
                        let today: L.Window
                        if converting && grid == true && count > 1 { today = .grid }
                        else if !converting && predictions > 0 { today = .imkPredictions }
                        else if converting && count > 1 { today = .imkConversion }
                        else { today = .none }
                        let off = L.window(own: false, converting: converting, grid: grid, predictionCount: predictions, candidateCount: count)
                        let on = L.window(own: true, converting: converting, grid: grid, predictionCount: predictions, candidateCount: count)
                        if off != today { wrongOff += 1 }
                        let expected: L.Window = today == .imkPredictions ? .ownPredictions : today == .imkConversion ? .ownConversion : today
                        if on != expected { wrongOn += 1 }
                    }
                }
            }
        }
        check(wrongOff == 0, "OFF の答えは、今の updateCandidates の分かれ方と同じ (違い \(wrongOff))")
        check(wrongOn == 0, "ON は、一覧と予測だけが自前になる (違い \(wrongOn))")

        // 操作列: 画面の番号と知らせた 1 行目・選んだ候補が見えること・ホイール以外は今の数え方と同じ
        func words(_ n: Int) -> [String] { (0..<n).map { "語\($0)" } }
        var seed: UInt64 = 173
        func random(_ limit: Int) -> Int {
            seed = seed &* 6364136223846793005 &+ 1442695040888963407
            return Int((seed >> 33) % UInt64(limit))
        }
        var numberWrong = 0, hidden = 0, differs = 0, steps = 0, wheels = 0
        for count in 1...60 {
            for useWheel in [false, true] {
                var state: L.State?
                var selected = 0
                var shown = 0, todayTop = 0   // 今の updateCandidates の数え方 (moveDown / moveUp で 1 つずつ動かした結果)
                for _ in 0..<300 {
                    var wheeled = false
                    switch random(useWheel ? 6 : 4) {
                    case 0: selected = (selected + 1) % count
                    case 1: selected = (selected + count - 1) % count
                    case 2: selected = min(selected + 9, count - 1)
                    case 3: selected = max(selected - 9, 0)
                    default:
                        guard let current = state else { continue }
                        state = L.scrolled(current, by: random(41) - 20)
                        wheeled = true
                        wheels += 1
                    }
                    if !wheeled {
                        state = L.next(state, predicting: false, candidates: words(count), clause: 0, selected: selected)
                        if selected < shown - selected { shown = 0; todayTop = 0 }
                        shown = selected
                        todayTop = CandidateListTop.after(top: todayTop, selected: shown)
                    }
                    guard let now = state else { continue }
                    steps += 1
                    let rows = L.rows(now)
                    if rows.count != min(count, 9) || rows.enumerated().contains(where: { $1.number != $0 + 1 || $1.index != now.top + $0 }) { numberWrong += 1 }
                    if !wheeled && !rows.contains(where: { $0.index == selected }) { hidden += 1 }
                    if !useWheel && now.top != todayTop { differs += 1 }
                }
            }
        }
        check(steps > 30_000 && wheels > 4_000 && numberWrong == 0, "画面の番号 n は、知らせる 1 行目 + n - 1 の候補 (\(steps) 手・ホイール \(wheels) 回・違い \(numberWrong))")
        check(hidden == 0, "選んだ候補は、ホイールの直後を除きいつも見えている (見えない \(hidden))")
        check(differs == 0, "ホイール以外では、見えている 1 行目は今の数え方と同じ (違い \(differs))")

        var state = L.next(nil, predicting: false, candidates: words(30), clause: 0, selected: 0)
        state = L.next(state, predicting: false, candidates: words(30), clause: 0, selected: 15)
        check(state.top == 7, "選択 0 → 15: 先頭は 7")
        check(L.next(state, predicting: false, candidates: words(30), clause: 0, selected: 6).top == 0, "大きく戻る (15 → 6) と一覧を読み直して先頭は 0 (今の決まり)")
        let wheeled = L.scrolled(state, by: 10)
        check(wheeled.top == 17 && wheeled.selected == 15, "ホイールは先頭だけを動かし、選択は変えない")
        check(L.scrolled(state, by: 100).top == 21 && L.scrolled(state, by: -100).top == 0, "ホイールは端で止まる")
        check(L.next(wheeled, predicting: false, candidates: words(30), clause: 0, selected: 15).top == 15, "回した後のキーは、選択が動かなくても選んだ行が見えるようにずれる")
        check(L.next(wheeled, predicting: false, candidates: words(30), clause: 0, selected: 16).top == 16, "回した後に選択を動かすと、選んだ行が見えるようにずれる")
        check(L.next(state, predicting: false, candidates: words(12), clause: 1, selected: 0).top == 0, "候補が変われば先頭から")
        let clicked = L.clicked(state, index: 7)
        check(clicked.selected == 7 && clicked.top == 7 && L.next(clicked, predicting: false, candidates: words(30), clause: 0, selected: 7).top == 7,
              "クリックで見えている行を選んでも、一覧はずれない")

        // 予測: 番号は出さず、Tab で入るまでは何も選んでいない
        let idle = L.next(nil, predicting: true, candidates: words(12), clause: 0, selected: -1)
        check(idle.selected == -1 && idle.top == 0, "予測で selectedPrediction == -1 なら、選んでいる行が無い")
        check(L.rows(idle).count == 9 && L.rows(idle).allSatisfy { $0.number == nil }, "予測には番号を出さない")
        let entered = L.next(idle, predicting: true, candidates: words(12), clause: 0, selected: 10)
        check(entered.selected == 10 && L.rows(entered).contains { $0.index == 10 }, "予測で選んだ行は見える")
        check(L.next(entered, predicting: true, candidates: words(12), clause: 0, selected: -1).selected == -1, "予測の選択から抜けると、選んでいる行が無くなる")

        // ホイールの量
        var pending: CGFloat = 0
        var total = 0
        for _ in 0..<11 {
            let step = L.wheelRows(pending: pending, delta: -4, precise: true)
            pending = step.pending
            total += step.rows
        }
        check(total == 2, "トラックパッドは、行の高さ (\(L.rowHeight)) ごとに 1 行 (下へ 44pt で 2 行): \(total)")
        let icy = L.wheelRows(pending: 0, delta: -44, precise: true, metrics: .ice)
        check(icy.rows == 1 && icy.pending == 19 && L.wheelRows(pending: 19, delta: -6, precise: true, metrics: .ice).rows == 1, "氷では、行の高さ 25 ごとに 1 行 (44pt で 1 行、残りの 19pt は次に足す)")
        check(L.wheelRows(pending: 0, delta: -0.1, precise: false).rows == 1 && L.wheelRows(pending: 0, delta: 0.1, precise: false).rows == -1, "マウスの 1 目盛りは、小さくても 1 行")
        check(L.wheelRows(pending: 0, delta: -3, precise: false).rows == 3 && L.wheelRows(pending: 0, delta: 0, precise: false).rows == 0, "大きく回せば複数の行、動きが無ければ 0")

        // 置き直し
        check(L.needsPlacement(nil, predicting: false, candidates: words(3), clause: 0), "出していなければ置く")
        let placed = L.next(nil, predicting: false, candidates: words(12), clause: 0, selected: 0)
        check(!L.needsPlacement(placed, predicting: false, candidates: words(12), clause: 0), "選択だけが動いたときは置き直し不要")
        check(L.needsPlacement(placed, predicting: false, candidates: words(11), clause: 0), "候補が変われば置き直す")
        check(L.needsPlacement(placed, predicting: false, candidates: words(12), clause: 1), "文節が変われば置き直す")
        check(L.needsPlacement(placed, predicting: true, candidates: words(12), clause: 0), "予測と変換が入れ替われば置き直す")
        let glossed = L.next(nil, predicting: false, candidates: words(3), meanings: ["い", nil, nil], clause: 0, selected: 0)
        check(!L.needsPlacement(glossed, predicting: false, candidates: words(3), meanings: ["い", nil, nil], clause: 0), "意味が同じなら置き直さない")
        check(L.needsPlacement(glossed, predicting: false, candidates: words(3), meanings: [nil, nil, nil], clause: 0), "意味が変われば置き直す")
        check(L.needsPlacement(glossed, predicting: false, candidates: words(3), clause: 0) && L.needsPlacement(placed, predicting: false, candidates: words(12), meanings: [], clause: 0),
              "設定「候補の意味を表示」が切り替われば (帯の有無が変わるので) 置き直す")

        // 大きさ
        check(L.size(count: 3, widestText: 20, predicting: false).height == 3 * L.rowHeight + L.inset * 2, "高さは行の数で決まる")
        check(L.size(count: 50, widestText: 20, predicting: false).height == 9 * L.rowHeight + L.inset * 2, "高さは 9 行まで")
        check(L.size(count: 3, widestText: 2000, predicting: false).width == 400 && L.size(count: 3, widestText: 1, predicting: true).width == 80, "幅は 80〜400pt")

        // 色見本 (第 2 段): 候補の文字そのものが #rgb・#rrggbb・#rrggbbaa のときだけ
        check(L.color("#fff") == L.RGBA(red: 255, green: 255, blue: 255), "#fff は白")
        check(L.color("#30b0e8") == L.RGBA(red: 0x30, green: 0xB0, blue: 0xE8) && L.color("#30B0E8") == L.color("#30b0e8"), "#30b0e8 (大文字も同じ)")
        check(L.color("#30b0e880") == L.RGBA(red: 0x30, green: 0xB0, blue: 0xE8, alpha: 0x80), "#30b0e880 は透ける色")
        for text in ["#ffff1", "#ffff", "#xyz", "#", "", "fff", "色は#fff", "#fff ", " #fff", "＃ｆｆｆ", "#ｆｆｆ", "#1", "#fffffffff", "#+12"] {
            check(L.color(text) == nil, "色ではない: \(text)")
        }

        // 行の右の注釈 (第 2 段): 自前の一覧では行の中だけ、今の窓では横のパネルだけ
        let noted = L.next(nil, predicting: false, candidates: ["日本語", "Japanese", "ＡＢＣ"], notes: [nil, "英訳", " "], clause: 0, selected: 0)
        check(noted.note(0) == nil && noted.note(1) == "英訳" && noted.note(2) == nil && noted.note(3) == nil, "行の注釈は候補と同じ順。無い・空白・範囲の外は出さない")
        check(L.scrolled(noted, by: 1).notes == noted.notes && L.clicked(noted, index: 1).notes == noted.notes, "ホイールとクリックで注釈は消えない")
        check(AnnotationContent.sidePanel("英訳", ownList: true) == nil && AnnotationContent.sidePanel("英訳", ownList: false) == "英訳", "注釈と意味は、自前の一覧なら一覧の中だけ、今の窓なら横のパネルだけ")
        check(!L.needsPlacement(noted, predicting: false, candidates: noted.candidates, notes: noted.notes, clause: 0), "注釈が同じなら置き直さない")
        check(L.needsPlacement(noted, predicting: false, candidates: noted.candidates, notes: [], clause: 0), "注釈が変われば (幅が変わるので) 置き直す")

        // 行の中の置き場所: 候補の文字・注釈・色見本が重ならず、行からはみ出さない
        check(L.tailWidth(noteWidth: nil, swatch: false) == 0, "注釈も色見本も無ければ、右に幅を取らない")
        var badRows = 0
        for width in [72, 120, 392] as [CGFloat] {
            for note in [nil, 0, 22, 60, 500] as [CGFloat?] {
                for swatch in [false, true] {
                    for (leading, rowHeight) in [(L.plainLeading, L.rowHeight), (L.numberGutter, L.rowHeight),
                                                 (L.plainLeading, L.Metrics.ice.rowHeight), (L.Metrics.ice.numberGutter, L.Metrics.ice.rowHeight)] {
                        let row = NSRect(x: 0, y: 44, width: width, height: rowHeight)
                        let layout = L.rowLayout(row, leading: leading, noteWidth: note, swatch: swatch)
                        let parts = [layout.text, layout.note, layout.swatch].compactMap { $0 }
                        let ordered = zip(parts, parts.dropFirst()).allSatisfy { $0.maxX <= $1.minX || $0.width == 0 || $1.width == 0 }
                        if !ordered || !parts.allSatisfy({ $0.width == 0 || row.contains($0) }) || (layout.swatch != nil) != swatch || (layout.note != nil) != (note != nil) { badRows += 1 }
                    }
                }
            }
        }
        check(badRows == 0, "行の中で重ならず、はみ出さない (違い \(badRows))")
        // 一覧の幅は、いちばん広い行の文字が切れない幅になる
        for metrics in [L.Metrics.classic, .ice] {
            for (text, note, swatch) in [(100, nil, false), (100, 22, false), (60, nil, true), (60, 22, true)] as [(CGFloat, CGFloat?, Bool)] {
                let size = L.size(count: 3, widestText: text + L.tailWidth(noteWidth: note, swatch: swatch), predicting: false, metrics: metrics)
                let row = NSRect(x: 0, y: 0, width: size.width - L.inset * 2, height: metrics.rowHeight)
                check(L.rowLayout(row, leading: metrics.numberGutter, noteWidth: note, swatch: swatch).text.width >= text,
                      "いちばん広い行の文字が切れない (行の高さ \(metrics.rowHeight)、注釈 \(note ?? 0)、色見本 \(swatch))")
            }
        }

        // 行の中の意味と、下の帯の意味 (要件 190 第 2 段)
        let senses = L.next(nil, predicting: false, candidates: ["橋", "箸", "嘴", "bridge"], notes: [nil, nil, nil, "英訳"],
                            meanings: [" 川を渡るもの ", "① 食べる道具\n② つまむ棒", nil, nil], clause: 0, selected: 1)
        check(senses.rowMeaning(0) == "川を渡るもの" && senses.rowMeaning(1) == "① 食べる道具 ② つまむ棒", "行の中の意味は 1 行 (2 つの意味は空白でつなぐ)")
        check(senses.rowMeaning(2) == nil && senses.rowMeaning(3) == nil && senses.rowMeaning(4) == nil, "意味の無い候補・範囲の外は、行の中に何も出さない")
        check(senses.bandMeaning(lookedUp: nil) == "① 食べる道具\n② つまむ棒", "帯には、選んだ候補の意味を改行のまま出す")
        check(senses.bandMeaning(lookedUp: "辞書の意味") == senses.bandMeaning(lookedUp: nil), "Core の意味があれば、後から届いた意味に替えない")
        let english = L.clicked(senses, index: 3)
        check(english.bandMeaning(lookedUp: nil) == nil && english.bandMeaning(lookedUp: " 橋 ") == "橋" && english.bandMeaning(lookedUp: " ") == nil, "Core の意味が無い候補は、辞書から届いた意味を帯に出す")
        check(L.scrolled(senses, by: 1).meanings == senses.meanings && english.meanings == senses.meanings, "ホイールとクリックで意味は消えない")
        let unglossed = L.next(nil, predicting: false, candidates: ["橋", "bridge"], clause: 0, selected: 1)
        check(unglossed.meanings == nil && unglossed.rowMeaning(0) == nil && unglossed.bandMeaning(lookedUp: "橋") == nil, "設定が OFF (並びごと無い) なら、後から届いても出さない")

        // macOS の辞書で引くのは、Core の意味が無い英字の候補だけ。自前の一覧で設定が OFF なら引かない
        func conversion(_ candidate: String, meaning: String, tail: String) -> CompositionView? {
            try? JSONDecoder().decode(CompositionView.self, from: Data("""
            {"text":"x","converting":true,"selectedIndex":0,"selectedClause":0,"hint":"","candidates":["\(candidate)","橋"],"clauses":["x"],"suggestion":null,"meaning":\(meaning),"predictions":[],"selectedPrediction":-1\(tail)}
            """.utf8))
        }
        for ownList in [false, true] {
            func word(_ candidate: String, meaning: String = "null", tail: String = ",\"meanings\":[null,\"い\"]") -> String? {
                conversion(candidate, meaning: meaning, tail: tail).flatMap { AnnotationContent.dictionaryWord(in: $0, ownList: ownList) }
            }
            check(word("bridge") == "bridge" && word("橋") == nil && word("bridge", meaning: "\"い\"") == nil, "辞書で引くのは、Core の意味が無い英字の候補だけ (自前の一覧 \(ownList))")
            check(word("bridge", tail: "") == (ownList ? nil : "bridge"), "設定が OFF のとき、自前の一覧では引かない。今の窓では今までどおり (自前の一覧 \(ownList))")
        }

        // 行の中の意味の置き場所: 候補の字を縮めない・ほかと重ならない・60pt 取れなければ出さない
        var squeezed = 0, badMeanings = 0, shownMeanings = 0
        for width in [72, 120, 312, 392] as [CGFloat] {
            for text in [8, 14, 28.3, 42, 150, 212, 213, 260, 500] as [CGFloat] {
                for note in [nil, 22, 60] as [CGFloat?] {
                    for swatch in [false, true] {
                        let row = NSRect(x: 0, y: 25, width: width, height: 25)
                        let plain = L.rowLayout(row, leading: 20, noteWidth: note, swatch: swatch)
                        let layout = L.rowLayout(row, leading: 20, noteWidth: note, swatch: swatch, meaningAfter: text)
                        if layout.note != plain.note || layout.swatch != plain.swatch || layout.text.minX != plain.text.minX { badMeanings += 1 }
                        if layout.text.width < min(ceil(text), plain.text.width) { squeezed += 1 }
                        guard let meaning = layout.meaning else {
                            // 出さないのは、候補の字と余白を引いた残りが 60pt に届かないときだけ
                            let rest = min(plain.text.maxX, row.maxX - L.trailing) - (row.minX + 20 + max(ceil(text), L.meaningColumn) + L.meaningGap)
                            if rest >= L.minMeaningWidth || layout != plain { badMeanings += 1 }
                            continue
                        }
                        shownMeanings += 1
                        let right = [layout.note?.minX, layout.swatch?.minX].compactMap { $0 }.min() ?? row.maxX
                        if meaning.width < L.minMeaningWidth || meaning.minX < layout.text.maxX || meaning.maxX > right || !row.contains(meaning) { badMeanings += 1 }
                    }
                }
            }
        }
        check(squeezed == 0, "候補の字が、意味のせいで縮まない (違い \(squeezed))")
        check(badMeanings == 0 && shownMeanings > 50, "意味は候補の字と注釈のあいだに 60pt 以上取れるときだけ出て、注釈と色見本は動かない (違い \(badMeanings)、出た \(shownMeanings))")
        let short = L.rowLayout(NSRect(x: 0, y: 0, width: 312, height: 25), leading: 20, noteWidth: nil, swatch: false, meaningAfter: 14)
        let pair = L.rowLayout(NSRect(x: 0, y: 0, width: 312, height: 25), leading: 20, noteWidth: nil, swatch: false, meaningAfter: 28)
        check(short.meaning == pair.meaning && short.meaning != nil, "漢字 1 字と 2 字の候補では、意味の始まりが縦にそろう")

        // 大きさ: 意味の有無 (設定の ON・OFF) だけで決まる
        let bare = L.size(count: 2, widestText: 28, predicting: false, metrics: .ice)
        check(bare == NSSize(width: 80, height: 58) && L.size(count: 2, widestText: 28, predicting: false, metrics: .ice, meanings: true) == NSSize(width: 320, height: 58 + 65),
              "意味を出す一覧は、幅 320 から、下の帯の分だけ 65pt 高い")
        check(L.size(count: 9, widestText: 330, predicting: false, metrics: .ice, meanings: true).width == L.size(count: 9, widestText: 330, predicting: false, metrics: .ice).width
              && L.size(count: 9, widestText: 900, predicting: false, metrics: .ice, meanings: true).width == 400, "候補の字と注釈だけで 320 を超えるときは、今と同じ幅 (400 まで)")
        let split = L.parts(NSSize(width: 320, height: 298), meanings: true), whole = L.parts(NSSize(width: 320, height: 233), meanings: false)
        check(split.list == NSRect(x: 0, y: 65, width: 320, height: 233) && split.band == NSRect(x: 0, y: 0, width: 320, height: 65), "帯は窓の下、一覧はその上")
        check(whole.list == NSRect(x: 0, y: 0, width: 320, height: 233) && whole.band == nil, "意味を出さなければ、窓の全部が一覧")
        check(abs(L.bandHeight - MeaningLabel.maxHeight - L.bandTop * 2) <= 2, "帯に 3 行が入り、上と下の余白がつり合う (3 行の高さ \(MeaningLabel.maxHeight))")

        // 置き場所の総当たり: 画面 1 枚・2 枚目 (座標が負)・全画面 (見える範囲の外の行)、行の位置、1〜9 行
        let displays: [(frame: NSRect, visibleFrame: NSRect)] = [
            (NSRect(x: 0, y: 0, width: 2056, height: 1329), NSRect(x: 0, y: 42, width: 2056, height: 1248)),
            (NSRect(x: -1920, y: -300, width: 1920, height: 1080), NSRect(x: -1920, y: -300, width: 1920, height: 1055)),
            (NSRect(x: 2056, y: 0, width: 1280, height: 800), NSRect(x: 2136, y: 0, width: 1200, height: 775)),
        ]
        var tried = 0, outside = 0, covers = 0, apart = 0, wrongScreen = 0
        for screens in [[displays[0]], displays] {
            for display in screens {
                for room in [display.visibleFrame, display.frame] {
                    for height in [13, 18, 40] as [CGFloat] {
                        for y in stride(from: room.minY, through: room.maxY - height, by: 11) {
                            for (x, width) in [(room.minX, 1), (room.midX, 1), (room.maxX - 2, 1), (room.minX, 0), (room.midX, 0)] as [(CGFloat, CGFloat)] {
                                let line = NSRect(x: x, y: y, width: width, height: height)
                                for index in 0..<27 {
                                    let metrics = index < 9 ? L.Metrics.classic : .ice   // 1〜9 行を、2 つの見た目の寸法と、意味の帯のある寸法で
                                    let size = L.size(count: index % 9 + 1, widestText: 200, predicting: false, metrics: metrics, meanings: index >= 18)
                                    let frame = L.frame(size: size, line: line, mouse: .zero, predicting: false, metrics: metrics, screens: screens, fallback: screens[0].visibleFrame)
                                    tried += 1
                                    if !display.frame.contains(frame) { outside += 1 }
                                    if !screens.filter({ $0.frame.intersects(frame) }).allSatisfy({ $0.frame == display.frame }) { wrongScreen += 1 }
                                    if frame.intersects(NSRect(x: x, y: y, width: 1, height: height)) { covers += 1 }   // 幅 0 の行は、1pt として見る
                                    if max(frame.minY - line.maxY, line.minY - frame.maxY) > GridPlacement.lineGap { apart += 1 }
                                }
                            }
                        }
                    }
                }
            }
        }
        check(tried > 50_000 && outside == 0, "総当たり (\(tried) 通り): 画面からはみ出さない (\(outside))")
        check(wrongScreen == 0, "総当たり: 行と別の画面に出ない (\(wrongScreen))")
        check(covers == 0, "総当たり: 行を覆わない (\(covers))")
        check(apart == 0, "総当たり: 行から離れない (全画面の Dock の帯の行を含む) (\(apart))")
        let screen = displays[0].visibleFrame
        let middle = NSRect(x: 300, y: 700, width: 1, height: 14)
        let size = L.size(count: 9, widestText: 100, predicting: false)
        let below = L.frame(size: size, line: middle, mouse: .zero, predicting: false, screens: displays, fallback: screen)
        check(below.maxY == middle.minY - GridPlacement.lineGap && below.minX == middle.minX - L.inset - L.numberGutter, "行のすぐ下で、候補の文字が行の文字の左端にそろう")
        let icyBelow = L.frame(size: L.size(count: 9, widestText: 100, predicting: false, metrics: .ice), line: middle, mouse: .zero, predicting: false,
                               metrics: .ice, screens: displays, fallback: screen)
        check(icyBelow.maxY == below.maxY && icyBelow.minX == middle.minX - L.inset - L.Metrics.ice.numberGutter, "氷でも、行のすぐ下で、候補の文字が行の文字の左端にそろう")
        let low = NSRect(x: 300, y: 88, width: 1, height: 14)
        check(L.frame(size: size, line: low, mouse: .zero, predicting: false, screens: displays, fallback: screen).minY == low.maxY + GridPlacement.lineGap, "下に入らなければ行のすぐ上")
        let mouse = NSPoint(x: 500, y: 600)
        for unusable in [nil, NSRect(x: 9000, y: 9000, width: 1, height: 14)] as [NSRect?] {
            let frame = L.frame(size: size, line: unusable, mouse: mouse, predicting: false, screens: displays, fallback: screen)
            check(frame.maxY == mouse.y && frame.minX == mouse.x, "行の位置が取れない・どの画面にも無いなら、格子と同じくマウスの位置")
        }

        // 行の真ん中が画面の外でも、行が画面に重なっていれば、行の近くに出す (窓を画面の端からはみ出させたとき)
        let farMouse = NSPoint(x: 1000, y: 600)
        let sticking: [(String, NSRect)] = [
            ("左の端", NSRect(x: -300, y: 700, width: 400, height: 14)),   // 負の座標の画面が無いので、真ん中は画面の外
            ("右の端", NSRect(x: 2000, y: 700, width: 200, height: 14)),
            ("下の端", NSRect(x: 300, y: -10, width: 1, height: 14)),
            ("下の端の幅 0 のキャレット", NSRect(x: 300, y: -10, width: 0, height: 14)),
            ("上の端", NSRect(x: 300, y: 1322, width: 1, height: 18)),
            ("右の端ちょうどの幅 0 のキャレット", NSRect(x: 2056, y: 700, width: 0, height: 14)),
        ]
        for (name, line) in sticking {
            let frame = L.frame(size: size, line: line, mouse: farMouse, predicting: false, screens: [displays[0]], fallback: screen)
            let near = max(frame.minY - line.maxY, line.minY - frame.maxY) <= GridPlacement.lineGap && !frame.intersects(line)
            check(near && displays[0].frame.contains(frame), "画面の\(name)からはみ出した行でも、行の近くで画面の中に出す: \(frame)")
        }
        // 2 枚にまたがる行は、重なりの大きい方の画面
        let straddle = NSRect(x: -50, y: 300, width: 80, height: 14)   // 左の画面に 50pt、主の画面に 30pt
        check(displays[1].frame.contains(L.frame(size: size, line: straddle, mouse: farMouse, predicting: false, screens: displays, fallback: screen)),
              "2 枚の画面にまたがる行は、重なりの大きい方の画面に出す")

        // 別のアプリに移った知らせ: 持ち主の入力欄のアプリのものなら隠さない (遅れて届いた知らせで、出したばかりの一覧を消さない)
        check(!L.hidesOnActivation(activated: "com.apple.TextEdit", owner: "com.apple.TextEdit"), "持ち主と同じアプリの知らせでは隠さない")
        check(L.hidesOnActivation(activated: "com.apple.Safari", owner: "com.apple.TextEdit"), "別のアプリに移ったら隠す")
        check(L.hidesOnActivation(activated: nil, owner: "com.apple.TextEdit") && L.hidesOnActivation(activated: "com.apple.Safari", owner: nil)
              && L.hidesOnActivation(activated: nil, owner: nil), "どちらかのアプリが分からなければ隠す")

        // 持ち主: 前の入力欄の後始末が、次の入力欄の一覧を消さない
        let first = NSObject(), second = NSObject()
        let a = ObjectIdentifier(first), b = ObjectIdentifier(second)
        var ownership = L.Ownership()
        check(!ownership.owns(a), "持ち主がいなければ、何も消さない")
        _ = ownership.adopt(a)
        check(ownership.owns(a) && !ownership.owns(b), "自分の一覧は消せる。ほかの入力欄は消せない")
        check(!ownership.adopt(a), "同じ入力欄が続けて出すときは、隠さない")
        check(ownership.adopt(b), "別の入力欄が出すときは、前の一覧を隠す")
        check(!ownership.owns(a) && ownership.owns(b), "前の入力欄の後始末は、次の入力欄の一覧を消さない")

        // 窓はキーもフォーカスも取らない
        let panel = OwnCandidatePanel()
        check(!panel.canBecomeKey && !panel.canBecomeMain, "一覧の窓は canBecomeKey・canBecomeMain が false")
        check(panel.shownFrame(for: ObjectIdentifier(panel)) == nil, "出していない一覧の枠は無い")
    }

    // ---- 19. 氷の見た目 (要件 190) ----

    /// 1 つの色の組で、字・ふち・マウスを乗せた行の読みやすさを、うしろの明るさ 0〜1 で確かめる。足りない所の説明を返す。
    private static func unreadable(_ p: PanelPalette) -> [String] {
        var out: [String] = []
        func need(_ name: String, _ a: PanelColor, _ b: PanelColor, _ least: Double, _ gray: Double? = nil) {
            let ratio = a.contrast(b)
            if ratio < least { out.append("\(name) \((ratio * 100).rounded() / 100)\(gray.map { " (うしろ \($0))" } ?? "")") }
        }
        for step in 0...20 {
            let gray = Double(step) / 20
            let ground = p.ground(behind: gray)
            need("候補の字", p.text, ground, PanelPalette.minimumTextContrast, gray)
            need("番号", p.number, ground, PanelPalette.minimumTextContrast, gray)
            need("注釈", p.note, ground, PanelPalette.minimumTextContrast, gray)
            need("選択のふち", p.ring, ground, PanelPalette.minimumRingContrast, gray)
            let hovered = p.hover.over(ground)
            need("マウスを乗せた行の字", p.text, hovered, PanelPalette.minimumTextContrast, gray)
            need("マウスを乗せた行の面", hovered, ground, 1.1, gray)
            need("押せる字", p.action, ground, PanelPalette.minimumTextContrast, gray)
            need("エラーの字", p.error, ground, PanelPalette.minimumTextContrast, gray)
            for kind in PanelButtonKind.allCases {
                for pressed in [false, true] {
                    let button = p.button(kind, pressed: pressed)
                    need("ボタンの字 (\(kind)・押している \(pressed))", button.text, button.face.over(ground), PanelPalette.minimumTextContrast, gray)
                }
                need("押している間の面 (\(kind))", p.button(kind, pressed: true).face.over(ground), p.button(kind, pressed: false).face.over(ground), 1.2, gray)
            }
        }
        for face in [p.selectionTop, p.selectionBottom] {
            need("選択行の字", p.selectedText, face, PanelPalette.minimumTextContrast)
            need("選択行の番号", p.selectedNumber, face, PanelPalette.minimumTextContrast)
        }
        return out
    }

    private static func checkIceLook(_ check: (Bool, String) -> Void) {
        typealias L = OwnCandidateList
        typealias P = GridCandidatePanel

        // 色の計算そのもの
        let white = PanelColor(0xFFFFFF), black = PanelColor(0x000000)
        check(abs(white.contrast(black) - 21) < 0.001 && white.contrast(white) == 1, "白と黒の差は 21、同じ色は 1")
        check(abs(PanelColor(0x007AFF).contrast(white) - 4.02) < 0.01, "今までの選択行 (#007AFF に白) は 4.02")
        check(PanelColor(0x000000, alpha: 0.5).over(white) == PanelColor(red: 0.5, green: 0.5, blue: 0.5), "半分の黒を白に重ねると、真ん中の灰色")

        // 今までの見た目 (隠し設定が OFF): 値が 1 つも変わっていない
        let classic = PanelLook.classic, ice = PanelLook.ice
        check(classic.candidateFont == .systemFont(ofSize: 13) && classic.numberFont == .monospacedDigitSystemFont(ofSize: 10, weight: .regular), "今までの字は 13pt、番号は 10pt")
        check(classic.windowRadius == 6 && classic.rowRadius == 4 && AnnotationPanel.cornerRadius == 6 && classic.tipRadius == 4, "今までの丸みは、格子 6・選んだマス 4・意味 6・全文 4")
        check(P.cellHeight == 22 && P.footerHeight == 14 && P.layout(count: 24, cellWidth: 64).contentSize == NSSize(width: 328, height: 132), "今までの格子は、マス 22・帯 14")
        check(L.Metrics.classic == L.Metrics(rowHeight: 22, numberGutter: 18), "今までの行は、高さ 22・番号の欄 18")

        // macOS の候補ウィンドウの横の意味のパネル (隠し設定が OFF のとき) は、今までの大きさ: 中身に合わせ、幅 300・3 行まで
        let beside = AnnotationPanel.shared
        let (oneLine, threeLines, tooLong) = (beside.prepare("あ"), beside.prepare("あ\nあ\nあ"), beside.prepare(String(repeating: "長い意味の文。", count: 40)))
        let besideLabel = MeaningLabel.make(width: 284)
        besideLabel.stringValue = "あ\nあ\nあ"
        let besideHeight = ceil(besideLabel.sizeThatFits(NSSize(width: 284, height: CGFloat.greatestFiniteMagnitude)).height)
        check(besideHeight == MeaningLabel.maxHeight, "3 行の高さは、横のパネルの今までの幅 (284) で測っても同じ (\(besideHeight)・\(MeaningLabel.maxHeight))")
        check(threeLines.height == MeaningLabel.maxHeight + 8 && tooLong.height == threeLines.height && oneLine.height < threeLines.height, "横の意味のパネルの高さは、3 行まで (\(oneLine.height)・\(threeLines.height)・\(tooLong.height))")
        check(oneLine.width < 40 && tooLong.width > 280 && tooLong.width <= 300, "横の意味のパネルの幅は、中身に合わせて 300 まで (\(oneLine.width)・\(tooLong.width))")

        // 氷の形: 内と外の角の中心がそろう・選択行の無い小さい窓でも丸みが入る
        check(ice.windowRadius == L.inset + PanelLook.rowMargin + ice.rowRadius && P.inset == L.inset, "外側の丸み = 窓の余白 + 行の余白 + 選択行の丸み")
        check(L.size(count: 9, widestText: 100, predicting: false, metrics: .ice).height == 233, "氷の 9 行の一覧は 233pt")
        check(P.layout(count: 24, cellWidth: 64, look: .ice).contentSize == NSSize(width: 328, height: 28 * 5 + 16 + 8), "氷の格子は、マス 28・帯 16")
        let tipLine = ("あ" as NSString).size(withAttributes: [.font: ice.candidateFont])
        check(ice.tipRadius <= GridFullTextTip.panelSize(textSize: tipLine).height / 2, "全文のパネルは、1 行でも丸みが入る")
        let medium = "あいうえお"
        check(P.cellWidth(for: [medium], look: .ice) - GridCandidateView.numberGutter * 2 >= (medium as NSString).size(withAttributes: [.font: ice.candidateFont]).width,
              "氷でも、120pt に収まる候補は、番号のあるマスで省略されない")
        for number in 1...9 {
            check((String(number) as NSString).size(withAttributes: [.font: ice.numberFont]).width <= GridCandidateView.numberGutter - 3, "氷の番号 \(number) は、マスの番号の欄に収まる")
        }

        // 読みやすさ: ライト・ダーク × コントラスト × 透明度 × アクセントカラー (マルチカラー・決まった 8 色・色の総当たり)
        let systemColors: [(String, NSColor)] = [("青", .systemBlue), ("紫", .systemPurple), ("ピンク", .systemPink), ("赤", .systemRed), ("オレンジ", .systemOrange),
                                                 ("黄", .systemYellow), ("緑", .systemGreen), ("グラファイト", .systemGray)]
        for dark in [false, true] {
            let appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
            for increaseContrast in [false, true] {
                for reduceTransparency in [false, true] {
                    let name = "\(dark ? "ダーク" : "ライト")・コントラスト \(increaseContrast)・透明度 \(reduceTransparency)"
                    func palette(_ accent: PanelColor?) -> PanelPalette {
                        .ice(dark: dark, increaseContrast: increaseContrast, reduceTransparency: reduceTransparency, accent: accent)
                    }
                    let plain = palette(nil)
                    check(unreadable(plain).isEmpty, "氷の色が読める (\(name)): \(unreadable(plain))")
                    check((plain.veil.alpha == 1) == (increaseContrast || reduceTransparency), "幕が不透明になるのは、コントラストを上げるか透明度を下げるとき (\(name))")
                    check(plain.ringWidth == (increaseContrast ? 2 : 1), "選択のふちの太さ (\(name))")
                    check(plain.action == PanelPalette.ice(dark: dark, increaseContrast: false, reduceTransparency: false, accent: nil).action && plain.action != plain.text,
                          "押せる字の色は、コントラストを上げても、ほかの字と見分けられる (\(name))")
                    for (colorName, color) in systemColors {
                        guard let accent = appearance.flatMap({ PanelColor(color, appearance: $0) }) else {
                            check(false, "\(colorName) を読めない (\(name))")
                            continue
                        }
                        let chosen = palette(accent)
                        check(unreadable(chosen).isEmpty, "アクセントカラー \(colorName) でも読める (\(name)): \(unreadable(chosen))")
                        check(chosen.text == plain.text && chosen.veil == plain.veil && chosen.number == plain.number && chosen.note == plain.note
                              && chosen.action == plain.action && chosen.error == plain.error
                              && PanelButtonKind.allCases.allSatisfy { chosen.button($0, pressed: false) == plain.button($0, pressed: false) }, "アクセントカラーで変わるのは、選択の面とふちだけ (\(colorName)・\(name))")
                    }
                    var failed = 0
                    for value in 0..<343 {
                        let accent = PanelColor(red: Double(value / 49) / 6, green: Double(value / 7 % 7) / 6, blue: Double(value % 7) / 6)
                        if !unreadable(palette(accent)).isEmpty { failed += 1 }
                    }
                    check(failed == 0, "どんなアクセントカラー (343 色) でも読める (\(name)): 足りない \(failed)")
                }
            }
        }

        // 続きの印
        var stray = 0, still = 0, touching = 0
        /// 印の丸い端 (窓の端から inset だけ離れている) から、窓の外側の線までの、いちばん狭い間。角の丸みの所では横より狭くなる。
        func cornerGap(_ inset: CGFloat) -> CGFloat {
            let cap = L.markWidth / 2, side = L.markGap + cap, radius = ice.windowRadius
            return (inset + cap >= radius ? side : radius - hypot(radius - side, radius - inset - cap)) - cap
        }
        for count in 0...60 {
            let window = L.size(count: count, widestText: 100, predicting: false, metrics: .ice)
            let marks = (0...max(count - 9, 0)).map { L.positionMark(count: count, top: $0, window: window) }
            if count <= 9 {
                if marks.contains(where: { $0 != nil }) { stray += 1 }
                continue
            }
            let rects = marks.compactMap { $0 }
            let room = NSRect(x: window.width - L.inset - PanelLook.rowMargin, y: L.markInset, width: L.inset + PanelLook.rowMargin, height: window.height - L.markInset * 2)
            if rects.count != marks.count || !rects.allSatisfy({ room.insetBy(dx: -0.001, dy: -0.001).contains($0) }) { stray += 1 }
            if abs((rects.first?.minY ?? 0) - room.minY) > 0.001 || abs((rects.last?.maxY ?? 0) - room.maxY) > 0.001 { still += 1 }
            if zip(rects, rects.dropFirst()).contains(where: { $0.minY >= $1.minY }) { still += 1 }
            if rects.contains(where: { min(cornerGap($0.minY), cornerGap(window.height - $0.maxY)) < L.markGap - 0.001 }) { touching += 1 }
        }
        check(stray == 0, "続きの印は 10 件からで、選択行と窓の端のあいだに収まる (違い \(stray))")
        check(touching == 0, "続きの印と窓のふちの間は、角の丸みの所でも狭くならない (違い \(touching))")
        check(still == 0, "続きの印は、先頭でいちばん上、最後でいちばん下。下へ進むほど下がる (違い \(still))")

        // 同じ窓を ON → OFF → ON と使い回しても、前の見た目が残らない。切り替えるたびに描き、最後の絵で比べる (窓は画面に出さない)
        _ = NSApplication.shared   // 格子の読み上げの知らせの宛先
        func drawLayers(_ view: NSView) {   // 層にも描かせる (次の見た目に替えたとき、層に残った絵が出ないことを見るため)
            view.layer?.displayIfNeeded()
            view.subviews.forEach(drawLayers)
        }
        func draw(_ view: NSView, _ size: NSSize) -> NSBitmapImageRep? {
            view.window?.setContentSize(size)
            view.setFrameSize(size)
            view.layoutSubtreeIfNeeded()
            drawLayers(view)
            guard let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return nil }
            view.cacheDisplay(in: view.bounds, to: image)
            return image
        }
        func png(_ image: NSBitmapImageRep?) -> Data? { image?.representation(using: .png, properties: [:]) }
        func pixel(_ image: NSBitmapImageRep, x: Int, y: Int) -> PanelColor? { PanelColor(image, x: x, y: y) }
        let words = (1...24).map { "候補\($0)" }
        let selected = 6
        for dark in [false, true] {
            let name = dark ? "ダーク" : "ライト"
            guard let appearance = NSAppearance(named: dark ? .darkAqua : .aqua) else {
                check(false, "見た目を作れない (\(name))")
                continue
            }

            // 格子
            func grid(_ looks: [PanelLook]) -> NSBitmapImageRep? {
                let panel = GridCandidatePanel()
                panel.appearance = appearance
                var image: NSBitmapImageRep?
                for look in looks {
                    panel.update(candidates: words, selected: selected, look: look)
                    let size = P.layout(count: words.count, cellWidth: P.cellWidth(for: words, look: look), look: look).contentSize
                    image = panel.contentView.flatMap { draw($0, size) }
                }
                return image
            }
            /// 選んだマスの、字の無い所 (右の端の近く) の色。
            func selectedColor(_ image: NSBitmapImageRep?, _ look: PanelLook) -> PanelColor? {
                guard let image else { return nil }
                let cellWidth = P.cellWidth(for: words, look: look)
                let cell = GridCandidateView.cellRect(index: selected, columns: P.columns, cellWidth: cellWidth, cellHeight: look.gridCellHeight)
                let scale = CGFloat(image.pixelsWide) / P.layout(count: words.count, cellWidth: cellWidth, look: look).contentSize.width
                return pixel(image, x: Int((P.inset + cell.maxX - 5) * scale), y: Int((P.inset + cell.midY) * scale))
            }
            func near(_ color: PanelColor?, from a: PanelColor, to b: PanelColor) -> Bool {
                guard let color else { return false }
                func between(_ v: Double, _ x: Double, _ y: Double) -> Bool { v >= min(x, y) - 0.04 && v <= max(x, y) + 0.04 }
                return between(color.red, a.red, b.red) && between(color.green, a.green, b.green) && between(color.blue, a.blue, b.blue)
            }
            let today = grid([.classic]), icy = grid([.ice])
            let palette = PanelPalette.current(appearance)
            check(near(selectedColor(icy, .ice), from: palette.selectionTop, to: palette.selectionBottom), "氷の格子は、選んだマスが氷の面 (\(name)): \(String(describing: selectedColor(icy, .ice)))")
            let accent = PanelColor(NSColor.controlAccentColor, appearance: appearance) ?? black
            check(near(selectedColor(today, .classic), from: accent, to: accent), "今までの格子は、選んだマスがアクセントカラー (\(name)): \(String(describing: selectedColor(today, .classic)))")
            check(png(today) != nil && png(grid([.ice, .classic])) == png(today), "氷で出した格子を OFF で出し直すと、今までと同じ絵 (\(name))")
            check(png(icy) != nil && png(grid([.ice, .classic, .ice])) == png(icy), "もう一度 ON にすると、氷の絵 (\(name))")

            // 長い候補の全文のパネル
            let long = "とても長い候補の全文"
            func tip(_ looks: [PanelLook]) -> Data? {
                let tip = GridFullTextTip()
                tip.content.appearance = appearance
                return png(looks.map { look in draw(tip.content, tip.prepare(long, look: look)) }.last ?? nil)
            }
            check(tip([.classic]) != nil && tip([.classic]) != tip([.ice]), "全文のパネルを、今までと氷で描き分ける (字の大きさが違うので、窓の大きさも違う) (\(name))")
            check(tip([.ice, .classic]) == tip([.classic]) && tip([.ice, .classic, .ice]) == tip([.ice]), "全文のパネルを使い回しても、前の見た目が残らない (\(name))")

            // 縦の一覧 (要件 190 第 2 段): 行の中の意味と下の帯
            let candidates = ["橋", "端", "箸", "嘴", "梯", "ハシ", "はし", "bridge", "hashi", "ｈａｓｈｉ", "階"]
            let notes: [String?] = [nil, nil, nil, nil, nil, nil, nil, "英訳", "半角", "全角", nil]
            let meanings: [String?] = ["川などを渡るための構築物", "全体の中で、中央から最も離れた位置。", "① 食べる道具\n② つまむ棒", nil, nil, nil, nil, nil, nil, nil, "きざはし"]
            func state(_ selected: Int, meanings: [String?]?, top: Int = 0) -> L.State {
                L.State(predicting: false, candidates: candidates, notes: notes, meanings: meanings, clause: 0, selected: selected, top: top)
            }
            /// 1 つの窓で steps を順に行い、最後の絵を返す。
            func list(_ steps: [(OwnCandidatePanel) -> NSSize]) -> NSBitmapImageRep? {
                let panel = OwnCandidatePanel()
                panel.appearance = appearance
                var image: NSBitmapImageRep?
                for step in steps {
                    let size = step(panel)
                    image = panel.contentView.flatMap { draw($0, size) }
                }
                return image
            }
            /// 出し直す (大きさも決め直す)。
            func place(_ next: L.State) -> (OwnCandidatePanel) -> NSSize {
                { panel in
                    let size = OwnCandidatePanel.size(of: next)
                    panel.fill(next, size: size)
                    return size
                }
            }
            /// 選択だけを動かす (大きさは前のまま)。
            func move(_ next: L.State) -> (OwnCandidatePanel) -> NSSize {
                { panel in
                    panel.fill(next, size: nil)
                    return OwnCandidatePanel.size(of: next)
                }
            }
            /// 辞書から意味が届く。
            func arrive(_ text: String, in next: L.State) -> (OwnCandidatePanel) -> NSSize {
                { panel in
                    panel.setLookedUp(text)
                    return OwnCandidatePanel.size(of: next)
                }
            }
            /// 行をクリックする (本体の返事はまだ来ていない)。
            func click(_ index: Int, in next: L.State) -> (OwnCandidatePanel) -> NSSize {
                { panel in
                    panel.click(index)
                    return OwnCandidatePanel.size(of: next)
                }
            }
            /// 絵の、帯の部分か、一覧の部分だけ。
            func part(_ image: NSBitmapImageRep?, band: Bool) -> Data? {
                guard let image, let whole = image.cgImage else { return nil }
                let cut = Int((CGFloat(image.pixelsHigh) * L.bandHeight / OwnCandidatePanel.size(of: state(0, meanings: meanings)).height).rounded())
                let rect = band ? CGRect(x: 0, y: whole.height - cut, width: whole.width, height: cut) : CGRect(x: 0, y: 0, width: whole.width, height: whole.height - cut)
                return whole.cropping(to: rect).flatMap { png(NSBitmapImageRep(cgImage: $0)) }
            }
            let bridge = state(0, meanings: meanings), side = state(1, meanings: meanings), beak = state(3, meanings: meanings), word = state(7, meanings: meanings)
            let off = state(0, meanings: nil)
            let first = list([place(bridge)])
            check(png(first) != nil && png(list([place(side), move(bridge)])) == png(first), "候補を動かして戻ると、行も帯も同じ絵 (\(name))")
            let empty = part(list([place(beak)]), band: true)
            check(part(first, band: true) != empty, "帯に、選んだ候補の意味が出る (\(name))")
            check(part(list([place(side)]), band: true) != part(first, band: true), "候補ごとに、帯の意味が替わる (\(name))")
            check(part(list([place(bridge), move(beak)]), band: true) == empty, "意味の無い候補へ動かすと、帯に前の意味が残らない (\(name))")
            check(part(list([place(state(0, meanings: meanings.map { _ in nil }))]), band: false) != part(first, band: false), "行の中にも意味が出る (\(name))")
            // 候補の字は、意味があっても無くても同じ絵 (縮まない・「…」にならない)。行ごとに、字の枠だけを比べる
            let wordy = ["橋", "端っこ", "交渉人", "変換の候補", "とても長い変換の候補", "bridge"]
            func glyphs(_ shown: [String?]) -> [Data?] {
                let next = L.State(predicting: false, candidates: wordy, meanings: shown, clause: 0, selected: 0, top: 0)
                guard let image = list([place(next)]), let whole = image.cgImage else { return [] }
                let scale = CGFloat(whole.width) / OwnCandidatePanel.size(of: next).width
                return wordy.enumerated().map { row, text in
                    let width = ceil((text as NSString).size(withAttributes: [.font: ice.candidateFont]).width)
                    let rect = CGRect(x: (L.inset + L.Metrics.ice.numberGutter) * scale, y: (L.inset + CGFloat(row) * 25) * scale, width: width * scale, height: 25 * scale)
                    return whole.cropping(to: rect).flatMap { png(NSBitmapImageRep(cgImage: $0)) }
                }
            }
            let without = glyphs(wordy.map { _ in nil })
            check(without.count == wordy.count && !without.contains(nil) && glyphs(wordy.map { _ in "川にかけて、人が渡る物。" }) == without, "候補の字は、意味があっても無くても同じ絵 (\(name))")
            let waiting = list([place(word)]), arrived = list([place(word), arrive("川にかけて、人が渡る物。", in: word)])
            check(part(waiting, band: true) == empty && part(arrived, band: true) != empty, "辞書から後で届いた意味は、帯に出る (\(name))")
            check(part(arrived, band: false) == part(waiting, band: false), "後から届いた意味で、一覧の部分は 1 点も変わらない (\(name))")
            check(png(list([place(word), arrive("川にかけて、人が渡る物。", in: word), move(beak)])) == png(list([place(beak)])), "届いた意味は、次の候補へ動かすと消える (\(name))")
            check(png(list([place(word), arrive("川にかけて、人が渡る物。", in: word), place(word)])) == png(waiting), "出し直すと、前に届いた意味は残らない (\(name))")
            check(png(list([place(off), place(bridge)])) == png(first) && png(list([place(bridge), place(off)])) == png(list([place(off)])),
                  "設定を切り替えて同じ窓を使い回しても、前の帯も意味も残らない (\(name))")
            check(png(list([place(bridge), click(1, in: side), move(side)])) == png(list([place(side)])),
                  "行をクリックすると、選択の面と帯の意味がその候補に移る (\(name))")

            // 登録提案・「もしかして」・登録のヒント (要件 190 第 3 段)
            let proposals = [("めるたいぷ", "Meltype"), ("きごうとう", "記号等"), ("ぎっと", "Git")].map { SuggestionItem(reading: $0.0, word: $0.1) }
            /// ビューを、画面に出さない窓に入れて描く。
            func drawn(_ content: NSView) -> NSBitmapImageRep? {
                let window = NSPanel(contentRect: content.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
                window.isReleasedWhenClosed = false
                window.appearance = appearance
                let size = content.frame.size
                window.contentView = content
                return draw(content, size)
            }
            /// 枠 (左下が原点) の左端から 4pt 内側の、上下の真ん中の色。ボタンなら、字の無い所の面の色。
            func face(_ image: NSBitmapImageRep?, _ rect: NSRect, in content: NSView) -> PanelColor? {
                guard let image else { return nil }
                let scale = CGFloat(image.pixelsWide) / content.frame.width
                return pixel(image, x: Int((rect.minX + 4) * scale), y: Int((content.frame.height - rect.midY) * scale))
            }
            let suggestion = SuggestionPanel()
            let content = suggestion.prepare(items: proposals, error: "ユーザー辞書に保存できませんでした")
            let image = drawn(content)
            let acceptFaces = suggestion.rowButtons.map { face(image, $0[0].convert($0[0].bounds, to: content), in: content) }
            check(near(acceptFaces.first ?? nil, from: palette.strongFace, to: palette.strongFace), "いちばん上の「登録」は強いボタンの面 (\(name)): \(acceptFaces)")
            check(acceptFaces.count == 3 && acceptFaces.dropFirst().allSatisfy { $0 != nil && !near($0, from: palette.strongFace, to: palette.strongFace) }, "ほかの行の「登録」は、強いボタンの面ではない (\(name)): \(acceptFaces)")
            let guide = SuggestionHint(above: true).prepare("もしかして: ブレスレット　<Tab>で修正")
            check((guide as? NSVisualEffectView)?.maskImage?.capInsets.left == 8 && (content as? NSVisualEffectView)?.maskImage?.capInsets.left == 12, "案内と登録提案の角は maskImage で丸める")
            // 幕の青み (青 − 赤)。すりガラスだけなら灰色で 0、幕があれば、うしろがどの灰色でもライト 0.034・ダーク 0.072
            for (part, color) in [("案内", face(drawn(guide), guide.bounds, in: guide)), ("登録提案", face(image, content.bounds, in: content))] {
                check(color.map { $0.blue - $0.red > 0.02 } ?? false, "\(part)は氷の幕の上に出る (\(name)): \(String(describing: color))")
            }
            let lines = content.subviews.flatMap(\.subviews).flatMap(\.subviews).compactMap { $0 as? NSBox }
            check(lines.count == 3 && lines.allSatisfy { $0.titlePosition == .noTitle }, "行の区切り線に、箱の題を出さない")
        }

        // 一覧の大きさ: 候補 2〜60 件・設定の ON と OFF・意味の有無と長さと改行・注釈・色見本を混ぜ、選択・ホイール・後から届いた意味で変わらない
        let texts = ["橋", "交渉", "はし", "とても長い変換の候補の文字", "bridge", "#30b0e8", "ｈａｓｈｉ"]
        let glosses: [String?] = [nil, "短い意味", String(repeating: "長い意味の文。", count: 20), "① 一つ目の意味\n② 二つ目の意味", nil,
                                  "① " + String(repeating: "あ", count: 90) + "\n② " + String(repeating: "い", count: 90)]
        let tags: [String?] = [nil, nil, "英訳", "半角", nil]
        let sized = OwnCandidatePanel()
        var resized = 0, moved = 0, cut = 0, different = 0, tallRows = 0, replaced = 0
        for count in 2...60 {
            for shift in 0..<3 {
                let candidates = (0..<count).map { texts[($0 + shift) % texts.count] + (($0 + shift) % texts.count == 5 ? "" : "\($0)") }
                let notes = (0..<count).map { tags[($0 * 3 + shift) % tags.count] }
                let meanings = (0..<count).map { glosses[($0 * 5 + shift) % glosses.count] }
                for shown in [nil, meanings, meanings.map { _ in nil }] as [[String?]?] {
                    var current = L.next(nil, predicting: false, candidates: candidates, notes: notes, meanings: shown, clause: 0, selected: 0)
                    let size = OwnCandidatePanel.size(of: current)
                    let plain = L.State(predicting: false, candidates: candidates, notes: notes, clause: 0, selected: 0, top: 0)
                    let stageOne = OwnCandidatePanel.size(of: plain)
                    if shown == nil ? size != stageOne : size != NSSize(width: max(stageOne.width, 320), height: stageOne.height + 65) { different += 1 }
                    if stageOne.height != CGFloat(min(count, 9)) * 25 + 8 { tallRows += 1 }
                    sized.fill(current, size: size)
                    let frames = sized.partFrames
                    for step in 0..<8 {
                        switch step % 4 {
                        case 0: current = L.scrolled(current, by: step + 1)
                        case 1: sized.setLookedUp(String(repeating: "辞", count: 50) + "…")
                        default:
                            let target = (step * 7 + shift) % count
                            if L.needsPlacement(current, predicting: false, candidates: candidates, notes: notes, meanings: shown, clause: 0) { replaced += 1 }
                            current = L.next(current, predicting: false, candidates: candidates, notes: notes, meanings: shown, clause: 0, selected: target)
                        }
                        sized.fill(current, size: nil)
                        if step % 4 == 3, OwnCandidatePanel.size(of: current) != size { resized += 1 }
                        if sized.partFrames != frames { moved += 1 }
                    }
                    guard shown != nil else { continue }
                    // 候補の字が、意味のせいで「…」にならない
                    let row = NSRect(x: 0, y: 0, width: size.width - L.inset * 2, height: L.Metrics.ice.rowHeight)
                    for index in candidates.indices where current.rowMeaning(index) != nil {
                        let width = (candidates[index] as NSString).size(withAttributes: [.font: ice.candidateFont]).width
                        let noteWidth = current.note(index).map { ($0 as NSString).size(withAttributes: [.font: L.noteFont]).width }
                        let swatch = L.color(candidates[index]) != nil
                        let without = L.rowLayout(row, leading: L.Metrics.ice.numberGutter, noteWidth: noteWidth, swatch: swatch).text.width
                        let with = L.rowLayout(row, leading: L.Metrics.ice.numberGutter, noteWidth: noteWidth, swatch: swatch, meaningAfter: width).text.width
                        if with < min(ceil(width), without) { cut += 1 }
                    }
                }
            }
        }
        check(resized == 0 && moved == 0, "同じ一覧を出している間は、選択・ホイール・後から届いた意味で、窓も帯も大きさが変わらない (違い \(resized)・\(moved))")
        check(replaced == 0, "選択とホイールでは、置き直しにならない (違い \(replaced))")
        check(different == 0 && tallRows == 0, "設定が OFF なら第 1 段と同じ大きさ。ON なら幅 320 から、高さは 65pt だけ増える (違い \(different)・\(tallRows))")
        check(cut == 0, "候補の字が、意味のせいで「…」にならない (違い \(cut))")

        // 帯の字: 辞書の意味 (最長 50 字と「…」) は切れない。3 行を超える 2 つの意味は、3 行で切る
        let narrow = L.meaningListWidth - L.bandLeading - L.bandTrailing
        let label = MeaningLabel.make(width: narrow)
        func lines(_ text: String) -> CGFloat {
            label.maximumNumberOfLines = 0
            label.stringValue = text
            return ceil(label.sizeThatFits(NSSize(width: narrow, height: .greatestFiniteMagnitude)).height)
        }
        for text in [String(repeating: "あ", count: 50) + "…", "ミーティング：" + String(repeating: "打", count: 43) + "…", String(repeating: "W", count: 50) + "…",
                     "Kyoto：an industrial city in central Japan, on the i…", "デプロイ：internationalization internationalization in…"] {
            check(lines(text) <= MeaningLabel.maxHeight, "辞書の意味は帯で切れない: \(text.prefix(12))…")
        }
        check(lines(glosses[5] ?? "") > MeaningLabel.maxHeight, "長い 2 つの意味は 3 行を超える (帯の高さは上の総当たりで変わらない)")
    }

    // ---- 15. Zenzai の遅さの休み (要件 164) ----

    /// durations の長さのキーを 1 つずつ流し、休むことになったキーの番号と長さを返す。
    private static func pauses(_ guardState: inout ZenzaiOverloadGuard, from first: Int = 0, _ durations: [Double]) -> [(key: Int, pause: TimeInterval)] {
        var out: [(key: Int, pause: TimeInterval)] = []
        for (index, seconds) in durations.enumerated() {
            if let pause = guardState.note(key: first + index, seconds: seconds) { out.append((index, pause)) }
        }
        return out
    }

    private static func checkZenzaiOverload(_ check: (Bool, String) -> Void) {
        typealias G = ZenzaiOverloadGuard
        check(G.slowSeconds == 0.3 && G.streakLimit == 3, "遅いとみなす時間と回数は今までと同じ (0.3 秒・3 回)")
        check(zip(G.pauses, G.pauses.dropFirst()).allSatisfy { $0 < $1 } && (G.pauses.last ?? 0) <= 120, "休む長さは段ごとに延び、上限は 120 秒")

        func candidate(_ words: [(word: String, ruby: String)], metadata: DicdataElementMetadata = .empty) -> Candidate {
            let data = words.map { DicdataElement(word: $0.word, ruby: $0.ruby, cid: CIDData.固有名詞.cid, mid: MIDData.一般.mid, value: -10, metadata: metadata) }
            return Candidate(text: words.map(\.word).joined(), value: 0, composingCount: .inputCount(1), lastMid: MIDData.一般.mid, data: data)
        }
        func katakana(_ lists: [[(word: String, ruby: String)]]) -> [String] { MeltypeConverter.preferringKatakana(lists.map { candidate($0) }).map(\.text) }
        check(katakana([[("note", "ノート"), ("に", "ニ")], [("仁", "ニ")]]) == ["ノートに", "noteに", "仁"]
              && katakana([[("note", "ノート"), ("に", "ニ")], [("仁", "ニ")], [("ノート", "ノート"), ("に", "ニ")]]) == ["ノートに", "noteに", "仁"],
              "(軽いモデル) 小文字の英字になった外来語はカタカナを先にし、英字は 2 番目に残す")
        check(katakana([[("https", "エイチティーティーピーエス")]]) == ["https"] && katakana([[("GitHub", "ギットハブ")]]) == ["GitHub"] && katakana([]).isEmpty,
              "(軽いモデル) 英字が正しい語は変えない")
        check(MeltypeConverter.preferringKatakana([candidate([("note", "ノート")], metadata: .isLearned)]).map(\.text) == ["note"], "(軽いモデル) 利用者が学習させた語は変えない")
        var shifted = candidate([("note", "ノート")])
        shifted.text = "note!"
        check(MeltypeConverter.preferringKatakana([shifted]).map(\.text) == ["note!"], "(軽いモデル) 文字と中身がずれた候補は変えない")
        var light = G(limit: ZenzaiLightModel.slowSeconds)
        check(pauses(&light, [0.09, 0.09, 0.09]).isEmpty && pauses(&light, from: 10, [0.12, 0.12, 0.12]).map(\.pause) == [5] && pauses(&light, from: 20, [0.12, 0.12]).map(\.pause) == [30],
              "(軽いモデル) 0.1 秒を超えるキーが 3 回続いたら休み、戻ったあとも同じ時間で数える")
        var blocked = false
        var told: [Bool] = []
        let model = ZenzaiLightModel(url: ZenzaiLightModel.bundledURL, isBlocked: { blocked })
        model.onActiveChange = { told.append($0) }
        func load(_ sha256: String) {
            var checked = false
            model.start(sha256: sha256) { checked = true }
            let limit = Date().addingTimeInterval(20)
            while !checked, Date() < limit { RunLoop.main.run(until: Date().addingTimeInterval(0.02)) }
        }
        load(String(repeating: "0", count: 64))
        check(!model.isActive && told.isEmpty, "(軽いモデル) 中身が固定した値と合わなければ使わない")
        load(ZenzaiLightModel.sha256)
        check(model.isActive && told == [true], "(軽いモデル) 同梱のファイルが合えば使い、1 回だけ知らせる")
        blocked = true; model.refresh()
        blocked = false; model.refresh()
        check(told == [true, false, true], "(軽いモデル) Zenzai が休んでいるあいだは使わない")
        model.rest(for: 0.05)
        check(!model.isActive, "(軽いモデル) 遅ければ休む")
        Thread.sleep(forTimeInterval: 0.1); model.refresh()
        check(model.isActive, "(軽いモデル) 時間がたてば戻る")
        model.stop(reason: "テスト"); model.refresh()
        check(!model.isActive, "(軽いモデル) やめたら戻さない")

        var first = G()
        let tripped = pauses(&first, [0.4, 0.4, 0.4])
        check(tripped.count == 1 && tripped.first?.key == 2 && tripped.first?.pause == G.pauses[0], "遅いキーが 3 回続いたら、いちばん短い長さだけ休む")
        var broken = G()
        check(pauses(&broken, [0.4, 0.4, 0.1, 0.4, 0.4, 0.1]).isEmpty, "間に遅くないキーが入れば、数え直す")
        var edge = G()
        check(pauses(&edge, [0.25, 0.29, 0.25, 0.29]).isEmpty, "0.3 秒以下は遅いと数えない")

        // 1 キーの中の続けた呼び出しは合計で見て、1 キーで 1 回だけ数える
        var same = G()
        var sameTrips: [Int] = []
        for key in 0..<3 {
            for _ in 0..<4 where same.note(key: key, seconds: 0.12) != nil { sameTrips.append(key) }
        }
        check(sameTrips == [2], "同じキーの呼び出しは合計で見て、1 キーで 1 回だけ数える")
        // 打つ速さによらない: 遅くないキーをいくら続けても休まず、遅いキーが続けば間が空かなくても休む (時刻は使わない)
        var fast = G()
        check(pauses(&fast, Array(repeating: 0.06, count: 1000)).isEmpty, "1 キー 60 ms なら、どれだけ続けて打っても休まない")
        var jammed = G()
        check(pauses(&jammed, Array(repeating: 0.4, count: 3)).map(\.key) == [2], "打鍵がたまるほど遅ければ、3 キー目で休む")
        let serial = MeltypeConverter.keySerial
        MeltypeConverter.noteKeyStart()
        check(MeltypeConverter.keySerial != serial, "操作ごとに番号が変わる")

        // 戻るたびにまた遅ければ、段が上がり、上限で止まる
        var repeated = G()
        var lengths: [TimeInterval] = pauses(&repeated, [0.4, 0.4, 0.4]).map(\.pause)
        for round in 1...5 {
            let again = pauses(&repeated, from: 1000 * round, [0.4, 0.4])
            check(again.count == 1 && again.first?.key == G.streakLimitAfterPause - 1, "戻ったあとは、遅いキー \(G.streakLimitAfterPause) 回で休む (\(round) 回目)")
            lengths += again.map(\.pause)
        }
        check(lengths == [5, 30, 120, 120, 120, 120], "休む長さは 5 → 30 → 120 秒で、上限のまま続く: \(lengths)")

        // 要件 195: 上限の長さの休みが続けて 2 回で「間に合わない」。遅くないキーが続けば数え直す
        var hopeless = G()
        _ = pauses(&hopeless, [0.4, 0.4, 0.4])
        var marks: [Bool] = []
        for round in 1...3 {
            _ = pauses(&hopeless, from: 1000 * round, [0.4, 0.4])
            marks.append(hopeless.isHopeless)
        }
        check(marks == [false, false, true], "5 → 30 → 120 → 120 秒の、2 回目の 120 秒で間に合わないとみなす: \(marks)")
        var recovered = G()
        _ = pauses(&recovered, [0.4, 0.4, 0.4])
        for round in 1...2 { _ = pauses(&recovered, from: 1000 * round, [0.4, 0.4]) }
        check(recovered.longPauses == 1, "120 秒の休みが 1 回")
        _ = pauses(&recovered, from: 5000, Array(repeating: 0.05, count: G.healthyKeysToForget + 1))
        check(recovered.longPauses == 0 && !recovered.isHopeless, "遅くないキーが \(G.healthyKeysToForget) 回続いたら、数え直す")

        // 落ち着いたら最初の段に戻る。それより少なければ戻らない
        var healed = G()
        _ = pauses(&healed, [0.4, 0.4, 0.4])
        _ = pauses(&healed, from: 1000, Array(repeating: 0.05, count: G.healthyKeysToForget + 1))
        check(healed.level == 0, "遅くないキーが \(G.healthyKeysToForget) 回続いたら、休む長さを最初に戻す")
        var notYet = G()
        _ = pauses(&notYet, [0.4, 0.4, 0.4])
        _ = pauses(&notYet, from: 1000, Array(repeating: 0.05, count: G.healthyKeysToForget - 1) + [0.4, 0.05, 0.05])
        check(notYet.level == 1, "続く前に遅いキーが入れば、段はそのまま")
    }

    // ---- 18. Zenzai の速さの確認 (要件 195) ----

    private static func checkZenzaiTrial(_ check: (Bool, String) -> Void) {
        typealias T = ZenzaiTrial
        /// 最初の 1 回 (読み込み) のあとに durations を渡し、決まった結果と、決まるまでの回数を返す。
        func run(_ durations: [Double]) -> (T.Result?, Int) {
            var trial = T()
            _ = trial.note(5000)
            for (index, value) in durations.enumerated() {
                if let result = trial.note(value) { return (result, index + 1) }
            }
            return (nil, durations.count)
        }
        let count = T.readings.count
        check(count == 20 && Set(T.readings).count == count && T.allowedSlow == 1, "20 文のうち、遅くてもよいのは 1 文 (95%)")
        check(run(Array(repeating: T.limit, count: count)) == (.fast, count), "全部が線引きちょうどなら速い (最初の読み込みは数えない)")
        check(run([T.limit + 1] + Array(repeating: 10, count: count - 1)) == (.fast, count), "1 文だけ遅いのは許す")
        check(run([10, T.limit + 1, 10, T.limit + 1]) == (.slow, 4), "2 文目が遅いと分かった時点でやめる")
        check(run(Array(repeating: 10, count: count - 1)).0 == nil, "全部の文を試すまで決めない")
        var order = T()
        var asked: [String] = []
        for _ in 0...count { asked.append(order.nextReading); _ = order.note(1) }
        check(asked.first == T.loadingReading && !T.readings.contains(T.loadingReading) && Array(asked.dropFirst()) == T.readings, "読み込みのあと、全部の文を 1 回ずつ試す")
    }

    // ---- 16. 入力メニューの状態の行・登録の知らせ (要件 164) ----

    private static func checkInputMenuStatus(_ check: (Bool, String) -> Void) {
        typealias S = InputMenuStatus
        check(S.zenzai(enabled: false, suspension: .slow, ready: true, busy: true) == .off, "設定が OFF なら、休んでいても何も出さない")
        check(S.zenzai(enabled: true, suspension: .slow, ready: true, busy: false) == .slow, "遅さで休んでいる")
        check(S.zenzai(enabled: true, suspension: .loadFailed, ready: true, busy: false) == .loadFailed, "読み込めない")
        check(S.zenzai(enabled: true, suspension: nil, ready: true, busy: false) == .ready, "使える")
        check(S.zenzai(enabled: true, suspension: nil, ready: false, busy: true) == .preparing, "取得・検査の途中")
        check(S.zenzai(enabled: true, suspension: nil, ready: false, busy: false) == .off, "ON にした直後でまだ始めていなければ、何も出さない")

        check(S.lines(zenzai: .off, learningPaused: false).isEmpty, "知らせることが無ければ、行を出さない (今までのメニューのまま)")
        check(S.lines(zenzai: .slow, learningPaused: false).map(\.action) == [.resumeZenzai], "遅さで休んでいる行は、選ぶとすぐ戻す")
        check(S.lines(zenzai: .loadFailed, learningPaused: false).map(\.action) == [.none], "読み込めないときは、戻す操作を出さない (待っても直らない)")
        check(S.lines(zenzai: .ready, learningPaused: true).map(\.action) == [.resumeLearning, .none], "学習の一時停止は、いちばん上に出し、選ぶと再開する")
        // 要件 195: 今の版のモデルが無く、頼まれるまで取得しない
        check(S.zenzai(enabled: true, suspension: nil, ready: false, busy: false, missing: true) == .needsModel, "モデルが無い")
        check(S.zenzai(enabled: true, suspension: nil, ready: true, busy: false, missing: true) == .previousModel, "前の版のモデルを使用中")
        check(S.zenzai(enabled: true, suspension: nil, ready: false, busy: true, missing: true) == .preparing, "選んで取得している途中")
        check(S.zenzai(enabled: false, suspension: nil, ready: false, busy: false, missing: true) == .off, "設定が OFF なら、取得を勧めない")
        for state in [S.Zenzai.needsModel, .previousModel] {
            let lines = S.lines(zenzai: state, learningPaused: false, megabytes: 74)
            check(lines.map(\.action) == [.fetchModel] && lines[0].title.contains("約 74 MB"), "選ぶと取得する行に、大きさを出す")
        }
        // いつも出す項目 (要件 190 第 3 段): 前の並びと同じ 10 項目が、同じ働きで 1 回ずつ。消去はいちばん下
        let before: [(title: String, action: String)] = [
            ("設定・辞書…", "openDictionaryManager:"), ("選択中の文字をユーザー辞書に登録…", "registerWord:"), ("絵文字と記号…", "openCharacterPalette:"),
            ("学習を一時停止", "toggleLearningPause:"), ("辞書の登録提案の履歴を消去…", "clearSuggestions:"), ("学習データをすべて消去…", "clearLearningData:"),
            ("更新を確認する", "toggleUpdateCheck:"), ("今すぐ更新を確認する", "checkUpdateNow:"), ("補助アプリとの連携", "toggleCompanion:"), ("不具合の報告・提案…", "openReport:"),
        ]
        let groups = InputMenuItem.groups(supportsLearningPause: true), items = groups.flatMap { $0 }
        check(groups.map { $0.map(\.title) } == [
            ["設定・辞書…", "選択中の文字をユーザー辞書に登録…", "絵文字と記号…"],
            ["学習を一時停止", "補助アプリとの連携"],
            ["更新を確認する", "今すぐ更新を確認する", "不具合の報告・提案…"],
            ["辞書の登録提案の履歴を消去…", "学習データをすべて消去…"],
        ], "メニューは、使うもの・切り替え・更新と報告・消去の 4 つのまとまり")
        check(items.count == before.count && Set(items) == Set(InputMenuItem.allCases), "前と同じ 10 項目が 1 回ずつ")
        for (title, action) in before {
            let item = items.first { $0.title == title }
            check(item.map { NSStringFromSelector(MeltypeInputController.menuAction($0)) } == action, "「\(title)」の働きは前と同じ")
        }
        check(items.allSatisfy { MeltypeInputController.instancesRespond(to: MeltypeInputController.menuAction($0)) }, "どの項目も、選ぶと働く")
        check(InputMenuItem.groups(supportsLearningPause: false).flatMap { $0 } == items.filter { $0 != .pauseLearning }, "学習の一時停止が使えないときは、その項目だけが消える")
        let all: [S.Zenzai] = [.off, .preparing, .ready, .slow, .loadFailed, .needsModel, .previousModel]
        let titles = all.flatMap { S.lines(zenzai: $0, learningPaused: false) }.map(\.title)
        check(Set(titles).count == all.count - 1 && titles.allSatisfy { !$0.isEmpty }, "状態ごとに違う文を出す")

        check(QuickAddWord.registeredMessage(word: "記号等") == "「記号等」をユーザー辞書に登録しました", "登録できたことを知らせる文")
        let long = QuickAddWord.registeredMessage(word: String(repeating: "長", count: 100))
        check(long.contains("…") && long.count < 45, "長い語は途中で切る")
    }

    // ---- 13. 縦の候補一覧の見えている先頭 (要件 119) ----

    private static func checkCandidateListTop(_ check: (Bool, String) -> Void) {
        typealias T = CandidateListTop
        check(T.visibleRows == 9, "見えている行は 9 行 (番号 1〜9。実機で確かめた値)")
        check(T.after(top: 0, selected: 0) == 0 && T.after(top: 0, selected: 8) == 0, "範囲の中 (1〜9 行目) ではずれない")
        check(T.after(top: 0, selected: 9) == 1, "PageDown で 0 → 9: 選択が一番下の行になり、見えている先頭は 1 (実機の 2〜10 番目)")
        check(T.after(top: 1, selected: 8) == 1, "見えている範囲の中へ ↑ で戻ってもずれない")
        check(T.after(top: 1, selected: 18) == 10, "さらに PageDown で 9 → 18: 見えている先頭は 10")
        check(T.after(top: 10, selected: 4) == 4, "見えている範囲の上へ出たら、選択が一番上の行になる")
        check(T.after(top: -3, selected: 2) == 0, "負の先頭は 0 として扱う")
        check(T.after(top: 5, selected: -1) == 5, "選択が無い (-1) ときは変えない")
        // 1 つずつ動かす (Swift は moveDown / moveUp を 1 回ずつ送る) のと、まとめて数え直すのが同じになる (下へも上へも)
        var stepped = 0
        var stepAgree = true
        for selected in 0...30 {
            stepped = T.after(top: stepped, selected: selected)
            if stepped != max(0, selected - 8) { stepAgree = false }
        }
        for selected in stride(from: 29, through: 0, by: -1) {
            let expected = min(stepped, selected)
            stepped = T.after(top: stepped, selected: selected)
            if stepped != expected { stepAgree = false }
        }
        check(stepAgree, "1 つずつ下へ・上へ動かしたときも、上の決まりのとおりにずれる")
        check(T.after(top: 22, selected: 30) == 22, "範囲の一番下 (9 行目) まではずれない")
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

    // ---- 8. パネルの動きと格子 (要件 091) ----

    static func checkPanelMotion(_ check: (Bool, String) -> Void) {
        check(PanelMotion.duration(0.12, reduceMotion: true) == 0, "視差効果を減らすなら動かさない (長さ 0)")
        check(PanelMotion.duration(0.12, reduceMotion: false) == 0.12, "ふだんは決めた長さ")
        check(PanelMotion.duration(-1, reduceMotion: false) == 0, "負の長さは 0")
        check(PanelMotion.fadeInDuration > 0 && PanelMotion.fadeInDuration <= 0.15, "出すフェードは 0.15 秒以下 (打つ速さを邪魔しない)")
        check(PanelMotion.fadeOutDuration > 0 && PanelMotion.fadeOutDuration <= PanelMotion.fadeInDuration, "消すフェードは出すより長くしない")
        check(PanelMotion.selectionSlideDuration > 0 && PanelMotion.selectionSlideDuration <= 0.1, "選択の動きは 0.1 秒以下")

        typealias G = GridCandidateView
        check(G.cellRect(index: 0, columns: 5, cellWidth: 64, cellHeight: 22) == NSRect(x: 0, y: 0, width: 64, height: 22), "先頭のマスは左上")
        check(G.cellRect(index: 7, columns: 5, cellWidth: 64, cellHeight: 22) == NSRect(x: 128, y: 22, width: 64, height: 22), "8 番目は 2 行目の 3 列目")
        check(G.cellRect(index: -1, columns: 5, cellWidth: 64, cellHeight: 22) == .zero && G.cellRect(index: 0, columns: 0, cellWidth: 64, cellHeight: 22) == .zero,
              "負の番号・列 0 は空の枠")
        check(G.highlightRect(index: 0, columns: 5, cellWidth: 64, cellHeight: 22) == NSRect(x: 1, y: 1, width: 62, height: 20), "選択の角丸はマスの 1pt 内側")
        check(G.index(at: NSPoint(x: 10, y: 5), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == 0, "左上の点は先頭")
        check(G.index(at: NSPoint(x: 130, y: 30), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == 7, "2 行目の 3 列目は 7")
        check(G.index(at: NSPoint(x: 200, y: 50), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == nil, "候補の数を超えるマス (13 番目) は無い")
        check(G.index(at: NSPoint(x: -1, y: 5), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == nil
              && G.index(at: NSPoint(x: 5, y: -1), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == nil, "外 (負の座標) は無い")
        check(G.index(at: NSPoint(x: 321, y: 5), count: 12, columns: 5, cellWidth: 64, cellHeight: 22) == nil, "右端の列より右は無い")
        check(G.index(at: NSPoint(x: 5, y: 5), count: 12, columns: 5, cellWidth: 0, cellHeight: 22) == nil, "マスの幅 0 なら無い")
        let roundTrip = (0..<12).allSatisfy { i in
            let cell = G.cellRect(index: i, columns: 5, cellWidth: 80, cellHeight: 22)
            return G.index(at: NSPoint(x: cell.midX, y: cell.midY), count: 12, columns: 5, cellWidth: 80, cellHeight: 22) == i
        }
        check(roundTrip, "マスの真ん中の点は、そのマスの番号になる (12 マス)")
        check(GridCandidatePanel.cellWidth(for: []) == 64 && GridCandidatePanel.cellWidth(for: ["あ"]) == 64, "短い候補のマスは 64pt")
        check(GridCandidatePanel.cellWidth(for: [String(repeating: "あ", count: 40)]) == 120, "長い候補のマスは 120pt で止める")
    }

    // ---- 9. 格子の番号と位置 (要件 095) ----

    /// 文字の色を、その見た目 (ダーク・ライト) で決めて灰色の地に重ねたときの明るさの差 (WCAG の比。1 なら同じ色)。
    private static func numberContrast(_ color: NSColor, appearance: NSAppearance.Name, background: Double) -> Double {
        var gray = background
        NSAppearance(named: appearance)?.performAsCurrentDrawingAppearance {
            guard let c = color.usingColorSpace(.sRGB) else { return }
            gray = Double(c.redComponent) * Double(c.alphaComponent) + background * (1 - Double(c.alphaComponent))
        }
        func luminance(_ v: Double) -> Double { v <= 0.03928 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4) }
        let a = luminance(gray), b = luminance(background)
        return (max(a, b) + 0.05) / (min(a, b) + 0.05)
    }

    static func checkGridNumbers(_ check: (Bool, String) -> Void) {
        typealias G = GridCandidateView
        typealias P = GridCandidatePanel
        // 番号: Core の数字キー n は一覧の先頭から n 番目 (Index = n - 1) を選ぶ。格子は先頭から全部並べるので、マス i の番号は i + 1。
        check((0..<9).allSatisfy { G.numberLabel(index: $0) == String($0 + 1) }, "先頭の 9 マスの番号は 1〜9 (数字キーが選ぶ候補と同じ順)")
        check(G.numberLabel(index: 9) == nil && G.numberLabel(index: 23) == nil, "10 番目から先は番号なし (数字キーは 1〜9 だけ)")
        check(G.numberLabel(index: -1) == nil, "負の番号は無い")
        check(G.numberedCount == 9, "番号を出すのは 9 マス")

        // 番号の位置と文字の枠
        let cell = G.cellRect(index: 7, columns: 5, cellWidth: 80, cellHeight: 22)
        let numberRect = G.numberRect(cell: cell, lineHeight: 13)
        let numbered = G.textRect(cell: cell, lineHeight: 16, numbered: true)
        let plain = G.textRect(cell: cell, lineHeight: 16, numbered: false)
        check(cell.contains(numberRect), "番号はマスの中")
        check(numberRect.minX - cell.minX < G.numberGutter && numberRect.maxX <= numbered.minX, "番号はマスの左の欄で、文字の枠と重ならない")
        check(abs(numberRect.midY - cell.midY) < 0.001, "番号は上下の真ん中")
        check(abs(numbered.midX - cell.midX) < 0.001 && abs(plain.midX - cell.midX) < 0.001, "番号のあるマスも無いマスも、文字の真ん中はマスの真ん中 (行で文字がずれない)")
        check(plain == NSRect(x: cell.minX + 4, y: cell.minY + 3, width: 72, height: 16), "番号の無いマスの文字の枠は今までどおり左右 4pt")
        check(numbered.width == cell.width - G.numberGutter * 2, "番号のあるマスの文字の枠は左右に番号の欄の幅を空ける")
        check(G.textRect(cell: NSRect(x: 0, y: 0, width: 10, height: 22), lineHeight: 16, numbered: true).width == 0, "狭すぎるマスでも幅は負にならない")
        let medium = "あいうえお"
        let mediumWidth = (medium as NSString).size(withAttributes: [.font: G.font]).width
        check(P.cellWidth(for: [medium]) - G.numberGutter * 2 >= mediumWidth, "120pt に収まる候補は、番号のあるマスでも省略されない")

        // 「7 / 24」
        check(P.positionText(selected: 6, count: 24) == "7 / 24", "7 番目を選んでいれば 7 / 24")
        check(P.positionText(selected: 0, count: 2) == "1 / 2", "先頭は 1")
        check(P.positionText(selected: 99, count: 5) == "5 / 5" && P.positionText(selected: -3, count: 5) == "1 / 5", "位置は範囲に収める")
        check(P.positionText(selected: 0, count: 0) == "", "候補が無ければ空")

        // 高さ (候補の数 → 行の数 → 中身の大きさ)。下の端に「7 / 24」の帯がある。
        let l24 = P.layout(count: 24, cellWidth: 64)
        check(l24.contentSize == NSSize(width: 64 * 5 + P.inset * 2, height: 22 * 5 + P.footerHeight + P.inset * 2), "24 個は 5 行 + 下の帯")
        check(P.layout(count: 5, cellWidth: 64).contentSize.height == 22 + P.footerHeight + P.inset * 2, "5 個は 1 行")
        check(P.layout(count: 6, cellWidth: 64).contentSize.height - P.layout(count: 5, cellWidth: 64).contentSize.height == 22, "6 個で 2 行になる (1 行分高くなる)")
        check(P.layout(count: 0, cellWidth: 64) == P.layout(count: 1, cellWidth: 64), "候補が 0 でも 1 行")
        check(l24.footerFrame.minY == P.inset && l24.footerFrame.height == P.footerHeight, "帯はいちばん下")
        check(l24.gridFrame.minY == l24.footerFrame.maxY && l24.gridFrame.maxY + P.inset == l24.contentSize.height, "格子は帯のすぐ上で、上の余白は今までどおり")
        check(l24.footerFrame.maxX <= l24.gridFrame.maxX && l24.footerFrame.minX >= l24.gridFrame.minX, "帯は格子の幅の中")
        check(l24.gridFrame.size == NSSize(width: 64 * 5, height: 22 * 5), "格子の大きさはマスの数どおり")

        // コントラストを上げる (ふだんは 091 のまま)
        check(PanelDisplayOptions.hoverAlpha(increaseContrast: false) == 0.08, "ふだんのマウスの塗りは今までどおり 0.08")
        check(PanelDisplayOptions.hoverAlpha(increaseContrast: true) > PanelDisplayOptions.hoverAlpha(increaseContrast: false), "コントラストを上げるならマウスの塗りを濃く")
        check(PanelDisplayOptions.selectionBorderWidth(increaseContrast: false) == 0, "ふだんは選んだマスに縁なし")

        // 番号の字の色。すりガラスの地は後ろの書類で変わるので、暗い・中くらい・明るい地のどれでも読める差があること。
        for (name, backgrounds) in [(NSAppearance.Name.vibrantDark, [0.13, 0.31, 0.50]), (.vibrantLight, [0.96, 0.80, 0.60])] {
            for background in backgrounds {
                for contrast in [false, true] {
                    let ratio = numberContrast(PanelDisplayOptions.numberColor(increaseContrast: contrast), appearance: name, background: background)
                    check(ratio >= 2.5, "番号の字が地に溶けない (\(name.rawValue)、地 \(background)、コントラストを上げる \(contrast)): \(ratio)")
                }
            }
        }
        for dark in [false, true] {
            check(PanelDisplayOptions.numberAlpha(dark: dark, increaseContrast: true) > PanelDisplayOptions.numberAlpha(dark: dark, increaseContrast: false), "コントラストを上げるなら番号を濃く (ダーク \(dark))")
        }
        // 1 つの色を使い回しても、ダークでは白・ライトでは黒になる (「7 / 24」の字は、見た目を切り替えた後も同じ色の指定のまま)。
        let shared = PanelDisplayOptions.numberColor(increaseContrast: false)
        check(numberContrast(shared, appearance: .vibrantDark, background: 0) > 5 && numberContrast(shared, appearance: .vibrantDark, background: 1) < 1.1, "番号の色はダークで白")
        check(numberContrast(shared, appearance: .vibrantLight, background: 1) > 4 && numberContrast(shared, appearance: .vibrantLight, background: 0) < 1.1, "番号の色はライトで黒")
        check(PanelDisplayOptions.selectionBorderWidth(increaseContrast: true) > 0, "コントラストを上げるなら選んだマスに縁")

        // 読み上げのラベル
        check(G.accessibilityLabel(text: "川", index: 0) == "川、1 番", "番号のあるマスは文字と番号を読む")
        check(G.accessibilityLabel(text: "皮", index: 9) == "皮", "番号の無いマスは文字だけ")
    }

    // ---- 10. 格子の長い候補の全文 (要件 102) ----

    static func checkGridFullText(_ check: (Bool, String) -> Void) {
        typealias G = GridCandidateView
        typealias P = GridCandidatePanel
        typealias T = GridFullTextTip
        // 省略されたか: 文字の幅が、マスの文字の枠 (番号のあるマスは左右 12pt ずつ、無いマスは 4pt ずつ空ける) より広いか。
        let long = String(repeating: "あ", count: 40)
        let longWidth = P.cellWidth(for: [long])
        check(longWidth == 120 && G.fullText(text: long, index: 12, cellWidth: longWidth) == long, "120pt で切れる長い候補は全文を出す (番号の無いマス)")
        check(G.fullText(text: long, index: 0, cellWidth: longWidth) == long, "120pt で切れる長い候補は全文を出す (番号のあるマス)")
        let short = "川"
        let shortWidth = P.cellWidth(for: [short, long])
        check(G.fullText(text: short, index: 0, cellWidth: shortWidth) == nil && G.fullText(text: short, index: 12, cellWidth: shortWidth) == nil, "収まる候補は出さない")
        check(G.isTruncated(textWidth: 100, cellWidth: 120, numbered: true) && !G.isTruncated(textWidth: 100, cellWidth: 120, numbered: false),
              "番号のあるマスは枠が狭い (96pt) ので、番号の無いマス (112pt) より先に省略になる")
        check(!G.isTruncated(textWidth: 96, cellWidth: 120, numbered: true) && !G.isTruncated(textWidth: 112, cellWidth: 120, numbered: false)
              && G.isTruncated(textWidth: 112.5, cellWidth: 120, numbered: false), "ちょうど枠の幅なら省略しない (超えたら省略)")
        check(G.isTruncated(textWidth: 1, cellWidth: 0, numbered: false) && !G.isTruncated(textWidth: 0, cellWidth: 0, numbered: true), "マスが狭すぎても判定は崩れない (幅 0 の文字は省略しない)")
        let medium = "あいうえお"
        let mediumWidth = P.cellWidth(for: [medium])
        check(G.fullText(text: medium, index: 0, cellWidth: mediumWidth) == nil && G.fullText(text: medium, index: 12, cellWidth: mediumWidth) == nil,
              "マスの幅を決めた候補 (いちばん広い候補) は、番号のあるマスでも省略にならない")
        check(G.fullText(text: "   ", index: 12, cellWidth: 0) == nil && G.fullText(text: "", index: 0, cellWidth: 0) == nil, "空・空白だけの候補は出さない")

        // 待ち時間
        check(T.showDelay >= 0.3 && T.showDelay <= 0.6, "全文を出すまでの待ち時間は 0.4 秒ほど")
        check(T.hoverStep(wasShowing: false, nextTruncated: true) == .showAfter(T.showDelay), "全文を出していなければ待ってから出す")
        check(T.hoverStep(wasShowing: true, nextTruncated: true) == .replaceNow,
              "全文を出したまま隣の切れたマスへ動かしたら待たずに、消さずにその場で替える (ちらつかない)")
        check(T.hoverStep(wasShowing: true, nextTruncated: false) == .hide && T.hoverStep(wasShowing: false, nextTruncated: false) == .hide,
              "切れていないマス (かマスの外) へ動かしたら全文を消す")

        // 全文のパネルの大きさ (折り返しの幅の上限・余白)
        check(T.maxTextWidth == 480 && T.maxLines == 3, "全文は 480pt で折り返し、3 行まで")
        let size = T.panelSize(textSize: NSSize(width: 100.2, height: 15.6))
        check(size == NSSize(width: 101 + T.horizontalPadding * 2, height: 16 + T.verticalPadding * 2), "パネルは文字の大きさ (切り上げ) + 余白")
        check(T.panelSize(textSize: NSSize(width: 900, height: 16)).width == T.maxTextWidth + T.horizontalPadding * 2, "全文のパネルの幅は 480pt + 余白で止める")

        // 全文のパネルの置き場所 (画面の座標。左下が原点)
        let screen = NSRect(x: 0, y: 0, width: 1440, height: 900)
        let cell = NSRect(x: 600, y: 500, width: 120, height: 22)
        let tipSize = NSSize(width: 200, height: 22)
        let below = T.frame(size: tipSize, cell: cell, visibleFrame: screen)
        check(abs(below.midX - cell.midX) < 0.001 && below.maxY == cell.minY - T.gap, "全文はマスの真ん中の下")
        check(!below.intersects(cell), "全文はマスに重ならない (切れた文字と見比べられる)")
        let bottomCell = NSRect(x: 600, y: 10, width: 120, height: 22)
        let above = T.frame(size: tipSize, cell: bottomCell, visibleFrame: screen)
        check(above.minY == bottomCell.maxY + T.gap && screen.contains(above), "下に入らなければマスの上")
        let right = T.frame(size: tipSize, cell: NSRect(x: 1400, y: 500, width: 40, height: 22), visibleFrame: screen)
        check(right.maxX == screen.maxX && screen.contains(right), "右の端からはみ出さない")
        let left = T.frame(size: tipSize, cell: NSRect(x: 0, y: 500, width: 40, height: 22), visibleFrame: screen)
        check(left.minX == screen.minX && screen.contains(left), "左の端からはみ出さない")
        let narrow = NSRect(x: 100, y: 0, width: 150, height: 900)
        check(T.frame(size: tipSize, cell: NSRect(x: 150, y: 500, width: 40, height: 22), visibleFrame: narrow).minX == narrow.minX, "画面より広ければ左の端にそろえる")

        // 読み上げ (095 の要素): 描くときの省略に関わらず全文を読む
        check(G.accessibilityLabel(text: long, index: 0) == long + "、1 番", "読み上げは切れたマスでも全文と番号を読む")
        check(G.accessibilityLabel(text: long, index: 12) == long, "番号の無い切れたマスも全文を読む")

        // コントラストを上げる (ふだんは縁なし)
        check(PanelDisplayOptions.tipBorderWidth(increaseContrast: false) == 0, "ふだんは全文のパネルに縁なし")
        check(PanelDisplayOptions.tipBorderWidth(increaseContrast: true) > 0, "コントラストを上げるなら全文のパネルに縁")
    }

    // ---- 14. 格子の置き場所 (要件 131) ----

    static func checkGridPlacement(_ check: (Bool, String) -> Void) {
        typealias P = GridCandidatePanel
        // 縦の一覧の大きさ (9 行で 180 × 266pt) は 2026-12-25 に実機で測った値。一覧と行のすき間 (1pt) は、窓の枠どうしの関係から出した推定。
        // 画面の座標は左下が原点。
        let screen = NSRect(x: 0, y: 42, width: 2056, height: 1248)
        func grid(_ rows: Int, cellWidth: CGFloat = 100) -> NSSize { P.layout(count: rows * P.columns, cellWidth: cellWidth).contentSize }
        func listAbove(_ line: NSRect, height: CGFloat = 266) -> NSRect { NSRect(x: line.minX - 15, y: line.maxY + 1, width: 180, height: height) }
        func listBelow(_ line: NSRect, height: CGFloat = 266) -> NSRect { NSRect(x: line.minX - 15, y: line.minY - 1 - height, width: 180, height: height) }
        func place(_ rows: Int, list: NSRect?, line: NSRect?, cellWidth: CGFloat = 100, on area: NSRect? = nil) -> NSRect {
            GridPlacement.beside(list: list, line: line, mouse: .zero).frame(size: grid(rows, cellWidth: cellWidth), visibleFrame: area ?? screen)
        }
        /// 格子と行の縦のすき間 (重なっていれば負)。
        func gap(_ frame: NSRect, _ line: NSRect) -> CGFloat { max(frame.minY - line.maxY, line.minY - frame.maxY) }
        let lineGap: CGFloat = 1   // 反対の側に出すときも、一覧と行のすき間と同じだけ空ける

        // 画面の下端の近く: 縦の一覧は行の上に出る
        let low = NSRect(x: 1400, y: 88, width: 1, height: 14)
        let above = listAbove(low)
        check((1...11).allSatisfy { place($0, list: above, line: low).minY == above.minY }, "一覧が行の上なら、1〜11 行のどの格子も下端を一覧の下端にそろえる (行から離れない)")
        check([12, 13, 15].allSatisfy { gap(place($0, list: above, line: low), low) == 1 }, "一覧が行の上なら、一覧より高い格子 (12 行から) も行を覆わず、行のすぐ上に出る")
        let kept = GridPlacement.beside(list: above, line: low, mouse: .zero)
        check([11, 2, 11, 5].map { kept.frame(size: grid($0), visibleFrame: screen).minY }.allSatisfy { $0 == above.minY }, "行の上の格子は、行の数が 11 → 2 → 11 → 5 と変わっても下端が動かない")
        check(place(2, list: above, line: low).minX == above.minX, "行の上の格子も、左端は一覧にそろえる")
        let wrapped = NSRect(x: above.minX, y: low.minY + 1, width: 180, height: 266)   // 折り返した文の 2 行目のすぐ上に出て、1 行目 (low) に重なった一覧
        check([2, 11, 12].allSatisfy { gap(place($0, list: wrapped, line: low), low) == 0 }, "一覧が行に重なっていても、格子は行の上端まで上げて行を覆わない")

        // 画面の真ん中・上端: 縦の一覧は行の下に出る (今までどおり)
        let middle = NSRect(x: 300, y: 700, width: 1, height: 14)
        let below = listBelow(middle)
        check([2, 11, 15].allSatisfy { place($0, list: below, line: middle).maxY == below.maxY } && place(2, list: below, line: middle).minX == below.minX, "一覧が行の下なら、今までどおり上端と左端を一覧にそろえる")
        let top = NSRect(x: 300, y: screen.maxY - 14, width: 1, height: 14)
        check(place(11, list: listBelow(top), line: top).maxY == listBelow(top).maxY && screen.contains(place(11, list: listBelow(top), line: top)), "画面の上端の行でも、行のすぐ下で画面の中")

        // 一覧と同じ側に入らない格子
        let edge = NSRect(x: 300, y: screen.minY + 281, width: 1, height: 14)   // 行の下の空き 281pt: 一覧 (266) は入るが、12 行の格子 (286) は入らない
        check(place(12, list: listBelow(edge), line: edge).minY == edge.maxY + lineGap, "一覧は行の下に入るが格子は入らないとき、行の上へ回る (行を覆わない)")
        check(place(11, list: listBelow(edge), line: edge).maxY == listBelow(edge).maxY, "同じ行でも、入る格子 (11 行) は下のまま")
        let small = NSRect(x: 0, y: 0, width: 1440, height: 800)
        let upper = NSRect(x: 300, y: 500, width: 1, height: 14)   // 行の上の空き 286pt: 12 行の格子 (286 + すき間) は入らない
        check(place(12, list: listAbove(upper), line: upper, on: small).maxY == upper.minY - lineGap, "一覧が行の上で、格子が上に入らなければ行の下へ回る")
        let tight = NSRect(x: 0, y: 42, width: 2056, height: above.minY + 286 - 42)   // 12 行の格子 (286) が、行の上にちょうど入る画面
        let tightBelow = NSRect(x: 0, y: below.maxY - 286, width: 2056, height: 1000)   // 行の下にちょうど入る画面
        check(place(12, list: above, line: low, on: tight).minY == above.minY && place(12, list: below, line: middle, on: tightBelow).maxY == below.maxY,
              "ちょうど入る大きさなら、一覧と同じ側に出す")
        let half = NSRect(x: 300, y: 393, width: 1, height: 14)   // 小さい画面の真ん中。18 行の格子 (418) は上にも下にも入らない
        check([half, nil].allSatisfy { place(18, list: listBelow(half), line: $0, on: small).maxY == small.maxY }, "どちらの側にも入らない格子は、前と同じく画面の上端にそろえる (はみ出さない)")
        check(place(60, list: above, line: low).minY == screen.minY && place(60, list: above, line: nil).minY == screen.minY, "画面より高い格子 (起きない大きさ) は、前と同じく画面の下端にそろえる")

        // 画面の左右の端と、出す画面
        let rightLine = NSRect(x: 2000, y: 700, width: 1, height: 14)
        let rightList = NSRect(x: screen.maxX - 180, y: rightLine.minY - 1 - 266, width: 180, height: 266)
        let right = place(2, list: rightList, line: rightLine, cellWidth: 120)
        check(right.maxX == screen.maxX && screen.contains(right), "右の端からはみ出さない")
        let rightLowLine = NSRect(x: 2000, y: 88, width: 1, height: 14)
        let rightLowList = NSRect(x: screen.maxX - 180, y: rightLowLine.maxY + 1, width: 180, height: 266)
        let rightLow = place(2, list: rightLowList, line: rightLowLine, cellWidth: 120)
        check(rightLow.maxX == screen.maxX && rightLow.minY == rightLowList.minY, "右下の隅でも、行のすぐ上で右の端からはみ出さない")
        check(place(2, list: nil, line: NSRect(x: -20, y: 700, width: 1, height: 14)).minX == screen.minX, "左の端からはみ出さない")
        check(place(2, list: below, line: middle, on: NSRect(x: 200, y: 42, width: 400, height: 1248)).minX == below.minX, "画面より広い格子は、前と同じく左端を一覧にそろえたまま")
        // 画面が 2 枚 (右隣に並ぶ)。右の端の広い格子 (幅 608) は、格子の真ん中で画面を決めると隣へ移る
        let screens = [(frame: NSRect(x: 0, y: 0, width: 2056, height: 1329), visibleFrame: screen),
                       (frame: NSRect(x: 2056, y: 0, width: 1920, height: 1080), visibleFrame: NSRect(x: 2056, y: 0, width: 1920, height: 1055))]
        let atRight = GridPlacement.beside(list: rightList, line: rightLine, mouse: .zero)
        check(atRight.area(screens: screens) == screen && atRight.area(screens: Array(screens.reversed())) == screen, "格子は一覧が出ていた画面に出す (隣の画面へ移らない)")
        check(GridPlacement.beside(list: nil, line: nil, mouse: NSPoint(x: 9000, y: 0)).area(screens: screens) == nil, "どの画面にも無い点なら nil (呼ぶ側が今の画面を使う)")

        // 全画面のアプリ: Dock は隠れているのに、見える範囲 (visibleFrame) は Dock の高さ (42pt) の分だけ狭いまま。macOS の一覧はそこにも出る
        // (2026-12-25 に実機のいちばん下の行で測った値: 一覧の下端 22pt・上端 288pt)。
        let lowest = NSRect(x: 5, y: 7, width: 1, height: 14)
        let inDockStrip = GridPlacement.beside(list: NSRect(x: 5, y: 22, width: 195, height: 266), line: lowest, mouse: .zero)
        check([1, 2, 11, 12].allSatisfy { inDockStrip.frame(size: grid($0), visibleFrame: inDockStrip.area(screens: screens) ?? .zero).minY == 22 },
              "全画面のいちばん下の行でも、一覧と同じ所 (行のすぐ上) に出す")
        let sideDock = [(frame: screens[0].frame, visibleFrame: NSRect(x: 80, y: 0, width: 1976, height: 1290))]   // Dock が左にあるとき
        check(inDockStrip.frame(size: grid(2), visibleFrame: inDockStrip.area(screens: sideDock) ?? .zero).origin == NSPoint(x: 5, y: 22),
              "Dock が左にあっても、左端は一覧にそろえる")
        let rightDock = [(frame: screens[0].frame, visibleFrame: NSRect(x: 0, y: 0, width: 1976, height: 1290))]   // Dock が右にあるとき (一覧は画面の右端に寄る)
        let atRightDock = GridPlacement.beside(list: NSRect(x: 1861, y: 22, width: 195, height: 266), line: NSRect(x: 2000, y: 7, width: 1, height: 14), mouse: .zero)
        check(atRightDock.frame(size: grid(2), visibleFrame: atRightDock.area(screens: rightDock) ?? .zero).maxX == 2056, "Dock が右にあっても、画面の右端まで使う")
        let stickingOut = GridPlacement.beside(list: NSRect(x: 5, y: -10, width: 195, height: 266), line: nil, mouse: .zero)
        check(stickingOut.area(screens: screens) == NSRect(x: 0, y: 0, width: 2056, height: 1290), "一覧の枠が画面からはみ出していても、画面の外までは使わない")

        // 行の位置が分からない・一覧から離れている: 前と同じ位置 (一覧の上端から下へ、入らなければ上へ。数値で固定)
        let before: [(rows: Int, minY: CGFloat)] = [(2, 303), (11, 105), (12, 83), (15, 369)]
        check(before.allSatisfy { place($0.rows, list: above, line: nil).minY == $0.minY }, "行の位置が取れなければ、前と同じ位置に出す")
        check(before.allSatisfy { place($0.rows, list: above, line: middle).minY == $0.minY }, "一覧から離れた所を返すアプリでは、行の位置を信じず、前と同じ位置に出す")
        func lineUnder(_ distance: CGFloat) -> NSRect { NSRect(x: 1400, y: above.minY - distance - 14, width: 1, height: 14) }
        check(place(2, list: above, line: lineUnder(24)).minY == above.minY && place(2, list: above, line: lineUnder(24.5)).minY == 303,
              "一覧から 24pt までの行は隣とみなし、超えたら信じない")
        let lowAbove = listAbove(low, height: 42), lowBelow = listBelow(middle, height: 42)
        check(place(1, list: lowAbove, line: low).minY == lowAbove.minY && place(1, list: lowBelow, line: middle).maxY == lowBelow.maxY, "候補が少なくて低い一覧でも、行の上と下を取り違えない")

        // 一覧の枠が取れない (備え)
        check(place(2, list: nil, line: middle).maxY == middle.minY - lineGap && place(2, list: nil, line: low).minY == low.maxY + lineGap,
              "一覧の枠が取れなければ行のすぐ下、入らなければすぐ上 (行を覆わない)")
        let secondLine = NSRect(x: 3000, y: 500, width: 1, height: 14)   // 2 枚目の画面の行
        let alone = GridPlacement.beside(list: nil, line: secondLine, mouse: .zero)
        check(alone.x == secondLine.minX && alone.area(screens: screens) == screens[1].visibleFrame, "一覧の枠が取れなければ、左端も出す画面も行に合わせる")
        check(GridPlacement.beside(list: nil, line: nil, mouse: NSPoint(x: 500, y: 600)).frame(size: grid(2), visibleFrame: screen).origin == NSPoint(x: 500, y: 534),
              "一覧も行も取れなければ、今までどおりマウスの位置から下へ")

        // 切れた候補の全文 (要件 102): 行の上の格子の、いちばん下の段のマス
        let panel = place(2, list: above, line: low)
        let layout = P.layout(count: 2 * P.columns, cellWidth: 100)
        let cell = NSRect(x: panel.minX + layout.gridFrame.minX, y: panel.minY + layout.gridFrame.minY, width: 100, height: P.cellHeight)
        let tip = GridFullTextTip.frame(size: NSSize(width: 149, height: 22), cell: cell, visibleFrame: screen)
        check(screen.contains(tip) && !tip.intersects(cell), "行の上の格子でも、全文は画面の中に収まり、マスに重ならない")

        // 総当たり: 画面 (2 枚目は座標が負)・行の高さと位置・一覧の高さとすき間・格子の行の数を変える。一覧は macOS と同じく、下に入れば下、入らなければ上に置く。
        // room は、行と一覧が出る範囲。ふつうの窓では見える範囲、全画面では画面いっぱい (Dock・メニューバーの帯も使う)。
        var tried = 0, outside = 0, apart = 0, movedBelow = 0
        let displays = [screens[0], (frame: NSRect(x: -1920, y: -300, width: 1920, height: 1080), visibleFrame: NSRect(x: -1920, y: -300, width: 1920, height: 1055)),
                        (frame: NSRect(x: 2056, y: 0, width: 1280, height: 800), visibleFrame: NSRect(x: 2136, y: 0, width: 1200, height: 775))]
        for (display, room) in displays.flatMap({ [($0, $0.visibleFrame), ($0, $0.frame)] }) {
            for height in [13, 18, 40] as [CGFloat] {
                for y in stride(from: room.minY, through: room.maxY - height, by: 29) {
                    for x in [room.minX, room.midX, room.maxX - 1] {
                        for listHeight in [42, 126, 266] as [CGFloat] {
                            for listGap in [0, 1, 6] as [CGFloat] {
                                let line = NSRect(x: x, y: y, width: 1, height: height)
                                var list = NSRect(x: min(max(x - 15, room.minX), room.maxX - 180), y: y - listGap - listHeight, width: 180, height: listHeight)
                                if list.minY < room.minY { list.origin.y = line.maxY + listGap }
                                guard list.maxY <= room.maxY else { continue }
                                let placement = GridPlacement.beside(list: list, line: line, mouse: .zero)
                                guard let area = placement.area(screens: [display]) else { continue }
                                let allowed = max(listGap, lineGap)
                                for rows in 1...15 {
                                    let size = grid(rows, cellWidth: 120)
                                    let frame = placement.frame(size: size, visibleFrame: area)
                                    tried += 1
                                    if !display.frame.contains(frame) || (room == display.visibleFrame && !room.contains(frame)) { outside += 1 }
                                    let hasRoom = line.minY - allowed - size.height >= area.minY || line.maxY + allowed + size.height <= area.maxY
                                    if hasRoom && !(0...allowed).contains(gap(frame, line)) { apart += 1 }
                                    if list.maxY <= line.minY, list.maxY - size.height >= area.minY, frame.maxY != list.maxY { movedBelow += 1 }
                                }
                            }
                        }
                    }
                }
            }
        }
        check(tried > 50_000 && outside == 0, "総当たり (\(tried) 通り): 画面からはみ出さない (はみ出した \(outside))")
        check(apart == 0, "総当たり: 行の上か下に入る大きさなら、行を覆わず、一覧より行から離れない (外れた \(apart))")
        check(movedBelow == 0, "総当たり: 一覧も格子も行の下に入るなら、今までどおり一覧の上端にそろう (外れた \(movedBelow))")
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
        // 処理した行の見つけ方 (抜いただけなら番号、そうでなければ nil)
        check(P.removedIndices(old: [a, b, c], new: [a, c]) == [1], "真ん中の行を処理したら 1 番を抜く")
        check(P.removedIndices(old: [a, b, c], new: [b, c]) == [0] && P.removedIndices(old: [a, b, c], new: [a, b]) == [2], "先頭・最後の行も抜ける")
        check(P.removedIndices(old: [a, b, c], new: [a, b, c]) == [], "何も減らなければ空 (登録に失敗して行が残るとき)")
        check(P.removedIndices(old: [a, b, c], new: [c]) == [0, 1], "2 行いっぺんに減っても抜いた行を全部返す")
        check(P.removedIndices(old: [a], new: []) == [0], "最後の 1 件を抜く")
        check(P.removedIndices(old: [a, b], new: [a, b, c]) == nil, "新しい提案が加わったら作り直す")
        check(P.removedIndices(old: [a, b, c], new: [c, a]) == nil, "順番が変わったら作り直す")
        check(P.removedIndices(old: [c, b], new: [d]) == nil, "読みが同じでも語が違えば別の提案 (作り直す)")
        check(P.removedIndices(old: [a, a, b], new: [a, b]) == [1], "同じ提案が 2 つあれば後ろを抜く")
        // 次の提案が末尾に入る形 (要件 132。一度に出すのは 3 件までなので、4 件以上たまっていると 1 件処理するたびに起きる)
        let e = SuggestionItem(reading: "ぎっと", word: "GIT")
        func change(_ old: [SuggestionItem], _ new: [SuggestionItem]) -> String {
            P.rowChange(old: old, new: new).map { "抜く\($0.removed) 足す\($0.appended)" } ?? "作り直す"
        }
        for (old, new, expected, message) in [
            ([a, b, c], [b, c, d], "抜く[0] 足す1", "先頭を処理して、次の提案が末尾に入る"),
            ([a, b, c], [a, c, d], "抜く[1] 足す1", "真ん中を処理して、次の提案が末尾に入る"),
            ([a, b, c], [a, b, d], "抜く[2] 足す1", "最後の行を処理して、次の提案が同じ位置に入る"),
            ([a, b, c], [c, d, e], "抜く[0, 1] 足す2", "2 行抜けて 2 件入る"),
            ([a, b, c], [c, d], "抜く[0, 1] 足す1", "2 行抜けて 1 件だけ入る"),
            ([a, b, c], [a, c], "抜く[1] 足す0", "抜いただけなら足さない"),
            ([a, b, c], [a, b, c], "抜く[] 足す0", "何も変わらなければ (登録に失敗) 抜かず足さず"),
            ([a, b, c], [d, b, c], "作り直す", "新しい提案が先頭に入ったら作り直す"),
            ([a, b, c], [b, d, c], "作り直す", "新しい提案が途中に入ったら作り直す"),
            ([a, b, c], [c, a, d], "作り直す", "順番が変わったら、末尾に足されていても作り直す"),
            ([a, b], [a, b, c], "作り直す", "何も抜けずに末尾だけ増えたら作り直す"),
            ([a, b, c], [d, e], "作り直す", "残る行が 1 つも無ければ作り直す"),
        ] {
            let actual = change(old, new)
            check(actual == expected, "\(message) (期待 \(expected) / 実際 \(actual))")
        }
        // 足す行の始めの位置 (要件 132): 今のパネルの下端のすぐ外。エラーの文が出ていれば、その分だけ下
        check(P.appendedRowStartTop(offset: 0, oldCount: 3, hadError: false) == P.panelHeight(itemCount: 3, hasError: false), "足す行はパネルの下端から入る")
        check(P.appendedRowStartTop(offset: 0, oldCount: 2, hadError: false) == P.panelHeight(itemCount: 2, hasError: false), "2 行のパネルなら、その下端から入る")
        check(P.appendedRowStartTop(offset: 0, oldCount: 3, hadError: true) == P.panelHeight(itemCount: 3, hasError: true), "エラーの文が出ていれば、伸びたパネルの下端から入る")
        check(P.appendedRowStartTop(offset: 1, oldCount: 3, hadError: false) - P.appendedRowStartTop(offset: 0, oldCount: 3, hadError: false) == P.rowHeight + 1,
              "2 件目は 1 行下から入る (途中で重ならない)")
        // 押せない時間 (要件 132): 並びを替えた時から 0.3 秒は、次の「登録」「登録しない」を受けない
        check(P.acceptsClick(now: 100, appliedAt: nil), "まだ処理していなければ受ける")
        check(!P.acceptsClick(now: 0, appliedAt: 0) && !P.acceptsClick(now: 0.29, appliedAt: 0), "0.3 秒未満は受けない")
        check(P.acceptsClick(now: 0.3, appliedAt: 0) && P.acceptsClick(now: 5, appliedAt: 0), "0.3 秒たてば受ける")
        check(P.clickGuardInterval > P.collapseBaseDuration && P.clickGuardInterval < 0.5, "押せない時間は、畳む動きより長く、macOS のダブルクリックの間隔 (0.5 秒) より短い")
        // 次に選ぶ行 (残りの並びの中の番号)
        check(P.indexAfterRemoval(clickedIndex: 1, removed: [1], remainingCount: 2) == 1, "押した行が消えたら、その位置に繰り上がった次の行")
        check(P.indexAfterRemoval(clickedIndex: 0, removed: [0], remainingCount: 2) == 0, "先頭を押したら新しい先頭")
        check(P.indexAfterRemoval(clickedIndex: 2, removed: [2], remainingCount: 2) == 1, "最後の行を押したら新しい最後の行")
        check(P.indexAfterRemoval(clickedIndex: 2, removed: [2], remainingCount: 3) == 2, "最後の行を押して次の提案が入ったら、同じ位置のその行")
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
        // 強いボタンは、いちばん上の行の「登録」だけ。処理して畳んでいる途中も 1 つ以下 (要件 190 第 3 段)
        for removed in [[0], [1], [2], [0, 1], []] {
            for added in [[], [d]] where !(removed.isEmpty && !added.isEmpty) {
                let panel = P()
                _ = panel.prepare(items: [a, b, c])
                let name = "抜く\(removed) 足す\(added.count)"
                let old = panel.rowButtons
                check(panel.strongButtons.count == 1 && panel.strongButtons.first === old[0][0], "始めは先頭の「登録」だけが強い (\(name))")
                panel.changeRows(removed: removed, added: added, hadError: false)
                let now = panel.rowButtons
                check(panel.strongButtons.count == 1 && panel.strongButtons.first === now[0][0], "畳み始めたら、新しい先頭の「登録」だけが強い (\(name))")
                check(removed.allSatisfy { !old[$0][0].isEnabled && !old[$0][1].isEnabled } && now.allSatisfy { $0[0].isEnabled && $0[1].isEnabled }, "抜いた行のボタンだけ押せなくなる (\(name))")
                let loop = now.flatMap { $0 }
                check(zip(loop, loop.dropFirst()).allSatisfy { $0.nextKeyView === $1 } && loop.last?.nextKeyView?.nextKeyView === loop.first, "キーボードで移る順番は、各行の「登録」→「登録しない」→「閉じる」→ 先頭 (\(name))")
                var left = [a, b, c]
                for index in removed.reversed() { left.remove(at: index) }
                let labels = loop.map { $0.accessibilityLabel() ?? "" }
                let expected = (left + added).flatMap { ["「\($0.word)」を登録", "「\($0.word)」を登録しない"] }
                check(labels == expected, "読み上げの名前は今までと同じ (\(name)): \(labels)")
                check(now.allSatisfy { $0.map(\.title) == ["登録", "登録しない"] && $0.allSatisfy { $0.target === panel && $0.action != nil } }, "ボタンの字と、押した先 (\(name))")
            }
        }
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

    // ---- 15. 補助アプリとの連携 ----

    private static func checkCompanionBridge(_ check: (Bool, String) -> Void) {
        let t0 = Date(timeIntervalSince1970: 1_000_000)

        // 受ける命令: 通ってよいのは health_ping だけ
        let actions = ["ack", "health_ping", "zenzai_bypass", "zenzai_resume", "zenzai_warmup", "set_runtime_domains", "quick_add_submit",
                       "suggestion_decision", "open_suggestions", "undo_recommit", "accept_misspelling", "learn_language", "open_judge",
                       "open_dict", "quick_add", "reconvert", "toggle_live", "toggle_zenzai", "cycle_detection_level", "toggle_domain",
                       "import_term_domain", "prepare_paste", "request_recent_text", "replace_recent_text", "check_update", "prompt_update",
                       "", "HEALTH_PING", "health_ping ", "unknown"]
        for action in actions {
            check(CompanionPolicy.accepts(action: action) == (action == "health_ping"), "命令「\(action)」を\(action == "health_ping" ? "受ける" : "捨てる")")
        }

        // 送る知らせ: 一覧に無い知らせは送らない。送るものも、一覧に無い項目 (文字) は落ちる
        for kind in ["recent_text_reply", "replace_recent_result", "suggestions_ready", "hint_meaning", "hint_misspelling", "quick_add_request",
                     "command_result", "recommit", "paste_ready", "update_offer", "hint_clear", "unknown"] {
            check(CompanionPolicy.payload(kind: kind, fields: ["text": "秘密"], enabled: true) == nil, "知らせ「\(kind)」は送らない")
        }
        let textKeys = ["text", "word", "reading", "items", "before", "after", "message", "allDomains", "enabledDomains", "runtimeDomains", "suggestionsCount", "requestID"]
        for (kind, allowed) in CompanionPolicy.eventFields {
            var fields: [String: Any] = [:]
            for key in allowed.union(textKeys) { fields[key] = "x" }
            let sent = CompanionPolicy.payload(kind: kind, fields: fields, enabled: true)
            check(sent.map { Set($0.keys) } == allowed.union(["kind", "v"]) && allowed.isDisjoint(with: textKeys), "知らせ「\(kind)」の項目は一覧だけ")
            check(CompanionPolicy.payload(kind: kind, fields: fields, enabled: false) == nil, "OFF では「\(kind)」を送らない")
        }
        check(Set(CompanionPolicy.eventFields.keys) == ["lifecycle", "secure", "session", "mode", "caret", "rhythm", "zenzai_inferring", "health_reply"], "送る知らせは 8 種類")

        // 設定: 既定 OFF。壊れている・型が違うときも OFF。保存すると 0600 で、読み直すと同じ
        for text in ["", "{", "[]", "{}", "{\"enabled\":\"true\"}", "{\"enabled\":1}", "{\"enabled\":false}"] {
            check(!CompanionSettings(data: Data(text.utf8)).enabled, "companion.json が「\(text)」なら OFF")
        }
        check(!CompanionSettings(data: nil).enabled && CompanionSettings(data: Data("{\"enabled\":true}".utf8)).enabled, "無ければ OFF、true なら ON")
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("meltype-self-test-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let file = folder.appendingPathComponent("companion.json")
        check(!CompanionSettings.load(from: file).enabled, "ファイルが無ければ OFF")
        check(CompanionSettings(enabled: true).save(to: file) && CompanionSettings.load(from: file).enabled, "ON を保存して読み直す")
        let mode = (try? FileManager.default.attributesOfItem(atPath: file.path))?[.posixPermissions] as? Int
        check(mode == 0o600, "companion.json は 0600")
        check(CompanionSettings(enabled: false).save(to: file) && !CompanionSettings.load(from: file).enabled, "OFF を保存して読み直す")
        check(!CompanionSettings(enabled: true).save(to: file.appendingPathComponent("x/companion.json")), "保存できなければ false")

        // CompanionPresence: ping・TTL・終了で消える・数の上限
        var p = CompanionPresence()
        check(!p.isAlive(now: t0), "初めは相手がいない")
        p.receivePing(pid: 0, now: t0)
        check(!p.isAlive(now: t0), "pid 0 は受けない")
        p.receivePing(pid: 1234, now: t0)
        check(p.isAlive(now: t0.addingTimeInterval(44)) && !p.isAlive(now: t0.addingTimeInterval(45)), "45 秒で相手がいないとみなす")
        p.prune(now: t0.addingTimeInterval(46))
        check(p.lastPing.isEmpty, "期限切れを掃除する")
        for pid in 1...40 { p.receivePing(pid: Int32(pid), now: t0) }
        check(p.lastPing.count == CompanionPresence.maxPeers, "相手の数に上限がある")
        p.removeAll()
        p.receivePing(pid: 9999, now: t0); p.remove(pid: 9999)
        check(!p.isAlive(now: t0), "終わった相手は消える")

        // パスワード欄の知らせは 1 回だけ。返事は 1 秒に 1 回まで
        var notice = SecureInputNotice()
        check((1...20).filter { _ in notice.shouldReport(secure: true) }.count == 1, "パスワード欄で 20 回打っても、知らせは 1 回")
        check(!notice.shouldReport(secure: false) && notice.shouldReport(secure: true), "出てから入り直すと、また 1 回")
        var limiter = ReplyLimiter()
        check((0..<100).filter { limiter.allow(now: t0.addingTimeInterval(Double($0) * 0.01)) }.count == 1 && limiter.allow(now: t0.addingTimeInterval(1.1)), "1 秒に 100 回聞かれても、返事は 1 回")

        // WritingRhythmTracker: 文字内容を保持せず回数・文字数で flowing/paused 判定
        var rh = WritingRhythmTracker()
        let r1 = rh.recordCommit(chars: 4, now: t0)
        check(r1.state == .idle, "1 回目 4 文字はまだ idle")
        let r2 = rh.recordCommit(chars: 10, now: t0.addingTimeInterval(2))
        check(r2.state == .flowing && r2.changed, "12 文字以上で flowing へ遷移")
        let r3 = rh.tick(now: t0.addingTimeInterval(7))
        check(r3.state == .flowing, "12 秒窓の合計が 12 文字以上の間は flowing")
        let r4 = rh.tick(now: t0.addingTimeInterval(15))
        check(r4.state == .paused && r4.changed, "窓外に出て 4 秒以上経過で paused へ遷移")

        // CompanionBridgeLogic
        check(CompanionBridgeLogic.encodeRect(NSRect(x: 10, y: 20, width: 1, height: 18)) == [10, 20, 1, 18], "矩形のエンコード")
        check(CompanionBridgeLogic.encodeRect(NSRect(x: CGFloat.nan, y: 0, width: 10, height: 10)) == nil && CompanionBridgeLogic.encodeRect(.zero) == nil, "不正・空矩形は nil")
        check(CompanionBridgeLogic.effectiveModeName(appKind: .code, currentMode: "roman", kanaInput: false, romanModeID: "roman") == "codeAutoRoman"
              && CompanionBridgeLogic.effectiveModeName(appKind: .disabled, currentMode: "jp", kanaInput: false, romanModeID: "roman") == "disabled"
              && CompanionBridgeLogic.effectiveModeName(appKind: .general, currentMode: "jp", kanaInput: true, romanModeID: "roman") == "kana",
              "実効モード名の分類")

        // 要件 159 (P4・P6): 導入元の判別 (Homebrew / 通常 / 外部) と更新ダイアログ文面・パーサー
        let home = "/home/tester"  // 架空の場所。/Users/ で始めると、公開前の検査 (check-release.py) がビルド時のパスと間違える
        let inMethods = "\(home)/Library/Input Methods/Meltype.app"
        check(InstallOrigin.detect(bundlePath: inMethods, resolvedBundlePath: inMethods, resolvedExpectedPath: inMethods, hasCaskEntries: { _ in false }) == .inPlace,
              "Caskroom が無ければ通常導入 (.inPlace)")
        check(InstallOrigin.detect(bundlePath: inMethods, resolvedBundlePath: inMethods, resolvedExpectedPath: inMethods, hasCaskEntries: { $0 == "/opt/homebrew/Caskroom/meltype-for-mac" }) == .homebrew,
              "Apple Silicon の Caskroom に中身があれば Homebrew")
        check(InstallOrigin.detect(bundlePath: inMethods, resolvedBundlePath: inMethods, resolvedExpectedPath: inMethods, hasCaskEntries: { $0 == "/usr/local/Caskroom/meltype-for-mac" }) == .homebrew,
              "Intel の Caskroom に中身があれば Homebrew")
        check(InstallOrigin.detect(bundlePath: inMethods, resolvedBundlePath: "/opt/homebrew/Caskroom/meltype-for-mac/1.5.0/Meltype-mac/Meltype.app", resolvedExpectedPath: inMethods, hasCaskEntries: { _ in false }) == .homebrew,
              "シンボリックリンク先が Caskroom なら Homebrew")
        check(InstallOrigin.detect(bundlePath: inMethods, resolvedBundlePath: "/tmp/build/Meltype.app", resolvedExpectedPath: inMethods, hasCaskEntries: { _ in false }) == .external,
              "Input Methods から外部ビルドへのシンボリックリンクは .external")
        check(InstallOrigin.detect(bundlePath: "/tmp/build/Meltype.app", resolvedBundlePath: "/tmp/build/Meltype.app", resolvedExpectedPath: inMethods, hasCaskEntries: { _ in true }) == .external,
              "Input Methods 外の開発ビルドは Caskroom があっても .external")

        // hasInstalledCaskDirectory: 空・.DS_Store・.metadata・通常ファイルは false、バージョンディレクトリのみ true
        let caskTmp = folder.appendingPathComponent("caskroom", isDirectory: true)
        let fm = FileManager.default
        try? fm.createDirectory(at: caskTmp, withIntermediateDirectories: true)
        check(!InstallOrigin.hasInstalledCaskDirectory(at: caskTmp.path), "空 Caskroom は Homebrew 扱いしない")
        fm.createFile(atPath: caskTmp.appendingPathComponent(".DS_Store").path, contents: Data())
        try? fm.createDirectory(at: caskTmp.appendingPathComponent(".metadata"), withIntermediateDirectories: true)
        fm.createFile(atPath: caskTmp.appendingPathComponent("README.txt").path, contents: Data())
        check(!InstallOrigin.hasInstalledCaskDirectory(at: caskTmp.path), ".DS_Store・.metadata・通常ファイルのみは Homebrew 扱いしない")
        try? fm.createDirectory(at: caskTmp.appendingPathComponent("1.5.0"), withIntermediateDirectories: true)
        check(InstallOrigin.hasInstalledCaskDirectory(at: caskTmp.path), "バージョンディレクトリがあれば Homebrew")

        // NativeCore.parseUpdateOffer: 5 行互換・6 行以上要約・5 行未満拒否
        let validSha = String(repeating: "a", count: 64)
        let dlUrl = "https://github.com/whitewater-png/Meltype-for-Mac/releases/download/v1.6.0-mac/Meltype-mac-1.6.0.zip"
        let relUrl = "https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/v1.6.0-mac"
        let parsed5 = NativeCore.parseUpdateOffer("1.6.0\n\(dlUrl)\n\(validSha)\n1024\n\(relUrl)")
        check(parsed5?.version == "1.6.0" && parsed5?.summary == "", "5 行互換パース")
        let parsed7 = NativeCore.parseUpdateOffer("1.6.0\n\(dlUrl)\n\(validSha)\n1024\n\(relUrl)\n・変更1\n・変更2")
        check(parsed7?.summary == "・変更1\n・変更2", "6 行目以降の複数行要約を復元")
        check(NativeCore.parseUpdateOffer("1.6.0\n\(dlUrl)\n\(validSha)\n1024") == nil, "5 行未満は nil")
        check(NativeCore.parseUpdateOffer("1.6.0\n\(dlUrl)\n\(validSha)\nnotanumber\n\(relUrl)") == nil, "不正サイズは nil")

        let sampleOffer = UpdateOffer(
            version: "1.6.0",
            downloadUrl: URL(string: dlUrl)!,
            sha256: validSha,
            size: 1024,
            releaseUrl: URL(string: relUrl)!,
            summary: "・Zenzai を GPU で高速化\n・辞書管理を改善"
        )
        let pInPlace = UpdatePrompt.build(offer: sampleOffer, currentVersion: "1.5.0", origin: .inPlace)
        check(pInPlace.allowsInPlaceUpdate && pInPlace.buttons == ["あとで", "詳細", "更新する"] && pInPlace.defaultButton == "更新する",
              "通常導入は更新するボタンあり")
        check(pInPlace.text.contains("主な変更点:\n・Zenzai を GPU で高速化"), "要約が本文に含まれる")
        check(!UpdatePrompt.notificationBody(origin: .inPlace).contains("brew upgrade"), "通常導入の通知文には brew コマンドを入れない")
        check(!UpdatePrompt.notificationBody(origin: .external).contains("brew upgrade"), "外部導入の通知文には brew コマンドを入れない")

        let pBrew = UpdatePrompt.build(offer: sampleOffer, currentVersion: "1.5.0", origin: .homebrew)
        check(!pBrew.allowsInPlaceUpdate && pBrew.buttons == ["あとで", "詳細"] && pBrew.defaultButton == "詳細",
              "Homebrew 導入は更新するボタンを出さない")
        check(pBrew.text.contains("brew upgrade --cask meltype-for-mac") && pBrew.text.contains("主な変更点:"),
              "Homebrew 導入は brew upgrade と要約を案内する")
        check(UpdatePrompt.notificationBody(origin: .homebrew).contains("brew upgrade --cask meltype-for-mac"),
              "Homebrew 通知文にも brew コマンドが入る")

        let noNotesOffer = UpdateOffer(
            version: "1.6.0",
            downloadUrl: sampleOffer.downloadUrl,
            sha256: sampleOffer.sha256,
            size: 1024,
            releaseUrl: sampleOffer.releaseUrl,
            summary: ""
        )
        let pNoNotes = UpdatePrompt.build(offer: noNotesOffer, currentVersion: "1.5.0", origin: .external)
        check(!pNoNotes.allowsInPlaceUpdate && !pNoNotes.text.contains("主な変更点:"), "要約が空なら見出しを出さない")
        check(UpdatePrompt.sanitizeSummary("ab\u{0007}c\u{202E}d\u{2028}e\n次の行") == "abcde\n次の行", "Swift 側でも制御文字・Bidi・行区切りを除去する")
        let clippedChars = UpdatePrompt.sanitizeSummary(String(repeating: "あ", count: 700))
        check(clippedChars.count <= 600 && clippedChars.hasSuffix("…"), "Swift 側でも 600 文字以内に収め … を付ける")
        let clippedLines = UpdatePrompt.sanitizeSummary((1...15).map { "行\($0)" }.joined(separator: "\n"))
        check(clippedLines.split(separator: "\n").count <= 10 && clippedLines.hasSuffix("…"), "Swift 側でも 10 行以内に収め … を付ける")

        // 要件 160 (Q2): BenchStats・BenchReport JSON
        check(BenchStats.percentile(sorted: [], p: 0.5) == 0, "空配列のパーセンタイルは 0")
        check(BenchStats.percentile(sorted: [10], p: 0.95) == 10, "1 要素のパーセンタイルはその値")
        check(BenchStats.percentile(sorted: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], p: 0.50) == 5
              && BenchStats.percentile(sorted: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], p: 0.95) == 10
              && BenchStats.percentile(sorted: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], p: 0.0) == 1
              && BenchStats.percentile(sorted: [1, 2, 3], p: -0.5) == 1
              && BenchStats.percentile(sorted: [1, 2, 3], p: 1.5) == 3
              && BenchStats.percentile(sorted: [1, 2, 3], p: .nan) == 0
              && BenchStats.percentile(sorted: [1, 2, 3], p: .infinity) == 0,
              "nearest-rank パーセンタイル計算と境界・非有限値ガード")
        let s = BenchStats.summarize([3.0, 1.0, .nan, 2.0, .infinity, 4.0])
        check(s.mean == 2.5 && s.p50 == 2.0 && s.max == 4.0 && s.total == 10.0, "summarize の集計と非有限値除外")
        let sEmpty = BenchStats.summarize([.nan, .infinity])
        check(sEmpty.mean == 0 && sEmpty.total == 0, "有効値が無い summarize は 0")
        check(BenchStats.parseJsonOption([]) == .text, "引数なしは .text")
        check(BenchStats.parseJsonOption(["--json"]) == .jsonStdout, "--json のみは .jsonStdout")
        check(BenchStats.parseJsonOption(["--json", "/tmp/out.json"]) == .jsonFile("/tmp/out.json"), "--json <path> は .jsonFile")
        check(BenchStats.parseJsonOption(["--json=/tmp/out.json"]) == .jsonFile("/tmp/out.json"), "--json=<path> も .jsonFile")
        if case .invalid = BenchStats.parseJsonOption(["--json", ""]) { check(true, "空パスは invalid") } else { check(false, "空パスは invalid") }
        if case .invalid = BenchStats.parseJsonOption(["--json="]) { check(true, "--json= の空パスは invalid") } else { check(false, "--json= の空パスは invalid") }
        if case .invalid = BenchStats.parseJsonOption(["--json", "--other"]) { check(true, "次がフラグなら invalid") } else { check(false, "次がフラグなら invalid") }
        if case .invalid = BenchStats.parseJsonOption(["--jsno"]) { check(true, "未知フラグは invalid") } else { check(false, "未知フラグは invalid") }
        if case .invalid = BenchStats.parseJsonOption(["--json", "a", "b"]) { check(true, "余剰引数は invalid") } else { check(false, "余剰引数は invalid") }
        let sampleReport = BenchReport(
            schemaVersion: 1,
            converterInitMs: 12.5,
            coldFirstKeyMs: 45.0,
            perKey: [BenchReport.PerKeyEntry(chars: 100, mode: "new", meanMs: 2.1, p50Ms: 1.9, p95Ms: 4.5, maxMs: 8.2, totalMs: 210.0)],
            paths: BenchReport.PathStats(allFreshMs: 5.0, changedMs: 2.0, noChangeMs: 1.0, samples: 20),
            correctness: BenchReport.CorrectnessStats(passed: true, conversionMismatches: 0)
        )
        let encodedReport = sampleReport.encodedJson()
        let decodedReport = encodedReport.flatMap { try? JSONDecoder().decode(BenchReport.self, from: Data($0.utf8)) }
        check(decodedReport == sampleReport, "BenchReport の JSON 往復一致")

        // 要件 161 (U4・U14・K80): 意味パネルの即表示デバウンスと注釈 (view.notes) 結合・デコード互換
        check(AnnotationContent.showDelay > 0 && AnnotationContent.showDelay <= 0.2, "極小デバウンス (0 < showDelay <= 0.2s)")
        check(AnnotationContent.selectedNote(notes: nil, selectedIndex: 0) == nil, "notes が nil なら nil")
        check(AnnotationContent.selectedNote(notes: ["英訳", nil, "  "], selectedIndex: 0) == "英訳", "選択位置の注釈を返す")
        check(AnnotationContent.selectedNote(notes: ["英訳", nil, "  "], selectedIndex: 1) == nil, "注釈が nil の位置は nil")
        check(AnnotationContent.selectedNote(notes: ["英訳", nil, "  "], selectedIndex: 2) == nil, "空白だけの注釈は nil")
        check(AnnotationContent.selectedNote(notes: ["英訳"], selectedIndex: 5) == nil, "範囲外の index は nil")
        check(AnnotationContent.selectedNote(notes: ["英訳"], selectedIndex: -1) == nil, "負の index は nil")
        check(AnnotationContent.compose(note: nil, meaning: nil) == nil, "両方空なら nil")
        check(AnnotationContent.compose(note: "全角", meaning: nil) == "全角", "注釈のみ")
        check(AnnotationContent.compose(note: nil, meaning: "川を渡る構造物") == "川を渡る構造物", "意味のみ")
        check(AnnotationContent.compose(note: "英訳", meaning: "複雑な") == "英訳\n複雑な", "注釈と意味を 2 行に結合")
        check(AnnotationContent.compose(note: "英訳", meaning: "英訳") == "英訳", "完全一致の重複は 1 つにまとめる")
        check(AnnotationContent.compose(note: "英訳", meaning: "英訳: complex") == "英訳: complex", "先頭一致の重複も 1 つにまとめる")
        check(AnnotationContent.compose(note: "英訳", meaning: "英訳：complex") == "英訳：complex", "全角コロン先頭一致の重複もまとめる")
        check(AnnotationContent.cacheKey(selectedIndex: 0, note: nil, meaning: nil, dictionaryWord: nil) == nil, "表示内容無しなら key は nil")
        let keyA = AnnotationContent.cacheKey(selectedIndex: 0, note: "英訳", meaning: nil, dictionaryWord: "bridge")
        let keyB = AnnotationContent.cacheKey(selectedIndex: 0, note: nil, meaning: nil, dictionaryWord: "bridge")
        let keyC = AnnotationContent.cacheKey(selectedIndex: 0, note: "a|m:b", meaning: nil, dictionaryWord: nil)
        let keyD = AnnotationContent.cacheKey(selectedIndex: 0, note: "a", meaning: "b", dictionaryWord: nil)
        check(keyA != nil && keyB != nil && keyA != keyB && keyC != keyD, "CacheKey が note の有無・区切り記号で衝突しない")
        let jsonWithNotes = #"{"text":"橋","converting":true,"selectedIndex":1,"selectedClause":0,"hint":"","candidates":["橋","bridge"],"clauses":["橋"],"meaning":null,"predictions":[],"selectedPrediction":-1,"notes":[null,"英訳"]}"#
        let viewWithNotes = try? JSONDecoder().decode(CompositionView.self, from: Data(jsonWithNotes.utf8))
        check(viewWithNotes != nil && AnnotationContent.selectedNote(in: viewWithNotes!) == "英訳", "notes 付き JSON をデコードして注釈を取れる")
        let jsonWithoutNotes = #"{"text":"橋","converting":true,"selectedIndex":0,"selectedClause":0,"hint":"","candidates":["橋"],"clauses":["橋"],"meaning":"川を渡る","predictions":[],"selectedPrediction":-1}"#
        check(viewWithNotes?.meanings == nil, "meanings の無い JSON (設定「候補の意味を表示」が OFF・古い本体) は nil")
        let jsonWithMeanings = jsonWithNotes.replacingOccurrences(of: "\"notes\":", with: "\"meanings\":[null,\"① い\\n② ろ\"],\"notes\":")
        let viewWithMeanings = try? JSONDecoder().decode(CompositionView.self, from: Data(jsonWithMeanings.utf8))
        check(viewWithMeanings?.meanings == [nil, "① い\n② ろ"], "meanings を、意味の無い候補は nil、改行は改行のまま読む")
        let viewWithoutNotes = try? JSONDecoder().decode(CompositionView.self, from: Data(jsonWithoutNotes.utf8))
        check(viewWithoutNotes != nil && viewWithoutNotes?.notes == nil && AnnotationContent.selectedNote(in: viewWithoutNotes!) == nil, "notes なしの旧 JSON も後方互換で読める")
    }
}
