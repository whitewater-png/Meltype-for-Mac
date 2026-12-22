---
title: ユーザー辞書の書き出しで形式を選べる (Google 日本語入力の UTF-8・macOS のテキスト置換の plist)
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 D13)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の D13
scope: core
---

# 109 ユーザー辞書の書き出しで形式を選べる

要件 100 (ブランチ req/100-dictionary-paste-drop) の上に積む。Core (C#) と辞書アプリ (Swift) の両方に及ぶが、入力の経路・設定や学習データのファイル形式・ABI の版は変えない。

## 背景 (誰が、何に困っているか)
- 改善案の一覧 (docs/UX_IMPROVEMENTS_2026-12-16.md) の D13: 「書き出しの形式を選べる (Google 形式の UTF-8・macOS のテキスト置換の plist)」。他の IME や Mac 標準の日本語入力へ戻す・併用するときに、登録をそのまま持っていけるようにする。
- 今の挙動 (コードを読んだ結果。実機では見ていない): 「Meltype 辞書」の「書き出す…」(⇧⌘E) は Microsoft IME の一覧の形式 (UTF-16 LE・BOM 付き、品詞はすべて名詞) だけ (`UserDictionaryFile.Export`)。Google 日本語入力はこの形式も読めるが、macOS の「テキスト置換」は plist しか受けない。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/UserDictionaryFile.cs` (形式ごとの中身)、`DictionaryManagement.cs` (書き出し先の検め `CheckExportTarget` → `SafeFile.WriteAllBytes`)、`src/Meltype.Mac.Native/Exports.cs` (FFI)、`mac/Sources/MeltypeDictionaryKit/NativeDictionary.swift`・`SelfTest.swift`・新しく `ExportFormat.swift`、`mac/Sources/MeltypeDictionary/UserDictionaryViewController.swift` (保存パネル)、`tools/check-mac-aot-settings.py` (AOT 版の関数を呼ぶ確認)。
- 取り込みの側: 要件 096 (ブランチ req/096-text-substitution-import。このブランチには入っていない) が、テキスト置換の plist (最上位の配列の dict の shortcut = 読み・phrase = 語) を取り込む。書き出す plist は 096 が読む形 (Apple のテキスト置換の書き出しと同じ形) にそろえる。
- FFI: 既存の `meltype_userdict_export` は引数も意味も変えずに残し、`meltype_userdict_export_format` を足す (辞書アプリだけが使う)。既存の関数を変えないので、FFI の版数 (`AbiVersion` = 13、IME の `expectedAbiVersion`) は上げない。辞書アプリは同じ Meltype.app の本体を読むので、関数が無ければ既存の「本体に … がありません (版が合っていません)」で止まる。
- 書き出し先の検め (`CheckExportTarget`: シンボリックリンク・自作の専門用語集のフォルダー・データフォルダーのすでにあるファイルを断る) は、どの形式でも先に通す。
- plist は System.Xml を使わずに手で書く (NativeAOT のライブラリを大きくしない・トリミングの心配を無くす。書く文字は決まっていて、エスケープは `&` `<` `>` `"` の 4 つで足りる)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

## minimum の要件 (これだけは満たす)
1. Core に書き出しの形式 `UserDictionaryExportFormat` (MsIme = 0 / Google = 1 / TextSubstitutionPlist = 2) と、形式を選ぶ `UserDictionaryFile.Export(words, format, out written, out skipped)`・`DictionaryManagement.Export(dictionary, path, format, out count, out skipped)` を足す。
2. Microsoft IME の形式の出力は 1 バイトも変えない (前からの `Export(words)`・`DictionaryManagement.Export(dictionary, path, out count)` も残す)。
3. Google 日本語入力の形式: UTF-8 (BOM なし)、`読み<Tab>語<Tab>名詞<Tab>` (コメントは空) の行、改行は LF。語か読みが空・タブ・改行 (CR・LF)・対になっていないサロゲートを含む語は飛ばし、飛ばした数を返す。
4. テキスト置換の形式: XML の plist (UTF-8・BOM なし。Apple の DOCTYPE 付き)。最上位は配列で、1 語が `{phrase: 語, shortcut: 読み}` の dict。0 語なら `<array/>`。`&` `<` `>` `"` をエスケープし (`&` を最初に)、XML 1.0 で書けない文字 (U+0000〜U+001F・U+FFFE・U+FFFF) と 3. の文字を含む語は飛ばして数える。
5. どの形式でも `CheckExportTarget` を通し、ファイルは今までどおり本人だけが読める権限 (0600) で置き換えて書く。
6. 辞書アプリの「書き出す…」の保存パネルに形式のポップアップ (アクセサリー) を付ける。選び直すと、説明・選べる種類 (.txt はテキスト、.plist は plist)・名前の拡張子 (.txt / .plist) を付け替える。最初は Microsoft IME の形式 (今までと同じ名前)。書き出したら、状態の行に語の数・形式・ファイル名 (飛ばした語があればその数) を出す。

## 非目標 (今回はやらない)
- 品詞を語ごとに変える・コメントを書く (ユーザー辞書は品詞を持たない)。
- 最後に選んだ形式を覚える、ATOK・ことえり (Shift_JIS) の形式、バイナリの plist。
- テキスト置換の plist の取り込み (要件 096)。辞書アプリのドロップで .plist を受けること。
- 専門用語集の書き出しの形式 (今の同梱と同じ形式のまま)。
- `meltype_userdict_export_format` の無い古い本体を辞書アプリが読んだときに、書き出しだけを隠して開くこと。今は関数を探す段階 (dlsym) で止まり、辞書アプリ全体が開かない。辞書アプリと本体は同じ Meltype.app に入るので、実際には起きにくい。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/UserDictionaryExportFormatTests.cs` を足し、全件通る (**CI で確かめる**。クラウドには .NET SDK が入らず、`dotnet run` は動かない):
  - `Export_MsIme_IsTheSameAsBefore` (前からの Export と、形式に MsIme を選んだ Export が、日時の行を除いて今までの文字列と同じ)
  - `Export_Google_IsUtf8TabSeparatedWithoutBom` (BOM なし・行の形・取り込みで同じ語に戻る・0 語は空)
  - `Export_Google_SkipsWordsThatDoNotFitInALine` (タブ・改行・CR・空・対になっていないサロゲートの 7 語を飛ばして数える)
  - `Export_Plist_HasTheTextSubstitutionShape` (Apple のテキスト置換の書き出しと同じ文字列・XML として読み直せる・0 語は `<array/>`)
  - `Export_Plist_EscapesXmlCharacters` (`&` `<` `>` `"`・`&amp;` を二重にしない・補助面の文字)
  - `Export_Plist_SkipsCharactersXmlCannotHold` (NUL・ESC・タブ・改行・CR・U+FFFE・サロゲート・空の 8 語を飛ばして数え、残りは正しい XML)
  - `FormatFromNumber_MatchesTheFfiValues` (FFI の数 0・1・2 と、知らない数)
  - `Export_UnknownFormat_Throws` (知らない形式の値は黙って Microsoft IME の形式にせず ArgumentOutOfRangeException)
  - `ManagementExport_EveryFormat_GoesThroughCheckExportTarget` (3 形式とも、シンボリックリンク・専門用語集のフォルダーを断り、ほかの場所へは同じ中身を書く。前からの Export も同じ)
- [ ] 回帰なし: Core のテスト全件通過 (`ExportsGuardTests` の FFI の包み・Swift が探す名前・AOT の確認ツールが呼ぶ名前を含む)。判定は変えないので正解表 (`tools/eval-compare.sh`) は変わらない (**CI で確かめる**)。
- [ ] `MeltypeDictionary --self-test` のロジックに `checkExportFormatLogic` の 9 項目 (本体に渡す数・拡張子・名前と説明・最初の名前・付け替え 3 項目・状態の文 2 項目)、本体を通した操作 (`checkNative`) に 3 項目 (Google の形式を取り込むと登録済み 2・plist を `PropertyListSerialization` で読める・データフォルダーの外のシンボリックリンクへは書かず、理由がシンボリックリンクの文言) を足し、全件通る。**クラウドでは Swift をビルドできないので、Mac で `mac/build.sh` と `--self-test` を流して確かめる (未確認)。**
- [ ] `tools/check-mac-aot-settings.py` (AOT 版の関数を直接呼ぶ) に `meltype_userdict_export_format` の確認 (Google の形式の中身・plist の中身・知らない形式で理由) を足し、`PASS` が出る (**Mac で確かめる (未確認)**。クラウドでは構文の確認 `python3 -m py_compile` だけ)。
- [ ] `mac/build.sh` が警告を増やさずに通る (**Mac で確かめる (未確認)**)。
- [ ] 文書: `mac/README.md` の書き出しの 1 文を直す。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] 「Meltype 辞書」→ ユーザー辞書 → 「書き出す…」(⇧⌘E): 保存パネルの下に「形式:」のポップアップがあり、最初は「Microsoft IME の形式 (UTF-16)」・名前は `Meltype-ユーザー辞書-<日付>.txt`
- [x] そのまま書き出す → 今までと同じファイル (UTF-16)。Meltype の「取り込む…」で「登録済み」になる — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [ ] 形式を「macOS のテキスト置換 (plist)」に変える → 名前が `.plist` に変わり、説明の文が変わる。「Google 日本語入力の形式」に戻す → `.txt` に戻る
- [ ] 名前の欄を自分で直してから形式を変えても、拡張子だけが付け替わる
- [ ] Google 日本語入力の形式で書き出したファイルを、テキストエディットで開くと「読み・単語・名詞」がタブで並ぶ (UTF-8)。Google 日本語入力の辞書ツールの「インポート」で読める (Google 日本語入力が入っている Mac で)
- [ ] テキスト置換の形式で書き出した `.plist` を、システム設定 > キーボード > 「テキスト置換…」の一覧へドラッグ → 読みが「入力」、単語が「変換」として入る。macOS の日本語入力でその読みを打つと、変換の候補に出る
- [ ] `&` `<` `>` `"` を含む語 (例 `A&B`・`<b>`) を登録して plist で書き出し → テキスト置換に入った語が元の文字のまま
- [ ] 書き出したあと、状態の行に「N 語を書き出しました (… の形式): ファイル名」が出る — 2026-12-22 一部だけ確認。Microsoft IME の形式は ✓。ほかの形式は残り (AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作)
- [ ] 形式を「macOS のテキスト置換 (plist)」にしたまま名前を自分で `x.txt` に直して保存 → .plist を求める確認が出るか (出ない・.txt のまま保存されるなら、そのときの動きを PR に書く)
- [ ] データフォルダーの `userdict.txt` を選んで上書きしようとすると、どの形式でも断られる (今までどおり) — 2026-12-22 一部だけ確認。Microsoft IME の形式は断られ、中身も変わらない ✓。ほかの形式は残り (AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作)
- [ ] VoiceOver で、ポップアップが「書き出す形式」と読み上げられる

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- ABI の版を上げないと形式を渡せない場合 (今回は関数を足すだけで済むので上げない)。
- 実機で、テキスト置換の一覧が書き出した plist を受けない場合は、形の違い (キーの名前・順・DOCTYPE) を調べて報告する (推測で形を変えない)。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/109-export-formats、req/100-dictionary-paste-drop の上)。.NET SDK が入らず、Swift もビルドできないため、Core のテスト・コンパイル・self-test・AOT の確認・実機はすべて**未確認** (Core は CI、Swift と AOT は Mac で確かめる)。足したテストは新しい API (`UserDictionaryExportFormat`・形式を選ぶ `Export`) を使うので、実装の無い土台 (100) ではコンパイルで落ちる (赤であることは、ビルドできないため実際には見ていない)。
- 2026-12-16 クラウド (査読 1 周目の直し): self-test のシンボリックリンクの項目は、リンクをデータフォルダーの中に作っていたため「データフォルダーのすでにあるファイルは上書きしない」でも断られ、シンボリックリンクの判定を確かめていなかった。リンクを一時フォルダーの別の場所に作り、理由の文がシンボリックリンクの文言 (`CheckExportTarget` の「書き出し先がシンボリックリンクのため…」) を含むことも確かめるようにした。形式を選ぶ `UserDictionaryFile.Export` は `MsIme` を明示し、知らない値は ArgumentOutOfRangeException (テスト `Export_UnknownFormat_Throws` を足した。FFI は先に断るので挙動は変わらない)。Core のテストは CI、self-test は Mac で確かめる (どちらも**未確認**)。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
