using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// The four panels that stand on 3D furniture (the drawer, the bookshelf, the post box and the Control Panel), and the hand-over between a panel and the studio that draws
/// its furniture: the panel asks for a picture made for its own size, lays it over its whole area when it has come, says that it now carries its own shadow, asks again when
/// it is resized, goes back to its flat drawing whenever the 3D one is not wanted (high contrast, compatibility mode, no studio) and paints again when a picture arrives.
/// The last two tests use the real renderer, to check that the keys, the dial and the binders are drawn exactly under the widgets that work them.
/// </summary>
public class FurniturePanelTests
{
    /// <summary>Opaque green: a colour no panel paints by itself, so it can only come from the 3D picture.</summary>
    private const uint Marker = 0xFF00FF00u;

    /// <summary>Stands in for the 3D renderer: keeps every scene it is asked to draw and answers with a picture of one colour.</summary>
    private sealed class Capture
    {
        public readonly List<StageScene> Scenes = new();

        public PixelBuffer Render(StageScene scene, CancellationToken cancel, int threads)
        {
            lock (Scenes) Scenes.Add(scene);
            var picture = new PixelBuffer(scene.Camera.Width, scene.Camera.Height);
            picture.Clear(Marker);
            return picture;
        }
    }

    private static readonly (string Name, Func<PanelServices, IDeskPanel> Make, int Width, int Height)[] Pieces =
    {
        ("the drawer", s => new DrawerPanel(s), 900, 640),
        ("the bookshelf", s => new BookshelfPanel(s), 920, 660),
        ("the post box", s => new PostBoxPanel(s), 900, 600),
        ("the Control Panel", s => new ControlPanelPanel(s), 900, 700),
    };

    private static bool IsLaidOver(PixelBuffer picture) => picture[2, 2] == Marker && picture[picture.Width - 3, picture.Height - 3] == Marker;

    private static int Opaque(PixelBuffer picture) => picture.Pixels.Count(p => (p >> 24) == 255u);

    // ------------------------------------------------------------------------------------------------------------------------------- the picture goes on

    [Fact]
    public void Each_panel_is_laid_over_a_3D_picture_made_for_its_own_size_and_then_carries_its_own_shadow()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            var panel = h.Open(make(h.Services), width, height);
            Assert.False(panel.DrawsOwnShadow, name + " has not been painted yet");

            var picture = h.Render();

            Assert.Equal(1, capture.Scenes.Count);
            Assert.Equal(width, capture.Scenes[0].Camera.Width);
            Assert.Equal(height, capture.Scenes[0].Camera.Height);
            Assert.True(IsLaidOver(picture), name + ": the 3D picture lies over the whole panel");
            Assert.True(panel.DrawsOwnShadow, name + " carries its own shadow once the picture is on");
        }
    }

    [Fact]
    public void A_picture_that_is_already_made_is_not_made_again_and_a_new_size_gets_a_new_one()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            var panel = h.Open(make(h.Services), width, height);
            h.Render();
            h.Render();
            Assert.Equal(1, capture.Scenes.Count);          // painting twice draws once

            h.Resize(width - 120, height - 80);
            var smaller = h.Render();
            Assert.Equal(2, capture.Scenes.Count);
            Assert.Equal(width - 120, capture.Scenes[1].Camera.Width);
            Assert.Equal(height - 80, capture.Scenes[1].Camera.Height);
            Assert.True(IsLaidOver(smaller), name + ": the new picture is on");
            Assert.True(panel.DrawsOwnShadow, name);

            h.Resize(width, height);
            var back = h.Render();
            Assert.Equal(2, capture.Scenes.Count);          // the first size was kept, so coming back to it costs nothing
            Assert.True(IsLaidOver(back), name + ": and the first picture is on again");

            h.Resize(width, height, 1.5f);
            h.Render();
            Assert.Equal(3, capture.Scenes.Count);          // the same size at another scale is another picture
        }
    }

    [Fact]
    public void The_drawer_and_the_bookshelf_are_made_of_the_wood_the_person_chose_and_a_new_choice_is_a_new_picture()
    {
        foreach (var (name, make, width, height) in Pieces.Where(p => p.Name is "the drawer" or "the bookshelf"))
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 0.8, Grain = 1.4, Seed = 99 } });
            h.Open(make(h.Services), width, height);
            h.Render();
            Assert.Equal(1, capture.Scenes.Count);
            var look = capture.Scenes[0].Look;
            Assert.Equal(0.8f, look.WoodTone);
            Assert.Equal(1.4f, look.Grain);
            Assert.Equal(99, look.Seed);

            // the next time it is opened, after another choice, it is not given the picture made for the old one; with the same choice it is
            h.Open(make(h.Services), width, height);
            h.Render();
            Assert.Equal(1, capture.Scenes.Count);
            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 0.2 } });
            h.Open(make(h.Services), width, height);
            var picture = h.Render();
            Assert.Equal(2, capture.Scenes.Count);
            Assert.Equal(0.2f, capture.Scenes[1].Look.WoodTone);
            Assert.True(IsLaidOver(picture), name + ": and the new picture is on");
        }
    }

    [Fact]
    public void The_post_box_and_the_console_have_no_wood_in_them_so_a_new_choice_of_wood_does_not_remake_them()
    {
        foreach (var (name, make, width, height) in Pieces.Where(p => p.Name is "the post box" or "the Control Panel"))
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            h.Open(make(h.Services), width, height);
            h.Render();
            Assert.Equal(1, capture.Scenes.Count);

            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 0.9, Grain = 0.4, Seed = 3 } });
            h.Open(make(h.Services), width, height);
            var picture = h.Render();
            Assert.Equal(1, capture.Scenes.Count);          // the same picture, kept
            Assert.True(IsLaidOver(picture), name);
        }
    }

    [Fact]
    public void Four_panels_asking_at_once_each_get_their_picture_because_each_has_a_place_of_its_own_in_the_queue()
    {
        var capture = new Capture();
        var work = new Queue<Action>();
        using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render, furnitureBackground: w => work.Enqueue(w));
        var panels = Pieces.Select(p => (Piece: p, Panel: p.Make(h.Services))).ToList();
        var painted = 0;
        try
        {
            foreach (var (piece, panel) in panels)
            {
                panel.Invalidated += () => painted++;
                panel.Resize(new SizeI(piece.Width, piece.Height), 1f);
                panel.Opening();
                panel.Paint(new PixelBuffer(piece.Width, piece.Height));
                Assert.False(panel.DrawsOwnShadow, piece.Name + " is flat while it waits");
            }

            Assert.Equal(1, work.Count);                    // one other thread, drawing one picture after another
            work.Dequeue()();
            Assert.Equal(4, capture.Scenes.Count);          // none of the four was thrown away for another's sake
            Assert.Equal(4, h.Furniture!.Count);
            h.Clock.Drain();
            Assert.True(painted >= 4, "every panel was told to paint again, and " + painted + " were");

            foreach (var (piece, panel) in panels)
            {
                var picture = new PixelBuffer(piece.Width, piece.Height);
                panel.Paint(picture);
                Assert.True(IsLaidOver(picture), piece.Name + " now stands on its furniture");
                Assert.True(panel.DrawsOwnShadow, piece.Name);
            }
        }
        finally
        {
            foreach (var (_, panel) in panels) panel.Dispose();
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- waiting for it

    [Fact]
    public void While_the_picture_is_being_made_the_panel_shows_its_flat_drawing_and_paints_again_when_it_arrives()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            var capture = new Capture();
            Action? held = null;
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render, furnitureBackground: w => held = w);
            var panel = h.Open(make(h.Services), width, height);

            var flat = h.Render();
            Assert.NotNull(held);                           // the drawing was handed to the other thread
            Assert.Equal(0, capture.Scenes.Count);
            Assert.False(panel.DrawsOwnShadow, name + " is flat while it waits");
            Assert.False(flat[2, 2] == Marker, name);
            Assert.True(Opaque(flat) > width * height / 5, name + " shows something real meanwhile, not an empty hole");

            h.Render();
            Assert.Equal(0, capture.Scenes.Count);          // painting again while it waits does not ask again
            var before = h.Invalidations;
            held!();
            held = null;
            Assert.Equal(1, capture.Scenes.Count);
            h.Clock.Drain();
            Assert.True(h.Invalidations > before, name + " was told to paint again when its picture came");

            var done = h.Render();
            Assert.True(IsLaidOver(done), name);
            Assert.True(panel.DrawsOwnShadow, name);
            Assert.Null(held);                              // and nothing more was asked for
        }
    }

    [Fact]
    public void A_panel_that_has_been_put_away_is_no_longer_told_about_pictures()
    {
        var capture = new Capture();
        using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
        var panel = h.Open(new DrawerPanel(h.Services), 900, 640);
        h.Render();
        panel.Dispose();

        var before = h.Invalidations;
        h.Furniture!.Get("somebody else", "another picture", () =>
        {
            var scene = new StageScene(new StageCamera(8, 8, new System.Numerics.Vector3(4f, 4f, 20f)), new StageLook());
            scene.Body("anything");
            return scene;
        });
        h.Clock.Drain();

        Assert.Equal(2, capture.Scenes.Count);
        Assert.Equal(before, h.Invalidations);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- getting ready in advance

    [Fact]
    public void A_Control_Panel_that_has_read_the_computer_before_it_is_painted_has_the_furniture_the_opening_needs()
    {
        // the plates are as tall as what is written on them, so the console made before the computer has been read is not the console that is opened
        var capture = new Capture();
        using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
        h.System.Battery = new BatteryState(true, false, 0.62f);
        h.System.Network = new NetworkState(true, true, LinkKind.WiFi, "A network with a rather long name that will not fit on one line of the plate");
        var panel = new ControlPanelPanel(h.Services);
        panel.Resize(new SizeI(900, 532), 1f);
        panel.Prepare();                                            // as the warm-up does
        panel.Paint(new PixelBuffer(900, 532));
        Assert.Equal(1, capture.Scenes.Count);

        h.Open(panel, 900, 532);                                    // and then the person opens it
        var opened = h.Render();
        Assert.Equal(1, capture.Scenes.Count);                      // the picture made in advance is the one that was wanted
        Assert.True(IsLaidOver(opened));
        Assert.True(panel.DrawsOwnShadow);
    }

    [Fact]
    public void Preparing_a_panel_reads_the_computer_but_opens_nothing_starts_nothing_and_changes_nothing()
    {
        using var h = new PanelHarness();
        var panel = new ControlPanelPanel(h.Services);
        panel.Resize(new SizeI(900, 532), 1f);
        var before = h.System.VolumeReads;

        panel.Prepare();

        Assert.True(h.System.VolumeReads > before, "the state of the computer was read");
        Assert.False(panel.IsOpen);
        h.Wait(30);
        Assert.Equal(0, h.System.LoadReads);                        // the load is only sampled while the panel is open: no timer was started
        Assert.Equal(0, h.System.VolumeWrites);                     // and reading never writes
        Assert.Empty(h.Announcements);
        Assert.Empty(h.System.Executed);

        // a panel that is open, or has been let go, has nothing to prepare
        h.Open(panel, 900, 532);
        var reads = h.System.VolumeReads;
        panel.Prepare();
        Assert.Equal(reads, h.System.VolumeReads);
        panel.Dispose();
        panel.Prepare();
        Assert.Equal(reads, h.System.VolumeReads);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- when it is not wanted

    [Fact]
    public void Without_a_studio_every_panel_keeps_its_flat_drawing_and_leaves_its_shadow_to_the_desk()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            using var h = new PanelHarness();
            var panel = h.Open(make(h.Services), width, height);
            var picture = h.Render();
            Assert.False(panel.DrawsOwnShadow, name);
            Assert.True(Opaque(picture) > width * height / 5, name + " has a drawing");
        }
    }

    [Fact]
    public void High_contrast_gives_the_flat_drawing_asks_for_no_picture_and_the_furniture_comes_back_with_normal_colours()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            h.Themes.Update(true, 1.0, true);
            var panel = h.Open(make(h.Services), width, height);

            var plain = h.Render();
            Assert.Equal(0, capture.Scenes.Count);
            Assert.Equal(0, h.Furniture!.Count);
            Assert.False(panel.DrawsOwnShadow, name);
            Assert.False(plain[2, 2] == Marker, name);

            h.Themes.Update(false, 1.0, true);
            var back = h.Render();
            Assert.Equal(1, capture.Scenes.Count);
            Assert.True(IsLaidOver(back), name + " is on its furniture again");
            Assert.True(panel.DrawsOwnShadow, name);
        }
    }

    [Fact]
    public void When_the_studio_says_no_the_panel_goes_flat_even_for_a_picture_it_already_has_and_returns_when_it_says_yes()
    {
        foreach (var (name, make, width, height) in Pieces)
        {
            var capture = new Capture();
            using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
            var allowed = false;
            h.Furniture!.Allowed = () => allowed;
            var panel = h.Open(make(h.Services), width, height);

            var flat = h.Render();
            Assert.Equal(0, capture.Scenes.Count);
            Assert.False(panel.DrawsOwnShadow, name + ": compatibility mode draws no furniture");
            Assert.False(flat[2, 2] == Marker, name);

            allowed = true;
            Assert.True(IsLaidOver(h.Render()), name + " has its furniture when the mode allows it");
            Assert.True(panel.DrawsOwnShadow, name);
            Assert.Equal(1, capture.Scenes.Count);

            allowed = false;
            var again = h.Render();
            Assert.False(panel.DrawsOwnShadow, name + ": switched to compatibility while the picture is kept, it is flat at once");
            Assert.False(again[2, 2] == Marker, name);

            allowed = true;
            Assert.True(IsLaidOver(h.Render()), name + " has the kept picture back");
            Assert.Equal(1, capture.Scenes.Count);          // without drawing it again
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the real renderer

    private static string Who(StageImage image, StageScene scene, (float X, float Y) at)
    {
        var id = image.BodyAt((int)at.X, (int)at.Y);
        // the keys, windows and binders are numbered (key0, key1 ...): the tests speak of the kind
        return id == 0 ? "nothing" : scene.Bodies[id - 1].Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
    }

    [Fact]
    public void The_Control_Panels_keys_and_dial_are_drawn_exactly_under_the_widgets_that_work_them()
    {
        var capture = new Capture();
        using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
        h.Open(new ControlPanelPanel(h.Services), 760, 580);
        h.Render();
        var scene = capture.Scenes.Single();
        var image = new StageTracer(scene).Render(default, 2);

        foreach (var key in new[] { "Lock", "Sign out", "Restart", "Shut down" })
        {
            var who = Who(image, scene, h.CentreOf(h.Need(key, "button")));
            Assert.True(who is "key" or "keyring", $"the {key} key is drawn as {who}");
        }
        var dial = Who(image, scene, h.CentreOf(h.Need("Volume", "slider")));
        Assert.True(dial is "knob" or "dial", $"the volume dial is drawn as {dial}");
    }

    [Fact]
    public void The_bookshelfs_binders_are_drawn_exactly_under_the_buttons_that_open_them()
    {
        var capture = new Capture();
        using var h = new PanelHarness(furniture: true, furnitureRender: capture.Render);
        foreach (var program in new[] { "Calculator", "Notepad", "Terminal", "Firefox", "Edge", "Word", "Spotify", "Steam", "Zebra Thing" }) h.Source.Add(program);
        h.LoadApps();
        h.Open(new BookshelfPanel(h.Services), 760, 560);
        h.Render();
        var scene = capture.Scenes.Single();
        var image = new StageTracer(scene).Render(default, 2);

        var binders = h.Nodes.Where(n => n.Role == "button" && AppCategories.InShelfOrder.Any(c => n.Name.StartsWith(AppCategories.Title(c), StringComparison.Ordinal))).ToList();
        Assert.Equal(9, binders.Count);
        foreach (var binder in binders)
            Assert.Equal("binder", Who(image, scene, h.CentreOf(binder)));
    }
}
