// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Diagnostics;
using Meltype.Composition;
using Meltype.Detection;

namespace Meltype.Tests;

/// <summary>要件 151: 略語・製品名 + 日本語 + 英字の語を続けて打っても、日本語を全部ローマ字にしない (AWSしかくもってますgithub)。</summary>
internal static class AcronymJapaneseEnglish151Tests
{
    /// <summary>確定の直前の表示と、Enter・Space + Enter の後の文字が、どれも同じ (expected) か。</summary>
    private static void ShowsAndCommits(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases)
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed);
            Assert.Equal(expected, k.Showing, typed + " の表示");
            k.Type("\n");
            Assert.Equal(expected, k.Host.Document, typed + " + Enter");
        }
    }

    private static string Committed(string typed)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(typed + "\n");
        return k.Host.Document;
    }

    /// <summary>最後に子音が余る語 (github の b): 表示だけ正しく、確定で全部ローマ字になっていた。</summary>
    [Test]
    public static void Req151_WordEndingInConsonant_CommitsAsShown() => ShowsAndCommits(
        ("AWSsikakumottemasugithub", "AWSしかくもってますgithub"), ("AWSsikakuwotorugithub", "AWSしかくをとるgithub"), ("ITankengithub", "ITあんけんgithub"),
        ("Anisiyoukagithub", "Aにしようかgithub"), ("kyouhaAWSsikakugithub", "きょうはAWSしかくgithub"));

    /// <summary>ローマ字として読めない語 (google・slack・iphone): 表示の時点から全部ローマ字になっていた。</summary>
    [Test]
    public static void Req151_UnreadableWord_KeepsJapanese() => ShowsAndCommits(
        ("AWSsikakugoogle", "AWSしかくgoogle"), ("AWSsikakuslack", "AWSしかくslack"), ("AWSsikakuiphone", "AWSしかくiphone"),
        ("OBSsetteigamennslack", "OBSせっていがめんslack"), ("Zoomkaigislack", "Zoomかいぎslack"), ("AWSkaizengithub", "AWSかいぜんgithub"), ("AWSkaningithub", "AWSかにんgithub"), ("AWSteemaflaunt", "AWSてえまflaunt"));

    /// <summary>英字の語の後ろに日本語が続く。英字の語が 2 つ続いてもよい。</summary>
    [Test]
    public static void Req151_JapaneseAfterWord_KeepsJapanese() => ShowsAndCommits(
        ("AWSsikakugithubwomiru", "AWSしかくgithubをみる"), ("AWSsikakuslackkaraokuru", "AWSしかくslackからおくる"), ("Googlesiryouwordsuru", "Googleしりょうwordする"),
        ("AWSsikakugithubdake", "AWSしかくgithubだけ"), ("AWSsikakuslackkana", "AWSしかくslackかな"), ("AWSsikakuslacktteiu", "AWSしかくslackっていう"),
        ("AWSsikakuiphonetukau", "AWSしかくiphoneつかう"), ("AWSsikakuslackdekyouyuugoogle", "AWSしかくslackできょうゆうgoogle"), ("AWSsikakuiphonewotukattekaigi", "AWSしかくiphoneをつかってかいぎ"));

    /// <summary>英字の語の後ろの 1 音で文が終わる。打っている間だけ だけ・から・など の打ちかけとして通り、確定でローマ字に戻ってはいけない (査読で見つけた)。</summary>
    [Test]
    public static void Req151_SentenceEndAfterWord_CommitsAsShown() => ShowsAndCommits(
        ("AWSsikakuslackda", "AWSしかくslackだ"), ("ITkaigizoomka", "ITかいぎzoomか"), ("AWSsikakuslackna", "AWSしかくslackな"), ("AWSsikakugoogleyo", "AWSしかくgoogleよ"), ("AWSsikakuslackne", "AWSしかくslackね"),
        ("AWSsikakuslackja", "AWSしかくslackじゃ"), ("AWSsikakuslacksi", "AWSしかくslackし"), ("AWSsikakuslackshi", "AWSしかくslackし"), ("AWSsikakugoogleya", "AWSしかくgoogleや"), ("AWSsikakupythonyo", "AWSしかくpythonよ"),
        ("AWSsikakuslackdatta", "AWSしかくslackだった"), ("AWSsikakugithubjanai", "AWSしかくgithubじゃない"), ("AWSsikakugithubsinai", "AWSしかくgithubしない"), ("AWSsikakuslacktukatte", "AWSしかくslackつかって"),
        ("AWSsikakuslacksita", "AWSしかくslackした"), ("AWSsikakuslackshita", "AWSしかくslackした"), ("AWSsikakuslacksimasu", "AWSしかくslackします"), ("AWSsikakuslackshimasu", "AWSしかくslackします"),
        ("AWSsikakuslacktsukau", "AWSしかくslackつかう"), ("AWSsikakuslacktsukatte", "AWSしかくslackつかって"), ("AWSsikakuslackshinai", "AWSしかくslackしない"),
        ("AWSsikakuslackyo", "AWSsikakuslackyo")); // 子音 + よ は、区切ると崩れるので、いまのまま

    /// <summary>じゃん は、確定するまで最後の n が打ちかけに見える (語の終わりの ん と同じ)。確定は じゃん。</summary>
    [Test]
    public static void Req151_Jan_CommitsJapanese()
    {
        Assert.Equal("AWSしかくslackじゃn", Showing("AWSsikakuslackjan"));
        Assert.Equal("AWSしかくslackじゃん", Committed("AWSsikakuslackjan"));
    }

    /// <summary>Space で確定しても、Enter と同じ (英字で終わる入力は Space でも確定する)。</summary>
    [Test]
    public static void Req151_Space_SameAsEnter()
    {
        foreach (var (typed, expected) in new[] { ("AWSsikakumottemasugithub", "AWSしかくもってますgithub"), ("AWSsikakugoogle", "AWSしかくgoogle") })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + " \n");
            Assert.Equal(expected, k.Host.Document.TrimEnd(), typed + " + Space");
        }
    }

    /// <summary>3 文字の語は、いまのまま (確定は全部ローマ字)。表示だけ日本語に見せて、確定で食い違うことをしない。</summary>
    [Test]
    public static void Req151_ThreeLetterWord_ShownAsCommitted()
    {
        foreach (var word in new[] { "pdf", "csv", "png", "url", "sql", "php", "css", "xml" })
        {
            var typed = "AWSsikaku" + word;
            ShowsAndCommits((typed, typed));
        }
        ShowsAndCommits(("AWSsikakuiphonetoipad", "AWSしかくiphoneとipad"));
    }

    /// <summary>名前・識別子は英字のまま。1 語・英単語をつなげた綴り・一覧に無い語 (params・reboot)・大文字の語。</summary>
    [Test]
    public static void Req151_NamesAndIdentifiers_StayEnglish()
    {
        foreach (var typed in new[]
                 {
                     "PDFdocument", "URLparam", "URLparams", "PCreboot", "APIrefetch", "NVIDIAgeforce", "AIunlearning", "APIdoc", "Unilever", "Unicharm", "Unicast", "Ideogram", "Smoking",
                     "PDFimageconverter", "Windowsasleep", "Zoomunavailable", "Emojicoding", "Idepalm", "Companynameanimepanel", "PDFComaflower", "NETFramework", "AWSSettings", "NETFrameworksample",
                     "PConeseaweed", "UISeenpaste", "DBmaterially", "AIappointable", "PCantidynamic", "USBshoebinding", "Khakanship", "HTMLunsnipped", "Storekeeping", "Themenameservice", "AWSxakaigithub", "AWSsikakugithubnamae",
                 })
        {
            Assert.Equal(typed, Committed(typed), typed);
        }
    }

    /// <summary>一覧に無い英単語でも、macOS のスペルチェッカーが知っていれば英字のまま。</summary>
    [Test]
    public static void Req151_WordKnownToSpellChecker_StaysEnglish()
    {
        var saved = CompositionTests.Detector.SpellChecker;
        try
        {
            CompositionTests.Detector.SpellChecker = new Extra("stoichiometric");
            Assert.Equal("Stoichiometric", Committed("Stoichiometric"));
        }
        finally { CompositionTests.Detector.SpellChecker = saved; }
    }

    private sealed class Extra(params string[] words) : IWordChecker
    {
        public bool IsAvailable => true;
        public bool IsWord(string lower) => words.Contains(lower) || BuiltInWordChecker.Shared.IsWord(lower);
    }

    /// <summary>頭にしない語 (ふつうの英単語・地名)・短い日本語・助詞などで始まらない続きは、いまのまま。</summary>
    [Test]
    public static void Req151_OutOfScope_Unchanged()
    {
        foreach (var typed in new[] { "Companysikakugoogle", "JRhonslack", "AWSsikakugithubmitai", "Asikakugithub" }) Assert.Equal(typed, Committed(typed), typed);
        // 要件 184 で、英単語の後ろに助詞があれば分けるようになった (前は全部ローマ字)
        Assert.Equal("AWSしかくwebをみる", Committed("AWSsikakuwebwomiru"));
        Assert.Equal("AWSのせっていgithub", Committed("AWSnosetteigithub"));
        Assert.Equal("awsしかくもってますgithub", Committed("awssikakumottemasugithub"));
        Assert.Equal("AWSしかくもってます", Committed("AWSsikakumottemasu"));
    }

    /// <summary>打っている途中: 英単語の打ちかけ (4 文字から) と、その後ろの日本語の打ちかけでも、日本語を残す。</summary>
    [Test]
    public static void Req151_WhileTyping_KeepsJapanese()
    {
        Assert.Equal("AWSしかくgoogl", Showing("AWSsikakugoogl"));
        Assert.Equal("AWSしかくinstagr", Showing("AWSsikakuinstagr"));
        Assert.Equal("AWSしかくbarcelon", Showing("AWSsikakubarcelon")); // 固有名詞の一覧の語
        Assert.Equal("AWSしかくbranc", Showing("AWSsikakubranc")); // english.txt の語
        // 1 文字だけ続けた所は、確定と同じ全部ローマ字 (次の文字で日本語に戻る)
        Assert.Equal("AWSsikakuslackw", Showing("AWSsikakuslackw"));
        Assert.Equal("AWSsikakuslackk", Showing("AWSsikakuslackk"));
        // 打ちかけで確定したときは、いまのまま全部ローマ字
        Assert.Equal("AWSsikakugoogl", Committed("AWSsikakugoogl"));
        // 助詞の頭 (か) まで打っていれば、見えているとおりに確定する (要件 184。前は全部ローマ字)
        Assert.Equal("AWSしかくslackかr", Committed("AWSsikakuslackkar"));
        Assert.Equal("AWSしかくgoogleで", Showing("AWSsikakugooglede"));
        Assert.Equal("AWSしかくslackかr", Showing("AWSsikakuslackkar"));
    }

    private static string? Showing(string typed)
    {
        var k = new CompositionTests.Keyboard();
        k.Type(typed);
        return k.Showing;
    }

    /// <summary>ローマ字としても読める英単語 + 助詞が並んでも、調べる手間が倍々に増えない (はじめの試作は、この形で 20 秒以上かかった)。</summary>
    [Test]
    public static void Req151_LongInput_DoesNotBlowUp()
    {
        var text = new CompositionText(CompositionTests.Detector);
        foreach (var c in "AWSsikaku" + string.Concat(Enumerable.Repeat("modewo", 20)) + "wordpress") text.Append(c);
        CompositionTests.Detector.ClearSpanCache();
        var watch = Stopwatch.StartNew();
        text.Segments(final: true);
        Assert.True(watch.ElapsedMilliseconds < 2000, $"140 文字の区間分けに {watch.ElapsedMilliseconds} ミリ秒");
    }
}
