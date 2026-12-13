using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

public class ThemePresetTests
{
    [Fact]
    public void Presets_AreTheSixInOrderWithStableIdsAndNames()
    {
        Assert.Equal(PresetIds, ThemePresets.All.Select(p => p.Id).ToArray());
        Assert.Equal(
            new[] { "Dark ledger", "Parchment", "Ink blue", "Forest banker", "Burgundy leather", "Moonlit plum" },
            ThemePresets.All.Select(p => p.DisplayName).ToArray());
        Assert.Equal("dark-ledger", ThemePresets.DefaultId);
        Assert.Equal("dark-ledger", ThemePresets.Default.Id);
    }

    [Fact]
    public void PresetIds_AreUnique()
    {
        var ids = ThemePresets.All.Select(p => p.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TryGet_UnknownIsFalse()
    {
        Assert.False(ThemePresets.TryGet("nope", out _));
        Assert.False(ThemePresets.TryGet(null, out _));
        Assert.True(ThemePresets.TryGet("parchment", out var p));
        Assert.Equal("Parchment", p.DisplayName);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_DefinesEverySlotOpaque_AndGainDiffersFromLoss(string id)
    {
        var t = Preset(id);
        // 2026-12-12: was 17; the Warning slot is the 18th (owner's decision).
        Assert.Equal(18, ThemeSlots.All.Count);
        foreach (var slot in ThemeSlots.All)
        {
            Assert.True(t[slot] >> 24 == 0xFF, $"{id}.{slot} is not opaque: {t[slot]:x8}");
        }

        Assert.NotEqual(t.Gain, t.Loss);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_TextOnPanel_AtLeast4Point5(string id)
    {
        var t = Preset(id);
        Assert.True(Contrast(t.Text, t.Panel) >= 4.5, $"{id} Text/Panel {Contrast(t.Text, t.Panel):F2}");
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_GainAndLossOnPanel_AtLeast4Point5(string id)
    {
        var t = Preset(id);
        Assert.True(Contrast(t.Gain, t.Panel) >= 4.5, $"{id} Gain/Panel {Contrast(t.Gain, t.Panel):F2}");
        Assert.True(Contrast(t.Loss, t.Panel) >= 4.5, $"{id} Loss/Panel {Contrast(t.Loss, t.Panel):F2}");
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_MutedTextOnPanel_AtLeast3(string id)
    {
        var t = Preset(id);
        Assert.True(Contrast(t.TextMuted, t.Panel) >= 3.0, $"{id} TextMuted/Panel {Contrast(t.TextMuted, t.Panel):F2}");
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_HeaderTextOnHeaderBg_AtLeast4Point5(string id)
    {
        var t = Preset(id);
        Assert.True(Contrast(t.HeaderText, t.HeaderBg) >= 4.5, $"{id} HeaderText/HeaderBg {Contrast(t.HeaderText, t.HeaderBg):F2}");
    }

    // Page, Panel, Rule, Accent, Text, TextMuted, Gain, Loss, HeaderBg, HeaderText.
    // Superseded 2026-12-11 (before -> after, to reach 4.5:1 on Panel): dark-ledger Loss #c4584a -> #c86457; parchment Gain #3d7a38 -> #3c7937;
    // forest-banker Loss #d9685a -> #da6d5f; burgundy-leather Gain #3a7a3c -> #38763a.
    [Theory]
    [InlineData("dark-ledger", "#14120f", "#1c1914", "#3a3226", "#c9a24a", "#e8dcc0", "#9a8c70", "#6fae6a", "#c86457", "#241f17", "#e8dcc0")]
    [InlineData("parchment", "#e9dcb8", "#f6eed6", "#c4b27c", "#8a2a2a", "#33261a", "#7a6a4c", "#3c7937", "#a8322c", "#5a4630", "#f6eed6")]
    [InlineData("ink-blue", "#0e1729", "#15213a", "#2a3d60", "#7fb5d8", "#dfe6f2", "#8496b6", "#5fc08f", "#e0736b", "#1b2a4a", "#dfe6f2")]
    [InlineData("forest-banker", "#0f1d17", "#162a21", "#2f4a3c", "#d8b45a", "#ece4cc", "#8fa596", "#7cc47f", "#da6d5f", "#1c3328", "#ece4cc")]
    [InlineData("burgundy-leather", "#3a1418", "#f3e8cf", "#c9b68a", "#d9b55a", "#33241a", "#7c6a4c", "#38763a", "#a3282b", "#521c22", "#f3e8cf")]
    [InlineData("moonlit-plum", "#17121f", "#201a2d", "#3b3052", "#c9b6ee", "#ebe6f5", "#9a90b4", "#78c9a4", "#e07a8c", "#2a2140", "#ebe6f5")]
    public void Preset_HoldsItsExactBaseColours(string id, string page, string panel, string rule, string accent, string text,
        string muted, string gain, string loss, string headerBg, string headerText)
    {
        var t = Preset(id);
        Assert.Equal(page, ThemeColour.ToHex(t.Page));
        Assert.Equal(panel, ThemeColour.ToHex(t.Panel));
        Assert.Equal(rule, ThemeColour.ToHex(t.Rule));
        Assert.Equal(accent, ThemeColour.ToHex(t.Accent));
        Assert.Equal(text, ThemeColour.ToHex(t.Text));
        Assert.Equal(muted, ThemeColour.ToHex(t.TextMuted));
        Assert.Equal(gain, ThemeColour.ToHex(t.Gain));
        Assert.Equal(loss, ThemeColour.ToHex(t.Loss));
        Assert.Equal(headerBg, ThemeColour.ToHex(t.HeaderBg));
        Assert.Equal(headerText, ThemeColour.ToHex(t.HeaderText));
    }

    [Theory]
    [InlineData("dark-ledger", "#e08a3c")]
    [InlineData("parchment", "#8a4b00")]
    [InlineData("ink-blue", "#e8a04c")]
    [InlineData("forest-banker", "#e89a4e")]
    [InlineData("burgundy-leather", "#8f4a00")]
    [InlineData("moonlit-plum", "#e8a85c")]
    public void Preset_HoldsItsExactWarningColour_DistinctFromLoss(string id, string warning)
    {
        var t = Preset(id);
        Assert.Equal(warning, ThemeColour.ToHex(t.Warning));
        Assert.NotEqual(t.Loss, t.Warning);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_WarningOnPanelAndBody_AtLeast4Point5(string id)
    {
        var t = Preset(id);
        var body = ThemeSurfaces.BodyColour(t);
        Assert.True(Contrast(t.Warning, t.Panel) >= 4.5, $"{id} Warning/Panel {Contrast(t.Warning, t.Panel):F2}");
        Assert.True(Contrast(t.Warning, body) >= 4.5, $"{id} Warning/body {Contrast(t.Warning, body):F2}");
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EveryPreset_DerivedSlotsFollowTheirRules(string id)
    {
        var t = Preset(id);
        Assert.Equal(t.Rule, t.Border);
        Assert.Equal(t.Rule, t.ScrollGrab);
        Assert.Equal(t.Accent, t.ScrollGrabHover);
        Assert.Equal(t.Accent, t.Selection);
        Assert.NotEqual(t.Panel, t.PanelAlt);
        Assert.True(Luminance(t.ButtonHover) < Luminance(t.Accent), id + " hover not darker than accent");
        Assert.True(Luminance(t.ButtonActive) < Luminance(t.ButtonHover), id + " pressed not darker than hover");
    }

    [Fact]
    public void PanelAlt_NudgesSixPercentTowardTextOnDark_TowardPageOnLight()
    {
        // dark: Panel #1c1914 toward Text #e8dcc0
        Assert.Equal("#28251e", ThemeColour.ToHex(Preset("dark-ledger").PanelAlt));
        // light: Panel #f6eed6 toward Page #e9dcb8
        Assert.Equal("#f5edd4", ThemeColour.ToHex(Preset("parchment").PanelAlt));
        // light panel inside a dark page: Panel #f3e8cf toward Page #3a1418
        Assert.Equal("#e8dbc4", ThemeColour.ToHex(Preset("burgundy-leather").PanelAlt));
    }

    [Fact]
    public void Buttons_AreAccentAt80And60Percent()
    {
        var t = Preset("dark-ledger"); // Accent #c9a24a
        Assert.Equal("#a1823b", ThemeColour.ToHex(t.ButtonHover));
        Assert.Equal("#79612c", ThemeColour.ToHex(t.ButtonActive));
    }

    [Fact]
    public void ThemeSlots_GroupAndNameEverySlotOnce()
    {
        Assert.Equal(Enum.GetValues<ThemeSlot>().OrderBy(s => (int)s), ThemeSlots.All.OrderBy(s => (int)s));
        var grouped = ThemeSlots.Groups.SelectMany(ThemeSlots.InGroup).ToList();
        // 2026-12-12: these three counts were 17 before the Warning slot.
        Assert.Equal(18, grouped.Count);
        Assert.Equal(18, grouped.Distinct().Count());
        Assert.Equal("Gain", ThemeSlots.DisplayName(ThemeSlot.Gain));
        Assert.Equal(ThemeSlotGroup.GainLoss, ThemeSlots.GroupOf(ThemeSlot.Loss));
        Assert.Equal(ThemeSlotGroup.Text, ThemeSlots.GroupOf(ThemeSlot.TextMuted));
        Assert.Equal(18, ThemeSlots.All.Select(ThemeSlots.DisplayName).Distinct().Count());
        Assert.Equal("Warning", ThemeSlots.DisplayName(ThemeSlot.Warning));
        Assert.Equal(ThemeSlotGroup.GainLoss, ThemeSlots.GroupOf(ThemeSlot.Warning));
        Assert.True(ThemeSlots.TryFromName("Gain", out var s));
        Assert.Equal(ThemeSlot.Gain, s);
        Assert.False(ThemeSlots.TryFromName("gain", out _));
        Assert.False(ThemeSlots.TryFromName("3", out _));
    }

    [Fact]
    public void LslTheme_IndexerAndWith_RoundTripEverySlot()
    {
        var t = Preset("dark-ledger");
        uint v = 0xFF000001;
        foreach (var slot in ThemeSlots.All)
        {
            var changed = t.With(slot, v);
            Assert.Equal(v, changed[slot]);
            foreach (var other in ThemeSlots.All.Where(o => o != slot))
            {
                Assert.Equal(t[other], changed[other]);
            }

            v++;
        }
    }
}
