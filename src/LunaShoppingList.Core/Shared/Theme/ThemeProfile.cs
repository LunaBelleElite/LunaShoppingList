// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Theme;

/// <summary>
/// What one plugin does with the theme: which slots it shows, which of them make the preview, and where it starts a preset
/// from a different colour. A slot that is not shown is still stored, pasted and resolved.
/// </summary>
public sealed class ThemeProfile
{
    private const uint Opaque = 0xFF000000u;

    /// <summary>Describes a plugin's slots; everything given is copied.</summary>
    /// <param name="slots">The slots the plugin shows, in any order.</param>
    /// <param name="previewSlots">The slots drawn as preview swatches, in the order to draw them.</param>
    /// <param name="presetDefaults">By preset id, the colours this plugin starts that preset with; null for none.</param>
    /// <exception cref="ArgumentException">No slots, a slot twice or not a slot, a preview slot that is not shown, an
    /// unknown preset id, or a preset colour for something that is not a slot.</exception>
    public ThemeProfile(IReadOnlyList<ThemeSlot> slots, IReadOnlyList<ThemeSlot> previewSlots,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ThemeSlot, uint>>? presetDefaults = null)
    {
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(previewSlots);

        if (slots.Count == 0)
        {
            throw new ArgumentException("A profile needs at least one slot.", nameof(slots));
        }

        Slots = ThemeSlots.All.Where(slots.Contains).ToArray();

        // Shorter than what was given when a slot came twice or is not a slot.
        if (Slots.Count != slots.Count)
        {
            throw new ArgumentException("A slot is repeated or is not a theme slot.", nameof(slots));
        }

        if (!previewSlots.All(Slots.Contains))
        {
            throw new ArgumentException("A preview slot is not one of the profile's slots.", nameof(previewSlots));
        }

        PreviewSlots = previewSlots.ToArray();

        var defaults = new Dictionary<string, IReadOnlyDictionary<ThemeSlot, uint>>(StringComparer.Ordinal);
        if (presetDefaults is not null)
        {
            foreach (var (id, colours) in presetDefaults)
            {
                if (!ThemePresets.TryGet(id, out _))
                {
                    throw new ArgumentException("No preset has the id " + id + ".", nameof(presetDefaults));
                }

                if (!colours.Keys.All(ThemeSlots.All.Contains))
                {
                    throw new ArgumentException("A preset colour is for something that is not a theme slot.", nameof(presetDefaults));
                }

                defaults[id] = colours.ToDictionary(kv => kv.Key, kv => kv.Value);
            }
        }

        PresetDefaults = defaults;
        Groups = ThemeSlots.Groups.Where(g => Slots.Any(s => ThemeSlots.GroupOf(s) == g)).ToArray();
    }

    /// <summary>Every slot, the six main colours as the preview, and the presets unchanged.</summary>
    public static ThemeProfile Everything { get; } = new(
        ThemeSlots.All,
        [ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss]);

    /// <summary>The slots shown, in editor order.</summary>
    public IReadOnlyList<ThemeSlot> Slots { get; }

    /// <summary>The slots drawn as preview swatches.</summary>
    public IReadOnlyList<ThemeSlot> PreviewSlots { get; }

    /// <summary>By preset id, the colours this plugin starts that preset with.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<ThemeSlot, uint>> PresetDefaults { get; }

    /// <summary>The groups with at least one shown slot, in editor order.</summary>
    public IReadOnlyList<ThemeSlotGroup> Groups { get; }

    /// <summary>Whether a slot is shown.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>True when the plugin shows it.</returns>
    public bool Shows(ThemeSlot slot) => Slots.Contains(slot);

    /// <summary>The shown slots of one group, in editor order.</summary>
    /// <param name="group">The group.</param>
    /// <returns>Its slots; none when the group is not shown.</returns>
    public IReadOnlyList<ThemeSlot> SlotsInGroup(ThemeSlotGroup group) => Slots.Where(s => ThemeSlots.GroupOf(s) == group).ToArray();

    /// <summary>A preset as this plugin starts it: the built-in colours, then this profile's own, made opaque.</summary>
    /// <param name="presetId">The preset id; an unknown one means the default preset.</param>
    /// <returns>The colours.</returns>
    public ThemeColours PresetColours(string? presetId)
    {
        var preset = ThemePresets.TryGet(presetId, out var found) ? found : ThemePresets.Default;
        var colours = preset.Colours;
        if (PresetDefaults.TryGetValue(preset.Id, out var own))
        {
            foreach (var (slot, colour) in own)
            {
                colours = colours.With(slot, colour | Opaque);
            }
        }

        return colours;
    }
}
