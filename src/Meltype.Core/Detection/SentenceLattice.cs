// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Reflection;
using System.Runtime.InteropServices;

namespace Meltype.Detection;

/// <summary>
/// 打った英字の並びを、日本語の語と英単語でいちばん軽くつなぐ区切りを探す (要件 183)。
/// 考え方と重みの値は、本家 V2 (meltype/Meltype 419986ef の KeyLattice.cs・KeyConnections.cs、GPL-3.0-or-later) から。
/// 語の重みは Mozc の辞書の単位 (500 で e 倍まれ)。データは tools/make-lattice.py が作る dictionaries/lattice.bin。
/// 1 つの語より広くみる判定なので、語ごとの判定 (CompositionDetector) と違う答えのときだけ、2 つの答えの重みを比べて使う。
/// </summary>
internal sealed unsafe class SentenceLattice
{
    private const int Never = 1_000_000;
    // 一覧に無い英単語・大文字で始まる名前・すべて大文字の略語・頭だけ大文字・途中に大文字
    private const int Unknown = 4600, LowerUnknown = 800, UnknownName = 3800, Acronym = 6000, OneCapital = 3300, Capitalized = 600, MixedCase = 3300, StrayCapital = 10000;
    private const int MaybeUnfinished = 2000, OneLetter = 6100, UnfinishedWord = 500, Alone = 550;
    // 日本語をあまり打たない綴り
    private const int CForK = 5000, CForT = 3000, SmallKana = 1600, V = 800, LoneN = 700;
    // 一覧に無い日本語の語と、その 1 音ごと。かなの打ちかけ
    private const int UnknownJapanese = 3900, UnknownKana = 2300, UnfinishedKana = 4500, UnfinishedReading = 4000, LongVowelAtStart = 5500;
    private const int LongestWord = 32;
    // use・on などを頭に付けた名前 (onclick)。英単語 + 空白 の後ろの英単語。英単語に続けて打った、つなぎにくい語と 1 文字
    private const int Prefixed = 1500, AfterEnglish = 1500, WordAfterWord = 1200, LetterAfterWord = 5000;
    // 1 文字だけの母音 (a・i・o) は、かなのことが多い
    private const int OneVowel = 2500;
    /// <summary>かなとしても読めるが、英単語の後ろに空白をはさんで打てば英語のことが多い語 (strict mode)。</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> s_nounsInJapanese = System.Collections.Frozen.FrozenSet.ToFrozenSet(["mode", "name", "node", "state", "page", "base", "date", "time", "data", "file", "image", "site", "role", "core", "api", "use", "code", "note", "game", "type", "table", "same", "one", "some", "home"]);
    private static readonly string[] s_prefixes = ["on", "use", "is", "has", "get", "set"];

    /// <summary>
    /// 読み・綴りの木。節は浅い順に並び、同じ親の子は続いて並ぶ。値の有る節・子の有る節・兄弟の先頭の節を 1 節 1 ビットで持つ:
    /// k 番目の「子の有る節」の子は、k 番目の「兄弟の先頭」から始まる。
    /// </summary>
    private readonly struct Trie
    {
        private readonly byte* _label;
        private readonly ulong* _value, _inner, _head;
        private readonly uint* _valueRank, _innerRank, _headRank, _headAt;

        /// <param name="first">データの中の、この木の 1 つ目の部分の番号。</param>
        public Trie(byte* data, uint* table, int first)
        {
            byte* At(int i) => data + table[(first + i) * 2];
            _label = At(0);
            _value = (ulong*)At(1);
            _valueRank = (uint*)At(2);
            _inner = (ulong*)At(3);
            _innerRank = (uint*)At(4);
            _head = (ulong*)At(5);
            _headRank = (uint*)At(6);
            _headAt = (uint*)At(7);
        }

        /// <summary>節 node の、記号 symbol の子。無ければ 0。</summary>
        public int Child(int node, int symbol)
        {
            if (!HasChildren(node)) return 0;
            var i = Head(Rank(_inner, _innerRank, node));
            do
            {
                if (_label[i] >= symbol) return _label[i] == symbol ? i : 0;
                i++;
            }
            while ((_head[i >> 6] >> (i & 63) & 1) == 0);
            return 0;
        }

        public int Value(int node) => (_value[node >> 6] >> (node & 63) & 1) == 0 ? -1 : Rank(_value, _valueRank, node);

        public bool HasChildren(int node) => (_inner[node >> 6] >> (node & 63) & 1) != 0;

        /// <summary>node より前にある印の数。</summary>
        private static int Rank(ulong* bits, uint* rank, int node) =>
            (int)rank[node >> 6] + System.Numerics.BitOperations.PopCount(bits[node >> 6] & ((1UL << (node & 63)) - 1));

        /// <summary>k 番目の「兄弟の先頭」の節。</summary>
        private int Head(int k)
        {
            // 64 個ごとの目印から始める。次の目印までは、二分探索するほど遠くない
            var word = _headAt[k >> 6];
            while (_headRank[word + 1] <= k) word++;
            var left = _head[word];
            for (var skip = k - (int)_headRank[word]; skip > 0; skip--) left &= left - 1;
            return (int)(word << 6) + System.Numerics.BitOperations.TrailingZeroCount(left);
        }
    }

    private readonly int _classes, _noun, _number;
    private readonly byte* _connect;
    private readonly ushort* _sides;
    private readonly short* _before, _after, _loose, _letters;
    private readonly Trie _japanese, _english;
    private readonly uint* _first;
    private readonly byte* _pairs, _englishCost;
    private readonly byte[] _code = new byte[0x100];
    /// <summary>辞書の品詞の組の後ろに置く、打った文字だけの組。</summary>
    private readonly int _classEnglish, _classHyphen, _classUnknown, _classUnfinished, _classHalf;

    private SentenceLattice(byte* data)
    {
        var head = (int*)data;
        (_classes, _noun, _number) = (head[1], head[2], head[3]);
        var table = (uint*)(data + 24);
        byte* At(int i) => data + table[i * 2];
        var letters = (ushort*)At(0);
        for (var i = 0; i < table[1] / 2; i++) _code[letters[i] & 0xFF] = (byte)(i + 1);
        _connect = At(1);
        _before = (short*)At(2);
        _after = (short*)At(3);
        _loose = (short*)At(4);
        _sides = (ushort*)At(5);
        _letters = (short*)At(6);
        _first = (uint*)At(7);
        _pairs = At(8);
        _englishCost = At(9);
        _japanese = new Trie(data, table, 10);
        _english = new Trie(data, table, 18);
        (_classEnglish, _classHyphen, _classUnknown, _classUnfinished, _classHalf) = (_classes, _classes + 1, _classes + 2, _classes + 3, _classes + 4);
    }

    private static readonly Lazy<SentenceLattice?> s_shared = new(Load);

    /// <summary>同梱のデータ。読めなければ null (語ごとの判定だけになる)。</summary>
    public static SentenceLattice? Shared => s_shared.Value;

    private static SentenceLattice? Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Meltype.dictionaries.lattice.bin");
        if (stream is null) return null;
        var copy = (byte*)NativeMemory.AlignedAlloc((nuint)stream.Length, 16);
        stream.ReadExactly(new Span<byte>(copy, (int)stream.Length));
        if (IsWhole(new ReadOnlySpan<byte>(copy, (int)stream.Length))) return new SentenceLattice(copy);
        NativeMemory.AlignedFree(copy);
        return null;
    }

    /// <summary>印と、26 個の組がどれもデータの中に収まっているか。</summary>
    internal static bool IsWhole(ReadOnlySpan<byte> data)
    {
        const int Tables = 26, Head = 24 + Tables * 8;
        if (data.Length < Head) return false;
        var head = MemoryMarshal.Cast<byte, uint>(data[..Head]);
        if (head[0] != 0x32544C4D || head[4] != Tables) return false;
        for (var i = 6; i < head.Length; i += 2) if (head[i] < Head || (long)head[i] + head[i + 1] > data.Length) return false;
        return true;
    }

    /// <summary>一覧にある英単語か。</summary>
    public bool IsListed(string word)
    {
        var node = 0;
        foreach (var c in word)
        {
            if (!char.IsAsciiLetter(c) || (node = _english.Child(node, (c | 0x20) - 'a' + 1)) == 0) return false;
        }
        return node != 0 && _english.Value(node) >= 0;
    }

    /// <summary>並びの前にあるもの。</summary>
    public enum Before { Nothing, Japanese, English, Number }

    public readonly record struct Piece(int Start, int End, bool IsEnglish);

    private struct Node
    {
        public int Start, End, Left, Right, Cost, Total, Previous;
        public bool English, Listed, Joins;
    }

    /// <summary>1 回の判定で使い回す場所 (入力のスレッドごと)。</summary>
    private sealed class Scratch
    {
        public Node[] Nodes = new Node[1024];
        public int Count;
        public List<int>[] At = [];
        public List<int>[] Ends = [];
        /// <summary>右の組ごとの、一覧の中の場所 + 1。使い終わったら 0 に戻す。</summary>
        public int[] Slot = [];
        public int[] Totals = [];
        public bool[] Reached = [];
        /// <summary>位置ごとの、そこから始まるかなと終わりの位置 (終わりが 0 ならまだ読んでいない、かなが null ならかなにならない)。</summary>
        public (string? Kana, int Stop)[] Units = [];
    }

    [ThreadStatic] private static Scratch? t_scratch;

    /// <summary>打った英字の並び 1 つ分。</summary>
    public ref struct Reading
    {
        private readonly SentenceLattice _of;
        private readonly string _raw, _lower;
        private readonly Before _before;
        private readonly bool _final;
        private readonly Scratch _scratch;
        private readonly int _cForK;

        internal Reading(SentenceLattice of, string raw, Before before, bool final)
        {
            (_of, _raw, _lower, _before, _final) = (of, raw, raw.ToLowerInvariant(), before, final);
            _scratch = t_scratch ??= new Scratch();
            _scratch.Count = 0;
            if (_scratch.At.Length <= raw.Length)
            {
                var old = _scratch.At.Length;
                Array.Resize(ref _scratch.At, raw.Length + 32);
                Array.Resize(ref _scratch.Ends, raw.Length + 32);
                _scratch.Reached = new bool[raw.Length + 32];
                _scratch.Units = new (string?, int)[raw.Length + 32];
                for (var i = old; i < _scratch.At.Length; i++) (_scratch.At[i], _scratch.Ends[i]) = ([], []);
            }
            for (var i = 0; i <= raw.Length; i++) _scratch.At[i].Clear();
            _cForK = CountCForK(_lower);
            Array.Clear(_scratch.Reached, 0, raw.Length + 1);
            Array.Clear(_scratch.Units, 0, raw.Length + 1);
            var reached = _scratch.Reached;
            reached[0] = true;
            for (var i = 0; i < raw.Length; i++)
            {
                if (!reached[i]) continue;
                var from = _scratch.Count;
                WordsAt(i);
                for (var n = from; n < _scratch.Count; n++) reached[_scratch.Nodes[n].End] = true;
            }
        }

        private static int CountCForK(string text)
        {
            var count = 0;
            for (var i = 0; i + 1 < text.Length; i++)
            {
                if (text[i] == 'k' && text[i + 1] is 'a' or 'u' or 'o') return CForK;
                if (text[i] == 'c' && IsVowel(text[i + 1])) count++;
            }
            return CForK / Math.Max(1, count);
        }

        private readonly void Add(int start, int end, int left, int right, int cost, bool english, bool listed = true, bool joins = false)
        {
            if (_scratch.Count == _scratch.Nodes.Length) Array.Resize(ref _scratch.Nodes, _scratch.Count * 2);
            _scratch.At[start].Add(_scratch.Count);
            _scratch.Nodes[_scratch.Count++] = new Node { Start = start, End = end, Left = left, Right = right, Cost = cost, English = english, Listed = listed, Joins = joins };
        }

        private readonly void WordsAt(int i)
        {
            var hasRomaji = Japanese(i);
            if (_raw[i] == '-') Add(i, i + 1, _of._classHyphen, _of._classHyphen, 0, true);
            else { English(i, hasRomaji); PrefixedName(i); }
        }

        private readonly void English(int start, bool beginsJapanese)
        {
            int node = 0, state = 0, spelling = 0, capitals = 0;
            // どこまでが、かなになる綴りか
            int kana = start, unusual = 0;
            var end = Math.Min(_raw.Length, start + LongestWord);
            for (var j = start + 1; j <= end; j++)
            {
                var c = _lower[j - 1];
                if (c is < 'a' or > 'z') return;
                var symbol = c - 'a' + 1;
                if (j == start + 1 || node != 0) node = _of._english.Child(node, symbol);
                spelling += _of._letters[state * 27 + symbol];
                state = state % 27 * 27 + symbol;
                if (_raw[j - 1] is >= 'A' and <= 'Z') capitals++;
                while (KanaAt(kana, out var unit, out var stop) && stop <= j) { unusual += Unusual(kana, stop); kana = stop; }
                var rest = _lower.AsSpan(kana, j - kana);
                var whole = rest is "" or "n" || rest.Length == 1 && j < _raw.Length && rest[0] == _lower[j] && !IsVowel(rest[0]);
                var unfinishedKana = !whole && j == _raw.Length && SentenceRomaji.IsPrefix(rest);
                var length = j - start;
                // かなの 1 文字目は、1 文字の語ではない (wakatta の w)
                var beginsKana = capitals == 0 && j < _raw.Length && IsVowel(_lower[j]);
                if (length == 1 && (beginsKana || capitals == 0 && KanaAt(start, out _, out var first) && first > j)) continue;
                var value = node == 0 ? -1 : _of._english.Value(node);
                int? known = value >= 0 ? _of._englishCost[value] * 50 : null;
                var last = j == _raw.Length;
                if (last && start == 0 && _before == Before.Nothing) known -= Alone;
                if (last && !_final && node != 0 && _of._english.HasChildren(node) && !(whole && beginsJapanese) && length >= 3) known = Math.Min(known ?? int.MaxValue, 6700 + UnfinishedWord);
                var unknown = Unknown + spelling + (last && !_final ? 0 : _of._letters[state * 27]);
                int? cost;
                if (length == 1 && capitals == 0) cost = OneLetter + (IsVowel(c) ? OneVowel : 0);
                else if (capitals == 0) cost = whole && unusual == 0 ? known : Math.Min(known ?? int.MaxValue, unfinishedKana && unusual == 0 ? unknown + MaybeUnfinished : unknown);
                else if (capitals == length)
                {
                    cost = Math.Min(known ?? int.MaxValue, length == 1 ? OneCapital : Acronym);
                    if (j < _raw.Length && _raw[j] is >= 'A' and <= 'Z') cost += StrayCapital;
                }
                else if (capitals > 1 || _raw[start] is not (>= 'A' and <= 'Z')) cost = known ?? unknown - LowerUnknown;
                else cost = known + Capitalized ?? UnknownName + spelling;
                if (start == 0 && _before == Before.English && length >= 3 && known <= 6000 && (!whole || s_nounsInJapanese.Contains(_lower[..j]))) cost -= AfterEnglish;
                if (cost is { } value1) Add(start, j, _of._classEnglish, _of._classEnglish, value1, true, listed: value >= 0 && length >= 2, joins: length >= 3 && (length >= 4 && value >= 0 && _raw[start] is >= 'A' and <= 'Z' || s_nounsInJapanese.Contains(_lower[start..j]) || !whole && !StartsLikeParticle(start)));
            }
        }

        private readonly bool StartsLikeParticle(int at)
        {
            if (at + 2 > _lower.Length) return true;
            return _lower.AsSpan(at, 2) is "de" or "no" or "to" or "ni" or "ha" or "ga" or "wo" or "mo" or "ya" or "yo" or "su" or "te" or "ka" or "na" or "ne" || _lower.AsSpan(at).StartsWith("made");
        }

        /// <summary>on・use・is などを英単語の頭に付けた名前 (onclick・usememo・ispending)。</summary>
        private readonly void PrefixedName(int start)
        {
            foreach (var prefix in s_prefixes)
            {
                if (!_lower.AsSpan(start).StartsWith(prefix)) continue;
                var node = 0;
                for (var j = start + prefix.Length; j < _raw.Length && j < start + LongestWord; j++)
                {
                    if (_lower[j] is < 'a' or > 'z' || (node = _of._english.Child(node, _lower[j] - 'a' + 1)) == 0) break;
                    if (j + 1 - start - prefix.Length < 4 || _of._english.Value(node) is not (>= 0 and var value)) continue;
                    Add(start, j + 1, _of._classEnglish, _of._classEnglish, _of._englishCost[value] * 50 + Prefixed, true);
                }
            }
        }

        // ---- 日本語

        private readonly bool KanaAt(int at, out string kana, out int stop)
        {
            ref var unit = ref _scratch.Units[at];
            if (unit.Stop == 0) unit = SentenceRomaji.UnitAt(_lower, at, out var read, out var end) ? (read, end) : (null, -1);
            (kana, stop) = (unit.Kana ?? "", unit.Stop);
            return unit.Kana is not null;
        }

        private readonly bool Japanese(int start)
        {
            if (KanaAt(start, out _, out _)) return Spell(start, start, 0, 0, 0);
            if (_raw[start] is '-') return false;
            var rest = _lower.AsSpan(start);
            if (rest is "n") Add(start, _raw.Length, _of._noun, _of._noun, 3000, false);
            else if (rest.Length <= 3 && SentenceRomaji.IsPrefix(rest)) Add(start, _raw.Length, _of._classUnfinished, _of._classUnfinished, UnfinishedKana + (_final ? 3000 : 0) + Unusual(start, _raw.Length), false);
            return true;
        }

        /// <param name="node">start から at までのかなの、読みの木の節 (一覧に無くなったら -1)。</param>
        private readonly bool Spell(int start, int at, int node, int length, int cost)
        {
            var begins = false;
            while (length < 24)
            {
                if (!KanaAt(at, out var kana, out var stop))
                {
                    if (length > 0 && _lower.AsSpan(at) is "n") (kana, stop) = ("ん", _raw.Length);
                    else
                    {
                        if (node > 0 && at < _raw.Length && _raw.Length - at <= 3 && SentenceRomaji.IsPrefix(_lower.AsSpan(at)) && _of._japanese.HasChildren(node))
                        {
                            Add(start, _raw.Length, _of._noun, _of._classUnfinished, 6500 + cost + UnfinishedReading + (_final ? 3000 : 0), false);
                            return true;
                        }
                        return begins || node > 0 && at == _raw.Length && _of._japanese.HasChildren(node);
                    }
                }
                // n 1 つで ん にする打ち方 (nihonno・senyou)
                else if (_lower[at] == 'n' && (kana is "ん" && stop == at + 2 && KanaAt(at + 1, out var after, out _) && after[0] is >= 'な' and <= 'の' || kana.Length == 2 && length > 0))
                {
                    var alone = Follow(node, "ん");
                    if (alone > 0) { Words(start, at + 1, alone, length + 1, cost + LoneN, false); begins |= Spell(start, at + 1, alone, length + 1, cost + LoneN); }
                }
                node = Follow(node, kana);
                cost += Unusual(at, stop);
                var first = length == 0;
                length += kana.Length;
                var any = node > 0 && Words(start, stop, node, length, cost, kana[^1] == 'っ' && stop < _raw.Length && _lower[stop] == _lower[stop - 1]);
                if (first) UnknownAt(start, stop, kana, cost, any);
                if (node <= 0) return begins;
                at = stop;
            }
            return begins;
        }

        private readonly int Follow(int node, string kana)
        {
            foreach (var c in kana)
            {
                if (node < 0) return -1;
                var code = _of._code[c & 0xFF];
                var next = code == 0 ? 0 : _of._japanese.Child(node, code);
                node = next == 0 ? -1 : next;
            }
            return node;
        }

        private readonly void UnknownAt(int start, int stop, string kana, int cost, bool known)
        {
            if (!known || !"ぁぃぅぇぉっゃゅょゎんー".Contains(kana[0])) Add(start, stop, _of._noun, _of._classUnknown, UnknownJapanese + UnknownKana * kana.Length + cost, false);
            Add(start, stop, _of._classUnknown, _of._classUnknown, UnknownKana * kana.Length + cost, false);
        }

        private readonly bool Words(int start, int stop, int node, int length, int cost, bool half)
        {
            var value = _of._japanese.Value(node);
            if (value < 0) return false;
            var pair = _of._pairs + _of._first[value >> 4] * 3;
            for (var skip = value & 15; skip > 0; pair += 3) skip -= pair[1] >> 7;
            for (var more = true; more; pair += 3)
            {
                more = pair[1] < 0x80;
                var sides = _of._sides + (pair[0] | (pair[1] & 0x7F) << 8) * 2;
                var own = pair[2] * 50;
                var loose = 0;
                if (start == 0 && _before == Before.Nothing)
                {
                    if (_raw[0] == '-') loose = LongVowelAtStart;
                    else if (stop < _raw.Length)
                    {
                        loose = _of._loose[sides[0]];
                        if (loose < 0 && !(cost == 0 && length >= 2 && own < 4000)) loose = 0;
                    }
                }
                Add(start, stop, sides[0], half ? _of._classHalf + sides[1] : sides[1], own + cost + loose, false);
            }
            return true;
        }

        private readonly int Unusual(int start, int end)
        {
            var cost = 0;
            for (var i = start; i < end; i++)
            {
                if (_raw[i] is >= 'A' and <= 'Z') cost += StrayCapital;
                cost += _lower[i] switch
                {
                    'c' when i + 1 < _raw.Length => IsVowel(_lower[i + 1]) ? _cForK : _lower[i + 1] == 'y' ? CForT : 0,
                    'x' when i + 1 < _raw.Length && _lower[i + 1] == 'n' => 0,
                    'x' or 'l' => SmallKana,
                    'v' => V,
                    _ => 0,
                };
            }
            return cost;
        }

        // ---- いちばん軽い道

        /// <summary>いちばん軽い区切り。Listed は、英語とした語がどれも一覧にあるか。allowed があれば、その区切り (英語 / 日本語) に合う語だけでつなぐ。つながらなければ null。</summary>
        public readonly (int Cost, List<Piece> Pieces, bool Listed)? Cheapest(ReadOnlySpan<Piece> allowed = default)
        {
            var width = _of._classHalf + _of._classes;
            var scratch = _scratch;
            if (scratch.Slot.Length < width) scratch.Slot = new int[width];
            for (var i = 0; i <= _raw.Length; i++) scratch.Ends[i].Clear();
            var nodes = scratch.Nodes;
            for (var i = 0; i < _raw.Length; i++)
            {
                if (i > 0 && scratch.Ends[i].Count == 0) continue;
                var ended = Best(scratch, i);
                foreach (var index in CollectionsMarshal.AsSpan(scratch.At[i]))
                {
                    ref var node = ref nodes[index];
                    if (!allowed.IsEmpty && !Allowed(allowed, node.Start, node.End, node.English)) continue;
                    var total = Never;
                    var previous = -1;
                    if (i == 0) total = Begin(node.Left);
                    else
                    {
                        foreach (var from in ended)
                        {
                            if (nodes[from].Total >= total) break;
                            var cost = nodes[from].Total + _of.Connect(nodes[from].Right, node.Left);
                            // 助詞と同じ綴りで始まる語 (request|made・github|devote) と、かなとしても読める語 (rin|go) は、英単語どうしをつなぎにくくする
                            if (node.English && nodes[from].English && node.Left == _of._classEnglish && nodes[from].Right == _of._classEnglish && !node.Joins) cost += node.End - node.Start == 1 ? LetterAfterWord : WordAfterWord;
                            if (cost < total) (total, previous) = (cost, from);
                        }
                    }
                    if (total >= Never) continue;
                    node.Total = total + node.Cost;
                    node.Previous = previous;
                    scratch.Ends[node.End].Add(index);
                }
            }
            int cheapest = Never, last = -1;
            foreach (var from in Best(scratch, _raw.Length))
            {
                var cost = nodes[from].Total + _of.Connect(nodes[from].Right, 0);
                if (cost < cheapest) (cheapest, last) = (cost, from);
            }
            if (last < 0) return null;
            var pieces = new List<Piece>();
            var listed = true;
            for (var at = last; at >= 0; at = nodes[at].Previous)
            {
                ref var node = ref nodes[at];
                listed &= node.Listed;
                if (pieces.Count > 0 && pieces[^1].IsEnglish == node.English) pieces[^1] = pieces[^1] with { Start = node.Start };
                else pieces.Add(new Piece(node.Start, node.End, node.English));
            }
            pieces.Reverse();
            return (cheapest, pieces, listed);
        }

        /// <summary>at で終わる語を、右の組ごとにいちばん軽い 1 つにして、軽い順に並べる。</summary>
        private static ReadOnlySpan<int> Best(Scratch scratch, int at)
        {
            var ends = scratch.Ends[at];
            var nodes = scratch.Nodes;
            var slot = scratch.Slot;
            var count = 0;
            for (var i = 0; i < ends.Count; i++)
            {
                var index = ends[i];
                ref var held = ref slot[nodes[index].Right];
                if (held == 0) { ends[count++] = index; held = count; }
                else if (nodes[ends[held - 1]].Total > nodes[index].Total) ends[held - 1] = index;
            }
            for (var i = 0; i < count; i++) slot[nodes[ends[i]].Right] = 0;
            var best = CollectionsMarshal.AsSpan(ends)[..count];
            if (scratch.Totals.Length < count) scratch.Totals = new int[count * 2];
            var totals = scratch.Totals.AsSpan(0, count);
            for (var i = 0; i < count; i++) totals[i] = nodes[best[i]].Total;
            totals.Sort(best);
            return best;
        }

        private static bool Allowed(ReadOnlySpan<Piece> pieces, int start, int end, bool english)
        {
            foreach (var piece in pieces)
            {
                if (start >= piece.End) continue;
                return piece.IsEnglish == english && start >= piece.Start && end <= piece.End;
            }
            return false;
        }

        private readonly int Begin(int left) => _before switch
        {
            Before.Number => _of.Connect(_of._number, left),
            Before.Japanese => Math.Min(_of.Connect(0, left), _of.Connect(_of._noun, left)),
            Before.English => Math.Min(_of.Connect(0, left), _of.Connect(_of._classEnglish, left)),
            _ => _of.Connect(0, left),
        };

        /// <summary>語ごとの判定が英語とした区間は、一覧に無くても英語としてつなげるようにする。</summary>
        public readonly void AllowEnglish(ReadOnlySpan<Piece> pieces)
        {
            foreach (var piece in pieces)
            {
                if (!piece.IsEnglish) continue;
                int state = 0, spelling = 0;
                for (var i = piece.Start; i < piece.End; i++)
                {
                    if (_lower[i] is < 'a' or > 'z') { spelling = -1; break; }
                    spelling += _of._letters[state * 27 + _lower[i] - 'a' + 1];
                    state = state % 27 * 27 + _lower[i] - 'a' + 1;
                }
                if (spelling >= 0) Add(piece.Start, piece.End, _of._classEnglish, _of._classEnglish, Unknown + spelling + _of._letters[state * 27] + MaybeUnfinished, true, listed: false);
            }
        }
    }

    public Reading Read(string raw, Before before, bool final) => new(this, raw, before, final);

    private int Connect(int right, int left)
    {
        if (right == _classUnknown)
        {
            if (left == _classUnknown) return 0;
            right = _noun;
        }
        var half = right >= _classHalf;
        if (half)
        {
            if (left == _classUnfinished) return 0;
            if (left >= _classes) return Never;
            right -= _classHalf;
        }
        if (left < _classes) return right < _classes ? _connect[right * _classes + left] * 50 : right == _classEnglish ? _after[left] : right == _classUnfinished && left == 0 ? 0 : Never;
        if (left == _classEnglish) return right < _classes ? _before[right] : right == _classEnglish ? 0 : right == _classHyphen ? 0 : Never;
        if (left == _classHyphen) return right == _classEnglish || right == _number ? 0 : Never;
        if (left == _classUnfinished) return right == _classHyphen || right == _classUnfinished ? Never : 0;
        return Never;
    }

    private static bool IsVowel(char c) => c is 'a' or 'i' or 'u' or 'e' or 'o';
}
