// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import AppKit
import Carbon

/// 候補の横のパネルに出す文字 (注釈 `notes` + 意味 `meaning`) と待ち時間を決める純粋ロジック (`--self-test` 対象)。
enum AnnotationContent {
    /// 体感即表示しつつ、矢印キー長押し連打時の不要な描画・辞書引きを防ぐ極小デバウンス (秒)。
    static let showDelay: TimeInterval = 0.08

    /// 同じ候補・同じ表示内容なら再予約しないための型安全な一意キー (文字列連結による衝突を防ぐ)。
    struct CacheKey: Equatable {
        let selectedIndex: Int
        let note: String?
        let meaning: String?
        let dictionaryWord: String?
    }

    static func normalized(_ raw: String?) -> String? {
        guard let trimmed = raw?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else { return nil }
        return trimmed
    }

    /// 選択中候補に対応する注釈 (`notes[selectedIndex]`)。範囲外・空なら nil。
    static func selectedNote(notes: [String?]?, selectedIndex: Int) -> String? {
        guard let notes, notes.indices.contains(selectedIndex) else { return nil }
        return normalized(notes[selectedIndex])
    }

    static func selectedNote(in view: CompositionView) -> String? {
        selectedNote(notes: view.notes, selectedIndex: view.selectedIndex)
    }

    /// 横のパネルに出す注釈。自前の候補一覧 (要件 173 第 2 段) は行の右に出すので、二重に出さない。
    static func panelNote(_ note: String?, inRow: Bool) -> String? { inRow ? nil : note }

    /// 注釈と意味をパネル表示用の 1 つの文字列にまとめる。どちらも空なら nil。
    static func compose(note: String?, meaning: String?) -> String? {
        let n = normalized(note)
        let m = normalized(meaning)
        switch (n, m) {
        case (nil, nil):
            return nil
        case (let n?, nil):
            return n
        case (nil, let m?):
            return m
        case (let n?, let m?):
            if m == n || m.hasPrefix(n + " ") || m.hasPrefix(n + ":") || m.hasPrefix(n + "：") || m.hasPrefix(n + "　") || m.hasPrefix(n + "\n") {
                return m
            }
            return "\(n)\n\(m)"
        }
    }

    /// 同じ候補・同じ表示内容なら再予約しないための一意キー。表示すべきものが一切無ければ nil。
    static func cacheKey(selectedIndex: Int, note: String?, meaning: String?, dictionaryWord: String?) -> CacheKey? {
        let n = normalized(note)
        let m = normalized(meaning)
        let d = normalized(dictionaryWord)
        guard n != nil || m != nil || d != nil else { return nil }
        return CacheKey(selectedIndex: selectedIndex, note: n, meaning: m, dictionaryWord: d)
    }
}

/// 候補の意味や注釈を、候補ウィンドウ (IMKUIPanel) の横に出す自前の小さなパネル。
/// IMKCandidates.showAnnotation は macOS 26 で画面に何も出さない (注釈の窓が作られない。実機のトレースで確認) ので、自前で出す。
/// 候補ウィンドウの位置は IMK の非公開のクラス名 IMKUIPanel で探す。見つからなければ出さない (安全側)。メインスレッドだけで触る。
/// 出している間は 0.3 秒ごとに候補ウィンドウを見張り、消えた・動いた・大きさが変わったら隠す (IMK から閉じた通知が来ないことがあるため)。
final class AnnotationPanel {
    static let shared = AnnotationPanel()

    private static let maxWidth: CGFloat = 300
    private static let padding: CGFloat = 8
    private static let gap: CGFloat = 4

    private let panel: NSPanel
    private let label: NSTextField
    private let effect: NSVisualEffectView
    /// 出したときの候補ウィンドウの frame と、見張りのタイマー。
    private var hostFrame: NSRect?
    private var watchTimer: Timer?
    /// 3 行ぶんの高さ (同じラベル・同じ幅で "あ\nあ\nあ" を 1 回だけ測る)。これを超える分は切る。
    private let maxTextHeight: CGFloat
    /// 「氷」(要件 190) の幕と窓のふち。今までの見た目では使わない (隠しておく)。
    private let veil = GridBackdropView()
    /// 今の見た目。自前の候補一覧の横に出すときは「氷」、macOS の候補ウィンドウの横に出すときは今まで。
    private(set) var look = PanelLook.classic
    /// 出し入れの短いフェード (要件 091。視差効果を減らすなら動かさない)。
    private let fader = PanelFader()

    /// show が出せなかった理由 (トレース用。語・意味は含めない)。
    enum ShowResult { case shown, empty, noCandidateWindow, noRoom }

    private init() {
        label = NSTextField(wrappingLabelWithString: "")
        label.font = NSFont.systemFont(ofSize: 12)
        label.textColor = NSColor.labelColor
        label.isSelectable = false
        label.maximumNumberOfLines = 3
        // 折り返して 3 行まで、最後の行の末尾に「…」。.byTruncatingTail だと NSTextField は 1 行にしてしまう (実機で 1 行で切れていた)。
        // .byWordWrapping でも日本語は文字の間で折り返される。英単語を途中で割らない・「。」を行頭に置かないため、文字単位 (.byCharWrapping) にはしない (査読 R71)。
        label.lineBreakMode = .byWordWrapping
        label.cell?.truncatesLastVisibleLine = true
        label.preferredMaxLayoutWidth = Self.maxWidth - Self.padding * 2

        effect = NSVisualEffectView()
        effect.material = .popover
        effect.blendingMode = .behindWindow
        effect.state = .active
        // 並びの順で、幕が奥・文字が手前になる。
        veil.isHidden = true
        effect.addSubview(veil)
        effect.addSubview(label)

        label.stringValue = "あ\nあ\nあ"
        maxTextHeight = ceil(label.sizeThatFits(NSSize(width: Self.maxWidth - Self.padding * 2, height: .greatestFiniteMagnitude)).height)
        label.stringValue = ""

        panel = AnnotationNSPanel(contentRect: NSRect(x: 0, y: 0, width: 100, height: 30),
                                  styleMask: [.borderless, .nonactivatingPanel],
                                  backing: .buffered, defer: true)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.ignoresMouseEvents = true
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        panel.contentView = effect
        applyLook()
    }

    /// look に合わせて、角・背景・字の色を差し替える。同じ窓を使い回すので、前の見た目を 1 つも残さない。
    private func applyLook() {
        effect.maskImage = GridCandidatePanel.roundedMask(radius: look.annotationRadius)
        if look == .ice {
            veil.apply(look, radius: look.annotationRadius)
            applyIceColors()
        } else {
            veil.isHidden = true
            label.textColor = NSColor.labelColor
        }
    }

    /// 氷の字と幕の色は「コントラストを上げる」などで変わるので、出すたびに読み直す。
    private func applyIceColors() {
        label.textColor = PanelPalette.labelColor(\.number)
        veil.displayOptionsChanged()
    }

    /// 表示中の候補ウィンドウ (IMKUIPanel)。見つからなければ nil。
    private static func candidateWindow() -> NSWindow? {
        NSApp.windows.first { $0.isVisible && String(describing: type(of: $0)).contains("IMKUIPanel") }
    }

    /// 候補ウィンドウ自体のレベルを上げる (本家 #976)。
    /// 候補ウィンドウ (IMKCandidates) は IMKit が作り、既定のレベルは低い (通常 3)。
    /// Spotlight (macOS 27) の検索バー・結果はそれより上の層にあり、候補が裏に隠れる。
    /// 意味のパネルだけを上げても候補本体は隠れたままなので、候補ウィンドウも同じ下限 (.popUpMenu = 101) に合わせる。
    /// IMKit が後からレベルを戻すことがあるため、出すたびに呼ぶ。触るのはレベルだけで、位置・大きさは変えない。
    static func raiseCandidateWindow() {
        guard let host = candidateWindow() else { return }
        if host.level.rawValue < NSWindow.Level.popUpMenu.rawValue {
            host.level = NSWindow.Level(rawValue: NSWindow.Level.popUpMenu.rawValue)
        }
        host.orderFrontRegardless()
    }

    /// 0.3 秒の見張りを始めるか。自前の候補一覧 (要件 173) は、隠すときに自分でこのパネルも消すので要らない。
    static func shouldWatch(ownList: Bool) -> Bool { !ownList }

    /// 見た目 (要件 190)。自前の候補一覧はいつも「氷」なので、その横に出すなら合わせる。
    static func look(ownList: Bool) -> PanelLook { ownList ? .ice : .classic }

    /// 見た目と文字を合わせて、窓の大きさを返す (窓は出さない。`--self-test` でも使う)。
    func prepare(_ text: String, look: PanelLook) -> NSSize {
        if look != self.look {
            self.look = look
            applyLook()
        } else if look == .ice {
            applyIceColors()
        }
        label.stringValue = text
        let textSize = label.sizeThatFits(NSSize(width: Self.maxWidth - Self.padding * 2, height: .greatestFiniteMagnitude))
        let textHeight = min(ceil(textSize.height), maxTextHeight)
        let size = NSSize(width: ceil(textSize.width) + Self.padding * 2, height: textHeight + Self.padding)
        label.frame = NSRect(x: Self.padding, y: Self.padding / 2, width: ceil(textSize.width), height: textHeight)
        veil.frame = NSRect(origin: .zero, size: size)
        return size
    }

    /// 窓の中身 (`--self-test` で描いて比べる)。
    var content: NSView { effect }

    /// 出せなかったときは隠して、理由を返す。
    /// ownList: 自前の候補一覧の枠とレベル。nil なら macOS の候補ウィンドウを探す (今の窓)。
    @discardableResult
    func show(_ text: String, ownList: (frame: NSRect, level: NSWindow.Level)? = nil) -> ShowResult {
        guard !text.isEmpty else { hide(); return .empty }
        guard let host = ownList ?? Self.candidateWindow().map({ (frame: $0.frame, level: $0.level) }) else { hide(); return .noCandidateWindow }
        let size = prepare(text, look: Self.look(ownList: ownList != nil))

        let frame = host.frame
        let center = NSPoint(x: frame.midX, y: frame.midY)
        let screen = NSScreen.screens.first { $0.frame.contains(center) } ?? NSScreen.main
        let area = screen?.visibleFrame ?? frame

        // 右隣に入ればそこ、入らなければ左隣。どちらにも入らない狭い画面では出さない (候補ウィンドウに重ねない)。
        var x = frame.maxX + Self.gap
        if x + size.width > area.maxX {
            x = frame.minX - size.width - Self.gap
            if x < area.minX { hide(); return .noRoom }
        }
        var y = frame.maxY - size.height   // 上端をそろえる
        y = min(max(y, area.minY), area.maxY - size.height)

        // Spotlight (macOS 27) は layer 23 にあり、候補ウィンドウのレベル (通常 3) より上に来る。
        // host.level + 1 だけだと Spotlight の下に隠れるため、下限を .popUpMenu (101) にして前面に出す。
        panel.level = NSWindow.Level(rawValue: max(host.level.rawValue + 1, NSWindow.Level.popUpMenu.rawValue))
        panel.setFrame(NSRect(origin: NSPoint(x: x, y: y), size: size), display: true)
        panel.invalidateShadow()
        fader.show(panel)
        if Self.shouldWatch(ownList: ownList != nil) {
            hostFrame = frame
            startWatching()
        } else {
            watchTimer?.invalidate()
            watchTimer = nil
            hostFrame = nil
        }
        // 意味のパネルは少し遅れて候補ウィンドウの横に出るので、「もしかして」の案内が重なっていれば置き直す。
        SuggestionHint.misspelling.reposition()
        return .shown
    }

    /// 出しているときの枠 (画面座標)。「もしかして」の案内が重ならないように避けるのに使う。出していなければ nil。
    /// 消すフェードの途中は出していない扱いにする (消えかけのパネルを案内が避けないように)。
    var visibleFrame: NSRect? { fader.isShown(panel) ? panel.frame : nil }

    func hide() {
        watchTimer?.invalidate()
        watchTimer = nil
        hostFrame = nil
        let wasShown = fader.isShown(panel)
        fader.hide(panel)
        if wasShown { SuggestionHint.misspelling.reposition() }
    }

    /// 出している間、候補ウィンドウが消えた・動いた・大きさが変わったら隠す。出し直すたびに古いタイマーを止めてから作る。
    private func startWatching() {
        watchTimer?.invalidate()
        let timer = Timer(timeInterval: 0.3, repeats: true) { [weak self] _ in
            guard let self else { return }
            guard let host = Self.candidateWindow(), host.frame == self.hostFrame else { self.hide(); return }
        }
        timer.tolerance = 0.1
        RunLoop.main.add(timer, forMode: .common)
        watchTimer = timer
    }
}

private final class AnnotationNSPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}
