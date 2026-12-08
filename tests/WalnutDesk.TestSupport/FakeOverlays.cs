using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.TestSupport;

/// <summary>An overlay that is only a record of what it was told, with ways to make the pointer and keys arrive.</summary>
public sealed class FakeOverlay : IOverlay
{
    private static int s_next = 0x9000;

    public FakeOverlay(OverlayRole role, string name)
    {
        Role = role;
        Name = name;
        Handle = s_next++;
    }

    public OverlayRole Role { get; }
    public nint Handle { get; }
    public string Name { get; }
    public RectI Bounds { get; private set; }
    public bool IsVisible { get; private set; }
    public bool IsDisposed { get; private set; }
    public int Presents { get; private set; }
    public PixelBuffer? LastPicture { get; private set; }
    public ZPlacement Z { get; private set; } = ZPlacement.Bottom;
    public int ZCalls { get; private set; }
    public OverlayInput Input { get; private set; } = OverlayInput.Drawn;
    public CursorKind Cursor { get; private set; }
    public bool HasFocus { get; private set; }
    public RectI Caret { get; private set; }

    /// <summary>The factory that made this overlay (it keeps track of who has the keyboard when it is asked to).</summary>
    internal FakeOverlayFactory? Owner { get; set; }

    public void SetBounds(RectI bounds) => Bounds = bounds;

    public void Present(PixelBuffer picture)
    {
        if (picture.Width != Bounds.Width || picture.Height != Bounds.Height)
            throw new InvalidOperationException($"{Name}: picture {picture.Width}x{picture.Height} does not fit overlay {Bounds}.");
        LastPicture = picture;
        Presents++;
    }

    public void Show(bool activate = false) => IsVisible = true;
    public void Hide()
    {
        IsVisible = false;
        HasFocus = false;
        Owner?.Released(this);
    }

    public void SetZ(ZPlacement placement) { Z = placement; ZCalls++; }
    public void SetInput(OverlayInput mode) => Input = mode;
    public void SetCursor(CursorKind cursor) => Cursor = cursor;
    public void Focus()
    {
        IsVisible = true;
        HasFocus = true;
        Owner?.Took(this);
    }

    /// <summary>Windows takes the keyboard away because another window got it: the overlay is told, as it is by the real thing.</summary>
    internal void LoseFocus()
    {
        if (!HasFocus) return;
        HasFocus = false;
        FocusLost?.Invoke();
    }

    public void SetCaret(RectI caret) => Caret = caret;
    public void Dispose()
    {
        IsDisposed = true;
        IsVisible = false;
        HasFocus = false;
        Owner?.Released(this);
    }


    public event Action<PointerEvent>? Pointer;
    public event Action<KeyEvent>? Key;
    public event Action<string>? Text;
    public event Action<CompositionEvent>? Composition;
    public event Action? FocusLost;
    public event Action? CloseRequested;

    public void SendPointer(PointerKind kind, int x, int y, PointerButton button = PointerButton.None, int wheel = 0, KeyModifiers mods = KeyModifiers.None) =>
        Pointer?.Invoke(new PointerEvent(kind, button, x, y, wheel, mods));

    public void Click(int x, int y, PointerButton button = PointerButton.Left)
    {
        SendPointer(PointerKind.Move, x, y);
        SendPointer(PointerKind.Down, x, y, button);
        SendPointer(PointerKind.Up, x, y, button);
    }

    public void SendKey(int vk, bool down = true, KeyModifiers mods = KeyModifiers.None) => Key?.Invoke(new KeyEvent(vk, down, false, mods));
    public void SendText(string text) => Text?.Invoke(text);
    public void SendComposition(CompositionEvent e) => Composition?.Invoke(e);
    public void SendFocusLost() => FocusLost?.Invoke();
    public void SendCloseRequest() => CloseRequested?.Invoke();

    /// <summary>The alpha of a pixel of the last picture (in overlay coordinates), 0 if there is none.</summary>
    public int AlphaAt(int x, int y) => LastPicture is null || x < 0 || y < 0 || x >= LastPicture.Width || y >= LastPicture.Height ? 0 : (int)(LastPicture[x, y] >> 24);
}

public sealed class FakeOverlayFactory : IOverlayFactory
{
    public List<FakeOverlay> Created { get; } = new();

    /// <summary>
    /// Whether the factory keeps track of who has the keyboard, the way Windows does: one overlay at a time has it, and the one that had it is told when another takes it.
    /// Off unless a test asks, so a test of one overlay is not disturbed by the others.
    /// </summary>
    public bool ModelFocus { get; set; }

    /// <summary>The overlay that has the keyboard (only kept when <see cref="ModelFocus"/> is on).</summary>
    public FakeOverlay? Focused { get; private set; }

    /// <summary>An overlay took the keyboard (so Windows' notion of the front window moves to it).</summary>
    public event Action<FakeOverlay>? KeyboardTaken;

    public IOverlay Create(OverlayRole role, string name)
    {
        var overlay = new FakeOverlay(role, name) { Owner = this };
        Created.Add(overlay);
        return overlay;
    }

    internal void Took(FakeOverlay overlay)
    {
        if (!ModelFocus) return;
        var previous = Focused;
        Focused = overlay;
        if (previous is not null && !ReferenceEquals(previous, overlay)) previous.LoseFocus();
        KeyboardTaken?.Invoke(overlay);
    }

    internal void Released(FakeOverlay overlay)
    {
        if (ReferenceEquals(Focused, overlay)) Focused = null;
    }

    /// <summary>A window of another program got the keyboard: the overlay that had it loses it.</summary>
    public void KeyboardWentTo(nint window)
    {
        if (!ModelFocus || Focused is null || Focused.Handle == window) return;
        var old = Focused;
        Focused = null;
        old.LoseFocus();
    }

    public IEnumerable<FakeOverlay> Alive => Created.Where(o => !o.IsDisposed);
    public IEnumerable<FakeOverlay> Visible => Alive.Where(o => o.IsVisible);
    public IEnumerable<FakeOverlay> Of(OverlayRole role) => Alive.Where(o => o.Role == role);
}
