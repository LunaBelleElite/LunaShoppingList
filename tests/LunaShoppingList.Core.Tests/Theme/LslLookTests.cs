using LunaPluginsLibrary.Theme;
using LunaShoppingList.Core.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>What Shopping List tells the shared library about its look, and the words the player sees for it.</summary>
public class LslLookTests
{
    [Fact]
    public void TheProfile_ShowsEverySlot_AndPreviewsTheSevenMainColours()
    {
        Assert.Equal(ThemeSlots.All, LslLook.Profile.Slots);
        Assert.Equal(
            new[] { ThemeSlot.Page, ThemeSlot.Panel, ThemeSlot.Accent, ThemeSlot.Text, ThemeSlot.Gain, ThemeSlot.Loss, ThemeSlot.Warning },
            LslLook.Profile.PreviewSlots.ToArray());
    }

    // The warning colours are this plugin's own, and the library's amber (#ffbf33 dark, #855300 light) is not used.
    [Theory]
    [InlineData("dark-ledger", "#e08a3c")]
    [InlineData("parchment", "#8a4b00")]
    [InlineData("ink-blue", "#e8a04c")]
    [InlineData("forest-banker", "#e89a4e")]
    [InlineData("burgundy-leather", "#8f4a00")]
    [InlineData("moonlit-plum", "#e8a85c")]
    public void EachPreset_StartsWithShoppingListsOwnWarningColour(string id, string warning)
    {
        Assert.Equal(warning, ThemeColour.ToHex(LslLook.Profile.PresetColours(id)[ThemeSlot.Warning]));
        Assert.NotEqual(ThemePresets.TryGet(id, out var library) ? library.Colours[ThemeSlot.Warning] : 0, LslLook.Profile.PresetColours(id)[ThemeSlot.Warning]);
    }

    [Fact]
    public void TheDefaultLook_DrawsTheOrangeWarning_AndNotTheLibrarysAmber()
        => Assert.Equal("#e08a3c", ThemeColour.ToHex(LslLook.PaletteFor(new ThemeSettings()).Warning));

    [Fact]
    public void NoThemeAtAll_GivesTheDefaultLook()
        => Assert.Equal(LslLook.PaletteFor(new ThemeSettings()), LslLook.PaletteFor(null));

    // What the player reads in the Appearance tab: the text before this move, for each slot and group, whether it now comes
    // from this plugin or from the library. A change in the library's wording shows up here.
    [Theory]
    [InlineData(ThemeSlot.Page, "Colours the backdrop behind each window.")]
    [InlineData(ThemeSlot.Panel, "Colours boxes, popups and tooltips.")]
    [InlineData(ThemeSlot.PanelAlt, "Colours buttons, input boxes and striped rows.")]
    [InlineData(ThemeSlot.Rule, "Colours separator lines and table borders.")]
    [InlineData(ThemeSlot.Border, "Colours the outlines of windows and boxes.")]
    [InlineData(ThemeSlot.HeaderBg, "Colours table headers, and the title bar and tabs.")]
    [InlineData(ThemeSlot.Text, "Colours body text.")]
    [InlineData(ThemeSlot.TextMuted, "Colours secondary, dimmed text.")]
    [InlineData(ThemeSlot.HeaderText, "Colours text on a table header.")]
    [InlineData(ThemeSlot.Accent, "Colours world links, check marks and bars.")]
    [InlineData(ThemeSlot.ButtonHover, "Colours a button under the pointer.")]
    [InlineData(ThemeSlot.ButtonActive, "Colours a button while it is pressed.")]
    [InlineData(ThemeSlot.ScrollGrab, "Colours the draggable part of a scrollbar.")]
    [InlineData(ThemeSlot.ScrollGrabHover, "Colours the scrollbar grab under the pointer.")]
    [InlineData(ThemeSlot.Selection, "Tints selected rows, section headings and tabs.")]
    [InlineData(ThemeSlot.Gain, "Colours good news, such as having enough of an item.")]
    [InlineData(ThemeSlot.Loss, "Colours errors and a loss of gil.")]
    [InlineData(ThemeSlot.Warning, "Colours warnings, such as stale prices.")]
    public void EverySlotTip_ReadsAsItDidBeforeTheLibrary(ThemeSlot slot, string before)
        => Assert.Equal(before, LslLook.SlotTip(slot) ?? AppearanceText.SlotTip(slot));

    [Fact]
    public void EverySlot_IsCoveredByTheTipTable()
        => Assert.Equal(18, Enum.GetValues<ThemeSlot>().Length);

    [Theory]
    [InlineData(ThemeSlotGroup.Surfaces, "Surfaces")]
    [InlineData(ThemeSlotGroup.Text, "Text")]
    [InlineData(ThemeSlotGroup.Accents, "Accents")]
    [InlineData(ThemeSlotGroup.GainLoss, "Good news, errors and warnings")]
    public void EveryGroupHeading_ReadsAsItDidBeforeTheLibrary(ThemeSlotGroup group, string before)
        => Assert.Equal(before, LslLook.GroupTitle(group) ?? AppearanceText.GroupTitle(group));

    [Fact]
    public void TheAdjustedNote_IsTheOldSentence()
        => Assert.Equal(
            "Where a colour would make text or marks hard to see, what is drawn is adjusted. Your own colours are kept.",
            LslLook.AdjustedNote);

    [Fact]
    public void TheResetTip_IsTheOldSentence()
        => Assert.Equal("Puts this colour back to the preset's.", LslLook.ResetSlotTip);

    [Fact]
    public void LslTheme_From_GivesEverySlotItsOwnColour()
    {
        var colours = new ThemeColours(ThemeSlots.All.ToDictionary(s => s, s => 0xFF000100u + (uint)(int)s));

        var theme = LslTheme.From(colours);

        Assert.All(ThemeSlots.All, slot => Assert.Equal(colours[slot], theme[slot]));
        Assert.Equal(18, ThemeSlots.All.Select(s => theme[s]).Distinct().Count());
    }
}
