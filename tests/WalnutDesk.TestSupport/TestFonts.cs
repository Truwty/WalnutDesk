using WalnutDesk.Rendering.Text;

namespace WalnutDesk.TestSupport;

/// <summary>One font library for all tests (finding and reading fonts is the slow part).</summary>
public static class TestFonts
{
    private static readonly Lazy<FontLibrary> Library = new(() => new FontLibrary(FontLibrary.DefaultFolders(AppContext.BaseDirectory)));

    public static FontLibrary Get() => Library.Value;
}
