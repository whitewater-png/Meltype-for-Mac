---
title: macOS の「テキスト置換」の書き出し (Text Substitutions.plist) をユーザー辞書に取り込む
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『おすすめの5つを順に』を選んだ (改善案 D6)
source: 2026-12-16 リョウさんの依頼 (タスクのスレッド)。改善案の一覧は docs/UX_IMPROVEMENTS_2026-12-16.md の D6
scope: core
---

# 096 macOS の「テキスト置換」の書き出しを取り込む

## 背景 (誰が、何に困っているか)
- Mac 標準の日本語入力から乗り換える人は、登録した語を「システム設定 → キーボード → テキスト置換」に持っている (日本語入力のユーザ辞書はテキスト置換と同じ一覧)。一覧を選んでデスクトップへドラッグすると `Text Substitutions.plist` が書き出されるが、Meltype の辞書アプリの「取り込む…」では読めない。
- 今の挙動 (コードを読んだ結果): 取り込めるのは Microsoft IME・Google 日本語入力・Meltype の userdict.txt だけ (`src/Meltype.Core/Composition/UserDictionaryFile.cs` の頭のコメント)。plist を選ぶと、タブ区切りの行が無いので全部の行を「飛ばした行」に数え、0 語で終わる。`UserDictionary.cs` の `MinReadingLength` のコメントは「macOS の plist」に触れているが、実装は無い。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core/Composition/UserDictionaryFile.cs` (`Parse`・`Decode`)、`DictionaryManagement.Import` (20 MB の上限・結果の文字列「登録した数 Tab 登録済み・登録できなかった数 Tab 飛ばした行 Tab 文字コード」)、辞書アプリの `mac/Sources/MeltypeDictionary/UserDictionaryViewController.swift` の `importDictionary` (ファイルの種類を絞っていないので .plist はもう選べる)。
- 形式の見分けは今は中身だけ (BOM と文字コード)。拡張子は見ていない。
- XML を読むのは .NET の `System.Xml` の `XmlReader` (共有フレームワークの一部。NuGet は要らない。XmlSerializer と違い NativeAOT・trim でも使える)。Core では今まで XML を読んでいない (テスト用の `src/Meltype.Tests/EmojiGenerator.cs` だけが System.Xml.Linq を使う)。
- 本家 (yksr-melt/Meltype) の扱い: 本家に無い (クラウドからは本家に届かないので未確認)。本家のコードは写していない。

### 書き出したファイルの形 (ありそうな形。実物の形は Mac で確かめる (未確認))
Apple は形を公開していない。手で作った例 (テストもこの形で書く):
```xml
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<array>
	<dict>
		<key>phrase</key>
		<string>よろしくお願いします</string>
		<key>shortcut</key>
		<string>よろ</string>
	</dict>
	<dict>
		<key>phrase</key>
		<string>On my way!</string>
		<key>shortcut</key>
		<string>omw</string>
	</dict>
</array>
</plist>
```
最上位が配列、各要素が dict で、`shortcut` が読み、`phrase` が語。

## minimum の要件 (これだけは満たす)
1. 取り込みのファイルの頭 (BOM と空白を除く) が `<?xml`・`<!DOCTYPE plist`・`<plist` なら、XML の plist として読む。最上位の配列の各 dict の `shortcut` を読み、`phrase` を語にする。カタカナの読みはひらがなにする (ほかの形式と同じ)。
2. 読みが登録の決まり (`UserDictionary.Validate`。ひらがなを 1 文字以上含み、読みに使える文字だけ) に合わない行、読みが 2 文字 (`UserDictionary.MinReadingLength`) より短い行、語が登録できない行 (空・改行入り・長すぎるなど) は飛ばし、飛ばした数を結果の `Skipped` に入れる (画面の「読みがかなでない・短すぎるなどで飛ばした行」にそのまま出る)。`omw` → `On my way!` のような英字の読みも飛ばす。
3. 外へは何も取りに行かない: `XmlReaderSettings` で `DtdProcessing = Ignore`・`XmlResolver = null`。`<!DOCTYPE>` 行 (Apple の DTD の URL つき) があっても読める。外部実体を含むファイルは、実体の中身を読まずに断るか、中身を入れずに読む (どちらでも、参照先のファイルの中身が語に入らない)。
4. 大きすぎるファイルは、既存の取り込みの上限 (`DictionaryManagement.MaxImportBytes`、20 MB) で読む前に断る (今までと同じ道)。
5. バイナリの plist (`bplist` で始まる) は読まず、「バイナリの plist は読めない。XML で書き出したものを選ぶ」旨の理由を返す。
6. 壊れた XML・形の違う plist (最上位が配列でない) は、例外で落ちず、取り込みの理由 (InvalidDataException の文) を返す。
7. 結果の文字コードの欄は `UTF-8 (macOS のテキスト置換)` のように、元の文字コードに形式の名前を添える (画面は「文字コード: …」と出す。Swift の結果の形は変えない)。
8. 辞書アプリの「取り込む…」の説明文に、macOS のテキスト置換を足す (ファイルの種類は絞っていないので、選べる種類は変えない)。
9. ユーザー辞書の保存形式 (userdict.txt) は変えない。

## 非目標 (今回はやらない)
- バイナリの plist を読む (自前で解く道は大きいので。限界として書く)。
- 書き出しを plist の形にする (Mac のテキスト置換へ戻す道)。
- テキスト置換の一覧を、ファイルを経ずに直接読む (`~/Library` の中の DB。ほかのアプリのデータを読むことになる)。
- 読みの最小の長さ・読みの決まりを変える。
- Windows 版の画面 (`src/Meltype/UI/UserDictionaryForm.cs`) の選ぶ種類 (Windows は対象外)。

## 完成条件 (先に決める。機械で判定できる形)
CI で確かめる (クラウドでは .NET SDK が入らず流していない):
- [ ] テスト: `src/Meltype.Core.Tests/TextSubstitutionImportTests.cs` を足し、全件通る。実装の前は、plist がタブ区切りとして読まれて 0 語になるので外れる。
  - `Plist_TwoEntries_AreImported`: 普通の 2 件 (カタカナの読みはひらがな)。文字コードの欄に「テキスト置換」
  - `Plist_NonHiraganaShortcuts_AreSkippedAndCounted`: 英字 (`omw`)・漢字 (`東京`)・1 文字 (`あ`)・語が空・語に改行・shortcut の無い dict を飛ばし、`Skipped` に数える
  - `Plist_EmptyArray_ImportsNothing`: 空の配列 (`<array/>` と `<array></array>`) は 0 語・飛ばし 0
  - `Plist_WithDoctype_IsRead`: Apple の DTD の URL つきの `<!DOCTYPE>` があっても読める (BOM 付き UTF-8 も)
  - `Plist_ExternalEntity_IsNotResolved`: 一時ファイルを指す外部実体 (`<!ENTITY x SYSTEM "file://…">`) を含むファイルで、そのファイルの中身が語に入らない
  - `Plist_Binary_IsRejectedWithReason`: `bplist00` で始まるファイルは InvalidDataException で、理由に「バイナリ」
  - `Plist_DeeplyNestedKey_IsSkippedWithoutStackOverflow`: key の中を 10 万段入れ子にしたファイルを、スタックの小さいスレッド (512 KB) で読んでも落ちず、その行は飛ばした行に数える (査読 1・2 周目の指摘。直す前に落ちることは CI か Mac で確かめる。未確認)
  - `Plist_BrokenXml_DoesNotCrash`: 閉じていないタグ・最上位が dict の plist は InvalidDataException (ほかの例外で落ちない)
  - `Plist_Import_DuplicatesAndLimit`: `DictionaryManagement.Import` で、同じ読みと語が 2 回ある plist は 1 語を登録し 1 件を登録済みに数える (`1\t1\t…`)。上限を超えるファイルは読まずに断る
- [ ] 回帰なし: Core のテスト全件通過 (既存の `UserDictionaryFileTests`・`MutationGapTests` の文字コードの判定が変わらない)。正解表は判定を変えないので変わらない。
Mac で確かめる (未確認):
- [ ] `mac/build.sh` が警告を増やさずに通る。NativeAOT のライブラリで `System.Xml` が使える (取り込みで落ちない)。ライブラリの大きさの増え方を測る。
- [ ] 実物の `Text Substitutions.plist` が上の形か (XML か、キーが `shortcut`・`phrase` か)。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] システム設定 → キーボード → テキスト置換… で、ひらがなの読みの語 (例 `よろ` → `よろしくお願いします`) と英字の読みの語 (標準の `omw` など) を選び、デスクトップへドラッグ → `Text Substitutions.plist` ができる。`head -c 8` で頭が `<?xml ve` か `bplist00` かを見る (XML なら次へ。バイナリならこの要件の前提が違うので報告する)
- [x] Meltype 辞書 → ユーザー辞書 →「取り込む…」で、その plist を選べる。説明文にテキスト置換が出ている — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [ ] 取り込むと「N 語を登録しました。」「読みがかなでない・短すぎるなどで飛ばした行: M」(英字の読みの数)「文字コード: UTF-8 (macOS のテキスト置換)」が出る
- [ ] 取り込んだ語が一覧に出て、TextEdit で `yoro` を変換すると候補の先頭に `よろしくお願いします` が出る — 2026-12-22 一部だけ確認。一覧に出る所まで ✓。TextEdit での変換は残り (AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作)
- [ ] ⌘Z で取り込んだ語がまとめて消える (今までどおり)
- [x] もう一度同じ plist を取り込むと「0 語を登録しました。」「登録済み・登録できない語: N」 — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認。今の版の文は「新しく入る語がありません」
- [ ] `plutil -convert binary1` でバイナリにした plist を選ぶと「バイナリの plist は読めません…」の理由が出て、何も登録されない
- [ ] 取り込みの間、ネットワークに出ない (リトルスニッチなどで見られるなら。DTD の URL を取りに行かない)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 実物の書き出しがバイナリの plist だけと分かったら、自前でバイナリを解くかを人に決めてもらう (今回は作らない)。
- NativeAOT で System.Xml がビルドできない・大きさが大きく増えるなら、XML を手で読む道にするかを人に決めてもらう。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 下書きと実装 (ブランチ req/096-text-substitution-import)。.NET SDK が入らず、ビルド・テストは CI で確かめる (未確認)。Swift は説明文の文字列だけで、ビルドは未確認。
- 査読 1 周目 (別エージェント): 止める 0、直す 1 (key・string の中に要素があると `XElement.Value` が子孫を再帰でたどり、深い入れ子でスタックがあふれて辞書アプリが落ちる) → 中に要素があるものは読まないようにし、テストを足した。任意 (大量の要素のメモリ、行番号のずれ、飛ばした行の数え方の違い) はそのまま。
- 査読 2 周目 (別エージェント): 止める 0、直す 2 (入れ子のテストはメインスレッドの大きいスタックでは直す前でも通りうる → 512 KB のスレッドで読む形にした。AGENT_STATE のテストの件数) → 直した。任意 (Parse を直接呼ぶ道のサイズ上限、XDocument のメモリ、NativeAOT のライブラリの大きさ) はそのまま。
- 査読 3 周目 (別エージェント): 止める 0、直す 0。任意 (失敗したときの文に中の例外を出す・nullable の警告を避ける) を入れた。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
