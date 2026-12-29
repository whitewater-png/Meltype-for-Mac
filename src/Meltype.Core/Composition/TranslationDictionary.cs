// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.Json;

namespace Meltype.Composition;

/// <summary>
/// 英訳の候補 (dictionaries/translations.txt。JMdict のよく使う語から作った表、CC BY-SA 4.0)。
/// 変換した文節 (複雑な) の英訳 (complex, complicated …) を、変換の候補の後ろに出すのに使う。
/// </summary>
public sealed class TranslationDictionary
{
    // 書き方 (複雑) → 品詞ごとの英訳。読んだ文字列のまま持ち、書き方の索引だけを作る (要件 116。行ごとの文字列・リストに広げない)。英訳は引いたときに文字列にする。
    private readonly TabbedLineIndex _index;

    public int Count => _index.Count;

    // プロセスで 1 回だけ読む。IME の初期化の直後に裏のスレッドで先に読み始める (SessionWarmup、要件 112)。最初の入力欄と重なっても二重に読まない。
    private static readonly SharedLoad<TranslationDictionary> SharedInstance = new(() => Parse(Detection.DictionarySource.ReadEmbedded("translations.txt")));

    public static TranslationDictionary Load() => SharedInstance.Value;

    /// <summary>共有の辞書を読み始めた回数 (テスト用。1 を超えないはず)。</summary>
    internal static int SharedLoadCount => SharedInstance.LoadCount;

    /// <summary>空の辞書 (今までの既定のコンストラクターと同じ)。</summary>
    public TranslationDictionary() : this("") { }

    private TranslationDictionary(string text) => _index = new TabbedLineIndex(text);

    /// <summary>辞書の中身 (書き方 [TAB] 品詞 [TAB] 英訳,英訳… の行) を読む。text はそのまま持つ (行ごとに文字列に広げない)。</summary>
    public static TranslationDictionary Parse(string text) => new(text);

    /// <summary>書き方の番号 group の行 (品詞・英訳) を、ファイルの順に文字列にする。</summary>
    private List<(string Kind, string[] Words)> Entries(int group)
    {
        var lines = _index.Lines(group);
        var entries = new List<(string Kind, string[] Words)>(lines.Length);
        foreach (var line in lines) entries.Add((_index.Field(line, 1), _index.Field(line, 2).Split(',', StringSplitOptions.RemoveEmptyEntries)));
        return entries;
    }

    // 語の後ろに付いていてよい、助詞・「だ」など (複雑|な、会議|に、食べる|の)。これ以外が続くなら (食べ|ます) 英訳は出さない。
    private static readonly HashSet<string> Endings = new(StringComparer.Ordinal)
    {
        "", "な", "に", "だ", "です", "の", "を", "が", "は", "も", "と", "で", "へ", "や", "から", "まで", "より", "って", "とか", "さ",
    };

    /// <summary>
    /// 文節の英訳。text は変換した文字列 (複雑な)、reading はその読み (かなだけの語 ゆっくり を引くのに使う)。
    /// 後ろに「な」が付くなら な形容詞 の訳を先に、「に」なら副詞・な形容詞の訳を先にする。
    /// </summary>
    public IReadOnlyList<string> Lookup(string text, string reading)
    {
        var endings = Endings.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var pass = 0; pass < 2; pass++)
        {
            var key = pass == 0 ? text : reading;
            var span = key.AsSpan();
            for (var length = Math.Min(_index.MaxKeyLength, key.Length); length >= 1; length--)
            {
                if (!_index.TryFind(span[..length], out var group)) continue;
                var endingSpan = span[length..];
                if (!endings.Contains(endingSpan)) break;
                var list = Entries(group);
                var ending = endingSpan.Length == 0 ? "" : key[length..];
                string[] order = ending switch
                {
                    "な" => ["na", "i", "n", "adv", "v"],
                    "に" => ["adv", "na", "n", "i", "v"],
                    _ => ["n", "na", "i", "v", "adv"],
                };
                var words = new List<string>();
                foreach (var kind in order)
                {
                    foreach (var (entryKind, entryWords) in list)
                    {
                        if (entryKind != kind) continue;
                        // 助詞は付けたまま (カメラを → cameraを、川に → riverに)。な形容詞の な・副詞の に は語の一部なので外す (複雑な → complex)。
                        var suffix = ending == "な" || (ending == "に" && kind is "adv" or "na") ? "" : ending;
                        foreach (var word in entryWords) if (!words.Contains(word + suffix) && words.Count < 5) words.Add(word + suffix);
                    }
                }
                return words;
            }
        }
        return [];
    }

    /// <summary>
    /// 変換の候補の意味 (橋 → bridge、箸 → chopsticks)。候補の先頭から一番長く辞書に一致する語を引く (橋を → 橋、持って → 持つ は引けない)。
    /// 残りに漢字・カタカナが入る (語の一部しか一致しない: 今日は → 今) なら null。かなだけの候補・英字の候補も null。
    /// </summary>
    public string? Meaning(string text)
    {
        if (!HasKanjiOrKatakana(text, 0)) return null;
        var span = text.AsSpan();
        for (var length = Math.Min(_index.MaxKeyLength, text.Length); length >= 1; length--)
        {
            if (!_index.TryFind(span[..length], out var group)) continue;
            if (HasKanjiOrKatakana(text, length)) return null;
            var words = new List<string>();
            foreach (var (_, entryWords) in Entries(group))
            {
                foreach (var word in entryWords) if (!words.Contains(word) && words.Count < 4) words.Add(word);
            }
            return words.Count == 0 ? null : string.Join(", ", words);
        }
        return null;
    }

    private static bool HasKanjiOrKatakana(string text, int start)
    {
        for (var i = start; i < text.Length; i++)
            if (IsKanji(text[i]) || text[i] is >= 'ァ' and <= 'ヶ') return true;
        return false;
    }

    private static bool IsKanji(char c) => c is >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or '々';
}

/// <summary>
/// 選んだ英訳の記録 (%LOCALAPPDATA%\Meltype\translations.json)。普通の変換の学習より弱く効かせる:
/// 1 回選んだら英訳の中で先頭に、2 回以上なら 1 番目の候補のすぐ後ろ (2 番目。登録した語などがあれば、その次) に出す。1 番目にはしない。
/// </summary>
public sealed class TranslationHistory
{
    // 保存 (要件 166)。共有のものだけ、少し待ってまとめる
    private readonly Config.DeferredSave _save;
    private readonly Dictionary<string, Dictionary<string, int>> _counts = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    // パスごとの共有インスタンス (LanguageMemory と同じ理由: 全消去をメモリ上にも効かせるため)。
    private static readonly Dictionary<string, TranslationHistory> Shared_ = new(StringComparer.Ordinal);

    /// <summary>共有しているものの、まとめている保存を今すべて書く (<see cref="LearningData.Flush"/>)。</summary>
    internal static void FlushShared()
    {
        TranslationHistory[] all;
        lock (Shared_) all = [.. Shared_.Values];
        foreach (var item in all) item.Flush();
    }

    /// <summary>同じパスなら同じインスタンスを返す (プロセス内で共有)。path が null なら共有せず毎回新しく作る。</summary>
    public static TranslationHistory Shared(string? path)
    {
        if (path is null) return new TranslationHistory(null);
        lock (Shared_)
        {
            var key = Path.GetFullPath(path);
            if (!Shared_.TryGetValue(key, out var history))
            {
                Shared_[key] = history = new TranslationHistory(path, Config.DeferredSave.SharedDelayMs);
                AppDomain.CurrentDomain.ProcessExit += (_, _) => history.Flush();
            }
            return history;
        }
    }

    public TranslationHistory(string? path) : this(path, 0) { }

    /// <summary>saveDelayMs は、覚えたことをまとめて書くまでの時間 (0 なら覚えるたびに書く)。</summary>
    internal TranslationHistory(string? path, int saveDelayMs)
    {
        _save = new Config.DeferredSave(path, _gate, () => JsonSerializer.Serialize(_counts, Config.LearningJsonContext.Default.TranslationCounts),
            "英訳の学習データを保存できませんでした") { DelayMs = saveDelayMs };
        if (path is null || !File.Exists(path)) return;
        try
        {
            if (Config.SafeFile.ReadAllText(path) is not { } json) return;
            var loaded = JsonSerializer.Deserialize(json, Config.LearningJsonContext.Default.TranslationCounts);
            // null の値・空のキー・1 未満の回数は入れない (null が入ると、その読みの英訳を出すたびに例外になる)
            if (loaded is not null)
            {
                foreach (var (key, value) in loaded)
                {
                    if (string.IsNullOrEmpty(key) || value is null) continue;
                    var words = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var (word, count) in value)
                    {
                        if (!string.IsNullOrEmpty(word) && count > 0) words[word] = count;
                    }
                    if (words.Count > 0) _counts[key] = words;
                }
            }
        }
        catch (Exception ex)
        {
            Config.SafeFile.ProtectUnreadable(path, ex);
            Diagnostics.Log.Warn($"英訳の学習データを読めませんでした: {Config.SafeFile.Describe(ex)}");
        }
    }

    /// <summary>読みに対して選んだ回数 (多い順)。</summary>
    public IReadOnlyList<(string Word, int Count)> Get(string reading)
    {
        lock (_gate)
        {
            return _counts.TryGetValue(reading, out var words) ? words.OrderByDescending(w => w.Value).Select(w => (w.Key, w.Value)).ToList() : [];
        }
    }

    public void Remember(string reading, string word)
    {
        lock (_gate)
        {
            if (!_counts.TryGetValue(reading, out var words)) _counts[reading] = words = new(StringComparer.Ordinal);
            words[word] = words.GetValueOrDefault(word) + 1;
            _save.Mark();
        }
        _save.Schedule();
    }

    /// <summary><see cref="Remember"/> と同じ。返した動作を呼ぶと、その 1 回分の回数だけを戻す (要件 073。0 になった項目は消す)。</summary>
    internal Action RememberUndoable(string reading, string word)
    {
        Remember(reading, word);
        return () =>
        {
            lock (_gate)
            {
                if (!_counts.TryGetValue(reading, out var words) || !words.TryGetValue(word, out var count)) return;
                if (count <= 1) words.Remove(word); else words[word] = count - 1;
                if (words.Count == 0) _counts.Remove(reading);
                _save.Mark();
            }
            _save.Schedule();
        };
    }

    /// <summary>選んだ英訳の記録をすべて消す。</summary>
    public void Clear() => TryClear();

    /// <summary>すべて消して、ファイルにも書く。ファイルに書けなかった・保存を止めているときは false (理由は ConversionHistory.TryClear と同じ)。</summary>
    internal bool TryClear()
    {
        lock (_gate)
        {
            _counts.Clear();
            _save.Mark();
        }
        return _save.Flush();
    }

    /// <summary>まとめている保存があれば今書く (入力欄を離れるとき・終了時)。</summary>
    internal void Flush() => _save.Flush();
}
