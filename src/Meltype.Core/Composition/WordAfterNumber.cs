// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

namespace Meltype.Composition;

/// <summary>
/// 要件 155 (案 B): 覚えた変換 (まい → 舞)・登録した語 (けん → 健) を、数字のすぐ後ろの数えることばに当てない (10舞 → 10枚)。3マンの・3奥の を 3万の・3億の にする。
/// このファイルは決まりと一覧だけを持つ。どの数字の後ろかは <see cref="CounterAfterNumber.Before"/> で決め、呼ぶのは CompositionController。
/// 得: 同じ読みの名前などを 1 回選んだ人・登録した人でも、数が正しく書ける。
/// 損: わざと 10舞 と書く人は毎回選び直す (候補の 2 番目に残す)。数字の後ろに来た名前も変わる (5剛の部屋 → 5合の部屋。さん・くん などが続くときは変えない)。
/// 一覧に字を足すときは、覚えた字を残したい形 (第3弾) と、外したい形 (3舞) の両方を打って確かめる。
/// </summary>
internal static class WordAfterNumber
{
    /// <summary>数える単位の字。変換エンジンの答えが数えることばかを見るのに使う。</summary>
    private static readonly Dictionary<string, string[]> Units = Table(
        "えん=円 にん=人 こ=個,戸 まい=枚 ばん=番 ほん=本 ぼん=本 ぽん=本 だい=台,代,題 けん=件,軒,県,間 げん=軒,間,限 かい=回,階 がい=階 ど=度 てん=点,店 はい=杯,敗 ばい=倍,杯 ぱい=杯,敗 さつ=冊 ひき=匹 びき=匹 ぴき=匹 " +
        "とう=頭,棟,等,島,党 わ=話,羽,把 そく=足,則,速 ぞく=足 つぶ=粒 はこ=箱 ぱこ=箱 わり=割 どる=ドル ふん=分 ぷん=分 びょう=秒 しゅうかん=週間 かげつ=か月,ヶ月,カ月,ヵ月 にち=日 さい=歳,才 ねん=年 きろ=キロ,km,kg とん=トン,t せんち=センチ,cm " +
        "つぼ=坪 だん=段,団 しょく=食 はく=泊,拍 ぱく=泊,拍 はん=版,班,半 ごう=号,合 くみ=組 しょう=章,勝,升,小 こう=項,校,港 しゃ=社,者,車 もん=問,門,文 はつ=発 い=位 ご=語,後 きゅう=級,球 ほ=歩 ぶ=部,分 さら=皿 しき=式 へん=編,辺,遍,篇 " +
        "れん=連 じょう=条,畳,錠,乗,城,帖 たく=択 しつ=室 つう=通 しゅ=種,首 ひょう=票,表,俵 ぴょう=票,俵 ぶん=分,文 せつ=節 まん=万 おく=億 ちょう=兆,丁,町,帖 め=目 めい=名 じ=時,字,次,児 きょく=曲,局 ぎょう=行 く=区,句 ひん=品 びん=便,瓶 しゅう=週,周,州 " +
        "かん=巻,缶,館,貫,間,冠 せん=千,戦,線,銭,船,選 き=期,機,基,騎 くち=口 かぶ=株 ちゃく=着 てき=滴 れつ=列 せき=席,隻,石 ぜん=膳 たば=束 ふくろ=袋 きれ=切れ しゃく=尺 すん=寸 か=課,科,日 とおり=通り しな=品 ぐん=軍,群 てい=邸 しま=島 じかん=時間 せいき=世紀 くらす=クラス ぱーせんと=パーセント");

    /// <summary>
    /// 数える単位ではないが、数字のすぐ後ろに実際に書く字 (第3弾・3大問題・3晩・3藩・3賞・1汁3菜)。覚えた・登録した字がこれなら、今までどおり使う。
    /// 同じ読みで変換エンジンが出す漢字を全部見て選んだ (2026-12-28)。迷う字は入れる: 入れれば、覚えた人には今までどおりの答えが出る。
    /// <see cref="Units"/> と分けるのは、変換エンジンの答えがこの字でも、覚えた変換を外す理由にはならないため (覚えた 3勘が を 3感が にしない)。
    /// 園 (えん) は入れない: 円 を優先する。
    /// </summary>
    private static readonly Dictionary<string, string[]> Written = Merge(Units, Table(
        "だい=大 だん=弾,談 ばん=晩,盤,判 はん=藩,犯,判,翻,飯 しょう=省,賞,床,将,証,唱,抄 せつ=説 きょく=極 とう=塔,刀,灯,投,湯,筒,答,燈 さい=菜,彩,祭 けん=圏,権,券,鍵 げん=元,弦 てん=展,転 しょく=色,職 じょう=丈,場,状 じ=寺 しき=色 " +
        "かん=感,艦,管,観,刊 しゃ=舎,射,写 かい=会,界,戒 がい=街 き=季,器,気 こう=稿,講,高,候,光,考 しゅう=集,宗 たく=卓,宅 ぐん=郡 そく=束 ぞく=族 しゃく=勺 さつ=札,刷 にん=名 ちょう=超,挺,庁,頂,調,張 てい=艇,訂 こ=庫,湖 はい=牌,盃 ぱい=牌,盃 " +
        "びょう=病 ごう=業 しゅ=酒 くみ=組み きゅう=休,宮 へん=片 びん=壜 せん=泉,扇 か=架,荷,価,家 く=苦 はこ=函 とん=噸,瓲 かげつ=ケ月,箇月 きれ=切 てき=的 まん=萬 えん=圓 どる=弗"));

    private static Dictionary<string, string[]> Table(string words) => words.Split(' ').Select(w => w.Split('=')).ToDictionary(w => w[0], w => w[1].Split(','), StringComparer.Ordinal);

    private static Dictionary<string, string[]> Merge(Dictionary<string, string[]> a, Dictionary<string, string[]> b) =>
        a.ToDictionary(p => p.Key, p => b.TryGetValue(p.Key, out var more) ? [.. p.Value, .. more] : p.Value, StringComparer.Ordinal);

    /// <summary>数えることばとちょうど同じ読みか。登録した語は、このときだけ外す (海斗 = かいと、リョウ = りょう は外さない)。</summary>
    public static bool IsCounterReading(string reading) => reading.Length >= 2 && Units.ContainsKey(reading);

    /// <summary>
    /// 数字のすぐ後ろの文節 (reading) で、覚えた・登録した字 (word) をやめて、変換エンジンの答え (shown) を使うか:
    /// 答えが数えることば (枚を) で、word が数字の後ろに書く字 (階を・弾を) でも、漢字を使わない書き方 (%・$・㎏) でもないとき。
    /// </summary>
    public static bool Yields(string reading, string shown, string word) => shown != word && IsCounter(Units, reading, shown) && !IsCounter(Written, reading, word) && !IsWrittenWithoutKanji(reading, word);

    /// <summary>漢字の無い字か (ぱーせんと = %、きろ = ㎏・キログラム、まい = まい)。同じ数えることばの書き方の違いなので残す。読みをカタカナにしただけのもの (マイ・ケン) は、名前のことが多いので違うとみなす。</summary>
    private static bool IsWrittenWithoutKanji(string reading, string word)
    {
        var (r, w) = (reading.Length, word.Length);
        while (r > 0 && w > 0 && reading[r - 1] == word[w - 1]) { r--; w--; }
        return !word.AsSpan(0, w).ContainsAnyInRange('一', '龠') && (w == 0 || word[..w] != CompositionText.ToKatakana(reading[..r]));
    }

    /// <summary>text が、reading と読む数えることば (続いてもよい: 万円・回分) + かな か。</summary>
    private static bool IsCounter(Dictionary<string, string[]> words, string reading, string text, bool continued = false)
    {
        if (continued && reading == text) return true;
        foreach (var (head, texts) in words)
        {
            if (!reading.StartsWith(head, StringComparison.Ordinal)) continue;
            foreach (var t in texts)
                if (text.StartsWith(t, StringComparison.Ordinal) && IsCounter(words, reading[head.Length..], text[t.Length..], continued: true)) return true;
        }
        return false;
    }

    /// <summary>
    /// 数えることばと同じ読みの名前 + 敬称 (けん|さん・まい|ちゃん) で始まるか。人の名前とわかるので、覚えた・登録した字を外さない (3健さん。件さん とは言わない)。
    /// 敬称の後ろは、終わりか助詞だけ: 3けんさんしょう (3件参照)・3まいさんぷる (3枚サンプル) は名前ではない。人・名 には敬称が付く (3名さま) ので除く。
    /// </summary>
    public static bool StartsWithPersonName(string kana) =>
        Units.Keys.Any(name => name is not ("にん" or "めい") && kana.StartsWith(name, StringComparison.Ordinal)
            && Honorifics.Any(h => kana.AsSpan(name.Length).StartsWith(h, StringComparison.Ordinal) && EndsWord(kana.AsSpan(name.Length + h.Length))));

    private static bool EndsWord(ReadOnlySpan<char> rest) => rest.IsEmpty || rest[0] is not (>= 'ぁ' and <= 'ゖ') || "はがをにとものでへやだ".Contains(rest[0]);

    private static readonly string[] Honorifics = ["さん", "ちゃん", "くん", "さま", "せんせい", "せんぱい"];

    /// <summary>大きな数の読みと字。</summary>
    private static readonly (string Reading, string Text)[] Scales = [("まん", "万"), ("おく", "億"), ("ちょう", "兆")];

    /// <summary>
    /// 数量の数字のすぐ後ろの文節 (reading = 変換エンジンの答え shown) が 万・億・兆 + 助詞だけなら、その字 (マンの → 万の)。直さないなら null。
    /// 変換エンジンは、1 けたの数字の後ろの 万・億 と、数字の後ろの 兆 を、別の語 (マン・奥・長) と答える。
    /// 漢字 2 字以上の語 (漫画・調整) と、数字の後ろに書くほかの字 (3丁・1,000超) と、マント・デー (まんとを・まんでー) は変えない。損: 2マンのライブ → 2万のライブ、3奥の部屋 → 3億の部屋。
    /// </summary>
    /// <param name="next">次の文節の字。無ければ空。</param>
    public static string? Scale(string reading, string shown, string next)
    {
        foreach (var (head, text) in Scales)
        {
            if (!reading.StartsWith(head, StringComparison.Ordinal)) continue;
            if (IsCounter(Written, reading, shown) || shown.Count(c => c is >= '一' and <= '龠') >= 2) return null;
            var rest = reading[head.Length..];
            if (rest is "とを" or "とが" or "でー" || rest == "と" && next is ['を' or 'が', ..]) return null;
            return (rest.Length == 0 ? CounterAfterNumber.StartsWithParticleText(next) : CounterAfterNumber.Particles(rest)) ? text + rest : null;
        }
        return null;
    }
}
