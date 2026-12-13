using System.Text;

namespace LunaShoppingList.Core.Theme;

/// <summary>
/// A plain-text form of <see cref="ThemeSettings"/> for copy and paste: a "PresetId=id" line, then one
/// "Slot=#rrggbb" line per override in editor order. Alpha is not written; it is always opaque.
/// </summary>
public static class ThemeText
{
    private const string PresetKey = "PresetId";

    /// <summary>Writes the settings. Override keys that are not slots are skipped.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The text, each line ending in a line feed.</returns>
    public static string Serialize(ThemeSettings settings)
    {
        var sb = new StringBuilder();
        sb.Append(PresetKey).Append('=').Append(settings.PresetId).Append('\n');
        if (settings.Overrides is not null)
        {
            foreach (var slot in ThemeSlots.All)
            {
                if (settings.Overrides.TryGetValue(slot.ToString(), out var colour))
                {
                    sb.Append(slot).Append('=').Append(ThemeColour.ToHex(colour)).Append('\n');
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>Reads text written by <see cref="Serialize"/>; never throws. It is false for an unknown preset,
    /// an unknown slot, a bad colour, a repeated key, a line without "=", or no preset line.</summary>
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
                if (!ThemeSlots.TryFromName(key, out _) || parsed.Overrides.ContainsKey(key) || !ThemeColour.TryParseHex(value, out var colour))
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
