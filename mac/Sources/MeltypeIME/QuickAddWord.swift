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

    /// ダイアログの読みの既定値。本体が渡す「打っていた読み」(`viewReading`) があればそれ (変換中も、打った読みそのもの)。
    /// 無い (古い本体・取れなかった) ときだけ、変換前でひらがなだけならその文字、そうでなければ `estimate`
    /// (CFStringTokenizer の推定。同音異義語で外れうる) に頼り、得られなければ空。どれもダイアログで直せる。
    static func defaultReading(viewReading: String?, viewText: String, converting: Bool, estimate: (String) -> String?) -> String {
        if let viewReading {
            let reading = viewReading.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping
            if !reading.isEmpty { return reading }
        }
        let text = viewText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return "" }
        if !converting, isHiragana(text) { return text }
        // CFStringTransform の結果は濁点が分かれた形 (こ + U+3099) で返ることがある (実機で確かめた)。登録の検証は 1 文字のひらがなだけを通すので、合成した形にそろえる。
        return estimate(text).map { $0.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping } ?? ""
    }

    /// ダイアログの語の既定値: 変換ボックスに見えている文字 (変換中なら変換後の文字)。長すぎる・改行を含むときは空 (登録の上限に合わせる)。
    static func defaultWord(viewText: String, maxLength: Int) -> String {
        let text = viewText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard text.count <= maxLength, !text.contains(where: { $0.isNewline }) else { return "" }
        return text
    }

    /// ダイアログ (osascript) から返った文字を、合成した形 (NFC) にそろえる。前後の空白は取る。
    static func normalized(_ text: String) -> String {
        text.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping
    }

    /// 登録できたことを知らせる 1 行。長い語は途中で切る。
    static func registeredMessage(word: String) -> String {
        let limit = 20
        return "「\(word.count > limit ? word.prefix(limit) + "…" : word[...])」をユーザー辞書に登録しました"
    }

    static func isHiragana(_ text: String) -> Bool {
        !text.isEmpty && text.unicodeScalars.allSatisfy { (0x3041...0x3096).contains($0.value) || $0.value == 0x30FC }
    }
}
