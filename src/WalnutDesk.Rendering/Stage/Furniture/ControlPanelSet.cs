using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Stage.Furniture;

/// <summary>Where the parts of the Control Panel are on its picture, in pixels. The panel works its layout out first; the furniture is then built round it, so that every control lands where its widget is.</summary>
public sealed class ControlPanelPlan
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>How big the screen's pixels are compared with the usual (1 at 96 dots to the inch).</summary>
    public float Scale { get; init; } = 1f;
    /// <summary>The face of the console: the dark metal the controls are set in.</summary>
    public required RectF Face { get; init; }
    /// <summary>The raised strip along the top of the face that holds the scope and the windows.</summary>
    public required RectF Shelf { get; init; }
    public RectF[] Windows { get; init; } = Array.Empty<RectF>();
    /// <summary>The square the round screen is in; null when it is not shown.</summary>
    public RectF? Scope { get; init; }
    /// <summary>The square the volume dial is in.</summary>
    public required RectF Dial { get; init; }
    /// <summary>The grooves the sliders move in.</summary>
    public RectF[] Slots { get; init; } = Array.Empty<RectF>();
    /// <summary>The squares the round keys are in.</summary>
    public RectF[] Keys { get; init; } = Array.Empty<RectF>();
    /// <summary>The colour of each key's cap, as the display shows it (red, green, blue each 0 to 1); missing ones are the usual blue, green, orange and red.</summary>
    public Vector3[] KeyColours { get; init; } = Array.Empty<Vector3>();

    /// <summary>Everything the drawing depends on, as text: two plans with the same signature give the same picture.</summary>
    public string Signature()
    {
        var sb = new System.Text.StringBuilder("control|", 256);
        static string F(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        void R(RectF r) => sb.Append(F(r.X)).Append(',').Append(F(r.Y)).Append(',').Append(F(r.Width)).Append(',').Append(F(r.Height)).Append(';');
        sb.Append(Width).Append('x').Append(Height).Append('@').Append(F(Scale)).Append('|');
        R(Face);
        R(Shelf);
        sb.Append('w');
        foreach (var r in Windows) R(r);
        sb.Append('s');
        if (Scope is { } sc) R(sc);
        sb.Append('d');
        R(Dial);
        sb.Append('l');
        foreach (var r in Slots) R(r);
        sb.Append('k');
        foreach (var r in Keys) R(r);
        foreach (var c in KeyColours) sb.Append(F(c.X * 100f)).Append(',').Append(F(c.Y * 100f)).Append(',').Append(F(c.Z * 100f)).Append(';');
        return sb.ToString();
    }
}

/// <summary>What can move on the Control Panel.</summary>
public sealed record ControlPanelState
{
    /// <summary>0 to 1 for each slider, in the order of the plan's slots.</summary>
    public double[] Sliders { get; init; } = Array.Empty<double>();
    /// <summary>The key held down (index), or -1.</summary>
    public int KeyDown { get; init; } = -1;
    /// <summary>The key the pointer is over, or -1: it glows.</summary>
    public int KeyHover { get; init; } = -1;
}

/// <summary>The Control Panel as furniture: a console of dark brushed metal between two ribbed walnut cheeks, with brass bezels, a round screen, windows, a dial, sliders and keys.</summary>
public sealed class ControlPanelSet
{
    private static readonly Vector3[] KeyColours =
    {
        new(0.07f, 0.17f, 0.62f), new(0.04f, 0.34f, 0.12f), new(0.50f, 0.20f, 0.04f), new(0.60f, 0.03f, 0.03f),
    };

    private readonly ControlPanelPlan _plan;
    private readonly FurnitureKit _k;
    private readonly StageBody?[] _thumbs;
    private readonly StageBody?[] _keys;
    private readonly float _zShelf;
    private readonly float _u;
    private ControlPanelState _state = new();

    private ControlPanelSet(ControlPanelPlan plan, StageScene scene)
    {
        _plan = plan;
        Scene = scene;
        _k = new FurnitureKit(scene);
        _u = Math.Max(0.5f, plan.Scale);
        _zShelf = 16f * _u;
        _thumbs = new StageBody?[plan.Slots.Length];
        _keys = new StageBody?[plan.Keys.Length];
    }

    public StageScene Scene { get; }
    public ControlPanelPlan Plan => _plan;

    /// <summary>How high above the face the front of the shelf stands, in pixels (a widget drawn on the shelf's face is placed with this).</summary>
    public float ShelfDepth => _zShelf;

    public static ControlPanelSet Create(ControlPanelPlan plan)
    {
        var w = plan.Width;
        var h = plan.Height;
        var u = Math.Max(0.5f, plan.Scale);
        var eye = new Vector3(w * 0.48f, h * 1.34f, w * 1.62f);
        var camera = new StageCamera(w, h, eye);
        var floorY = h - (plan.Face.Bottom + 20f * u);
        var look = new StageLook
        {
            KeyPosition = new Vector3(w * 0.10f, h * 1.75f, w * 1.15f),
            KeyPower = 1.85f,
            UnitsPerCm = w / 42f,
            FloorY = floorY,
            FloorShadow = 0.66f,
            Ambient = 0.15f,
        };
        var set = new ControlPanelSet(plan, new StageScene(camera, look));
        set.BuildStatic();
        return set;
    }

    private void BuildStatic()
    {
        var p = _plan;
        var u = _u;
        var cam = Scene.Camera;
        var face = p.Face;
        var floorY = Scene.Look.FloorY;

        // the plinth the console stands on
        var plinth = Scene.Body("plinth");
        var plinthRect = RectF.FromLtrb(face.X - 12f * u, face.Bottom - 6f * u, face.Right + 12f * u, face.Bottom + 20f * u);
        _k.Slab(plinth, plinthRect, 26f * u, 90f * u, 5f * u, StageMaterials.Plastic);
        // the lip of brass along its front
        _k.Slab(plinth, RectF.FromLtrb(plinthRect.X + 14f * u, plinthRect.Y + 14f * u, plinthRect.Right - 14f * u, plinthRect.Bottom - 3f * u), 28f * u, 4f * u, 1.5f * u, StageMaterials.BrassDark);

        // the console: a deep block of brushed dark metal
        var console = Scene.Body("console");
        _k.Slab(console, face, 0f, 150f * u, 12f * u, StageMaterials.Charcoal);

        // the cheeks: two stacks of ribbed walnut, each in two steps, the taller behind
        var cheekW = Math.Max(24f * u, face.X - 6f * u);
        var cheeks = Scene.Body("cheeks");
        var topY = Math.Max(2f * u, face.Y - 22f * u);
        var left = RectF.FromLtrb(face.X - cheekW, topY, face.X + 8f * u, face.Bottom + 4f * u);
        var right = RectF.FromLtrb(face.Right - 8f * u, topY, face.Right + cheekW, face.Bottom + 4f * u);
        var lowerTop = topY + (face.Bottom - topY) * 0.42f;
        foreach (var side in new[] { left, right })
        {
            _k.Slab(cheeks, side, 34f * u, 190f * u, 9f * u, StageMaterials.WalnutRibbed);
            var step = RectF.FromLtrb(side.X - 4f * u, lowerTop, side.Right + 4f * u, side.Bottom);
            _k.Slab(cheeks, step, 78f * u, 150f * u, 9f * u, StageMaterials.WalnutRibbed);
        }

        // the raised shelf of the top row, with its edge catching the light
        var shelf = Scene.Body("shelf");
        _k.Slab(shelf, p.Shelf, _zShelf, 80f * u, 7f * u, StageMaterials.BlackMetal);

        // screws in the corners of the face
        var screws = Scene.Body("screws");
        foreach (var (sx, sy) in new[] { (face.X + 13f * u, face.Y + 13f * u), (face.Right - 13f * u, face.Y + 13f * u), (face.X + 13f * u, face.Bottom - 13f * u), (face.Right - 13f * u, face.Bottom - 13f * u) })
        {
            _k.Drum(screws, sx, sy, 4.8f * u, 4f * u, 4f * u, 1.2f * u, StageMaterials.Brass);
        }

        // the windows: a brass bezel round each, a recess behind it that the printed card fills; the top row stands on the shelf, the rest on the face
        for (var i = 0; i < p.Windows.Length; i++)
        {
            var win = Scene.Body("window" + i);
            var r = p.Windows[i];
            var c = new Vector2(r.X + r.Width / 2f, r.Y + r.Height / 2f);
            var floor = p.Shelf.Contains(c.X, c.Y) ? _zShelf : 0f;
            _k.Slab(win, r.Inflate(7f * u), floor + 6f * u, 14f * u, 3.5f * u, StageMaterials.Brass);
            _k.CarveSlab(win, r.Inflate(2f * u), floor + 7f * u, 30f * u, 1.5f * u);
            _k.Slab(win, r.Inflate(4f * u), floor - 5f * u, 6f * u, 1.5f * u, StageMaterials.BlackMetal);
        }

        // the round screen
        if (p.Scope is { } sc)
        {
            var scope = Scene.Body("scope");
            var cx = sc.X + sc.Width / 2f;
            var cy = sc.Y + sc.Height / 2f;
            var rr = Math.Min(sc.Width, sc.Height) / 2f;
            _k.Drum(scope, cx, cy, rr + 9f * u, _zShelf + 3f * u, 12f * u, 4f * u, StageMaterials.Brass);
            _k.CarveDrum(scope, cx, cy, rr + 1.5f * u, _zShelf + 4f * u, 40f * u);
            _k.Drum(scope, cx, cy, rr + 6f * u, _zShelf - 6f * u, 8f * u, 2f * u, StageMaterials.BlackMetal);
            _k.Ring(scope, cx, cy, rr + 3.5f * u, 4f * u, _zShelf + 7f * u, StageMaterials.BrassDark);
        }

        // the dial: a brass plate with a black knob in the middle
        var dial = Scene.Body("dial");
        var dc = new Vector2(p.Dial.X + p.Dial.Width / 2f, p.Dial.Y + p.Dial.Height / 2f);
        var dr = Math.Min(p.Dial.Width, p.Dial.Height) / 2f;
        _k.Drum(dial, dc.X, dc.Y, dr, 7f * u, 12f * u, 3.5f * u, StageMaterials.Brass);
        _k.Drum(dial, dc.X, dc.Y, dr * 0.66f, 9f * u, 3f * u, 1f * u, StageMaterials.BrassDark);
        var knob = Scene.Body("knob");
        _k.Drum(knob, dc.X, dc.Y, dr * 0.58f, 30f * u, 24f * u, 9f * u, StageMaterials.Plastic);
        _k.Drum(knob, dc.X, dc.Y, dr * 0.50f, 32f * u, 3f * u, 2f * u, StageMaterials.BlackMetal);

        // the grooves the sliders run in, each with a brass edge
        for (var i = 0; i < p.Slots.Length; i++)
        {
            var slot = Scene.Body("slot" + i);
            var r = p.Slots[i];
            _k.Slab(slot, r.Grow(6f * u, 5f * u), 6f * u, 10f * u, 3f * u, StageMaterials.Brass);
            _k.CarveSlab(slot, r.Grow(1.5f * u, 1.2f * u), 7f * u, 24f * u, 2f * u);
            _k.Slab(slot, r.Grow(3f * u, 2.5f * u), -2f * u, 4f * u, 1.5f * u, StageMaterials.BlackMetal);
            _thumbs[i] = Scene.Body("thumb" + i);
        }

        // the keys: a brass ring round each, a domed cap that sinks when it is pressed
        for (var i = 0; i < p.Keys.Length; i++)
        {
            var ring = Scene.Body("keyring" + i);
            var r = p.Keys[i];
            var cx = r.X + r.Width / 2f;
            var cy = r.Y + r.Height / 2f;
            var kr = Math.Min(r.Width, r.Height) / 2f;
            _k.Drum(ring, cx, cy, kr, 5f * u, 10f * u, 4f * u, StageMaterials.Brass);
            _k.CarveDrum(ring, cx, cy, kr * 0.78f, 6f * u, 30f * u);
            _k.Drum(ring, cx, cy, kr * 0.8f, -2f * u, 4f * u, 1f * u, StageMaterials.BlackMetal);
            _keys[i] = Scene.Body("key" + i);
        }

        BuildMoving(_state);
        _ = cam;
        _ = floorY;
    }

    /// <summary>Puts the parts that move where the state says. Called when the set is made and again for each change.</summary>
    private void BuildMoving(ControlPanelState state)
    {
        var u = _u;
        for (var i = 0; i < _thumbs.Length; i++)
        {
            var body = _thumbs[i]!;
            body.Adds.Clear();
            var r = _plan.Slots[i];
            var v = i < state.Sliders.Length ? Math.Clamp(state.Sliders[i], 0.0, 1.0) : 0.0;
            var thumbW = 24f * u;
            var cx = r.X + thumbW / 2f + (r.Width - thumbW) * (float)v;
            var cy = r.Y + r.Height / 2f;
            var cap = new RectF(cx - thumbW / 2f, cy - 17f * u, thumbW, 34f * u);
            _k.Slab(body, cap, 20f * u, 22f * u, 6f * u, StageMaterials.Plastic);
            _k.Slab(body, new RectF(cap.X + 3f * u, cap.Y + 3f * u, cap.Width - 6f * u, 5f * u), 21.5f * u, 2f * u, 1.2f * u, StageMaterials.Steel);
            _k.Slab(body, new RectF(cx - 1.2f * u, cap.Y + 10f * u, 2.4f * u, cap.Height - 16f * u), 21f * u, 2f * u, 1f * u, StageMaterials.Brass);
        }
        for (var i = 0; i < _keys.Length; i++)
        {
            var body = _keys[i]!;
            body.Adds.Clear();
            var r = _plan.Keys[i];
            var cx = r.X + r.Width / 2f;
            var cy = r.Y + r.Height / 2f;
            var kr = Math.Min(r.Width, r.Height) / 2f * 0.74f;
            var down = state.KeyDown == i;
            var glow = state.KeyHover == i ? 0.35f : 0.1f;
            var colour = i < _plan.KeyColours.Length ? _plan.KeyColours[i] : KeyColours[Math.Min(i, KeyColours.Length - 1)];
            var cap = StageMaterials.Lamp(colour, glow);
            _k.Drum(body, cx, cy, kr, down ? 4f * u : 11f * u, 12f * u, 5f * u, cap);
            _k.Drum(body, cx, cy, kr * 0.62f, down ? 5f * u : 12.5f * u, 2f * u, 1f * u, StageMaterials.Lamp(colour * 1.4f, glow * 1.6f));
        }
        Scene.Touch();
    }

    public void Apply(ControlPanelState state)
    {
        _state = state;
        BuildMoving(state);
    }

    public ControlPanelState State => _state;
}
