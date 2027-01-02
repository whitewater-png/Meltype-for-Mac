---
title: はいか・でぃれくとりはいか の変換の候補に 配下・ディレクトリ配下 を出す
status: approved   # 定期タスクによる自動承認。元: docs/voice/2027-01-02.md 候補 2 (定期タスクを設定したリョウさんの指示)
source: docs/voice/2027-01-02.md 候補 2 (voice/2027-01-02 ブランチ。本家 #3812)
scope: dictionary
---

# 203 はいか・でぃれくとりはいか の変換の候補に 配下・ディレクトリ配下 を出す

## 背景 (誰が、何に困っているか)
- 本家 #3812 (2027-01-01、macOS・2.0.0・Zenzai ON): `dhirekutorihaika` が `ディレクトリは以下` になる。期待は `ディレクトリ配下`。本家の自動の再現では再現していない。
- 今の挙動 (Core、main `081cd87e`、偽の変換エンジン): `haika` + Space の候補は `はいか|ハイカ|ﾊｲｶ|haika|ｈａｉｋａ` で、`配下` は無い。
- この fork の Mac (azooKey・Zenzai) で同じ誤変換になるか、`配下` が前から候補に出ているかは**未確認**。

## 今の動き (既に分かっていること)
- `dictionaries/candidates.txt` (補助辞書): Space の候補に足すだけで、最初の候補は変えない。打った読みの全体が辞書の読みと同じなら、変換エンジンが `は|以下` と分けても 1 文節にまとめて候補を出す (`CompositionController.Conversion.cs`)。文の中では、文節が「読み」か「読み + 助詞など」のときだけ出る。
- **`terms-it.txt` (声の文書の案) には入れない。** 専門用語集は分野を選んだ人だけに効くので、報告の形は既定の設定では直らない。
- **`phrases.txt` (同梱の語句) にも入れない。** 読みの途中にも当たるので、`ディレクトリは以下の通り` が `ディレクトリ配下の通り` になる。
- 本家の扱い: 未確認 (クラウドからは本家に届かない)。

## minimum の要件 (これだけは満たす)
1. `haika` + Space の候補に `配下` が、`dhirekutorihaika` + Space の候補に `ディレクトリ配下` が出る。
2. 最初の候補と、選ばずに確定した字は変えない (`は以下の通り`・`ディレクトリは以下の通り`・`今日は行かない` を崩さない)。

## 非目標 (今回はやらない)
- `ディレクトリ配下` を最初の候補にする。`ディレクトリは以下` も正しい日本語なので、やるなら人が決める。
- `フォルダ配下` など、ほかの語 + 配下 をまとめて候補に出す。
- 判定ロジック・Swift・設定や学習データの形式の変更。

## 完成条件 (先に決める。機械で判定できる形)
- [ ] テスト: `src/Meltype.Core.Tests/Haika203Tests.cs` の `Req203_Haika_OffersHaika`・`Req203_DirectoryHaika_OffersDirectoryHaika` (候補に出る、最初の候補は変わらない、選んで確定できる)。実装前は外れ、実装後は当たる
- [ ] テスト (守り): `Req203_OrdinaryJapanese_IsKept` (同梱の語句に当てない。選ばなければ確定する字は変わらない)。phrases.txt に足した写しで落ちることを確かめる
- [ ] 辞書: `node tools/check-dictionaries.mjs`・`node tools/check-terms.mjs` がエラー 0
- [ ] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過

正解表 (`eval/cases`) には行を足さない。正解表は確定した字だけを比べる形で、候補の一覧を書けないため。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
この要件の前の版でも打ち、違いが出るかを見る (`配下` は azooKey が前から出している可能性がある)。
- [ ] TextEdit: `haika` Space → 候補に `配下` がある (何番目かも見る)
- [ ] TextEdit: `dhirekutorihaika` Space → 候補に `ディレクトリ配下` がある (何番目かも見る)。選んで Enter → `ディレクトリ配下` が入る
- [ ] TextEdit: `haikanioku` Space → 候補に `配下に` がある
- [ ] TextEdit: `dhirekutorihaikanotoori` Space → `ディレクトリは以下の通り` (`配下` にならない)
- [ ] Safari のフォーム: `dhirekutorihaika` Space → 候補の `ディレクトリ配下` を選んで Enter → `ディレクトリ配下` が入る
- [ ] Zenzai ON・OFF の両方で上が同じ

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- 候補に足すだけで、最初の候補や、選ばずに確定した字が変わる。

## 記録 (ループが書く)
