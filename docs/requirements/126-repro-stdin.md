---
title: --repro を 1 回の起動で何語も試せるようにする (標準入力から 1 行に 1 つ)
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-23.md 候補 2)
source: docs/voice/2026-12-23.md 候補 2 (本家 #3469 の提案から)
scope: core
---

# 126 --repro を 1 回の起動で何語も試せるようにする (標準入力から 1 行に 1 つ)

## 背景 (誰が、何に困っているか)
- 本家 #3469 (本家のメンバーの提案): `--repro` は 1 回の起動で 1 語しか試せない。引数なしで起動したら、1 行ずつ読んで続けて試せるようにしたい。
- この fork でも、声の収集・要件の「今の挙動」・査読の境界例で、何十語も 1 語ずつ起動し直して打っている (`docs/voice/2026-12-23.md` の調べものでは 30 語ほど)。
- 今の挙動 (Core、main 607838c、クラウドの Linux で 2026-12-23 に打った):
  - `--repro parao` → `{"typed":"parao","last":"enter","showing":"ぱらお","committed":"ぱらお","spellChecker":true,"composing":null}`
  - `printf 'parao\npalau\n' | … --repro` (語の引数なし) → 標準入力は読まず、空の打鍵の 1 行だけを返す: `{"typed":"","last":"enter","showing":null,"committed":"","spellChecker":true,"composing":null}`
  - `--repro ""` (空の文字列を引数に渡す) → 上と同じ 1 行。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Core.Tests/Program.cs` の `case "--repro"`、`src/Meltype.Core.Tests/Repro.cs` の `Repro.Type` (1 語ごとに新しい `CompositionTests.Keyboard` を作る)。似た形の道具は `--jht-batch` (`Jht.Batch`。標準入力から 1 行に 1 文)。
- `src/Meltype.Tests/TestRunner.cs` (Windows のテストランナー) も `Repro.Type` を呼ぶ。Windows は対象外で、この要件では変えない。
- 判定・辞書・変換ボックスの本体 (`src/Meltype.Core`) は関係しない。
- 本家の扱い: 本家 PR #3470 が紐づいているが、読んでいない (クラウドから本家に届かない)。本家のコードは写さず、この fork の `Jht.Batch` と `Repro.Type` の形に合わせて書く。

## minimum の要件 (これだけは満たす)
1. `--repro` の後ろに引数が 1 つも無いとき (`args` が `--repro` だけ)、標準入力を最後まで読み、1 行につき 1 行の JSON を、引数で 1 語ずつ打ったときと同じ項目・同じ値で返す。
2. 行の形は `打つ文字` か `打つ文字<Tab>最後のキー`。最後のキーは `enter`・`space`・`none` (引数の形と同じ扱い。省くと `enter`)。打つ文字は空白を含められる (`git status`)。最初の Tab の後ろ全部が最後のキーで、前後の空白は捨てる。改行は LF・CRLF のどちらでも同じ結果になる (CR だけも行の終わりとして読む)。
3. 入力の 1 行が出力の 1 行に対応する (空の行も、空の打鍵の 1 行を返す。行の番号で突き合わせられる)。1 行ごとに書き出す (手で打って 1 語ずつ見られる)。
4. 前の行の打鍵・確定が、後ろの行の結果に残らない (並べ替えても、1 語ずつ起動しても、行ごとの結果が同じ)。
5. 引数ありの今の使い方 (`--repro <打鍵> [enter|space|none]`、空の文字列の引数も) の出力は 1 バイトも変えない。

## 非目標 (今回はやらない)
- 判定・辞書・変換ボックスの本体の変更 (`src/Meltype.Core` は触らない)。
- Windows のテストランナー (`src/Meltype.Tests/TestRunner.cs`) の `--repro` (対象外)。
- 前の文字 (Before)・コード系アプリ・設定を行ごとに指定する列 (要るときは正解表 `--expect` を使う)。
- 1 行で例外が出たときに続きの行を試すこと (引数の形と同じく、そこで止まる。そこまでの行は書き出し済み)。
- `--segments`・`--explain` をまとめて流す形。

## 完成条件 (先に決める。機械で判定できる形)
- [x] テスト: `src/Meltype.Core.Tests/ReproBatch126Tests.cs` を足す (実装前は赤)。要点:
  - `Req126_Batch_MatchesOneByOne`: `parao`・`palau`・`para`・`mi=go`・`git status`<Tab>`space`・`naraok`<Tab>`none` などを、1 語ずつ (`Repro.Line`) とまとめて (`Repro.Batch`) で打ち、行ごとに同じ文字列になる。
  - `Req126_Batch_NoStateCarriesOver`: 同じ行を逆の順・2 回続けて流しても、行ごとの結果が同じ。
  - `Req126_Batch_LineFormat`: 最後のキーを省くと `enter`、Tab の後ろの `space`・`none`、CRLF、空の行が 1 行を返すこと、行数が入力と同じこと、最後のキーの前後の空白、Tab が 2 つの行。
  - `Req126_Batch_WritesEachLineBeforeReadingNext`: 次の行を読みに行く前に、前の行の結果が書き出されている (査読 1 周目の任意の指摘で足した)。
  - `Req126_ArgumentForm_Unchanged`: 引数の形の出力 (`Repro.Line("parao", "enter")` など) が、main で打った文字列と同じ。
- [x] 実際の起動での照合 (手で流して PR に数字を書く): 正解表 `eval/cases/*.tsv` の ASCII の打鍵を、1 語ずつ起動した出力と、標準入力でまとめた出力で比べ、違いが 0 行。 2026-12-23 クラウドの Linux: 重複を除いた 1,357 打鍵。base (607838c) の 1 語ずつの起動と、この版の標準入力の形で、Enter 1,357 行・Space 169 行・確定なし 169 行 (1,357 打鍵の 8・16・24… 番目) とも違い 0 行。この版の引数の形 (各 169 行) とも違い 0 行。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0・fixed 0 (判定は変えない)、Core のテスト全件通過。
- [x] 文書: `docs/DEVELOPMENT.md` の「Mac・Linux でのテスト」に使い方を足す。`docs/requirements/README.md` の「今の挙動」の行に、まとめて打つ形を 1 文足す。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
開発用の道具で、入力欄の挙動は変わらない。Mac のターミナルで流せるかだけを見る。
- [x] Mac のターミナル: `printf 'parao\npalau\tnone\n' | ~/.dotnet/dotnet run -c Release --project src/Meltype.Core.Tests -- --repro` → 2 行の JSON (1 行目 `"committed":"ぱらお"`、2 行目 `"last":"none"` と `"composing":"ぱぁう"`) — 2026-12-25: 期待どおり (リョウさんの Mac、macOS 27.2.1。AI がシェルから流した)
- [x] Mac のターミナル: `~/.dotnet/dotnet run -c Release --project src/Meltype.Core.Tests -- --repro parao` → 今までと同じ 1 行 — 2026-12-25: 期待どおり。main (bc5f355) と同じ 1 行 (同上)
- [x] Mac のターミナル: 引数なしで起動して `kyou` + Return を手で打つと、すぐ 1 行返る。Ctrl+D で終わる — 2026-12-25: 疑似端末では、`kyou` + Return で 1 行返り、Ctrl+D で終了コード 0。2026-12-26 リョウさん: ターミナル.app の画面で手で打って、期待どおり

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 引数ありの形の出力が 1 文字でも変わる。
- `src/Meltype.Core` (製品のコード) を変えないと、前の行の状態が後ろの行に残るのを防げない。

## 記録 (ループが書く)
- 周回数: 実装 1 周 + 査読の指摘の反映 2 回。別エージェントの査読 2 周 (1 周目: 止める 0・直す 1 (AGENT_STATE)・任意 3、2 周目: 止める 0・直す 0・任意 3。任意もすべて反映。2 周目の任意の反映は再査読していない)。実装と査読は同じ上位のモデル (別のエージェント)。
- 所要時間: 約 1 時間 (2026-12-23、クラウドの定期タスク)。
- 手戻りの原因: 効いていない `TrimEnd('\r')` と、テストが固定していない性質 3 つ (`docs/LESSONS.md` の 2026-12-23 の行)。
- 数字: Core 1711/1711 (査読 2 周目の時点。そのあとテストの行を 2 つ足しただけで件数は同じ)、eval-compare broken 0 / fixed 0 / added 0 / removed 0 (1321/1422)。
- PR: https://github.com/whitewater-png/Meltype-for-Mac/pull/133
- 2026-12-25 リョウさんの Mac で、main (bc5f355。要件 129〜134 まで) を取り込んで確かめた。引数の形は、正解表の 1,357 打鍵と境界例 2,110 件で main と違い 0。標準入力の形は、1,796 行を LF・CRLF・CR で流して、1 語ずつの起動と違い 0。別のエージェントの査読: 止める 0・直す 0・任意 3 (うち 2 つを文書に反映。`Program.cs` の引数の数の分岐を見るテストは足していない)。
- 2026-12-26 実機の確認: 残っていた「ターミナル.app の画面で手で打つ」を、リョウさんが確かめた (期待どおり)。チェックリストの 3 項目がすべて済み。
- Windows のテストランナーは対象外。
