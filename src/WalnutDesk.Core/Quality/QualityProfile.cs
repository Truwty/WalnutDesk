namespace WalnutDesk.Core.Quality;

public enum QualityMode
{
    /// <summary>Choose from the machine: the processor count, the memory and the size of the screens.</summary>
    Auto,
    Ultra,
    High,
    Medium,
    Low,
    /// <summary>Flat painting, no soft shadows, no animation beyond the minimum: for slow machines and remote desktop sessions.</summary>
    Compatibility,
}

/// <summary>How much work the desk does to look good. The numbers are read by the room renderer, the paper painter and the animation loop.</summary>
public sealed record QualityProfile(
    QualityMode Mode,
    float RoomScale,
    int ShadowSamples,
    bool SoftShadows,
    bool WoodGrainDetail,
    bool PaperFibres,
    bool Vignette,
    int MaxFramesPerSecond,
    int ShadowBlurRadius,
    bool Animations)
{
    public static QualityProfile For(QualityMode mode) => mode switch
    {
        QualityMode.Ultra => new(QualityMode.Ultra, 1.0f, 24, true, true, true, true, 60, 28, true),
        QualityMode.High => new(QualityMode.High, 0.75f, 16, true, true, true, true, 60, 22, true),
        QualityMode.Medium => new(QualityMode.Medium, 0.5f, 8, true, true, false, true, 45, 14, true),
        QualityMode.Low => new(QualityMode.Low, 0.35f, 4, true, false, false, false, 30, 8, true),
        QualityMode.Compatibility => new(QualityMode.Compatibility, 0.25f, 0, false, false, false, false, 20, 0, false),
        _ => For(QualityMode.High) with { Mode = QualityMode.Auto },
    };

    /// <summary>The mode Auto picks for a machine.</summary>
    public static QualityMode Choose(int logicalProcessors, long totalMemoryMb, long largestScreenPixels, bool remoteSession)
    {
        if (remoteSession) return QualityMode.Compatibility;
        if (logicalProcessors <= 2 || totalMemoryMb < 3500) return QualityMode.Low;
        if (logicalProcessors <= 4 || totalMemoryMb < 6000) return QualityMode.Medium;
        if (logicalProcessors >= 12 && totalMemoryMb >= 15000 && largestScreenPixels <= 3840L * 2160) return QualityMode.Ultra;
        return QualityMode.High;
    }

    public QualityProfile Resolve(int logicalProcessors, long totalMemoryMb, long largestScreenPixels, bool remoteSession) =>
        Mode == QualityMode.Auto ? For(Choose(logicalProcessors, totalMemoryMb, largestScreenPixels, remoteSession)) : this;
}
