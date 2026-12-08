using System.Numerics;

namespace WalnutDesk.Rendering.Stage;

/// <summary>The stuff the furniture is made of. Colours are linear light.</summary>
public static class StageMaterials
{
    public static StageMaterial BlackMetal { get; } = new()
    {
        Albedo = new Vector3(0.030f, 0.030f, 0.033f), Shininess = 38f, Specular = 0.42f, Metal = 0.25f, Reflect = 0.06f,
        Pattern = StagePattern.Brushed, PatternSize = 14f, PatternStrength = 0.55f, PatternAxis = StageAxis.X, Seed = 3,
    };

    public static StageMaterial Charcoal { get; } = new()
    {
        Albedo = new Vector3(0.050f, 0.050f, 0.054f), Shininess = 30f, Specular = 0.32f, Metal = 0.2f, Reflect = 0.05f,
        Pattern = StagePattern.Brushed, PatternSize = 14f, PatternStrength = 0.6f, PatternAxis = StageAxis.X, Seed = 9,
    };

    public static StageMaterial Plastic { get; } = new() { Albedo = new Vector3(0.022f, 0.022f, 0.024f), Shininess = 46f, Specular = 0.55f, Reflect = 0.08f };

    public static StageMaterial Rubber { get; } = new() { Albedo = new Vector3(0.016f, 0.016f, 0.017f), Shininess = 10f, Specular = 0.08f };

    public static StageMaterial Brass { get; } = new()
    {
        Albedo = new Vector3(0.50f, 0.31f, 0.085f), Shininess = 80f, Specular = 0.85f, Metal = 1f, Reflect = 0.26f,
    };

    public static StageMaterial BrassDark { get; } = new()
    {
        Albedo = new Vector3(0.27f, 0.16f, 0.045f), Shininess = 60f, Specular = 0.7f, Metal = 1f, Reflect = 0.18f,
    };

    public static StageMaterial Steel { get; } = new()
    {
        Albedo = new Vector3(0.20f, 0.20f, 0.21f), Shininess = 70f, Specular = 0.7f, Metal = 0.8f, Reflect = 0.30f,
    };

    public static StageMaterial Walnut { get; } = new()
    {
        Albedo = new Vector3(0.62f, 0.50f, 0.42f), Shininess = 26f, Specular = 0.3f, Reflect = 0.03f,
        Pattern = StagePattern.Wood, PatternAxis = StageAxis.Y,
    };

    public static StageMaterial WalnutDark { get; } = new()
    {
        Albedo = new Vector3(0.38f, 0.30f, 0.26f), Shininess = 24f, Specular = 0.26f, Reflect = 0.02f,
        Pattern = StagePattern.Wood, PatternAxis = StageAxis.Y,
    };

    /// <summary>The darker, redder walnut the cases and drawers are made of, so they stand out from the lighter wood of the desk.</summary>
    public static StageMaterial WalnutDeep { get; } = new()
    {
        Albedo = new Vector3(0.40f, 0.255f, 0.165f), Shininess = 30f, Specular = 0.32f, Reflect = 0.03f,
        Pattern = StagePattern.Wood, PatternAxis = StageAxis.Y,
    };

    public static StageMaterial WalnutRibbed { get; } = new()
    {
        Albedo = new Vector3(0.17f, 0.095f, 0.052f), Shininess = 34f, Specular = 0.38f, Reflect = 0.03f,
        Pattern = StagePattern.Ridges, PatternSize = 10f, PatternStrength = 0.42f, PatternAxis = StageAxis.Y, Seed = 21,
    };

    public static StageMaterial Felt { get; } = new()
    {
        Albedo = new Vector3(0.020f, 0.095f, 0.045f), Shininess = 6f, Specular = 0.03f,
        Pattern = StagePattern.Felt, PatternSize = 5f, PatternStrength = 0.55f, Seed = 4,
    };

    public static StageMaterial RedPaint { get; } = new()
    {
        Albedo = new Vector3(0.30f, 0.022f, 0.018f), Shininess = 20f, Specular = 0.24f, Reflect = 0.04f,
        Pattern = StagePattern.Grain, PatternSize = 14f, PatternStrength = 0.28f, Seed = 6,
    };

    public static StageMaterial Paper { get; } = new()
    {
        Albedo = new Vector3(0.72f, 0.66f, 0.52f), Shininess = 8f, Specular = 0.05f,
        Pattern = StagePattern.Paper, PatternSize = 3f, PatternStrength = 0.5f, Seed = 8,
    };

    /// <summary>Dull black, for a plate that light writing is read on (it must not shine, or the writing is lost in the glare).</summary>
    public static StageMaterial Slate { get; } = new() { Albedo = new Vector3(0.012f, 0.010f, 0.009f), Shininess = 5f, Specular = 0.02f };

    /// <summary>The cream card a label is printed on (bright, so the writing on it can be read).</summary>
    public static StageMaterial Label { get; } = new() { Albedo = new Vector3(0.97f, 0.92f, 0.76f), Shininess = 10f, Specular = 0.06f };

    public static StageMaterial Cloth(Vector3 colour) => new()
    {
        Albedo = colour, Shininess = 12f, Specular = 0.10f, Reflect = 0.01f,
        Pattern = StagePattern.Grain, PatternSize = 2.2f, PatternStrength = 0.45f, Seed = 12,
    };

    public static StageMaterial Enamel(Vector3 colour) => new() { Albedo = colour, Shininess = 40f, Specular = 0.7f, Reflect = 0.18f };

    /// <summary>A colour as a display shows it (each of red, green and blue from 0 to 1) as the light it stands for, which is what the materials are given.</summary>
    public static Vector3 Linear(float r, float g, float b)
    {
        static float One(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        return new Vector3(One(r), One(g), One(b));
    }

    public static StageMaterial Glass { get; } = new() { Albedo = new Vector3(0.05f), Shininess = 90f, Specular = 1f, Reflect = 0.55f, Alpha = 0.10f };

    public static StageMaterial Lamp(Vector3 colour, float glow) => new() { Albedo = colour * 0.3f, Shininess = 60f, Specular = 0.6f, Reflect = 0.2f, Emission = colour * glow };
}
