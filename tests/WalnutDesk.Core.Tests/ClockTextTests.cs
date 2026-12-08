using System.Globalization;
using WalnutDesk.Components.Panels;
using WalnutDesk.Settings;

namespace WalnutDesk.Core.Tests;

public class ClockTextTests
{
    /// <summary>A culture with the clock written the way the test says, whatever the machine running the test is set to.</summary>
    private static CultureInfo Culture(string shortTime, string am, string pm)
    {
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.DateTimeFormat.ShortTimePattern = shortTime;
        c.DateTimeFormat.AMDesignator = am;
        c.DateTimeFormat.PMDesignator = pm;
        return c;
    }

    private static readonly CultureInfo Twelve = Culture("h:mm tt", "AM", "PM");
    private static readonly CultureInfo TwentyFour = Culture("HH:mm", string.Empty, string.Empty);
    private static readonly CultureInfo Spanish = Culture("H:mm", "a. m.", "p. m.");

    // ------------------------------------------------------------------------------------------------------------------------------- which clock

    [Fact]
    public void The_persons_choice_wins_and_otherwise_the_language_decides()
    {
        Assert.True(ClockText.Uses24Hour(ClockFormat.TwentyFourHour, Twelve));
        Assert.False(ClockText.Uses24Hour(ClockFormat.TwelveHour, TwentyFour));
        Assert.False(ClockText.Uses24Hour(ClockFormat.Auto, Twelve));
        Assert.True(ClockText.Uses24Hour(ClockFormat.Auto, TwentyFour));
        Assert.True(ClockText.Uses24Hour(ClockFormat.Auto, Spanish));
        Assert.True(ClockText.Uses24Hour(ClockFormat.Auto, CultureInfo.InvariantCulture));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- writing a time

    [Fact]
    public void A_24_hour_clock_is_written_with_two_digits_for_each_part()
    {
        var table = new (int H, int M, int S, string Plain, string WithSeconds)[]
        {
            (0, 0, 0, "00:00", "00:00:00"),
            (9, 5, 7, "09:05", "09:05:07"),
            (12, 0, 0, "12:00", "12:00:00"),
            (13, 30, 9, "13:30", "13:30:09"),
            (23, 59, 59, "23:59", "23:59:59"),
        };
        foreach (var (h, m, s, plain, withSeconds) in table)
        {
            var t = new TimeOnly(h, m, s);
            Assert.Equal(plain, ClockText.Format(t, ClockFormat.TwentyFourHour, Twelve));
            Assert.Equal(withSeconds, ClockText.Format(t, ClockFormat.TwentyFourHour, Twelve, seconds: true));
            Assert.Equal(plain, ClockText.Format(t, ClockFormat.Auto, TwentyFour));
        }
    }

    [Fact]
    public void A_12_hour_clock_has_no_hour_nought_and_says_which_half_of_the_day_it_is()
    {
        var table = new (int H, int M, int S, string Plain, string WithSeconds)[]
        {
            (0, 0, 0, "12:00 AM", "12:00:00 AM"),
            (0, 59, 0, "12:59 AM", "12:59:00 AM"),
            (9, 5, 7, "9:05 AM", "9:05:07 AM"),
            (11, 59, 59, "11:59 AM", "11:59:59 AM"),
            (12, 0, 0, "12:00 PM", "12:00:00 PM"),
            (13, 30, 9, "1:30 PM", "1:30:09 PM"),
            (23, 59, 59, "11:59 PM", "11:59:59 PM"),
        };
        foreach (var (h, m, s, plain, withSeconds) in table)
        {
            var t = new TimeOnly(h, m, s);
            Assert.Equal(plain, ClockText.Format(t, ClockFormat.TwelveHour, Twelve));
            Assert.Equal(withSeconds, ClockText.Format(t, ClockFormat.TwelveHour, Twelve, seconds: true));
            Assert.Equal(plain, ClockText.Format(t, ClockFormat.Auto, Twelve));
        }
    }

    [Fact]
    public void A_language_with_its_own_words_for_morning_and_afternoon_gets_them_and_one_without_gets_am_and_pm()
    {
        Assert.Equal("9:05 a. m.", ClockText.Format(new TimeOnly(9, 5), ClockFormat.TwelveHour, Spanish));
        Assert.Equal("9:05 p. m.", ClockText.Format(new TimeOnly(21, 5), ClockFormat.TwelveHour, Spanish));
        Assert.Equal("9:05 am", ClockText.Format(new TimeOnly(9, 5), ClockFormat.TwelveHour, TwentyFour));
        Assert.Equal("9:05 pm", ClockText.Format(new TimeOnly(21, 5), ClockFormat.TwelveHour, TwentyFour));
    }

    [Fact]
    public void A_date_and_time_is_written_by_its_time_of_day()
    {
        Assert.Equal("15:45", ClockText.Format(new DateTime(2026, 11, 18, 15, 45, 30), ClockFormat.TwentyFourHour, Twelve));
        Assert.Equal("3:45:30 PM", ClockText.Format(new DateTime(2026, 11, 18, 15, 45, 30), ClockFormat.TwelveHour, Twelve, seconds: true));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading a time

    [Fact]
    public void The_ways_people_type_a_time_are_all_understood()
    {
        var table = new (string Typed, int H, int M)[]
        {
            ("9", 9, 0), ("09", 9, 0), ("0", 0, 0), ("23", 23, 0),
            ("930", 9, 30), ("0930", 9, 30), ("2130", 21, 30), ("2359", 23, 59), ("000", 0, 0),
            ("9:30", 9, 30), ("09:30", 9, 30), ("9.30", 9, 30), ("21:00", 21, 0), ("0:00", 0, 0), ("23:59", 23, 59),
            ("9pm", 21, 0), ("9 pm", 21, 0), ("9PM", 21, 0), ("9 P.M.", 21, 0), ("9p", 21, 0), ("9a", 9, 0), ("11p", 23, 0), ("1a", 1, 0),
            ("9:30pm", 21, 30), ("9:30 pm", 21, 30), ("9:30 PM", 21, 30), ("9:30 p.m.", 21, 30), ("9.30pm", 21, 30), ("930pm", 21, 30),
            ("12am", 0, 0), ("12pm", 12, 0), ("12:30 am", 0, 30), ("12:30 pm", 12, 30), ("12:59 AM", 0, 59), ("11:59 pm", 23, 59),
            ("  9:30  ", 9, 30), ("\t9:30 pm\n", 21, 30),
        };
        foreach (var (typed, h, m) in table)
        {
            Assert.True(ClockText.TryParse(typed, out var time), $"\"{typed}\" should be a time");
            Assert.Equal(new TimeOnly(h, m), time);
        }
    }

    [Fact]
    public void What_is_not_a_time_is_refused_and_nothing_is_guessed()
    {
        var table = new string?[]
        {
            null, string.Empty, "   ", "\t",
            "24", "24:00", "25:00", "99", "2400", "2460", "9:75", "9:60", "960",
            "9:5", "9:", ":30", "9::30", "9:30:15", "1:2:3",
            "13pm", "13 am", "0pm", "0am", "12:61 pm", "0:30 am",
            "ten", "nine thirty", "9h30", "9:30 xm", "9:30 pmm", "pm", "am", "p.m.",
            "12345", "123456", "-5", "-9:30", "+9:30", "9,30", "9/30",
            "९:३०",                                                  // digits of another script are not read as time (and must not crash)
        };
        foreach (var typed in table)
        {
            Assert.False(ClockText.TryParse(typed, out var time), $"\"{typed}\" should not be a time");
            Assert.Equal(default, time);
        }
    }

    [Fact]
    public void Every_minute_of_the_day_survives_being_written_and_read_back_in_each_style()
    {
        var styles = new (ClockFormat Format, CultureInfo Culture)[]
        {
            (ClockFormat.TwentyFourHour, TwentyFour),
            (ClockFormat.TwelveHour, Twelve),
            (ClockFormat.TwelveHour, Spanish),
            (ClockFormat.TwelveHour, TwentyFour),
        };
        for (var minute = 0; minute < 24 * 60; minute++)
        {
            var time = new TimeOnly(minute / 60, minute % 60);
            foreach (var (format, culture) in styles)
            {
                var written = ClockText.Format(time, format, culture);
                Assert.True(ClockText.TryParse(written, out var back), $"\"{written}\" should be read back");
                Assert.Equal(time, back);
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- how long ago

    [Fact]
    public void How_long_ago_is_said_in_words_a_person_would_use()
    {
        var now = new DateTimeOffset(new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Local));
        var table = new (TimeSpan Ago, string Said)[]
        {
            (TimeSpan.Zero, "just now"),
            (TimeSpan.FromSeconds(59), "just now"),
            (TimeSpan.FromMinutes(-5), "just now"),                  // a clock that is a little ahead is not "in the future"
            (TimeSpan.FromSeconds(60), "1 minute ago"),
            (TimeSpan.FromSeconds(119), "1 minute ago"),
            (TimeSpan.FromMinutes(2), "2 minutes ago"),
            (TimeSpan.FromMinutes(59), "59 minutes ago"),
            (TimeSpan.FromMinutes(60), "1 hour ago"),
            (TimeSpan.FromMinutes(119), "1 hour ago"),
            (TimeSpan.FromHours(3), "3 hours ago"),
            (TimeSpan.FromHours(15), "15 hours ago"),                // 00:00 the same day
            (TimeSpan.FromHours(15) + TimeSpan.FromMinutes(1), "yesterday"),
            (TimeSpan.FromHours(20), "yesterday"),
            (TimeSpan.FromHours(36), "yesterday"),
            (TimeSpan.FromDays(2), "2 days ago"),
            (TimeSpan.FromDays(6), "6 days ago"),
            (TimeSpan.FromDays(7), "11 Nov 2026"),
            (TimeSpan.FromDays(40), "9 Oct 2026"),
        };
        foreach (var (ago, said) in table)
            Assert.Equal(said, ClockText.Ago(now - ago, now, CultureInfo.InvariantCulture));
    }
}
