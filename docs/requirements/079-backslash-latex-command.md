---
title: \ の後ろに続く英字 (LaTeX のコマンド \sin・\to・\mu・\frac) を、かなにしない
status: approved (定期タスクによる自動承認。元: docs/voice/2026-12-08.md 候補 1)
source: docs/voice/2026-12-08.md 候補 1 (本家 #2916 と同じ形が、この fork の Core でも起きた)
scope: core
---

# 079 \ の後ろに続く英字をかなにしない

## 背景 (誰が、何に困っているか)
- LaTeX や数式入りの Markdown を書く人が困る。`\sin` が `\しん`、`\frac` が `\fらc` になる。`\alpha`・`\section` は英字のままなので、そろわない。
- 番号は 079。main の要件は 067 までだが、開いている PR が 068〜078 を使っているので、その次にした。
- 今の挙動 (2026-12-09、クラウドの Core、origin/main `c842b4d`、`--repro`、偽の変換エンジン・同梱の英単語の一覧・既定の設定、最後のキーは Enter):

| 打鍵 | 表示 (Enter の直前) | 確定 |
|---|---|---|
| `\sin` | `\しn` | `\しん` |
| `\to` | `\と` | `\と` |
| `\mu` | `\む` | `\む` |
| `\frac` | `\fらc` | `\fらc` |
| `\sum` | `\すm` | `\すm` |
| `\cdot` | `\cどt` | `\cどt` |
| `\times` | `\ちめs` | `\ちめs` |
| `\n` | `\n` | `\ん` |
| `kansuu\sin` | `かんすう\しn` | `かんすう\しん` |
| `\alpha` (対照) | `\alpha` | `\alpha` |
| `\section` (対照) | `\section` | `\section` |
| `C:\Users\foo` (対照) | `C:\Users\ふぉお` | `C:\Users\ふぉお` |

## 今の動き (既に分かっていること)
- `--segments \sin` → `JA:\sin`。`\` は記号として日本語の区間に入り、後ろの英字は普通の語の判定に回る。英単語と判定される語 (`alpha`・`section`・`begin`) だけが英語の区間になり、ローマ字として読める語 (`sin`・`to`・`mu`) と、英単語の一覧に無い語 (`frac`・`cdot`) はかなになる。
- 関係する場所: `src/Meltype.Core/Composition/CompositionDetector.cs` の `Segment` (区間分け)。`\` を特別に扱う規則は無い。
- 正解表 (`eval/cases/`) に `\` を含む行は 0 件。`docs/KNOWN_LIMITS.md` にも無い。
- 本家 (yksr-melt/Meltype) の扱い: 本家 #2916 (提案、返答なし。提案者の試作あり)。本家のコードは読んでいない (クラウドからは届かない。写していない)。

## minimum の要件 (これだけは満たす)
1. `\` のすぐ後ろに続く ASCII の英字は、ローマ字として読めても英字のまま残す (`\sin` → `\sin`、`kansuu\sin` → `かんすう\sin`)。打っている途中の表示も、確定も同じ。
2. 範囲は英字が続く所まで (頭が英語の語でも、続きの英字は同じ並び: `\rightarrow`・`\mathbb`)。確定の直前の打ち間違いの直しも、この英字を書き換えない (`\sinh` → `\sin`、`\displaystyle` → `\displaystyぇ` にしない)。後ろの記号・数字・空白からは今までどおり判定する (記号の幅も今のまま)。
3. `\` の無い入力、`\` の後ろが英字でない入力 (`ritsu\%`・`\100`・`100\`) は変えない。前から英字のままの形 (`\alpha`・`\section`・`C:\Windows\System32`) も変えない。
4. 判定の強さ「手動」とかな入力では変えない。

## 非目標 (今回はやらない)
- `$…$` の中を英数・半角にする (`docs/voice/2026-12-08.md` 候補 2。要件 069・PR #66 の記号の幅の設定と重なるので人が決める)。`\frac{1}{2}` の `{ }` は今までどおり全角 (`\frac｛1｝｛2｝`) のまま。
- `\alpha` を変換キーで `α` にする。
- `\` のすぐ後ろの英字に続く助詞を日本語に戻す (`\sinwo` は `\sinwo` になる。`\sin wo` と空白を入れれば `\sin を`)。
- JIS 配列の `¥` キーで `¥` (U+00A5) が入る設定での `¥sin`。Core は `\` だけを見る (実機は未確認)。
- 確定済みの `\` のすぐ後ろから打ち始めた英字 (変換ボックスの外の `\`)。

## 完成条件 (先に決める。機械で判定できる形)
- [x] 正解表: `eval/cases/backslash-079.tsv` に次の行を足し、直す行は実装前は外れ、実装後は当たる。守る行は前後とも当たる
  ```
  \sin	\sin	full	直す
  \to	\to	full	直す
  \mu	\mu	full	直す
  \frac	\frac	full	直す
  \sum	\sum	full	直す
  \cdot	\cdot	full	直す
  \times	\times	full	直す
  kansuu\sin	かんすう\sin	full	直す
  \alpha	\alpha	full	守る
  \section	\section	full	守る
  ritsu\%	りつ\％	full	守る (今の値)
  C:\Windows\System32	C:\Windows\System32	full	守る
  100\	100\	full	守る
  \100	\100	full	守る
  \item kyou	\item きょう	full	守る
  \sinh	\sinh	full	直す (査読 1 周目のあとで足した)
  \rightarrow	\rightarrow	full	直す (同上)
  \mathbb	\mathbb	full	直す (同上)
  \displaystyle	\displaystyle	full	直す (同上)
  ```
  声の文書が守る行に挙げた `C:\Users\foo` は、今の値が `C:\Users\ふぉお` (崩れている) で、この要件で `C:\Users\foo` に変わる。守る行には、今も英字のままの `C:\Windows\System32` を使い、`C:\Users\foo` は下の「受け入れる変化」に書く。
- [x] テスト: `src/Meltype.Core.Tests/Backslash079Tests.cs` に、直す形・守る形・打っている途中の表示・後ろの記号の幅 (今の値)・「手動」を足す。実装前に赤になることを確かめる。
- [x] 回帰なし: `tools/eval-compare.sh` の broken 0、Core のテスト全件通過。
- [x] LaTeX のコマンド 234 語 (ギリシャ文字・関数・記号・書体・文書の構造) を `\` + 語で打ち、Enter・Space・確定なしのどれでも、表示と確定が打ったままになる。
- [x] 境界例: `\` を含む入力 (約 120 入力と対照。Enter・Space・確定なし) を base と比べ、変わった形を下の「受け入れる変化」に表で書く。

## 受け入れる変化 (実装後に base と並べて書く)
2026-12-09、クラウドの Core、`--repro` で、1 回目は 132 入力 (`\` を含む 124 と、含まない対照 8)、査読のあとは査読員の入力も合わせた 137 入力 (`\` を含む 117 と、含まない対照 20) × 最後のキー 3 種 (Enter・Space・なし) を base (origin/main `c842b4d`) と作業ツリーで打って並べた。変わったのは `\` のすぐ後ろに英字がある入力だけで、向きはどれも「かな → 打った英字」。`\` の無い入力と、`\` の後ろが英字でない入力は 1 つも変わらなかった。

| 打鍵 (Enter) | base の確定 | 変更後の確定 | メモ |
|---|---|---|---|
| `\sin`・`\to`・`\mu`・`\frac`・`\sum`・`\cdot`・`\times`・`\usepackage` | `\しん`・`\と`・`\む`・`\fらc`・`\すm`・`\cどt`・`\ちめs`・`\うせpackage` | 打ったまま | 目的の形 |
| `\rightarrow`・`\mathbb`・`\texttt`・`\arccos`・`\upsilon`・`\nabla`・`\subseteq` | `\righたっrow`・`\mathっb`・`\textっt`・`\arcこs`・`\upしぉん`・`\nabぁ`・`\subせてq` | 打ったまま | 頭が英語の語 (right・math・text・arc・up) でも、続きの英字は同じ並び |
| `\sinh`・`\tanh`・`\ddots`・`\displaystyle` | `\しん`・`\たん`・`\っどて`・`\displaystyぇ` (確定の直前の直しで書き換わっていた) | 打ったまま | 打ち間違いの直しの対象から外した。`\` の無い `sinh` は今までどおり `しん` |
| `\n`・`\r\n`・`kore\n` | `\ん`・`\r\ん`・`これ\ん` | `\n`・`\r\n`・`これ\n` | エスケープ |
| `kansuu\sin`・`sukarano\vec{v}` | `かんすう\しん`・`すからの\ゔぇc｛v｝` | `かんすう\sin`・`すからの\vec｛v｝` | 記号の幅は今のまま |
| `\frac{1}{2}`・`\lim_{x\to0}`・`x^2\geq0` | `\fらc｛1｝｛2｝`・`\lim_{x\と0｝`・`x＾2\げq0` | `\frac｛1｝｛2｝`・`\lim_{x\to0｝`・`x＾2\geq0` | 記号の幅は今のまま (非目標) |
| `$\alpha-\beta$` | `＄\alpha-\べた＄` | `＄\alpha-\beta＄` | `$` の幅は今のまま (非目標) |
| `C:\Users\foo`・`path\to\file`・`\Users\foo`・`~\foo` | `C:\Users\ふぉお`・`path\と\file`・`\Users\ふぉお`・`～\ふぉお` | `C:\Users\foo`・`path\to\file`・`\Users\foo`・`～\foo` | Windows のパス |
| `echo "a\nb"` | `echo "a\んb”` | `echo "a\nb"` | 閉じの `"` も半角になった (後ろが英語の区間になったため) |
| `\sin(x)`・`(\sin)`・`[\to]`・`\sin.`・`\sin-`・`\to1`・`\mu2kai` | `\しん(x)`・`(\しん)`・`「\と」`・`\しん。`・`\しんー`・`\と1`・`\む2かい` | `\sin(x)`・`(\sin)`・`「\to」`・`\sin。`・`\sinー`・`\to1`・`\mu2かい` | 後ろの記号・数字・日本語は今のまま |
| `\sin wo`・`x\in A`・`a \b c`・`\sin \cos` | `\しんを`・`x\いんA`・`あ\bc`・`\しん\こs` | `\sin を`・`x\in A`・`あ\b c`・`\sin \cos` | 英字の後ろの Space は空白になる (今の決まり)。base は Space で変換が始まり空白が消えていた |
| **`\ringo`・`\kyou`・`\dainyuu`・`\nabe`・`kore\sore`・`gozenn\gogo`・`1000\desu`・`\ga`・`\ha`・`\a`** | `\りんご`・`\きょう`・`\だいにゅう`・`\なべ`・`これ\それ`・`ごぜん\ごご`・`1000\です`・`\が`・`\は`・`\あ` | `\ringo`・`\kyou`・`\dainyuu`・`\nabe`・`これ\sore`・`ごぜん\gogo`・`1000\desu`・`\ga`・`\ha`・`\a` | **損**: `\` のすぐ後ろに日本語を打つ形は英字になる (minimum 1 のとおり)。Space でも変換は始まらず、`\` より前の日本語もかなのまま確定する (`nihongo\nihongo` + Space は base では変換中の `日本語\日本語`、変更後は `にほんご\nihongo ` で確定。英字で終わる入力の Space は確定、という今の決まりどおり) |
| **`\banzai/`・`\wa-i/`** | `\ばんざい/`・`\わーい/` | `\banzai/`・`\waーい/` | **損**: `＼ばんざい／` のような掛け声を `\` と `/` で打つ形。`\wa-i/` は英字とかなが混ざる |
| **`\sinwo`・`\alphawo`・`kaigyouha\nde`・`\nkore`** | `\しんを`・`\alphaを`・`かいぎょうは\んで`・`\んこれ` | `\sinwo`・`\alphawo`・`かいぎょうは\nde`・`\nkore` | **損と得が混ざる**: 英字のすぐ後ろの助詞も英字になる (非目標)。`\alphawo`・`\githubwo` は base の `\alphaを`・`\githubを` より悪くなる (`\rightarrow` の `arrow` と同じ「英語の語の後ろに続く英字」なので、助詞と区別しない)。空白か記号をはさめば日本語に戻る |
| `\sin`・`kyou\sin` のあと Shift+↓ (1 音確定) をはさんで打ち足す | `\しんx`・`きょう\しんを` | `\siんx`・`きょう\siんを` | 英字とかなが混ざる (査読員が一時的なテストで確かめた。1 音確定のあとの `n` が `ん` になるのは base の `Japan` でも同じ)。まれな操作なので直さない |
| `\tiems`・`\alhpa`・`\sinx`・`\fra`・`\be`・`\beg`・`\sinn`・`\nn`・`\tte` | `\ちえms`・`\あlhぱ`・`\しんx`・`\fら`・`\べ`・`\べg`・`\しん`・`\ん`・`\って` | 打ったまま | 打ち間違い・打ちかけも打ったまま (直さない) |

Space・確定なしの列も同じ向きに変わった。Enter で変わらない入力のうち、Space の結果だけが変わったもの: `\t`・`\w`・`\k`・`\ky`・`\q`・`\xyz`・`a\b`・`a\\b` (base は変換ボックスに残ったまま。変更後は英字の後ろの Space として、空白つきで確定する)。

変わらなかった形 (抜粋): `\alpha`・`\section`・`\begin`・`\LaTeX`・`\Sigma`・`\item kyou`・`\textbf{kyou}` (`\textbf｛きょう｝`)・`\sqrt{2}ha` (`\sqrt｛2｝は`)・`\int_0^1`・`\d+` (`\d＋`)・`C:\Windows\System32`・`\\server\share`・`ritsu\%`・`\`・`\\`・`100\`・`\100`・`\1000desu`・`kyouha\`・`\ kyou`・`\_kyou`・`\{kyou\}`・`\$100`・`\"kyou\"`・`1\2`・`en\`・`.\build.ps1`・`..\src`・`kyou`・`sin`・`konnichiwa`・`a/b`・`./build.sh`・`-sale`・`$HOME`・`@kuraido`。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
- [ ] TextEdit: `\sin` + Enter → `\sin`、`\frac` + Enter → `\frac`、`\to` + Enter → `\to`
- [ ] TextEdit: `kansuu\sin` + Enter → `かんすう\sin` (または漢字 + `\sin`)
- [ ] TextEdit: `\alpha` + Enter → `\alpha` (今までどおり)、`ritsu\%` + Enter → 今までどおり
- [ ] TextEdit: `\item kyou` + Enter → `\item きょう` (または漢字)
- [ ] JIS 配列: `¥` キーで `\` が入る設定 (「"¥" キーで入力する文字」が `\`) で `\sin` → `\sin`。`¥` が入る設定での `¥sin` がどうなるか (Core は `\` だけを見る。**未確認**)
- [ ] JIS 配列: Option + `¥` で `\` を打ったときも同じか
- [ ] ターミナル (zsh)・VS Code: `echo "a\nb"` の `\n` が `\ん` にならない
- [ ] 実機の `NSSpellChecker` が `sin`・`mu`・`frac` をどう見るかに関係なく英字になるか (規則は語の判定の後ろで働くので、関係しないはず。実機は未確認)
- [ ] 損の確認: `\kyou`・`\banzai/` が英字になる。これが困るなら、この要件を取り下げるか、範囲を狭める (人が決める)

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- `\` の無い入力、または `\` の後ろが英字でない入力が 1 つでも変わり、規則の狭め方で戻せない。
- 後ろの記号の幅 (`{ }`・`$`) を変えないと完成条件に届かない (候補 2 の範囲に入るので、人が決める)。

## 記録 (ループが書く)
- 2026-12-09 定期タスクが `docs/voice/2026-12-08.md` の候補 1 から作った (自動承認)。`voice/2026-12-09` のブランチは無かったので、PR がまだ無い最新の `voice/2026-12-08` を対象にした。候補 2 (`$…$`) は PR #66 と重なり人の判断が要る、候補 3 (文書の中の表記) は新しい機能で前後の文字の受け渡し (Swift の経路) と人の判断が要るので選ばなかった。
- 2026-12-09 `CompositionDetector.LettersAfterBackslash` を足した (区間分けの後で、日本語の区間の中の `\` のすぐ後ろの英字だけを英語の区間に分ける。判定の強さ「手動」・かな入力では使わない)。正解表とテストを先に足し、直す 8 行・テスト 4 件が赤になることを確かめてから直した。
- 手戻り 1 回: 最初は区間分けの途中 (`FindSpans`) に規則を入れたが、`\` の後ろが英語の区間になることで後ろの記号が半角に変わり (`\frac{1｝｛2｝`・`\int_0＾1`・`\sqrt{2｝は`)、base で当たっていた形が崩れた。境界例の比較で見つけ、区間分けの後で分ける形に作り直した。
- 2026-12-09 査読 1 周目 (別のエージェント。自分の境界例 170 入力・BackSpace・1 音確定): 止める 0・直す 2・任意 4。直す 1: 受け入れる変化の `\alphawo` が実際の出力 (`\alphaを` のまま) と違う。直す 2: `\sinh`・`\tanh` は表示が `\sinh` なのに確定で h が消える。
- 2026-12-09 直す 2 を確かめる途中で、LaTeX のコマンド 234 語を打つと 19 語が崩れたままだった (`\rightarrow` → `\righたっrow`、`\mathbb` → `\mathっb`、`\displaystyle` → `\displaystyぇ` など。頭が英語の語として区切られる形と、確定の直前の打ち間違いの直し)。規則を「`\` の後ろに続く英字の並び全体」に広げ (`CompositionDetector.InCommand`)、`CompositionText.EnglishMask` でその英字を打ち間違いの直しから外した。テスト 2 件と正解表 4 行を先に足して赤を確かめた。この結果、`\alphawo` は `\alphawo` になり、表の記述のとおりになった (直す 1)。任意の 3 点 (テストの件数・Space で前の日本語がかなのまま確定・1 音確定) は表と記録に反映した。
- 2026-12-09 査読 2 周目 (別のエージェント。465 入力と表の照合 58 入力): 止める 0・直す 0・任意 2 (題の言い方を「後ろに続く英字」にそろえる、区間をまたぐ形 `meeting\sinh` をテストに足す)。どちらも反映した。Core のテスト 1425/1425、回帰ゲート broken 0 / fixed 12 (934/1047 → 946/1047)、境界例の一括比較は違い 0 (1 回目の実装で full 684,122 入力、広げたあとで light 35,862 入力。この入力に `\` は無い)。Mac 実機は未確認。
