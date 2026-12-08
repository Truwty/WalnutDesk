using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

public enum Glyph
{
    None, Plus, Minus, Close, Check, ChevronLeft, ChevronRight, ChevronUp, ChevronDown, Search, Trash, Pin, Unpin, Gear, Speaker, Mute, Wifi, NoWifi, Cable, Bluetooth, Sun,
    Lock, Power, Restart, SignOut, Sleep, Folder, Calendar, Note, Letter, Clock, Grid, Book, Lamp, Drawer, ArrowUp, ArrowDown, Export, Info, Warning, Page, Eye,
}

/// <summary>The small pictures on buttons and labels, drawn as lines so they stay sharp at any scale and take the colour of the text.</summary>
public static class Glyphs
{
    public static void Draw(Canvas canvas, Glyph glyph, RectF box, Rgba color, float stroke = 0f)
    {
        if (glyph == Glyph.None || box.Width < 2f) return;
        var size = Math.Min(box.Width, box.Height);
        var cx = box.X + box.Width / 2f;
        var cy = box.Y + box.Height / 2f;
        var s = size;
        var w = stroke > 0f ? stroke : Math.Max(1.4f, size * 0.09f);
        var brush = Brush.Solid(color);
        var left = cx - s / 2f;
        var top = cy - s / 2f;
        Vector2 P(float x, float y) => new(left + x * s, top + y * s);
        void Line(float x0, float y0, float x1, float y1) => canvas.Line(P(x0, y0).X, P(x0, y0).Y, P(x1, y1).X, P(x1, y1).Y, w, brush, LineCap.Round);
        void Poly(bool close, params (float X, float Y)[] pts)
        {
            var path = new VectorPath();
            for (var i = 0; i < pts.Length; i++)
            {
                var p = P(pts[i].X, pts[i].Y);
                if (i == 0) path.MoveTo(p.X, p.Y); else path.LineTo(p.X, p.Y);
            }
            if (close) path.Close();
            canvas.Stroke(path, w, brush, LineCap.Round);
        }
        void FillPoly(params (float X, float Y)[] pts)
        {
            var path = new VectorPath();
            for (var i = 0; i < pts.Length; i++)
            {
                var p = P(pts[i].X, pts[i].Y);
                if (i == 0) path.MoveTo(p.X, p.Y); else path.LineTo(p.X, p.Y);
            }
            canvas.Fill(path.Close(), brush);
        }
        void Ring(float x, float y, float r) => canvas.StrokeCircle(P(x, y).X, P(x, y).Y, r * s, w, brush);
        void Dot(float x, float y, float r) => canvas.FillCircle(P(x, y).X, P(x, y).Y, r * s, brush);
        void ArcPath(float x, float y, float r, float fromDeg, float toDeg) =>
            canvas.Stroke(VectorPath.Arc(P(x, y).X, P(x, y).Y, r * s, fromDeg * MathF.PI / 180f, toDeg * MathF.PI / 180f), w, brush, LineCap.Round);
        void Round(float x0, float y0, float x1, float y1, float r) =>
            canvas.StrokeRoundRect(RectF.FromLtrb(P(x0, y0).X, P(x0, y0).Y, P(x1, y1).X, P(x1, y1).Y), r * s, w, brush);

        switch (glyph)
        {
            case Glyph.Plus: Line(0.2f, 0.5f, 0.8f, 0.5f); Line(0.5f, 0.2f, 0.5f, 0.8f); break;
            case Glyph.Minus: Line(0.2f, 0.5f, 0.8f, 0.5f); break;
            case Glyph.Close: Line(0.24f, 0.24f, 0.76f, 0.76f); Line(0.76f, 0.24f, 0.24f, 0.76f); break;
            case Glyph.Check: Poly(false, (0.2f, 0.54f), (0.42f, 0.76f), (0.8f, 0.28f)); break;
            case Glyph.ChevronLeft: Poly(false, (0.62f, 0.22f), (0.36f, 0.5f), (0.62f, 0.78f)); break;
            case Glyph.ChevronRight: Poly(false, (0.38f, 0.22f), (0.64f, 0.5f), (0.38f, 0.78f)); break;
            case Glyph.ChevronUp: Poly(false, (0.22f, 0.62f), (0.5f, 0.36f), (0.78f, 0.62f)); break;
            case Glyph.ChevronDown: Poly(false, (0.22f, 0.38f), (0.5f, 0.64f), (0.78f, 0.38f)); break;
            case Glyph.ArrowUp: Line(0.5f, 0.82f, 0.5f, 0.2f); Poly(false, (0.26f, 0.42f), (0.5f, 0.18f), (0.74f, 0.42f)); break;
            case Glyph.ArrowDown: Line(0.5f, 0.18f, 0.5f, 0.8f); Poly(false, (0.26f, 0.58f), (0.5f, 0.82f), (0.74f, 0.58f)); break;
            case Glyph.Search: Ring(0.43f, 0.43f, 0.24f); Line(0.62f, 0.62f, 0.84f, 0.84f); break;
            case Glyph.Trash:
                Line(0.18f, 0.27f, 0.82f, 0.27f); Poly(false, (0.38f, 0.27f), (0.38f, 0.15f), (0.62f, 0.15f), (0.62f, 0.27f));
                Poly(false, (0.26f, 0.27f), (0.3f, 0.86f), (0.7f, 0.86f), (0.74f, 0.27f)); Line(0.42f, 0.42f, 0.42f, 0.72f); Line(0.58f, 0.42f, 0.58f, 0.72f); break;
            case Glyph.Pin: case Glyph.Unpin:
                // a drawing pin: the head, the flange it sits on, and the needle
                Poly(true, (0.36f, 0.1f), (0.64f, 0.1f), (0.61f, 0.42f), (0.78f, 0.58f), (0.22f, 0.58f), (0.39f, 0.42f));
                Line(0.5f, 0.58f, 0.5f, 0.92f);
                if (glyph == Glyph.Unpin) Line(0.1f, 0.92f, 0.9f, 0.1f);
                break;
            case Glyph.Gear:
                Ring(0.5f, 0.5f, 0.16f);
                for (var i = 0; i < 8; i++)
                {
                    var a = i * MathF.PI / 4f;
                    Line(0.5f + MathF.Cos(a) * 0.28f, 0.5f + MathF.Sin(a) * 0.28f, 0.5f + MathF.Cos(a) * 0.4f, 0.5f + MathF.Sin(a) * 0.4f);
                }
                Ring(0.5f, 0.5f, 0.28f);
                break;
            case Glyph.Speaker: case Glyph.Mute:
                FillPoly((0.14f, 0.4f), (0.3f, 0.4f), (0.48f, 0.22f), (0.48f, 0.78f), (0.3f, 0.6f), (0.14f, 0.6f));
                if (glyph == Glyph.Speaker) { ArcPath(0.46f, 0.5f, 0.2f, -45, 45); ArcPath(0.46f, 0.5f, 0.34f, -45, 45); }
                else { Line(0.62f, 0.38f, 0.86f, 0.62f); Line(0.86f, 0.38f, 0.62f, 0.62f); }
                break;
            case Glyph.Wifi: case Glyph.NoWifi:
                ArcPath(0.5f, 0.82f, 0.22f, -135, -45); ArcPath(0.5f, 0.82f, 0.38f, -135, -45); ArcPath(0.5f, 0.82f, 0.54f, -135, -45); Dot(0.5f, 0.82f, 0.05f);
                if (glyph == Glyph.NoWifi) Line(0.15f, 0.15f, 0.85f, 0.85f);
                break;
            case Glyph.Cable: Round(0.2f, 0.2f, 0.8f, 0.55f, 0.04f); Line(0.5f, 0.55f, 0.5f, 0.8f); Line(0.28f, 0.8f, 0.72f, 0.8f); break;
            case Glyph.Bluetooth: Poly(false, (0.28f, 0.3f), (0.72f, 0.7f), (0.5f, 0.88f), (0.5f, 0.12f), (0.72f, 0.3f), (0.28f, 0.7f)); break;
            case Glyph.Sun:
                Ring(0.5f, 0.5f, 0.17f);
                for (var i = 0; i < 8; i++)
                {
                    var a = i * MathF.PI / 4f;
                    Line(0.5f + MathF.Cos(a) * 0.28f, 0.5f + MathF.Sin(a) * 0.28f, 0.5f + MathF.Cos(a) * 0.4f, 0.5f + MathF.Sin(a) * 0.4f);
                }
                break;
            case Glyph.Lock: Round(0.24f, 0.46f, 0.76f, 0.86f, 0.06f); ArcPath(0.5f, 0.46f, 0.17f, 180, 360); Dot(0.5f, 0.66f, 0.05f); break;
            case Glyph.Power: ArcPath(0.5f, 0.52f, 0.32f, -60, 240); Line(0.5f, 0.1f, 0.5f, 0.45f); break;
            case Glyph.Restart: ArcPath(0.5f, 0.5f, 0.32f, -50, 250); Poly(false, (0.62f, 0.12f), (0.72f, 0.28f), (0.54f, 0.3f)); break;
            case Glyph.SignOut: Poly(false, (0.45f, 0.18f), (0.2f, 0.18f), (0.2f, 0.82f), (0.45f, 0.82f)); Line(0.38f, 0.5f, 0.82f, 0.5f); Poly(false, (0.66f, 0.34f), (0.82f, 0.5f), (0.66f, 0.66f)); break;
            case Glyph.Sleep: ArcPath(0.5f, 0.5f, 0.32f, 40, 320); ArcPath(0.66f, 0.42f, 0.26f, 130, 300); break;
            case Glyph.Folder: Poly(true, (0.12f, 0.24f), (0.4f, 0.24f), (0.48f, 0.34f), (0.88f, 0.34f), (0.88f, 0.8f), (0.12f, 0.8f)); break;
            case Glyph.Calendar: Round(0.14f, 0.2f, 0.86f, 0.84f, 0.06f); Line(0.14f, 0.4f, 0.86f, 0.4f); Line(0.34f, 0.1f, 0.34f, 0.28f); Line(0.66f, 0.1f, 0.66f, 0.28f); break;
            case Glyph.Note: case Glyph.Page: Round(0.2f, 0.12f, 0.8f, 0.88f, 0.05f); Line(0.32f, 0.34f, 0.68f, 0.34f); Line(0.32f, 0.5f, 0.68f, 0.5f); Line(0.32f, 0.66f, 0.56f, 0.66f); break;
            case Glyph.Letter: Round(0.12f, 0.24f, 0.88f, 0.76f, 0.05f); Poly(false, (0.12f, 0.28f), (0.5f, 0.56f), (0.88f, 0.28f)); break;
            case Glyph.Clock: Ring(0.5f, 0.5f, 0.38f); Line(0.5f, 0.5f, 0.5f, 0.26f); Line(0.5f, 0.5f, 0.68f, 0.58f); break;
            case Glyph.Grid:
                for (var gx = 0; gx < 3; gx++) for (var gy = 0; gy < 3; gy++) Dot(0.24f + gx * 0.26f, 0.24f + gy * 0.26f, 0.065f);
                break;
            case Glyph.Book: Poly(false, (0.5f, 0.22f), (0.12f, 0.16f), (0.12f, 0.76f), (0.5f, 0.82f), (0.88f, 0.76f), (0.88f, 0.16f), (0.5f, 0.22f)); Line(0.5f, 0.22f, 0.5f, 0.82f); break;
            case Glyph.Lamp: Poly(true, (0.3f, 0.14f), (0.7f, 0.14f), (0.84f, 0.5f), (0.16f, 0.5f)); Line(0.5f, 0.5f, 0.5f, 0.8f); Line(0.3f, 0.86f, 0.7f, 0.86f); break;
            case Glyph.Drawer: Round(0.1f, 0.3f, 0.9f, 0.8f, 0.05f); Line(0.38f, 0.5f, 0.62f, 0.5f); break;
            case Glyph.Export: Line(0.5f, 0.64f, 0.5f, 0.14f); Poly(false, (0.3f, 0.32f), (0.5f, 0.12f), (0.7f, 0.32f)); Poly(false, (0.2f, 0.56f), (0.2f, 0.86f), (0.8f, 0.86f), (0.8f, 0.56f)); break;
            case Glyph.Info: Ring(0.5f, 0.5f, 0.38f); Line(0.5f, 0.44f, 0.5f, 0.72f); Dot(0.5f, 0.3f, 0.045f); break;
            case Glyph.Warning: Poly(true, (0.5f, 0.12f), (0.9f, 0.84f), (0.1f, 0.84f)); Line(0.5f, 0.4f, 0.5f, 0.62f); Dot(0.5f, 0.74f, 0.04f); break;
            case Glyph.Eye: Poly(true, (0.1f, 0.5f), (0.3f, 0.32f), (0.7f, 0.32f), (0.9f, 0.5f), (0.7f, 0.68f), (0.3f, 0.68f)); Ring(0.5f, 0.5f, 0.1f); break;
        }
    }
}
