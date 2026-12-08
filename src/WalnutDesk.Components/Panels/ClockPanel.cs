using System.Globalization;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The clock on the desk opened up: a large round face, the time in figures, the date and the week, and the two choices people most often want to change on a clock (24-hour or
/// 12-hour, and whether the seconds show). It is redrawn once a second while it is open and the seconds show, once a minute when they do not, and not at all when it is put away.
/// </summary>
public sealed class ClockPanel : PanelBase
{
    private readonly AnalogClock _face = new();
    private readonly Label _time = new() { Font = LabelFont.Mono, SizeDp = 46f, Align = TextAlign.Center };
    private readonly Label _date = new() { Font = LabelFont.SerifBold, SizeDp = 20f, Align = TextAlign.Center, Wrap = true, MaxLines = 2 };
    private readonly Label _week = new() { SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Center };
    private readonly Toggle _hours = new("24-hour clock");
    private readonly Toggle _seconds = new("Show seconds");
    private readonly Button _calendar = new("Open calendar", Glyph.Calendar);

    private IDisposable? _tick;
    private bool _subscribed;
    private bool _syncing;

    public ClockPanel(PanelServices services) : base(services, PanelId.Clock, "Clock")
    {
        foreach (var w in new Widget[] { _face, _time, _date, _week, _hours, _seconds, _calendar }) Content.Add(w);
        Content.Add(CloseButton);
        _hours.Changed += on =>
        {
            if (_syncing) return;
            Services.Settings.Update(s => s with { Time = s.Time with { Clock = on ? ClockFormat.TwentyFourHour : ClockFormat.TwelveHour } });
            Say(on ? "24-hour clock." : "12-hour clock.");
        };
        _seconds.Changed += on =>
        {
            if (_syncing) return;
            Services.Settings.Update(s => s with { Time = s.Time with { ShowSeconds = on } });
            Say(on ? "Seconds are shown." : "Seconds are hidden.");
        };
        _calendar.Clicked += () => Services.Actions.Open(PanelId.Calendar);
    }

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 720f, 460f, 420f, 360f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            Services.Settings.Changed += OnSettings;
        }
        Refresh();
        ScheduleNext();
        Say(string.Empty);
    }

    protected override void OnClosed()
    {
        if (_subscribed)
        {
            _subscribed = false;
            Services.Settings.Changed -= OnSettings;
        }
        _tick?.Dispose();
        _tick = null;
    }

    protected override void OnDispose() => OnClosed();

    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Time.Clock == after.Time.Clock && before.Time.ShowSeconds == after.Time.ShowSeconds) return;
        Refresh();
        if (IsOpen) ScheduleNext();                     // the beat changes between a second and a minute
    }

    /// <summary>Waits for the next second (or minute) to begin, and then shows it. A little after the change, so that a timer that fires early cannot show the old time again.</summary>
    private void ScheduleNext()
    {
        _tick?.Dispose();
        var now = Services.Now();
        var ms = Services.Settings.Current.Time.ShowSeconds ? 1000 - now.Millisecond : (60 - now.Second) * 1000 - now.Millisecond;
        _tick = Services.Scheduler.After(TimeSpan.FromMilliseconds(Math.Max(20, ms) + 15), () =>
        {
            Refresh();
            ScheduleNext();
        });
    }

    private void Refresh()
    {
        var now = Services.Now();
        var time = Services.Settings.Current.Time;
        var culture = Services.Culture;
        var written = ClockText.Format(now, time.Clock, culture, time.ShowSeconds);
        _time.Text = written;
        _date.Text = now.ToString("dddd d MMMM yyyy", culture);
        var days = DateTime.IsLeapYear(now.Year) ? 366 : 365;
        _week.Text = $"Week {ISOWeek.GetWeekOfYear(now)}, day {now.DayOfYear} of {days}";
        _face.Time = TimeOnly.FromDateTime(now);
        _face.ShowSeconds = time.ShowSeconds;
        _face.Spoken = written;
        _syncing = true;
        try
        {
            _hours.Set(ClockText.Uses24Hour(time.Clock, culture), notify: false);
            _seconds.Set(time.ShowSeconds, notify: false);
        }
        finally { _syncing = false; }
        Root.RequestPaint();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        var body = LayoutFrame(Lay.Inset(Area, Px(18f)));
        var gap = Px(10f);
        var rowH = Math.Max(Px(32f), Ui.LineHeight(Theme.Sans, 14f) + Px(10f));
        var buttonH = Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));
        var timeH = Ui.LineHeight(Theme.Mono, 46f, 1.15f);
        var weekH = Ui.LineHeight(Theme.Sans, 14f, 1.3f);

        var side = body.Width >= Px(560f);
        var faceW = side ? Math.Min(body.Height, body.Width * 0.46f) : 0f;
        var colX = side ? body.X + faceW + gap * 2f : body.X;
        var colW = Math.Max(1f, body.Right - colX);

        // what the column holds, most important first; what does not fit is left out from the end of this list
        float Block(int level)
        {
            var h = timeH + gap / 2f + _date.HeightFor(Ui, colW);
            if (level < 1) h += gap / 2f + weekH;
            if (level < 2) h += gap + rowH * 2f + gap / 2f;
            if (level < 3) h += gap + buttonH;
            return h;
        }

        var minFace = Px(120f);
        var level = 0;
        if (side) { while (level < 3 && Block(level) > body.Height) level++; }
        else { while (level < 3 && Block(level) + gap + minFace > body.Height) level++; }
        var block = Block(level);
        var showFace = side || body.Height - block - gap >= minFace * 0.6f;

        _week.Visible = level < 1;
        _hours.Visible = _seconds.Visible = level < 2;
        _calendar.Visible = level < 3;
        _face.Visible = showFace;

        float y;
        if (side)
        {
            var face = Math.Min(faceW, body.Height);
            _face.Bounds = new RectF(body.X, body.Y + (body.Height - face) / 2f, face, face);
            y = body.Y + Math.Max(0f, (body.Height - block) / 2f);
        }
        else
        {
            var faceH = showFace ? Math.Min(body.Width, body.Height - block - gap) : 0f;
            if (showFace) _face.Bounds = new RectF(body.X + (body.Width - faceH) / 2f, body.Y, faceH, faceH);
            y = body.Y + (showFace ? faceH + gap : Math.Max(0f, (body.Height - block) / 2f));
        }

        _time.Bounds = new RectF(colX, y, colW, timeH);
        y += timeH + gap / 2f;
        var dateH = _date.HeightFor(Ui, colW);
        _date.Bounds = new RectF(colX, y, colW, dateH);
        y += dateH;
        if (_week.Visible)
        {
            y += gap / 2f;
            _week.Bounds = new RectF(colX, y, colW, weekH);
            y += weekH;
        }
        if (_hours.Visible)
        {
            y += gap;
            var toggleW = Math.Min(colW, Px(260f));
            var tx = colX + (colW - toggleW) / 2f;
            _hours.Bounds = new RectF(tx, y, toggleW, rowH);
            y += rowH + gap / 2f;
            _seconds.Bounds = new RectF(tx, y, toggleW, rowH);
            y += rowH;
        }
        if (_calendar.Visible)
        {
            y += gap;
            var buttonW = Math.Min(colW, Math.Max(buttonH, Ui.TextWidth(Theme.Sans, _calendar.SizeDp, _calendar.Text) + Px(52f)));
            _calendar.Bounds = new RectF(colX + (colW - buttonW) / 2f, y, buttonW, buttonH);
        }
    }
}
