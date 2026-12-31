using System.Globalization;

namespace Porta.Models;

/// <summary>How serious a National Weather Service alert is, most serious first. Statements show only on the card.</summary>
public enum AlertLevel { Warning, Watch, Advisory, Statement }

/// <summary>One active alert. Ends is when the event is over (not always given); Expires is only when the message runs out.</summary>
public sealed record WeatherAlert(string Event, AlertLevel Level, int Severity, DateTimeOffset? Ends, DateTimeOffset? Expires);

/// <summary>What is known about alerts: the last answer, when it was read (null: never), and when Porta last asked.</summary>
/// <param name="FailingSince">The first failure in a row, on the clock that only runs while the PC is awake and online.</param>
/// <param name="FailingFor">From that failure to the latest one, on the same clock: time asleep or offline doesn't count.</param>
public sealed record AlertCheck(IReadOnlyList<WeatherAlert> Alerts, DateTime? ReadAt, DateTime TriedAt, TimeSpan FailingSince = default, TimeSpan FailingFor = default)
{
    public bool Failed => ReadAt != TriedAt;
}

/// <summary>The row's second line while there is something to say about alerts. Level null: checks keep failing.</summary>
public sealed record AlertLine(AlertLevel? Level, string Text, int More)
{
    /// <summary>What a screen reader says for it.</summary>
    public string Spoken => More == 0 ? Text : $"{Text} and {More} more";
}

/// <summary>What the row and the card say about weather alerts. No Windows calls, so it can be tested.</summary>
public static class AlertText
{
    /// <summary>A filled triangle for warnings, a circle for everything else, both in a 20 x 20 box: the shape says it without the colour.</summary>
    public const string Triangle = "M8.7,2.2 A1.5,1.5 0 0 1 11.3,2.2 L18.8,15.8 A1.5,1.5 0 0 1 17.5,18 H2.5 A1.5,1.5 0 0 1 1.2,15.8 Z M9,7 V12 H11 V7 Z M9,13.5 V15.5 H11 V13.5 Z",
                        Circle = "M1,10 A9,9 0 1 1 19,10 A9,9 0 1 1 1,10 Z M2.8,10 A7.2,7.2 0 1 0 17.2,10 A7.2,7.2 0 1 0 2.8,10 Z M9,9 V14.5 H11 V9 Z M9,5.5 V7.5 H11 V5.5 Z";

    /// <summary>Text colours (0xRRGGBB): red for warnings, a calm gold for watches and advisories.</summary>
    public const int WarningDark = 0xFFA3A3, WarningLight = 0xA91B16, CalmDark = 0xE3CB92, CalmLight = 0x6B4F10;

    public const string Unknown = "Couldn’t check for warnings";

    private static readonly string[] Severities = ["Extreme", "Severe", "Moderate", "Minor"];

    /// <summary>0 for Extreme to 3 for Minor, 4 for anything else.</summary>
    public static int SeverityFor(string? severity) => Array.IndexOf(Severities, severity) is >= 0 and var i ? i : 4;

    /// <summary>From the alert's official name. A severe statement counts as an advisory, so it isn't left to the card alone.</summary>
    public static AlertLevel LevelFor(string name, int severity)
    {
        bool has(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (has("Warning") || has("Emergency") || has("Evacuation")) return AlertLevel.Warning;
        if (has("Watch")) return AlertLevel.Watch;
        if (has("Statement") || has("Outlook") || has("Forecast")) return severity <= 1 ? AlertLevel.Advisory : AlertLevel.Statement;
        return AlertLevel.Advisory;
    }

    /// <summary>The alerts that haven't ended, most serious first, each once.</summary>
    public static IReadOnlyList<WeatherAlert> Active(AlertCheck check, DateTime utcNow) =>
        check.Alerts.Where(a => (a.Ends ?? a.Expires) is { } end ? end.UtcDateTime > utcNow : check.ReadAt is { } read && utcNow - read < TimeSpan.FromHours(6))
            .OrderBy(a => a.Level).ThenBy(a => a.Severity).ThenBy(a => a.Ends ?? DateTimeOffset.MaxValue)
            .DistinctBy(a => (a.Event, a.Ends)).ToArray();

    /// <summary>How long checks must have kept failing before the row says so. The card says it at the first failure.</summary>
    public static readonly TimeSpan RowSaysFailedAfter = TimeSpan.FromHours(1);

    /// <summary>The row's second line, or null for the usual one: the most serious alert, or that checks have kept failing for over an hour.</summary>
    public static AlertLine? Line(AlertCheck? check, DateTime utcNow)
    {
        if (check is null) return null;
        var shown = ForRow(check, utcNow);
        if (shown.Length > 0) return new(shown[0].Level, shown[0].Event, shown.Length - 1);
        return check.Failed && check.FailingFor > RowSaysFailedAfter ? new(null, Unknown, 0) : null;
    }

    /// <summary>The card says that Porta couldn't check, from the first failure on; a known alert says how old it is instead.</summary>
    public static bool CardSaysFailed(AlertCheck check, DateTime utcNow) => check.Failed && ForRow(check, utcNow).Length == 0;

    private static WeatherAlert[] ForRow(AlertCheck check, DateTime utcNow) =>
        Active(check, utcNow).Where(a => a.Level != AlertLevel.Statement).ToArray();

    /// <summary>"Until 5:45 PM today", in the place's time, which the alert's own times carry.</summary>
    public static string Until(WeatherAlert alert, DateTime utcNow, CultureInfo culture)
    {
        if (alert.Ends is not { } ends) return "End time not given";
        var time = ends.Minute == 0 ? ForecastText.Hour(ends.DateTime, culture) : ends.DateTime.ToString("t", culture);
        int days = (ends.Date - new DateTimeOffset(utcNow, TimeSpan.Zero).ToOffset(ends.Offset).Date).Days;
        var day = days switch
        {
            <= 0 => "today",
            1 => "tomorrow",
            < 7 => culture.DateTimeFormat.GetDayName(ends.DayOfWeek),
            _ => ends.DateTime.ToString("M", culture),
        };
        return $"Until {time} {day}";
    }

    /// <summary>The line under an alert's title; after a failed check it says how old the answer is.</summary>
    public static string Detail(WeatherAlert alert, AlertCheck check, DateTime utcNow, CultureInfo culture) =>
        Until(alert, utcNow, culture) + (check.Failed && check.ReadAt is { } read ? $" · last checked {Ago(utcNow - read)}" : "");

    /// <summary>The line under "Couldn't check for warnings".</summary>
    public static string FailedDetail(AlertCheck check, DateTime utcNow) => $"There may be some. Last tried {Ago(utcNow - check.TriedAt)}.";

    private static string Ago(TimeSpan age) => ForecastText.Updated(age)["Updated ".Length..];
}
