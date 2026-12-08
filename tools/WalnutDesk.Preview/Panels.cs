using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Room;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Preview;

/// <summary>
/// panel &lt;name&gt; [steps]: a panel as it is drawn on the desk, over the real room picture, with made-up (clearly fake) contents. "Steps" are things a person would do,
/// separated by commas: click:Add programs, type:note, key:Down, scale:2, contrast, text:1.5, size:800x600, wood:0.9, flat.
/// </summary>
internal static class Panels
{
    public static void Show(string dir, string[] args)
    {
        var which = args.Length > 2 ? args[2].ToLowerInvariant() : "drawer";
        var steps = args.Length > 3 ? args[3].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();
        using var h = new PanelHarness(furniture: !steps.Contains("flat"));
        Seed(h);

        const int roomW = 1280, roomH = 800;
        var scale = 1f;
        var size = new SizeI(roomW, roomH);
        foreach (var s in steps)
        {
            if (s.StartsWith("scale:")) scale = float.Parse(s[6..], System.Globalization.CultureInfo.InvariantCulture);
            if (s.StartsWith("size:")) { var p = s[5..].Split('x'); size = new SizeI(int.Parse(p[0]), int.Parse(p[1])); }
            // the wood the person chose in Settings (0 light, 1 dark): the drawer and the bookcase are made of it
            if (s.StartsWith("wood:"))
            {
                var tone = double.Parse(s[5..], System.Globalization.CultureInfo.InvariantCulture);
                h.Settings.Update(x => x with { Room = x.Room with { WoodTone = tone } });
            }
        }
        var panel = Make(h, which);
        var want = panel.PreferredSize(scale, size);
        h.Open(panel, want.Width, want.Height, scale);
        foreach (var s in steps)
        {
            var colon = s.IndexOf(':');
            var verb = colon < 0 ? s : s[..colon];
            var arg = colon < 0 ? string.Empty : s[(colon + 1)..];
            switch (verb)
            {
                case "click": h.Click(arg); break;
                case "type": h.Type(arg); break;
                case "down": for (var i = 0; i < int.Parse(arg); i++) h.Key(Keys.Down); break;
                case "wheel": h.Wheel(h.PanelSize.Width * 0.7f, h.PanelSize.Height * 0.6f, int.Parse(arg) * -120); break;
                case "reveal": h.Reveal(arg); break;
                case "key": h.Key(arg switch { "Down" => Keys.Down, "Up" => Keys.Up, "Right" => Keys.Right, "Left" => Keys.Left, "Enter" => Keys.Enter, "Tab" => Keys.Tab, "Escape" => Keys.Escape, "PageDown" => Keys.PageDown, "End" => Keys.End, "Home" => Keys.Home, _ => throw new ArgumentException(arg) }); break;
                case "contrast": h.Themes.Update(true, 1.0, true); break;
                case "text": h.Themes.Update(false, double.Parse(arg, System.Globalization.CultureInfo.InvariantCulture), true); break;
                case "tab": h.TabTo(arg); break;
                case "system": PretendSystem(h, arg); break;
                case "dump":
                    // what a screen reader would be told: one line per widget (a "~" marks one scrolled out of view)
                    foreach (var n in h.Nodes)
                        Console.WriteLine($"{(n.OnScreen ? " " : "~")} {n.Role,-12} | {n.Name} | {n.Value} | {(int)n.Bounds.X},{(int)n.Bounds.Y} {(int)n.Bounds.Width}x{(int)n.Bounds.Height}{(n.Focused ? " FOCUSED" : "")}{(n.Enabled ? "" : " disabled")}");
                    break;
            }
        }
        h.Clock.Drain();
        h.Wait(0.2);
        var picture = h.Render();

        var view = RoomView.ForScreen(roomW, roomH);
        var textures = RoomArt.DefaultTextures(Program.Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 100, false, RoomArt.TexelsFor(view));
        var room = new RoomTracer(view, new RoomLook(), textures).Render().Picture.Clone();
        var canvas = new Canvas(room);
        var x = (roomW - picture.Width) / 2;
        var y = (roomH - picture.Height) / 2;
        if (!panel.DrawsOwnShadow) canvas.DropShadow(new RectF(x, y, picture.Width, picture.Height), 12 * scale, 10 * scale, 14 * scale, 30 * scale, new Rgba(0, 0, 0, 0.6f));
        canvas.Draw(picture, x, y);
        var name = which + (steps.Length > 0 ? "-" + string.Join("-", steps).Replace(':', '_').Replace(' ', '_').Replace('.', '_') : string.Empty);
        PngEncoder.Save(room, Path.Combine(dir, $"panel-{name}.png"), dropAlpha: true);
        PngEncoder.Save(picture, Path.Combine(dir, $"panel-{name}-flat.png"), dropAlpha: false);
        Console.WriteLine(Path.Combine(dir, $"panel-{name}.png"));
    }

    /// <summary>The panel called <paramref name="which"/> (drawer, bookshelf, control, memo, post, clock, calendar, settings, firstrun), made over the harness's services.</summary>
    internal static IDeskPanel Make(PanelHarness h, string which) => which switch
    {
        "drawer" => new DrawerPanel(h.Services),
        "bookshelf" => new BookshelfPanel(h.Services),
        "control" => new ControlPanelPanel(h.Services),
        "memo" => new MemoPanel(h.Services),
        "post" => new PostBoxPanel(h.Services),
        "clock" => new ClockPanel(h.Services),
        "calendar" => new CalendarPanel(h.Services),
        "settings" => new SettingsPanel(h.Services),
        "firstrun" => new FirstRunPanel(h.Services),
        _ => throw new ArgumentException("No panel called " + which),
    };

    /// <summary>Changes what the pretend computer says, to see how the Control Panel looks for each answer (nothing real is read or changed).</summary>
    internal static void PretendSystem(PanelHarness h, string what)
    {
        switch (what)
        {
            case "nobacklight": h.System.Brightness = new BrightnessState(false, 0f, "Windows does not let programs change the brightness of an external monitor."); break;
            case "battery": h.System.Battery = new BatteryState(true, false, 0.63f); break;
            case "offline": h.System.Network = new NetworkState(true, false, LinkKind.None, string.Empty); break;
            case "btoff": h.System.Bluetooth = new BluetoothState(RadioPresence.Present, false); break;
            case "noadapter": h.System.Bluetooth = new BluetoothState(RadioPresence.Absent, null); break;
            case "muted": h.System.Volume = new VolumeState(true, 0.4f, true); break;
            case "nosound": h.System.Volume = new VolumeState(false, 0f, false); break;
            case "trace":
                for (var i = 0; i < 40; i++)
                {
                    h.System.Load = ((float)(22 + 30 * Math.Abs(Math.Sin(i / 4.5)) + 8 * Math.Sin(i * 1.7)), 48f + i * 0.15f);
                    h.Wait(2.05);
                }
                return;
            default: throw new ArgumentException("No pretend state called " + what);
        }
        h.System.RaiseChanged();
    }

    /// <summary>Made-up contents. Every name here is invented for the picture: nothing real is read.</summary>
    internal static void Seed(PanelHarness h)
    {
        var names = new[]
        {
            "Calculator", "Command Prompt", "Firefox", "Notepad", "Paint", "Photos", "Settings", "Terminal", "Visual Studio Code", "Windows Media Player", "Word", "Excel",
            "Spotify", "7-Zip File Manager", "Steam", "Task Manager", "Snipping Tool", "Edge", "OneNote", "Clock",
        };
        // what the diagnostics page and the shortcut status lines say (invented for the picture)
        h.Actions.DiagnosticLines.Clear();
        h.Actions.DiagnosticLines.AddRange(new[]
        {
            new DiagnosticLine("Version", "0.1.0 (picture)"),
            new DiagnosticLine("Quality", "High (chosen by Auto)"),
            new DiagnosticLine("Room picture", "1280 x 800, drawn in 1.4 s"),
            new DiagnosticLine("Screens", "1 (1920 x 1080 at 100%)"),
            new DiagnosticLine("Shortcut Ctrl+Alt+D", "Drawer: ready"),
            new DiagnosticLine("Shortcut Ctrl+Alt+C", "Control Panel: another program already uses it"),
            new DiagnosticLine("Log file", @"C:\Users\you\AppData\Local\WalnutDesk\logs\WalnutDesk.log"),
        });
        foreach (var n in names) { var e = h.Source.Add(n); h.Source.NoIcon.Add(e.Name); }
        h.LoadApps();
        foreach (var e in h.Source.Apps.Where(a => a.Name is "Notepad" or "Paint" or "Calculator" or "Terminal" or "Firefox" or "Visual Studio Code" or "Spotify" or "Word" or "Photos")) h.Drawer.Pin(e);
        h.Folded.Fold("Quarterly report - Word");
        h.Folded.Fold("Inbox");
        h.Folded.Fold("Draft notes.txt - Notepad");

        // letters, oldest first (the clock is moved back for each)
        var now = h.Now;
        void Letter(TimeSpan ago, string title, string body, WalnutDesk.Core.Data.LetterKind kind, string? group = null, int times = 1)
        {
            for (var i = 0; i < times; i++)
            {
                h.Now = now - ago + TimeSpan.FromMinutes(i * 7);
                h.Post.Add("Walnut Desk", title, body, kind, group);
            }
        }
        Letter(TimeSpan.FromDays(2), "The desk is ready", "Walnut Desk is running.\nThe room is drawn with the High graphics quality.", WalnutDesk.Core.Data.LetterKind.Info);
        Letter(TimeSpan.FromDays(1) + TimeSpan.FromHours(2), "Ctrl+Alt+C is already used by another program",
            "Another program has taken Ctrl+Alt+C, so the Control Panel shortcut is off.\nChoose another one in Settings, under Keyboard shortcuts.", WalnutDesk.Core.Data.LetterKind.Warning, "hotkey:control", 3);
        Letter(TimeSpan.FromHours(3), "The memo pad could not be written", "The disk refused the write. What you typed is kept and tried again every few seconds.", WalnutDesk.Core.Data.LetterKind.Error);
        h.Post.MarkAllRead();
        Letter(TimeSpan.FromMinutes(20), "Team stand-up in 10 minutes", "Calendar reminder for today at 09:50.", WalnutDesk.Core.Data.LetterKind.Info);
        Letter(TimeSpan.FromMinutes(2), "Graphics reduced to Medium", "Drawing the room took longer than it should, so the desk reduced its detail. You can change this in Settings, under Graphics.", WalnutDesk.Core.Data.LetterKind.Warning);
        h.Now = now;
        h.Post.Flush();

        // a calendar with a few entries (all invented for the picture)
        var day = DateOnly.FromDateTime(now);
        h.Calendar.AddEvent(day, "Team stand-up", new TimeOnly(9, 50), new TimeOnly(10, 10), "Bring the sprint notes.", 10);
        h.Calendar.AddEvent(day, "Dentist", new TimeOnly(14, 30), new TimeOnly(15, 15), string.Empty, 60);
        h.Calendar.AddEvent(day, "Parcel is arriving");
        h.Calendar.AddEvent(day.AddDays(2), "Gym", new TimeOnly(18, 0));
        h.Calendar.AddEvent(day.AddDays(6), "Project review", new TimeOnly(11, 0), new TimeOnly(12, 0));
        h.Calendar.AddEvent(day.AddDays(9), "Birthday dinner", new TimeOnly(19, 30), null, "Table for six.", 120);
        h.Calendar.AddEvent(day.AddDays(-5), "Library books due");
        h.Calendar.AddTodo("Send the invoice", day);
        h.Calendar.AddTodo("Book train tickets", day);
        h.Calendar.AddTodo("Reply to Sam", day.AddDays(3));
        h.Calendar.AddTodo("Renew passport");
        var milk = h.Calendar.AddTodo("Buy milk", day);
        if (milk is not null) h.Calendar.SetTodoDone(milk.Id, true);
        h.Calendar.SetNote(day, "Ask about the quote.\nCheck the printer is fixed before Friday.");
        h.Calendar.SetNote(day.AddDays(4), "Rest day.");
        h.Calendar.Flush();
    }
}
