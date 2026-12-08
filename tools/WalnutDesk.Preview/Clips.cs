using System.Diagnostics;
using System.Numerics;
using System.Text;
using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Text;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Preview;

/// <summary>
/// clip &lt;tour|depth|corner&gt;: short films for the documents, drawn frame by frame by the program's own code and handed to ffmpeg (which must be installed; it only
/// encodes the pictures it is given). They are renders, not recordings of a running Windows desk, and each says so on its own face:
/// <list type="bullet">
/// <item><c>tour</c>: the panels (drawer, bookshelf, post box, control panel) come up over the room, one after another, with a few things done on each. The panels are the
/// real ones, driven the way the tests drive them, over made-up contents; the rise and fade use the program's own formulas, slowed five times so that they can be seen.</item>
/// <item><c>depth</c>: the 3D furniture seen from a camera that swings from side to side, to show that it is a real scene with depth. The desk itself draws one fixed view.</item>
/// <item><c>corner</c>: the corner of a sheet of paper turning back into Fold, Unfold and Discard, beside a stand-in window with its own buttons. Three times slower than the desk.</item>
/// </list>
/// </summary>
internal static class Clips
{
    private const int W = 1280, H = 800, Fps = 30;

    /// <summary>How much slower than the desk the rise, the fade and the corner are drawn, so that a person can follow them.</summary>
    private const double Slow = 5.0;

    public static void Show(string dir, string[] args)
    {
        var which = args.Length > 2 ? args[2].ToLowerInvariant() : "tour";
        var rest = args.Skip(3).ToArray();
        var sw = Stopwatch.StartNew();
        switch (which)
        {
            case "tour": Tour(dir); break;
            case "depth": Depth(dir, rest); break;
            case "corner": Corner(dir); break;
            case "stills": Stills(dir, rest); break;
            default: throw new ArgumentException("clip <tour|depth|corner|stills>");
        }
        Console.WriteLine($"clip {which}: {sw.Elapsed.TotalSeconds:0.0} s");
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ the room

    private static readonly Dictionary<(int, int), (PixelBuffer Picture, Vector2 ShadowDirection)> Rooms = new();

    /// <summary>The room as the desk draws it for a screen of this size: the picture, and which way the lamp throws shadows on the screen.</summary>
    private static (PixelBuffer Picture, Vector2 ShadowDirection) Room(int width = W, int height = H)
    {
        if (Rooms.TryGetValue((width, height), out var have)) return have;
        var view = RoomView.ForScreen(width, height);
        var textures = RoomArt.DefaultTextures(Program.Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 100, false, RoomArt.TexelsFor(view));
        var image = new RoomTracer(view, new RoomLook(), textures).Render();
        var made = (image.Picture.Clone(), image.Lighting.ShadowDirectionOnScreen);
        Rooms[(width, height)] = made;
        return made;
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ the film

    /// <summary>Frames go to ffmpeg as they are drawn (raw, so nothing is kept in memory), and when the film is done a smaller animated copy is made from it.</summary>
    private sealed class Film : IDisposable
    {
        private readonly Process _ffmpeg;
        private readonly Stream _input;
        private readonly StringBuilder _complaints = new();
        private readonly string _dir;
        private readonly string _name;

        public Film(string dir, string name)
        {
            _dir = dir;
            _name = name;
            Mp4 = Path.Combine(dir, name + ".mp4");
            var info = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in new[]
            {
                "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{W}x{H}", "-r", Fps.ToString(), "-i", "-", "-an",
                "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
                "-c:v", "libx264", "-preset", "slow", "-crf", "20", "-movflags", "+faststart", Mp4,
            }) info.ArgumentList.Add(a);
            _ffmpeg = Process.Start(info) ?? throw new InvalidOperationException("ffmpeg could not be started");
            _ffmpeg.ErrorDataReceived += (_, e) => { if (e.Data is not null) _complaints.AppendLine(e.Data); };
            _ffmpeg.BeginErrorReadLine();
            _input = _ffmpeg.StandardInput.BaseStream;
        }

        public string Mp4 { get; }
        public int Frames { get; private set; }

        public void Add(PixelBuffer frame)
        {
            _input.Write(frame.Bytes);
            Frames++;
        }

        public void Dispose()
        {
            _input.Dispose();
            _ffmpeg.WaitForExit();
            if (_ffmpeg.ExitCode != 0) throw new InvalidOperationException("ffmpeg failed: " + _complaints);
            Console.WriteLine($"{Mp4}: {Frames} frames, {Frames / (double)Fps:0.0} s, {new FileInfo(Mp4).Length / 1024} KB");
        }
    }

    private static int Frames(double seconds) => Math.Max(1, (int)Math.Round(seconds * Fps));

    // ------------------------------------------------------------------------------------------------------------------------------------ drawing on top of a frame

    private static readonly Rgba Paper = Rgba.FromHex(0xefe6d0);
    private static readonly Rgba Ink = Rgba.FromHex(0x2b2118);
    private static readonly Rgba Brass = Rgba.FromHex(0xb08d57);

    /// <summary>A strip of paper along the bottom with the shortcut on a key cap and what it does.</summary>
    private static void Caption(Canvas c, string? keys, string text, float opacity)
    {
        if (opacity <= 0.01f || string.IsNullOrEmpty(text)) return;
        var serif = Program.Fonts.Get(FontRole.Serif);
        var sansB = Program.Fonts.Get(FontRole.SansBold);
        const float size = 21f, capSize = 14f, pad = 18f, height = 46f;
        var capW = keys is null ? 0f : TextRenderer.Measure(sansB, capSize, keys) + 22f;
        var textW = TextRenderer.Measure(serif, size, text);
        var width = pad * 2 + (keys is null ? 0f : capW + 14f) + textW;
        var box = new RectF((W - width) / 2f, H - 34f - height, width, height);
        c.DropShadow(box, 10f, 0f, 5f, 12f, Rgba.Black.WithAlpha(0.55f * opacity));
        c.FillRoundRect(box, 10f, Brush.Solid(Paper), 0.97f * opacity);
        c.StrokeRoundRect(box.Inflate(-0.5f), 10f, 1.4f, Brush.Solid(Brass), opacity);
        var x = box.X + pad;
        if (keys is not null)
        {
            var cap = new RectF(x, box.Y + (height - 28f) / 2f, capW, 28f);
            c.FillRoundRect(cap, 6f, Brush.Solid(Ink), opacity);
            c.StrokeRoundRect(cap.Inflate(-0.5f), 6f, 1f, Brush.Solid(Brass.Scaled(1.1f)), opacity);
            TextRenderer.Draw(c, keys, sansB, capSize, cap.X + 11f, cap.Y + 19f, Brush.Solid(Rgba.FromHex(0xf3e9d2)), TextAlign.Left, opacity);
            x += capW + 14f;
        }
        TextRenderer.Draw(c, text, serif, size, x, box.Y + height / 2f + size * 0.34f, Brush.Solid(Ink), TextAlign.Left, opacity);
    }

    /// <summary>What every picture of this kind admits, small, in the corner.</summary>
    private static void Watermark(Canvas c, string text)
    {
        var sans = Program.Fonts.Get(FontRole.Sans);
        const float size = 12f;
        var x = W - 16f;
        TextRenderer.Draw(c, text, sans, size, x + 1f, H - 11f, Brush.Solid(Rgba.Black), TextAlign.Right, 0.55f);
        TextRenderer.Draw(c, text, sans, size, x, H - 12f, Brush.Solid(Rgba.White), TextAlign.Right, 0.78f);
    }

    /// <summary>A card of paper in the middle of the picture with a heading and a few lines.</summary>
    private static void Card(Canvas c, string heading, string[] lines, float opacity)
    {
        if (opacity <= 0.01f) return;
        var serifB = Program.Fonts.Get(FontRole.SerifBold);
        var serifI = Program.Fonts.Get(FontRole.SerifItalic);
        const float headSize = 44f, lineSize = 20f;
        var inner = Math.Max(TextRenderer.Measure(serifB, headSize, heading), lines.Select(l => TextRenderer.Measure(serifI, lineSize, l)).DefaultIfEmpty(0f).Max());
        var width = inner + 96f;
        var height = 56f + headSize + 18f + lines.Length * (lineSize + 12f) + 40f;
        var box = new RectF((W - width) / 2f, (H - height) / 2f - 24f, width, height);
        c.DropShadow(box, 8f, 4f, 10f, 26f, Rgba.Black.WithAlpha(0.6f * opacity));
        c.FillRoundRect(box, 8f, Brush.Solid(Paper), opacity);
        c.StrokeRoundRect(box.Inflate(-10f), 5f, 1.4f, Brush.Solid(Brass), opacity);
        var y = box.Y + 62f + headSize * 0.5f;
        TextRenderer.Draw(c, heading, serifB, headSize, box.X + box.Width / 2f, y, Brush.Solid(Ink), TextAlign.Center, opacity);
        y += 40f;
        foreach (var line in lines)
        {
            TextRenderer.Draw(c, line, serifI, lineSize, box.X + box.Width / 2f, y, Brush.Solid(Ink.WithAlpha(0.82f)), TextAlign.Center, opacity);
            y += lineSize + 12f;
        }
    }

    private static float Ease(Easing e, double t) => Easings.Apply(e, (float)t);

    // ------------------------------------------------------------------------------------------------------------------------------------ a panel on the room

    /// <summary>One panel on the desk: opened the way the desk opens it, driven by the harness, and drawn over the room the way the desk's layer is.</summary>
    private sealed class PanelRun
    {
        private readonly Film? _film;
        private readonly PanelHarness _h;
        private readonly IDeskPanel _panel;
        private readonly PixelBuffer _room;
        private readonly RectI _rect;
        private readonly int _margin;
        private readonly float _scale;
        private readonly string? _keys;
        private readonly string _caption;
        private readonly string _mark;
        private PixelBuffer _picture;
        private PixelBuffer? _layer;
        private PixelBuffer? _layerFor;
        private float _progress;
        private float _captionOpacity;

        public PanelRun(Film? film, PixelBuffer room, PanelHarness h, string which, string? keys, string caption, string mark, float scale = 1f)
        {
            _film = film;
            _room = room;
            _h = h;
            _keys = keys;
            _caption = caption;
            _mark = mark;
            _scale = scale;
            _panel = Panels.Make(h, which);
            var work = new RectI(0, 0, room.Width, room.Height);
            var size = _panel.PreferredSize(scale, new SizeI(room.Width, room.Height));
            size = new SizeI(Math.Clamp(size.Width, 1, room.Width), Math.Clamp(size.Height, 1, room.Height));
            _margin = PanelPlacement.ShadowMargin(scale);
            _rect = PanelPlacement.Place(_panel.Id, size, work, scale);
            h.Open(_panel, size.Width, size.Height, scale);
            h.Clock.Drain();
            _picture = h.Render();
        }

        public IDeskPanel Panel => _panel;

        /// <summary>Time passes for the panel (its own animations, the clock of the pretend computer) and the film gets one more picture.</summary>
        private void Step()
        {
            _h.Wait(1.0 / Fps);
            _picture = _h.Render();
            Emit();
        }

        private void Emit()
        {
            _film?.Add(Compose(true));
        }

        /// <summary>The room with the panel in its place at this moment, with or without the strip of words and the small print.</summary>
        private PixelBuffer Compose(bool words)
        {
            if (!ReferenceEquals(_layerFor, _picture) || _layer is null)
            {
                _layer = Layer();
                _layerFor = _picture;
            }
            var frame = _room.Clone();
            var c = new Canvas(frame);
            var p = Math.Clamp(_progress, 0f, 1f);
            // the same rise and fade the desk gives the layer a panel is drawn in
            var rise = (int)MathF.Round((1f - p) * (_panel.Id == PanelId.Drawer ? _rect.Height * 0.3f : 14f * _scale));
            if (p > 0.001f) c.Draw(_layer, _rect.X - _margin, _rect.Y - _margin + rise, p);
            if (words)
            {
                Caption(c, _keys, _caption, _captionOpacity);
                Watermark(c, _mark);
            }
            return frame;
        }

        /// <summary>The panel as it stands now, fully up, on the room: a picture for the documents.</summary>
        public PixelBuffer Still()
        {
            _picture = _h.Render();
            _progress = 1f;
            return Compose(false);
        }

        private PixelBuffer Layer()
        {
            var layer = new PixelBuffer(_picture.Width + 2 * _margin, _picture.Height + 2 * _margin);
            var canvas = new Canvas(layer);
            // furniture drawn in 3D has its own shadow on the desk; the soft rectangle is only for the flat drawings
            if (!_panel.DrawsOwnShadow && !_h.Themes.Current.HighContrast)
                canvas.DropShadow(new RectF(_margin, _margin, _picture.Width, _picture.Height), 12f * _scale, 2f * _scale, 7f * _scale, 15f * _scale, new Rgba(0f, 0f, 0f, 0.42f));
            canvas.Draw(_picture, _margin, _margin);
            return layer;
        }

        /// <summary>The panel comes up: 0.18 s on the desk, slowed.</summary>
        public void Open()
        {
            var n = Frames(0.18 * Slow);
            for (var i = 1; i <= n; i++)
            {
                _progress = Ease(Easing.OutCubic, i / (double)n);
                _captionOpacity = Math.Min(1f, i / (float)Frames(0.35));
                Step();
            }
            _progress = 1f;
            _captionOpacity = 1f;
        }

        public void Hold(double seconds)
        {
            for (var i = 0; i < Frames(seconds); i++) Step();
        }

        /// <summary>The panel is put away: 0.12 s on the desk, slowed.</summary>
        public void Close()
        {
            var n = Frames(0.12 * Slow);
            for (var i = 1; i <= n; i++)
            {
                _progress = 1f - Ease(Easing.InQuad, i / (double)n);
                _captionOpacity = Math.Max(0f, 1f - i / (float)Frames(0.3));
                Step();
            }
            _progress = 0f;
            _captionOpacity = 0f;
            _panel.Closed();
        }

        public void Click(string name) { _h.Click(name); Step(); }
        public void ClickAt(float x, float y) { _h.ClickAt(x, y); Step(); }
        public void Key(int vk) { _h.Key(vk); Step(); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ tour

    private const string TourMark = "rendered by Walnut Desk's own renderer, not a screen recording";

    private static void Tour(string dir)
    {
        var room = Room().Picture;
        using var h = new PanelHarness(furniture: true);
        Panels.Seed(h);
        using (var film = new Film(dir, "tour"))
        {
            // the empty desk with a title card
            var n = Frames(3.2);
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)Fps;
                var a = (float)Math.Min(Math.Min(1.0, t / 0.6), Math.Max(0.0, (3.2 - t) / 0.6));
                var frame = room.Clone();
                var c = new Canvas(frame);
                Card(c, "Walnut Desk for Windows", new[] { "a tour of the desk, drawn by the project's own renderer", "the panels are the real ones, over made-up contents" }, a);
                Watermark(c, TourMark);
                film.Add(frame);
            }

            // Ctrl+Alt+D: the drawer
            {
                var run = new PanelRun(film, room, h, "drawer", "Ctrl+Alt+D", "the drawer: pinned programs, and papers folded away", TourMark);
                run.Open();
                run.Hold(1.2);
                run.Key(Keys.Right);
                run.Hold(0.7);
                run.Key(Keys.Right);
                run.Hold(0.7);
                run.Key(Keys.Right);
                run.Hold(1.3);
                run.Close();
            }
            Pause(film, room, 0.35);

            // Ctrl+Alt+A: the bookshelf
            {
                var run = new PanelRun(film, room, h, "bookshelf", "Ctrl+Alt+A", "the bookshelf: every program lives in a binder", TourMark);
                run.Open();
                run.Hold(1.6);
                run.Click("Accessories, 4 programs");
                run.Hold(2.0);
                run.Click("Back to shelf");
                run.Hold(1.0);
                run.Close();
            }
            Pause(film, room, 0.35);

            // Ctrl+Alt+N: the post box
            {
                var run = new PanelRun(film, room, h, "post", "Ctrl+Alt+N", "the post box: what the desk has to tell you arrives as letters", TourMark);
                run.Open();
                run.Hold(1.5);
                run.ClickAt(150f, 110f);
                run.Hold(2.2);
                run.ClickAt(150f, 172f);
                run.Hold(1.8);
                run.Close();
            }
            Pause(film, room, 0.35);

            // Ctrl+Alt+C: the control panel
            {
                var run = new PanelRun(film, room, h, "control", "Ctrl+Alt+C", "the control panel: sound, screen, network, power", TourMark);
                Panels.PretendSystem(h, "trace");               // the load scope fills while the panel is open (82 s of the pretend clock; nothing is filmed)
                run.Open();
                run.Hold(1.6);
                run.Click("Mute");
                run.Hold(1.4);
                run.Click("Mute");
                run.Hold(1.6);
                run.Close();
            }
            Pause(film, room, 0.3);

            // the closing card
            n = Frames(3.4);
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)Fps;
                var a = (float)Math.Min(Math.Min(1.0, t / 0.5), Math.Max(0.0, (3.4 - t) / 0.5));
                var frame = room.Clone();
                var c = new Canvas(frame);
                Card(c, "Not a screen recording", new[] { "These pictures were drawn on a Linux machine; nothing here has run on Windows.", "The rise and fade are slowed five times. Text is in a stand-in font." }, a);
                Watermark(c, TourMark);
                film.Add(frame);
            }
        }
        Gif(dir, "tour", 640, 10, 80);
    }

    private static void Pause(Film film, PixelBuffer room, double seconds)
    {
        for (var i = 0; i < Frames(seconds); i++)
        {
            var frame = room.Clone();
            Watermark(new Canvas(frame), TourMark);
            film.Add(frame);
        }
    }

    /// <summary>
    /// Makes the smaller animated copy of a film that has been closed: fewer pictures a second, fewer colours, narrower, and (with <paramref name="seconds"/>) only the first part.
    /// A page can show it without a player; the film itself stays the one to watch.
    /// </summary>
    private static void Gif(string dir, string name, int width, int fps, int colours, double seconds = 0)
    {
        var mp4 = Path.Combine(dir, name + ".mp4");
        var gif = Path.Combine(dir, name + ".gif");
        var info = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, UseShellExecute = false };
        var filter = $"fps={fps},scale={width}:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors={colours}:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=5:diff_mode=rectangle";
        var arguments = new List<string> { "-y", "-loglevel", "error", "-i", mp4 };
        if (seconds > 0) arguments.AddRange(new[] { "-t", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        arguments.AddRange(new[] { "-vf", filter, "-loop", "0", gif });
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var errors = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException("ffmpeg (gif) failed: " + errors);
        Console.WriteLine($"{gif}: {new FileInfo(gif).Length / 1024} KB");
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ depth

    private const string DepthMark = "the camera moves here; the desk itself draws one fixed view";

    /// <summary>
    /// depth [control,bookshelf,post,drawer] [views] [stills]: for each piece, the scene the furniture studio built for it is kept, and drawn again from eyes that swing from one side to
    /// the other and a little up; the widgets of the panel (its buttons, texts and lamps) are drawn on top of it, flat, as the desk draws them. Each piece is shown
    /// swinging out and back.
    /// </summary>
    private static void Depth(string dir, string[] options)
    {
        var which = options.Length > 0
            ? options[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.ToLowerInvariant()).ToArray()
            : new[] { "control", "bookshelf", "post", "drawer" };
        var steps = options.Length > 1 && int.TryParse(options[1], out var asked) ? Math.Max(2, asked) : 40;
        var stillsOnly = options.Length > 2 && options[2] == "stills";
        var room = Room().Picture;
        using (var film = stillsOnly ? null : new Film(dir, "depth"))
        {
            foreach (var piece in which)
            {
                var captured = new List<StageScene>();
                using var h = new PanelHarness(furniture: true, furnitureRender: (scene, _, _) =>
                {
                    lock (captured) captured.Add(scene);
                    return new PixelBuffer(scene.Camera.Width, scene.Camera.Height);
                });
                Panels.Seed(h);
                var panel = Panels.Make(h, piece);
                var size = panel.PreferredSize(1f, new SizeI(W, H));
                size = new SizeI(Math.Clamp(size.Width, 1, W), Math.Clamp(size.Height, 1, H));
                var rect = PanelPlacement.Place(panel.Id, size, new RectI(0, 0, W, H), 1f);
                h.Open(panel, size.Width, size.Height, 1f);
                h.Clock.Drain();
                var widgets = h.Render();
                StageScene scene;
                lock (captured) scene = captured.Last();
                Console.WriteLine($"depth {piece}: {scene.Bodies.Count} bodies, {scene.Materials.Count} materials, {scene.Camera.Width}x{scene.Camera.Height}");
                var cam = scene.Camera;
                var shots = new PixelBuffer[steps + 1];
                var watch = Stopwatch.StartNew();
                for (var i = 0; i <= steps; i++)
                {
                    if (stillsOnly && i != 0 && i != steps / 2 && i != steps) continue;
                    var s = i / (double)steps;                       // 0 .. 1 over the swing out
                    var along = MathF.Cos((float)(Math.PI * s));      // +1 .. -1: from the right to the left, slowly at both ends
                    var up = MathF.Sin((float)(Math.PI * s));         // 0 .. 1 .. 0: the eye rises in the middle of the swing
                    var eye = new Vector3(cam.Width * (0.48f + 0.46f * along), cam.Height * (1.34f + 0.42f * up), cam.Width * 1.62f);
                    shots[i] = new StageTracer(scene.Viewed(new StageCamera(cam.Width, cam.Height, eye))).Render(default, 2).Picture;
                }
                Console.WriteLine($"depth {piece}: {steps + 1} views in {watch.Elapsed.TotalSeconds:0.0} s");

                PixelBuffer Frame(int view)
                {
                    var frame = room.Clone();
                    var c = new Canvas(frame);
                    c.Draw(shots[view], rect.X, rect.Y);
                    c.Draw(widgets, rect.X, rect.Y);
                    if (!stillsOnly)   // the stills are labelled by the page that shows them; only the film carries its caption
                        Caption(c, null, piece switch
                        {
                            "control" => "the control panel, from a camera moving side to side",
                            "bookshelf" => "the bookshelf, from a camera moving side to side",
                            "post" => "the post box, from a camera moving side to side",
                            "drawer" => "the drawer, from a camera moving side to side",
                            _ => piece,
                        }, 1f);
                    Watermark(c, DepthMark);
                    return frame;
                }
                if (stillsOnly)
                {
                    foreach (var (view, tag) in new[] { (0, "right"), (steps / 2, "middle"), (steps, "left") })
                        PngEncoder.Save(Frame(view), Path.Combine(dir, $"depth-{piece}-{tag}.png"), dropAlpha: true);
                    continue;
                }
                // out and back, slowest at the ends, so that the loop has no jolt
                var order = Enumerable.Range(0, steps + 1).Concat(Enumerable.Range(1, steps - 1).Reverse()).ToList();
                for (var pass = 0; pass < 2; pass++)
                    foreach (var view in order)
                        film!.Add(Frame(view));
            }
        }
        if (!stillsOnly) Gif(dir, "depth", 560, 10, 72, seconds: which.Length > 2 ? 10.7 : 0);   // the animated copy shows the first two pieces only
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ corner

    private const string CornerMark = "stand-in windows over a render, close up; three times slower than the desk";

    /// <summary>
    /// The room and everything on it is drawn at twice the size (as on a screen at 192 dots to the inch) and a window of 1280 x 800 of it is filmed, so that the little
    /// strip can be read; the window follows the scene it is looking at.
    /// </summary>
    private static void Corner(string dir)
    {
        const float k = 2f;
        var (room, shadow) = Room(W * 2, H * 2);
        var m = FrameMetrics.For(192, true);
        var style = PaperStyle.Create(0.5, 1.0, false, shadow);
        var serif = Program.Fonts.Get(FontRole.Serif);
        var serifB = Program.Fonts.Get(FontRole.SerifBold);
        var sans = Program.Fonts.Get(FontRole.Sans);
        var work = new[] { new RectI(0, 0, W * 2, H * 2) };
        using (var film = new Film(dir, "corner"))
        {
            void Scene(string stem, RectI win, string title, bool focused, string caption, int[] visit, bool full, Vector2 look)
            {
                var g = PaperLayout.Compute(win, m, false, work);
                var box = PaperLayout.CornerBox(g, m);
                var anchor = PaperLayout.CornerAnchorInBox(g, m);
                var sgn = g.AtBottom ? -1f : 1f;
                Vector2 SlotCentre(int i)
                {
                    var r = PaperLayout.Slot(g, m, i);
                    var top = sgn > 0 ? anchor.Y + r.Top : anchor.Y - r.Bottom;
                    return new Vector2(box.X + anchor.X + r.X + r.Width / 2f, box.Y + top + r.Height / 2f);
                }
                var labels = new[] { "Fold", "Unfold", "Discard" };
                var rest = new Vector2(box.X + anchor.X - m.Dog * 0.35f, box.Y + anchor.Y + sgn * m.Dog * 0.35f);
                var away = new Vector2(win.X + win.Width * 0.5f, Math.Min(H * 2 - 80f, win.Bottom + 200f));
                // where the camera looks: the corner, a little to the left of the middle and above it
                var focus = new Vector2(box.X + anchor.X, box.Y + anchor.Y) + look;
                var crop = new RectI((int)Math.Clamp(focus.X - W * 0.62f, 0, W), (int)Math.Clamp(focus.Y - H * 0.40f, 0, H), W, H);
                var cursor = new Vector2(crop.X + crop.Width * 0.82f, crop.Y + crop.Height * 0.92f);
                var lift = 0f;
                var hover = -1;
                var captionOpacity = 0f;
                var discarding = false;

                PixelBuffer plain = null!;
                void Draw()
                {
                    var big = room.Clone();
                    var c = new Canvas(big);
                    if (g.HasSheet) c.Draw(SheetPainter.Paint(g, m, style, new SheetState(title, focused, false, true), serif), g.Overlay.X, g.Overlay.Y);
                    Program.StandInWindow(c, win, title, k, sans);
                    if (g.HasCorner) c.Draw(CornerPainter.Paint(g, m, style, lift, hover, labels, serifB, discarding), box.X, box.Y);
                    Pointer(c, cursor, k);
                    var frame = big.Crop(crop);
                    plain = frame.Clone();
                    var o = new Canvas(frame);
                    Caption(o, null, caption, captionOpacity);
                    Watermark(o, CornerMark);
                    film.Add(frame);
                }
                void Hold(double seconds) { for (var i = 0; i < Frames(seconds); i++) { captionOpacity = Math.Min(1f, captionOpacity + 0.06f); Draw(); } }
                void Glide(Vector2 to, double seconds)
                {
                    var from = cursor;
                    var n = Frames(seconds);
                    for (var i = 1; i <= n; i++)
                    {
                        cursor = Vector2.Lerp(from, to, Ease(Easing.InOutCubic, i / (double)n));
                        captionOpacity = Math.Min(1f, captionOpacity + 0.06f);
                        Draw();
                    }
                }
                void Raise(double seconds, float target)
                {
                    var from = lift;
                    var n = Frames(seconds);
                    for (var i = 1; i <= n; i++)
                    {
                        lift = from + (target - from) * Ease(Easing.OutCubic, i / (double)n);
                        Draw();
                    }
                }

                Hold(0.6);
                PngEncoder.Save(plain, Path.Combine(dir, $"{stem}-rest.png"), dropAlpha: true);
                Glide(rest, 0.9);
                Hold(0.14 * 3.0);                         // the pointer rests on the corner for 140 ms on the desk
                Raise(0.22 * 3.0, 1f);                    // and the corner lifts in 220 ms on the desk
                Hold(0.3);
                for (var visited = 0; visited < visit.Length; visited++)
                {
                    var row = visit[visited];
                    Glide(SlotCentre(row), full ? 0.6 : 0.7);
                    hover = row;
                    discarding = row == 2;
                    Hold(full ? 0.8 : 1.0);
                    if (visited == Math.Min(1, visit.Length - 1)) PngEncoder.Save(plain, Path.Combine(dir, $"{stem}-hover.png"), dropAlpha: true);
                }
                hover = -1;
                discarding = false;
                Glide(away, 0.6);
                Raise(0.22 * 3.0, 0f);
                Hold(0.3);
                for (var i = 0; i < Frames(0.3); i++) { captionOpacity = Math.Max(0f, captionOpacity - 0.15f); Draw(); }
                captionOpacity = 0f;
            }

            Scene("corner-header", new RectI(1000, 520, 1280, 840), "Document 1 - Pluma", true,
                "hover the folded corner: Fold, Unfold and Discard lie above the program's own title bar", new[] { 0, 1, 2 }, true, new Vector2(-120f, 60f));
            Scene("corner-lower", new RectI(1440, 0, 1040, 380), "Pinned to the top edge", false,
                "no room above the window: the strip lies along its lower right instead", new[] { 1 }, false, new Vector2(-260f, 40f));
            Scene("corner-narrow", new RectI(300, 940, 500, 380), "Calc", false,
                "a narrow window gets pictures only", new[] { 2 }, false, new Vector2(80f, -60f));
        }
        Gif(dir, "corner", 640, 10, 80);
    }

    // ------------------------------------------------------------------------------------------------------------------------------------ stills

    /// <summary>
    /// stills [scale]: the photographs of the README, one at a time: the empty desk, and each panel where the desk puts it, after a few things have been done on it. Drawn at the
    /// scale asked for (the default, 1.5, gives 1920 x 1200).
    /// </summary>
    private static void Stills(string dir, string[] options)
    {
        var scale = options.Length > 0 && float.TryParse(options[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var asked) ? Math.Clamp(asked, 0.5f, 3f) : 1.5f;
        var (room, _) = Room((int)Math.Round(W * scale), (int)Math.Round(H * scale));
        PngEncoder.Save(room, Path.Combine(dir, "desk.png"), dropAlpha: true);
        Console.WriteLine("desk.png");

        void Take(string name, string which, Action<PanelHarness, PanelRun>? act = null)
        {
            using var h = new PanelHarness(furniture: true);
            Panels.Seed(h);
            var run = new PanelRun(null, room, h, which, null, string.Empty, string.Empty, scale);
            act?.Invoke(h, run);
            PngEncoder.Save(run.Still(), Path.Combine(dir, name + ".png"), dropAlpha: true);
            Console.WriteLine(name + ".png");
        }

        Take("drawer", "drawer");
        Take("bookshelf", "bookshelf");
        Take("bookshelf-binder", "bookshelf", (_, run) => { run.Click("Accessories, 4 programs"); run.Hold(0.8); });
        Take("post-box", "post", (_, run) => { run.ClickAt(150f * scale, 110f * scale); run.Hold(0.6); });
        Take("control-panel", "control", (h, run) => { Panels.PretendSystem(h, "trace"); run.Hold(0.2); });
        Take("memo", "memo");
        Take("calendar", "calendar");
        Take("clock", "clock");
        Take("settings", "settings");
    }

    /// <summary>A plain arrow for the pointer (white with a dark edge), its tip at (x, y).</summary>
    private static void Pointer(Canvas c, Vector2 at, float k = 1f)
    {
        Vector2 P(float x, float y) => new(at.X + x * k, at.Y + y * k);
        var a = P(0f, 0f); var b = P(0f, 18f); var d = P(4.4f, 14.2f); var e = P(7.2f, 20.6f); var f = P(9.8f, 19.4f); var g = P(7.1f, 13.2f); var h = P(12.6f, 13.2f);
        var path = new VectorPath().MoveTo(a.X, a.Y).LineTo(b.X, b.Y).LineTo(d.X, d.Y).LineTo(e.X, e.Y).LineTo(f.X, f.Y).LineTo(g.X, g.Y).LineTo(h.X, h.Y).Close();
        c.DropShadow(path, 1.5f * k, 2f * k, 2.5f * k, Rgba.Black.WithAlpha(0.45f));
        c.Fill(path, Brush.Solid(Rgba.White));
        c.Stroke(path, 1.2f * k, Brush.Solid(Rgba.FromHex(0x151515)), LineCap.Round);
    }
}
