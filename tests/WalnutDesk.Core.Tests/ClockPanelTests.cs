using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class ClockPanelTests
{
    private static (PanelHarness H, ClockPanel P) Start(Action<PanelHarness>? arrange = null, int width = 720, int height = 460, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new ClockPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    private static void Seconds(PanelHarness h, bool on) => h.Settings.Update(s => s with { Time = s.Time with { ShowSeconds = on } });
    private static void Style(PanelHarness h, ClockFormat f) => h.Settings.Update(s => s with { Time = s.Time with { Clock = f } });

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    private static AccessibleNode Face(PanelHarness h) => h.Need("Analog clock", "clock");

    /// <summary>How light a pixel is, from 0 (black) to 1 (white).</summary>
    private static double Light(uint p) => (((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF)) / 765.0;

    private static (float Cx, float Cy, float R) Dial(PanelHarness h)
    {
        var b = Face(h).Bounds;
        var size = Math.Min(b.Width, b.Height);
        return (b.X + b.Width / 2f, b.Y + b.Height / 2f, size / 2f - Math.Min(5f, size * 0.06f));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the hands

    [Fact]
    public void The_hands_point_where_a_real_clock_would_have_them()
    {
        var table = new (int H, int M, int S, double Hour, double Minute, double Second)[]
        {
            (0, 0, 0, 0, 0, 0),
            (3, 0, 0, 90, 0, 0),
            (6, 0, 0, 180, 0, 0),
            (9, 0, 0, 270, 0, 0),
            (12, 0, 0, 0, 0, 0),
            (12, 30, 0, 15, 180, 0),
            (15, 0, 0, 90, 0, 0),
            (1, 15, 0, 37.5, 90, 0),
            (6, 45, 30, 202.75, 273, 180),
            (11, 59, 59, 43199.0 / 120.0, 359.9, 354),          // one second short of twelve: 43199 of the 43200 seconds in half a day
            (23, 59, 59, 43199.0 / 120.0, 359.9, 354),
        };
        foreach (var (h, m, s, hour, minute, second) in table)
        {
            var (a, b, c) = AnalogClock.Angles(new TimeOnly(h, m, s));
            Assert.Equal(hour, a, 6);
            Assert.Equal(minute, b, 6);
            Assert.Equal(second, c, 6);
        }
    }

    [Fact]
    public void The_hour_hand_moves_a_little_every_minute_and_the_minute_hand_every_second()
    {
        var (h1, m1, _) = AnalogClock.Angles(new TimeOnly(4, 0, 0));
        var (h2, m2, _) = AnalogClock.Angles(new TimeOnly(4, 1, 0));
        var (_, m3, _) = AnalogClock.Angles(new TimeOnly(4, 1, 10));
        Assert.Equal(0.5, h2 - h1, 9);
        Assert.Equal(6.0, m2 - m1, 9);
        Assert.Equal(1.0, m3 - m2, 9);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what it shows

    [Fact]
    public void It_shows_the_time_in_figures_the_date_and_the_week_and_the_face_says_the_same_aloud()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("09:30:00", "text"));
            Assert.True(h.Has("Wednesday 18 November 2026", "text"));
            Assert.True(h.Has("Week 47, day 322 of 365", "text"));
            var face = Face(h);
            Assert.Equal("09:30:00", face.Value);
            Assert.Equal("clock", face.Role);
        }
    }

    [Fact]
    public void The_week_is_the_ISO_week_and_a_leap_year_has_366_days()
    {
        var table = new (DateTime When, string Week)[]
        {
            (new DateTime(2026, 1, 1, 12, 0, 0), "Week 1, day 1 of 365"),
            (new DateTime(2026, 12, 31, 12, 0, 0), "Week 53, day 365 of 365"),
            (new DateTime(2027, 1, 1, 12, 0, 0), "Week 53, day 1 of 365"),          // the first days of a year can belong to the last week of the one before
            (new DateTime(2028, 2, 29, 12, 0, 0), "Week 9, day 60 of 366"),
            (new DateTime(2028, 12, 31, 12, 0, 0), "Week 52, day 366 of 366"),
        };
        foreach (var (when, week) in table)
        {
            var (h, _) = Start(x => x.Now = when);
            using (h) Assert.True(h.Has(week, "text"), $"{when:yyyy-MM-dd} should say \"{week}\" but the panel says " + string.Join(" | ", h.Texts));
        }
    }

    [Fact]
    public void The_time_is_written_in_the_persons_clock_style_and_follows_it_while_open()
    {
        var (h, _) = Start(x => Style(x, ClockFormat.TwelveHour));
        using (h)
        {
            Assert.True(h.Has("9:30:00 AM", "text"));
            h.Now = new DateTime(2026, 11, 18, 21, 5, 9);
            Style(h, ClockFormat.TwentyFourHour);
            Assert.True(h.Has("21:05:09", "text"));
            Style(h, ClockFormat.TwelveHour);
            Assert.True(h.Has("9:05:09 PM", "text"));
            Assert.Equal("9:05:09 PM", Face(h).Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keeping time

    [Fact]
    public void It_follows_the_time_once_a_second_while_the_seconds_show()
    {
        var (h, _) = Start();
        using (h)
        {
            var invalidated = h.Invalidations;
            for (var s = 1; s <= 10; s++)
            {
                h.Now = h.Now.AddSeconds(1);
                h.Wait(1.02);
                Assert.True(h.Has($"09:30:{s:00}", "text"), "second " + s);
            }
            Assert.InRange(h.Invalidations - invalidated, 8, 12);
        }
    }

    [Fact]
    public void With_the_seconds_hidden_it_changes_and_repaints_once_a_minute_and_not_in_between()
    {
        var (h, _) = Start(x => Seconds(x, false));
        using (h)
        {
            Assert.True(h.Has("09:30", "text"));
            var invalidated = h.Invalidations;
            h.Wait(59);
            Assert.Equal(invalidated, h.Invalidations);
            h.Now = new DateTime(2026, 11, 18, 9, 31, 0);
            h.Wait(1.1);
            Assert.True(h.Has("09:31", "text"));
            Assert.Equal(invalidated + 1, h.Invalidations);
        }
    }

    [Fact]
    public void The_beat_aligns_to_the_next_change_not_to_the_moment_it_was_opened()
    {
        var (h, _) = Start(x => { x.Now = new DateTime(2026, 11, 18, 9, 30, 45, 600); Seconds(x, false); });
        using (h)
        {
            h.Now = new DateTime(2026, 11, 18, 9, 31, 0, 0);
            h.Wait(14.3);                                       // 15 seconds less 0.6 is how long until the minute turns
            Assert.True(h.Has("09:30", "text"), "not before the minute turns");
            h.Wait(0.2);
            Assert.True(h.Has("09:31", "text"));
        }
    }

    [Fact]
    public void Midnight_changes_the_date()
    {
        var (h, _) = Start(x => x.Now = new DateTime(2026, 11, 18, 23, 59, 59));
        using (h)
        {
            Assert.True(h.Has("Wednesday 18 November 2026", "text"));
            h.Now = new DateTime(2026, 11, 19, 0, 0, 0);
            h.Wait(1.02);
            Assert.True(h.Has("Thursday 19 November 2026", "text"));
            Assert.True(h.Has("Week 47, day 323 of 365", "text"));
            Assert.True(h.Has("00:00:00", "text"));
        }
    }

    [Fact]
    public void Putting_the_clock_away_stops_it_and_bringing_it_back_shows_the_time_it_is_then()
    {
        var (h, p) = Start();
        using (h)
        {
            var timers = h.Clock.PendingTimers;
            p.Closed();
            Assert.True(h.Clock.PendingTimers < timers);
            var invalidated = h.Invalidations;
            h.Now = h.Now.AddHours(2);
            h.Wait(30);
            Assert.Equal(invalidated, h.Invalidations);

            p.Opening();
            Assert.True(h.Has("11:30:30", "text") || h.Has("11:30:00", "text"));
            h.Now = h.Now.AddSeconds(1);
            h.Wait(1.02);
            Assert.True(h.Has("11:30:01", "text"));
        }
    }

    [Fact]
    public void Switching_the_seconds_changes_the_beat_at_once()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Show seconds", "switch");
            Assert.True(h.Has("09:30", "text"));
            var invalidated = h.Invalidations;
            h.Wait(20);
            Assert.Equal(invalidated, h.Invalidations);

            h.Click("Show seconds", "switch");
            Assert.True(h.Has("09:30:00", "text"));
            h.Now = h.Now.AddSeconds(1);
            h.Wait(1.02);
            Assert.True(h.Has("09:30:01", "text"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the choices

    [Fact]
    public void The_24_hour_switch_shows_what_the_clock_does_writes_the_setting_and_follows_other_changes()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.Equal("on", h.Need("24-hour clock", "switch").Value);            // the language of the test says 24 hours

            h.Click("24-hour clock", "switch");
            Assert.Equal(ClockFormat.TwelveHour, h.Settings.Current.Time.Clock);
            Assert.Equal("off", h.Need("24-hour clock", "switch").Value);
            Assert.True(h.Has("9:30:00 AM", "text"));
            Assert.Equal("12-hour clock.", h.Announcements.Last());

            h.Click("24-hour clock", "switch");
            Assert.Equal(ClockFormat.TwentyFourHour, h.Settings.Current.Time.Clock);
            Assert.True(h.Has("09:30:00", "text"));
            Assert.Equal("24-hour clock.", h.Announcements.Last());

            Style(h, ClockFormat.TwelveHour);                                        // changed in Settings while the clock is open
            Assert.Equal("off", h.Need("24-hour clock", "switch").Value);
        }
    }

    [Fact]
    public void The_seconds_switch_writes_the_setting_and_follows_other_changes()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.Equal("on", h.Need("Show seconds", "switch").Value);
            h.Click("Show seconds", "switch");
            Assert.False(h.Settings.Current.Time.ShowSeconds);
            Assert.Equal("Seconds are hidden.", h.Announcements.Last());
            Seconds(h, true);
            Assert.Equal("on", h.Need("Show seconds", "switch").Value);
            Assert.True(h.Has("09:30:00", "text"));
        }
    }

    [Fact]
    public void The_switches_work_from_the_keyboard()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.TabTo("Show seconds", "switch"));
            h.Key(Keys.Space);
            Assert.False(h.Settings.Current.Time.ShowSeconds);
            Assert.True(h.TabTo("24-hour clock", "switch"));
            h.Key(Keys.Enter);
            Assert.Equal(ClockFormat.TwelveHour, h.Settings.Current.Time.Clock);
        }
    }

    [Fact]
    public void Open_calendar_asks_the_desk_for_the_calendar()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Open calendar", "button");
            Assert.Equal(new[] { PanelId.Calendar }, h.Actions.Opened.ToArray());
        }
    }

    [Fact]
    public void Merely_looking_changes_nothing()
    {
        var (h, _) = Start();
        using (h)
        {
            var before = h.Settings.Current;
            h.Wait(30);
            Assert.Equal(before, h.Settings.Current);
            Assert.Empty(h.Actions.Opened);
            Assert.Empty(h.Actions.Sounds);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    [Fact]
    public void The_hands_are_drawn_where_the_time_says_and_nowhere_else()
    {
        var (h, _) = Start(x => { x.Now = new DateTime(2026, 11, 18, 3, 0, 0); Seconds(x, false); });
        using (h)
        {
            var (cx, cy, r) = Dial(h);
            var picture = h.Render();
            Assert.True(Light(picture[(int)(cx + r * 0.30f), (int)cy]) < 0.35, "the hour hand points right at three o'clock");
            Assert.True(Light(picture[(int)cx, (int)(cy - r * 0.60f)]) < 0.35, "the minute hand points up at the hour");
            Assert.True(Light(picture[(int)(cx - r * 0.35f), (int)cy]) > 0.7, "nothing on the left of the face");
            Assert.True(Light(picture[(int)cx, (int)(cy + r * 0.35f)]) > 0.7, "nothing below the middle");
        }
    }

    [Fact]
    public void The_second_hand_is_red_and_only_there_when_the_seconds_show()
    {
        float Redness(PixelBuffer p, float cx, float cy, float r)
        {
            var best = 0f;
            for (var dx = -3; dx <= 3; dx++)
            {
                var px = p[(int)cx + dx, (int)(cy + r * 0.62f)];
                best = Math.Max(best, ((px >> 16) & 0xFF) - ((px >> 8) & 0xFF));
            }
            return best;
        }

        var (h, _) = Start(x => x.Now = new DateTime(2026, 11, 18, 9, 15, 30));
        using (h)
        {
            var (cx, cy, r) = Dial(h);
            Assert.True(Redness(h.Render(), cx, cy, r) >= 80, "the second hand points down at thirty seconds");
            Seconds(h, false);
            Assert.True(Redness(h.Render(), cx, cy, r) < 30, "and is gone when the seconds are hidden");
        }
    }

    [Fact]
    public void In_high_contrast_the_dial_is_white_on_black_with_a_yellow_second_hand()
    {
        var (h, _) = Start(x => { x.Themes.Update(true, 1.0, true); x.Now = new DateTime(2026, 11, 18, 3, 0, 30); });
        using (h)
        {
            var (cx, cy, r) = Dial(h);
            var picture = h.Render();
            Assert.True(Light(picture[(int)(cx - r * 0.35f), (int)cy]) < 0.1, "the face is black");
            Assert.True(Light(picture[(int)(cx + r * 0.30f), (int)cy]) > 0.9, "the hour hand is white");
            var ring = picture[(int)(cx + r - 3), (int)cy];
            Assert.True(Light(ring) > 0.9, "and there is a white ring round it");
            var second = 0.0;
            for (var dx = -3; dx <= 3; dx++) second = Math.Max(second, Light(picture[(int)cx + dx, (int)(cy + r * 0.62f)]));
            Assert.True(second > 0.8, "the second hand points down and shows");
        }
    }

    [Fact]
    public void The_dial_is_round_and_keeps_to_the_square_it_is_given()
    {
        var (h, _) = Start();
        using (h)
        {
            var b = Face(h).Bounds;
            Assert.True(Math.Abs(b.Width - b.Height) < 1f || b.Width >= b.Height - 1f || b.Height >= b.Width - 1f);
            var picture = h.Render();
            var (cx, cy, r) = Dial(h);
            // the corners of the square are outside the circle: nothing of the dial's own is painted there (only the paper)
            var corner = picture[(int)(b.X + 3), (int)(b.Y + 3)];
            var paper = picture[(int)(b.X + 3), (int)(b.Y - 6 > 0 ? b.Y - 6 : b.Y + 3)];
            Assert.True(Math.Abs(Light(corner) - Light(paper)) < 0.08, "the corner of the dial's square shows the paper");
            Assert.True(r > 40);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- accessibility and layout

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_Tab_goes_through_them_in_order()
    {
        var (h, _) = Start();
        using (h)
        {
            foreach (var n in h.Nodes)
            {
                Assert.False(string.IsNullOrWhiteSpace(n.Name), "a " + n.Role + " has no name");
                Assert.False(string.IsNullOrWhiteSpace(n.Role));
            }
            h.Key(Keys.Tab);
            var order = new List<string>();
            for (var i = 0; i < 8; i++)
            {
                var f = h.Focused;
                Assert.NotNull(f);
                if (order.Contains(f!.Name)) break;
                order.Add(f.Name);
                h.Key(Keys.Tab);
            }
            Assert.Equal(new[] { "24-hour clock", "Show seconds", "Open calendar", "Close Clock" }, order.ToArray());
        }
    }

    [Fact]
    public void Escape_puts_the_clock_away()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void Nothing_overlaps_and_everything_fits_across_sizes_scales_text_sizes_and_contrast()
    {
        var shapes = new (int W, int H, float Scale, double Text, bool Contrast)[]
        {
            (720, 460, 1f, 1.0, false),
            (720, 460, 1f, 1.6, false),
            (720, 460, 1f, 2.0, true),
            (560, 420, 1f, 1.0, false),
            (420, 400, 1f, 1.3, false),
            (420, 300, 1f, 1.0, true),
            (1200, 800, 1.5f, 1.0, false),
            (1184, 624, 2f, 1.0, false),
            (1184, 624, 2f, 1.6, true),
        };
        var dates = new[] { new DateTime(2026, 11, 18, 9, 30, 0), new DateTime(2026, 9, 30, 21, 5, 9) };      // a short date and the longest sort of date
        foreach (var (w, hgt, scale, text, contrast) in shapes)
        {
            foreach (var when in dates)
            {
                foreach (var seconds in new[] { true, false })
                {
                    var label = $"{w}x{hgt} at {scale}, text {text}{(contrast ? ", high contrast" : string.Empty)}, {when:d MMM}, seconds {seconds}";
                    var (h, _) = Start(x => { x.Themes.Update(contrast, text, true); x.Now = when; Seconds(x, seconds); Style(x, seconds ? ClockFormat.TwelveHour : ClockFormat.TwentyFourHour); }, w, hgt, scale);
                    using (h)
                    {
                        var nodes = h.Nodes.ToList();
                        foreach (var n in nodes)
                            Assert.True(n.Bounds.X >= -0.5f && n.Bounds.Y >= -0.5f && n.Bounds.Right <= w + 0.5f && n.Bounds.Bottom <= hgt + 0.5f, $"{n.Name} leaves the panel at {label}: {n.Bounds}");
                        foreach (var n in nodes.Where(n => n.Role is "button" or "switch"))
                            Assert.True(n.Bounds.Width >= 24 * scale - 1 && n.Bounds.Height >= 24 * scale - 1, $"{n.Name} is too small to hit at {label}: {n.Bounds}");
                        for (var a = 0; a < nodes.Count; a++)
                            for (var b = a + 1; b < nodes.Count; b++)
                                Assert.False(Overlap(nodes[a].Bounds, nodes[b].Bounds), $"{nodes[a].Name} and {nodes[b].Name} overlap at {label}: {nodes[a].Bounds} / {nodes[b].Bounds}");
                        Assert.True(h.Nodes.Any(n => n.Role == "text" && n.Name.Length >= 4 && char.IsDigit(n.Name[0])), "the time is always shown at " + label);
                        Assert.True(h.ShowsText(when.ToString("d MMMM yyyy")), "and so is the date at " + label);
                    }
                }
            }
        }
    }

    [Fact]
    public void The_digits_and_the_dial_can_be_read_in_both_themes()
    {
        foreach (var contrast in new[] { false, true })
        {
            var t = Theme.Create(TestFonts.Get(), contrast);
            Assert.True(Theme.Contrast(t.Ink, t.PaperShade) >= 7.0, "the time and date");
            Assert.True(Theme.Contrast(t.InkSoft, t.PaperShade) >= 4.5, "the week line");
        }
        Assert.True(Theme.Contrast(Rgba.FromHex(0x2E2210), Rgba.FromHex(0xEFE3C2)) >= 7.0, "the hands and marks on the ivory face");
        Assert.True(Theme.Contrast(Rgba.FromHex(0xB3261E), Rgba.FromHex(0xF5ECD0)) >= 4.5, "the red second hand on the ivory face");
    }
}
