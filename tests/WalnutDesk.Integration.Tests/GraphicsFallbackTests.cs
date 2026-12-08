using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>
/// When the room cannot be drawn at all (a screen too large for the picture to be made, a failure inside the drawing) the desk must not stop or hide the person's
/// computer: that screen keeps plain wood, the person is told what to do about it in the post box, and everything else carries on.
/// </summary>
public class RoomFailureTests
{
    /// <summary>A screen far larger than any real one: the picture for it is refused, which is how a failure of the drawing is made to happen without breaking the drawing.</summary>
    private static readonly SizeI TooLarge = new(120000, 80000);

    [Fact]
    public void A_room_that_cannot_be_drawn_is_reported_in_the_post_box_and_the_desk_carries_on()
    {
        using var rig = new DirectorRig(size: TooLarge);
        rig.DrawRooms();

        Assert.True(rig.Log.Has("Room", "draw.failed"), "The failure is in the log.");
        Assert.True(rig.Log.Has("Desk", "room.failed"));
        Assert.Equal(1, rig.LettersTitled("could not draw the room"));
        var letter = rig.LetterTitled("could not draw the room")!;
        Assert.Contains("plain dark wood", letter.Body);
        Assert.Contains("Graphics", letter.Body);
        Assert.Null(rig.Surface().Frame);
        Assert.Contains("(1 unread)", rig.Platform.Tray.Item(TrayCommand.PostBox)!.Text);

        // the desk still takes its commands, and ends as asked
        Assert.False(rig.Director.IsQuitting);
        rig.Director.Quit();
        Assert.True(rig.Director.IsQuitting);
        Assert.Equal(0, rig.Platform.ExitCode);
    }

    [Fact]
    public void Several_screens_that_fail_make_one_letter_not_one_for_each()
    {
        using var rig = new DirectorRig(screens: 2, size: TooLarge);
        rig.DrawRooms();
        Assert.Equal(1, rig.LettersTitled("could not draw the room"));
    }

    [Fact]
    public void A_failure_on_one_screen_does_not_take_the_picture_from_another()
    {
        // two screens: the main one is a normal size, the other cannot be drawn
        using var rig = new DirectorRig(screens: 2, before: r =>
        {
            var second = r.Platform.Windows.MonitorList[1];
            r.Platform.Windows.MonitorList[1] = second with { Bounds = new RectI(second.Bounds.X, 0, TooLarge.Width, TooLarge.Height), WorkArea = new RectI(second.Bounds.X, 0, TooLarge.Width, TooLarge.Height - 20) };
        });
        rig.DrawRooms();
        Assert.NotNull(rig.Surface(1).Frame);
        Assert.Null(rig.Surface(2).Frame);
        Assert.Equal(1, rig.LettersTitled("could not draw the room"));
    }
}
