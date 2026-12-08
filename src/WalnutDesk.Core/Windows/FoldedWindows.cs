namespace WalnutDesk.Core.Windows;

/// <summary>A window that is folded (minimised) and waiting on the desk to be unfolded.</summary>
public sealed record FoldedItem(nint Handle, string Title, DateTimeOffset? FoldedAt);

/// <summary>The windows folded onto the desk, as the drawer and the folded sheets on the desk show them.</summary>
public interface IFoldedWindows
{
    IReadOnlyList<FoldedItem> Items { get; }

    /// <summary>Unfolds a window and brings it forward. False when it is gone or Windows refused.</summary>
    bool Reopen(nint handle);

    event Action? Changed;
}
