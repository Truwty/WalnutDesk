using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using WalnutDesk.Core;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Quality;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Room;

/// <summary>
/// Everything that decides what the picture of the room looks like: the size of the screen it is for, how much care is taken (the quality), and the look itself (wood,
/// lamp, planks). Two specs that are equal draw the same picture, which is what lets a picture be kept on disk and used again.
/// </summary>
public sealed record RoomSpec(SizeI Screen, QualityProfile Quality, RoomLook Look)
{
    /// <summary>Raised whenever the room is drawn differently, so a picture kept by an older version is never used.</summary>
    public const int RenderVersion = 2;

    /// <summary>The desk top is about 1.2 metres across; the number of planks the person asks for says how wide each plank is.</summary>
    public const float DeskWidthCm = 119f;

    /// <summary>The picture is drawn at this size and stretched to the screen when it is smaller than the screen.</summary>
    public SizeI RenderSize
    {
        get
        {
            var scale = Math.Clamp(Quality.RoomScale, 0.1f, 1f);
            return new SizeI(Math.Max(48, (int)Math.Round(Screen.Width * scale)), Math.Max(32, (int)Math.Round(Screen.Height * scale)));
        }
    }

    /// <summary>How the room is looked at, for the size it is drawn at (the part of the desk shown is the same whatever the size).</summary>
    public RoomView View => RoomView.ForScreen(Math.Max(1, Screen.Width), Math.Max(1, Screen.Height)).WithSize(RenderSize.Width, RenderSize.Height);

    /// <summary>The same room drawn quickly and coarsely, to have something on the screen while the real picture is made.</summary>
    public RoomSpec Draft()
    {
        var q = QualityProfile.For(QualityMode.Compatibility);
        return this with { Quality = q, Look = Look with { SoftShadows = false, FineDetail = false, Antialias = false, ShadowSteps = 12 + q.ShadowSamples } };
    }

    /// <summary>The spec the settings and a (resolved) quality ask for, for a screen of this size in pixels.</summary>
    public static RoomSpec From(DeskSettings settings, QualityProfile quality, SizeI screen)
    {
        var room = settings.Room;
        var lamp = settings.Lighting;
        var look = new RoomLook
        {
            Seed = room.Seed,
            PlankWidthCm = DeskWidthCm / Math.Clamp(room.PlankCount, 3, 14),
            WoodTone = (float)room.WoodTone,
            Grain = (float)room.Grain,
            StainRings = room.StainRings,
            LampIntensity = (float)lamp.LampIntensity,
            LampWarmth = (float)lamp.LampWarmth,
            LampOnRight = lamp.LampSide == LampSide.LowerRight,
            Ambient = (float)lamp.Ambient,
            ShadowSteps = 12 + quality.ShadowSamples,
            SoftShadows = quality.SoftShadows,
            ShadowSoftness = (float)lamp.ShadowSoftness,
            FineDetail = quality.WoodGrainDetail,
            Antialias = quality.Mode != QualityMode.Compatibility,
            ShowDrawer = true,
        };
        return new RoomSpec(screen, quality, look);
    }

    /// <summary>
    /// A short name for the picture this spec draws, for the file it is kept in. <paramref name="salt"/> holds what else changes the drawing (the fonts on the
    /// nameplates). Equal specs give equal names; any change to the look, the size or the quality gives another.
    /// </summary>
    public string Key(string salt)
    {
        var sb = new StringBuilder(256);
        void Add(string v) => sb.Append(v).Append('|');
        string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        string B(bool v) => v ? "1" : "0";
        Add(I(RenderVersion)); Add(Branding.Version); Add(salt);
        Add(I(Screen.Width)); Add(I(Screen.Height)); Add(I(RenderSize.Width)); Add(I(RenderSize.Height));
        Add(I(Look.Seed)); Add(F(Look.PlankWidthCm)); Add(F(Look.WoodTone)); Add(F(Look.Grain)); Add(B(Look.StainRings));
        Add(F(Look.LampIntensity)); Add(F(Look.LampWarmth)); Add(B(Look.LampOnRight)); Add(F(Look.Ambient));
        Add(I(Look.ShadowSteps)); Add(B(Look.SoftShadows)); Add(F(Look.ShadowSoftness)); Add(B(Look.FineDetail)); Add(B(Look.Antialias)); Add(B(Look.ShowDrawer));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }
}
