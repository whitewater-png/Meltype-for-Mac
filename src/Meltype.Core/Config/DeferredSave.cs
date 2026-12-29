// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Config;

/// <summary>
/// 学習データのファイルへの保存を、少し待ってまとめる (要件 166)。保存はディスクまで書くので 1 回 5 ms ほどかかり、確定のキーの中で待つと入力が遅れる。
/// 使い方: 内容を変える側は、内容のロック (gate) の中で <see cref="Mark"/> を呼び、ロックを出てから <see cref="Schedule"/> (まとめる) か
/// <see cref="Flush"/> (今書く) を呼ぶ。ファイルに書いている間は gate を持たないので、読む側 (キーごとの変換) を待たせない。
/// ロックの順番は必ず「書き込み → 内容」。gate を持ったまま Schedule・Flush を呼ばないこと (逆の順番になり、固まりうる)。
/// 損: 書く前にプロセスが強制終了 (SIGKILL・クラッシュ・電源断) すると、最大 <see cref="MaxDelayMs"/> ミリ秒ぶんの学習が消える (ファイルは壊れない)。
/// </summary>
internal sealed class DeferredSave(string? path, object gate, Func<string> serialize, string failureMessage)
{
    /// <summary>共有の学習データで、最後の変更から書くまでの時間と、続けて変わっても必ず書くまでの時間。</summary>
    internal const int SharedDelayMs = 2000;
    internal const int MaxDelayMs = 10_000;

    /// <summary>まとめる時間。0 ならまとめず、<see cref="Schedule()"/> でその場で書く (共有していないインスタンス・テスト)。</summary>
    public int DelayMs { get; init; }

    /// <summary>続けて変わっても必ず書くまでの時間 (テストで短くする)。</summary>
    internal int LimitMs { get; init; } = MaxDelayMs;

    /// <summary>ファイルに書く直前に呼ぶ (テスト用。書いている間に、内容のロックを持っていないことを確かめる)。</summary>
    internal Action? BeforeWrite { get; init; }

    private readonly object _write = new();
    private Timer? _timer;
    // 以下は gate の中だけで触る
    private bool _dirty;
    private long _dirtySince;
    // _write の中だけで触る
    private bool _lastWritten = true;

    /// <summary>内容が変わったことを記す。gate の中で呼ぶ。</summary>
    public void Mark()
    {
        if (path is null || _dirty) return;
        _dirty = true;
        _dirtySince = Environment.TickCount64;
    }

    /// <summary>まだ書いていない変更があるか (テスト用)。</summary>
    internal bool Pending { get { lock (gate) return _dirty; } }

    /// <summary><see cref="DelayMs"/> 後に書く (0 なら今書く)。gate の外で呼ぶ。</summary>
    public void Schedule() => Schedule(DelayMs);

    /// <summary>delayMs 後に書く。前の変更から続いていれば、最初の変更から <see cref="MaxDelayMs"/> を超えて延ばさない。</summary>
    public void Schedule(int delayMs)
    {
        if (path is null) return;
        if (delayMs <= 0)
        {
            Flush();
            return;
        }
        lock (gate)
        {
            if (!_dirty) return;
            var left = _dirtySince + LimitMs - Environment.TickCount64;
            _timer ??= new Timer(_ => FlushLater(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(Math.Clamp(Math.Min(delayMs, left), 0, int.MaxValue), Timeout.Infinite);
        }
    }

    /// <summary>まとめていた時間が来たとき。フォルダーごと消されていたら (利用者がデータを消した)、作り直して書かない。</summary>
    private void FlushLater()
    {
        if (Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(path!)))) Flush();
    }

    /// <summary>まだ書いていない変更を今書く。書けた・書くものが無いなら true。書けなかった・保存を止めているときは false。gate の外で呼ぶ。</summary>
    public bool Flush()
    {
        if (path is null) return true;
        lock (_write)
        {
            try
            {
                string text;
                lock (gate)
                {
                    // ほかのスレッドが先に書いていれば、その結果を答える
                    if (!_dirty) return _lastWritten;
                    text = serialize();
                    _dirty = false;
                }
                BeforeWrite?.Invoke();
                SafeFile.WriteAllText(path, text);
                return _lastWritten = !SafeFile.IsBlocked(path);
            }
            catch (Exception ex)
            {
                Diagnostics.Log.Warn($"{failureMessage}: {ex.Message}");
                // 次の変更のときに、いっしょに書き直せるようにする
                lock (gate) Mark();
                return _lastWritten = false;
            }
        }
    }
}
