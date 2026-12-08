using System.Numerics;
using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>Pictures of the room, drawn once for the whole test run (drawing is the slow part).</summary>
internal static class DeskFrames
{
    private static readonly Dictionary<(int, int, QualityMode), RoomFrame> Made = new();

    public static RoomFrame Get(int width, int height, QualityMode mode = QualityMode.Medium)
    {
        lock (Made)
        {
            if (Made.TryGetValue((width, height, mode), out var hit)) return hit;
            var clock = new FakeScheduler();
            using var service = new RoomService(clock, TestFonts.Get(), null, null, work => work(), TimeSpan.Zero, cacheLimit: 1, threads: 2);
            RoomFrame? last = null;
            service.Ready += f => last = f;
            service.Request("T", RoomSpec.From(DeskSettings.Defaults, QualityProfile.For(mode), new SizeI(width, height)), new ConsoleReading(21, 41, 20, true, 60, false));
            clock.Drain();
            if (last is null || last.IsDraft) throw new InvalidOperationException("The room was not drawn.");
            Made[(width, height, mode)] = last;
            return last;
        }
    }
}

public class ResamplerTests
{
    private static PixelBuffer Gradient(int w, int h)
    {
        var p = new PixelBuffer(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                p[x, y] = 0xFF000000u | ((uint)(x * 255 / Math.Max(1, w - 1)) << 16) | ((uint)(y * 255 / Math.Max(1, h - 1)) << 8) | (uint)((x + y) % 256);
        return p;
    }

    private static PixelBuffer Whole(PixelBuffer src, int w, int h, RectF? source = null)
    {
        var dest = new PixelBuffer(w, h);
        Resampler.Fill(src, source ?? new RectF(0, 0, src.Width, src.Height), dest);
        return dest;
    }

    [Fact]
    public void The_whole_picture_at_its_own_size_is_copied_exactly()
    {
        var src = Gradient(37, 23);
        var dest = Whole(src, 37, 23);
        Assert.Equal(src.Pixels, dest.Pixels);
    }

    [Theory]
    [InlineData(0, 0, 40, 30)]
    [InlineData(-50, -20, 300, 200)]
    [InlineData(10.5, 3.25, 7.3, 4.9)]
    [InlineData(55, 25, 90, 90)]
    public void A_flat_colour_stays_flat_wherever_and_however_far_in_it_looks(double x, double y, double w, double h)
    {
        var src = new PixelBuffer(40, 30);
        src.Clear(0xFF3A5C7Du);
        var dest = Whole(src, 64, 48, new RectF((float)x, (float)y, (float)w, (float)h));
        Assert.True(dest.Pixels.All(p => p == 0xFF3A5C7Du), "Mixing a colour with itself must give the same colour.");
    }

    [Fact]
    public void A_ramp_stays_a_ramp_when_it_is_stretched()
    {
        var src = new PixelBuffer(64, 4);
        for (var y = 0; y < 4; y++)
            for (var x = 0; x < 64; x++) src[x, y] = 0xFF000000u | ((uint)(x * 4) << 16);
        var dest = Whole(src, 256, 4);
        var red = Enumerable.Range(0, 256).Select(x => (int)((dest[x, 1] >> 16) & 255)).ToList();
        for (var x = 1; x < red.Count; x++) Assert.True(red[x] >= red[x - 1], $"The ramp went down at column {x}.");
        Assert.True(red[0] <= 2 && red[^1] >= 250, "The ramp should run from nothing to nearly full.");
        Assert.True(Math.Abs(red[128] - 128) <= 6, "The middle should be about half way.");
    }

    [Fact]
    public void A_part_of_the_picture_is_stretched_over_the_whole_target()
    {
        var src = new PixelBuffer(100, 20);
        for (var y = 0; y < 20; y++)
            for (var x = 0; x < 100; x++) src[x, y] = x < 50 ? 0xFFFF0000u : 0xFF0000FFu;
        var left = Whole(src, 80, 20, new RectF(0, 0, 50, 20));
        var right = Whole(src, 80, 20, new RectF(50, 0, 50, 20));
        for (var x = 0; x < 76; x++) Assert.Equal(0xFFFF0000u, left[x, 10]);
        for (var x = 4; x < 80; x++) Assert.Equal(0xFF0000FFu, right[x, 10]);
    }

    [Fact]
    public void Looking_beyond_the_picture_repeats_its_edge()
    {
        var src = Gradient(20, 20);
        var dest = Whole(src, 10, 10, new RectF(-40, -40, 20, 20));
        Assert.True(dest.Pixels.All(p => p == src[0, 0]), "Everything left of and above the picture is the corner pixel.");
        var far = Whole(src, 10, 10, new RectF(100, 100, 20, 20));
        Assert.True(far.Pixels.All(p => p == src[19, 19]), "Everything right of and below the picture is the other corner.");
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(5, 5, -3, 4)]
    [InlineData(double.NaN, 0, 10, 10)]
    public void A_view_that_makes_no_sense_shows_the_whole_picture(double x, double y, double w, double h)
    {
        var src = Gradient(30, 18);
        var expected = Whole(src, 45, 27);
        var got = Whole(src, 45, 27, new RectF((float)x, (float)y, (float)w, (float)h));
        Assert.Equal(expected.Pixels, got.Pixels);
    }

    [Fact]
    public void Working_out_only_an_area_gives_the_same_pixels_there_and_leaves_the_rest_alone()
    {
        var src = Gradient(60, 40);
        var view = new RectF(7, 3, 33, 21);
        var full = Whole(src, 90, 60, view);
        var dest = new PixelBuffer(90, 60);
        dest.Clear(0xFF123456u);
        var area = new RectI(10, 5, 31, 17);
        Resampler.Fill(src, view, dest, area);
        for (var y = 0; y < 60; y++)
            for (var x = 0; x < 90; x++)
                Assert.Equal(area.Contains(x, y) ? full[x, y] : 0xFF123456u, dest[x, y]);
    }

    [Theory]
    [InlineData(-30, -30, 20, 20)]
    [InlineData(100, 100, 10, 10)]
    [InlineData(10, 10, 0, 0)]
    [InlineData(10, 10, -5, 4)]
    public void An_area_outside_the_target_or_without_size_changes_nothing(int x, int y, int w, int h)
    {
        var src = Gradient(20, 20);
        var dest = new PixelBuffer(30, 30);
        dest.Clear(0xFF010203u);
        Resampler.Fill(src, new RectF(0, 0, 20, 20), dest, new RectI(x, y, w, h));
        Assert.True(dest.Pixels.All(p => p == 0xFF010203u), "No pixel should have been touched.");
    }

    [Fact]
    public void Big_areas_come_out_the_same_as_small_ones()
    {
        // more than 60000 pixels are done on all the cores at once; strips of a few thousand are done one after another
        var src = Gradient(200, 120);
        var view = new RectF(11.5f, 4.25f, 130f, 80f);
        var big = Whole(src, 400, 300, view);
        var strips = new PixelBuffer(400, 300);
        for (var y = 0; y < 300; y += 10) Resampler.Fill(src, view, strips, new RectI(0, y, 400, 10));
        Assert.Equal(big.Pixels, strips.Pixels);
    }

    [Fact]
    public void Nothing_to_draw_from_or_to_is_harmless()
    {
        var src = Gradient(10, 10);
        Resampler.Fill(src, new RectF(0, 0, 10, 10), new PixelBuffer(0, 0));
        Resampler.Fill(new PixelBuffer(0, 0), new RectF(0, 0, 10, 10), new PixelBuffer(5, 5));
        var dest = new PixelBuffer(5, 5);
        Resampler.Fill(new PixelBuffer(0, 5), new RectF(0, 0, 1, 1), dest);
        Assert.True(dest.Pixels.All(p => p == 0u), "Nothing should have been drawn.");
    }

    [Fact]
    public void Transparency_is_mixed_along_with_the_colour()
    {
        var src = new PixelBuffer(2, 1);
        src[0, 0] = 0xFF000000u;
        src[1, 0] = 0x00000000u;
        var dest = Whole(src, 4, 1);
        var alpha = Enumerable.Range(0, 4).Select(x => (int)(dest[x, 0] >> 24)).ToList();
        Assert.True(alpha[0] >= alpha[1] && alpha[1] >= alpha[2] && alpha[2] >= alpha[3], "Alpha should fade from opaque to clear.");
        Assert.Equal(255, alpha[0]);
        Assert.Equal(0, alpha[3]);
    }
}

public class WoodSwatchTests
{
    private static PixelBuffer Wood(int w = 100, int h = 80, int seed = 1, GrainDirection dir = GrainDirection.Vertical) => WoodSwatch.Render(w, h, 22f, seed, 0.45f, 1f, dir);

    [Fact]
    public void A_swatch_made_once_is_kept_for_the_next_time()
    {
        WoodSwatch.ForgetAll();
        var a = Wood();
        Assert.Same(a, Wood());
        Assert.Equal(1, WoodSwatch.KeptCount);
        WoodSwatch.ForgetAll();
        var again = Wood();
        Assert.NotSame(a, again);
        Assert.Equal(a.Pixels, again.Pixels);
    }

    [Fact]
    public void Other_wood_is_another_picture_of_the_size_asked_for()
    {
        WoodSwatch.ForgetAll();
        var a = Wood();
        foreach (var other in new[] { Wood(101, 80), Wood(100, 81), Wood(seed: 2), Wood(dir: GrainDirection.Horizontal) })
        {
            Assert.NotSame(a, other);
            Assert.NotEqual(a.Pixels.Length, 0);
        }
        Assert.Equal(new SizeI(101, 80), new SizeI(Wood(101, 80).Width, Wood(101, 80).Height));
        Assert.True(Differ(a, Wood(seed: 2)), "A different seed grows different grain.");
        Assert.True(Differ(Wood(), Wood(dir: GrainDirection.Horizontal)), "And the grain runs another way.");
        Assert.Equal(5, WoodSwatch.KeptCount);
    }

    private static bool Differ(PixelBuffer a, PixelBuffer b)
    {
        for (var i = 0; i < Math.Min(a.Pixels.Length, b.Pixels.Length); i++) if (a.Pixels[i] != b.Pixels[i]) return true;
        return false;
    }

    [Fact]
    public void A_swatch_is_solid_and_lit_from_above()
    {
        WoodSwatch.ForgetAll();
        var w = WoodSwatch.Render(160, 120, 22f, 7, 0.45f, 1f, GrainDirection.Vertical, 1.15f, 0.8f);
        Assert.True(w.Pixels.All(p => (p >> 24) == 255), "Wholly opaque.");
        double Brightness(int from, int to)
        {
            double sum = 0;
            for (var y = from; y < to; y++)
                for (var x = 0; x < w.Width; x++) sum += ((w[x, y] >> 16) & 255) + ((w[x, y] >> 8) & 255) + (w[x, y] & 255);
            return sum / ((to - from) * w.Width);
        }
        Assert.True(Brightness(0, 20) > Brightness(100, 120) * 1.1, "Lighter at the top than at the bottom.");
    }

    [Fact]
    public void Big_swatches_made_on_many_cores_come_out_the_same_every_time()
    {
        WoodSwatch.ForgetAll();
        var a = WoodSwatch.Render(300, 200, 22f, 3, 0.4f, 1f, GrainDirection.Horizontal);
        WoodSwatch.ForgetAll();
        var b = WoodSwatch.Render(300, 200, 22f, 3, 0.4f, 1f, GrainDirection.Horizontal);
        Assert.NotSame(a, b);
        Assert.Equal(a.Pixels, b.Pixels);
    }

    [Fact]
    public void Only_so_much_memory_is_used_by_kept_swatches_and_the_oldest_go_first()
    {
        var was = WoodSwatch.Budget;
        try
        {
            WoodSwatch.ForgetAll();
            WoodSwatch.Budget = 70_000;      // a 100 x 80 swatch is 32 000 bytes
            var a = Wood(seed: 1);
            Wood(seed: 2);
            Assert.Equal(2, WoodSwatch.KeptCount);
            var c = Wood(seed: 3);
            Assert.Equal(2, WoodSwatch.KeptCount);
            Assert.Same(c, Wood(seed: 3));
            Assert.NotSame(a, Wood(seed: 1));
            Assert.Equal(2, WoodSwatch.KeptCount);
            WoodSwatch.Budget = 1;
            var big = Wood(120, 90, seed: 4);
            Assert.Equal(1, WoodSwatch.KeptCount);
            Assert.Same(big, Wood(120, 90, seed: 4));
        }
        finally
        {
            WoodSwatch.Budget = was;
            WoodSwatch.ForgetAll();
        }
    }

    [Fact]
    public void A_size_that_makes_no_sense_is_made_sensible()
    {
        WoodSwatch.ForgetAll();
        var tiny = WoodSwatch.Render(0, -4);
        Assert.Equal(new SizeI(1, 1), new SizeI(tiny.Width, tiny.Height));
    }
}

public class CameraRigTests
{
    private static readonly SizeI Screen = new(1920, 1080);

    private sealed class Rig
    {
        public readonly Animator Animator = new();
        public readonly CameraRig Camera;
        public int Changes;

        public Rig(bool reduced = false)
        {
            Animator.ReducedMotion = reduced;
            Camera = new CameraRig(Animator, () => Changes++);
            Camera.Fit(Screen);
        }

        public void Finish() { for (var i = 0; i < 400 && Animator.IsAnimating; i++) Animator.Tick(0.05); }
    }

    private static readonly RectF OnTheRight = new(1500, 100, 300, 200);

    [Fact]
    public void At_first_the_whole_screen_is_in_view()
    {
        var rig = new Rig();
        Assert.Equal(new RectF(0, 0, 1920, 1080), rig.Camera.Visible);
        Assert.True(rig.Camera.IsAtRest && !rig.Camera.IsMoving, "At rest, not moving.");
        Assert.True(Math.Abs(rig.Camera.Zoom - 1f) < 1e-5f, "No magnification at rest.");
        Assert.Equal(Screen, rig.Camera.Screen);
    }

    [Fact]
    public void Looking_at_something_moves_in_and_looking_at_the_desk_moves_back()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        Assert.True(rig.Camera.IsMoving && !rig.Camera.IsAtRest, "The camera is on its way.");
        rig.Animator.Tick(0.1);
        Assert.True(rig.Camera.Zoom > 1f && rig.Camera.Zoom < CameraRig.DefaultZoom, "Part of the way in.");
        rig.Finish();
        Assert.True(Math.Abs(rig.Camera.Zoom - CameraRig.DefaultZoom) < 1e-3f, "All the way in.");
        Assert.False(rig.Camera.IsMoving, "Arrived.");
        rig.Camera.Rest();
        rig.Finish();
        Assert.True(rig.Camera.IsAtRest, "Back at rest.");
        Assert.Equal(new RectF(0, 0, 1920, 1080), rig.Camera.Visible);
    }

    [Fact]
    public void The_view_never_leaves_the_picture()
    {
        foreach (var target in new[] { new RectF(0, 0, 40, 40), new RectF(1880, 0, 40, 40), new RectF(0, 1040, 40, 40), new RectF(1880, 1040, 40, 40), new RectF(960, 540, 10, 10) })
        {
            foreach (var zoom in new[] { 1f, 1.22f, 2f, 3f })
            {
                var rig = new Rig();
                rig.Camera.Focus(target, zoom, pull: 1f);
                rig.Finish();
                var v = rig.Camera.Visible;
                Assert.True(v.X >= -0.01f && v.Y >= -0.01f && v.Right <= 1920.01f && v.Bottom <= 1080.01f, $"View {v} left the screen for {target} at zoom {zoom}.");
                Assert.True(Math.Abs(v.Width / v.Height - 1920f / 1080f) < 0.001f, "The view keeps the screen's shape.");
            }
        }
    }

    [Fact]
    public void The_thing_looked_at_is_drawn_towards_the_middle()
    {
        var rig = new Rig();
        var before = rig.Camera.ToScreen(OnTheRight.Center);
        rig.Camera.Focus(OnTheRight);
        rig.Finish();
        var after = rig.Camera.ToScreen(OnTheRight.Center);
        var middle = new Vector2(960, 540);
        Assert.True(Vector2.Distance(after, middle) < Vector2.Distance(before, middle), "It should now be nearer the middle of the screen.");
        Assert.True(OnTheRight.Width * rig.Camera.Zoom > OnTheRight.Width, "And bigger.");
    }

    [Fact]
    public void A_new_move_starts_from_wherever_the_last_one_had_got_to()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        rig.Animator.Tick(0.2);
        var middle = rig.Camera.Visible;
        rig.Camera.Rest();
        Assert.Equal(middle, rig.Camera.Visible);
        rig.Animator.Tick(0.05);
        Assert.True(rig.Camera.Zoom < 1f / (middle.Width / 1920f) + 1e-4f && rig.Camera.Zoom > 1f, "Heading back, not jumping.");
        rig.Finish();
        Assert.True(rig.Camera.IsAtRest, "Back at rest in the end.");
    }

    [Fact]
    public void Looking_at_what_you_are_already_looking_at_does_nothing()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        rig.Finish();
        var changes = rig.Changes;
        rig.Camera.Focus(OnTheRight);
        Assert.False(rig.Camera.IsMoving, "Nothing to move.");
        Assert.Equal(changes, rig.Changes);
        var rest = new Rig();
        rest.Camera.Rest();
        Assert.False(rest.Camera.IsMoving, "Already at rest.");
    }

    [Fact]
    public void With_motion_switched_off_the_camera_jumps()
    {
        var rig = new Rig(reduced: true);
        rig.Camera.Focus(OnTheRight);
        Assert.False(rig.Camera.IsMoving, "No movement to wait for.");
        Assert.True(Math.Abs(rig.Camera.Zoom - CameraRig.DefaultZoom) < 1e-3f, "Already there.");
        rig.Camera.Rest();
        Assert.True(rig.Camera.IsAtRest, "And back again at once.");
    }

    [Fact]
    public void Stopping_keeps_the_view_where_it_is()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        rig.Animator.Tick(0.15);
        var seen = rig.Camera.Visible;
        rig.Camera.Stop();
        rig.Animator.Tick(1);
        Assert.Equal(seen, rig.Camera.Visible);
        Assert.False(rig.Camera.IsMoving, "Stopped.");
    }

    [Fact]
    public void A_new_screen_size_puts_the_camera_back_to_rest()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        rig.Animator.Tick(0.2);
        rig.Camera.Fit(new SizeI(1280, 720));
        Assert.True(rig.Camera.IsAtRest && !rig.Camera.IsMoving, "At rest again.");
        Assert.Equal(new RectF(0, 0, 1280, 720), rig.Camera.Visible);
        rig.Animator.Tick(1);
        Assert.Equal(new RectF(0, 0, 1280, 720), rig.Camera.Visible);
    }

    [Fact]
    public void Points_go_to_the_room_and_back_again()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight);
        rig.Finish();
        foreach (var p in new[] { new Vector2(0, 0), new Vector2(960, 540), new Vector2(1919, 1079), new Vector2(333.5f, 777.25f) })
        {
            var back = rig.Camera.ToScreen(rig.Camera.ToRoom(p));
            Assert.True(Vector2.Distance(back, p) < 0.01f, $"{p} came back as {back}.");
        }
        Assert.True(Vector2.Distance(rig.Camera.ToRoom(Vector2.Zero), new Vector2(rig.Camera.Visible.X, rig.Camera.Visible.Y)) < 0.01f, "The top left of the screen is the top left of the view.");
    }

    [Fact]
    public void Every_step_is_reported_so_the_screen_can_be_drawn_again()
    {
        var rig = new Rig();
        var before = rig.Changes;
        rig.Camera.Focus(OnTheRight);
        for (var i = 0; i < 5; i++) rig.Animator.Tick(0.05);
        Assert.True(rig.Changes - before >= 5, "A step each time the animator moved.");
    }

    [Fact]
    public void Silly_numbers_are_made_sensible()
    {
        var rig = new Rig();
        rig.Camera.Focus(OnTheRight, float.NaN, float.NaN);
        rig.Finish();
        Assert.True(Math.Abs(rig.Camera.Zoom - CameraRig.DefaultZoom) < 1e-3f, "Not a number: the usual zoom.");
        rig.Camera.Focus(OnTheRight, 50f, 9f);
        rig.Finish();
        Assert.True(rig.Camera.Zoom <= 3.001f, "Never closer than 3 times.");
        rig.Camera.Focus(default);
        rig.Finish();
        Assert.True(rig.Camera.Zoom >= 1f, "An empty place is still a place to look at.");
    }

    [Fact]
    public void The_picture_is_mapped_to_the_screen_as_the_camera_sees_it()
    {
        var rig = new Rig();
        // the picture is drawn at half the size of the screen
        var m = rig.Camera.PictureToScreen(0.5f, 0.5f);
        var at = Vector2.Transform(new Vector2(480, 270), m);
        Assert.True(Vector2.Distance(at, new Vector2(960, 540)) < 0.01f, "A point of the half-size picture is twice as far from the corner on the screen.");
        rig.Camera.Focus(OnTheRight);
        rig.Finish();
        var v = rig.Camera.Visible;
        var corner = Vector2.Transform(new Vector2(v.X * 0.5f, v.Y * 0.5f), rig.Camera.PictureToScreen(0.5f, 0.5f));
        Assert.True(Vector2.Distance(corner, Vector2.Zero) < 0.01f, "The corner of the view is the corner of the screen.");
    }

    [Fact]
    public void A_camera_without_a_screen_does_nothing()
    {
        var animator = new Animator();
        var camera = new CameraRig(animator, () => { });
        camera.Focus(OnTheRight);
        Assert.False(camera.IsMoving, "No screen, nothing to move.");
        Assert.Equal(new Vector2(5, 6), camera.ToRoom(new Vector2(5, 6)));
        Assert.Equal(new Vector2(5, 6), camera.ToScreen(new Vector2(5, 6)));
    }
}

public class CardLayoutTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly SizeI Hd = new(1920, 1080);

    private static List<CardInfo> Cards(int n, int first = 0) =>
        Enumerable.Range(first, n).Select(i => new CardInfo(1000 + i * 7, $"Window number {i}", T0.AddMinutes(i))).ToList();

    private static float OverlapShare(PlacedCard a, PlacedCard b)
    {
        var x = Math.Max(0f, Math.Min(a.Bounds.Right, b.Bounds.Right) - Math.Max(a.Bounds.X, b.Bounds.X));
        var y = Math.Max(0f, Math.Min(a.Bounds.Bottom, b.Bounds.Bottom) - Math.Max(a.Bounds.Y, b.Bounds.Y));
        return x * y / (a.Width * a.Height);
    }

    [Fact]
    public void No_windows_no_cards_and_a_tiny_screen_no_room_for_any()
    {
        Assert.Empty(CardLayout.Place(Array.Empty<CardInfo>(), Hd));
        Assert.Empty(CardLayout.Place(Cards(3), new SizeI(300, 600)));
        Assert.Empty(CardLayout.Place(Cards(3), new SizeI(600, 150)));
        Assert.Empty(CardLayout.Place(Cards(3), default));
    }

    [Fact]
    public void The_same_windows_always_lie_the_same_way()
    {
        var a = CardLayout.Place(Cards(7), Hd);
        var b = CardLayout.Place(Cards(7), Hd);
        Assert.Equal(a.Count, b.Count);
        for (var i = 0; i < a.Count; i++) Assert.True(a[i] == b[i], $"Card {i} lay somewhere else the second time.");
    }

    [Fact]
    public void A_card_keeps_its_tilt_whatever_else_is_on_the_desk()
    {
        var few = CardLayout.Place(Cards(3), Hd);
        var many = CardLayout.Place(Cards(9), Hd);
        for (var i = 0; i < 3; i++)
        {
            var same = many.First(c => c.Info.Handle == few[i].Info.Handle);
            Assert.True(Math.Abs(same.Angle - few[i].Angle) < 1e-6f, "Its tilt belongs to the window.");
        }
        Assert.True(many.Select(c => c.Angle).Distinct().Count() > 5, "Different windows lie at different angles.");
        Assert.True(many.All(c => Math.Abs(c.Angle) <= 3.5f * MathF.PI / 180f), "Never turned more than a few degrees.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void A_few_cards_lie_apart_from_one_another(int n)
    {
        var placed = CardLayout.Place(Cards(n), Hd);
        Assert.Equal(n, placed.Count);
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++)
                Assert.True(OverlapShare(placed[i], placed[j]) < 0.2f, $"Cards {i} and {j} lie over one another too much.");
    }

    [Theory]
    [InlineData(1, 1920, 1080)]
    [InlineData(6, 1920, 1080)]
    [InlineData(24, 1920, 1080)]
    [InlineData(10, 1280, 720)]
    [InlineData(10, 800, 600)]
    [InlineData(24, 480, 300)]
    [InlineData(10, 3440, 1440)]
    [InlineData(10, 1080, 1920)]
    public void Every_card_is_whole_on_the_screen_and_clear_of_the_drawer(int n, int w, int h)
    {
        var placed = CardLayout.Place(Cards(n), new SizeI(w, h));
        Assert.True(placed.Count > 0, "There is room for some.");
        foreach (var c in placed)
        {
            var b = c.Bounds;
            Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= w && b.Bottom <= h, $"Card {c.Info.Title} at {b} is not wholly on a {w} x {h} screen.");
            Assert.True(b.Bottom < h - 0.02f * h, "The cards stay off the very front edge, where the drawer is.");
        }
    }

    [Fact]
    public void The_cards_fill_a_second_row_before_they_crowd_the_first()
    {
        var one = CardLayout.Place(Cards(4), Hd);
        var many = CardLayout.Place(Cards(14), Hd);
        Assert.True(one.Select(c => (int)MathF.Round(c.Center.Y / 10f)).Distinct().Count() <= 2, "A few cards share a row.");
        Assert.True(many.Select(c => (int)MathF.Round(c.Center.Y / 40f)).Distinct().Count() >= 2, "More cards than fit in a row make a second.");
    }

    [Fact]
    public void Only_the_newest_cards_are_put_on_the_desk()
    {
        var all = Cards(40);
        var placed = CardLayout.Place(all, Hd);
        Assert.Equal(CardLayout.MostCards, placed.Count);
        var newest = all.OrderBy(c => c.FoldedAt).TakeLast(CardLayout.MostCards).Select(c => c.Handle).ToList();
        Assert.Equal(newest, placed.Select(c => c.Info.Handle).ToList());
    }

    [Fact]
    public void The_newest_lies_on_top_where_cards_overlap()
    {
        var placed = CardLayout.Place(Cards(24), new SizeI(800, 600));
        for (var i = 0; i < placed.Count - 1; i++)
            for (var j = i + 1; j < placed.Count; j++)
            {
                var p = (placed[i].Center + placed[j].Center) / 2f;
                if (!placed[i].Contains(p) || !placed[j].Contains(p)) continue;
                var found = CardLayout.At(placed, p);
                Assert.True(found is { } f && f.Info.Handle == placed[j].Info.Handle || CardLayout.At(placed, p)!.Value.Info.FoldedAt >= placed[j].Info.FoldedAt, "The one on top should be found.");
                return;
            }
    }

    [Fact]
    public void Cards_are_ordered_by_when_they_were_folded_whatever_order_they_come_in()
    {
        var shuffled = Cards(6).OrderByDescending(c => c.Handle % 5).ToList();
        var placed = CardLayout.Place(shuffled, Hd);
        var times = placed.Select(c => c.Info.FoldedAt!.Value).ToList();
        Assert.Equal(times.OrderBy(t => t).ToList(), times);
        var unknown = new List<CardInfo> { new(5, "New", null), new(4, "Known", T0) };
        Assert.Equal(new nint[] { 5, 4 }, CardLayout.Place(unknown, Hd).Select(c => c.Info.Handle).ToArray());
    }

    [Fact]
    public void A_point_on_a_turned_card_is_found_and_one_beside_it_is_not()
    {
        var card = new PlacedCard(new CardInfo(1, "T", null), new Vector2(200, 100), 30f * MathF.PI / 180f, 80f, 40f);
        Vector2 Along(float x, float y)
        {
            var c = MathF.Cos(card.Angle);
            var s = MathF.Sin(card.Angle);
            return card.Center + new Vector2(x * c - y * s, x * s + y * c);
        }
        Assert.True(card.Contains(card.Center), "The middle.");
        Assert.True(card.Contains(Along(38, 0)) && card.Contains(Along(0, 18)) && card.Contains(Along(-38, -18)), "Inside along its own edges.");
        Assert.False(card.Contains(Along(44, 0)) || card.Contains(Along(0, 24)) || card.Contains(Along(-44, 22)), "Just outside along its own edges.");
        Assert.False(card.Contains(card.Center + new Vector2(41, -41)), "A corner of the box round it is not on the card.");
        Assert.Null(CardLayout.At(new[] { card }, new Vector2(0, 0)));
    }

    [Theory]
    [InlineData(0f, 80f, 40f)]
    [InlineData(90f, 40f, 80f)]
    public void The_box_round_a_turned_card_is_as_big_as_the_card_needs(float degrees, float expectedWidth, float expectedHeight)
    {
        var card = new PlacedCard(new CardInfo(1, "T", null), new Vector2(100, 50), degrees * MathF.PI / 180f, 80f, 40f);
        Assert.True(Math.Abs(card.Bounds.Width - expectedWidth) < 0.01f && Math.Abs(card.Bounds.Height - expectedHeight) < 0.01f, $"Got {card.Bounds}.");
        Assert.True(Vector2.Distance(card.Bounds.Center, card.Center) < 0.01f, "Centred on the card.");
        var slanted = new PlacedCard(card.Info, card.Center, 20f * MathF.PI / 180f, 80f, 40f).Bounds;
        Assert.True(slanted.Width > 80f && slanted.Height > 40f, "A slanted card needs a bigger box.");
    }
}

public class CardPainterTests
{
    private static readonly CardInfo Folded = new(77, "Notes - Notepad", null);
    private static readonly PaperStyle Style = PaperStyle.Create(0.5, 1.0, false, new Vector2(0.6f, 0.8f));

    private static CardPainter Painter() => new(() => TestFonts.Get().Get(FontRole.SerifBold), () => TestFonts.Get().Get(FontRole.Sans));

    private static int Alpha(PixelBuffer p, int x, int y) => (int)(p[x, y] >> 24);

    [Fact]
    public void A_card_is_drawn_with_room_round_it_for_its_shadow()
    {
        var sprite = Painter().Get(Folded, 200, 140, Style, false);
        var m = CardPainter.MarginFor(140);
        Assert.Equal(200 + 2 * m, sprite.Width);
        Assert.Equal(140 + 2 * m, sprite.Height);
        Assert.Equal(255, Alpha(sprite, sprite.Width / 2, sprite.Height / 2));
        Assert.Equal(0, Alpha(sprite, 0, 0));
        var below = m + 140 + 4;
        Assert.True(Enumerable.Range(0, sprite.Width).Any(x => Alpha(sprite, x, below) > 0 && Alpha(sprite, x, below) < 255), "Some soft shadow lies just below the card.");
        Assert.Equal(0, Alpha(sprite, sprite.Width / 2, sprite.Height - 1));
    }

    [Fact]
    public void The_same_card_is_only_drawn_once()
    {
        var painter = Painter();
        var a = painter.Get(Folded, 200, 140, Style, false);
        Assert.Same(a, painter.Get(Folded, 200, 140, Style, false));
        Assert.NotSame(a, painter.Get(Folded, 200, 140, Style, true));
        Assert.NotSame(a, painter.Get(Folded, 220, 154, Style, false));
        Assert.NotSame(a, painter.Get(Folded with { Title = "Another" }, 200, 140, Style, false));
        Assert.NotSame(a, painter.Get(Folded with { Handle = 78 }, 200, 140, Style, false));
        Assert.NotSame(a, painter.Get(Folded, 200, 140, PaperStyle.Create(0.1, 1.0, false, new Vector2(0.6f, 0.8f)), false));
    }

    [Fact]
    public void A_card_under_the_pointer_is_lighter()
    {
        var painter = Painter();
        var plain = painter.Get(Folded, 200, 140, Style, false);
        var lit = painter.Get(Folded, 200, 140, Style, true);
        long Sum(PixelBuffer p) { long s = 0; for (var y = p.Height / 2; y < p.Height / 2 + 10; y++) for (var x = 12; x < 40; x++) s += (long)((p[x, y] >> 8) & 255); return s; }
        Assert.True(Sum(lit) > Sum(plain), "The card under the pointer should be brighter.");
    }

    [Fact]
    public void High_contrast_cards_have_no_soft_shadow()
    {
        var plain = PaperStyle.Create(0.5, 1.0, true, new Vector2(0.6f, 0.8f));
        var sprite = Painter().Get(Folded, 200, 140, plain, false);
        var m = CardPainter.MarginFor(140);
        Assert.Equal(0, Alpha(sprite, sprite.Width / 2, sprite.Height - m / 2));
        Assert.Equal(255, Alpha(sprite, sprite.Width / 2, sprite.Height / 2));
    }

    [Fact]
    public void The_title_is_written_on_the_card()
    {
        var painter = Painter();
        var with = painter.Get(Folded, 220, 154, Style, false);
        var without = painter.Get(Folded with { Title = "" }, 220, 154, Style, false);
        var untitled = painter.Get(Folded with { Title = "   " }, 220, 154, Style, false);
        var m = CardPainter.MarginFor(154);
        var lower = new RectI(m, m + 154 / 2, 220, 154 / 2);
        int Dark(PixelBuffer p) { var n = 0; for (var y = lower.Top; y < lower.Bottom; y++) for (var x = lower.Left; x < lower.Right; x++) if (((p[x, y] >> 8) & 255) < 120) n++; return n; }
        Assert.True(Dark(with) > 40, "Ink is on the lower half.");
        Assert.True(Dark(untitled) > 20, "A window without a title is called Untitled.");
        Assert.Equal(untitled.Pixels, without.Pixels);
    }

    [Theory]
    [InlineData("Short")]
    [InlineData("Two words here and a few more to make a longer title")]
    public void A_title_of_up_to_two_lines_is_kept_whole(string title)
    {
        var font = TestFonts.Get().Get(FontRole.SerifBold);
        var shown = CardPainter.TwoLines(title, font, 20f, 400f);
        Assert.True(shown.Split('\n').Length <= 2, "At most two lines.");
        Assert.Equal(title, shown.Replace("\n", " "));
    }

    [Fact]
    public void A_title_of_many_lines_ends_in_an_ellipsis_on_the_second()
    {
        var font = TestFonts.Get().Get(FontRole.SerifBold);
        var title = string.Join(" ", Enumerable.Repeat("Quarterly budget review spreadsheet", 6));
        var shown = CardPainter.TwoLines(title, font, 20f, 300f);
        var lines = shown.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.True(lines[1].EndsWith('…'), "The cut is marked.");
        Assert.True(TextRenderer.Measure(font, 20f, lines[1]) <= 300f + 0.5f && TextRenderer.Measure(font, 20f, lines[0]) <= 300f + 0.5f, "Both lines fit the width.");
        Assert.True(title.StartsWith(lines[0].TrimEnd()), "The first line is the start of the title.");
    }
}

public class DeskTargetTests
{
    [Fact]
    public void Every_target_has_a_name_a_panel_and_a_place_in_the_tab_order()
    {
        Assert.Equal(DeskTargets.TabOrder.Count, DeskTargets.TabOrder.Distinct().Count());
        foreach (var t in DeskTargets.TabOrder)
        {
            Assert.True(DeskTargets.Label(t).Length > 0, $"{t} needs a name.");
            Assert.NotNull(DeskTargets.Panel(t));
        }
        Assert.Equal(string.Empty, DeskTargets.Label(DeskTarget.None));
        Assert.Null(DeskTargets.Panel(DeskTarget.None));
        foreach (var t in Enum.GetValues<DeskTarget>().Where(t => t != DeskTarget.None && t != DeskTarget.Console))
            Assert.True(DeskTargets.TabOrder.Contains(t), $"{t} should be reachable with the keyboard.");
    }

    [Theory]
    [InlineData(DeskTarget.Console, PanelId.Clock)]
    [InlineData(DeskTarget.ClockButton, PanelId.Clock)]
    [InlineData(DeskTarget.DayButton, PanelId.Calendar)]
    [InlineData(DeskTarget.MemoButton, PanelId.Memo)]
    [InlineData(DeskTarget.PowerButton, PanelId.Control)]
    [InlineData(DeskTarget.ControlPanel, PanelId.Control)]
    [InlineData(DeskTarget.PostBox, PanelId.Post)]
    [InlineData(DeskTarget.AllApps, PanelId.Bookshelf)]
    [InlineData(DeskTarget.Drawer, PanelId.Drawer)]
    public void Each_thing_on_the_desk_opens_its_own_panel(DeskTarget target, PanelId panel)
    {
        Assert.Equal(panel, DeskTargets.Panel(target));
    }

    [Fact]
    public void Each_thing_is_found_at_its_own_middle()
    {
        var frame = DeskFrames.Get(960, 600);
        foreach (var t in DeskTargets.TabOrder)
        {
            var bounds = DeskTargets.Bounds(frame, t);
            Assert.True(!bounds.IsEmpty, $"{t} should be in the picture.");
            Assert.Equal(t, RoomHits.At(frame, bounds.Center));
        }
    }

    [Fact]
    public void Bare_desk_is_bare_desk()
    {
        var frame = DeskFrames.Get(960, 600);
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(6, 590)));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(950, 590)));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(-40, -40)));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(5000, 5000)));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(float.NaN, 3)));
        Assert.Equal(DeskTarget.None, RoomHits.At(null, new Vector2(100, 100)));
        Assert.True(DeskTargets.Bounds(frame, DeskTarget.None).IsEmpty, "Bare desk has no place.");
    }

    [Fact]
    public void The_four_buttons_on_the_console_are_told_apart_from_its_body()
    {
        var frame = DeskFrames.Get(960, 600);
        var console = frame.BoundsOf(RoomObject.Console);
        var found = new List<DeskTarget>();
        for (var i = 0; i < 4; i++) found.Add(RoomHits.At(frame, frame.ConsoleButtonRect(i).Center));
        Assert.Equal(new[] { DeskTarget.ClockButton, DeskTarget.DayButton, DeskTarget.MemoButton, DeskTarget.PowerButton }, found);
        Assert.Equal(DeskTarget.Console, RoomHits.At(frame, new Vector2(console.X + 2, console.Center.Y)));
    }
}

public class DeskSurfaceTests
{
    private static readonly SizeI Small = new(480, 300);
    private static readonly CardInfo CardA = new(501, "Budget - Excel", new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));
    private static readonly CardInfo CardB = new(502, "Inbox - Mail", new DateTimeOffset(2026, 11, 20, 9, 5, 0, TimeSpan.Zero));

    private sealed class Rig : IDisposable
    {
        public readonly FakeScheduler Clock = new();
        public readonly FakeOverlayFactory Overlays = new();
        public readonly Animator Animator = new();
        public readonly MemoryLog Log = new();
        public DeskSettings Settings = DeskSettings.Defaults;
        public int Fps = 60;
        public bool BreakSettings;
        public readonly DeskSurface Surface;
        public readonly List<DeskTarget> Activated = new();
        public readonly List<CardInfo> CardClicks = new();
        public int Dismissed;
        public int EdgePulls;
        public int Abandoned;

        public Rig(SizeI? size = null, int x = 0, int y = 0)
        {
            var s = size ?? Small;
            var work = new RectI(x, y, s.Width, s.Height);
            var services = new DeskSurfaceServices
            {
                Overlays = Overlays,
                Scheduler = Clock,
                Animator = Animator,
                Settings = () => BreakSettings ? throw new InvalidOperationException("settings are broken") : Settings,
                Style = () => PaperStyle.Create(0.5, 1.0, Settings.Accessibility.HighContrast, new Vector2(0.6f, 0.8f)),
                Fonts = TestFonts.Get(),
                Log = Log,
                MaxFramesPerSecond = () => Fps,
            };
            Surface = new DeskSurface(services, Monitor(work));
            Surface.Activated += Activated.Add;
            Surface.CardActivated += CardClicks.Add;
            Surface.Dismissed += () => Dismissed++;
            Surface.EdgePulled += () => EdgePulls++;
            Surface.Abandoned += () => Abandoned++;
        }

        public static MonitorInfo Monitor(RectI work) => new(1, "DISPLAY1", work, work, 96, true);
        public FakeOverlay Overlay => Overlays.Of(OverlayRole.Desk).Single();
        public RoomFrame Frame => DeskFrames.Get(Surface.Size.Width, Surface.Size.Height);
        /// <summary>Lets everything that is waiting happen: posted work, and the short wait that keeps pictures from coming faster than the quality allows.</summary>
        public void Settle() => Clock.Advance(50);
        public void Click(Vector2 p) => Overlay.Click((int)MathF.Round(p.X), (int)MathF.Round(p.Y));
        public void MoveTo(Vector2 p) => Overlay.SendPointer(PointerKind.Move, (int)MathF.Round(p.X), (int)MathF.Round(p.Y));
        public Vector2 Centre(DeskTarget t) => DeskTargets.Bounds(Frame, t).Center;
        public uint[] Shown() => (uint[])Overlay.LastPicture!.Pixels.Clone();
        public void Dispose() => Surface.Dispose();
    }

    private static bool Differ(uint[] a, uint[] b, int from = 0, int to = int.MaxValue)
    {
        for (var i = from; i < Math.Min(Math.Min(a.Length, b.Length), to); i++) if (a[i] != b[i]) return true;
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- where it sits

    [Fact]
    public void Behind_the_windows_the_desk_covers_the_free_part_of_the_screen()
    {
        using var rig = new Rig(Small, 20, 10);
        Assert.Equal(1, rig.Overlays.Created.Count);
        Assert.Equal(OverlayRole.Desk, rig.Overlay.Role);
        Assert.False(rig.Overlay.IsVisible, "Nothing shows until the desk is asked to.");
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        Assert.True(rig.Overlay.IsVisible, "Shown.");
        Assert.Equal(ZPlacement.Bottom, rig.Overlay.Z);
        Assert.Equal(OverlayInput.Opaque, rig.Overlay.Input);
        Assert.Equal(new RectI(20, 10, 480, 300), rig.Overlay.Bounds);
        Assert.False(rig.Overlay.HasFocus, "Behind the windows the desk never takes the keyboard.");
        Assert.Equal(480, rig.Overlay.LastPicture!.Width);
        Assert.Equal(300, rig.Overlay.LastPicture!.Height);
        Assert.True(rig.Surface.Presents >= 1, "A picture has been put on the screen.");
    }

    [Fact]
    public void Forward_the_desk_is_above_everything_and_has_the_keyboard()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        Assert.Equal(ZPlacement.Top, rig.Overlay.Z);
        Assert.True(rig.Overlay.IsVisible && rig.Overlay.HasFocus, "Shown and focused.");
        Assert.Equal(DeskLevel.Forward, rig.Surface.Level);
    }

    [Fact]
    public void Going_from_forward_to_behind_and_hidden_follows_through()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        Assert.Equal(ZPlacement.Bottom, rig.Overlay.Z);
        rig.Surface.SetLevel(DeskLevel.Hidden);
        Assert.False(rig.Overlay.IsVisible, "Put away.");
        var presents = rig.Surface.Presents;
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetCards(new[] { CardA });
        rig.Settle();
        Assert.Equal(presents, rig.Surface.Presents);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        Assert.True(rig.Overlay.IsVisible && rig.Surface.Presents > presents, "Shown again, with a fresh picture.");
    }

    [Fact]
    public void Asking_for_the_level_it_is_at_does_nothing()
    {
        using var rig = new Rig();
        rig.Surface.SetLevel(DeskLevel.Behind);
        var z = rig.Overlay.ZCalls;
        var presents = rig.Surface.Presents;
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        Assert.Equal(z, rig.Overlay.ZCalls);
        Assert.Equal(presents, rig.Surface.Presents);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what it shows

    [Fact]
    public void Before_the_room_is_drawn_the_desk_is_plain_wood()
    {
        using var rig = new Rig();
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var picture = rig.Overlay.LastPicture!;
        Assert.True(picture.Pixels.All(p => (p >> 24) == 255), "Wholly opaque.");
        Assert.True(((picture[10, 290] >> 16) & 255) > ((picture[10, 5] >> 16) & 255), "A little lighter towards the front.");
        Assert.True(((picture[10, 5] >> 16) & 255) > 30, "Not black.");
    }

    [Fact]
    public void The_picture_of_the_room_is_stretched_over_the_screen()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var expected = new PixelBuffer(480, 300);
        var picture = rig.Frame.Image.Picture;
        Resampler.Fill(picture, new RectF(0, 0, picture.Width, picture.Height), expected);
        Assert.Equal(expected.Pixels, rig.Overlay.LastPicture!.Pixels);
    }

    [Fact]
    public void A_change_is_drawn_once_however_many_things_changed_together()
    {
        using var rig = new Rig();
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var before = rig.Surface.Presents;
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Surface.Restyle();
        rig.Surface.SetFrame(rig.Frame);
        rig.Settle();
        Assert.Equal(before + 1, rig.Surface.Presents);
    }

    [Fact]
    public void Nothing_is_drawn_when_nothing_changed()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var before = rig.Surface.Presents;
        rig.Clock.Advance(5000);
        Assert.Equal(before, rig.Surface.Presents);
    }

    [Fact]
    public void How_often_it_draws_follows_what_the_quality_allows()
    {
        int Presents(int fps)
        {
            using var rig = new Rig();
            rig.Fps = fps;
            rig.Surface.SetFrame(rig.Frame);
            rig.Surface.SetLevel(DeskLevel.Behind);
            rig.Settle();
            var before = rig.Surface.Presents;
            rig.Surface.LookAt(DeskTarget.PostBox);
            for (var i = 0; i < 25; i++)
            {
                rig.Animator.Tick(0.016);
                rig.Clock.Advance(16);
            }
            return rig.Surface.Presents - before;
        }
        var slow = Presents(10);
        var fast = Presents(60);
        Assert.True(slow <= 5, $"At 10 a second, 400 ms of moving should be drawn about 4 times, not {slow}.");
        Assert.True(fast >= 18, $"At 60 a second nearly every step should be drawn, not {fast}.");
    }

    [Fact]
    public void The_clock_on_the_console_is_drawn_again_without_redrawing_the_room()
    {
        using var rig = new Rig();
        var frame = rig.Frame;
        rig.Surface.SetFrame(frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var shown = rig.Overlay.LastPicture!;
        shown[3, 3] = 0xFF00FF00u;       // a mark on the screen, outside the clock: only a full redraw would wipe it out
        var area = new RectI(200, 40, 40, 12);
        var picture = frame.Image.Picture;
        var marker = 0xFFAA5511u;
        var before = picture.Pixels.Clone() as uint[];
        try
        {
            for (var y = 0; y < picture.Height; y++)
                for (var x = 0; x < picture.Width; x++)
                    if (area.Contains((int)(x / frame.ScaleX), (int)(y / frame.ScaleY))) picture[x, y] = marker;
            var presents = rig.Surface.Presents;
            rig.Surface.ConsoleChanged(frame, area);
            rig.Settle();
            Assert.Equal(presents + 1, rig.Surface.Presents);
            Assert.Equal(0xFF00FF00u, shown[3, 3]);
            Assert.Equal(marker, shown[210, 45]);
        }
        finally
        {
            Array.Copy(before!, picture.Pixels, before!.Length);
        }
    }

    [Fact]
    public void The_clock_changes_while_the_camera_is_away_from_rest_redraw_the_whole_picture()
    {
        using var rig = new Rig();
        var frame = rig.Frame;
        rig.Surface.SetFrame(frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        rig.Surface.LookAt(DeskTarget.PostBox);
        rig.Animator.Tick(0.2);
        rig.Settle();
        var shown = rig.Overlay.LastPicture!;
        shown[3, 3] = 0xFF00FF00u;
        rig.Surface.ConsoleChanged(frame, new RectI(200, 40, 40, 12));
        rig.Settle();
        Assert.NotEqual(0xFF00FF00u, shown[3, 3]);
    }

    [Fact]
    public void A_change_to_the_clock_of_another_picture_is_ignored()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var presents = rig.Surface.Presents;
        rig.Surface.ConsoleChanged(DeskFrames.Get(480, 300, QualityMode.Low), new RectI(0, 0, 10, 10));
        rig.Settle();
        Assert.Equal(presents, rig.Surface.Presents);
    }

    [Fact]
    public void Folded_windows_lie_on_the_desk_as_cards()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var without = rig.Shown();
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Settle();
        Assert.Equal(2, rig.Surface.Cards.Count);
        var card = rig.Surface.Cards[0];
        var inside = card.Center;
        Assert.True(Differ(without, rig.Shown(), (int)inside.Y * 480, ((int)inside.Y + 1) * 480), "A card now lies there.");
        rig.Surface.SetCards(Array.Empty<CardInfo>());
        rig.Settle();
        Assert.Equal(without, rig.Shown());
    }

    [Fact]
    public void Cards_are_left_off_when_the_person_has_switched_them_off()
    {
        using var rig = new Rig();
        rig.Settings = DeskSettings.Defaults with { Paper = new PaperSettings { ShowFoldedCards = false } };
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Surface.SetCards(new[] { CardA });
        rig.Settle();
        Assert.Empty(rig.Surface.Cards);
    }

    [Fact]
    public void The_same_cards_again_are_not_drawn_again()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Settle();
        var presents = rig.Surface.Presents;
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Settle();
        Assert.Equal(presents, rig.Surface.Presents);
    }

    [Fact]
    public void The_frame_rate_is_shown_when_asked_for()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var plain = rig.Shown();
        rig.Settings = DeskSettings.Defaults with { Performance = new PerformanceSettings { ShowFrameRate = true } };
        rig.Surface.Restyle();
        rig.Settle();
        Assert.True(Differ(plain, rig.Shown(), 12 * 480, 30 * 480), "A little label is drawn near the top left.");
        rig.Settings = DeskSettings.Defaults;
        rig.Surface.Restyle();
        rig.Settle();
        Assert.Equal(plain, rig.Shown());
    }

    [Fact]
    public void A_failure_to_draw_is_logged_and_the_next_try_works()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.BreakSettings = true;
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        Assert.True(rig.Log.Has("Desk", "draw.failed"), "The failure is on record.");
        rig.BreakSettings = false;
        rig.Surface.Restyle();
        rig.Settle();
        Assert.NotNull(rig.Overlay.LastPicture);
        Assert.True(rig.Surface.Presents >= 1, "Drawing carried on.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pointer

    [Fact]
    public void Pointing_at_a_thing_shows_a_hand_and_names_it()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var plain = rig.Shown();
        rig.MoveTo(rig.Centre(DeskTarget.PostBox));
        rig.Settle();
        Assert.Equal(DeskTarget.PostBox, rig.Surface.Hover);
        Assert.Equal(CursorKind.Hand, rig.Overlay.Cursor);
        Assert.True(Differ(plain, rig.Shown()), "A label is drawn beside the pointer.");
        rig.MoveTo(new Vector2(6, 290));
        rig.Settle();
        Assert.Equal(DeskTarget.None, rig.Surface.Hover);
        Assert.Equal(CursorKind.Arrow, rig.Overlay.Cursor);
        Assert.Equal(plain, rig.Shown());
    }

    [Fact]
    public void What_is_under_a_still_pointer_is_looked_at_again_when_the_view_moves()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        var spot = rig.Centre(DeskTarget.PostBox);
        rig.MoveTo(spot);
        Assert.Equal(DeskTarget.PostBox, rig.Surface.Hover);
        rig.Surface.LookAt(DeskTarget.ControlPanel);
        rig.Animator.CompleteAll();
        rig.Settle();
        var now = RoomHits.At(rig.Frame, rig.Surface.Camera.ToRoom(spot));
        Assert.Equal(now, rig.Surface.Hover);
        Assert.Equal(now == DeskTarget.None ? CursorKind.Arrow : CursorKind.Hand, rig.Overlay.Cursor);
        rig.Surface.LookAtDesk();
        rig.Animator.CompleteAll();
        rig.Settle();
        Assert.Equal(DeskTarget.PostBox, rig.Surface.Hover);
        Assert.Equal(CursorKind.Hand, rig.Overlay.Cursor);
    }

    [Fact]
    public void Leaving_the_desk_takes_the_label_away()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var plain = rig.Shown();
        rig.MoveTo(rig.Centre(DeskTarget.ControlPanel));
        rig.Settle();
        rig.Overlay.SendPointer(PointerKind.Leave, 0, 0);
        rig.Settle();
        Assert.Equal(DeskTarget.None, rig.Surface.Hover);
        Assert.Equal(plain, rig.Shown());
    }

    [Fact]
    public void Each_thing_on_the_desk_can_be_clicked()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        foreach (var t in DeskTargets.TabOrder)
        {
            rig.Activated.Clear();
            rig.Click(rig.Centre(t));
            Assert.Equal(new[] { t }, rig.Activated.ToArray());
        }
        Assert.Equal(0, rig.Dismissed);
    }

    [Fact]
    public void A_click_is_a_press_and_a_release_on_the_same_thing()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var a = rig.Centre(DeskTarget.PostBox);
        var b = rig.Centre(DeskTarget.ControlPanel);
        rig.Overlay.SendPointer(PointerKind.Move, (int)a.X, (int)a.Y);
        rig.Overlay.SendPointer(PointerKind.Down, (int)a.X, (int)a.Y, PointerButton.Left);
        rig.Overlay.SendPointer(PointerKind.Move, (int)b.X, (int)b.Y);
        rig.Overlay.SendPointer(PointerKind.Up, (int)b.X, (int)b.Y, PointerButton.Left);
        Assert.Empty(rig.Activated);
        rig.Overlay.SendPointer(PointerKind.Up, (int)a.X, (int)a.Y, PointerButton.Left);
        Assert.Empty(rig.Activated);
        rig.Overlay.SendPointer(PointerKind.Down, (int)a.X, (int)a.Y, PointerButton.Right);
        rig.Overlay.SendPointer(PointerKind.Up, (int)a.X, (int)a.Y, PointerButton.Right);
        Assert.Empty(rig.Activated);
    }

    [Fact]
    public void Clicking_bare_desk_puts_it_away_only_when_it_is_forward()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        rig.Click(new Vector2(6, 290));
        Assert.Equal(0, rig.Dismissed);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Click(new Vector2(6, 290));
        Assert.Equal(1, rig.Dismissed);
        Assert.Empty(rig.Activated);
    }

    [Fact]
    public void Escape_puts_the_forward_desk_away()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Overlay.SendKey(Keys.Escape);
        Assert.Equal(0, rig.Dismissed);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Overlay.SendKey(Keys.Escape, down: false);
        Assert.Equal(0, rig.Dismissed);
        rig.Overlay.SendKey(Keys.Escape);
        Assert.Equal(1, rig.Dismissed);
    }

    [Fact]
    public void Clicking_a_card_unfolds_it_and_does_not_count_as_clicking_the_desk()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Settle();
        var b = rig.Surface.Cards.First(c => c.Info.Handle == CardB.Handle);
        rig.MoveTo(b.Center);
        Assert.Equal(CardB.Handle, rig.Surface.HoverCard);
        Assert.Equal(CursorKind.Hand, rig.Overlay.Cursor);
        rig.Click(b.Center);
        Assert.Equal(new[] { CardB }, rig.CardClicks.ToArray());
        Assert.Empty(rig.Activated);
        Assert.Equal(0, rig.Dismissed);
    }

    [Fact]
    public void A_card_that_is_unfolded_is_forgotten_by_the_pointer()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Surface.SetCards(new[] { CardA });
        rig.Settle();
        rig.MoveTo(rig.Surface.Cards[0].Center);
        Assert.Equal(CardA.Handle, rig.Surface.HoverCard);
        rig.Surface.SetCards(Array.Empty<CardInfo>());
        Assert.Equal(0, (int)rig.Surface.HoverCard);
    }

    [Fact]
    public void Holding_the_pointer_at_the_bottom_edge_pulls_the_drawer_out_when_asked_to()
    {
        using var rig = new Rig();
        rig.Settings = DeskSettings.Defaults with { Drawer = new DrawerSettings { OpenOnScreenEdge = true } };
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        rig.MoveTo(new Vector2(240, 299));
        rig.Clock.Advance(200);
        Assert.Equal(0, rig.EdgePulls);
        rig.Clock.Advance(300);
        Assert.Equal(1, rig.EdgePulls);
        rig.MoveTo(new Vector2(250, 299));
        rig.Clock.Advance(2000);
        Assert.Equal(1, rig.EdgePulls);
        rig.MoveTo(new Vector2(250, 200));
        rig.MoveTo(new Vector2(250, 299));
        rig.Clock.Advance(500);
        Assert.Equal(2, rig.EdgePulls);
    }

    [Fact]
    public void A_pointer_that_only_brushes_the_edge_does_not_pull_the_drawer()
    {
        using var rig = new Rig();
        rig.Settings = DeskSettings.Defaults with { Drawer = new DrawerSettings { OpenOnScreenEdge = true } };
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.MoveTo(new Vector2(240, 299));
        rig.Clock.Advance(100);
        rig.MoveTo(new Vector2(240, 250));
        rig.Clock.Advance(1000);
        Assert.Equal(0, rig.EdgePulls);
        rig.MoveTo(new Vector2(240, 299));
        rig.Clock.Advance(100);
        rig.Overlay.SendPointer(PointerKind.Leave, 0, 0);
        rig.Clock.Advance(1000);
        Assert.Equal(0, rig.EdgePulls);
    }

    [Fact]
    public void The_edge_does_nothing_unless_the_person_asked_for_it()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.MoveTo(new Vector2(240, 299));
        rig.Clock.Advance(3000);
        Assert.Equal(0, rig.EdgePulls);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the keyboard

    [Fact]
    public void Tab_goes_round_the_things_on_the_desk_and_Enter_uses_the_one_chosen()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        var order = DeskTargets.TabOrder;
        Assert.Equal(DeskTarget.None, rig.Surface.Focused);
        for (var i = 0; i < order.Count; i++)
        {
            rig.Overlay.SendKey(Keys.Tab);
            Assert.Equal(order[i], rig.Surface.Focused);
        }
        rig.Overlay.SendKey(Keys.Tab);
        Assert.Equal(order[0], rig.Surface.Focused);
        rig.Overlay.SendKey(Keys.Tab, mods: KeyModifiers.Shift);
        Assert.Equal(order[^1], rig.Surface.Focused);
        rig.Overlay.SendKey(Keys.Enter);
        Assert.Equal(new[] { order[^1] }, rig.Activated.ToArray());
        rig.Overlay.SendKey(Keys.Space);
        Assert.Equal(2, rig.Activated.Count);
    }

    [Fact]
    public void The_arrow_keys_move_the_choice_too()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Overlay.SendKey(Keys.Right);
        Assert.Equal(DeskTargets.TabOrder[0], rig.Surface.Focused);
        rig.Overlay.SendKey(Keys.Down);
        Assert.Equal(DeskTargets.TabOrder[1], rig.Surface.Focused);
        rig.Overlay.SendKey(Keys.Left);
        Assert.Equal(DeskTargets.TabOrder[0], rig.Surface.Focused);
        rig.Overlay.SendKey(Keys.Up);
        Assert.Equal(DeskTargets.TabOrder[^1], rig.Surface.Focused);
    }

    [Fact]
    public void The_folded_cards_come_after_the_furniture_in_the_tab_order()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Surface.SetCards(new[] { CardA, CardB });
        rig.Settle();
        for (var i = 0; i < DeskTargets.TabOrder.Count; i++) rig.Overlay.SendKey(Keys.Tab);
        rig.Overlay.SendKey(Keys.Tab);
        Assert.Equal(DeskTarget.None, rig.Surface.Focused);
        Assert.Equal(rig.Surface.Cards[0].Info.Handle, rig.Surface.FocusedCard);
        rig.Overlay.SendKey(Keys.Tab);
        Assert.Equal(rig.Surface.Cards[1].Info.Handle, rig.Surface.FocusedCard);
        rig.Overlay.SendKey(Keys.Enter);
        Assert.Equal(new[] { rig.Surface.Cards[1].Info }, rig.CardClicks.ToArray());
    }

    [Fact]
    public void A_ring_shows_the_choice_only_once_the_keyboard_has_been_used()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        var plain = rig.Shown();
        rig.MoveTo(new Vector2(6, 590));
        rig.Settle();
        Assert.Equal(plain, rig.Shown());
        rig.Overlay.SendKey(Keys.Tab);
        rig.Settle();
        var ringed = rig.Shown();
        var around = DeskTargets.Bounds(rig.Frame, rig.Surface.Focused);
        Assert.True(Differ(plain, ringed), "A ring is drawn.");
        var top = Math.Max(0, (int)around.Y - 8);
        Assert.True(Differ(plain, ringed, top * 960, ((int)around.Bottom + 8) * 960), "Round the thing that was chosen.");
    }

    [Fact]
    public void The_keyboard_is_ignored_unless_the_desk_is_forward()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Overlay.SendKey(Keys.Tab);
        rig.Overlay.SendKey(Keys.Enter);
        Assert.Equal(DeskTarget.None, rig.Surface.Focused);
        Assert.Empty(rig.Activated);
    }

    [Fact]
    public void Putting_the_desk_behind_forgets_the_keyboard_choice()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Overlay.SendKey(Keys.Tab);
        Assert.NotEqual(DeskTarget.None, rig.Surface.Focused);
        rig.Surface.SetLevel(DeskLevel.Behind);
        Assert.Equal(DeskTarget.None, rig.Surface.Focused);
    }

    [Fact]
    public void Losing_the_keyboard_while_forward_is_reported()
    {
        using var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Overlay.SendFocusLost();
        Assert.Equal(0, rig.Abandoned);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Overlay.SendFocusLost();
        Assert.Equal(1, rig.Abandoned);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the camera and the screen

    [Fact]
    public void Looking_at_something_moves_the_camera_and_clicks_land_on_what_is_seen()
    {
        using var rig = new Rig(new SizeI(960, 600));
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        var rest = rig.Shown();
        rig.Surface.LookAt(DeskTarget.PostBox);
        Assert.True(rig.Surface.Camera.IsMoving, "On its way.");
        rig.Animator.CompleteAll();
        rig.Settle();
        Assert.True(rig.Surface.Camera.Zoom > 1.1f, "Closer.");
        Assert.True(Differ(rest, rig.Shown()), "A different part of the room is shown.");
        var seenAt = rig.Surface.Camera.ToScreen(rig.Centre(DeskTarget.PostBox));
        rig.Click(seenAt);
        Assert.Equal(new[] { DeskTarget.PostBox }, rig.Activated.ToArray());
        rig.MoveTo(new Vector2(6, 590));
        rig.Surface.LookAtDesk();
        rig.Animator.CompleteAll();
        rig.Settle();
        Assert.True(rig.Surface.Camera.IsAtRest, "Back to the whole desk.");
        Assert.Equal(rest, rig.Shown());
    }

    [Fact]
    public void Looking_at_nothing_or_at_something_not_in_the_picture_does_not_move_the_camera()
    {
        using var rig = new Rig();
        rig.Surface.LookAt(DeskTarget.PostBox);
        Assert.False(rig.Surface.Camera.IsMoving, "No picture yet.");
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.LookAt(DeskTarget.None);
        Assert.False(rig.Surface.Camera.IsMoving, "Nothing to look at.");
    }

    [Fact]
    public void A_new_screen_size_refits_the_desk_and_waits_for_a_picture_that_fits()
    {
        using var rig = new Rig(Small, 0, 0);
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var old = rig.Frame;
        var post = rig.Centre(DeskTarget.PostBox);
        rig.Surface.SetMonitor(Rig.Monitor(new RectI(0, 0, 960, 600)));
        rig.Settle();
        Assert.Equal(new RectI(0, 0, 960, 600), rig.Overlay.Bounds);
        Assert.Equal(960, rig.Overlay.LastPicture!.Width);
        Assert.Equal(600, rig.Overlay.LastPicture!.Height);
        Assert.True(rig.Surface.Camera.IsAtRest, "At rest on the new size.");
        // the old picture is still stretched over the screen, but it is not trusted to say what is where
        Assert.Same(old, rig.Surface.Frame);
        rig.Click(post * 2f);
        Assert.Empty(rig.Activated);
        rig.Surface.SetFrame(DeskFrames.Get(960, 600));
        rig.Settle();
        rig.Click(DeskTargets.Bounds(DeskFrames.Get(960, 600), DeskTarget.PostBox).Center);
        Assert.Equal(new[] { DeskTarget.PostBox }, rig.Activated.ToArray());
    }

    [Fact]
    public void Moving_to_another_place_without_a_new_size_draws_nothing_again()
    {
        using var rig = new Rig(Small, 0, 0);
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Settle();
        var presents = rig.Surface.Presents;
        rig.Surface.SetMonitor(Rig.Monitor(new RectI(1920, 40, 480, 300)));
        rig.Settle();
        Assert.Equal(new RectI(1920, 40, 480, 300), rig.Overlay.Bounds);
        Assert.Equal(presents, rig.Surface.Presents);
    }

    [Fact]
    public void Disposing_the_surface_removes_its_overlay()
    {
        var rig = new Rig();
        rig.Surface.SetFrame(rig.Frame);
        rig.Surface.SetLevel(DeskLevel.Forward);
        rig.Settle();
        var overlay = rig.Overlay;
        rig.Dispose();
        Assert.True(overlay.IsDisposed, "The overlay is gone.");
        rig.Surface.SetFrame(DeskFrames.Get(480, 300));
        rig.Surface.SetCards(new[] { CardA });
        rig.Surface.SetLevel(DeskLevel.Behind);
        rig.Clock.Advance(1000);
        overlay.SendKey(Keys.Tab);
        overlay.Click(10, 10);
        Assert.Empty(rig.Activated);
        rig.Dispose();
    }
}
