// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 181: nvim・nvm・nmap の頭の n が ん になっていた (んvim)。英字のまま残す。
/// 日本語のすぐ後ろでは、n は前の語の ん (にほん|map) なので今までどおり。
/// 文書: docs/requirements/181-nvim-english.md
/// </summary>
internal static class Nvim181Tests
{
    [Test]
    public static void Req181_NvimNvmNmap_StayEnglish() => Check(
        [
            ("nvim", "nvim"),
            ("nvm", "nvm"),
            ("nmap", "nmap"),
            ("nvimwotsukau", "nvimをつかう"),
            ("nvimdehiraku", "nvimでひらく"),
            ("nmapde", "nmapで"),
            ("nvm use", "nvm use"),
            ("nvm install 20", "nvm install 20"),
            ("nmap -sV localhost", "nmap -sV localhost"),
            ("kyouha nvim", "今日はnvim"),
            ("korewonvimdehiraku", "これをnvimでひらく"),
            // 文全体の区切り (要件 183) が、n を前の日本語の ん にしていた
            ("sorewonmapdesiraberu", "それをnmapでしらべる"),
            ("gamenwonvimnisuru", "がめんをnvimにする"),
            // 同じ文のほかの英単語 (data・api・users) を、かなにしない
            ("nvimdeuriagenodatawomiru", "nvimでうりあげのdataをみる"),
            ("nvimdekonoapiwotukatteiru", "nvimでこのapiをつかっている"),
            ("korewonmapdehiraiteusershakaku", "これをnmapでひらいてusersはかく"),
            ("korewonvimdehiraiteyoyakunotimewokaeru", "これをnvimでひらいてよやくのtimeをかえる"),
            ("settewiwonvimno", "せってうぃをnvimの"),
            ("podwonvimdehiraku", "podをnvimでひらく"),
            ("codewonmapdesiraberu", "codeをnmapでしらべる"),
        ]);

    /// <summary>英字で確定した後に日本語を打っても、かなに書き換わらない。日本語を確定したすぐ後ろでも英字。</summary>
    [Test]
    public static void Req181_AcrossCommits() => Check(
        [
            ("nvim\nwotsukau", "nvimをつかう"),
            ("nmap\nwotsukau", "nmapをつかう"),
            ("nvm\nwotsukau", "nvmをつかう"),
            ("kyouha\nnvimwotsukau", "きょうはnvimをつかう"),
        ]);

    /// <summary>〜ん (n 1 回) + map・vm・vim は、n を前の日本語に残す。</summary>
    [Test]
    public static void Req181_FinalNOfJapanese_IsKept() => Check(
        [
            ("nihonmap", "にほんmap"),
            ("nihonmapwotsukau", "にほんmapをつかう"),
            ("kouhanmap", "こうはんmap"),
            ("kantanmap", "かんたんmap"),
            ("kakuninvm", "かくにんvm"),
            ("nihonvim", "にほんvim"),
            ("nihonnmap", "にほんmap"),
            // 長音の後ろの ん は、接頭辞 (re-・co-) + - + 英単語 と同じ綴りになる
            ("re-nmap", "れーんmap"),
            ("re-nmapwotsukau", "れーんmapをつかう"),
            ("3re-nmap", "3れーんmap"),
            ("co-nmap", "こーんmap"),
            ("e-nvim", "えーんvim"),
        ]);

    [Test]
    public static void Req181_Guards_LeadingN() => Check(
        [
            ("nnde", "んで"),
            ("nda", "んだ"),
            ("nmai", "んまい"),
            ("nmasaka", "んまさか"),
            ("nmapuro", "んまぷろ"),
            ("npmwotsukau", "npmをつかう"),
            ("nginx", "nginx"),
            // nvm を足しても、後ろの空白を変換にしない
            ("nvmrc --version", "nvmrc --version"),
            ("nvmrc wotukau", "nvmrc をつかう"),
            ("nvmrc 20", "nvmrc 20"),
        ]);

    private static void Check((string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }
}
