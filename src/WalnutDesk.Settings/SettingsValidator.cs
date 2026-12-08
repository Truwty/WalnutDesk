using WalnutDesk.Core.Input;

namespace WalnutDesk.Settings;

/// <summary>Brings every setting into its allowed range. A value that is out of range is clamped; a key chord that is not one, or is used twice, goes back to its default.</summary>
public static class SettingsValidator
{
    public static (DeskSettings Settings, IReadOnlyList<SettingsProblem> Problems) Normalize(DeskSettings s)
    {
        var p = new List<SettingsProblem>();

        var d = DeskSettings.Defaults;

        double D(string path, double v, double min, double max, double fallback)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { p.Add(new SettingsProblem(path, "Not a number; the default is used.")); return fallback; }
            var c = Math.Clamp(v, min, max);
            if (c != v) p.Add(new SettingsProblem(path, $"{v} is outside {min}..{max}; {c} is used."));
            return c;
        }

        int I(string path, int v, int min, int max)
        {
            var c = Math.Clamp(v, min, max);
            if (c != v) p.Add(new SettingsProblem(path, $"{v} is outside {min}..{max}; {c} is used."));
            return c;
        }

        var room = s.Room with
        {
            WoodTone = D("Room.WoodTone", s.Room.WoodTone, 0, 1, d.Room.WoodTone),
            PlankCount = I("Room.PlankCount", s.Room.PlankCount, 3, 14),
            Grain = D("Room.Grain", s.Room.Grain, 0, 2, d.Room.Grain),
        };
        var lighting = s.Lighting with
        {
            LampIntensity = D("Lighting.LampIntensity", s.Lighting.LampIntensity, 0.3, 1.5, d.Lighting.LampIntensity),
            LampWarmth = D("Lighting.LampWarmth", s.Lighting.LampWarmth, 0, 1, d.Lighting.LampWarmth),
            Ambient = D("Lighting.Ambient", s.Lighting.Ambient, 0, 1, d.Lighting.Ambient),
            ShadowSoftness = D("Lighting.ShadowSoftness", s.Lighting.ShadowSoftness, 0, 1, d.Lighting.ShadowSoftness),
        };
        var paper = s.Paper with
        {
            DogEarHoverMs = I("Paper.DogEarHoverMs", s.Paper.DogEarHoverMs, 0, 2000),
            ShadowStrength = D("Paper.ShadowStrength", s.Paper.ShadowStrength, 0, 1.5, d.Paper.ShadowStrength),
            PaperWarmth = D("Paper.PaperWarmth", s.Paper.PaperWarmth, 0, 1, d.Paper.PaperWarmth),
            ExcludedPrograms = (s.Paper.ExcludedPrograms ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList(),
        };
        var drawer = s.Drawer with { IconSize = I("Drawer.IconSize", s.Drawer.IconSize, 32, 128) };
        var bookshelf = s.Bookshelf with
        {
            // the person's own filing: at most a few hundred entries, names trimmed, nothing empty (a binder name that is not one of the nine files in Other when it is used)
            CategoryOverrides = (s.Bookshelf.CategoryOverrides ?? new Dictionary<string, string>())
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .GroupBy(kv => kv.Key.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Take(500).ToDictionary(kv => kv.Key.Trim(), kv => kv.Value.Trim(), StringComparer.OrdinalIgnoreCase),
            CategoryKeywords = (s.Bookshelf.CategoryKeywords ?? new Dictionary<string, List<string>>())
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .Take(20).ToDictionary(kv => kv.Key.Trim(), kv => kv.Value.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList(), StringComparer.OrdinalIgnoreCase),
        };
        var post = s.Post with { MaxLetters = I("Post.MaxLetters", s.Post.MaxLetters, 10, 1000) };
        var time = s.Time with
        {
            MemoAutosaveSeconds = I("Time.MemoAutosaveSeconds", s.Time.MemoAutosaveSeconds, 1, 60),
            MemoFontSize = I("Time.MemoFontSize", s.Time.MemoFontSize, 10, 48),
        };
        var motion = s.Motion with { Speed = D("Motion.Speed", s.Motion.Speed, 0.25, 3, d.Motion.Speed) };
        var audio = s.Audio with { Volume = D("Audio.Volume", s.Audio.Volume, 0, 1, d.Audio.Volume) };
        var access = s.Accessibility with { TextScale = D("Accessibility.TextScale", s.Accessibility.TextScale, 1, 2, d.Accessibility.TextScale) };

        var defaults = new HotkeySettings();
        var chords = new (string Name, string Value, string Default)[]
        {
            ("Drawer", s.Hotkeys.Drawer, defaults.Drawer),
            ("Bookshelf", s.Hotkeys.Bookshelf, defaults.Bookshelf),
            ("PostBox", s.Hotkeys.PostBox, defaults.PostBox),
            ("ControlPanel", s.Hotkeys.ControlPanel, defaults.ControlPanel),
            ("Memo", s.Hotkeys.Memo, defaults.Memo),
        };
        var used = new HashSet<Hotkey>();
        var fixedChords = new Dictionary<string, string>();
        foreach (var (name, value, def) in chords)
        {
            var text = value;
            if (!Hotkey.TryParse(text, out var chord))
            {
                p.Add(new SettingsProblem("Hotkeys." + name, $"'{value}' is not a key chord; {def} is used."));
                text = def;
                chord = Hotkey.Parse(def);
            }
            else if (HotkeyRules.Problem(chord) is { } why)
            {
                p.Add(new SettingsProblem("Hotkeys." + name, $"{chord} cannot be used as a shortcut ({why}) {def} is used."));
                text = def;
                chord = Hotkey.Parse(def);
            }
            if (!used.Add(chord))
            {
                p.Add(new SettingsProblem("Hotkeys." + name, $"{chord} is already used by another chord; {def} is used."));
                text = def;
                used.Add(Hotkey.Parse(def));
            }
            fixedChords[name] = Hotkey.TryParse(text, out var normalised) ? normalised.ToString() : def;
        }
        // putting a chord back to its default can land on a chord that another entry was moved onto: then the standard set (which cannot clash) is used as a whole
        if (fixedChords.Values.Select(v => Hotkey.Parse(v)).Distinct().Count() != fixedChords.Count)
        {
            p.Add(new SettingsProblem("Hotkeys", "Two shortcuts were the same after correcting them; the standard shortcuts are used."));
            fixedChords = chords.ToDictionary(c => c.Name, c => c.Default);
        }
        var hotkeys = s.Hotkeys with
        {
            Drawer = fixedChords["Drawer"], Bookshelf = fixedChords["Bookshelf"], PostBox = fixedChords["PostBox"], ControlPanel = fixedChords["ControlPanel"], Memo = fixedChords["Memo"],
        };

        return (s with
        {
            Schema = DeskSettings.CurrentSchema,
            Room = room, Lighting = lighting, Paper = paper, Drawer = drawer, Bookshelf = bookshelf, Post = post, Time = time, Motion = motion, Audio = audio, Accessibility = access, Hotkeys = hotkeys,
        }, p);
    }
}
