// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// zenzai.json の中身: Zenzai (ニューラル変換) のモデルの取得・使用の状態。保存場所は Application Support/Meltype (update.json と同じ)。
/// 書くのは IME (モデルを取得するのは IME の側)、読むのは「Meltype 辞書」の設定の画面 (状態の文を出すだけ)。別のプロセスなので、ファイルでやり取りする。
/// Foundation だけに依存させ、IME と辞書アプリの両方から使い、読み方の規則を単体で確かめられるようにしてある。
public struct ZenzaiStatus: Equatable {
    public enum State: String {
        /// 起動時に、既にあるモデルのファイルを検査している (通信はしない)。
        case checking
        /// モデルを取得している。progress に百分率。
        case downloading
        /// モデルがあり、検査 (サイズと SHA-256) も通った。
        case ready
        /// 取得できなかった・検査に通らなかった。error に理由。設定は OFF に戻してある。
        case failed
        /// 動いたが、1 キーの変換が遅いので、しばらく休ませている (時間がたつか、入力メニューから戻る。要件 164)。
        case slow
        /// 検査は通ったが、モデルを読み込めなかったので、この IME のプロセスだけ OFF にしている (IME を起動し直すまで)。
        case loadFailed
        /// 設定を OFF にした (取得は中止し、使わない)。
        case off
        /// 新しく入れた人の Mac で、速さを確かめている (設定はまだ OFF。要件 195)。
        case trial
        /// 遅いので、自動で OFF にしている (要件 195)。
        case tooSlow
        /// 今の版のモデルが手元に無い。頼まれるまで取得しない (要件 195)。
        case needsModel
        /// 同じく頼まれるまで取得しないが、前の版のモデルを使い続けている。
        case previousModel
    }

    /// 設定の画面が「モデルを取得する」を IME に頼むときに、データフォルダーに置く空のファイル (IME が見つけたら消す)。
    public static let fetchRequestName = "zenzai-fetch"

    /// 「モデルを取得する」を出すか。
    public var offersFetch: Bool { megabytes != nil }

    public var state: State
    /// downloading のときの百分率 (0〜100)。
    public var progress: Int?
    /// failed・slow・loadFailed のときの理由 (画面にそのまま出す。打った内容は入れない)。
    public var error: String?
    /// 「モデルを取得する」を出すときの大きさ (MB)。出さないときは nil。
    public var megabytes: Int?
    public var updatedAt: Date

    public init(state: State, progress: Int? = nil, error: String? = nil, megabytes: Int? = nil, updatedAt: Date = Date()) {
        self.megabytes = megabytes
        self.state = state
        self.progress = progress
        self.error = error
        self.updatedAt = updatedAt
    }

    /// ファイルの内容から読む。JSON として壊れている・state が知らない値・型が違うときは nil (= 状態なし。OFF と同じ扱いで、何も出さない)。
    public init?(data: Data) {
        guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let name = object["state"] as? String, let state = State(rawValue: name) else { return nil }
        self.state = state
        if let value = object["progress"] as? Int { progress = min(max(value, 0), 100) }
        if let value = object["megabytes"] as? Int { megabytes = max(value, 0) }
        if let value = object["error"] as? String { error = String(value.prefix(200)) }
        if let text = object["updatedAt"] as? String, let date = Self.formatter.date(from: text) { updatedAt = date } else { updatedAt = Date(timeIntervalSince1970: 0) }
    }

    /// データフォルダーの zenzai.json から読む。無い・壊れているときは nil。
    public static func read(dataDirectory: String) -> ZenzaiStatus? {
        let url = URL(fileURLWithPath: dataDirectory, isDirectory: true).appendingPathComponent("zenzai.json")
        return (try? Data(contentsOf: url)).flatMap { ZenzaiStatus(data: $0) }
    }

    public func encoded() -> Data? {
        var object: [String: Any] = ["state": state.rawValue, "updatedAt": Self.formatter.string(from: updatedAt)]
        if let progress { object["progress"] = progress }
        if let error { object["error"] = error }
        if let megabytes { object["megabytes"] = megabytes }
        return try? JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys])
    }

    /// 「ダウンロード中」のまま、この時間 (秒) 更新が無ければ、IME が止まった (落ちた・終了した) とみなす。IME は進みが変わるたびに 1 秒に 1 回以内で書く。
    public static let staleAfter: TimeInterval = 120

    /// 設定の画面に出す 1 行 (Zenzai の項目の下)。出すものが無ければ nil。
    public func displayText(now: Date = Date()) -> String? {
        switch state {
        case .checking:
            // 検査は数秒で終わる。長く更新が無ければ IME が止まったあとの古い記録なので、何も出さない
            return now.timeIntervalSince(updatedAt) > Self.staleAfter ? nil : "確認中"
        case .off:
            return "OFF"
        case .downloading:
            if now.timeIntervalSince(updatedAt) > Self.staleAfter { return "ダウンロードが止まっています (Meltype を使い始めると、設定が ON のあいだ再開します)" }
            return "ダウンロード中 (\(progress ?? 0)%)"
        case .ready:
            return "準備できました"
        case .failed:
            return "失敗: \(error ?? "理由は分かりません")"
        case .slow:
            return "変換が遅いため休止中 (しばらくすると自動で戻ります。入力メニューからすぐ戻すこともできます)"
        case .trial:
            return "この Mac での速さを確認中 (間に合えば、自動で ON になります)"
        case .tooSlow:
            return "この Mac では変換が遅くなるため OFF にしています (自分で ON にすることはできます)"
        case .needsModel:
            return "この版のモデルがまだありません (取得するまで、OFF のときと同じ変換です)"
        case .previousModel:
            return "前の版のモデルを使っています (新しいモデルを取得できます)"
        case .loadFailed:
            return "モデルを読み込めなかったため一時的に OFF (Meltype を起動し直すと戻ります)"
        }
    }

    private static var formatter: ISO8601DateFormatter { ISO8601DateFormatter() }
}
