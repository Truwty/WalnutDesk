using System.Numerics;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Desktop.Desk;

/// <summary>
/// Where the desk is looked at from. At rest the whole picture of the room fills the screen. To look at something the view moves in towards it, and back again
/// afterwards: the view is a rectangle of the picture that is stretched to fill the screen. A new movement starts from wherever the last one had got to, so the camera
/// can be turned round in the middle of a move. With motion switched off the view simply jumps.
/// </summary>
public sealed class CameraRig
{
    /// <summary>How much closer the camera goes to look at something.</summary>
    public const float DefaultZoom = 1.22f;

    private readonly Animator _animator;
    private readonly Action _changed;
    private Tween? _tween;
    private RectF _visible;
    private SizeI _screen;

    public CameraRig(Animator animator, Action changed)
    {
        _animator = animator;
        _changed = changed;
    }

    /// <summary>The part of the picture (in screen pixels) that fills the screen now.</summary>
    public RectF Visible => _visible;

    public SizeI Screen => _screen;

    public bool IsMoving => _tween is { State: TweenState.Running };

    public bool IsAtRest => !IsMoving && Math.Abs(_visible.Width - _screen.Width) < 0.01f && Math.Abs(_visible.X) < 0.01f && Math.Abs(_visible.Y) < 0.01f;

    /// <summary>How much the picture is magnified (1 at rest).</summary>
    public float Zoom => _screen.Width <= 0 || _visible.Width <= 0 ? 1f : _screen.Width / _visible.Width;

    /// <summary>The screen changed size: the camera goes back to rest at once.</summary>
    public void Fit(SizeI screen)
    {
        if (screen == _screen && _visible.Width > 0) return;
        Stop();
        _screen = screen;
        _visible = new RectF(0, 0, Math.Max(1, screen.Width), Math.Max(1, screen.Height));
        _changed();
    }

    /// <summary>Moves in towards a place on the screen. <paramref name="pull"/> says how far towards the middle of the screen the place is drawn (0 keeps it where it is).</summary>
    public void Focus(RectF target, float zoom = DefaultZoom, float pull = 0.6f, double seconds = 0.4)
    {
        if (_screen.Width <= 0 || _screen.Height <= 0) return;
        zoom = Math.Clamp(float.IsNaN(zoom) ? DefaultZoom : zoom, 1f, 3f);
        pull = Math.Clamp(float.IsNaN(pull) ? 0.6f : pull, 0f, 1f);
        var w = _screen.Width / zoom;
        var h = _screen.Height / zoom;
        var centre = target.IsEmpty ? new Vector2(_screen.Width / 2f, _screen.Height / 2f) : target.Center;
        var cx = _screen.Width / 2f + (centre.X - _screen.Width / 2f) * pull;
        var cy = _screen.Height / 2f + (centre.Y - _screen.Height / 2f) * pull;
        var x = Math.Clamp(cx - w / 2f, 0f, _screen.Width - w);
        var y = Math.Clamp(cy - h / 2f, 0f, _screen.Height - h);
        MoveTo(new RectF(x, y, w, h), seconds, Easing.InOutCubic);
    }

    /// <summary>Moves back out to the whole desk.</summary>
    public void Rest(double seconds = 0.34) => MoveTo(new RectF(0, 0, Math.Max(1, _screen.Width), Math.Max(1, _screen.Height)), seconds, Easing.InOutCubic);

    /// <summary>Stops where it is.</summary>
    public void Stop()
    {
        _tween?.Cancel();
        _tween = null;
    }

    private void MoveTo(RectF to, double seconds, Easing easing)
    {
        var from = _visible;
        _tween?.Cancel();
        _tween = null;
        if (SameView(from, to)) return;
        _tween = _animator.Start(0f, 1f, seconds, easing, t =>
        {
            _visible = new RectF(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, from.Width + (to.Width - from.Width) * t, from.Height + (to.Height - from.Height) * t);
            _changed();
        });
    }

    private static bool SameView(RectF a, RectF b) =>
        Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.01f && Math.Abs(a.Width - b.Width) < 0.01f && Math.Abs(a.Height - b.Height) < 0.01f;

    /// <summary>Turns a point on the screen into the point of the room under it (for finding what the pointer is over).</summary>
    public Vector2 ToRoom(Vector2 screenPoint)
    {
        if (_screen.Width <= 0) return screenPoint;
        var s = _visible.Width / _screen.Width;
        return new Vector2(_visible.X + screenPoint.X * s, _visible.Y + screenPoint.Y * s);
    }

    /// <summary>Turns a point of the room into the point of the screen it appears at.</summary>
    public Vector2 ToScreen(Vector2 roomPoint)
    {
        if (_visible.Width <= 0) return roomPoint;
        var s = _screen.Width / _visible.Width;
        return new Vector2((roomPoint.X - _visible.X) * s, (roomPoint.Y - _visible.Y) * s);
    }

    /// <summary>
    /// What turns a picture of the room (drawn <paramref name="pictureScale"/> pixels for each screen pixel) into the screen as the camera sees it. The room is drawn
    /// as the view's rectangle stretched to the screen.
    /// </summary>
    public Matrix3x2 PictureToScreen(float pictureScaleX, float pictureScaleY)
    {
        var s = _visible.Width <= 0 ? 1f : _screen.Width / _visible.Width;
        // picture pixel -> room (screen) pixel -> screen pixel as seen
        return Matrix3x2.CreateScale(1f / Math.Max(1e-6f, pictureScaleX), 1f / Math.Max(1e-6f, pictureScaleY))
               * Matrix3x2.CreateTranslation(-_visible.X, -_visible.Y)
               * Matrix3x2.CreateScale(s);
    }
}
