// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Diagnostics.CodeAnalysis;

namespace Meltype.Composition;

/// <summary>
/// プロセスで 1 回だけ読む同梱の辞書の入れ物 (要件 112)。<see cref="Lazy{T}"/> の ExecutionAndPublication なので、
/// 2 つのスレッドが同時に初めて読もうとしても、読むのは 1 回だけ (後から来た側は、先に読み始めた側が読み終わるのを待って同じものを受け取る)。
/// 読んだ回数を数える (先読みと最初の入力欄が重なっても二重に読んでいないことを、テストで確かめる)。
/// 読むときの例外は Lazy と同じく覚えておき、次からも同じ例外を投げる (今までの Lazy と同じ扱い)。
/// T の注釈は <see cref="Lazy{T}"/> の型引数と同じもの (無いと NativeAOT の刈り込みの解析が IL2091 を出す。Mac の dylib の刈り込みの検査で見る)。
/// </summary>
internal sealed class SharedLoad<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] T> where T : class
{
    private readonly Lazy<T> _value;
    private int _loadCount;

    public SharedLoad(Func<T> load) =>
        _value = new Lazy<T>(() =>
        {
            Interlocked.Increment(ref _loadCount);
            return load();
        }, LazyThreadSafetyMode.ExecutionAndPublication);

    public T Value => _value.Value;

    /// <summary>読み始めた回数 (読み終わる前に数える)。何度読まれても 1 を超えないはず。</summary>
    public int LoadCount => Volatile.Read(ref _loadCount);
}

/// <summary>
/// 最初の入力欄 (<see cref="MeltypeSession.CreateDefault"/>) で読む同梱の重い辞書 (意味・英訳) を、
/// IME の初期化 (meltype_init・meltype_init_mozc) の直後に裏のスレッドで読み始める (要件 112)。
/// 読むのは <see cref="MeaningDictionary.Load"/>・<see cref="TranslationDictionary.Load"/> と同じ共有の入れ物なので、候補・判定は変わらない。
/// 読んでいる途中で最初の入力欄が作られても二重には読まず、作る側はその読み終わりを待つ (先読みが無いときより待ちは増えない)。
/// 先読みの例外はログに残すだけで外へ出さない (IME を落とさない)。
/// </summary>
internal static class SessionWarmup
{
    /// <summary>先読みする辞書。CreateDefault が設定によらず必ず読むもの (利用者のファイルを読まない、同梱のものだけ)。</summary>
    internal static readonly (string Name, Action Load)[] DefaultLoads =
    [
        ("意味の辞書 (meanings.txt)", static () => _ = MeaningDictionary.Load()),
        ("英訳の辞書 (translations.txt)", static () => _ = TranslationDictionary.Load()),
    ];

    private static readonly Lazy<Task> Started = new(() => Run(DefaultLoads), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>先読みを始める。2 回目からは何もせず、1 回目の先読みを返す。例外を外へ出さない。</summary>
    public static Task Start()
    {
        try
        {
            return Started.Value;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"辞書の先読みを始められませんでした (最初の入力欄で読みます): {ex.Message}");
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// loads を順に裏のスレッド (スレッドプール) で読む。1 つが失敗しても残りは読む。返す Task は失敗の状態にならない
    /// (例外はログに残すだけ。裏のスレッドの例外はプロセスごと落とすため)。
    /// </summary>
    internal static Task Run(IReadOnlyList<(string Name, Action Load)> loads)
    {
        try
        {
            return Task.Run(() =>
            {
                foreach (var (name, load) in loads)
                {
                    try { load(); }
                    catch (Exception ex) { Diagnostics.Log.Warn($"{name}を先読みできませんでした: {ex.Message}"); }
                }
            });
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"辞書の先読みを始められませんでした (最初の入力欄で読みます): {ex.Message}");
            return Task.CompletedTask;
        }
    }
}
