// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Gil Tracker (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>
/// Turns stored <see cref="ThemeSettings"/> into <see cref="ThemeColours"/> and edits them without mutating. Each edit
/// hands back the caller's own settings type, so a plugin's derived class stays what it is.
/// </summary>
public static class ThemeResolver
{
    private const uint Opaque = 0xFF000000u;

    /// <summary>The effective colours: the preset as the profile starts it, with the overrides applied. An unknown preset
    /// id uses the default preset; unknown override keys are ignored; override alpha is forced opaque. An override of a
    /// slot the profile does not show still applies. A <see cref="ColourVisionSetting"/> other than Standard then replaces
    /// each of the gain, loss and warning colours that has no override.</summary>
    /// <param name="settings">The settings; null means the default.</param>
    /// <param name="profile">The plugin's profile; null means <see cref="ThemeProfile.Everything"/>.</param>
    /// <returns>The colours.</returns>
    public static ThemeColours Resolve(ThemeSettings? settings, ThemeProfile? profile = null)
    {
        var colours = (profile ?? ThemeProfile.Everything).PresetColours(settings?.PresetId);
        if (settings?.Overrides is not null)
        {
            foreach (var kv in settings.Overrides)
            {
                if (ThemeSlots.TryFromName(kv.Key, out var slot))
                {
                    colours = colours.With(slot, kv.Value | Opaque);
                }
            }
        }

        // After the overrides: light or dark is judged from the panel in use.
        return ColourVisionPalettes.Apply(colours, ColourVisionSetting.Current, settings?.Overrides);
    }

    /// <summary>Returns a repaired copy and the names of what was repaired: "PresetId" for an unknown or null id,
    /// "Overrides" for a null table, "Overrides.&lt;key&gt;" for a dropped ill-formed key or a colour made opaque.
    /// A well-formed name with no slot here is kept, so that another version's colour is not lost.
    /// The input is never changed.</summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="repaired">What was replaced or dropped.</param>
    /// <returns>The repaired copy.</returns>
    public static T Repair<T>(T? settings, out IReadOnlyList<string> repaired)
        where T : ThemeSettings, new()
    {
        var fixedNames = new List<string>();
        repaired = fixedNames;
        var result = new T();
        if (settings is null)
        {
            return result;
        }

        if (ThemePresets.TryGet(settings.PresetId, out var preset))
        {
            result.PresetId = preset.Id;
        }
        else
        {
            fixedNames.Add(nameof(settings.PresetId));
        }

        if (settings.Overrides is null)
        {
            fixedNames.Add(nameof(settings.Overrides));
            return result;
        }

        foreach (var kv in settings.Overrides.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (!ThemeSlots.IsWellFormedName(kv.Key))
            {
                fixedNames.Add(nameof(settings.Overrides) + "." + kv.Key);
                continue;
            }

            if ((kv.Value & Opaque) != Opaque)
            {
                fixedNames.Add(nameof(settings.Overrides) + "." + kv.Key);
            }

            result.Overrides[kv.Key] = kv.Value | Opaque;
        }

        return result;
    }

    /// <summary>A copy with one override set.</summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="colour">The colour.</param>
    /// <returns>The new settings.</returns>
    public static T SetOverride<T>(T? settings, ThemeSlot slot, uint colour)
        where T : ThemeSettings, new()
    {
        var copy = Copy(settings);
        copy.Overrides[slot.ToString()] = colour;
        return copy;
    }

    /// <summary>A copy with one override removed.</summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="slot">The slot.</param>
    /// <returns>The new settings.</returns>
    public static T ResetSlot<T>(T? settings, ThemeSlot slot)
        where T : ThemeSettings, new()
    {
        var copy = Copy(settings);
        copy.Overrides.Remove(slot.ToString());
        return copy;
    }

    /// <summary>A copy with overrides removed; the preset is kept. With a profile, only the overrides of the slots it shows
    /// are removed; with none, every override is.</summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="profile">The plugin's profile, or null.</param>
    /// <returns>The new settings.</returns>
    public static T ResetAll<T>(T? settings, ThemeProfile? profile = null)
        where T : ThemeSettings, new()
    {
        var copy = Copy(settings);
        if (profile is null)
        {
            copy.Overrides.Clear();
            return copy;
        }

        foreach (var slot in profile.Slots)
        {
            copy.Overrides.Remove(slot.ToString());
        }

        return copy;
    }

    /// <summary>A copy on another preset, with the overrides kept.</summary>
    /// <typeparam name="T">The settings type.</typeparam>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="presetId">The preset's id. It is stored as given.</param>
    /// <returns>The new settings.</returns>
    public static T WithPreset<T>(T? settings, string presetId)
        where T : ThemeSettings, new()
    {
        var copy = Copy(settings);
        copy.PresetId = presetId;
        return copy;
    }

    private static T Copy<T>(T? settings)
        where T : ThemeSettings, new()
    {
        var copy = new T();
        copy.CopyFrom(settings);
        return copy;
    }
}
