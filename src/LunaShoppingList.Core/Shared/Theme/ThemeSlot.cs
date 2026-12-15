// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>One named colour role of the look.</summary>
public enum ThemeSlot
{
    /// <summary>The backdrop behind everything.</summary>
    Page,
    /// <summary>The main reading surface.</summary>
    Panel,
    /// <summary>The alternate surface, used for striped rows.</summary>
    PanelAlt,
    /// <summary>Thin separator lines.</summary>
    Rule,
    /// <summary>The highlight colour for links, active tabs and emphasis.</summary>
    Accent,
    /// <summary>Body text.</summary>
    Text,
    /// <summary>Secondary, dimmed text.</summary>
    TextMuted,
    /// <summary>The background of table and section headers.</summary>
    HeaderBg,
    /// <summary>Text on a header background.</summary>
    HeaderText,
    /// <summary>Money gained or a price below normal.</summary>
    Gain,
    /// <summary>Money lost or a price above normal.</summary>
    Loss,
    /// <summary>Outlines of boxes and inputs.</summary>
    Border,
    /// <summary>A button under the pointer.</summary>
    ButtonHover,
    /// <summary>A button being pressed.</summary>
    ButtonActive,
    /// <summary>The draggable part of a scrollbar.</summary>
    ScrollGrab,
    /// <summary>The scrollbar grab under the pointer.</summary>
    ScrollGrabHover,
    /// <summary>The background of a selected row.</summary>
    Selection,
    /// <summary>Something needs attention but nothing failed; kept apart from <see cref="Loss"/>.</summary>
    Warning,
}

/// <summary>The group a slot is shown under in a settings editor.</summary>
public enum ThemeSlotGroup
{
    /// <summary>Backgrounds and lines.</summary>
    Surfaces,
    /// <summary>Text colours.</summary>
    Text,
    /// <summary>Highlight and control colours.</summary>
    Accents,
    /// <summary>The gain, loss and warning colours.</summary>
    GainLoss,
}

/// <summary>Metadata for every <see cref="ThemeSlot"/>, so an editor can iterate and group them.</summary>
public static class ThemeSlots
{
    private static readonly (ThemeSlot Slot, string Name, ThemeSlotGroup Group)[] Table =
    {
        (ThemeSlot.Page, "Page", ThemeSlotGroup.Surfaces),
        (ThemeSlot.Panel, "Panel", ThemeSlotGroup.Surfaces),
        (ThemeSlot.PanelAlt, "Alternate panel", ThemeSlotGroup.Surfaces),
        (ThemeSlot.Rule, "Rule lines", ThemeSlotGroup.Surfaces),
        (ThemeSlot.Border, "Border", ThemeSlotGroup.Surfaces),
        (ThemeSlot.HeaderBg, "Header background", ThemeSlotGroup.Surfaces),
        (ThemeSlot.Text, "Text", ThemeSlotGroup.Text),
        (ThemeSlot.TextMuted, "Muted text", ThemeSlotGroup.Text),
        (ThemeSlot.HeaderText, "Header text", ThemeSlotGroup.Text),
        (ThemeSlot.Accent, "Accent", ThemeSlotGroup.Accents),
        (ThemeSlot.ButtonHover, "Button hover", ThemeSlotGroup.Accents),
        (ThemeSlot.ButtonActive, "Button pressed", ThemeSlotGroup.Accents),
        (ThemeSlot.ScrollGrab, "Scrollbar", ThemeSlotGroup.Accents),
        (ThemeSlot.ScrollGrabHover, "Scrollbar hover", ThemeSlotGroup.Accents),
        (ThemeSlot.Selection, "Selection", ThemeSlotGroup.Accents),
        (ThemeSlot.Gain, "Gain", ThemeSlotGroup.GainLoss),
        (ThemeSlot.Loss, "Loss", ThemeSlotGroup.GainLoss),
        (ThemeSlot.Warning, "Warning", ThemeSlotGroup.GainLoss),
    };

    /// <summary>Every slot, in editor order (grouped).</summary>
    public static IReadOnlyList<ThemeSlot> All { get; } = Table.Select(t => t.Slot).ToArray();

    /// <summary>Every group, in editor order.</summary>
    public static IReadOnlyList<ThemeSlotGroup> Groups { get; } =
        new[] { ThemeSlotGroup.Surfaces, ThemeSlotGroup.Text, ThemeSlotGroup.Accents, ThemeSlotGroup.GainLoss };

    /// <summary>The words shown for a slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>Its display name.</returns>
    public static string DisplayName(ThemeSlot slot) => Table.First(t => t.Slot == slot).Name;

    /// <summary>The group a slot belongs to.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>Its group.</returns>
    public static ThemeSlotGroup GroupOf(ThemeSlot slot) => Table.First(t => t.Slot == slot).Group;

    /// <summary>The slots of one group, in editor order.</summary>
    /// <param name="group">The group.</param>
    /// <returns>Its slots.</returns>
    public static IReadOnlyList<ThemeSlot> InGroup(ThemeSlotGroup group) => Table.Where(t => t.Group == group).Select(t => t.Slot).ToArray();

    /// <summary>Finds a slot by its exact enum name (the key used in stored settings).</summary>
    /// <param name="name">The name, such as "Gain".</param>
    /// <param name="slot">The slot when found.</param>
    /// <returns>True when the name is a slot.</returns>
    public static bool TryFromName(string? name, out ThemeSlot slot)
    {
        foreach (var s in All)
        {
            if (string.Equals(s.ToString(), name, StringComparison.Ordinal))
            {
                slot = s;
                return true;
            }
        }

        slot = default;
        return false;
    }

    /// <summary>Whether a name could be a slot of some version of the library: a letter, then up to 39 more letters or
    /// digits (ASCII), and not "PresetId". Theme text keeps such a name even when this version has no slot for it.</summary>
    /// <param name="name">The name.</param>
    /// <returns>True when the name has that shape.</returns>
    public static bool IsWellFormedName(string? name) =>
        name is { Length: >= 1 and <= 40 } && char.IsAsciiLetter(name[0]) && name.All(char.IsAsciiLetterOrDigit)
        && name != "PresetId";
}
