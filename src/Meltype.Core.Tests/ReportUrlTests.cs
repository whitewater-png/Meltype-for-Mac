// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;

namespace Meltype.Tests;

internal static class ReportUrlTests
{
    [Test]
    public static void Fallback_ForMac_DoesNotGoToUpstream()
    {
        // 報告の URL を作れなかったときも、Mac 版の報告を本家へ誘導しない
        var mac = ProjectInfo.FallbackReportUrl("Mac");
        Assert.True(mac.StartsWith(ProjectInfo.MacSourceUrl, StringComparison.Ordinal) && !mac.Contains(ProjectInfo.SourceUrl, StringComparison.Ordinal), "Mac 版は Mac 版のリポジトリへ");
        Assert.True(ProjectInfo.FallbackReportUrl("Linux").StartsWith(ProjectInfo.SourceUrl, StringComparison.Ordinal), "Linux は今までどおり");
    }

    [Test]
    public static void Mac_OpensMacRepositoryIssues()
    {
        var url = ProjectInfo.ReportUrl("Mac", "1.0.1", "OS: macOS");
        Assert.True(url.StartsWith(ProjectInfo.MacSourceUrl + "/issues/new?template=1-bug.yml", StringComparison.Ordinal), "Mac の報告は Mac 版のリポジトリを開く: " + url);
        Assert.True(!url.Contains(ProjectInfo.SourceUrl, StringComparison.Ordinal), "本家のリポジトリは開かない: " + url);
        Assert.True(url.Contains("version=1.0.1", StringComparison.Ordinal), "版が入る: " + url);
        Assert.True(!url.Contains("プレビュー", StringComparison.Ordinal), "Mac 版の URL にプレビュー版を含めない: " + url);
    }

    [Test]
    public static void Environment_ForMac_OmitsPreviewLabel()
    {
        var macEnv = ProjectInfo.Environment(new Settings(), "Mac");
        Assert.True(macEnv.Contains("(Mac)", StringComparison.Ordinal), "Mac 版の実行環境に (Mac) が入る: " + macEnv);
        Assert.True(!macEnv.Contains("プレビュー版", StringComparison.Ordinal), "Mac 版の実行環境にプレビュー版を含めない: " + macEnv);
        var linuxEnv = ProjectInfo.Environment(new Settings(), "Linux");
        Assert.True(linuxEnv.Contains("(Linux、プレビュー版)", StringComparison.Ordinal), "Linux 版は従来どおり: " + linuxEnv);
    }

    [Test]
    public static void Other_StillOpensUpstreamIssues()
    {
        var url = ProjectInfo.ReportUrl("Windows 11", "1.0.0", "env");
        Assert.True(url.StartsWith(ProjectInfo.SourceUrl, StringComparison.Ordinal), "Mac 以外は従来どおり: " + url);
    }
}
