// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 162 (T1-2): 固有名詞の大文字自動補正 (既定 OFF のオプトイン設定 ProperNounAutoCase)。
/// 文書: docs/requirements/162-proper-noun-auto-case.md
/// </summary>
internal static class ProperNounAutoCase162Tests
{
    private static CompositionTests.Keyboard MakeKeyboard(
        bool properNounAutoCase,
        bool live = false,
        bool alphanumericKeyStartsAsTyped = false,
        bool spaceAroundEnglish = false) => new(live: live)
    {
        ProperNounAutoCase = properNounAutoCase,
        AlphanumericKeyStartsAsTyped = alphanumericKeyStartsAsTyped,
        SpaceAroundEnglish = spaceAroundEnglish,
    };

    [Test]
    public static void Setting_DefaultIsOff()
    {
        var s = new Settings();
        Assert.True(!s.ProperNounAutoCase, "ProperNounAutoCase の既定値は OFF");
        var item = MacSettingsCatalog.Items.FirstOrDefault(i => i.Key == nameof(Settings.ProperNounAutoCase));
        Assert.True(item is not null, "MacSettingsCatalog に ProperNounAutoCase が登録されている");
    }

    [Test]
    public static void AutoCanonical_OnlyRecasesMixedInternalUpperProperNouns()
    {
        var nouns = ProperNouns.Load(null);
        Assert.Equal("iPhone", nouns.AutoCanonical("iphone"), "iPhone を自動補正");
        Assert.Equal("GitHub", nouns.AutoCanonical("github"), "GitHub を自動補正");
        Assert.Equal("macOS", nouns.AutoCanonical("macos"), "macOS を自動補正");
        Assert.Equal("YouTube", nouns.AutoCanonical("youtube"), "YouTube を自動補正");
        Assert.Equal("JavaScript", nouns.AutoCanonical("javascript"), "JavaScript を自動補正");
        Assert.Equal("ChatGPT", nouns.AutoCanonical("chatgpt"), "ChatGPT を自動補正");
        Assert.Equal("uBlock", nouns.AutoCanonical("ublock"), "uBlock を自動補正");
        Assert.Equal("iPhone's", nouns.AutoCanonical("iphone's"), "所有格 's も自動補正");
        Assert.Equal("GitHub's", nouns.AutoCanonical("github's"), "所有格 's も自動補正");

        // 自分で大文字を混ぜた語は尊重して補正しない
        Assert.True(nouns.AutoCanonical("IPHONE") is null, "全大文字で打った語は変えない");
        Assert.True(nouns.AutoCanonical("Iphone") is null, "先頭大文字で打った語は変えない");
        Assert.True(nouns.AutoCanonical("GitHub") is null, "すでに大文字を含む語は変えない");
        Assert.True(nouns.AutoCanonical("IPHONE's") is null, "大文字を含む所有格は変えない");

        // 先頭だけ大文字・全大文字の固有名詞は自動補正しない
        Assert.True(nouns.AutoCanonical("google") is null, "先頭だけ大文字の Google は自動補正しない");
        Assert.True(nouns.AutoCanonical("apple") is null, "先頭だけ大文字の Apple は自動補正しない");
        Assert.True(nouns.AutoCanonical("line") is null, "全大文字の LINE は自動補正しない");
        Assert.True(nouns.AutoCanonical("aws") is null, "全大文字の AWS は自動補正しない");

        // 通常の英単語や二重所有格は補正しない
        Assert.True(nouns.AutoCanonical("hello") is null, "通常英単語は補正しない");
        Assert.True(nouns.AutoCanonical("iphone's's") is null, "二重所有格は補正しない");
    }

    [Test]
    public static void ProperNounCase_ProtectsDomainsIdentifiersQuotesAndPunctuation()
    {
        var nouns = ProperNouns.Load(null);

        // 補正されるケース
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, null, null, null), "単独語");
        Assert.Equal("GitHub.", ProperNounCase.Apply("github.", nouns, null, null, null), "文末ピリオドは補正");
        Assert.Equal("(GitHub)", ProperNounCase.Apply("(github)", nouns, null, null, null), "括弧内は補正");
        Assert.Equal("GitHub, YouTube", ProperNounCase.Apply("github, youtube", nouns, null, null, null), "カンマ区切り複数語");
        Assert.Equal("iPhone's", ProperNounCase.Apply("iphone's", nouns, null, null, null), "所有格");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "don't use ", null, null), "短縮形 don't の後ろは引用符ではない");

        // ドメイン・プロパティ連結・ドットファイルは保護
        Assert.Equal("github.com", ProperNounCase.Apply("github.com", nouns, null, null, null), "github.com は保護");
        Assert.Equal("foo.github", ProperNounCase.Apply("foo.github", nouns, null, null, null), "foo.github は保護");
        Assert.Equal(".github", ProperNounCase.Apply(".github", nouns, null, null, null), "先頭ドットファイル .github は保護");
        Assert.Equal("cd .github", ProperNounCase.Apply("cd .github", nouns, null, null, null), "スペース後ドットファイル .github は保護");
        Assert.Equal("foo().github", ProperNounCase.Apply("foo().github", nouns, null, null, null), "メンバーアクセス foo().github は保護");
        Assert.Equal("...GitHub", ProperNounCase.Apply("...github", nouns, null, null, null), "三点リーダー ... の後ろは補正");
        Assert.Equal("github", ProperNounCase.Apply("github", nouns, null, null, ".com"), "次区間が .com なら保護");
        Assert.Equal("github", ProperNounCase.Apply("github", nouns, "docs.", null, null), "直前文脈が docs. なら保護");

        // 識別子・パス・記号連結は保護
        Assert.Equal("my_github", ProperNounCase.Apply("my_github", nouns, null, null, null), "snake_case 前連結は保護");
        Assert.Equal("github_api", ProperNounCase.Apply("github_api", nouns, null, null, null), "snake_case 後連結は保護");
        Assert.Equal("github-cli", ProperNounCase.Apply("github-cli", nouns, null, null, null), "kebab-case は保護");
        Assert.Equal("my-github", ProperNounCase.Apply("my-github", nouns, null, null, null), "ハイフン前連結は保護");
        Assert.Equal("/github", ProperNounCase.Apply("/github", nouns, null, null, null), "パスは保護");
        Assert.Equal("github/repo", ProperNounCase.Apply("github/repo", nouns, null, null, null), "リポジトリパスは保護");
        Assert.Equal("@github", ProperNounCase.Apply("@github", nouns, null, null, null), "メンションは保護");
        Assert.Equal("#github", ProperNounCase.Apply("#github", nouns, null, null, null), "ハッシュタグは保護");
        Assert.Equal("iphone15", ProperNounCase.Apply("iphone15", nouns, null, null, null), "英数字連結は保護");

        // 引用符・バッククォート内は保護
        Assert.Equal("\"github\"", ProperNounCase.Apply("\"github\"", nouns, null, null, null), "ダブルクォート内は保護");
        Assert.Equal("`github`", ProperNounCase.Apply("`github`", nouns, null, null, null), "バッククォート内は保護");
        Assert.Equal("'github'", ProperNounCase.Apply("'github'", nouns, null, null, null), "シングルクォート内は保護");
        Assert.Equal("'foo's GitHub", ProperNounCase.Apply("'foo's github", nouns, null, null, null), "シングルクォート内の閉じ ' の後ろの s を所有格と誤認せず引用符外を補正");
        Assert.Equal("'foo's 'use github'", ProperNounCase.Apply("'foo's 'use github'", nouns, null, null, null), "シングルクォート内 's 後続の別シングルクォート内は保護");
        Assert.Equal("github", ProperNounCase.Apply("github", nouns, "const x = \"hello ", null, null), "直前の未閉じダブルクォート内は保護");
        Assert.Equal("github", ProperNounCase.Apply("github", nouns, "const x = \"a \\\" ", null, null), "エスケープ引用符 \" の後ろもまだ文字列内なので保護");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "const x = \"a \\\\\" ", null, null), "バックスラッシュ自体をエスケープした \\\" の後ろは文字列外なので補正");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "const x = \"unclosed\n", null, null), "改行を跨いだ前の行の未閉じ引用符は引き継がない");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "const x = \"unclosed\u2028", null, null), "Unicode 行区切り \\u2028 でもリセット");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "users' ", null, null), "複数所有格 users' の後ろは引用符ではない");
        Assert.Equal("github", ProperNounCase.Apply("github", nouns, "run `open ", null, null), "直前の未閉じバッククォート内は保護");
        Assert.Equal("GitHub", ProperNounCase.Apply("github", nouns, "const x = \"ok\"; ", null, null), "閉じたダブルクォートの後ろは補正");
    }

    [Test]
    public static void Keyboard_OffByDefault_KeepsLowercase()
    {
        var k = MakeKeyboard(properNounAutoCase: false);
        k.Type("iphone\n");
        Assert.Equal("iphone", string.Join("", k.Host.Output), "OFF なら小文字のまま確定");

        var k2 = MakeKeyboard(properNounAutoCase: false);
        k2.Type("github ");
        Assert.Equal("github ", string.Join("", k2.Host.Output), "OFF なら Space 確定も小文字のまま");
    }

    [Test]
    public static void Keyboard_On_RecasesDisplayCommitAndMixedSentence()
    {
        var k = MakeKeyboard(properNounAutoCase: true);
        k.Type("iphone");
        Assert.Equal("iPhone", k.Showing, "入力中表示が iPhone になる");
        k.Type("\n");
        Assert.Equal("iPhone", string.Join("", k.Host.Output), "Enter 確定も iPhone");

        var k2 = MakeKeyboard(properNounAutoCase: true);
        k2.Type("github ");
        Assert.Equal("GitHub ", string.Join("", k2.Host.Output), "Space 確定も GitHub ");

        var k3 = MakeKeyboard(properNounAutoCase: true);
        k3.Type("kyouhagithubde\n");
        Assert.Equal("きょうはGitHubで", string.Join("", k3.Host.Output), "日本語の中の固有名詞も GitHub");

        var k4 = MakeKeyboard(properNounAutoCase: true);
        k4.Type("github.com\n");
        Assert.Equal("github.com", string.Join("", k4.Host.Output), "ドメイン github.com は小文字のまま保護");

        var k5 = MakeKeyboard(properNounAutoCase: true);
        k5.Host.PrecedingText = "const name = \"";
        k5.Type("github\n");
        Assert.Equal("github", string.Join("", k5.Host.Output), "未閉じダブルクォート内は小文字のまま保護");

        // ドットファイル・識別子・英数字連結・バッククォート・所有格の Keyboard 統合確認
        var kDot = MakeKeyboard(properNounAutoCase: true);
        kDot.Type(".github\n");
        Assert.Equal(".github", string.Join("", kDot.Host.Output), "ドットファイル .github は小文字のまま保護");

        var kSnake = MakeKeyboard(properNounAutoCase: true);
        kSnake.Type("my_github\n");
        Assert.Equal("my_github", string.Join("", kSnake.Host.Output), "my_github は小文字のまま保護");

        var kKebab = MakeKeyboard(properNounAutoCase: true);
        kKebab.Type("github-cli\n");
        Assert.Equal("github-cli", string.Join("", kKebab.Host.Output), "github-cli は小文字のまま保護");

        var kDigit = MakeKeyboard(properNounAutoCase: true);
        kDigit.Type("iphone15\n");
        Assert.Equal("iphone15", string.Join("", kDigit.Host.Output), "iphone15 は小文字のまま保護");

        var kTick = MakeKeyboard(properNounAutoCase: true);
        kTick.Host.PrecedingText = "run `";
        kTick.Type("github\n");
        Assert.Equal("github", string.Join("", kTick.Host.Output), "未閉じバッククォート内は小文字のまま保護");

        var kPoss = MakeKeyboard(properNounAutoCase: true);
        kPoss.Type("iphone's\n");
        Assert.Equal("iPhone's", string.Join("", kPoss.Host.Output), "Keyboard 経由でも iphone's → iPhone's");

        // ContinueAfterConversion で未閉じ引用符の後ろに固定文節を挟んでも保護が続く
        var kCont = MakeKeyboard(properNounAutoCase: true);
        kCont.Continue = true;
        kCont.Host.PrecedingText = "const msg = \"";
        kCont.Type("kyouha github\n");
        Assert.Equal("今日はgithub", string.Join("", kCont.Host.Output), "ContinueAfterConversion で固定文節があっても直前の未閉じ引用符を引き継いで保護");
    }

    [Test]
    public static void Keyboard_On_SpaceConversion_OffersRecasedFirstAndTypedSecond()
    {
        var k = MakeKeyboard(properNounAutoCase: true);
        k.Type("kyouhagithubwo ");
        Assert.True(k.Host.View is not null, "変換候補が開いている");
        // 文節: きょうは / GitHub / を
        var clauses = k.Host.View!.Clauses!;
        var ghIndex = clauses.ToList().IndexOf("GitHub");
        Assert.True(ghIndex >= 0, $"英語文節の 1 番目が GitHub (実際: {string.Join(" | ", clauses)})");
        // 英語文節を選んで候補順を確認
        while (k.Host.View!.SelectedClause < ghIndex) k.Press(VirtualKeys.Right);
        var candidates = k.Host.View!.Candidates;
        Assert.True(candidates is { Count: >= 2 } && candidates[0] == "GitHub" && candidates[1] == "github",
            $"候補 1 番目が GitHub・2 番目が打ったまま github (実際: {string.Join(", ", candidates ?? [])})");

        // LiveConversion + SpaceAroundEnglish 併用
        var kLive = MakeKeyboard(properNounAutoCase: true, live: true, spaceAroundEnglish: true);
        kLive.Type("kyouhagithubde\n");
        Assert.Equal("今日は GitHub で", string.Join("", kLive.Host.Output), "ライブ変換 + 前後スペースとも両立");

        // 保護区間 (URL / パス) は変えない
        var kUrl = MakeKeyboard(properNounAutoCase: true);
        kUrl.Type("https://github.com/user/iphone\n");
        Assert.Equal("https://github.com/user/iphone", string.Join("", kUrl.Host.Output), "URL 保護区間は小文字のまま");
    }

    [Test]
    public static void Keyboard_On_F10PrefersAsTyped_EvenWithAlphanumericKeyStartsAsTyped()
    {
        // AlphanumericKeyStartsAsTyped OFF: F10 で打ったままの小文字に戻る
        var k1 = MakeKeyboard(properNounAutoCase: true, alphanumericKeyStartsAsTyped: false);
        k1.Type("iphone");
        Assert.Equal("iPhone", k1.Showing, "F10 前は iPhone");
        k1.Press(VirtualKeys.F10);
        Assert.Equal("iphone", k1.Showing, "F10 で打ったままの小文字 iphone が優先される");
        k1.Type("\n");
        Assert.Equal("iphone", string.Join("", k1.Host.Output), "そのまま確定すると iphone");

        // AlphanumericKeyStartsAsTyped ON: 1 回目は打ったまま iphone、続けて押すと IPHONE → Iphone → iphone
        var k2 = MakeKeyboard(properNounAutoCase: true, alphanumericKeyStartsAsTyped: true);
        k2.Type("iphone");
        Assert.Equal("iPhone", k2.Showing, "F10 前は iPhone");
        k2.Press(VirtualKeys.F10);
        Assert.Equal("iphone", k2.Showing, "F10 1 回目は打ったまま iphone");
        k2.Press(VirtualKeys.F10);
        Assert.Equal("IPHONE", k2.Showing, "F10 2 回目は IPHONE");
        k2.Press(VirtualKeys.F10);
        Assert.Equal("Iphone", k2.Showing, "F10 3 回目は Iphone");
        k2.Press(VirtualKeys.F10);
        Assert.Equal("iphone", k2.Showing, "F10 4 回目は iphone に戻る");

        // F9 (全角英数) でも打ったまま優先
        var k3 = MakeKeyboard(properNounAutoCase: true, alphanumericKeyStartsAsTyped: true);
        k3.Type("iphone");
        k3.Press(VirtualKeys.F9);
        Assert.Equal("ｉｐｈｏｎｅ", k3.Showing, "F9 1 回目は打ったままの全角小文字");
    }
}
