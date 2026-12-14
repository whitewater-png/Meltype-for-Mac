---
title: 絵文字・顔文字の候補を選んでも、学習で第 1 候補に上がらないようにする
status: draft
source: 2026-12-05 リョウさん『Aは進めて』(Mozkey 取り込み。Mozkey の README「顔文字候補の第1候補抑制」「絵文字候補の第1候補抑制」の考え方)
scope: core
---

# 075 絵文字・顔文字の候補を選んでも、学習で第 1 候補に上がらないようにする

## 背景 (誰が、何に困っているか)
- Mozkey は、絵文字・顔文字の候補を第 1 候補にせず、第 2 候補以下に残す。ただし、ユーザー辞書に同じ表記を明示登録した語は優先する。
- Meltype は、絵文字・顔文字を変換エンジンの候補の後ろに足している (`docs/USAGE.md`「絵文字・顔文字」)。ふだんは第 1 候補にならない。
- ところが、一度でも選び直して確定すると学習され、次から第 1 候補になる。
  - Core で確かめた結果 (同梱の絵文字辞書・テスト用の変換器。選び直す → 確定 → 同じ読みをもう一度変換):

    | 打鍵 | 選んだ候補 | 1 回目の並び | 学習後の並び |
    |---|---|---|---|
    | `egao ` | 😊 | えがお / 😊 / 😄 … | **😊** / えがお / 😄 … |
    | `neko ` | 🐱 | ねこ / 🐱 / 🐈 … | **🐱** / ねこ / 🐈 … |
    | `egao ` | (^^) | えがお / 😊 / 😄 / ☺️ / (^^) … | **(^^)** / えがお / 😊 … |
  - 打ち間違いで選んだ絵文字が、次の「えがお」から先頭に出る。「えがお」を日本語として打ちたいときに邪魔になる。

## 今の動き (既に分かっていること)
- 絵文字・顔文字は `src/Meltype.Core/Composition/CandidateDictionary.cs` の `Load` が `dictionaries/emoji.txt`・`emoji-cldr.txt`・利用者の `emoji.txt` から読み (`AddTabText`)、`CompositionController.JapaneseCandidates` が変換エンジンの候補・ユーザー辞書・単独変換の後ろに足す。
- 確定時の学習は `CompositionController.Learn` (`src/Meltype.Core/Composition/CompositionController.cs` 4132 行〜)。選び直した文節 (`Changed`) の「読み → 語」を `history.Remember` する。除外は、かな・カタカナのまま、英訳、計算の記号、日付・時刻、数、単位、時候の挨拶、クリップボード (4166 行)。**絵文字・顔文字の除外は無い**。
- 次の変換では `ConvertWithEngine` が `History.Get(読み)` を第 1 候補にする (2515 行)。
- 同じ除外の並びが 3 か所ある: `Learn` (履歴)、`RecordSuggestions` (ユーザー辞書への登録提案。4192 行)、`LearnConversion` (変換エンジン azooKey の学習。4225 行付近)。Mac では `Converter.learn` が azooKey の候補だけを学習する。
- 既存の似た仕組み: 時候の挨拶 (`IsSeasonalChoice`、`SeasonalGreetingsIntegrationTests.Choice_IsNotLearned`) と同じ形で除外できる。
- Mac の azooKey は `TextReplacer` で絵文字の候補も出す (`mac/Sources/MeltypeIME/Converter.swift` 105 行付近)。その学習が第 1 候補を変えるかは未確認 (下の「未確認」)。
- 本家 (yksr-melt/Meltype) の扱い: 分からない (クラウドからは届かない)。

## minimum の要件 (これだけは満たす)
1. 絵文字・顔文字の候補を選んで確定しても、次の変換で第 1 候補に上がらない。選んだ候補は 2 番目以降に残る。助詞つきの文節 (えがおが → 😊が) も同じ。
2. 履歴 (`ConversionHistory`)・登録提案・変換エンジンの学習の 3 つとも、この語を覚えない (3 か所で同じ判定 `IsEmojiChoice` を使う)。
3. 普通の記号変換 (ほし → ★、まる → ○、かける → ×、てん → 、 など) は、今までどおり学習される (回帰させない)。
4. ユーザー辞書に同じ「読み → 表記」を登録していれば、これまでどおり優先する (除外しない)。
5. 設定・保存データの形式は増やさない・変えない。すでに履歴に入っている学習はそのまま (消さない・書き換えない)。

## 非目標 (今回はやらない)
- すでに履歴に入っている絵文字の学習を消す・無視する (リョウさんの決定: そのまま残す)。
- 絵文字・顔文字の並べ替え・追加・辞書の中身の変更。
- 設定の新設 (「絵文字を学習する」の ON/OFF など)。
- 配布物・保存形式・ネットワーク・プロセス起動に関わる変更。

## 重なりの実測 (2026-12-05。実装前に同じ手順で数え直す)
- 絵文字辞書 (`dictionaries/emoji.txt` + `emoji-cldr.txt`) は 5194 読み・8788 組・2336 語。
- そのうち、`candidates.txt` / `loanwords.txt` / `brands.txt` (= `AddText` で読む普通の補助辞書) と**語が同じ**なのは 26 語、**読み → 語の組まで同じ**なのは 17 組 (すべて `candidates.txt`):
  - 語 26: `+ = @ ° × ÷ … ※ ← ↑ → ↓ − ■ □ ▲ △ ○ ● ★ ☆ ☎ ♪ 、 。 ・`
  - 組 17: あっとまーく→@、いこーる→=、かける→×、くてん→。、こめ→※、さんかく→▲、でんわ→☎、とうてん→、、ほし→★、ほし→☆、まる→○、まる→●、やじるし→←↑→↓、わる→÷
- 絵文字辞書には ASCII だけの語が 45 ある。内訳は ASCII 1 文字の記号 (`! # $ % & ' ( ) * + , - . / : ; < = > ? @ [ \\ ] ^ _ ` { | } ~`。CLDR 由来) と、ASCII だけの顔文字 (`(^^)` `(>_<)` `orz` `m(_ _)m` など)。
- 絵文字辞書の 8788 組の内訳 (作業コピーで数えた。語が Unicode の絵文字か・2 文字以上か、で分けた):

  | 区分 | 組 | 扱い |
  |---|---|---|
  | 語が Unicode の絵文字を含む (😊 ☺️ 👨‍👩‍👧 🇯🇵 など) | 7485 | **対象 (学習しない)** |
  | 複数文字の顔文字 (`(^^)` `m(_ _)m` `orz` など。語は 56 個) | 97 | **対象 (学習しない)** |
  | 1 文字の記号 (ASCII 115 組 + ASCII 以外 1074 組。ゆーろ→€、おんど→°、かっこ→『、ひらきすみつきかっこ→【、↕、≈ など) | 1189 | **対象外 (学習される)** |
  | 普通の補助辞書と同じ組 (上の 17 組) | 17 | **対象外 (学習される)** |

  対象は 7582 組、対象外は 1206 組 (1189 + 17)。1 文字の記号の語は 472 個。
- 組だけで判定すると (絵文字辞書にある組を全部絵文字扱い)、CLDR 由来の 1 文字記号約 1200 組まで学習されなくなる (回帰)。そこで、絵文字辞書の組のうち「語が Unicode の絵文字を含む」か「2 文字以上の顔文字」だけを対象にし、1 文字の記号・矢印・括弧は対象外 (今までどおり学習される) にする。

## 実装案 (最小のものから)

### 案 1 (決定): 学習の除外に 1 つ足す
設定は増やさない。時候の挨拶 (`IsSeasonalChoice`) と同じ形で、確定した文節が「絵文字・顔文字の候補」なら学習から外す。

判定 `IsEmojiChoice(clause)` の定義 (文節の読み R・候補 T。R・T から `CandidateDictionary.Endings` の末尾 (を・が・は … です) を外した R'・T' でも判定する。`Lookup` が w + rest を返す (えがおが → 😊が) ので、外さないと学習をすり抜ける):
1. **辞書の組**: (R', T') が、絵文字辞書の「読み → 語」の組の集合に入っていて、かつ T' が (a) Unicode の絵文字を含む (後述の 2 の判定)、または (b) 2 文字以上 (異体字選択子を除いて 2 つ以上の `Rune`。顔文字・`orz`)。次は対象外:
   - 語が 1 文字 (`Rune` 1 つ) の記号 (€ ° 『 【 ↕ ≈ ★ ※ + @ など。ASCII もそれ以外も)。
   - `AddText` 側 (candidates / loanwords / brands / 利用者の candidates.txt) に同じ (読み, 語) があるもの。今の 17 組はすべて 1 文字記号なので (b) でも外れるが、利用者の candidates.txt に顔文字を書いた場合のために残す。
2. **Unicode の補助判定** (azooKey の `TextReplacer` が別辞書 `emoji_all_E16.0.txt` から出す絵文字は、同梱の 2336 語に無く、1 では漏れる): T' が絵文字か。C# の標準には Emoji_Presentation の判定が無いので、`System.Text.Rune` で次の範囲を見る小さな表を `CandidateDictionary` (または Core の小さな静的クラス) に持つ。
   - 次の範囲に入る `Rune`: U+1F300〜1F64F、1F680〜1F6FF、1F7E0〜1F7EB、1F7F0、1F900〜1F9FF、1FA70〜1FAFF (チェス記号 U+1FA00〜1FA6F・補助矢印 U+1F800 台・麻雀牌 U+1F000 台などは含めない)、国旗 (U+1F1E6〜1F1FF)、Emoji_Presentation を持つ少数の U+1F0xx〜1F2xx (🀄 🃏 🅰 🅱 🅾 🅿 🆎 🆑〜🆚 🈁 🈂 🈚 🈯 🈲〜🈺 🉐 🉑)、Emoji_Presentation を持つ BMP の字 (⌚ ⌛ ⏩〜⏳ ⏸〜⏺ ◽◾ ☔ ☕ ♈〜♓ ♿ ⚓ ⚡ ⚪⚫ ⚽ ⚾ ⛄ ⛅ ⛎ ⛔ ⛪ ⛲ ⛳ ⛵ ⛺ ⛽ ✅ ✊✋ ✨ ❌ ❎ ❓〜❕ ❗ ➕〜➗ ➰ ➿ ⬛⬜ ⭐ ⭕)。
   - 異体字選択子 U+FE0F、キーキャップ U+20E3、ZWJ U+200D のどれかを含む文字列 (☺️ ❤️ 1️⃣ 👨‍👩‍👧 ⛹‍♂ など)。
   - 作業コピーで確かめた結果: azooKey の `emoji_all_E16.0.txt` の 1897 語はすべて拾える。U+FE0F を外すと、文字表示の絵文字 102 字 (☺ ❤ ✌ ☎ ✈ ♥ ✂ ✔ ✖ © ® ™ ↕ ↔ など) が漏れる。
   - 記号・ASCII・数字・かな・漢字だけの語 (★ ○ × 、 123) は判定しない (偽)。
   - 「絵文字を含む語」は、語のどこかに絵文字があれば真 (例: ありがとう😊 も学習しない)。
   - 絵文字 1 つ以上を含み、残りが助詞だけの文字列は真。
   - 限界 (実機で見つかった。2026-12-06、リョウさんが記録して進めると決定): 変換エンジン (azooKey) が独自に出す顔文字 (例: 笑顔を表す `(((o(*ﾟ▽ﾟ*)o)))` のような列。同梱の辞書には無い) は、文字の形からは判定しないため除外されず、学習される (TextEdit で選んで確定すると、同じ読みの第 1 候補になった)。同梱辞書にある顔文字と Unicode の絵文字は、実機でも第 1 候補に上がらないことを確認した。文字の形で顔文字を判定する規則は、普通の語 ((株)・URL など) を巻き込むので別の要件にする。
   - 限界 (リョウさんの決定どおり受け入れる損): 異体字選択子なしの文字表示の絵文字 (☺ ❤ ✂ ☎ など。上の 102 字) は、1 文字の記号として学習される。同梱辞書の「☺️」のように U+FE0F 付きで書いてある組は拾える。
   - 限界: 範囲は Emoji_Presentation を持つブロックに絞ってあるが、U+1F300〜1F64F などの中には絵文字でない字が少し混じる可能性がある (C# の標準に Emoji の判定が無いため。実装者は、表が azooKey の 1897 語を全部拾い、記号 1189 組を 1 つも拾わないことを数えて確かめる)。
3. **ユーザー辞書の例外**: `_options.UserDictionary?.Lookup(R)` が T を含む、または `Lookup(R')` が T' を含むなら、除外しない。登録語 えがお → 😊 があると egaoga は えがお + が に割れるが、Shift+→ で えがおが の 1 文節に広げると候補「😊が」が出て、確定できる (実在する経路)。このとき助詞を外した形 (えがお → 😊) の一致で例外にする。

実装の手順 (ファイル・関数単位):
1. `src/Meltype.Core/Composition/CandidateDictionary.cs`
   - `HashSet<(string Reading, string Word)> _emojiPairs` と `_plainPairs` を持つ。`AddTabText` は組を `_emojiPairs` に、`AddText` は組を `_plainPairs` に入れる (読み込み順に依らず、判定時に `_plainPairs` にある組を除く)。
   - `internal bool IsPlainPair(reading, word)`: 普通の補助辞書にある組か。`public bool IsEmojiChoice(reading, text)` の中で、`_emojiPairs` にあり、`_plainPairs` に無く、語が `ContainsEmoji` を満たすか 2 `Rune` 以上 (異体字選択子を数えない) なら真。1 文字の記号は偽。
   - `public static bool ContainsEmoji(string text)`: 上の補助判定。
   - `public bool IsEmojiChoice(string reading, string text)`: R・T と、`Endings` を外した R'・T' (空でない末尾ごとに) で、`IsEmojiPair || ContainsEmoji(T')` を調べる。
2. `src/Meltype.Core/Composition/CompositionController.cs`
   - `private bool IsEmojiChoice(Clause clause)` を `IsSeasonalChoice` の隣に足す。`_options.Candidates?.IsEmojiChoice(...)` かつ上のユーザー辞書の例外に当たらないとき真。
   - `Learn` の除外 (4166 行)、`RecordSuggestions` の `Where` (4192 行)、`LearnConversion` の条件 (4225 行付近) の 3 か所に `IsEmojiChoice(...)` を足す。
3. Swift は変えない。Core が `ILearningConverter.Learn` に渡す文節から外れるため、azooKey 側の絵文字 (`TextReplacer`) も、補助判定 (2) で絵文字と分かる限り学習されない。
4. `docs/USAGE.md` の「絵文字・顔文字」に 1 行: 「選んでも学習せず、次も候補の後ろに出ます (ユーザー辞書に登録した語は先頭に出せます)」。

得: 変更は Core の 2 ファイルと小さな表。設定・保存形式は変えない。Mozkey の「第 1 候補にしない」を、Meltype の構造 (もともと後ろに足す) に合わせて満たす。
損 (実測): 毎回同じ絵文字を選ぶ人は、毎回選び直しになる。絵文字辞書は 5194 読みのうち、1 読みの語数が最大 21 (えがお)、5 語以上が 262 読み、10 語以上が 84 読み。語数の多い読みでは Space を何回も押すことになる。逃げ道は、その読み → 絵文字をユーザー辞書に登録すること (登録語は除外されず、先頭に出る)。
限界: 補助判定の表は完全ではない。表から漏れた絵文字は、これまでどおり学習される (今と同じで、悪化はしない)。

### 案 2: 学習はそのままにして、読み出しで絵文字を第 1 候補にしない
`History.Get` の結果を `Prefer` する直前 (2210・2515・3160 行) で、絵文字なら使わない。
得: すでに入っている履歴の絵文字も効かなくなる。
損: 3 か所を直す必要があり、履歴・予測 (`StartingWith`) に絵文字が残り続ける。今回は既存の履歴を残す決定なので採らない。

### 案 3: 設定に「絵文字を学習する」を足す
損: 設定の新設は運用コスト (設定画面・文書・テストが増える)。設定なしで足りるので採らない。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト (主役): `src/Meltype.Core.Tests/EmojiNotLearnedTests.cs` を新設し、次を足す (`CompositionTests.Keyboard(history: history)` で打ち、選んで `\n` で確定 → 同じ `history` で打ち直す)。実装前に緑か赤かも決めておく。
  1. `EmojiChoice_IsNotLearned` (赤→緑): `egao ` → 😊 を選んで確定。`history.Get("えがお")` が null。打ち直しの 1 番目が 😊 でなく、2 番目以降に 😊 がある。
  2. `KaomojiChoice_IsNotLearned` (赤→緑): `egao ` → `(^^)` を同様に。
  3. `PlainSymbolChoice_IsStillLearned` (緑→緑。回帰の見張り): `hoshi ` → ★ を選んで確定。`history.Get("ほし")` が ★ で、打ち直しの 1 番目が ★。ほし→☆、まる→○ も同様。
  3b. `CldrOnlySymbol_IsStillLearned` (緑→緑): `candidates.txt` に無く CLDR (`emoji-cldr.txt`) だけにある 1 文字記号 (おんど→°、ゆーろ→€、かっこ→『 など) を選んで確定すると学習される。あわせて、`IsEmojiPair` を絵文字辞書の全組に当て、1 文字の記号の組がすべて偽・絵文字を含む組と顔文字の組がすべて真になること (7582 組が真、1189 組 + 17 組が偽) を数えて確かめる。
  4. `EmojiWithParticle_IsNotLearned` (赤→緑): `egaoga ` で 😊が を選んで確定。`history.Get("えがおが")` が null で、打ち直しで 1 番目が 😊が でない。顔文字 (`(^^)が`) も。
  5. `EngineEmoji_IsNotLearned` (赤→緑): 同梱辞書に無い絵文字 (例: 🫠) を、偽の変換器が返す候補に混ぜて選んで確定。`history.Get` が null で、`ILearningConverter.Learn` に渡る文節に入らない。
  6. `EmojiChoice_IsNotSuggested` (**実装前から緑**): 登録提案の閾値回数 (既定 3 = `Settings.DictionarySuggestThreshold`、`CompositionOptions.DictionarySuggestThreshold` の既定も 3。範囲 2〜10) だけ繰り返し確定して、`suggestions.Count` が 0。実コードでは `DictionarySuggestions.IsEligible` が、絵文字だけの語 (漢字・カタカナ・英字を含まない) と記号を含む語 (顔文字) をもともと弾くので、実装前から緑になる。除外を足したあとも緑のままであることを見張るためのテストで、除外の有無は区別できない。
  7. `EmojiInUserDictionary_StillLearned` (**実装前から緑**): ユーザー辞書に「えがお → 😊」を登録していれば、これまでどおり第 1 候補。実装の変異 (ユーザー辞書の例外を落とす) を捕まえるためのテストで、実装前の赤は期待しない。助詞つき (`egaoga` → 😊が) の例外も 1 件足す。
  8. `ExistingHistory_IsUnchanged` (緑→緑): 履歴に「えがお → 😊」が入っている状態で、別の語を確定しても、その履歴は変わらない (書き換え・削除が無い)。そのまま `history.Get("えがお")` が 😊 を返し続ける。
- [ ] 重なりの数え直し: 実装前に、上の「重なりの実測」の手順 (スクリプトで絵文字辞書と `AddText` 側を突き合わせる) を回し、対象 7582 組・1 文字記号 1189 組・普通の補助辞書と同じ 17 組と一致するか確認する (実装の `IsEmojiChoice` を全組に当てて数えるテストでも確かめる。辞書が更新されたら数は変わってよいが、**1 文字の記号が 1 組でも対象に入っていたら**実装の誤りとして止める)。**組が 17 から増えていたら**、その組を `IsEmojiChoice` が偽にすることをテスト 3 に 1 件足す。
- [ ] 正解表・`tools/eval-compare.sh`: 正解表は学習を挟まない (1 回の打鍵列で完結する) ので、この要件の検出力は低い。主役は上のテストで、`eval-compare` は「候補の後ろに絵文字が残る・普通の変換が壊れていない」ことの回帰の見張りとして broken 0 を確かめるだけに使う。
- [ ] 回帰なし: Core のテスト全件通過 (`dotnet run -c Release --project src/Meltype.Core.Tests`)、`eval-compare` の broken 0。
- [ ] Mac: Swift は変えないので `--self-test` の出力が実装前後で同じ。
- [ ] 文書: `docs/USAGE.md` の「絵文字・顔文字」を直す。

## 機械検証の手順 (実装者・親が行う)
1. 実装前: テスト 1・2・4・5 が赤、3・6・7・8 が緑であることを実行して確かめる (ログを残す)。
2. 重なりの数え直し (完成条件のとおり)。
3. 実装後: Core のテストを全件実行 (失敗 0、上のテストがすべて緑)。
4. `tools/eval-compare.sh <基準の木> <作業木> eval/cases <出力先>` の `compare.md` で broken 0。
5. `git diff --stat` で、変更が `CandidateDictionary.cs`・`CompositionController.cs`・テスト・文書だけで、履歴ファイル・設定の形式に差が無いことを確かめる。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `egao` + Space → 候補を選んで 😊 を確定 → もう一度 `egao` + Space → 1 番目は「えがお」、😊 は 2 番目以降にある。
- [ ] TextEdit: 顔文字 `(^^)` も同様 (`egao` → `(^^)` を確定 → もう一度)。
- [ ] Hermes の入力欄: 同じ操作で、絵文字が 1 番目にならない。
- [ ] LibreOffice Writer: 同じ操作で、絵文字が 1 番目にならない。
- [ ] ユーザー辞書に「えがお → 😊」を登録した場合は、`egao` + Space で 1 番目が 😊 (辞書アプリ・ユーザー辞書の優先が保たれる)。
- [ ] 普通の変換 (例: 「きょうはいいてんき」) の学習は今までどおり (選び直すと次から 1 番目)。

## 止める条件 (この要件に固有のもの)
- 1 文字の記号 (ASCII もそれ以外も) が絵文字の対象に入る、または普通の記号変換 (ほし→★、おんど→° など) が学習されなくなったら、止めて原因を直す。
- Mac の azooKey が、Core の除外 (補助判定を含む) を通ったあとでも絵文字を第 1 候補にすると分かったら止めて、Swift 側 (`Converter.learn`) の変更をリョウさんの判断にする。

## リョウさんの判断 (決定済みと、残り)
- 決定 (2026-12-05 おすすめどおり): 案 1。既存の履歴はそのまま残す。毎回絵文字を選ぶ使い方の損は、上の実測 (最大 21 語、5 語以上 262 読み、10 語以上 84 読み。逃げ道はユーザー辞書への登録) のとおり。
- 残り: 補助判定でも漏れる絵文字が実機で見つかったときの Swift 側 (`Converter.learn` で絵文字を学習に渡さない) の変更を、配布物に関わる変更としてやるか。

## 未確認
- Mac の azooKey が `TextReplacer` で出す絵文字が、補助判定の表で漏れなく拾えるか (実機・`emoji_all_E16.0.txt` との突き合わせは未実施。実装者は、表が `emoji_all_*.txt` の全語を拾うかを数えて確かめる)。
- Core の確認は、テスト用の変換器 (`FakeConverter`) と同梱の絵文字辞書。本番の変換器では未確認。

## 記録 (ループが書く)
- 実装済み (Core 1417 → 1430 件、eval-compare は broken 0 / fixed 0)。
  - 変更前から緑のテスト: `PlainSymbolChoice_IsStillLearned`・`CldrOnlySymbol_IsStillLearned`・`EmojiChoice_IsNotSuggested`・`EmojiInUserDictionary_StillLearned`・`ExistingHistory_IsUnchanged`。変更前相当で赤になったのは `EmojiChoice_IsNotLearned`・`KaomojiChoice_IsNotLearned`・`EmojiWithParticle_IsNotLearned`・`EngineEmoji_IsNotLearned` の 4 件。
  - 変異確認: 「2 文字以上」の条件を外すと `CldrOnlySymbol_IsStillLearned` と `EmojiPair_CountsMatchTheDictionary` が赤。普通の補助辞書の組を除く判定 (`IsPlainPair`) を外すと `KaomojiInUserCandidatesFile_IsNotExcluded` が赤。
  - 既知の素通り: (1) ユーザー辞書の「助詞を外した形」の例外は、`EmojiInUserDictionary_WidenedWithParticle_StillLearned` が捕まえる (外すと赤)。(2) 登録提案 (`RecordSuggestions`) の除外は、`IsEligible` がもともと絵文字・顔文字を弾くので、外してもテストは緑のまま。
