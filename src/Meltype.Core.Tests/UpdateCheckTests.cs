// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Update;

namespace Meltype.Tests;

/// <summary>更新の判定 (UpdateCheck.Evaluate) のテスト。ネットワークには出ず、JSON の文字列だけを渡す。</summary>
internal static class UpdateCheckTests
{
    private const string Sha = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";
    private const string Base = "https://github.com/whitewater-png/Meltype-for-Mac/releases/download/";

    private static string Json(string tag = "v1.0.4-mac", string version = "1.0.4", bool draft = false, bool prerelease = false,
        string? url = null, string? digest = Sha, long size = 5_000_000, string? name = null, string? body = null, string? htmlUrl = null)
    {
        url ??= $"{Base}{tag}/Meltype-mac-{version}.zip";
        name ??= $"Meltype-mac-{version}.zip";
        var digestPart = digest is null ? "" : $",\"digest\":\"{digest}\"";
        var bodyPart = body is null ? "" : $",\"body\":{System.Text.Json.JsonSerializer.Serialize(body)}";
        var releaseUrlJson = System.Text.Json.JsonSerializer.Serialize(htmlUrl ?? $"https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/{tag}");
        return $"{{\"tag_name\":\"{tag}\",\"draft\":{(draft ? "true" : "false")},\"prerelease\":{(prerelease ? "true" : "false")}," +
               $"\"html_url\":{releaseUrlJson}{bodyPart}," +
               $"\"assets\":[{{\"name\":\"other.txt\",\"size\":1}},{{\"name\":\"{name}\",\"size\":{size},\"browser_download_url\":\"{url}\"{digestPart}}}]}}";
    }

    [Test]
    public static void Newer_ReturnsInfo()
    {
        var info = UpdateCheck.Evaluate(Json(), "1.0.3");
        Assert.True(info is not null, "新しい版は有効");
        Assert.Equal("1.0.4", info!.Version);
        Assert.Equal(5_000_000L, info.Size);
        Assert.Equal(Sha["sha256:".Length..].ToLowerInvariant(), info.Sha256);
        Assert.True(info.DownloadUrl.EndsWith("/Meltype-mac-1.0.4.zip", StringComparison.Ordinal), "URL: " + info.DownloadUrl);
        Assert.True(info.ReleaseUrl.Contains("/releases/tag/v1.0.4-mac", StringComparison.Ordinal), "リリースページ: " + info.ReleaseUrl);
        Assert.Equal(5, info.ToLines().Split('\n').Length);
    }

    /// <summary>新しく入れる人用の、モデル入りの zip (要件 195) が前後どちらに並んでいても、今までの更新用の zip を選ぶ。モデル入りしか無ければ案内しない。</summary>
    [Test]
    public static void ModelBundledZip_IsNeverChosen()
    {
        static string Asset(string name, long size) =>
            $"{{\"name\":\"{name}\",\"size\":{size},\"browser_download_url\":\"{Base}v1.0.4-mac/{name}\",\"digest\":\"{Sha}\"}}";
        static string Release(params string[] assets) =>
            $"{{\"tag_name\":\"v1.0.4-mac\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/v1.0.4-mac\",\"assets\":[{string.Join(",", assets)}]}}";
        var update = Asset("Meltype-mac-1.0.4.zip", 44_000_000);
        var bundled = Asset("Meltype-mac-with-model-1.0.4.zip", 116_000_000);
        var dmg = Asset("Meltype-mac-1.0.4.dmg", 115_000_000);
        foreach (var json in new[] { Release(bundled, dmg, update), Release(update, bundled, dmg) })
        {
            var info = UpdateCheck.Evaluate(json, "1.0.3");
            Assert.True(info is not null && info.DownloadUrl.EndsWith("/Meltype-mac-1.0.4.zip", StringComparison.Ordinal) && info.Size == 44_000_000, "更新用の zip: " + info?.DownloadUrl);
        }
        Assert.True(UpdateCheck.Evaluate(Release(bundled, dmg), "1.0.3") is null, "更新用の zip が無ければ案内しない");
    }

    [Test]
    public static void SameOrOlder_ReturnsNull()
    {
        Assert.True(UpdateCheck.Evaluate(Json(), "1.0.4") is null, "同じ版は通知しない");
        Assert.True(UpdateCheck.Evaluate(Json(), "1.0.5") is null, "今の版のほうが新しいなら通知しない");
        Assert.True(UpdateCheck.Evaluate(Json(), "1.1.0") is null, "マイナーが上なら通知しない");
    }

    [Test]
    public static void Compare_IsNumeric()
    {
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.10-mac", "1.0.10"), "1.0.9") is not null, "1.0.10 は 1.0.9 より新しい (文字列比較ではない)");
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.9-mac", "1.0.9"), "1.0.10") is null, "1.0.9 は 1.0.10 より古い");
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.0.1", "1.0.0.1"), "1.0.0") is not null, "桁が足りない側は 0 とみなす");
    }

    [Test]
    public static void DraftAndPrerelease_AreIgnored()
    {
        Assert.True(UpdateCheck.Evaluate(Json(prerelease: true), "1.0.3") is null, "prerelease は無視");
        Assert.True(UpdateCheck.Evaluate(Json(draft: true), "1.0.3") is null, "draft は無視");
    }

    [Test]
    public static void NoDigest_Or_BadDigest_IsNotUpdatable()
    {
        Assert.True(UpdateCheck.Evaluate(Json(digest: null), "1.0.3") is null, "digest が無ければ更新不可");
        Assert.True(UpdateCheck.Evaluate(Json(digest: "sha256:abc"), "1.0.3") is null, "桁が足りない digest は更新不可");
        Assert.True(UpdateCheck.Evaluate(Json(digest: "sha1:" + new string('a', 64)), "1.0.3") is null, "sha256 以外は更新不可");
        Assert.True(UpdateCheck.Evaluate(Json(digest: "sha256:" + new string('g', 64)), "1.0.3") is null, "16 進でない digest は更新不可");
    }

    [Test]
    public static void ForeignUrl_IsRejected()
    {
        Assert.True(UpdateCheck.Evaluate(Json(url: "https://evil.example.com/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "別ホストは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: "https://github.com/someone-else/Meltype-for-Mac/releases/download/v1.0.4-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "別リポジトリは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: "http://github.com/whitewater-png/Meltype-for-Mac/releases/download/v1.0.4-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "http は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/other.zip"), "1.0.3") is null, "URL の末尾のファイル名が違えば不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/Meltype-mac-1.0.4.zip?x=1"), "1.0.3") is null, "クエリ付きは不可");
    }

    [Test]
    public static void TrickyUrls_AreRejected()
    {
        var good = Base + "v1.0.4-mac/Meltype-mac-1.0.4.zip";
        Assert.True(UpdateCheck.Evaluate(Json(url: good), "1.0.3") is not null, "基準の URL は有効");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/../v1.0.3-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "../ は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/%2e%2e/x/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "%2e%2e は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/Meltype-mac-1.0.4%2ezip"), "1.0.3") is null, "パーセントエンコードは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac\\Meltype-mac-1.0.4.zip"), "1.0.3") is null, "バックスラッシュは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/Meltype-mac-1.0.4.zip\n"), "1.0.3") is null, "改行は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.4-mac/Meltype-mac-1.0.4.zip "), "1.0.3") is null, "空白は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: Base + "v1.0.3-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "別タグのパスは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: "https://github.com/whitewater-png/Meltype-for-Mac2/releases/download/v1.0.4-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "別リポジトリは不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: "https://github.com:8443/whitewater-png/Meltype-for-Mac/releases/download/v1.0.4-mac/Meltype-mac-1.0.4.zip"), "1.0.3") is null, "ポート指定は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: good + "#a"), "1.0.3") is null, "fragment は不可");
        Assert.True(UpdateCheck.Evaluate(Json(url: good.Replace("github.com", "github.com@evil.example")), "1.0.3") is null, "ユーザー情報は不可");
    }

    [Test]
    public static void AssetNameMismatch_Or_Missing_IsRejected()
    {
        Assert.True(UpdateCheck.Evaluate(Json(name: "Meltype-mac-1.0.5.zip"), "1.0.3") is null, "タグの版と資産名が違えば不可");
        Assert.True(UpdateCheck.Evaluate("{\"tag_name\":\"v1.0.4\",\"assets\":[]}", "1.0.3") is null, "資産が無ければ不可");
        Assert.True(UpdateCheck.Evaluate("{\"tag_name\":\"v1.0.4\"}", "1.0.3") is null, "assets が無ければ不可");
    }

    [Test]
    public static void Size_Limits()
    {
        Assert.True(UpdateCheck.Evaluate(Json(size: UpdateCheck.MaxAssetSize), "1.0.3") is not null, "ちょうど上限は有効");
        Assert.True(UpdateCheck.Evaluate(Json(size: UpdateCheck.MaxAssetSize + 1), "1.0.3") is null, "上限超過は不可");
        Assert.True(UpdateCheck.Evaluate(Json(size: 0), "1.0.3") is null, "0 バイトは不可");
    }

    [Test]
    public static void BrokenJson_ReturnsNull_WithoutThrowing()
    {
        Assert.True(UpdateCheck.Evaluate("{ not json", "1.0.3") is null, "壊れた JSON");
        Assert.True(UpdateCheck.Evaluate("", "1.0.3") is null, "空");
        Assert.True(UpdateCheck.Evaluate(null, "1.0.3") is null, "null");
        Assert.True(UpdateCheck.Evaluate("[1,2]", "1.0.3") is null, "配列");
        Assert.True(UpdateCheck.Evaluate("{\"tag_name\":5,\"assets\":\"x\"}", "1.0.3") is null, "型違い");
        Assert.True(UpdateCheck.Evaluate(Json(), "abc") is null, "今の版が読めなければ判定しない");
        Assert.True(UpdateCheck.Evaluate(Json(), null) is null, "今の版が null なら判定しない");
    }

    [Test]
    public static void TooLargeJson_IsRejected()
    {
        var big = Json().TrimEnd('}') + ",\"pad\":\"" + new string('x', UpdateCheck.MaxJsonBytes) + "\"}";
        Assert.True(UpdateCheck.Evaluate(big, "1.0.3") is null, "1MB を超える JSON は読まない");
    }

    [Test]
    public static void TagFormats()
    {
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.4", "1.0.4"), "1.0.3") is not null, "v1.0.4");
        Assert.True(UpdateCheck.Evaluate(Json("1.0.4", "1.0.4"), "1.0.3") is not null, "v なし");
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.4-beta", "1.0.4"), "1.0.3") is null, "-beta は不可");
        Assert.True(UpdateCheck.Evaluate(Json("latest", "1.0.4"), "1.0.3") is null, "数字でないタグは不可");
        Assert.True(UpdateCheck.Evaluate(Json("v1", "1"), "1.0.3") is null, "桁が 1 つだけは不可");
        Assert.True(UpdateCheck.Evaluate(Json("v1.0.4-mac-extra", "1.0.4"), "1.0.3") is null, "余計な後ろは不可");
        Assert.True(UpdateCheck.Evaluate(Json("v99999999999.0.0", "99999999999.0.0"), "1.0.3") is null, "桁あふれは不可");
    }

    [Test]
    public static void ReleaseBody_MissingOrBlank_KeepsFiveLines()
    {
        var info1 = UpdateCheck.Evaluate(Json(body: null), "1.0.3")!;
        Assert.Equal("", info1.Summary);
        Assert.Equal(5, info1.ToLines().Split('\n').Length);

        var info2 = UpdateCheck.Evaluate(Json(body: "   \r\n\t  "), "1.0.3")!;
        Assert.Equal("", info2.Summary);
        Assert.Equal(5, info2.ToLines().Split('\n').Length);
    }

    [Test]
    public static void ReleaseBody_Summary_StripsMarkdownUrlsHtmlAndControlChars()
    {
        var raw = "## 新しい機能\r\n" +
                  "![screen](https://example.com/shot.png)\n" +
                  "- **Zenzai** を `GPU` で高速化 ([詳細](https://github.com/whitewater-png/Meltype-for-Mac/pull/65))\n" +
                  "- 直接リンク https://evil.example.com/phish?x=1 を除去\n" +
                  "- <b>HTML</b>と\u0007制御\u202e文字\u2066を除去\n" +
                  "> 引用の行\n" +
                  "```bash\nbrew upgrade\n```\n";
        var info = UpdateCheck.Evaluate(Json(body: raw), "1.0.3")!;
        Assert.True(info.Summary.Contains("新しい機能", StringComparison.Ordinal), "見出し本文を残す: " + info.Summary);
        Assert.True(info.Summary.Contains("Zenzai を GPU で高速化 (詳細)", StringComparison.Ordinal), "強調・コード・リンク名を整形: " + info.Summary);
        Assert.True(info.Summary.Contains("HTMLと制御文字を除去", StringComparison.Ordinal), "HTML・制御文字・Bidi を除去: " + info.Summary);
        Assert.True(!info.Summary.Contains("http", StringComparison.OrdinalIgnoreCase), "URL を残さない: " + info.Summary);
        Assert.True(!info.Summary.Contains("<b>", StringComparison.Ordinal), "HTML タグを残さない: " + info.Summary);
        Assert.True(!info.Summary.Contains("![", StringComparison.Ordinal), "画像記法を残さない: " + info.Summary);
        Assert.True(!info.Summary.Contains("```", StringComparison.Ordinal), "フェンス記号を残さない: " + info.Summary);
        Assert.True(!info.Summary.Contains('\u0007') && !info.Summary.Contains('\u202e') && !info.Summary.Contains('\u2066'), "制御文字・Bidi 文字を残さない");
        var lines = info.ToLines().Split('\n');
        Assert.True(lines.Length > 5, "要約があるときは 6 行目以降に出る");
        Assert.Equal("1.0.4", lines[0]);
    }

    [Test]
    public static void ReleaseBody_Summary_IsTruncatedByLengthAndLines()
    {
        var longText = string.Join("\n", Enumerable.Range(1, 20).Select(i => $"- 変更点 {i}: " + new string('あ', 40)));
        var info = UpdateCheck.Evaluate(Json(body: longText), "1.0.3")!;
        Assert.True(info.Summary.Length <= UpdateCheck.MaxSummaryChars, $"長さ上限: {info.Summary.Length}");
        Assert.True(info.Summary.EndsWith("…", StringComparison.Ordinal), "切り詰め時は … で終わる: " + info.Summary);
        Assert.True(info.Summary.Split('\n').Length <= UpdateCheck.MaxSummaryLines, "行数上限");

        var manyShortLines = string.Join("\n", Enumerable.Range(1, 20).Select(i => $"- 項目{i}"));
        var info2 = UpdateCheck.Evaluate(Json(body: manyShortLines), "1.0.3")!;
        Assert.True(info2.Summary.Split('\n').Length <= UpdateCheck.MaxSummaryLines, $"行数上限: {info2.Summary.Split('\n').Length}");
        Assert.True(info2.Summary.EndsWith("…", StringComparison.Ordinal), "行数切り詰め時も … で終わる");

        // 1 行で MaxSummaryChars (600) を超えるケース (長さ上限を確実に踏む)
        var singleLong = new string('あ', 700);
        var info3 = UpdateCheck.Evaluate(Json(body: singleLong), "1.0.3")!;
        Assert.Equal(UpdateCheck.MaxSummaryChars, info3.Summary.Length);
        Assert.True(info3.Summary.EndsWith("…", StringComparison.Ordinal), "長さ切り詰め時は … で終わる");

        // 599/600 文字境界にサロゲートペア (🎉 = 2 char) が来ても孤立サロゲートを残さない
        var surrogateEdge = new string('あ', UpdateCheck.MaxSummaryChars - 2) + "🎉🎉🎉";
        var info4 = UpdateCheck.Evaluate(Json(body: surrogateEdge), "1.0.3")!;
        Assert.True(info4.Summary.Length <= UpdateCheck.MaxSummaryChars, $"サロゲート境界長さ: {info4.Summary.Length}");
        Assert.True(info4.Summary.EndsWith("…", StringComparison.Ordinal), "サロゲート境界も … で終わる");
        for (var i = 0; i < info4.Summary.Length; i++)
        {
            if (char.IsHighSurrogate(info4.Summary[i]))
                Assert.True(i + 1 < info4.Summary.Length && char.IsLowSurrogate(info4.Summary[i + 1]), "孤立上位サロゲート無し");
            if (char.IsLowSurrogate(info4.Summary[i]))
                Assert.True(i > 0 && char.IsHighSurrogate(info4.Summary[i - 1]), "孤立下位サロゲート無し");
        }
    }

    [Test]
    public static void ReleaseUrl_WithNewlineOrTraversal_FallsBackToSafePrefix()
    {
        var injected = UpdateCheck.Evaluate(Json(htmlUrl: "https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/v1.0.4-mac\n今すぐ https://evil.example/phish を開く"), "1.0.3")!;
        Assert.Equal(UpdateCheck.ReleasePagePrefix, injected.ReleaseUrl);
        Assert.Equal(5, injected.ToLines().Split('\n').Length);

        var withCr = UpdateCheck.Evaluate(Json(htmlUrl: "https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/v1.0.4-mac\r"), "1.0.3")!;
        Assert.Equal(UpdateCheck.ReleasePagePrefix, withCr.ReleaseUrl);

        var traversal = UpdateCheck.Evaluate(Json(htmlUrl: "https://github.com/whitewater-png/Meltype-for-Mac/releases/../../evil"), "1.0.3")!;
        Assert.Equal(UpdateCheck.ReleasePagePrefix, traversal.ReleaseUrl);
    }

    [Test]
    public static void ReleaseBody_Summary_BlocksUrlBypassAndPathologicalInputs()
    {
        var bypass = "- [https://evil.example/phish](https://example.com)\n" +
                     "- [詳細 https://evil.example/a](https://example.com)\n" +
                     "- `https`://evil.example/split\n" +
                     "- ht**tp**s://evil.example/bold\n" +
                     "[![badge](https://img.example/a.png)](https://example.com)\n" +
                     "- macOS < 13.3 では動かず >= 13.3 が必要\n";
        var info = UpdateCheck.Evaluate(Json(body: bypass), "1.0.3")!;
        Assert.True(!info.Summary.Contains("http", StringComparison.OrdinalIgnoreCase), "回避パターンでも URL を残さない: " + info.Summary);
        Assert.True(!info.Summary.Contains("badge", StringComparison.Ordinal), "画像付きリンクも除去: " + info.Summary);
        Assert.True(info.Summary.Contains("詳細", StringComparison.Ordinal), "リンク表示名の非 URL 部分は残す: " + info.Summary);
        Assert.True(info.Summary.Contains("macOS < 13.3 では動かず >= 13.3 が必要", StringComparison.Ordinal), "不等号は HTML タグとして消さない: " + info.Summary);

        // 32KB 級の病的入力 (# / < / [ の連続) が O(N) で即座に終わること
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var s1 = UpdateCheck.SummarizeBody(new string('#', 32_000) + " タイトル");
        var s2 = UpdateCheck.SummarizeBody(new string('<', 32_000));
        var s3 = UpdateCheck.SummarizeBody(new string('[', 32_000));
        sw.Stop();
        Assert.True(s1.Contains("タイトル", StringComparison.Ordinal), "32KB の # 後でも見出しを拾える");
        Assert.True(s2.Length <= UpdateCheck.MaxSummaryChars && s3.Length <= UpdateCheck.MaxSummaryChars, "長さ上限遵守");
        Assert.True(sw.ElapsedMilliseconds < 2000, $"線形時間で完了すべき (実測 {sw.ElapsedMilliseconds} ms)");
    }
}
