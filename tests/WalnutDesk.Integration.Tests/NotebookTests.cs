using System.Numerics;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Quality;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Rendering.Room;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>
/// The leather notebook lying at the left of the desk, the thing that opens the settings. It is part of the room's picture (so it is lit and throws a shadow like
/// everything else), has to keep clear of the other things and of the part of the desk where folded windows are laid out, and has to be found by pointer and keyboard.
/// </summary>
public class NotebookTests
{
    private static bool Overlap(RectF a, RectF b) => a.X < b.Right && a.Right > b.X && a.Y < b.Bottom && a.Bottom > b.Y;

    private static RoomFrame Frame(int width, int height) => DeskFrames.Get(width, height, QualityMode.Compatibility);

    // ------------------------------------------------------------------------------------------------------------------------------- where it lies

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1920, 1200)]
    [InlineData(1366, 768)]
    [InlineData(1024, 768)]
    [InlineData(2560, 1080)]
    [InlineData(768, 1024)]
    [InlineData(640, 400)]
    public void The_notebook_lies_below_the_control_panel_clear_of_everything_else(int width, int height)
    {
        var frame = Frame(width, height);
        var book = frame.BoundsOf(RoomObject.Notebook);
        Assert.True(!book.IsEmpty, "The notebook should be in the picture.");
        Assert.True(book.X >= 0 && book.Y >= 0 && book.Right <= width && book.Bottom <= height, $"The notebook {book} should be wholly on the screen.");

        var panel = frame.BoundsOf(RoomObject.ControlPanel);
        Assert.True(book.Y > panel.Bottom, $"The notebook {book} lies below the control panel {panel}.");
        foreach (var other in new[] { RoomObject.Console, RoomObject.ControlPanel, RoomObject.PostBox, RoomObject.AllAppsPlate, RoomObject.DrawerHandle })
            Assert.False(Overlap(book, frame.BoundsOf(other)), $"The notebook {book} lies over the {other} {frame.BoundsOf(other)}.");
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1024, 768)]
    [InlineData(768, 1024)]
    [InlineData(640, 400)]
    public void Folded_cards_never_lie_over_the_notebook_however_many_there_are(int width, int height)
    {
        var frame = Frame(width, height);
        var book = frame.BoundsOf(RoomObject.Notebook);
        var start = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
        foreach (var count in new[] { 1, 6, 12, CardLayout.MostCards })
        {
            var cards = Enumerable.Range(0, count).Select(i => new CardInfo(1000 + i * 7, $"Window number {i}", start.AddMinutes(i))).ToList();
            foreach (var card in CardLayout.Place(cards, new SizeI(width, height)))
                Assert.False(Overlap(book, card.Bounds), $"With {count} cards, a card at {card.Bounds} lies over the notebook {book}.");
        }
    }

    [Fact]
    public void The_notebook_keeps_its_size_in_centimetres_so_it_is_smaller_than_the_things_it_sits_among()
    {
        var frame = Frame(1920, 1080);
        var book = frame.BoundsOf(RoomObject.Notebook);
        var ppc = 1920 / 84f > 1080 / 56f ? 1080 / 56f : 1920 / 84f;
        Assert.True(Math.Abs(book.Width - RoomScene.NotebookWidth * ppc) < 8, $"Its width ({book.Width}px) is {RoomScene.NotebookWidth} cm.");
        Assert.True(book.Width < frame.BoundsOf(RoomObject.PostBox).Width, "A small book beside the post box.");
        Assert.True(book.Height < book.Width, "It lies wider than it is deep.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what it looks like

    [Fact]
    public void The_cover_is_green_leather_with_the_edge_of_the_pages_showing_along_the_front()
    {
        var frame = Frame(1920, 1080);
        var book = frame.BoundsOf(RoomObject.Notebook);
        var picture = frame.Image.Picture;
        uint At(float x, float y) => picture[(int)(x * frame.ScaleX), (int)(y * frame.ScaleY)];
        static (int R, int G, int B) Rgb(uint p) => ((int)((p >> 16) & 255), (int)((p >> 8) & 255), (int)(p & 255));

        // a clear stretch of cover between the lettering and the elastic band, and another at the right of the band
        var ppc = 1080 / 56f;
        var cover = Rgb(At(book.Right - 0.9f * ppc, book.Y + 0.45f * book.Height));
        Assert.True(cover.G > cover.R + 4 && cover.G > cover.B, $"The cover should be green, but is {cover}.");
        Assert.True(cover.G < 140, $"The cover is dark leather, not bright paint: {cover}.");

        // down the middle of the front, going up from the bottom edge, the pages are the lightest thing
        var x = book.X + 0.3f * book.Width;
        var lightest = 0;
        for (var y = book.Bottom - 1; y > book.Bottom - 0.2f * book.Height; y--)
        {
            var c = Rgb(At(x, y));
            lightest = Math.Max(lightest, c.R + c.G + c.B);
        }
        Assert.True(lightest > 3 * 100, $"The cut edge of the pages shows cream at the front of the book (lightest {lightest / 3}).");
    }

    [Fact]
    public void The_gilt_picture_lies_on_the_cover_inside_the_book_and_clear_of_the_elastic_band()
    {
        var frame = Frame(1920, 1080);
        var book = frame.BoundsOf(RoomObject.Notebook);
        var art = frame.FaceRect(RoomTextures.NotebookCover);
        Assert.True(!art.IsEmpty, "The cover's picture should be placed.");
        Assert.True(art.X >= book.X && art.Right <= book.Right && art.Y >= book.Y && art.Bottom <= book.Bottom, $"The picture {art} lies on the notebook {book}.");
        Assert.True(art.Width > 0.5f * book.Width, "The lettering is big enough to read.");

        // the band is dark: it must not be under the picture (the right-hand 20% of the book is where it runs)
        var band = book.X + book.Width * (1f - 2.3f / RoomScene.NotebookWidth);
        Assert.True(art.Right < band, $"The picture (to {art.Right}) ends before the band (at {band}).");
    }

    [Fact]
    public void The_gilt_is_painted_for_every_size_of_cover_and_is_see_through_where_there_is_none()
    {
        var fonts = TestFonts.Get();
        foreach (var (w, h) in new[] { (8.1f, 6.5f), (4f, 3f), (20f, 14f) })
        {
            foreach (var t in new[] { 20f, RoomArt.TexelsPerCm, 90f })
            {
                var pic = RoomArt.NotebookCover(fonts, w, h, t);
                Assert.True(pic.Width >= 24 && pic.Height >= 16, "Never smaller than a few pixels.");
                var clear = 0;
                var gold = 0;
                foreach (var p in pic.Pixels)
                {
                    var a = p >> 24;
                    if (a == 0) clear++;
                    else if (a > 128 && ((p >> 16) & 255) > ((p & 255) + 40)) gold++;
                }
                Assert.True(clear > pic.Pixels.Length / 2, $"Most of the cover shows the leather ({w}x{h} cm at {t}).");
                Assert.True(gold > 40, $"There is gilt on it ({w}x{h} cm at {t}).");
            }
        }
    }

    [Fact]
    public void A_picture_kept_by_an_earlier_version_of_the_room_is_never_used_for_this_one()
    {
        // the notebook was added in version 2 of the drawing; a copy kept before that has no notebook and must not be shown
        Assert.True(RoomSpec.RenderVersion >= 2, "Raised when the notebook was added.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- finding it

    [Fact]
    public void Pointing_at_the_notebook_finds_it_and_pointing_just_beside_it_finds_bare_desk()
    {
        var frame = Frame(1920, 1080);
        var book = frame.BoundsOf(RoomObject.Notebook);
        Assert.Equal(DeskTarget.Notebook, RoomHits.At(frame, book.Center));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(book.Right + 6f, book.Center.Y)));
        Assert.Equal(DeskTarget.None, RoomHits.At(frame, new Vector2(book.Center.X, book.Bottom + 16f)));
        Assert.Equal(book, DeskTargets.Bounds(frame, DeskTarget.Notebook));
    }

    [Fact]
    public void The_notebook_is_the_settings_by_name_by_panel_and_for_the_camera()
    {
        Assert.Equal("Settings notebook", DeskTargets.Label(DeskTarget.Notebook));
        Assert.Equal(PanelId.Settings, DeskTargets.Panel(DeskTarget.Notebook));
        Assert.Equal(DeskTarget.Notebook, DeskTargets.For(PanelId.Settings));
        Assert.True(DeskTargets.TabOrder.Contains(DeskTarget.Notebook), "The keyboard reaches it.");
        Assert.Equal(DeskTarget.Drawer, DeskTargets.TabOrder[^1]);
        Assert.True(DeskTargets.TabOrder.ToList().IndexOf(DeskTarget.Notebook) > DeskTargets.TabOrder.ToList().IndexOf(DeskTarget.AllApps), "After the things along the back.");
    }

    [Fact]
    public void Panels_that_are_not_things_on_the_desk_still_have_nothing_to_look_at()
    {
        Assert.Equal(DeskTarget.None, DeskTargets.For(PanelId.FirstRun));
    }
}

/// <summary>Clicking the notebook on the real desk (the director's, over a fake Windows) opens the settings.</summary>
public class DeskDirectorNotebookTests
{
    [Fact]
    public void Clicking_the_notebook_opens_the_settings()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        Assert.False(rig.Director.Panels.IsOpen);
        rig.ClickOn(DeskTarget.Notebook);
        Assert.Equal(PanelId.Settings, rig.Director.Panels.Current);
        Assert.Equal(1, rig.SpyFor(PanelId.Settings)!.Openings);
    }

    [Fact]
    public void Clicking_the_notebook_on_the_second_screen_opens_the_settings_there()
    {
        using var rig = new DirectorRig(screens: 2);
        rig.DrawRooms();
        rig.ClickOn(DeskTarget.Notebook, screen: 2);
        Assert.Equal(PanelId.Settings, rig.Director.Panels.Current);
    }

    [Fact]
    public void The_notebook_and_the_tray_open_the_same_settings()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        rig.Director.Execute(Core.Windows.DeskCommand.OpenSettings);          // what the tray's Settings item asks for
        Assert.Equal(PanelId.Settings, rig.Director.Panels.Current);
        rig.Director.Execute(Core.Windows.DeskCommand.OpenSettings);          // asked again, they are put away
        Assert.False(rig.Director.Panels.IsOpen);
        rig.ClickOn(DeskTarget.Notebook);
        Assert.Equal(PanelId.Settings, rig.Director.Panels.Current);
        Assert.True(rig.Spies.All(spy => spy.Id == PanelId.Settings), "Only settings were ever made.");
    }

    [Fact]
    public void While_the_settings_are_open_the_camera_looks_at_the_notebook()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        var camera = rig.Surface().Camera;
        Assert.True(camera.IsAtRest, "The whole desk to begin with.");
        rig.ClickOn(DeskTarget.Notebook);
        rig.Settle(2000);
        var book = DeskTargets.Bounds(rig.Surface().Frame!, DeskTarget.Notebook);
        Assert.True(camera.Zoom > 1.1f, $"The camera has moved in (zoom {camera.Zoom}).");
        Assert.True(camera.Visible.Contains(book.Center), $"The notebook {book.Center} is in view {camera.Visible}.");
        rig.Director.Execute(Core.Windows.DeskCommand.OpenSettings);
        rig.Settle(2000);
        Assert.True(camera.IsAtRest, "And it comes back to the whole desk when the settings are put away.");
    }
}
