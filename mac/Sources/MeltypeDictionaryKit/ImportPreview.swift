// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// ユーザー辞書の取り込む前の確認の結果 (要件 113。本体の meltype_userdict_import_preview の JSON)。
/// 数え方は本体 (C# の UserDictionaryFile.Preview。取り込みと同じ規則) が決め、ここは読んでシートの文にするだけ。
/// newWords・skippedLines は先頭の数行だけ (数は newCount・skippedCount)。line は 1 始まりの行番号。
public struct ImportPreview: Hashable, Decodable {
    public struct NewWord: Hashable, Decodable {
        public let line: Int
        public let reading: String
        public let word: String
    }

    public struct SkippedLine: Hashable, Decodable {
        public let line: Int
        /// 飛ばす理由 (本体の文のまま。登録の検めで飛ばす行は、登録のシートと同じ文)。
        public let reason: String
        /// 行の中身の先頭 (本体がタブを ⇥ に、制御文字・書式文字を U+FFFD にしたもの)。
        public let text: String
    }

    public let newCount: Int
    public let existingCount: Int
    public let skippedCount: Int
    public let encoding: String
    public let newWords: [NewWord]
    public let skippedLines: [SkippedLine]

    enum CodingKeys: String, CodingKey {
        case newCount = "new"
        case existingCount = "existing"
        case skippedCount = "skipped"
        case encoding
        case newWords
        case skippedLines
    }

    /// 本体の JSON を読む。壊れている・数が負・先頭の行が数より多いときは nil。
    public static func parse(_ json: String) -> ImportPreview? {
        guard let preview = try? JSONDecoder().decode(ImportPreview.self, from: Data(json.utf8)) else { return nil }
        let countsOK = preview.newCount >= 0 && preview.existingCount >= 0 && preview.skippedCount >= 0
        let samplesOK = preview.newWords.count <= preview.newCount && preview.skippedLines.count <= preview.skippedCount
        return countsOK && samplesOK ? preview : nil
    }

    /// 取り込める語があるか (無ければ、シートは「閉じる」だけ)。
    public var canImport: Bool { newCount > 0 }

    /// シートの見出し。
    public func title(fileName: String) -> String {
        canImport ? "「\(fileName)」から \(newCount) 語を取り込みますか？" : "「\(fileName)」には、新しく入る語がありません"
    }

    /// macOS のテキスト置換の plist か (本体の UserDictionaryFile が文字コードの欄に「(macOS のテキスト置換)」を添える)。
    public var isTextSubstitution: Bool { encoding.contains("テキスト置換") }

    /// シートの説明 (数と文字コード、押したら何が起きるか)。
    public var summary: String {
        var lines = ["新しく入る語: \(newCount)"]
        if existingCount > 0 { lines.append("すでに登録済みの語: \(existingCount)") }
        if skippedCount > 0 { lines.append("飛ばす行: \(skippedCount)") }
        lines.append("文字コード: \(encoding)")
        lines.append("")
        if canImport {
            lines.append("「取り込む」を押すまで、ユーザー辞書は変わりません。取り込んだ後も「編集」→「取り消す」(⌘Z) で、取り込んだ語をまとめて消せます。")
        } else {
            lines.append("ユーザー辞書は変えていません。")
        }
        // 飛ばす行が多いときは、文字コード・形式の間違いのことがある。
        // テキスト置換の plist は、英字の置換 (omw → On my way! など) を飛ばすのがふつうなので、形の注意の代わりに取り込む決まりを書く
        if skippedCount > 0 && skippedCount >= newCount {
            if isTextSubstitution {
                lines.append("テキスト置換は、入力 (読み) がひらがなの置換だけを取り込みます (英字の置換などは飛ばします)。")
            } else {
                lines.append("飛ばす行が多いときは、ファイルの文字コード (UTF-8 か UTF-16) と形 (1 行に「読み」タブ「単語」) を確かめてください。")
            }
        }
        return lines.joined(separator: "\n")
    }

    /// シートの下に出す、新しく入る語と飛ばす行の先頭 (行番号つき)。どちらも無ければ空。
    public var details: String {
        var sections: [String] = []
        if !newWords.isEmpty {
            var lines = ["新しく入る語 (先頭の \(newWords.count) 語):"]
            lines += newWords.map { "・\($0.line) 行目: \($0.reading) → \($0.word)" }
            if newCount > newWords.count { lines.append("…ほか \(newCount - newWords.count) 語") }
            sections.append(lines.joined(separator: "\n"))
        }
        if !skippedLines.isEmpty {
            var lines = ["飛ばす行 (先頭の \(skippedLines.count) 行):"]
            for skipped in skippedLines {
                let shown = skipped.text.trimmingCharacters(in: .whitespaces)
                lines.append("・\(skipped.line) 行目: \(skipped.reason)" + (shown.isEmpty ? "" : "「\(skipped.text)」"))
            }
            if skippedCount > skippedLines.count { lines.append("…ほか \(skippedCount - skippedLines.count) 行") }
            sections.append(lines.joined(separator: "\n"))
        }
        return sections.joined(separator: "\n\n")
    }

    /// 取り込んだ後の知らせの文。取り込みの結果が確認と同じ数なら、確認と同じ言葉 (登録済み・飛ばした行) で書く。
    /// 確認の後に辞書やファイルが変わって数が違えば (IME の登録など)、取り込みの結果 (本体の数) をそのまま出し、違うことを書き添える。
    public func resultMessage(_ summary: ImportSummary?) -> String {
        guard let summary else { return "取り込みました。" }
        let sameTotal = summary.added + summary.duplicates + summary.skipped == newCount + existingCount + skippedCount
        guard summary.added == newCount, sameTotal else {
            return summary.message + "\n(確認した後に辞書かファイルが変わったため、確認のときの数と違います。)"
        }
        var lines = ["\(summary.added) 語を登録しました。"]
        if existingCount > 0 { lines.append("すでに登録済みの語: \(existingCount)") }
        if skippedCount > 0 { lines.append("飛ばした行: \(skippedCount)") }
        lines.append("文字コード: \(summary.encoding)")
        return lines.joined(separator: "\n")
    }
}
