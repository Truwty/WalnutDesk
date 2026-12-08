using System.Numerics;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Desktop.Desk;

/// <summary>A thing on the desk that can be pointed at and used.</summary>
public enum DeskTarget
{
    /// <summary>Bare desk.</summary>
    None,
    /// <summary>The console's body and its lit display (it shows the time).</summary>
    Console,
    ClockButton,
    DayButton,
    MemoButton,
    PowerButton,
    ControlPanel,
    PostBox,
    /// <summary>The brass plate for the ALL APPS index book.</summary>
    AllApps,
    /// <summary>The drawer's brass pull and front rail.</summary>
    Drawer,
    /// <summary>The leather notebook on the left of the desk: the settings.</summary>
    Notebook,
}

public static class DeskTargets
{
    /// <summary>The things that can be reached with the keyboard, in the order Tab visits them.</summary>
    public static readonly IReadOnlyList<DeskTarget> TabOrder = new[]
    {
        DeskTarget.ControlPanel, DeskTarget.ClockButton, DeskTarget.DayButton, DeskTarget.MemoButton, DeskTarget.PowerButton,
        DeskTarget.PostBox, DeskTarget.AllApps, DeskTarget.Notebook, DeskTarget.Drawer,
    };

    /// <summary>What a screen reader and the hover label call it.</summary>
    public static string Label(DeskTarget t) => t switch
    {
        DeskTarget.Console => "Clock",
        DeskTarget.ClockButton => "Clock",
        DeskTarget.DayButton => "Calendar",
        DeskTarget.MemoButton => "Memo pad",
        DeskTarget.PowerButton => "Power: lock, sign out, restart or shut down",
        DeskTarget.ControlPanel => "Control panel",
        DeskTarget.PostBox => "Post box",
        DeskTarget.AllApps => "All apps",
        DeskTarget.Drawer => "Drawer",
        DeskTarget.Notebook => "Settings notebook",
        _ => string.Empty,
    };

    /// <summary>The panel a thing on the desk opens, or null for bare desk.</summary>
    public static PanelId? Panel(DeskTarget t) => t switch
    {
        DeskTarget.Console or DeskTarget.ClockButton => PanelId.Clock,
        DeskTarget.DayButton => PanelId.Calendar,
        DeskTarget.MemoButton => PanelId.Memo,
        DeskTarget.PowerButton or DeskTarget.ControlPanel => PanelId.Control,
        DeskTarget.PostBox => PanelId.Post,
        DeskTarget.AllApps => PanelId.Bookshelf,
        DeskTarget.Drawer => PanelId.Drawer,
        DeskTarget.Notebook => PanelId.Settings,
        _ => null,
    };

    /// <summary>The thing on the desk a panel belongs to: where the camera looks while it is open (None when it belongs to nothing on the desk).</summary>
    public static DeskTarget For(PanelId id) => id switch
    {
        PanelId.Drawer => DeskTarget.Drawer,
        PanelId.Bookshelf => DeskTarget.AllApps,
        PanelId.Post => DeskTarget.PostBox,
        PanelId.Control => DeskTarget.ControlPanel,
        PanelId.Settings => DeskTarget.Notebook,
        PanelId.Calendar or PanelId.Memo or PanelId.Clock => DeskTarget.Console,
        _ => DeskTarget.None,
    };

    /// <summary>The place on the screen a thing occupies (where the camera looks, and where its focus ring goes). Empty when it is not in the picture.</summary>
    public static RectF Bounds(RoomFrame frame, DeskTarget t) => t switch
    {
        DeskTarget.Console => frame.BoundsOf(RoomObject.Console),
        DeskTarget.ClockButton => frame.ConsoleButtonRect(0),
        DeskTarget.DayButton => frame.ConsoleButtonRect(1),
        DeskTarget.MemoButton => frame.ConsoleButtonRect(2),
        DeskTarget.PowerButton => frame.ConsoleButtonRect(3),
        DeskTarget.ControlPanel => frame.BoundsOf(RoomObject.ControlPanel),
        DeskTarget.PostBox => frame.BoundsOf(RoomObject.PostBox),
        DeskTarget.AllApps => frame.BoundsOf(RoomObject.AllAppsPlate),
        DeskTarget.Drawer => frame.BoundsOf(RoomObject.DrawerHandle),
        DeskTarget.Notebook => frame.BoundsOf(RoomObject.Notebook),
        _ => default,
    };
}

/// <summary>Finds what is under a point of the room.</summary>
public static class RoomHits
{
    /// <summary>How far outside a console button a point still counts as on it (the buttons are small).</summary>
    private const float ButtonSlack = 2f;

    public static DeskTarget At(RoomFrame? frame, Vector2 point)
    {
        if (frame is null) return DeskTarget.None;
        switch (frame.ObjectAt(point.X, point.Y))
        {
            case RoomObject.Console:
                var buttons = new[] { DeskTarget.ClockButton, DeskTarget.DayButton, DeskTarget.MemoButton, DeskTarget.PowerButton };
                for (var i = 0; i < buttons.Length; i++)
                    if (frame.ConsoleButtonRect(i).Inflate(ButtonSlack).Contains(point)) return buttons[i];
                return DeskTarget.Console;
            case RoomObject.ControlPanel: return DeskTarget.ControlPanel;
            case RoomObject.PostBox: return DeskTarget.PostBox;
            case RoomObject.AllAppsPlate: return DeskTarget.AllApps;
            case RoomObject.DrawerHandle: return DeskTarget.Drawer;
            case RoomObject.Notebook: return DeskTarget.Notebook;
            default: return DeskTarget.None;
        }
    }
}
