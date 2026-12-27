// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Composition;
using Meltype.Input;

namespace Meltype.Tests;

/// <summary>
/// 要件 144: 数量 (5kg)・英単語 (iPhone)・登録した語 (香坂) のすぐ後ろの助詞を、変換エンジンに「前に語がある」と伝えて選ぶ (5kg竹 → 5kgだけ)。
/// 変換エンジンの答えは、2026-12-27 に本物の azooKey (学習なし・Zenzai OFF) が返した文節をそのまま写したもの。A で始まる読みは、頭に A を付けて頼んだときの答え。
/// </summary>
internal static class AfterTypedWord144Tests
{
    /// <summary>本物の答えを写した変換エンジン。頼まれた読みを覚える。表に無い読みは、かなのまま 1 文節で返す。</summary>
    private sealed class RecordedConverter : IKanjiConverter
    {
        private static readonly Dictionary<string, string> Answers = new(StringComparer.Ordinal)
        {
            ["だけ"] = "だけ=竹", ["Aだけ"] = "Aだけ=Aだけ", ["だけの"] = "だけの=竹の", ["Aだけの"] = "Aだけの=Aだけの", ["だけのもんだい"] = "だけ=竹|のもんだい=の問題", ["Aだけのもんだい"] = "Aだけ=Aだけ|のもんだい=の問題",
            ["だけ200"] = "だけ200=岳200", ["Aだけ200"] = "Aだけ200=Aだけ200", ["だけんすう"] = "だけん=打鍵|すう=数", ["Aだけんすう"] = "Aだ=Aだ|けんすう=けんすう", ["だけんです"] = "だけんです=打鍵です",
            ["Aだけんです"] = "Aだけんです=Aだけんです", ["しか"] = "しか=歯科", ["Aしか"] = "Aしか=Aしか", ["しかない"] = "しかない=鹿内", ["Aしかない"] = "A=A|しかない=しかない", ["しかつんでない"] = "しかつんでない=死活んでない",
            ["Aしかつんでない"] = "Aしか=Aしか|つんでない=積んでない", ["しかつかえない"] = "しか=しか|つかえない=使えない", ["Aしかつかえない"] = "Aしか=Aしか|つかえない=使えない", ["しかと"] = "しかと=シカト", ["Aしかと"] = "A=A|しかと=シカト",
            ["しかとはいえない"] = "しか=歯科|とはいえない=とは言えない", ["Aしかとはいえない"] = "Aしか=Aしか|とはいえない=とは言えない", ["しかにいかない"] = "しか=歯科|にいかない=に行かない", ["Aしかにいかない"] = "Aしか=Aしか|にいかない=に行かない",
            ["しかのよやく"] = "しか=歯科|のよやく=の予約", ["Aしかのよやく"] = "A=A|しか=歯科|のよやく=の予約", ["しかへいかない"] = "しかへ=歯科へ|いかない=行かない", ["Aしかへいかない"] = "Aしか=Aしか|へいか=陛下|ない=内",
            ["しかまでいけない"] = "しかまで=歯科まで|いけない=行けない", ["Aしかまでいけない"] = "Aしか=Aしか|まで=間で|いけない=行けない", ["しかくりにっくにいかない"] = "しか=歯科|くりにっく=クリニック|にいかない=に行かない",
            ["Aしかくりにっくにいかない"] = "Aしか=Aしか|くりにっく=クリニック|にいかない=に行かない", ["しかくりにっくにまずでんわする"] = "しか=歯科|くりにっくにまず=クリニックにまず|でんわする=電話する", ["しかくもってない"] = "しかく=資格|もってない=持ってない",
            ["Aしかくもってない"] = "Aしかくもってない=Aしかくもってない", ["しかでない"] = "しかでない=歯科でない", ["Aしかでない"] = "Aしか=Aしか|でない=出ない", ["しかせっていできない"] = "しか=歯科|せっていできない=設定できない",
            ["Aしかせっていできない"] = "Aしか=Aしか|せっていできない=設定できない", ["ばかり"] = "ばかり=秤", ["Aばかり"] = "Aばかり=Aばかり", ["ばかりみる"] = "ばかり=ばかり|みる=見る", ["Aばかりみる"] = "Aばかりみる=Aばかりみる",
            ["さえ"] = "さえ=サエ", ["Aさえ"] = "Aさえ=Aさえ", ["さえない"] = "さえない=冴えない", ["Aさえない"] = "Aさえない=Aさえない", ["すら"] = "すら=スラ", ["Aすら"] = "Aすら=Aすら", ["なの"] = "なの=名の",
            ["Aなの"] = "Aなの=Aなの", ["なのってきた"] = "なのってきた=名乗ってきた", ["Aなのってきた"] = "Aなのってきた=Aなのってきた", ["よね"] = "よね=米", ["Aよね"] = "Aよね=Aよね", ["よねだ"] = "よねだ=米田",
            ["Aよねだ"] = "Aよねだ=Aよねだ", ["かしら"] = "かしら=頭", ["Aかしら"] = "Aかしら=Aかしら", ["かしらと"] = "かしらと=頭と", ["Aかしらと"] = "Aかしらと=Aかしらと", ["だの"] = "だの=ダの", ["Aだの"] = "Aだの=Aだの",
            ["まで"] = "まで=間で", ["Aまで"] = "Aまで=Aまで", ["までは"] = "までは=間では", ["Aまでは"] = "Aまでは=Aまでは", ["までつかう"] = "ま=間|でつかう=で使う", ["Aまでつかう"] = "Aまで=Aまで|つかう=使う",
            ["までのめる"] = "まで=間で|のめる=飲める", ["Aまでのめる"] = "Aまでのめる=Aまでのめる", ["いか"] = "いか=イカ", ["Aいか"] = "A=A|いか=以下", ["いかの"] = "いかの=イカの", ["Aいかの"] = "A=A|いかの=以下の",
            ["いかしきれない"] = "いかしきれない=活かしきれない", ["Aいかしきれない"] = "A=A|いか=以下|しきれない=しきれない", ["いない"] = "いない=いない", ["Aいない"] = "A=A|いない=以内", ["いないに"] = "いないに=いないに",
            ["Aいないに"] = "A=A|いないに=以内に", ["のみ"] = "のみ=飲み", ["Aのみ"] = "Aのみ=Aのみ", ["のみの"] = "のみの=ノミの", ["Aのみの"] = "Aのみの=Aのみの", ["のみ、"] = "のみ、=飲み、", ["Aのみ、"] = "Aのみ、=Aのみ、",
            ["のみのこした"] = "のみ=飲み|のこした=残した", ["Aのみのこした"] = "Aのみ=Aのみ|のこした=残した", ["のみたい"] = "のみたい=飲みたい", ["Aのみたい"] = "Aのみたい=Aのみたい", ["のみおわる"] = "のみ=飲み|おわる=終わる",
            ["Aのみおわる"] = "Aのみ=Aのみ|おわる=終わる", ["ばいく"] = "ばいく=バイク", ["とも"] = "とも=友", ["Aとも"] = "Aとも=Aとも", ["ともと"] = "ともと=友と", ["Aともと"] = "Aと=Aと|もと=元",
            ["ともれんけいできる"] = "とも=共|れんけいできる=連携できる", ["Aともれんけいできる"] = "Aとも=Aとも|れんけいできる=連携できる", ["ともや"] = "ともや=友也", ["Aともや"] = "Aともや=Aともや", ["ともね"] = "ともね=共寝",
            ["Aともね"] = "Aともね=Aともね", ["さえこ"] = "さえこ=冴子", ["Aさえこ"] = "A=A|さえこ=小枝子", ["のみにたいおう"] = "のみ=ノミ|にたいおう=に対応", ["Aのみにたいおう"] = "Aのみ=Aのみ|にたいおう=に対応",
            ["のみのきのう"] = "のみ=ノミ|のきのう=の機能", ["Aのみのきのう"] = "Aのみ=Aのみ|のきのう=の機能", ["いかしかおくれない"] = "いかしか=イカしか|おくれない=遅れない", ["Aいかしかおくれない"] = "A=A|いかしか=以下しか|おくれない=遅れない",
            ["しかくれない"] = "しかくれない=資格れない", ["Aしかくれない"] = "Aしかくれない=Aしかくれない", ["しかなんかいかない"] = "しかなんか=歯科なんか|いかない=行かない", ["Aしかなんかいかない"] = "Aしか=Aしか|なんかいかない=何回かない",
            ["なのを"] = "なのを=ナノを", ["Aなのを"] = "Aなのを=Aなのを", ["ごと"] = "ごと=毎", ["Aごと"] = "Aごと=Aごと", ["ごとのせってい"] = "ごと=言|のせってい=の設定", ["Aごとのせってい"] = "Aごと=Aごと|のせってい=の設定",
            ["くらい"] = "くらい=位", ["Aくらい"] = "Aくらい=Aくらい", ["くらいです"] = "くらいです=暗いです", ["Aくらいです"] = "Aくらいです=Aくらいです", ["ほど"] = "ほど=程", ["Aほど"] = "Aほど=Aほど",
            ["ほどかな"] = "ほどかな=解かな", ["Aほどかな"] = "Aほどかな=Aほどかな", ["しかよやくできない"] = "しか=歯科|よやくできない=予約できない", ["Aしかよやくできない"] = "Aしか=Aしか|よやくできない=予約できない",
            ["しかはいらない"] = "しか=歯科|はいらない=はいらない", ["Aしかはいらない"] = "Aしか=Aしか|はいらない=入らない", ["しかよやくしなきゃ"] = "しか=歯科|よやくしなきゃ=予約しなきゃ", ["Aしかよやくしなきゃ"] = "Aしか=Aしか|よやくしなきゃ=予約しなきゃ",
            ["しかよやくわすれずに"] = "しか=歯科|よやく=予約|わすれずに=忘れずに", ["Aしかよやくわすれずに"] = "Aしか=Aしか|よやく=予約|わすれずに=忘れずに", ["しかよやくとらないと"] = "しか=歯科|よやく=予約|とらないと=取らないと",
            ["Aしかよやくとらないと"] = "Aしか=Aしか|よやく=予約|とらないと=取らないと", ["しかつういん"] = "しか=歯科|つういん=通院", ["Aしかつういん"] = "Aしか=Aしか|つういん=痛いん", ["しかなのででられない"] = "しかなので=歯科なので|でられない=出られない",
            ["Aしかなのででられない"] = "Aしかなので=Aしかなので|でられない=出られない", ["しかからいかない"] = "しかから=歯科から|いかない=行かない", ["Aしかからいかない"] = "Aしか=Aしか|からいかない=辛いかない",
            ["しかならいかない"] = "しかなら=歯科なら|いかない=行かない", ["Aしかならいかない"] = "Aしかならいかない=Aしかならいかない", ["しかごむり"] = "しかご=シカゴ|むり=無理", ["Aしかごむり"] = "Aしか=Aしか|ごむり=ご無理",
            ["のみのいち"] = "のみのいち=蚤の市", ["Aのみのいち"] = "Aのみ=Aのみ|のいち=の一", ["ともどもよろしく"] = "ともども=共々|よろしく=よろしく", ["Aともどもよろしく"] = "Aとも=Aとも|ど=度|もよろしく=もよろしく",
            ["しかわからん"] = "しか=然|わからん=わからん", ["Aしかわからん"] = "Aしか=Aしか|わからん=わからん", ["しかはいってない"] = "しか=歯科|はいってない=は言ってない", ["Aしかはいってない"] = "Aしか=Aしか|はいってない=入ってない",
            ["しかやることがない"] = "しかやる=然やる|ことがない=ことがない", ["Aしかやることがない"] = "Aしかやる=Aしかやる|ことがない=ことがない", ["しかみたいものがない"] = "しかみたい=歯科みたい|ものがない=ものがない",
            ["Aしかみたいものがない"] = "A=A|しかみたい=しか見たい|ものがない=ものがない", ["しかたべん"] = "しかた=仕方|べん=弁", ["Aしかたべん"] = "Aしか=Aしか|たべん=食べん",
            ["しかよやくあるのでいけない"] = "しか=歯科|よやく=予約|あるので=あるので|いけない=行けない", ["Aしかよやくあるのでいけない"] = "Aしか=Aしか|よやく=予約|あるので=あるので|いけない=行けない",
            ["しかよやくしないとね"] = "しか=歯科|よやくし=予約し|ないとね=ないとね", ["Aしかよやくしないとね"] = "Aしか=Aしか|よやくし=予約し|ないとね=ないとね", ["しかよやくしなければ"] = "しか=歯科|よやくしなければ=予約しなければ",
            ["Aしかよやくしなければ"] = "Aしか=Aしか|よやくしなければ=予約しなければ", ["しかへやがみつからない"] = "しか=然|へや=部屋|がみつからない=が見つからない", ["Aしかへやがみつからない"] = "Aしか=Aしか|へや=部屋|がみつからない=が見つからない",
            ["しかよやくしないとなあ"] = "しか=歯科|よやくしないとなあ=予約しないとなあ", ["Aしかよやくしないとなあ"] = "Aしか=Aしか|よやくしないとなあ=予約しないとなあ", ["しかよやくまず、"] = "しか=歯科|よやくまず、=予約まず、",
            ["Aしかよやくまず、"] = "Aしか=Aしか|よやくまず、=予約まず、", ["しかつういんでおくれます。すみません"] = "しか=歯科|つういんで=通院で|おくれます。=遅れます。|すみません=すみません",
            ["Aしかつういんでおくれます。すみません"] = "Aしか=Aしか|つういんで=痛いんで|おくれます。=遅れます。|すみません=すみません", ["しかよやくあります。さんかできません"] = "しか=歯科|よやく=予約|あります。=あります。|さんかできません=参加できません",
            ["Aしかよやくあります。さんかできません"] = "Aしか=Aしか|よやく=予約|あります。=あります。|さんかできません=参加できません", ["しかよやくすみません"] = "しか=歯科|よやく=予約|すみません=すみません",
            ["Aしかよやくすみません"] = "Aしか=Aしか|よやく=予約|すみません=すみません", ["しかよやくかもしれない"] = "しか=歯科|よやく=予約|かもしれない=かもしれない", ["Aしかよやくかもしれない"] = "Aしか=Aしか|よやく=予約|かもしれない=かもしれない",
            ["しかよやくだねー"] = "しかよやくだねー=歯科予約だねー", ["Aしかよやくだねー"] = "Aしかよやくだねー=Aしか予約だねー", ["しかよやくかならず"] = "しか=歯科|よやく=予約|かならず=必ず", ["Aしかよやくかならず"] = "Aしか=Aしか|よやく=予約|かならず=必ず",
            ["しかよやくもれなく"] = "しか=歯科|よやく=予約|もれなく=漏れなく", ["Aしかよやくもれなく"] = "Aしか=Aしか|よやく=予約|もれなく=漏れなく", ["しかよやくおくれないように"] = "しか=歯科|よやく=予約|おくれ=遅れ|ないように=ないように",
            ["Aしかよやくおくれないように"] = "Aしか=Aしか|よやく=予約|おくれ=遅れ|ないように=ないように", ["しかよやくいれないと"] = "しか=歯科|よやく=予約|いれないと=入れないと", ["Aしかよやくいれないと"] = "Aしか=Aしか|よやく=予約|いれないと=入れないと",
            ["しかよやくかえないと"] = "しか=歯科|よやく=予約|かえないと=変えないと", ["Aしかよやくかえないと"] = "Aしか=Aしか|よやく=予約|かえないと=変えないと", ["しかよやくじかんわからない"] = "しか=歯科|よやく=予約|じかん=時間|わからない=わからない",
            ["Aしかよやくじかんわからない"] = "Aしか=Aしか|よやく=予約|じかん=時間|わからない=わからない", ["しかきゃんせるしないで"] = "しか=歯科|きゃんせるしないで=キャンセルしないで", ["Aしかきゃんせるしないで"] = "Aしか=Aしか|きゃんせるしないで=キャンセルしないで",
            ["しかへんこうしないといけない"] = "しか=歯科|へんこうし=変更し|ないといけない=ないといけない", ["Aしかへんこうしないといけない"] = "Aしか=Aしか|へんこうし=変更し|ないといけない=ないといけない", ["しかれんらくこない"] = "しか=歯科|れんらく=連絡|こない=来ない",
            ["Aしかれんらくこない"] = "Aしか=Aしか|れんらく=連絡|こない=来ない", ["しかたんとうがいない"] = "しか=歯科|たんとう=担当|がいない=がいない", ["Aしかたんとうがいない"] = "Aしか=Aしか|たんとう=担当|がいない=がいない",
            ["しかさんかしなくて"] = "しか=歯科|さんかしなくて=参加しなくて", ["Aしかさんかしなくて"] = "Aしか=Aしか|さんかしなくて=参加しなくて", ["しかよやくとれない"] = "しか=歯科|よやく=予約|とれない=取れない",
            ["Aしかよやくとれない"] = "Aしか=Aしか|よやく=予約|とれない=取れない", ["しかよやくできず"] = "しか=歯科|よやくできず=予約できず", ["Aしかよやくできず"] = "Aしか=Aしか|よやくできず=予約できず",
            ["しかにゅうかいできなかった"] = "しか=歯科|にゅうかい=入会|できなかった=できなかった", ["Aしかにゅうかいできなかった"] = "Aしか=Aしか|にゅうかい=入会|できなかった=できなかった", ["しかかくにんできなければ"] = "しか=歯科|かくにんできなければ=確認できなければ",
            ["Aしかかくにんできなければ"] = "Aしか=Aしか|かくにんできなければ=確認できなければ", ["しかへんこうできなくて"] = "しか=歯科|へんこうできなくて=変更できなくて", ["Aしかへんこうできなくて"] = "Aしか=Aしか|へんこうできなくて=変更できなくて",
            ["しかへんこうできません"] = "しか=歯科|へんこう=変更|できません=できません", ["Aしかへんこうできません"] = "Aしか=Aしか|へんこう=変更|できません=できません", ["しかよやくできないです"] = "しか=歯科|よやく=予約|できないです=できないです",
            ["Aしかよやくできないです"] = "Aしか=Aしか|よやく=予約|できないです=できないです", ["しかよやくできません。すみません"] = "しか=歯科|よやく=予約|できません。=できません。|すみません=すみません",
            ["Aしかよやくできません。すみません"] = "Aしか=Aしか|よやく=予約|できません。=できません。|すみません=すみません", ["しかよやくとりけせない"] = "しか=歯科|よやく=予約|とりけせない=取り消せない",
            ["Aしかよやくとりけせない"] = "Aしか=Aしか|よやく=予約|とりけせない=取り消せない", ["しかにっていがあわない"] = "しか=歯科|にってい=日程|があわない=が合わない", ["Aしかにっていがあわない"] = "Aしか=Aしか|にってい=日程|があわない=が合わない",
            ["しかにっていがあわず"] = "しか=歯科|にっていが=日程が|あわず=合わず", ["Aしかにっていがあわず"] = "Aしか=Aしか|にっていが=日程が|あわず=合わず", ["しかにゅうかいをみとめない"] = "しか=歯科|にゅうかいを=入会を|みとめない=認めない",
            ["Aしかにゅうかいをみとめない"] = "Aしか=Aしか|にゅうかいを=入会を|みとめない=認めない", ["しかたいおうしない"] = "しか=歯科|たいおうしない=対応しない", ["Aしかたいおうしない"] = "Aしか=Aしか|たいおうしない=対応しない",
            ["しかたいおうしなかった"] = "しか=歯科|たいおうしなかった=対応しなかった", ["Aしかたいおうしなかった"] = "Aしか=Aしか|たいおうしなかった=対応しなかった", ["しかのんでいない"] = "しかのん=歯科のん|でいない=でいない",
            ["Aしかのんでいない"] = "Aしか=Aしか|のん=飲ん|でいない=でいない", ["しかみたいことがない"] = "しかみたい=歯科みたい|ことがない=ことがない", ["Aしかみたいことがない"] = "A=A|しかみたい=しか見たい|ことがない=ことがない",
            ["しかつういんやすめない"] = "しか=歯科|つういん=通院|やすめない=休めない", ["Aしかつういんやすめない"] = "Aしか=Aしか|つういん=痛いん|やすめない=休めない", ["しかくりにっくのちず"] = "しか=然|くりにっく=クリニック|のちず=の地図",
            ["Aしかくりにっくのちず"] = "Aしか=Aしか|くりにっく=クリニック|のちず=の地図", ["しかくりにっく"] = "しか=歯科|くりにっく=クリニック", ["Aしかくりにっく"] = "Aしか=Aしか|くりにっく=クリニック", ["しかだよ"] = "しかだよ=歯科だよ",
            ["Aしかだよ"] = "Aしかだよ=Aしかだよ", ["しかなので"] = "しかなので=歯科なので", ["Aしかなので"] = "Aしかなので=Aしかなので", ["しかかな"] = "しかかな=歯科かな", ["Aしかかな"] = "Aしかかな=Aしかかな",
            ["いないから"] = "いないから=いないから", ["Aいないから"] = "A=A|いないから=以内から", ["しかよやくできない。わすれないで"] = "しか=歯科|よやくできない。=予約できない。|わすれないで=忘れないで",
            ["Aしかよやくできない。わすれないで"] = "Aしか=Aしか|よやくできない。=予約できない。|わすれないで=忘れないで", ["しかよやくができない"] = "しか=歯科|よやく=予約|ができない=ができない", ["Aしかよやくができない"] = "Aしか=Aしか|よやく=予約|ができない=ができない",
            ["しかきゃんせるをうけつけない"] = "しか=歯科|きゃんせるを=キャンセルを|うけつけない=受け付けない", ["Aしかきゃんせるをうけつけない"] = "Aしか=Aしか|きゃんせるを=キャンセルを|うけつけない=受け付けない",
            ["しかでなおせなかった"] = "しかで=歯科で|なおせなかった=治せなかった", ["Aしかでなおせなかった"] = "Aしか=Aしか|でなおせなかった=出直せなかった", ["しかよやくしないとやばい"] = "しか=歯科|よやく=予約|しないとやばい=しないとやばい",
            ["Aしかよやくしないとやばい"] = "Aしか=Aしか|よやく=予約|しないとやばい=しないとやばい", ["しかりょうきんはらわないとだね"] = "しか=歯科|りょうきん=料金|はらわ=払わ|ないとだね=ないとだね",
            ["Aしかりょうきんはらわないとだね"] = "Aしか=Aしか|りょうきん=料金|はらわ=払わ|ないとだね=ないとだね", ["しかよやくとれないといけない"] = "しか=歯科|よやく=予約|とれ=取れ|ないといけない=ないといけない",
            ["Aしかよやくとれないといけない"] = "Aしか=Aしか|よやく=予約|とれ=取れ|ないといけない=ないといけない", ["しかよやくきゃんせるりょうかからない"] = "しか=歯科|よやく=予約|きゃんせるりょう=キャンセル料|かからない=かからない",
            ["Aしかよやくきゃんせるりょうかからない"] = "Aしか=Aしか|よやく=予約|きゃんせるりょう=キャンセル料|かからない=かからない",
            ["しかよやくいれなくちゃ"] = "しか=歯科|よやく=予約|いれ=入れ|なくちゃ=なくちゃ", ["Aしかよやくいれなくちゃ"] = "Aしか=Aしか|よやく=予約|いれ=入れ|なくちゃ=なくちゃ",
            ["しかよやくきめなければならない"] = "しか=歯科|よやく=予約|きめ=決め|なければならない=なければならない", ["Aしかよやくきめなければならない"] = "Aしか=Aしか|よやく=予約|きめ=決め|なければならない=なければならない",
            ["しかよやくきめないと"] = "しか=歯科|よやく=予約|きめないと=決めないと", ["Aしかよやくきめないと"] = "Aしか=Aしか|よやく=予約|きめないと=決めないと", ["しかりょうきんしらべないと"] = "しか=歯科|りょうきん=料金|しらべないと=調べないと",
            ["Aしかりょうきんしらべないと"] = "Aしか=Aしか|りょうきん=料金|しらべないと=調べないと", ["しかよやくきめないとこまる"] = "しか=歯科|よやく=予約|きめない=決めない|とこまる=と困る",
            ["Aしかよやくきめないとこまる"] = "Aしか=Aしか|よやく=予約|きめない=決めない|とこまる=と困る", ["しかよやくせずにいった"] = "しか=歯科|よやくせず=予約せず|にいった=に行った", ["Aしかよやくせずにいった"] = "Aしか=Aしか|よやくせず=予約せず|にいった=に行った",
            ["しかよやくへんこうできませんか"] = "しか=歯科|よやく=予約|へんこう=変更|できませんか=できませんか", ["Aしかよやくへんこうできませんか"] = "Aしか=Aしか|よやく=予約|へんこう=変更|できませんか=できませんか",
            ["しかますいしてたべられない"] = "しか=歯科|ますいして=麻酔して|たべられない=食べられない", ["Aしかますいしてたべられない"] = "Aしか=Aしか|ますいして=麻酔して|たべられない=食べられない", ["しかどうさしません"] = "しか=歯科|どうさ=動作|しません=しません",
            ["Aしかどうさしません"] = "Aしか=Aしか|どうさ=動作|しません=しません", ["しかくえない"] = "しかく=資格|えない=得ない", ["Aしかくえない"] = "Aしか=Aしか|くえない=食えない", ["しかみたいです"] = "しかみたいです=歯科みたいです",
            ["Aしかみたいです"] = "Aしか=Aしか|みたいです=見たいです",
            ["しかよやくとれないかきく"] = "しか=歯科|よやく=予約|とれないか=取れないか|きく=聞く", ["Aしかよやくとれないかきく"] = "Aしか=Aしか|よやく=予約|とれないか=取れないか|きく=聞く",
            ["しかよやくできないですか"] = "しか=歯科|よやくでき=予約でき|ないですか=ないですか", ["Aしかよやくできないですか"] = "Aしか=Aしか|よやくでき=予約でき|ないですか=ないですか",
            ["しかほけんしょうもってなくてもだいじょうぶ"] = "しか=歯科|ほけんしょう=保険証|もって=持って|なくてもだいじょうぶ=なくても大丈夫", ["Aしかほけんしょうもってなくてもだいじょうぶ"] = "Aしか=Aしか|ほけんしょう=保険証|もって=持って|なくてもだいじょうぶ=なくても大丈夫",
            ["しかよやくおくれませんように"] = "しか=歯科|よやく=予約|おくれ=遅れ|ませんように=ませんように", ["Aしかよやくおくれませんように"] = "Aしか=Aしか|よやく=予約|おくれ=遅れ|ませんように=ませんように",
           
            ["しかよやくしないといっぱいになる"] = "しか=歯科|よやく=予約|しないと=しないと|いっぱいになる=いっぱいになる", ["Aしかよやくしないといっぱいになる"] = "Aしか=Aしか|よやく=予約|しないと=しないと|いっぱいになる=いっぱいになる",
            ["しかよやくきめないとしたのこがこまる"] = "しか=歯科|よやく=予約|きめないと=決めないと|したの=下の|こが=子が|こまる=困る", ["Aしかよやくきめないとしたのこがこまる"] = "Aしか=Aしか|よやく=予約|きめないとした=決めないとした|のこが=の子が|こまる=困る",
            ["しかくれじっとかーどうけつけてませんか"] = "しかくれじっとかーどうけつけてませんか=歯科クレジットカード受け付けてませんか", ["Aしかくれじっとかーどうけつけてませんか"] = "Aしかくれじっとかーどうけつけてませんか=Aしかクレジットカード受け付けてませんか",
        };

        /// <summary>そのテストだけの答え (Answers と同じ書き方)。</summary>
        public Dictionary<string, string> Extra { get; } = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = [];
        public string? Convert(string hiragana) => ConvertClauses(hiragana) is { } c ? string.Concat(c.Select(x => x.Text)) : null;
        public IReadOnlyList<ConversionClause>? ConvertClauses(string hiragana, string? context = null)
        {
            Asked.Add(hiragana);
            if (!Extra.TryGetValue(hiragana, out var answer) && !Answers.TryGetValue(hiragana, out answer)) return [new(hiragana, hiragana)];
            return answer.Split('|').Select(x => x.Split('=')).Select(x => new ConversionClause(x[0], x[1])).ToList();
        }
    }

    private static CompositionTests.Keyboard Keyboard(bool live = false, ConversionHistory? history = null, UserDictionary? words = null, RecordedConverter? converter = null, string? before = null, ContextRules? rules = null)
    {
        var k = new CompositionTests.Keyboard(live: live, history: history, userDictionary: words, converter: converter ?? new RecordedConverter(), contextRules: rules);
        k.Host.PrecedingText = before;
        return k;
    }

    /// <summary>打って Space で変換し、Enter で確定した文字。</summary>
    private static string Convert(string typed, ConversionHistory? history = null, UserDictionary? words = null, string? before = null)
    {
        var k = Keyboard(history: history, words: words, before: before);
        k.Type(typed + " \n");
        return k.Host.Document;
    }

    private static void All(params (string Typed, string Expected)[] cases)
    {
        foreach (var (typed, expected) in cases) Assert.Equal(expected, Convert(typed), typed);
    }

    private static ConversionHistory Learned(params (string Reading, string Text)[] words)
    {
        var history = new ConversionHistory(null);
        foreach (var (reading, text) in words) history.Remember(reading, text);
        return history;
    }

    // ---- 直す形 (実装前は落ちる) ----

    [Test]
    public static void Req144_DakeAndShika_AfterQuantity() =>
        All(("5kgdake", "5kgだけ"), ("100mldake", "100mlだけ"), ("16GBdake", "16GBだけ"), ("3kgshika", "3kgしか"), ("5minsshika", "5minsしか"),
            ("5kgdakeno", "5kgだけの"), ("5kgdakenomondai", "5kgだけの問題"), ("16GBshikanai", "16GBしかない"), ("16GBshikatundenai", "16GBしか積んでない"),
            ("3.5dake", "3.5だけ"), ("1,000dake", "1,000だけ"), ("1GBshikakurenai", "1GBしかくれない"), ("5kgshikakuenai", "5kgしか食えない"));

    [Test]
    public static void Req144_OtherParticles_AfterQuantity() =>
        All(("5kgbakari", "5kgばかり"), ("5kgsae", "5kgさえ"), ("5kgsura", "5kgすら"), ("5kgnano", "5kgなの"), ("5kgyone", "5kgよね"), ("5kgkashira", "5kgかしら"), ("5kgdano", "5kgだの"),
            ("5kgmadeha", "5kgまでは"), ("5kgmadetukau", "5kgまで使う"));

    [Test]
    public static void Req144_BelowWithinOnly_AfterQuantity() =>
        All(("5kgika", "5kg以下"), ("5kgikano", "5kg以下の"), ("100mlika", "100ml以下"), ("5kginai", "5kg以内"), ("5kginaini", "5kg以内に"), ("3.5ika", "3.5以下"), ("1,000ika", "1,000以下"),
            ("100mlnomi", "100mlのみ"), ("100mlnomino", "100mlのみの"), ("16GBnominitaiou", "16GBのみに対応"), ("5MBikashikaokurenai", "5MB以下しか遅れない"));

    /// <summary>ごとの → 言の、くらいです → 暗いです のように、はっきり別の語になるときだけ直す。</summary>
    [Test]
    public static void Req144_GotoKuraiHodo_WhenTheAnswerIsAnotherWord() =>
        All(("5kggotonosettei", "5kgごとの設定"), ("5kgkuraidesu", "5kgくらいです"), ("5kghodokana", "5kgほどかな"), ("10:30kuraidesu", "10:30くらいです"));

    [Test]
    public static void Req144_AfterEnglishWord() =>
        All(("iphonedake", "iphoneだけ"), ("iphonedakeno", "iphoneだけの"), ("githubshikanai", "githubしかない"), ("iphoneshikadenai", "iphoneしか出ない"), ("iphoneshikasetteidekinai", "iphoneしか設定できない"),
            ("linebakari", "lineばかり"), ("iphonetomorenkeidekiru", "iphoneとも連携できる"), ("PDFnominokinou", "PDFのみの機能"), ("12/25dake", "12/25だけ"),
            ("12/25shikayoyakudekinai", "12/25しか予約できない"), ("iphoneshikahairanai", "iphoneしか入らない"), ("iphoneshikahaittenai", "iphoneしか入ってない"),
            ("12/25shikayarukotoganai", "12/25しかやることがない"), ("12/25shikamitaimonoganai", "12/25しか見たいものがない"), ("iphoneshikatabenn", "iphoneしか食べん"), ("12/25shikaheyagamitukaranai", "12/25しか部屋が見つからない"), ("iphoneshikawakaran", "iphoneしかわからん"), ("iphoneshikakurenai", "iphoneしかくれない"));

    /// <summary>今の答えが 歯科… でも、しか のすぐ後ろが打ち消しの動詞なら しか にする (歯科予約できない → しか予約できない)。</summary>
    [Test]
    public static void Req144_Shika_BeforeANegatedVerb() =>
        All(("12/25shikayoyakutorenai", "12/25しか予約取れない"), ("12/25shikayoyakudekizu", "12/25しか予約できず"), ("12/25shikanyuukaidekinakatta", "12/25しか入会できなかった"), ("12/25shikakakuninndekinakereba", "12/25しか確認できなければ"),
            ("12/25shikahennkoudekinakute", "12/25しか変更できなくて"), ("12/25shikahennkoudekimasenn", "12/25しか変更できません"), ("12/25shikayoyakudekinaidesu", "12/25しか予約できないです"),
            ("12/25shikayoyakudekimasenn.sumimasenn", "12/25しか予約できません。すみません"), ("12/25shikayoyakutorikesenai", "12/25しか予約取り消せない"), ("12/25shikanitteigaawanai", "12/25しか日程が合わない"),
            ("12/25shikanitteigaawazu", "12/25しか日程が合わず"), ("12/25shikanyuukaiwomitomenai", "12/25しか入会を認めない"), ("12/25shikayoyakugadekinai", "12/25しか予約ができない"), ("12/25shikakyannseruwouketukenai", "12/25しかキャンセルを受け付けない"), ("12/25shikayoyakudekinai.wasurenaide", "12/25しか予約できない。忘れないで"), ("iphoneshikataioushinai", "iphoneしか対応しない"), ("androidshikataioushinakatta", "androidしか対応しなかった"),
            ("iphoneshikanonndeinai", "iphoneしか飲んでいない"), ("12/25shikamitaikotoganai", "12/25しか見たいことがない"), ("iphoneshikadousashimasenn", "iphoneしか動作しません"));

    /// <summary>登録した語・同梱の語句で区切った続きも、変換エンジンには前の語が伝わらない (食事だけ → 食事竹。登録しなければ正しいのに、登録すると崩れる)。</summary>
    [Test]
    public static void Req144_AfterRegisteredOrBundledWord()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("めるたいぷ", "Meltype") is null && words.Add("こうさか", "香坂") is null, "登録できる");
        foreach (var (typed, expected) in new[] { ("merutaipudake", "Meltypeだけ"), ("kousakashikanai", "香坂しかない"), ("kousakamadeha", "香坂までは"), ("kousakashika", "香坂歯科"), ("kousakashikaniikanai", "香坂歯科に行かない") })
            Assert.Equal(expected, Convert(typed, words: words), typed);
        var bundled = new UserDictionary(null, builtIn: true);
        foreach (var (typed, expected) in new[] { ("shokujidake", "食事だけ"), ("shokujishikanai", "食事しかない"), ("ohimesamadakeno", "お姫様だけの") }) Assert.Equal(expected, Convert(typed, words: bundled), typed);
    }

    [Test]
    public static void Req144_LiveConversion_AndCommitWithoutConverting()
    {
        var k = Keyboard(live: true);
        k.Type("5kgdake");
        Assert.Equal("5kgだけ", k.Showing, "打っている間の表示");
        k.Type("\n");
        Assert.Equal("5kgだけ", k.Host.Document, "Enter だけで確定");
        k = Keyboard(live: true);
        k.Type("100mldake200ml ");
        Assert.Equal("100mlだけ200ml ", k.Host.Document, "英字で終わるときの Space (そのまま確定)");
        // 同じ読みを、単独と単位の後ろで続けて打つ: ライブ変換の覚えを使い回さない
        k = Keyboard(live: true);
        foreach (var (typed, expected) in new[]
                 {
                     ("dakenomondai", "竹の問題"), ("100mldakenomondai", "100mlだけの問題"), ("dakenomondai", "竹の問題"),
                     ("iphonekuraidesu", "iphone暗いです"), ("100mlkuraidesu", "100mlくらいです"), ("iphonekuraidesu", "iphone暗いです"),
                 })
        {
            k.Type(typed);
            Assert.Equal(expected, k.Showing, typed);
            while (k.Host.View is not null) k.Press(VirtualKeys.Escape);
        }
    }

    [Test]
    public static void Req144_AfterCommittedWord()
    {
        foreach (var before in new[] { "5kg", "今日は5kg", "iPhone" }) Assert.Equal("だけの", Convert("dakeno", before: before), before);
        Assert.Equal("以下", Convert("ika", before: "100"), "確定した数字の後ろ");
        foreach (var (typed, expected) in new[] { ("dake100mlno", "だけ100mlの"), ("dake10kgno", "だけ10kgの") }) Assert.Equal(expected, Convert(typed, before: "5kg"), "続きの途中に、また単位が入る");
        var k = Keyboard(live: true, before: "5kg");
        k.Type("dake200ml ");
        Assert.Equal("だけ200ml ", k.Host.Document, "確定した 5kg の後ろで、英字で終わるときの Space");
    }

    [Test]
    public static void Req144_WinsOverLearnedWord()
    {
        var history = Learned(("しか", "鹿"), ("いか", "イカ"));
        Assert.Equal("16GBしか", Convert("16GBshika", history), "覚えた 鹿 より助詞");
        Assert.Equal("16GBしか使えない", Convert("16GBshikatukaenai", history), "変換エンジンが かな と答えたときも");
        Assert.Equal("5kg以下", Convert("5kgika", history));
        Assert.Equal("5kgだけの難題", Convert("5kgdakenomondai", Learned(("だけ", "竹"), ("のもんだい", "の難題"))), "助詞の後ろの文節では、覚えた変換を使う");
        // 覚えた 暗い は、助詞の くらい より先にしない (位・程・毎・迄 を覚えたときだけ先)
        var others = Learned(("くらい", "暗い"), ("くらいです", "暗いです"), ("ほど", "解"), ("ごと", "言"), ("まで", "間で"));
        foreach (var (typed, expected) in new[] { ("5kgkurai", "5kg位"), ("5kgkuraidesu", "5kgくらいです"), ("5kghodo", "5kg程"), ("5kggotonosettei", "5kgごとの設定"), ("5kgmade", "5kgまで") })
            Assert.Equal(expected, Convert(typed, others), typed);
        Assert.Equal("鹿", Convert("shika", history), "単独では、覚えた 鹿 のまま");
        Assert.Equal("鹿", history.Get("しか"), "学習は書き換えない");
    }

    // ---- 変えない形 (実装前から通る) ----

    [Test]
    public static void Req144_OrdinaryWords_AreUnchanged() =>
        All(("5kgbaiku", "5kgバイク"), ("5kgbakarimiru", "5kgばかり見る"), ("100mlmadenomeru", "100mlまで飲める"), ("5kgdakensuu", "5kg打鍵数"), ("5kgdakendesu", "5kg打鍵です"), ("5kgshikato", "5kgシカト"), ("5kgyoneda", "5kg米田"), ("5kgkashirato", "5kg頭と"),
            ("iphonesaenai", "iphone冴えない"), ("NTTnanottekita", "NTT名乗ってきた"), ("linetomo", "line友"), ("linetomoto", "line友と"), ("MCtomoya", "MC友也"), ("MCtomone", "MC共寝"), ("iphonesaeko", "iphone冴子"), ("iPodnanowo", "iPodナノを"), ("16GBikashikirenai", "16GB活かしきれない"),
            ("500mlnomitai", "500ml飲みたい"), ("500mlnomiowaru", "500ml飲み終わる"), ("500mlnominokoshita", "500ml飲み残した"), ("500mlnomi,", "500ml飲み、"), ("5kgnominoiti", "5kg蚤の市"),
            ("iphonenomi", "iphone飲み"), ("iphoneika", "iphoneイカ"), ("iphoneinai", "iphoneいない"), ("5kginaikara", "5kgいないから"), ("iphonekuraidesu", "iphone暗いです"), ("12/25inai", "12/25いない"), ("10:30inai", "10:30いない"));

    /// <summary>英字の名前の歯科 (MT歯科) と資格 (AWS資格) は、助詞の しか と読み違えない。</summary>
    [Test]
    public static void Req144_DentalClinicAndLicense_AreUnchanged() =>
        All(("MTshika", "MT歯科"), ("MTshikanoyoyaku", "MT歯科の予約"), ("MTshikaniikanai", "MT歯科に行かない"), ("MTshikaheikanai", "MT歯科へ行かない"), ("MTshikamadeikenai", "MT歯科まで行けない"), ("MTshikanankaikanai", "MT歯科なんか行かない"),
            ("PCshikatohaienai", "PC歯科とは言えない"), ("MTshikakurinikkuniikanai", "MT歯科クリニックに行かない"), ("MTshikakurinikkunimazudennwasuru", "MT歯科クリニックにまず電話する"), ("MTshikakurinikkunochizu", "MT然クリニックの地図"),
            ("AWSshikakumottenai", "AWS資格持ってない"), ("5kgshikaniikanai", "5kg歯科に行かない"), ("5kgshikamadeikenai", "5kg歯科まで行けない"),
            ("24hshikakurinikku", "24h歯科クリニック"), ("24hshikadayo", "24h歯科だよ"), ("24hshikananode", "24h歯科なので"), ("24hshikakana", "24h歯科かな"), ("24hshikamitaidesu", "24h歯科みたいです"),
            // 予定のメモ: 打ち消しに見える言い方が後ろにあっても、しか と組になる形 (すぐ後ろが打ち消しの動詞) でなければ、歯科 のまま
            ("12/25shikayoyakushinakya", "12/25歯科予約しなきゃ"), ("12/25shikayoyakutoranaito", "12/25歯科予約取らないと"), ("12/25shikayoyakuwasurezuni", "12/25歯科予約忘れずに"), ("12/25shikayoyakushinaitone", "12/25歯科予約しないとね"),
            ("12/25shikayoyakushinaitonaa", "12/25歯科予約しないとなあ"), ("12/25shikayoyakushinakereba", "12/25歯科予約しなければ"), ("12/25shikayoyakuarunodeikenai", "12/25歯科予約あるので行けない"), ("12/25shikadenaosenakatta", "12/25歯科で治せなかった"), ("12/25shikayoyakushinaitoyabai", "12/25歯科予約しないとやばい"), ("12/25shikaryoukinharawanaitodane", "12/25歯科料金払わないとだね"), ("12/25shikayoyakutorenaitoikenai", "12/25歯科予約取れないといけない"), ("12/25shikayoyakukyannseruryoukakaranai", "12/25歯科予約キャンセル料かからない"),
            ("12/25shikayoyakuirenakutya", "12/25歯科予約入れなくちゃ"), ("12/25shikayoyakukimenakerebanaranai", "12/25歯科予約決めなければならない"), ("12/25shikayoyakukimenaito", "12/25歯科予約決めないと"), ("12/25shikaryoukinnshirabenaito", "12/25歯科料金調べないと"),
            ("12/25shikayoyakukimenaitokomaru", "12/25歯科予約決めないと困る"), ("12/25shikayoyakusezuniitta", "12/25歯科予約せずに行った"), ("12/25shikayoyakuhennkoudekimasennka", "12/25歯科予約変更できませんか"), ("12/25shikamasuishitetaberarenai", "12/25歯科麻酔して食べられない"),
            ("12/25shikayoyakutorenaikakiku", "12/25歯科予約取れないか聞く"), ("12/25shikayoyakudekinaidesuka", "12/25歯科予約できないですか"), ("12/25shikahokennshoumottenakutemodaijoubu", "12/25歯科保険証持ってなくても大丈夫"), ("12/25shikayoyakuokuremasennyouni", "12/25歯科予約遅れませんように"),
            ("12/25shikayoyakushinaitoippaininaru", "12/25歯科予約しないといっぱいになる"), ("12/25shikayoyakukimenaitoshitanokogakomaru", "12/25歯科予約決めないと下の子が困る"), ("MTshikakurejittoka-douketuketemasennka", "MT歯科クレジットカード受け付けてませんか"),
            ("12/25shikatuuin", "12/25歯科通院"), ("12/25shikatuuinnyasumenai", "12/25歯科通院休めない"),
            ("10:30shikananodederarenai", "10:30歯科なので出られない"), ("MTshikakaraikanai", "MT歯科から行かない"), ("MTshikanaraikanai", "MT歯科なら行かない"), ("12/25shikagomuri", "12/25シカゴ無理"),
            ("12/25shikatuuinndeokuremasu.sumimasenn", "12/25歯科通院で遅れます。すみません"), ("12/25shikayoyakuarimasu.sankadekimasenn", "12/25歯科予約あります。参加できません"), ("12/25shikayoyakusumimasenn", "12/25歯科予約すみません"),
            ("12/25shikayoyakukamoshirenai", "12/25歯科予約かもしれない"), ("12/25shikayoyakudane-", "12/25歯科予約だねー"), ("12/25shikayoyakukanarazu", "12/25歯科予約必ず"), ("12/25shikayoyakumorenaku", "12/25歯科予約漏れなく"),
            ("12/25shikayoyakuokurenaiyouni", "12/25歯科予約遅れないように"), ("12/25shikayoyakuirenaito", "12/25歯科予約入れないと"), ("12/25shikayoyakukaenaito", "12/25歯科予約変えないと"),
            ("12/25shikayoyakujikannwakaranai", "12/25歯科予約時間わからない"), ("12/25shikakyannserushinaide", "12/25歯科キャンセルしないで"), ("12/25shikahennkoushinaitoikenai", "12/25歯科変更しないといけない"),
            ("12/25shikarennrakukonai", "12/25歯科連絡来ない"), ("12/25shikatantougainai", "12/25歯科担当がいない"), ("12/25shikasannkashinakute", "12/25歯科参加しなくて"));

    /// <summary>位・程・毎 は誤りではないので変えない。迄 と覚えさせた人と、人の名前 (紗英・智也・菜乃) を覚えさせた人には、覚えた変換を先に出す。</summary>
    [Test]
    public static void Req144_StyleAndLearnedNames_AreKept()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("まつもと", "松本") is null, "登録できる");
        var names = Learned(("さえ", "紗英"), ("ともや", "智也"), ("なの", "菜乃"), ("よね", "ヨネ"), ("かしら", "頭"));
        foreach (var (typed, expected) in new[] { ("matsumotosae", "松本紗英"), ("matsumototomoya", "松本智也"), ("matsumotonano", "松本菜乃"), ("matsumotoyone", "松本ヨネ"), ("matsumotokashira", "松本頭"), ("matsumototomodomoyoroshiku", "松本共々よろしく") })
            Assert.Equal(expected, Convert(typed, names, words), typed);
        All(("5kgkurai", "5kg位"), ("5kghodo", "5kg程"), ("5kggoto", "5kg毎"), ("5kgmade", "5kgまで"));
        Assert.Equal("5kg迄", Convert("5kgmade", Learned(("まで", "迄"))), "覚えた 迄");
        Assert.Equal("5kg迄の", Convert("5kgmadeno", Learned(("までの", "迄の"))), "覚えた 迄の");
        // 助詞と読んだうえでの書き方 (しか無い・以下の を 以下ノ …) は、覚えたものを使う
        Assert.Equal("16GBしか無い", Convert("16GBshikanai", Learned(("しかない", "しか無い"))), "覚えた しか無い");
    }

    [Test]
    public static void Req144_WithoutTypedWord_IsUnchanged()
    {
        All(("dake", "竹"), ("shika", "歯科"), ("ika", "イカ"), ("nomi", "飲み"));
        foreach (var before in new[] { "これ", "近くの", "5kg ", "iPhone ", "5kg。" }) Assert.Equal("歯科", Convert("shika", before: before), $"前が「{before}」");
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("こうさか", "香坂") is null, "登録できる");
        Assert.Equal("竹香坂", Convert("dakekousaka", words: words), "登録した語の前");
    }

    /// <summary>
    /// 選んだ文字の再変換では、直前に確定した別の場所の「5kg」を、前の語とみなさない。読みに戻して (BackSpace・Esc) 変換し直しても、ライブ変換でも同じ。
    /// 次の入力からは、いつもどおり前の語を見る。
    /// </summary>
    [Test]
    public static void Req144_ReconvertedSelection_IgnoresTheLastCommit()
    {
        foreach (var live in new[] { false, true })
            foreach (var back in new[] { VirtualKeys.Back, VirtualKeys.Escape })
            {
                var how = $"(ライブ変換 {live}、キー {back})";
                var k = Keyboard(live: live);
                k.Type("5kg\n");
                Assert.True(k.Controller.ReconvertKana("だけのもんだい", "竹の問題"), "再変換できる " + how);
                k.Controller.Pump();
                Assert.Equal("竹の問題", k.Showing, how);
                k.Press(back);
                Assert.Equal(live ? "竹の問題" : "だけのもんだい", k.Showing, "読みに戻した表示 " + how);
                k.Type(" ");
                Assert.Equal("竹の問題", k.Showing, "変換し直す " + how);
                k.Type("\n5kg\ndakenomondai \n");
                Assert.Equal("5kg竹の問題5kgだけの問題", k.Host.Document, "次の入力 " + how);
            }
    }

    /// <summary>「変換後も続けて入力」が ON のとき、再変換した語 (iPhone) に続けて打った助詞には、その語が前にあると伝わる。</summary>
    [Test]
    public static void Req144_TypingOnAfterAReconvertedWord_SeesThatWord()
    {
        foreach (var live in new[] { false, true })
        {
            var k = Keyboard(live: live, converter: new RecordedConverter { Extra = { ["あいふぉん"] = "あいふぉん=iPhone" } });
            k.Continue = true;
            k.Type("5kg\n");
            Assert.True(k.Controller.ReconvertKana("あいふぉん", "アイフォン"), "再変換できる");
            k.Type("dakenomondai \n");
            Assert.Equal("5kgiPhoneだけの問題", k.Host.Document, $"ライブ変換 {live}");
        }
    }

    /// <summary>長い読み (50 文字より長い) でも、単位のすぐ後ろにある最初の区切りの助詞は直す。</summary>
    [Test]
    public static void Req144_FirstChunkOfALongReading_IsFixed()
    {
        var rest = new string('か', 40);
        var converter = new RecordedConverter { Extra = { ["だけの" + rest + "。"] = $"だけの=竹の|{rest}。={rest}。", ["Aだけの" + rest + "。"] = $"Aだけの=Aだけの|{rest}。={rest}。" } };
        var k = Keyboard(converter: converter);
        k.Type("5kgdakeno" + string.Concat(Enumerable.Repeat("ka", 40)) + "." + string.Concat(Enumerable.Repeat("ka", 12)) + " \n");
        Assert.Equal("5kgだけの" + rest + "。" + new string('か', 12), k.Host.Document);
    }

    /// <summary>長い読みは 50 文字までに区切って変換する。頭を付けるのは最初の区切りだけで、「。」の後ろから始まる 2 つ目には付けない。</summary>
    [Test]
    public static void Req144_LaterChunkOfALongReading_IsUnchanged() =>
        Assert.Equal("5kg" + new string('か', 48) + "。竹の", Convert("5kg" + string.Concat(Enumerable.Repeat("ka", 48)) + ".dakeno"));

    [Test]
    public static void Req144_OldAnswer_StaysInTheList()
    {
        var k = Keyboard();
        k.Type("5kgdake ");
        k.Press(VirtualKeys.Right);
        Assert.Equal("だけ・竹", string.Join("・", k.Host.View!.Candidates.Take(2)), "もとの答え (竹) は 2 番目");
    }

    [Test]
    public static void Req144_RegisteredWord_Wins()
    {
        var words = new UserDictionary(null, builtIn: false);
        Assert.True(words.Add("だけ", "嶽") is null, "登録できる");
        Assert.Equal("5kg嶽", Convert("5kgdake", words: words), "登録した語は今までどおり先");
    }

    /// <summary>文脈の手がかりの辞書 (contexts.txt) は、覚えた変換と同じく、助詞より先に当たる (今までどおり)。</summary>
    [Test]
    public static void Req144_ContextRule_Wins()
    {
        var rules = new ContextRules();
        rules.AddText("だけ 嶽 : 登山\n");
        var k = Keyboard(before: "登山の", rules: rules);
        k.Type("5kgdake \n");
        Assert.Equal("5kg嶽", k.Host.Document, "手がかりがあるとき");
    }

    [Test]
    public static void Req144_ZenzaiOn_AsksNothingExtra()
    {
        var converter = new RecordedConverter();
        var k = Keyboard(converter: converter);
        k.WideContext = true;
        k.Type("5kgdake \n");
        Assert.Equal("5kg竹", k.Host.Document, "Zenzai ON の答えには手を加えない (本物の Zenzai は だけ と答える)");
        Assert.True(!converter.Asked.Any(r => r.StartsWith('A')), "余分に頼まない: " + string.Join(",", converter.Asked));
    }

    [Test]
    public static void Req144_AsksOnceMore_OnlyForTheListedWords()
    {
        foreach (var typed in new[] { "5kgbaiku", "iphonewo", "5kgyori", "kyouhadake", "dake", "MTshikanoyoyaku", "iphonenomi", "5kgkurai" })
        {
            var converter = new RecordedConverter();
            Keyboard(live: true, converter: converter).Type(typed + " ");
            Assert.True(!converter.Asked.Any(r => r.StartsWith('A')), $"{typed}: 余分に頼まない: " + string.Join(",", converter.Asked));
        }
        // 頼み直すのは、1 打鍵に 1 回まで (同じ読みは覚えているので、もう頼まない)
        var counted = new RecordedConverter();
        var k = Keyboard(live: true, converter: counted);
        foreach (var c in "100mldakenomondai")
        {
            var asked = counted.Asked.Count(r => r.StartsWith('A'));
            k.Type(c.ToString());
            Assert.True(counted.Asked.Count(r => r.StartsWith('A')) - asked <= 1, $"{c} の打鍵で 1 回まで: " + string.Join(",", counted.Asked));
        }
    }

    // ---- 決まりだけ (変換エンジンを通さない) ----

    [Test]
    public static void Req144_Rules_WordBefore()
    {
        foreach (var (before, texts) in new[]
                 {
                     (TypedWord.Quantity, "5kg 16GB 4K 3.5 1,000 今日は5kg 100"), (TypedWord.DateOrTime, "12/25 10:30 2026-12-25"),
                     (TypedWord.Word, "iPhone iPhone15 v2 h264 近くのAWS"), (TypedWord.None, "香坂 C# 5kg。 iPhone、 (web)"),
                 })
            foreach (var text in texts.Split(' ')) Assert.Equal(before.ToString(), TypedWordFollower.Before(text).ToString(), text);
        Assert.Equal("None", TypedWordFollower.Before("5kg ").ToString(), "間に空白");
    }

    /// <summary>読み reading の今の答え shown を、頼み直した答え answer に替えるか。</summary>
    private static bool Replaces(TypedWord before, string reading, string shown, string answer) =>
        TypedWordFollower.Find(reading, shown, before) is { } f && !f.IsAnswer(shown) && !f.KeepsShown(shown, before) && f.Accepts(answer, shown, before);

    /// <summary>助詞の後ろに続く文字ごとに、替えるもの (yes) と替えないもの (no)。空白で区切る。_ は、続きが無い。</summary>
    private static void Next(TypedWord before, string reading, string shown, string particle, string yes, string no)
    {
        foreach (var (list, expected) in new[] { (yes, true), (no, false) })
            foreach (var next in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                Assert.Equal(expected, Replaces(before, reading, shown, particle + (next == "_" ? "" : next)), $"{shown} → {particle}{next}");
    }

    [Test]
    public static void Req144_Rules_WhatFollowsTheParticle()
    {
        Next(TypedWord.Word, "だけ", "竹", "だけ", "_ の だ 200", "んです");
        Next(TypedWord.Word, "ばかり", "秤", "ばかり", "_ だ 見る", "");
        Next(TypedWord.Word, "すら", "スラ", "すら", "_ 無い", "");
        Next(TypedWord.Word, "だの", "ダの", "だの", "_ 何だの", "");
        Next(TypedWord.Word, "なの", "名の", "なの", "_ で だ に が か は よ ね さ 、 。 ？ ！", "って を れ り");
        Next(TypedWord.Word, "よね", "米", "よね", "_ ー ね え ぇ っ 、 。 ？ ！", "だ が");
        Next(TypedWord.Word, "かしら", "頭", "かしら", "_ ー ね っ 、 。 ？ ！", "と が");
        Next(TypedWord.Word, "とも", "共", "とも", "連携 書く", "_ の に へ を が は と で ね 、 。 ？ ！");
        Next(TypedWord.Quantity, "いか", "イカ", "以下", "_ の に で は を も と か な だ ま さ ね よ じ へ や 、 。 ？ ！ しか って ばかり くらい がいい 対象 サイズ 5 KB から より", "しきれない つ ん が が、 が。 が？ が！ がな 釣り");
        Next(TypedWord.Quantity, "いない", "いない", "以内", "_ に で の です 、 。 か", "から ので のに けど ければ んです し らしい みたい");
        Next(TypedWord.Quantity, "のみ", "飲み", "のみ", "_ の で を が は なら 。", "、 たい 残した に");
        Next(TypedWord.Word, "のみ", "ノミ", "のみ", "_ に の 対応", "");
        Next(TypedWord.Quantity, "のみ", "蚤の市", "のみ", "", "の市");
        Next(TypedWord.Quantity, "しか", "歯科", "しか", "_ ない 積んでない くれない できない もてない もらえない もどらない もうない もっていない もどれない", "の に へ を が は と 、 。 ？ ！ く で まで じゃ なんか なんて など から より って も");
        // 今の答えで決めるもの
        foreach (var (before, reading, answer, yes, no) in new[]
                 {
                     (TypedWord.Word, "さえ", "さえ", "サエ 冴えみない", "冴えない 冴えて 冴える 冴えた 冴え渡る 冴えわたる 冴えず 冴えます 冴子 紗英 佐伯"),
                     (TypedWord.Word, "とも", "とも書く", "共書く", "共々 友 友也 朋子"),
                     (TypedWord.Quantity, "くらい", "くらい", "暗い", "位 くらい"), (TypedWord.DateOrTime, "くらい", "くらい", "暗い", ""), (TypedWord.Word, "くらい", "くらい", "", "暗い"),
                     (TypedWord.Word, "ほど", "ほど", "解", "程 ほど"), (TypedWord.Word, "ごと", "ごと", "言", "毎 ごと"),
                     (TypedWord.Word, "いか", "以下", "", "イカ"), (TypedWord.DateOrTime, "いか", "以下", "", "イカ"), (TypedWord.DateOrTime, "いない", "以内", "", "いない"), (TypedWord.Word, "のみ", "のみ", "", "飲み"),
                     (TypedWord.Quantity, "しかない", "しかない", "鹿内 歯科ない 資格れない 資格得ない 歯科ださない 歯科だせない 歯科だそう 歯科だして 歯科だしたい 歯科だします 歯科みたいもの",
                         "シカゴ 歯科クリニック 歯科センター 歯科オフィス 歯科医院 歯科院 歯科診療 歯科治療 歯科検診 歯科健診 歯科通院 歯科衛生士 歯科技工士 歯科助手 歯科外来 歯科大学 歯科だよ 歯科だし、 歯科なので 歯科なんです 歯科かな 歯科かも 歯科みたいな 歯科みたいに 歯科みたいだ 歯科みたいです 歯科系のもの"),
                     (TypedWord.Word, "しかない", "しかない", "鹿内 資格れない", "資格 資格得ない シカゴ"),
                 })
        {
            foreach (var shown in yes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Assert.True(Replaces(before, reading, shown, answer), $"{before} の後ろ: {shown} → {answer}");
            foreach (var shown in no.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Assert.True(!Replaces(before, reading, shown, answer), $"{before} の後ろ: {shown} のまま");
        }
    }

    /// <summary>語や日付の後ろの しか。今の答えが 歯科… なら、すぐ後ろが打ち消しの動詞のときだけ。そうでなければ (然・鹿内)、打ち消しがあるとき。</summary>
    [Test]
    public static void Req144_Rules_ShikaAfterWord()
    {
        foreach (var before in new[] { TypedWord.Word, TypedWord.DateOrTime })
        {
            Next(before, "しかない", "歯科", "しか",
                "できない 予約できない 予約できなかった 予約できなくて 予約できなければ 予約できません 予約できず 予約ができない 予約できないです 予約できないですから 予約できないでしょう 予約できないでしょうから 予約できないかも 予約できませんから 予約できないと困る 取れない 取れなかった 取れません 取れず 取れないと言われた 取れないかも 取れないから 取れませんから 予約取り消せない 使えない 書けない 上げない 任せない 死ねない 食べない 求めない 入れない 入ってない 入ってなくて 入ってなければ 入ってないと困る 飲んでない 飲んでいない 持って行けない " +
                "日程が合わない 日程が合わなかった 日程が合わず 出さない 待たない 呼ばない 読まない 走らない 対応しない 対応しなかった 対応しません 対応せず 対応しないと言われた 対応しないと言った 対応しないと言う 対応しないと言います 対応しないという 対応しないといわれた 対応しないといって 対応しないといった 対応しないと思われる 対応しないと思った 対応しないと思う 対応しないと思います 対応しないと聞いた 対応しないと聞きました 対応しないと書いてある 対応しないと書かれた 対応しないとのこと 対応しないとの連絡 入会を認めない 出ない 出なかった 出ません 出ず 見たいものがない 見たいことがなかった 予約できない。忘れないで",
                "予約 予約済み 予約です 予約あります 予約しなきゃ 予約しないと 予約しないとね 予約しないとな 予約しないとよ 予約しないとなあ 予約しないとなぁ 予約しないとなー 予約しないと、 予約しないと。 予約しないと？ 予約しないと！ 予約しないといけない 予約しないとだめ 予約しないとダメ 予約しないと駄目 予約しないとやばい 予約取り直さないとだね 料金払わないといかん 予約取れないといけない 予約取れないといかん 予約取れないとだめ 予約取れないとダメ 予約取れないと駄目 予約取れないとまずい 予約取れないとマズい 予約取れないとやばい 予約取れないとヤバい キャンセル料かからない " +
                "予約できないといけない 予約できないといかん 予約できないといかない 予約できないとだめ 予約できないとダメ 予約できないと駄目 予約できないとまずい 予約できないとマズい 予約できないとやばい 予約できないとヤバい 入ってないといけない " +
                "予約決めないと 予約決めないとね 予約決めないと困る 予約取れないと困る 予約決めなければならない 予約取れなければ 予約入れなくちゃ 予約決めなくていい 予約取れなくて 料金払わなくちゃ 料金払わなければ 予約せずに行った 予約取れずに 予約できずに 料金払わずに " +
                "予約できませんか 予約取れませんか 予約しませんか 予約取れませんでしたか 予約取れないか聞く 予約できないかな 予約できないですか 予約できないでしょうか 出ませんか 麻酔して食べられない " +
                "持ってなくても 持ってなくていい 持ってなくて大丈夫 予約遅れませんように 出ずに 予約決めないと不便 予約決めないと早く埋まる 予約しないといっぱいになる 予約しないといったん 予約しないと言い訳 予約しないと思い出せない 予約しないと聞けない 予約しないと書き直し 予約しないとのちのち 予約決めないと下の子が困る 予約決めないとしたの子 予約決めないとは 予約決めないとわかった クレジットカードを受け付けてませんか " +
                "予約しなければ 予約しなくて 予約忘れない 予約漏れなく 予約漏れないか 予約漏れないこと 予約わからない 予約分からない 予約遅れないように 予約しないで 予約入れないと 予約変えないと 予約かもしれない 予約すみません 予約だねー 予約必ず 連絡来ない 担当がいない 予約がない 辛いかない 予約あるので行けない 予約あります。参加できません 通院で遅れます。すみません");
            Next(before, "しかない", "然", "しか",
                "やることがない なかった なかろう なくて なければ なさそう やりません 使わず 使わずに 使わず、 使わず。 使わぬ わからん やらねえ 使えねー 無理 むり ダメ だめ 駄目", "クリニックの地図 占い ずっと通う 予約です");
        }
        // 歯科で… からは、しか出ない・しかできない だけ
        Next(TypedWord.Word, "しかでない", "歯科でない", "しか", "出ない 出なかった できない", "出直せなかった 出治れない 出城入れ直せない");
        Assert.True(Replaces(TypedWord.Word, "しかでない", "歯科出勤できない", "しか出勤できない"), "歯科出… は、出 で始まる語でもよい");
        Assert.True(TypedWordFollower.Find("しかのよやく", "歯科の予約", TypedWord.Word) is null, "読みに打ち消しが無ければ、頼み直さない");
        Assert.True(TypedWordFollower.Find("しかのよやく", "歯科の予約", TypedWord.Quantity) is not null, "数量の後ろでは、打ち消しが無くても頼む");
    }
}
