using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

public enum LabelFont { Sans, SansBold, Serif, SerifBold, SerifItalic, Mono }

/// <summary>Which of the theme's text colours to use. Naming the purpose rather than the colour lets the high-contrast theme change them all at once.</summary>
public enum Tone { Ink, Soft, Faint, Accent, Danger, OnAccent, Link, OnDark, DangerOnDark }

/// <summary>The colours and fonts every panel is drawn with: warm paper and dark ink by default, black and white and yellow in high contrast.</summary>
public sealed class Theme
{
    public required Rgba Paper { get; init; }
    public required Rgba PaperShade { get; init; }
    public required Rgba Ink { get; init; }
    /// <summary>Text on the dark wood and felt of the drawer and the shelf.</summary>
    public required Rgba OnDark { get; init; }
    public required Rgba InkSoft { get; init; }
    public required Rgba InkFaint { get; init; }
    public required Rgba Rule { get; init; }
    public required Rgba Accent { get; init; }
    public required Rgba AccentHover { get; init; }
    public required Rgba AccentPress { get; init; }
    public required Rgba OnAccent { get; init; }
    public required Rgba Danger { get; init; }
    /// <summary>The warning colour for text on dark wood or metal (the ordinary one is too dark to read there).</summary>
    public required Rgba DangerOnDark { get; init; }
    public required Rgba Field { get; init; }
    public required Rgba FieldRule { get; init; }
    public required Rgba Focus { get; init; }
    public required Rgba Selection { get; init; }
    public required Rgba Felt { get; init; }
    public required Rgba Brass { get; init; }
    public required Rgba Wood { get; init; }
    public required Rgba WoodDark { get; init; }
    public required Rgba Shadow { get; init; }

    public required Font Sans { get; init; }
    public required Font SansBold { get; init; }
    public required Font Serif { get; init; }
    public required Font SerifBold { get; init; }
    public required Font SerifItalic { get; init; }
    public required Font Mono { get; init; }

    public bool HighContrast { get; init; }
    /// <summary>How much larger (or smaller) text is than usual; row heights follow it.</summary>
    public float TextScale { get; init; } = 1f;
    /// <summary>
    /// Whether a ring is drawn round the control that has the keyboard while the keyboard is being used. A person who finds the ring distracting can turn it off in
    /// the settings; high contrast always draws it.
    /// </summary>
    public bool FocusRings { get; init; } = true;

    public Font FontFor(LabelFont f) => f switch
    {
        LabelFont.SansBold => SansBold,
        LabelFont.Serif => Serif,
        LabelFont.SerifBold => SerifBold,
        LabelFont.SerifItalic => SerifItalic,
        LabelFont.Mono => Mono,
        _ => Sans,
    };

    public Rgba ToneColor(Tone t) => t switch
    {
        Tone.Soft => InkSoft,
        Tone.Faint => InkFaint,
        Tone.Accent => Accent,
        Tone.Danger => Danger,
        Tone.OnAccent => OnAccent,
        Tone.Link => HighContrast ? Focus : Accent,
        Tone.OnDark => OnDark,
        Tone.DangerOnDark => DangerOnDark,
        _ => Ink,
    };

    public static Theme Create(FontLibrary fonts, bool highContrast = false, double textScale = 1.0, bool focusRings = true)
    {
        var scale = (float)Math.Clamp(textScale, 0.75, 2.0);
        var common = (Sans: fonts.Get(FontRole.Sans), SansBold: fonts.Get(FontRole.SansBold), Serif: fonts.Get(FontRole.Serif), SerifBold: fonts.Get(FontRole.SerifBold),
            SerifItalic: fonts.Get(FontRole.SerifItalic), Mono: fonts.Get(FontRole.Mono));

        if (highContrast)
        {
            return new Theme
            {
                Paper = Rgba.FromHex(0x000000), PaperShade = Rgba.FromHex(0x1A1A1A), Ink = Rgba.FromHex(0xFFFFFF), OnDark = Rgba.FromHex(0xFFFFFF), InkSoft = Rgba.FromHex(0xFFFFFF), InkFaint = Rgba.FromHex(0xC0C0C0),
                Rule = Rgba.FromHex(0xFFFFFF), Accent = Rgba.FromHex(0xFFFF00), AccentHover = Rgba.FromHex(0xFFFFA0), AccentPress = Rgba.FromHex(0xC8C800), OnAccent = Rgba.FromHex(0x000000),
                Danger = Rgba.FromHex(0xFF8080), DangerOnDark = Rgba.FromHex(0xFF8080), Field = Rgba.FromHex(0x000000), FieldRule = Rgba.FromHex(0xFFFFFF), Focus = Rgba.FromHex(0x00FFFF), Selection = Rgba.FromHex(0x1AEBFF).WithAlpha(0.55f),
                Felt = Rgba.FromHex(0x000000), Brass = Rgba.FromHex(0xFFFF00), Wood = Rgba.FromHex(0x000000), WoodDark = Rgba.FromHex(0x000000), Shadow = Rgba.FromHex(0x000000),
                Sans = common.Sans, SansBold = common.SansBold, Serif = common.Sans, SerifBold = common.SansBold, SerifItalic = common.Sans, Mono = common.Mono,
                HighContrast = true, TextScale = scale, FocusRings = true,
            };
        }

        return new Theme
        {
            Paper = Rgba.FromHex(0xF4EBD9), PaperShade = Rgba.FromHex(0xE7DAC0), Ink = Rgba.FromHex(0x2B2118), OnDark = Rgba.FromHex(0xF6EEDD), InkSoft = Rgba.FromHex(0x5E4E3D), InkFaint = Rgba.FromHex(0x8E7E69),
            Rule = Rgba.FromHex(0xCDBBA0), Accent = Rgba.FromHex(0xA8481F), AccentHover = Rgba.FromHex(0x8F3A16), AccentPress = Rgba.FromHex(0x76300F), OnAccent = Rgba.FromHex(0xFFF8EC),
            Danger = Rgba.FromHex(0x9E2417), DangerOnDark = Rgba.FromHex(0xFFA08C), Field = Rgba.FromHex(0xFBF6EA), FieldRule = Rgba.FromHex(0x857252), Focus = Rgba.FromHex(0x1F5FBF), Selection = Rgba.FromHex(0x2F6FD0).WithAlpha(0.32f),
            Felt = Rgba.FromHex(0x2E4A3C), Brass = Rgba.FromHex(0xC9A24B), Wood = Rgba.FromHex(0x5A3A22), WoodDark = Rgba.FromHex(0x3A2314), Shadow = Rgba.FromHex(0x1A0F08),
            Sans = common.Sans, SansBold = common.SansBold, Serif = common.Serif, SerifBold = common.SerifBold, SerifItalic = common.SerifItalic, Mono = common.Mono,
            HighContrast = false, TextScale = scale, FocusRings = focusRings,
        };
    }

    /// <summary>The ratio of brightness between two colours, 1 (the same) to 21 (black on white). Text should have at least 4.5 against what it is on.</summary>
    public static double Contrast(Rgba a, Rgba b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        var hi = Math.Max(la, lb);
        var lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static double Luminance(Rgba c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);

    private static double Lin(float v) => v <= 0.04045f ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
}
