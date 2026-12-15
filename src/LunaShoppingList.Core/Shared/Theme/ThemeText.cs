// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Gil Tracker (same author, AGPL-3.0).
using System.Text;

namespace LunaPluginsLibrary.Theme;

/// <summary>
/// A plain-text form of <see cref="ThemeSettings"/> for copy and paste and for saved themes: a "PresetId=id" line, then
/// one "Name=#rrggbb" line per override. A well-formed name this version has no slot for is read, kept and written back,
/// so a theme from a newer version loses nothing. Alpha is not written; it is always opaque.
/// </summary>
public static class ThemeText
{
    private const string PresetKey = "PresetId";

    /// <summary>Writes the settings: the slots in editor order, then other well-formed names in ordinal order. Keys that
    /// are not well-formed names are skipped.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The text, each line ending in a line feed.</returns>
    public static string Serialize(ThemeSettings settings)
    {
        var sb = new StringBuilder();
        sb.Append(PresetKey).Append('=').Append(settings.PresetId).Append('\n');
        if (settings.Overrides is not null)
        {
            var others = settings.Overrides.Keys
                .Where(k => !ThemeSlots.TryFromName(k, out _) && ThemeSlots.IsWellFormedName(k))
                .Order(StringComparer.Ordinal);
            foreach (var name in ThemeSlots.All.Select(s => s.ToString()).Concat(others))
            {
                if (settings.Overrides.TryGetValue(name, out var colour))
                {
                    sb.Append(name).Append('=').Append(ThemeColour.ToHex(colour)).Append('\n');
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>Reads text written by <see cref="Serialize"/>; never throws. It is false for an unknown preset, a name
    /// that is not well-formed, a bad colour, a repeated key, a line without "=", or no preset line.</summary>
    /// <param name="text">The text.</param>
    /// <param name="settings">The settings when parsed; a fresh default otherwise.</param>
    /// <returns>True when the whole text was understood.</returns>
    public static bool TryParse(string? text, out ThemeSettings settings)
    {
        settings = new ThemeSettings();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parsed = new ThemeSettings();
        var sawPreset = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0)
            {
                return false;
            }

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (key == PresetKey)
            {
                if (sawPreset || !ThemePresets.TryGet(value, out _))
                {
                    return false;
                }

                parsed.PresetId = value;
                sawPreset = true;
            }
            else
            {
                if (!ThemeSlots.IsWellFormedName(key) || parsed.Overrides.ContainsKey(key) || !ThemeColour.TryParseHex(value, out var colour))
                {
                    return false;
                }

                parsed.Overrides[key] = colour;
            }
        }

        if (!sawPreset)
        {
            return false;
        }

        settings = parsed;
        return true;
    }
}
