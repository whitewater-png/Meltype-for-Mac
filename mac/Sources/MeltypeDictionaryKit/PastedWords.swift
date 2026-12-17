// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// ユーザー辞書の一覧への貼り付け (⌘V) と、ファイルのドロップの決まり (要件 100 D5)。画面 (AppKit) から切り離して、--self-test で確かめる。
/// 貼り付けた文字は「読み<Tab>語[<Tab>品詞…]」の行として読み、まとめて登録する (本体の addMany。登録済み・登録できない語は本体が飛ばす)。
/// 行の決まりは、ファイルの取り込み (C# の UserDictionaryFile.Parse) にそろえる: ! と # で始まる行・空の行は飛ばし、欄が 2 つ未満・読みか語が空の行は数えて飛ばす。
public enum PastedWords {
    /// 貼り付けで受ける最大の大きさ (UTF-8 のバイト数)。ファイルの取り込みの上限 (C# の DictionaryManagement.MaxImportBytes) と同じ 20 MB。
    public static let maxBytes = 20 * 1024 * 1024

    /// 貼り付けた文字を読んだ結果。skippedLines は「読み<Tab>語」の形でないため飛ばした行の数 (! と # の行・空の行は数えない)。
    public struct Parsed: Equatable {
        public let keys: [WordKey]
        public let skippedLines: Int

        public init(keys: [WordKey], skippedLines: Int) {
            self.keys = keys
            self.skippedLines = skippedLines
        }
    }

    /// 大きすぎて受けないか。
    public static func isTooLarge(_ text: String) -> Bool { text.utf8.count > maxBytes }

    /// 貼り付けた文字 → 登録する語。改行は LF・CRLF・CR のどれでもよい (表計算ソフトのコピー・古い形式のファイル)。
    /// 読み・語の前後の空白は除く。読みのカタカナ→ひらがな・読みの文字の検めは本体の addMany に任せる (取り込みと同じ決まりにするため)。
    /// 制御文字 (NUL など) を含む行は飛ばす (本体へ渡す文字列は C の文字列なので、NUL から後ろが黙って切れてしまうため)。
    public static func parse(_ text: String) -> Parsed {
        var keys: [WordKey] = []
        var skipped = 0
        // 先頭の BOM (U+FEFF) は落とす (BOM 付きで保存したファイルの中身をコピーすると付いてくる。残すと 1 行目の読みに入り、空白として除かれない)
        var text = text
        if text.unicodeScalars.first == "\u{FEFF}" { text = String(text.unicodeScalars.dropFirst()) }
        // Character の "\r\n" も isNewline なので、CRLF は 1 つの区切りになる
        for line in text.split(omittingEmptySubsequences: false, whereSeparator: { $0.isNewline }) {
            if line.allSatisfy({ $0.isWhitespace }) { continue }
            if line.first == "!" || line.first == "#" { continue }
            let fields = line.split(separator: "\t", omittingEmptySubsequences: false)
            guard fields.count >= 2 else {
                skipped += 1
                continue
            }
            let reading = fields[0].trimmingCharacters(in: .whitespaces)
            let word = fields[1].trimmingCharacters(in: .whitespaces)
            guard !reading.isEmpty, !word.isEmpty, !hasControl(reading), !hasControl(word) else {
                skipped += 1
                continue
            }
            keys.append(WordKey(reading: reading, word: word))
        }
        return Parsed(keys: keys, skippedLines: skipped)
    }

    private static func hasControl(_ text: String) -> Bool {
        text.unicodeScalars.contains { $0.properties.generalCategory == .control }
    }

    /// 貼り付けた後に状態の行へ出す文。added は本体が新しく登録した語の数。
    public static func summary(_ parsed: Parsed, added: Int) -> String {
        let notAdded = parsed.keys.count - added
        var message: String
        if parsed.keys.isEmpty {
            message = "貼り付けられる行がありません。「読み [タブ] 単語」の形の行をコピーしてから貼り付けてください (表計算ソフトの 2 列をそのままコピーできます)"
        } else if added == 0 {
            message = "貼り付けた \(parsed.keys.count) 語は、どれも登録済みか、登録できない語 (読みがかなでない・短すぎるなど) でした"
        } else {
            message = "\(added) 語を貼り付けて登録しました"
            if notAdded > 0 { message += "。\(notAdded) 語は登録済みか、登録できない語 (読みがかなでない・短すぎるなど) のため飛ばしました" }
        }
        if parsed.skippedLines > 0 && !parsed.keys.isEmpty { message += "。\(parsed.skippedLines) 行は「読み [タブ] 単語」の形でないため飛ばしました" }
        if added > 0 { message += " (⌘Z で元に戻せます)" }
        return message
    }

    /// 一覧に落としたファイルのうち、取り込むもの。.txt (大文字・小文字は問わない) のファイルがちょうど 1 つのときだけ、その URL。
    /// 2 つ以上・.txt でない・ファイルの URL でない・フォルダー (名前が .txt でも。URL が / で終わる) のときは nil (受けない)。
    public static func importableFile(_ urls: [URL]) -> URL? {
        guard urls.count == 1, let url = urls.first, url.isFileURL, !url.hasDirectoryPath, url.pathExtension.lowercased() == "txt" else { return nil }
        return url
    }
}
