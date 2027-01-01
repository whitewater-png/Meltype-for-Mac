// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.Text;
using Meltype.Config;
using Meltype.Detection;
using Meltype.Input;

namespace Meltype.Composition;

/// <summary>入力欄への書き込み 1 回分。DeleteBefore 文字をキャレットの前から消してから Text を入れる (確定し直すとき以外は 0)。</summary>
public readonly record struct TextEdit(int DeleteBefore, string Text, string? Original = null);

/// <summary>
/// 1 回のキー入力の結果。Consumed が false ならそのキーはアプリにそのまま渡す (Commits を入れた後で)。
/// View は変換ボックスの内容 (null なら変換ボックスを閉じる)。
/// Toggle は、確定した直後の語を F10 / F6 で直した結果か (R41-3)。Swift が入力欄の書き換えを確かめられず飛ばしたときに、
/// 変換ボックスを出さず取消 (meltype_cancel_toggle) を呼ぶ目印にする。
/// </summary>
public sealed record SessionResult(bool Consumed, IReadOnlyList<TextEdit> Commits, CompositionView? View, bool Toggle = false)
{
    /// <summary>Swift などから読みやすいように JSON にする (NativeAOT でも使えるよう手書き)。</summary>
    public string ToJson()
    {
        var builder = new StringBuilder();
        builder.Append("{\"consumed\":").Append(Consumed ? "true" : "false").Append(",\"commits\":[");
        for (var i = 0; i < Commits.Count; i++)
        {
            if (i > 0) builder.Append(',');
            builder.Append("{\"deleteBefore\":").AppendInt(Commits[i].DeleteBefore).Append(",\"text\":");
            AppendString(builder, Commits[i].Text);
            if (Commits[i].Original is { } original)
            {
                builder.Append(",\"original\":");
                AppendString(builder, original);
            }
            builder.Append('}');
        }
        builder.Append(']');
        // トグル由来のときだけ書く (Swift は無いキーを nil として読む。ふつうの結果の JSON は今までと同じ形のまま)
        if (Toggle) builder.Append(",\"toggle\":true");
        builder.Append(",\"view\":");
        if (View is not { } view)
        {
            builder.Append("null}");
            return builder.ToString();
        }
        builder.Append("{\"text\":");
        AppendString(builder, view.Text);
        builder.Append(",\"converting\":").Append(view.Converting ? "true" : "false");
        builder.Append(",\"selectedIndex\":").AppendInt(view.SelectedIndex);
        builder.Append(",\"selectedClause\":").AppendInt(view.SelectedClause);
        builder.Append(",\"hint\":");
        AppendString(builder, view.Hint);
        builder.Append(",\"candidates\":");
        AppendArray(builder, view.Candidates);
        builder.Append(",\"clauses\":");
        AppendArray(builder, view.Clauses ?? []);
        // 選んでいる候補の意味 (無ければ null)。少し止まってから出すのは Swift・Python 側
        builder.Append(",\"suggestion\":");
        if (view.Suggestion is { } suggestion) AppendString(builder, suggestion);
        else builder.Append("null");
        builder.Append(",\"meaning\":");
        if (view.Meaning is { } meaning) AppendString(builder, meaning);
        else builder.Append("null");
        builder.Append(",\"predictions\":");
        AppendArray(builder, view.Predictions ?? []);
        builder.Append(",\"selectedPrediction\":").AppendInt(view.SelectedPrediction);
        // 格子状に広げて出すときだけ書く (Swift は無いキーを false として読む。ふつうの結果の JSON は今までと同じ形のまま)
        if (view.Grid) builder.Append(",\"grid\":true");
        // 打ち直す位置 (本家 #972) を書くときだけ書く。Swift は無いキーを nil として読む (末尾)。
        if (view.Caret >= 0) builder.Append(",\"caret\":").AppendInt(view.Caret);
        // 打っていた読み (クイック語句登録) は、あるときだけ書く。Swift は無いキーを nil として読む。
        if (view.Reading is { } reading) { builder.Append(",\"reading\":"); AppendString(builder, reading); }
        AppendNotes(builder, view);
        AppendMeanings(builder, view);
        builder.Append("}}");
        return builder.ToString();
    }

    /// <summary>
    /// 候補ごとの注釈 (英訳・全角・半角。本家 #86 の考え方)。候補 (view.candidates) と同じ長さ・同じ順で、注釈の無い候補は null。
    /// 候補の範囲に注釈が 1 つも無ければ notes のキーごと出さない: Swift は無いキーを nil として読み (未知のキーも無視できる)、
    /// FFI の版数 (meltype_abi_version) を上げずに済み、注釈の無い今までの JSON と同じ形のままになる。
    /// </summary>
    private static void AppendNotes(StringBuilder builder, CompositionView view)
    {
        var count = view.Candidates.Count;
        if (view.Notes is not { } notes || !notes.Take(count).Any(n => n is not null)) return;
        builder.Append(",\"notes\":");
        AppendPerCandidate(builder, notes, count);
    }

    /// <summary>
    /// 候補ごとの意味 (要件 190 の第 2 段)。候補と同じ長さ・同じ順で、意味の無い候補は null。
    /// notes と違い、全部 null でもキーを出す: Swift は「このキーがあるか」で、設定「候補の意味を表示」が ON か OFF かを知り、
    /// 一覧の下の意味の帯を出すかを決める (語によってキーが出たり消えたりすると、窓の高さが変わってしまう)。OFF ならキーごと無く、JSON は今までと同じ。
    /// </summary>
    private static void AppendMeanings(StringBuilder builder, CompositionView view)
    {
        if (view.Meanings is not { } meanings) return;
        builder.Append(",\"meanings\":");
        AppendPerCandidate(builder, meanings, view.Candidates.Count);
    }

    /// <summary>候補と同じ長さの配列を書く。足りない分は null、多い分は捨てる。</summary>
    private static void AppendPerCandidate(StringBuilder builder, IReadOnlyList<string?> items, int count)
    {
        builder.Append('[');
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append(',');
            if (i < items.Count && items[i] is { } item) AppendString(builder, item);
            else builder.Append("null");
        }
        builder.Append(']');
    }

    private static void AppendArray(StringBuilder builder, IReadOnlyList<string> items)
    {
        builder.Append('[');
        for (var i = 0; i < items.Count; i++)
        {
            if (i > 0) builder.Append(',');
            AppendString(builder, items[i]);
        }
        builder.Append(']');
    }

    private static void AppendString(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (c < 0x20) builder.Append("\\u").Append(((int)c).ToString("x4"));
                    else builder.Append(c);
                    break;
            }
        }
        builder.Append('"');
    }
}

/// <summary>
/// OS の正式な IME の仕組み (Mac の Input Method Kit、Linux の IBus / fcitx5) から使う、Meltype の入力の本体。
/// Windows 版はキーボードフックで打鍵を横取りするが、正式な IME では OS がキーを 1 つずつ渡してきて、
/// 「使ったか (アプリに渡さないか)」をその場で返す。そのやり取りを同期的に行う。
///
/// キーは Windows の仮想キーコード (A-Z = 0x41-0x5A、Space = 0x20 …) で渡す。入力する文字は ch で渡す (キーボード配列の違いは OS 側で解決済み)。
/// 変換ボックスの表示・確定する文字は、戻り値の <see cref="SessionResult"/> で返す。1 つのスレッドから使う。
/// </summary>
public sealed class MeltypeSession
{
    private readonly CaptureGate _gate;
    private readonly CompositionController _controller;
    private readonly Host _host = new();
    private readonly Func<Settings> _settings;
    // ユーザー辞書への登録 (AddUserWord) のために、受け取った options を持っておく。
    private readonly CompositionOptions _options;

    public MeltypeSession(CompositionDetector detector, IKanjiConverter converter, CompositionOptions options, Func<Settings> settings,
        Func<string?>? clipboard = null)
    {
        _settings = settings;
        _options = options;
        _host.Clipboard = clipboard;
        _gate = new CaptureGate(() => { });
        _controller = new CompositionController(_gate, detector, converter, _host, options);
    }

    /// <summary>広い文脈 (<see cref="CompositionOptions.WideConversionContext"/>) を使うか。Zenzai の設定が ON で、変換エンジンが Mozc でないとき。設定は毎回読む。</summary>
    internal static Func<bool> WideContextProvider(IKanjiConverter converter, Func<bool> zenzai) =>
        converter is MozcConverter ? () => false : zenzai;

    /// <summary>
    /// 変換エンジンの候補を、文全体の自然さで選び直す (要件 185)。Zenzai が ON のとき (前後の文字を見て答える) と、エンジンが Mozc のとき (同じ辞書の重みで選んである) は使わない。
    /// 候補の一覧の 1 番目が、文節の答えと違うとき (一覧を取る間に学習が進んだなど) は、比べられないのでそのまま。
    /// </summary>
    internal static Func<string, IReadOnlyList<ConversionClause>, string, IReadOnlyList<ConversionClause>?>? ReorderProvider(
        IKanjiConverter converter, Func<string, IReadOnlyList<string>>? candidates, Func<bool> zenzai) =>
        converter is MozcConverter || candidates is null ? null : (kana, parts, before) =>
            zenzai() || KanjiLattice.Shared is not { } lattice || candidates(kana) is not { Count: > 0 } list || list[0] != string.Concat(parts.Select(p => p.Text))
                ? null : lattice.Choose(kana, list, before);

    /// <summary>カスタムローマ字表の取得。設定が OFF のときは load を呼ばない (ファイルに触れない)。</summary>
    internal static Func<RomajiTable?> CustomTableProvider(Func<bool> enabled, Func<string, RomajiTable?> load, string path) =>
        () => enabled() ? load(path) : null;

    /// <summary>
    /// 既定の辞書・学習データ (保存場所は <see cref="AppPaths"/>) で作る。converter は OS 側の変換エンジン、
    /// moreCandidates は読みに対する候補の一覧 (無ければ null)、predictions は読みに対する予測候補 (無ければ null)、wordChecker は OS のスペルチェッカー (無ければ null)。
    /// </summary>
    public static MeltypeSession CreateDefault(IKanjiConverter converter, Func<string, IReadOnlyList<string>>? moreCandidates, IWordChecker? wordChecker,
        Func<string, IReadOnlyList<string>>? predictions = null, Func<string, string?>? reader = null, Func<string?>? clipboard = null,
        Action<string>? forgetPrediction = null, Action<string, string>? forgetConversion = null)
    {
        AppPaths.MigrateFromOldName();
        Config.SafeFile.EnsureDirectory(AppPaths.DataDirectory);
        // 設定は共有の入れ物 (SharedSettings) を毎回見る。config.json が変わると (「Meltype 辞書」の「設定」タブ)、開いたままの入力欄にも反映される。
        // 最初に読むときに、設定で「ファイルにログを書く」を ON にしていれば、Mac でも meltype.log に書く (動かないときの調査用)。
        var shared = SharedSettings.Shared;
        _ = shared.Current;
        var userDirectory = AppPaths.UserDictionaryDirectory;
        var detector = CompositionDetector.CreateDefault(userDirectory);
        // OS のスペルチェッカーが無ければ (Linux)、同梱のよく使う英単語の一覧を使う (meeting を英語と分かるように)。
        detector.SpellChecker = wordChecker is { IsAvailable: true } ? wordChecker : Detection.BuiltInWordChecker.Shared;
        var languages = LanguageMemory.Shared(AppPaths.LanguageMemoryFile);
        detector.Memory = languages;
        // 設定「日本語入力中は一覧の語をかなで変換する」(本家 #1023)。設定タブの変更を次の打鍵から反映するため、共有の設定を毎回見る。
        detector.KanaInJapaneseMode = () => shared.Current.KanaInJapaneseMode;
        // 設定「カスタムローマ字表を使う」(本家 #979)。OFF・表なし・空・読めないときは null (従来どおり)。
        var romajiTablePath = Path.Combine(userDirectory, RomajiTable.FileName);
        detector.Romaji.CustomTable = CustomTableProvider(() => shared.Current.CustomRomajiTable, RomajiTable.Load, romajiTablePath);
        // 設定「英単語の後ろの英字の名前を英語にする」(本家 #1039)。
        detector.KeepEnglishNameAfterEnglish = () => shared.Current.KeepEnglishNameAfterEnglish;
        MeltypeSession? session = null; // options は session より先に作るので、CodeApp は作ったあとの session を見る
        var options = new CompositionOptions
        {
            LiveConversion = () => shared.Current.LiveConversion,
            // 入力メニューで切り替える。すべての入力欄にすぐ反映されるよう、各セッションの設定ではなく共有の値を毎回見る。
            ContinueAfterConversion = () => ContinueAfterConversionSetting.IsOn,
            ShiftEnterNewline = () => ShiftEnterNewlineSetting.IsOn,
            TypeDigitsAfterConversion = () => shared.Current.TypeDigitsAfterConversion,
            // ATOK スタイルのキー操作。config.json の変更 (「Meltype 辞書」の「設定」タブ) がすぐ効くよう、共有の値を毎回見る。
            TokMode = () => shared.Current.TokMode,
            TabConversion = () => shared.Current.TabConversion,
            // 入力中の ↓ で予測候補を選ぶ (本家 #993)。既定は OFF (今までどおり Space と同じく変換を始める)。
            DownSelectsPrediction = () => shared.Current.DownSelectsPrediction,
            // 変換中の BackSpace で選んだ文節を消して打ち直す (本家 #972)。既定は OFF (今までどおり変換を取り消す)。
            DeleteClauseOnBackspace = () => shared.Current.DeleteClauseOnBackspace,
            // 変換中の Tab で候補を格子状 (5 列) に広げる (本家 #1016)。既定は OFF (今までどおり確定して Tab をアプリに渡す)。
            TabGrid = () => shared.Current.TabGridCandidates,
            // コード系アプリ (ターミナルなど) の行頭では、コマンド名 (cd・ls・make) を確定で英字にする。設定ではなくアプリの種類で決まる。
            CodeApp = () => session?.AppProfile == AppProfile.Code,
            // 確定した直後の語を直す Ctrl+' / Ctrl+J。既定は OFF (Ctrl+J はターミナルの改行と重なる)。
            ToggleLastWordCtrlKeys = () => shared.Current.ToggleLastWordCtrlKeys,
            // 入力メニューの「学習を一時停止」(要件 164)。設定ファイルには残さず、プロセスが動いている間だけ。
            LearningPaused = () => LearningPause.IsOn,
            AutoCorrect = () => shared.Current is { AutoCorrectAfterCommit: true, DetectionLevel: not DetectionLevel.Manual },
            Level = () => shared.Current.DetectionLevel,
            // かな入力 (JIS)。設定の「入力方式」。既定はローマ字入力なので、変えなければ今までどおり。
            KanaInput = () => shared.Current.InputStyle == InputStyle.Kana,
            Candidates = CandidateDictionary.Load(userDirectory),
            ContextRules = ContextRules.Load(userDirectory),
            History = ConversionHistory.Shared(AppPaths.ConversionHistoryFile),
            HiddenConversions = HiddenConversions.Shared,
            UserDictionary = UserDictionary.Shared(AppPaths.UserDictionaryFile),
            MoreCandidates = moreCandidates,
            Reorder = ReorderProvider(converter, moreCandidates, () => ZenzaiUse.IsOn(shared.Current.Zenzai)),
            Predictions = predictions,
            Prediction = () => shared.Current.Prediction,
            PredictionMinLength = () => shared.Current.PredictionMinLength,
            Suggestions = DictionarySuggestions.Shared(AppPaths.DictionarySuggestionFile),
            DictionarySuggest = () => shared.Current.DictionarySuggest,
            DictionarySuggestThreshold = () => shared.Current.DictionarySuggestThreshold,
            Misspellings = MisspellingDictionary.Load(userDirectory),
            Languages = languages,
            Translations = TranslationDictionary.Load(),
            TranslationCandidates = () => shared.Current.TranslationCandidates,
            CalculatorCandidates = () => shared.Current.CalculatorCandidates,
            ConsonantAbbreviations = () => shared.Current.ConsonantAbbreviations,
            ContextualLearning = () => shared.Current.ContextualLearning,
            LaughterAfterKana = () => shared.Current.LaughterAfterKana,
            ClipboardCandidates = () => shared.Current.ClipboardCandidates,
            // Zenzai が ON のとき、前の文 (最大 20 文字) も変換エンジンに渡す (要件 017)。Mozc・Windows は今までどおり。
            WideConversionContext = WideContextProvider(converter, () => ZenzaiUse.IsOn(shared.Current.Zenzai)),
            ForgetPrediction = forgetPrediction,
            ForgetConversion = forgetConversion,
            Meanings = MeaningDictionary.Load(),
            CandidateMeanings = () => shared.Current.ShowCandidateMeanings,
            RomajiTypos = RomajiTypoCorrector.Load(detector.Romaji),
            CorrectTypos = () => shared.Current.CorrectTypos,
            SpaceAroundEnglish = () => shared.Current.SpaceAroundEnglish,
            Punctuation = () => shared.Current.Punctuation,
            FullWidthSymbols = () => shared.Current.FullWidthSymbols,
            SymbolWidth = () => shared.Current.SymbolWidth,
            Parentheses = () => shared.Current.Parentheses,
            Braces = () => shared.Current.Braces,
            ZSymbolConversion = () => shared.Current.ZSymbolConversion,
            SlashAsNakaguro = () => shared.Current.SlashAsNakaguro,
            DoubleSpaceToJapanese = () => shared.Current.DoubleSpaceToJapanese,
            EscStepsBack = () => shared.Current.EscStepsBack,
            EnterCommitsAsShown = () => shared.Current.EnterCommitsAsShown,
            AlphanumericKeyStartsAsTyped = () => shared.Current.AlphanumericKeyStartsAsTyped,
            ProperNounAutoCase = () => shared.Current.ProperNounAutoCase,
            TranslationHistory = TranslationHistory.Shared(AppPaths.TranslationHistoryFile),
        };
        return session = new MeltypeSession(detector, converter, options, () => shared.Current, clipboard) { ReadingProvider = reader };
    }

    /// <summary>英数 (直接入力) か。true の間はキーをすべてアプリに渡す (Mac の「英数」キー、「かな」キーで戻す)。</summary>
    public bool Direct { get; set; }

    /// <summary>
    /// 次のキーで、キャレットの前後の文字を見るか (要件 165)。英数 (直接入力)・アプリ別 OFF・全体の OFF では、キーを見ずにアプリへ返すので要らない。
    /// 前後の文字は、相手のアプリへの問い合わせで読む (遅いアプリがある) ので、OS 側はこれが false のとき読まずに HandleKey を呼ぶ。
    /// </summary>
    public bool NeedsSurroundingText => !Direct && AppEnabled && _settings().Enabled;

    /// <summary>
    /// アプリ別設定に行が無いときに「コード」として扱う Mac のアプリの bundle ID (エディター・ターミナル)。
    /// 既定のアプリ別設定は Windows のプロセス名なので、Mac では bundle ID を持つここで補う。行を足せばそちらが優先。
    /// </summary>
    public static readonly string[] MacCodeApps =
    [
        "com.microsoft.VSCode", "com.microsoft.VSCodeInsiders", "com.todesktop.230313mzl4w4u92", "com.exafunction.windsurf", "com.google.antigravity-ide", "dev.zed.Zed",
        "com.apple.dt.Xcode", "com.sublimetext.4", "com.sublimetext.3",
        "com.apple.Terminal", "com.googlecode.iterm2", "dev.warp.Warp-Stable", "com.mitchellh.ghostty", "net.kovidgoyal.kitty", "org.alacritty",
        "com.jetbrains.intellij", "com.jetbrains.pycharm", "com.jetbrains.WebStorm", "com.jetbrains.rider", "com.jetbrains.CLion", "com.jetbrains.goland",
        "com.github.wez.wezterm", "com.raphaelamorim.rio", "co.zeit.hyper",
        "com.jetbrains.PhpStorm", "com.jetbrains.rubymine", "com.jetbrains.datagrip", "com.jetbrains.intellij.ce", "com.jetbrains.pycharm.ce",
        "com.google.android.studio", "com.vscodium",
    ];

    /// <summary>MacCodeApps のうち、アプリ全体がターミナルのもの。</summary>
    internal static readonly string[] MacTerminalApps =
    [
        "com.apple.Terminal", "com.googlecode.iterm2", "dev.warp.Warp-Stable", "com.mitchellh.ghostty", "net.kovidgoyal.kitty", "org.alacritty",
        "com.github.wez.wezterm", "com.raphaelamorim.rio", "co.zeit.hyper",
    ];

    // ---- コードの行の文脈 (要件 168 の試作。設定 CodeLineContext が ON のときだけ) ----

    /// <summary>次のキーで、キャレットの前の長い文字列 (<see cref="LineBefore"/>) を使うか。変換ボックスが空で、コードエディターの日本語入力のときだけ。</summary>
    /// <remarks>
    /// ターミナルは対象にしない: 前の文字が安定して読めず、改行や Ctrl+C が IME に届かないこともあるので、行の頭を追えない (K69)。コマンドの保護 (K79・要件 139・145) のままにする。
    /// </remarks>
    public bool WantsLineBefore => _settings().CodeLineContext && !Direct && AppEnabled && _settings().Enabled && !_controller.IsComposing
        && AppProfile == AppProfile.Code && !MacTerminalApps.Contains(AppName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 次のキーを打つ位置より前の文字列 (前の行も含めて長めに)。OS 側が HandleKey の直前に入れる。使ったら捨てる。
    /// null と空は「分からない」で、今までどおり日本語にする (前の文字を返さないエディターで、日本語が打てなくならないように)。
    /// </summary>
    public string? LineBefore { get; set; }

    /// <summary>コードの行でも日本語にする (日本語入力のまま、もう一度かなキーを押したとき)。別の場所へ移るまで続ける。</summary>
    private bool _japaneseLine;

    /// <summary>変換ボックスを開いたとき、文字列 ("…") の中だったなら、その位置より前の文字列。閉じの引用符を見分けるのに使う。</summary>
    private string? _openString;

    /// <summary>かなキーが押された。日本語入力になっていれば、今の行を日本語で打ちたいという合図とみなす。</summary>
    public void PreferJapaneseLine()
    {
        if (!Direct) _japaneseLine = true;
    }

    /// <summary>コードの行なので、このキーを変換せずにアプリへ渡すか。文字のキーだけを見る (改行・矢印などは今までどおり)。</summary>
    private bool PassesAsCode(char? ch, bool modifier, string? line)
    {
        _openString = null;
        if (string.IsNullOrEmpty(line) || modifier || ch is not { } c || char.IsControl(c)) return false;
        var kind = LineContext.ClassifyText(line);
        // # の直後は、次の字でコメント (「# 」「##」) か、色・id・指令 (#fff・#include) かが決まる
        if (kind == LineKind.Comment && line[^1] == '#') kind = LineContext.ClassifyText(line + c);
        if (kind == LineKind.String)
        {
            _openString = line;
            // 文字列を始める引用符そのもの (Swift の #" の ")
            if (LineContext.ClassifyText(line) != LineKind.String) return true;
            // 空の文字列を閉じる (変換ボックスは空のまま)
            return ClosesString(line, c);
        }
        return kind == LineKind.Code && !_japaneseLine && !HasJapaneseOutsideQuotes(line);
    }

    /// <summary>今の行の、引用符の外に日本語があるか。文章 (Markdown の本文・エディターの中のチャット欄) で、2 語目から英字にならないように。</summary>
    private static bool HasJapaneseOutsideQuotes(string text)
    {
        char? quote = null;
        for (var i = text.LastIndexOfAny(['\r', '\n']) + 1; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is { } open)
            {
                if (c == '\\') i++;
                else if (c == open) quote = null;
            }
            else if (c is '"' or '`' || c == '\'' && !(i > 0 && char.IsLetterOrDigit(text[i - 1]))) quote = c;
            else if (c is (>= 'ぁ' and <= 'ヿ') or (>= '㐀' and <= '鿿') or '。' or '、') return true;
        }
        return false;
    }

    /// <summary>
    /// line の続きに c を打つと、文字列が閉じるか。複数行の文字列 ("""・''') の中 (改行しても文字列のまま) では、同じ種類の引用符は閉じの一部とみて打ったまま渡す。
    /// かな入力では、引用符のキーはかな (ゃ・ふ など) なので、閉じとはみない。
    /// </summary>
    private bool ClosesString(string line, char c) =>
        c is '"' or '\'' or '`' && !_options.KanaInput() && LineContext.ClassifyText(line) == LineKind.String &&
        (LineContext.ClassifyText(line + c) == LineKind.Code || c != '`' && LineContext.ClassifyText(line + '\n') == LineKind.String && LineContext.ClassifyText(line + new string(c, 3) + '\n') == LineKind.Code);

    /// <summary>今のアプリ (bundle ID)。分からなければ null。</summary>
    public string? AppName { get; private set; }

    /// <summary>今のアプリの種類。<see cref="SetApp"/> で決まる。</summary>
    public AppProfile AppProfile { get; private set; } = AppProfile.General;

    /// <summary>今のアプリで Meltype が動くか。アプリ別設定で OFF・種類「ゲーム」なら false (キーはすべてアプリに渡す)。</summary>
    public bool AppEnabled { get; private set; } = true;

    /// <summary>
    /// 入力欄がどのアプリのものかを伝える (Mac の activateServer)。アプリ別設定 (プロセス名の欄に bundle ID を書く) から種類を決める。
    /// 種類が「コード」のアプリ・独自の種類で「最初は英数」にしたアプリは、英数 (直接入力) から始める。
    /// </summary>
    public void SetApp(string? appName)
    {
        var settings = _settings();
        _japaneseLine = false;
        _openString = null;
        AppName = string.IsNullOrEmpty(appName) ? null : appName;
        AppProfile = settings.ProfileFor(AppName);
        if (AppProfile == AppProfile.General && AppName is not null && !settings.HasAppRule(AppName) &&
            MacCodeApps.Contains(AppName, StringComparer.OrdinalIgnoreCase))
        {
            AppProfile = AppProfile.Code;
        }
        AppEnabled = settings.IsAppEnabled(AppName) && AppProfile != AppProfile.Game;
        if (AppEnabled && (AppProfile == AppProfile.Code || settings.KindFor(AppName) is { StartInEnglish: true })) Direct = true;
    }

    /// <summary>ユーザー辞書に登録する (Mac の入力メニュー用)。登録できなければ理由を返す。辞書が無ければ null (何もしない)。</summary>
    public string? AddUserWord(string reading, string word) => _options.UserDictionary?.Add(reading, word);

    /// <summary>入力メニューに出す登録の提案 (提案待ちのうち新しい順に最大 <see cref="MaxSuggestionsShown"/> 件)。設定で OFF・提案が無ければ空。</summary>
    public IReadOnlyList<UserWord> PendingSuggestions() =>
        _options.Suggestions is { } suggestions && _settings().DictionarySuggest
            // メニューの「選択中の文字を登録」で先に登録された組は、提案から外す。
            ? suggestions.Pending(_settings().DictionarySuggestThreshold)
                .Where(w => _options.UserDictionary?.Lookup(w.Reading).Contains(w.Word) != true).Take(MaxSuggestionsShown).ToList()
            : [];

    public const int MaxSuggestionsShown = 3;

    /// <summary>提案を受けてユーザー辞書に登録し、提案待ちから消す。登録できなければ理由を返す (提案は残す)。</summary>
    public string? AcceptSuggestion(string reading, string word)
    {
        var error = AddUserWord(reading, word);
        if (error is null) _options.Suggestions?.Remove(reading, word);
        return error;
    }

    /// <summary>「登録しない」。その組はもう数えず、提案もしない。</summary>
    public void RejectSuggestion(string reading, string word) => _options.Suggestions?.Reject(reading, word);

    /// <summary>提案の履歴 (数えた回数・提案待ち・却下) をすべて消す。</summary>
    public void ClearSuggestions() => _options.Suggestions?.Clear();

    /// <summary>提案待ちができた直後に 1 行だけ出すヒント (1 日 1 回まで)。出さないときは null。確定のたびに呼んでよい。</summary>
    public string? TakeSuggestionHint()
    {
        // 確定後の F10 で 1 回目の学習が効かなかったときの案内 (変換ボックスが無いので、確定のヒントと同じ場所に出す)
        if (_controller.TakeToggleNotice() is { } notice) return notice;
        if (_options.Suggestions is not { } suggestions || !_settings().DictionarySuggest) return null;
        return suggestions.TakeHint() is { } word ? $"『{DictionarySuggestions.DisplayWord(word.Word)}』を辞書に登録できます (入力メニューから)" : null;
    }

    /// <summary>
    /// 履歴・意味辞書で読みが分からない文字列 (漢字混じり) の読みを OS に尋ねる関数 (Mac の CFStringTokenizer)。無ければ null。
    /// 同音異義語は読み違えることがある。
    /// </summary>
    public Func<string, string?>? ReadingProvider { get; set; }

    /// <summary>再変換できる選択の長さの上限 (文字数)。Swift 側 (InputController) でも同じ値で先に弾く。</summary>
    public const int MaxReconvertLength = 200;

    /// <summary>
    /// 確定済みの文字列 (入力欄で選択されているもの) を読みに戻して変換を始める (Mac の選択 + Shift+Space)。
    /// 読みに戻せないとき・入力中・直接入力のときは Consumed = false (キーはアプリに渡す)。
    /// </summary>
    public SessionResult Reconvert(string text) => Safely(() => ReconvertCore(text));

    private SessionResult ReconvertCore(string text)
    {
        _host.Begin(null, false, null, null);
        // 段落のような長い選択を誤って再変換にかけない (読みに戻す処理と変換が重くなるため)。
        if (text.Length > MaxReconvertLength) return _host.Result(consumed: false);
        if (Direct || !AppEnabled || !_settings().Enabled || _controller.IsComposing) return _host.Result(consumed: false);
        // ローマ字のまま入った文 (Meltype が止まっていた・英数のまま打った。前後の改行・タブ・空白は ReconvertRomaji が切り離す) は、読みに戻さず Meltype の判定で日本語にする (本家 #332)。
        // 日本語だと言える所が無ければ (GitHub → ぎっとはぶ のように履歴・意味辞書から読みに戻す文字もここ) ReconvertRomaji は false を返し、今までの再変換に進む。
        if (_controller.ReconvertRomaji(text))
        {
            _controller.Pump();
            return _host.Result(consumed: true);
        }
        // 英文 (かな・漢字を含まず、空白・改行で区切られた複数語) の選択では、OS の読みを使わない: 英文がでたらめなかなになる (this is a pen → てひせぃさぺん、Thanks, Kenji! → てはんくすけんじ)。
        // 末尾の改行・全角空白・“ ” — などの全角の記号が 1 つ混ざっただけでも同じ (実機の TextEdit で、段落ごと選んだ英文が変換されて見つかった)。
        // 履歴・意味辞書の読みは残す。空白の無い 1 語 (Takeshi → たけし) は従来どおり OS の読みも使う。
        var useOsReading = !IsLatinMultiWordText(text);
        if (ReadingOf(text, useOsReading) is not { } reading || !_controller.ReconvertKana(reading, text))
        {
            return _host.Result(consumed: false);
        }
        _controller.Pump();
        return _host.Result(consumed: true);
    }

    /// <summary>英字を含み、かな・漢字 (半角かなを含む) を含まず、前後を除いた中に空白・改行・タブがある文字列 (複数語の英文)。</summary>
    internal static bool IsLatinMultiWordText(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.Any(char.IsAsciiLetter)) return false;
        if (!trimmed.Any(char.IsWhiteSpace)) return false;
        return !trimmed.Any(c => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u4DBF' or >= '\u4E00' and <= '\u9FFF' or >= '\uFF66' and <= '\uFF9F');
    }

    /// <summary>text の読み (ひらがな)。かなならそのまま、次に変換履歴 (直前の誤変換を直す用途で一番当たる)、意味辞書、OS の順 (useOsReading が偽なら OS は尋ねない)。無ければ null。</summary>
    private string? ReadingOf(string text, bool useOsReading = true)
    {
        if (text.Length == 0) return null;
        var candidates = new[]
        {
            text,
            _options.History?.ReadingOf(text),
            _options.Meanings?.ReadingOf(text),
        };
        foreach (var candidate in candidates)
        {
            if (candidate is not null && ToHiraganaOnly(candidate) is { } kana) return kana;
        }
        // OS への問い合わせは最後 (精度が一番低いので)。例外は握りつぶして「読めない」にする。
        if (!useOsReading) return null;
        try
        {
            return ReadingProvider?.Invoke(text) is { } read && ToHiraganaOnly(read) is { } hiragana ? hiragana : null;
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"再変換の読みを取れませんでした: {ex.Message}");
            return null;
        }
    }

    /// <summary>ひらがな・カタカナ・長音だけの文字列を、ひらがなにして返す。それ以外が混じっていれば null。</summary>
    private static string? ToHiraganaOnly(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is >= 'ぁ' and <= 'ゖ' or 'ー') builder.Append(c);
            else if (c is >= 'ァ' and <= 'ヶ') builder.Append((char)(c - 0x60));
            else return null;
        }
        return builder.Length == 0 ? null : builder.ToString();
    }

    /// <summary>変換ボックスに何か入っているか。</summary>
    public bool IsComposing => _controller.IsComposing;

    /// <summary>
    /// キーを 1 つ処理する。before / after は入力欄のキャレットの前後の文字列 (分かれば。英語とも日本語とも読める語の判定と変換の文脈に使う)。
    /// </summary>
    public SessionResult HandleKey(int vk, char? ch, bool shift, bool control, bool alt, bool command, string? before = null, string? after = null)
    {
        var current = new KeyEvent(vk, ch ?? 0, false, false, false, 0);
        return Safely(() => HandleKeyCore(vk, ch, shift, control, alt, command, before, after), current);
    }

    private SessionResult HandleKeyCore(int vk, char? ch, bool shift, bool control, bool alt, bool command, string? before, string? after)
    {
        if (ch is >= '\uF700' and <= '\uF8FF') ch = null; // 機能キーの文字 (右矢印 = U+F703 など)
        _host.Begin(ch, shift, before, after);
        // Ctrl + 文字を同じ意味のキーにする (変換ボックスが出ているときだけ)。J K L ' ; は表示モードの切り替えで、
        // Mac では F キーが OS のショートカットに取られることがあるため。H は BackSpace。
        if (control && !alt && !command && !shift && _controller.IsComposing && CtrlShortcutToFunctionKey(vk) is { } functionKey)
        {
            vk = functionKey;
            ch = null;
            control = false;
        }
        // ATOK スタイル (TokMode) で変換中の Ctrl+← / Ctrl+→: 先頭 / 最後の文節へ (ふだんの Ctrl は「確定してアプリへ」なので先に受ける)。
        if (control && !alt && !command && !shift && (vk is VirtualKeys.Left or VirtualKeys.Right)
            && !Direct && AppEnabled && _settings().Enabled && _options.TokMode() && _controller.IsConverting)
        {
            _controller.SelectEdgeClause(last: vk == VirtualKeys.Right);
            return _host.Result(consumed: true);
        }
        var down = new KeyEvent(vk, ch ?? 0, false, false, false, Environment.TickCount64);
        // Ctrl・Option・Command と一緒のキーは、変換ボックスが空ならアプリの操作 (コピーなど) なので触らない。
        // ただし JIS の Option+¥ (\) のように Option 単独で印刷可能な ASCII 記号 (数字は除く) を打つときは文字入力として扱う (要件 090)。
        var altSymbol = alt && !control && !command && ch is { } altChar && CompositionController.StartsWithSymbol(altChar) && !char.IsAsciiDigit(altChar);
        var modifier = control || (alt && !altSymbol) || command;
        // 前のトグルの取消の控えは、次のキーを処理する前に捨てる (取消は書き換えの直後にだけ呼ぶ)
        _controller.DiscardToggleUndo();
        if (!NeedsSurroundingText)
        {
            // アプリに渡したキーでキャレットが動くかもしれないので、確定し直しの記録と直前の文脈を捨てる (要件 090)。
            _controller.ForgetLastCommit();
            _controller.ResetContext();
            return _host.Result(consumed: false);
        }
        // コードの行の文脈 (要件 168 の試作)
        var line = WantsLineBefore ? LineBefore : null;
        LineBefore = null;
        if (!_controller.IsComposing && PassesAsCode(ch, modifier, line))
        {
            _controller.ForgetLastCommit();
            _controller.ResetContext();
            return _host.Result(consumed: false);
        }
        // 文字列の中で打っていた日本語は、閉じの引用符で確定して、引用符はそのままアプリへ渡す
        if (_openString is { } opened && _controller.IsComposing && !modifier && ch is { } quote && ClosesString(opened, quote))
        {
            _openString = null;
            _controller.CommitPending();
            _controller.Pump();
            _controller.ForgetLastCommit();
            return _host.Result(consumed: false);
        }
        // 確定した直後の語を 1 キーで直す: F10 = 英字、F6 = かな (設定が ON なら Ctrl+' / Ctrl+J も)。
        // 変換ボックスが無く、直せる語があるときだけキーを使う。無ければ、素通し (Ctrl の読み替えは素通し判定より前に行う。R41-9)。
        if (!_controller.IsComposing && ToggleDirection(vk, shift, control, alt, command) is { } toEnglish
            && _controller.TryToggleLastWord(toEnglish, before))
        {
            _controller.Pump();
            _host.MarkToggle();
            return _host.Result(consumed: true);
        }
        // 確定した直後の Ctrl+Z (設定 ToggleLastWordCtrlKeys が ON のときだけ。要件 073): その確定の語を消し、学習を残さない。直せなければ素通し (学習は残る)。
        if (!_controller.IsComposing && control && !alt && !command && !shift && vk == 0x5A && _options.ToggleLastWordCtrlKeys()
            && _controller.TryUndoLastCommit(before))
        {
            _controller.Pump();
            _host.MarkToggle();
            return _host.Result(consumed: true);
        }
        // 設定「英語で確定した直後の Space をもう一度で日本語に」(本家 #1029): 英語の語を空白つきで確定した直後の Space は、空白にせず、直前の語を日本語として読み直す。
        // 直せなければ (OFF・直前が英語でない・時間切れ・読めない語) 何もせず、Space は今までどおり通る。
        if (vk == VirtualKeys.Space && !shift && !modifier && !_controller.IsComposing && _controller.TryDoubleSpaceToJapanese(before))
        {
            _controller.Pump();
            _host.MarkToggle();
            return _host.Result(consumed: true);
        }
        // 英数へ切り替えるときなどに、Shift を押したことを変換ボックスにも伝える (Shift + 英字は大文字)。
        if (shift && _controller.IsComposing) Feed(new KeyEvent(VirtualKeys.LShift, 0, false, false, false, down.TimeMs));
        if (modifier && _controller.IsComposing) Feed(new KeyEvent(control ? VirtualKeys.LControl : VirtualKeys.LMenu, 0, false, false, false, down.TimeMs));

        var kanaInput = _options.KanaInput();
        var swallowed = Feed(down, e => !modifier && StartsComposition(e, ch, shift, kanaInput));
        // このキーをアプリに送り直した (= 使わなかった) なら、アプリに渡す。
        var consumed = swallowed && !_host.ReplayedCurrent;
        // アプリに渡したキーでキャレットが動くかもしれないので、確定し直しの記録は捨てる (Windows の MeltypeEngine と同じ)。
        if (!consumed && !VirtualKeys.IsModifier(vk))
        {
            // 別の場所へ移るキー (矢印・Tab・Esc・Ctrl などの操作) をアプリに渡したら、「この行は日本語」をやめる。改行では続ける
            if (modifier || vk is VirtualKeys.Tab or VirtualKeys.Escape or >= 0x21 and <= 0x28) _japaneseLine = false;
            _controller.ForgetLastCommit();
            // Cmd+Return・Ctrl+Return などは、アプリの操作で改行が入るとは限らないので足さない (既存仕様で文脈も維持)。
            // Shift+Return は足す (チャットアプリは Enter が送信で、改行は Shift+Enter。Hermes の実機のトレースで見つかった)。Shift+Tab は足さない。
            // Cmd+A・Cmd+X などの Return 以外の修飾キーをアプリに渡したときは、入力欄や選択が変わるかもしれないので直前の文脈を捨てる (要件 090)。
            if (!modifier) _controller.NoteBreakKeyPassedToApp(vk, shift);
            else if (vk != VirtualKeys.Return) _controller.ResetContext();
            else _controller.NoteModifiedReturnPassedToApp();
        }
        Feed(down with { IsUp = true });
        if (modifier && _controller.IsComposing) Feed(new KeyEvent(control ? VirtualKeys.LControl : VirtualKeys.LMenu, 0, false, true, false, down.TimeMs));
        if (shift && _controller.IsComposing) Feed(new KeyEvent(VirtualKeys.LShift, 0, false, true, false, down.TimeMs));
        return _host.Result(consumed);
    }

    /// <summary>
    /// Ctrl + 文字を、同じ意味のキーにする (J=F6 K=F7 L=F9 '=F10 は Apple と同じ、; = F8 は半角カナ用の独自割り当て)。
    /// H = BackSpace は Microsoft IME・本家 #150 と同じ (ホームポジションのまま消せる。変換中なら変換をやめてかなに戻る)。
    /// </summary>
    /// <summary>
    /// 変換ボックスが無いときの、確定した直後の語を直すキー。F10 = 英字 (true)、F6 = かな (false)、それ以外は null。
    /// 設定 ToggleLastWordCtrlKeys が ON のときだけ Ctrl+' = F10・Ctrl+J = F6 (変換中の読み替えと同じ。ターミナルの Ctrl+J と重なるので既定は OFF)。
    /// </summary>
    private bool? ToggleDirection(int vk, bool shift, bool control, bool alt, bool command)
    {
        if (shift || alt || command) return null;
        if (!control) return vk switch { VirtualKeys.F10 => true, VirtualKeys.F6 => false, _ => null };
        if (!_options.ToggleLastWordCtrlKeys()) return null;
        return vk switch { VirtualKeys.Oem7 => true, 0x4A => false, _ => null };
    }

    private static int? CtrlShortcutToFunctionKey(int vk) => vk switch
    {
        0x4A => VirtualKeys.F6,
        0x4B => VirtualKeys.F7,
        0x4C => VirtualKeys.F9,
        VirtualKeys.Oem7 => VirtualKeys.F10,
        VirtualKeys.Oem1 => VirtualKeys.F8,
        0x48 => VirtualKeys.Back,
        _ => null,
    };

    /// <summary>キャレットが動いたかもしれないとき (マウスのクリックなど)。直前の語は確定し直さず、直前の文脈も捨てる (要件 090)。変換中の文字には触らない。</summary>
    public void ForgetLastCommit()
    {
        _japaneseLine = false;
        _openString = null;
        _controller.ForgetLastCommit();
        _controller.ResetContext();
    }

    /// <summary>
    /// 確定後の F10 / F6 の結果 (Toggle) で、入力欄の書き換えを確かめられず飛ばしたとき。変換ボックス・記録・学習を直前に戻す (R41-3)。
    /// 戻した後の表示 (変換ボックスは閉じる) を返す。
    /// </summary>
    public SessionResult CancelToggle() => Safely(() =>
    {
        _host.Begin(null, false, null, null);
        _controller.CancelToggle();
        _controller.Pump();
        return _host.Result(consumed: false);
    });

    /// <summary>予測候補ウィンドウで候補をクリックしたとき。</summary>
    public SessionResult SelectPrediction(int index) => Safely(() =>
    {
        _host.Begin(null, false, null, null);
        _controller.FlushPendingLearning();
        _controller.SelectPrediction(index);
        return _host.Result(consumed: true);
    });

    /// <summary>フォーカスが外れたときなど。未確定の内容をそのまま確定する。</summary>
    public SessionResult CommitPending() => Safely(() =>
    {
        _host.Begin(null, false, null, null);
        _controller.CommitPending();
        _controller.ResetContext();
        return _host.Result(consumed: true);
    });

    /// <summary>
    /// 縦の候補一覧で、いま 1 行目に見えている候補の位置を知らせる (Mac の Swift が一覧を読み直す・動かすたびに呼ぶ。要件 119)。
    /// 数字キーはこの位置から数える。入力欄には何も書かない (結果を返さない)。
    /// </summary>
    public void SetCandidateListTop(int top) => _controller.SetCandidateListTop(top);

    /// <summary>自前の候補一覧をホイールで回して、見えている 1 行目が top になった (要件 178)。以後の数字キーは、見えている番号で選ぶ。</summary>
    public void ScrollCandidateList(int top) => _controller.ScrollCandidateList(top);

    /// <summary>候補ウィンドウで候補をクリックしたとき。</summary>
    public SessionResult SelectCandidate(int index) => Safely(() =>
    {
        _host.Begin(null, false, null, null);
        _controller.FlushPendingLearning();
        _controller.SelectCandidate(index);
        return _host.Result(consumed: true);
    });

    /// <summary>
    /// 入力の処理で例外が起きたら、状態を捨てて立て直す (Windows 版の CompositionService.Safely と同じ考え方)。
    /// 例外のまま放っておくと、未確定の表示・先読みしたキュー・確定しかけた文字が中途半端に残り、同じ例外が続くと入力欄で使えなくなる。
    /// 結果は「キーはアプリに渡す・変換ボックスは閉じる」で、その回にすでに確定した文字は失わない。
    /// Mac の IME にはキーを送り直す手段が無い。今の Mac の経路は 1 キーごとに Pump でキューを空にするので、ここで返るキューは通常は空
    /// 画面に出ていた未確定の文字は Reset では捨てず、見えていたまま (変換せずに) 確定として返す。Windows 版は捨てるが、Mac は
    /// 画面の marked text を閉じる代わりに確定しないと、打った文章が消えるため。万一キューに文字が残っていたら、それも同様に確定として返す
    /// (current は今処理しているキーで、アプリに渡すので足さない)。
    /// </summary>
    private SessionResult Safely(Func<SessionResult> body, KeyEvent? current = null)
    {
        try
        {
            return body();
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error($"Mac: 入力の処理で例外が起きたので入力をリセットしました: {ex}");
            try { _controller.Reset(); } catch { }
            List<CapturedInput> rest;
            try { rest = _gate.Abort(); } catch { rest = []; }
            return _host.ResultAfterFailure(rest, current);
        }
    }

    private bool Feed(KeyEvent e, Func<KeyEvent, bool>? starts = null)
    {
        var swallowed = _gate.OnKey(e, starts ?? (_ => false));
        _controller.Pump();
        return swallowed;
    }

    /// <summary>変換ボックスを開くキーか (Windows 版の MeltypeEngine.StartsComposition と同じ考え方)。</summary>
    private static bool StartsComposition(KeyEvent e, char? ch, bool shift, bool kanaInput)
    {
        // かな入力では、かなのキー (数字キー・記号キーも) なら入力を始める。入力する文字は仮想キーから決まる。
        if (kanaInput && Detection.KanaDetector.IsKanaKey(e.Vk)) return true;
        if (ch is not { } c) return false;
        if (VirtualKeys.IsLetter(e.Vk) && char.IsAsciiLetter(c)) return true;
        // 句読点・かぎかっこ・長音・数字・記号 (Shift で打つものも)
        return CompositionController.StartsWithSymbol(c);
    }

    /// <summary>変換ボックスからの指示を集めて、1 回のキー入力の結果にまとめる。</summary>
    private sealed class Host : ICompositionHost
    {
        /// <summary>クリップボードの文字を読む関数 (設定が ON のときだけ本体が呼ぶ)。</summary>
        public Func<string?>? Clipboard { get; set; }
        public string? ClipboardText => Clipboard?.Invoke();

        private readonly List<TextEdit> _commits = [];
        private int _pendingDelete;
        private string? _pendingDeleteText;
        private char? _char;
        private bool _shift;
        private string? _before, _after;
        private CompositionView? _view;
        private bool _hidden;
        /// <summary>直近に呼び出し側へ返した変換ボックスの表示 (画面の未確定の文字)。例外のとき、これを捨てずに確定するために覚えておく。</summary>
        private CompositionView? _delivered;

        public bool ReplayedCurrent { get; private set; }

        private bool _toggle;

        /// <summary>この結果は、確定した直後の語を F10 / F6 で直したもの (SessionResult.Toggle)。</summary>
        public void MarkToggle() => _toggle = true;

        public void Begin(char? ch, bool shift, string? before, string? after)
        {
            _toggle = false;
            _commits.Clear();
            _pendingDelete = 0;
            _pendingDeleteText = null;
            _char = ch;
            _shift = shift;
            _before = before;
            _after = after;
            ReplayedCurrent = false;
            _hidden = false;
        }

        /// <summary>例外のあとの結果。その回に積んだ確定は残し、キーはアプリに渡し、変換ボックスは閉じる。</summary>
        public SessionResult ResultAfterFailure(IReadOnlyList<CapturedInput> rest, KeyEvent? current)
        {
            var text = new StringBuilder();
            // 画面に出ていた未確定の文字は、捨てずに (変換せず、見えていたまま) 確定する。
            // その回にすでに確定していたら (= 前の未確定の文字は確定済み) 足さない。二重になるため。
            if (_commits.Count == 0 && _pendingDelete == 0 && _delivered is { Text.Length: > 0 } shown) text.Append(shown.Text);
            // 先に閉じた状態にしてから Result を呼ぶ (Result が _delivered を書き戻すので、後だと同じ文字を次の例外でもう一度確定してしまう)。
            _view = null;
            _hidden = true;
            foreach (var input in rest)
            {
                if (input.Key is not { IsDown: true } key || VirtualKeys.IsModifier(key.Vk)) continue;
                if (current is { } c && key.Vk == c.Vk && key.Scan == c.Scan) continue;
                if (CharFromKey(key, false) is { } ch && !char.IsControl(ch)) text.Append(ch);
            }
            if (text.Length > 0) _commits.Add(new TextEdit(0, text.ToString(), null));
            return Result(consumed: false);
        }

        public SessionResult Result(bool consumed)
        {
            if (_pendingDelete > 0) _commits.Add(new TextEdit(_pendingDelete, "", OriginalOrNull()));
            _pendingDelete = 0;
            _pendingDeleteText = null;
            _delivered = _hidden ? null : _view;
            return new SessionResult(consumed, _commits.ToList(), _delivered, _toggle);
        }

        public void CommitText(string text)
        {
            _commits.Add(new TextEdit(_pendingDelete, text, OriginalOrNull()));
            _pendingDelete = 0;
            _pendingDeleteText = null;
        }

        public void DeleteBackward(int count) => _pendingDelete += count;

        /// <summary>消す文字数と保持した文字列の長さが合わないとき (1 引数版が混ざったとき) は、確かめようがないので null。</summary>
        private string? OriginalOrNull() => _pendingDeleteText is { } text && text.Length == _pendingDelete ? text : null;

        public void DeleteBackward(int count, string expected)
        {
            _pendingDelete += count;
            _pendingDeleteText = (_pendingDeleteText ?? "") + expected;
        }

        public void Replay(KeyEvent e)
        {
            // 送り直すのは「今処理しているキー」(押したとき)。修飾キーやキーを離したことは、OS がアプリに渡すので何もしない。
            if (e.IsDown && !VirtualKeys.IsModifier(e.Vk)) ReplayedCurrent = true;
        }

        public void Replay(MouseButtonEvent e)
        {
        }

        // U+F700〜U+F8FF は macOS の機能キー (矢印など) の文字。文字としては扱わない (変換ボックスに足さない)。
        public char? CharFromKey(KeyEvent e, bool shift) => e.Scan is > 0 and < 0x10000 and not (>= 0xF700 and <= 0xF8FF) ? (char)e.Scan : null;

        public bool IsShiftDown() => _shift;

        public void RequestSurroundingText(Action<string?, string?> callback) => callback(_before, _after);

        public void Show(CompositionView view)
        {
            _view = view;
            _hidden = false;
        }

        public void Hide()
        {
            _view = null;
            _hidden = true;
        }
    }
}

/// <summary>JSON に整数を書くための StringBuilder の拡張。</summary>
internal static class JsonNumberExtensions
{
    /// <summary>
    /// 整数を、カルチャによらず JSON の数として書く。StringBuilder.Append(int) は今のカルチャで書くので、
    /// 負号が U+2212 になるカルチャ (sv-SE・nb-NO・fi-FI など) では -1 が「−1」になり、Swift 側で JSON を読めなくなる。
    /// </summary>
    internal static StringBuilder AppendInt(this StringBuilder builder, int value) =>
        builder.Append(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
