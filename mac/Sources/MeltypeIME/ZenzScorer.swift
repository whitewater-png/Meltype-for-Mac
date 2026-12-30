// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation
import ZenzBackend

/// Zenzai のモデルに「この文脈・この読みで、この表記がどれくらい自然か」を尋ねる (要件 194)。
/// azooKey は点数を公開していないので、同じ推論ライブラリー (ZenzBackend) を直接呼ぶ。モデルのファイルは mmap で読むので、重みの実体は azooKey と共有される。
/// 覚えた変換とエンジンの答えが食い違ったときだけ使う。
final class ZenzScorer {
    private let api: azk_neural_api_v1
    private let model: OpaquePointer
    private let context: OpaquePointer
    private let vocabulary: Int
    private var decoded: [Int32] = []

    init?(weight: URL) {
        // GPU 版か CPU 版かは、azooKey の trait と同じ分け方にする (Package.swift)
        #if arch(x86_64)
        let cpuOnly = true
        #else
        let cpuOnly = false
        #endif
        let threads = Int32(max(1, min(8, ProcessInfo.processInfo.activeProcessorCount - 2)))
        guard let entry = azk_neural_backend_v1(), entry.pointee.size == MemoryLayout<azk_neural_api_v1>.size else { return nil }
        api = entry.pointee
        guard let model = api.load_model(weight.path, cpuOnly) else { return nil }
        guard let context = api.create_context(model, threads, false, cpuOnly) else { api.free_model(model); return nil }
        self.model = model
        self.context = context
        vocabulary = Int(api.vocab_size(model))
    }

    deinit {
        api.free_context(context)
        api.free_model(model)
    }

    /// 対数確率 (文の終わりまで)。測れなければ nil。
    func score(context left: String, reading: String, text: String) -> Double? {
        let katakana = reading.applyingTransform(.hiraganaToKatakana, reverse: false) ?? reading
        let prompt = tokens((left.isEmpty ? "" : "\u{EE02}" + left) + "\u{EE00}" + katakana + "\u{EE01}", start: true)
        let all = prompt + tokens(text, start: false)
        guard prompt.count > 1, all.count > prompt.count, all.count < 500 else { return nil }
        let first = prompt.count - 1
        let shared = min(zip(decoded, all).prefix { $0 == $1 }.count, first)
        decoded = []
        _ = api.remove_sequence(context, 0, Int32(shared), -1)
        let rest = Array(all[shared...])
        guard api.decode(context, rest, Int32(rest.count), Int32(shared), 0, Int32(first - shared)) == 0, let logits = api.logits(context) else { return nil }
        decoded = all
        var sum = 0.0
        for (row, token) in (all[(first + 1)...] + [api.eos(model)]).enumerated() {
            let line = UnsafeBufferPointer(start: logits + row * vocabulary, count: vocabulary)
            let top = line.max() ?? 0
            var total: Float = 0
            for value in line { total += expf(value - top) }
            sum += Double(line[Int(token)] - top - logf(total))
        }
        return sum
    }

    private func tokens(_ text: String, start: Bool) -> [Int32] {
        let text = text.replacingOccurrences(of: " ", with: "\u{3000}").replacingOccurrences(of: "\n", with: "")
        let bytes = Int32(text.utf8.count)
        var buffer = [Int32](repeating: 0, count: Int(bytes) + 1)
        let count = api.tokenize(model, text, bytes, &buffer, bytes + 1, start)
        return count > 0 ? Array(buffer.prefix(Int(count))) : []
    }
}
