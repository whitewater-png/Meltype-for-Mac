# サードパーティー通知

## このリポジトリに含まれる他者の著作物

このリポジトリは、雪代 / Yukishiro さんの [Meltype](https://github.com/meltype/Meltype) (GPL-3.0-or-later。Windows 版が本家) をもとにした Mac 版です。判定・変換の中核 (`src/Meltype.Core`)・Windows 版・Linux 版のソースは本家の著作物で、本家の著作権表示 (Copyright (C) 2026 雪代 / Yukishiro) とライセンス ([LICENSE](LICENSE)、GPL-3.0-or-later) をそのまま引き継ぎます。Mac 版で足した部分も同じ GPL-3.0-or-later で提供します。

このほか、次のものを含みます (詳しくは下の各節)。

- **辞書データ**: JMdict (CC BY-SA 4.0)、ウィクショナリー日本語版 (CC BY-SA 4.0)、SCOWL、Unicode CLDR 由来のデータなど (「辞書」の節)
- **日英の区切りを選ぶデータ** (`dictionaries/lattice.bin`): [Mozc](https://github.com/google/mozc) の辞書データ (BSD-3-Clause と、IPAdic (NAIST)・ICOT・沖縄辞書のライセンス) などを元に作ったもの (「辞書」の節)
- **漢字の候補を選び直すデータ** (`dictionaries/kanji.bin`): Mozc の辞書データを元に作ったもの (「辞書」の節)
- **専門用語集のサンプル** (`dictionaries/terms-*.txt`): 利用者が自分の用途に合わせて育てていくための出発点としての語彙 (「専門用語集」の節)
- **ビルド時に取り込む部品**: azooKey の変換エンジンと辞書 (MIT・Apache-2.0)、Swift の各ライブラリ、.NET ランタイム (「Mac 版がビルド時に取り込むもの」の節)

Meltype.app には、このファイルと各ライセンスの全文を `Contents/Resources/Licenses/` に同梱しています (配布 zip の直下にも `LICENSE.txt` と本ファイルを入れています)。

## 配布用パッケージに同梱しているもの

| 部品 | ライセンス | 同梱先 |
| --- | --- | --- |
| .NET ランタイム (Microsoft.NETCore.App, Microsoft.WindowsDesktop.App) | MIT License | `app\dotnet\` (ライセンス: `app\dotnet\LICENSE.txt`、同梱部品の通知: `app\dotnet\ThirdPartyNotices.txt`) |
| [Mozc](https://github.com/google/mozc) の変換エンジンと辞書 (`meltype_mozc_helper.exe`。Meltype 用の小さな入出力部分 `native/mozc/meltype_mozc_helper.cc` を足してビルドしたもの) | Mozc: BSD-3-Clause (Copyright Google Inc.)。辞書: IPAdic (NAIST)・ICOT・沖縄辞書 のライセンス。組み込みのライブラリ: Abseil (Apache-2.0)・Protocol Buffers (BSD-3-Clause)・Japanese Usage Dictionary など | `app\mozc\` (ライセンス: `app\mozc\MOZC-LICENSE.txt`、辞書とライブラリの全文: `app\mozc\MOZC-CREDITS.html`。Qt は使っていない) |

## 専門用語集 (`dictionaries/terms-*.txt`)

同梱の専門用語集 (ai・business・civil・it・medical・netslang・video の 7 分野) は **サンプル** です。ネット上の公開情報をメンテナーが収集してリスト化したもの (business のみ、メンテナーから提供されたリストの変換) で、利用者が自分の用途に合わせて育てていくための出発点です (画面でも「専門用語集(サンプル)」と表示します)。個別の原典・権利者は特定できていません。権利者から申し出があれば、削除・修正します。

**専門用語集は現状のまま提供します。** 語・読みの正確さ・完全さ・特定の用途への適合性は保証しません。専門用語集の利用によって生じたいかなる損害についても、メンテナーは責任を負いません。

| ファイル | 収集元 (目安) |
| --- | --- |
| `terms-ai.txt` (AI・機械学習) | ネット上の公開情報からメンテナーが収集・リスト化 (AI用語_UTF8.txt) |
| `terms-business.txt` (ビジネス用語・フレーズ) | リョウ提供のビジネス用語・定型フレーズ集 (business_dict_MS-IME.txt) を Meltype の形式に変換 |
| `terms-civil.txt` (土木・建設) | ネット上の公開情報からメンテナーが収集・リスト化 (土木用語集_Google日本語入力.txt) |
| `terms-it.txt` (IT・情報処理) | ネット上の公開情報からメンテナーが収集・リスト化 (IT用語集_拡張版_Google日本語入力.txt) |
| `terms-medical.txt` (医療) | ネット上の公開情報からメンテナーが収集・リスト化 (医療用語_Google日本語入力用.txt) |
| `terms-netslang.txt` (ネットスラング・サブカル) | ネット上の公開情報からメンテナーが収集・リスト化 (netslang_dict_google_utf8.txt) |
| `terms-video.txt` (映像・動画制作) | ネット上の公開情報からメンテナーが収集・リスト化 (video_editing_words_merged.txt) |

分野ごとの専門用語集を自作して加えるときの作り方は [docs/DICTIONARY.md](docs/DICTIONARY.md) を見てください。

## Mac 版 (mac/) がビルド時に取り込むもの

| 部品 | ライセンス | 使い方 |
| --- | --- | --- |
| [AzooKeyKanaKanjiConverter](https://github.com/azooKey/AzooKeyKanaKanjiConverter) (azooKey の変換エンジンと辞書) | MIT License | Swift Package として取り込み、Meltype.app に組み込む (漢字変換)。Meltype.app を配布するときは、azooKey のライセンス表示も同梱する |
| azooKey の同梱辞書 (AzooKeyKanaKanjiConverter の `azooKey_dictionary_storage`。Copyright 2024 Miwa / ensan) | Apache License 2.0 | AzooKeyKanaKanjiConverter と一緒に Meltype.app の `Contents/Resources` に入る辞書データ (変換に使う)。ライセンス全文はその辞書のフォルダーの `LICENSE` |
| azooKey の絵文字辞書 (`azooKey_emoji_dictionary_storage`) | このフォルダーに LICENSE ファイルは無い (親の AzooKeyKanaKanjiConverter と同じ作者のデータ)。データの README によると、Google の [Mozc](https://github.com/google/mozc) の `emoji_data.tsv` (BSD-3-Clause、Copyright 2010-2018, Google Inc.)、Unicode の emoji データ、CLDR の日本語注釈 (Unicode License v3) から生成している。Mozc の LICENSE の全文は Meltype.app の `Contents/Resources/Licenses/Mozc-LICENSE.txt` に同梱している (Mozc のコミット `a069a88d` の `LICENSE` をそのまま写したもの。リポジトリでは `mac/Resources/Licenses/Mozc-LICENSE.txt`)。Unicode License v3 の全文は、この文書の末尾にある | 同じく `Contents/Resources` に入る (変換結果に絵文字を出す) |
| [swift-tokenizers](https://github.com/ensan-hcl/swift-tokenizers) (Copyright 2022 Hugging Face SAS) | Apache License 2.0 | AzooKeyKanaKanjiConverter の依存として取得され、Meltype.app に組み込まれる |
| [Jinja](https://github.com/johnmai-dev/Jinja) (Copyright (c) 2024 John Mai) | MIT License | swift-tokenizers の依存として取得され、Meltype.app に組み込まれる |
| [swift-collections](https://github.com/apple/swift-collections) | Apache License 2.0 (Runtime Library Exception 付き) | AzooKeyKanaKanjiConverter の依存として取得され、Meltype.app に組み込まれる |
| [swift-algorithms](https://github.com/apple/swift-algorithms) | Apache License 2.0 (Runtime Library Exception 付き) | 同上 |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) (Copyright (c) The ggml authors。azooKey が配る出来合いの `ZenzBackend.framework` (azooKey の `backend.c` (MIT) と、llama.cpp のフォーク [azooKey/llama.cpp](https://github.com/azooKey/llama.cpp) の `10131b23` (b4846) に Metal のパッチを当てたものを静的にリンクしたもの) をそのまま使う) | MIT License | Meltype.app の `Contents/Frameworks/ZenzBackend.framework` に同梱する (Zenzai のニューラル変換の実行に使う。フレームワークの中の `Resources/LLAMA-LICENSE` にも同じ許諾文がある)。ライセンス全文は Meltype.app の `Contents/Resources/Licenses/llama.cpp-LICENSE.txt` に同梱している (リポジトリでは `mac/Resources/Licenses/llama.cpp-LICENSE.txt`。<https://github.com/ggml-org/llama.cpp/blob/master/LICENSE> の MIT 許諾文。著作権表示は "Copyright (c) 2023-2024 The ggml authors") |
| [SwiftyMarisa](https://github.com/ensan-hcl/SwiftyMarisa) (Copyright (c) 2016, Vladimir Solomenchuk。C++ の [marisa-trie](https://github.com/s-yata/marisa-trie) を Swift から使うラッパーで、marisa-trie のソースを含む) | BSD 2-clause License と LGPL 2.1 以降のデュアル (SwiftyMarisa の `LICENSE.md`)。**Meltype は BSD 2-clause を選んで使う** | AzooKeyKanaKanjiConverter の依存 (Zenzai の trait で有効になる) として取得され、Meltype.app に静的に組み込まれる。`LICENSE.md` を `Contents/Resources/Licenses/SwiftyMarisa-LICENSE.md` に同梱している。中の marisa-trie については次の行 |
| [marisa-trie](https://github.com/s-yata/marisa-trie) (Copyright (c) 2010-2019, Susumu Yata。C++ のトライ木のライブラリ libmarisa) | BSD 2-clause License と LGPL 2.1 以降のデュアル (本家の `COPYING.md`。今の本家の表記は BSD-2-Clause OR LGPL-2.1-or-later)。**Meltype は BSD 2-clause を選んで使う** | SwiftyMarisa の中に写されたソース (`Sources/marisa-trie`) が Meltype.app に静的に組み込まれる。写されたソースは本家のコミット `ca82cf6` (2020-06-26) の `lib/marisa`・`include/marisa` と一致する。SwiftyMarisa の取得物には本家の `COPYING.md` が無く、ソースにも著作権表示が無いので、そのコミットの `COPYING.md` をそのまま写して Meltype.app の `Contents/Resources/Licenses/marisa-trie-COPYING.md` に同梱している (リポジトリでは `mac/Resources/Licenses/marisa-trie-COPYING.md`) |
| [zenz-v3.2-small](https://huggingface.co/Miwa-Keita/zenz-v3.2-small-gguf) (Copyright Miwa Keita (Keita Miwa)。リビジョン `c67e03e0…`) と [genmai-90M](https://huggingface.co/subdiox/genmai-90M) v1.0.0 (Copyright subdiox。zenz-v3.2-small を元に学習し直したもの) の重みを、**70% と 30% の割合で平均した改変版** (`zenz-v3.2-small-genmai-90M-mix30-Q5_K_M.gguf`、約 72 MB。かな漢字変換のニューラルモデルの重み。作り方は `tools/mix-zenz-model.py`) | CC BY-SA 4.0 (<https://creativecommons.org/licenses/by-sa/4.0/>)。genmai-90M は CC BY-SA 4.0。zenz-v3.2-small は配布元の表示が頁によって cc-by-sa-4.0 / apache-2.0 と食い違うため、条件の厳しい CC BY-SA 4.0 として扱う (2026-11-26 に確認)。genmai-90M の説明が挙げる学習データ: Wikipedia (CC BY-SA)、FineWeb-2 (ODC-By)、青空文庫、国会会議録、Mozc の辞書 (BSD-3-Clause、Copyright Google Inc.。IPAdic (Copyright Nara Institute of Science and Technology) から作ったデータを含む) | **新しく入れる人のファイル (dmg・pkg・モデル入りの zip) の Meltype.app にだけ同梱する** (`Contents/Resources/zenzai/`。表示は同じ場所の `NOTICE.txt`、リポジトリでは `mac/Resources/zenzai/NOTICE.txt`)。更新用の zip には入れない。同梱が無いときは、設定の「Zenzai」を ON にしたときだけ、利用者の Mac がこのリポジトリの [Release](https://github.com/whitewater-png/Meltype-for-Mac/releases/tag/zenzai-model-1) から 1 回ダウンロードして `~/Library/Application Support/Meltype/models/` に置く (サイズと SHA-256 を固定して検査する)。元の 2 つのモデルの著作者が、この改変版を推奨しているわけではない。前の版が取得した zenz-v3.2-small・zenz-v3.1-small (CC BY-SA 4.0) は、新しいモデルの準備ができたあとに消す |
| [zenz-v3.2-xsmall](https://huggingface.co/Miwa-Keita/zenz-v3.2-xsmall-gguf) (Copyright Miwa Keita (Keita Miwa)。リビジョン `42cab839…` の `ggml-model-Q5_K_M.gguf`。約 20 MB。かな漢字変換の軽いニューラルモデルの重み。中身は変えていない) | CC BY-SA 4.0 (<https://creativecommons.org/licenses/by-sa/4.0/>) | Meltype.app に同梱する (`Contents/Resources/zenzai-light/`。表示は同じ場所の `NOTICE.txt`、リポジトリでは `mac/Resources/zenzai-light/`)。設定の Zenzai が OFF のときなどに、Mac の中だけで使う。著作者が Meltype を推奨しているわけではない |
| [swift-numerics](https://github.com/apple/swift-numerics) | Apache License 2.0 (Runtime Library Exception 付き) | 同上 |
| .NET ランタイム (NativeAOT) | MIT License | libMeltypeNative.dylib に組み込まれる |

上の Swift の部品のライセンスは、ビルド時に取得される `mac/.build/checkouts/<部品名>/LICENSE` (または `LICENSE.txt`) を読んで書いています。
Meltype.app を配布するときは、これらのライセンス全文 (MIT / Apache License 2.0) と、Apache License 2.0 の部品の著作権表示を同梱してください。

## 評価用の正解表 (`eval/kanji/bench-*.tsv`。配布物には入らない)

かな漢字変換の精度を測るための正解表で、リポジトリの `eval/` にだけ置きます (Meltype.app・配布 zip には入りません)。出典の原文を並べ替え・分割し、期待の許容を足したものです (変えたことは各表の頭と [要件 034](docs/requirements/034-kanji-bench-cases.md) に書いています)。

| 出典 | ライセンス | 使い方 |
| --- | --- | --- |
| [meltype/Meltype](https://github.com/meltype/Meltype) の `tools/mozc-compare-cases.tsv` (main 01672c87。Copyright (C) 2026 雪代 / Yukishiro。リポジトリの README の表記) | GPL-3.0-or-later (README と LICENSE) | `eval/kanji/bench-mixed.tsv` (日英混在 60 文の日本語の部分 73 行) |
| [Serugu/Meltype-Zenzai-Vulkan](https://github.com/Serugu/Meltype-Zenzai-Vulkan) の `tools/zenzai-cases.txt`・`tools/zenzai-holdout.txt` (6973b307。追加者は Serugu。フォークの README の表記は本家のまま Copyright (C) 2026 雪代 / Yukishiro。ファイル自体に著作権の行は無い) | GPL-3.0 (LICENSE の全文。README は「GPL-3.0-or-later」と読める表記を引き継いでいる) | `eval/kanji/bench-homophones.tsv` (かな漢字 120 文) |

## 実行時に使う Windows の機能 (同梱しない)

次は Windows に標準で入っているものを実行時に呼び出すだけで、Meltype には含まれません。

- Microsoft IME の変換エンジン (IFELanguage)
- Windows の変換候補 API (Windows.Data.Text.TextConversionGenerator)
- Windows のスペルチェッカー (ISpellChecker)
- UI Automation、IMM32、Text Services Framework

## 辞書

### 英訳の候補 (dictionaries/translations.txt)

[JMdict](https://www.edrdg.org/wiki/index.php/JMdict-EDICT_Dictionary_Project) (Japanese-Multilingual Dictionary) の英語版から、よく使う語 (ichi1・news1・spec1・spec2・gai1 の印が付いた語) の書き方・品詞・英訳の一部を `tools/make-translations.mjs` で取り出して作りました。末尾のカタカナ語 (`でばっぐ` → debug など) は JMdict からではなく、このリポジトリで手で書いた語 (`tools/translations-loanwords.tsv`) です。

- 著作権: Electronic Dictionary Research and Development Group (EDRDG)
- ライセンス: [Creative Commons Attribution-ShareAlike 4.0 International (CC BY-SA 4.0)](https://creativecommons.org/licenses/by-sa/4.0/)。EDRDG のライセンスの説明: https://www.edrdg.org/edrdg/licence.html
- この派生データ (dictionaries/translations.txt) も CC BY-SA 4.0 です。Meltype のプログラム本体は GPL-3.0-or-later です。

### 読みの一覧 (dictionaries/readings.txt)

ローマ字の打ち間違いを直すときに、直した読みがよく使う語になるかを調べるのに使います。JMdict のよく使う語 (同じ印) の読みと活用の種類を `tools/make-readings.mjs` で取り出して作りました。著作権・ライセンスは英訳の候補と同じ (EDRDG、CC BY-SA 4.0) で、この派生データも CC BY-SA 4.0 です。

### 英字で書く語の候補 (dictionaries/loanwords.txt)

リナックス → Linux のように、カタカナで打った語の候補に英字の書き方を出すのに使います。JMdict の英字で書く語 (Ｌｉｎｕｘ、ＧＨＱ) の書き方とカタカナの読みを `tools/make-loanwords.mjs` で取り出して作りました。著作権・ライセンスは英訳の候補と同じ (EDRDG、CC BY-SA 4.0) で、この派生データも CC BY-SA 4.0 です。

### 候補の意味 (dictionaries/meanings.txt)

変換中に候補で止まったとき、その候補の日本語の意味を出すのに使います。[ウィクショナリー日本語版](https://ja.wiktionary.org/) の記事から [kaikki.org](https://kaikki.org/jawiktionary/) (wiktextract、Tatu Ylonen) が取り出したデータを元に、英訳の候補と同じよく使う語の意味の最初の文を `tools/make-meanings.mjs` で取り出して作りました (長い文は途中で切っています)。

- 著作権: ウィクショナリーの執筆者 (各記事の履歴を参照)
- ライセンス: [Creative Commons Attribution-ShareAlike 4.0 International (CC BY-SA 4.0)](https://creativecommons.org/licenses/by-sa/4.0/)
- この派生データ (dictionaries/meanings.txt) も CC BY-SA 4.0 です。

### よく使う英単語 (dictionaries/english-words.txt)

Windows のスペルチェッカーが使えない環境 (Mac 版・Linux 版・テスト) で英単語を知るのに使います。[SCOWL](http://wordlist.aspell.net/) (Spell Checker Oriented Word Lists、2020.12.07) の大きさ 35 までの english / american の語のうち、小文字の英字だけの語を `tools/make-english-words.mjs` で取り出して作りました。SCOWL の Copyright ファイルの全文:

```
The collective work is Copyright 2000-2018 by Kevin Atkinson as well
as any of the copyrights mentioned below:

  Copyright 2000-2018 by Kevin Atkinson

  Permission to use, copy, modify, distribute and sell these word
  lists, the associated scripts, the output created from the scripts,
  and its documentation for any purpose is hereby granted without fee,
  provided that the above copyright notice appears in all copies and
  that both that copyright notice and this permission notice appear in
  supporting documentation. Kevin Atkinson makes no representations
  about the suitability of this array for any purpose. It is provided
  "as is" without express or implied warranty.

Alan Beale <biljir@pobox.com> also deserves special credit as he has,
in addition to providing the 12Dicts package and being a major
contributor to the ENABLE word list, given me an incredible amount of
feedback and created a number of special lists (those found in the
Supplement) in order to help improve the overall quality of SCOWL.

The 10 level includes the 1000 most common English words (according to
the Moby (TM) Words II [MWords] package), a subset of the 1000 most
common words on the Internet (again, according to Moby Words II), and
frequently class 16 from Brian Kelk's "UK English Wordlist
with Frequency Classification".

The MWords package was explicitly placed in the public domain:

    The Moby lexicon project is complete and has
    been place into the public domain. Use, sell,
    rework, excerpt and use in any way on any platform.

    Placing this material on internal or public servers is
    also encouraged. The compiler is not aware of any
    export restrictions so freely distribute world-wide.

    You can verify the public domain status by contacting

    Grady Ward
    3449 Martha Ct.
    Arcata, CA  95521-4884

    grady@netcom.com
    grady@northcoast.com

The "UK English Wordlist With Frequency Classification" is also in the
Public Domain:

  Date: Sat, 08 Jul 2000 20:27:21 +0100
  From: Brian Kelk <Brian.Kelk@cl.cam.ac.uk>

  > I was wondering what the copyright status of your "UK English
  > Wordlist With Frequency Classification" word list as it seems to
  > be lacking any copyright notice.

  There were many many sources in total, but any text marked
  "copyright" was avoided. Locally-written documentation was one
  source. An earlier version of the list resided in a filespace called
  PUBLIC on the University mainframe, because it was considered public
  domain.

  Date: Tue, 11 Jul 2000 19:31:34 +0100

  > So are you saying your word list is also in the public domain?

  That is the intention.

The 20 level includes frequency classes 7-15 from Brian's word list.

The 35 level includes frequency classes 2-6 and words appearing in at
least 11 of 12 dictionaries as indicated in the 12Dicts package.  All
words from the 12Dicts package have had likely inflections added via
my inflection database.

The 12Dicts package and Supplement is in the Public Domain.

The WordNet database, which was used in the creation of the
Inflections database, is under the following copyright:

  This software and database is being provided to you, the LICENSEE,
  by Princeton University under the following license.  By obtaining,
  using and/or copying this software and database, you agree that you
  have read, understood, and will comply with these terms and
  conditions.:

  Permission to use, copy, modify and distribute this software and
  database and its documentation for any purpose and without fee or
  royalty is hereby granted, provided that you agree to comply with
  the following copyright notice and statements, including the
  disclaimer, and that the same appear on ALL copies of the software,
  database and documentation, including modifications that you make
  for internal use or for distribution.

  WordNet 1.6 Copyright 1997 by Princeton University.  All rights
  reserved.

  THIS SOFTWARE AND DATABASE IS PROVIDED "AS IS" AND PRINCETON
  UNIVERSITY MAKES NO REPRESENTATIONS OR WARRANTIES, EXPRESS OR
  IMPLIED.  BY WAY OF EXAMPLE, BUT NOT LIMITATION, PRINCETON
  UNIVERSITY MAKES NO REPRESENTATIONS OR WARRANTIES OF MERCHANT-
  ABILITY OR FITNESS FOR ANY PARTICULAR PURPOSE OR THAT THE USE OF THE
  LICENSED SOFTWARE, DATABASE OR DOCUMENTATION WILL NOT INFRINGE ANY
  THIRD PARTY PATENTS, COPYRIGHTS, TRADEMARKS OR OTHER RIGHTS.

  The name of Princeton University or Princeton may not be used in
  advertising or publicity pertaining to distribution of the software
  and/or database.  Title to copyright in this software, database and
  any associated documentation shall at all times remain with
  Princeton University and LICENSEE agrees to preserve same.

The 40 level includes words from Alan's 3esl list found in version 4.0
of his 12dicts package.  Like his other stuff the 3esl list is also in the
public domain.

The 50 level includes Brian's frequency class 1, words appearing
in at least 5 of 12 of the dictionaries as indicated in the 12Dicts
package, and uppercase words in at least 4 of the previous 12
dictionaries.  A decent number of proper names is also included: The
top 1000 male, female, and Last names from the 1990 Census report; a
list of names sent to me by Alan Beale; and a few names that I added
myself.  Finally a small list of abbreviations not commonly found in
other word lists is included.

The name files form the Census report is a government document which I
don't think can be copyrighted.

The file special-jargon.50 uses common.lst and word.lst from the
"Unofficial Jargon File Word Lists" which is derived from "The Jargon
File".  All of which is in the Public Domain.  This file also contain
a few extra UNIX terms which are found in the file "unix-terms" in the
special/ directory.

The 55 level includes words from Alan's 2of4brif list found in version
4.0 of his 12dicts package.  Like his other stuff the 2of4brif is also
in the public domain.

The 60 level includes all words appearing in at least 2 of the 12
dictionaries as indicated by the 12Dicts package.

The 70 level includes Brian's frequency class 0 and the 74,550 common
dictionary words from the MWords package.  The common dictionary words,
like those from the 12Dicts package, have had all likely inflections
added.  The 70 level also included the 5desk list from version 4.0 of
the 12Dics package which is in the public domain.

The 80 level includes the ENABLE word list, all the lists in the
ENABLE supplement package (except for ABLE), the "UK Advanced Cryptics
Dictionary" (UKACD), the list of signature words from the YAWL package,
and the 10,196 places list from the MWords package.

The ENABLE package, mainted by M\Cooper <thegrendel@theriver.com>,
is in the Public Domain:

  The ENABLE master word list, WORD.LST, is herewith formally released
  into the Public Domain. Anyone is free to use it or distribute it in
  any manner they see fit. No fee or registration is required for its
  use nor are "contributions" solicited (if you feel you absolutely
  must contribute something for your own peace of mind, the authors of
  the ENABLE list ask that you make a donation on their behalf to your
  favorite charity). This word list is our gift to the Scrabble
  community, as an alternate to "official" word lists. Game designers
  may feel free to incorporate the WORD.LST into their games. Please
  mention the source and credit us as originators of the list. Note
  that if you, as a game designer, use the WORD.LST in your product,
  you may still copyright and protect your product, but you may *not*
  legally copyright or in any way restrict redistribution of the
  WORD.LST portion of your product. This *may* under law restrict your
  rights to restrict your users' rights, but that is only fair.

UKACD, by J Ross Beresford <ross@bryson.demon.co.uk>, is under the
following copyright:

  Copyright (c) J Ross Beresford 1993-1999. All Rights Reserved.

  The following restriction is placed on the use of this publication:
  if The UK Advanced Cryptics Dictionary is used in a software package
  or redistributed in any form, the copyright notice must be
  prominently displayed and the text of this document must be included
  verbatim.

  There are no other restrictions: I would like to see the list
  distributed as widely as possible.

The 95 level includes the 354,984 single words, 256,772 compound
words, 4,946 female names and the 3,897 male names, and 21,986 names
from the MWords package, ABLE.LST from the ENABLE Supplement, and some
additional words found in my part-of-speech database that were not
found anywhere else.

Accent information was taken from UKACD.

The VarCon package was used to create the American, British, Canadian,
and Australian word list.  It is under the following copyright:

  Copyright 2000-2016 by Kevin Atkinson

  Permission to use, copy, modify, distribute and sell this array, the
  associated software, and its documentation for any purpose is hereby
  granted without fee, provided that the above copyright notice appears
  in all copies and that both that copyright notice and this permission
  notice appear in supporting documentation. Kevin Atkinson makes no
  representations about the suitability of this array for any
  purpose. It is provided "as is" without express or implied warranty.

  Copyright 2016 by Benjamin Titze

  Permission to use, copy, modify, distribute and sell this array, the
  associated software, and its documentation for any purpose is hereby
  granted without fee, provided that the above copyright notice appears
  in all copies and that both that copyright notice and this permission
  notice appear in supporting documentation. Benjamin Titze makes no
  representations about the suitability of this array for any
  purpose. It is provided "as is" without express or implied warranty.

  Since the original words lists come from the Ispell distribution:

  Copyright 1993, Geoff Kuenning, Granada Hills, CA
  All rights reserved.

  Redistribution and use in source and binary forms, with or without
  modification, are permitted provided that the following conditions
  are met:

  1. Redistributions of source code must retain the above copyright
     notice, this list of conditions and the following disclaimer.
  2. Redistributions in binary form must reproduce the above copyright
     notice, this list of conditions and the following disclaimer in the
     documentation and/or other materials provided with the distribution.
  3. All modifications to the source code must be clearly marked as
     such.  Binary redistributions based on modified source code
     must be clearly marked as modified versions in the documentation
     and/or other materials provided with the distribution.
  (clause 4 removed with permission from Geoff Kuenning)
  5. The name of Geoff Kuenning may not be used to endorse or promote
     products derived from this software without specific prior
     written permission.

  THIS SOFTWARE IS PROVIDED BY GEOFF KUENNING AND CONTRIBUTORS ``AS IS'' AND
  ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
  IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
  ARE DISCLAIMED.  IN NO EVENT SHALL GEOFF KUENNING OR CONTRIBUTORS BE LIABLE
  FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
  DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS
  OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION)
  HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT
  LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY
  OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF
  SUCH DAMAGE.
```

### 漢字の候補を選び直すデータ (dictionaries/kanji.bin)

Zenzai が OFF のとき、変換エンジンの候補から、文全体のつながりが自然なものを選ぶのに使います。次のものを元に、`tools/make-kanji.py` で作りました。入っているのは、読み (ひらがな) と表記・品詞をまとめた組とそのつながりの重みです。

| 元にしたもの | 使ったもの | 著作権・ライセンス |
| --- | --- | --- |
| [Mozc](https://github.com/google/mozc) (コミット `a069a88d4cb5c011de0f9aebb6c149a1c808d904`) の `src/data/dictionary_oss` | 読み・表記と語の重み (`dictionary00.txt`〜`dictionary09.txt`)、品詞の一覧 (`id.def`)、品詞のつながりの重み (`connection_single_column.txt`)。重い語を外し、品詞をまとめて減らした | 下の `lattice.bin` の Mozc の行と同じ (BSD-3-Clause と、IPAdic・ICOT・沖縄辞書のライセンス)。全文は `mac/Resources/Licenses/Mozc-LICENSE.txt` |

### 日英の区切りを選ぶデータ (dictionaries/lattice.bin)

打った文全体を見て日本語と英語の区切りを選ぶのに使います。次のものを元に、`tools/make-lattice.py` で作りました。入っているのは、日本語の読み (ひらがな)・品詞をまとめた組とそのつながりの重み・英単語の綴りと重み・英字の並びの重みです。漢字の表記は入っていません。

| 元にしたもの | 使ったもの | 著作権・ライセンス |
| --- | --- | --- |
| [Mozc](https://github.com/google/mozc) (コミット `a069a88d4cb5c011de0f9aebb6c149a1c808d904`) の `src/data/dictionary_oss` | 読みと語の重み (`dictionary00.txt`〜`dictionary09.txt`)、品詞の一覧 (`id.def`)、品詞のつながりの重み (`connection_single_column.txt`)。漢字の表記を除き、重い語を外し、品詞をまとめて減らした。英字で書かれた語は、英単語の綴りと重みにも使う | Mozc: BSD-3-Clause (Copyright 2010-2018, Google Inc.)。辞書: IPAdic (Copyright 2000, 2001, 2002, 2003 Nara Institute of Science and Technology)・ICOT Free Software の条件・沖縄辞書 (Public Domain)。全文は `mac/Resources/Licenses/Mozc-LICENSE.txt` (Meltype.app では `Contents/Resources/Licenses/Mozc-LICENSE.txt`) |
| [meltype/Meltype](https://github.com/meltype/Meltype) (コミット `419986efdedd940c27ff4e7b9e41e34cf05afa08`) の `dictionaries/` の英単語の一覧と語の辞書 (`engine/`・`special/` の一部と、`words/*.txt` のうち名前に generated・wikipedia・contributors・voice-synthesis が入らないもの) | 英単語の綴り | 下の 2 行のもののほかは GPL-3.0-or-later (Copyright (C) 2026 雪代 / Yukishiro、Meltype Contributors) |
| 同じ本家の `special/english-words.generated.txt` | 英単語の綴り | SCOWL の大きさ 80 までから作られたもの (Copyright 2000-2018 by Kevin Atkinson ほか)。全文は上の「よく使う英単語」の節 |
| 同じ本家の `special/katakana-spellings.generated.txt` と、それと Mozc のカタカナの名詞から作られた `engine/loanwords.txt` | 英単語の綴り (重みは Mozc のカタカナ語の重みから) | 前者は JMdict (EDRDG、[CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)) から作られ、CMUdict で照合されたもの。CMUdict の全文は下にある |
| このリポジトリの `english.txt`・`english-words.txt`・`english-readable.txt`・`propernouns.txt`・`terms-*.txt` と `tools/lattice-acronyms.txt` | 英単語の綴り | それぞれの節のとおり。`tools/lattice-acronyms.txt` は Meltype のために作成したもの (GPL-3.0-or-later) |

CMUdict の LICENSE の全文:

```
Copyright (C) 1993-2015 Carnegie Mellon University. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions
are met:

1. Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.
   The contents of this file are deemed to be source code.

2. Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in
   the documentation and/or other materials provided with the
   distribution.

This work was supported in part by funding from the Defense Advanced
Research Projects Agency, the Office of Naval Research and the National
Science Foundation of the United States of America, and by member
companies of the Carnegie Mellon Sphinx Speech Consortium. We acknowledge
the contributions of many volunteers to the expansion and improvement of
this dictionary.

THIS SOFTWARE IS PROVIDED BY CARNEGIE MELLON UNIVERSITY ``AS IS'' AND
ANY EXPRESSED OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO,
THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL CARNEGIE MELLON UNIVERSITY
NOR ITS EMPLOYEES BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### 絵文字の辞書 (dictionaries/emoji-cldr.txt)

Unicode CLDR の絵文字の日本語の名前・キーワード (common/annotations/ja.xml, common/annotationsDerived/ja.xml) から、読みを付けて作りました。Unicode License v3 (SPDX: Unicode-3.0) です。

```
UNICODE LICENSE V3

COPYRIGHT AND PERMISSION NOTICE

Copyright © 1991-2026 Unicode, Inc.

NOTICE TO USER: Carefully read the following legal agreement. BY
DOWNLOADING, INSTALLING, COPYING OR OTHERWISE USING DATA FILES, AND/OR
SOFTWARE, YOU UNEQUIVOCALLY ACCEPT, AND AGREE TO BE BOUND BY, ALL OF THE
TERMS AND CONDITIONS OF THIS AGREEMENT. IF YOU DO NOT AGREE, DO NOT
DOWNLOAD, INSTALL, COPY, DISTRIBUTE OR USE THE DATA FILES OR SOFTWARE.

Permission is hereby granted, free of charge, to any person obtaining a
copy of data files and any associated documentation (the "Data Files") or
software and any associated documentation (the "Software") to deal in the
Data Files or Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, and/or sell
copies of the Data Files or Software, and to permit persons to whom the
Data Files or Software are furnished to do so, provided that either (a)
this copyright and permission notice appear with all copies of the Data
Files or Software, or (b) this copyright and permission notice appear in
associated Documentation.

THE DATA FILES AND SOFTWARE ARE PROVIDED "AS IS", WITHOUT WARRANTY OF ANY
KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF
THIRD PARTY RIGHTS.

IN NO EVENT SHALL THE COPYRIGHT HOLDER OR HOLDERS INCLUDED IN THIS NOTICE
BE LIABLE FOR ANY CLAIM, OR ANY SPECIAL INDIRECT OR CONSEQUENTIAL DAMAGES,
OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS,
WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION,
ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THE DATA
FILES OR SOFTWARE.

Except as contained in this notice, the name of a copyright holder shall
not be used in advertising or otherwise to promote the sale, use or other
dealings in these Data Files or Software without prior written
authorization of the copyright holder.

SPDX-License-Identifier: Unicode-3.0
```

### そのほかの辞書

`dictionaries/` の辞書 (日本語・英語の単語、固有名詞、同音異義語の候補、文脈の手がかり) は Meltype のために作成したもので、
Meltype 本体と同じライセンス (GPL-3.0-or-later) です。
`dictionaries/english-frequent.txt` (英文でよく使う英単語) は、本家のコミット `419986ef` の `dictionaries/engine/english-frequent.txt` をそのまま写したものです (GPL-3.0-or-later、Copyright (C) 2026 Meltype Contributors)。
固有名詞の辞書に含まれる製品名・会社名は各社の商標です。
