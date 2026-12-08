using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Core.Windows;

public enum OverlayRole
{
    /// <summary>The desk itself: one per monitor, behind every program's windows.</summary>
    Desk,
    /// <summary>The sheet of paper around a program's window.</summary>
    Paper,
    /// <summary>A folded window lying on the desk.</summary>
    Card,
    /// <summary>A piece of furniture opened over everything (drawer, bookshelf, post box, control panel, notebook).</summary>
    Object,
    /// <summary>A short message from the desk itself.</summary>
    Toast,
}

public enum ZMode
{
    /// <summary>Directly above the desktop (and so below every program's windows).</summary>
    Bottom,
    /// <summary>Directly above <see cref="ZPlacement.Reference"/>.</summary>
    Above,
    /// <summary>Directly below <see cref="ZPlacement.Reference"/>.</summary>
    Below,
    /// <summary>Above everything, including always-on-top windows.</summary>
    Top,
}

public readonly record struct ZPlacement(ZMode Mode, nint Reference = 0)
{
    public static readonly ZPlacement Bottom = new(ZMode.Bottom);
    public static readonly ZPlacement Top = new(ZMode.Top);
    public static ZPlacement Above(nint reference) => new(ZMode.Above, reference);
    public static ZPlacement Below(nint reference) => new(ZMode.Below, reference);
}

public enum OverlayInput
{
    /// <summary>The overlay receives the pointer wherever it is drawn (and where it is fully transparent, too).</summary>
    Opaque,
    /// <summary>The overlay receives the pointer only where it is drawn; elsewhere the pointer goes to the window beneath.</summary>
    Drawn,
    /// <summary>The overlay never receives the pointer.</summary>
    None,
}

public enum PointerKind { Move, Down, Up, Wheel, Leave, DoubleClick }

public enum PointerButton { None, Left, Right, Middle }

[Flags]
public enum KeyModifiers { None = 0, Shift = 1, Control = 2, Alt = 4, Windows = 8 }

public readonly record struct PointerEvent(PointerKind Kind, PointerButton Button, int X, int Y, int WheelDelta = 0, KeyModifiers Modifiers = KeyModifiers.None);

public readonly record struct KeyEvent(int VirtualKey, bool Down, bool Repeat, KeyModifiers Modifiers);

/// <summary>What the input method (the keyboard for Chinese, Japanese, Korean and others) is composing right now.</summary>
public readonly record struct CompositionEvent(string Composing, int Caret, string? Committed, bool Ended);

public enum CursorKind { Arrow, Hand, Text, Move, ResizeNS, ResizeEW, ResizeNESW, ResizeNWSE, Grab, Grabbing }

/// <summary>One window of the desk's own: a layer that shows a picture (with transparency), takes pointer and keyboard input, and sits where it is told in the stacking order.</summary>
public interface IOverlay : IDisposable
{
    nint Handle { get; }
    string Name { get; }
    RectI Bounds { get; }
    bool IsVisible { get; }
    bool IsDisposed { get; }

    /// <summary>Moves and resizes the overlay (virtual-screen pixels). The picture must be presented again when the size changes.</summary>
    void SetBounds(RectI bounds);

    /// <summary>Shows <paramref name="picture"/> (which must be exactly the size of the overlay) in it.</summary>
    void Present(PixelBuffer picture);

    void Show(bool activate = false);
    void Hide();
    void SetZ(ZPlacement placement);
    void SetInput(OverlayInput mode);
    void SetCursor(CursorKind cursor);

    /// <summary>Gives the overlay the keyboard (it is shown and made the foreground window).</summary>
    void Focus();

    /// <summary>Tells the input method where the text caret is (overlay coordinates), so its candidate list opens beside it.</summary>
    void SetCaret(RectI caret);

    event Action<PointerEvent>? Pointer;
    event Action<KeyEvent>? Key;
    event Action<string>? Text;
    event Action<CompositionEvent>? Composition;
    event Action? FocusLost;
    event Action? CloseRequested;
}

public interface IOverlayFactory
{
    IOverlay Create(OverlayRole role, string name);
}
