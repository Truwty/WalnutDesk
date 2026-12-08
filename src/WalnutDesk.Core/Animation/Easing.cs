namespace WalnutDesk.Core.Animation;

public enum Easing
{
    Linear,
    InQuad,
    OutQuad,
    InOutQuad,
    OutCubic,
    InOutCubic,
    OutBack,
    OutBounce,
    OutExpo,
}

public static class Easings
{
    /// <summary>The eased value for progress <paramref name="t"/> (0..1). It is 0 at 0 and 1 at 1 for every curve.</summary>
    public static float Apply(Easing easing, float t)
    {
        t = t < 0 ? 0 : t > 1 ? 1 : t;
        switch (easing)
        {
            case Easing.InQuad: return t * t;
            case Easing.OutQuad: return 1 - (1 - t) * (1 - t);
            case Easing.InOutQuad: return t < 0.5f ? 2 * t * t : 1 - MathF.Pow(-2 * t + 2, 2) / 2;
            case Easing.OutCubic: return 1 - MathF.Pow(1 - t, 3);
            case Easing.InOutCubic: return t < 0.5f ? 4 * t * t * t : 1 - MathF.Pow(-2 * t + 2, 3) / 2;
            case Easing.OutBack:
            {
                const float c1 = 1.70158f;
                const float c3 = c1 + 1;
                return 1 + c3 * MathF.Pow(t - 1, 3) + c1 * MathF.Pow(t - 1, 2);
            }
            case Easing.OutBounce:
            {
                const float n1 = 7.5625f, d1 = 2.75f;
                if (t < 1 / d1) return n1 * t * t;
                if (t < 2 / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
                if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
                t -= 2.625f / d1;
                return n1 * t * t + 0.984375f;
            }
            case Easing.OutExpo: return t >= 1 ? 1 : 1 - MathF.Pow(2, -10 * t);
            default: return t;
        }
    }
}
