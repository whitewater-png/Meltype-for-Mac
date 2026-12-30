// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meltype.Composition;

/// <summary>
/// 文脈の手がかりで変換を選ぶ規則 (dictionaries/contexts.txt)。
/// 形式は 1 行に「読み 候補 : 手がかり 手がかり …」。前後の文字列に手がかりが含まれていれば、その候補を最初にする
/// (気温 が近くにあれば あつい → 暑い、財布 なら かわ → 革)。変換エンジンだけでは文脈を読み切れない語を補う。
/// </summary>
public sealed class ContextRules
{
    private readonly Dictionary<string, List<(string Candidate, string[] Cues)>> _rules = new(StringComparer.Ordinal);

    public int Count => _rules.Sum(r => r.Value.Count);

    private static readonly Lazy<ContextRules> EmbeddedInstance = new(LoadEmbedded);

    private static ContextRules LoadEmbedded()
    {
        var rules = new ContextRules();
        rules.AddText(Detection.DictionarySource.ReadEmbedded("contexts.txt"));
        return rules;
    }

    public static ContextRules Load(string? userDirectory)
    {
        if (userDirectory is null) return EmbeddedInstance.Value;
        var path = Path.Combine(userDirectory, "contexts.txt");
        if (!File.Exists(path)) return EmbeddedInstance.Value;
        var rules = LoadEmbedded();
        try
        {
            rules.AddText(Config.SafeFile.ReadAllText(path) ?? "");
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"ユーザーの文脈辞書を読めませんでした: {ex.Message}");
        }
        return rules;
    }

    public void AddText(string text)
    {
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var head = line[..colon].Split([' ', '\t', '　'], StringSplitOptions.RemoveEmptyEntries);
            var cues = line[(colon + 1)..].Split([' ', '\t', '\r', '　'], StringSplitOptions.RemoveEmptyEntries);
            if (head.Length != 2 || cues.Length == 0) continue;
            // 制御文字・書式文字を含む規則は入れない (ユーザー辞書と同じ決まり)
            if (UserDictionary.HasUnsafeText(head[0]) || UserDictionary.HasUnsafeText(head[1])) continue;
            if (!_rules.TryGetValue(head[0], out var list)) _rules[head[0]] = list = [];
            list.Add((head[1], cues));
        }
    }

    /// <summary>
    /// 文節の読み (はしを) に対して、前後の文字列 (surrounding) の手がかりに合う候補 (箸を) を返す。無ければ null。
    /// 辞書にある最長の先頭部分で探し、残り (を) はそのまま付ける。手がかりが多く当たった規則を優先する。
    /// </summary>
    public string? Choose(string reading, string surrounding)
    {
        if (surrounding.Length == 0) return null;
        var rules = _rules.GetAlternateLookup<ReadOnlySpan<char>>();
        var span = reading.AsSpan();
        for (var length = reading.Length; length >= 1; length--)
        {
            if (!rules.TryGetValue(span[..length], out var list)) continue;
            var best = list
                .Select(rule => (rule.Candidate, Hits: rule.Cues.Count(cue => surrounding.Contains(cue, StringComparison.Ordinal))))
                .Where(r => r.Hits > 0)
                .OrderByDescending(r => r.Hits)
                .FirstOrDefault();
            return best.Hits > 0 ? best.Candidate + reading[length..] : null;
        }
        return null;
    }
}

/// <summary>
/// ユーザーが選び直した変換の記録 (Microsoft IME の学習と同じ)。次に同じ読みを変換したとき最初の候補にする。
/// %LOCALAPPDATA%\Meltype\conversions.json に「文節の読み → 選んだ文字列」だけを保存する。
/// </summary>
public sealed class ConversionHistory
{
    private const int MaxEntries = 5000;

    /// <summary>Touch (そのまま確定したときの回数更新) の保存を遅らせる時間。確定のたびに全件を書かない・メインスレッドで書かないため。</summary>
    private const int TouchSaveDelayMs = 5000;

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    // 複数のセッション (別スレッドの遅延保存も) から触るので直列にする。
    private readonly object _gate = new();
    // 保存 (要件 166)。共有のものだけ、少し待ってまとめる
    private readonly Config.DeferredSave _save;

    internal sealed class Entry
    {
        public string Text { get; set; } = "";
        public DateTime Used { get; set; }

        /// <summary>確定した回数。古い conversions.json には無い (読み込むと 0) ので、0 は 1 回として扱う。</summary>
        public int Count { get; set; }

        /// <summary>
        /// 予測候補の確定から覚えた項目か (Q17)。予測の並び (StartingWith・Usage) には使うが、変換の最初の候補 (Get) にはしない
        /// (予測で「おせわ → お世話になります」を確定しただけで、おせわ の変換の 1 番目が乗っ取られないように)。
        /// 変換で同じ読みの語を選び直せば (fromPrediction なしの Remember) 外れる。false は書かない (古いファイルは欄が無く、false として読む)。
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Prediction { get; set; }
    }

    // パスごとの共有インスタンス。セッションごとに別インスタンスだと、後からの保存が他のセッションの更新
    // (回数・新しく覚えた語) を古いメモリ内容で上書きして消すので、同じファイルは 1 つで持つ (ユーザー辞書と同じ)。
    private static readonly Dictionary<string, ConversionHistory> Shared_ = new(StringComparer.Ordinal);

    /// <summary>共有しているものの、まとめている保存を今すべて書く (<see cref="LearningData.Flush"/>)。</summary>
    internal static void FlushShared()
    {
        ConversionHistory[] all;
        lock (Shared_) all = [.. Shared_.Values];
        foreach (var item in all) item.Flush();
    }

    /// <summary>同じパスなら同じインスタンスを返す (プロセス内で共有)。path が null なら共有せず毎回新しく作る。</summary>
    public static ConversionHistory Shared(string? path)
    {
        if (path is null) return new ConversionHistory(null);
        lock (Shared_)
        {
            var key = Path.GetFullPath(path);
            if (!Shared_.TryGetValue(key, out var history))
            {
                Shared_[key] = history = new ConversionHistory(path, Config.DeferredSave.SharedDelayMs);
                // 遅延保存が残ったまま終了しても失わないよう、終了時に書く。Mac (NativeAOT のライブラリ) では動かないので、Swift が meltype_flush_learning を呼ぶ。
                AppDomain.CurrentDomain.ProcessExit += (_, _) => history.Flush();
            }
            return history;
        }
    }

    /// <summary>時計 (テストで差し替える)。</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>
    /// 使用頻度のスコア = 確定回数 × 0.5^(最後に使ってからの日数 / 30)。
    /// 回数が多いほど上、同じ回数なら新しいほど上になる。30 日で半分に減衰させるのは、「前によく使った語」が
    /// いつまでも居座らず、最近の使い方に追従するため (回数だけだと古い語が永久に勝つ、新しさだけだと 1 回きりの語が勝つ)。
    /// 式が単純なので、なぜこの並びなのか利用者にも説明できる。
    /// 今の時刻 (now) は呼び出し側が 1 回だけ取って渡す (1 回の並べ替えの中で時刻がずれない。同じ時刻なら同じ点数になる。要件 098)。
    /// </summary>
    private static double Score(Entry entry, DateTime now)
    {
        var days = Math.Max(0, (now - entry.Used).TotalDays);
        return Math.Max(1, entry.Count) * Math.Pow(0.5, days / 30.0);
    }

    /// <summary>
    /// 語 (text) ごとの使用頻度スコア (履歴に無い語は含まれない)。変換エンジンの予測のうち、使った実績のある語を上に引き上げるのに使う。
    /// 同じ語が複数の読みで覚えられていれば、いちばん高いものを取る。
    /// </summary>
    private (int Version, DateTime At, Dictionary<string, double> Usage)? _usageCache;

    public Dictionary<string, double> Usage()
    {
        lock (_gate)
        {
            // 予測のために 1 キーごとに呼ばれる。覚えた内容が同じなら、1 分以内は前の結果を使い回す
            // (スコアは日数で減るだけなので、1 分では並びは変わらない)。呼び出し側は読むだけ。
            var now = Clock();
            if (_usageCache is { } cached && cached.Version == Version && Math.Abs((now - cached.At).TotalSeconds) < 60) return cached.Usage;
            var usage = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var entry in _entries.Values)
            {
                if (string.IsNullOrEmpty(entry.Text)) continue;
                var score = Score(entry, now);
                if (!usage.TryGetValue(entry.Text, out var best) || score > best) usage[entry.Text] = score;
            }
            _usageCache = (Version, now, usage);
            return usage;
        }
    }

    /// <summary>
    /// 覚える読みか。1 文字のかな・英字 (き → 記) を覚えると、関係ない変換 (き + ごうとう) まで巻き込むので 2 文字以上だけ。
    /// ただし数字・記号の 1 文字 (1 → ①、( → （) は、かなの途中に巻き込まれないので覚える (本家 #801。直した issue は #672)。
    /// 覚えるときも読み込むときも同じ条件で選ぶ (違うと、覚えた 1 → ① が再起動で消える: 本家 #2267)。
    /// </summary>
    internal static bool IsLearnableReading(string reading) =>
        reading.Length >= 2 || reading.Length == 1 && reading[0] is < 'ぁ' or > 'ヿ' && !char.IsAsciiLetter(reading[0]);

    public ConversionHistory(string? path) : this(path, 0) { }

    /// <summary>saveDelayMs は、覚えたことをまとめて書くまでの時間 (0 なら覚えるたびに書く)。</summary>
    internal ConversionHistory(string? path, int saveDelayMs)
    {
        _save = new Config.DeferredSave(path, _gate, () => JsonSerializer.Serialize(_entries, Config.LearningJsonContext.Default.ConversionEntries),
            "変換の学習データを保存できませんでした") { DelayMs = saveDelayMs };
        if (path is null || !File.Exists(path)) return;
        try
        {
            if (Config.SafeFile.ReadAllText(path) is not { } json) return;
            var loaded = JsonSerializer.Deserialize(json, Config.LearningJsonContext.Default.ConversionEntries);
            // 1 文字のかな・英字の読み (き → 記) は、以前の版で覚えてしまったものも使わない (関係ない変換を巻き込むため)。
            // 1 文字の数字・記号 (1 → ①) は覚える側と同じ条件で読む (IsLearnableReading)。
            // 壊れた項目 (値が null・Text が null か空) は読み飛ばす (後の Score / Get で落ちないように)。
            if (loaded is not null)
            {
                foreach (var (reading, entry) in loaded)
                {
                    if (reading is not null && IsLearnableReading(reading) && entry is { Text.Length: > 0 }) _entries[reading] = entry;
                }
            }
        }
        catch (Exception ex)
        {
            Config.SafeFile.ProtectUnreadable(path, ex);
            Diagnostics.Log.Warn($"変換の学習データを読めませんでした: {Config.SafeFile.Describe(ex)}");
        }
    }

    /// <summary>学習した内容が変わるたびに増える (変換結果のキャッシュを捨てるため)。</summary>
    public int Version { get; private set; }

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>変換の最初の候補にする学習済みの語。予測の確定から覚えただけの項目 (Entry.Prediction) は返さない (Q17)。</summary>
    public string? Get(string reading)
    {
        lock (_gate) return _entries.TryGetValue(reading, out var entry) && !entry.Prediction ? entry.Text : null;
    }

    // ---- 選び直したときの文 (要件 194) ----

    /// <summary>
    /// 変換を選び直したときの文: 左文脈・文全体の読みと、選び直した文節の前後の表記。同じ文をもう一度打ったときに、覚えた変換を必ず出すために使う。
    /// 打った文なので、ファイルには書かない (プロセスが動いている間だけ覚える)。
    /// </summary>
    internal sealed record Lesson(string Text, string? Context, string Kana, string Before, string After);

    private const int MaxLessonReadings = 500;
    private const int MaxLessons = 4;
    private readonly Dictionary<string, List<Lesson>> _lessons = new(StringComparer.Ordinal);

    internal void Teach(string reading, Lesson lesson)
    {
        lock (_gate)
        {
            if (!_lessons.TryGetValue(reading, out var list))
            {
                if (_lessons.Count >= MaxLessonReadings) _lessons.Clear();
                _lessons[reading] = list = [];
            }
            list.RemoveAll(l => l.Text != lesson.Text || l == lesson);
            if (list.Count >= MaxLessons) list.RemoveAt(0);
            list.Add(lesson);
        }
    }

    internal IReadOnlyList<Lesson> LessonsFor(string reading, string text)
    {
        lock (_gate) return _lessons.TryGetValue(reading, out var list) ? [.. list.Where(l => l.Text == text)] : [];
    }

    /// <summary>学習した変換の中から、text を選んだときの読み (一番新しいもの)。確定後の再変換で読みに戻すのに使う。無ければ null。</summary>
    public string? ReadingOf(string text)
    {
        lock (_gate) return _entries.Where(e => e.Value.Text == text).OrderByDescending(e => e.Value.Used).Select(e => e.Key).FirstOrDefault();
    }

    /// <summary>
    /// 読みが prefix で始まる学習済みの変換 (使用頻度のスコアが高い順、同点は新しく使った順、それも同じなら _entries を列挙する順)。予測変換に使う。
    /// 1 キーごとに呼ばれるので、全件 (最大 5000 件) をなめずに、読みの順の索引 (<see cref="PrefixIndex"/>) を二分探索で引く (要件 098)。
    /// 一致した項目は _entries を列挙する順に並べ直してから安定に並べ替えるので、全件をなめていたときと同じものが同じ順に出る。今の時刻は 1 回だけ取る。
    /// </summary>
    public IEnumerable<(string Reading, string Text)> StartingWith(string prefix)
    {
        lock (_gate)
        {
            var index = CurrentPrefixIndex();
            var positions = index.Index.Positions(prefix);
            var matches = new List<(string Reading, Entry Entry)>(positions.Count);
            foreach (var position in positions)
            {
                var reading = index.Readings[position];
                if (_entries.TryGetValue(reading, out var entry)) matches.Add((reading, entry));
            }
            var now = Clock();
            return matches.OrderByDescending(m => Score(m.Entry, now)).ThenByDescending(m => m.Entry.Used).Select(m => (m.Reading, m.Entry.Text)).ToList();
        }
    }

    /// <summary>
    /// 予測の前方一致の索引 (要件 098)。Readings は作ったときの _entries の読みを列挙する順に並べたもの、Index はその読みの前方一致の索引。
    /// 作ったときの <see cref="Version"/> と件数を覚えておき、どちらかが違えば作り直す。
    /// _entries の読みの集まりと列挙する順が変わるのは、項目を足す・消すとき (Remember・Undo・Forget・ForgetText・ForgetPair・Clear と、上限で古い項目を削るとき) だけで、
    /// どれも Version を進める。Touch は項目の中身 (回数・時刻) だけを変え、索引には読みしか入れないので、作り直さなくてよい (点数は引くたびに今の中身から出す)。
    /// </summary>
    private sealed record PrefixIndex(int Version, int Count, string[] Readings, ReadingPrefixIndex Index);

    private PrefixIndex? _prefixIndex;

    // 呼び出し側が _gate を持っている。
    private PrefixIndex CurrentPrefixIndex()
    {
        if (_prefixIndex is { } cached && cached.Version == Version && cached.Count == _entries.Count) return cached;
        var readings = _entries.Keys.ToArray();
        return _prefixIndex = new PrefixIndex(Version, _entries.Count, readings, new ReadingPrefixIndex(readings));
    }

    /// <summary>覚えている項目を、_entries を列挙する順に (テストが、変える前の全件をなめる探し方と照合するのに使う。要件 098)。中身は複製しない。</summary>
    internal List<KeyValuePair<string, Entry>> StoredEntries()
    {
        lock (_gate) return [.. _entries];
    }

    /// <param name="fromPrediction">予測候補の確定から覚えるとき true。予測の並びには使うが、変換の最初の候補 (Get) にはしない (Q17)。
    /// 変換で学習済みの同じ語なら印を付けない (学習を消さない)。</param>
    public void Remember(string reading, string text, bool fromPrediction = false) => RememberUndoable(reading, text, fromPrediction);

    /// <summary><see cref="RememberUndoable"/> の取り消し用 (覚える前の項目の複製。無かったら Previous は null)。要件 073。</summary>
    internal sealed record RememberUndo(string Reading, Entry? Previous, Entry Written);

    /// <summary>
    /// <see cref="Remember"/> と同じ。あとで <see cref="Undo"/> で覚える前の項目に戻せるよう、覚える前の項目を返す (要件 073)。
    /// 覚えなかったとき (空の読み・予測が学習済みの語を上書きしない) は null。
    /// </summary>
    internal RememberUndo? RememberUndoable(string reading, string text, bool fromPrediction = false)
    {
        if (reading.Length == 0 || text.Length == 0) return null;
        RememberUndo undo;
        lock (_gate)
        {
            // 同じ読みで同じ語を選び続けているときだけ回数を足す (別の語に変えたら数え直し)。
            var same = _entries.TryGetValue(reading, out var previous) && previous.Text == text;
            // 予測の確定は、変換で学習済みの別の語を上書きしない (変換の学習を予測で消さない。Q17 の査読 F1-1)。
            if (fromPrediction && previous is { Prediction: false } && !same) return null;
            var count = same ? Math.Max(1, previous!.Count) + 1 : 1;
            var copy = previous is null ? null : new Entry { Text = previous.Text, Used = previous.Used, Count = previous.Count, Prediction = previous.Prediction };
            var written = new Entry { Text = text, Used = Clock(), Count = count, Prediction = fromPrediction && (!same || previous!.Prediction) };
            _entries[reading] = written;
            if (_entries.Count > MaxEntries)
            {
                foreach (var old in _entries.OrderBy(e => e.Value.Used).Take(_entries.Count - MaxEntries * 9 / 10).Select(e => e.Key).ToList())
                {
                    _entries.Remove(old);
                }
            }
            Version++;
            _save.Mark();
            undo = new RememberUndo(reading, copy, written);
        }
        _save.Schedule();
        return undo;
    }

    /// <summary>
    /// <see cref="RememberUndoable"/> で覚えたことを、覚える前の項目に戻す (要件 073)。その読みがあとで別の学習に変わっていたら何もしない。
    /// 限界: 覚えたときに 5000 件の上限で削られた古い項目は戻らない。
    /// </summary>
    internal void Undo(RememberUndo undo)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(undo.Reading, out var current) || !ReferenceEquals(current, undo.Written)) return;
            if (undo.Previous is null) _entries.Remove(undo.Reading);
            else _entries[undo.Reading] = undo.Previous;
            _lessons.Remove(undo.Reading);
            _usageCache = null;
            Version++;
            _save.Mark();
        }
        _save.Schedule();
    }

    /// <summary>
    /// 学習済みの語をそのまま (選び直さずに) 確定したとき、回数と最終使用時刻だけ更新する。
    /// 並びは変わらない (最初の候補のまま) ので Version は増やさず、変換結果のキャッシュは捨てない。
    /// 保存は数秒まとめて遅らせる (確定のたびに全件を書かない)。入力欄を離れるときと終了時には、待たずに書く (<see cref="LearningData.Flush"/>)。
    /// </summary>
    public void Touch(string reading, string text)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(reading, out var entry) || entry.Text != text) return;
            entry.Count = Math.Max(1, entry.Count) + 1;
            entry.Used = Clock();
            _usageCache = null;
            _save.Mark();
        }
        _save.Schedule(TouchSaveDelayMs);
    }

    /// <summary>遅らせていた保存があれば今書く (終了時・テスト用)。</summary>
    public void Flush() => _save.Flush();

    public void Forget(string reading)
    {
        lock (_gate)
        {
            _lessons.Remove(reading);
            if (!_entries.Remove(reading)) return;
            Version++;
            _save.Mark();
        }
        _save.Flush();
    }

    /// <summary>
    /// 選んだ語 (text) を、学習した変換から消す (同じ語の読みをすべて)。予測候補を選んでいる間の Delete 用 (本家 #788)。
    /// ユーザー辞書・専門用語集は消さない。
    /// </summary>
    public void ForgetText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_gate)
        {
            var keys = _entries.Where(e => e.Value.Text == text).Select(e => e.Key).ToList();
            if (keys.Count == 0) return;
            foreach (var key in keys)
            {
                _entries.Remove(key);
                _lessons.Remove(key);
            }
            _usageCache = null;
            Version++;
            _save.Mark();
        }
        _save.Flush();
    }

    /// <summary>
    /// 読み (reading) → 語 (text) の学習を、完全に一致するときだけ消す。変換中の Delete 用 (要件 031)。
    /// 読みが同じでも別の語を学習していれば、同じ語でも別の読みなら、何も消さない。消したら true。
    /// ユーザー辞書・専門用語集は消さない。
    /// </summary>
    public bool ForgetPair(string reading, string text)
    {
        if (string.IsNullOrEmpty(reading) || string.IsNullOrEmpty(text)) return false;
        lock (_gate)
        {
            if (!_entries.TryGetValue(reading, out var entry) || entry.Text != text) return false;
            _entries.Remove(reading);
            _lessons.Remove(reading);
            _usageCache = null;
            Version++;
            _save.Mark();
        }
        _save.Flush();
        return true;
    }

    /// <summary>学習した変換 (読み → 選んだ語) の一覧 (新しく使ったものから)。設定の「学習した語」に出す。</summary>
    public IReadOnlyList<(string Reading, string Text, DateTime Used)> Entries()
    {
        lock (_gate) return _entries.OrderByDescending(e => e.Value.Used).Select(e => (e.Key, e.Value.Text, e.Value.Used)).ToList();
    }

    public void Clear() => TryClear();

    /// <summary>
    /// すべて忘れて、ファイルにも書く。ファイルに書けなかった (フォルダーに書けない・保存を止めている) ときは false。
    /// 「学習データをすべて消去」が、メモリだけ空になって中身がファイルに残るのに、成功と答えないため (Clear() は今までどおり例外を投げない)。
    /// </summary>
    internal bool TryClear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _lessons.Clear();
            Version++;
            _save.Mark();
        }
        return _save.Flush();
    }
}
