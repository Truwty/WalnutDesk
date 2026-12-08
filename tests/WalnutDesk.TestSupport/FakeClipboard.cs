using WalnutDesk.Core.Windows;

namespace WalnutDesk.TestSupport;

/// <summary>A clipboard that holds text in memory.</summary>
public sealed class FakeClipboard : IClipboard
{
    public string? Text { get; set; }
    public bool Refuse { get; set; }
    public int Writes { get; private set; }

    public string? GetText() => Refuse ? null : Text;

    public bool SetText(string text)
    {
        if (Refuse) return false;
        Text = text;
        Writes++;
        return true;
    }
}
