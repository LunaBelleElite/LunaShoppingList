namespace LunaShoppingList.Core.Theme;

/// <summary>Turns stored <see cref="ThemeSettings"/> into a <see cref="LslTheme"/> and edits them without mutating.</summary>
public static class ThemeResolver
{
    private const uint Opaque = 0xFF000000u;

    /// <summary>The effective theme: the preset with the overrides applied. An unknown preset id uses the default
    /// preset; unknown override keys are ignored; override alpha is forced opaque.</summary>
    /// <param name="settings">The settings; null means the default.</param>
    /// <returns>The theme.</returns>
    public static LslTheme Resolve(ThemeSettings? settings)
    {
        var theme = (ThemePresets.TryGet(settings?.PresetId, out var preset) ? preset : ThemePresets.Default).Theme;
        if (settings?.Overrides is null)
        {
            return theme;
        }

        foreach (var kv in settings.Overrides)
        {
            if (ThemeSlots.TryFromName(kv.Key, out var slot))
            {
                theme = theme.With(slot, kv.Value | Opaque);
            }
        }

        return theme;
    }

    /// <summary>Returns a repaired copy and the names of what was repaired: "PresetId" for an unknown or null id,
    /// "Overrides" for a null table, "Overrides.&lt;key&gt;" for a dropped unknown key or a colour made opaque.
    /// The input is never changed.</summary>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="repaired">What was replaced or dropped.</param>
    /// <returns>The repaired copy.</returns>
    public static ThemeSettings Repair(ThemeSettings? settings, out IReadOnlyList<string> repaired)
    {
        var fixedNames = new List<string>();
        repaired = fixedNames;
        var result = new ThemeSettings();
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
            if (!ThemeSlots.TryFromName(kv.Key, out _))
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
    /// <param name="settings">The settings, or null.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="colour">The colour.</param>
    /// <returns>The new settings.</returns>
    public static ThemeSettings SetOverride(ThemeSettings? settings, ThemeSlot slot, uint colour)
    {
        var copy = Copy(settings);
        copy.Overrides[slot.ToString()] = colour;
        return copy;
    }

    /// <summary>A copy with one override removed.</summary>
    /// <param name="settings">The settings, or null.</param>
    /// <param name="slot">The slot.</param>
    /// <returns>The new settings.</returns>
    public static ThemeSettings ResetSlot(ThemeSettings? settings, ThemeSlot slot)
    {
        var copy = Copy(settings);
        copy.Overrides.Remove(slot.ToString());
        return copy;
    }

    /// <summary>A copy with every override removed; the preset is kept.</summary>
    /// <param name="settings">The settings, or null.</param>
    /// <returns>The new settings.</returns>
    public static ThemeSettings ResetAll(ThemeSettings? settings)
    {
        var copy = Copy(settings);
        copy.Overrides.Clear();
        return copy;
    }

    private static ThemeSettings Copy(ThemeSettings? settings) => new()
    {
        PresetId = settings?.PresetId ?? ThemePresets.DefaultId,
        Overrides = settings?.Overrides is null ? new Dictionary<string, uint>() : new Dictionary<string, uint>(settings.Overrides),
    };
}
