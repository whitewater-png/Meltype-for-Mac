// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Tests;

/// <summary>
/// 要件 122: 日本語の後ろに ok を打って Enter すると、表示は ならおk なのに ならお が入っていた (本家 #3350)。
/// o の隣のキーが k なので、打ち間違いの直し (語末の余計な 1 文字を消す) が ok の k を消していた。k を消さず ならok にする。
/// o の後ろの k 以外 (naraop) と、o 以外の後ろの余計な 1 文字 (yoroshikuy → よろしく) の直しは今までどおり。
/// 文書: docs/requirements/122-trailing-ok.md
/// </summary>
internal static class TrailingOk122Tests
{
    [Test]
    public static void Req122_OkAfterJapanese_KeepsK()
    {
        foreach (var (typed, expected) in new[]
        {
            ("naraok", "ならok"), ("sorenaraok", "それならok"), ("sorehaok", "それはok"), ("desuok", "ですok"), ("kyouhaok", "きょうはok"),
        })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }

    [Test]
    public static void Req122_OkAfterJapanese_KIsNotDroppedBeforeSpace()
    {
        // Space の直前も同じ打ち間違いの直しを通る。k が消えない
        var k = new CompositionTests.Keyboard();
        k.Type("naraok ");
        Assert.Equal("ならok ", k.Host.Document + k.Showing, "naraok + Space");
    }

    [Test]
    public static void Req122_Guards_OtherTyposStillFixed()
    {
        foreach (var (typed, expected) in new[]
        {
            // もともと ok になる形
            ("zenbuok", "ぜんぶok"), ("ok", "ok"), ("okdesu", "okです"),
            // o の後ろの k 以外 (隣のキー p・l) は今までどおり消す
            ("naraop", "ならお"), ("naraol", "ならお"),
            // o 以外の後ろの k は今までどおり消す (条件の o 側を外す改造で落ちる)
            ("naraik", "ならい"), ("sorehaik", "それはい"),
            // o 以外の後ろの余計な 1 文字も今までどおり消す
            ("yoroshikuy", "よろしく"), ("desuh", "です"),
            // ほかの打ち間違いの直しも今までどおり
            ("onegaishimsu", "おねがいします"), ("arigatpu", "ありがとう"),
        })
        {
            var k = new CompositionTests.Keyboard();
            k.Type(typed + "\n");
            Assert.Equal(expected, k.Host.Document, typed);
        }
    }
}
