// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Config;
using Meltype.Update;

namespace Meltype.Tests;

/// <summary>
/// 変異テスト (2026-12-16) で、演算子を変えても既存テストが落ちなかった箇所を固定する。
/// 対象: Backup.cs (復元の上書きと形式検査)、UpdateCheck.cs (リリース JSON の検査。ダウンロード先の検証を含む)。
/// </summary>
internal static class MutationGapTests
{
    private const string Sha = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";
    private const string Base = "https://github.com/whitewater-png/Meltype-for-Mac/releases/download/";

    private static string ReleaseJson(string version = "1.0.4", string? htmlUrl = "https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/v1.0.4-mac",
        string? url = "", string pad = "")
    {
        var tag = "v" + version + "-mac";
        if (url == "") url = $"{Base}{tag}/Meltype-mac-{version}.zip";
        var html = htmlUrl is null ? "" : $"\"html_url\":\"{htmlUrl}\",";
        var download = url is null ? "" : $",\"browser_download_url\":\"{url}\"";
        var padPart = pad.Length == 0 ? "" : $"\"pad\":\"{pad}\",";
        return $"{{{padPart}\"tag_name\":\"{tag}\",\"draft\":false,\"prerelease\":false,{html}" +
               $"\"assets\":[{{\"name\":\"Meltype-mac-{version}.zip\",\"size\":5000000{download},\"digest\":\"{Sha}\"}}]}}";
    }

    // ---- Backup ----

    [Test]
    public static void Backup_RestoreTwice_OverwritesBeforeRestoreFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "meltype-mutgap-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var target = Path.Combine(root, "target");
        try
        {
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(source, "userdict.txt"), "ゆきしろ\t雪代\n");
            var (content, _) = Backup.Create(source, "0.2.0");

            File.WriteAllText(Path.Combine(target, "userdict.txt"), "まえ\t前\n");
            Assert.Equal(1, Backup.Restore(content, target), "1 回目");
            Assert.Equal("まえ\t前\n", File.ReadAllText(Path.Combine(target, "userdict.txt.before-restore")), "1 回目の退避");

            // 2 回目: 退避ファイルが既にあっても失敗せず、直前の中身で上書きする
            File.WriteAllText(Path.Combine(target, "userdict.txt"), "つぎ\t次\n");
            Assert.Equal(1, Backup.Restore(content, target), "2 回目も戻せる");
            Assert.Equal("つぎ\t次\n", File.ReadAllText(Path.Combine(target, "userdict.txt.before-restore")), "2 回目の退避は直前の中身");
            Assert.Equal("ゆきしろ\t雪代\n", File.ReadAllText(Path.Combine(target, "userdict.txt")), "戻した中身");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Test]
    public static void Backup_NonObjectOrWrongFormat_ThrowsInvalidData()
    {
        // 形式の検査は InvalidDataException で知らせる (配列など、オブジェクトでない JSON でも別の例外にしない)
        foreach (var text in new[] { "[]", "[1,2]", "\"x\"", "{\"format\":\"other\"}", "{}" })
        {
            var threw = false;
            try { Backup.Inspect(Encoding.UTF8.GetBytes(text)); }
            catch (InvalidDataException) { threw = true; }
            Assert.True(threw, text + " は InvalidDataException");
        }
    }

    // ---- UpdateCheck ----

    [Test]
    public static void UpdateCheck_Baseline_NewerReleaseIsAccepted()
    {
        // 以降のテストの土台: 作った JSON が、そのままなら通る (これが通らないと「null になる」テストは何も検査しない)
        Assert.True(UpdateCheck.Evaluate(ReleaseJson(), "1.0.3") is not null, "基準の JSON は有効");
    }

    [Test]
    public static void UpdateCheck_HtmlUrlOutsideReleasePage_FallsBackToPrefix()
    {
        foreach (var html in new[] { "https://evil.example/releases", "https://github.com/someone-else/repo/releases", null })
        {
            var info = UpdateCheck.Evaluate(ReleaseJson(htmlUrl: html), "1.0.3");
            Assert.True(info is not null, "html_url が不正でも更新自体は有効: " + html);
            Assert.Equal(UpdateCheck.ReleasePagePrefix, info!.ReleaseUrl, "不正・欠落した html_url は固定のリリースページにする: " + html);
        }
        var good = UpdateCheck.Evaluate(ReleaseJson(), "1.0.3");
        Assert.True(good!.ReleaseUrl.StartsWith(UpdateCheck.ReleasePagePrefix + "/tag/", StringComparison.Ordinal), "正しい html_url はそのまま使う");
    }

    [Test]
    public static void UpdateCheck_MissingOrRelativeDownloadUrl_ReturnsNullWithoutThrowing()
    {
        Assert.True(UpdateCheck.Evaluate(ReleaseJson(url: null), "1.0.3") is null, "browser_download_url が無い");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson(url: "releases/download/v1.0.4-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "絶対 URL でない");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson(url: Base + "v1.0.4-mac/Meltype-mac-1.0.4.zip" + new string('a', 300)), "1.0.3") is null, "300 文字を超える URL");
    }

    [Test]
    public static void UpdateCheck_JsonSizeLimit_IsExactlyMaxJsonBytes()
    {
        var overhead = Encoding.UTF8.GetByteCount(ReleaseJson(pad: "x")) - 1;
        var atLimit = ReleaseJson(pad: new string('x', UpdateCheck.MaxJsonBytes - overhead));
        Assert.Equal(UpdateCheck.MaxJsonBytes, Encoding.UTF8.GetByteCount(atLimit), "ちょうど上限の長さに作れている");
        Assert.True(UpdateCheck.Evaluate(atLimit, "1.0.3") is not null, "ちょうど上限なら読む");

        var overLimit = ReleaseJson(pad: new string('x', UpdateCheck.MaxJsonBytes - overhead + 1));
        Assert.True(UpdateCheck.Evaluate(overLimit, "1.0.3") is null, "上限を 1 バイト超えたら読まない");

        Assert.True(UpdateCheck.Evaluate(ReleaseJson(pad: new string('x', 10_000)), "1.0.3") is not null, "数 KB のリリース JSON は読める (上限は 1 MB)");
    }

    [Test]
    public static void UpdateCheck_VersionShapes_AndComparisonOfDifferentLengths()
    {
        Assert.True(UpdateCheck.Evaluate(ReleaseJson("1.100000", htmlUrl: null), "1.0") is not null, "各桁 6 文字までは受ける");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson("1.1000000", htmlUrl: null), "1.0") is null, "桁が 7 文字なら受けない");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson("2.0", htmlUrl: null), "1.9") is not null, "2 個の数でも版として読む");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson("1.0.1", htmlUrl: null), "1.0.1.1") is null, "タグ側が短くても比べられ、今の版のほうが新しければ通知しない");
        Assert.True(UpdateCheck.Evaluate(ReleaseJson("1.0.1.1", htmlUrl: null), "1.0.1") is not null, "今の版が短くても比べられ、タグのほうが新しければ通知する");
    }
}
