// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon.HIToolbox

/// クイック語句登録 (要件 067): 変換ボックスが出ている間に Ctrl+Shift+A を押すと、打っていた読みを引き継いでユーザー辞書の登録ダイアログを開く。
/// ここは画面にも本体にも触れない純粋な関数だけ (`--self-test` で確かめる)。
enum QuickAddWord {
    /// 登録キーか。物理キーの A (`kVK_ANSI_A`。配列によらず同じ位置) と Control + Shift だけ。Option・Command・CapsLock 以外の修飾が付けば違う。
    /// 変換ボックスが無いときは、キーに触らずアプリに渡す (Ctrl+Shift+A をアプリが使えるようにするため)。
    static func isTrigger(keyCode: Int, flags: NSEvent.ModifierFlags, hasMarkedText: Bool) -> Bool {
        guard hasMarkedText, keyCode == kVK_ANSI_A else { return false }
        return flags.intersection([.control, .shift, .option, .command]) == [.control, .shift]
    }

    /// ダイアログの読みの既定値。変換前 (`converting == false`) は、変換ボックスの文字がひらがな (と ー) だけならそれ。
    /// そうでなければ (変換中・英字など) `estimate` (CFStringTokenizer の推定。同音異義語で外れうる) に頼り、得られなければ空。
    /// どれもダイアログで直せる。
    static func defaultReading(viewText: String, converting: Bool, estimate: (String) -> String?) -> String {
        let text = viewText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return "" }
        if !converting, isHiragana(text) { return text }
        // CFStringTransform の結果は濁点が分かれた形 (こ + U+3099) で返ることがある (実機で確かめた)。登録の検証は 1 文字のひらがなだけを通すので、合成した形にそろえる。
        return estimate(text).map { $0.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping } ?? ""
    }

    static func isHiragana(_ text: String) -> Bool {
        !text.isEmpty && text.unicodeScalars.allSatisfy { (0x3041...0x3096).contains($0.value) || $0.value == 0x30FC }
    }
}
