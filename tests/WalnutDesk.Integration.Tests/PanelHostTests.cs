using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class PanelPlacementTests
{
    private static readonly RectI Work = new(0, 0, 1920, 1040);

    [Fact]
    public void A_panel_sits_in_the_middle_a_little_above_the_centre()
    {
        var r = PanelPlacement.Place(PanelId.Calendar, new SizeI(900, 600), Work, 1f);
        Assert.Equal(510, r.X);
        Assert.Equal((int)((1040 - 600) * 0.46f), r.Y);
        Assert.Equal(new SizeI(900, 600), new SizeI(r.Width, r.Height));
    }

    [Fact]
    public void The_drawer_comes_out_of_the_bottom_edge()
    {
        var r = PanelPlacement.Place(PanelId.Drawer, new SizeI(1000, 420), Work, 1f);
        Assert.Equal(460, r.X);
        Assert.Equal(1040 - 420 - 10, r.Y);
        Assert.Equal(1040 - 420 - 15, PanelPlacement.Place(PanelId.Drawer, new SizeI(1000, 420), Work, 1.5f).Y);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1920, 40)]
    [InlineData(-1280, -200)]
    public void A_panel_stays_inside_the_free_part_of_the_monitor_wherever_that_is(int x, int y)
    {
        var work = new RectI(x, y, 1280, 700);
        foreach (var id in Enum.GetValues<PanelId>())
        {
            var r = PanelPlacement.Place(id, new SizeI(900, 600), work, 1f);
            Assert.True(r.Left >= work.Left && r.Top >= work.Top && r.Right <= work.Right && r.Bottom <= work.Bottom, $"{id} at {r} is not inside {work}.");
        }
    }

    [Fact]
    public void A_panel_bigger_than_the_monitor_is_made_to_fit_it()
    {
        var work = new RectI(100, 50, 640, 400);
        var r = PanelPlacement.Place(PanelId.Settings, new SizeI(5000, 4000), work, 1f);
        Assert.Equal(work, r);
        var none = PanelPlacement.Place(PanelId.Settings, new SizeI(0, -5), work, 1f);
        Assert.True(none.Width >= 1 && none.Height >= 1, "Never nothing at all.");
    }

    [Theory]
    [InlineData(0u, 1f)]
    [InlineData(96u, 1f)]
    [InlineData(120u, 1.25f)]
    [InlineData(144u, 1.5f)]
    [InlineData(288u, 3f)]
    [InlineData(5000u, 6f)]
    [InlineData(10u, 0.5f)]
    public void A_monitors_scale_follows_its_dots_to_the_inch(uint dpi, float expected)
    {
        Assert.True(Math.Abs(PanelPlacement.ScaleFor(dpi) - expected) < 1e-4f, $"{dpi} dpi gave {PanelPlacement.ScaleFor(dpi)}.");
    }

    [Fact]
    public void The_shadow_margin_grows_with_the_scale_and_is_never_nothing()
    {
        Assert.True(PanelPlacement.ShadowMargin(2f) > PanelPlacement.ShadowMargin(1f), "Larger on a larger screen.");
        Assert.True(PanelPlacement.ShadowMargin(0.1f) >= 8, "Never nothing.");
    }
}

/// <summary>A panel that does nothing but keep a record of what it was asked, so that what the host does for a panel can be seen exactly.</summary>
internal sealed class SpyPanel : IDeskPanel
{
    public SpyPanel(PanelId id) { Id = id; }

    public PanelId Id { get; }
    public string Title => "Spy";
    public Func<float, SizeI, SizeI> PreferredFn { get; set; } = (_, _) => new SizeI(400, 300);
    public readonly List<(SizeI Size, float Scale)> Resizes = new();
    public readonly List<PointerEvent> Pointers = new();
    public readonly List<KeyEvent> Keys = new();
    public readonly List<string> Texts = new();
    public readonly List<CompositionEvent> Compositions = new();
    public int Paints;
    public int Openings;
    public int Closings;
    public int Disposals;
    public uint Fill = 0xFF336699u;
    public Action<PointerEvent>? OnPointer;
    public Exception? ThrowOnPaint;
    public Exception? ThrowOnPrepare;
    public Exception? ThrowOnOpening;
    public Exception? ThrowOnDispose;
    public bool Opened;
    /// <summary>What the panel was asked to do, in order (resize, prepare, paint).</summary>
    public readonly List<string> Order = new();

    public SizeI PreferredSize(float scale, SizeI available) => PreferredFn(scale, available);

    public void Resize(SizeI size, float scale)
    {
        Resizes.Add((size, scale));
        Order.Add("resize");
    }

    public void Prepare()
    {
        Order.Add("prepare");
        if (ThrowOnPrepare is not null) throw ThrowOnPrepare;
    }

    public void Paint(PixelBuffer target)
    {
        Order.Add("paint");
        Paints++;
        if (ThrowOnPaint is not null) throw ThrowOnPaint;
        target.Clear(Fill);
    }

    public bool Pointer(PointerEvent e) { Pointers.Add(e); OnPointer?.Invoke(e); return true; }
    public bool Key(KeyEvent e) { Keys.Add(e); return true; }
    public bool Text(string text) { Texts.Add(text); return true; }
    public bool Composition(CompositionEvent e) { Compositions.Add(e); return true; }
    public CursorKind Cursor { get; set; } = CursorKind.Arrow;
    public RectI? CaretRect { get; set; }
    public bool IsAnimating => false;
    public bool DrawsOwnShadow { get; set; }
    public event Action? Invalidated;
    public event Action? CloseRequested;
    public event Action<string>? Announced;
    public void Invalidate() => Invalidated?.Invoke();
    public void RequestClose() => CloseRequested?.Invoke();
    public void Announce(string text) => Announced?.Invoke(text);

    public void Opening()
    {
        Openings++;
        Opened = true;
        if (ThrowOnOpening is not null) throw ThrowOnOpening;
    }

    public void Closed() { Closings++; Opened = false; }
    public IReadOnlyList<AccessibleNode> Accessible() => Array.Empty<AccessibleNode>();
    public void Dispose()
    {
        Disposals++;
        if (ThrowOnDispose is not null) throw ThrowOnDispose;
    }
}

public class PanelHostTests
{
    private sealed class ThrowingOverlays : IOverlayFactory
    {
        public IOverlay Create(OverlayRole role, string name) => throw new InvalidOperationException("no more windows");
    }

    private sealed class Rig : IDisposable
    {
        public readonly PanelHarness H;
        public readonly FakeOverlayFactory Overlays = new();
        public readonly MemoryLog Log = new();
        public readonly List<SpyPanel> Spies = new();
        public readonly List<PanelId> Opened = new();
        public readonly List<PanelId> Closed = new();
        public readonly List<string> Announced = new();
        public Func<float, SizeI, SizeI> Preferred = (_, _) => new SizeI(400, 300);
        public Func<PanelId, PanelServices, IDeskPanel>? Factory;
        public int Fps = 60;
        public readonly PanelHost Host;

        /// <param name="furniture">Gives the real panels their 3D furniture, drawn at once by this stand-in for the renderer.</param>
        public Rig(bool motion = false, bool real = false, IOverlayFactory? overlays = null, Func<StageScene, CancellationToken, int, PixelBuffer>? furniture = null)
        {
            H = furniture is null ? new PanelHarness() : new PanelHarness(furniture: true, furnitureRender: furniture);
            H.Animator.ReducedMotion = !motion;
            Host = new PanelHost(new PanelHostServices
            {
                Overlays = overlays ?? Overlays,
                Panels = H.Services,
                Log = Log,
                MaxFramesPerSecond = () => Fps,
                Factory = (id, services) =>
                {
                    if (Factory is not null) return Factory(id, services);
                    if (real) return PanelFactory.Create(id, services);
                    var spy = new SpyPanel(id) { PreferredFn = Preferred };
                    Spies.Add(spy);
                    return spy;
                },
            });
            Host.Opened += Opened.Add;
            Host.Closed += Closed.Add;
            Host.Announced += Announced.Add;
        }

        public static MonitorInfo Screen(int w = 1920, int h = 1040, int x = 0, int y = 0, uint dpi = 96) => new(1, "DISPLAY1", new RectI(x, y, w, h), new RectI(x, y, w, h), dpi, true);
        public SpyPanel Spy => Spies[^1];
        public FakeOverlay Layer => Overlays.Of(OverlayRole.Object).Single();
        public int Margin => PanelPlacement.ShadowMargin(1f);
        public void Settle() => H.Clock.Advance(50);
        public void Finish() { for (var i = 0; i < 40; i++) { H.Animator.Tick(0.05); H.Clock.Advance(20); } }
        public void Dispose() { Host.Dispose(); H.Dispose(); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- opening

    [Fact]
    public void A_panel_is_opened_in_a_layer_of_its_own_above_everything()
    {
        using var rig = new Rig();
        Assert.True(rig.Host.Open(PanelId.Calendar, Rig.Screen()));
        var layer = rig.Layer;
        var margin = rig.Margin;
        var rect = PanelPlacement.Place(PanelId.Calendar, new SizeI(400, 300), new RectI(0, 0, 1920, 1040), 1f);
        Assert.Equal(OverlayRole.Object, layer.Role);
        Assert.True(layer.IsVisible && layer.HasFocus, "Shown, and has the keyboard.");
        Assert.Equal(ZPlacement.Top, layer.Z);
        Assert.Equal(OverlayInput.Drawn, layer.Input);
        Assert.Equal(rect, rig.Host.Bounds);
        Assert.Equal(new RectI(rect.X - margin, rect.Y - margin, 400 + 2 * margin, 300 + 2 * margin), layer.Bounds);
        Assert.Equal(layer.Bounds.Width, layer.LastPicture!.Width);
        Assert.Equal(layer.Bounds.Height, layer.LastPicture!.Height);
        Assert.Equal(PanelId.Calendar, rig.Host.Current);
        Assert.True(rig.Host.IsOpen, "Open.");
        Assert.Equal("DISPLAY1", rig.Host.Monitor!.Name);
        Assert.Equal(1, rig.Spy.Openings);
        Assert.Equal(new[] { (new SizeI(400, 300), 1f) }, rig.Spy.Resizes.ToArray());
        Assert.Equal(new[] { PanelId.Calendar }, rig.Opened.ToArray());
    }

    [Fact]
    public void Opening_makes_a_sound_of_paper_and_the_drawer_one_of_wood()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Host.Open(PanelId.Drawer, Rig.Screen());
        Assert.Equal(new[] { DeskSound.Paper, DeskSound.Drawer }, rig.H.Actions.Sounds.ToArray());
    }

    [Fact]
    public void The_panel_has_a_soft_shadow_round_it()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        var w = layer.Bounds.Width;
        var h = layer.Bounds.Height;
        var m = rig.Margin;
        Assert.Equal(255, layer.AlphaAt(w / 2, h / 2));
        Assert.Equal(0x33, (int)((layer.LastPicture![w / 2, h / 2] >> 16) & 255));
        var below = layer.AlphaAt(w / 2, h - m + 6);
        Assert.True(below > 15 && below < 255, $"Shadow below the panel should be soft, was {below}.");
        Assert.True(layer.AlphaAt(0, 0) < 8, "The far corner of the margin is clear.");
        for (var x = 0; x < w; x += 7) Assert.True(layer.AlphaAt(x, h - 1) < 40, "The shadow fades out before the edge of the layer.");
    }

    [Fact]
    public void High_contrast_panels_have_no_shadow()
    {
        using var rig = new Rig();
        rig.H.Themes.Update(true, 1.0, true);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        var w = layer.Bounds.Width;
        var h = layer.Bounds.Height;
        var m = rig.Margin;
        for (var x = 0; x < w; x += 5) Assert.Equal(0, layer.AlphaAt(x, h - m + 6));
        for (var y = 0; y < h; y += 5) Assert.Equal(0, layer.AlphaAt(m - 6, y));
        Assert.Equal(255, layer.AlphaAt(w / 2, h / 2));
    }

    [Fact]
    public void A_panel_that_draws_its_own_shadow_is_not_given_the_soft_rectangle_under_it_and_is_again_when_it_stops()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        var w = layer.Bounds.Width;
        var h = layer.Bounds.Height;
        var m = rig.Margin;
        Assert.True(layer.AlphaAt(w / 2, h - m + 6) > 15, "an ordinary panel has the soft shadow below it");

        rig.Spy.DrawsOwnShadow = true;
        rig.Spy.Invalidate();
        rig.Settle();
        for (var x = 0; x < w; x += 5) Assert.Equal(0, layer.AlphaAt(x, h - m + 6));
        for (var y = 0; y < h; y += 5) Assert.Equal(0, layer.AlphaAt(m - 6, y));
        Assert.Equal(255, layer.AlphaAt(w / 2, h / 2));          // the panel's own picture is all there

        rig.Spy.DrawsOwnShadow = false;
        rig.Spy.Invalidate();
        rig.Settle();
        Assert.True(layer.AlphaAt(w / 2, h - m + 6) > 15, "back to a flat drawing, the shadow is back");
    }

    private static PixelBuffer MarkerPicture(StageScene scene, CancellationToken cancel, int threads)
    {
        var picture = new PixelBuffer(scene.Camera.Width, scene.Camera.Height);
        picture.Clear(0xFF00FF00u);
        return picture;
    }

    [Fact]
    public void A_real_panel_on_its_3D_furniture_has_no_soft_rectangle_under_it_and_a_flat_one_has()
    {
        foreach (var id in new[] { PanelId.Drawer, PanelId.Bookshelf, PanelId.Post, PanelId.Control })
        {
            using var solid = new Rig(real: true, furniture: MarkerPicture);
            Assert.True(solid.Host.Open(id, Rig.Screen()), id + " opens");
            var layer = solid.Layer;
            var w = layer.Bounds.Width;
            var h = layer.Bounds.Height;
            var m = solid.Margin;
            Assert.Equal(0xFF00FF00u, layer.LastPicture![m + 2, m + 2]);          // the 3D picture is on
            for (var x = 0; x < w; x += 9) Assert.Equal(0, layer.AlphaAt(x, h - m + 6));
            for (var y = 0; y < h; y += 9) Assert.Equal(0, layer.AlphaAt(m - 6, y));

            using var flat = new Rig(real: true, furniture: MarkerPicture);
            flat.H.Furniture!.Allowed = () => false;
            Assert.True(flat.Host.Open(id, Rig.Screen()), id + " opens flat");
            var plain = flat.Layer;
            Assert.NotEqual(0xFF00FF00u, plain.LastPicture![m + 2, m + 2]);
            Assert.True(plain.AlphaAt(plain.Bounds.Width / 2, plain.Bounds.Height - m + 6) > 15, id + " has the soft shadow under it when it is flat");
        }
    }

    [Fact]
    public void With_motion_on_a_panel_rises_and_fades_in()
    {
        using var rig = new Rig(motion: true);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        var rect = rig.Host.Bounds;
        var settled = new RectI(rect.X - rig.Margin, rect.Y - rig.Margin, 400 + 2 * rig.Margin, 300 + 2 * rig.Margin);
        Assert.Equal(0, layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2));
        rig.H.Animator.Tick(0.06);
        rig.Settle();
        var part = layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2);
        Assert.True(part > 0 && part < 255, $"Part of the way in the panel is partly there, alpha {part}.");
        Assert.True(layer.Bounds.Y > settled.Y, "And lower than where it ends up.");
        rig.Finish();
        Assert.Equal(255, layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2));
        Assert.Equal(settled, layer.Bounds);
    }

    [Fact]
    public void With_motion_off_a_panel_is_there_at_once()
    {
        using var rig = new Rig(motion: false);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        Assert.Equal(255, layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2));
        Assert.Equal(1, layer.Presents);
    }

    [Fact]
    public void A_panel_is_sized_for_the_monitor_it_is_on()
    {
        using var rig = new Rig();
        rig.Preferred = (scale, available) => new SizeI((int)(300 * scale), (int)(200 * scale));
        rig.Host.Open(PanelId.Memo, Rig.Screen(2560, 1400, 0, 0, 144));
        Assert.Equal(new[] { (new SizeI(450, 300), 1.5f) }, rig.Spy.Resizes.ToArray());
        Assert.Equal(PanelPlacement.ShadowMargin(1.5f), rig.Layer.Bounds.X < 0 ? 0 : rig.Host.Bounds.X - rig.Layer.Bounds.X);
    }

    [Fact]
    public void A_panel_asking_for_more_than_the_monitor_has_gets_the_monitor()
    {
        using var rig = new Rig();
        rig.Preferred = (_, _) => new SizeI(5000, 4000);
        rig.Host.Open(PanelId.Settings, Rig.Screen(800, 500));
        Assert.Equal(new SizeI(800, 500), rig.Spy.Resizes.Single().Size);
        Assert.Equal(new RectI(0, 0, 800, 500), rig.Host.Bounds);
    }

    [Fact]
    public void The_shelf_can_be_opened_at_its_index_book()
    {
        using var rig = new Rig(real: true);
        rig.H.Source.Add("Calculator");
        rig.H.Source.Add("Zip Tool");
        rig.H.LoadApps();
        Assert.True(rig.Host.Open(PanelId.Bookshelf, Rig.Screen(), new PanelOpenOptions { ShowAllApps = true }));
        Assert.True(rig.Host.Panel!.Accessible().Any(n => n.Name == "ALL APPS"), "The title of the index book is shown.");
        rig.Host.Open(PanelId.Bookshelf, Rig.Screen());
        Assert.False(rig.Host.Panel!.Accessible().Any(n => n.Name == "ALL APPS"), "Opened plainly it shows the binders.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pointer

    [Fact]
    public void The_pointer_reaches_the_panel_without_the_margin_of_the_shadow()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var m = rig.Margin;
        rig.Layer.SendPointer(PointerKind.Move, m + 50, m + 60);
        rig.Layer.SendPointer(PointerKind.Down, m + 50, m + 60, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Up, m + 50, m + 60, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Wheel, m + 10, m + 20, PointerButton.None, -120);
        Assert.Equal(new[] { PointerKind.Move, PointerKind.Down, PointerKind.Up, PointerKind.Wheel }, rig.Spy.Pointers.Select(p => p.Kind).ToArray());
        Assert.Equal(new[] { (50, 60), (50, 60), (50, 60), (10, 20) }, rig.Spy.Pointers.Select(p => (p.X, p.Y)).ToArray());
        Assert.Equal(-120, rig.Spy.Pointers[3].WheelDelta);
        Assert.Equal(PointerButton.Left, rig.Spy.Pointers[1].Button);
    }

    [Fact]
    public void The_cursor_is_the_panels_inside_it_and_an_arrow_outside()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var m = rig.Margin;
        rig.Spy.Cursor = CursorKind.Text;
        rig.Layer.SendPointer(PointerKind.Move, m + 30, m + 30);
        Assert.Equal(CursorKind.Text, rig.Layer.Cursor);
        rig.Layer.SendPointer(PointerKind.Move, 3, 3);
        Assert.Equal(CursorKind.Arrow, rig.Layer.Cursor);
    }

    [Fact]
    public void Leaving_the_panel_is_told_to_it_once_and_what_happens_in_the_shadow_is_not()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var m = rig.Margin;
        rig.Layer.SendPointer(PointerKind.Move, m + 30, m + 30);
        rig.Layer.SendPointer(PointerKind.Move, 4, 4);
        rig.Layer.SendPointer(PointerKind.Move, 6, 6);
        var kinds = rig.Spy.Pointers.Select(p => p.Kind).ToArray();
        Assert.Equal(new[] { PointerKind.Move, PointerKind.Leave }, kinds);
        rig.Layer.SendPointer(PointerKind.Move, m + 30, m + 30);
        rig.Layer.SendPointer(PointerKind.Leave, 0, 0);
        rig.Layer.SendPointer(PointerKind.Leave, 0, 0);
        Assert.Equal(new[] { PointerKind.Move, PointerKind.Leave, PointerKind.Move, PointerKind.Leave }, rig.Spy.Pointers.Select(p => p.Kind).ToArray());
    }

    [Fact]
    public void A_drag_that_leaves_the_panel_goes_on_reaching_it_until_the_button_is_let_go()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var m = rig.Margin;
        rig.Layer.SendPointer(PointerKind.Move, m + 20, m + 20);
        rig.Layer.SendPointer(PointerKind.Down, m + 20, m + 20, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Move, 2, 2);
        rig.Layer.SendPointer(PointerKind.Move, m + 600, m + 500);
        rig.Layer.SendPointer(PointerKind.Up, m + 600, m + 500, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Move, m + 700, m + 500);
        var moves = rig.Spy.Pointers.Where(p => p.Kind == PointerKind.Move).Select(p => (p.X, p.Y)).ToArray();
        Assert.Equal(new[] { (20, 20), (2 - m, 2 - m), (600, 500) }, moves);
        Assert.Equal(PointerKind.Up, rig.Spy.Pointers[^1].Kind);
        Assert.True(rig.Host.IsOpen, "Dragging out of the panel did not put it away.");
    }

    [Theory]
    [InlineData(PointerButton.Left, true)]
    [InlineData(PointerButton.Right, true)]
    [InlineData(PointerButton.Middle, false)]
    public void A_click_beside_the_panel_on_its_shadow_puts_it_away(PointerButton button, bool closes)
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Layer.SendPointer(PointerKind.Move, 3, 3);
        Assert.True(rig.Host.IsOpen, "Pointing at the shadow does nothing.");
        rig.Layer.SendPointer(PointerKind.Down, 3, 3, button);
        Assert.Equal(!closes, rig.Host.IsOpen);
        Assert.Empty(rig.Spy.Pointers.Where(p => p.Kind == PointerKind.Down));
    }

    [Fact]
    public void A_click_the_panel_does_not_use_leaves_it_open()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var m = rig.Margin;
        rig.Layer.Click(m + 100, m + 100);
        Assert.True(rig.Host.IsOpen, "Still open.");
        Assert.Empty(rig.Closed);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the keyboard and the input method

    [Fact]
    public void Keys_text_and_composition_reach_the_panel()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        rig.Layer.SendKey(Keys.A, mods: KeyModifiers.Control);
        rig.Layer.SendKey(Keys.A, down: false);
        rig.Layer.SendText("héllo 日本");
        var composing = new CompositionEvent("にほ", 1, null, false);
        rig.Layer.SendComposition(composing);
        rig.Layer.SendComposition(new CompositionEvent(string.Empty, 0, "日本", true));
        Assert.Equal(new[] { (Keys.A, true), (Keys.A, false) }, rig.Spy.Keys.Select(k => (k.VirtualKey, k.Down)).ToArray());
        Assert.Equal(KeyModifiers.Control, rig.Spy.Keys[0].Modifiers);
        Assert.Equal(new[] { "héllo 日本" }, rig.Spy.Texts.ToArray());
        Assert.Equal(2, rig.Spy.Compositions.Count);
        Assert.Equal(composing, rig.Spy.Compositions[0]);
    }

    [Fact]
    public void The_text_caret_is_where_the_panel_says_plus_the_margin()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        var m = rig.Margin;
        rig.Spy.CaretRect = new RectI(10, 20, 2, 16);
        rig.Layer.SendText("a");
        Assert.Equal(new RectI(10 + m, 20 + m, 2, 16), rig.Layer.Caret);
        rig.Spy.CaretRect = new RectI(30, 44, 2, 16);
        rig.Layer.SendComposition(new CompositionEvent("x", 1, null, false));
        Assert.Equal(new RectI(30 + m, 44 + m, 2, 16), rig.Layer.Caret);
    }

    [Fact]
    public void Escape_puts_a_real_panel_away()
    {
        using var rig = new Rig(real: true);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Layer.SendKey(Keys.Escape);
        rig.Layer.SendKey(Keys.Escape, down: false);
        Assert.False(rig.Host.IsOpen, "Escape closes the panel.");
        Assert.Equal(new[] { PanelId.Calendar }, rig.Closed.ToArray());
    }

    [Fact]
    public void A_panels_own_close_button_puts_it_away()
    {
        using var rig = new Rig(real: true);
        rig.Host.Open(PanelId.Control, Rig.Screen());
        var close = rig.Host.Panel!.Accessible().First(n => n.Name.StartsWith("Close", StringComparison.Ordinal));
        var b = close.VisibleBounds;
        rig.Layer.Click(rig.Margin + (int)(b.X + b.Width / 2), rig.Margin + (int)(b.Y + b.Height / 2));
        Assert.False(rig.Host.IsOpen, "The Close button closes the panel.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the keyboard going elsewhere

    [Fact]
    public void Losing_the_keyboard_puts_the_panel_away_but_not_while_it_is_still_coming_up()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Layer.SendFocusLost();
        Assert.True(rig.Host.IsOpen, "Windows is still deciding who is in front: it is not the person's choice.");
        Assert.True(rig.Layer.HasFocus, "The panel asks for the keyboard back.");
        rig.H.Clock.Advance(700);
        rig.Layer.SendFocusLost();
        Assert.False(rig.Host.IsOpen, "A little later it is the person who went elsewhere.");
        Assert.Equal(new[] { PanelId.Calendar }, rig.Closed.ToArray());
    }

    [Fact]
    public void A_layer_that_is_asked_to_close_closes()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Layer.SendCloseRequest();
        Assert.False(rig.Host.IsOpen, "Alt+F4 on the layer puts the panel away.");
    }

    [Fact]
    public void Events_that_arrive_after_the_panel_was_put_away_are_ignored()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var layer = rig.Layer;
        rig.Spy.RequestClose();
        Assert.False(rig.Host.IsOpen, "Closed.");
        var before = rig.Spy.Pointers.Count;
        layer.SendPointer(PointerKind.Move, 100, 100);
        layer.SendKey(Keys.A);
        layer.SendText("x");
        layer.SendFocusLost();
        layer.SendCloseRequest();
        Assert.Equal(before, rig.Spy.Pointers.Count);
        Assert.Empty(rig.Spy.Keys);
        Assert.Empty(rig.Spy.Texts);
        Assert.Equal(new[] { PanelId.Calendar }, rig.Closed.ToArray());
    }

    // ------------------------------------------------------------------------------------------------------------------------------- one at a time

    [Fact]
    public void Opening_another_panel_puts_the_first_away_at_once()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var first = rig.Spy;
        var firstLayer = rig.Layer;
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        Assert.Equal(PanelId.Memo, rig.Host.Current);
        Assert.Equal(1, first.Closings);
        Assert.Equal(1, first.Disposals);
        Assert.True(firstLayer.IsDisposed, "Its layer is gone.");
        Assert.Equal(new[] { PanelId.Calendar, PanelId.Memo }, rig.Opened.ToArray());
        Assert.Equal(new[] { PanelId.Calendar }, rig.Closed.ToArray());
        Assert.Equal(1, rig.Host.LayerCount);
        Assert.NotSame(firstLayer, rig.Layer);
    }

    [Fact]
    public void Toggling_puts_away_a_panel_that_is_open_and_opens_one_that_is_not()
    {
        using var rig = new Rig();
        Assert.True(rig.Host.Toggle(PanelId.Memo, Rig.Screen()));
        Assert.Equal(PanelId.Memo, rig.Host.Current);
        Assert.False(rig.Host.Toggle(PanelId.Memo, Rig.Screen()));
        Assert.Null(rig.Host.Current);
        Assert.True(rig.Host.Toggle(PanelId.Memo, Rig.Screen()));
        Assert.True(rig.Host.Toggle(PanelId.Clock, Rig.Screen()));
        Assert.Equal(PanelId.Clock, rig.Host.Current);
    }

    [Fact]
    public void A_panel_can_be_opened_again_while_the_last_one_is_still_fading()
    {
        using var rig = new Rig(motion: true);
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        rig.Finish();
        rig.Host.Close();
        Assert.Equal(2 - 1, rig.Host.LayerCount);
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        Assert.Equal(2, rig.Host.LayerCount);
        rig.Finish();
        Assert.Equal(1, rig.Host.LayerCount);
        Assert.Equal(PanelId.Memo, rig.Host.Current);
        Assert.Equal(1, rig.Overlays.Of(OverlayRole.Object).Count());
        Assert.Equal(1, rig.Spies[0].Disposals);
        Assert.Equal(0, rig.Spies[1].Disposals);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- closing

    [Fact]
    public void A_closed_panel_is_told_at_once_fades_out_and_is_then_let_go()
    {
        using var rig = new Rig(motion: true);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Finish();
        var layer = rig.Layer;
        var spy = rig.Spy;
        rig.Host.Close();
        Assert.Null(rig.Host.Current);
        Assert.Equal(1, spy.Closings);
        Assert.Equal(0, spy.Disposals);
        Assert.Equal(OverlayInput.None, layer.Input);
        Assert.True(layer.IsVisible, "Still on the screen while it fades.");
        Assert.Equal(1, rig.Host.LayerCount);
        var paints = spy.Paints;
        spy.Invalidate();
        rig.H.Animator.Tick(0.05);
        rig.Settle();
        Assert.Equal(paints, spy.Paints);
        var fading = layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2);
        Assert.True(fading < 255, "On its way out.");
        rig.Finish();
        Assert.Equal(1, spy.Disposals);
        Assert.True(layer.IsDisposed && !layer.IsVisible, "The layer is gone.");
        Assert.Equal(0, rig.Host.LayerCount);
        Assert.Equal(new[] { PanelId.Calendar }, rig.Closed.ToArray());
    }

    [Fact]
    public void A_panel_that_closes_itself_in_a_handler_is_not_let_go_in_the_middle_of_that_handler()
    {
        using var rig = new Rig(motion: false);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        var spy = rig.Spy;
        var disposedInside = -1;
        spy.OnPointer = e =>
        {
            if (e.Kind != PointerKind.Up) return;
            spy.RequestClose();
            disposedInside = spy.Disposals;
        };
        rig.Layer.Click(rig.Margin + 20, rig.Margin + 20);
        Assert.Equal(0, disposedInside);
        Assert.Null(rig.Host.Current);
        rig.Settle();
        Assert.Equal(1, spy.Disposals);
        Assert.Equal(1, spy.Closings);
    }

    [Fact]
    public void Closing_twice_or_with_nothing_open_does_nothing()
    {
        using var rig = new Rig();
        rig.Host.Close();
        rig.Host.Open(PanelId.Clock, Rig.Screen());
        rig.Host.Close();
        rig.Host.Close();
        rig.Settle();
        Assert.Equal(new[] { PanelId.Clock }, rig.Closed.ToArray());
        Assert.Equal(1, rig.Spy.Closings);
        Assert.Equal(1, rig.Spy.Disposals);
    }

    [Fact]
    public void Disposing_the_host_puts_everything_away()
    {
        var rig = new Rig(motion: true);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Finish();
        rig.Host.Close();
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        Assert.Equal(2, rig.Host.LayerCount);
        rig.Host.Dispose();
        Assert.Equal(0, rig.Overlays.Alive.Count());
        Assert.All(rig.Spies, s => Assert.Equal(1, s.Disposals));
        Assert.All(rig.Spies, s => Assert.Equal(1, s.Closings));
        Assert.False(rig.Host.Open(PanelId.Clock, Rig.Screen()), "Nothing can be opened afterwards.");
        rig.Host.Dispose();
        rig.H.Dispose();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- drawing again

    [Fact]
    public void When_a_panel_changes_it_is_drawn_again_once_however_often_it_said_so()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Settle();
        var paints = rig.Spy.Paints;
        var presents = rig.Layer.Presents;
        rig.Spy.Fill = 0xFFAA2222u;
        for (var i = 0; i < 10; i++) rig.Spy.Invalidate();
        rig.Settle();
        Assert.Equal(paints + 1, rig.Spy.Paints);
        Assert.Equal(presents + 1, rig.Layer.Presents);
        Assert.Equal(0xAA, (int)((rig.Layer.LastPicture![rig.Layer.Bounds.Width / 2, rig.Layer.Bounds.Height / 2] >> 16) & 255));
    }

    [Fact]
    public void A_panel_that_changes_all_the_time_is_drawn_no_faster_than_the_quality_allows()
    {
        int Paints(int fps)
        {
            using var rig = new Rig();
            rig.Fps = fps;
            rig.Host.Open(PanelId.Calendar, Rig.Screen());
            rig.Settle();
            var before = rig.Spy.Paints;
            for (var i = 0; i < 25; i++)
            {
                rig.Spy.Invalidate();
                rig.H.Clock.Advance(16);
            }
            return rig.Spy.Paints - before;
        }
        Assert.True(Paints(10) <= 5, "Ten a second.");
        Assert.True(Paints(60) >= 18, "Sixty a second.");
    }

    [Fact]
    public void What_a_panel_announces_is_passed_on()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Spy.Announce("Saved.");
        Assert.Equal(new[] { "Saved." }, rig.Announced.ToArray());
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the monitor changing

    [Fact]
    public void A_panel_is_fitted_again_when_its_monitor_changes()
    {
        using var rig = new Rig();
        rig.Preferred = (scale, _) => new SizeI((int)(400 * scale), (int)(300 * scale));
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Host.Refit(Rig.Screen(1280, 720, 0, 0, 144));
        rig.Settle();
        Assert.Equal((new SizeI(600, 450), 1.5f), rig.Spy.Resizes[^1]);
        var rect = PanelPlacement.Place(PanelId.Calendar, new SizeI(600, 450), new RectI(0, 0, 1280, 720), 1.5f);
        var m = PanelPlacement.ShadowMargin(1.5f);
        Assert.Equal(rect, rig.Host.Bounds);
        Assert.Equal(new RectI(rect.X - m, rect.Y - m, 600 + 2 * m, 450 + 2 * m), rig.Layer.Bounds);
        Assert.Equal(rig.Layer.Bounds.Width, rig.Layer.LastPicture!.Width);
    }

    [Fact]
    public void A_refit_that_changes_nothing_does_not_resize_the_panel()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Host.Refit(Rig.Screen());
        rig.Settle();
        Assert.Single(rig.Spy.Resizes);
    }

    [Fact]
    public void Larger_writing_asks_an_open_panel_for_its_new_size()
    {
        using var rig = new Rig();
        rig.Preferred = (_, _) => new SizeI((int)(400 * rig.H.Themes.Current.TextScale), 300);
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.H.Themes.Update(false, 1.5, true);
        rig.Settle();
        Assert.Equal(600, rig.Spy.Resizes[^1].Size.Width);
        Assert.Equal(600, rig.Host.Bounds.Width);
    }

    [Fact]
    public void Refitting_with_no_panel_open_does_nothing()
    {
        using var rig = new Rig();
        rig.Host.Refit(Rig.Screen());
        rig.H.Themes.Update(true, 1.0, true);
        Assert.Equal(0, rig.Host.LayerCount);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- when something goes wrong

    [Fact]
    public void A_panel_that_cannot_be_made_is_reported_and_leaves_nothing_behind()
    {
        using var rig = new Rig();
        rig.Factory = (_, _) => throw new InvalidOperationException("no such panel");
        Assert.False(rig.Host.Open(PanelId.Calendar, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "make.failed"), "The failure is on record.");
        Assert.Empty(rig.Overlays.Created);
        Assert.Null(rig.Host.Current);
        Assert.Empty(rig.Opened);
    }

    [Fact]
    public void When_no_layer_can_be_made_the_panel_is_let_go()
    {
        using var rig = new Rig(overlays: new ThrowingOverlays());
        Assert.False(rig.Host.Open(PanelId.Calendar, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "layer.failed"), "The failure is on record.");
        Assert.Equal(1, rig.Spy.Disposals);
        Assert.Null(rig.Host.Current);
    }

    [Fact]
    public void A_panel_that_cannot_be_opened_is_put_away_as_one_that_was()
    {
        using var rig = new Rig();
        rig.Factory = (id, _) =>
        {
            var spy = new SpyPanel(id) { ThrowOnOpening = new InvalidOperationException("broken") };
            rig.Spies.Add(spy);
            return spy;
        };
        Assert.False(rig.Host.Open(PanelId.Calendar, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "open.failed"), "The failure is on record.");
        Assert.Equal(1, rig.Spy.Closings);
        Assert.Equal(1, rig.Spy.Disposals);
        Assert.True(rig.Overlays.Created.Single().IsDisposed, "The layer is let go.");
        Assert.Null(rig.Host.Current);
        Assert.Empty(rig.Opened);
    }

    [Fact]
    public void A_panel_that_cannot_paint_itself_the_first_time_is_not_shown()
    {
        using var rig = new Rig();
        rig.Factory = (id, _) =>
        {
            var spy = new SpyPanel(id) { ThrowOnPaint = new InvalidOperationException("cannot paint") };
            rig.Spies.Add(spy);
            return spy;
        };
        Assert.False(rig.Host.Open(PanelId.Calendar, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "panel.failed"), "The failure is on record.");
        Assert.Equal(1, rig.Spy.Closings);
        Assert.Equal(1, rig.Spy.Disposals);
        Assert.True(rig.Overlays.Created.Single().IsDisposed && !rig.Overlays.Created.Single().IsVisible, "Nothing was shown.");
    }

    [Fact]
    public void A_panel_that_fails_while_it_is_open_is_logged_and_put_away_without_harming_the_desk()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Spy.OnPointer = _ => throw new InvalidOperationException("bug in the panel");
        rig.Layer.SendPointer(PointerKind.Move, rig.Margin + 10, rig.Margin + 10);
        Assert.True(rig.Log.Has("Panels", "panel.failed"), "The failure is on record.");
        rig.Settle();
        Assert.Null(rig.Host.Current);
        Assert.Equal(1, rig.Spy.Closings);
        Assert.Equal(1, rig.Spy.Disposals);
        Assert.Equal(1, rig.Log.Snapshot().Count(e => e.Area == "Panels" && e.Event == "panel.failed"));
    }

    [Fact]
    public void A_panel_that_fails_when_it_is_drawn_again_is_put_away()
    {
        using var rig = new Rig();
        rig.Host.Open(PanelId.Calendar, Rig.Screen());
        rig.Spy.ThrowOnPaint = new InvalidOperationException("cannot paint now");
        rig.Spy.Invalidate();
        rig.Settle();
        rig.Settle();
        Assert.True(rig.Log.Has("Panels", "panel.failed"), "The failure is on record.");
        Assert.Null(rig.Host.Current);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- warming up the wood

    [Fact]
    public void Warming_up_paints_the_panel_once_and_lets_it_go_without_showing_anything()
    {
        using var rig = new Rig();
        Assert.True(rig.Host.WarmUp(PanelId.Drawer, Rig.Screen()));
        var spy = rig.Spy;
        Assert.Equal(PanelId.Drawer, spy.Id);
        Assert.Equal(1, spy.Paints);
        Assert.Equal(new[] { (new SizeI(400, 300), 1f) }, spy.Resizes.ToArray());
        Assert.Equal(0, spy.Openings);
        Assert.Equal(1, spy.Disposals);
        Assert.Empty(rig.Overlays.Created);
        Assert.Empty(rig.Opened);
        Assert.Empty(rig.H.Actions.Sounds);
        Assert.False(rig.Host.IsOpen);
        Assert.Null(rig.Host.Current);
    }

    [Fact]
    public void Warming_up_has_the_panel_read_what_it_will_show_after_it_is_sized_and_before_it_is_painted()
    {
        using var rig = new Rig();
        Assert.True(rig.Host.WarmUp(PanelId.Control, Rig.Screen()));
        Assert.Equal(new[] { "resize", "prepare", "paint" }, rig.Spy.Order.ToArray());
        Assert.Equal(0, rig.Spy.Openings);
        Assert.Equal(1, rig.Spy.Disposals);
    }

    [Fact]
    public void A_panel_that_cannot_get_ready_for_warming_up_is_logged_and_let_go_unpainted()
    {
        using var rig = new Rig();
        rig.Factory = (id, _) =>
        {
            var spy = new SpyPanel(id) { ThrowOnPrepare = new InvalidOperationException("cannot read the computer") };
            rig.Spies.Add(spy);
            return spy;
        };
        Assert.False(rig.Host.WarmUp(PanelId.Control, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "warmup.failed"), "The failure is on record.");
        Assert.Equal(0, rig.Spy.Paints);
        Assert.Equal(1, rig.Spy.Disposals);
    }

    [Fact]
    public void Warming_up_asks_for_the_size_and_scale_of_the_screen_and_never_makes_the_panel_bigger_than_it()
    {
        using var rig = new Rig();
        (float Scale, SizeI Available)? asked = null;
        rig.Preferred = (scale, available) =>
        {
            asked = (scale, available);
            return new SizeI(5000, 3000);
        };
        Assert.True(rig.Host.WarmUp(PanelId.Bookshelf, Rig.Screen(800, 600, dpi: 144)));
        Assert.NotNull(asked);
        Assert.True(Math.Abs(asked!.Value.Scale - 1.5f) < 1e-4f, $"Asked at {asked.Value.Scale}.");
        Assert.Equal(new SizeI(800, 600), asked.Value.Available);
        Assert.Equal(new[] { (new SizeI(800, 600), 1.5f) }, rig.Spy.Resizes.ToArray());
    }

    [Fact]
    public void Warming_up_a_real_panel_makes_the_wood_so_that_the_first_opening_is_quicker()
    {
        using var rig = new Rig(real: true);
        var screen = Rig.Screen();
        foreach (var id in new[] { PanelId.Drawer, PanelId.Bookshelf, PanelId.Control })
        {
            Assert.True(rig.Host.WarmUp(id, screen), $"{id} could not be warmed up.");
            Assert.False(rig.Host.IsOpen);
        }
        Assert.Empty(rig.Overlays.Created);
        Assert.False(rig.Log.Snapshot().Any(e => e.Level >= LogLevel.Warn), "Nothing should have gone wrong.");
        Assert.True(rig.Host.Open(PanelId.Drawer, screen), "And the drawer still opens afterwards.");
    }

    [Fact]
    public void A_panel_that_cannot_be_made_for_warming_up_is_logged_and_nothing_is_left_behind()
    {
        using var rig = new Rig();
        rig.Factory = (_, _) => throw new InvalidOperationException("no wood");
        Assert.False(rig.Host.WarmUp(PanelId.Drawer, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "warmup.failed"), "The failure is on record.");
        Assert.Empty(rig.Overlays.Created);
    }

    [Fact]
    public void A_panel_that_cannot_paint_while_warming_up_is_logged_and_still_let_go()
    {
        using var rig = new Rig();
        rig.Factory = (id, _) =>
        {
            var spy = new SpyPanel(id) { ThrowOnPaint = new InvalidOperationException("cannot paint") };
            rig.Spies.Add(spy);
            return spy;
        };
        Assert.False(rig.Host.WarmUp(PanelId.Control, Rig.Screen()));
        Assert.True(rig.Log.Has("Panels", "warmup.failed"), "The failure is on record.");
        Assert.Equal(1, rig.Spy.Disposals);
    }

    [Fact]
    public void A_panel_that_fails_to_be_let_go_after_warming_up_is_only_logged()
    {
        using var rig = new Rig();
        rig.Factory = (id, _) =>
        {
            var spy = new SpyPanel(id) { ThrowOnDispose = new InvalidOperationException("stuck") };
            rig.Spies.Add(spy);
            return spy;
        };
        Assert.True(rig.Host.WarmUp(PanelId.Drawer, Rig.Screen()), "It was painted; letting it go is only logged.");
        Assert.True(rig.Log.Has("Panels", "warmup.dispose.failed"), "The failure is on record.");
    }

    [Fact]
    public void A_host_that_has_been_let_go_makes_nothing()
    {
        using var rig = new Rig();
        rig.Host.Dispose();
        Assert.False(rig.Host.WarmUp(PanelId.Drawer, Rig.Screen()));
        Assert.Empty(rig.Spies);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the real panels

    [Theory]
    [InlineData(1920, 1040, 96u)]
    [InlineData(640, 400, 96u)]
    [InlineData(2560, 1400, 144u)]
    public void Every_real_panel_opens_on_every_kind_of_screen_and_Escape_puts_it_away(int w, int h, uint dpi)
    {
        using var rig = new Rig(real: true);
        rig.H.Source.Add("Calculator");
        rig.H.LoadApps();
        var screen = Rig.Screen(w, h, 0, 0, dpi);
        foreach (var id in Enum.GetValues<PanelId>())
        {
            Assert.True(rig.Host.Open(id, screen), $"{id} did not open.");
            var layer = rig.Layer;
            var work = screen.WorkArea;
            Assert.True(layer.IsVisible, $"{id} is not shown.");
            Assert.True(rig.Host.Bounds.Left >= work.Left && rig.Host.Bounds.Top >= work.Top && rig.Host.Bounds.Right <= work.Right && rig.Host.Bounds.Bottom <= work.Bottom, $"{id} at {rig.Host.Bounds} is outside {work}.");
            Assert.Equal(255, layer.AlphaAt(layer.Bounds.Width / 2, layer.Bounds.Height / 2));
            Assert.True(layer.LastPicture!.Pixels.Count(p => (p >> 24) == 255) > rig.Host.Bounds.Width * rig.Host.Bounds.Height / 2, $"{id} is mostly empty.");
            rig.Layer.SendKey(Keys.Escape);
            rig.Layer.SendKey(Keys.Escape, down: false);
            Assert.False(rig.Host.IsOpen, $"Escape did not put {id} away.");
            rig.Settle();
        }
        Assert.False(rig.Log.Snapshot().Any(e => e.Level >= LogLevel.Warn), "Nothing should have gone wrong: " + string.Join("; ", rig.Log.Snapshot().Where(e => e.Level >= LogLevel.Warn).Select(e => e.ToString())));
    }

    [Fact]
    public void Typing_into_the_memo_pad_through_its_layer_is_kept_when_it_is_put_away()
    {
        using var rig = new Rig(real: true);
        rig.Host.Open(PanelId.Memo, Rig.Screen());
        var m = rig.Margin;
        var page = rig.Host.Panel!.Accessible().First(n => n.Name == "Memo text");
        var b = page.VisibleBounds;
        rig.Layer.Click(m + (int)(b.X + b.Width / 2), m + (int)(b.Y + b.Height / 2));
        rig.Layer.SendText("Buy walnut oil");
        Assert.True(rig.H.Memo.HasUnsavedChanges, "Typed, but not yet written down.");
        rig.Host.Close();
        Assert.False(rig.H.Memo.HasUnsavedChanges, "Putting the pad away writes the note down at once, without waiting for the timer.");
        Assert.Contains("Buy walnut oil", rig.H.Memo.Current.Text);
    }
}
