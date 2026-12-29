// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using System.Text.RegularExpressions;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Composition;

/// <summary>
/// 変換ボックスに表示する内容。変換中は文節ごとの文字列 (Clauses) と選択中の文節、その文節の候補を持つ。
/// </summary>
public sealed record CompositionView(
    string Text,
    IReadOnlyList<string> Candidates,
    int SelectedIndex,
    bool Converting,
    string Hint,
    IReadOnlyList<string>? Clauses = null,
    int SelectedClause = -1,
    IReadOnlyList<string?>? Notes = null,
    string? Meaning = null,
    string? Suggestion = null,
    IReadOnlyList<string>? Predictions = null,
    int SelectedPrediction = -1,
    bool Grid = false,
    /// <summary>
    /// 変換ボックスの中で文字を打つ位置 (Text の先頭からの文字数)。-1 なら末尾 (今までどおり)。
    /// 文節を消して打ち直すとき (本家 #972) に、消した文節の位置を指す。ホストが対応していなければ末尾のまま。
    /// </summary>
    int Caret = -1,
    /// <summary>
    /// 打っていた読み (ひらがな。クイック語句登録 (要件 067) がダイアログの読みの既定値に使う)。変換中は文節の読みをつないだもの、変換前は打った読み。
    /// 打ち終えた単位だけで、末尾の入力途中の子音 (おうt の t) は含めない。後ろに残した文節 (打ち直し) の読みも含む。取れなければ null (JSON には書かない)。
    /// </summary>
    string? Reading = null);

/// <summary>CompositionController が外界とやり取りする口。テストでは偽物に差し替える。</summary>
public interface ICompositionHost
{
    /// <summary>確定した文字列を、フォーカスのあるテキストボックスへ入力する。</summary>
    void CommitText(string text);

    /// <summary>握りつぶしていた打鍵を、そのままアプリへ送り直す。</summary>
    void Replay(KeyEvent e);

    /// <summary>キャレットの前の文字を count 文字消す (確定し直すとき)。</summary>
    void DeleteBackward(int count);

    /// <summary>
    /// DeleteBackward に、消すはずの文字列 (expected) を添える。入力欄の範囲が不正確なアプリ (Google ドキュメントなど) で、
    /// 消す前に中身を確かめられるホスト用。既定は expected を無視する (Windows 版はこれまでどおり)。
    /// </summary>
    void DeleteBackward(int count, string expected) => DeleteBackward(count);

    void Replay(MouseButtonEvent e);

    /// <summary>その打鍵で入力される文字 (記号・数字を含む)。文字を生まないキーなら null。</summary>
    char? CharFromKey(KeyEvent e, bool shift);

    /// <summary>今 Shift キーが押されているか (かな入力の小書き文字・句読点の判定に使う)。</summary>
    bool IsShiftDown() => false;

    /// <summary>クリップボードの文字 (設定「クリップボードの文字を候補に出す」が ON のときだけ読む)。読めなければ null。</summary>
    string? ClipboardText => null;

    /// <summary>
    /// 入力欄のキャレットの前後の文字列 (確定済みの文字) を取りに行く。結果は後から UI スレッドで callback(前, 後ろ) に渡す。
    /// 取れなければ null を渡す。
    /// </summary>
    void RequestSurroundingText(Action<string?, string?> callback);

    void Show(CompositionView view);

    void Hide();
}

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

    /// <summary>変換中に選んでいる候補の意味 (英訳) を変換ボックスに渡すか (設定)。</summary>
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

/// <summary>
/// Meltype キーボードの本体。変換ボックス (未確定文字列) を持ち、
///   文字キー → ボックスに追加 (日本語ならかな、英単語なら英字で自動表示)
///   Space   → 文節に区切って漢字変換 (英単語で終わっているときは確定して空白)
///   Shift+Space → 英単語と判定した語も、ローマ字として読んで変換 (go → 語)
///   ←→      → 文節を選ぶ (変換前に押しても文節の選択に入る) / Space・↓↑ でその文節の候補 / Shift+←→ で区切りを変える
///   Shift+↓   → 入力中: 先頭の 1 音だけ確定 (ATOK の 1 音確定。ATOK スタイルのキー操作 (TokMode) が ON のとき)
///   Enter   → 確定してテキストボックスへ入力
///   BackSpace / Esc → 1 音削除 / 変換取り消し・入力取り消し
///   F6 / F7 / F8 / F9 / F10, 半角/全角 → ひらがな / カタカナ / 全角英数 / 半角英数 / 日本語⇔英字
///   その他のキー・クリック → 確定してからそのキーやクリックを通す
/// 英数状態でも、打ち始めの数文字でローマ字 (日本語) かを判定し (打鍵は待たせずに送る)、日本語なら送った分を消して日本語入力に戻し、変換ボックスに入れる。
/// UI スレッドだけで動く。フックからは CaptureGate 経由で入力が順番どおり届く。
/// </summary>
public sealed partial class CompositionController
{
    /// <summary>
    /// ライブ変換は 4 文字以上のかなだけ。短い断片は変換エンジンが的外れな漢字を返しやすい
    /// (きょ → 居, きょう → 喬) ので、打っている途中はかなのまま見せる。短い語は Space で変換する。
    /// </summary>
    private const int LiveConversionMinLength = 4;

    /// <summary>英数状態の判定で、この時間打鍵が無ければ英語とみなして判定をやめる。</summary>
    private const long DirectHoldIdleMs = 700;

    /// <summary>自分が確定してから、この時間内はアプリ側のテキストがまだ更新されていないかもしれないので自分の記録を優先する。</summary>
    private const long OwnCommitTrustMs = 1500;

    private readonly CaptureGate _gate;
    private readonly CompositionText _text;
    private readonly CompositionDetector _detector;
    private readonly IKanjiConverter _converter;
    private readonly ICompositionHost _host;
    private readonly CompositionOptions _options;
    private readonly Dictionary<string, string> _conversionCache = new(StringComparer.Ordinal);
    // ライブ変換の結果: 表示する文字列と、その元の文節 (ライブ変換の表示のまま Enter で確定したときの回数の記録に使う)
    private readonly Dictionary<string, (string Text, List<Clause> Clauses)> _liveCache = new(StringComparer.Ordinal);
    // 確定の最中だけ、ライブ変換で作った文節をここに集める (null なら集めない)
    private List<Clause>? _liveClauseSink;
    // 変換エンジンの学習が終わるたびに進む (学習は裏のスレッドで走るので、終わったあとに変換結果のキャッシュを捨てるための目印)
    private int _learnGeneration;
    private int _cacheGeneration;

    /// <summary>学習が終わっていれば、変換結果のキャッシュを捨てる (学習の前の結果を使い続けないため)。</summary>
    private void DropCachesIfLearned()
    {
        var generation = Volatile.Read(ref _learnGeneration);
        if (generation == _cacheGeneration) return;
        _conversionCache.Clear();
        _liveCache.Clear();
        _cacheGeneration = generation;
    }
    private readonly HashSet<int> _swallowedShift = [];
    private readonly HashSet<int> _replayedDown = [];
    private readonly HashSet<int> _capturedDown = [];
    private List<Clause> _clauses = [];
    private int _selectedClause;
    // 変換中に ← → などで文節の選択を動かしたか (本家 #972: 動かしてから BackSpace を押したら、選んだ文節を消す)。
    // 動かしていない (変換を始めた直後の) BackSpace は、今までどおり未変換の文節の変換を取り消す。
    private bool _clauseMoved;
    private bool _converting;
    // 変換後も続けて入力 (ContinueAfterConversion): _clauses の先頭 _headCount 個は、選んだ候補のまま固定した文節。
    // 続けて打った文字は、固定した文節とは別の _text (未変換の文節) に入る。0 なら今までどおり。
    // 変換していない間 (_converting == false) の _clauses は、固定した文節だけ。
    private int _headCount;
    private List<CompositionUnit> _fixedUnits = [];
    // 設定「変換中の BackSpace で選んだ文節を消す」(本家 #972): 消した文節より後ろの文節 (変換した文字と読み)。
    // 変換ボックスはキャレットを 1 つ (末尾) しか持てないので、後ろの文節は表示に出すが文節の選択には入れず、
    // 打ち直した文節の後ろに付けて確定する (消した文節の位置で打ち直せる)。null なら今までどおり。
    private List<(string Text, string Reading, bool IsEnglish)>? _retypeSuffix;
    // 固定する前の、_text の前の文字の英語/日本語の手がかり (読みに戻すときに戻す)。
    private bool? _basePrecedingEnglish;
    private bool _basePrecedingSentence;
    private string? _basePrecedingTail;
    // 予測変換: 候補の一覧と、Tab で候補に入っているか・選んでいる位置。
    private bool _predicting;
    private int _predictionIndex;
    private List<string> _predictions = [];
    // 予測の Delete で消した語。変換エンジン (azooKey) は辞書の語を忘れないので、同じ読みを引き直しても
    // 一覧に戻ってくる。ユーザー辞書・専門用語集は消さない方針なので、エンジンと履歴の予測だけを除く。
    // IME のセッション中だけ覚える (再起動すると辞書の予測は戻る)。
    private readonly HashSet<string> _forgottenPredictions = [];
    // 変換中の Delete で候補から外した (読み, 文字) (要件 072)。予測の _forgottenPredictions とは別の集合。共有の HiddenConversions (プロセスが動いている間だけ。入力セッションをまたぐ。保存しない) に持つ。
    private readonly HiddenConversions _ownHiddenConversions = new();
    private HiddenConversions _hiddenConversions => _options.HiddenConversions ?? _ownHiddenConversions;
    /// <summary>この入力でクリップボードから出した候補 (1 つ)。選んで確定しても学習しないために使う。</summary>
    private string? _clipboardCandidate;
    private bool? _lastCommitEnglish;
    /// <summary>入力を始めたとき、キャレットが行頭 (改行の直後・文書の先頭) か。数字だけの Space の判断にだけ使う (要件 087)。</summary>
    private bool _atLineStart;
    private string? _lastCommitText;
    private string? _precedingText;
    private string? _followingText;
    private long _lastCommitTime = long.MinValue / 2;
    private int _compositionId;

    // 英数状態で判定中の語。打鍵はすぐアプリに送り (待たせない)、ローマ字と分かったら消して変換ボックスに入れ直す。
    private readonly StringBuilder _heldLetters = new();
    private int _heldSent;
    private long _heldLastKeyTime;

    /// <summary>変換中の文節。英語の区間も 1 つの文節として扱う (候補は英字/全角英字)。</summary>
    private sealed class Clause(string reading, bool isEnglish, List<string> candidates)
    {
        public string Reading { get; set; } = reading;
        public bool IsEnglish { get; } = isEnglish;
        public List<string> Candidates { get; set; } = candidates;
        public int Index { get; set; }
        public string Text => Candidates[Index];

        /// <summary>ユーザーが候補を選び直したか (確定時に学習する)。</summary>
        public bool Changed { get; set; }

        /// <summary>Windows の変換候補 API の候補を足したか。</summary>
        public bool Expanded { get; set; }

        /// <summary>
        /// 登録語の文節で、変換エンジンの元の区切りでは、この語 + 後ろの付属語が 1 文節だった (しゅうさん → 集散) とき、その文節の読みと変換 (要件 044)。
        /// 候補の 2 番目にその変換を置き、選ぶと文節がその読みに戻る (<see cref="CompositionController.TakeLongerReading"/>)。
        /// </summary>
        public (string Reading, string Text)? Longer { get; set; }

        /// <summary>
        /// 「2 番目に出す」決まりで足した候補を、前に並べる順に (要件 134): 計算の記号 (1たす1 → 1+1)、2 回以上選んだ英訳、英字の後ろの数字の覚えた変換 (要件 141)。
        /// <see cref="CompositionController.Expand"/> が、変換エンジンの一覧の後ろに回さないために使う。読みから候補を作り直すときは捨てる。null は「なし」。
        /// </summary>
        public List<string>? Raised { get; set; }

        /// <summary>覚えた変換・文脈の規則などで 1 番目を替える (<see cref="CompositionController.Prefer"/>) 前の、1 番目の候補。替えていなければ null。</summary>
        public string? BeforePreferred { get; set; }

        /// <summary>英語の区間のすぐ後ろから始まる文節か (file1 の 1)。変換したときに決める。伸ばしても縮めても左の端は動かないので、確定まで変わらない (要件 141)。</summary>
        public bool AfterEnglish { get; set; }

        /// <summary>英語の区間のすぐ後ろの、数字だけの文節か。覚えた変換 (1 → ①) を 1 番目にせず (<see cref="CompositionController.KeepDigitsAfterEnglish"/>)、選び直しても覚えない・忘れない (要件 141)。</summary>
        public bool IsDigitsAfterEnglish => AfterEnglish && Reading.All(char.IsAsciiDigit);

        /// <summary>この文節の読みを打ったときの英字 (あぴ → api)。分からなければ null。</summary>
        public string? Raw { get; set; }

        /// <summary>この文節の候補に、クリップボードから出した文字があればその文字。選んで確定しても学習しない。</summary>
        public string? ClipboardText { get; set; }

        /// <summary>
        /// この文節の候補のうち、日付・時刻の分岐 (TimeCandidates) が作って足した文字列 (要件 074)。選んで確定しても学習しない。
        /// 文字の形ではなく完全一致で見る (通常語の「曜日」「日付」や、元号の年 (れいわ8ねん → 2026年) の学習を止めないため)。
        /// 読みや候補を作り直すときは作り直す。null は「なし」。
        /// </summary>
        public HashSet<string>? DateTimeTexts { get; set; }

        /// <summary>候補のうち英訳 (複雑な → complex) のもの。</summary>
        public HashSet<string> Translations { get; } = new(StringComparer.Ordinal);
    }

    public CompositionController(CaptureGate gate, CompositionDetector detector, IKanjiConverter converter, ICompositionHost host, CompositionOptions? options = null)
    {
        _gate = gate;
        _text = new CompositionText(detector);
        _detector = detector;
        _converter = converter;
        _host = host;
        _options = options ?? new CompositionOptions();
        _text.CodeApp = () => _options.CodeApp();
        _text.EndsWithPlainArgument = EndsWithPlainArgument;
        _text.Level = () => _options.Level();
        _text.TypoCorrector = _options.RomajiTypos;
        // よく使う日本語の読み (kyouha = 今日は) は、一度英字にして確定しただけでは英語として覚えない。
        if (_options.Languages is { } languages && _options.RomajiTypos is { } typos) languages.IsCommonJapanese ??= typos.IsCommonJapanese;
        if (_options.Languages is { } memory) memory.IsReadableRomaji ??= word => detector.Romaji.AnalyzeFragment(word) is { IsValid: true, Partial: "" };
        if (_options.RomajiTypos is { } lexicon) detector.IsCommonJapanese ??= lexicon.IsCommonJapanese;
        _text.CorrectTypos = () => _options.CorrectTypos();
        _text.Punctuation = () => _options.Punctuation();
        _text.FullWidthSymbols = () => _options.FullWidthSymbols();
        _text.SymbolWidth = () => _options.SymbolWidth();
        _text.Parentheses = () => _options.Parentheses();
        _text.Braces = () => _options.Braces();
        _text.ZSymbolConversion = () => _options.ZSymbolConversion();
        _text.SlashAsNakaguro = () => _options.SlashAsNakaguro();
        _text.ProperNounAutoCase = () => _options.ProperNounAutoCase();
        _text.QuoteContext = () => PrecedingForConversion;
        _text.TrailingContext = () => SuffixText;
    }

    /// <summary>変換ボックスに入力中か、英数状態で打ち始めの語を判定中か。</summary>
    /// <summary>今の変換ボックスの、確定する前 (Enter の前) の自動の区間分け (「判定を調べる」の答えと突き合わせるテスト用)。</summary>
    internal IReadOnlyList<CompositionSegment> AutomaticSegments() => _text.Segments(final: true);

    public bool IsComposing => !_text.IsEmpty || _heldLetters.Length > 0 || _headCount > 0;

    /// <summary>直近に確定した文字列 (テスト・ログ用)。</summary>
    public event Action<string>? Committed;

    /// <summary>変換中の文節があるか。</summary>
    internal bool IsConverting => _converting && _clauses.Count > 0;

    /// <summary>消した文節より後ろの文節の文字 (打ち直しの位置より後ろに付ける)。無ければ空。</summary>
    private string SuffixText => _retypeSuffix is { } suffix ? string.Concat(suffix.Select(s => s.Text)) : "";

    /// <summary>消した文節より後ろの文節の文字の一覧 (変換ボックスの文節の表示用)。</summary>
    private IEnumerable<string> SuffixTexts => _retypeSuffix?.Select(s => s.Text) ?? [];

    /// <summary>打ち直しの後ろに残した文節に日本語があるか (その確定は英語で終わっていない)。</summary>
    private bool SuffixHasJapanese => _retypeSuffix?.Any(s => !s.IsEnglish) == true;

    /// <summary>
    /// 変換中に選んでいる文節を消す (本家 #972)。前の文節は変換したまま固定し、後ろの文節は変換したまま
    /// 打ち直した文節の後ろに付ける。消した文節の読みは捨てる (打ち直す)。
    /// </summary>
    private void DeleteSelectedClause()
    {
        var prefix = _clauses.Take(_selectedClause).ToList();
        var suffix = _clauses.Skip(_selectedClause + 1).Select(c => (c.Text, c.Reading, c.IsEnglish)).ToList();
        // 前の文節が固定済み (_headCount > 0) でも、固定した文節の単位と未変換の文節の単位を
        // まとめて扱う (固定した文節は _fixedUnits にあり、_text には無いため)。
        var units = _fixedUnits.Concat(_text.Units).ToList();
        _text.Clear();
        _text.PrependUnits(units);
        // 前の文節の単位 (打った英字つき) を覚えておく (Esc で変換前の読みに戻すときに使う)。
        var allUnits = _text.Units.ToList();
        _fixedUnits = _text.RemoveLeading(prefix.Select(c => (c.Reading, c.IsEnglish)))
            ? allUnits.Take(allUnits.Count - _text.Units.Count).ToList()
            : [];
        _text.Clear();
        _retypeSuffix = suffix.Count > 0 ? suffix : null;
        _clauses = prefix;
        _headCount = prefix.Count;
        _selectedClause = 0;
        _converting = false;
        _candidatesMoved = false;
        _clauseMoved = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        _tabStartedConversion = false;
        _spaceStartedConversion = false;
        _basePrecedingEnglish = _text.PrecedingEnglish;
        _basePrecedingSentence = _text.PrecedingEnglishSentence;
        _basePrecedingTail = _text.PrecedingTail;
        _text.PrecedingEnglish = LanguageOf(FixedText);
        _text.PrecedingEnglishSentence = IsEnglishSentence(PrecedingForConversion);
        _text.PrecedingTail = FixedText;
        ResetPrediction();
    }

    /// <summary>
    /// ATOK スタイル (TokMode) の Ctrl+← / Ctrl+→: 先頭 / 最後の文節を選ぶ (MeltypeSession が呼ぶ。Ctrl は
    /// ふだん「確定してショートカットへ」なので、変換ボックスの外で受ける)。変換中でなければ何もしない。
    /// </summary>
    internal void SelectEdgeClause(bool last)
    {
        if (!IsConverting) return;
        _candidatesMoved = true;
        var next = last ? _clauses.Count - 1 : 0;
        if (next != _selectedClause) _clauseMoved = true;
        _selectedClause = next;
        UpdateView();
    }

    /// <summary>選んでいる文節を delta だけ動かす (端では止まる)。</summary>
    private void MoveClauseBy(int delta)
    {
        var next = Math.Clamp(_selectedClause + delta, 0, _clauses.Count - 1);
        if (next == _selectedClause) return;
        _selectedClause = next;
        _clauseMoved = true;
    }

    /// <summary>
    /// ATOK スタイル (TokMode) の ↓ (部分確定): 先頭から選んでいる文節までを確定し、残りの文節は変換中のまま残して先頭を選ぶ。
    /// 最後の文節を選んでいれば、全部を確定する (Enter と同じ)。
    /// 変換後も続けて入力 (固定した文節) ・選んだ文の再変換の途中は、残す読みの扱いが合わないので、全部を確定する。
    /// </summary>
    /// <summary>括弧の外に英字があるか。`Japanese(nihongo)` は true、`(nihongo)` は false。</summary>
    private static bool HasAsciiLetterOutsideBrackets(string raw)
    {
        var depth = 0;
        var sawBracket = false;
        var asciiOutside = false;
        foreach (var c in raw)
        {
            if (c is '(' or '[' or '{') { depth++; sawBracket = true; }
            else if (c is ')' or ']' or '}') { if (depth > 0) depth--; }
            else if (depth == 0 && char.IsAsciiLetter(c)) asciiOutside = true;
        }
        // 対になった括弧があり、括弧の外に英字があるときだけ。`what to do)` のような単独の閉じ括弧は対象外。
        return sawBracket && depth == 0 && asciiOutside;
    }

    private void CommitThroughSelectedClause()
    {
        var count = _selectedClause + 1;
        if (count >= _clauses.Count || _headCount > 0 || _reconvertRomaji || _reconvertOriginal is not null)
        {
            Commit();
            return;
        }
        var committed = _clauses.Take(count).ToList();
        var rest = _clauses.Skip(count).ToList();
        var text = string.Concat(committed.Select(c => c.Text));
        // 確定する文節だけを学習する (Learn は _clauses を見る)
        _clauses = committed;
        Learn();
        // 残りの読み: 打った単位 (打った英字つき) をそのまま残せればそうする (F10 で打ったままの英字に戻せる)。合わなければ読みだけ。
        if (!_text.RemoveLeading(committed.Select(c => (c.Reading, c.IsEnglish))))
        {
            var mode = _text.Mode;
            _text.SetKana(string.Concat(rest.Select(c => c.Reading)));
            _text.Mode = mode;
        }
        var english = committed.All(c => c.IsEnglish);
        CommitPart(text, english);
        _clauses = rest;
        _selectedClause = 0;
        _converting = true;
        _candidatesMoved = false;
        // 確定した分は、残りの変換と学習の文脈 (キャレットの前) になる
        _precedingText = (_precedingText ?? "") + text;
        _text.PrecedingEnglish = english;
        _text.PrecedingTail = _precedingText;
    }

    /// <summary>
    /// 変換中の一部だけを確定して入力する (部分確定)。変換ボックスの中身は呼び出し側が残す。
    /// 確定し直し (英語とも日本語とも読める語) の対象にはしない。
    /// </summary>
    private void CommitPart(string text, bool english)
    {
        _spaceStartedConversion = false;
        ClearCorrectable();
        _lastWord = null;
        if (text.Length == 0) return;
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, null);
        _typedSpaceCommitted = false;
        _lastCommitEnglish = english;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>キューにたまった入力をすべて処理する。UI スレッドで呼ぶ。</summary>
    public void Pump()
    {
        while (true)
        {
            while (_gate.TryDequeue(out var input))
            {
                if (input.Key is { } key) HandleKey(key);
                else if (input.Mouse is { } mouse) HandleMouse(mouse);
            }
            UpdateView();
            if (IsComposing) return;
            if (_gate.TryRelease())
            {
                // 以降のキーアップはフックを素通りしてアプリに直接届くので、追跡をやめる。
                _swallowedShift.Clear();
                _replayedDown.Clear();
                _capturedDown.Clear();
                return;
            }
            // 解放しようとした間に新しい入力が届いた。続けて処理する。
        }
    }

    /// <summary>定期的に呼ぶ。英数状態で判定中の語が、無入力のまま一定時間たったら英語とみなす。</summary>
    public void Tick(long nowMs)
    {
        if (_heldLetters.Length == 0 || nowMs - _heldLastKeyTime < DirectHoldIdleMs) return;
        DecideHeld(final: true);
        Pump();
    }

    /// <summary>
    /// 縦の候補一覧 (Mac の IMKCandidates) で、いま 1 行目に見えている候補の位置 (0 始まり) を受け取る (要件 119)。
    /// 一覧を PageDown・矢印で動かすと、IMKCandidates は見えている行に 1〜9 を振り直すので、数字キーはここから数える。
    /// 一覧を描くのは Swift なので、Swift が一覧を読み直す・動かすたびに知らせる。負の値は 0 として扱う。
    /// </summary>
    public void SetCandidateListTop(int top) => _candidateListTop = Math.Max(0, top);

    /// <summary>変換中の文節の候補を番号で選ぶ (Mac の候補ウィンドウをクリックしたときなど)。</summary>
    public void SelectCandidate(int index)
    {
        if (!_converting || _clauses.Count == 0) return;
        var clause = _clauses[_selectedClause];
        if (index < 0 || index >= clause.Candidates.Count) return;
        clause.Index = index;
        clause.Changed = true;
        TakeLongerReading(clause);
        UpdateView();
    }

    /// <summary>予測候補を番号で選んで確定する (Mac の候補ウィンドウをクリックしたとき)。</summary>
    internal void SelectPrediction(int index)
    {
        if (_converting || index < 0 || index >= _predictions.Count) return;
        CommitPrediction(_predictions[index]);
        UpdateView();
    }

    /// <summary>
    /// 確定済みの文字列の読み (ひらがな) から変換ボックスを開き、そのまま変換を始める (再変換)。
    /// 入力中のときや、変換できなかったときは何もせず false。開いたら関所も閉じ、続くキーを変換中として扱う。
    /// </summary>
    internal bool ReconvertKana(string kana, string original)
    {
        if (kana.Length == 0 || IsComposing) return false;
        // 選んだことでキャレットは動いている。直前の語は、あとの F10 / F6 の対象にしない (ReconvertRomaji と同じ)
        _lastWord = null;
        BeginComposition();
        _precedingUnknown = true;
        _reconvertOriginal = original;
        _text.SetKana(kana);
        StartConversion();
        if (!_converting)
        {
            _text.Clear();
            _reconvertOriginal = null;
            return false;
        }
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// ローマ字のまま入った文か (英字を含み、半角の英数字・記号・空白だけ)。
    /// 本家 #332 (CompositionController.IsRomajiText) を取り込んだ。途中に改行・タブ・全角の文字を含むものは、今までの再変換に任せる。
    /// 選択の前後の空白・改行・タブは、<see cref="TrimLineEdges"/> で先に切り離してから渡す (ReconvertRomaji がやる)。
    /// </summary>
    internal static bool IsRomajiText(string text) =>
        text.Any(char.IsAsciiLetter) && text.All(c => c is >= ' ' and <= '~') && text.Trim().Length > 0;

    /// <summary>
    /// 選択の前後に付いた空白・改行 (\n・\r\n)・タブを切り離す: (前, 本体, 後)。段落を 3 回クリックすると末尾に改行が付き、Windows 系の文書は \r\n、表計算のセルはタブが付く。
    /// 本体の途中の改行・タブは切り離さない (複数行・複数セルの選択は <see cref="IsRomajiText"/> が偽にして、今までどおり候補を出さない)。
    /// 空白と改行・タブ以外 (全角空白・垂直タブ・U+2029 など) は切り離さない: 確信が持てない文字は、今までの判定に任せる。
    /// </summary>
    internal static (string Lead, string Core, string Trail) TrimLineEdges(string text)
    {
        static bool IsEdge(char c) => c is ' ' or '\n' or '\r' or '\t';
        var start = 0;
        while (start < text.Length && IsEdge(text[start])) start++;
        var end = text.Length;
        while (end > start && IsEdge(text[end - 1])) end--;
        return (text[..start], text[start..end], text[end..]);
    }

    /// <summary>
    /// ローマ字のまま入った文 (Meltype が止まっていた・英数のまま打った) を、読みに戻さず Meltype の判定で日本語にして、変換中の候補として見せる (Mac の選択 + Shift+Space)。
    /// 候補は 日本語にした文 → 選んだままの文。Enter で選んだ文字と置き換え、Esc / BackSpace で選んだままに戻す。
    /// 日本語だと言える所が無い (英文・URL・パス・コード。<see cref="IsRomajiEvidence"/>・<see cref="IsParticleAfterEnglish"/>・<see cref="RomajiMinShare"/>) ときは、何もせず false (今までの再変換に任せる)。
    /// 学習はしない (打ち直した文ではないため)。
    /// 本家 #332 の移植 (候補の出し方は本家と同じ。変換は ConvertJapanese にして、ユーザー辞書・学習した変換を使う。本家は日本語だと言える所の判定をしない = 英文の to・on・so も日本語にする)。
    /// </summary>
    internal bool ReconvertRomaji(string text)
    {
        // 前後の改行・タブ (と空白) は本体から切り離して判定・変換し、候補と置き換えにそのまま付け直す (Enter は選んだ範囲全体を置き換えるので、改行を落とさない)
        var (lead, core, trail) = TrimLineEdges(text);
        if (IsComposing || !IsRomajiText(core)) return false;
        var parts = SplitRomajiText(core, out var hasEvidence, out var hasParticle);
        if (!(hasParticle || (hasEvidence && EnoughJapanese(parts))))
        {
            Diagnostics.Log.Info("再変換: 選んだ文字に、日本語にする所がありませんでした。");
            return false;
        }
        // 選んだことでキャレットは動いている。直前に確定した語を、あとで確定し直さない (確定し直すと、選んだ文字ではなく手前の文字を消す)
        ClearCorrectable();
        _lastWord = null;
        BeginComposition();
        // 選んだ文字の前後の空白・改行・タブは、置き換えても残す
        var converted = lead
            // 再変換は、選んだ文字の後ろの文字を右文脈にしない (要件 051 の範囲外。今までどおり)
            + JoinRomajiParts(parts, (kana, afterEnglish) => DigitHyphens(string.Concat(MarkAfterEnglish(WithoutRightContext(true, () => ConvertJapaneseCore(kana, fullCandidates: false)), afterEnglish).Select(c => c.Text))))
            + trail;
        if (converted.Trim().Length == 0 || converted == text)
        {
            _text.Clear();
            return false;
        }
        _reconvertOriginal = text;
        _reconvertRomaji = true;
        _spaceBeforeNext = null;
        _tabStartedConversion = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        foreach (var c in converted) _text.AppendKana(c, c);
        _text.Mode = DisplayMode.Hiragana;
        // 候補を開くだけなので、Expanded にして変換エンジンの追加候補 (読み = 日本語にした文) を引かない
        _clauses = [new Clause(converted, false, [converted, text]) { Expanded = true }];
        _selectedClause = 0;
        _converting = true;
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// 数字のすぐ後ろの長音 ー を、打った - に戻す (10-ji → 10-時、03-1234-5678desu → 03-1234-5678です、3-4nin → 3-4人)。
    /// 長音はかなの母音の後ろにしか意味が無いので、数字の後ろの ー は区切りの - を打ったもの。変換エンジンには今までどおり ー で渡し (読みと変換結果を変えない)、結果だけ直す。
    /// 全角の数字の後ろは全角の －。かなの後ろの長音 (ko-hi-2hai のこーひー) は変えない。
    /// </summary>
    internal static string DigitHyphens(string text)
    {
        if (!text.Contains('ー')) return text;
        var chars = text.ToCharArray();
        for (var i = 1; i < chars.Length; i++)
        {
            if (chars[i] != 'ー') continue;
            if (char.IsAsciiDigit(chars[i - 1])) chars[i] = '-';
            else if (chars[i - 1] is >= '０' and <= '９') chars[i] = '－';
        }
        return new string(chars);
    }

    /// <summary>日本語の区間の英字が、文全体の英字の <see cref="RomajiMinShare"/> 以上か。英文に紛れた 1 語 (Hello, my name is Ryo.) で日本語にしないための下限。</summary>
    private static bool EnoughJapanese(List<RomajiPart> parts)
    {
        var total = parts.Sum(p => p.Letters);
        // 小文字に直した語 (文頭の語) の字数は、日本語の割合に数えない: 数えると、英文の頭が make・run・you のような曖昧な語のとき、割合の下限を越えて英文に候補が出る
        var japanese = parts.Where(p => !p.English && !p.Lowered).Sum(p => p.Letters);
        return total > 0 && japanese >= total * RomajiMinShare;
    }

    /// <summary>日本語の区間の英字が文全体に占める割合の下限 (前後比較で決めた値)。</summary>
    internal const double RomajiMinShare = 0.25;

    /// <summary>ローマ字の文の 1 区間。English は英語 (Text は打ったまま)、でなければ日本語 (Text はかな)。NewWord は、空白で区切った語の先頭か。</summary>
    private readonly record struct RomajiPart(bool English, string Text, bool NewWord, int Letters = 0, bool Lowered = false, bool Literal = false);

    /// <summary>
    /// ローマ字の文を、空白で区切った語ごとに英語 / 日本語に分ける (打ったときと同じ判定。前の語が英語なら、それも手がかりにする)。
    /// hasEvidence は、日本語の区間に「日本語だという証拠」が 1 つでもあるか (<see cref="IsRomajiEvidence"/>)。hasParticle は、英語の語のすぐ後ろ (同じ語の中) に助詞が続くか (<see cref="IsParticleAfterEnglish"/>)。
    /// どちらも無ければ、ローマ字に見える英文を日本語にしてしまわないよう、何もしない。
    /// 記号を含む語 (URL・パス・メール・ファイル名・コマンドの引数・製品名) は、判定にかけず英字のまま残す。
    /// </summary>
    private List<RomajiPart> SplitRomajiText(string text, out bool hasEvidence, out bool hasParticle)
    {
        var parts = new List<RomajiPart>();
        hasEvidence = false;
        hasParticle = false;
        bool? previousEnglish = null;
        var sentenceStart = true;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // 文頭 (と . ! ? の後) の語は、アプリが自動で大文字にしたものかもしれない: 先頭の 1 文字だけ大文字なら、小文字にして判定・変換する (この語自体は日本語の証拠にしない)
            var lowered = sentenceStart && InitialCapitalWord.IsMatch(word);
            sentenceStart = SentenceEnd.IsMatch(word);
            if (IsCodeLikeWord(word))
            {
                parts.Add(new RomajiPart(true, word, true, word.Count(char.IsAsciiLetter)));
                previousEnglish = true;
                continue;
            }
            // 英字を含まず - を含む語 (箇条書きの -、電話番号・日付の 03-1234-5678、空白で区切った -) は、長音 ー にせず前後の空白ごとそのまま残す。
            // 語の中の長音 (ra-men・su-pa-) は英字を含むので、今までどおり。次の語への手がかりは「英語の後ろ」にしない (英文の後ろの - sushi ga suki も日本語として判定する)
            if (word.Contains('-') && !word.Any(char.IsAsciiLetter))
            {
                parts.Add(new RomajiPart(true, word, true, Literal: true));
                previousEnglish = false;
                continue;
            }
            // 前の語が日本語でも「日本語の続き」とはしない (空白で区切って打った語なので、語の途中ではない)。
            // 前までが英文 (英語 2 語以上) という手がかり (PrecedingEnglishSentence) は使わない: pull request no / Visual Studio Code no の no が英語のまま残るため (docs/IMPROVEMENT_PLAN.md の P36 の前後比較)。
            // 使うのは、直前が感動詞 1 語のとき (爆弾にはなれない oh no! の no を の にしない) だけ。
            var typed = new CompositionText(_detector)
            {
                Level = () => _options.Level(),
                TypoCorrector = _options.RomajiTypos,
                CorrectTypos = () => _options.CorrectTypos(),
                Punctuation = () => _options.Punctuation(),
                FullWidthSymbols = () => _options.FullWidthSymbols(),
                SymbolWidth = () => _options.SymbolWidth(),
                Parentheses = () => _options.Parentheses(),
                Braces = () => _options.Braces(),
                ZSymbolConversion = () => _options.ZSymbolConversion(),
                SlashAsNakaguro = () => _options.SlashAsNakaguro(),
                PrecedingEnglish = previousEnglish == true ? true : null,
                PrecedingEnglishSentence = previousEnglish == true && AfterSingleEnglishWord(JoinForJudgment(parts)) && IsEnglishSentence(JoinForJudgment(parts) + " "),
            };
            foreach (var c in lowered ? char.ToLowerInvariant(word[0]) + word[1..] : word) typed.Append(c);
            typed.FixTypos();
            var segments = typed.FinalSegments();
            var first = true;
            CompositionSegment? before = null;
            var lastEnglish = false;
            foreach (var (segment, kana) in segments)
            {
                // 日本語と判定されても、かなに読めた所が 1 つも無い (my の m + y のように、読み切れない英字だけ) 区間は英語として扱う
                var english = segment.IsEnglish || (kana.Any(char.IsAsciiLetter) && kana.All(c => c < 0x80));
                // 小文字に直した語が英語として残るときは、打ったままの大文字に戻す
                var raw = lowered && first && english && segment.Raw.Length > 0 && segment.Raw[0] == char.ToLowerInvariant(word[0]) ? word[0] + segment.Raw[1..] : segment.Raw;
                parts.Add(new RomajiPart(english, english ? raw : kana, first, segment.Raw.Count(char.IsAsciiLetter), lowered));
                first = false;
                if (!lowered)
                {
                    if (IsRomajiEvidence(before, segment, kana)) hasEvidence = true;
                    if (IsParticleAfterEnglish(before, segment)) hasParticle = true;
                }
                before = segment;
                lastEnglish = english;
            }
            previousEnglish = segments.Count > 0 && lastEnglish;
        }
        return parts;
    }

    /// <summary>
    /// 日本語のローマ字だと言える区間か: 前後の数字・文末の記号 (2026nen の 2026、arigatou! の !) を除いた中身が英字だけ (長音の - は可) で 3 文字以上、
    /// かなが 2 つ以上読め (Take|shi の shi、by|F|ri|day の ri のように、英単語の端が 1 音だけ読めたものを除く)、英単語 (to・no・so・do・name …) でもない。
    /// to・on・so のような英文の中の短い語や、a3f9c1d のような英数字の並びだけでは、日本語にしない。
    /// 大文字で始まる語 (Kenji・Tanaka-san) と、敬称だけの語 (san・kun・chan・sama) も証拠にしない: 英文の中の人名は、直後に ! . , ? が付くと「語として確定」して日本語に読めるが、
    /// それだけでは日本語だと言えない (Thanks, Kenji! / Hi Tanaka! / Thanks, Takeshi san!)。文頭の Kyou・Ohayou のような大文字の語は、語ごとの判定で元から英語になるので、この規則で失うものは無い。
    /// </summary>
    private bool IsRomajiEvidence(CompositionSegment? before, CompositionSegment segment, string kana)
    {
        if (segment.IsEnglish || kana.Count(c => c is >= 'ぁ' and <= 'ヿ') < 2) return false;
        // 大文字で始まる英語の語のすぐ後ろ (Naka|mura、Take|shi のように、人名・固有名詞を途中で区切ったもの) や、
        // 数字の入った語 (k8s|kara) のすぐ後ろは、証拠にしない
        if (before is { IsEnglish: true } && (char.IsAsciiLetterUpper(before.Value.Raw[0]) || before.Value.Raw.Any(char.IsAsciiDigit))) return false;
        var core = segment.Raw.Trim("0123456789.,!?~'".ToCharArray());
        if (core.Length > 0 && char.IsAsciiLetterUpper(core[0])) return false;
        if (RomajiHonorifics.Contains(core)) return false;
        return core.Length >= RomajiEvidenceLetters && core.All(c => char.IsAsciiLetter(c) || c == '-') && core.Count(char.IsAsciiLetter) >= RomajiEvidenceLetters
            && !_detector.IsKnownEnglishWord(core);
    }

    /// <summary>先頭の 1 文字だけが大文字の語 (Asita・Kenji,・Tanaka-san。全部大文字の PR や 1 文字の I は含めない)。</summary>
    private static readonly System.Text.RegularExpressions.Regex InitialCapitalWord = new("^[A-Z][a-z]+(-[a-z]+)*[.,!?]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>文の終わりの記号で終わる語。次の語は文頭として扱う。</summary>
    private static readonly System.Text.RegularExpressions.Regex SentenceEnd = new("[.!?]$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>敬称。単独の語 (Takeshi san の san) は、英文の中の人名にも付くので、日本語の証拠にしない (sensei は英単語の表にあるので、元から証拠にならない: 入れても結果が変わらなかった)。</summary>
    private static readonly HashSet<string> RomajiHonorifics = new(StringComparer.Ordinal) { "san", "kun", "chan", "sama" };

    private static readonly HashSet<string> RomajiParticles = new(StringComparer.Ordinal) { "de", "wo", "ha", "ga", "ni", "to", "no", "mo", "wa", "he", "ya", "kara", "made", "yori", "dake", "nado", "desu", "dayo" };

    /// <summary>
    /// 小文字の英語の語のすぐ後ろ (同じ語の中) に続く助詞 (sdk|to、xml|de): 英文の中の別の語にはならない、日本語だと言える形。
    /// 大文字で始まる語は除く (Cly|de、Typ|ha、Ma|nto のような固有名詞・人名 Mako|to は、語の終わりが助詞に見えるだけ)。
    /// 知っている英単語 + made も除く (custom|made): 英文の中の、くっつけた綴りかもしれない (要件 147)。
    /// </summary>
    private bool IsParticleAfterEnglish(CompositionSegment? before, CompositionSegment segment) =>
        before is { IsEnglish: true, Raw.Length: >= 2 } && char.IsAsciiLetterLower(before.Value.Raw[0]) && !before.Value.Raw.Any(char.IsAsciiDigit) &&
        !segment.IsEnglish && RomajiParticles.Contains(segment.Raw) &&
        !(segment.Raw == "made" && _detector.IsKnownEnglishWord(before.Value.Raw));

    /// <summary>
    /// 前の語までの文を、次の語の判定 (感動詞 1 語の後ろか・英文の後ろか) のためにつなぐ。そのまま残した - の語は、今までどおり長音 ー として数える
    /// (半角の - のままだと、- oh no の oh の手前で「日本語より後ろ」の走査が止まらず、感動詞の後ろの no が の になる)。
    /// </summary>
    private static string JoinForJudgment(List<RomajiPart> parts) =>
        JoinRomajiParts(parts.Select(p => p.Literal ? p with { English = false, Text = p.Text.Replace('-', 'ー') } : p).ToList(), (kana, _) => kana);

    /// <summary>文 (ここまでの区間をつないだもの) の最後の日本語より後ろが、英語 1 語だけか (oh、hey)。</summary>
    private static bool AfterSingleEnglishWord(string text)
    {
        var start = text.Length;
        while (start > 0 && text[start - 1] < 0x80) start--;
        return text[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 1;
    }

    /// <summary>ローマ字の再変換で、日本語だと言える区間に必要な英字の数。英文の中の短い語 (to・on・so) だけで日本語にしないための下限。</summary>
    internal const int RomajiEvidenceLetters = 3;

    /// <summary>
    /// URL・パス・メール・ファイル名・コマンドの引数・コード・製品名のように、そのまま英字で残す語か:
    /// 記号 (/ \ : = @ _ < > { } ( ) [ ] | & $ # * ; % ^ ` " +)、先頭の - / .、英数字の間の .、小文字のあとの大文字 (iPhone・azooKey)。
    /// 文末の . , ! ? や、長音の - は含めない。日本語を Shift で区切って打った語 (TanakaMakoto) も、今までどおり何もしない。
    /// </summary>
    private static bool IsCodeLikeWord(string word)
    {
        if (word.Length > 1 && word[0] == '-' && (word[1] == '-' || char.IsAsciiLetterOrDigit(word[1]))) return true;
        if (word.Length > 1 && word[0] == '.' && char.IsAsciiLetterOrDigit(word[1])) return true;
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            if (i > 0 && char.IsAsciiLetterUpper(c) && char.IsAsciiLetterLower(word[i - 1])) return true;
            if (c is '/' or '\\' or ':' or '=' or '@' or '_' or '<' or '>' or '{' or '}' or '(' or ')' or '[' or ']' or '|' or '&' or '$' or '#' or '*' or ';' or '%' or '^' or '`' or '"' or '+') return true;
            if (c == '.' && i > 0 && i < word.Length - 1 && char.IsAsciiLetterOrDigit(word[i - 1]) && char.IsAsciiLetterOrDigit(word[i + 1])) return true;
        }
        return false;
    }

    /// <summary>
    /// SplitRomajiText の結果を 1 つの文にする。日本語の区間は続くものをつなげて convert (かな・英語のすぐ後ろか → 変換結果) にかけ、
    /// 空白で区切って打った語の境目の、英語の前後には空白を残す (asita no meeting de review shimasu → 明日の meeting で review します)。
    /// 空白なしで打った語の中 (kyouhagoogledekensaku) では空白を足さない。
    /// </summary>
    private static string JoinRomajiParts(List<RomajiPart> parts, Func<string, bool, string> convert)
    {
        var output = new StringBuilder();
        var kana = new StringBuilder();
        void FlushKana()
        {
            if (kana.Length > 0) output.Append(convert(kana.ToString(), output.Length > 0 && output[^1] != ' '));
            kana.Clear();
        }
        foreach (var (english, part, newWord, _, _, _) in parts)
        {
            if (english)
            {
                FlushKana();
                if (newWord && output.Length > 0 && output[^1] != ' ') output.Append(' ');
                output.Append(part);
                continue;
            }
            // 英語のあとに空白で区切って続く日本語は、空白を残す (続く日本語どうしは空白なしでつなげる)
            if (kana.Length == 0 && newWord && output.Length > 0 && output[^1] != ' ') output.Append(' ');
            kana.Append(part);
        }
        FlushKana();
        return output.ToString();
    }

    /// <summary>ローマ字の再変換で開いた変換ボックスか (学習しない・Esc / BackSpace でそのまま元に戻す)。</summary>
    private bool _reconvertRomaji;
    // この入力で 1 音確定 (Shift+↓) をしたか。残りは語の途中からなので、確定のときに学習しない。
    private bool _firstSoundCommitted;

    /// <summary>ローマ字の再変換をやめて、選んでいた元の文字を書き戻す (変換ボックスは閉じる)。</summary>
    private void CancelRomajiReconversion()
    {
        _clipboardCandidate = null;
        _text.Clear();
        _converting = false;
        _clauseMoved = false;
        _clauses = [];
        _selectedClause = 0;
        _headCount = 0;
        _fixedUnits = [];
        _retypeSuffix = null;
        _reconvertRomaji = false;
        ResetPrediction();
        if (_reconvertOriginal is { } original)
        {
            _reconvertOriginal = null;
            _host.CommitText(original);
        }
    }

    /// <summary>無効化・フォーカス喪失などで、未確定の内容をそのまま確定する。</summary>
    public void CommitPending()
    {
        FlushPendingLearning();
        if (_heldLetters.Length > 0) ReleaseHeldAsEnglish();
        CommitIfAny();
        // 暗黙の確定は取り消せない (_lastWord を捨てる) ので、この確定の学習もすぐ確定済みにする (要件 073)
        FlushPendingLearning();
        // フォーカス外れ・英数キーなどの暗黙の確定は、確定後の F10 / F6 の対象にしない (打った語を自分で確定したわけではない)
        _lastWord = null;
        UpdateView();
    }

    /// <summary>
    /// 入力先が変わった (別のウィンドウ・パスワード欄・入力欄でない所にフォーカスが移った) とき。未確定の内容を確定せずに捨てる。
    /// 確定すると、移った先 (別のアプリやパスワード欄) に入ってしまうため。捨てたら true。
    /// </summary>
    public bool Abandon(string reason)
    {
        // 英数状態で判定中の語は、もうアプリに送ってあるので判定をやめるだけ。
        ClearHeld();
        if (!IsComposing) return false;
        Diagnostics.Log.Warn($"{reason}ので、変換中の入力を取り消しました (移った先に入らないように)。");
        Reset();
        ClearCorrectable();
        _lastWord = null;
        UpdateView();
        return true;
    }

    /// <summary>例外からの復旧用。未確定の内容と追跡中の状態をすべて捨てる (次の入力で同じ例外を繰り返さないように)。</summary>
    public void Reset()
    {
        _clipboardCandidate = null;
        _text.Clear();
        _reconvertOriginal = null;
        _reconvertRomaji = false;
        _firstSoundCommitted = false;
        _escReverted = false;
        _toggleBox = null;
        _toggleUndo = null;
        _lastWord = null;
        _converting = false;
        _clauseMoved = false;
        _tabStartedConversion = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        _clauses = [];
        _headCount = 0;
        _fixedUnits = [];
        _retypeSuffix = null;
        ClearConversionCaches();
        ResetPrediction();
        ClearHeld();
        _swallowedShift.Clear();
        _replayedDown.Clear();
        _capturedDown.Clear();
    }

    /// <summary>フォーカスが変わったときなど。前の入力欄の文脈を持ち越さない。</summary>
    public void ResetContext()
    {
        _lastCommitEnglish = null;
        _lastCommitText = null;
        _lastCommitTime = long.MinValue / 2;
        ClearCorrectable();
        _lastWord = null;
        _typedSpaceCommitted = false;
        _plainArguments.Clear();
    }

    /// <summary>入力言語が対象外になったとき。判定を止め、未処理のキー・クリックは順番どおりに通す。</summary>
    public void SuspendInput()
    {
        Abandon("入力言語が日本語ではなくなった");
        Reset();
        ResetContext();
        foreach (var input in _gate.Abort())
        {
            if (input.Key is { } key) _host.Replay(key);
            else if (input.Mouse is { } mouse) _host.Replay(mouse);
        }
        _host.Hide();
    }

    private void HandleMouse(MouseButtonEvent e)
    {
        // クリックで別の場所に移る前に、今の位置へ確定しておく。
        CommitPending();
        FlushPendingLearning();
        ClearCorrectable();
        _lastWord = null;
        _host.Replay(e);
    }

    private void HandleKey(KeyEvent e)
    {
        var vk = e.Vk;
        if (e.IsUp)
        {
            _swallowedShift.Remove(vk);
            // 押下をアプリに送ったキー、または押下が関所を閉じる前に通っていたキーは、離したこともアプリに伝える。
            var replayed = _replayedDown.Remove(vk);
            var capturedHere = _capturedDown.Remove(vk);
            if (replayed || !capturedHere) _host.Replay(e);
            return;
        }
        _capturedDown.Add(vk);
        // 前の確定の学習を確定済みにする (キー押下だけ。離しと修飾キーでは呼ばない。要件 073)
        if (!VirtualKeys.IsModifier(vk)) FlushPendingLearning();

        if (_heldLetters.Length > 0)
        {
            if (VirtualKeys.IsLetter(vk) && _swallowedShift.Count == 0 && !VirtualKeys.IsModifier(vk))
            {
                Hold(e);
                return;
            }
            // 母音の後の - は長音 (ro-maji → ろーまじ、de-ta → でーた)。英単語の途中にはまず出てこないので、ローマ字として
            // 読めれば日本語に戻す。英語の接頭辞 (e-mail、co-op) かもしれないときは - も送って判定を続け、- の後ろで決める
            // (e-mail → 英語、e-me-ru → えーめーる)。
            var part = LastHyphenPart();
            if (vk == VirtualKeys.OemMinus && _swallowedShift.Count == 0 && part.Length > 0 &&
                _detector.Romaji.AnalyzeFragment(part) is { IsValid: true, Partial: "" })
            {
                var prefix = !_heldLetters.ToString().Contains('-') && CompositionDetector.IsHyphenPrefix(part);
                _heldLetters.Append('-');
                _heldLastKeyTime = e.TimeMs;
                if (prefix)
                {
                    SendHeld(e);
                    return;
                }
                Diagnostics.Log.Decision($"英数状態でローマ字を検知: {Diagnostics.Log.Text(_heldLetters.ToString())} (母音の後の長音)");
                SwitchHeldToJapanese();
                return;
            }
            // 英字以外のキー・Shift で判定を打ち切り、英語として出してから、そのキーを普通に処理する。
            // キーの値は残さない: FileLog だけ ON (打った文字は記録しない設定) でも、数字・記号の仮想キーコードが並ぶと
            // 英字+数字の列 (パスワードに多い) が読み取れてしまう。分類だけ記録する。
            Diagnostics.Log.Info($"英数状態の判定を打ち切り: {VirtualKeys.DescribeKind(vk)} のキー (Shift {_swallowedShift.Count})");
            ReleaseHeldAsEnglish();
        }

        if (IsShift(vk))
        {
            // 大文字入力や文節の区切り変更のための Shift はアプリに渡さない。ほかのキーと一緒に送り直すときにまとめて送る。
            _swallowedShift.Add(vk);
            return;
        }
        if (VirtualKeys.IsModifier(vk))
        {
            // Ctrl / Alt / Win: ショートカットの前に確定する。
            CommitIfAny();
            ReplayDown(e);
            return;
        }
        if (_replayedDown.Any(IsCommandModifier))
        {
            CommitIfAny();
            ReplayDown(e);
            return;
        }

        if (!IsComposing)
        {
            StartWith(e);
            return;
        }

        // Shift+Enter: 確定したうえで、Enter をアプリに渡す (Web アプリの改行用)。Enter 単体は確定のみ (チャット欄で送信されないように)。
        if (vk == VirtualKeys.Return && (_swallowedShift.Count > 0 || _host.IsShiftDown()) && _options.ShiftEnterNewline())
        {
            if (_predicting) CommitPrediction(_predictions[_predictionIndex]);
            else
            {
                if (!_converting) _text.FixTypos(correct: !_options.EnterCommitsAsShown());
                if (ShowsTypedSpace) CommitTypedSpace();
                else Commit();
            }
            ReplayDown(e);
            return;
        }

        if (_converting && HandleConversionKey(vk)) return;
        if (_predicting && HandlePredictionKey(e)) return;

        switch (vk)
        {
            case VirtualKeys.Return:
                // 設定「Enter は見えているとおりに確定」: 打ち間違いの直しは Space で変換するときだけ (本家 #677)
                _text.FixTypos(correct: !_options.EnterCommitsAsShown());
                _committingByEnter = true;
                try { Commit(); } finally { _committingByEnter = false; }
                return;
            case VirtualKeys.Space when _swallowedShift.Count > 0 || _host.IsShiftDown():
                // Shift+Space: 英語と判定した語でも、ローマ字として読んで変換する (go → 語、camera → かめら)。
                _text.FixTypos();
                _spaceStartedConversion = true;
                StartConversion(preferJapanese: true);
                return;
            case VirtualKeys.Space when _headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepLoneHyphen():
                // 箇条書きの - は長音ではない: 半角の - と空白で確定する (- kyou wa)。
                Commit(suffix: " ", fixEnglish: true);
                return;
            case VirtualKeys.Space when _headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepSymbolsOnly():
                // 記号だけ (# メモ・// memo・> 引用) の後ろの Space は区切り: 半角の記号と空白で確定する (要件 055)。記号の候補 (＃ など) は Shift+Space で変換。
                Commit(suffix: " ", fixEnglish: true);
                return;
            case VirtualKeys.Space:
                _text.FixTypos();
                // 設定「計算式を変換すると結果を候補に出す」: 10/4 のような / を含む式は、
                // 下の「英数字は確定して空白」の経路に流れるため、ここで変換を始める (本家 #796 の Mac 側の補正)。
                if (_options.CalculatorCandidates() && !_text.KanaInput && _text.Mode == DisplayMode.Auto &&
                    !(_text.PrecedingEnglish == true && PrecededByEnglishLetter()) &&
                    Calculator.Evaluate(_text.Raw) is not null)
                {
                    _spaceStartedConversion = true;
                    StartConversion();
                    return;
                }
                // 英文の中の閉じ括弧の直後の Space は区切り。変換を始めて空白を飲まない。
                // 日本語だけの括弧 ((kakko)) では従来どおり Space 変換を残す (査読 C-1)。
                if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.EndsWithClosingBracket && HasAsciiLetterOutsideBrackets(_text.Raw))
                {
                    // 従来の最初の候補は採用するが、変換中のままにはせず、その場で確定して空白を入れる。
                    StartConversion();
                    Commit(suffix: " ", fixEnglish: true);
                    return;
                }
                // 英語と判定した語で終わっているなら、変換ではなく確定して空白を入れる
                // (日本語の部分は、ライブ変換が ON なら漢字にして、OFF なら見えているかなのまま確定)。
                // 数字だけ (1、12) は、前が英文なら確定して空白 (I have 2 cats)。それ以外は変換して ① 一 Ⅰ などの候補を出す。
                // コマンドの後ろの n (rm n log) は、x・file2 と同じく変換の形にする (下の最後の分岐。要件 139)
                if (_text.IsAlphanumericAt(final: true) && !DigitsStartConversion() && !_text.IsLoneNArgument)
                {
                    Commit(suffix: " ", fixEnglish: true);
                }
                // chosen は文節を見ない: 固定した文節を含む確定は CommitText が確定し直しを記録しない。Esc で戻った後の古い文節で誤って真にしない (R45 任意 1)
                // 打ち直しの後ろに残した文節 (本家 #972) も確定に含める (CommitText は _retypeSuffix を捨てるので、ここで足す)。
                // 後ろに日本語があれば、この確定は英語で終わっていない (Commit() と同じ補正。次の数字だけの Space を「英文の後ろ」と誤らない。Q18)
                else if (EndsWithEnglish(final: true) && !_text.IsLoneNArgument)
                {
                    // 字を決めてから、固定した文節を学習する (TakeFixedClauses)。先に学習すると、直前に選んだ変換が効いて、見えていた字と違う字になる (要件 150)
                    var text = FixEnglishTypo(_text.RenderSegments(final: true, _options.LiveConversion() ? CommitBeforeEnglish : null));
                    CommitText(TakeFixedClauses() + text + SuffixText + " ", english: !SuffixHasJapanese, _text.TypedRaw, ChosenByUser(clausesInUse: false), hasEnglish: true, hasJapanese: SuffixHasJapanese || _text.Segments(final: true).Any(s => !s.IsEnglish), SegmentRaws(converting: false));
                }
                else if (_text.Mode == DisplayMode.Auto && _detector.IsEnglishAtWordEnd(_text.Raw, _options.Level()))
                {
                    var word = _options.ProperNounAutoCase()
                        ? ProperNounCase.Apply(_text.Raw, _detector.ProperNouns, PrecedingForConversion, null, SuffixText.Length > 0 ? SuffixText : null)
                        : _text.Raw;
                    CommitText(TakeFixedClauses() + FixEnglishTypo(word) + SuffixText + " ", english: !SuffixHasJapanese, _text.Raw, ChosenByUser(clausesInUse: false), hasEnglish: true, hasJapanese: SuffixHasJapanese);
                }
                else
                {
                    // Space で変換した = 語の後に空白を打とうとした、とも取れる (確定し直して英語にするときに空白を足す)。
                    _spaceStartedConversion = true;
                    StartConversion();
                    _spaceBeforeNext = _text.PlainArgument();
                    // コマンドの後ろの n は、見えている n を 1 番目に出す。ん は次の候補 (Shift+Space・矢印・Tab で始めた変換は、今までどおり ん が 1 番目)
                    if (_text.IsLoneNArgument && _clauses is [var clause]) Prefer(clause, _text.Raw);
                }
                return;
            case VirtualKeys.Back:
                // 打ち直す文字が無い (消した文節の位置に何も打っていない) ときは、変換前の読みに戻す (消した文節は消えたまま)。
                if (_retypeSuffix is not null && _text.IsEmpty)
                {
                    UnfixClauses();
                    return;
                }
                _text.RemoveLast();
                if (_text.IsEmpty) _escReverted = false;
                // 未変換の文節を消し切ったら、前の文節の選択に戻る。
                if (_headCount > 0 && _text.IsEmpty) SelectLastFixedClause();
                // 確定後の F6 で開いた変換ボックスの読みを消し切った: 入力欄から消した語が消えたままにならないよう、Esc と同じく書き戻す (Q19)。
                // 選択の再変換 (F6 の箱ではない) は今までどおり、消し切ったら閉じるだけ (選択した文字は消える)。
                else if (_text.IsEmpty && _toggleBox is not null) RestoreReconvertedOriginal();
                return;
            case VirtualKeys.Escape when _headCount > 0:
                // 固定した文節を、変換前の読みに戻す (その次の Esc は今までどおり入力を取り消す)。
                UnfixClauses();
                return;
            case VirtualKeys.Escape when _options.EscStepsBack() && _reconvertOriginal is null && _toggleBox is null && StepBack():
                ResetPrediction();
                return;
            case VirtualKeys.Escape:
                _text.Clear();
                _escReverted = false;
                ResetPrediction();
                // 再変換した変換ボックスを Esc で取り消したら、置き換えた元の文字を書き戻す (消えないように)。学習・文脈の記録はしない。
                RestoreReconvertedOriginal();
                return;
            case VirtualKeys.Tab when FindMisspelling() is { } typo:
                // もしかして: 書き間違いを直す。
                FixMisspelling(typo);
                return;
            case VirtualKeys.Tab when _text.Suggestion() is not null:
                // 判定の強さが手動: 提案どおり英字にする。
                _text.LevelOverride = DetectionLevel.Balanced;
                return;
            case VirtualKeys.Tab when !_converting && _predictions.Count > 0 && !_text.IsCommandName:
                // 予測変換: 候補に入る (もしかして・英字への提案が優先)。
                // 本家と同じ: Shift+Tab は選ばない状態から最後の候補へ。
                _predicting = true;
                _predictionIndex = _swallowedShift.Count > 0 || _host.IsShiftDown() ? _predictions.Count - 1 : 0;
                return;
            case VirtualKeys.Tab when !_converting && _swallowedShift.Count == 0 && !_host.IsShiftDown() && _options.TabConversion() && TabStartsConversion():
                // Space なら変換を始める場面の Tab は、Space と同じく変換を始める (Microsoft IME と同じ。空白を打とうとした意味ではない: issue #219)。
                StartConversion();
                _tabStartedConversion = _converting;
                return;
            case VirtualKeys.F10 when _toggleBox is not null && _headCount == 0:
                // 確定後の F6 で開いた変換ボックスで F10: 打った英字どおりに戻す (F10 → F6 → F10 の往復)
                RevertToggleBox();
                return;
            case VirtualKeys.F6: SetMode(DisplayMode.Hiragana); return;
            case VirtualKeys.F7: SetMode(DisplayMode.Katakana); return;
            case VirtualKeys.F8: SetMode(DisplayMode.HalfWidthKatakana); return;
            case VirtualKeys.F9 when _options.AlphanumericKeyStartsAsTyped(): SetAlphanumericMode(DisplayMode.FullWidthAlphanumeric); return;
            case VirtualKeys.F10 when _options.AlphanumericKeyStartsAsTyped(): SetAlphanumericMode(DisplayMode.HalfWidthAlphanumeric); return;
            case VirtualKeys.F9: SetMode(DisplayMode.FullWidthAlphanumeric); return;
            case VirtualKeys.F10: SetMode(DisplayMode.HalfWidthAlphanumeric); return;
            case VirtualKeys.Down when _options.TokMode() && _headCount == 0 && _toggleBox is null && (_swallowedShift.Count > 0 || _host.IsShiftDown()):
                // ATOK スタイル (TokMode) の Shift+↓: 先頭の 1 音だけ確定し、残りは入力のまま (1 音確定)。
                // OFF のとき・変換中・固定した文節があるとき・確定後の F6 で開いた変換ボックスの中 (F10 / Esc で元の語に戻すので、一部だけ確定すると二重になる。R47-1) は今までどおり。
                CommitFirstSound();
                return;
            case VirtualKeys.Down when _options.DownSelectsPrediction() && !_converting && _predictions.Count > 0 && !_text.IsCommandName && !_text.IsAlphanumeric:
                // 本家 #993: ↓ で予測候補を選ぶ。Tab と同じく予測の選択に入る (Shift で最後の候補)。
                _predicting = true;
                _predictionIndex = _swallowedShift.Count > 0 || _host.IsShiftDown() ? _predictions.Count - 1 : 0;
                return;
            case VirtualKeys.Left or VirtualKeys.Right or VirtualKeys.Up or VirtualKeys.Down when !_text.IsAlphanumeric:
                // 変換前でも矢印キーで文節の選択に入る (Mac のライブ変換と同じ)。
                EnterClauseSelection(vk);
                return;
        }

        if (VirtualKeys.IsHankakuZenkaku(vk))
        {
            SetMode(_text.IsAlphanumeric ? DisplayMode.Hiragana : DisplayMode.HalfWidthAlphanumeric);
            return;
        }

        if (_text.KanaInput && KanaOf(e) is { } key)
        {
            if (_converting) EndConversionForNewInput();
            DropToggleBoxUnlessContinued();
            _text.AppendKana(key.Raw, key.Kana);
            return;
        }

        if (_host.CharFromKey(e, _swallowedShift.Count > 0) is { } ch && !char.IsControl(ch) && ch != ' ')
        {
            // 変換中に次の文字を打ったら、今の候補で確定して新しい入力を始める (IME と同じ)。
            // ContinueAfterConversion が ON なら、確定せずに、今の候補のまま固定して続きを未変換の文節にする。
            if (_converting) EndConversionForNewInput();
            DropToggleBoxUnlessContinued();
            _text.Append(ch);
            return;
        }

        // 矢印 (英字だけのとき)・Tab・Delete などは確定してから通す (暗黙の確定)。
        Commit(implicitly: true);
        ReplayDown(e);
    }

    /// <summary>
    /// 確定後の F6 で開いた変換ボックスに続けて打った。直した語だけの変換ボックスではなくなるので控えは捨てるが、
    /// ContinueAfterConversion で文節を固定して続けたとき (_headCount > 0) は、確定のときに末尾の空白を戻し、日本語として学習するので残す (R43-4)。
    /// 空白は続けて打った文字の後ろ (確定する文字列の末尾) に付く。
    /// </summary>
    private void DropToggleBoxUnlessContinued()
    {
        if (_headCount == 0) _toggleBox = null;
    }

    /// <summary>変換ボックスを開く記号・数字 (フック側の MeltypeEngine.StartsComposition と合わせる)。</summary>
    internal static bool StartsWithSymbol(char c) => c is >= '!' and <= '~' && !char.IsAsciiLetter(c);

    /// <summary>変換ボックスが空のときの最初の打鍵。英字・句読点なら入力を始め、それ以外はそのまま通す。</summary>
    private void StartWith(KeyEvent e)
    {
        // かな入力: かなのキーならすべて入力を始める (英数状態でなければ)。
        if (_options.KanaInput() && !_options.DirectMode() && KanaOf(e) is { } key)
        {
            BeginComposition();
            _text.AppendKana(key.Raw, key.Kana);
            return;
        }
        var c = _host.CharFromKey(e, _swallowedShift.Count > 0);
        var letter = VirtualKeys.IsLetter(e.Vk) && c is { } l && char.IsAsciiLetter(l);
        if (letter && _options.DirectMode())
        {
            // 英数状態: ローマ字かどうか判定する (打鍵はすぐ送る)。大文字で始まる語は英語なのでそのまま通す。
            if (_options.ClassifyDirect is null || _swallowedShift.Count > 0 || char.IsAsciiLetterUpper(c!.Value))
            {
                Diagnostics.Log.Info($"英数状態: {Diagnostics.Log.Text(c.ToString()!)}は大文字 / Shift なので英語のまま");
                ReplayDown(e);
                _options.DirectDecided?.Invoke(false);
            }
            else Hold(e);
            return;
        }
        // 句読点・かぎかっこ・長音・中黒・数字でも入力を始める (、。「」ー・)。英数状態ではそのまま通す。
        if (letter || (c is { } symbol && StartsWithSymbol(symbol) && !_options.DirectMode()))
        {
            BeginComposition();
            _text.Append(c!.Value);
            return;
        }
        ReplayDown(e);
    }

    /// <summary>
    /// 新しい入力を始める。入力欄のキャレットの前後の確定済みの文字を読みに行き、
    /// 英語とも日本語とも読める語の判定と、変換の文脈に使う。読めるまでは自分が最後に確定した文字列で代用する。
    /// </summary>
    private void BeginComposition()
    {
        _clipboardCandidate = null;
        _text.KanaInput = _options.KanaInput();
        _text.LaughterAfterKana = _options.LaughterAfterKana();
        ResetPrediction();
        _precedingUnknown = false;
        _reconvertOriginal = null;
        _reconvertRomaji = false;
        _firstSoundCommitted = false;
        _tabStartedConversion = false;
        _toggleBox = null;
        var id = ++_compositionId;
        // 自分が確定した直後は、アプリ側のテキストがまだ更新されていないかもしれないので自分の記録を信じる。
        var recentOwnCommit = Environment.TickCount64 - _lastCommitTime < OwnCommitTrustMs;
        _precedingText = _lastCommitEnglish is null ? null : _lastCommitText;
        _followingText = null;
        _text.PrecedingEnglish = _lastCommitEnglish;
        _atLineStart = _precedingText is { Length: > 0 } && EndsAtLineStart(_precedingText);
        UpdateLearningContext();
        _text.PrecedingEnglishSentence = _lastCommitEnglish == true && IsEnglishSentenceBeyondArguments(_lastCommitText);
        // 保護区間 (/tmp/foo) を始めてよいか: 自分の確定の末尾で決める (日本語を確定した直後の /fuka は守らない)。確定が無い・分からなければ語の頭
        _text.PrecedingTail = _precedingText;
        _text.FollowingEnglish = null;
        _host.RequestSurroundingText((before, after) =>
        {
            // 返ってくるまでに別の入力になっていたら使わない。
            if (id != _compositionId) return;
            if (!recentOwnCommit && before is not null)
            {
                _precedingText = before;
                // 読めた前の文字を正とする (要件 087)。英語でも日本語でもない (空・先頭・空白だけ) ときも、前に確定した英語の記憶を持ち越さない。
                _text.PrecedingEnglish = LanguageOf(before);
                _atLineStart = before.Length == 0 || EndsAtLineStart(before);
                UpdateLearningContext();
                _text.PrecedingEnglishSentence = IsEnglishSentenceBeyondArguments(before);
                _text.PrecedingTail = before;
            }
            _followingText = after;
            _text.FollowingEnglish = LanguageOfStart(after);
            UpdateView();
        });
    }

    // ---- 変換するかなの無い引数 (要件 139) ----

    /// <summary>Space で始めた変換が、変換するかなの無い引数 (x・file2) のものなら、その文字 (<see cref="CompositionText.PlainArgument"/>)。違えば null。変換中だけ意味を持つ (次の変換・再変換を始めるときに消す)。</summary>
    private string? _spaceBeforeNext;

    /// <summary>
    /// 次の文字・数字・Tab・貼り付けなどで続けたら (暗黙の確定)、打った空白を入れて確定する場面か。
    /// Space を押した時点では確定しない (確定すると、次の Enter がアプリに届き、ターミナルでは実行、チャットでは送信になる)。
    /// 候補を選び直した後と、前に選んだ候補・略入力の候補が 1 番目に出て、見えているのが打ったままの文字でないときは、今までどおり空白を入れない。
    /// </summary>
    private bool ContinuesWithSpace =>
        _converting && _spaceBeforeNext is { } argument && !_clauses.Any(c => c.Changed) && string.Concat(_clauses.Select(c => c.Text)) == argument;

    /// <summary>
    /// 引数の後の Space を、候補の窓を開かずに、空白つきの未確定の文字 (x ) で見せている間か (要件 145)。窓が開くと、確定しないと続けられないように見えた。
    /// Enter は見えているとおりに確定する (<see cref="CommitTypedSpace"/>)。もう 1 回の Space・矢印などで候補を動かしたら、ふつうの変換の見え方 (候補の窓) にする。
    /// </summary>
    private bool ShowsTypedSpace => ContinuesWithSpace && !_candidatesMoved;

    /// <summary>
    /// 直前の確定が、空白つきの引数を見せている間の Enter (Shift+Enter・ATOK スタイルの ↓ も) だったか (<see cref="CommitTypedSpace"/>)。次の確定と、文脈を捨てるとき (<see cref="ResetContext"/>) に消す。
    /// 続けて打って確定した引数・Tab で補完した引数には付けない (付けると、次の行の who -a が うぉーあ に崩れる)。
    /// </summary>
    private bool _typedSpaceCommitted;

    /// <summary>
    /// 空白つきの引数 (x ) を見せている間の Enter: 続けて打ったときと同じに、空白も入れて確定する (同じ行の続きの読み方も同じになる)。
    /// 行が変わったら英語の後ろとみない (<see cref="NoteBreakKeyPassedToApp"/>)。次の行の「あれ」が are のまま残らないように (要件 139 の minimum 6)。
    /// </summary>
    private void CommitTypedSpace()
    {
        CommitPlainArgument(_spaceBeforeNext!);
        _lastWord = null; // 空白はもう打った分なので、次の Space はただの空白 (設定「Space 2 回で日本語に」で n が ん にならない)
        _typedSpaceCommitted = true;
    }

    /// <summary>
    /// この入力欄で、空白つきで確定した引数の綴り (x・v2・gpg)。英単語とは限らないので、後ろの語を英語に寄せず、英文の語にも数えない。メモリの中だけで、保存しない。
    /// </summary>
    private readonly HashSet<string> _plainArguments = new(StringComparer.Ordinal);

    private const int MaxPlainArguments = 200;

    private void CommitPlainArgument(string argument)
    {
        Diagnostics.Log.Decision($"変換するかなが無いので、引数の区切りとみて空白を入れました: {Diagnostics.Log.Text(argument)}");
        CommitText(argument + " ", english: true, argument, hasEnglish: true, plainArgument: true);
        if (_plainArguments.Count >= MaxPlainArguments) _plainArguments.Clear();
        _plainArguments.Add(argument);
        // 自分の記録では、前の行の語とつながることがある (Terminal.app は Enter を IME に渡さないので、log⏎ の後の x は logx)。その綴りも覚える
        _plainArguments.Add(WordsOfLastLine(_lastCommitText!)[^1]);
    }

    /// <summary>最後の行 (改行の後ろ) を空白で区切った語。</summary>
    private static string[] WordsOfLastLine(string text, StringSplitOptions options = StringSplitOptions.RemoveEmptyEntries) => text[(text.LastIndexOfAny(['\n', '\r']) + 1)..].Split(' ', options);

    /// <summary>
    /// 前の文字が、空白つきで確定した引数 (API v2 |) で終わるか。後ろに記号だけ・数字だけの語 (API v2 - |・kill s 5) があってもよい。
    /// 空白で終わらなくてもよい: Terminal.app では、記号や数字で終わる行の次の行も、自分の記録ではすぐ後ろに見える。
    /// </summary>
    private bool EndsWithPlainArgument(string? text)
    {
        if (_plainArguments.Count == 0 || text is null) return false;
        return WordsOfLastLine(text).LastOrDefault(word => _plainArguments.Contains(word) || !word.All(c => c is > ' ' and <= '~' && !char.IsAsciiLetter(c))) is { } last &&
            _plainArguments.Contains(last);
    }

    /// <summary>
    /// 英文の途中か (<see cref="IsEnglishSentence"/>)。空白つきで確定した引数は、後ろの語とつないで数える (x Slack は 1 語なので、後ろの to を と と読む)。
    /// 引数の後ろの空白が消えていたときと同じ数え方にして、後ろの語の読み方を変えない (要件 139)。
    /// </summary>
    private bool IsEnglishSentenceBeyondArguments(string? text)
    {
        if (_plainArguments.Count == 0 || text is null) return IsEnglishSentence(text);
        var words = WordsOfLastLine(text, StringSplitOptions.None);
        return IsEnglishSentence(string.Concat(words.Select((word, i) => i == words.Length - 1 || _plainArguments.Contains(word) ? word : word + " ")));
    }

    /// <summary>前の文字が行頭か (改行で終わる。その後ろが空白だけでもよい)。</summary>
    private static bool EndsAtLineStart(string before)
    {
        var i = before.LastIndexOfAny(['\n', '\r']);
        return i >= 0 && before.AsSpan(i + 1).Trim().IsEmpty;
    }

    /// <summary>
    /// 数字だけ (1、12) の Space を変換にするか。前が英文なら確定して空白 (I have 2 cats)。
    /// ただし行頭・文書の先頭は英文の続きではないので変換する (要件 087。前の行が英語で終わっていても)。
    /// </summary>
    private bool DigitsStartConversion() =>
        _text.Mode == DisplayMode.Auto && _text.IsNumeric && _text.Raw.All(char.IsAsciiDigit) && (_text.PrecedingEnglish != true || _atLineStart);

    /// <summary>
    /// 英文の途中か: 最後の行の日本語の文字より後ろが、空白で区切った英単語 2 語以上で、空白で終わる ("I want ", "Thanks, see ")。
    /// 日本語の文の中の英単語 ("今日は GitHub ") は 1 語なので当たらない。
    /// </summary>
    /// <summary>1 語でも英文の始まりとみなす、行の始めのあいさつ・感動詞。</summary>
    private static readonly HashSet<string> SentenceOpeners = ["hey", "hi", "hello", "oh", "wow", "yeah", "yes", "well", "so", "hmm", "ah", "ooh", "oops", "thanks", "sorry", "please", "dear", "yay", "whoa", "nope", "yep"];

    /// <summary>日本語の後ろでも英文の始まりとみなす感動詞 (日本語のローマ字としては使わない綴りのもの)。</summary>
    private static readonly HashSet<string> Interjections = ["oh", "wow", "yeah", "ooh", "oops", "whoa", "woah", "yay", "hmm", "hey"];

    internal static bool IsEnglishSentence(string? text)
    {
        if (string.IsNullOrEmpty(text) || text[^1] != ' ') return false;
        var start = text.Length;
        while (start > 0 && text[start - 1] < 0x80 && text[start - 1] is not ('\n' or '\r')) start--;
        var words = text[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // 行の始めのあいさつ・感動詞 (hey・hi・oh …) なら 1 語でも英文の始まり ("hey " の後の yo)。
        // ほかの 1 語 (GitHub no repo の GitHub) は、日本語の文の中の英単語のことが多いので 2 語以上
        var lineStart = start == 0 || text[start - 1] is '\n' or '\r';
        if (lineStart && words is [var first] && SentenceOpeners.Contains(first.TrimEnd(',', '!', '.').ToLowerInvariant())) return true;
        // 感動詞 (oh・wow・yeah …) は日本語の後ろでも英文の始まり (爆弾にはなれない oh + no! の no を の にしない)
        // 語の頭の半角の ! 1 つ (!Oh no。要件 086) は、全角の ！ だったときと同じく語に数えない
        if (words is [var interjection] && Interjections.Contains((interjection is ['!', .. var rest] ? rest : interjection).TrimEnd(',', '!', '.').ToLowerInvariant())) return true;
        // 行の始めの、' で縮めた英語 (I'll・We're・don't) も 1 語で英文の始まり ("I'll " の後の go)。ローマ字には ' が入らない
        if (lineStart && words is [var contraction] && System.Text.RegularExpressions.Regex.IsMatch(contraction, @"^[A-Za-z]+['’][A-Za-z]{1,2}$")) return true;
        return words.Length >= 2 && words.All(w => w.Any(char.IsAsciiLetter) && w.All(c => char.IsAsciiLetterOrDigit(c) || c is ',' or '.' or '\'' or '-' or '!' or '?' or ':' or ';'));
    }

    /// <summary>確定済みの文字列の最後の (空白以外の) 文字が英数字なら英語、かな・漢字・全角記号なら日本語。</summary>
    internal static bool? LanguageOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            if (Classify(text[i]) is { } english) return english;
            if (text[i] >= 0x80 && !char.IsWhiteSpace(text[i]) && text[i] != '　') return null;
        }
        return null;
    }

    /// <summary>キャレットの後ろの文字列の最初の (空白以外の) 文字で判断する。</summary>
    internal static bool? LanguageOfStart(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var c in text)
        {
            if (c is '\r' or '\n') return null; // 次の行は別の文
            if (Classify(c) is { } english) return english;
            if (c >= 0x80 && !char.IsWhiteSpace(c) && c != '　') return null;
        }
        return null;
    }

    /// <summary>
    /// 英数字なら英語 (true)、かな・漢字・全角文字・日本語の文で使う記号 (○ ※ ★ 「」 など U+2000 以降) なら日本語 (false)、
    /// 空白や英文の記号なら判断しない (null)。
    /// </summary>
    private static bool? Classify(char c)
    {
        if (char.IsAsciiLetterOrDigit(c)) return true;
        if (c >= '\u2000' && !char.IsWhiteSpace(c) && c != '\u3000') return false;
        return null;
    }

    // ---- 英数状態のローマ字判定 ----

    // - を付けて使う英語の接頭辞 (e-mail、re-do、co-op、x-ray)

    private void Hold(KeyEvent e)
    {
        _heldLetters.Append(VirtualKeys.ToLetter(e.Vk));
        _heldLastKeyTime = e.TimeMs;
        SendHeld(e);
        DecideHeld(final: false);
    }

    /// <summary>
    /// 判定中の語の打鍵を、判定を待たずにアプリへ送る。前は判定できるまで保留していたので、英単語 (can・game・today) は
    /// Space を押すまで画面に出ず、英数状態の入力が遅れて見えた。ローマ字と分かったら、送った分を BackSpace で消す。
    /// </summary>
    private void SendHeld(KeyEvent e)
    {
        _host.Replay(e);
        _replayedDown.Add(e.Vk);
        _heldSent++;
    }

    /// <summary>判定中の英字の、最後の - より後ろ (e-ma → ma)。- が無ければ全体。</summary>
    private string LastHyphenPart()
    {
        var letters = _heldLetters.ToString();
        return letters[(letters.LastIndexOf('-') + 1)..];
    }

    private void DecideHeld(bool final)
    {
        // 英語の接頭辞の後の - (e-、co-) の後ろだけで判定する。e-mail・co-op のような - の入った英単語なら英語。
        var part = LastHyphenPart();
        var verdict = _detector.IsHyphenatedEnglishWord(_heldLetters.ToString()) ? Verdict.English
            : part.Length == 0 ? Verdict.Undecided
            : _options.ClassifyDirect!(part, final);
        // 2 文字の英単語 (up、my) でも、ローマ字の打ちかけとして読める (う + p) なら、続きを見てから決める
        // (upa- → うぱー、my → みゃ)。Space などで打ち終われば英語。
        if (verdict == Verdict.English && !final && part.Length <= 2 && _heldLetters.Length <= 2 &&
            _detector.Romaji.AnalyzeFragment(part.ToLowerInvariant()) is { IsValid: true, Partial.Length: > 0 })
        {
            verdict = Verdict.Undecided;
        }
        Diagnostics.Log.Info($"英数状態の判定: {Diagnostics.Log.Text(_heldLetters.ToString())}→ {verdict}{(final ? " (打ち終わり)" : "")}");
        if (verdict == Verdict.Japanese) SwitchHeldToJapanese();
        else if (verdict != Verdict.Undecided || final) ReleaseHeldAsEnglish();
    }

    /// <summary>ローマ字だった: 日本語入力に戻し、判定中の英字を変換ボックスに入れる。</summary>
    private void SwitchHeldToJapanese()
    {
        var letters = _heldLetters.ToString();
        var sent = _heldSent;
        ClearHeld();
        // 判定を待たずに送っていた英字を消して、変換ボックスに入れ直す。
        _host.DeleteBackward(sent);
        _options.DirectDecided?.Invoke(true);
        BeginComposition();
        foreach (var c in letters)
        {
            if (_text.KanaInput && Detection.KanaDetector.KanaForKey(char.ToUpperInvariant(c), char.IsAsciiLetterUpper(c)) is { } kana) _text.AppendKana(c, kana);
            else _text.Append(c);
        }
    }

    /// <summary>かな入力で、その打鍵が入力するかなと、そのキーの英字 (英語として見せるとき用)。かなのキーでなければ null。</summary>
    private (char Raw, char Kana)? KanaOf(KeyEvent e)
    {
        var shift = _swallowedShift.Count > 0 || _host.IsShiftDown();
        if (Detection.KanaDetector.KanaForKey(e.Vk, shift) is not { } kana) return null;
        var raw = _host.CharFromKey(e, _swallowedShift.Count > 0) ?? kana;
        // Shift が小書き文字・句読点を打つのに使われたとき (Shift + Z = っ) は、大文字で打った英語ではない。
        // 大文字の英字のまま持つと「大文字で始まる区間は英語」の規則に当たり、きっと が きZと のように英字になってしまう。
        // Shift を押しても同じかな (Shift + G = き) なら、これまでどおり大文字の英語の手がかりとして残す。
        if (shift && char.IsAsciiLetterUpper(raw) && Detection.KanaDetector.KanaForKey(e.Vk, false) != kana) raw = char.ToLowerInvariant(raw);
        return (raw, kana);
    }

    /// <summary>英語だった: 打鍵はもう送ってあるので、判定をやめるだけ。</summary>
    private void ReleaseHeldAsEnglish()
    {
        ClearHeld();
        ClearCorrectable();
        _lastWord = null;
        _options.DirectDecided?.Invoke(false);
    }

    private void ClearHeld()
    {
        _heldLetters.Clear();
        _heldSent = 0;
    }

    // ---- 変換 (文節) ----

    /// <summary>変換中だけ意味を持つキー。処理したら true。</summary>
    private bool HandleConversionKey(int vk)
    {
        var shift = _swallowedShift.Count > 0;
        var clause = _clauses[_selectedClause];
        if (_reconvertRomaji)
        {
            // ローマ字の再変換: 読みに戻れないので、Esc / BackSpace は選んだままの文に戻してやめる。区切りは変えられない。
            if (vk is VirtualKeys.Escape or VirtualKeys.Back)
            {
                CancelRomajiReconversion();
                return true;
            }
            if (shift && vk is VirtualKeys.Left or VirtualKeys.Right) return true;
        }
        var typedSpace = ShowsTypedSpace; // 下の行で「候補を動かした」になる前の見え方
        // 数字・修飾キー以外の操作 (Space・↓・↑・PageUp/Down・← →) をしたら、候補を見て選んでいる: 以後は数字で選べる (TypeDigitsAfterConversion)。
        if (!VirtualKeys.IsDigit(vk) && !VirtualKeys.IsModifier(vk)) _candidatesMoved = true;
        switch (vk)
        {
            // 0 は候補の番号に無い (候補は 1 から)。電話番号・番号 (denwa wa 03-…) の先頭の 0 が消えないよう、
            // 候補では受けず、今の候補で確定して新しい入力にする (ほかのキーと同じ)。
            case 0x30 when !shift && !_reconvertRomaji:
                return false;
            // 設定が ON なら、変換した直後 (候補をまだ動かしていない) の数字は入力として打つ。候補を動かした後は、番号で選べる。
            // (選んだ文を Shift+Space で再変換したときは、何も打っていないので、最初から番号で選べる)
            case var typed when VirtualKeys.IsDigit(typed) && !shift && !_candidatesMoved && !_reconvertRomaji && _options.TypeDigitsAfterConversion():
                return false;
            // 変換するかなの無い引数 (cat x 2) のすぐ後の数字は、候補の番号ではなく次の引数。候補を動かした後は、番号で選べる (要件 139)
            case var next when VirtualKeys.IsDigit(next) && !_candidatesMoved && ContinuesWithSpace:
                return false;
            // 候補ウィンドウの番号どおりに選んで、そのまま確定する (範囲外の番号はキーだけ消費して何もしない)。
            // 縦の一覧は、見えている 1 行目から数える (一覧を動かすと番号が振り直されるため。要件 119)。格子は先頭から数える。
            case var digit when VirtualKeys.IsDigit(digit) && !shift:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                var n = digit - 0x30;
                var picked = (_gridCandidates ? 0 : _candidateListTop) + n - 1;
                if (n >= 1 && picked >= 0 && picked < clause.Candidates.Count)
                {
                    clause.Index = picked;
                    clause.Changed = true;
                    TakeLongerReading(clause);
                    Commit();
                }
                return true;
            // Delete (Mac では fn+delete): 選んでいる文節の「読み → 今の候補」を学習から忘れて、その文節の候補を引き直す (要件 031)。
            // 英語の文節 (打った英字の候補)・ローマ字の再変換 (読みに戻れない)・Shift つき (Shift+Delete) は、今までどおり (確定して Delete をアプリに渡す)。
            // Ctrl・Option・Command つきの Delete は、手前の修飾キーの処理 (確定して通す) で済み、ここには届かない (テストで確認)。
            // 押しっぱなしの自動繰り返しで続けて忘れないことは、Core がキーの繰り返しを知れないので Swift (InputController) が受け持つ。
            case 0x2E when !shift && !clause.IsEnglish && !_reconvertRomaji:
                ForgetSelectedConversion(clause);
                return true;
            // 候補ウィンドウの 1 ページ (9 個) 分ずつ進む／戻る。端では止まる。
            case VirtualKeys.Next:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                clause.Index = Math.Min(clause.Index + 9, clause.Candidates.Count - 1);
                clause.Changed = true;
                TakeLongerReading(clause);
                return true;
            case VirtualKeys.Prior:
                if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
                clause.Index = Math.Max(clause.Index - 9, 0);
                clause.Changed = true;
                TakeLongerReading(clause);
                return true;
            // 格子状の候補 (Tab で広げた 5 列) では矢印を格子の向きに動かす: ← → は 1 つ、↑ ↓ は 1 行。
            case VirtualKeys.Left or VirtualKeys.Right or VirtualKeys.Up or VirtualKeys.Down
                when _gridCandidates && !shift:
                MoveInGrid(vk);
                return true;
            // ATOK スタイル (TokMode): ← → は文節の区切り、Shift+← → は文節の移動、↓ は部分確定。
            case VirtualKeys.Left or VirtualKeys.Right when _options.TokMode():
                if (_reconvertRomaji) return true; // ローマ字の再変換は区切りを変えられない
                if (shift) MoveClauseBy(vk == VirtualKeys.Left ? -1 : +1);
                else Resize(vk == VirtualKeys.Left ? -1 : +1);
                return true;
            case VirtualKeys.Down when _options.TokMode() && !shift:
                if (typedSpace) CommitTypedSpace(); // file3 の file だけを確定しない (見えているのは「file3 」)
                else CommitThroughSelectedClause();
                return true;
            case VirtualKeys.Space:
            case VirtualKeys.Down:
                NextCandidate(+1);
                return true;
            case VirtualKeys.Up:
                NextCandidate(-1);
                return true;
            case VirtualKeys.Right when shift:
                Resize(+1);
                return true;
            case VirtualKeys.Left when shift:
                Resize(-1);
                return true;
            case VirtualKeys.Right:
            {
                var next = Math.Min(_selectedClause + 1, _clauses.Count - 1);
                if (next != _selectedClause)
                {
                    _selectedClause = next;
                    _clauseMoved = true;
                }
                return true;
            }
            case VirtualKeys.Left:
            {
                var prev = Math.Max(_selectedClause - 1, 0);
                if (prev != _selectedClause)
                {
                    _selectedClause = prev;
                    _clauseMoved = true;
                }
                return true;
            }
            case VirtualKeys.Return:
                if (typedSpace) CommitTypedSpace();
                else Commit();
                return true;
            case VirtualKeys.Tab when FindMisspelling() is { } typo:
                // もしかして: 書き間違いを直して変換し直す。
                _converting = false;
                FixMisspelling(typo);
                StartConversion();
                return true;
            // 窓を出していない間の Tab (ls file3 |) は、格子を開かず、確定してアプリに渡す (ファイル名の補完)
            case VirtualKeys.Tab when !typedSpace && (_tabStartedConversion || _options.TabGrid()):
                // Tab で始めた変換の中では、Tab が次の候補、Shift+Tab が前の候補 (issue #219)。Space で始めた変換の中の Tab は今までどおり (確定して Tab を渡す)。
                // 「Tab で候補を格子状に広げる」が ON のときは、Space で始めた変換でも Tab で確定せずに次の候補へ移り、
                // 格子状の候補ウィンドウを出す (本家 #1016)。
                if (_options.TabGrid()) _gridCandidates = true;
                NextCandidate(shift || _host.IsShiftDown() ? -1 : +1);
                return true;
            case VirtualKeys.Escape when _toggleBox is { } toggleBox && _headCount == 0:
                // 確定後の F6 で開いた変換ボックス: Esc 1 回で元の語を書き戻す
                CancelToggleBoxToOriginal(toggleBox);
                return true;
            case VirtualKeys.Back:
            case VirtualKeys.Escape:
                _tabStartedConversion = false;
                // 設定「変換中の BackSpace で選んだ文節を消す」(本家 #972): ← → で文節を選んでから BackSpace を押したら、
                // その文節を消して、消した位置から打ち直す。文節を選ばずに押したときは、今までどおり変換を取り消す
                // (Space を押した直後に間違えて BackSpace を押したときに、打った読みが消えないように)。
                if (vk == VirtualKeys.Back && _options.DeleteClauseOnBackspace() &&
                    _selectedClause > 0 && _clauses.Count > 1 && (_headCount == 0 || _clauseMoved))
                {
                    DeleteSelectedClause();
                    return true;
                }
                if (_headCount > 0)
                {
                    // 未変換の文節の変換だけを取り消す (Backspace)。Esc、または未変換の文節が無いときは、固定した文節も変換前の読みに戻す。
                    if (vk == VirtualKeys.Escape || _clauses.Count == _headCount) UnfixClauses();
                    else
                    {
                        _converting = false;
                        TrimToFixedClauses();
                    }
                    return true;
                }
                // 変換を取り消して、かなの入力に戻る。
                _converting = false;
                return true;
            default:
                return false;
        }
    }

    private (int Start, int End, Misspelling Misspelling)? FindMisspelling() =>
        _options.Misspellings is { } dictionary ? _text.FindMisspelling(dictionary) : null;

    private void FixMisspelling((int Start, int End, Misspelling Misspelling) typo)
    {
        Diagnostics.Log.Decision($"もしかして: {Diagnostics.Log.Text(typo.Misspelling.Wrong)}→{Diagnostics.Log.Text(typo.Misspelling.Right)}に直しました。");
        _text.ReplaceReading(typo.Start, typo.End, typo.Misspelling.Right);
    }

    /// <summary>「もしかして」の案内。変換ボックスの、打った文字のすぐ下に出す (書き間違いが無ければ null)。</summary>
    private string? MisspellingSuggestion() => FindMisspelling() is { } typo ? $"もしかして: {typo.Misspelling.Right}　<Tab>で修正" : null;

    /// <summary>
    /// Space の分岐で変換を始める (StartConversion に行く) 場面か。Tab で始めるときも同じ場面に限る (issue #219)。
    /// Space と同じ順で判定するため、英語かを見る前に打ち間違いを直す (Enter で確定するときと同じ直し)。
    /// </summary>
    private bool TabStartsConversion()
    {
        // 保護区間 (パス・オプション・変数。1-4a) を含む入力は Tab で変換を始めない (確定して Tab を渡す)。本家と同じ。保護区間の後ろに日本語が続く
        // ./build.shde も含む。final: true は、--no-edit が打ち終わったときだけ保護区間になるため (統合の査読 R64 必須 1)
        if (_text.Mode == DisplayMode.Auto && _text.Segments(final: true).Any(s => s.Protected)) return false;
        if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepLoneHyphen()) return false;
        if (_headCount == 0 && _text.Mode == DisplayMode.Auto && _text.KeepSymbolsOnly()) return false; // 記号だけ (要件 055)。Space と同じく変換を始めない
        _text.FixTypos();
        if (_text.IsLoneNArgument) return true; // コマンドの後ろの n。Space と同じく変換の形にする (要件 139)
        var commitsAlphanumeric = _text.IsAlphanumericAt(final: true) && !DigitsStartConversion();
        return !commitsAlphanumeric && !EndsWithEnglish(final: true) && !(_text.Mode == DisplayMode.Auto && _detector.IsEnglishAtWordEnd(_text.Raw, _options.Level()));
    }

    /// <summary>変換前に矢印キーを押したとき: 文節に区切って、← なら最後の文節、→ なら最初の文節を選ぶ。</summary>
    private void EnterClauseSelection(int vk)
    {
        StartConversion(selectingClause: vk is VirtualKeys.Left or VirtualKeys.Right);
        if (!_converting) return;
        var shift = _swallowedShift.Count > 0;
        var next = vk == VirtualKeys.Left ? _clauses.Count - 1 : _headCount;
        if (next != _selectedClause) _clauseMoved = true;
        _selectedClause = next;
        if (shift && vk is VirtualKeys.Left or VirtualKeys.Right) Resize(vk == VirtualKeys.Left ? -1 : +1);
        else if (vk == VirtualKeys.Up) NextCandidate(-1);
    }

    /// <summary>
    /// 設定「Esc で一段ずつ戻す」(本家 #676): 見えている内容を 漢字 → ひらがな → 打ったローマ字 の順に一段戻す。見た目が変わらない段は飛ばす。
    /// 戻せる段が無ければ false (今までどおり全部消す)。戻した語は日本語 / 英語の判定として覚えない (_escReverted)。
    /// 変換中の Esc は先に変換を取り消して読みに戻す (ここへは来ない)。再変換・確定後 F6 の変換ボックスは元の文字を書き戻す Esc があるので対象外。
    /// </summary>
    private bool StepBack()
    {
        if (_text.IsEmpty) return false;
        var before = CurrentDisplay(final: false);
        // 今のモードより先の段だけ (ひらがなの次はローマ字。カタカナなどはひらがなへ)
        DisplayMode[] steps = _text.Mode switch
        {
            DisplayMode.Hiragana => [DisplayMode.HalfWidthAlphanumeric],
            DisplayMode.HalfWidthAlphanumeric => [],
            // 英字のまま見えている入力 (hello) は、かな (へっぉ) に変えても「一段戻す」にならない。戻せる段は無い (そのまま全部消す)
            DisplayMode.Auto when _text.IsAlphanumeric => [],
            _ => [DisplayMode.Hiragana, DisplayMode.HalfWidthAlphanumeric],
        };
        foreach (var mode in steps)
        {
            SetMode(mode);
            _escReverted = true;
            if (CurrentDisplay(final: false) != before) return true;
        }
        return false;
    }

    // Esc で戻した入力は、日英の判定として覚えない (確定か取り消しで下ろす)
    private bool _escReverted;

    private void SetMode(DisplayMode mode)
    {
        // 固定した文節だけが残っている (未変換の文節が空の) ときは、表示モードを変える相手がいない。
        if (_headCount > 0 && _text.IsEmpty) return;
        _converting = false;
        TrimToFixedClauses();
        _text.Mode = mode;
    }

    /// <summary>
    /// 設定 AlphanumericKeyStartsAsTyped が ON のときの F9 / F10: 1 回目は見えている内容にかかわらず打ったままの英字にする。
    /// すでにその英字で見せているときに続けて押すと、すべて大文字 → 先頭だけ大文字 → 打ったまま と切り替える
    /// (見た目の変わらない段は飛ばす: AI → Ai)。F6〜F8 を挟むと 1 回目に戻る。
    /// </summary>
    private void SetAlphanumericMode(DisplayMode mode)
    {
        if (_headCount > 0 && _text.IsEmpty) return;
        var sameMode = !_converting && _text.Mode == mode;
        if (!sameMode)
        {
            SetMode(mode);
            return;
        }
        var before = CurrentDisplay(final: false);
        for (var i = 0; i < 3; i++)
        {
            _text.Case = (LetterCase)(((int)_text.Case + 1) % 3);
            if (CurrentDisplay(final: false) != before) return;
        }
    }

    // ---- 変換後も続けて入力 ----

    /// <summary>固定した文節の、選んだ候補をつなげた文字列。</summary>
    private string FixedText => string.Concat(_clauses.Take(_headCount).Select(c => c.Text));

    /// <summary>変換の文脈にする、キャレットの前の文字列。固定した文節があれば、その分も含める。</summary>
    private string? PrecedingForConversion => _headCount == 0 ? _precedingText : (_precedingText ?? "") + FixedText;

    /// <summary>
    /// 直前の確定済みテキストの、空白・句読点を除いた最後の文字が英字か。
    /// 計算式を確定した後ろ (最後が数字) と、英文の後ろ (最後が英字) を区別する。
    /// </summary>
    private bool PrecededByEnglishLetter()
    {
        var text = _precedingText;
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = text.Length - 1; i >= 0; i--)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c is ',' or '.' or '!' or '?' or ';' or ':' or '、' or '。') continue;
            return char.IsAsciiLetter(c);
        }
        return false;
    }

    /// <summary>設定「英語 / 日本語の学習を前の文脈ごとに分ける」: 学習の文脈 (前が英語か日本語か) を今の入力に合わせる。</summary>
    private void UpdateLearningContext()
    {
        if (_options.Languages is not { } memory) return;
        memory.ContextSensitive = _options.ContextualLearning();
        memory.Context = _text.PrecedingEnglish;
    }

    /// <summary>未変換の文節の変換結果 (_clauses の固定した文節より後ろ) を捨てる。</summary>
    private void TrimToFixedClauses()
    {
        if (_headCount > 0 && _clauses.Count > _headCount) _clauses = _clauses.Take(_headCount).ToList();
    }

    /// <summary>
    /// 変換中に新しい文字が打たれたとき。今までは今の候補で確定して新しい入力を始めていた。
    /// ContinueAfterConversion が ON なら、各文節の選択を保ったまま固定し、新しい文字は空の _text (未変換の文節) に入れる。
    /// </summary>
    private void EndConversionForNewInput()
    {
        // 引数の後ろの空白 (grep x |log) は、変換後も続けて入力する設定でも、その場で確定して入れる (要件 139)
        if (!_options.ContinueAfterConversion() || ContinuesWithSpace)
        {
            Commit(implicitly: true);
            BeginComposition();
            return;
        }
        // 初めて固定するとき、読みに戻すために元の手がかりを覚えておく。
        if (_headCount == 0)
        {
            _basePrecedingEnglish = _text.PrecedingEnglish;
            _basePrecedingSentence = _text.PrecedingEnglishSentence;
            _basePrecedingTail = _text.PrecedingTail;
        }
        _headCount = _clauses.Count;
        _converting = false;
        ResetPrediction();
        // 読みに戻すとき (Esc) のために、変換していた分の打った英字つきの単位を覚えておく。
        _fixedUnits.AddRange(_text.Units);
        // 変換した読みは文節が持っているので、_text は未変換の文節の分だけにする。
        _text.Clear();
        _text.KanaInput = _options.KanaInput();
        if (LanguageOf(FixedText) is { } english) _text.PrecedingEnglish = english;
        _text.PrecedingEnglishSentence = IsEnglishSentence(PrecedingForConversion);
        _text.PrecedingTail = FixedText;
    }

    /// <summary>固定した文節の最後を選んだ変換中の状態にする (未変換の文節を消し切ったとき)。</summary>
    private void SelectLastFixedClause()
    {
        TrimToFixedClauses();
        _selectedClause = _headCount - 1;
        _clauseMoved = false;
        _converting = true;
    }

    /// <summary>固定した文節を、変換前の読みに戻して、未変換の文節の前に付ける (変換前に打っていた状態に戻る)。</summary>
    private void UnfixClauses()
    {
        // 打ち直しの位置より後ろの文節があれば、それも読みに戻して 1 つの読みにする (消した文節は消えたまま)。
        if (_retypeSuffix is { } retypeSuffix)
        {
            var prefixReading = string.Concat(_clauses.Take(_headCount).Select(c => c.Reading));
            var all = prefixReading + _text.AllKana(final: false) + string.Concat(retypeSuffix.Select(s => s.Reading));
            _retypeSuffix = null;
            _fixedUnits = [];
            _text.SetKana(all);
            _text.Mode = DisplayMode.Auto;
            _text.PrecedingEnglish = _basePrecedingEnglish;
            _text.PrecedingEnglishSentence = _basePrecedingSentence;
            _text.PrecedingTail = _basePrecedingTail;
            _headCount = 0;
            _clauses = [];
            _selectedClause = 0;
            _clipboardCandidate = null;
            _converting = false;
            ResetPrediction();
            return;
        }
        var reading = string.Concat(_clauses.Take(_headCount).Select(c => c.Reading));
        // 固定する前に打っていた単位 (打った英字つき) があれば、それを戻す (F10 で打ったままの英字に戻せる)。読みが合わなければ読みだけ。
        if (string.Concat(_fixedUnits.Select(u => u.Kana)) == reading) _text.PrependUnits(_fixedUnits);
        else _text.PrependReading(reading);
        _fixedUnits = [];
        // 未変換の文節だけに効かせていた表示モード (F7 など) は、全体には引き継がない。
        _text.Mode = DisplayMode.Auto;
        _text.PrecedingEnglish = _basePrecedingEnglish;
        _text.PrecedingEnglishSentence = _basePrecedingSentence;
        _text.PrecedingTail = _basePrecedingTail;
        _headCount = 0;
        _clauses = [];
        _clipboardCandidate = null;
        _converting = false;
        ResetPrediction();
    }

    /// <summary>
    /// 固定した文節があれば、学習して、その文字列を返す (未変換の文節だけを直接 CommitText するとき、前に付ける)。
    /// 確定の処理 (CommitText) が文節を片付けるので、ここでは捨てない。
    /// </summary>
    private string TakeFixedClauses()
    {
        if (_headCount == 0) return "";
        var text = FixedText;
        TrimToFixedClauses();
        // ローマ字の再変換を含む確定は学習しない (要件 028。Commit の変換中の分岐と同じ規則)
        if (!_reconvertRomaji) Learn();
        return text;
    }

    /// <summary>
    /// 英語区間はそのまま、日本語区間は文脈を付けて変換エンジンで文節に区切って変換する。
    /// 英語区間も、ローマ字として読めれば日本語の候補 (go → 語 ご ゴ) を後ろに足す。preferJapanese (Shift+Space) なら前に出す。
    /// </summary>
    /// <param name="selectingClause">← → で文節を選ぶための変換か。日付の言い方も 1 つにまとめず、文節ごとに選べるままにする (要件 170)。</param>
    private void StartConversion(bool preferJapanese = false, bool selectingClause = false)
    {
        _spaceBeforeNext = null;
        _tabStartedConversion = false;
        _gridCandidates = false;
        _candidateListTop = 0;
        _clauseMoved = false;
        // 設定「計算式を変換すると結果を候補に出す」: 数字と + - * / ^ ( ) だけの式 (本家 #796。^ は要件 006)
        if (_options.CalculatorCandidates() && !_text.KanaInput && _text.Mode == DisplayMode.Auto && Calculator.Evaluate(_text.Raw) is { } result)
        {
            var expression = _text.Raw.TrimEnd('=');
            _clauses = [new Clause(_text.Raw, true, Distinct([_text.Raw, result, $"{expression}={result}"])) { Raw = _text.Raw }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 打った形から作る候補 (要件 170): 関数・LaTeX の記号・時間の幅・12/8。
        // Shift+Space (preferJapanese) のときだけ。閉じ括弧で終わる英字の Space は、変換を始めてすぐ確定する (コードの uuid() が UUID に化ける) ので、ほかの経路では作らない。
        // 数字だけの 261208 は、今までの候補の後ろに足す (下の AddTypedDates)
        if (preferJapanese && _headCount == 0 && !_text.KanaInput && _text.Mode == DisplayMode.Auto && !_text.Raw.All(char.IsAsciiDigit) && UtilityCandidates.Typed(_text.Raw, _options.Now()) is { } typed)
        {
            // 日付・時間の幅・記号は英語の語ではない (12/8(火) を確定した後の made を まで にする)。どれも覚えない
            var isFunction = _text.Raw.EndsWith(')');
            _clauses = [new Clause(_text.Raw, isFunction, Distinct([.. typed])) { Raw = _text.Raw, DateTimeTexts = isFunction ? null : [.. typed] }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 設定「子音の略入力を候補に出す」: ast → 明日 (本家 #795)
        if (_options.ConsonantAbbreviations() && !_text.KanaInput && _text.Mode == DisplayMode.Auto &&
            _text.Raw is { Length: >= 2 } typedRaw && typedRaw.All(char.IsAsciiLetter) &&
            _options.Candidates?.Lookup(typedRaw.ToLowerInvariant()) is { Count: > 0 } abbreviation)
        {
            _clauses = [new Clause(typedRaw, true, Distinct([.. abbreviation, typedRaw, .. EnglishCandidates(typedRaw)])) { Raw = typedRaw }];
            _selectedClause = 0;
            _converting = true;
            return;
        }
        // 固定した文節があるときは、未変換の文節だけを変換して、固定した文節の後ろにつなぐ。
        TrimToFixedClauses();
        var clauses = new List<Clause>();
        var segments = _text.ConversionSegments();
        var autoCase = _options.ProperNounAutoCase();
        var caseState = autoCase ? ProperNounCase.ContextState.From(PrecedingForConversion) : default;
        var trailingAfter = autoCase && SuffixText.Length > 0 ? SuffixText : null;
        for (var s = 0; s < segments.Count; s++)
        {
            var segment = segments[s];
            if (segment.IsEnglish)
            {
                string? preferred = null;
                if (autoCase)
                {
                    if (!segment.Protected && !segment.FileName)
                    {
                        var afterInComp = CompositionText.NextSegmentPreview(segments, s, trailingAfter);
                        var recased = ProperNounCase.Apply(segment.Raw, _detector.ProperNouns, ref caseState, afterInComp.AsSpan());
                        if (recased != segment.Raw) preferred = recased;
                    }
                    else
                    {
                        caseState.Advance(segment.Raw.AsSpan());
                    }
                }
                var english = EnglishCandidates(segment.Raw, preferred);
                var romaji = RomajiCandidates(segment.Raw);
                clauses.Add(new Clause(segment.Raw, true, preferJapanese && romaji.Count > 0
                    ? Distinct([.. romaji, .. english])
                    : Distinct([.. english, .. romaji, .. NumberCandidates.For(segment.Raw)])));
                continue;
            }
            if (segment.Kana.Length == 0) continue;
            // Space で変換するときだけ、登録語が割った変換エンジンの文節 (しゅうさん → 集散) を候補の 2 番目に足す (要件 044)
            _offerEngineClause = true;
            List<Clause> japanese;
            // 後ろに英字などの区間が続くなら、この区間の右は入力欄の後ろの文字ではない
            var more = segments.Skip(s + 1).Any(x => x.IsEnglish ? x.Raw.Length > 0 : x.Kana.Length > 0);
            // すぐ前の文字 (確定済みの文字と、この入力の前の区間) も伝える。5kg|だけ の だけ を、前に語がある助詞として変換する (要件 144)
            var before = PrecedingWordText + string.Concat(clauses.Select(c => c.Text));
            try { japanese = WithTypedBefore(before, () => WithoutRightContext(more, () => ConvertJapanese(segment.Kana))); }
            finally { _offerEngineClause = false; }
            // 英語の区間のすぐ後ろの数字 (file1) には、数字だけで覚えた変換 (1 → ①) を使わない (要件 141)
            MarkAfterEnglish(japanese, s > 0 && segments[s - 1].IsEnglish);
            // 上の印を付けた後につなぐ: 先につなぐと、英字のすぐ後ろの数字に覚えた ③ が残る (file③日前)
            if (!selectingClause) japanese = JoinDateReading(segment.Kana, japanese);
            // 数字のすぐ後ろの , (きょうは100,) は、変換エンジンに渡さず , のまま残した文節を、表示と同じ読点にする (要件 081)
            if (s == segments.Count - 1 && japanese.Count > 0) ApplyTrailingNumberCommaMark(japanese[^1]);
            // 英単語 + する (push|した、deploy|しよう): 変換エンジンは英語の後ろの「した」だけを見て 下・死体・使用 にしてしまう。かなのまま
            if (s > 0 && segments[s - 1].IsEnglish && japanese.Count > 0 && IsSuruAfterEnglish(japanese[0])) Prefer(japanese[0], japanese[0].Reading);
            // 候補の最後に、打ったままの英字 (あぴ → api) と全角の英字も出す (Space を連打して英字に戻せる)。
            var offset = 0;
            foreach (var clause in japanese)
            {
                clause.Raw = _text.RawForReading(s, offset, clause.Reading.Length);
                offset += clause.Reading.Length;
                AddOldKana(clause);
                AddTranslations(clause);
                AddRawCandidates(clause);
                if (autoCase) caseState.Advance(clause.Text.AsSpan());
            }
            clauses.AddRange(japanese);
        }
        if (clauses.Count == 0) return;
        AddTypedDates(clauses);
        if (_headCount > 0) clauses.InsertRange(0, _clauses.Take(_headCount));
        _clauses = clauses;
        foreach (var clause in _clauses) MarkClipboardChoice(clause);
        _selectedClause = _headCount;
        _converting = true;
        _candidatesMoved = false;
    }

    /// <summary>
    /// 英訳の候補 (複雑な → complex, complicated …) を、日本語の候補の後ろに足す。
    /// 選んだことのある英訳は前に出す: 1 回なら英訳の中の先頭、2 回以上なら 2 番目 (変換エンジンの 1 番目の候補は動かさない。
    /// 元の区切りの変換・登録した語・計算の記号があれば、その次。<see cref="Expand"/>)。
    /// </summary>
    private void AddTranslations(Clause clause)
    {
        if (clause.IsEnglish || _options.Translations is not { } dictionary || !_options.TranslationCandidates()) return;
        var words = dictionary.Lookup(clause.Text, clause.Reading).Where(w => !clause.Candidates.Contains(w)).ToList();
        if (words.Count == 0) return;
        var learned = _options.TranslationHistory?.Get(clause.Reading) ?? [];
        // 選んだ回数の多い順に前へ
        words = learned.Select(l => l.Word).Where(words.Contains).Concat(words.Where(w => !learned.Any(l => l.Word == w))).ToList();
        foreach (var word in words) clause.Translations.Add(word);
        var often = learned.FirstOrDefault(l => l.Count >= 2 && words.Contains(l.Word)).Word;
        if (often is not null)
        {
            clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), often);
            (clause.Raised ??= []).Add(often);
            words.Remove(often);
        }
        clause.Candidates.AddRange(words);
    }

    /// <summary>
    /// 日付の言い方 (3にち|ご、らいしゅうの|きんようび) が文節に分かれていたら、日付の候補を付けるために 1 つの文節にする (要件 170)。
    /// Space などで変換を始めたときだけ (ライブ変換の Enter は変えない)。登録した語・覚えた変換・文脈の規則を当て終えた字をつなぐので、1 番目に見える字は分かれていたときと同じ。
    /// まとめた形で選び直して覚えた字があれば、それを 1 番目にする。
    /// </summary>
    private List<Clause> JoinDateReading(string kana, List<Clause> clauses)
    {
        if (clauses.Count < 2 || !UtilityCandidates.IsDateReading(kana, _options.Now())) return clauses;
        var joined = JapaneseClause(kana, string.Concat(clauses.Select(c => c.Text)));
        joined.AfterEnglish = clauses[0].AfterEnglish;
        if (_options.History?.Get(kana) is { } learned) Prefer(joined, learned);
        return [joined];
    }

    /// <summary>数字だけの 6 桁 (261208) の候補の後ろに、日付 (12月8日(火)) を足す。日付は覚えない (要件 170)。</summary>
    private void AddTypedDates(List<Clause> clauses)
    {
        if (_headCount > 0 || clauses is not [var clause] || _text.KanaInput || _text.Mode != DisplayMode.Auto || !_text.Raw.All(char.IsAsciiDigit)) return;
        foreach (var date in UtilityCandidates.Typed(_text.Raw, _options.Now()) ?? [])
        {
            if (clause.Candidates.Contains(date)) continue;
            clause.Candidates.Add(date);
            (clause.DateTimeTexts ??= new HashSet<string>(StringComparer.Ordinal)).Add(date);
        }
    }

    private void AddRawCandidates(Clause clause)
    {
        // 子音の略入力 (ast → 明日): 打った英字を読みとする候補 (candidates.txt の英字の読み) を足す (本家 #795)
        if (clause.Raw is { Length: >= 2 } abbreviation && abbreviation.All(char.IsAsciiLetter) && _options.Candidates is { } abbreviations)
        {
            foreach (var word in abbreviations.Lookup(abbreviation.ToLowerInvariant()))
            {
                if (!clause.Candidates.Contains(word)) clause.Candidates.Add(word);
            }
        }
        // 全角にした記号 (＃ （ ％) は、半角に戻した候補も出す (Space を続けて押すと半角の # ( %)。
        if (clause.Candidates.Count > 0 && CompositionText.SymbolsToHalfWidth(clause.Candidates[0]) is var half && half != clause.Candidates[0] &&
            !clause.Candidates.Contains(half))
        {
            clause.Candidates.Add(half);
        }
        if (clause.Raw is not { } raw || !raw.Any(c => c is >= '!' and <= '~')) return;
        foreach (var candidate in new[] { raw, CompositionText.ToFullWidth(raw) })
        {
            if (!clause.Candidates.Contains(candidate)) clause.Candidates.Add(candidate);
        }
        // 数字だけなら、漢数字 (二〇二六・二千二十六) と元号 (令和8年) も出す (本家 #769・#786)
        foreach (var candidate in NumberCandidates.For(raw))
        {
            if (!clause.Candidates.Contains(candidate)) clause.Candidates.Add(candidate);
        }
    }

    /// <summary>
    /// wi / we で打った うぃ / うぇ は、ゐ / ゑ (ヰ / ヱ) にした候補も出す (うぃすきー → ゐすきー、ヰスキー)。
    /// 候補の中の うぃ ウィ うぇ ウェ を置き換えた形を、打ったままの英字の候補より前に足す。
    /// </summary>
    private static void AddOldKana(Clause clause)
    {
        if (clause.IsEnglish || clause.Raw is not { } raw) return;
        var lower = raw.ToLowerInvariant();
        if (!lower.Contains("wi") && !lower.Contains("we")) return;
        if (!clause.Reading.Contains("うぃ") && !clause.Reading.Contains("うぇ")) return;
        static string Old(string text) => text.Replace("うぃ", "ゐ").Replace("うぇ", "ゑ").Replace("ウィ", "ヰ").Replace("ウェ", "ヱ");
        var added = new List<string>();
        foreach (var candidate in clause.Candidates.Concat([clause.Reading, CompositionText.ToKatakana(clause.Reading)]))
        {
            var old = Old(candidate);
            if (old != candidate && !clause.Candidates.Contains(old) && !added.Contains(old)) added.Add(old);
        }
        clause.Candidates.AddRange(added);
    }

    /// <summary>
    /// ユーザー辞書の読みが含まれていれば、その部分は登録した単語の文節にし、残りだけを変換エンジンで変換する
    /// (きごうとうふくめ → 記号等|含め)。含まれていなければ普通に変換する。
    /// ユーザーが登録した語のうち短い語が、変換エンジンの文節の途中から始まるときは、その語は使わない (<see cref="AlignUserWords"/>)。
    /// </summary>
    private List<Clause> ConvertJapanese(string kana) => ConvertJapaneseCore(kana, fullCandidates: true);

    private List<Clause> ConvertJapaneseCore(string kana, bool fullCandidates)
    {
        // 日付の言い方をまとめた形 (JoinDateReading) で直して覚えた字 (こんげつまつ → 今月末) は、ライブ変換・← → で始めた変換・記号の付いた形でも、読み全体で使う。
        // 経路で分けると、見えていた字がキーを押したときに変わる (要件 170)
        if (UtilityCandidates.IsDateReading(kana, _options.Now()) && _options.History?.Get(kana) is { } whole && !_hiddenConversions.Contains(kana, whole))
            return fullCandidates ? JoinDateReading(kana, ConvertJapaneseParts(kana, fullCandidates)) : [new Clause(kana, false, [whole])];
        return ConvertJapaneseParts(kana, fullCandidates);
    }

    private List<Clause> ConvertJapaneseParts(string kana, bool fullCandidates)
    {
        // ローマ字として読めずに残った英字 (こほぃc の c) と半角の記号 (... @) は、変換エンジンに渡すと別の記号 (© ．．． ＠) にされるので、
        // そのままの文節にする。数字は、記号・英字とつながっていればそのまま (3.0 の 3 を 1 文字だけ渡すと ❸ にされる)、
        // それ以外は変換エンジンに渡す (2026ねん → 2026年)。
        var keep = new bool[kana.Length];
        for (var i = 0; i < kana.Length; i++) keep[i] = kana[i] is >= '!' and <= '~' && !char.IsAsciiDigit(kana[i]);
        for (var i = 0; i < kana.Length; i++)
        {
            if (!char.IsAsciiDigit(kana[i])) continue;
            var end = i;
            while (end < kana.Length && char.IsAsciiDigit(kana[end])) end++;
            var touches = (i > 0 && keep[i - 1]) || (end < kana.Length && keep[end]);
            for (var k = i; k < end; k++) keep[k] = touches;
            i = end - 1;
        }
        if (keep.Any(k => k))
        {
            var result = new List<Clause>();
            var start = 0;
            for (var i = 1; i <= kana.Length; i++)
            {
                if (i < kana.Length && keep[i] == keep[start]) continue;
                var run = kana[start..i];
                if (keep[start]) result.Add(new Clause(run, false, fullCandidates ? Distinct([run, .. _options.Candidates?.Lookup(run) ?? [], CompositionText.ToFullWidth(run)]) : [run]));
                else
                {
                    // 英字・記号つきの数字のすぐ後ろ (5kg|だけ) には、前に語があることを伝える (要件 144)
                    var before = _typedBefore + kana[..start];
                    result.AddRange(WithTypedBefore(before, () => WithoutRightContext(i < kana.Length, () => ConvertJapaneseCore(run, fullCandidates))));
                }
                start = i;
            }
            return result;
        }
        if (_options.UserDictionary?.Split(kana) is not { } pieces) return ConvertWithEngine(kana, fullCandidates);
        pieces = WithoutWordsAfterNumber(kana, pieces, fullCandidates, out var yielded);
        var converted = ConvertPieces(kana, pieces, fullCandidates);
        if (!fullCandidates || yielded.Count == 0) return converted;
        // 数えることばに譲った登録語 (3|件と の 健と) は、候補の 2 番目に残す
        var offset = 0;
        foreach (var clause in converted)
        {
            if (yielded.TryGetValue(offset, out var word) && clause.Reading.StartsWith(word.Reading, StringComparison.Ordinal)) OfferSecond(clause, word.Text + clause.Reading[word.Reading.Length..]);
            offset += clause.Reading.Length;
        }
        return converted;
    }

    /// <summary>登録した語で割った読み (pieces) を、文節にする。語の部分は登録した語、残りは変換エンジンの答え。</summary>
    private List<Clause> ConvertPieces(string kana, List<(string Reading, string? Word)> pieces, bool fullCandidates)
    {
        if (pieces.All(p => p.Word is null)) return ConvertWithEngine(kana, fullCandidates);
        pieces = AlignUserWords(kana, pieces, out var wholeByEngine, out var longerAt, fullCandidates);
        if (wholeByEngine is not null) return wholeByEngine;
        var clauses = new List<Clause>();
        var registered = new List<Clause>();
        var at = 0;
        RegisteredWord? registeredBefore = null;
        foreach (var (reading, word) in pieces)
        {
            var start = at;
            at += reading.Length;
            if (word is not null) registeredBefore = new RegisteredWord(reading, word);
            if (word is null)
            {
                // 登録語で割った途中の部分の右は、続きの読み (入力欄の後ろの文字ではない)。登録語のすぐ後ろ (食事|だけ・香坂|さん) には、前に語があることを伝える (要件 144・152)
                clauses.AddRange(WithTypedBefore(start == 0 ? _typedBefore : AfterRegisteredWord, () => WithoutRightContext(at < kana.Length, () => ConvertWithEngine(reading, fullCandidates)), registeredBefore));
                continue;
            }
            var clause = fullCandidates || _hiddenConversions.Contains(reading, word)
                ? JapaneseClause(reading, word)
                : new Clause(reading, false, Distinct(word) is { Count: > 0 } single ? single : [reading]);
            if (fullCandidates && longerAt.TryGetValue(start, out var longer))
            {
                clause.Longer = longer;
                clause.Candidates.Remove(longer.Text);
                clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), longer.Text);
            }
            clauses.Add(clause);
            registered.Add(clause);
        }
        // 同梱の語句 (しょせん → 所詮) も、文脈の手がかり (試合 → 初戦) と学習で選び直せるようにする。
        // 変換エンジンの文節も、語句の文節を含めた前後で文脈の手がかりを見直す (甲斐性ない + こうかい → 後悔)。
        foreach (var clause in clauses)
        {
            var surrounding = (PrecedingForConversion ?? "") + string.Concat(clauses.Where(c => c != clause).Select(c => c.Text)) + (_followingText ?? "");
            var preferred = _options.ContextRules?.Choose(clause.Reading, surrounding) ?? (registered.Contains(clause) ? _options.History?.Get(clause.Reading) : null);
            if (preferred is not null) Prefer(clause, preferred);
        }
        return clauses;
    }

    /// <summary>
    /// この拍数より短い読みのユーザーの語は、変換エンジンの文節の途中から始まるときは使わない (<see cref="AlignUserWords"/>)。
    /// この拍数以上の読みの語は、途中から始まっても使う。拍数は <see cref="UserWordMoraCount"/> で数える (文字数ではない)。
    /// 短い語 (しの → 紫乃) は、わたしのことがすき の途中の しの のように、ほかの語の一部に偶然現れやすい。
    /// 長い語 (めるたいぷ → Meltype) は偶然つながりにくく、変換エンジンは未知の語を助詞とくっつけて区切りがち
    /// (きょうは|めるたいぷを|つかう のように、助詞の後ろの語が文節の途中になる) なので、途中から始まっても使うほうが登録した意図に合う。
    /// 実際の azooKey で登録語入りの約 140 文を比べた結果: 3 にすると、本家の問題例 (しの) が直り、変更前に使えていた登録語が落ちるのは 2 文字の語だけになる。
    /// 4 にすると、3 文字の語 (さくら・ひなた・ゆうき などの名前) が助詞の後ろで落ちる。
    /// 値 (3) は文字数で決めたときのまま変えない。数え方だけを拍に直した (要件 032)。
    /// </summary>
    internal const int InsideClauseMinReadingLength = 3;

    /// <summary>
    /// ユーザーの語の読みの拍数。読みの文字数から、直前の文字といっしょに 1 拍と数える小さいかな (ゃゅょぁぃぅぇぉ。拗音と外来語の小さい母音) を引く。
    /// っ・ん・長音 (ー) は 1 拍のまま。しゅう・じゅん・しょう は 3 文字だが 2 拍、ふぁいる・ちゃんと は 4 文字だが 3 拍、らーめん は 4 拍。
    /// 数えるのはひらがなの読み。カタカナの読みは、登録のときにひらがなに直される (<see cref="ReadingNormalizer.ForUserDictionary"/>) 前提で、ここでは直さない。
    /// 得: しゅう・じゅう・しょう のような音は、がくしゅうする・しゅうがく のようにどの語の途中にも現れやすい。文字数 3 の語として扱うと、
    ///     いろいろな文の途中にユーザー辞書の語が割り込んで文節を壊す (実機で起きた「学習する」→「がく週する」)。2 拍の語として、短い語と同じ扱いにして防ぐ。
    /// 損: 影響を受けるのは、小さいかな (拗音・外来語の小さい母音) を含み、拍数が 3 未満の語 (じゅん・しゅう・しょう・きょう など。3 文字以上のもの) だけ。
    ///     それらは、変換エンジンの文節の途中から始まるときは使われなくなる (文節の頭から始まるときは今までどおり使う。
    ///     使いたいときは文節の区切りを Shift+←→ で変えれば、候補から選べる)。小さいかなを含まない語、拍数が 3 以上の語は、今までと同じ。
    /// </summary>
    internal static int UserWordMoraCount(string reading)
    {
        var count = 0;
        for (var i = 0; i < reading.Length; i++)
        {
            // 先頭の小さいかなは、直前の文字が無いので 1 拍として数える
            if (i > 0 && reading[i] is 'ゃ' or 'ゅ' or 'ょ' or 'ぁ' or 'ぃ' or 'ぅ' or 'ぇ' or 'ぉ') continue;
            count++;
        }
        return count;
    }

    /// <summary>
    /// ユーザーが登録した語 (自作の専門用語集の語を含む) の読みが、変換エンジンの文節の途中から始まるなら、その語では区切らない (本家 #374・PR #385)。
    /// しの → 紫乃 を登録すると、わたしのことがすき の途中の しの で区切って 綿紫乃事が好き になっていた
    /// (変換エンジンは わたしの|ことが|すき と区切るので、しの は文節の途中から始まる)。文節の頭から始まる語 (しのがきた の しの) は今までどおり。
    /// 対象は、読みの拍数 (<see cref="UserWordMoraCount"/>) が <see cref="InsideClauseMinReadingLength"/> より短い語だけ。それ以上の長さの語は、途中から始まっても使う
    /// (実際の azooKey は きょうは|めるたいぷを|つかう のように助詞とくっつけて区切るので、文節の頭かどうかだけで決めると、助詞の後ろの登録語が落ちる)。
    /// 同梱の語句 (phrases.txt) と同梱の専門用語集の強制語は、変換エンジンが区切りを間違える語を補うものなので、そのまま使う。
    /// 使わなくなった語は、文節の区切りを Shift+←→ で変えれば、候補から選べる。
    /// 変換エンジンを余分に呼ぶのは、短い (拍数がしきい値より短い) ユーザーの語が、読みの先頭以外から始まるとき、または先頭で後ろに付属語 (<see cref="UserWordTrailers"/>) でないかなが続くときだけ (要件 043。先頭の語 + 付属語だけなら、文節の一部だけを覆うことはないので呼ばない)。
    /// 例外 (要件 044): Space で変換するとき (<see cref="_offerEngineClause"/>) と、語 + 付属語の変換を学習してあるときは、語 + 付属語だけでも全体を呼ぶ。
    /// 前者は、登録語が割ったエンジンの文節 (しゅうさん → 集散) を、登録語の文節の候補の 2 番目に出す (<see cref="Clause.Longer"/>) ため。後者は、一度選んだ 集散 を次から先に出すため。
    /// 結果はキャッシュ付きの ConvertWithEngine と同じなので、同じ読みは打つたびにまた変換しない。
    /// 変換エンジンが文節に区切れなかったとき (ConvertClauses が null) は、文節の頭が分からないので、何も変えずに元の語の割り当てを返す。
    /// 使う語が 1 つも残らなければ、変換エンジンの結果 (wholeByEngine) をそのまま返す。
    /// </summary>
    private List<(string Reading, string? Word)> AlignUserWords(string kana, List<(string Reading, string? Word)> pieces, out List<Clause>? wholeByEngine,
        out Dictionary<int, (string Reading, string Text)> longerAt, bool fullCandidates = true)
    {
        wholeByEngine = null;
        longerAt = [];
        if (_options.UserDictionary is not { } dictionary) return pieces;
        var position = 0;
        var inside = false;
        foreach (var (reading, word) in pieces)
        {
            // 短い語は、途中から始まるとき (position > 0) に加え、先頭でも、後ろに助詞でないかなが続くなら、エンジンの文節の読みの一部だけを覆うことがある (要件 043)
            if (word is not null && UserWordMoraCount(reading) < InsideClauseMinReadingLength && dictionary.IsUserReading(reading)
                && (position > 0 || !UserWordTrailers.Contains(kana[(position + reading.Length)..]) || _offerEngineClause || HasLearnedWithTrailer(reading, kana[(position + reading.Length)..]))) inside = true;
            position += reading.Length;
        }
        if (!inside) return pieces;
        var engine = ConvertWithEngine(kana, out var failed, fullCandidates);
        // 失敗した変換は、読み全体を 1 文節にした結果 (文節の頭が位置 0 だけ) なので、使うと先頭以外の語が全部落ちる
        if (failed || string.Concat(engine.Select(c => c.Reading)) != kana) return pieces;
        var starts = new HashSet<int>();
        var clauseAt = new Dictionary<int, string>();
        var clauseTextAt = new Dictionary<int, string>();
        for (int i = 0, offset = 0; i < engine.Count; offset += engine[i].Reading.Length, i++) { starts.Add(offset); clauseAt[offset] = engine[i].Reading; clauseTextAt[offset] = engine[i].Text; }
        var aligned = new List<(string Reading, string? Word)>();
        position = 0;
        foreach (var (reading, word) in pieces)
        {
            var keep = word is not null && (UserWordMoraCount(reading) >= InsideClauseMinReadingLength || !dictionary.IsUserReading(reading)
                || (starts.Contains(position) && !CoversOnlyPartOfClause(reading, clauseAt[position]) && !IsLearnedEngineClause(reading, clauseAt[position])));
            // 登録語が変換エンジンの文節 (語 + 付属語) を割ったときは、エンジンの文節の変換を候補の 2 番目に出せるよう覚えておく (要件 044)。
            // 付属語がかなのまま (秋が) なら、登録語 + 助詞と同じ意味なので足さない
            if (keep && word is not null && UserWordMoraCount(reading) < InsideClauseMinReadingLength && dictionary.IsUserReading(reading) && starts.Contains(position)
                && clauseAt[position] is var whole && whole.Length > reading.Length && whole.StartsWith(reading, StringComparison.Ordinal)
                && !clauseTextAt[position].EndsWith(whole[reading.Length..], StringComparison.Ordinal) && clauseTextAt[position] != whole)
                longerAt[position] = (whole, clauseTextAt[position]);
            // 使わない語の読みは、前後の変換エンジンに渡す部分とつなげる
            if (!keep && aligned.Count > 0 && aligned[^1].Word is null) aligned[^1] = (aligned[^1].Reading + reading, null);
            else aligned.Add(keep ? (reading, word) : (reading, null));
            position += reading.Length;
        }
        if (aligned.All(p => p.Word is null)) wholeByEngine = engine;
        return aligned;
    }

    /// <summary>
    /// 登録した語の後ろに付いてよいかな (<see cref="CoversOnlyPartOfClause"/>)。助詞・「だ」など (<see cref="CandidateDictionary.Endings"/>) に、
    /// 名前に付く敬称 (さん・くん・ちゃん・さま) と、よく続く付属語 (だけ・だった・でした・のこと・ですか・でも・ので・には・では・との・だよ) を足したもの。
    /// 「する」は足さない (しょうする → 称する・ゆうする → 有する のように、短い読みで始まる動詞の語幹と区別できないので)。
    /// 得: 名前 + 敬称・付属語 (しゅうさん・しゅうだった) で登録語が使われる。損: 足した語と同じ読みの普通の語 (しゅうさん → 集散) は、登録語 + さん になる。
    /// </summary>
    private static readonly HashSet<string> UserWordTrailers = new(CandidateDictionary.Endings, StringComparer.Ordinal)
    {
        "さん", "くん", "ちゃん", "さま", "だけ", "だった", "でした", "のこと", "ですか", "でも", "ので", "には", "では", "との", "だよ",
    };

    /// <summary>
    /// 短いユーザーの語 (読み word) が、変換エンジンの文節 (読み clause。同じ位置から始まる) の読みの先頭の一部だけを覆い、残りが助詞など
    /// (<see cref="UserWordTrailers"/>) でないとき true。そのときは、その語は使わない (要件 043)。
    /// しゅう → 秋 を登録していると、エンジンが ごみを|しゅうしゅうする と区切るとき、文節の頭の しゅう に 秋 が入って、残りが しゅうする → 週する になっていた
    /// (ごみを秋週する)。しゅう|が・しゅう|の|いえ のように、語と助詞、または語だけの文節 (しゅうが・しゅう) なら使う。
    /// 得: 登録した短い読みで始まる別の語 (しゅうしゅう・しゅうかん・しゅうちゅう) の文節が壊れない。
    /// 損: 登録語 + 助詞でも、エンジンが表にない付属語 (しゅうだった など) を含めて 1 文節にしたときは使われない (Shift+←→ で区切り直せば候補から選べる)。
    /// 語が複数の文節にまたがるとき (clause が語より短い)・語の読みと文節の頭が違うときは、今までどおり使う。
    /// </summary>
    /// <summary>Space で変換しているあいだ true (<see cref="Clause.Longer"/> を作るために、登録語 + 付属語でも変換エンジンの文節を調べる)。</summary>
    private bool _offerEngineClause;

    /// <summary>
    /// 登録語 + 付属語の文節 (しゅうさん) の変換を、前に選び直して学習していれば true (要件 044)。そのときは登録語で割らず、エンジンの文節 (学習した変換) を使う。
    /// 得: 一度 集散 を選べば、次からは Space 1 回で 集散。損: 学習した後に名前 + さん にしたいときは、文節を縮めて登録語の文節を出す。
    /// </summary>
    private bool IsLearnedEngineClause(string word, string clause) =>
        clause.Length > word.Length && clause.StartsWith(word, StringComparison.Ordinal) && _options.History?.Get(clause) is not null;

    private bool HasLearnedWithTrailer(string word, string rest) =>
        _options.History is { } history && UserWordTrailers.Any(t => rest.StartsWith(t, StringComparison.Ordinal) && history.Get(word + t) is not null);

    private static bool CoversOnlyPartOfClause(string word, string clause) =>
        clause.Length > word.Length && clause.StartsWith(word, StringComparison.Ordinal) && !UserWordTrailers.Contains(clause[word.Length..]);

    /// <summary>
    /// 日本語のかなを変換エンジンで文節に区切って変換する。各文節の最初の候補は次の順で決める:
    ///   1. 文脈の手がかり辞書 (前後に 気温 があれば あつい → 暑い)
    ///   2. ユーザーが前に選び直した変換 (学習)。単位・英単語・登録した語のすぐ後ろの助詞と決めた文節では、別の語 (しか → 鹿) は使わない (要件 144)。数字のすぐ後ろの数えることばでも、別の字 (まい → 舞) は使わない (要件 155)
    ///   3. 変換エンジンの結果 (入力欄のキャレットの前の文字を文脈として渡している)
    /// </summary>
    private List<Clause> ConvertWithEngine(string kana, bool fullCandidates = true) => ConvertWithEngine(kana, out _, fullCandidates);

    /// <summary>failed は、変換エンジンが文節に区切れなかった (ConvertClauses が null を返した) ことがあったとき true。その結果は、読み全体を 1 文節にしたものになる。</summary>
    private List<Clause> ConvertWithEngine(string kana, out bool failed, bool fullCandidates = true)
    {
        failed = false;
        if (kana.Length <= ConvertChunkLength) return ConvertWithEngineOnce(kana, out failed, fullCandidates);
        // 長い読みは区切って変換する (変換エンジンの時間は読みの長さに比例するので、1 文字打つたびに全体を変換し直すと、長くなるほど重くなる)。
        // 区切りは「読みの前の部分」だけで決まるので、続きを打っても前の区切りは変わらず、前の部分の変換結果は覚えてあるものを使える。
        var clauses = new List<Clause>();
        var previous = "";
        try
        {
            var chunks = SplitForConversion(kana);
            for (var index = 0; index < chunks.Count; index++)
            {
                var chunk = chunks[index];
                // 2 つ目以降の区切りには、前の区切りの変換結果が文脈 (キャレットの前の文字) になる。
                if (previous.Length > 0) _chunkContext = (true, ContextOf(previous));
                // 右文脈 (キャレットの後ろの文字) は最後の区切りだけ。途中の区切りの右は続きの読みで、入力欄の後ろの文字ではない
                var chunkFailed = false;
                // 前の語 (5kg・香坂) のすぐ後ろは、最初の区切りだけ (要件 144・152)
                var converted = WithTypedBefore(index == 0 ? _typedBefore : "", () => WithoutRightContext(index < chunks.Count - 1, () =>
                {
                    var result = ConvertWithEngineOnce(chunk, out var f, fullCandidates);
                    chunkFailed = f;
                    return result;
                }), index == 0 ? _registeredBefore : null);
                failed |= chunkFailed;
                clauses.AddRange(converted);
                previous += string.Concat(converted.Select(c => c.Text));
            }
        }
        finally
        {
            _chunkContext = (false, null);
        }
        return clauses;
    }

    /// <summary>今変換している読みの右が、入力欄の後ろの文字ではないとき true (右文脈を渡さない)。
    /// 長い読みの途中の区切り・登録語や英字で割った途中の部分・再変換。</summary>
    private bool _notLastChunk;

    /// <summary>suppress なら、convert の間は右文脈を渡さない。入れ子でも外側の値を潰さない (外側が true ならそのまま)。</summary>
    private T WithoutRightContext<T>(bool suppress, Func<T> convert)
    {
        if (!suppress || _notLastChunk) return convert();
        _notLastChunk = true;
        try { return convert(); }
        finally { _notLastChunk = false; }
    }

    /// <summary>今変換している読みのすぐ前の文字 (要件 144)。英数字の語か登録した語で終わるときだけ、読みの頭の助詞の変換に使う (<see cref="ConvertAfterTypedWord"/>)。</summary>
    private string _typedBefore = "";

    /// <summary>登録した語のすぐ後ろを表す <see cref="_typedBefore"/>。漢字の語 (香坂) も、英字の語と同じに扱う。</summary>
    private const string AfterRegisteredWord = "A";

    /// <summary>今変換している読みのすぐ前の登録語 (要件 152)。無ければ null (英数字の語の後ろ・何も無いところ)。</summary>
    private RegisteredWord? _registeredBefore;

    /// <summary>convert の間、変換する読みのすぐ前の文字を before に、すぐ前の登録語を registered にする。</summary>
    private T WithTypedBefore<T>(string before, Func<T> convert, RegisteredWord? registered = null)
    {
        var (outer, outerRegistered) = (_typedBefore, _registeredBefore);
        (_typedBefore, _registeredBefore) = (before, registered);
        try { return convert(); }
        finally { (_typedBefore, _registeredBefore) = (outer, outerRegistered); }
    }

    /// <summary>ライブ変換と確定で、今変換している区間のすぐ前の文字 (確定済みの文字と、この入力の前の区間)。</summary>
    private string TextBeforeConverting => PrecedingWordText + _text.ConvertingAfter;

    /// <summary>
    /// すぐ前の語 (5kg) を見るときの、確定済みの文字と固定した文節。選んだ文字の再変換では、選んだ所の前の文字が分からない
    /// (<see cref="PrecedingForConversion"/> は、別の場所の直前の確定) ので、固定した文節 (再変換した iPhone に続けて打つとき) だけ。
    /// </summary>
    private string PrecedingWordText => _precedingUnknown ? FixedText : PrecedingForConversion ?? "";

    /// <summary>今の入力が、選んだ文字の再変換から始まった (<see cref="ReconvertKana"/>)。読みに戻して変換し直しても同じなので、次の入力を始めるまで変えない。</summary>
    private bool _precedingUnknown;

    /// <summary>この長さ (文字数) を超える読みは区切って変換する。</summary>
    internal const int ConvertChunkLength = 50;

    /// <summary>変換エンジンに渡す文脈を、区切りの途中だけ前の区切りの変換結果にする。</summary>
    private (bool Active, string? Text) _chunkContext;

    /// <summary>
    /// 長い読みを区切る。区切る位置は、先頭から見て決まる (後ろに文字が増えても、すでに区切った位置は動かない):
    /// 文末 (。！？) の後ろ、読点 (、) の後ろ (12 文字以上たまっていれば)、無ければ変換エンジンが文節に分けた位置 (最後の文節は窓の端で切れているので除く)、
    /// それも無ければ長さの上限。小さい ゃ ゅ ょ や っ の途中では切らない。
    /// </summary>
    private List<string> SplitForConversion(string kana)
    {
        var chunks = new List<string>();
        var start = 0;
        while (kana.Length - start > ConvertChunkLength)
        {
            var cut = -1;
            for (var i = start; i < start + ConvertChunkLength && cut < 0; i++)
            {
                if (kana[i] is '。' or '！' or '？' || kana[i] is '、' or '，' && i + 1 - start >= 12) cut = i + 1;
            }
            if (cut < 0)
            {
                var window = kana.Substring(start, ConvertChunkLength);
                var parts = EngineClauses(window, null);
                if (parts is { Count: >= 2 } && string.Concat(parts.Select(p => p.Reading)) == window)
                {
                    var length = window.Length - parts[^1].Reading.Length;
                    if (length >= ConvertChunkLength / 4) cut = start + length;
                }
            }
            if (cut < 0) cut = start + ConvertChunkLength;
            while (cut > start + 1 && cut < kana.Length && (SmallKana.Contains(kana[cut]) || kana[cut] == 'ー' || kana[cut - 1] == 'っ')) cut--;
            chunks.Add(kana[start..cut]);
            start = cut;
        }
        chunks.Add(kana[start..]);
        return chunks;
    }

    /// <summary>
    /// 同じ読み・文脈の変換エンジンの結果を覚えておく (打つたびの変換で、変わっていない前の部分をまた変換しないため)。
    /// 変換ボックスを閉じたら捨てる。いっぱいになったら、使ってから一番長いものから捨てる
    /// (今の区切りは打つたびに使うので残り、一度に全部が変換し直しになる山はできない)。
    /// </summary>
    private readonly Dictionary<(string Kana, string? Context, string? Right), (IReadOnlyList<ConversionClause> Parts, long Used)> _clauseCache = [];
    private long _clauseCacheClock;
    private const int ClauseCacheLimit = 512;

    /// <summary>right は右文脈 (<see cref="RightConversionContext"/>)。null なら今までどおり <see cref="IKanjiConverter.ConvertClauses"/> を呼ぶ。</summary>
    private IReadOnlyList<ConversionClause>? EngineClauses(string kana, string? context, string? right = null)
    {
        var rightConverter = _converter as IRightContextConverter;
        if (rightConverter is null) right = null;
        var key = (kana, context, right);
        if (_clauseCache.TryGetValue(key, out var cached))
        {
            _clauseCache[key] = (cached.Parts, ++_clauseCacheClock);
            return cached.Parts;
        }
        var parts = right is null ? _converter.ConvertClauses(kana, context) : rightConverter!.ConvertClauses(kana, context, right);
        // 失敗 (null) は覚えない: 次のキー・Space・Backspace でもう一度試せるように
        if (parts is null) return null;
        if (_clauseCache.Count >= ClauseCacheLimit)
        {
            foreach (var old in _clauseCache.OrderBy(e => e.Value.Used).Take(ClauseCacheLimit / 8).Select(e => e.Key).ToList()) _clauseCache.Remove(old);
        }
        _clauseCache[key] = (parts, ++_clauseCacheClock);
        return parts;
    }

    private void ClearConversionCaches()
    {
        _clauseCache.Clear();
        _detector.ClearSpanCache();
    }

    private List<Clause> ConvertWithEngineOnce(string kana, bool fullCandidates = true) => ConvertWithEngineOnce(kana, out _, fullCandidates);

    private List<Clause> ConvertWithEngineOnce(string kana, out bool failed, bool fullCandidates = true)
    {
        // 文脈が無いまま「に」で始まる読みを変換すると、変換エンジンは「に」を語の頭と読む (になってしまう → 担ってしまう)。
        // 前の文脈が取れないときは、仮の文脈「これ」を付けて助詞として読ませる (これ + になってしまう → になってしまう)。
        // 「は」「で」なども助詞になりうるが、仮の文脈を付けると はしる → は知る のように崩れるので「に」だけ。
        var context = ConversionContext();
        var right = RightConversionContext();
        IReadOnlyList<ConversionClause>? Request(string? r) => context is not null
            ? ConvertWithContext(kana, context, r)
            : EngineClauses(kana, kana.Length >= 3 && kana[0] == 'に' ? "これ" : null, r);
        // 右文脈は、右文脈なしの (左文脈の比べ合いまで済んだ) 答えがかな (ひらがな・カタカナ・長音) だけのときにだけ使う
        // (要件 051 の追加。2026-12-01 リョウさんが選んだ)。049 の表では、右文脈で悪くなった 7 行はどれも右文脈なしで漢字の答えが当たっていた行で、
        // 実機でも 暑い → 熱い と悪くなった。かなだけでない答え (漢字・記号・数字・英字を含む) は変え直さず、右文脈つきの要求もしない。
        // 右文脈なしで失敗した (null) ときも右文脈つきで試す。かなだけのときは、変換エンジンへの要求が右文脈の分だけ増える (左文脈ありなら 2 回)
        var parts = Request(null);
        if (right is not null && _converter is IRightContextConverter && (parts is null || parts.Count > 0 && parts.All(c => IsKanaOnly(c.Text)))) parts = Request(right) ?? parts;
        // 文節に区切れなかったときは、全体を 1 文節にする。この 1 文節は変換エンジンの区切りではない (failed で呼び出し元に知らせる)
        failed = parts is null;
        parts ??= [new ConversionClause(kana, _converter.Convert(kana) ?? kana)];
        // 単位・英単語・登録した語のすぐ後ろの助詞は、前に語があると伝えて頼み直した答えを使う (5kg竹 → 5kgだけ。要件 144)
        TypedWordFollower? follower = null;
        if (!failed) parts = ConvertAfterTypedWord(kana, parts, _typedBefore, out follower) ?? parts;
        // 数字のすぐ後ろの 円・人・個 も、同じように頼み直す (1,980塩 → 1,980円。要件 149)
        if (!failed && follower is null) parts = ConvertAfterNumber(kana, parts, context) ?? parts;
        // 数字のすぐ後ろの 万・億・兆 + 助詞 (3マンの → 3万の。要件 155)
        if (!failed) parts = ScalesAfterNumber(kana, parts);
        // 読み全体が補助辞書・絵文字の辞書の語 (かんがえるかお → 🤔) なら、文節に分けずに 1 つの文節にして候補を出す。
        if (parts.Count > 1 && _options.Candidates?.Contains(kana) == true)
        {
            parts = [new ConversionClause(kana, string.Concat(parts.Select(p => p.Text)))];
        }
        parts = JoinSmallKana(parts);
        var clauses = parts.Select(p =>
        {
            var normalized = NormalizeHalfWidth(p.Text, p.Reading);
            return fullCandidates || _hiddenConversions.Contains(p.Reading, normalized)
                ? JapaneseClause(p.Reading, normalized)
                : new Clause(p.Reading, false, Distinct(normalized) is { Count: > 0 } single ? single : [p.Reading]);
        }).ToList();
        var start = 0;
        for (var i = 0; i < clauses.Count; start += clauses[i].Reading.Length, i++)
        {
            var others = string.Concat(clauses.Where((_, k) => k != i).Select(c => c.Text));
            var surrounding = (PrecedingForConversion ?? "") + others + (_followingText ?? "");
            // 数字のすぐ後ろの かける・わる は × ÷ (3かける4 → 3×4)。覚えた変換より優先する。たす・ひく などは記号を候補の 2 番目に足す (本家 #321・#293)
            var math = AddMathSymbol(clauses, i);
            // 助詞と決めた文節 (16GB|しか) には、同じ読みで覚えた変換 (しか → 鹿) を使わない。使ってよい覚えた変換 (迄・紗英) は TypedWordFollower の表にある (要件 144)
            var learned = _options.History?.Get(clauses[i].Reading);
            if (i == 0 && learned is not null && follower?.PrefersLearned(learned) == false) learned = null;
            // 数字のすぐ後ろの数えることば (10|枚) には、同じ読みで覚えた別の字 (まい → 舞) を使わない。候補の 2 番目に残す (要件 155)
            var yielded = learned is not null && WordAfterNumber.Yields(clauses[i].Reading, clauses[i].Text, learned) && !WordAfterNumber.StartsWithPersonName(clauses[i].Reading) && !WordAfterNumber.StartsWithPersonName(kana[start..]) && LearnedYieldsAfter(_typedBefore + kana[..start]) ? learned : null;
            if (yielded is not null) learned = null;
            var preferred = math ?? _options.ContextRules?.Choose(clauses[i].Reading, surrounding) ?? learned;
            // 変換エンジンは、文節が「から」だけだと記号 (～) にしてしまう。記号だけの変換結果は、ひらがなの後ろに回す。
            preferred ??= IsSymbolOnly(clauses[i].Text) && clauses[i].Reading.All(c => c is >= 'ぁ' and <= 'ゖ') ? clauses[i].Reading : null;
            // 英単語に挟まれて助詞だけの文節になると、変換エンジンは漢字にしてしまう (github + に + push → 二)。助詞はかなのまま。
            preferred ??= Particles.Contains(clauses[i].Reading) && clauses[i].Text != clauses[i].Reading ? clauses[i].Reading : null;
            // カタカナの語の後ろの「っ」で始まる文節 (スパイダーマ + っ！) は、カタカナの「ッ」にする (スパイダーマッ！)。
            preferred ??= i > 0 && clauses[i].Text.StartsWith('っ') && clauses[i - 1].Text is [.., var last] && last is >= 'ァ' and <= 'ヺ' or 'ー'
                ? "ッ" + clauses[i].Text[1..] : null;
            // 文頭・記号の後ろの「え、」「え？」(聞き返し) を、変換エンジンは 得 にしてしまう (得、知らん)。かなのまま
            preferred ??= IsInterjection(clauses, i) ? clauses[i].Reading : null;
            // がち (ガチで) を、変換エンジンは 勝ち にしてしまう (勝ちでやばい)。勝ち の読みは かち なので、がち は ガチ にする
            preferred ??= clauses[i].Reading.StartsWith("がち", StringComparison.Ordinal) && clauses[i].Text.StartsWith("勝ち", StringComparison.Ordinal)
                ? "ガチ" + clauses[i].Text["勝ち".Length..] : null;
            if (preferred is not null) Prefer(clauses[i], preferred);
            if (yielded is not null && fullCandidates) OfferSecond(clauses[i], yielded);
        }
        return clauses;
    }

    /// <summary>
    /// 単位・英単語・登録した語のすぐ後ろの助詞 (5kg|だけ) の答え (要件 144)。parts (今の答え) のままでよければ null。
    /// 変換エンジンは前に語があることを知らず、単独の語 (竹) と答える。読みの頭に英字を 1 文字付けて頼み直すと、語の後ろの助詞と読む。
    /// 頼み直した答えは、決めた助詞で始まるときだけ使う (いつも使うと、早く起きる → は約起きる のように、関係のない文が崩れる)。決まりは <see cref="TypedWordFollower"/>。
    /// Zenzai が ON のときは、変換エンジンが前の文字を見て答えるので、何もしない。
    /// </summary>
    /// <param name="typedBefore">変換する読みのすぐ前の文字。</param>
    /// <param name="follower">1 つ目の文節が助詞と決まったときの、その決まり。</param>
    private IReadOnlyList<ConversionClause>? ConvertAfterTypedWord(string kana, IReadOnlyList<ConversionClause> parts, string typedBefore, out TypedWordFollower? follower)
    {
        follower = null;
        var before = TypedWordFollower.Before(typedBefore);
        if (before == TypedWord.None || parts.Count == 0 || _options.WideConversionContext()) return null;
        // 答えは、見える形で比べる: 助詞だけの文節 (間で) は、後の決まり (Particles) で かな (まで) になる
        static string Shown(IEnumerable<ConversionClause> clauses) => string.Concat(clauses.Select(c => Particles.Contains(c.Reading) ? c.Reading : c.Text));
        var shown = Shown(parts);
        if (TypedWordFollower.Find(kana, shown, before) is not { } found) return ConvertSuffixAfterWord(kana, shown, typedBefore);
        if (found.IsAnswer(shown))
        {
            follower = found;
            return null;
        }
        if (found.KeepsShown(shown, before)) return null;
        if (EngineClauses(TypedWordHead + kana, null) is not { } asked || WithoutHead(asked, TypedWordHead) is not { Count: > 0 } answer) return null;
        if (!found.Accepts(Shown(answer), shown, before)) return null;
        follower = found;
        return answer;
    }

    /// <summary>
    /// 登録した語・英単語のすぐ後ろの さん・様・版・用 など (香坂|さんは) の答え (要件 152)。今の答え (shown) のままでよければ null。
    /// 頼み方は <see cref="ConvertAfterTypedWord"/> と同じで、読みの頭に語を付けて頼み直す。決まりは <see cref="SuffixAfterWord"/>。
    /// 覚えた変換 (自分で選んだ 山は) は、今までどおり先に出す。
    /// </summary>
    private IReadOnlyList<ConversionClause>? ConvertSuffixAfterWord(string kana, string shown, string typedBefore)
    {
        if (SuffixAfterWord.Find(kana, shown, _registeredBefore, typedBefore) is not { } suffix) return null;
        if (EngineClauses(suffix.Head.Reading + kana, null) is not { } asked || WithoutHead(asked, suffix.Head.Reading, suffix.Head.Text) is not { Count: > 0 } answer) return null;
        if (!suffix.Accepts(string.Concat(answer.Select(c => c.Text)))) return null;
        return suffix.MayBePlaceName && _registeredBefore is { } word && EngineClauses(word.Reading + kana, null) is { } whole
            && SuffixAfterWord.IsPlaceName(string.Concat(whole.Select(c => c.Text)), shown, word) ? null : answer;
    }

    /// <summary>頼み直すときに、読みの頭に付ける字。打った語をそのまま付けると、数字で終わる語 (h264・iphone15) の後ろで 岳・子か になるので、いつも同じ英字にする。</summary>
    private const string TypedWordHead = "A";

    /// <summary>
    /// 読み head (字は headText。省くと head と同じ) を付けて頼んだ答えから、head の分を外す (Aだけ=Aだけ → だけ=だけ、A=A|しかない=しかない → しかない=しかない、たなかしは=田中氏は → しは=氏は)。
    /// head が別の字に変わっていて外せなければ null。
    /// </summary>
    private static List<ConversionClause>? WithoutHead(IReadOnlyList<ConversionClause> clauses, string head, string? headText = null)
    {
        headText ??= head;
        if (clauses.Count == 0) return null;
        var first = clauses[0];
        var text = NormalizeHalfWidth(first.Text, first.Reading);
        if (!first.Reading.StartsWith(head, StringComparison.Ordinal) || !text.StartsWith(headText, StringComparison.Ordinal)) return null;
        // 頭だけの文節なら捨てる
        if (first.Reading.Length == head.Length) return text.Length == headText.Length ? [.. clauses.Skip(1)] : null;
        return [new ConversionClause(first.Reading[head.Length..], text[headText.Length..]), .. clauses.Skip(1)];
    }

    /// <summary>
    /// 数字のすぐ後ろの数えることば (1,980|えん) の答え (要件 149)。parts (今の答え) のままでよければ null。
    /// <see cref="ConvertAfterTypedWord"/> と同じ考えで、読みの頭に数字を付けて頼み直し、数えることばとして読めるときだけ使う。決まりは <see cref="CounterAfterNumber"/>。
    /// Zenzai が ON でも、1,980えん・1,000兼 のような誤りが残るので、頼み直す。
    /// </summary>
    /// <param name="context">parts を頼んだときの文脈。</param>
    private IReadOnlyList<ConversionClause>? ConvertAfterNumber(string kana, IReadOnlyList<ConversionClause> parts, string? context)
    {
        var kind = CounterBefore(_typedBefore);
        if (!CounterAfterNumber.Asks(kana, parts, kind, _options.WideConversionContext())) return null;
        var asked = context is null ? EngineClauses(CounterAfterNumber.Head + kana, null) : ConvertWithContext(CounterAfterNumber.Head + kana, context);
        return asked is not null && WithoutHead(asked, CounterAfterNumber.Head) is { Count: > 0 } answer && CounterAfterNumber.Accepts(parts, answer, kind) ? answer : null;
    }

    /// <summary>数量の数字のすぐ後ろの 万・億・兆 + 助詞の文節を直した文節 (要件 155)。変換エンジンには頼まない。決まりは <see cref="WordAfterNumber.Scale"/>。</summary>
    private IReadOnlyList<ConversionClause> ScalesAfterNumber(string kana, IReadOnlyList<ConversionClause> parts)
    {
        List<ConversionClause>? result = null;
        var start = 0;
        for (var i = 0; i < parts.Count; start += parts[i].Reading.Length, i++)
        {
            var (reading, text) = (parts[i].Reading, parts[i].Text);
            // 数字と 1 つの文節になっていることもある (3まんまで)
            var digits = reading.TakeWhile(char.IsAsciiDigit).Count();
            if (text.Length < digits) continue;
            if (WordAfterNumber.Scale(reading[digits..], text[digits..], i + 1 < parts.Count ? parts[i + 1].Text : "") is not { } scale) continue;
            if ((CounterBefore(_typedBefore + kana[..(start + digits)]) & NumberKind.Amount) == 0) continue;
            result ??= [.. parts];
            result[i] = new ConversionClause(reading, text[..digits] + scale);
        }
        return result ?? parts;
    }

    /// <summary>
    /// 登録した語で割った読み (pieces) から、数量の数字のすぐ後ろの数えることばに当たった語 (3|健|と) を外す (要件 155)。外した語は、前後の読みとつなげて変換エンジンに渡す。
    /// 外すのは、読みが数えることばとちょうど同じで、すぐ後ろが敬称でなく、変換エンジンの答えが数えることば (3|件と) のときだけ。
    /// 先に確定した数字の後ろでは外さない (名前が続くこともあり、見分けられない)。
    /// </summary>
    /// <param name="yielded">外した語。鍵は読みの中の位置。</param>
    private List<(string Reading, string? Word)> WithoutWordsAfterNumber(string kana, List<(string Reading, string? Word)> pieces, bool fullCandidates, out Dictionary<int, (string Reading, string Text)> yielded)
    {
        yielded = [];
        List<Clause>? engine = null;
        var end = 0;
        foreach (var (reading, word) in pieces)
        {
            var start = end;
            end += reading.Length;
            if (word is null || !WordAfterNumber.IsCounterReading(reading) || WordAfterNumber.StartsWithPersonName(kana[start..]) || (CounterBefore(_typedBefore + kana[..start]) & NumberKind.Amount) == 0) continue;
            engine ??= ConvertWithEngine(kana, fullCandidates);
            var at = 0;
            var clause = engine.FirstOrDefault(c => (at += c.Reading.Length) - c.Reading.Length == start);
            if (clause is not null && clause.Reading.StartsWith(reading, StringComparison.Ordinal) && WordAfterNumber.Yields(clause.Reading, clause.Text, word + clause.Reading[reading.Length..])) yielded[start] = (reading, word);
        }
        if (yielded.Count == 0) return pieces;
        var result = new List<(string Reading, string? Word)>();
        end = 0;
        foreach (var (reading, word) in pieces)
        {
            var kept = yielded.ContainsKey(end) ? null : word;
            end += reading.Length;
            if (kept is null && result.Count > 0 && result[^1].Word is null) result[^1] = (result[^1].Reading + reading, null);
            else result.Add((reading, kept));
        }
        return result;
    }

    /// <summary>
    /// すぐ前の文字 (before) が、覚えた変換より数えることばを優先する数字で終わるか (要件 155): 整数・小数・量の範囲。先に確定した整数・小数も含む (西暦は除く)。
    /// 分数 (1/2) と月日に見える小数 (12.25) は、日付のことがある (1/2健と会う) ので含まない。
    /// </summary>
    private bool LearnedYieldsAfter(string before) =>
        CounterBefore(before) is not (NumberKind.None or NumberKind.Year) && (CounterAfterNumber.Before(before, committed: false) & NumberKind.Amount) != 0;

    /// <summary>候補の 2 番目に text を置く。候補の一覧を広げても、変換エンジンの候補の後ろに回さない。Delete で外した語は出さない。</summary>
    private void OfferSecond(Clause clause, string text)
    {
        if (clause.Text == text || _hiddenConversions.Contains(clause.Reading, text)) return;
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), text);
        (clause.Raised ??= []).Add(text);
    }

    /// <summary>すぐ前の文字 (before) の、終わりの数字の種類。すべて確定済みの文字なら、量とは限らない (iOS 18 この問題)。</summary>
    private NumberKind CounterBefore(string before) => CounterAfterNumber.Before(before, committed: before == PrecedingWordText);

    /// <summary>
    /// 計算の言葉 (かける・わる …) で始まる文節の読み。前に数字が付いていてもよい (3かける)。後ろには何が続いてもよい
    /// (azooKey は 3|かける4は12 のように、かけるの後ろの数字と助詞まで 1 つの文節にする)。
    /// </summary>
    [GeneratedRegex(@"^(?<a>(?:[0-9０-９]+(?:[.．][0-9０-９]+)?)?)(?<op>かける|わる|たす|ひく|ぷらす|まいなす|いこーる)(?<rest>.*)$", RegexOptions.Singleline)]
    private static partial Regex MathOperator();

    private static bool IsDigit(char c) => char.IsAsciiDigit(c) || c is >= '０' and <= '９';

    private static readonly char[] MathSymbols = ['×', '÷', '+', '＋', '-', '－', '−', '=', '＝'];

    /// <summary>
    /// 数字のすぐ後ろの計算の言葉の文節に、記号の候補を足す (3かける4 → 3×4、1たす1 → 1+1: 本家 #321・#293)。
    /// かける・わる は、前が数字で、後ろが数字か文の終わりのときだけ記号を最初の候補にする (その文字列を返す)。
    /// 後ろに言葉が続く (3かける人、10わるい) ときは動詞なので動かさない。
    /// たす・ひく などは動詞 (足す・引く) のことも多いので、2 番目の候補に足すだけ (null を返す)。変換エンジンの一覧の後ろに回らないよう、印を付ける (<see cref="Clause.Raised"/>)。
    /// 5分かける・3時間かける のように、数字と かける の間に単位があれば前が数字ではないので何もしない。
    /// + - = の全角・半角は、前の数字に合わせる。
    /// </summary>
    private string? AddMathSymbol(List<Clause> clauses, int i)
    {
        var clause = clauses[i];
        if (clause.IsEnglish || clause.Candidates.Count == 0 || MathOperator().Match(clause.Reading) is not { Success: true } match) return null;
        var digits = match.Groups["a"].Value;
        var rest = match.Groups["rest"].Value;
        var before = digits.Length > 0 ? digits : i > 0 ? clauses[i - 1].Text : PrecedingForConversion ?? "";
        if (before.Length == 0 || !IsDigit(before[^1])) return null;
        // 数字の前が英字 (mp3・A4) なら、数ではなく名前の一部
        var start = before.Length;
        while (start > 0 && (IsDigit(before[start - 1]) || before[start - 1] is '.' or '．')) start--;
        if (start > 0 && char.IsAsciiLetter(before[start - 1])) return null;
        var op = match.Groups["op"].Value;
        // 後ろが数字で始まるか、文の終わりか (かける人・わるい・かけるなら のように言葉が続くなら動詞)
        var numeric = rest.Length > 0 ? IsDigit(rest[0])
            : i + 1 < clauses.Count ? clauses[i + 1].Text is [var head, ..] && IsDigit(head)
            : _followingText is not [var following, ..] || !char.IsLetter(following);
        if (!numeric) return null;
        var full = !char.IsAsciiDigit(before[^1]);
        var symbol = op switch
        {
            "かける" => "×",
            "わる" => "÷",
            "たす" or "ぷらす" => full ? "＋" : "+",
            "ひく" or "まいなす" => full ? "－" : "-",
            _ => full ? "＝" : "=",
        };
        // 変換エンジンの文字列のうち、動詞の部分 (掛ける・書ける・悪) だけを記号にする。後ろの数字・助詞 (4は12) はそのまま
        var engine = clause.Candidates[0];
        var lead = 0;
        if (digits.Length > 0) while (lead < engine.Length && (IsDigit(engine[lead]) || engine[lead] is '.' or '．')) lead++;
        var tailStart = rest.Length == 0 ? engine.Length : lead;
        while (tailStart < engine.Length && !IsDigit(engine[tailStart])) tailStart++;
        var tail = rest.Length == 0 ? "" : tailStart < engine.Length ? engine[tailStart..] : rest;
        var text = engine[..lead] + symbol + tail;
        if (op is "かける" or "わる") return text;
        // たす・ひく: 変換エンジンがすでに記号を最初にしていれば足さない
        if (engine.IndexOfAny(MathSymbols) >= 0) return null;
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(Math.Min(1, clause.Candidates.Count), text);
        (clause.Raised ??= []).Add(text);
        return null;
    }

    /// <summary>計算の言葉の文節で、記号の候補 (×、+) を選んだか。学習しない (覚えると 電話をかける まで × になる)。</summary>
    private static bool IsMathSymbolChoice(Clause clause) =>
        MathOperator().Match(clause.Reading) is { Success: true } match && (match.Groups["rest"].Value is not [var head, ..] || IsDigit(head))
        && clause.Text.IndexOfAny(MathSymbols) >= 0;

    /// <summary>する の活用 (した・して・しない・しよう・したい …) で始まる読み。</summary>
    private static readonly string[] SuruForms = ["する", "すれ", "した", "して", "しま", "しな", "しよ", "しと", "しちゃ", "しろ", "され", "させ", "せず"];

    /// <summary>英単語の後ろの、する の活用の文節を、変換エンジンが漢字で始めた (した → 下、したい → 死体、しよう → 使用)。</summary>
    private static bool IsSuruAfterEnglish(Clause clause) =>
        SuruForms.Any(clause.Reading.StartsWith) && clause.Text.Length > 0 && !IsKana(clause.Text[0]) && clause.Text != clause.Reading;

    private static readonly HashSet<char> SentencePunctuation = ['、', '。', '，', '．', ',', '.', '！', '？', '!', '?', '…', '‥', '「', '」', '(', ')', '（', '）', ' ', '　'];

    /// <summary>
    /// 文節が「え」だけ (後ろに記号が付いていてもよい) で、文の頭か記号の後ろにあり、後ろが記号か文の終わりか。
    /// こういう「え」は聞き返し・驚き (え、しらん) で、絵 や 得 ではない。
    /// </summary>
    private bool IsInterjection(List<Clause> clauses, int i)
    {
        var reading = clauses[i].Reading;
        if (reading.Length == 0 || reading[0] != 'え' || !reading.Skip(1).All(SentencePunctuation.Contains) || clauses[i].Text == reading) return false;
        var before = i > 0 ? clauses[i - 1].Text : PrecedingForConversion ?? "";
        if (before.Length > 0 && !SentencePunctuation.Contains(before[^1])) return false;
        if (reading.Length > 1) return true;
        return i + 1 == clauses.Count || clauses[i + 1].Text is [var next, ..] && SentencePunctuation.Contains(next);
    }

    /// <summary>
    /// 小書きのかな (ぃ ぇ ゃ …) で始まる文節は前の文節とつなげる。小書きのかなから始まる語は無いので、
    /// 変換エンジンの知らない語を区切り間違えたもの (こうぃ → 光|ぃ)。つなげた読みは、その文節だけで変換し直す
    /// (こうぃ → コウィ。wi で打っていれば こゐ も候補に出る)。
    /// </summary>
    private IReadOnlyList<ConversionClause> JoinSmallKana(IReadOnlyList<ConversionClause> parts)
    {
        if (!parts.Skip(1).Any(p => p.Reading.Length > 0 && SmallKana.Contains(p.Reading[0]))) return parts;
        var joined = new List<ConversionClause>();
        foreach (var part in parts)
        {
            if (joined.Count > 0 && part.Reading.Length > 0 && SmallKana.Contains(part.Reading[0]))
            {
                var reading = joined[^1].Reading + part.Reading;
                // 変換しても漢字の後ろに小書きのかなが残る (光ぃ) なら、カタカナ (コウィ) にする。
                var text = Convert(reading);
                if (Enumerable.Range(1, Math.Max(0, text.Length - 1)).Any(i => SmallKana.Contains(text[i]) && !IsKana(text[i - 1]))) text = CompositionText.ToKatakana(reading);
                joined[^1] = new ConversionClause(reading, text);
            }
            else joined.Add(part);
        }
        return joined;
    }

    private const string SmallKana = "ぁぃぅぇぉゃゅょゎァィゥェォャュョヮ";

    private static bool IsKana(char c) => c is (>= 'ぁ' and <= 'ゖ') or (>= 'ァ' and <= 'ヺ') or 'ー';

    /// <summary>
    /// 文脈付きと文脈なしの両方で変換し、文節の区切りが同じなら文脈付き (漢字の選び方だけが文脈で変わる: この本は + あつい → 厚い)、
    /// 区切りまで変わるなら文脈なしを使う。前に同じ語があると、統計変換エンジンは文脈に引きずられて区切りを変えてしまうため
    /// (「記号等」含め、 + きごうとう → き|ごうとう → 気強盗)。
    /// ただし広い文脈 (Mac の Zenzai ON) はニューラル変換で文脈による区切り崩れが起きないため、2 回比較を省いて文脈あり 1 回で返す (失敗時のみ文脈なしへフォールバック)。
    /// </summary>
    /// 右文脈 (right) は、比べる両方の要求に同じものを付ける (片方だけだと、右文脈で区切りが変わったときに右文脈なしの結果に落ちる)。
    private IReadOnlyList<ConversionClause>? ConvertWithContext(string kana, string context, string? right = null)
    {
        // 文脈を使わないエンジン (Zenzai が OFF の azooKey) は、文脈を付けても同じ答えなので、付けずに 1 回だけ頼む (要件 165)
        if (_converter is IContextOptionalConverter { UsesContext: false }) return EngineClauses(kana, null, right);
        var withContext = EngineClauses(kana, context, right);
        if (_options.WideConversionContext() && withContext is not null) return withContext;
        var plain = EngineClauses(kana, null, right);
        if (withContext is null || plain is null) return withContext ?? plain;
        return withContext.Select(c => c.Reading).SequenceEqual(plain.Select(c => c.Reading)) ? withContext : plain;
    }

    /// <summary>
    /// 変換エンジンに渡す文脈: キャレットの前の確定済みの文字のうち、同じ文の日本語の部分 (最大 10 文字)。
    /// 広い文脈 (Zenzai のとき。<see cref="CompositionOptions.WideConversionContext"/>) が ON なら、文をまたいで最後の改行より後ろの日本語 (最大 20 単位)。
    /// </summary>
    private string? ConversionContext() =>
        _chunkContext.Active ? _chunkContext.Text : _options.WideConversionContext() ? WideContextOf(PrecedingForConversion) : ContextOf(PrecedingForConversion);

    /// <summary>
    /// 広い文脈 (要件 017): 最後が日本語のとき、最後の改行より後ろの末尾 20 文字。「。！？」では切らない (前の文も手がかりにする)。
    /// 20 は Swift が入力欄から読む範囲 (UTF-16 の 20 単位) と同じ。改行より前は別の段落・別の発言なので混ぜない。
    /// </summary>
    private static string? WideContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || LanguageOf(text) != false) return null;
        text = text[(text.LastIndexOfAny(NewLines) + 1)..].Trim();
        if (text.Length > WideContextLength) text = text[^WideContextLength..];
        // サロゲートペアの途中から始めない。ここで切ったときだけでなく、自分の確定の記録 (_lastCommitText) もサロゲートを見ずに 20 単位で切ってある
        if (text.Length > 0 && char.IsLowSurrogate(text[0])) text = text[1..];
        return text.Length == 0 ? null : text;
    }

    private const int WideContextLength = 20;

    /// <summary>
    /// 変換エンジンに渡す右文脈 (要件 051): 広い文脈が ON (Zenzai が ON で Mozc でない) のとき、キャレットの後ろの確定済みの文字のうち、
    /// 最初の改行より前の先頭 20 単位。英字で始まる・空白だけ・長い読みの途中の区切りは渡さない (null)。
    /// </summary>
    private string? RightConversionContext() =>
        _notLastChunk || _text.ConvertingBeforeMore || !_options.WideConversionContext() ? null : RightContextOf(_followingText);

    internal static string? RightContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var newline = text.IndexOfAny(NewLines);
        if (newline >= 0) text = text[..newline];
        if (text.Length > WideContextLength) text = text[..WideContextLength];
        // サロゲートペアの途中で終わらない
        if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text = text[..^1];
        if (string.IsNullOrWhiteSpace(text) || LanguageOfStart(text) == true) return null;
        return text;
    }

    /// <summary>空でなく、ひらがな・カタカナ (半角を含む)・長音・濁点/半濁点だけでできているか (要件 051: 右文脈を使うかの判定)。</summary>
    internal static bool IsKanaOnly(string text) =>
        text.Length > 0 && text.All(c => c is (>= '\u3041' and <= '\u309F') or (>= '\u30A0' and <= '\u30FF') or (>= '\uFF66' and <= '\uFF9F'));

    /// <summary>広い文脈で改行とみなす文字。LF・CR に加えて、Unicode の行区切り (U+2028)・段落区切り (U+2029)・垂直タブ (U+000B。Word の行区切り)。OFF の文脈 (<see cref="SentenceEnds"/>) は今までどおり。</summary>
    private static readonly char[] NewLines = ['\n', '\r', '\u2028', '\u2029', '\v'];

    private string? ContextOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || LanguageOf(text) != false) return null;
        var start = text.LastIndexOfAny(SentenceEnds);
        text = text[(start + 1)..].Trim();
        if (text.Length > 10) text = text[^10..];
        // サロゲートペアの途中から始めない (要件 024)。ここで切ったときだけでなく、自分の確定の記録 (_lastCommitText) が 20 単位で切ってあるときもある
        if (text.Length > 0 && char.IsLowSurrogate(text[0])) text = text[1..];
        return text.Length == 0 ? null : text;
    }

    private static readonly char[] SentenceEnds = ['。', '！', '？', '\n', '\r'];

    private static readonly HashSet<string> Particles = ["は", "が", "を", "に", "で", "と", "も", "へ", "の", "や", "か", "から", "まで", "より"];

    // コードポイントで見る (要件 024)。𠮷・𩸽 は UTF-16 では 2 単位 (サロゲート) で、char.IsLetterOrDigit は false を返す。単独のサロゲートは U+FFFD (記号) で数える
    private static bool IsSymbolOnly(string text) => text.Length > 0 && !text.EnumerateRunes().Any(Rune.IsLetterOrDigit);

    private void Prefer(Clause clause, string text)
    {
        // 変換中の Delete で外した語は、文脈ルール・履歴・エンジンの元の区切りが選んでも、先頭に戻さない (要件 072)
        if (_hiddenConversions.Contains(clause.Reading, text)) return;
        clause.BeforePreferred ??= clause.Candidates.FirstOrDefault();
        clause.Candidates.Remove(text);
        clause.Candidates.Insert(0, text);
        clause.Index = 0;
    }

    /// <summary>英語の区間のすぐ後ろの読みを変換した文節なら (afterEnglish)、最初の文節に印を付ける (<see cref="Clause.AfterEnglish"/>)。渡した一覧をそのまま返す。</summary>
    private static List<Clause> MarkAfterEnglish(List<Clause> clauses, bool afterEnglish)
    {
        if (!afterEnglish || clauses.Count == 0) return clauses;
        clauses[0].AfterEnglish = true;
        KeepDigitsAfterEnglish(clauses[0]);
        return clauses;
    }

    /// <summary>
    /// 英語の区間のすぐ後ろの数字 (file1 の 1) は、数字だけを変換して覚えた字 (1 → ①) と文脈の規則で、1 番目を替えない (要件 141)。
    /// 替える前の 1 番目 (打ったままの数字) に戻し、覚えた字は 2 番目にする。替えていないとき (覚えていない人) は、何もしない。
    /// 損: STEP① のように、英字の後ろにわざと丸数字を付ける人は、毎回選ぶことになる。
    /// 見えている英字では決めない: かなで打った語の変換結果 (①|Excelで) や、確定済みの英字・固定した文節の後ろまで広げると、箇条書きの ① が 1 になる。
    /// </summary>
    private static void KeepDigitsAfterEnglish(Clause clause)
    {
        if (!clause.IsDigitsAfterEnglish || clause.BeforePreferred is not { } first) return;
        (clause.Raised ??= []).Add(clause.Text);
        clause.Candidates.Remove(first);
        clause.Candidates.Insert(0, first);
    }

    /// <summary>
    /// 文節の候補: 文の中での変換結果 → その文節だけでの変換結果 → 補助辞書の同音異義語 → ひらがな → カタカナ
    /// → 日付・時刻 (いま・なう・きょう)。
    /// </summary>
    private Clause JapaneseClause(string reading, string? inContext)
    {
        var candidates = JapaneseCandidates(reading, inContext, out var dateTexts);
        return new Clause(reading, false, candidates) { DateTimeTexts = dateTexts };
    }

    private List<string> JapaneseCandidates(string reading, string? inContext) => JapaneseCandidates(reading, inContext, out _);

    /// <param name="dateTexts">日付・時刻の分岐が作って、実際に候補へ足した文字列 (通常語として先にあったものは入れない)。なければ null。</param>
    private List<string> JapaneseCandidates(string reading, string? inContext, out HashSet<string>? dateTexts)
    {
        dateTexts = null;
        // ユーザー辞書に登録した単語は、文の中での変換結果の次に出す (文節の区切りを変えて読みが一致したときなど)。
        var candidates = Distinct(inContext);
        foreach (var word in _options.UserDictionary?.Lookup(reading) ?? []) if (!candidates.Contains(word)) candidates.Add(word);
        if (Convert(reading) is var standalone && !candidates.Contains(standalone)) candidates.Add(standalone);
        // 専門用語集の読みの短い語 (候補追加型) は、候補に足すだけ (強制しない)。
        foreach (var term in _options.UserDictionary?.LookupTermCandidates(reading) ?? []) if (!candidates.Contains(term)) candidates.Add(term);
        foreach (var extra in _options.Candidates?.Lookup(reading) ?? [])
        {
            if (!candidates.Contains(extra)) candidates.Add(extra);
        }
        foreach (var kana in new[] { reading, CompositionText.ToKatakana(reading), CompositionText.ToHalfWidthKatakana(reading) })
        {
            if (!candidates.Contains(kana)) candidates.Add(kana);
        }
        // 日付・時刻 (いま・なう・きょう) は、かなの後ろに出す (いつもの候補の並びは変えない)
        var times = TimeCandidates(reading, out var isDateTime);
        foreach (var time in times)
        {
            if (candidates.Contains(time)) continue;
            candidates.Add(time);
            if (isDateTime) (dateTexts ??= new HashSet<string>(StringComparer.Ordinal)).Add(time);
        }
        return FilterHidden(reading, candidates);
    }

    /// <summary>
    /// 変換中の Delete で外した (読み, 文字) を候補から除く (要件 072)。外した語を 1 つずつ、外したあとの先頭の普通の語がかな系でないときだけ除く
    /// (<see cref="CanHide"/>)。<paramref name="keep"/> は今選んでいる候補で、外さない。
    /// </summary>
    private List<string> FilterHidden(string reading, List<string> candidates, string? keep = null)
    {
        if (_hiddenConversions.Count == 0) return candidates;
        var result = candidates;
        foreach (var candidate in candidates)
        {
            if (candidate == keep || !_hiddenConversions.Contains(reading, candidate) || !CanHide(reading, result, candidate)) continue;
            result = result.Where(c => c != candidate).ToList();
        }
        // 先頭の語を外したときは、飛ばした英単語・絵文字・記号ではなく、守りが見た普通の語を先頭にする (資格 を外すと □ でなく 四角。要件 140)
        if (result[0] != candidates[0] && FirstOrdinary(reading, result) is { } first)
        {
            result.Remove(first);
            result.Insert(0, first);
        }
        return result;
    }

    /// <summary>
    /// <paramref name="text"/> を候補から外してよいか: 外したあとの先頭の普通の語 (<see cref="FirstOrdinary"/>) が、かな系 (読みそのもの・カタカナ・半角カタカナ) でないときだけ。
    /// 外すと先頭がかな系になるとき (読みのままのひらがなしか残らないとき) は、外さない。
    /// 外す語 <paramref name="text"/> 自体がかな系 (読み・カタカナ・半角カタカナ) のときも外さない (逃げ道。外すと起動中ずっと戻らない)。
    /// 損: おかしな変換 (等ラベル) を外して、同梱の英単語 (Laravel) を先頭にすることはできない (候補の一覧からは選べる。選べば、次から先頭に出る)。
    /// </summary>
    private bool CanHide(string reading, List<string> candidates, string text) =>
        !IsKanaLike(reading, text) && FirstOrdinary(reading, candidates, except: text) is { } first && !IsKanaLike(reading, first);

    /// <summary>同梱の英単語・絵文字・記号 (<see cref="IsBundledEnglishOrSymbol"/>) を飛ばした、先頭の候補。無ければ null。</summary>
    private string? FirstOrdinary(string reading, List<string> candidates, string? except = null) =>
        candidates.FirstOrDefault(c => c != except && !IsBundledEnglishOrSymbol(reading, c));

    /// <summary>
    /// 変換中の Delete の守りが「ほかの語が残っている」と数えない候補か (要件 140): 同梱の語 (補助辞書・絵文字・専門用語集・語句) のうち、絵文字・顔文字と、
    /// かなも漢字も無いもの (英単語・数字・記号)。数えると、何度も を 1 回外した後は打っただけで NANDも、時計を は ⏰を になる。語尾 (を・では など) は外して見る。
    /// 登録した語と、変換エンジンの 1 番目の答えは、同じ文字でも数える (登録した 国際標準 を外すと、変換エンジンの答えの ISO が先頭に来る)。
    /// </summary>
    private bool IsBundledEnglishOrSymbol(string reading, string candidate)
    {
        var dictionary = _options.UserDictionary;
        if (candidate == Convert(reading) || dictionary?.LookupUserWords(reading).Contains(candidate) == true) return false;
        foreach (var ending in CandidateDictionary.AllEndings)
        {
            if (!reading.EndsWith(ending, StringComparison.Ordinal) || !candidate.EndsWith(ending, StringComparison.Ordinal)) continue;
            var (stem, word) = (reading[..^ending.Length], candidate[..^ending.Length]);
            if (_options.Candidates?.IsEnglishOrSymbol(stem, word) == true) return true;
            if (dictionary is not null && !CandidateDictionary.HasKanaOrKanji(word) &&
                (dictionary.LookupTermCandidates(stem).Contains(word) || dictionary.Lookup(stem).Contains(word))) return true;
        }
        return false;
    }

    /// <summary>読みそのもの・カタカナ・半角カタカナか (要件 072 の「かな系」)。</summary>
    private static bool IsKanaLike(string reading, string text) =>
        text == reading || text == CompositionText.ToKatakana(reading) || text == CompositionText.ToHalfWidthKatakana(reading);

    /// <summary>文節の候補に、この入力でクリップボードから出した文字があれば、その文節に印を付ける。</summary>
    private void MarkClipboardChoice(Clause clause)
    {
        if (_clipboardCandidate is not { } clip) return;
        if (clause.Candidates.Contains(clip)) clause.ClipboardText = clip;
    }

    /// <summary>この文節で、クリップボードから出した候補を選んでいるか (選んだ候補は学習しない)。</summary>
    private static bool IsClipboardChoice(Clause clause) => clause.ClipboardText is { } clip && clause.Text == clip;

    /// <summary>今の時刻を表す読み (本家 #208)。</summary>
    private static readonly HashSet<string> NowReadings = ["いま", "なう"];

    private static readonly string[] WeekDays = ["日", "月", "火", "水", "木", "金", "土"];

    /// <summary>クリップボードの文字を候補に出す読み (本家 #807)。</summary>
    // 長音は、- を打ったとき (ぼーど) と o を続けたとき (ぼおど) の両方がある。
    private static readonly HashSet<string> ClipboardReadings = ["くりっぷぼーど", "くりっぷぼおど", "ぺーすと", "ぺえすと"];

    /// <summary>
    /// クリップボードの文字から、候補に出せる 1 行を取り出す。先頭の改行を飛ばし、次の改行までを前後の空白を除いて返す。
    /// 空・200 文字より長い・制御文字を含むときは null (本家 #807)。
    /// </summary>
    internal static string? ClipboardLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var start = 0;
        while (start < text.Length && (text[start] == '\r' || text[start] == '\n')) start++;
        var end = start;
        while (end < text.Length && text[end] != '\r' && text[end] != '\n') end++;
        var line = text[start..end].Trim();
        if (line.Length == 0 || line.Length > 200) return null;
        foreach (var c in line) if (char.IsControl(c)) return null;
        return line;
    }

    /// <summary>
    /// いま・なう の文節に今の日時、きょう の文節に今日の日付を候補として出す (本家 #208。書式は本家と同じ)。
    /// いま → 17:22 / 17時22分 / 午後5時22分 / 2026年10月9日(金) 17時22分 / 10月9日(金) 17時22分 / 2026年10月9日(金) 17:22 / 2026/10/09 17:22
    /// きょう → 2026年10月9日 / 2026年10月9日(金) / 10月9日 / 10月9日(金) / 2026/10/09 / 2026/10/09(金) / 10/9(金) / 2026-10-09 / 2026.10.09 / 金曜日 / 20261009
    /// 文節の読みがまるごとこの語のときだけ (いまから・きょうは では出さない)。
    /// </summary>
    /// <param name="isDateTime">返す候補が日付・時刻の分岐で作ったものか (クリップボード・元号の年・単位・時候の挨拶は false。学習の除外に使う)。</param>
    private IEnumerable<string> TimeCandidates(string reading, out bool isDateTime)
    {
        isDateTime = false;
        // クリップボードの文字 (設定「クリップボードの文字を候補に出す」: 本家 #807)。変換した瞬間に 1 回だけ読む。
        if (ClipboardReadings.Contains(reading) && _options.ClipboardCandidates() && ClipboardLine(_host.ClipboardText) is { } clip)
        {
            _clipboardCandidate = clip;
            return [clip];
        }
        if (EraToYear(reading) is { } year) return year;
        if (TypedUnitCandidates(reading) is { } units) return units;
        if (reading is "じこう" or "じこうのあいさつ") return SeasonalGreetings(_options.Now().Month);
        if (UtilityCandidates.FromReading(reading, _options.Now()) is { } utility)
        {
            isDateTime = true;
            return utility;
        }
        var isNow = NowReadings.Contains(reading);
        var isToday = reading == "きょう";
        var isWeekday = reading == "ようび";
        if (!isNow && !isToday && !isWeekday && !DayOffsets.ContainsKey(reading)) return [];
        isDateTime = true;
        var now = _options.Now();
        if (isWeekday)
        {
            var w = WeekDays[(int)now.DayOfWeek];
            return [$"{w}曜日", $"({w})", $"（{w}）"];
        }
        // ひづけ・あす・あした・きのう・あさって (要件 074): きょうの 10 個から、金曜日と 8 桁を除いた 8 個 + 全角括弧・和暦
        if (!isNow && !isToday)
        {
            var t = now.Date.AddDays(DayOffsets[reading]);
            var tw = WeekDays[(int)t.DayOfWeek];
            var td = $"{t.Year}年{t.Month}月{t.Day}日";
            var tm = $"{t.Month}月{t.Day}日";
            var ts = $"{t.Year:D4}/{t.Month:D2}/{t.Day:D2}";
            return [td, $"{td}({tw})", tm, $"{tm}({tw})", ts, $"{ts}({tw})", $"{t.Month}/{t.Day}({tw})", $"{t.Year:D4}-{t.Month:D2}-{t.Day:D2}", $"{t.Year:D4}.{t.Month:D2}.{t.Day:D2}",
                .. FullWidthDateCandidates(t)];
        }
        var day = WeekDays[(int)now.DayOfWeek];
        var date = $"{now.Year}年{now.Month}月{now.Day}日";
        var monthDay = $"{now.Month}月{now.Day}日";
        // 区切りの / と : は、地域の設定に左右されないように数字から組み立てる (DateTime の書式の / : は地域の区切りになる)
        var slashDate = $"{now.Year:D4}/{now.Month:D2}/{now.Day:D2}";
        var clock = $"{now.Hour:D2}:{now.Minute:D2}";
        // 本家 #1072 (f)・#1189: / 区切りの曜日つきと月日だけの曜日つき、8 桁 (yyyyMMdd)。既存の並びは変えず、/ 区切りの後ろ・日付の最後に足す。
        if (!isNow)
            return [date, $"{date}({day})", monthDay, $"{monthDay}({day})", slashDate, $"{slashDate}({day})", $"{now.Month}/{now.Day}({day})",
                $"{now.Year:D4}-{now.Month:D2}-{now.Day:D2}", $"{now.Year:D4}.{now.Month:D2}.{now.Day:D2}", $"{day}曜日", $"{now.Year:D4}{now.Month:D2}{now.Day:D2}",
                .. FullWidthDateCandidates(now)];
        var time = $"{now.Hour}時{now.Minute}分";
        return [clock, time, $"{(now.Hour < 12 ? "午前" : "午後")}{now.Hour % 12}時{now.Minute}分",
            $"{date}({day}) {time}", $"{monthDay}({day}) {time}", $"{date}({day}) {clock}", $"{slashDate} {clock}"];
    }

    /// <summary>日付の読みから、今日を 0 とした日数のずれ (要件 074)。ひづけは今日。</summary>
    private static readonly Dictionary<string, int> DayOffsets = new()
    {
        ["ひづけ"] = 0, ["あす"] = 1, ["あした"] = 1, ["きのう"] = -1, ["あさって"] = 2,
    };

    /// <summary>日本語表記の全角括弧つきの日付 (11月21日（土）・2026年11月21日（土）) と、令和 (2019/5/1 以降だけ。令和元年・令和8年)。</summary>
    private static IEnumerable<string> FullWidthDateCandidates(DateTime t)
    {
        var w = WeekDays[(int)t.DayOfWeek];
        yield return $"{t.Month}月{t.Day}日（{w}）";
        yield return $"{t.Year}年{t.Month}月{t.Day}日（{w}）";
        if (t.Date >= new DateTime(2019, 5, 1))
        {
            var n = t.Year - 2018;
            yield return $"令和{(n == 1 ? "元" : n.ToString(System.Globalization.CultureInfo.InvariantCulture))}年{t.Month}月{t.Day}日（{w}）";
        }
    }

    private static readonly System.Text.RegularExpressions.Regex EraReading =
        new("^(?<e>れいわ|へいせい|しょうわ|たいしょう|めいじ)(?<n>[0-9０-９]{1,2}|がん)ねん$");

    /// <summary>
    /// 元号の年 (れいわ8ねん・へいせいがんねん) を西暦にした候補 (2026年 / 2026)。元号の範囲 (明治 〜 令和) の外なら null (本家 #786)。
    /// </summary>
    internal static IEnumerable<string>? EraToYear(string reading)
    {
        if (EraReading.Match(reading) is not { Success: true } match) return null;
        var number = match.Groups["n"].Value;
        var n = number == "がん" ? 1 : int.Parse(new string(number.Select(c => c is >= '０' and <= '９' ? (char)(c - '０' + '0') : c).ToArray()), System.Globalization.CultureInfo.InvariantCulture);
        (int Start, int Last) range = match.Groups["e"].Value switch
        {
            "れいわ" => (2019, 2100),
            "へいせい" => (1989, 2019),
            "しょうわ" => (1926, 1989),
            "たいしょう" => (1912, 1926),
            _ => (1868, 1912),
        };
        var year = range.Start + n - 1;
        if (n < 1 || year > range.Last) return null;
        return [$"{year}年", year.ToString(System.Globalization.CultureInfo.InvariantCulture)];
    }

    /// <summary>尺貫法の単位 (読み → 単位の字、メートル法での大きさ、メートル法の単位)。</summary>
    private static readonly (string Reading, string Unit, double Size, string Metric, string Name)[] TraditionalUnits =
    [
        ("しゃく", "尺", 100.0 / 3.3, "cm", "尺"), ("すん", "寸", 10.0 / 3.3, "cm", "寸"), ("けん", "間", 200.0 / 110.0, "m", "間"),
        ("じょう", "丈", 100.0 / 33.0, "m", "丈"), ("つぼ", "坪", 400.0 / 121.0, "㎡", "坪"),
        ("ごう", "合", 180.39, "mL", "合"), ("しょう", "升", 1.8039, "L", "升"), ("と", "斗", 18.039, "L", "斗"),
        ("かん", "貫", 3.75, "kg", "貫"), ("もんめ", "匁", 3.75, "g", "匁"), ("きん", "斤", 600, "g", "斤"), ("りょう", "両", 37.5, "g", "両"),
    ];

    private static readonly System.Text.RegularExpressions.Regex UnitReading =
        new("^(?<n>[0-9０-９]{1,6}(?:[.．][0-9０-９]{1,3})?)(?<u>しゃく|すん|けん|じょう|つぼ|ごう|しょう|と|かん|もんめ|きん|りょう)$");

    /// <summary>
    /// 数字 + 尺貫法の単位の読み (3しゃく) の文節に、単位の字 (3尺) と、メートル法に直した大きさ (約90.91cm) を出す (本家 #787)。
    /// 尺貫法でなければ null。
    /// </summary>
    internal static IEnumerable<string>? TypedUnitCandidates(string reading)
    {
        if (UnitReading.Match(reading) is not { Success: true } match) return null;
        var digits = new string(match.Groups["n"].Value.Select(c => c switch { >= '０' and <= '９' => (char)(c - '０' + '0'), '．' => '.', _ => c }).ToArray());
        if (!double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)) return null;
        var unit = TraditionalUnits.First(u => u.Reading == match.Groups["u"].Value);
        var size = value * unit.Size;
        var text = size >= 100 ? Math.Round(size).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : Math.Round(size, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return [$"{digits}{unit.Unit}", $"約{text}{unit.Metric}"];
    }

    /// <summary>尺貫法の単位の候補 (3しゃく → 3尺・約90.91cm) か。学習しない (次からその候補が先頭に出ないように)。</summary>
    private static bool IsUnitChoice(Clause clause) => TypedUnitCandidates(clause.Reading)?.Contains(clause.Text) == true;

    /// <summary>月ごとの時候の挨拶 (「〜の候」の〜)。手紙・メールの書き出しに使う。</summary>
    private static readonly string[][] SeasonalTerms =
    [
        ["新春", "初春", "厳寒", "大寒"],
        ["余寒", "立春", "春寒", "梅花"],
        ["早春", "春分", "春暖", "浅春"],
        ["桜花", "陽春", "春暖", "晩春"],
        ["新緑", "薫風", "若葉", "立夏"],
        ["入梅", "梅雨", "向暑", "初夏"],
        ["盛夏", "猛暑", "大暑", "酷暑"],
        ["晩夏", "残暑", "立秋", "暮夏"],
        ["初秋", "新秋", "秋晴", "野分"],
        ["秋冷", "紅葉", "秋涼", "寒露"],
        ["晩秋", "霜降", "向寒", "初霜"],
        ["初冬", "師走", "寒冷", "歳晩"],
    ];

    /// <summary>
    /// じこう / じこうのあいさつ の文節に、今の月に合う時候の挨拶 (秋冷の候 / 拝啓　秋冷の候、…) を候補として出す (本家 #785)。
    /// 今の月を先に、続けて前後の月のものも出す。
    /// </summary>
    internal static IEnumerable<string> SeasonalGreetings(int month)
    {
        var months = new[] { month, (month + 10) % 12 + 1, month % 12 + 1 };
        var terms = months.SelectMany(m => SeasonalTerms[m - 1]).Distinct().ToList();
        return terms.Select(t => $"{t}の候").Concat([$"拝啓　{terms[0]}の候、"]);
    }

    /// <summary>
    /// 絵文字・顔文字の候補か (要件 075)。学習しない (覚えると、次から絵文字が第 1 候補に出る)。
    /// 1 文字の記号 (★ ° €) は対象外で、今までどおり学習する。ユーザー辞書に同じ「読み → 表記」を登録してあれば、除外しない (読み全体、または助詞を外した形の一致)。
    /// </summary>
    private bool IsEmojiChoice(Clause clause)
    {
        if (_options.Candidates?.IsEmojiChoice(clause.Reading, clause.Text) != true) return false;
        if (_options.UserDictionary is not { } user) return true;
        if (user.Lookup(clause.Reading).Contains(clause.Text)) return false;
        foreach (var ending in CandidateDictionary.Endings)
        {
            if (ending.Length == 0 || !clause.Reading.EndsWith(ending, StringComparison.Ordinal) || !clause.Text.EndsWith(ending, StringComparison.Ordinal)) continue;
            if (user.Lookup(clause.Reading[..^ending.Length]).Contains(clause.Text[..^ending.Length])) return false;
        }
        return true;
    }

    /// <summary>時候の挨拶の候補 (じこう → 秋冷の候) か。学習しない (次から古い挨拶が先頭に出ないように)。</summary>
    private static bool IsSeasonalChoice(Clause clause) => clause.Reading is "じこう" or "じこうのあいさつ";

    /// <summary>
    /// 数字の漢数字・元号 (2026 → 二千二十六・令和8年) と、元号の年 → 西暦 (れいわ8ねん → 2026年) の候補か。
    /// 1 文字の数字は P55 で学習するので含めない。2 文字以上の漢数字・元号は学習しない (次からその候補が先頭に出ないように)。
    /// </summary>
    private static bool IsNumberChoice(Clause clause)
    {
        if (clause.Reading.Length >= 2 && clause.Reading.All(c => char.IsAsciiDigit(c) || c is >= '０' and <= '９') &&
            NumberCandidates.For(clause.Reading).Contains(clause.Text)) return true;
        return EraToYear(clause.Reading)?.Contains(clause.Text) == true;
    }

    /// <summary>
    /// 日付・時刻の候補 (いま → 17:22、きょう → 10月9日・金曜日) を選んだ文節か。
    /// 学習しない (覚えると、次に打ったときに古い日時・違う日付が最初に出る)。
    /// </summary>
    private static bool IsDateTimeChoice(Clause clause) => clause.DateTimeTexts?.Contains(clause.Text) == true;

    /// <summary>英語の文節の候補: (自動補正があれば補正後 →) 打ったまま → 固有名詞の正しい形 (GitHub) → 先頭だけ大文字 → すべて大文字 → 全角。</summary>
    private List<string> EnglishCandidates(string raw, string? preferred = null)
    {
        var lower = raw.ToLowerInvariant();
        var capitalized = raw.Length > 0 ? char.ToUpperInvariant(raw[0]) + raw[1..] : raw;
        return Distinct(preferred, raw, _detector.ProperNouns.Canonical(lower), capitalized, raw.ToUpperInvariant(), CompositionText.ToFullWidth(raw));
    }

    /// <summary>選んでいる候補の意味: 日本語の意味 (ウィクショナリー)、無ければ英訳 (JMdict)。</summary>
    private string? CandidateMeaning(Clause clause) =>
        _options.Meanings?.Lookup(clause.Text, clause.IsEnglish ? null : clause.Reading) ?? _options.Translations?.Meaning(clause.Text);

    /// <summary>
    /// 候補の右に小さく出す注記: 英訳 (complex)、半角 / 全角 (同じ記号・英数字の半角と全角が両方候補にあるとき。# と ＃ は見分けにくい)。
    /// 注記が 1 つも無ければ null。
    /// </summary>
    private static List<string?>? CandidateNotes(Clause clause)
    {
        var notes = clause.Candidates.Select(c =>
        {
            if (clause.Translations.Contains(c)) return "英訳";
            var half = ToHalfWidth(c);
            if (half != c && clause.Candidates.Contains(half)) return "全角";
            var full = CompositionText.ToFullWidth(c);
            if (full != c && clause.Candidates.Contains(full)) return "半角";
            return null;
        }).ToList();
        return notes.Any(n => n is not null) ? notes : null;
    }

    /// <summary>全角の英数字・記号 (！〜～) と全角の空白を半角にする。</summary>
    private static string ToHalfWidth(string text) =>
        new(text.Select(c => c is >= '！' and <= '～' ? (char)(c - 0xFEE0) : c == '　' ? ' ' : c).ToArray());

    /// <summary>英語と判定した語を、ローマ字として読んだときの候補 (go → 語 ご ゴ)。読み切れなければ空。</summary>
    private List<string> RomajiCandidates(string raw)
    {
        // 大文字だけで打った語 (TEN) は、最後の n を ん と読む (TEN → てん: 本家 #841)。小文字の英文の中の語 (pen) は今までどおり
        var finalN = raw.All(char.IsAsciiLetterUpper);
        if (_detector.Romaji.AnalyzeFragment(raw.ToLowerInvariant()) is not { IsValid: true } analysis || analysis.Partial != "" && !(finalN && analysis.Partial == "n") ||
            analysis.Kana.Length == 0 && analysis.Partial.Length == 0) return [];
        return JapaneseCandidates(analysis.Kana + (analysis.Partial == "n" ? "ん" : ""), null);
    }

    /// <summary>日本語の候補 (かな・漢字) か。英語の文節で選ばれたら、その語を日本語として覚える。</summary>
    private static bool IsJapaneseText(string text) => text.Any(c => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '䶿' or >= '一' and <= '鿿');

    private static List<string> Distinct(params string?[] candidates)
    {
        var list = new List<string>();
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrEmpty(candidate) && !list.Contains(candidate)) list.Add(candidate);
        }
        return list;
    }

    /// <summary>格子 (5 列) の中で矢印の向きに選択を動かす。端では反対側へ回り、↑ ↓ は列を保つ。</summary>
    private void MoveInGrid(int vk)
    {
        const int Columns = 5;
        var clause = _clauses[_selectedClause];
        if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
        var count = clause.Candidates.Count;
        var at = clause.Index;
        int target;
        switch (vk)
        {
            case VirtualKeys.Left: target = (at - 1 + count) % count; break;
            case VirtualKeys.Right: target = (at + 1) % count; break;
            case VirtualKeys.Down:
                target = at + Columns < count ? at + Columns : at % Columns; // 最下段なら同じ列の先頭へ
                break;
            default: // Up
                target = at - Columns >= 0
                    ? at - Columns
                    : at + (count - 1 - at) / Columns * Columns; // 先頭の行なら同じ列の最下段へ
                break;
        }
        clause.Index = target;
        clause.Changed = true;
        TakeLongerReading(clause);
    }

    private void NextCandidate(int step)
    {
        var clause = _clauses[_selectedClause];
        if (!clause.IsEnglish && !clause.Expanded) Expand(clause);
        clause.Index = (clause.Index + step + clause.Candidates.Count) % clause.Candidates.Count;
        clause.Changed = true;
        TakeLongerReading(clause);
    }

    /// <summary>
    /// 変換中に文節を選んだときに、変換エンジンの候補の一覧 (はし → 橋 端 箸 …) を 2 番目以降に足す。
    /// 一覧より前に残すもの: 元の区切りの変換 (要件 044) → 利用者が登録した語 (要件 130) → 計算の記号 → 2 回以上選んだ英訳 (要件 134)。
    /// 打つたびには呼ばない (時間がかかることがあるため。ライブ変換では呼ばない)。今選んでいる候補はそのまま選んだ状態にする。
    /// </summary>
    private void Expand(Clause clause)
    {
        clause.Expanded = true;
        if (_options.MoreCandidates is not { } more) return;
        var current = clause.Text;
        var merged = new List<string> { clause.Candidates[0] };
        // 利用者が登録した語 (1 番目が学習した語・文脈の手がかりの語のとき 2 番目以降にある) と、「2 番目に出す」決まりの候補 (計算の記号・2 回以上選んだ英訳) を、
        // エンジンの一覧 (最大 30 個) の後ろに回さない (要件 130・134)。
        // 同梱の語句・同梱の専門用語集の語は動かさない。変換中の Delete で外した登録語は、もう候補に無いので戻らない (要件 072)
        foreach (var word in (_options.UserDictionary?.LookupUserWords(clause.Reading) ?? []).Concat(clause.Raised ?? []))
        {
            if (clause.Candidates.Contains(word) && !merged.Contains(word)) merged.Add(word);
        }
        foreach (var candidate in more(clause.Reading).Select(c => NormalizeHalfWidth(c, clause.Reading)).Concat(clause.Candidates.Skip(1)))
        {
            if (!merged.Contains(candidate)) merged.Add(candidate);
        }
        // 登録語の文節の、エンジンの元の区切りの変換 (集散) は、エンジンの候補が増えても 2 番目に置く (要件 044)
        if (clause.Longer is { } longer)
        {
            merged.Remove(longer.Text);
            merged.Insert(Math.Min(1, merged.Count), longer.Text);
        }
        // エンジンの候補の一覧に、変換中の Delete で外した語が入っていても、戻さない (要件 072)。今選んでいる候補は外さない
        merged = FilterHidden(clause.Reading, merged, keep: current);
        clause.Candidates = merged;
        clause.Index = Math.Max(0, merged.IndexOf(current));
    }

    /// <summary>
    /// 登録語の文節 (しゅう → ★) で、候補の 2 番目の「エンジンの元の区切りの変換」(<see cref="Clause.Longer"/>。しゅうさん → 集散) を選んだら、
    /// 文節を元の読み (しゅうさん) まで伸ばす。伸ばし方は Shift+→ と同じ (後ろの文節から読みを取り、変わった文節は読みから変換し直す)。
    /// 伸ばした文節は選び直した扱いにするので、確定すると しゅうさん → 集散 を学習する。伸ばせないとき (後ろが英語の文節など) は、その候補を取り除く。
    /// </summary>
    private void TakeLongerReading(Clause clause)
    {
        if (clause.Longer is not { } longer || clause.Text != longer.Text) return;
        var at = _clauses.IndexOf(clause);
        var need = longer.Reading.Length - clause.Reading.Length;
        var possible = at == _selectedClause && !(_headCount > 0 && at == _headCount - 1);
        for (var j = at + 1; possible && need > 0; j++)
        {
            if (j >= _clauses.Count || _clauses[j].IsEnglish) possible = false;
            else need -= _clauses[j].Reading.Length;
        }
        if (!possible)
        {
            clause.Longer = null;
            clause.Candidates.Remove(longer.Text);
            clause.Index = 0;
            return;
        }
        while (clause.Reading.Length < longer.Reading.Length) Resize(+1);
        Prefer(clause, longer.Text);
        clause.Changed = true;
    }

    /// <summary>
    /// 変換エンジンは読みの中の英数字を全角にする (2025ねん → ２０２５年、sだけが → ｓだけが) ので、
    /// 半角で打った数字・英字は半角に戻す。読みに半角の英数字が無ければ (全角を選んだ候補など) そのまま。
    /// </summary>
    internal static string NormalizeHalfWidth(string converted, string reading)
    {
        var digits = reading.Any(char.IsAsciiDigit);
        var letters = reading.Any(char.IsAsciiLetter);
        if (!digits && !letters) return converted;
        var chars = converted.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (digits && chars[i] is >= '０' and <= '９') chars[i] = (char)(chars[i] - 0xFEE0);
            else if (letters && chars[i] is >= 'Ａ' and <= 'Ｚ' or >= 'ａ' and <= 'ｚ') chars[i] = (char)(chars[i] - 0xFEE0);
        }
        return new string(chars);
    }

    /// <summary>
    /// Shift+→ / Shift+←: 選択中の文節を 1 文字伸ばす / 縮める。はみ出した・空いた分は次の文節とやり取りし、
    /// 変わった文節は読みから変換し直す。英語の文節とは区切りをやり取りしない。
    /// </summary>
    private void Resize(int delta)
    {
        var current = _clauses[_selectedClause];
        if (current.IsEnglish) return;
        var next = _selectedClause + 1 < _clauses.Count ? _clauses[_selectedClause + 1] : null;
        if (next is { IsEnglish: true }) next = null;
        // 固定した文節と未変換の文節の境目は、またいで区切りを変えない。
        if (_headCount > 0 && _selectedClause == _headCount - 1) return;

        if (delta > 0)
        {
            if (next is null) return;
            current.Reading += next.Reading[0];
            next.Reading = next.Reading[1..];
            if (next.Reading.Length == 0)
            {
                if (_clauses.IndexOf(next) < _headCount) _headCount--;
                _clauses.Remove(next);
            }
            else Reconvert(next);
        }
        else
        {
            if (current.Reading.Length <= 1) return;
            var moved = current.Reading[^1];
            current.Reading = current.Reading[..^1];
            if (next is null)
            {
                next = new Clause(moved.ToString(), false, []);
                _clauses.Insert(_selectedClause + 1, next);
                // 固定した文節の中 (後ろが英語の文節のとき) に足した文節は、固定した側に数える。数えないと、
                // 最後の固定した文節が未変換の側に押し出され、あとで捨てられる。
                if (_selectedClause < _headCount) _headCount++;
            }
            else next.Reading = moved + next.Reading;
            Reconvert(next);
        }
        Reconvert(current);
    }

    /// <summary>
    /// 数字のすぐ後ろの , (きょうは100,) で終わる入力の最後の文節の候補の末尾 , を、設定に従う読点にする (要件 081)。
    /// 候補を作るすべての経路 (変換の開始・文節の伸縮・引き直し) から呼ぶ。最後の文節でなければ呼ばない。
    /// </summary>
    private void ApplyTrailingNumberCommaMark(Clause clause)
    {
        if (clause.IsEnglish || _text.TrailingNumberCommaMark is not { } mark || !clause.Reading.EndsWith(',')) return;
        clause.Candidates = Distinct([.. clause.Candidates.Select(c => c.EndsWith(',') ? c[..^1] + mark : c)]);
    }

    /// <summary>読みが , で終わり、語がその , を読点 (、 ，) に置き換えただけのもの (100, → 100、)。読点は設定で変わるので、覚えない。</summary>
    private static bool IsTrailingCommaMarkChoice(Clause clause) =>
        clause.Reading.EndsWith(',') && clause.Text.Length == clause.Reading.Length && clause.Text[^1] is '、' or '，' &&
        clause.Text.AsSpan(0, clause.Text.Length - 1).SequenceEqual(clause.Reading.AsSpan(0, clause.Reading.Length - 1));

    private void Reconvert(Clause clause)
    {
        clause.Candidates = JapaneseCandidates(clause.Reading, null, out var dateTexts);
        clause.DateTimeTexts = dateTexts;
        clause.Longer = null;
        clause.Raised = null;
        clause.BeforePreferred = null;
        // 読みが変わったので候補一覧は引き直す。選択中の文節は伸縮前に開いた印 (Expanded) が残っていて、
        // 以後 Expand が呼ばれず作り直した 3〜4 件に固定されていた (Q26)。
        clause.Expanded = false;
        clause.Index = 0;
        clause.Changed = false;
        clause.ClipboardText = null;
        MarkClipboardChoice(clause);
        if (_options.History?.Get(clause.Reading) is { } learned) Prefer(clause, learned);
        KeepDigitsAfterEnglish(clause);
        if (_clauses.Count > 0 && ReferenceEquals(clause, _clauses[^1])) ApplyTrailingNumberCommaMark(clause);
    }

    /// <summary>
    /// 変換中の Delete: 選んでいる文節の読み R と、今表示している候補の文字 T について、R → T の学習を忘れる (要件 031)。
    /// 消すのは完全に (R, T) が一致する学習だけ: 履歴 (History) の R → T と、変換エンジン (azooKey) の学習。
    /// 同じ T の別の読みや、同じ R の別の語の学習は残す (予測の Delete が同じ語を全部消すのとは違う)。
    /// ユーザー辞書・専門用語集は消さない。忘れるものが無くても、候補を引き直すだけで害は無い。
    /// 消す範囲: Core の履歴は (R, T) の完全一致だけ。azooKey 側は、候補を作っている語の学習が、表層形が一致するものとしてまとめて消える
    /// (LongTermLearningMemory.merge の forgetTargets は表層形だけで消すので、同じ表層形の別の読みの学習も消えることがある)。取り消せない。
    /// 得: 実機で「学習する」が「がく週する」になるような、誤って覚えた 1 語を 1 キーで直せる。
    /// 要件 072: 学習が無かった押下 (履歴に 読み → 文字 が無い) で、引き直しても同じ語が先頭に残るなら、その (読み, 文字) を IME のプロセスが動いている間 (入力セッションをまたいで) 候補から外す
    /// (外したあとの先頭がかな系になるときは外さない)。学習があった押下は、学習を忘れるだけで外さない。
    /// 損: 学習が無い候補でうっかり Delete すると、その語がプロセスの再起動まで (別の書類でも) 消える。続けて押すと次々外れる (上限 30)。エンジン側だけに学習があるときは、1 回目で学習も語も消える。
    /// 損: 引き直しは、その文節の読みだけを単独で変換し直す。なので、広い文脈 (要件 017 の前の文) や、ライブ変換・文全体の変換の結果での並び、
    /// 文脈ルール (ContextRules) による並びは、忘れたあとの候補には効かない。選んでいた候補の位置も先頭に戻る。
    /// </summary>
    private void ForgetSelectedConversion(Clause clause)
    {
        var reading = clause.Reading;
        var text = clause.Text;
        var hadLearned = _options.History?.Get(reading) == text;
        _options.History?.ForgetPair(reading, text);
        _options.ForgetConversion?.Invoke(reading, text);
        // 忘れる前の結果 (エンジンの区切り・変換・ライブ変換) は捨てる。残すと、忘れた語がまた先頭に出る。
        _conversionCache.Clear();
        _liveCache.Clear();
        _clauseCache.Clear();
        Reconvert(clause);
        if (!hadLearned && clause.Text == text && CanHide(reading, clause.Candidates, text))
        {
            _hiddenConversions.Add(reading, text);
            _conversionCache.Clear();
            _liveCache.Clear();
            _clauseCache.Clear();
            Reconvert(clause);
        }
        // Reconvert は、変換を始めたときに足した候補 (英訳・旧かな・打ったままの英字) を作り直さないので、足し直す。
        clause.Translations.Clear();
        AddOldKana(clause);
        AddTranslations(clause);
        AddRawCandidates(clause);
    }

    /// <summary>同じかなを何度も変換しないようにキャッシュする。</summary>
    private string Convert(string kana)
    {
        DropCachesIfLearned();
        if (_conversionCache.TryGetValue(kana, out var cached)) return cached;
        var converted = NormalizeHalfWidth(_converter.Convert(kana) ?? kana, kana);
        if (_conversionCache.Count > 256) _conversionCache.Clear();
        _conversionCache[kana] = converted;
        return converted;
    }

    /// <summary>
    /// 英字で終わる入力 (こうさかのiphone) を Space で確定するときの、日本語の区間の字 (要件 150)。
    /// ライブ変換が漢字で見せる長さなら、Enter の確定と同じ字 (<see cref="LiveConvert"/>)。登録した語・覚えた変換・文脈の手がかりを使う。
    /// それより短い読みは、かなで見せていても漢字にする (きょうiphone → 今日iphone)。ただし、次の 2 つでは、登録した語・覚えた変換を使わない:
    /// エンジンの答えがかなのままの読み (githubからiphone の から を、覚えた 空 にしない) と、数字の付いた読み (3まいiphone の まい を、覚えた 舞 にしない)。
    /// </summary>
    private string CommitBeforeEnglish(string kana)
    {
        if (ShowsLiveConversion(kana)) return ConvertByClauses(kana);
        var plain = ConvertBeforeEnglish(kana);
        // 数字は、読みの中 (3まい) か、すぐ前 (iphone3|まい、3 を確定してから まい)
        return plain == kana || kana.Any(char.IsDigit) || TextBeforeConverting is [.., var last] && char.IsDigit(last) ? plain : ConvertByClauses(kana);
    }

    /// <summary>短い読みの、登録した語・覚えた変換を使わない答え (<see cref="CommitBeforeEnglish"/>)。<see cref="Convert"/> の答えのうち、前の語のすぐ後ろの助詞 (要件 144) と、数字のすぐ後ろの 円・人・個 (要件 149) だけを直す。</summary>
    private string ConvertBeforeEnglish(string kana)
    {
        var converted = Convert(kana);
        var before = TextBeforeConverting;
        var parts = ConvertAfterTypedWord(kana, [new ConversionClause(kana, converted)], before, out var follower);
        if (parts is not null || follower is not null) return Text(parts) ?? converted;
        // 記号つきの数字 (きょうは1/2こを) は読みの中に入っているので、最後の数字の後ろ (こを) だけを見る。表示も、そこで分けて変換している
        var end = kana.Length;
        while (end > 0 && kana[end - 1] is not (>= '!' and <= '~')) end--;
        var counted = kana[end..];
        if (counted.Length == 0 || CounterBefore(before + kana[..end]) == NumberKind.None || EngineClauses(counted, null) is not { } clauses) return converted;
        if (Text(clauses) is not { } shown || end > 0 && !converted.EndsWith(shown, StringComparison.Ordinal)) return converted;
        if (Text(WithTypedBefore(before + kana[..end], () => ConvertAfterNumber(counted, clauses, null))) is not { } answer) return converted;
        return end == 0 ? answer : converted[..^shown.Length] + answer;

        static string? Text(IReadOnlyList<ConversionClause>? clauses) => clauses is null ? null : string.Concat(clauses.Select(c => NormalizeHalfWidth(c.Text, c.Reading)));
    }

    /// <summary>
    /// ライブ変換を始める長さの判定用の文字数。かな・ー・数字・英字など文字として読めるものを数え、記号 (～ ! ? . ！ ？ 。 など) は数えない。
    /// (な～～～ のように記号で 4 文字に届いたものを変換しないため。12がつ・100えん のように数字を含む読みは数える。)
    /// </summary>
    private static int LengthForLiveConversion(string text)
    {
        var n = 0;
        foreach (var c in text)
            if (char.IsLetterOrDigit(c) || c == 'ー') n++;
        return n;
    }

    /// <summary>ライブ変換が漢字で見せる長さの読みか。</summary>
    private static bool ShowsLiveConversion(string kana) => LengthForLiveConversion(kana) >= LiveConversionMinLength;

    /// <summary>
    /// ライブ変換: Space を押したときと同じく、文脈・手がかり辞書・学習を使って文節ごとに変換した結果を見せる。
    /// 打つたびに呼ばれるので、かな・文脈・学習・ユーザー辞書の状態が同じならキャッシュを使う。
    /// </summary>
    private string LiveConvert(string kana) =>
        // な～～～ など、記号だけで文字数が 4 に達しても漢字にしない (本家 PR #632 / #505)。ー・数字・英字は数える (らーめん・12がつ を止めない)。
        ShowsLiveConversion(kana) ? ConvertByClauses(kana) : kana;

    /// <summary>日本語の区間 1 つを、文節ごとに変換した第 1 候補 (<see cref="LiveConvert"/> と <see cref="CommitBeforeEnglish"/>)。</summary>
    private string ConvertByClauses(string kana)
    {
        DropCachesIfLearned();
        // 英語の区間のすぐ後ろかも鍵に入れる: 同じ読みでも、1womiru (①を見る) と file1womiru (file1を見る) で答えが違う (要件 141)
        // すぐ前の文字も鍵に入れる: 同じ英語の区間の後ろでも、iphonekuraidesu (iphone暗いです) と 100mlkuraidesu (100mlくらいです)、
        // PDF#3.5ko (番号) と PDF(3.5ko (3.5個) で答えが違う (要件 144・149)
        var before = TextBeforeConverting;
        var key = string.Join("\u0001", kana, PrecedingForConversion, _followingText, _options.History?.Version, _options.UserDictionary?.Version, _text.ConvertingAfterEnglish, before);
        if (_liveCache.TryGetValue(key, out var cached))
        {
            _liveClauseSink?.AddRange(cached.Clauses);
            return cached.Text;
        }
        // ライブ変換の表示では第 1 候補だけを使う。文節ごとの候補一覧 (JapaneseCandidates / 単独の Convert) は Space で変換に入るときに作る。
        var clauses = MarkAfterEnglish(WithTypedBefore(before, () => ConvertJapaneseCore(kana, fullCandidates: false)), _text.ConvertingAfterEnglish);
        var converted = string.Concat(clauses.Select(c => c.Text));
        if (_liveCache.Count > 256) _liveCache.Clear();
        _liveCache[key] = (converted, clauses);
        _liveClauseSink?.AddRange(clauses);
        return converted;
    }

    /// <summary>
    /// クイック語句登録のダイアログに渡す読み (見えている文字と同じ範囲の読み。打ち直しで残した後ろの文節の読みも含む)。空なら null。
    /// </summary>
    private static string? ReadingForDialog(string reading) => reading.Length == 0 ? null : reading;

    private string SuffixReading => _retypeSuffix is { } suffix ? string.Concat(suffix.Select(x => x.Reading)) : "";

    /// <summary>今の表示 (ライブ変換が有効なら日本語区間は漢字に変換済み)。</summary>
    private string CurrentDisplay(bool final) =>
        _text.Display(final, _options.LiveConversion() ? LiveConvert : null);

    // ---- 確定 ----

    /// <summary>暗黙の確定 (フォーカス移動・クリック・英数キー・Ctrl ショートカット): 文字は確定するが、F6 の変換ボックスの学習はしない。</summary>
    private void CommitIfAny()
    {
        if (!_text.IsEmpty || _headCount > 0) Commit(implicitly: true);
    }

    /// <param name="implicitly">暗黙の確定か。F6 で開いた変換ボックスは、Enter・Space など自分で確定したときだけ日本語として学習する (R43-3)。</param>
    /// <summary>Enter キーでの確定の最中か (設定 EnterCommitsAsShown が、Enter 以外の確定には効かないように)。</summary>
    private bool _committingByEnter;

    private void Commit(string suffix = "", bool fixEnglish = false, bool implicitly = false)
    {
        if (implicitly && ContinuesWithSpace)
        {
            CommitPlainArgument(_spaceBeforeNext!);
            return;
        }
        var converting = _converting && _clauses.Count > 0;
        // 変換後も続けて入力: 固定した文節 + 未変換の文節 (変換していなければ、表示のまま)。
        var fixedOnly = !converting && _headCount > 0;
        if (fixedOnly) TrimToFixedClauses();
        // 変換中でなければ、確定する文字列の元になったライブ変換の文節を集める (回数の記録用)。
        // 固定した文節があるときは、その後ろの未変換の文節 (CurrentDisplay) の分だけ (固定した文節は下の Learn で数えるので、二重に数えない)
        List<Clause>? liveClauses = null;
        string text;
        if (converting) text = string.Concat(_clauses.Select(c => c.Text)) + SuffixText;
        else
        {
            _liveClauseSink = [];
            string shown;
            try { shown = CurrentDisplay(final: true); }
            finally { liveClauses = _liveClauseSink; _liveClauseSink = null; }
            text = fixedOnly ? FixedText + shown + SuffixText : shown;
        }
        // 確定するのが、集めた文節 (ライブ変換の結果) のままか (語末の n をかなのまま確定する・文の終わりの to を英語にするときは違う)
        var liveResult = true;
        // 設定「Enter は見えているとおりに確定」: かな + 語末の n (かんたn) は、確定でライブ変換が漢字にせず、見えていたかなに n を ん にしただけで確定する (本家 #677)
        if (_committingByEnter && !converting && !fixedOnly && suffix.Length == 0 && !fixEnglish && _options.EnterCommitsAsShown() && _text.Mode == DisplayMode.Auto && _text.Pending == "n" &&
            CurrentDisplay(final: false) is { Length: > 1 } shownText && shownText[^1] == 'n' && shownText[^2] is >= '\u3041' and <= '\u3096')
        {
            text = shownText[..^1] + "ん";
            liveResult = false;
        }
        if (fixEnglish && !converting && _text.Mode == DisplayMode.Auto) text = FixEnglishTypo(text);
        var english = converting ? _clauses.All(c => c.IsEnglish) : _text.IsAlphanumericAt(final: true);
        // 確定後の F10 / F6 の対象: 英語の区間・日本語の区間があるか (確定 1 回分まるごと)
        var hasEnglish = english || (converting ? _clauses.Any(c => c.IsEnglish) : _text.Mode == DisplayMode.Auto && _text.Segments(final: true).Any(s => s.IsEnglish));
        var hasJapanese = !english && (converting ? _clauses.Any(c => !c.IsEnglish) : _text.Mode != DisplayMode.Auto || _text.Segments(final: true).Any(s => !s.IsEnglish));
        // 打ち直しの後ろに残した文節 (本家 #972) も、確定後の F6 / F10 の対象に含める。
        if (_retypeSuffix is { } retypeSuffix)
        {
            if (retypeSuffix.Any(s => s.IsEnglish)) hasEnglish = true;
            if (retypeSuffix.Any(s => !s.IsEnglish)) hasJapanese = true;
            if (retypeSuffix.Any(s => !s.IsEnglish)) english = false;
        }
        // 利用者がはっきり決めた確定 (候補を選び直した・F6〜F10 で表示を変えた・Tab で手動の提案を受けた) は、後ろの語を見て自動で確定し直さない
        // (sushi を F10 で英字にして確定したのに、次の「です」で「すし」に書き戻されていた)
        var chosen = ChosenByUser(converting || fixedOnly);
        var raws = SegmentRaws(converting);
        // 確定後の F6 で開いた変換ボックス (読みは打った英字から作ったかな。Raw は変換ボックスの中身ではなく、元の英字を使う)。
        // 続けて打って文節を固定していても (ContinueAfterConversion)、控えがあれば末尾の空白を戻す
        var toggle = _toggleBox;
        // ローマ字の再変換は、打ち直した文ではないので学習しない (日本語にした文を読みとして覚えない)
        if (converting && !_reconvertRomaji) Learn();
        else
        {
            // 固定した文節にローマ字の再変換の文が入っていても学習しない (要件 028)
            if (fixedOnly && !_reconvertRomaji) Learn();
            if (toggle is null) LearnLanguage();
        }
        // 日英の学習は、ここで 1 回だけ (Learn・LearnLanguage は、打った英字が無い変換ボックスでは日英を書かないので、二重にならない。R41-6)
        // 暗黙の確定 (フォーカス移動・クリックなど) は、文字は確定するが学習しない
        // 学習の単位は、判定と同じ区間の語 (sushi)。確定 1 回分まるごとの打った英字 (kyouhasushidesu) では、判定で引かれず効かない
        // 1 音確定 (Shift+↓) をしたあとの残りでは学習しない (LearnLanguage と同じ。R46 任意 1)
        if (toggle is not null && !implicitly && !_firstSoundCommitted)
        {
            foreach (var word in toggle.Previous.Raws.English) RememberLanguage(word, english: false, explicitChoice: true);
        }
        // 文の終わりの to (Where to): 前が英単語なら英語のまま (W12-1 a)。変換中・Space で始めた変換・固定した文節・F6 の変換ボックスは対象外
        if (!converting && !fixedOnly && !implicitly && !chosen && toggle is null && suffix.Length == 0 && !english && !_spaceStartedConversion && _text.Mode == DisplayMode.Auto && PreferEnglishAtSentenceEnd(_text.Raw))
        {
            text = _text.Raw;
            english = true;
            hasEnglish = true;
            hasJapanese = false;
            raws = new SegmentRawSet([_text.Raw], [], JapaneseWord: false);
            liveResult = false;
        }
        // ライブ変換の表示のまま (Space で変換せずに) Enter で確定したときは、確定した文節のうち学習済みの語を、予測用の回数と登録提案の回数に数える
        // (Space → Enter と同じ)。語末の n が ん になってライブ変換される (表示 こうえn → 確定 講演) 場合や、Enter の打ち間違いの直しで
        // 確定の形が表示と変わる場合も、確定した語を数える (数えるのは学習済みの語だけなので、見ずに通した誤変換を強めない)。
        // 設定「変換後も続けて入力」で固定した文節の後ろに続けて打った分も同じ (固定した文節は上の Learn で数えた)。
        // azooKey の学習と選び直しの記録はしない (見ずに通した誤変換を 1 回で強めないため)。
        // 暗黙の確定・Shift+Enter・英語で終わる Space・ライブ変換の結果を確定しない場合 (かなのまま・英語)・ローマ字の再変換・1 音確定の残り・F6 の変換ボックスでは数えない。
        if (liveResult && liveClauses is { Count: > 0 } && _committingByEnter && !implicitly && !_reconvertRomaji && !_firstSoundCommitted && toggle is null && suffix.Length == 0 && !fixEnglish)
        {
            RecordSuggestions(liveClauses);
            TouchUsed(liveClauses);
        }
        CommitText(text + (suffix.Length > 0 ? suffix : toggle?.Tail ?? ""), english, toggle?.Raw ?? _text.TypedRaw, chosen, hasEnglish, hasJapanese, toggle is null ? raws : ToggleRaws(toggle));
    }

    /// <summary>
    /// 利用者がはっきり決めた確定か (候補を選び直した・F6〜F10 で表示を変えた・Tab で手動の提案を受けた)。決めた確定は、後ろの語を見て自動で確定し直さない。
    /// clausesInUse = 文節が確定の中身になっているか (変換中・固定した文節あり)。
    /// </summary>
    private bool ChosenByUser(bool clausesInUse) =>
        (clausesInUse && _clauses.Any(c => c.Changed)) || _text.Mode != DisplayMode.Auto || _text.LevelOverride is not null;

    /// <summary>
    /// 確定後の F6 → Enter の確定の、区間ごとの打った英字。直す前の確定の区間が 1 つで、それが打った英字まるごと (sushi) のときだけ、続く F10 で覚えられる
    /// (kyouhasushidesu のように、まるごとが 1 区間でないものを英語として覚えない)。
    /// </summary>
    private static SegmentRawSet ToggleRaws(ToggleBox toggle)
    {
        var previous = toggle.Previous.Raws;
        var single = previous.English.Concat(previous.Japanese).ToList();
        return single.Count == 1 && string.Equals(single[0], toggle.Raw, StringComparison.OrdinalIgnoreCase)
            ? new SegmentRawSet([], [toggle.Raw], JapaneseWord: true)
            : new SegmentRawSet([], [], JapaneseWord: false);
    }

    /// <summary>
    /// 確定する文字列の、英語だった区間・日本語だった区間それぞれの打った英字 (確定後の F6 / F10 の学習の単位)。
    /// 変換中は文節から (英語の文節 = その英字、続く日本語の文節 = 文節ごとの英字をつないだもの)、そうでなければ表示モードに応じて区間から (区間ごとに 1 つ)。
    /// </summary>
    private SegmentRawSet SegmentRaws(bool converting)
    {
        List<string> english = [];
        List<string> japanese = [];
        if (converting)
        {
            var run = new StringBuilder();
            var runKnown = true;
            var japaneseClauses = 0;
            void Flush()
            {
                if (run.Length > 0 && runKnown) japanese.Add(run.ToString());
                run.Clear();
                runKnown = true;
            }
            foreach (var clause in _clauses)
            {
                if (clause.IsEnglish)
                {
                    Flush();
                    english.Add(clause.Reading);
                }
                else
                {
                    japaneseClauses++;
                    if (clause.Raw is { } raw) run.Append(raw);
                    else runKnown = false;
                }
            }
            Flush();
            // 変換して確定したなら、日本語の文節が 1 つのときだけ 1 語 (今日は|寒い は 2 文節なので 1 語ではない)
            return new SegmentRawSet(english, japanese, JapaneseWord: japaneseClauses == 1 && japanese.Count == 1);
        }
        if (_text.Mode != DisplayMode.Auto)
        {
            // F6〜F10 で表示を決めた: 確定した文字は全体が 1 つの言語。ただし学習の単位は、入力中の F10 / F6 の学習 (LearnLanguage) とそろえて自動の区間から作る
            // (確定後のトグルで、打った英字まるごと kyouhasushidesu を覚えない。R46-3)
            var automatic = _text.Segments(final: true);
            if (_text.IsAlphanumericAt(final: true))
            {
                // 英字にした: 確定後の F6 で日本語として覚え直すのは、自動でも英語だった区間と、入力中の F10 で英語として覚えた日本語 1 区間 (TryToggleLastWord の英字にする側と同じ形)
                english.AddRange(automatic.Where(s => s.IsEnglish).Select(s => s.Raw));
                if (automatic.Count == 1 && !automatic[0].IsEnglish) english.Add(automatic[0].Raw);
                return new SegmentRawSet(english, japanese, JapaneseWord: false);
            }
            // かな・カタカナにした: 自動の区間が 1 つだったときだけ 1 語 (英語と日本語が混ざっていたら、確定後の F10 で文まるごとを英語として覚えない)
            japanese.Add(_text.Raw);
            return new SegmentRawSet(english, japanese, JapaneseWord: automatic.Count == 1);
        }
        else
        {
            foreach (var segment in _text.Segments(final: true)) (segment.IsEnglish ? english : japanese).Add(segment.Raw);
        }
        // 変換しない確定 (ライブ変換・かな) は文節が分からない。日本語の区間が 1 つなら 1 語として扱う
        // (nihongo → F10 は覚えたい。kyouhasamui のような文まるごとも覚えるが、同じ文をそのまま打たない限り効かないだけで害は小さい。KNOWN_LIMITS)
        return new SegmentRawSet(english, japanese, JapaneseWord: japanese.Count == 1);
    }

    /// <summary>
    /// 1 音確定 (Shift+↓): 先頭の 1 音 (英字は 1 文字) だけを、見えている形で確定する。残りは入力のまま続ける。
    /// 1 音だけでは語にならないので、変換・英語/日本語の学習はせず、前の確定の確定し直しの対象にもしない。
    /// </summary>
    private void CommitFirstSound()
    {
        if (_text.TakeFirst() is not { } first)
        {
            // 入力途中の子音だけ (語末の n など) が残っているなら、それを確定する (n → ん)。
            Commit();
            return;
        }
        // 一部を確定したので、再変換の Esc で元の文字を書き戻さない (確定した分と二重になる)。
        _reconvertOriginal = null;
        // 最後の 1 音なら入力を終える (表示は閉じる)。
        if (_text.IsEmpty) CommitText("", first.English);
        // 残りは語の途中から始まるので、このあとの確定で英字 / かなの選び方 (F6〜F10) や変換を学習しない (kanpai の npai を英字として覚えない)。
        else _firstSoundCommitted = true;
        var text = first.Text;
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, null);
        ClearCorrectable();
        // 前の確定の、確定後の F10 / F6 の記録も消す (入力欄の末尾が変わった。部分確定 CommitPart と同じ。R46-2)
        _lastWord = null;
        _typedSpaceCommitted = false;
        _lastCommitEnglish = first.English;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        // 残りの入力の文脈 (変換・英語の判定) は、確定した 1 音の後ろとして続ける。
        _precedingText = (_precedingText ?? "") + text;
        _text.PrecedingEnglish = first.English;
        _text.PrecedingTail = _precedingText;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>
    /// 英単語で終わる文字列の最後の語が、よくある打ち間違い (teh、recieve) なら正しい綴りにする (Space で確定するとき)。
    /// </summary>
    private string FixEnglishTypo(string text)
    {
        // 注意: 今の Mac 版のスペルチェッカーには打ち間違いの自動修正が無いので、守った区間 (保護区間 /tmp/teh) は直らない。
        // 自動修正を足すと /tmp/teh も /tmp/the に直してしまうので、そのときは保護区間を除くこと。
        if (!_options.CorrectTypos()) return text;
        var start = text.Length;
        while (start > 0 && char.IsAsciiLetter(text[start - 1])) start--;
        if (start == text.Length || _detector.EnglishAutoCorrection(text[start..]) is not { } right) return text;
        Diagnostics.Log.Decision($"英語の打ち間違いを直しました: {Diagnostics.Log.Text(text[start..])}→{Diagnostics.Log.Text(right)}");
        return text[..start] + right;
    }

    /// <summary>
    /// ユーザーが自分で英字 / かなに直して確定した語を覚える (api と打って F10 で英字にした → 次から api は英字)。
    /// 自動の判定と違う方を選んだときだけ。1 語の英字だけを対象にする。
    /// </summary>
    private void LearnLanguage()
    {
        if (_firstSoundCommitted || _escReverted) return;
        // ローマ字の再変換は、選んだ文をまるごと日本語にした (語を自分で直した) のではない。文の中の英単語を日本語と覚えない。
        // 変換後も続けて入力で文節を固定したあと (_headCount > 0) は、_text は続けて打った分だけなので、その語の F6 / F10 は今までどおり覚える
        if (_reconvertRomaji && _headCount == 0) return;
        if (_options.Languages is not { } memory) return;
        var raw = _text.Raw;
        var automatic = _text.Segments(final: true);
        // 学習の単位は、判定と同じ区間の語 (sushi)。打った英字まるごと (kyouhasushidesu) では、判定で引かれず効かない。
        // 語として覚えられるか (2 文字以上の英字だけ) は Remember が確かめる (入力に「、」や数字が混ざっても、英語の区間 sushi は覚える。R46-4)
        void RememberWord(string word, bool english) => RememberLanguage(word, english, explicitChoice: true);
        switch (_text.Mode)
        {
            case DisplayMode.HalfWidthAlphanumeric or DisplayMode.FullWidthAlphanumeric when !automatic.All(s => s.IsEnglish):
                // 日本語の区間が 1 つだけ (英語の区間なし) のときだけ。混ざっていると、どの語を英語にしたいか決められない
                if (automatic.Count == 1 && !IsKanaAfterEnglish(raw, _text.PrecedingTail)) RememberWord(raw, english: true);
                break;
            case DisplayMode.Hiragana or DisplayMode.Katakana or DisplayMode.HalfWidthKatakana when automatic.Any(s => s.IsEnglish):
                foreach (var segment in automatic.Where(s => s.IsEnglish)) RememberWord(segment.Raw, english: false);
                break;
            case DisplayMode.Auto when _text.LevelOverride is not null && automatic.All(s => s.IsEnglish):
                // 判定の強さが手動で、Tab で提案どおり英字にした。
                foreach (var segment in automatic) RememberWord(segment.Raw, english: true);
                break;
        }
    }


    /// <summary>
    /// 直前に確定した語。英語とも日本語とも読める語 (i, sushi) を文脈が分からないまま確定したとき、
    /// 次の語で文脈がはっきりしたら確定し直す (I want: 「胃」→「I」)。キャレットが動いたら (ほかのキー・クリック) 無効。
    /// KeepEnglish = 英字で確定した語のうち、後ろに日本語が続いても英字のままにする語 (<see cref="StaysEnglishBeforeJapanese"/>。要件 135)。
    /// </summary>
    private sealed record CommitRecord(string Text, string Raw, bool English, bool SpaceIntended, bool KeepEnglish);

    /// <summary>
    /// 確定後の F10 / F6 (<see cref="TryToggleLastWord"/>) で直せる、直前に確定した 1 回分。表示した文字・打った英字・英語の区間があるか・日本語の区間があるか・確定した時刻。
    /// 単位は語ではなく「確定 1 回分」まるごと (変換中の F10 / F6 と同じ): 「きょうはsushiです」は英語も日本語も含むので、F6 でも F10 でも直せる (R43-1)。
    /// 自動の確定し直し用の <see cref="_correctable"/> とは別に持つ: そちらに全部の確定を入れると、曖昧でない語まで自動で書き換わる (R41-1)。
    /// </summary>
    /// <remarks>
    /// Raws = 英語だった区間・日本語だった区間それぞれの打った英字。
    /// 判定は区間の語 (sushi) で学習を引くので、学習も確定 1 回分まるごとの Raw (kyouhasushidesu) ではなく、この区間の語単位で行う。
    /// </remarks>
    private sealed record LastWord(string Text, string Raw, bool HasEnglish, bool HasJapanese, long Time, SegmentRawSet Raws);

    /// <summary>
    /// 確定の区間ごとの打った英字。JapaneseWord = 日本語の区間が 1 語と言えるか (F10 で英語として覚えてよいか)。
    /// 変換して確定したなら日本語の文節が 1 つ、変換しない確定なら日本語の区間が 1 つ。
    /// </summary>
    private sealed record SegmentRawSet(IReadOnlyList<string> English, IReadOnlyList<string> Japanese, bool JapaneseWord);

    private LastWord? _lastWord;

    /// <summary>
    /// 直前の 1 回分を直せる時間 (ミリ秒)。目で確かめて F 段へ手を伸ばすまでに 1〜2.5 秒かかるので、自分の確定を信じる時間 (<see cref="OwnCommitTrustMs"/> = 1.5 秒) とは分けて 3 秒にした (R43-2)。
    /// 主な安全装置は、末尾一致と、Swift が書き換え前に中身を確かめること。時間は、マウス押下が届かないアプリで、キャレットが動いたのに記録が残り続けないための保険。
    /// 実機で 3〜5 秒の間で決める (押したときの経過ミリ秒を診断ログに出す)。
    /// </summary>
    private const long LastWordTrustMs = 3000;

    /// <summary>
    /// F6 で英字からかなに直して開いた変換ボックスの元。Raw = 打った英字、Lead / Tail = 記録した文字の前後の空白 (直さずに残す)、
    /// Body = 入力欄から消した文字 (Esc で書き戻す)、Previous = 直す前の記録 (Esc で戻す)。
    /// Enter で確定するときに Raw を日本語として学習する (Esc では学習しない)。
    /// </summary>
    private sealed record ToggleBox(string Raw, string Lead, string Tail, string Body, LastWord Previous);

    private ToggleBox? _toggleBox;

    /// <summary>
    /// 直前のトグルを取り消す (<see cref="CancelToggle"/>) ための控え。Swift が入力欄の書き換えを確かめられず飛ばしたとき、
    /// 変換ボックス・記録・学習を直前に戻す (R41-3)。
    /// </summary>
    private sealed record ToggleUndo(LastWord Previous, List<CommitRecord> Correctable, string? OwnText, bool? OwnEnglish, long OwnTime, bool OpenedBox, LanguageMemory.RememberUndo? Learning);

    private ToggleUndo? _toggleUndo;
    private string? _toggleNotice;

    /// <summary>続けて確定した、英語とも日本語とも読める語 (古い順)。make sure you → have で全部英語に直す。</summary>
    private readonly List<CommitRecord> _correctable = [];
    private const int MaxCorrectable = 4;
    private bool _spaceStartedConversion;

    /// <summary>今の変換を Tab で始めたか (変換中の Tab で候補を送るため。issue #219)。</summary>
    private bool _tabStartedConversion;

    /// <summary>
    /// この変換で「Tab で格子状に広げる」(TabGrid) が効いたか。ON のとき、変換中の Tab で候補ウィンドウを
    /// 格子状 (5 列) に広げる。変換を始め直すと false に戻す (本家 #1016)。
    /// </summary>
    private bool _gridCandidates;

    /// <summary>
    /// 縦の候補一覧で 1 行目に見えている候補の位置 (SetCandidateListTop で受け取る。要件 119)。数字キー n は「この位置 + n - 1」で選ぶ。
    /// 格子 (_gridCandidates) の番号は先頭の 9 マスに固定なので使わない。変換を始めるとき (StartConversion など) に 0 に戻す
    /// (Swift も一覧を読み直すたびに 0 を知らせる)。
    /// </summary>
    private int _candidateListTop;

    /// <summary>変換を始めてから、候補を動かす操作 (Space・↓・↑・PageUp/Down・← →) をしたか。TypeDigitsAfterConversion が ON のとき、動かす前の数字は入力になる。引数の後の Space を空白つきで見せるのも、動かす前だけ (<see cref="ShowsTypedSpace"/>)。</summary>
    private bool _candidatesMoved;

    /// <summary>再変換で置き換えた元の文字列 (Esc で取り消すときに書き戻す)。再変換中でなければ null。</summary>
    private string? _reconvertOriginal;

    /// <summary>Chrome・Safari の入力欄は行末の空白を U+00A0 で持つことがあるので、比べる前に半角空白に揃える。</summary>
    private static string NoBreakToSpace(string text) => text.Replace('\u00A0', ' ');

    /// <summary>キャレットが動いたかもしれないとき (Meltype を通らなかったキー・クリック)。直前の語は確定し直さない。</summary>
    public void ForgetLastCommit()
    {
        FlushPendingLearning();
        ClearCorrectable();
        _lastWord = null;
    }

    /// <summary>
    /// 確定した直後の語を、1 キーで英字 (F10) / かな (F6) に直す。変換ボックスが無く、記録があり、キャレットの前 (precedingText) の末尾が
    /// 記録と一致したときだけ直して true (R41-4)。そうでなければ何もせず false で、キーはアプリに渡す (読めないホストでは飲み込まない)。
    /// 記録は選択に頼らない: 選択を返さないホスト (ターミナル・Google ドキュメント) でも、確定し直しと同じ「消す前に中身を確かめる」形で直せる。
    /// 英字にする: 入力欄の語を打った英字に置き換えて確定し、英字として学習する (2 回ルールはそのまま。1 回目で効かなければ <see cref="TakeToggleNotice"/>)。
    /// かなにする: 入力欄の語を消し、打った英字を読みにした変換ボックスを開く。Enter で確定したときに日本語として学習し、Esc なら元の語を書き戻す。
    /// 記録の前後の空白 (確定の Space・英単語の前後の空白の設定) は直さずに残す。
    /// </summary>
    public bool TryToggleLastWord(bool toEnglish, string? precedingText) => TryToggleLastWord(toEnglish, precedingText, dropTail: false);

    /// <summary>
    /// 英語で確定して空白を入れた直後の 2 回目の Space (設定 DoubleSpaceToJapanese)。F6 と同じく直前の語だけを消して読みの変換ボックスを開くが、
    /// 確定の空白も一緒に取り、Enter で確定しても空白は戻さない (Esc なら語も空白も書き戻す)。
    /// 直前の確定が英語だけで、空白で終わり、空白を含まない 1 語のときだけ効く。そうでなければ何もせず false (Space はそのまま空白になる)。
    /// </summary>
    public bool TryDoubleSpaceToJapanese(string? precedingText)
    {
        if (!_options.DoubleSpaceToJapanese() || IsComposing) return false;
        if (_lastWord is not { HasEnglish: true, HasJapanese: false } word) return false;
        var trimmed = word.Text.TrimEnd(' ');
        if (trimmed.Length == 0 || trimmed.Length == word.Text.Length || trimmed.Any(char.IsWhiteSpace) || word.Raw.Any(char.IsWhiteSpace)) return false;
        return TryToggleLastWord(toEnglish: false, precedingText, dropTail: true);
    }

    /// <summary>preceding の末尾が recorded と、ASCII の英字の大文字小文字を除いて同じか (長さは同じ・他の文字は完全一致)。ß など ASCII 以外の変換は同じとみなさない。</summary>
    private static bool SameWordIgnoringAsciiCase(string preceding, string recorded)
    {
        if (preceding.Length < recorded.Length) return false;
        var offset = preceding.Length - recorded.Length;
        for (var i = 0; i < recorded.Length; i++)
        {
            char a = preceding[offset + i], b = recorded[i];
            if (a == b) continue;
            if (!(char.IsAsciiLetter(a) && char.IsAsciiLetter(b) && char.ToLowerInvariant(a) == char.ToLowerInvariant(b))) return false;
        }
        return true;
    }

    private bool TryToggleLastWord(bool toEnglish, string? precedingText, bool dropTail)
    {
        _toggleUndo = null;
        _toggleNotice = null;
        if (IsComposing || _lastWord is not { } word) return false;
        var elapsed = Environment.TickCount64 - word.Time;
        // 有効時間を実機で決めるための記録 (3〜5 秒の間で決める)
        Diagnostics.Log.Info($"確定後の {(toEnglish ? "F10" : "F6")}: 確定から {elapsed} ミリ秒");
        if (elapsed >= LastWordTrustMs)
        {
            _lastWord = null;
            return false;
        }
        // 確定 1 回分まるごとが対象: F10 は日本語の区間があるとき、F6 は英語の区間があるときだけ効かせる
        if (!(toEnglish ? word.HasJapanese : word.HasEnglish) || precedingText is null) return false;
        var preceding = NoBreakToSpace(precedingText);
        var recorded = NoBreakToSpace(word.Text);
        // 画面の語。アプリが語頭などを大文字にした (TextEdit の自動大文字化: can→Can) ときは記録と大文字小文字だけが違う。
        // 2 回目の Space の読み直しでだけ、ASCII の英字の大文字小文字の違いに限って同じ語とみなす (消すのは画面にある文字列、読みは記録の raw=小文字側)
        var exact = preceding.EndsWith(recorded, StringComparison.Ordinal);
        var caseOnly = !exact && dropTail && SameWordIgnoringAsciiCase(preceding, recorded);
        var onScreen = caseOnly ? precedingText[^word.Text.Length..] : word.Text;
        if (caseOnly)
            Diagnostics.Log.Decision($"画面の語 {Diagnostics.Log.Text(onScreen)} は記録と大文字小文字だけが違うので、同じ語として読み直します");
        if (!exact && !caseOnly)
        {
            Diagnostics.Log.Decision("キャレットの前の文字が記録と違うので、確定後の F10 / F6 は効かせません");
            _lastWord = null;
            return false;
        }
        var lead = recorded.Length - recorded.TrimStart(' ').Length;
        var tailLength = recorded.Length - recorded.TrimEnd(' ').Length;
        if (lead + tailLength >= recorded.Length) return false;
        var body = onScreen[lead..];
        var tail = word.Text[^tailLength..];
        var beforeBody = preceding[..^body.Length];
        var previousCorrectable = _correctable.ToList();
        var ownText = _lastCommitText;
        var ownEnglish = _lastCommitEnglish;
        var ownTime = _lastCommitTime;

        if (toEnglish)
        {
            var replacement = word.Raw + tail;
            if (replacement == body) return false;
            // 学習するのは、確定が日本語の区間 1 つだけのとき。英語と日本語が混ざった確定 (きょうはsushiです) は、どの語を覚えるか決められない (文全体を英字にするのは稀) ので学習しない
            // 変換して確定したなら日本語の文節が 1 つのときだけ (今日は|寒い のような文は覚えない)。変換しない確定は日本語の区間が 1 つなら覚える
            var learnable = !_options.LearningPaused() && word.Raws is { English.Count: 0, Japanese.Count: 1, JapaneseWord: true } && !IsKanaAfterEnglish(word.Raws.Japanese[0], preceding[..^recorded.Length]);
            var learning = learnable ? _options.Languages?.RememberUndoable(word.Raws.Japanese[0], english: true, explicitChoice: true) : null;
            // 2 回ルール: よく使う日本語 (sushi・kyouha) は、はっきり英字にしても 1 回目は効かない。そのことを 1 回だけ知らせる (学習したときだけ)
            if (learning is not null && _options.Languages!.Get(word.Raws.Japanese[0].ToLowerInvariant()) != true) _toggleNotice = "もう一度英字にすると覚えます";
            Diagnostics.Log.Decision($"確定した直後の語を英字にしました: {Diagnostics.Log.Text(body)}→{Diagnostics.Log.Text(replacement)}");
            _host.DeleteBackward(body.Length, body);
            _host.CommitText(replacement);
            // 手で直した語を、自動の確定し直しが元に戻さない (R41-2)
            ClearCorrectable();
            // 次の F6 で日本語として覚え直すのは、元の英語の区間の語と、今 F10 で英語として覚えた語
            _lastWord = new LastWord(replacement, word.Raw, HasEnglish: true, HasJapanese: false, Environment.TickCount64,
                new SegmentRawSet(learnable ? [.. word.Raws.English, word.Raws.Japanese[0]] : word.Raws.English, [], JapaneseWord: false));
            SetOwnContext(beforeBody + replacement, english: true);
            Committed?.Invoke(replacement);
            _toggleUndo = new ToggleUndo(word, previousCorrectable, ownText, ownEnglish, ownTime, OpenedBox: false, learning);
            return true;
        }

        var kana = _detector.Romaji.ConvertForDisplay(word.Raw.ToLowerInvariant(), final: true);
        // かなに読めない語 (数字・記号・綴りがローマ字として成り立たない語) は直せないので、キーをそのまま通す
        if (kana.Length == 0 || kana.Any(char.IsAsciiLetter) || !kana.Any(c => c is >= 'ぁ' and <= 'ゖ')) return false;
        BeginComposition();
        // 変換の文脈は、消す語の前。BeginComposition は今の入力欄の文字 (消す語を含む) と、自分が最後に確定した語 (英語) を文脈にするので、直す
        _precedingText = beforeBody;
        _text.PrecedingEnglish = LanguageOf(beforeBody);
        _text.PrecedingEnglishSentence = IsEnglishSentence(beforeBody);
        _text.PrecedingTail = beforeBody;
        _reconvertOriginal = body;
        _text.SetKana(kana);
        StartConversion();
        if (!_converting)
        {
            _text.Clear();
            _reconvertOriginal = null;
            return false;
        }
        Diagnostics.Log.Decision($"確定した直後の語をかなにして変換を始めました: {Diagnostics.Log.Text(body)}→{Diagnostics.Log.Text(kana)}");
        _host.DeleteBackward(body.Length, body);
        _toggleBox = new ToggleBox(word.Raw, word.Text[..lead], dropTail ? "" : tail, body, word);
        _lastWord = null;
        ClearCorrectable();
        SetOwnContext(beforeBody, LanguageOf(beforeBody));
        _toggleUndo = new ToggleUndo(word, previousCorrectable, ownText, ownEnglish, ownTime, OpenedBox: true, Learning: null);
        _gate.Capture();
        return true;
    }

    /// <summary>
    /// 直前の確定後の F10 / F6 を、なかったことにする。Swift が入力欄の書き換えを確かめられず飛ばしたときに呼ぶ (変換ボックスも出さない)。
    /// 変換ボックス・記録・学習・自分の確定の記録を、トグルの前に戻す (R41-3)。直前にトグルしていなければ何もしない。
    /// </summary>
    public void CancelToggle()
    {
        if (_toggleUndo is not { } undo) return;
        _toggleUndo = null;
        _toggleNotice = null;
        if (undo.OpenedBox)
        {
            _text.Clear();
            _converting = false;
            _clauses = [];
            _selectedClause = 0;
            _headCount = 0;
            _fixedUnits = [];
            _retypeSuffix = null;
            _reconvertOriginal = null;
            _toggleBox = null;
            ResetPrediction();
        }
        if (undo.Learning is not null) _options.Languages?.Undo(undo.Learning);
        ClearCorrectable();
        _correctable.AddRange(undo.Correctable);
        _lastCommitText = undo.OwnText;
        _lastCommitEnglish = undo.OwnEnglish;
        _lastCommitTime = undo.OwnTime;
        // 確かめられないアプリでもう一度押しても、また飛ばして取り消すだけなので、記録は捨てる (R43-7)
        _lastWord = null;
        Diagnostics.Log.Decision("入力欄の書き換えを確かめられなかったので、確定後の F10 / F6 を取り消しました");
    }

    /// <summary>直前のトグルを取り消すための控えを捨てる (次のキーを処理するとき。取消は書き換えの直後にだけ呼ぶ)。</summary>
    internal void DiscardToggleUndo() => _toggleUndo = null;

    /// <summary>トグルで 1 回目の学習が効かなかったときの案内 (1 回だけ。無ければ null)。</summary>
    public string? TakeToggleNotice()
    {
        var notice = _toggleNotice;
        _toggleNotice = null;
        return notice;
    }

    /// <summary>自分が最後に確定した文字の記録 (次の入力の文脈。アプリの読みが遅れても使う) を、書き換えた入力欄に合わせる。</summary>
    private void SetOwnContext(string? preceding, bool? english)
    {
        _lastCommitText = preceding is null ? null : preceding.Length > 20 ? preceding[^20..] : preceding;
        _lastCommitEnglish = english;
        _lastCommitTime = Environment.TickCount64;
    }

    /// <summary>F6 で開いた変換ボックスで F10: 打った英字どおりに戻す (往復)。学習はしない (F6 は Enter のときに学習するので、戻す学習が無い)。</summary>
    private void RevertToggleBox()
    {
        var box = _toggleBox!;
        _toggleBox = null;
        _text.Clear();
        _converting = false;
        _clauses = [];
        _selectedClause = 0;
        _reconvertOriginal = null;
        ResetPrediction();
        var restored = box.Raw + box.Tail;
        _host.CommitText(restored);
        _lastWord = new LastWord(restored, box.Raw, HasEnglish: true, HasJapanese: false, Environment.TickCount64, new SegmentRawSet(box.Previous.Raws.English, [], JapaneseWord: false));
        SetOwnContext((_precedingText ?? "") + restored, english: true);
        Committed?.Invoke(restored);
    }

    /// <summary>
    /// 再変換した変換ボックスを取り消した (変換前の Esc、F6 の箱で読みを消し切った BackSpace): 置き換えた元の文字を書き戻す (消えないように)。
    /// 確定後の F6 で開いた変換ボックスなら、直す前の記録も戻す (学習はまだしていない)。学習・文脈の記録はしない。
    /// </summary>
    private void RestoreReconvertedOriginal()
    {
        if (_reconvertOriginal is not { } original) return;
        _reconvertOriginal = null;
        _host.CommitText(original);
        if (_toggleBox is { } box) RestoreToggleBox(box);
    }

    /// <summary>F6 で開いた変換ボックスを Esc で取り消した: 消した語を書き戻し、記録も元に戻す。</summary>
    private void RestoreToggleBox(ToggleBox box)
    {
        _toggleBox = null;
        // Space 2 回の読み直し (語 + 空白を取った) を Esc で戻したあと、続けて Space を押したら普通の空白にする
        // (戻したのに、また読み直しが始まってしまうのを避ける。査読の指摘)。
        _lastWord = _options.DoubleSpaceToJapanese() && box.Body.EndsWith(' ')
            ? null
            : box.Previous with { Time = Environment.TickCount64 };
        SetOwnContext((_precedingText ?? "") + box.Body, box.Previous.HasEnglish && !box.Previous.HasJapanese);
    }

    /// <summary>F6 で開いた変換ボックスを、変換中のまま Esc 1 回で取り消す: 元の語を書き戻して閉じる (ローマ字の再変換と同じ。R43-8)。</summary>
    private void CancelToggleBoxToOriginal(ToggleBox box)
    {
        _text.Clear();
        _converting = false;
        _clauses = [];
        _selectedClause = 0;
        ResetPrediction();
        if (_reconvertOriginal is { } original)
        {
            _reconvertOriginal = null;
            _host.CommitText(original);
        }
        RestoreToggleBox(box);
    }

    /// <summary>
    /// 変換中でない Enter・Tab をアプリに渡した。アプリの入力欄には改行・タブが入るので、自分の確定の記録 (直後の 1.5 秒は入力欄より優先して使う) にも入れる。
    /// 入れないと、2 行目の文頭の語が直前の行の最後の文字につながって見え (Hi therePlease)、英文と読めない (実機のトレースで見つかった)。
    /// Space (Shift+Space も。選択が無ければアプリに空白が入る) も同じ: 日本語を確定してから Space で空白を入れ、/tmp/foo を打つとき、空白の後を語の頭と読めず、パスを守れない (査読 R57 必須 A)。
    /// 空白つきの引数を Enter で確定した直後 (<see cref="CommitTypedSpace"/>) に行が変わったら、次の行は英語の後ろとみない (要件 145)。
    /// </summary>
    public void NoteBreakKeyPassedToApp(int vk, bool shift = false)
    {
        // 間に Enter・Tab・Space・BackSpace が入ったら、「to do 」の取り消しはもう使わない (キャレット前の文字が変わるので、ユーザーが打った文字を消してしまう)
        _pairedRevert = null;
        if (_lastCommitText is null)
        {
            ResetContext();
            return;
        }
        // BackSpace で、記録の最後の改行・タブ・空白が消える (I want ⏎⌫to go)。本文を消したときは前の確定の記録を捨て、
        // アプリの入力欄を読む (空の入力欄で macOS の attributedSubstring が nil を返しても、消した前の語を持ち越さない。要件 090)。
        if (vk == VirtualKeys.Back)
        {
            // 確定済みの文字が 1 字消えるので、確定し直しの記録 (キャレット前の文字との照合に使う) はもう合わない
            ClearCorrectable();
            if (_lastCommitText.EndsWith('\n') || _lastCommitText.EndsWith('\t') || _lastCommitText.EndsWith(' ')) _lastCommitText = _lastCommitText[..^1];
            else ResetContext();
            return;
        }
        // Shift+Tab はタブが入るとは限らないので足さず、直前の文脈も維持する (既存仕様)。
        if (vk == VirtualKeys.Tab && shift) return;
        var added = vk == VirtualKeys.Return ? "\n" : vk == VirtualKeys.Tab ? "\t" : vk == VirtualKeys.Space ? " " : null;
        if (added is null)
        {
            ResetContext();
            return;
        }
        var joined = _lastCommitText + added;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        if (vk == VirtualKeys.Return && _typedSpaceCommitted) _lastCommitEnglish = false;
    }

    /// <summary>
    /// 修飾キーつきの Enter (Option+Enter の改行・Cmd+Enter の送信など) をアプリに渡した。改行が入るとは限らないので、記録には足さず、文脈も変えない。
    /// 空白つきの引数を Enter で確定した直後 (<see cref="CommitTypedSpace"/>) だけは、行が変わったものとして、英語の後ろとみない。
    /// </summary>
    public void NoteModifiedReturnPassedToApp()
    {
        if (_typedSpaceCommitted) _lastCommitEnglish = false;
    }

    /// <summary>ローマ字としても読める英語の代名詞 (you → よう、are → あれ、we → うぇ)。</summary>
    private static readonly HashSet<string> EnglishPronouns = new(StringComparer.OrdinalIgnoreCase) { "you", "are", "we", "me", "she" };

    /// <summary>
    /// 代名詞の直前に来る英語の機能語 (Are you・Thank you・Let me)。名詞 (iPhone you = iPhone 用・PC you = PC 用) は含めない。
    /// </summary>
    private static readonly HashSet<string> WordsBeforePronoun = new(StringComparer.OrdinalIgnoreCase)
    {
        "are", "is", "am", "was", "were", "do", "does", "did", "can", "could", "will", "would", "should", "shall", "have", "has", "had",
        "how", "what", "where", "who", "why", "when", "if", "that", "and", "but", "so", "because", "to", "for", "with", "about", "from", "like",
        "thank", "love", "miss", "see", "tell", "give", "show", "let", "call", "help", "hello", "hi", "hey", "bye", "hope", "think", "know", "want", "need",
    };

    /// <summary>
    /// go・so・do・to など、ローマ字としても読める英単語 (代名詞以外) の直前に来る英語の機能語。
    /// 上の一覧に、代名詞・助動詞・否定・頻度や動作を表す語などを足したもの (I go・we go・not go・please go・come here・also see)。
    /// ' を含む縮約形 (I'll go・can't see・let's go) は、一覧に無くても機能語として扱う。
    /// 名詞 (New York no tenki の York、dark mode no settei の mode、time・back・way …) は含めない: 名詞のあとの no・to・he は助詞のつもりのことが多い。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeAmbiguousWord = new(WordsBeforePronoun, StringComparer.OrdinalIgnoreCase)
    {
        "i", "you", "we", "they", "he", "she", "it", "me", "us", "them", "be", "may", "might", "must", "not", "never", "please", "going", "gonna", "wanna",
        "also", "always", "just", "really", "only", "even", "still", "ever", "oh", "been", "go", "come", "look", "stay", "get", "got", "went", "wait", "click", "live", "feel", "thanks", "ready", "able", "used",
    };

    /// <summary>助詞 (と・の・へ) と同じ綴りの英単語。代名詞のあとに来たら助詞のつもりのことが多い (I love you no koto = I love you のこと)。</summary>
    private static readonly HashSet<string> ParticleLikeWords = new(StringComparer.OrdinalIgnoreCase) { "to", "no", "he" };

    /// <summary>
    /// to・no・he (助詞と同じ綴り) の直前に来たとき、英語の続きと見なす語。go・so・do などと違い、to・no・he は日本語の助詞のつもりで打つことが多いので、
    /// 題名や名詞の末尾になりうる語 (Let It Go no uta、YouTube Live no haishin、SQL where no baai、Python and Go no hikaku) は含めない。
    /// 助動詞・否定・頻度を表す語など、文の途中にしか来ない語だけにする (査読 R10)。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeParticleLikeWord = new(StringComparer.OrdinalIgnoreCase)
    {
        "not", "never", "please", "going", "gonna", "wanna", "also", "always", "just", "really", "only", "even", "still", "ever", "been", "may", "might", "must", "got", "went", "ready", "able", "used",
    };

    /// <summary>縮約形か (I'll・can't・we're・I've・I'd・let's)。L'Arc・Moody's のような ' を含む名前は含めない (査読 R10)。</summary>
    private static bool IsContraction(string word)
    {
        var lower = word.ToLowerInvariant();
        return lower.EndsWith("n't", StringComparison.Ordinal) || lower.EndsWith("'ll", StringComparison.Ordinal) || lower.EndsWith("'re", StringComparison.Ordinal)
            || lower.EndsWith("'ve", StringComparison.Ordinal) || lower.EndsWith("'m", StringComparison.Ordinal) || lower.EndsWith("'d", StringComparison.Ordinal)
            || lower is "let's" or "it's" or "that's" or "what's" or "there's" or "here's" or "he's" or "she's" or "who's";
    }


    /// <summary>
    /// 直前に英語で確定した語が、英語の機能語 (Are・Thank・I) のすぐ後ろの、英語の文の続きか。
    /// そうなら、後ろに日本語が続いても (Are you すし？、I want to go すし) 日本語に確定し直さない。
    /// - you / are / we / me / she: 直前が <see cref="WordsBeforePronoun"/> のとき (本家 #265。「iPhone 用」の you は直す)
    /// - go・so・do・to など、それ以外の語: 直前が <see cref="WordsBeforeAmbiguousWord"/> のとき (本家 #317)。
    ///   日本語由来の語 (sushi・ramen: I love sushi + がすき) と 1 文字の i は、今までどおり確定し直す
    /// 英語の語の後ろ、は入力欄のキャレットの前 (自分の確定の記録・入力欄から読んだ文字) で見る。分からなければ false (従来どおり)。
    /// </summary>
    private bool StaysEnglishAfterFunctionWord(CommitRecord previous)
    {
        if (_precedingText is null) return false;
        var preceding = NoBreakToSpace(_precedingText);
        var original = NoBreakToSpace(previous.Text);
        if (!preceding.EndsWith(original, StringComparison.Ordinal)) return false;
        // Mac は ' を ’ (U+2019) で入れることがある。文字数は変わらないので、そろえて読む
        var before = preceding[..^original.Length].TrimEnd(' ').Replace('\u2019', '\'');
        var start = before.Length;
        while (start > 0 && (char.IsAsciiLetter(before[start - 1]) || before[start - 1] == '\'')) start--;
        // 直前が記号 (Hello, you) や英字でない文字のときは、従来どおり (語を取り出せない)
        // 語の前は、文頭・空白・行頭 (改行・タブの直後) のいずれか。2 行目以降の文は行頭から始まる (実機のトレースで見つかった)。
        // 日本語・記号・数字に直接つながるとき (これはwe) は読まない。
        if (start >= before.Length || (start > 0 && before[start - 1] is not (' ' or '\n' or '\r' or '\t'))) return false;
        var word = before[start..];
        if (EnglishPronouns.Contains(previous.Raw)) return WordsBeforePronoun.Contains(word);
        if (previous.Raw.Length < 2 || CompositionDetector.IsJapaneseOriginWord(previous.Raw.ToLowerInvariant())) return false;
        // to・no・he は、題名や名詞の末尾になりうる語の後ろ (Let It Go no uta) では助詞のつもりのことが多いので、狭い一覧にある語のときだけ残す
        if (ParticleLikeWords.Contains(previous.Raw)) return WordsBeforeParticleLikeWord.Contains(word) || IsContraction(word);
        return IsContraction(word) || WordsBeforeAmbiguousWord.Contains(word);
    }

    // ---- W12: 前の英単語を根拠に to / do / go などを英語側にする (本家 #1029 (3)) ----

    /// <summary>
    /// 英文の中で to の前に来る、疑問詞・to 不定詞を取る動詞や形容詞・前置詞 (What to do・Going to be・Ready to go・Due to)。
    /// 名詞・代名詞・接続詞・副詞・一般の形容詞 (free・good・it・and・not・thing・place・way・up・hard・about・get・back・next) は入れない:
    /// 後ろに日本語が続く「と」のつもりのことがあり、W12-1 の最初の一覧 (名詞・副詞を含む) は、日本語対照で 63 件を壊した (docs/W12_SHORTWORDS_2026-10-24.md §8)。
    /// </summary>
    private static readonly HashSet<string> WordsBeforeToInEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        "what", "where", "how", "who", "whom", "which", "when", "why", "going", "gonna", "want", "wants", "wanted", "need", "needs", "needed", "have", "has", "had", "used",
        "able", "unable", "ready", "supposed", "ought", "try", "tried", "trying", "hoping", "planning", "got", "due", "according", "thanks", "forward", "glad", "sorry", "listening", "talking",
    };

    /// <summary>
    /// (a) 文末の to を英語にしてよい前の語。<see cref="WordsBeforeToInEnglish"/> から what / try を除く:
    /// 「What と」「try と」を日本語として打つ対照 (日本語対照の表) を壊さないため。後ろに do / go / be が続けば (b) が直す。
    /// </summary>
    private static bool EndsSentenceInEnglish(string word) => word is not ("what" or "try") && WordsBeforeToInEnglish.Contains(word);

    /// <summary>"Welcome to Tokyo" のように、大文字始まりの固有名詞の前の to を英語にしてよい、前の語。Up・Back・Next・Trip・Way などの名詞・副詞は日本語の「と」とも読めるので入れない。</summary>
    private static readonly HashSet<string> WordsBeforeToBeforeProperNoun = new(StringComparer.OrdinalIgnoreCase)
    {
        "welcome", "thanks", "due", "according", "going",
    };

    /// <summary>
    /// 入力欄のキャレットの直前が「英単語 + 空白 1 つ」なら、その英単語 (小文字)。そうでなければ null。
    /// 空白が 2 つ以上・記号・数字・日本語・語の途中は null。
    /// </summary>
    private string? EnglishWordBeforeCaret()
    {
        if (_precedingText is null || _lastCommitEnglish != true) return null;
        return EnglishWordBefore(NoBreakToSpace(_precedingText));
    }

    private static string? EnglishWordBefore(string text)
    {
        var before = text.Replace('\u2019', '\'');
        if (before.Length < 2 || before[^1] != ' ' || before[^2] == ' ') return null;
        before = before[..^1];
        var start = before.Length;
        while (start > 0 && (char.IsAsciiLetter(before[start - 1]) || before[start - 1] == '\'')) start--;
        if (start >= before.Length || (start > 0 && before[start - 1] is not (' ' or '\n' or '\r' or '\t'))) return null;
        return before[start..].ToLowerInvariant();
    }

    /// <summary>previous (確定した to) の直前の英単語 (小文字)。入力欄の記録と食い違う・分からなければ null。</summary>
    private string? EnglishWordBeforeRecord(CommitRecord previous)
    {
        if (_precedingText is null) return null;
        var preceding = NoBreakToSpace(_precedingText);
        var original = NoBreakToSpace(previous.Text);
        if (!preceding.EndsWith(original, StringComparison.Ordinal)) return null;
        return EnglishWordBefore(preceding[..^original.Length]);
    }

    /// <summary>語の判定から外す、語末の句読点・閉じ記号。記号そのものは確定文字列に残す。</summary>
    private static bool IsTrailingWordPunctuation(char c) => c is
        '?' or '!' or '.' or ',' or ';' or ':' or ')' or ']' or '}' or '>' or '\'' or '"' or
        '？' or '！' or '。' or '，' or '、' or '；' or '：' or '）' or '］' or '｝' or '＞' or '」' or '』' or '】' or '》' or '〉' or '　';

    /// <summary>語末の記号を除いた部分。do? を do、to。 を to として、既存の判定に渡す。</summary>
    internal static string WordBeforeTrailingPunctuation(string raw)
    {
        var end = raw.Length;
        while (end > 0 && IsTrailingWordPunctuation(raw[end - 1])) end--;
        return raw[..end];
    }

    /// <summary>
    /// (a) 文の終わりの to。直前が英単語 + 空白 1 つで、その語が <see cref="WordsBeforeToInEnglish"/> にあるとき英語にする (Where to・Going to)。
    /// 前の語を問わない案は、Slack to・Chrome to・Meeting to を壊したので採らなかった (docs/W12_SHORTWORDS_2026-10-24.md)。
    /// </summary>
    private bool PreferEnglishAtSentenceEnd(string raw)
    {
        if (WordBeforeTrailingPunctuation(raw) != "to") return false;
        var word = EnglishWordBeforeCaret();
        return word is { Length: >= 2 } && EndsSentenceInEnglish(word);
    }

    /// <summary>
    /// (b) 直前に日本語 (と) で確定した to があり、その前が英単語 + 空白 1 つで、今の語が do / go / be のとき、
    /// to と今の語を両方英語にする (What to do・Time to go)。確定し直したら true。
    /// </summary>
    private bool TryPairToWithInfinitive(string raw, bool spaceIntended, ref string text)
    {
        if (WordBeforeTrailingPunctuation(raw) is not ("do" or "go" or "be") || _correctable.Count == 0) return false;
        var previous = _correctable[^1];
        if (previous.English || previous.Raw != "to" || previous.Text != "と" || !previous.SpaceIntended) return false;
        var word = EnglishWordBeforeRecord(previous);
        if (word is null || word.Length < 2 || !WordsBeforeToInEnglish.Contains(word)) return false;
        if (!ReplacePreviousWithEnglish(previous)) return false;
        text = raw + (spaceIntended ? " " : "");
        return true;
    }

    /// <summary>後ろの語が日本語と分かる助詞 (ha・no・to・so は英語の語でもあるので入れない)。</summary>
    private static readonly HashSet<string> JapaneseParticles = new(StringComparer.Ordinal) { "ga", "wo", "ni", "de", "mo", "ka", "ne", "wa", "na", "ze", "zo" };
    /// <summary>(b) で書き換えた直後だけ持つ「to do 」(英語) と「とど」(日本語)。次の確定で後ろが日本語だったときに戻す。</summary>
    private (string English, string Japanese)? _pairedRevert;

    /// <summary>確定し直しの記録を無効にする。取り消し (<see cref="_pairedRevert"/>) も同じ記録に頼るので、一緒に捨てる。</summary>
    private void ClearCorrectable()
    {
        _correctable.Clear();
        _pairedRevert = null;
    }

    /// <summary>
    /// (b) の取り消し。do / go / be を確定した時点では後ろの語が分からないので、いったん英語にしてから、
    /// 次の語が日本語 (ko ni・助詞) と分かったら「to do 」を「とど」に戻す (free to do ko ni iku → free とどこにいく)。
    /// 次の語が no・to・so・u のような英語とも読める語のときは戻せない (docs/W12_SHORTWORDS_2026-10-24.md §8)。
    /// </summary>
    private bool TryRevertPairedInfinitive(string raw, bool english, (string English, string Japanese)? pending)
    {
        if (pending is not { } p || !p.English.EndsWith(" ", StringComparison.Ordinal)) return false;
        // Enter 確定 (末尾に空白がない) は従来どおり戻さない。Space 確定の組だけ、語と空白の間の記号を許す。
        if (WordBeforeTrailingPunctuation(p.English[..^1]) is not ("to do" or "to go" or "to be")) return false;
        if (_precedingText is null || (!JapaneseParticles.Contains(raw) && (english || _detector.IsAmbiguousWord(raw))) || !raw.Any(char.IsAsciiLetter)) return false;
        if (!NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(p.English), StringComparison.Ordinal)) return false;
        Diagnostics.Log.Decision($"後ろが日本語だったので、to を日本語のままに戻しました: {Diagnostics.Log.Text(p.English)}→{Diagnostics.Log.Text(p.Japanese)}");
        _host.DeleteBackward(p.English.Length, p.English);
        _host.CommitText(p.Japanese);
        _lastCommitText = p.Japanese;
        _correctable.Clear();
        return true;
    }

    /// <summary>確定した to (と) を、英語の to に書き換える。</summary>
    private bool ReplacePreviousWithEnglish(CommitRecord previous)
    {
        var original = previous.Text;
        if (_precedingText is not null && (original.Length > 20 || !NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(original), StringComparison.Ordinal))) return false;
        var replacement = previous.Raw + (previous.SpaceIntended ? " " : "");
        Diagnostics.Log.Decision($"前の英単語に合わせて確定し直しました: {Diagnostics.Log.Text(original)}→{Diagnostics.Log.Text(replacement)}");
        _host.DeleteBackward(original.Length, original);
        _host.CommitText(replacement);
        _lastCommitText = replacement;
        _correctable.Clear();
        return true;
    }

    /// <summary>(c) 大文字始まりの語の前の to を、前の語が <see cref="WordsBeforeToBeforeProperNoun"/> にあるときだけ英語にする。</summary>
    private bool AllowToBeforeProperNoun(CommitRecord previous) =>
        previous.Raw == "to" && EnglishWordBeforeRecord(previous) is { } word && WordsBeforeToBeforeProperNoun.Contains(word);

    /// <summary>
    /// 英字で確定した語 (raw) が、すぐ後ろに日本語を続けて打っても英字のままになる語か (datawo → dataを。要件 135)。data・issue のような語と、英字と覚えた語が当たる。
    /// 前の英語のおかげで英字になった語 (I love の後の sushi。続けて打つと すしを) は当たらず、今までどおり日本語に確定し直す。
    /// 助詞と同じ綴りの to・no・he は、英字と覚えていても、英語の名前の後ろでは助詞のつもりのことが多いので除く (Google Chrome to ringo → とりんご)。
    /// </summary>
    private bool StaysEnglishBeforeJapanese(string raw)
    {
        if (ParticleLikeWords.Contains(raw)) return false;
        // 覚えた語は、打って確かめるまでもない。カスタムローマ字表に nw のようなキーがあると、下の判定では語の最後の n が wo の w とくっつき、覚えた token まで外れる
        // 学習を前の文脈ごとに分ける設定では、日本語の後ろで覚えた答えも見る (GitHub の後の repo は、今の文脈では覚えていない語に見える。要件 135 の追補)
        if (_detector.Memory is { } memory && (memory.Get(raw) == true || memory.Get(raw, context: false) == true)) return true;
        var text = new CompositionText(_detector) { Level = _options.Level };
        foreach (var c in raw + "wo") text.Append(c);
        return text.Segments(final: true) is [{ IsEnglish: true } first, ..] && first.Raw == raw;
    }

    /// <summary>
    /// 今確定しようとしている語 (raw) で文脈がはっきりしたら、直前に確定した英語とも日本語とも読める語を確定し直す。
    /// 例: 「i」を Space で「胃」にした後に want と打つ → 「I want」、「sushi 」の後に「がすき」 → 「すしがすき」。
    /// </summary>
    private void CorrectPreviousCommit(string raw, bool english, string text)
    {
        if (_correctable.Count == 0 || !_options.AutoCorrect()) return;
        var previous = _correctable[^1];
        List<CommitRecord> targets = [];
        string? replacement = null;
        if (!previous.English && english && (_detector.IsDefinitelyEnglish(raw) ||
            previous.Raw == "to" && AllowToBeforeProperNoun(previous) && _detector.IsDefinitelyEnglish(WordBeforeTrailingPunctuation(raw))))
        {
            // 日本語で確定した語を英語に: 代名詞の i は I にし、Space で変換していたなら空白も入れる。
            // その前にも Space で区切って日本語にした語が続いていれば、まとめて英文に直す (make sure you have)。
            var start = _correctable.Count - 1;
            while (start > 0 && !_correctable[start - 1].English && _correctable[start - 1].SpaceIntended) start--;
            targets = _correctable.Skip(start).ToList();
            // 助詞と同じ形の短い語 (to, no) 1 語だけを、大文字で始まる語 (固有名詞) で直すことはしない (Google と Apple は日本語でもよく書く)。
            // 小文字の英単語で英文と分かったとき (let me know、do it) は直す。
            if (targets.Count == 1 && targets[0].Raw.Length <= 2 && targets[0].Raw != "i" && char.IsAsciiLetterUpper(raw.FirstOrDefault(char.IsAsciiLetter)) && !AllowToBeforeProperNoun(targets[0])) return;
            replacement = string.Concat(targets.Select(t => (t.Raw == "i" ? "I" : t.Raw) + (t.SpaceIntended ? " " : "")));
        }
        else if (previous.English && !english && !_detector.IsAmbiguousWord(raw) && raw.Any(char.IsAsciiLetter))
        {
            // 日本語をひと続きに打っても英字のままの語 (data・issue) と、英字と覚えた語は、分けて打っても英字のまま (dataを確認。要件 135)。
            if (previous.KeepEnglish) return;
            // コード系アプリで、打ったままの半角で確定した語 (b・v2) は、日本語が続いたとは限らない。前の語は、よく使う日本語の読み (OK sore v2 の それ) と
            // 助詞 (Claude Code no v2 の の) のときだけ戻し、ほかの英単語 (npm run b の run) と 1 文字の a・i (cp a b) は戻さない (要件 139)
            if (_options.CodeApp() && text.TrimEnd(' ') == raw && _detector.IsCommonJapanese?.Invoke(previous.Raw) != true &&
                !Particles.Contains(_detector.Romaji.ConvertForDisplay(previous.Raw.ToLowerInvariant(), final: true))) return;
            // 英語の機能語のすぐ後ろで確定した語 (Are you・I want to go) は、後ろに日本語が続いても英語のまま (Are you すし？)。
            if (StaysEnglishAfterFunctionWord(previous)) return;
            // 英語で確定した語を日本語に (Space で空白を入れていたら取る)。
            targets = [previous];
            replacement = _detector.Romaji.ConvertForDisplay(previous.Raw.ToLowerInvariant(), final: true);
        }
        var original = string.Concat(targets.Select(t => t.Text));
        if (replacement is null || replacement == original) return;

        // キャレットの前の文字が記録と違う (クリックで別の場所へ移った、など) なら、別の場所の文字を消してしまうので直さない。
        // 20 文字を超える分は前の文字列と比べられないので、その場合も直さない (安全側)。
        if (_precedingText is not null && (original.Length > 20 || !NoBreakToSpace(_precedingText).EndsWith(NoBreakToSpace(original), StringComparison.Ordinal)))
        {
            Diagnostics.Log.Decision("キャレットの前の文字が記録と違うので確定し直しません");
            _correctable.Clear();
            return;
        }

        Diagnostics.Log.Decision($"前後の文脈に合わせて確定し直しました: {Diagnostics.Log.Text(original)}→{Diagnostics.Log.Text(replacement)}");
        _host.DeleteBackward(original.Length, original);
        _host.CommitText(replacement);
        _lastCommitText = replacement;
        _correctable.Clear();
    }

    /// <summary>
    /// 英単語のすぐ後ろ (before の最後が英字か数字) に打った まで・でも・かな・ごと・だし・から・だね か (要件 147)。
    /// 英字に直しても、その綴りを英語と覚えない (覚えると、日本語だけの asitamade まで「あしたmade」になる)。次に英単語を確定しても、英字に確定し直さない。
    /// </summary>
    private static bool IsKanaAfterEnglish(string raw, string? before) => CompositionDetector.IsKanaWordAfterDigits(raw) && CompositionDetector.EndsWithLetterOrDigit(before);

    /// <summary>選び直した文節を学習する (次に同じ読みを変換したとき最初の候補にする)。</summary>
    private void Learn()
    {
        if (_firstSoundCommitted) return;
        // 変換の候補から打ったままの英字 (api) を選んで確定したら、その語は次から英字にする (F10 と同じ)。
        foreach (var clause in _clauses.Where((c, at) => !IsClipboardChoice(c) && !c.IsEnglish && c.Changed && c.Raw is { } raw && c.Text == raw && !IsKanaAfterEnglish(raw, at > 0 ? _clauses[at - 1].Text : _precedingText)))
        {
            RememberLanguage(clause.Raw!, english: true, explicitChoice: false);
        }
        // 英語と判定した語で日本語の候補 (go → 語) を選んだら、その語は次から日本語にする (F6 と同じ)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && c.IsEnglish && IsJapaneseText(c.Text) && c.Reading.All(char.IsAsciiLetter)))
        {
            RememberLanguage(clause.Reading, english: false, explicitChoice: false);
        }
        // 英訳を選んだら、英訳の記録に (普通の変換の学習より弱く効く)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && c.Translations.Contains(c.Text)))
        {
            RememberTranslation(clause.Reading, clause.Text);
        }
        LearnConversion();
        RecordSuggestions(_clauses);
        TouchUsed(_clauses);
        // 学習を一時停止している間は、覚えないだけでなく、かなを選んで忘れる (下の Forget) もしない (要件 164)
        if (_options.History is not { } history || _options.LearningPaused()) return;
        var hold = HoldLearning;
        // 覚える読みの条件は ConversionHistory.IsLearnableReading (読み込みと同じ。1 文字のかな・英字は覚えない)。
        foreach (var clause in _clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && c.Changed && ConversionHistory.IsLearnableReading(c.Reading)))
        {
            // 英字の後ろの数字 (file1 の 1) で選び直した字は、その場だけ。数字だけを変換したときの学習は、増やしも消しもしない (要件 141)
            if (clause.IsDigitsAfterEnglish) continue;
            // かな・カタカナのまま確定したのは、その場限りのことが多いので覚えない。
            // ただし候補を選び直して (Changed) かなにしたなら、その読みで前に覚えた語は忘れる (本家 #2213。
            // 覚えた語が最初の候補に出続け、かなを選んで確定しても直らなかった)。変換せず Enter で確定しただけ (Changed でない) では忘れない。
            // 半角カナは対象外 (覚えないだけ)。
            if (clause.Text == clause.Reading || clause.Text == CompositionText.ToKatakana(clause.Reading))
            {
                history.Forget(clause.Reading);
                continue;
            }
            // 打ったままの英字を選んだのは、上で英語として覚えた。
            if (IsTrailingCommaMarkChoice(clause)) continue;
            if (clause.Text == CompositionText.ToHalfWidthKatakana(clause.Reading) || clause.Text == clause.Raw) continue;
            // 英訳は上で英訳の記録に入れた (ここで覚えると次から 1 番目に出てしまう)。
            if (clause.Translations.Contains(clause.Text)) continue;
            // 計算の記号 (かける → ×)・日付と時刻 (いま → 17:22) も覚えない
            if (IsMathSymbolChoice(clause) || IsDateTimeChoice(clause) || IsNumberChoice(clause) || IsUnitChoice(clause) || IsSeasonalChoice(clause) || IsEmojiChoice(clause)) continue;
            if (hold && history.RememberUndoable(clause.Reading, clause.Text) is { } undo) _undoLearning.Add(() => history.Undo(undo));
            else history.Remember(clause.Reading, clause.Text);
        }
    }

    /// <summary>学習済みの語をそのまま確定したときも、回数と新しさを更新する (予測を使用頻度で並べるため。並びは変わらない)。</summary>
    private void TouchUsed(IEnumerable<Clause> clauses)
    {
        if (_options.History is not { } history || _options.LearningPaused()) return;
        foreach (var clause in clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && !c.Changed && c.Reading.Length >= 2))
        {
            history.Touch(clause.Reading, clause.Text);
        }
    }

    /// <summary>
    /// 選び直して確定した「読み → 語」を、ユーザー辞書への登録提案として数える。
    /// 数えるのは、候補を選び直した文節と、前に選び直して学習した語をそのまま確定した文節だけ
    /// (エンジンや文脈辞書が最初から出した語は、辞書に無くても困っていないので数えない)。
    /// 読みがかな以外の文節・英語の文節・ひらがなだけの語・登録済みの語などは Suggestions 側で除く。
    /// </summary>
    private void RecordSuggestions(IEnumerable<Clause> clauses)
    {
        if (_options.Suggestions is not { } suggestions || !_options.DictionarySuggest() || _options.LearningPaused()) return;
        var threshold = _options.DictionarySuggestThreshold();
        // 日付・時刻 (きょう → 金曜日) も数えない (学習しないのと同じ理由。登録すると、次から古い日付が出る)
        foreach (var clause in clauses.Where(c => !IsClipboardChoice(c) && !c.IsEnglish && c.Text != c.Raw && !IsTrailingCommaMarkChoice(c) && !IsDateTimeChoice(c) && !IsNumberChoice(c) && !IsUnitChoice(c) && !IsSeasonalChoice(c) && !IsEmojiChoice(c)))
        {
            // 学習済みの語を最初の候補としてそのまま確定した場合 (History はこの後の Remember で更新されるので、ここで先に見る)。
            if (clause.Changed || _options.History?.Get(clause.Reading) == clause.Text)
            {
                suggestions.Record(clause.Reading, clause.Text, threshold, _options.UserDictionary);
            }
        }
    }

    /// <summary>
    /// 変換エンジン (Mozc) にも、確定した文節を覚えさせる。英語の文節・打ったままの英字で区切った、日本語の文節のまとまりごとに。
    /// 変換エンジンとのやり取りで入力を待たせないよう、裏で行う。
    /// </summary>
    private void LearnConversion()
    {
        if (_converter is not ILearningConverter learner || _options.LearningPaused()) return;
        // 学習する文節の前の文脈。固定した文節があっても、その前 (キャレットの前) の文字列にする。
        var context = ContextOf(_precedingText);
        var run = new List<ConversionClause>();
        void Flush()
        {
            if (run.Count == 0) return;
            var clauses = run.ToList();
            run.Clear();
            // 確定直後の Ctrl+Z (要件 073) で捨てられるよう、設定が ON のときは次のキー・マウス・フォーカス移動まで投入を保留する
            if (HoldLearning)
            {
                _pendingEngine.Add((learner, context, clauses));
                return;
            }
            DispatchEngineLearning(learner, context, clauses);
        }
        foreach (var clause in _clauses)
        {
            if (IsClipboardChoice(clause) || clause.IsEnglish || clause.Text == clause.Raw || clause.Translations.Contains(clause.Text) || clause.Reading.Any(char.IsAsciiLetterOrDigit) || IsMathSymbolChoice(clause) || IsDateTimeChoice(clause) || IsNumberChoice(clause) || IsUnitChoice(clause) || IsSeasonalChoice(clause) || IsEmojiChoice(clause))
            {
                Flush();
                continue;
            }
            run.Add(new ConversionClause(clause.Reading, clause.Text));
        }
        Flush();
    }

    /// <summary>変換エンジンへの学習を裏で投入する (LearnConversion と FlushPendingLearning の共通部分)。</summary>
    private void DispatchEngineLearning(ILearningConverter learner, string? context, List<ConversionClause> clauses)
    {
        // 変換エンジンが学習すると同じかなの変換結果が変わりうるので、変換結果のキャッシュを捨てる
        // (Swift 側の azooKey の結果キャッシュも学習のたびに捨てている。合わせないと、学習した語が次の変換に出ない)。
        // 学習は裏で後から終わるので、今捨てるのに加え、終わったときにも世代を進めて、その間に入った学習前の結果も捨てる
        _conversionCache.Clear();
        _liveCache.Clear();
        ThreadPool.QueueUserWorkItem(_ =>
        {
            // 裏のスレッドの例外はプロセスごと落とすので、学習の失敗はログに残すだけにする
            try { learner.Learn(context, clauses); }
            catch (Exception ex) { Diagnostics.Log.Warn($"変換エンジンの学習に失敗しました: {ex.Message}"); }
            finally { Interlocked.Increment(ref _learnGeneration); }
        });
    }

    // ---- 確定直後の Ctrl+Z (要件 073) ----

    /// <summary>
    /// 確定の学習を保留して、確定直後の Ctrl+Z で残さないようにできるか。設定 ToggleLastWordCtrlKeys が ON のときだけ
    /// (OFF の人には何も変えない: 変換エンジンへの学習も今までどおり確定のたびに投入する)。
    /// </summary>
    private bool HoldLearning => _options.ToggleLastWordCtrlKeys();

    /// <summary>取り消し用の動作 (確定した順)。履歴・日英・英訳を覚える前に戻す。次のキー押下などで捨てる (<see cref="FlushPendingLearning"/>)。</summary>
    private readonly List<Action> _undoLearning = [];

    /// <summary>投入を保留した変換エンジンへの学習 (確定した順)。</summary>
    private readonly List<(ILearningConverter Learner, string? Context, List<ConversionClause> Clauses)> _pendingEngine = [];

    /// <summary>日英の学習。保留中 (HoldLearning) は、あとで戻せる形で覚える。</summary>
    private void RememberLanguage(string word, bool english, bool explicitChoice)
    {
        if (_options.Languages is not { } memory || _options.LearningPaused()) return;
        // 設定は 1 回だけ読む (読む間に切り替わっても、覚え方と控えが食い違わないように)
        var hold = HoldLearning;
        if (!hold) memory.Remember(word, english, explicitChoice);
        else if (memory.RememberUndoable(word, english, explicitChoice) is { } undo) _undoLearning.Add(() => memory.Undo(undo));
    }

    private void RememberTranslation(string reading, string word)
    {
        if (_options.TranslationHistory is not { } history || _options.LearningPaused()) return;
        if (HoldLearning) _undoLearning.Add(history.RememberUndoable(reading, word));
        else history.Remember(reading, word);
    }

    /// <summary>
    /// 保留していた学習を確定済みにする: 変換エンジンへの学習を投入し、取り消し用の動作は捨てる。控えが無ければ何もしない。
    /// 呼ぶのは、キー押下 (修飾キーのみは除く。離しでは呼ばない: Enter の離しで確定直後の控えが消える)・マウス・フォーカス移動・
    /// 候補のクリックの入口だけ。**Commit / Learn の中では呼ばない** (今の確定の控えを自分で空にする)。
    /// </summary>
    public void FlushPendingLearning()
    {
        _undoLearning.Clear();
        if (_pendingEngine.Count == 0) return;
        var batches = _pendingEngine.ToList();
        _pendingEngine.Clear();
        foreach (var (learner, context, clauses) in batches) DispatchEngineLearning(learner, context, clauses);
    }

    /// <summary>
    /// 確定した直後 (3 秒以内・次のキーの前) の Ctrl+Z (設定 ToggleLastWordCtrlKeys が ON のときだけ。MeltypeSession が呼ぶ): その確定の語を入力欄から消し、
    /// 履歴・日英・英訳の学習を確定前に戻し、変換エンジンへの学習 (保留中) を捨てる。直したら true (キーは使う)。
    /// 次のどれかなら何もせず false で、学習は残り、キーはアプリに渡る: 変換中・直せる確定の記録が無い・取り消す学習が無い・3 秒を過ぎた・
    /// キャレットの前の文字が読めない (precedingText が null) か、確定した文字列と末尾が一致しない。
    /// 入力欄の文字を消す道は確定後の F10 / F6 (TryToggleLastWord) と同じ (消す文字と元の文字を添える。Swift が中身を確かめてから消す)。
    /// </summary>
    public bool TryUndoLastCommit(string? precedingText)
    {
        if (!_options.ToggleLastWordCtrlKeys() || IsComposing || _lastWord is not { } word) return false;
        if (_undoLearning.Count == 0 && _pendingEngine.Count == 0) return false;
        if (precedingText is null || Environment.TickCount64 - word.Time >= LastWordTrustMs) return false;
        var preceding = NoBreakToSpace(precedingText);
        var recorded = NoBreakToSpace(word.Text);
        if (recorded.Length == 0 || !preceding.EndsWith(recorded, StringComparison.Ordinal)) return false;
        var onScreen = precedingText[^word.Text.Length..];
        var beforeWord = preceding[..^recorded.Length];
        Diagnostics.Log.Decision("確定した直後の取り消し (Ctrl+Z) なので、その確定の学習を残しませんでした");
        _host.DeleteBackward(word.Text.Length, onScreen);
        for (var i = _undoLearning.Count - 1; i >= 0; i--) _undoLearning[i]();
        _undoLearning.Clear();
        _pendingEngine.Clear();
        ClearCorrectable();
        _lastWord = null;
        SetOwnContext(beforeWord.Length == 0 ? null : beforeWord, beforeWord.Length == 0 ? null : LanguageOf(beforeWord));
        return true;
    }

    /// <summary>確定して入力する。英語だったか日本語だったか・確定した文字列を、次の入力の文脈として覚えておく。</summary>
    private void CommitText(string text, bool english, string raw = "", bool chosen = false, bool hasEnglish = false, bool hasJapanese = false, SegmentRawSet? raws = null, bool plainArgument = false)
    {
        _escReverted = false;
        _typedSpaceCommitted = false;
        var spaceIntended = _spaceStartedConversion;
        _spaceStartedConversion = false;
        _tabStartedConversion = false;
        // 固定した文節を含む確定は、語の単位の判定 (英語とも日本語とも読める語の確定し直し) の対象にしない。
        var hadFixed = _headCount > 0;
        // 確定後の F6 で開いた変換ボックスの確定は、手で直した語。自動の確定し直しの対象にも、確定し直しの元にもしない (R41-2)。
        var fromToggle = _toggleBox is not null;
        // 1 音確定 (Shift+↓) のあとの残りの確定は語の途中から始まる (kanpai の npai)。確定後の F10 / F6 の対象にしない (npai を英語として覚えない)
        var afterFirstSound = _firstSoundCommitted;
        // 再変換 (選択 + Shift+Space) で入れ替えた文字は、打った英字ではないので、確定後の F10 / F6 の対象にしない。
        var reconverted = (_reconvertOriginal is not null && !fromToggle) || _reconvertRomaji;
        _toggleBox = null;
        // 誤変換の報告を調べられるように、打った英字・読み・文節の区切りもログに残す (ログはファイルに書く設定のときだけ保存される)。
        if (!_text.IsEmpty)
        {
            var clauses = _clauses.Count > 0 ? "　文節 " + string.Join(" | ", _clauses.Select(c => $"{c.Reading}→{c.Text}")) : "";
            if (Diagnostics.Log.RecordText) Diagnostics.Log.Info($"確定の内訳: 打った英字「{_text.Raw}」　読み「{_text.AllKana(final: true)}」{clauses}");
        }
        // コード系アプリで一覧の判定により英字にした確定 (open → open) は、確定し直しの対象にしない (次の「資料」で おぺん に書き戻されない)
        var commandName = _text.IsCommandName;
        _text.Clear();
        _reconvertOriginal = null;
        _reconvertRomaji = false;
        _firstSoundCommitted = false;
        _converting = false;
        _clauses = [];
        _headCount = 0;
        _fixedUnits = [];
        // 守り: 打ち直しの後ろに残した文節は、呼ぶ側が text に足している (Commit() と Space の英語の経路)。足し忘れると黙って消えるので、ログに残す (Q18)。
        if (_retypeSuffix is not null && SuffixText is { Length: > 0 } droppedSuffix && !text.Contains(droppedSuffix, StringComparison.Ordinal))
            Diagnostics.Log.Warn($"打ち直しの後ろの文節「{droppedSuffix}」が確定に含まれていません (確定「{text}」)。");
        _retypeSuffix = null;
        _clipboardCandidate = null;
        ResetPrediction();
        if (text.Length == 0) return;
        // 保護区間を含む確定も、設定どおり空白を入れる (./build.sh を。本家は末尾が保護区間のときは入れないが、Mac 版は設定どおり。パスそのものは崩れない)
        if (_options.SpaceAroundEnglish()) text = AddSpacesAroundEnglish(text, _precedingText, _followingText);
        var jpText = text;
        var pendingRevert = _pairedRevert;
        _pairedRevert = null;
        (string English, string Japanese)? newRevert = null;
        if (!hadFixed && !fromToggle && !english && !chosen && !afterFirstSound && TryPairToWithInfinitive(raw, spaceIntended, ref text))
        {
            newRevert = ("to " + text, "と" + jpText);
            english = true;
            hasEnglish = true;
            hasJapanese = false;
            raws = new SegmentRawSet([raw], [], JapaneseWord: false);
        }
        else if (!hadFixed && !fromToggle && TryRevertPairedInfinitive(raw, english, pendingRevert)) { /* 戻した。この語はふつうに日本語で確定する */ }
        else if (!hadFixed && !fromToggle) CorrectPreviousCommit(raw, english && !plainArgument, text);
        // 英語とも日本語とも読める語を、文脈を決めずに (選び直さずに) 確定したときだけ、後で確定し直せるようにしておく。
        // 英単語のすぐ後ろの でも・まで は、くっつけて打ったことで日本語と決まっている (Zoom の後の でも を、次の Google に合わせて demo に戻さない。要件 147)。
        if (!hadFixed && !fromToggle && !chosen && !afterFirstSound && !commandName && _detector.IsAmbiguousWord(raw) && (english || !IsKanaAfterEnglish(raw, _precedingText)))
        {
            // 前の語の後に Space で区切って続けたときだけつなげる (それ以外は新しい並び)。
            if (_correctable.Count > 0 && !_correctable[^1].SpaceIntended) ClearCorrectable();
            // 英字のままにする語かは、ここで決める。次の語を確定するときに調べると、設定「学習を前の文脈ごとに分ける」では、覚えた語の答えが変わっている (要件 135)。
            _correctable.Add(new CommitRecord(text, raw, english, spaceIntended, KeepEnglish: english && StaysEnglishBeforeJapanese(raw)));
            if (_correctable.Count > MaxCorrectable) _correctable.RemoveAt(0);
        }
        else ClearCorrectable();
        _pairedRevert = newRevert;
        _lastCommitEnglish = english;
        var joined = (_lastCommitText ?? "") + text;
        _lastCommitText = joined.Length > 20 ? joined[^20..] : joined;
        _lastCommitTime = Environment.TickCount64;
        // 確定後の F10 / F6 で直せる直前の 1 語 (打った英字が分かる確定だけ。固定した文節を含む・再変換の確定は記録しない)。
        // 区間ごとの打った英字が渡されない確定 (全部が英語・全部が日本語) は、確定 1 回分の打った英字が 1 区間
        raws ??= new SegmentRawSet(hasEnglish && !hasJapanese ? [raw] : [], hasJapanese && !hasEnglish ? [raw] : [], JapaneseWord: hasJapanese && !hasEnglish);
        _lastWord = !hadFixed && !reconverted && !afterFirstSound && raw.Any(char.IsAsciiLetter) && (hasEnglish || hasJapanese) ? new LastWord(text, raw, hasEnglish, hasJapanese, _lastCommitTime, raws) : null;
        _host.CommitText(text);
        Committed?.Invoke(text);
    }

    /// <summary>
    /// 日本語 (かな・漢字) と英単語の間に半角スペースを入れる (今日はGitHubにpush → 今日は GitHub に push)。
    /// 英字を 1 つ以上含む英数字の並び (iPhone15、C++) を英単語とみなす。数字だけ (3時) と記号 (、。「」) の隣には入れない。々・〆・〇 は漢字と同じに扱う。
    /// 確定する文字列の端は、入力欄のキャレットの前後の文字 (before・after) との間も見る。
    /// </summary>
    internal static string AddSpacesAroundEnglish(string text, string? before, string? after)
    {
        // 々 (U+3005)・〆 (U+3006)・〇 (U+3007) は漢字と同じに扱う (日々GitHub → 日々 GitHub)。同じ区画の記号 (、。「」〃) は入れない
        static bool IsJapanese(char c) => c is (>= '\u3005' and <= '\u3007') or (>= '\u3040' and <= '\u30FF') or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or (>= '\uF900' and <= '\uFAFF');
        static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '+' or '#' or '.' or '\'' or '@';
        var previous = string.IsNullOrEmpty(before) ? '\0' : before[^1];
        var next = string.IsNullOrEmpty(after) ? '\0' : after[0];
        var builder = new StringBuilder(text.Length + 8);
        // 前に確定した英単語のすぐ後ろに日本語を続けるとき (GitHub|に)
        if (IsJapanese(text[0]) && char.IsAsciiLetter(previous)) builder.Append(' ');
        var i = 0;
        while (i < text.Length)
        {
            if (!IsWordChar(text[i]))
            {
                builder.Append(text[i++]);
                continue;
            }
            var end = i;
            while (end < text.Length && IsWordChar(text[end])) end++;
            // 語の端の記号 (. ' -) は語に含めない (Hello. の . の後ろに日本語が続いても、. の前に入れない)
            var start = i;
            var stop = end;
            while (stop > start && text[stop - 1] is '.' or '\'' or '-' or '@' or '_') stop--;
            var word = text[start..stop];
            var left = start > 0 ? text[start - 1] : previous;
            var right = stop < text.Length ? text[stop] : next;
            var isWord = word.Any(char.IsAsciiLetter);
            if (isWord && IsJapanese(left) && (builder.Length == 0 || builder[^1] != ' ')) builder.Append(' ');
            builder.Append(word);
            if (isWord && IsJapanese(right)) builder.Append(' ');
            builder.Append(text, stop, end - stop);
            i = end;
        }
        // 確定した日本語のすぐ後ろが英単語のとき (キャレットの後ろの文字)
        if (IsJapanese(text[^1]) && char.IsAsciiLetter(next)) builder.Append(' ');
        return builder.ToString();
    }

    /// <summary>変換ボックスの最後が英語の区間か (Space を空白として扱うか)。</summary>
    private bool EndsWithEnglish(bool final = false) =>
        _text.Mode == DisplayMode.Auto && _text.Segments(final) is { Count: > 0 } segments && segments[^1].IsEnglish;

    private void ReplayDown(KeyEvent e)
    {
        // Meltype を通らないキーを送る = キャレットが動くかもしれないので、直前の語はもう確定し直さない。
        ClearCorrectable();
        _lastWord = null;
        // 握りつぶしていた Shift を先に送る (Shift+矢印 の範囲選択、Ctrl+Shift+Z など)。
        foreach (var shift in _swallowedShift)
        {
            _host.Replay(new KeyEvent(shift, 0, false, false, false, e.TimeMs));
            _replayedDown.Add(shift);
        }
        _swallowedShift.Clear();
        _host.Replay(e);
        _replayedDown.Add(e.Vk);
    }

    private void UpdateView()
    {
        if (_text.IsEmpty && _headCount == 0)
        {
            ClearConversionCaches();
            ResetPrediction();
            // 英数状態の判定中は何も表示しない (英語ならそのまま出るだけ)。
            _host.Hide();
            return;
        }
        if (ShowsTypedSpace)
        {
            _host.Show(new CompositionView(_spaceBeforeNext + " ", [], -1, false, (_options.TokMode() ? "Enter/↓ 確定　Space 候補" : "Enter 確定　Space/↓ 候補") + "　Esc 戻る", Reading: ReadingForDialog(string.Concat(_clauses.Select(c => c.Reading)))));
            return;
        }
        if (_converting && _clauses.Count > 0)
        {
            var selected = _clauses[_selectedClause];
            // 選んでいる文節は、最初から候補の一覧をすべて出す (Space を 1 回押しただけでは一部しか出ず、選び間違えやすかった)。
            if (!selected.IsEnglish && !selected.Expanded) Expand(selected);
            var convertedText = string.Concat(_clauses.Select(c => c.Text));
            var convertingHint = _options.TokMode()
                ? "←→ 区切り　Shift+←→ 文節　Space 候補　↓ 部分確定　Enter 確定　Esc 戻る"
                : "←→ 文節　Space/↓ 候補　Shift+←→ 区切り　Enter 確定　Esc 戻る";
            if (_retypeSuffix is not null) convertingHint = $"消した文節の後ろは「{SuffixText}」のまま　" + convertingHint;
            _host.Show(new CompositionView(
                convertedText + SuffixText,
                selected.Candidates,
                selected.Index,
                true,
                convertingHint,
                [.. _clauses.Select(c => c.Text), .. SuffixTexts],
                _selectedClause,
                CandidateNotes(selected),
                _options.CandidateMeanings() ? CandidateMeaning(selected) : null,
                MisspellingSuggestion(),
                Grid: _gridCandidates,
                Caret: _retypeSuffix is null ? -1 : convertedText.Length,
                Reading: ReadingForDialog(string.Concat(_clauses.Select(c => c.Reading)) + SuffixReading)));
        }
        else
        {
            var hint = _text.IsAlphanumeric ? "Enter 確定　Space 確定+空白　Shift+Space 日本語で変換　半角/全角 日本語に" : (_options.TabConversion() ? "Space/Tab 変換" : "Space 変換") + "　←→ 文節　Enter 確定　F7 カタカナ　F8 半角カナ　F10 英字";
            if (_options.TokMode() && _headCount == 0) hint += "　Shift+↓ 1音確定";
            if (_text.Suggestion() is { } suggestion) hint = $"Tab → {suggestion} (英字に)　" + hint;
            RefreshPredictions();
            var tail = CurrentDisplay(final: false);
            if (_headCount > 0)
            {
                // 固定した文節 (選んだ変換結果) + 未変換の文節。文節ごとの表示で、最後の 1 つが未変換 (選択中の文節は無し)。
                var fixedTexts = _clauses.Take(_headCount).Select(c => c.Text).ToList();
                hint = "Space 変換　←→ 文節　Enter 確定　Esc 変換前の読みに戻す";
                if (_retypeSuffix is not null) hint = $"消した文節の位置に打ち直す (後ろは「{SuffixText}」のまま)　" + hint;
                if (_text.Suggestion() is { } fixedSuggestion) hint = $"Tab → {fixedSuggestion} (英字に)　" + hint;
                var retypeText = string.Concat(fixedTexts) + tail;
                _host.Show(new CompositionView(retypeText + SuffixText, [], -1, false, hint, [.. fixedTexts, tail, .. SuffixTexts], -1, Suggestion: MisspellingSuggestion(),
                    Caret: _retypeSuffix is null ? -1 : retypeText.Length,
                    Reading: ReadingForDialog(string.Concat(_clauses.Take(_headCount).Select(c => c.Reading)) + _text.CompletedKana() + SuffixReading)));
                return;
            }
            _host.Show(new CompositionView(tail, [], -1, false, hint, Suggestion: MisspellingSuggestion(),
                Predictions: _predictions, SelectedPrediction: _predicting ? _predictionIndex : -1,
                Reading: ReadingForDialog(_text.CompletedKana())));
        }
    }

    private void ResetPrediction()
    {
        _predicting = false;
        _predictionIndex = 0;
        _predictions = [];
    }

    /// <summary>
    /// 変換前の表示のたびに、今の読みで予測候補を引き直す (英語で終わっているとき・表示モードが日本語でないときは出さない)。
    /// 読みは、見えているとおりの文字から打ちかけの子音を除いたもの (<see cref="CompositionText.PredictionReading"/>。要件 129)。
    /// </summary>
    private void RefreshPredictions()
    {
        _predictions = [];
        // 固定した文節があるときは、予測を出さない (予測を確定すると固定した文節が消えてしまうため)。
        if (_headCount == 0 && _options.Prediction() && _text.Mode is DisplayMode.Auto or DisplayMode.Hiragana && !_text.IsAlphanumeric && !EndsWithEnglish(final: false))
        {
            var reading = _text.PredictionReading(out var shown);
            if (reading.Length >= _options.PredictionMinLength())
                _predictions = CollectPredictions(reading, _options.UserDictionary, _options.History, _options.Predictions, _forgottenPredictions);
            if (RegisteredPredictions(reading, shown) is { Count: > 0 } registered)
                _predictions = [.. registered.Concat(_predictions).Distinct().Take(MaxPredictions)];
        }
        if (_predictions.Count == 0) _predicting = false;
        else _predictionIndex = Math.Min(_predictionIndex, _predictions.Count - 1);
    }

    /// <summary>
    /// 英字の入る読みの登録 (おk → OK) を、末尾の子音を除く前の読み (shown) で引いた語 (要件 129)。予測の先頭に置く。除いた子音が無ければ空。
    /// 辞書の語だけを引く: この読みを変換エンジンに聞くと崩れた語 (有賀to) が返り、履歴にもそれを選んだ記録が残っていることがある。
    /// </summary>
    private List<string> RegisteredPredictions(string reading, string shown) =>
        shown.Length > reading.Length && shown.Length >= _options.PredictionMinLength()
            ? CollectPredictions(shown, _options.UserDictionary, _options.History, null, _forgottenPredictions, dictionaryOnly: true)
            : [];

    /// <summary>
    /// 予測候補を、ユーザー辞書 → 専門用語集 → 変換エンジン → 変換履歴の順に集める (重複と、読みそのままのひらがなは除く。最大 8 個)。
    /// 出どころの順は崩さず、同じ出どころの中を使用頻度 (回数が多い・最近使った) の順にする。
    /// ユーザー辞書とエンジンの予測は、履歴に使用実績のある語を上に引き上げ (実績の無い語は元の順のまま)、
    /// 履歴由来の予測は頻度スコア順 (ConversionHistory.StartingWith) で並ぶ。
    /// ユーザー辞書・自作の専門用語集・履歴の前方一致は、全件をなめずに読みの順の索引で引く (要件 098。結果と順は変えていない)。
    /// static にしてあるのは、テストが変える前の写し (LegacyPrediction098) と同じ入力で照合するため。予測のエンジン (predictions) は、
    /// 今までどおり、ユーザー辞書・専門用語集で 8 個に満たないときだけ呼ぶ。
    /// </summary>
    internal static List<string> CollectPredictions(string reading, UserDictionary? userDictionary, ConversionHistory? conversionHistory,
        Func<string, IReadOnlyList<string>>? predictions, IReadOnlySet<string> forgotten, bool dictionaryOnly = false)
    {
        var usage = conversionHistory?.Usage() ?? [];
        double Used(string word) => usage.TryGetValue(word, out var score) ? score : 0;
        // OrderByDescending は安定なので、実績の無い語 (スコア 0) は元の並びを保つ。
        IEnumerable<string> Sources()
        {
            if (userDictionary is { } dictionary)
            {
                foreach (var word in dictionary.PredictWords(reading).OrderByDescending(Used)) yield return word;
            }
            if (userDictionary is { } termSource)
            {
                // 自作の専門用語集の語は、ユーザー辞書の語の次 (同梱の専門用語集の語の使用実績に負けない)
                foreach (var word in termSource.PredictUserTerms(reading).OrderByDescending(Used)) yield return word;
                foreach (var word in termSource.PredictTerms(reading).OrderByDescending(Used)) yield return word;
            }
            // 辞書の語だけを引くとき (RegisteredPredictions)。履歴は、使った実績の順に並べるためだけに使う
            if (dictionaryOnly) yield break;
            if (reading.Length <= MaxPredictionReadingLength && predictions?.Invoke(reading) is { } engine)
            {
                foreach (var word in engine.OrderByDescending(Used).Where(w => !forgotten.Contains(w))) yield return word;
            }
            if (conversionHistory is { } history)
            {
                foreach (var (_, text) in history.StartingWith(reading).Where(e => !forgotten.Contains(e.Text))) yield return text;
            }
        }
        return Sources().Where(w => w.Length > 0 && w != reading).Distinct().Take(MaxPredictions).ToList();
    }

    private const int MaxPredictions = 8;

    /// <summary>
    /// 予測変換を出す読みの長さの上限 (文字数)。変換エンジンの予測は読みの長さに比例して時間がかかり、
    /// 長い読みの続きが予測で当たることはまず無いので、文章が長くなったら出さない (1 文字打つたびに重くなるのを避ける)。
    /// </summary>
    internal const int MaxPredictionReadingLength = 40;

    /// <summary>
    /// Tab で予測候補に入っている間のキー。処理したら true。↓ で次、↑ で前 (先頭から上は入力に戻る)、Tab で次・Shift+Tab で前 (一巡して入力に戻る)、Enter で確定、
    /// Esc で入力に戻る。選んだ予測があるときに文字として入るキー (英字・数字・記号、かな入力ではかなキー) を打つと、選んだ予測で確定してから、そのキーで新しい入力を始める (本家 #1187 #1214)。
    /// それ以外のキーは予測から抜けて、入力として普通に処理する (Space は今までどおり変換、BackSpace は確定しない)。
    /// </summary>
    private bool HandlePredictionKey(KeyEvent e)
    {
        var vk = e.Vk;
        switch (vk)
        {
            case VirtualKeys.Tab:
                // 本家と同じ: Tab で次、Shift+Tab で前。最後の次・先頭の前は選ばない状態に戻る (一巡)。
                var step = _swallowedShift.Count > 0 || _host.IsShiftDown() ? -1 : 1;
                var next = (_predictionIndex + 1 + step + _predictions.Count + 1) % (_predictions.Count + 1) - 1;
                if (next < 0) _predicting = false;
                else _predictionIndex = next;
                return true;
            case VirtualKeys.Down:
                _predictionIndex = Math.Min(_predictionIndex + 1, _predictions.Count - 1);
                return true;
            case VirtualKeys.Up:
                if (_predictionIndex == 0) _predicting = false;
                else _predictionIndex--;
                return true;
            case 0x2E when _predictionIndex >= 0: // Delete (予測を選んでいるときだけ)
                {
                    var text = _predictions[_predictionIndex];
                    _forgottenPredictions.Add(text);
                    _options.ForgetPrediction?.Invoke(text);
                    _options.History?.ForgetText(text);
                    // 同じ読みの予測を引き直す。ユーザー辞書・専門用語集の語は消さない (限界) ので、残ることがある。
                    // 変換エンジンは辞書の語を忘れないため、消した語は _forgottenPredictions で除く。
                    RefreshPredictions();
                    // 本家と同じ: Delete の後は予測の選択から抜ける (次の Delete で別の語を消さない)。
                    _predicting = false;
                    _predictionIndex = -1;
                    return true;
                }
            case VirtualKeys.Return:
                CommitPrediction(_predictions[_predictionIndex]);
                return true;
            case VirtualKeys.Escape:
                _predicting = false;
                return true;
            default:
                // 本家 #1187 #1214: Tab で選んだ語を、続けて打った文字に捨てられない。選んだ語で確定して、打った文字から新しい入力を始める。
                if (_predictionIndex >= 0 && _predictionIndex < _predictions.Count && vk != VirtualKeys.Back && TypesCharacter(e))
                {
                    CommitPrediction(_predictions[_predictionIndex]);
                    StartWith(e);
                    return true;
                }
                _predicting = false;
                return false;
        }
    }

    /// <summary>通常の入力処理 (HandleKey の末尾) で未確定に文字を足すキーか。かな入力のかなキー、または空白・制御文字でない文字。</summary>
    private bool TypesCharacter(KeyEvent e) =>
        (_text.KanaInput && KanaOf(e) is not null) ||
        (_host.CharFromKey(e, _swallowedShift.Count > 0) is { } ch && !char.IsControl(ch) && ch != ' ');

    /// <summary>予測候補を確定する。読み → 語を履歴に「予測から」の印つきで覚えて、次から予測の上位に出す (変換の最初の候補にはしない。Q17)。</summary>
    private void CommitPrediction(string text)
    {
        // 予測を引いた読みで覚える (要件 129)。子音を除く前の読みで引いた登録語 (おk → OK) は、その読みで覚える
        var reading = _text.PredictionReading(out var shown);
        if (RegisteredPredictions(reading, shown).Contains(text)) reading = shown;
        CommitText(text, english: false, _text.TypedRaw, hasJapanese: true);
        if (!_options.LearningPaused()) _options.History?.Remember(reading, text, fromPrediction: true);
    }

    private static bool IsShift(int vk) => vk is VirtualKeys.Shift or VirtualKeys.LShift or VirtualKeys.RShift;

    private static bool IsCommandModifier(int vk) => VirtualKeys.IsModifier(vk) && !IsShift(vk);
}
