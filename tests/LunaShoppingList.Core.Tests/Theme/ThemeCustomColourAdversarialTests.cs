using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;
using LunaShoppingList.Core.Theme;
using Newtonsoft.Json;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>
/// The preset tests in LslPaletteTests say nothing about a player's own colours, and the Settings tab tells the player
/// that "A colour that text couldn't be read on is adjusted where it is used". These hold the palette to that for the
/// surfaces the windows really draw on, and check the accent-drawn marks, which no text test covers.
/// </summary>
public class ThemeCustomColourAdversarialTests
{
    private static LslPalette With(string preset, params (ThemeSlot Slot, string Hex)[] overrides)
    {
        var settings = new ThemeSettings { PresetId = preset };
        foreach (var (slot, hex) in overrides)
            settings = ThemeResolver.SetOverride(settings, slot, Rgb(hex));
        return LslLook.PaletteFor(settings);
    }

    private static void Readable(uint fg, params (string Name, uint Colour)[] surfaces)
    {
        var bad = surfaces.Where(s => Contrast(fg, s.Colour) < 4.5)
            .Select(s => $"{s.Name} {Contrast(fg, s.Colour):F2}").ToList();
        Assert.True(bad.Count == 0, "unreadable: " + string.Join(", ", bad));
    }

    // "Colours boxes, popups and tooltips." A light panel on the dark default leaves the body readable and the rest not.
    [Fact]
    public void CustomPanel_KeepsTextReadableInTooltipsAndBoxes()
    {
        var p = With("dark-ledger", (ThemeSlot.Panel, "#f0f0f0"));
        Readable(p.Text, ("Popup", p.Popup), ("Child", p.Child));
    }

    // Buttons, input boxes, combos and checkboxes are all PanelAlt, which is never checked against Text.
    [Fact]
    public void CustomAlternatePanel_KeepsButtonAndInputTextReadable()
    {
        var p = With("dark-ledger", (ThemeSlot.PanelAlt, "#f0f0f0"));
        Readable(p.Text, ("Frame and button", p.Frame), ("Title and tab band", p.Band));
    }

    [Fact]
    public void CustomHeaderBackground_KeepsTableHeaderTextReadable()
    {
        var p = With("dark-ledger", (ThemeSlot.HeaderBg, "#f0f0f0"));
        Readable(p.TableHeaderText, ("Table header", p.TableHeader));
    }

    // The preset box keeps the player's own colours on top, so a text colour picked on a dark preset follows onto a light one.
    [Theory]
    [InlineData("parchment")]
    [InlineData("burgundy-leather")]
    public void TextColourKeptAcrossAPresetSwitch_StaysReadable(string preset)
    {
        var p = With(preset, (ThemeSlot.Text, "#f4ecd8"));
        Readable(p.Text, ("Body", p.Body), ("Popup", p.Popup), ("Child", p.Child));
    }

    // Text equal to the panel hides the Settings tab itself, Reset buttons included.
    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void TextSetToThePanelColour_DoesNotHideTheSettingsTab(string preset)
    {
        var panel = Preset(preset).Panel;
        var p = LslPalette.From(Preset(preset) with { Text = panel });
        Readable(p.Text, ("Body", p.Body), ("Popup", p.Popup), ("Button", p.Frame));
    }

    // Check marks, radio dots, the slider grab and the plan option bars are all the accent colour on a frame.
    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_CheckMarkCanBeSeenOnItsBox(string preset)
    {
        var p = LslPalette.From(Preset(preset));
        var ratio = Contrast(p.Accent, p.Frame);
        Assert.True(ratio >= 3.0, $"{preset}: accent on frame {ratio:F2}");
    }

    // ---- stored settings, read the way Dalamud reads them (Json.NET, "$type" written on save) ----

    private sealed class Stored
    {
        public int MaxListingAgeHours { get; set; }

        public ThemeSettings Theme { get; set; } = new();
    }

    [Fact]
    public void SavedTheme_RoundTripsThroughDalamudStyleJson()
    {
        var saved = new Stored { MaxListingAgeHours = 7, Theme = ThemeResolver.SetOverride(new ThemeSettings { PresetId = "ink-blue" }, ThemeSlot.Text, Rgb("#ffffff")) };
        var json = JsonConvert.SerializeObject(saved, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects });

        var back = JsonConvert.DeserializeObject<Stored>(json)!;

        Assert.Equal(7, back.MaxListingAgeHours);
        Assert.Equal("ink-blue", back.Theme.PresetId);
        var only = Assert.Single(back.Theme.Overrides);
        Assert.Equal(Rgb("#ffffff"), only.Value);
    }

    [Theory]
    [InlineData("""{"MaxListingAgeHours":7}""")]
    [InlineData("""{"MaxListingAgeHours":7,"Theme":null}""")]
    [InlineData("""{"MaxListingAgeHours":7,"Theme":{}}""")]
    [InlineData("""{"MaxListingAgeHours":7,"Theme":{"PresetId":null,"Overrides":null}}""")]
    public void MissingOrNullThemeData_LoadsAndRepairs(string json)
    {
        var back = JsonConvert.DeserializeObject<Stored>(json)!;
        var theme = ThemeResolver.Repair(back.Theme, out _);

        Assert.Equal(7, back.MaxListingAgeHours);
        Assert.Equal(ThemePresets.DefaultId, theme.PresetId);
        Assert.Empty(theme.Overrides);
    }

    // Superseded 2026-12-15 (library ver-0.3.0.0 Repair). Before: this input was a row of MissingOrNullThemeData_LoadsAndRepairs and
    // Overrides came back empty, because a key naming no slot was dropped. Now a well-formed name the library has no slot for is
    // kept, so that a newer version's colour is not lost; an ill-formed one is still dropped. Nothing drawn changes either way.
    [Fact]
    public void UnknownPresetAndUnknownSlotNames_RepairToTheDefaultLook()
    {
        var back = JsonConvert.DeserializeObject<Stored>("""{"MaxListingAgeHours":7,"Theme":{"PresetId":"gone","Overrides":{"Nope":1,"3":2}}}""")!;
        var theme = ThemeResolver.Repair(back.Theme, out _);

        Assert.Equal(ThemePresets.DefaultId, theme.PresetId);
        var kept = Assert.Single(theme.Overrides);
        Assert.Equal("Nope", kept.Key);
        Assert.Equal(LslLook.PaletteFor(new ThemeSettings()), LslLook.PaletteFor(theme));
    }

    // A wrong value here throws out of GetPluginConfig, which Dalamud does not catch: the plugin does not load at all.
    [Theory]
    [InlineData("""{"Theme":{"Overrides":{"Text":-1}}}""")]
    [InlineData("""{"Theme":{"Overrides":{"Text":null}}}""")]
    [InlineData("""{"Theme":{"Overrides":{"Text":"#ffffff"}}}""")]
    [InlineData("""{"Theme":{"Overrides":[]}}""")]
    [InlineData("""{"Theme":"parchment"}""")]
    public void GarbageThemeData_DoesNotStopTheSettingsLoading(string json)
    {
        var error = Record.Exception(() => JsonConvert.DeserializeObject<Stored>(json));
        Assert.Null(error);
    }
}
