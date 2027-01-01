// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Input;

namespace Meltype.Composition;

// このクラスは責務ごとの partial に分けてある (要件 171)。このファイルは、共通の状態 (フィールド)・コンストラクター・外から呼ぶ入口と後始末。
// 1 つの責務だけで使う状態は、その partial にある (_lastWord は .Toggle など)。状態を足したら、このファイルの Reset・ResetContext で消すかを確かめる。
//   .KeyHandling (キーごとの状態の移り変わり)・.DirectHold (英数状態のローマ字判定)・.Sentence (空白つきの引数と、前の文の見分け)・.Romaji (再変換)
//   .Clauses (文節の操作と変換の開始)・.Conversion (変換エンジンの呼び出し)・.Guards (変換後ガード)・.Candidates (候補と注記)
//   .Predictions (予測)・.Commit (確定)・.Learning (学習)・.Toggle (打ち直し)・.Correction (直前の語の見直し)・.View (表示)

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
        _text.IsAbbreviation = typed => _options.ConsonantAbbreviations() && _options.Candidates?.Lookup(typed.ToLowerInvariant()) is { Count: > 0 };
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
        _text.ProperNounAutoCase = () => AutoCasesProperNouns;
        _text.QuoteContext = () => PrecedingForConversion;
        _text.TrailingContext = () => SuffixText;
    }

    /// <summary>固有名詞の大文字を自動で整えるか (要件 162・200)。ターミナル・コードエディターではコマンドや識別子 (docker・terraform) を壊さないよう整えない。</summary>
    private bool AutoCasesProperNouns => _options.ProperNounAutoCase() && !_options.CodeApp();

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

    /// <summary>
    /// 自前の候補一覧をホイールで回して、見えている 1 行目が top になった (要件 178)。↓ などのキーと同じく「候補を動かした」と数えるので、
    /// TypeDigitsAfterConversion が ON でも、以後の数字キーは見えている番号で選ぶ。変換中でなければ何もしない。
    /// 一覧を読み直した・キーで動かしたときの知らせは SetCandidateListTop (こちらは「動かした」と数えない。要件 119)。
    /// </summary>
    public void ScrollCandidateList(int top)
    {
        if (!_converting) return;
        SetCandidateListTop(top);
        _candidatesMoved = true;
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

    /// <summary>変換を始めてから、候補を動かす操作 (Space・↓・↑・PageUp/Down・← →・自前の一覧のホイール) をしたか。TypeDigitsAfterConversion が ON のとき、動かす前の数字は入力になる。引数の後の Space を空白つきで見せるのも、動かす前だけ (<see cref="ShowsTypedSpace"/>)。</summary>
    private bool _candidatesMoved;

    /// <summary>再変換で置き換えた元の文字列 (Esc で取り消すときに書き戻す)。再変換中でなければ null。</summary>
    private string? _reconvertOriginal;

    /// <summary>変換ボックスを開いてから、文字を打ち足したか。<see cref="_reconvertOriginal"/> は確定まで残るので、「再変換を開いたまま、まだ読みを打っていない」はこれと合わせて見る (要件 177)。</summary>
    private bool _typedAfterReconvert;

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

    private static bool IsShift(int vk) => vk is VirtualKeys.Shift or VirtualKeys.LShift or VirtualKeys.RShift;

    private static bool IsCommandModifier(int vk) => VirtualKeys.IsModifier(vk) && !IsShift(vk);
}
