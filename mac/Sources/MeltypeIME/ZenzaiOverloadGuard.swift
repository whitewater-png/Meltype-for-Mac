// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

import Foundation

/// Zenzai の変換が遅い状態が続いたら、しばらく休ませる長さを決める (要件 164)。キーの番号と時間は呼ぶ側が渡す純粋な計算 (`--self-test` で確かめる)。
/// 前は、遅い状態が続くと IME を起動し直すまで止めたままだった。一時的な高負荷のあとも戻らないので、休む時間を区切って自動で戻す。
/// 戻してもまた遅ければ、休む時間を段階的に延ばす (上限あり)。遅い Mac で、戻すたびに何キーも待たされないよう、戻した直後は少ない回数で休む。
/// モデルを読み込めなかったとき (loadFailed) は、待っても直らないのでここでは扱わない (ZenzaiModel.suspend)。
struct ZenzaiOverloadGuard {
    /// 1 キーの変換 (ライブ変換・文節候補の呼び出しの合計) がこの時間 (秒) を超えたら、遅いキーと数える。
    static let slowSeconds = 0.3
    /// 遅いキーが連続この回数になったら休む。
    static let streakLimit = 3
    /// 休みから戻ったあと、落ち着く (healthyKeysToForget) まではこの回数で休む。1 にしないのは、戻った直後の 1 キーは差分変換が効かず、もともと時間がかかるため。
    static let streakLimitAfterPause = 2
    /// 休む長さ (秒)。続けて休むたびに次の値になり、最後の値が上限。
    static let pauses: [TimeInterval] = [5, 30, 120]
    /// 戻ったあと、遅くないキーがこの数だけ続いたら、休む長さを最初に戻す。
    static let healthyKeysToForget = 50

    /// 次に休むときの段 (pauses の添字。上限で止まる)。
    private(set) var level = 0
    private var currentKey: Int?
    private var keyTotal = 0.0
    private var keyIsSlow = false
    private var slowStreak = 0
    private var healthyKeys = 0

    /// 変換 1 回にかかった時間 (秒) を数える。key は、その変換を起こしたキーの番号 (同じキーの中の続けた呼び出しは同じ番号)。休むべきなら、その長さ (秒) を返す。
    /// 前は、呼び出しの間が 0.1 秒より空いたかでキーを見分けていた。速く打つと別のキーの時間が合わさって、遅くないのに休み、
    /// 打鍵がたまるほど遅いときは 1 つのキーに見えて休まなかった (要件 164 の査読で見つかった)。
    mutating func note(key: Int, seconds: TimeInterval) -> TimeInterval? {
        if key != currentKey {
            if currentKey != nil {
                // 新しいキー。前のキーが遅くなかったら、連続を切る
                if keyIsSlow {
                    healthyKeys = 0
                } else {
                    slowStreak = 0
                    healthyKeys += 1
                    if healthyKeys >= Self.healthyKeysToForget { level = 0 }
                }
            }
            currentKey = key
            keyTotal = 0
            keyIsSlow = false
        }
        keyTotal += seconds
        guard keyTotal > Self.slowSeconds, !keyIsSlow else { return nil }
        keyIsSlow = true
        slowStreak += 1
        guard slowStreak >= (level == 0 ? Self.streakLimit : Self.streakLimitAfterPause) else { return nil }
        let pause = Self.pauses[min(level, Self.pauses.count - 1)]
        self = ZenzaiOverloadGuard(level: min(level + 1, Self.pauses.count - 1))
        return pause
    }

    init() {}
    private init(level: Int) { self.level = level }
}
