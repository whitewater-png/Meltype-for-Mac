// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro
// Copyright (C) 2026 Meltype Contributors (日付の言い方・UUID・時刻・色・LaTeX 記号の決まりは、本家 meltype/Meltype の src/Meltype.Core/Conversion/Utility を Mac 版に合わせて直したもの)

using System.Globalization;
using System.Text.RegularExpressions;

namespace Meltype.Composition;

/// <summary>
/// 打った形から作る候補 (要件 170): 関数の形 (uuid()・hex(dadada)・unix())、LaTeX の記号 (\alpha)、時間の幅 (14:35-15:10)、日付 (12/8・261208) と、
/// 日付の言い方の読み (3にちご・らいしゅうのきんようび・こんげつまつ・ろくよう)。
/// どれも変換したときだけ出し、Enter で確定する文字は変えない。計算は端末の中だけで、通信はしない。
/// </summary>
internal static partial class UtilityCandidates
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] WeekDays = ["日", "月", "火", "水", "木", "金", "土"];

    // ---- 打った英数字の形 ----

    [GeneratedRegex(@"^(?<name>[A-Za-z]+)\((?<args>[^()]*)\)$")]
    private static partial Regex FunctionForm();

    [GeneratedRegex("^(?<h1>[0-9]{1,2}):(?<m1>[0-9]{2})[-~](?<h2>[0-9]{1,2}):(?<m2>[0-9]{2})$")]
    private static partial Regex ClockRange();

    [GeneratedRegex("^(?<m>[0-9]{1,2})/(?<d>[0-9]{1,2})$")]
    private static partial Regex SlashDate();

    [GeneratedRegex("^(?<y>[0-9]{2})(?<m>[0-9]{2})(?<d>[0-9]{2})$")]
    private static partial Regex CompactDate();

    /// <summary>打った文字 raw の全体から作る候補。打ったままの文字も必ず入れる。対象でなければ null。</summary>
    public static List<string>? Typed(string raw, DateTime now)
    {
        if (raw.Length is < 3 or > 80) return null;
        if (LatexSymbols.TryGetValue(raw, out var symbols)) return [.. symbols, raw];
        if (FunctionForm().Match(raw) is { Success: true } function)
            return Function(function.Groups["name"].Value.ToLowerInvariant(), function.Groups["args"].Value.Trim(), now) is { } values ? [.. values, raw] : null;
        if (ClockRange().Match(raw) is { Success: true } range) return Duration(raw, range) is { } spans ? [.. spans, CompositionText.ToFullWidth(raw)] : null;
        // 日付は、分数・品番などのただの数字かもしれないので、打ったままを 1 番目にする
        if (SlashDate().Match(raw) is { Success: true } slash) return Dates(Number(slash, "m"), Number(slash, "d"), now) is { } dates ? [raw, .. dates.Where(d => d != raw), CompositionText.ToFullWidth(raw)] : null;
        if (CompactDate().Match(raw) is { Success: true } compact && TryDate(2000 + Number(compact, "y"), Number(compact, "m"), Number(compact, "d")) is { } date)
            return [raw, .. FullDates(date)];
        return null;
    }

    private static int Number(Match match, string group) => int.Parse(match.Groups[group].Value.Select(c => c is >= '０' and <= '９' ? (char)(c - '０' + '0') : c).ToArray(), Invariant);

    /// <summary>時間の幅 (14:35-15:10 → (35分))。日をまたぐ 23:30-0:15 は 45 分。同じ時刻・ありえない時刻は null。</summary>
    private static List<string>? Duration(string raw, Match match)
    {
        int h1 = Number(match, "h1"), m1 = Number(match, "m1"), h2 = Number(match, "h2"), m2 = Number(match, "m2");
        if (h1 > 24 || h2 > 24 || m1 > 59 || m2 > 59 || h1 == 24 && m1 > 0 || h2 == 24 && m2 > 0) return null;
        var minutes = h2 * 60 + m2 - h1 * 60 - m1;
        if (minutes < 0) minutes += 24 * 60;
        if (minutes == 0) return null;
        var text = (minutes / 60, minutes % 60) switch
        {
            (0, var m) => $"{m}分",
            (var h, 0) => $"{h}時間",
            var (h, m) => $"{h}時間{m}分",
        };
        return [raw, $"{raw} ({text})", $"({text})", text];
    }

    // ---- 関数の形 ----

    private static List<string>? Function(string name, string args, DateTime now) => name switch
    {
        "uuid" or "guid" => Uuid(args.ToLowerInvariant(), now),
        "unix" or "epoch" or "iso" => Timestamp(name, args, now),
        "hex" => HexColor(args) is var (r, g, b) ? Colors(r, g, b) : null,
        "rgb" => RgbColor(args) is var (r, g, b) ? Colors(r, g, b) : null,
        "hsl" => HslColor(args) is var (r, g, b) ? Colors(r, g, b) : null,
        _ => null,
    };

    private static List<string>? Uuid(string mode, DateTime now)
    {
        if (mode is not ("" or "v4" or "v7")) return null;
        var v4 = Guid.NewGuid().ToString("D");
        var v7 = Guid.CreateVersion7(new DateTimeOffset(now)).ToString("D");
        var (first, second) = mode == "v7" ? (v7, v4) : (v4, v7);
        return [first, second, first.ToUpperInvariant(), first.Replace("-", "", StringComparison.Ordinal)];
    }

    private static readonly string[] ZonedFormats = ["yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"];

    /// <summary>UNIX 時刻と ISO 8601。引数なしは今。数 (10 桁までは秒、13 桁までは ms) は日時に、日付・日時は UNIX 時刻にする。</summary>
    private static List<string>? Timestamp(string name, string args, DateTime now)
    {
        // 0001-01-01 のような端の日付は、時差を足し引きすると範囲を外れる
        try { return TimestampCore(name, args, now); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static List<string>? TimestampCore(string name, string args, DateTime now)
    {
        DateTimeOffset time;
        var numeric = false;
        if (args.Length == 0) time = new DateTimeOffset(now);
        else if (DateTime.TryParseExact(args, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out var day)) time = new DateTimeOffset(day);
        else if (DateTimeOffset.TryParseExact(args, ZonedFormats, Invariant, DateTimeStyles.AssumeLocal, out var zoned)) time = zoned;
        else if (args.Length <= 13 && long.TryParse(args, NumberStyles.None, Invariant, out var value))
        {
            time = args.Length <= 10 ? DateTimeOffset.FromUnixTimeSeconds(value) : DateTimeOffset.FromUnixTimeMilliseconds(value);
            numeric = true;
        }
        else return null;
        var local = time.ToLocalTime();
        string[] unix = [time.ToUnixTimeSeconds().ToString(Invariant), time.ToUnixTimeMilliseconds().ToString(Invariant)];
        string[] iso = [local.ToString("yyyy-MM-dd'T'HH:mm:sszzz", Invariant), time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Invariant), local.ToString("yyyy-MM-dd HH:mm:ss", Invariant)];
        return numeric || name == "iso" ? [.. iso, .. unix] : [.. unix, .. iso];
    }

    [GeneratedRegex("^#?(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexArgs();

    [GeneratedRegex(@"^([0-9]{1,3})\s*,\s*([0-9]{1,3})\s*,\s*([0-9]{1,3})$")]
    private static partial Regex RgbArgs();

    [GeneratedRegex(@"^([0-9]{1,3})\s*,\s*([0-9]{1,3})%\s*,\s*([0-9]{1,3})%$")]
    private static partial Regex HslArgs();

    private static (byte R, byte G, byte B)? HexColor(string args)
    {
        if (!HexArgs().IsMatch(args)) return null;
        var hex = args.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
        var value = int.Parse(hex, NumberStyles.HexNumber, Invariant);
        return ((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    private static (byte R, byte G, byte B)? RgbColor(string args)
    {
        if (RgbArgs().Match(args) is not { Success: true } match) return null;
        var v = Enumerable.Range(1, 3).Select(i => int.Parse(match.Groups[i].Value, Invariant)).ToArray();
        return v.Any(x => x > 255) ? null : ((byte)v[0], (byte)v[1], (byte)v[2]);
    }

    private static (byte R, byte G, byte B)? HslColor(string args)
    {
        if (HslArgs().Match(args) is not { Success: true } match) return null;
        var v = Enumerable.Range(1, 3).Select(i => int.Parse(match.Groups[i].Value, Invariant)).ToArray();
        return v[0] > 360 || v[1] > 100 || v[2] > 100 ? null : HslToRgb(v[0], v[1], v[2]);
    }

    private static List<string> Colors(byte r, byte g, byte b)
    {
        var (h, s, l) = RgbToHsl(r, g, b);
        return [$"#{r:x2}{g:x2}{b:x2}", $"#{r:X2}{g:X2}{b:X2}", $"rgb({r}, {g}, {b})", $"hsl({h}, {s}%, {l}%)"];
    }

    private static (int H, int S, int L) RgbToHsl(byte rByte, byte gByte, byte bByte)
    {
        var r = rByte / 255.0;
        var g = gByte / 255.0;
        var b = bByte / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        var l = (max + min) / 2.0;

        if (d == 0)
            return (0, 0, (int)Math.Round(l * 100.0, MidpointRounding.AwayFromZero));

        var s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h;
        if (max == r)
            h = ((g - b) / d + (g < b ? 6.0 : 0.0)) * 60.0;
        else if (max == g)
            h = ((b - r) / d + 2.0) * 60.0;
        else
            h = ((r - g) / d + 4.0) * 60.0;

        var hInt = ((int)Math.Round(h, MidpointRounding.AwayFromZero) % 360 + 360) % 360;
        var sInt = (int)Math.Round(s * 100.0, MidpointRounding.AwayFromZero);
        var lInt = (int)Math.Round(l * 100.0, MidpointRounding.AwayFromZero);
        return (hInt, sInt, lInt);
    }

    private static (byte R, byte G, byte B) HslToRgb(double hDeg, double sPct, double lPct)
    {
        var h = ((hDeg % 360.0) + 360.0) % 360.0 / 360.0;
        var s = sPct / 100.0;
        var l = lPct / 100.0;

        if (s == 0)
        {
            var gray = (byte)Math.Round(l * 255.0, MidpointRounding.AwayFromZero);
            return (gray, gray, gray);
        }

        var q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
        var p = 2.0 * l - q;
        var r = (byte)Math.Round(HueToRgb(p, q, h + 1.0 / 3.0) * 255.0, MidpointRounding.AwayFromZero);
        var g = (byte)Math.Round(HueToRgb(p, q, h) * 255.0, MidpointRounding.AwayFromZero);
        var b = (byte)Math.Round(HueToRgb(p, q, h - 1.0 / 3.0) * 255.0, MidpointRounding.AwayFromZero);
        return (r, g, b);
    }

    private static double HueToRgb(double p, double q, double t)
    {
        if (t < 0) t += 1.0;
        if (t > 1) t -= 1.0;
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
        if (t < 1.0 / 2.0) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
        return p;
    }

    // ---- 日付の言い方の読み ----

    [GeneratedRegex("^(?<n>[0-9０-９]{1,3})(?<unit>にち|しゅうかん|かげつ|ねん)(?<way>ご|まえ)$")]
    private static partial Regex OffsetReading();

    [GeneratedRegex("^(?<week>せんしゅう|こんしゅう|らいしゅう|さらいしゅう)の(?<day>げつ|か|すい|もく|きん|ど|にち)ようび$")]
    private static partial Regex WeekdayReading();

    [GeneratedRegex("^(?<m>[0-9０-９]{1,2})がつ(?<d>[0-9０-９]{1,2})にち$")]
    private static partial Regex MonthDayReading();

    private static readonly string[] DaysFromMonday = ["げつ", "か", "すい", "もく", "きん", "ど", "にち"];

    /// <summary>
    /// 日付の言い方の読みか。変換エンジンが文節に分けても (3にち|ご)、1 つの文節にして日付の候補を付けるために使う。
    /// きょう・あした などは、今までの候補 (CompositionController.TimeCandidates) のまま。
    /// </summary>
    public static bool IsDateReading(string reading, DateTime now) => reading.Length is >= 4 and <= 14 && FromReading(reading, now) is not null;

    /// <summary>日付の言い方の読みから作る候補。変換エンジンの答え (3日後) の後ろに足す。対象でなければ null。</summary>
    public static IReadOnlyList<string>? FromReading(string reading, DateTime now)
    {
        if (reading is "ろくよう" or "きょうのろくよう") return Rokuyo(now) is { } rokuyo ? [rokuyo] : null;
        if (MonthDayReading().Match(reading) is { Success: true } monthDay) return Dates(Number(monthDay, "m"), Number(monthDay, "d"), now);
        return Relative(reading, now.Date) is { } date ? FullDates(date) : null;
    }

    private static DateTime? Relative(string reading, DateTime today)
    {
        try
        {
            if (WeekdayReading().Match(reading) is { Success: true } weekday)
            {
                // 週は月曜日から始まる
                var week = weekday.Groups["week"].Value switch { "せんしゅう" => -1, "らいしゅう" => 1, "さらいしゅう" => 2, _ => 0 };
                return today.AddDays(week * 7 + Array.IndexOf(DaysFromMonday, weekday.Groups["day"].Value) - ((int)today.DayOfWeek + 6) % 7);
            }
            if (OffsetReading().Match(reading) is { Success: true } offset)
            {
                var n = Number(offset, "n") * (offset.Groups["way"].Value == "ご" ? 1 : -1);
                return offset.Groups["unit"].Value switch { "ねん" => today.AddYears(n), "かげつ" => today.AddMonths(n), "しゅうかん" => today.AddDays(7 * n), _ => today.AddDays(n) };
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
        return reading switch
        {
            "さきおととい" => today.AddDays(-3),
            "おととい" => today.AddDays(-2),
            "しあさって" => today.AddDays(3),
            "せんげつまつ" => MonthEnd(today.AddMonths(-1)),
            "こんげつまつ" => MonthEnd(today),
            "らいげつまつ" => MonthEnd(today.AddMonths(1)),
            _ => null,
        };
    }

    private static DateTime MonthEnd(DateTime date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));

    private static DateTime? TryDate(int year, int month, int day) =>
        month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    private static List<string> FullDates(DateTime d)
    {
        var w = WeekDays[(int)d.DayOfWeek];
        return [$"{d.Month}月{d.Day}日({w})", $"{d.Month}月{d.Day}日", $"{d.Month}/{d.Day}({w})", $"{d.Year}年{d.Month}月{d.Day}日({w})", $"{d.Year}年{d.Month}月{d.Day}日",
            $"{d.Year:D4}/{d.Month:D2}/{d.Day:D2}", $"{d.Year:D4}-{d.Month:D2}-{d.Day:D2}"];
    }

    /// <summary>
    /// 年の無い月日。年は、30 日前より後ろでいちばん近い日にする (予定を書くことが多いので先の日付。過ぎてすぐの日は、その日)。ありえない月日は null。
    /// </summary>
    private static List<string>? Dates(int month, int day, DateTime now)
    {
        // 去年 (1 月に打つ 12/28) から、2/29 のために 4 年先まで
        for (var year = now.Year - 1; year <= now.Year + 4; year++)
        {
            if (TryDate(year, month, day) is not { } date || date < now.Date.AddDays(-30)) continue;
            string[] english = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
            return [$"{month}/{day}({WeekDays[(int)date.DayOfWeek]})", $"{month}/{day}({english[(int)date.DayOfWeek]})", .. FullDates(date).Where(t => !t.StartsWith($"{month}/", StringComparison.Ordinal))];
        }
        return null;
    }

    /// <summary>六曜 (旧暦の月と日の和で決まる)。旧暦が分かる 1960〜2049 年の外は null。</summary>
    internal static string? Rokuyo(DateTime date)
    {
        var calendar = new JapaneseLunisolarCalendar();
        if (date < calendar.MinSupportedDateTime || date > calendar.MaxSupportedDateTime) return null;
        var year = calendar.GetYear(date);
        var month = calendar.GetMonth(date);
        // 閏月は、前の月と同じ月として数える (GetMonth は閏月より後ろを 1 つ多く返す)
        int leap;
        // 改元の年は、旧暦の年と元号が食い違う日 (1989-01-08〜02-05) に例外になる
        try { leap = calendar.GetLeapMonth(year, calendar.GetEra(date)); }
        catch (ArgumentOutOfRangeException) { return null; }
        if (leap > 0 && month >= leap) month--;
        return new[] { "大安", "赤口", "先勝", "友引", "先負", "仏滅" }[(month + calendar.GetDayOfMonth(date)) % 6];
    }

    // ---- LaTeX の記号 ----

    /// <summary>LaTeX の記号コマンド → 記号。Enter・Space では打ったまま確定し、変換 (Shift+Space) したときだけ出す。</summary>
    private static readonly Dictionary<string, string[]> LatexSymbols = new(StringComparer.Ordinal)
    {
        // ギリシャ文字 (小文字)
        [@"\alpha"] = ["α"],
        [@"\beta"] = ["β"],
        [@"\gamma"] = ["γ"],
        [@"\delta"] = ["δ"],
        [@"\epsilon"] = ["ε"],
        [@"\varepsilon"] = ["ε"],
        [@"\zeta"] = ["ζ"],
        [@"\eta"] = ["η"],
        [@"\theta"] = ["θ"],
        [@"\vartheta"] = ["ϑ", "θ"],
        [@"\iota"] = ["ι"],
        [@"\kappa"] = ["κ"],
        [@"\lambda"] = ["λ"],
        [@"\mu"] = ["μ"],
        [@"\nu"] = ["ν"],
        [@"\xi"] = ["ξ"],
        [@"\pi"] = ["π"],
        [@"\rho"] = ["ρ"],
        [@"\sigma"] = ["σ"],
        [@"\tau"] = ["τ"],
        [@"\upsilon"] = ["υ"],
        [@"\phi"] = ["φ"],
        [@"\varphi"] = ["φ"],
        [@"\chi"] = ["χ"],
        [@"\psi"] = ["ψ"],
        [@"\omega"] = ["ω"],

        // ギリシャ文字 (大文字)
        [@"\Gamma"] = ["Γ"],
        [@"\Delta"] = ["Δ"],
        [@"\Theta"] = ["Θ"],
        [@"\Lambda"] = ["Λ"],
        [@"\Xi"] = ["Ξ"],
        [@"\Pi"] = ["Π"],
        [@"\Sigma"] = ["Σ"],
        [@"\Phi"] = ["Φ"],
        [@"\Psi"] = ["Ψ"],
        [@"\Omega"] = ["Ω"],

        // 演算子・関係記号
        [@"\pm"] = ["±"],
        [@"\mp"] = ["∓"],
        [@"\times"] = ["×"],
        [@"\div"] = ["÷"],
        [@"\cdot"] = ["·", "・"],
        [@"\neq"] = ["≠"],
        [@"\ne"] = ["≠"],
        [@"\le"] = ["≤", "≦"],
        [@"\leq"] = ["≤", "≦"],
        [@"\ge"] = ["≥", "≧"],
        [@"\geq"] = ["≥", "≧"],
        [@"\approx"] = ["≈", "≒"],
        [@"\equiv"] = ["≡"],
        [@"\sim"] = ["∼"],
        [@"\propto"] = ["∝"],
        [@"\ll"] = ["≪"],
        [@"\gg"] = ["≫"],

        // 集合・論理・微積・その他
        [@"\in"] = ["∈"],
        [@"\notin"] = ["∉"],
        [@"\ni"] = ["∋"],
        [@"\subset"] = ["⊂"],
        [@"\supset"] = ["⊃"],
        [@"\subseteq"] = ["⊆"],
        [@"\supseteq"] = ["⊇"],
        [@"\cup"] = ["∪"],
        [@"\cap"] = ["∩"],
        [@"\emptyset"] = ["∅"],
        [@"\varnothing"] = ["∅"],
        [@"\forall"] = ["∀"],
        [@"\exists"] = ["∃"],
        [@"\neg"] = ["¬"],
        [@"\land"] = ["∧"],
        [@"\lor"] = ["∨"],
        [@"\sum"] = ["∑"],
        [@"\prod"] = ["∏"],
        [@"\int"] = ["∫"],
        [@"\oint"] = ["∮"],
        [@"\partial"] = ["∂"],
        [@"\nabla"] = ["∇"],
        [@"\infty"] = ["∞"],
        [@"\sqrt"] = ["√"],
        [@"\degree"] = ["°"],
        [@"\therefore"] = ["∴"],
        [@"\because"] = ["∵"],
        [@"\cdots"] = ["⋯"],
        [@"\ldots"] = ["…"],

        // 矢印
        [@"\to"] = ["→"],
        [@"\rightarrow"] = ["→"],
        [@"\leftarrow"] = ["←"],
        [@"\leftrightarrow"] = ["↔"],
        [@"\Rightarrow"] = ["⇒"],
        [@"\Leftarrow"] = ["⇐"],
        [@"\Leftrightarrow"] = ["⇔"],
        [@"\iff"] = ["⇔"],
        [@"\mapsto"] = ["↦"],
    };
}
