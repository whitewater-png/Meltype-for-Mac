// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

/// 縦の候補一覧 (IMKCandidates) で、いま 1 行目に見えている候補の位置を追いかける (要件 119)。
/// IMKCandidates は見えている行に 1〜9 を振るが、どこが見えているかは教えてくれない。数字キーを画面の番号どおりに
/// 選ぶため、実機 (macOS 27.2 の TextEdit) で見た動きをまねて数え、本体に知らせる:
/// - 一覧を読み直す (update()) と先頭が見える (呼ぶ側が 0 にする)。
/// - 選択が見えている範囲の下へ出ると、選択が一番下の行になるまで一覧がずれる (PageDown で 0 → 9 のとき、見えている先頭は 1)。
/// - 選択が見えている範囲の上へ出ると、選択が一番上の行になる。範囲の中で動くあいだはずれない。
/// マウスのホイールで一覧を回したときは追えない (IMKCandidates が知らせてこない)。次に選択を動かすと、上の決まりで数え直す。
enum CandidateListTop {
    /// 見えている行の数 (番号 1〜9)。実機で確かめた値。
    static let visibleRows = 9

    /// 見えている 1 行目が `top` のときに選択を `selected` へ動かしたあとの、見えている 1 行目。
    static func after(top: Int, selected: Int, rows: Int = visibleRows) -> Int {
        let top = max(0, top)
        guard rows > 0, selected >= 0 else { return top }
        if selected < top { return selected }
        if selected > top + rows - 1 { return selected - rows + 1 }
        return top
    }
}
