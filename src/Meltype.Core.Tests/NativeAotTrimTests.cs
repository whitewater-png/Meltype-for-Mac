// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Meltype.Tests;

/// <summary>
/// Mac 版の NativeAOT のライブラリ (src/Meltype.Mac.Native) の刈り込みの設定を、ファイルのテキストとして確かめる (要件 117)。
/// Core 全体を刈り込みの根にする設定 (TrimmerRootAssembly) を Mac のビルドでは外したので、
/// (1) Mac (osx) のビルドで Core を根にしていない (Linux は今までどおり根にする)、
/// (2) 刈り込みの警告 (IL2xxx・IL3xxx) を黙らせる設定・属性が無い、
/// (3) 刈り込みで壊れうる使い方 (reflection・埋め込みのリソース) が、要件 117 で調べた一覧から増えていない、を見る。
/// 刈り込みそのもの (dylib の中身) は、Mac の mac/build.sh と tools/check-mac-aot-settings.py でしか確かめられない。
/// リポジトリの外 (配布物) で動かしたときはファイルが無いので、何も確かめない (ExportsGuardTests と同じ)。
/// </summary>
internal static class NativeAotTrimTests
{
    /// <summary>Mac (osx) のビルドでは効かない、という条件 (Meltype.Mac.Native.csproj に書いたものと同じ文字)。</summary>
    private const string NotMacCondition = "!$(RuntimeIdentifier.StartsWith('osx'))";

    private static readonly string MacProject = Path.Combine("src", "Meltype.Mac.Native", "Meltype.Mac.Native.csproj");

    /// <summary>刈り込みで壊れうる使い方の型 (名前, 正規表現)。コメントの行 (// で始まる行) は見ない。</summary>
    private static readonly (string Name, string Pattern)[] Patterns =
    [
        ("型の名前から型を引く", @"\bType\.GetType\("),
        ("型から実体を作る", @"\bActivator\."),
        ("ジェネリックを実行時に作る", @"\.Make(?:GenericType|GenericMethod|ArrayType)\("),
        ("メンバーの一覧・取り出し", @"\.Get(?:Properties|Methods|Fields|Members|Constructors|Events|NestedTypes|Interfaces|Method|Field|Member|Constructor|Event|NestedType|Interface)\(|(?:typeof\([^)]*\)|GetType\(\))\.GetProperty\("),
        ("属性の読み取り", @"\.GetCustomAttributes?\b"),
        ("埋め込みのリソース", @"\.GetManifestResource\w*\("),
        ("dynamic", @"\bdynamic\b"),
        ("アセンブリの読み込み", @"\bAssembly\.Load\w*\("),
        ("名前でメンバーを呼ぶ", @"\.InvokeMember\("),
        ("Marshal の型情報", @"\bMarshal\.(?:SizeOf|PtrToStructure|StructureToPtr|GetDelegateForFunctionPointer|GetFunctionPointerForDelegate)\b"),
        ("式木のコンパイル", @"\bExpression\.Lambda\b"),
        ("刈り込みの注釈", @"\b(?:DynamicallyAccessedMembers|DynamicDependency|RequiresUnreferencedCode|RequiresDynamicCode)\b"),
    ];

    /// <summary>
    /// 要件 117 で調べて「Core を根にしなくても残る」と決めた使い方 (ファイル, 型の名前, 数, 理由)。
    /// 増やすときは、docs/requirements/117-aot-trim-root.md の一覧に足し、根が要るか (DynamicDependency などで個別に残すか) を決めてから足す。
    /// </summary>
    private static readonly (string File, string Name, int Count, string Reason)[] Allowed =
    [
        ("src/Meltype.Core/Config/ConfigSchema.cs", "メンバーの一覧・取り出し", 1,
            "typeof(Settings).GetProperties(Public | Instance) は NativeAOT の解析が読める形 (公開のプロパティを残す)。取れなくても try/catch で title を入れずに書き出す"),
        ("src/Meltype.Core/Config/ConfigSchema.cs", "属性の読み取り", 2,
            "上で残したプロパティの DisplayName / Description。Mac では check-mac-aot-settings.py が config.schema.json の title を見る"),
        ("src/Meltype.Core/Config/ProjectInfo.cs", "属性の読み取り", 1,
            "アセンブリの AssemblyInformationalVersion (不具合報告の URL の版)。取れなければ ? になるだけ。Mac では check-mac-aot-settings.py が版を見る"),
        ("src/Meltype.Core/Detection/WordList.cs", "埋め込みのリソース", 4,
            "埋め込みの辞書 (dictionaries/*.txt)。埋め込みのリソースは刈り込まれない"),
        ("src/Meltype.Core/Detection/SentenceLattice.cs", "埋め込みのリソース", 1,
            "文全体の判定のデータ (dictionaries/lattice.bin。要件 183)。埋め込みのリソースは刈り込まれない。無ければ語ごとの判定だけになる"),
        ("src/Meltype.Core/Composition/KanjiLattice.cs", "埋め込みのリソース", 1,
            "漢字の候補を選び直すデータ (dictionaries/kanji.bin。要件 185)。埋め込みのリソースは刈り込まれない。無ければ変換エンジンの順番のままになる"),
        ("src/Meltype.Core/Composition/SessionWarmup.cs", "刈り込みの注釈", 1,
            "SharedLoad<T> の T に Lazy<T> と同じ DynamicallyAccessedMembers(PublicParameterlessConstructor) (要件 112。無いと IL2091)。残るのは使う型の引数なしの公開コンストラクターだけ"),
    ];

    [Test]
    public static void MacNative_DoesNotRootWholeCoreOnMac()
    {
        if (RepoRoot() is not { } root) return;
        var project = XDocument.Load(Path.Combine(root, MacProject));
        var roots = project.Descendants("TrimmerRootAssembly").ToList();
        foreach (var item in roots)
        {
            var conditions = item.AncestorsAndSelf().Select(e => (string?)e.Attribute("Condition")).OfType<string>().ToList();
            Assert.True(conditions.Contains(NotMacCondition),
                $"TrimmerRootAssembly Include=\"{(string?)item.Attribute("Include")}\" が Mac (osx) のビルドでも効く (要件 117 で外した。条件: {string.Join(" / ", conditions)})");
        }
        // Linux 版 (linux/build.sh) は同じ csproj を使う。Linux では確かめられないので、今までどおり Core を根にしておく。
        Assert.True(roots.Any(r => (string?)r.Attribute("Include") == "Meltype.Core"),
            "Linux のビルドでは今までどおり Core を根にする (TrimmerRootAssembly Include=\"Meltype.Core\" に Mac 以外の条件を付けて残す)");
    }

    [Test]
    public static void MacNative_DoesNotSilenceTrimWarnings()
    {
        if (RepoRoot() is not { } root) return;
        var problems = new List<string>();
        var projects = new[]
        {
            MacProject,
            Path.Combine("src", "Meltype.Core", "Meltype.Core.csproj"),
            "Directory.Build.props", "Directory.Build.targets",
            Path.Combine("src", "Directory.Build.props"), Path.Combine("src", "Directory.Build.targets"),
        };
        foreach (var relative in projects)
        {
            var path = Path.Combine(root, relative);
            if (!File.Exists(path)) continue;
            foreach (var element in XDocument.Load(path).Descendants())
            {
                var name = element.Name.LocalName;
                var value = element.Value.Trim();
                if (name is "SuppressTrimAnalysisWarnings" or "SuppressAotAnalysisWarnings")
                    problems.Add($"{relative}: <{name}> (刈り込みの警告を黙らせる)");
                else if ((name is "EnableTrimAnalyzer" or "EnableAotAnalyzer") && value.Equals("false", StringComparison.OrdinalIgnoreCase))
                    problems.Add($"{relative}: <{name}>false (解析を止める)");
                else if ((name is "TrimmerSingleWarn" or "IlcSingleWarn") && value.Equals("true", StringComparison.OrdinalIgnoreCase))
                    problems.Add($"{relative}: <{name}>true (警告をアセンブリごとに 1 つへまとめて、中身を見えなくする)");
                else if (name == "NoWarn" && Regex.IsMatch(value, @"\bIL[23]\d{3}\b"))
                    problems.Add($"{relative}: <NoWarn>{value} (刈り込みの警告を黙らせる)");
            }
        }
        foreach (var (relative, line, text) in SourceLines(root))
        {
            if (Regex.IsMatch(text, @"\bUnconditionalSuppressMessage\b|#pragma\s+warning\s+disable\s+IL[23]\d{3}|SuppressMessage\(\s*""(?:Trimming|AOT|ReflectionAnalysis|AotAnalysis)"""))
                problems.Add($"{relative}:{line}: 刈り込みの警告を黙らせる属性・指示: {text.Trim()}");
        }
        Assert.True(problems.Count == 0, "刈り込みの警告 (IL2xxx・IL3xxx) を黙らせている:\n" + string.Join("\n", problems));
    }

    [Test]
    public static void MacNative_TrimSensitiveUsesMatchReviewedList()
    {
        if (RepoRoot() is not { } root) return;
        var found = new Dictionary<(string File, string Name), List<string>>();
        foreach (var (relative, line, text) in SourceLines(root))
        {
            foreach (var (name, pattern) in Patterns)
            {
                var count = Regex.Matches(text, pattern).Count;
                if (count == 0) continue;
                var key = (relative, name);
                if (!found.TryGetValue(key, out var lines)) found[key] = lines = [];
                for (var i = 0; i < count; i++) lines.Add($"{line}: {text.Trim()}");
            }
        }
        // 読み取りが空振りしていないこと (0 件で素通りしない)。
        Assert.True(found.Count > 0, "刈り込みで壊れうる使い方を 1 つも読めなかった (Core・Mac.Native のソースを読めていない)");

        var problems = new List<string>();
        var allowed = Allowed.ToDictionary(a => (a.File, a.Name));
        foreach (var (key, lines) in found.OrderBy(f => f.Key.File, StringComparer.Ordinal))
        {
            if (!allowed.TryGetValue(key, out var a))
                problems.Add($"{key.File}: {key.Name} が {lines.Count} 件 (調べた一覧に無い):\n    " + string.Join("\n    ", lines));
            else if (a.Count != lines.Count)
                problems.Add($"{key.File}: {key.Name} が {lines.Count} 件 (調べた一覧は {a.Count} 件):\n    " + string.Join("\n    ", lines));
        }
        foreach (var a in Allowed)
            if (!found.ContainsKey((a.File, a.Name))) problems.Add($"{a.File}: {a.Name} が無くなった (一覧から消す)");
        Assert.True(problems.Count == 0,
            "刈り込みで壊れうる使い方が、要件 117 で調べた一覧と違う。docs/requirements/117-aot-trim-root.md の一覧に足し、根が要るかを決めてから Allowed を直す:\n"
            + string.Join("\n", problems));
    }

    /// <summary>Core と Mac.Native の .cs の行 (リポジトリからの相対パス (/ 区切り), 行番号, 文字)。bin・obj と、// で始まる行は除く。</summary>
    private static IEnumerable<(string File, int Line, string Text)> SourceLines(string root)
    {
        foreach (var project in new[] { "Meltype.Core", "Meltype.Mac.Native" })
        {
            var directory = Path.Combine(root, "src", project);
            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Split('/').Any(part => part is "bin" or "obj")) continue;
                var number = 0;
                foreach (var text in File.ReadLines(file))
                {
                    number++;
                    if (text.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                    yield return (relative, number, text);
                }
            }
        }
    }

    private static string? RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, MacProject))) directory = directory.Parent;
        return directory?.FullName;
    }
}
