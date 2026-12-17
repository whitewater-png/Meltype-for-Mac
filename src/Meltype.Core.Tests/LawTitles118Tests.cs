// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 118: 法律の略称の読み (だんじょこようきかいきんとうほう) で Space を押しても、変換の候補に正式な題名が無かった (本家 #3120 から)。
/// 補助辞書 (candidates.txt) に、読み → 略称・正式な題名を足し、候補に出すだけにする。最初の候補と Enter の確定は今までどおり。
/// 文書: docs/requirements/118-law-official-titles.md
/// </summary>
internal static class LawTitles118Tests
{
    // 読み・略称・正式な題名 (2026-12-15 に e-Gov 法令 API の現行の題名と照合。独占禁止法は括弧の中の名前)
    private static readonly (string Reading, string Abbrev, string Title)[] Laws =
    [
        ("だんじょこようきかいきんとうほう", "男女雇用機会均等法", "雇用の分野における男女の均等な機会及び待遇の確保等に関する法律"),
        ("こじんじょうほうほごほう", "個人情報保護法", "個人情報の保護に関する法律"),
        ("どっきんほう", "独禁法", "私的独占の禁止及び公正取引の確保に関する法律"),
        ("どくせんきんしほう", "独占禁止法", "私的独占の禁止及び公正取引の確保に関する法律"),
        ("ろうどうしゃはけんほう", "労働者派遣法", "労働者派遣事業の適正な運営の確保及び派遣労働者の保護等に関する法律"),
        ("いくじかいごきゅうぎょうほう", "育児・介護休業法", "育児休業、介護休業等育児又は家族介護を行う労働者の福祉に関する法律"),
        ("ろうどうしさくそうごうすいしんほう", "労働施策総合推進法", "労働施策の総合的な推進並びに労働者の雇用の安定及び職業生活の充実等に関する法律"),
        ("じょうほうこうかいほう", "情報公開法", "行政機関の保有する情報の公開に関する法律"),
        ("まいなんばーほう", "マイナンバー法", "行政手続における特定の個人を識別するための番号の利用等に関する法律"),
        ("ばんごうほう", "番号法", "行政手続における特定の個人を識別するための番号の利用等に関する法律"),
        ("けいひんひょうじほう", "景品表示法", "不当景品類及び不当表示防止法"),
        ("ふせいあくせすきんしほう", "不正アクセス禁止法", "不正アクセス行為の禁止等に関する法律"),
        ("とくしょうほう", "特商法", "特定商取引に関する法律"),
        ("とくていしょうとりひきほう", "特定商取引法", "特定商取引に関する法律"),
        ("でんしちょうぼほぞんほう", "電子帳簿保存法", "電子計算機を使用して作成する国税関係帳簿書類の保存方法等の特例に関する法律"),
        ("こうねんれいしゃこようあんていほう", "高年齢者雇用安定法", "高年齢者等の雇用の安定等に関する法律"),
        ("しょうがいしゃこようそくしんほう", "障害者雇用促進法", "障害者の雇用の促進等に関する法律"),
        ("しょうがいしゃさべつかいしょうほう", "障害者差別解消法", "障害を理由とする差別の解消の推進に関する法律"),
        ("じどうぎゃくたいぼうしほう", "児童虐待防止法", "児童虐待の防止等に関する法律"),
        ("でぃーぶいぼうしほう", "DV防止法", "配偶者からの暴力の防止及び被害者の保護等に関する法律"),
        ("すとーかーきせいほう", "ストーカー規制法", "ストーカー行為等の規制等に関する法律"),
        ("ふうえいほう", "風営法", "風俗営業等の規制及び業務の適正化等に関する法律"),
        ("ぱーとろうどうほう", "パート労働法", "短時間労働者及び有期雇用労働者の雇用管理の改善等に関する法律"),
        ("こうぶんしょかんりほう", "公文書管理法", "公文書等の管理に関する法律"),
    ];

    private static IReadOnlyList<string> SpaceCandidates(string keys)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(keys);
        k.TypeKeys((VirtualKeys.Space, false));
        var view = k.Host.View;
        Assert.True(view is { Converting: true }, keys + " + Space で変換中になる");
        return view!.Candidates.ToList();
    }

    [Test]
    public static void Req118_LawReadings_AreInCandidateDictionary()
    {
        var dictionary = CandidateDictionary.Load(null);
        foreach (var (reading, abbrev, title) in Laws)
        {
            var words = dictionary.Lookup(reading);
            Assert.True(words.Contains(abbrev) && words.Contains(title), reading + " → " + abbrev + "・" + title + ": " + string.Join("|", words));
        }
    }

    [Test]
    public static void Req118_LawThenSpace_OffersOfficialTitle()
    {
        var equal = SpaceCandidates("danjokoyoukikaikintouhou");
        Assert.True(equal.Contains("雇用の分野における男女の均等な機会及び待遇の確保等に関する法律"), "danjokoyoukikaikintouhou + Space の候補に正式な題名: " + string.Join(" ", equal));
        Assert.Equal("だんじょこようきかいきんとうほう", equal[0], "最初の候補は今までどおり (偽の変換エンジンの答え)");
        var withParticle = SpaceCandidates("kojinjouhouhogohouni");
        Assert.True(withParticle.Contains("個人情報の保護に関する法律に"), "kojinjouhouhogohouni + Space の候補に助詞つきの題名: " + string.Join(" ", withParticle));
        Assert.Equal("こじんじょうほうほごほうに", withParticle[0], "最初の候補は今までどおり (偽の変換エンジンの答え)");
    }

    [Test]
    public static void Req118_Guards_KeepCurrentCommit()
    {
        // 守る: Enter の確定・Space のあと Enter の確定は今までどおり (候補に足すだけ)。語の途中の読みには当たらない
        foreach (var (typed, expected) in new[]
        {
            ("danjokoyoukikaikintouhou\n", "だんじょこようきかいきんとうほう"),
            ("danjokoyoukikaikintouhou \n", "だんじょこようきかいきんとうほう"),
            ("dokkinhou \n", "どっきんほう"),
            ("fuueihouni \n", "ふうえいほうに"),
            ("fuueihoushin\n", "ふうえいほうしん"),
            ("bangouhoukouza \n", "ばんごうほうこうざ"),
        })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(expected, k.Host.Document.TrimEnd(), typed.Replace("\n", "⏎"));
        }
        // 語の途中の読み (ふうえいほう|しん・ばんごうほう|こうざ) では、候補にも足さない (確定は候補を足しても変わらないので、候補で見る)
        foreach (var (typed, prefix) in new[] { ("fuueihoushin", "風営法"), ("bangouhoukouza", "番号法") })
        {
            var candidates = SpaceCandidates(typed);
            Assert.True(!candidates.Any(c => c.StartsWith(prefix, StringComparison.Ordinal)), typed + " + Space の候補に " + prefix + " を足さない: " + string.Join(" ", candidates));
        }
    }
}
