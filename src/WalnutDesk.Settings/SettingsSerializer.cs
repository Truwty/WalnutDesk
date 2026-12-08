using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WalnutDesk.Settings;

/// <summary>One thing wrong with a settings file, and what was done about it.</summary>
public sealed record SettingsProblem(string Path, string Message);

/// <summary>What reading the settings found.</summary>
public sealed record SettingsReport(bool FileExisted, bool FileUnreadable, IReadOnlyList<SettingsProblem> Problems)
{
    public static readonly SettingsReport Clean = new(true, false, Array.Empty<SettingsProblem>());
    public bool HadProblems => FileUnreadable || Problems.Count > 0;
}

/// <summary>
/// Reading and writing the settings file. Reading never throws: a file that is not JSON gives the defaults; a value of the wrong kind gives the default for
/// that one setting; a value out of range is brought into range. Everything that was changed is listed so the person can be told.
/// </summary>
public static class SettingsSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.Strict,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static string Write(DeskSettings settings) => JsonSerializer.Serialize(settings, Options);

    public static DeskSettings Read(string json, out SettingsReport report)
    {
        var problems = new List<SettingsProblem>();
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 32 });
        }
        catch (JsonException ex)
        {
            report = new SettingsReport(true, true, new[] { new SettingsProblem("$", "The file is not valid JSON: " + ex.Message) });
            return DeskSettings.Defaults;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                report = new SettingsReport(true, true, new[] { new SettingsProblem("$", "The file does not hold a settings object.") });
                return DeskSettings.Defaults;
            }

            var settings = (DeskSettings)Populate(typeof(DeskSettings), doc.RootElement, "$", problems);
            var (normalised, fixes) = SettingsValidator.Normalize(settings);
            problems.AddRange(fixes);
            report = new SettingsReport(true, false, problems);
            return normalised;
        }
    }

    private static bool IsSection(Type t) => t.IsClass && t != typeof(string) && t.Namespace == typeof(DeskSettings).Namespace;

    private static object Populate(Type type, JsonElement element, string path, List<SettingsProblem> problems)
    {
        var target = Activator.CreateInstance(type)!;
        if (element.ValueKind != JsonValueKind.Object)
        {
            problems.Add(new SettingsProblem(path, "Expected an object; the defaults are used."));
            return target;
        }

        var byName = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in element.EnumerateObject()) byName[p.Name] = p.Value;

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.SetMethod is null || !byName.TryGetValue(prop.Name, out var value)) continue;
            var at = path + "." + prop.Name;
            try
            {
                if (IsSection(prop.PropertyType)) prop.SetValue(target, Populate(prop.PropertyType, value, at, problems));
                else
                {
                    var v = value.Deserialize(prop.PropertyType, Options);
                    if (v is null) problems.Add(new SettingsProblem(at, "The value is empty; the default is used."));
                    else prop.SetValue(target, v);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or NotSupportedException or OverflowException)
            {
                problems.Add(new SettingsProblem(at, $"Not a valid {prop.PropertyType.Name}; the default is used."));
            }
        }
        return target;
    }
}
