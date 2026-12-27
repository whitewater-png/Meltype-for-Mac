// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Meltype.Tests;

/// <summary>
/// オブジェクトが持ち続けるメモリ (そこから参照をたどって届くものの大きさの合計) を数える。
/// プロセス全体の GC.GetTotalMemory の前後の差では測らない: 途中で作った一時的な文字列の跡 (すき間) など、辞書が持っていない分まで数え、
/// 先に走ったテストの残りが途中で片づくとその分だけ減るので、同じ辞書でも 3.7〜13.9 MB と動いた。たどって数えれば、GC の状態・ほかのテストに左右されない。
/// 数えないもの: 静的なフィールドだけが持つもの・アンマネージドのメモリ。多次元の配列と InlineArray は、黙って少なく数えないように例外にする。
/// </summary>
internal static class HeldMemory
{
    // 64 ビットの .NET のオブジェクトの形: 見出し 8 + 型 8。配列はさらに長さ 8、文字列は長さ 4 と終わりの 0 の 2。大きさは 8 の倍数に切り上げる。
    private const long ObjectOverhead = 16;
    private const long ArrayOverhead = 24;
    private const long StringOverhead = 22;

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> ReferenceFields = new();
    private static readonly ConcurrentDictionary<Type, long> InstanceSizes = new();

    public static long BytesOf(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<object>();
        long total = 0;

        void Visit(object value)
        {
            // 型の情報 (Type など) は実行環境のもので、辞書が持つものではない。
            if (value is not MemberInfo && seen.Add(value)) pending.Push(value);
        }

        void VisitFields(object owner, Type type)
        {
            foreach (var field in FieldsWithReferences(type))
            {
                var value = field.GetValue(owner);
                if (value is null) continue;
                if (field.FieldType.IsValueType) VisitFields(value, value.GetType()); // 構造体は中に埋まっている (大きさは持ち主に入っている)
                else Visit(value);
            }
        }

        Visit(root);
        while (pending.TryPop(out var item))
        {
            var type = item.GetType();
            if (item is string text)
            {
                total += Align(StringOverhead + 2L * text.Length);
            }
            else if (item is Array array)
            {
                var element = type.GetElementType()!;
                if (!type.IsSZArray) throw new NotSupportedException($"多次元の配列は数えられない: {type}");
                total += Align(ArrayOverhead + (long)RuntimeHelpers.SizeOf(element.TypeHandle) * array.LongLength);
                if (element.IsValueType && FieldsWithReferences(element).Length == 0) continue;
                foreach (var value in array)
                {
                    if (value is null) continue;
                    if (element.IsValueType) VisitFields(value, value.GetType());
                    else Visit(value);
                }
            }
            else
            {
                total += InstanceSizes.GetOrAdd(type, SizeOfInstance);
                VisitFields(item, type);
            }
        }
        return total;
    }

    private static long Align(long bytes) => (bytes + 7) & ~7L;

    /// <summary>配列・文字列でないオブジェクトの大きさ (フィールドの大きさの合計。隙間の詰め方の差で、数バイトずれることがある)。</summary>
    private static long SizeOfInstance(Type type) =>
        Align(ObjectOverhead + Math.Max(8, InstanceFields(type).Sum(f => (long)RuntimeHelpers.SizeOf(f.FieldType.TypeHandle))));

    /// <summary>参照をたどる必要のあるフィールド (参照型か、中に参照を持つ構造体)。</summary>
    private static FieldInfo[] FieldsWithReferences(Type type) =>
        ReferenceFields.GetOrAdd(type, static t => InstanceFields(t).Where(f => HasReferences(f.FieldType)).ToArray());

    private static bool HasReferences(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsFunctionPointer) return false;
        return !type.IsValueType || FieldsWithReferences(type).Length > 0;
    }

    private static IEnumerable<FieldInfo> InstanceFields(Type type)
    {
        // 先頭の要素しかフィールドに見えないので、黙って少なく数えずに止める。
        if (type.IsDefined(typeof(InlineArrayAttribute), false)) throw new NotSupportedException($"InlineArray は数えられない: {type}");
        for (var t = type; t is not null; t = t.BaseType)
        {
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) yield return field;
        }
    }
}

/// <summary><see cref="HeldMemory"/> が正しく数えることを、.NET が実際に割り当てたバイト数と比べて確かめる。</summary>
internal static class HeldMemoryTests
{
    // 継承元の private なフィールドも数えることを見張る
    private abstract class NodeBase(string hidden)
    {
        private readonly string _hidden = hidden;
        public int HiddenLength => _hidden.Length;
    }

    private sealed class Node() : NodeBase(new string('h', 300))
    {
        public Node? Next;
        public string Name = "";
        public (string Text, int Number)[] Items = [];
        public (string Text, int Number)? Maybe;
    }

    [Test]
    public static void BytesOf_MatchesWhatTheRuntimeAllocated()
    {
        Same("int の配列", () => new int[1001]);
        Same("文字列", () => new string('あ', 1003));
        Same("文字列の配列", () => { var a = new string[500]; for (var i = 0; i < a.Length; i++) a[i] = new string('x', i + 1); return a; });
        Same("構造体の中の参照・入れ子", () => new Node
        {
            Name = new string('n', 7), Maybe = (new string('q', 50), 3), Items = [(new string('a', 100), 1), (new string('b', 101), 2)],
            Next = new Node { Name = new string('m', 8), Items = new (string, int)[9] },
        });
        Same("大きさを決めた Dictionary と List", () =>
        {
            var d = new Dictionary<int, List<(string, string)>>(300);
            for (var i = 0; i < 300; i++) d[i] = new List<(string, string)>(2) { (new string('k', i + 1), new string('v', 5)) };
            return d;
        });
    }

    [Test]
    public static void BytesOf_CountsSharedObjectsOnce_AndStopsOnCycles()
    {
        var text = new string('x', 10000);
        var one = HeldMemory.BytesOf(new[] { text, null });
        Assert.Equal(one, HeldMemory.BytesOf(new[] { text, text }), "同じ文字列は 1 回だけ数える");
        var node = new Node();
        var alone = HeldMemory.BytesOf(node);
        node.Next = node;
        Assert.Equal(alone, HeldMemory.BytesOf(node), "自分を指していても止まる");
    }

    private static void Same(string what, Func<object> make)
    {
        make(); // JIT・型の用意・静的な表を先に済ませる
        var before = GC.GetAllocatedBytesForCurrentThread();
        var made = make();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(allocated, HeldMemory.BytesOf(made), what);
    }
}
