using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

public class ThemeResolverTests
{
    [Fact]
    public void Default_IsAFreshInstanceEachRead()
    {
        var a = ThemeSettings.Default;
        var b = ThemeSettings.Default;
        Assert.NotSame(a, b);
        Assert.NotSame(a.Overrides, b.Overrides);
        a.Overrides["Gain"] = 1;
        Assert.Empty(ThemeSettings.Default.Overrides);
        Assert.Equal("dark-ledger", ThemeSettings.Default.PresetId);
    }

    [Fact]
    public void Resolve_NullAndDefault_GiveTheDefaultPreset()
    {
        Assert.Equal(Preset("dark-ledger"), ThemeResolver.Resolve(null));
        Assert.Equal(Preset("dark-ledger"), ThemeResolver.Resolve(new ThemeSettings()));
    }

    [Fact]
    public void Resolve_PicksTheNamedPreset()
    {
        Assert.Equal(Preset("moonlit-plum"), ThemeResolver.Resolve(new ThemeSettings { PresetId = "moonlit-plum" }));
        Assert.NotEqual(Preset("dark-ledger"), ThemeResolver.Resolve(new ThemeSettings { PresetId = "parchment" }));
    }

    [Fact]
    public void Resolve_OverrideApplies_OnlyToItsSlot()
    {
        var s = new ThemeSettings { PresetId = "parchment" };
        s.Overrides["Accent"] = 0xFF010203;
        var t = ThemeResolver.Resolve(s);
        Assert.Equal(0xFF010203u, t.Accent);
        Assert.Equal(Preset("parchment").With(ThemeSlot.Accent, 0xFF010203), t);
    }

    [Fact]
    public void Resolve_UnknownOverrideKeysIgnored()
    {
        var s = new ThemeSettings();
        s.Overrides["Bogus"] = 5;
        s.Overrides["gain"] = 6;
        s.Overrides["3"] = 7;
        Assert.Equal(Preset("dark-ledger"), ThemeResolver.Resolve(s));
    }

    [Fact]
    public void Resolve_UnknownPresetFallsBackToDefault_AndStillAppliesOverrides()
    {
        var s = new ThemeSettings { PresetId = "no-such" };
        s.Overrides["Loss"] = 0xFF0000AA;
        Assert.Equal(Preset("dark-ledger").With(ThemeSlot.Loss, 0xFF0000AA), ThemeResolver.Resolve(s));
        Assert.Equal(Preset("dark-ledger"), ThemeResolver.Resolve(new ThemeSettings { PresetId = null! }));
    }

    [Fact]
    public void Resolve_ForcesOverrideAlphaOpaque()
    {
        var s = new ThemeSettings();
        s.Overrides["Text"] = 0x00112233;
        Assert.Equal(0xFF112233u, ThemeResolver.Resolve(s).Text);
    }

    [Fact]
    public void Repair_CleanSettings_ReportsNothing()
    {
        var s = ThemeResolver.Repair(new ThemeSettings { PresetId = "ink-blue" }, out var repaired);
        Assert.Empty(repaired);
        Assert.Equal("ink-blue", s.PresetId);
    }

    [Fact]
    public void Repair_Null_GivesDefault()
    {
        var s = ThemeResolver.Repair(null, out var repaired);
        Assert.Equal("dark-ledger", s.PresetId);
        Assert.Empty(s.Overrides);
        Assert.Empty(repaired);
    }

    [Fact]
    public void Repair_ReportsEachThingItRepairs_AndLeavesTheInputAlone()
    {
        var input = new ThemeSettings { PresetId = "mystery" };
        input.Overrides["Gain"] = 0xFF00FF00;
        input.Overrides["Nonsense"] = 1;
        input.Overrides["Text"] = 0x00AABBCC;
        var s = ThemeResolver.Repair(input, out var repaired);

        Assert.Equal("dark-ledger", s.PresetId);
        Assert.Equal(new[] { "Gain", "Text" }, s.Overrides.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal(0xFFAABBCCu, s.Overrides["Text"]);
        Assert.Equal(0xFF00FF00u, s.Overrides["Gain"]);
        Assert.Equal(new[] { "PresetId", "Overrides.Nonsense", "Overrides.Text" }, repaired.ToArray());

        Assert.Equal("mystery", input.PresetId);
        Assert.Equal(3, input.Overrides.Count);
        Assert.NotSame(input, s);
    }

    [Fact]
    public void Repair_NullPresetIdAndNullOverrides()
    {
        var s = ThemeResolver.Repair(new ThemeSettings { PresetId = null!, Overrides = null! }, out var repaired);
        Assert.Equal("dark-ledger", s.PresetId);
        Assert.NotNull(s.Overrides);
        Assert.Equal(new[] { "PresetId", "Overrides" }, repaired.ToArray());
    }

    [Fact]
    public void SetOverride_ReturnsNewSettings_WithoutMutating()
    {
        var a = new ThemeSettings { PresetId = "parchment" };
        var b = ThemeResolver.SetOverride(a, ThemeSlot.Rule, 0xFF112233);
        Assert.Empty(a.Overrides);
        Assert.Equal("parchment", b.PresetId);
        Assert.Equal(0xFF112233u, b.Overrides["Rule"]);
        var c = ThemeResolver.SetOverride(b, ThemeSlot.Rule, 0xFF445566);
        Assert.Equal(0xFF112233u, b.Overrides["Rule"]);
        Assert.Equal(0xFF445566u, c.Overrides["Rule"]);
        Assert.Equal(0xFF000001u, ThemeResolver.SetOverride(null, ThemeSlot.Page, 0xFF000001).Overrides["Page"]);
    }

    [Fact]
    public void ResetSlot_RemovesOnlyThatSlot()
    {
        var a = ThemeResolver.SetOverride(ThemeResolver.SetOverride(null, ThemeSlot.Gain, 1), ThemeSlot.Loss, 2);
        var b = ThemeResolver.ResetSlot(a, ThemeSlot.Gain);
        Assert.Equal(2, a.Overrides.Count);
        Assert.Equal(new[] { "Loss" }, b.Overrides.Keys.ToArray());
        Assert.Empty(ThemeResolver.ResetSlot(null, ThemeSlot.Gain).Overrides);
    }

    [Fact]
    public void ResetAll_ClearsOverrides_KeepsPreset()
    {
        var a = ThemeResolver.SetOverride(new ThemeSettings { PresetId = "ink-blue" }, ThemeSlot.Gain, 1);
        var b = ThemeResolver.ResetAll(a);
        Assert.Single(a.Overrides);
        Assert.Empty(b.Overrides);
        Assert.Equal("ink-blue", b.PresetId);
        Assert.Equal("dark-ledger", ThemeResolver.ResetAll(null).PresetId);
    }
}
