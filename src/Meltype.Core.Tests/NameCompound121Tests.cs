// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 121: hostname・filename などの「〜name」の複合語に助詞が続くと、name が なめ に割れていた (hostnamewo → hostなめを)。
/// 英語の辞書 (english.txt) に足した 92 語を、助詞つきで打って英字のまま確定することを見る。name だけの語・日本語の語は今までどおり。
/// 文書: docs/requirements/121-name-compound-english.md、正解表: eval/cases/name-compound-121.tsv
/// </summary>
internal static class NameCompound121Tests
{
    /// <summary>english.txt の「〜name の複合語」の段落に足した語 (要件 121 の minimum 1 と同じ並び)。</summary>
    private static readonly string[] Added =
    (
        "hostname filename pathname dirname basenames classname typename servername tablename columnname keyname " +
        "fieldname appname appnames devicename displayname firstname lastname fullname screenname codename nodenames " +
        "tagname packagename varname funcname funcnames projectname modulename functionname methodname variablename " +
        "propertyname attributename objectname instancename indexname schemaname bucketname branchname reponames " +
        "repositoryname clustername servicename imagenames containername volumename networkname interfacename " +
        "printername computername machinenames brandname productname companyname accountname teamname channelname " +
        "groupname rolename labelname foldername sheetname layername elementname eventname commandname aliasname " +
        "headername cookiename bundlename pluginname libraryname fontname colorname componentname stylename themename " +
        "jobname taskname queuename topicname streamname zonenames entityname recordname viewname modelname pagenames " +
        "sitenames orgname orgnames"
    ).Split(' ');

    /// <summary>実機 (と --repro) と同じく、同梱の英単語の一覧をスペルチェッカーとして使って打つ。返すのは (Enter の前の表示, Enter の後の確定)。</summary>
    private static (string Shown, string Committed) Typed(string keys)
    {
        var previous = CompositionTests.Detector.SpellChecker;
        CompositionTests.Detector.SpellChecker = Detection.BuiltInWordChecker.Shared;
        try
        {
            var k = new CompositionTests.Keyboard();
            k.Type(keys);
            var shown = k.Host.Document + k.Showing;
            k.Type("\n");
            return (shown, k.Host.Document);
        }
        finally { CompositionTests.Detector.SpellChecker = previous; }
    }

    [Test]
    public static void Req121_NameCompounds_KeepEnglishBeforeParticle()
    {
        Assert.Equal(92, Added.Length, "足した語の数");
        foreach (var word in Added)
        {
            foreach (var (particle, kana) in new[] { ("wo", "を"), ("ga", "が"), ("no", "の"), ("desu", "です") })
            {
                var typed = word + particle;
                var (shown, committed) = Typed(typed);
                Assert.Equal(word + kana, committed, typed);
                // 打っている間に見えていたものと、Enter で入るものが同じ
                Assert.Equal(shown, committed, typed + " の表示");
            }
        }
    }

    [Test]
    public static void Req121_NameAndJapanese_StayAsBefore()
    {
        foreach (var (typed, expected) in new[]
        {
            // name だけの語・な行 + ま行で始まる日本語は今までどおり
            ("namewokaku", "なめをかく"), ("nameko", "なめこ"), ("namerakana", "なめらかな"), ("namaewokaku", "なまえをかく"),
            // 前から英字のまま確定していた形
            ("hostname", "hostname"), ("filename", "filename"), ("usernamewo", "usernameを"), ("nicknamewo", "nicknameを"),
            ("hostnamesdesu", "hostnamesです"),
            // 非目標 (ローマ字で最後まで読める語は辞書に足しても直らない。今の確定を固定する)
            ("basenamewo", "ばせなめを"), ("sitenamewo", "してなめを"),
            // 複数形 + ha は、要件 121 では直せず ばせなめしゃ に固定していた。要件 175 で分かれるようになった
            ("basenamesha", "basenamesは"),
        })
        {
            var (_, committed) = Typed(typed);
            Assert.Equal(expected, committed, typed);
        }
    }
}
