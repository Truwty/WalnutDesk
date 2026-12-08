using System.Reflection;

namespace WalnutDesk.Core;

/// <summary>
/// The product's name and identifiers. The values come from <c>Branding.props</c> at the top of the repository (they are written into the assembly at
/// build time), so renaming the product is a change to one file.
/// </summary>
public static class Branding
{
    private static readonly Dictionary<string, string> Values = Read();

    public static string ProductName => Get("BrandProductName", "Walnut Desk for Windows");
    public static string ShortName => Get("BrandShortName", "Walnut Desk");
    public static string ExeName => Get("BrandExeName", "WalnutDesk");
    public static string DataFolderName => Get("BrandDataFolder", "WalnutDesk");
    public static string InstanceName => Get("BrandInstanceName", "WalnutDesk.SingleInstance.v1");
    public static string AppId => Get("BrandAppId", "{3F6A9C2E-7D41-4B58-A0E3-91C5D2B7E864}");
    public static string Version => Get("BrandVersion", "0.1.0");

    /// <summary>The name of the value under the per-user Run key (only written when the person asks for the desk to start with Windows).</summary>
    public static string StartupValueName => ShortName.Replace(" ", string.Empty);

    private static string Get(string key, string fallback) => Values.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;

    private static Dictionary<string, string> Read()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var a in typeof(Branding).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            if (a.Value is not null) map[a.Key] = a.Value;
        return map;
    }
}
