// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit

/// 自前のパネル (候補の一覧・格子・全文) の見た目 (要件 190)。色と形の値は、このファイルだけに置く。
/// classic: 今までの見た目。隠し設定 (MeltypeOwnCandidateList) が OFF のときの格子・全文は、いつもこちら。
/// ice: アイコンの氷の色。隠し設定が ON のとき。どちらで描くかは、InputController が出すたびに決めて渡す (窓の側では設定を読まない)。
/// 登録提案・「もしかして」・登録のヒントは、隠し設定に関わらず、いつも ice。
/// 見た目だけで、キーの処理・確定・学習には関わらない。
enum PanelLook: Equatable {
    case classic, ice

    private static let candidate13 = NSFont.systemFont(ofSize: 13)
    private static let candidate14 = NSFont.systemFont(ofSize: 14)
    private static let number10 = NSFont.monospacedDigitSystemFont(ofSize: 10, weight: .regular)
    private static let number11 = NSFont.monospacedDigitSystemFont(ofSize: 11, weight: .regular)

    /// 選択の角丸を、行・マスの内側へ縮める幅。
    static let rowMargin: CGFloat = 1

    /// 候補の字。
    var candidateFont: NSFont { self == .ice ? Self.candidate14 : Self.candidate13 }
    /// 番号と「7 / 24」の字 (数字の幅がそろう字)。
    var numberFont: NSFont { self == .ice ? Self.number11 : Self.number10 }
    /// 選択行のある窓 (一覧・格子) の丸み。ice では「窓の余白 4 + rowMargin 1 + 選択行の丸み 7」で、内と外の角の中心がそろう。
    var windowRadius: CGFloat { self == .ice ? 12 : 6 }
    /// 選択行・選んだマスの丸み。
    var rowRadius: CGFloat { self == .ice ? 7 : 4 }
    /// 格子の長い候補の全文のパネルの丸み。
    var tipRadius: CGFloat { self == .ice ? 8 : 4 }
    /// 格子の 1 マスの高さ。
    var gridCellHeight: CGFloat { self == .ice ? 28 : 22 }
    /// 格子の下の端の帯 (「7 / 24」) の高さ。
    var gridFooterHeight: CGFloat { self == .ice ? 16 : 14 }
}

/// sRGB の色 (0〜1)。読みやすさの計算 (WCAG の比) を、画面を使わずにできるようにする。
struct PanelColor: Equatable {
    var red: Double, green: Double, blue: Double
    var alpha: Double = 1

    init(red: Double, green: Double, blue: Double, alpha: Double = 1) {
        self.red = red
        self.green = green
        self.blue = blue
        self.alpha = alpha
    }

    init(_ hex: UInt32, alpha: Double = 1) {
        self.init(red: Double((hex >> 16) & 0xFF) / 255, green: Double((hex >> 8) & 0xFF) / 255, blue: Double(hex & 0xFF) / 255, alpha: alpha)
    }

    /// その見た目 (ライト・ダーク) で決まる色を読む。sRGB にできなければ nil。
    init?(_ color: NSColor, appearance: NSAppearance) {
        var resolved: NSColor?
        appearance.performAsCurrentDrawingAppearance { resolved = color.usingColorSpace(.sRGB) }
        guard let resolved else { return nil }
        self.init(red: Double(resolved.redComponent), green: Double(resolved.greenComponent), blue: Double(resolved.blueComponent),
                  alpha: Double(resolved.alphaComponent))
    }

    var nsColor: NSColor { NSColor(srgbRed: CGFloat(red), green: CGFloat(green), blue: CGFloat(blue), alpha: CGFloat(alpha)) }

    /// base (不透明) の上に重ねた色。
    func over(_ base: PanelColor) -> PanelColor { base.mixed(with: PanelColor(red: red, green: green, blue: blue), alpha) }

    /// amount (0〜1) だけ other に寄せた、不透明な色。
    func mixed(with other: PanelColor, _ amount: Double) -> PanelColor {
        PanelColor(red: red + (other.red - red) * amount, green: green + (other.green - green) * amount, blue: blue + (other.blue - blue) * amount)
    }

    private var luminance: Double {
        func linear(_ v: Double) -> Double { v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4) }
        return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue)
    }

    /// 明るさの差 (WCAG の比。1 なら同じ明るさ、白と黒で 21)。
    func contrast(_ other: PanelColor) -> Double {
        let a = luminance, b = other.luminance
        return (max(a, b) + 0.05) / (min(a, b) + 0.05)
    }
}

/// 「氷」の色の組 (要件 190 の「色」の表)。画面も設定も見ない純粋な計算で、`Meltype --self-test` で読みやすさを確かめる。
struct PanelPalette: Equatable {
    /// すりガラスの上に重ねる幕。うしろの書類の色を抑えて、字がどこでも読めるようにする。
    var veil: PanelColor
    var text: PanelColor
    /// 番号・意味・位置。
    var number: PanelColor
    /// 注釈 (英訳・半角・全角)。
    var note: PanelColor
    /// マウスを乗せた行に重ねる色。その行の番号と注釈は text の色にする。
    var hover: PanelColor
    /// 選択の面 (上から下へ)。
    var selectionTop: PanelColor
    var selectionBottom: PanelColor
    /// 選択のふち。
    var ring: PanelColor
    var ringWidth: Double
    var selectedText: PanelColor
    /// 選択行の番号・注釈。
    var selectedNumber: PanelColor
    /// 窓のふち。
    var edge: PanelColor
    var edgeWidth: Double
    /// 押せる字 (登録提案の 2 行目からの「登録」)。
    var action: PanelColor
    /// 強いボタン (登録提案のいちばん上の「登録」)。
    var strongFace: PanelColor
    var strongText: PanelColor
    var error: PanelColor

    /// 字と地の差・ふちと地の差の下限 (Apple の目安は、17pt までの字で 4.5)。
    static let minimumTextContrast = 4.5
    static let minimumRingContrast = 3.0

    /// accent: 利用者がシステム設定で選んだアクセントカラー。「マルチカラー」なら nil (氷の青)。
    static func ice(dark: Bool, increaseContrast: Bool, reduceTransparency: Bool, accent: PanelColor?) -> PanelPalette {
        let text = PanelColor(dark ? 0xEAF6FC : 0x0D2B3C)
        var palette = PanelPalette(
            veil: dark ? PanelColor(0x0E1B24, alpha: 0.84) : PanelColor(0xF3FAFD, alpha: 0.87),
            text: text,
            number: PanelColor(dark ? 0xA3C4D4 : 0x3F6072),
            note: PanelColor(dark ? 0x9FDCC6 : 0x24634F),
            hover: PanelColor(red: text.red, green: text.green, blue: text.blue, alpha: 0.08),
            selectionTop: PanelColor(dark ? 0x1E7099 : 0xDDF3FD),
            selectionBottom: PanelColor(dark ? 0x165F85 : 0xC6E8F9),
            ring: PanelColor(dark ? 0x5DB9E4 : 0x2180B2),
            ringWidth: 1,
            selectedText: PanelColor(dark ? 0xFFFFFF : 0x062A3E),
            selectedNumber: PanelColor(dark ? 0xD3EEFB : 0x1F5672),
            edge: dark ? PanelColor(0x93D4F3, alpha: 0.24) : PanelColor(0x186086, alpha: 0.20),
            edgeWidth: 0.5,
            action: PanelColor(dark ? 0x7CC8EC : 0x165C84),
            strongFace: PanelColor(0x1E7099),
            strongText: PanelColor(0xFFFFFF),
            error: PanelColor(dark ? 0xFFB4AB : 0xA8231B))
        if reduceTransparency || increaseContrast { palette.veil.alpha = 1 }
        if increaseContrast {
            palette.number = palette.text
            palette.note = palette.text
            palette.action = palette.text
            palette.selectedNumber = palette.selectedText
            palette.hover.alpha = 0.22
            palette.ringWidth = 2
            palette.edge = palette.text
            palette.edgeWidth = 1
        }
        if let accent { palette.use(accent: accent) }
        return palette
    }

    /// うしろの明るさ (0 = 真っ黒 〜 1 = 真っ白) に幕を重ねた地。
    func ground(behind gray: Double) -> PanelColor { veil.over(PanelColor(red: gray, green: gray, blue: gray)) }

    /// 登録提案のボタンの面と字 (要件 190 第 3 段)。面は幕の上に重ねる。強いボタンの色は、アクセントカラーでは変わらない。
    /// 強くないボタンの面は、押せる字との差が 4.5 を割らない薄さにする。押している間は、マウスを乗せた行と同じ面と字。
    func button(_ kind: PanelButtonKind, pressed: Bool) -> (face: PanelColor, text: PanelColor) {
        if kind == .strong { return (pressed ? strongFace.mixed(with: PanelColor(0x000000), 0.15) : strongFace, strongText) }
        if pressed { return (hover, text) }
        return (PanelColor(red: text.red, green: text.green, blue: text.blue, alpha: 0.05), kind == .action ? action : text)
    }

    /// 選択の面とふちだけを、利用者が選んだ色から作る。面は字が読めるまで幕の色に寄せ、ふちは地から見分けられるまで字の色に寄せる。
    private mutating func use(accent: PanelColor) {
        let opaque = PanelColor(red: accent.red, green: accent.green, blue: accent.blue)
        let paper = PanelColor(red: veil.red, green: veil.green, blue: veil.blue)
        let (words, numbers) = (selectedText, selectedNumber)
        let face = Self.first(from: opaque, to: paper) {
            $0.contrast(words) >= Self.minimumTextContrast && $0.contrast(numbers) >= Self.minimumTextContrast
        }
        selectionTop = face
        selectionBottom = face
        // 地はうしろの明るさと同じ向きにしか変わらないので、いちばん暗い所と明るい所だけを見れば足りる
        let grounds = [ground(behind: 0), ground(behind: 1)]
        ring = Self.first(from: opaque, to: text) { color in grounds.allSatisfy { color.contrast($0) >= Self.minimumRingContrast } }
    }

    /// from から to へ 1% ずつ寄せて、最初に条件を満たす色 (to まで行っても満たさなければ to)。
    private static func first(from: PanelColor, to: PanelColor, where ok: (PanelColor) -> Bool) -> PanelColor {
        for step in 0..<100 {
            let color = from.mixed(with: to, Double(step) / 100)
            if ok(color) { return color }
        }
        return to
    }

    // ---- 今の画面の設定から ----

    private struct Key: Equatable {
        var dark: Bool, increaseContrast: Bool, reduceTransparency: Bool
        var accent: PanelColor?
    }
    /// 前に作った組 (描くたびに同じ計算をしない)。メインスレッドだけで触る。
    private static var last: (key: Key, palette: PanelPalette)?

    static func isDark(_ appearance: NSAppearance) -> Bool {
        appearance.bestMatch(from: [.aqua, .darkAqua, .vibrantLight, .vibrantDark]).map { [.darkAqua, .vibrantDark].contains($0) } ?? false
    }

    /// 今の設定での「氷」の色。描くときに呼ぶ (設定が変わったら、次に描くときに変わる)。
    static func current(_ appearance: NSAppearance) -> PanelPalette {
        let key = Key(dark: isDark(appearance), increaseContrast: PanelDisplayOptions.increaseContrast,
                      reduceTransparency: PanelDisplayOptions.reduceTransparency, accent: chosenAccent(appearance))
        if let last, last.key == key { return last.palette }
        let palette = ice(dark: key.dark, increaseContrast: key.increaseContrast, reduceTransparency: key.reduceTransparency, accent: key.accent)
        last = (key, palette)
        return palette
    }

    /// 利用者が選んだアクセントカラー。「マルチカラー」なら nil。
    /// NSColor.controlAccentColor だけでは「マルチカラー」と「青」を見分けられないので、macOS の全体の設定 AppleAccentColor があるかで見る
    /// (公開された決まりではない。読めなければ氷の青になるだけ)。
    private static func chosenAccent(_ appearance: NSAppearance) -> PanelColor? {
        guard UserDefaults.standard.object(forKey: "AppleAccentColor") != nil else { return nil }
        return PanelColor(NSColor.controlAccentColor, appearance: appearance)
    }

    // ---- 描く ----

    /// 選択の面とふち。rect は行・マスを rowMargin だけ縮めた枠。上下が分かるように、左上が原点のビューで呼ぶ。
    func drawSelection(in rect: NSRect, radius: CGFloat) {
        let shape = NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius)
        NSGradient(starting: selectionTop.nsColor, ending: selectionBottom.nsColor)?.draw(in: shape, angle: 90)
        let width = CGFloat(ringWidth)
        let inner = NSBezierPath(roundedRect: rect.insetBy(dx: width / 2, dy: width / 2), xRadius: radius - width / 2, yRadius: radius - width / 2)
        inner.lineWidth = width
        ring.nsColor.setStroke()
        inner.stroke()
    }

    /// 窓の幕とふちを、すりガラスの上に重ねた層に塗る。
    func paintWindow(_ layer: CALayer?, radius: CGFloat) {
        layer?.backgroundColor = veil.nsColor.cgColor
        layer?.borderColor = edge.nsColor.cgColor
        layer?.borderWidth = CGFloat(edgeWidth)
        layer?.cornerRadius = radius
        layer?.masksToBounds = true
    }

    /// 文字欄に渡す色。見た目 (ライト・ダーク) が変わっても、描くときに読み直す。
    static func labelColor(_ pick: @escaping (PanelPalette) -> PanelColor) -> NSColor {
        NSColor(name: nil) { pick(current($0)).nsColor }
    }
}

/// 登録提案のボタンの強さ。strong: いちばん上の行の「登録」(1 つだけ)。action: ほかの行の「登録」。plain: 「登録しない」と「閉じる」。
enum PanelButtonKind: CaseIterable { case strong, action, plain }

/// 候補の行・マスを描く色の組。classic は今までの色のまま。
struct PanelPaint {
    var text: NSColor
    var number: NSColor
    var note: NSColor
    var hover: NSColor
    /// マウスを乗せた行の番号と注釈。
    var hoveredNumber: NSColor
    var hoveredNote: NSColor
    var selectedText: NSColor
    /// 選択行の番号と注釈。
    var selectedNumber: NSColor

    static func current(_ look: PanelLook, _ appearance: NSAppearance) -> PanelPaint {
        switch look {
        case .classic:
            let contrast = PanelDisplayOptions.increaseContrast
            let number = PanelDisplayOptions.numberColor(increaseContrast: contrast)
            return PanelPaint(text: .labelColor, number: number, note: number,
                              hover: NSColor.labelColor.withAlphaComponent(PanelDisplayOptions.hoverAlpha(increaseContrast: contrast)),
                              hoveredNumber: number, hoveredNote: number,
                              selectedText: .white, selectedNumber: NSColor.white.withAlphaComponent(0.8))
        case .ice:
            let palette = PanelPalette.current(appearance)
            return PanelPaint(text: palette.text.nsColor, number: palette.number.nsColor, note: palette.note.nsColor,
                              hover: palette.hover.nsColor, hoveredNumber: palette.text.nsColor, hoveredNote: palette.text.nsColor,
                              selectedText: palette.selectedText.nsColor, selectedNumber: palette.selectedNumber.nsColor)
        }
    }
}
