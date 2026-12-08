using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;

namespace WalnutDesk.Desktop.Desk;

/// <summary>
/// The folded sheets of the paper shell, as the panels (the drawer, the post box's "unfold" buttons) and the desk's cards see them. A sheet is folded when its window is
/// minimised, whether the desk's Fold button did that or the person did it some other way.
/// </summary>
public sealed class FoldedWindowsAdapter : IFoldedWindows, IDisposable
{
    private readonly PaperShell _shell;
    private bool _disposed;

    public FoldedWindowsAdapter(PaperShell shell)
    {
        _shell = shell;
        _shell.Changed += OnPaper;
    }

    /// <summary>The folded sheets, the one folded longest ago first.</summary>
    public IReadOnlyList<FoldedItem> Items =>
        _shell.FoldedSheets
            .Select(s => new FoldedItem(s.Handle, s.Title, s.FoldedAt))
            .OrderBy(i => i.FoldedAt ?? DateTimeOffset.MaxValue)
            .ToList();

    public event Action? Changed;

    /// <summary>Opens a folded sheet again (its window is restored and brought forward). False when the sheet is gone or Windows would not.</summary>
    public bool Reopen(nint handle) => _shell.Reopen(handle).IsOk;

    private void OnPaper(PaperEvent e)
    {
        if (_disposed) return;
        switch (e.Kind)
        {
            case PaperEventKind.Folded:
            case PaperEventKind.Reopened:
            case PaperEventKind.Added when e.Sheet.Phase == PaperPhase.Folded:
            case PaperEventKind.Removed when e.Sheet.Phase == PaperPhase.Folded:
            case PaperEventKind.Retitled when e.Sheet.Phase == PaperPhase.Folded:
                Changed?.Invoke();
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shell.Changed -= OnPaper;
    }
}
