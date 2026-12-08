using System.Globalization;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>Writing times for people and reading what people type: "9", "9:30", "930", "9.30", "9:30 pm", "9pm" and "21:00" all mean something.</summary>
public static class ClockText
{
    /// <summary>Whether times are written on a 24-hour clock: as the person chose, or, when they left it to Windows, as their language does.</summary>
    public static bool Uses24Hour(ClockFormat format, CultureInfo culture) => format switch
    {
        ClockFormat.TwentyFourHour => true,
        ClockFormat.TwelveHour => false,
        _ => !culture.DateTimeFormat.ShortTimePattern.Contains('h'),
    };

    public static string Format(TimeOnly time, ClockFormat format, CultureInfo culture, bool seconds = false)
    {
        var tail = seconds ? ":" + time.Second.ToString("00", CultureInfo.InvariantCulture) : string.Empty;
        if (Uses24Hour(format, culture)) return time.Hour.ToString("00", CultureInfo.InvariantCulture) + ":" + time.Minute.ToString("00", CultureInfo.InvariantCulture) + tail;
        var hour = time.Hour % 12;
        if (hour == 0) hour = 12;
        var designator = time.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator;
        if (designator.Length == 0) designator = time.Hour < 12 ? "am" : "pm";
        return hour.ToString(CultureInfo.InvariantCulture) + ":" + time.Minute.ToString("00", CultureInfo.InvariantCulture) + tail + " " + designator;
    }

    public static string Format(DateTime time, ClockFormat format, CultureInfo culture, bool seconds = false) => Format(TimeOnly.FromDateTime(time), format, culture, seconds);

    /// <summary>Reads a time of day. False (and nothing guessed) when it does not make sense: "25:00", "9:75", "ten".</summary>
    public static bool TryParse(string? text, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().ToLowerInvariant().Replace(" ", string.Empty);
        bool? pm = null;
        foreach (var (suffix, isPm) in new[] { ("a.m.", false), ("p.m.", true), ("am", false), ("pm", true), ("a", false), ("p", true) })
            if (s.EndsWith(suffix, StringComparison.Ordinal))
            {
                s = s[..^suffix.Length];
                pm = isPm;
                break;
            }
        s = s.Replace('.', ':');
        if (s.Length == 0 || s.Any(c => c is not (>= '0' and <= '9' or ':'))) return false;

        int hour, minute;
        var colon = s.IndexOf(':');
        if (colon >= 0)
        {
            var parts = s.Split(':');
            if (parts.Length != 2 || parts[0].Length is < 1 or > 2 || parts[1].Length != 2) return false;
            hour = int.Parse(parts[0], CultureInfo.InvariantCulture);
            minute = int.Parse(parts[1], CultureInfo.InvariantCulture);
        }
        else
        {
            switch (s.Length)
            {
                case 1 or 2: hour = int.Parse(s, CultureInfo.InvariantCulture); minute = 0; break;
                case 3: hour = int.Parse(s[..1], CultureInfo.InvariantCulture); minute = int.Parse(s[1..], CultureInfo.InvariantCulture); break;
                case 4: hour = int.Parse(s[..2], CultureInfo.InvariantCulture); minute = int.Parse(s[2..], CultureInfo.InvariantCulture); break;
                default: return false;
            }
        }
        if (pm is { } afternoon)
        {
            if (hour is < 1 or > 12) return false;
            hour = hour % 12 + (afternoon ? 12 : 0);
        }
        if (hour > 23 || minute > 59) return false;
        time = new TimeOnly(hour, minute);
        return true;
    }

    /// <summary>"1 minute ago", "3 hours ago", "yesterday", or the date: how long since something happened, in words.</summary>
    public static string Ago(DateTimeOffset then, DateTimeOffset now, CultureInfo culture)
    {
        var span = now - then;
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        if (span < TimeSpan.FromMinutes(1)) return "just now";
        if (span < TimeSpan.FromHours(1)) { var m = (int)span.TotalMinutes; return m == 1 ? "1 minute ago" : m + " minutes ago"; }
        if (span < TimeSpan.FromHours(24) && then.LocalDateTime.Date == now.LocalDateTime.Date) { var h = (int)span.TotalHours; return h == 1 ? "1 hour ago" : h + " hours ago"; }
        var days = (now.LocalDateTime.Date - then.LocalDateTime.Date).Days;
        if (days == 1) return "yesterday";
        if (days < 7) return days + " days ago";
        return then.LocalDateTime.ToString("d MMM yyyy", culture);
    }
}
