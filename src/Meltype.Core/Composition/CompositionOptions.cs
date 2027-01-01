// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Config;
using Meltype.Detection;

namespace Meltype.Composition;

/// <summary>CompositionController の設定と、外の判定器へのつなぎ。</summary>
public sealed class CompositionOptions
{
    /// <summary>打ったそばから漢字に変換して見せるか。</summary>
    public Func<bool> LiveConversion { get; init; } = () => false;

    /// <summary>かな漢字変換のエンジン (Windows の CompositionService が Mozc / Microsoft IME を選ぶのに使う)。</summary>
    public Func<Config.ConversionEngine> Engine { get; init; } = () => Config.ConversionEngine.System;

    /// <summary>
    /// Space で変換したあと、続けて文字を打っても確定せず、打った文字を未変換の文節として末尾に足して編集・変換を続けるか。
    /// 既定は false (今までどおり、確定して新しい入力を始める)。
    /// </summary>
    public Func<bool> ContinueAfterConversion { get; init; } = () => false;

    /// <summary>
    /// Space で変換した直後 (候補をまだ動かしていない間) に打った数字を、候補の番号ではなく数字の入力として扱うか。
    /// 区切りのつもりで押した Space の後の数字 (denwa wa 03-1234、kyou wa 12) が、候補の選択になって消えるのを防ぐ。既定は false (今までどおり)。
    /// </summary>
    public Func<bool> TypeDigitsAfterConversion { get; init; } = () => false;

    /// <summary>
    /// 変換中の Shift+Enter を、確定したうえでキーをアプリに渡す (チャットや Web アプリで 1 回で確定 + 改行) か。
    /// 既定は true。false のときは Enter 単体と同じく確定のみ。変換ボックスが空のときの Shift+Enter は、どちらでも素通し。
    /// </summary>
    public Func<bool> ShiftEnterNewline { get; init; } = () => true;

    /// <summary>
    /// ATOK スタイルのキー操作 (変換中)。← で文節を縮める (区切りを前へ)、→ で文節を伸ばす (区切りをうしろへ)、
    /// ↓ で選んでいる文節までを確定 (部分確定)、Shift+← → で文節を移る、Ctrl+← → で先頭 / 最後の文節へ (MeltypeSession)。
    /// 既定は false (今までどおり ← → で文節を移り、↓ で次の候補、Shift+← → で区切りを変える)。
    /// </summary>
    public Func<bool> TokMode { get; init; } = () => false;

    /// <summary>
    /// 入力中の Tab で、Space と同じく変換を始めるか (本家の「Tab で変換」。issue #219)。もしかして・手動の提案・予測候補が出ているときは今までどおりそちらに使う。
    /// 既定は false (今までどおり、確定して Tab をアプリに渡す)。
    /// </summary>
    public Func<bool> TabConversion { get; init; } = () => false;

    /// <summary>
    /// 入力中に ↓ を押したとき、予測候補があれば予測の選択に入るか (本家 #993 の Mac 版)。
    /// 既定は false (今までどおり Space と同じく変換を始める)。
    /// </summary>
    public Func<bool> DownSelectsPrediction { get; init; } = () => false;

    /// <summary>
    /// 変換中に文節を選んでから BackSpace を押したら、その文節を消して、消した位置から打ち直せるようにするか
    /// (本家 #972 の Mac 版)。前の文節は変換したまま固定し、後ろの文節は変換したまま打ち直した文節の後ろに付ける。
    /// 既定は false (今までどおり、変換を取り消してかなに戻る)。
    /// </summary>
    public Func<bool> DeleteClauseOnBackspace { get; init; } = () => false;

    /// <summary>
    /// 変換中に Tab を押したら、確定せずに次の候補へ移り、候補の一覧を格子状 (5 列) に広げて出すか
    /// (本家 #1016 の Mac 版)。既定は false (今までどおり確定して Tab をアプリに渡す)。
    /// ON のときは View の Grid が true になり、Mac 版が IMKCandidates を格子状のパネルで出す。
    /// </summary>
    public Func<bool> TabGrid { get; init; } = () => false;

    /// <summary>
    /// 今のアプリがコード系 (ターミナル・エディタ。AppProfile.Code) か。コード系の語の頭では、コマンド名 (cd・ls・make) を確定で英字にする (K79)。
    /// 既定は false (一般アプリでは何も変えない。Windows 側は渡さない)。
    /// </summary>
    public Func<bool> CodeApp { get; init; } = () => false;

    /// <summary>
    /// 確定した直後の語を直す Ctrl+' (英字) / Ctrl+J (かな) を、F10 / F6 と同じに読み替えるか (MeltypeSession)。
    /// 既定は false: Ctrl+J はターミナルの改行と重なり、Ctrl は変換ボックスが空ならアプリの操作なので、利用者が選んだときだけ。
    /// </summary>
    public Func<bool> ToggleLastWordCtrlKeys { get; init; } = () => false;

    /// <summary>
    /// 学習を一時停止しているか (要件 164。入力メニューの「学習を一時停止」)。true の間は、確定しても、変換の履歴・英語 / 日本語の学習・
    /// 英訳の記録・登録提案の数・変換エンジンの学習のどれにも残さない (覚えたことを使うのは今までどおり)。
    /// 利用者がはっきり選んだ操作 (ユーザー辞書への登録・変換中の Delete で忘れる・学習データの消去) は止めない。既定は false。
    /// </summary>
    public Func<bool> LearningPaused { get; init; } = () => false;

    /// <summary>英数 (直接入力) 状態か。</summary>
    public Func<bool> DirectMode { get; init; } = () => false;

    /// <summary>
    /// 英数状態で打ち始めた文字がローマ字 (日本語) かを判定する。null なら英数状態では判定しない。
    /// 引数は (打った英字, もう続きが無いか)。
    /// </summary>
    public Func<string, bool, Verdict>? ClassifyDirect { get; init; }

    /// <summary>英数状態での判定結果を知らせる (true: 日本語だったので日本語入力に戻った / false: 英語だった)。</summary>
    public Action<bool>? DirectDecided { get; init; }

    /// <summary>同音異義語などの補助候補。</summary>
    public CandidateDictionary? Candidates { get; init; }

    /// <summary>前後の文字列の手がかりで候補を選ぶ規則 (気温 → 暑い)。</summary>
    public ContextRules? ContextRules { get; init; }

    /// <summary>ユーザーが選び直した変換の記録 (次から最初の候補にする)。</summary>
    public ConversionHistory? History { get; init; }

    /// <summary>変換中の Delete で外した候補 (要件 072)。本体は全セッションに同じものを渡す (プロセスが動いている間だけ共有。保存しない)。null ならこのセッションだけで持つ (テスト用)。</summary>
    internal HiddenConversions? HiddenConversions { get; init; }

    /// <summary>
    /// 読みに対する変換候補の一覧 (Windows の変換候補 API)。時間がかかることがあるので、
    /// 候補を切り替え始めたときだけ呼ぶ。null なら補助辞書の候補だけ。
    /// </summary>
    public Func<string, IReadOnlyList<string>>? MoreCandidates { get; init; }

    /// <summary>
    /// 変換エンジンの 1 番目の答え (読みと、文節) を、別の候補に選び直す (要件 185。Mac の azooKey で、Zenzai が OFF のとき)。
    /// 3 つ目は、読みのすぐ前の文字 (5kg・iPhone。要件 191)。そのままでよければ null。無ければ (Mozc・Windows・テスト) 変換エンジンの順番のまま。
    /// </summary>
    public Func<string, IReadOnlyList<ConversionClause>, string, IReadOnlyList<ConversionClause>?>? Reorder { get; init; }

    /// <summary>読みに対する予測候補 (読み → 続きの語)。変換エンジンの予測 (Mac: azooKey) をつなぐ。null なら出さない。</summary>
    public Func<string, IReadOnlyList<string>>? Predictions { get; init; }

    /// <summary>予測変換を出すか (設定)。</summary>
    public Func<bool> Prediction { get; init; } = () => true;

    /// <summary>予測変換を出し始める読みの文字数 (設定)。</summary>
    public Func<int> PredictionMinLength { get; init; } = () => 2;

    /// <summary>ユーザー辞書への登録提案 (選び直した変換を数える)。null なら数えない。</summary>
    public DictionarySuggestions? Suggestions { get; init; }

    /// <summary>登録提案をするか (設定)。</summary>
    public Func<bool> DictionarySuggest { get; init; } = () => true;

    /// <summary>登録を提案するまでの確定回数 (設定)。</summary>
    public Func<int> DictionarySuggestThreshold { get; init; } = () => 3;

    /// <summary>英訳の候補 (複雑な → complex)。null なら出さない。</summary>
    public TranslationDictionary? Translations { get; init; }

    /// <summary>今の時刻 (いま・なう → 17:22、きょう → 2026年10月9日 の候補に使う。テストで差し替える)。</summary>
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    /// <summary>英訳の候補を出すか (設定)。</summary>
    public Func<bool> TranslationCandidates { get; init; } = () => true;

    /// <summary>計算式 (1+2*3) を変換したときに、計算した結果と「式=結果」を候補に出すか (設定。本家 #796)。</summary>
    public Func<bool> CalculatorCandidates { get; init; } = () => false;

    /// <summary>子音だけの略入力 (ast → 明日) を候補に出すか (設定。本家 #795)。</summary>
    public Func<bool> ConsonantAbbreviations { get; init; } = () => false;

    /// <summary>英語 / 日本語の学習を、直前の文脈 (英語の後か日本語の後か) ごとに分けるか (設定。本家 #800)。</summary>
    public Func<bool> ContextualLearning { get; init; } = () => false;

    /// <summary>1 文字のかなの後ろの w を笑いにするか (設定。本家 #799)。</summary>
    public Func<bool> LaughterAfterKana { get; init; } = () => false;

    /// <summary>
    /// 変換エンジンに、文をまたいだ前の日本語 (最大 20 文字・最後の改行まで) を文脈として渡すか (要件 017)。
    /// Zenzai (ニューラル変換) が使えるときだけ ON にする。OFF は今までどおり、同じ文の最大 10 文字。
    /// </summary>
    public Func<bool> WideConversionContext { get; init; } = () => false;

    /// <summary>クリップボードの文字を変換候補に出すか (設定。本家 #807)。</summary>
    public Func<bool> ClipboardCandidates { get; init; } = () => false;

    /// <summary>予測候補を選んでいる間の Delete で、その語を学習から消す (azooKey の予測も消す。本家 #788)。</summary>
    public Action<string>? ForgetPrediction { get; init; }

    /// <summary>
    /// 変換中に文節の候補を選んでいる間の Delete で、その「読み → 候補の文字」を学習から消す (azooKey の学習も消す。要件 031)。
    /// 引数は (文節の読み, 今表示している候補の文字)。履歴 (History) は Core が自分で消すので、変換エンジン側の学習だけを消す関数を渡す。
    /// </summary>
    public Action<string, string>? ForgetConversion { get; init; }

    /// <summary>候補の日本語の意味 (ウィクショナリー)。null なら英訳だけ。</summary>
    public MeaningDictionary? Meanings { get; init; }

    /// <summary>変換中の候補の意味 (選んでいる候補の Meaning と、候補ごとの Meanings) を変換ボックスに渡すか (設定)。</summary>
    public Func<bool> CandidateMeanings { get; init; } = () => true;

    /// <summary>選んだ英訳の記録 (普通の変換の学習より弱く効かせる)。</summary>
    public TranslationHistory? TranslationHistory { get; init; }

    /// <summary>英語とも日本語とも読める語を、次の語の文脈に合わせて確定し直すか。</summary>
    public Func<bool> AutoCorrect { get; init; } = () => true;

    /// <summary>ユーザー辞書 (変換エンジンより先に使う)。</summary>
    public UserDictionary? UserDictionary { get; init; }

    /// <summary>英語か日本語かの自動判定の強さ。</summary>
    public Func<DetectionLevel> Level { get; init; } = () => DetectionLevel.Balanced;

    /// <summary>かな入力 (JIS) か。</summary>
    public Func<bool> KanaInput { get; init; } = () => false;

    /// <summary>よくある書き間違い (ブレスレッド → ブレスレット) の辞書。「もしかして」に使う。null なら出さない。</summary>
    public MisspellingDictionary? Misspellings { get; init; }

    /// <summary>ローマ字の打ち間違いを直すもの (onegaishimsu → お願いします)。null なら直さない。</summary>
    public RomajiTypoCorrector? RomajiTypos { get; init; }

    /// <summary>ローマ字の打ち間違いを直すか (設定)。</summary>
    public Func<bool> CorrectTypos { get; init; } = () => true;

    /// <summary>日本語の中で打った , . の句読点の表記 (設定)。</summary>
    public Func<PunctuationStyle> Punctuation { get; init; } = () => PunctuationStyle.Japanese;

    /// <summary>! ? ~ などの記号を全角にするか (設定)。</summary>
    public Func<bool> FullWidthSymbols { get; init; } = () => true;

    /// <summary>記号の幅をまとめて決める設定 (要件 069)。Auto なら記号ごとの設定に従う。</summary>
    public Func<SymbolWidthStyle> SymbolWidth { get; init; } = () => SymbolWidthStyle.Auto;

    /// <summary>日本語の中で打った ( ) の幅 (設定)。</summary>
    public Func<ParenthesisWidth> Parentheses { get; init; } = () => ParenthesisWidth.HalfWidth;

    /// <summary>日本語の中で打った { } の幅 (設定)。</summary>
    public Func<BraceWidth> Braces { get; init; } = () => BraceWidth.FullWidth;

    /// <summary>z + 記号 (/ . , - [ ]) を ・ … ‥ ～ 『 』 にするか (設定、本家 #1008)。OFF なら打ったまま。既定は ON。</summary>
    public Func<bool> ZSymbolConversion { get; init; } = () => true;

    /// <summary>日本語を確定した直後に打った / を中黒 (・) にするか (設定、本家 #990)。既定は OFF (今までの挙動)。</summary>
    public Func<bool> SlashAsNakaguro { get; init; } = () => false;

    /// <summary>
    /// 英語で確定して空白を入れた直後に Space をもう一度押したら、空白を取って直前の語だけを日本語として読み直し、変換候補を開くか
    /// (設定、本家 #1029 の「Space 2 回で日本語に」。man␣␣ → まん → 万)。既定は OFF (今までは 2 回目の Space はそのまま空白になる)。
    /// </summary>
    public Func<bool> DoubleSpaceToJapanese { get; init; } = () => false;

    /// <summary>
    /// 入力中の Esc を、全部消す代わりに一段ずつ戻すか (設定、本家 #676)。漢字 → ひらがな → 打ったローマ字 → 消す。見た目が変わらない段は飛ばす。
    /// 戻した語は日本語 / 英語の判定として覚えない。既定は OFF (今までは Esc 1 回で全部消す)。
    /// </summary>
    public Func<bool> EscStepsBack { get; init; } = () => false;
    /// <summary>
    /// Enter で確定するとき、打ち間違いの自動修正をせず、変換ボックスに見えているとおりに確定するか (設定、本家 #677)。
    /// 既定は OFF (今までは Enter の確定の直前に打ち間違いを直す)。Space で変換するときの直しは設定に関係なく今までどおり。
    /// </summary>
    public Func<bool> EnterCommitsAsShown { get; init; } = () => false;
    /// <summary>
    /// 入力中の F9 / F10 の 1 回目は常に打ったままの英字にして、続けて押すと すべて大文字 → 先頭だけ大文字 → 打ったまま と切り替えるか
    /// (設定、本家 #515)。既定は OFF (今までは何回押しても打ったまま)。
    /// </summary>
    public Func<bool> AlphanumericKeyStartsAsTyped { get; init; } = () => false;

    /// <summary>すべて小文字で打った英語の固有名詞を正しい大文字・小文字に自動で整えるか (設定、要件 162)。既定は OFF。</summary>
    public Func<bool> ProperNounAutoCase { get; init; } = () => false;

    /// <summary>確定するときに、日本語と英単語の間に半角スペースを入れるか (設定)。</summary>
    public Func<bool> SpaceAroundEnglish { get; init; } = () => false;

    /// <summary>ユーザーが英字 / かなに直した語の学習。</summary>
    public LanguageMemory? Languages { get; init; }

    /// <summary>入力欄に入ったときなどに、入力モード (あ / A) をカーソルの近くに出すか。</summary>
    public Func<bool> ModeIndicator { get; init; } = () => false;

    /// <summary>変換ボックスを出す位置 (入力位置に重ねる / カーソルの下)。</summary>
    public Func<Config.CompositionPlacement> Placement { get; init; } = () => Config.CompositionPlacement.Overlay;

    /// <summary>変換ボックスの文字の大きさ。</summary>
    public Func<Config.CompositionSize> Size { get; init; } = () => Config.CompositionSize.Auto;

    /// <summary>入力欄に入った (フォーカスが入った) ときにも入力モードを出すか。false なら 半角/全角 を押したときだけ。</summary>
    public Func<bool> ModeIndicatorOnFocus { get; init; } = () => true;
}
