using WalnutDesk.Components.Furniture;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>
/// The 3D furniture as the desk wires it: one studio shared by all the panels, drawing only while the graphics level allows it, shut with the desk, and filled in advance by
/// the warm-up so that the first opening of each piece finds its picture already made. (How a panel and the studio get on is tested with the panels; the studio itself, with the
/// studio. What is left is that the director put the two together.)
/// </summary>
public class DeskDirectorFurnitureTests
{
    /// <summary>A studio the director can be given: it draws at once, on the calling thread, with a stand-in that keeps each scene it was asked to draw.</summary>
    private sealed class Studio
    {
        public FurnitureStudio? Made;
        public readonly List<StageScene> Scenes = new();

        public Func<IScheduler, ILog, FurnitureStudio> Maker =>
            (scheduler, log) => Made = new FurnitureStudio(scheduler, log, work => work(), 1, 10, Draw);

        private PixelBuffer Draw(StageScene scene, CancellationToken cancel, int threads)
        {
            Scenes.Add(scene);
            var picture = new PixelBuffer(scene.Camera.Width, scene.Camera.Height);
            picture.Clear(0xFF00FF00u);
            return picture;
        }
    }

    private static Func<DeskSettings, DeskSettings> At(QualityMode mode) => s => s with { Performance = s.Performance with { Quality = mode } };

    [Fact]
    public void The_panels_are_given_the_studio_the_desk_made_and_without_one_they_are_given_none()
    {
        var studio = new Studio();
        using (var rig = new DirectorRig(settings: At(QualityMode.Medium), furniture: studio.Maker))
        {
            rig.Director.Execute(DeskCommand.ToggleMemo);
            Assert.NotNull(studio.Made);
            Assert.Same(studio.Made, rig.Services!.Furniture);
        }

        using var plain = new DirectorRig(settings: At(QualityMode.Medium));
        plain.Director.Execute(DeskCommand.ToggleMemo);
        Assert.Null(plain.Services!.Furniture);
    }

    [Theory]
    [InlineData(QualityMode.Compatibility, false)]
    [InlineData(QualityMode.Low, true)]
    [InlineData(QualityMode.Medium, true)]
    [InlineData(QualityMode.High, true)]
    [InlineData(QualityMode.Ultra, true)]
    public void The_furniture_is_drawn_at_every_graphics_level_except_the_flat_one(QualityMode mode, bool drawn)
    {
        var studio = new Studio();
        using var rig = new DirectorRig(settings: At(mode), furniture: studio.Maker);
        Assert.NotNull(studio.Made);
        Assert.Equal(drawn, studio.Made!.Allowed!());
    }

    [Fact]
    public void Changing_the_graphics_level_while_the_desk_runs_switches_the_furniture_on_and_off_with_it()
    {
        var studio = new Studio();
        using var rig = new DirectorRig(settings: At(QualityMode.Medium), furniture: studio.Maker);
        Assert.True(studio.Made!.Allowed!());

        rig.Director.Settings.Update(s => s with { Performance = s.Performance with { Quality = QualityMode.Compatibility } });
        rig.Settle(100);
        Assert.False(studio.Made.Allowed!(), "a slow computer or a remote session is not given the extra work");

        rig.Director.Settings.Update(s => s with { Performance = s.Performance with { Quality = QualityMode.High } });
        rig.Settle(100);
        Assert.True(studio.Made.Allowed!());
    }

    [Fact]
    public void The_studio_is_shut_with_the_desk_and_makes_nothing_more()
    {
        var studio = new Studio();
        var rig = new DirectorRig(settings: At(QualityMode.Medium), furniture: studio.Maker);
        var made = studio.Made!;
        StageScene Scene()
        {
            var scene = new StageScene(new StageCamera(8, 8, new System.Numerics.Vector3(4f, 4f, 20f)), new StageLook());
            scene.Body("anything");
            return scene;
        }

        Assert.NotNull(made.Get("test", "a picture", Scene));
        Assert.Equal(1, made.Count);

        rig.Dispose();

        Assert.Equal(0, made.Count);
        Assert.Null(made.Get("test", "another picture", Scene));
        Assert.Equal(1, studio.Scenes.Count);
    }

    private static string Line(DirectorRig rig)
    {
        rig.Director.Execute(DeskCommand.OpenSettings);
        var line = rig.Services!.Actions.Diagnostics().Single(l => l.Name == "3D furniture");
        return line.Value;
    }

    [Fact]
    public void The_diagnostics_page_says_whether_the_furniture_is_on_and_what_it_has_drawn()
    {
        using (var none = new DirectorRig(settings: At(QualityMode.Medium)))
            Assert.Equal("not made in this run", Line(none));

        var flat = new Studio();
        using (var rig = new DirectorRig(settings: At(QualityMode.Compatibility), furniture: flat.Maker))
            Assert.StartsWith("off: the plainest drawing", Line(rig));

        var studio = new Studio();
        using (var rig = new DirectorRig(settings: At(QualityMode.Medium), furniture: studio.Maker))
        {
            Assert.Equal("on; nothing drawn yet", Line(rig));
            studio.Made!.Get("test", "a picture", () =>
            {
                var scene = new StageScene(new StageCamera(8, 8, new System.Numerics.Vector3(4f, 4f, 20f)), new StageLook());
                scene.Body("anything");
                return scene;
            });
            Assert.StartsWith("on; 1 drawn, the last in ", Line(rig));
            Assert.EndsWith(" s", Line(rig));
        }

        var contrast = new Studio();
        using (var rig = new DirectorRig(settings: s => At(QualityMode.Medium)(s) with { Accessibility = s.Accessibility with { HighContrast = true } }, furniture: contrast.Maker))
            Assert.StartsWith("off: Windows high contrast is on", Line(rig));
    }

    [Fact]
    public void The_warm_up_draws_all_four_pieces_and_the_first_opening_of_each_finds_its_picture_ready()
    {
        var studio = new Studio();
        using var rig = new DirectorRig(size: DirectorRig.Large, settings: At(QualityMode.Medium), realPanels: true, warmUp: true, furniture: studio.Maker);
        var clock = rig.Platform.Scheduler;
        Assert.Equal(0, studio.Scenes.Count);                       // nothing at start: the person is not made to wait for it
        clock.Advance(10_000);
        Assert.Equal(4, studio.Scenes.Count);                       // the drawer, the shelf, the post box and the console
        Assert.Equal(4, studio.Made!.Count);
        Assert.Empty(rig.PanelLayers);                              // none of it shown

        foreach (var command in new[] { DeskCommand.ToggleDrawer, DeskCommand.ToggleBookshelf, DeskCommand.TogglePostBox, DeskCommand.ToggleControlPanel })
        {
            rig.Director.Execute(command);
            Assert.True(rig.Director.Panels.IsOpen, command + " opens");
            rig.Settle(100);
            Assert.True(studio.Scenes.Count == 4, $"{command} opened on a picture that had to be drawn again; the scenes were " + string.Join(", ", studio.Scenes.Select(x => x.Camera.Width + "x" + x.Camera.Height)));
            rig.Director.Execute(command);
            rig.Settle(400);
            Assert.False(rig.Director.Panels.IsOpen, command + " is put away");
        }
    }
}
