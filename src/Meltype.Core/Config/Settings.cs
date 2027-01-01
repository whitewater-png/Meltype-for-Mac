// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Meltype.Config;

public enum InputStyle
{
    /// <summary>ローマ字入力。</summary>
    [Description("ローマ字入力")] Romaji,
    /// <summary>JIS かな入力。</summary>
    [Description("かな入力 (JIS)")] Kana,
    /// <summary>両方を判定する。</summary>
    [Description("両方を判定")] Both,
}

/// <summary>英語か日本語かの自動判定の強さ。</summary>
public enum DetectionLevel
{
    /// <summary>少しでも英語らしければ英字にする。</summary>
    [Description("積極的 (Aggressive)")] Aggressive,
    /// <summary>既定。短い語 (no, to) は前後が英語のときだけ英字。</summary>
    [Description("標準 (Balanced)")] Balanced,
    /// <summary>確信度が高いときだけ英字にする。</summary>
    [Description("慎重 (Conservative)")] Conservative,
    /// <summary>自動では切り替えず、提案だけ出す。</summary>
    [Description("手動 (提案のみ)")] Manual,
}

/// <summary>変換ボックスの文字の大きさ。</summary>
public enum CompositionSize
{
    /// <summary>入力欄の文字の高さ (キャレットの高さ) に合わせる。分からなければ「中」。</summary>
    [Description("自動 (入力欄に合わせる)")] Auto,
    [Description("小")] Small,
    [Description("中")] Medium,
    [Description("大")] Large,
}

/// <summary>変換ボックスを出す位置。</summary>
public enum CompositionPlacement
{
    /// <summary>打っている行に重ねる (入力欄の中に打っているように見える)。</summary>
    [Description("入力位置に重ねる")] Overlay,
    [Description("カーソルの下")] BelowCaret,
}

/// <summary>かな漢字変換のエンジン。</summary>
public enum ConversionEngine
{
    /// <summary>Mozc で変換し、使えないときは OS の変換エンジン。候補は両方。</summary>
    [Description("両方 (Mozc を優先)")] Hybrid,
    [Description("Mozc")] Mozc,
    /// <summary>OS の変換エンジン (Windows では Microsoft IME)。</summary>
    [Description("Microsoft IME")] System,
}

/// <summary>日本語の中で打った , . の句読点の表記。</summary>
public enum PunctuationStyle
{
    [Description("、。")] Japanese,
    [Description("，．")] Comma,
    [Description("，。")] CommaJapanese,
    [Description("、．")] JapanesePeriod,
}

/// <summary>日本語の中で打った記号の幅 (要件 069)。Auto (未設定) は今までどおりで、記号ごとの決まりと「記号を全角にする」「丸括弧」「中括弧」の設定に従う。</summary>
public enum SymbolWidthStyle
{
    [Description("未設定 (記号ごとの設定に従う)")] Auto,
    [Description("すべて全角")] FullWidth,
    [Description("すべて半角")] HalfWidth,
}

/// <summary>日本語の中で打った丸括弧 ( ) の幅。</summary>
public enum ParenthesisWidth
{
    [Description("半角 ( )")] HalfWidth,
    [Description("全角 （ ）")] FullWidth,
}

/// <summary>日本語の中で打った中括弧 { } の幅。</summary>
public enum BraceWidth
{
    [Description("半角 { }")] HalfWidth,
    [Description("全角 ｛ ｝")] FullWidth,
}

public enum InputMode
{
    /// <summary>Meltype 自身の変換ボックスで入力する (半角/全角 不要)。</summary>
    [Description("Meltype キーボード (変換ボックスで入力)")] Keyboard,
    /// <summary>入力開始時に判定して Microsoft IME の ON/OFF を切り替える (v1 の動作)。</summary>
    [Description("IME 自動切替 (Microsoft IME を使う)")] AutoSwitch,
}

[TypeConverter(typeof(ExpandableObjectConverter))]
public sealed class AppRule
{
    [DisplayName("プロセス名"), Description("例: code.exe / chrome.exe / WindowsTerminal.exe")]
    public string Process { get; set; } = "";

    [DisplayName("自動切替"), Description("false にするとこのアプリでは一切キーを保留しません。")]
    public bool Enabled { get; set; } = true;

    [DisplayName("種類"), Description("コード = コードエディターやターミナル。基本は英数で、コメントや \"…\" の中だけ日本語を判定します。")]
    public AppProfile Profile { get; set; } = AppProfile.General;

    /// <summary>ユーザーが作った種類 (<see cref="Settings.AppKinds"/>) の名前。指定があれば Profile より優先。</summary>
    public string? Kind { get; set; }

    public override string ToString() => $"{Process}: {(Enabled ? "ON" : "OFF")}, {Kind ?? Profile.ToString()}";
}

/// <summary>
/// ユーザーが作るアプリの種類 (例: 「チャット」「ゲーム」)。一般 / コード を元に、判定の強さ・ライブ変換・最初の入力モードを変えられる。
/// null の項目は全体の設定のまま。
/// </summary>
public sealed class AppKind
{
    public string Name { get; set; } = "";
    public AppProfile Base { get; set; } = AppProfile.General;
    public DetectionLevel? DetectionLevel { get; set; }
    public bool? LiveConversion { get; set; }
    /// <summary>このアプリに切り替えたら英数 (直接入力) から始める。</summary>
    public bool StartInEnglish { get; set; }

    public AppKind Clone() => (AppKind)MemberwiseClone();
}

/// <summary>
/// プロファイル (仕事用・趣味用・SNS 用など)。設定の値をまとめて名前を付けたもの。
/// 使っているプロファイルの値は Settings そのもの。ほかのプロファイルの値は Values に入れておき、切り替えたときに Settings に読み込む。
/// </summary>
public sealed class SettingsProfile
{
    public string Name { get; set; } = "";

    /// <summary>このプロファイルの設定の値 (config.json と同じ形)。全員で共通の項目 (ログ・更新など) は入れない。</summary>
    public JsonObject? Values { get; set; }

    public SettingsProfile Clone() => new() { Name = Name, Values = Values?.DeepClone() as JsonObject };
}

/// <summary>
/// config.json の JSON の読み書きの設定 (ソース生成)。インデントあり・列挙型は名前の文字列・コメントと末尾のカンマを許す。
/// 以前の reflection 版 (WriteIndented + JsonStringEnumConverter + ReadCommentHandling.Skip + AllowTrailingCommas) と同じ挙動。
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>アプリの種類。アプリに合わせて、英語と日本語のどちらを基本にするかを変える。</summary>
public enum AppProfile
{
    /// <summary>一般 (文章を書くアプリ)。日本語が基本で、英単語を自動で見分ける。</summary>
    [Description("一般")] General,
    /// <summary>コードエディター・ターミナル。英数が基本で、コメントと文字列 ("…") の中だけ日本語を判定する。</summary>
    [Description("コード")] Code,
    /// <summary>ゲーム。Meltype は何もしない (キーを横取りせず、Windows の IME の ON/OFF にも触らない。ゲームのチャットは Windows の IME で打つ)。</summary>
    [Description("ゲーム")] Game,
}

/// <summary>
/// config.json の内容。値はすべて保守的な初期値にしてある (設計書 §18)。
/// インスタンスは不変として扱い、変更時は Clone して差し替える。
/// </summary>
public sealed class Settings
{
    // JSON の読み書きはソース生成 (SettingsJsonContext)。reflection だと、NativeAOT (Mac 版の libMeltypeNative) で
    // 列挙型のプロパティ (InputMode など) が「metadata が無い」で例外になり、設定を保存できなかった。
    private static readonly JsonSerializerOptions JsonOptions = SettingsJsonContext.Default.Options;

    [Category("1. 全般"), DisplayName("Meltype を有効にする")]
    public bool Enabled { get; set; } = true;

    [Category("1. 全般"), DisplayName("日本語キーボードのときだけ動作"),
     Description("Windows の入力言語が日本語のときだけ動作します。韓国語・英語などでは入力処理と IME の自動制御を停止し、日本語に戻すと再開します。物理キーボードの JIS / US 配列や IME の「あ」「A」の状態は問いません。全プロファイル共通です。")]
    public bool JapaneseKeyboardOnly { get; set; }

    [Category("1. 全般"), DisplayName("動作モード"),
     Description("Keyboard = Meltype の変換ボックスで入力 (英単語は自動で英字、Space で変換、Enter で確定) / AutoSwitch = 入力開始時に判定して Microsoft IME を自動で ON にする")]
    public InputMode Mode { get; set; } = InputMode.Keyboard;

    [Category("1. 全般"), DisplayName("半角/全角 で Meltype を ON/OFF"),
     Description("Keyboard モードで、変換ボックスが出ていないときの 半角/全角 キーを Meltype キーボードの ON/OFF (直接入力) に使います。")]
    public bool HankakuTogglesKeyboard { get; set; } = true;

    [Category("1. 全般"), DisplayName("確定後も文脈に合わせて直す"),
     Description("英語とも日本語とも読める語 (i, sushi など) を確定した後、次の語で英語か日本語かがはっきりしたら自動で確定し直します (i → 胃 と確定した後に want と打つと I want)。")]
    public bool AutoCorrectAfterCommit { get; set; } = true;

    [Category("1. 全般"), DisplayName("英数状態でもローマ字を検知"),
     Description("Keyboard モードの英数 (直接入力) 状態でも単語の打ち始めを判定し、ローマ字 (日本語) なら自動で日本語入力に戻します。")]
    public bool DirectModeAutoDetect { get; set; } = true;

    [Category("1. 全般"), DisplayName("英単語の前後に半角スペース"),
     Description("確定するときに、日本語と英単語の間に半角スペースを入れます (今日はGitHubにpushした → 今日は GitHub に push した)。数字だけの語 (3時) には入れません。")]
    public bool SpaceAroundEnglish { get; set; }

    [Category("1. 全般"), DisplayName("ライブ変換"),
     Description("Keyboard モードで、Space を押さなくても打ったそばから漢字に変換して表示します。")]
    public bool LiveConversion { get; set; } = true;

    [Category("1. 全般"), DisplayName("Zenzai (ニューラル変換、実験的)"),
     Description("文脈に合う漢字が先頭に来やすくなります。ON にすると変換モデル (約 72 MB) を 1 回だけダウンロードします。ダウンロードが終わるまでは今までどおりの変換です。")]
    public bool Zenzai { get; set; }

    [Category("1. 全般"), DisplayName("変換後も続けて入力できる"),
     Description("Space で変換したあと、続けて文字を打っても確定せず、打った文字を含めて編集・変換を続ける。OFF のときは、今までどおり変換した結果を確定して新しい入力を始めます。現在は Mac 版だけで動きます (入力メニューの「変換後も続けて入力できる」で切り替え)。")]
    public bool ContinueAfterConversion { get; set; }

    [Category("1. 全般"), DisplayName("変換直後の数字は入力として打つ"),
     Description("Space や Tab で変換した直後に打った数字を、候補の番号ではなく、そのまま数字として入力します。例: hyou Space 3 → 表3、hyou Space 10 → 表10、denwa wa 03-1234-5678。OFF のときは、変換した直後から数字キーで候補を選びます (Space の直後の 2 で 2 番の候補)。ON にすると、Space の直後の数字では候補を選べなくなります。候補を動かした後 (↓・もう一度 Space・PageDown・← →) と、確定した文字の再変換 (選んで Shift+Space、確定直後の F6) では、数字キーで候補を選んで確定できます。")]
    public bool TypeDigitsAfterConversion { get; set; }

    [Category("1. 全般"), DisplayName("Shift+Enter で確定して改行"),
     Description("変換中に Shift+Enter を押すと、確定したうえで Shift+Enter をアプリに渡します (チャットや Web アプリでは改行)。OFF のときは Enter と同じく確定だけします。Mac 版は入力メニューの「Shift+Enter で確定して改行」で切り替え。")]
    public bool ShiftEnterNewline { get; set; } = true;

    [Category("1. 全般"), DisplayName("ATOK スタイルのキー操作"),
     Description("変換中のキー操作を ATOK と同じにします。← で文節を縮め、→ で文節を伸ばす (区切りを前 / うしろへ)。↓ で選んでいる文節までを確定 (部分確定)。Shift+← → で文節を移り、Ctrl+← → で先頭 / 最後の文節へ。次の候補は Space、前の候補は ↑。変換前の入力中は、Shift+↓ で先頭の 1 音だけを確定します (1 音確定)。OFF のときは、今までどおり ← → で文節を選び、↓ で次の候補、Shift+← → で区切りを変えます (Shift+↓ も ↓ と同じ)。")]
    public bool TokMode { get; set; }

    [Category("1. 全般"), DisplayName("Tab で変換"),
     Description("打っている途中に Tab を押すと、Space と同じく変換を始めます (Microsoft IME と同じ)。Tab で始めた変換の中では Tab で次の候補、Shift+Tab で前の候補、Enter で確定します。もしかして・手動の提案・予測変換の候補が出ているときは、今までどおりそちらに使います。英語で終わっているとき・Space で始めた変換の中では、今までどおり確定してから Tab をアプリに渡します。")]
    public bool TabConversion { get; set; }

    [Category("1. 全般"), DisplayName("↓ で予測候補を選ぶ"),
     Description("入力中に ↓ を押したとき、予測候補が出ていれば Tab と同じく予測の選択に入ります。OFF のときは、今までどおり Space と同じく変換を始めます (本家 #993)。")]
    public bool DownSelectsPrediction { get; set; }

    [Category("1. 全般"), DisplayName("変換中の BackSpace で選んだ文節を消す"),
     Description("変換中に ← → で文節を選んでから BackSpace を押すと、その文節を消して、消した位置から打ち直せます (本家 #972)。前の文節は変換したまま、後ろの文節も変換したままで、打ち直した文節の後ろに付けて確定します。文節を選ばずに BackSpace を押したときは、今までどおり変換を取り消してかなに戻ります。既定は OFF です。")]
    public bool DeleteClauseOnBackspace { get; set; }

    /// <summary>
    /// 変換中に Tab を押したら、候補の一覧を格子状 (5 列) に広げて出すか (本家 #1016 の Mac 版)。
    /// 変換中は Tab で確定せず、次の候補へ移る (Shift+Tab は前の候補)。既定は OFF (今までどおり確定して Tab をアプリに渡す)。
    /// Windows 版の設定画面には出さない (Windows 版は格子状の表示に対応していないため。[Browsable(false)] で隠す)。
    /// </summary>
    [Category("1. 全般"), DisplayName("Tab で候補を格子状に広げる"),
     Description("変換中に Tab を押すと、候補の一覧を格子状 (5 列) に広げて出します (本家 #1016)。変換中は Tab で確定せず、次の候補へ移ります (Shift+Tab は前の候補、Enter で確定)。候補が 10 件以上あるときも、ページ送りをせずに一覧を見渡せます。OFF のときは、今までどおり変換中の Tab で確定してアプリに渡します。")]
    [Browsable(false)]
    public bool TabGridCandidates { get; set; }

    /// <summary>
    /// 試作 (要件 168): Mac のコードエディター (ターミナルを除く) の日本語入力で、コードの行では英字をそのままアプリに渡し、コメント・文字列の中だけ日本語にするか。
    /// 既定は OFF。画面には出さない (config.json に書いて試す。効くかどうかが、エディターがキャレットの前の文字を返すかで決まり、実機で確かめきれていないため)。
    /// </summary>
    [Category("1. 全般"), DisplayName("コードの行では英字のままにする (試作)"),
     Description("コードエディターの日本語入力で、コードの行では英字のまま打ち、コメントや文字列の中だけ日本語にします。")]
    [Browsable(false)]
    public bool CodeLineContext { get; set; }

    [Category("1. 全般"), DisplayName("確定した直後の語を Ctrl+' / Ctrl+J で直す"),
     Description("確定した直後の語を Ctrl+' で英字に、Ctrl+J でかなに直します (F10 / F6 と同じ)。ターミナルの Ctrl+J (改行) と重なるので既定は OFF。現在は Mac 版だけで動きます。")]
    public bool ToggleLastWordCtrlKeys { get; set; }

    [Category("1. 全般"), DisplayName("変換エンジン"),
     Description("かな漢字変換に使うエンジン。「両方」は Mozc (Google 日本語入力のオープンソース版) で変換し、Mozc が使えないときは Microsoft IME で変換します。候補には両方の候補が出ます。")]
    public ConversionEngine ConversionEngine { get; set; } = ConversionEngine.Hybrid;

    /// <summary>有効にした専門用語集の分野の ID (ai, civil, …)。既定は空 (すべて OFF)。Mac 版の入力メニュー「専門用語集」で切り替える。未知の ID は無視する。</summary>
    [Browsable(false)]
    public List<string> EnabledTermDomains { get; set; } = [];

    [Category("1. 全般"), DisplayName("英訳の候補"),
     Description("変換の候補の後ろに英訳も出します (複雑な → complex, complicated)。JMdict のよく使う語から。選んだ英訳は少しずつ前に出ます。")]
    public bool TranslationCandidates { get; set; } = true;

    [Category("1. 全般"), DisplayName("計算式を変換すると結果を候補に出す"),
     Description("数字と + - * / ^ ( ) だけの式を打って Space で変換すると、計算した結果 (1+2*3 → 7、2^10 → 1024) と「式=結果」を候補に出します。")]
    public bool CalculatorCandidates { get; set; }

    [Category("1. 全般"), DisplayName("子音の略入力を候補に出す"),
     Description("子音だけの略入力 (ast → 明日、ngt → ノート など) を、変換の候補に出します。候補は同梱の candidates.txt の英字の読みから出します。既定は OFF です。")]
    public bool ConsonantAbbreviations { get; set; }

    [Category("1. 全般"), DisplayName("英語 / 日本語の学習を前の文脈ごとに分ける"),
     Description("英字 / かなに直した語 (new → ねw など) の学習を、直前が英語だったか日本語だったかごとに別々に覚えます。同じローマ字でも、英語の文の中と日本語の文の中で使い分けられます。ON にする前に覚えた学習は、どちらの文脈でも使います。")]
    public bool ContextualLearning { get; set; }

    [Category("1. 全般"), DisplayName("かな + w を笑い (ねw・さw) にする"),
     Description("ね・さ などの 1 文字のかなの後ろの w を、英単語 (new・saw) にせず笑いの w にします (なるほどnew → なるほどねw)。英単語の new や saw を打つ人は OFF のままにしてください。")]
    public bool LaughterAfterKana { get; set; }

    [Category("1. 全般"), DisplayName("固有名詞の大文字を自動で整える"),
     Description("小文字で打った会社・サービス・製品の名前 (google・nvidia・iphone など) を、正式な表記 (Google・NVIDIA・iPhone) に自動で整えます。普通の英単語と同じ綴りの名前 (apple・line)、自分で大文字を混ぜて打った語、ドメイン・識別子の一部 (github.com)、引用符やバッククォートの中、URL やパス、ターミナルやコードエディターでは変えません。F9 / F10 で英字にしたときは打ったままが優先されます。既定は ON です。")]
    public bool ProperNounAutoCase { get; set; } = true;

    [Category("1. 全般"), DisplayName("クリップボードの文字を候補に出す"),
     Description("くりっぷぼーど・ぺーすと を変換したときに、クリップボードの 1 行 (200 文字まで) を候補に出します。変換した瞬間に 1 回だけ読み、保存も送信もしません。パスワード管理ソフトなど「履歴に残さない」印のある内容は読みません。既定は OFF です。")]
    public bool ClipboardCandidates { get; set; }

    [Category("1. 全般"), DisplayName("候補の意味を表示"),
     Description("変換中に同じ候補で少し (約 1.5 秒) 止まると、その候補の意味をウィクショナリー日本語版から候補の一覧の横に出します (日本語の意味が無い語は JMdict の英訳: 橋 → bridge)。同音異義語を選ぶときの手がかりに。")]
    public bool ShowCandidateMeanings { get; set; } = true;

    [Category("1. 全般"), DisplayName("打ち間違いを直す"),
     Description("Space・Enter で変換・確定するときに打ち間違いを直します。ローマ字: 読めない子音が残ったとき、隣のキーの押し間違い・入れ替わり・抜けを 1 文字だけ直します (onegaishimsu → お願いします、sumimasne → すみません。よく使う語の読みになるときだけ)。英語: Windows の自動修正の一覧にある打ち間違いを直します (teh → the、recieve → receive)。")]
    public bool CorrectTypos { get; set; } = true;

    [Category("1. 全般"), DisplayName("句読点の表記"),
     Description("日本語の中で , と . を打ったときの句読点。技術文書・論文で「，．」を指定されるときに使います。変換ボックスに入っている間の入力から変わります。")]
    public PunctuationStyle Punctuation { get; set; } = PunctuationStyle.Japanese;

    [Category("1. 全般"), DisplayName("z + 記号を変換する"),
     Description("z の直後に / . , - [ ] を打つと ・ … ‥ ～ 『 』 にします。OFF にすると打ったまま (z/ → z/) になります。z + h j k l の矢印 (← ↓ ↑ →) は、この設定にかかわらず今までどおりです。")]
    public bool ZSymbolConversion { get; set; } = true;

    [Category("1. 全般"), DisplayName("日本語の直後の / を ・ にする"),
     Description("日本語を確定した直後に / を打つと、スラッシュではなく中黒 (・) を入れます。URL やパスを打つときは OFF のままにしてください。")]
    public bool SlashAsNakaguro { get; set; }

    [Category("1. 全般"), DisplayName("英語の直後の Space 2 回で日本語に読み直す"),
     Description("英語と判定された語を Space で確定して空白が入った直後に、Space をもう一度押すと、その空白を取り、直前の語だけを日本語として読み直して変換候補を開きます (man␣␣ → まん → 万)。Esc で元の英語に戻ります。英文の途中でも対象は直前の語だけです。英文で空白を 2 つ続けて打ちたい人は OFF のままにしてください。")]
    public bool DoubleSpaceToJapanese { get; set; }

    [Category("1. 全般"), DisplayName("Esc で一段ずつ戻す"),
     Description("入力中の Esc を、打った内容を全部消すのではなく一段ずつ戻します (漢字 → ひらがな → 打ったローマ字 → 消す。見た目が変わらない段は飛ばします)。戻した語は、日本語 / 英語の判定として覚えません。")]
    public bool EscStepsBack { get; set; }
    [Category("1. 全般"), DisplayName("Enter は見えているとおりに確定"),
     Description("Enter で確定するとき、打ち間違いの自動修正をせず、変換ボックスに見えているとおりに確定します (Space で変換するときの修正は今までどおりです)。")]
    public bool EnterCommitsAsShown { get; set; }
    [Category("1. 全般"), DisplayName("F9 / F10 の 1 回目は打ったまま"),
     Description("入力中に F9 (全角) / F10 (半角) で英字にしたとき、1 回目は常に打ったまま (小文字) の英字にします。続けて押すと、すべて大文字 → 先頭だけ大文字 → 打ったまま と切り替わります。OFF のときは、何回押しても打ったままの英字で、大文字・小文字は切り替わりません。確定後の F10 / F6 には関係しません。")]
    public bool AlphanumericKeyStartsAsTyped { get; set; }

    [Category("1. 全般"), DisplayName("記号を全角にする"),
     Description("日本語の中で打った ! ? ~ などの記号を全角 (！？～) にします。OFF にすると、打ったままの半角で入ります (チャットで !? を半角にしたいとき)。")]
    public bool FullWidthSymbols { get; set; } = true;

    [Category("1. 全般"), DisplayName("記号の幅"),
     Description("日本語の中で打った記号 (! ? % @ # / : ( ) { } など) の幅をまとめて決めます。未設定のときは今までどおりで、「記号を全角にする」「丸括弧 ( ) の幅」「中括弧 { } の幅」に従います。すべて全角・すべて半角のときは、それらの設定より優先します。句読点 (, .)・「」 ([ ])・長音 (-) は変わりません。英語の中では、この設定にかかわらず半角です。すべて全角でも、英字・数字と隣り合う / : \\ @ # (URL・パス・時刻・日付) は半角のままです。")]
    public SymbolWidthStyle SymbolWidth { get; set; } = SymbolWidthStyle.Auto;

    [Category("1. 全般"), DisplayName("丸括弧 ( ) の幅"),
     Description("日本語の中で打った ( ) を、半角 ( ) にするか全角 （ ） にするか。英語の中や、すぐ後ろが英語のときは、この設定にかかわらず半角です。[ ] は日本語と判定したときは「」、英語と判定したときは [ ] で、自動判定のままです。")]
    public ParenthesisWidth Parentheses { get; set; } = ParenthesisWidth.HalfWidth;

    [Category("1. 全般"), DisplayName("中括弧 { } の幅"),
     Description("日本語の中で打った { } を、全角 ｛ ｝ にするか半角 { } にするか。英語の中や、すぐ後ろが英語のときは、この設定にかかわらず半角です。")]
    public BraceWidth Braces { get; set; } = BraceWidth.FullWidth;

    [Category("1. 全般"), DisplayName("予測変換"),
     Description("ひらがなを数文字打つと、続きの候補 (ユーザー辞書・変換エンジン・過去に確定した語) を変換ボックスの下に出します。Tab で候補に入り、Enter で確定します。英語と判定した語には出しません。現在は Mac 版だけで表示されます。")]
    public bool Prediction { get; set; } = true;

    [Category("1. 全般"), DisplayName("予測変換を出す最小の文字数"),
     Description("読みがこの文字数以上になってから予測変換を出します (1〜5)。")]
    public int PredictionMinLength { get; set; } = 2;

    [Category("1. 全般"), DisplayName("ユーザー辞書への登録提案"),
     Description("選び直した変換 (漢字・カタカナ・英字を含む語) を数え、同じ読みと語を何度も確定したら、入力メニューに「辞書に登録」の提案を出します。数えるのは読みと語と回数だけで、前後の文章は保存しません。現在は Mac 版だけで表示されます。")]
    public bool DictionarySuggest { get; set; } = true;

    [Category("1. 全般"), DisplayName("登録を提案するまでの確定回数"),
     Description("同じ読みと語をこの回数確定したら、ユーザー辞書への登録を提案します (2〜10)。")]
    public int DictionarySuggestThreshold { get; set; } = 3;

    [Category("1. 全般"), DisplayName("入力モードをカーソルの近くに表示"),
     Description("入力欄をクリックしたときと 半角/全角 を押したときに、カーソルの近くに「あ」(日本語) か「A」(英数) を一瞬表示します。Meltype キーボードの使用中は Windows の IME を OFF にしているので、タスクバーの IME の表示は常に「A」になります。今のモードはこの表示かトレイの Meltype のアイコンで確認してください。")]
    public bool ShowModeIndicator { get; set; } = true;

    [Category("1. 全般"), DisplayName("入力欄に入ったときも入力モードを表示"),
     Description("「入力モードをカーソルの近くに表示」が ON のとき、入力欄をクリックしたとき (フォーカスが入ったとき) にも「あ」「A」を出します。OFF にすると、半角/全角 を押したときだけ出します。")]
    public bool ShowModeIndicatorOnFocus { get; set; } = true;

    [Category("1. 全般"), DisplayName("変換ボックスの位置"),
     Description("入力位置に重ねる: 打っている文字が入力欄の中の入力位置にそのまま出ているように見えます。カーソルの下: 入力位置の下に別の枠で出します (今までの出し方)。入力位置が分からないアプリでは、どちらも入力欄の下に出します。")]
    public CompositionPlacement CompositionPlacement { get; set; } = CompositionPlacement.Overlay;

    [Category("1. 全般"), DisplayName("変換ボックスの文字の大きさ"),
     Description("自動: 入力欄の文字の高さに合わせます (小さな入力欄では小さく出ます)。入力欄の文字の高さが分からないアプリでは「中」になります。")]
    public CompositionSize CompositionSize { get; set; } = CompositionSize.Auto;

    [Category("1. 全般"), DisplayName("通知を出す"),
     Description("Meltype を有効・一時停止にしたときなどに、画面の右下に通知を出します (Windows の通知の音も鳴ります)。OFF にすると通知も音も出しません。")]
    public bool ShowNotifications { get; set; } = true;

    [Category("9. 更新"), DisplayName("自動で更新する"),
     Description("新しい版が公開されたら自動でダウンロードし、次に Meltype を起動したとき (Windows にサインインしたとき) に更新します。トレイの「更新して再起動」で今すぐ更新もできます。設定・学習データはそのまま残ります。")]
    public bool AutoUpdate { get; set; } = true;

    [Category("1. 全般"), DisplayName("入力方式"), Description("ローマ字入力 / かな入力 (JIS) / 両方を判定。Meltype キーボードでは、かな入力を選ぶと JIS かな配列で入力し (Shift+E = ぃ, Shift+Z = っ, Shift+ね = 、)、打ったキーの英字が英単語なら英字で見せます。「両方を判定」は IME 自動切替のみ (Meltype キーボードではローマ字入力)。")]
    public InputStyle InputStyle { get; set; } = InputStyle.Romaji;

    [Category("2. 判定"), DisplayName("自動判定の強さ"),
     Description("積極的 = 英語らしければすぐ英字 / 標準 = 短い語 (no, to, ga) は前後が英語のときだけ英字 / 慎重 = 確信度が高いときだけ英字 / 手動 = 自動では切り替えず提案だけ (変換ボックスで Tab を押すと提案どおり英字に)。Meltype キーボード・IME 自動切替・英数状態の検知・かな入力のすべてに効きます。")]
    public DetectionLevel DetectionLevel { get; set; } = DetectionLevel.Balanced;

    /// <summary>判定の強さを反映した日本語判定の閾値 (IME 自動切替・英数状態の検知)。</summary>
    [Browsable(false), JsonIgnore]
    public int EffectiveJapaneseThreshold => JapaneseThreshold + DetectionLevel switch
    {
        DetectionLevel.Aggressive => -1,
        DetectionLevel.Conservative => 3,
        _ => 0,
    };

    [Category("2. 判定"), DisplayName("日本語判定の閾値"), Description("JapaneseScore がこの値以上、かつ EnglishScore をこの値以上上回ったときだけ切り替えます。大きいほど誤爆が減ります。")]
    public int JapaneseThreshold { get; set; } = 4;

    [Category("2. 判定"), DisplayName("Typo 判定を使う"), Description("辞書語との編集距離 1 以内を補助的な日本語スコアとして加点します。Typo 一致だけでは切り替えません。")]
    public bool TypoEnabled { get; set; } = true;

    [Category("2. 判定"), DisplayName("日本語入力中は一覧の語をかなで変換"),
     Description("dictionaries/japanese-mode.txt に書いた語 (exe など) を、日本語の文脈で打ったときは英字ではなく かな (えぇ) として変換します。英語の文の中 (前が英単語) とファイルの拡張子 (.exe) は今までどおり英字のままです。")]
    public bool KanaInJapaneseMode { get; set; }

    [Category("2. 判定"), DisplayName("カスタムローマ字表を使う"),
     Description("データフォルダー (Mac は ~/Library/Application Support/Meltype) の dictionaries/romaji.tsv に、1 行 1 定義で「入力(英字)[タブ]出力(かな)」を書くと (例: ry[タブ]らい)、変換ボックスのかな変換で標準の綴りより優先します (最長一致。キーが全部揃ったときだけ置換。標準の綴りで先に読み終わるキー、たとえば ka があるのに kak だけ定義した場合は、キーボードで打つと ka が先に確定するので届きません)。入力は英字のほか、記号 ; : [ ] @ - , . / \u0027 ^ \\ もキーに使えます (記号入りのキーが揃ったときだけ表を優先)。表が無い・空・OFF のときは今までと同じです。英語かどうかの判定は、標準の綴りでは読めず表でだけ最後まで読める綴り (英単語として知られていない語) を日本語にするほかは表を使いません。書き方は docs/CUSTOM_ROMAJI.md を参照してください。")]
    public bool CustomRomajiTable { get; set; }

    [Category("2. 判定"), DisplayName("英単語の後ろの英字の名前を英語にする"),
     Description("英単語 (Koki など) のすぐ後ろに続けて打った大文字の英字 (Ogawa など) を、日本語の文の中でも英字のまま確定します。OFF のときは今までどおり、O|gawa のように 1 文字の大文字と助詞で始まる語に分かれます。")]
    public bool KeepEnglishNameAfterEnglish { get; set; }

    [Category("3. 保留"), DisplayName("最大保留キー数"), Description("判定のために保留する文字数の上限。超えたら判定不能としてそのまま出力します。")]
    public int MaxPendingKeys { get; set; } = 6;

    [Category("3. 保留"), DisplayName("無入力で出力するまでの時間 (ms)")]
    public int IdleFlushMs { get; set; } = 700;

    [Category("3. 保留"), DisplayName("最大保留時間 (ms)"), Description("最初のキーからこの時間が経ったら、判定途中でも保留分を出力します。")]
    public int MaxHoldMs { get; set; } = 2500;

    /// <summary>config.json の形式のバージョン。古い既定値を持つ設定ファイルを移行するのに使う。</summary>
    [Browsable(false)]
    public int SettingsVersion { get; set; } = CurrentVersion;

    /// <summary>初めて起動したときの「使い方」を見せたか (見せたら true にして、次からは出さない)。</summary>
    [Browsable(false)]
    public bool WelcomeShown { get; set; }

    /// <summary>プロファイル (仕事用・趣味用・SNS 用など)。設定画面の上と、トレイのメニューで切り替える。</summary>
    [Browsable(false)]
    public List<SettingsProfile> Profiles { get; set; } = [];

    /// <summary>使っているプロファイルの名前。</summary>
    [Browsable(false)]
    public string ActiveProfile { get; set; } = DefaultProfileName;

    public const string DefaultProfileName = "標準";

    /// <summary>
    /// プロファイルごとに変えない項目 (どのプロファイルでも共通)。Meltype の ON/OFF・ログ・更新と、内部で使う値。
    /// </summary>
    private static readonly HashSet<string> SharedKeys =
    [
        nameof(Profiles), nameof(ActiveProfile), nameof(SettingsVersion), nameof(WelcomeShown),
        nameof(EnabledTermDomains), nameof(Enabled), nameof(JapaneseKeyboardOnly), nameof(FileLog), nameof(LogTypedText), nameof(AutoUpdate),
    ];

    /// <summary>今の設定の値のうち、プロファイルに入れるもの。</summary>
    public JsonObject ProfileValues()
    {
        var values = JsonSerializer.SerializeToNode(this, SettingsJsonContext.Default.Settings)!.AsObject();
        foreach (var key in SharedKeys) values.Remove(key);
        return values;
    }

    /// <summary>プロファイルの名前の一覧 (使っているものも含む。並びは作った順)。</summary>
    public IReadOnlyList<string> ProfileNames => Profiles.Select(p => p.Name).ToList();

    /// <summary>
    /// プロファイルを切り替えた設定を返す。今の値は今のプロファイルに入れておき、切り替え先の値を読み込む。
    /// 切り替え先が無ければ、今の設定のまま (名前だけが変わることはない)。
    /// </summary>
    public Settings SwitchProfile(string name)
    {
        var current = Clone().Normalize();
        if (name == current.ActiveProfile || current.Profiles.FirstOrDefault(p => p.Name == name) is not { } target) return current;
        current.Profiles.First(p => p.Name == current.ActiveProfile).Values = current.ProfileValues();
        // 共通の項目は今の値のまま、プロファイルの項目だけを切り替え先の値にする
        var merged = JsonSerializer.SerializeToNode(current, SettingsJsonContext.Default.Settings)!.AsObject();
        foreach (var (key, value) in target.Values ?? []) merged[key] = value?.DeepClone();
        var next = merged.Deserialize(SettingsJsonContext.Default.Settings) ?? current;
        next.ActiveProfile = name;
        return next.Normalize();
    }

    /// <summary>今の値をそのまま写した新しいプロファイルを足して、それに切り替えた設定を返す。名前が空・使われているなら null。</summary>
    public Settings? AddProfile(string name)
    {
        name = name.Trim();
        var current = Clone().Normalize();
        if (name.Length == 0 || current.Profiles.Any(p => p.Name == name)) return null;
        current.Profiles.First(p => p.Name == current.ActiveProfile).Values = current.ProfileValues();
        current.Profiles.Add(new SettingsProfile { Name = name, Values = current.ProfileValues() });
        current.ActiveProfile = name;
        return current;
    }

    /// <summary>プロファイルの名前を変えた設定を返す。新しい名前が空・使われているなら null。</summary>
    public Settings? RenameProfile(string oldName, string newName)
    {
        newName = newName.Trim();
        var current = Clone().Normalize();
        if (newName.Length == 0 || current.Profiles.Any(p => p.Name == newName) || current.Profiles.FirstOrDefault(p => p.Name == oldName) is not { } profile) return null;
        profile.Name = newName;
        if (current.ActiveProfile == oldName) current.ActiveProfile = newName;
        return current;
    }

    /// <summary>プロファイルを消した設定を返す。最後の 1 つは消せない (null)。使っているものを消したら、残りの最初のものに切り替える。</summary>
    public Settings? RemoveProfile(string name)
    {
        var current = Clone().Normalize();
        if (current.Profiles.Count <= 1 || current.Profiles.All(p => p.Name != name)) return null;
        if (current.ActiveProfile == name) current = current.SwitchProfile(current.Profiles.First(p => p.Name != name).Name);
        current.Profiles.RemoveAll(p => p.Name == name);
        return current;
    }

    /// <summary>書き出したプロファイルのファイルの印 (ほかの JSON と見分ける)。</summary>
    private const string ProfileFileFormat = "meltype-profile";

    /// <summary>
    /// 使っているプロファイルを、ほかの人に渡せる形 (JSON) にする。共通の項目 (ON/OFF・ログ・更新) は入れない。
    /// アプリ別設定 (プロセス名) は入るので、渡す前に見られてもよいか確かめてもらう。
    /// </summary>
    public string ExportProfile()
    {
        var file = new JsonObject
        {
            ["format"] = ProfileFileFormat,
            ["version"] = CurrentVersion,
            ["name"] = ActiveProfile,
            ["values"] = ProfileValues(),
        };
        return file.ToJsonString(JsonOptions);
    }

    /// <summary>
    /// 書き出したプロファイルを新しいプロファイルとして足し、それに切り替えた設定を返す。読めないファイルなら null。
    /// 同じ名前があれば「名前 (2)」にする。知らない項目と共通の項目は無視し、値は範囲に収める (Normalize)。
    /// </summary>
    public Settings? ImportProfile(string json)
    {
        JsonObject? values;
        string name;
        try
        {
            if (JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject file ||
                file["format"]?.GetValue<string>() != ProfileFileFormat || file["values"] is not JsonObject raw) return null;
            name = (file["name"]?.GetValue<string>() ?? "").Trim();
            // 既定の設定に、知っている項目だけを重ねてから読み直す (型の違う値はここで例外になる)
            var merged = JsonSerializer.SerializeToNode(new Settings().Normalize(), SettingsJsonContext.Default.Settings)!.AsObject();
            foreach (var (key, value) in raw)
            {
                if (merged.ContainsKey(key) && !SharedKeys.Contains(key)) merged[key] = value?.DeepClone();
            }
            values = (merged.Deserialize(SettingsJsonContext.Default.Settings) ?? new Settings()).Normalize().ProfileValues();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            return null;
        }
        if (name.Length == 0) name = "読み込んだプロファイル";
        if (name.Length > 50) name = name[..50];
        var current = Clone().Normalize();
        var unique = name;
        for (var i = 2; current.Profiles.Any(p => p.Name == unique); i++) unique = $"{name} ({i})";
        current.Profiles.First(p => p.Name == current.ActiveProfile).Values = current.ProfileValues();
        current.Profiles.Add(new SettingsProfile { Name = unique, Values = values });
        return current.SwitchProfile(unique);
    }

    public const int CurrentVersion = 5;

    [Category("4. セッション"), DisplayName("新しいセッションとみなす無入力時間 (ms)")]
    public int SessionIdleMs { get; set; } = 1500;

    [Category("4. セッション"), DisplayName("英語の後の Space では判定しない"), Description("英語と判定した直後に Space で区切られた次の単語は、保留せずそのまま通します (英文入力中の遅延を減らします)。")]
    public bool ContinueEnglishAfterSpace { get; set; }

    [Category("5. 学習"), DisplayName("ユーザー学習を使う")]
    public bool LearningEnabled { get; set; } = true;

    [Category("5. 学習"), DisplayName("誤判定フィードバックの受付時間 (ms)"), Description("自動判定の後、この時間内に 半角/全角 などの IME 切替キーが押されたら誤判定として学習します。")]
    public int FeedbackWindowMs { get; set; } = 4000;

    [Category("6. IME"), DisplayName("TSF を使う"), Description("IMM32 で入力言語を切り替えられなかったとき、TSF のプロファイル切替を試します。")]
    public bool UseTsf { get; set; } = true;

    [Category("6. IME"), DisplayName("IME 操作のタイムアウト (ms)")]
    public int ImeTimeoutMs { get; set; } = 300;

    [Category("7. アプリ"), DisplayName("貼り付けで入力するアプリ"),
     Description("確定した文字を 1 文字ずつ送ると取り違えるアプリ (DaVinci Resolve で「あいうえお」→「あああああ」)。ここに書いたアプリ (プロセス名、カンマ区切り) では、クリップボードを使って貼り付けで入れます (元のクリップボードの中身は戻します)。")]
    public string PasteApps { get; set; } = "Resolve.exe";

    /// <summary>このアプリでは確定した文字を貼り付けで入れるか (<see cref="PasteApps"/>)。</summary>
    public bool UsesPaste(string? processName) =>
        !string.IsNullOrEmpty(processName) &&
        (PasteApps ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Any(app => string.Equals(app.Trim(), processName, StringComparison.OrdinalIgnoreCase));

    [Category("7. アプリ"), DisplayName("全画面アプリでは無効"), Description("ゲームや動画など全画面のウィンドウではキーを保留しません。")]
    public bool ExcludeFullscreen { get; set; } = true;

    [Category("7. アプリ"), DisplayName("ゲームでは止める"),
     Description("Steam・Epic Games・Riot Games・EA・Ubisoft・Battle.net・Xbox のゲームのフォルダーにあるアプリ (ウィンドウ表示のゲームも) では、Meltype は何もしません (キーを横取りせず、Windows の IME にも触らないので、ゲームのチャットは Windows の IME で打てます)。ほかのゲームは、アプリ別設定で種類を「ゲーム」にしてください。")]
    public bool StopInGames { get; set; } = true;

    [Category("7. アプリ"), DisplayName("アプリ別設定"), Description("プロセス名ごとに、自動切替の ON/OFF と種類を指定します。種類「コード」(コードエディター・ターミナル) では基本は英数のままで、コメント (// # -- など) と文字列 (\"…\" など) の中だけ日本語を判定します。コードの行で 半角/全角 を押すと、その行だけ日本語で入力できます。README.md などの文章ファイルを開いているときは一般として扱います。")]
    public List<AppRule> AppRules { get; set; } = DefaultAppRules();

    [Category("7. アプリ"), DisplayName("独自の種類"), Description("アプリ別設定の「種類」に使える、自分で作る種類です。一般 / コード を元に、判定の強さ・ライブ変換・最初は英数にするか を変えられます (「全体と同じ」なら上の設定のまま)。")]
    public List<AppKind> AppKinds { get; set; } = [];

    [Category("8. ログ"), DisplayName("ファイルにログを書く"), Description("%LOCALAPPDATA%\\Meltype\\meltype.log にログを書きます (OFF でも、トレイの「ログ / 判定理由」で見られるログは Meltype が動いている間だけメモリに残ります)。判定した語の先頭の数文字・アプリ名・入力欄の名前が含まれます。確定した文字列などは「ログに入力した文字を残す」が ON のときだけ残ります。")]
    public bool FileLog { get; set; }

    [Category("8. ログ"), DisplayName("ログに入力した文字を残す"), Description("確定した文字列・打った英字・読み・直した語をログに残します (不具合を調べるとき用)。OFF なら文字数だけを残します。OS が「秘匿入力」(パスワード欄など) と知らせている欄では入力を扱わないので残りません (アプリが知らせていない欄は対象外です)。")]
    public bool LogTypedText { get; set; }

    public static List<AppRule> DefaultAppRules() =>
    [
        // キー入力が別のマシン/VM に届くアプリ。保留すると相手側の IME 状態と食い違う。
        new() { Process = "mstsc.exe", Enabled = false },
        new() { Process = "msrdc.exe", Enabled = false },
        new() { Process = "vmconnect.exe", Enabled = false },
        new() { Process = "VirtualBoxVM.exe", Enabled = false },
        new() { Process = "vmware-vmx.exe", Enabled = false },
        new() { Process = "vmware.exe", Enabled = false },
        .. CodeApps.Select(process => new AppRule { Process = process, Enabled = true, Profile = AppProfile.Code }),
    ];

    /// <summary>既定で「コード」として扱うアプリ (コードエディター・IDE・ターミナル)。</summary>
    public static readonly string[] CodeApps =
    [
        "Code.exe", "Code - Insiders.exe", "Cursor.exe", "Windsurf.exe", "zed.exe", "devenv.exe",
        "idea64.exe", "pycharm64.exe", "webstorm64.exe", "rider64.exe", "clion64.exe", "goland64.exe",
        "phpstorm64.exe", "rubymine64.exe", "datagrip64.exe", "studio64.exe", "sublime_text.exe", "notepad++.exe",
        "WindowsTerminal.exe", "cmd.exe", "powershell.exe", "pwsh.exe", "wezterm-gui.exe", "alacritty.exe", "mintty.exe",
        // アプリの中にスクリプトエディターがある 3DCG ソフト (Maya の Script Editor)
        "maya.exe",
    ];

    public bool IsAppEnabled(string? processName) => FindRule(processName)?.Enabled ?? true;

    /// <summary>アプリ別設定にこのアプリの行があるか (Mac で、行が無いアプリだけ既定の「コード」の一覧に当てるために使う)。</summary>
    public bool HasAppRule(string? processName) => FindRule(processName) is not null;

    /// <summary>
    /// ゲームとして Meltype を止めるか: アプリ別設定の種類が「ゲーム」か、アプリ別設定が無く、ゲームのフォルダーにあるアプリ (looksLikeGame) で「ゲームでは止める」が ON。
    /// </summary>
    public bool IsGame(string? processName, bool looksLikeGame) =>
        ProfileFor(processName) == AppProfile.Game || (StopInGames && looksLikeGame && FindRule(processName) is null);

    /// <summary>アプリの種類 (アプリ別設定に無ければ一般)。独自の種類なら、その元にした種類。</summary>
    public AppProfile ProfileFor(string? processName) =>
        KindFor(processName)?.Base ?? FindRule(processName)?.Profile ?? AppProfile.General;

    /// <summary>アプリに割り当てた独自の種類 (無ければ null)。</summary>
    public AppKind? KindFor(string? processName) =>
        FindRule(processName)?.Kind is { Length: > 0 } name ? AppKinds.FirstOrDefault(k => k is not null && k.Name == name) : null;

    /// <summary>アプリの独自の種類で変えた項目 (判定の強さ・ライブ変換) を反映した設定。変えていなければ自分自身。</summary>
    public Settings ForApp(string? processName)
    {
        if (KindFor(processName) is not { } kind || (kind.DetectionLevel is null && kind.LiveConversion is null)) return this;
        var copy = Clone();
        if (kind.DetectionLevel is { } level) copy.DetectionLevel = level;
        if (kind.LiveConversion is { } live) copy.LiveConversion = live;
        return copy;
    }

    private AppRule? FindRule(string? processName)
    {
        if (string.IsNullOrEmpty(processName)) return null;
        foreach (var rule in AppRules)
        {
            // 手で書き換えた config.json の null の要素は飛ばす (Normalize の前の Migrate からも呼ばれる)
            if (rule is null) continue;
            if (string.Equals(rule.Process, processName, StringComparison.OrdinalIgnoreCase)) return rule;
        }
        return null;
    }

    public Settings Clone()
    {
        var copy = (Settings)MemberwiseClone();
        copy.AppRules = AppRules.Select(r => new AppRule { Process = r.Process, Enabled = r.Enabled, Profile = r.Profile, Kind = r.Kind }).ToList();
        copy.AppKinds = AppKinds.Select(k => k.Clone()).ToList();
        copy.Profiles = (Profiles ?? []).Select(p => p.Clone()).ToList();
        return copy;
    }

    /// <summary>手で編集された config.json の極端な値を安全な範囲に収める。</summary>
    public Settings Normalize()
    {
        JapaneseThreshold = Math.Clamp(JapaneseThreshold, 2, 20);
        MaxPendingKeys = Math.Clamp(MaxPendingKeys, 2, 12);
        IdleFlushMs = Math.Clamp(IdleFlushMs, 100, 3000);
        MaxHoldMs = Math.Clamp(MaxHoldMs, 200, 5000);
        SessionIdleMs = Math.Clamp(SessionIdleMs, 300, 60000);
        FeedbackWindowMs = Math.Clamp(FeedbackWindowMs, 500, 30000);
        ImeTimeoutMs = Math.Clamp(ImeTimeoutMs, 50, 2000);
        PredictionMinLength = Math.Clamp(PredictionMinLength, 1, 5);
        DictionarySuggestThreshold = Math.Clamp(DictionarySuggestThreshold, 2, 10);
        AppRules ??= [];
        AppKinds ??= [];
        AppRules.RemoveAll(r => r is null || string.IsNullOrWhiteSpace(r.Process));
        // null の要素があると、アプリ別の種類 (KindFor) を引くたびに例外になる
        AppKinds.RemoveAll(k => k is null);
        // プロファイル: 名前の無いもの・同じ名前のものは除き、使っているプロファイルは必ず一覧にある
        Profiles ??= [];
        Profiles.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.Name));
        Profiles = Profiles.GroupBy(p => p.Name.Trim()).Select(g => { var p = g.First(); p.Name = g.Key; return p; }).ToList();
        if (string.IsNullOrWhiteSpace(ActiveProfile)) ActiveProfile = Profiles.FirstOrDefault()?.Name ?? DefaultProfileName;
        ActiveProfile = ActiveProfile.Trim();
        if (Profiles.All(p => p.Name != ActiveProfile)) Profiles.Insert(0, new SettingsProfile { Name = ActiveProfile });
        foreach (var rule in AppRules) rule.Process = rule.Process.Trim();
        return this;
    }

    /// <summary>古い既定値のままの項目だけを新しい既定値に更新する (ユーザーが変えた値は触らない)。</summary>
    internal bool Migrate()
    {
        if (SettingsVersion >= CurrentVersion) return false;
        if (SettingsVersion < 2)
        {
            // v1 の 400ms / 1200ms では、ゆっくり打つと判定前に保留が切れて日本語を見逃していた。
            if (IdleFlushMs == 400) IdleFlushMs = 700;
            if (MaxHoldMs == 1200) MaxHoldMs = 2500;
        }
        // v3: Meltype キーボード (変換ボックス) を追加。v2 以前の config.json には Mode が無いので、
        // 読み込み時に初期値 (Keyboard) になる。
        if (SettingsVersion < 4)
        {
            // v4: アプリの種類 (コード) を追加。コードエディター・ターミナルを「コード」にする (ユーザーが OFF にしたものはそのまま)。
            foreach (var process in CodeApps)
            {
                var rule = FindRule(process);
                if (rule is null) AppRules.Add(new AppRule { Process = process, Enabled = true, Profile = AppProfile.Code });
                else rule.Profile = AppProfile.Code;
            }
        }
        if (SettingsVersion < 5)
        {
            // v5: 既定の「コード」のアプリに Maya (Script Editor) を追加。ユーザーが自分で入れていれば、そのまま。
            if (FindRule("maya.exe") is null) AppRules.Add(new AppRule { Process = "maya.exe", Enabled = true, Profile = AppProfile.Code });
        }
        SettingsVersion = CurrentVersion;
        return true;
    }

    /// <summary>
    /// 設定を読んで書き換えるために読む。<see cref="Load"/> と違い、読めないとき (大きすぎる・壊れている) は null を返す
    /// (既定値で上書きして、元の設定を失わないため)。ファイルが無ければ既定値。
    /// </summary>
    internal static Settings? LoadForUpdate(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Settings();
            if (SafeFile.ReadAllText(path) is not { } json) return null;
            // Load と同じく、1 項目の型違いはその項目だけ既定にして読む (書き換えられないままにしない。Q20 の査読 F4-1)。
            // JSON 全体が読めないときは今までどおり null (既定値で上書きして元の設定を失わない)。
            var settings = Parse(json);
            if (!json.Contains(nameof(SettingsVersion))) settings.SettingsVersion = 1;
            settings.Migrate();
            return settings.Normalize();
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Warn($"config.json を読めないので書き換えません: {ex.Message}");
            return null;
        }
    }

    public static Settings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Settings();
            // 大きすぎる設定ファイルは読まず既定値で動く (元のファイルは触らない)。
            if (SafeFile.ReadAllText(path) is not { } json) return new Settings();
            var settings = Parse(json);
            if (!json.Contains(nameof(SettingsVersion))) settings.SettingsVersion = 1;
            if (settings.Migrate())
            {
                // 古い版の設定を新しい形で保存し直す。Mac では IME と「Meltype 辞書」の画面 (別のプロセス) が同じ config.json を書くので、
                // 読んだ内容をそのまま書き戻さず、ロックの中で読み直してから書く (相手の変更を古い内容で上書きして消さないため)。
                try
                {
                    using (FileLock.Acquire(path))
                    {
                        if (LoadForUpdate(path) is { } fresh)
                        {
                            fresh.Save(path);
                            return fresh;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // ロックを取れない・保存できない (権限など) ときも、設定は読めている。今回は保存し直さず (次の起動でやり直す)、
                    // 読んだ値で動く。壊れたファイルとして退避しない (FileLockTimeoutException も IOException の一種)。
                    Diagnostics.Log.Warn($"config.json の移行後の保存を見送りました: {ex.Message}");
                }
            }
            return settings.Normalize();
        }
        catch (Exception ex)
        {
            // 壊れた設定で起動不能にしない。元ファイルは退避して既定値で動く。
            try { File.Copy(path, path + ".broken", overwrite: true); } catch { }
            Diagnostics.Log.Warn($"config.json を読み込めなかったため既定値を使います: {ex.Message}");
            return new Settings();
        }
    }

    /// <summary>config.json と同じ形式の文字列 (変更があったかを比べるのに使う)。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, SettingsJsonContext.Default.Settings);

    /// <summary>
    /// config.json の文字列から設定を読む (<see cref="Load"/> 用)。まず全体を一度に読み、読めなければ項目ごとに読み直して、
    /// 型の違う項目 (文字列の整数 "2"・無い列挙名 "Z" など) はその項目だけ既定値に戻す (ほかの項目は保つ。警告をログに残す)。
    /// JSON 全体が読めない (構文の誤り・空のファイル) ときは例外 (呼び出し側が .broken に退避して既定値にする)。
    /// <see cref="ImportProfile"/> と同じく、既定の設定の JsonObject に知っている項目だけを重ねる (ソース生成の SettingsJsonContext だけを使う。NativeAOT 用)。
    /// </summary>
    private static Settings Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, SettingsJsonContext.Default.Settings) ?? new Settings();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or NotSupportedException)
        {
            // 1 項目の型違いか、JSON 全体が壊れているかは、下で項目ごとに読んで分ける
        }
        // 構文が壊れていれば、ここで JsonException
        if (JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) is not JsonObject raw)
        {
            throw new JsonException("config.json の中身がオブジェクト ({ ... }) ではありません");
        }
        var merged = JsonSerializer.SerializeToNode(new Settings(), SettingsJsonContext.Default.Settings)!.AsObject();
        foreach (var (key, value) in raw)
        {
            // 知らない項目は無視 (全体を一度に読むときと同じ)
            if (!merged.ContainsKey(key)) continue;
            var previous = merged[key]?.DeepClone();
            merged[key] = value?.DeepClone();
            try
            {
                merged.Deserialize(SettingsJsonContext.Default.Settings);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or NotSupportedException)
            {
                merged[key] = previous;
                Diagnostics.Log.Warn($"config.json の {key} を読めないので、この項目だけ既定値にします: {ex.Message}");
            }
        }
        return merged.Deserialize(SettingsJsonContext.Default.Settings) ?? new Settings();
    }

    public void Save(string path)
    {
        SafeFile.WriteAllText(path, JsonSerializer.Serialize(this, SettingsJsonContext.Default.Settings));
    }
}
