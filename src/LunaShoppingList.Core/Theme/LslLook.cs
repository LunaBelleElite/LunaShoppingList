using LunaPluginsLibrary.Theme;

namespace LunaShoppingList.Core.Theme;

/// <summary>
/// What Shopping List tells the shared library about its look: which colours it shows, its own warning colours for each
/// preset, and the words that differ from the library's. The colours the windows draw are worked out from these by
/// <see cref="PaletteFor"/>.
/// </summary>
public static class LslLook
{
    /// <summary>The tooltip on a colour's reset button.</summary>
    public const string ResetSlotTip = "Puts this colour back to the preset's.";

    /// <summary>The line under the colours: what is drawn may differ from what was picked.</summary>
    public const string AdjustedNote = "Where a colour would make text or marks hard to see, what is drawn is adjusted. Your own colours are kept.";

    // The warning colour each preset starts with: orange, so it stays apart from the red loss. The library's own amber is not used.
    // 2026-12-12 owner's decision; unchanged by the move to the library.
    private static readonly (string Preset, string Warning)[] WarningColours =
    [
        ("dark-ledger", "#e08a3c"),
        ("parchment", "#8a4b00"),
        ("ink-blue", "#e8a04c"),
        ("forest-banker", "#e89a4e"),
        ("burgundy-leather", "#8f4a00"),
        ("moonlit-plum", "#e8a85c"),
    ];

    /// <summary>Every slot is shown; the preview is the page, panel, accent, text, gain, loss and warning colours.</summary>
    public static ThemeProfile Profile { get; } = new(
        ThemeSlots.All,
        [ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss, ThemeSlot.Warning],
        WarningColours.ToDictionary(
            w => w.Preset,
            w => (IReadOnlyDictionary<ThemeSlot, uint>)new Dictionary<ThemeSlot, uint> { [ThemeSlot.Warning] = Hex(w.Warning) }));

    /// <summary>The colours the windows draw with for a theme: resolved through the library, then adjusted where text or marks
    /// could not be seen. It allocates, so hold the result.</summary>
    /// <param name="settings">The stored theme.</param>
    /// <returns>The palette.</returns>
    public static LslPalette PaletteFor(LunaPluginsLibrary.Theme.ThemeSettings? settings) =>
        LslPalette.From(LslTheme.From(ThemeResolver.Resolve(settings, Profile)));

    /// <summary>The heading over a group of colours where Shopping List's wording differs from the library's.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The heading, or null to use the library's.</returns>
    public static string? GroupTitle(ThemeSlotGroup group) =>
        group == ThemeSlotGroup.GainLoss ? "Good news, errors and warnings" : null;

    /// <summary>What a colour is used for, where Shopping List's wording differs from the library's.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The tooltip, or null to use the library's.</returns>
    public static string? SlotTip(ThemeSlot slot) => slot switch
    {
        ThemeSlot.Accent => "Colours world links, check marks and bars.",
        ThemeSlot.Gain => "Colours good news, such as having enough of an item.",
        ThemeSlot.Loss => "Colours errors and a loss of gil.",
        ThemeSlot.Warning => "Colours warnings, such as stale prices.",
        _ => null,
    };

    private static uint Hex(string hex) =>
        ThemeColour.TryParseHex(hex, out var colour) ? colour : throw new ArgumentException("bad preset colour " + hex);
}
