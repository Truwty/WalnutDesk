using System.Numerics;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Desktop.Paper;

/// <summary>The colours and the way the light falls on a sheet. High contrast turns the paper plain white and the ink black, with no soft shades.</summary>
public sealed record PaperStyle(Rgba Front, Rgba Back, Rgba Edge, Rgba Ink, Rgba InkMuted, Rgba Accent, Vector2 ShadowDir, float Shadow, bool HighContrast)
{
    /// <param name="warmth">0 is a cool white paper, 1 a warm cream.</param>
    /// <param name="shadowStrength">1 is the usual shadow.</param>
    /// <param name="shadowDir">Which way shadows fall on the screen (away from the lamp).</param>
    public static PaperStyle Create(double warmth, double shadowStrength, bool highContrast, Vector2 shadowDir)
    {
        var dir = shadowDir.LengthSquared() < 1e-4f ? new Vector2(-0.7f, -0.7f) : Vector2.Normalize(shadowDir);
        var shadow = (float)Math.Clamp(shadowStrength, 0.0, 2.0);
        if (highContrast)
            return new PaperStyle(Rgba.White, Rgba.FromHex(0xEEEEEE), Rgba.Black, Rgba.Black, Rgba.Black, Rgba.FromHex(0x8B0000), dir, shadow, true);
        var w = (float)Math.Clamp(warmth, 0.0, 1.0);
        var front = Rgba.Lerp(Rgba.FromHex(0xF4F1E8), Rgba.FromHex(0xF0E6CF), w);
        return new PaperStyle(front, front.Scaled(0.955f), Rgba.FromHex(0x4A3B2C).WithAlpha(0.45f), Rgba.FromHex(0x3B2F24), Rgba.FromHex(0x7A6A58),
            Rgba.FromHex(0xA3352A), dir, shadow, false);
    }
}
