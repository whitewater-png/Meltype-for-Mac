// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import MeltypeLook

/// 格子のマスで「…」で切れた長い候補の全文を、マウスを乗せて少し待ったら、そのマスのすぐ下に出す小さなパネル (要件 102)。
/// いつ出すか (省略の判定・待ち時間) は GridCandidateView が決め、このパネルは渡された文字を渡された位置に出すだけ。
/// NSView の toolTip は使わない: 待ち時間を 0.4 秒にできない・前面に出ない IME のプロセスとキーにならないパネルで出るかが分からない・
/// 省略されたマスにだけ出すことと、視差効果を減らす / コントラストを上げる / 透明度を下げるへの合わせ方を自分で決められないため
/// (理由の詳細は docs/requirements/102-grid-long-candidate.md)。
/// 意味のパネル (AnnotationPanel) と同じく、マウスを受けない・キーにならない・前面にならない窓にする (下の格子のホバーとクリック、入力欄のキーを邪魔しない)。
/// メインスレッドだけで触る。見た目だけで、キーの処理・確定・学習には関わらない。
final class GridFullTextTip {
    /// マウスを乗せてから全文を出すまでの待ち時間 (マウスを動かしている間に次々と出ないように)。
    static let showDelay: TimeInterval = 0.4
    /// 全文を折り返す幅 (文字の部分)。
    static let maxTextWidth: CGFloat = 480
    /// 全文の行の数の上限。超える分は最後の行の末尾を「…」にする。
    static let maxLines = 3
    static let horizontalPadding: CGFloat = 6
    static let verticalPadding: CGFloat = 3
    /// マスと全文のパネルの間。
    static let gap: CGFloat = 2

    private let panel: NSPanel
    private let label: NSTextField
    private let effect = NSVisualEffectView()
    /// 「透明度を下げる」の不透明な背景と「コントラストを上げる」の縁 (すりガラスの上・文字の奥)。
    private let frameView = GridFullTextFrameView()
    /// 3 行ぶんの高さ (同じラベル・同じ幅で "あ\nあ\nあ" を 1 回だけ測る)。これを超える分は切る。
    private var maxTextHeight: CGFloat = 0
    /// 今の見た目 (要件 190)。show で渡されたもの (格子と同じ) に合わせる。
    private(set) var look = PanelLook.classic
    /// 出すときの短いフェード (要件 091。視差効果を減らすなら動かさない)。消すときはすぐ消す。
    private let fader = PanelFader()

    init() {
        label = NSTextField(wrappingLabelWithString: "")
        label.isSelectable = false
        label.maximumNumberOfLines = Self.maxLines
        // 折り返して 3 行まで、最後の行の末尾に「…」(意味のパネルと同じ設定。.byTruncatingTail だと NSTextField は 1 行にしてしまう)。
        label.lineBreakMode = .byWordWrapping
        label.cell?.truncatesLastVisibleLine = true
        label.preferredMaxLayoutWidth = Self.maxTextWidth
        // 読み上げでは格子のマスの要素 (要件 095) が全文を読むので、このパネルの文字は読ませない (二重に読まない)。
        label.setAccessibilityElement(false)

        panel = GridFullTextNSPanel(contentRect: NSRect(x: 0, y: 0, width: 100, height: 22),
                                    styleMask: [.borderless, .nonactivatingPanel],
                                    backing: .buffered, defer: true)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        // マウスは下の格子へ通す (塗りとクリックの確定は今までどおり格子が受ける)。
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]

        effect.material = .toolTip
        effect.blendingMode = .behindWindow
        effect.state = .active
        // 並びの順で、背景と縁が奥・文字が手前になる。
        effect.addSubview(frameView)
        effect.addSubview(label)
        panel.contentView = effect
        applyLook()
    }

    /// look に合わせて、角・背景・字を差し替え、3 行ぶんの高さを測り直す。
    private func applyLook() {
        label.font = look.candidateFont
        label.textColor = look == .ice ? PanelPalette.labelColor(\.text) : NSColor.labelColor
        label.stringValue = "あ\nあ\nあ"
        maxTextHeight = ceil(label.sizeThatFits(NSSize(width: Self.maxTextWidth, height: .greatestFiniteMagnitude)).height)
        label.stringValue = ""
        effect.maskImage = GridCandidatePanel.roundedMask(radius: look.tipRadius)
        frameView.look = look
    }

    // ---- 待ち時間・大きさ・置き場所の純粋な計算 (`Meltype --self-test` で確かめる) ----

    /// マウスを乗せたマスが変わったときに、全文をどうするか。
    enum HoverStep: Equatable {
        /// 次のマスは切れていない (かマスの外): 全文を消す。
        case hide
        /// 全文を出したまま隣の切れたマスへ動かした: 消さずに、その場で中身と位置だけ替える (待たない・フェードし直さない)。
        case replaceNow
        /// 全文を出していない: 待ってから出す。
        case showAfter(TimeInterval)
    }

    /// 全文を出しているか (wasShowing) と、次のマスが「…」で切れているか (nextTruncated) から、次にすることを決める。
    /// 全文を出したまま隣の切れたマスへ動かしたときは、1 つずつ待たせず、消して出し直しもしない (ちらつかせない)。
    static func hoverStep(wasShowing: Bool, nextTruncated: Bool) -> HoverStep {
        guard nextTruncated else { return .hide }
        return wasShowing ? .replaceNow : .showAfter(showDelay)
    }

    /// パネルの大きさ: 文字の大きさ (切り上げ。幅は maxTextWidth で止める) + 上下左右の余白。
    static func panelSize(textSize: NSSize) -> NSSize {
        NSSize(width: min(ceil(max(textSize.width, 0)), maxTextWidth) + horizontalPadding * 2,
               height: ceil(max(textSize.height, 0)) + verticalPadding * 2)
    }

    /// パネルの枠 (画面の座標。左下が原点)。マスの真ん中にそろえてマスのすぐ下に置き、下に入らなければマスの上に置く。
    /// 左右は画面に収める (画面より広ければ左の端にそろえる)。
    static func frame(size: NSSize, cell: NSRect, visibleFrame area: NSRect) -> NSRect {
        var x = cell.midX - size.width / 2
        if size.width <= area.width {
            x = min(max(x, area.minX), area.maxX - size.width)
        } else {
            x = area.minX
        }
        var y = cell.minY - gap - size.height
        if y < area.minY { y = cell.maxY + gap }
        y = max(min(y, area.maxY - size.height), area.minY)
        return NSRect(origin: NSPoint(x: x, y: y), size: size)
    }

    // ---- 出し入れ ----

    /// 見た目と文字を合わせて、窓の大きさを返す (窓は出さない。`--self-test` でも使う)。
    func prepare(_ text: String, look: PanelLook) -> NSSize {
        if look != self.look {
            self.look = look
            applyLook()
        }
        label.stringValue = text
        let fit = label.sizeThatFits(NSSize(width: Self.maxTextWidth, height: .greatestFiniteMagnitude))
        let textSize = NSSize(width: min(ceil(fit.width), Self.maxTextWidth), height: min(ceil(fit.height), maxTextHeight))
        let size = Self.panelSize(textSize: textSize)
        label.frame = NSRect(x: Self.horizontalPadding, y: Self.verticalPadding, width: textSize.width, height: textSize.height)
        frameView.frame = NSRect(origin: .zero, size: size)
        // 「コントラストを上げる」「透明度を下げる」は出すたびに読み直す (出している時間は短いので、通知は見張らない)。
        frameView.needsDisplay = true
        return size
    }

    /// 窓の中身 (`--self-test` で描いて比べる)。
    var content: NSView { effect }

    /// text を、cell (画面の座標。マスの枠) のすぐ下に出す。level は格子のパネルのレベル (その 1 つ上に出す)。
    func show(text: String, cell: NSRect, above level: NSWindow.Level, look: PanelLook) {
        let size = prepare(text, look: look)
        let center = NSPoint(x: cell.midX, y: cell.midY)
        let screen = NSScreen.screens.first { $0.frame.contains(center) } ?? NSScreen.main
        let area = screen?.visibleFrame ?? NSRect(origin: cell.origin, size: size)
        // 格子のパネル (下限 .popUpMenu) の 1 つ上に置き、格子の裏に隠れないようにする。
        panel.level = NSWindow.Level(rawValue: level.rawValue + 1)
        panel.setFrame(Self.frame(size: size, cell: cell, visibleFrame: area), display: true)
        panel.invalidateShadow()
        fader.show(panel)
    }

    /// すぐ隠す (マウスを別のマスへ動かした・格子を隠したなど)。
    func hide() {
        if panel.isVisible { fader.hide(panel, animated: false) }
    }
}

private final class GridFullTextNSPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

/// 全文のパネルの背景と縁。「透明度を下げる」なら窓の背景色で覆い (すりガラスを透かさない)、「コントラストを上げる」なら文字の色の縁を付ける。
/// ふだん (どちらも OFF) は何も描かない (すりガラスだけ)。「氷」(要件 190) では、いつも幕と窓のふちを塗る。
private final class GridFullTextFrameView: NSView {
    var look = PanelLook.classic {
        didSet { needsDisplay = true }
    }

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        wantsLayer = true
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("init(coder:) は使わない") }

    override var wantsUpdateLayer: Bool { true }

    override func updateLayer() {
        if look == .ice {
            PanelPalette.current(effectiveAppearance).paintWindow(layer, radius: look.tipRadius)
            return
        }
        layer?.backgroundColor = PanelDisplayOptions.reduceTransparency ? NSColor.windowBackgroundColor.cgColor : NSColor.clear.cgColor
        let border = PanelDisplayOptions.tipBorderWidth(increaseContrast: PanelDisplayOptions.increaseContrast)
        layer?.borderWidth = border
        layer?.borderColor = border > 0 ? NSColor.labelColor.cgColor : nil
        layer?.cornerRadius = look.tipRadius
        layer?.masksToBounds = true
    }

    override func viewDidChangeEffectiveAppearance() {
        super.viewDidChangeEffectiveAppearance()
        needsDisplay = true
    }

    override func hitTest(_ point: NSPoint) -> NSView? { nil }
}
