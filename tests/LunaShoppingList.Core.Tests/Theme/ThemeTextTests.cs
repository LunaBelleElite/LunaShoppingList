using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

public class ThemeTextTests
{
    [Fact]
    public void Serialize_IsOneLinePerFact_PresetFirst_SlotsInEditorOrder_NoAlpha()
    {
        var s = new ThemeSettings { PresetId = "parchment" };
        s.Overrides["Gain"] = 0xFF00FF00;
        s.Overrides["Page"] = 0xFF332211;
        Assert.Equal("PresetId=parchment\nPage=#112233\nGain=#00ff00\n", ThemeText.Serialize(s));
    }

    [Fact]
    public void Warning_IsSerializedAfterLoss_AndReadBack()
    {
        var s = new ThemeSettings { PresetId = "ink-blue" };
        s.Overrides["Warning"] = ThemeColour.FromRgb(4, 5, 6);
        s.Overrides["Loss"] = ThemeColour.FromRgb(1, 2, 3);
        Assert.Equal("PresetId=ink-blue\nLoss=#010203\nWarning=#040506\n", ThemeText.Serialize(s));
        Assert.True(ThemeText.TryParse("PresetId=ink-blue\nWarning=#040506\n", out var back));
        Assert.Equal(ThemeColour.FromRgb(4, 5, 6), ThemeResolver.Resolve(back).Warning);
    }

    [Theory]
    [MemberData(nameof(PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void RoundTrip_EveryPresetWithACustomOverride(string id)
    {
        var s = ThemeResolver.SetOverride(new ThemeSettings { PresetId = id }, ThemeSlot.Accent, ThemeColour.FromRgb(1, 2, 3));
        s = ThemeResolver.SetOverride(s, ThemeSlot.Selection, ThemeColour.FromRgb(250, 251, 252));
        Assert.True(ThemeText.TryParse(ThemeText.Serialize(s), out var back));
        Assert.Equal(id, back.PresetId);
        Assert.Equal(2, back.Overrides.Count);
        Assert.Equal(ThemeColour.FromRgb(1, 2, 3), back.Overrides["Accent"]);
        Assert.Equal(ThemeColour.FromRgb(250, 251, 252), back.Overrides["Selection"]);
        Assert.Equal(ThemeResolver.Resolve(s), ThemeResolver.Resolve(back));
    }

    [Fact]
    public void RoundTrip_EverySlot()
    {
        var s = new ThemeSettings();
        uint v = ThemeColour.FromRgb(10, 20, 30);
        foreach (var slot in ThemeSlots.All)
        {
            s = ThemeResolver.SetOverride(s, slot, v);
            v += 0x101;
        }

        Assert.True(ThemeText.TryParse(ThemeText.Serialize(s), out var back));
        // 2026-12-12: was 17 before the Warning slot.
        Assert.Equal(18, back.Overrides.Count);
        foreach (var slot in ThemeSlots.All)
        {
            Assert.Equal(s.Overrides[slot.ToString()], back.Overrides[slot.ToString()]);
        }
    }

    [Fact]
    public void TryParse_ToleratesWindowsLineEndingsAndBlankLines()
    {
        Assert.True(ThemeText.TryParse("PresetId=ink-blue\r\n\r\nGain=#010203\r\n", out var s));
        Assert.Equal("ink-blue", s.PresetId);
        Assert.Equal(ThemeColour.FromRgb(1, 2, 3), s.Overrides["Gain"]);
    }

    [Fact]
    public void TryParse_PresetOnly()
    {
        Assert.True(ThemeText.TryParse("PresetId=moonlit-plum", out var s));
        Assert.Equal("moonlit-plum", s.PresetId);
        Assert.Empty(s.Overrides);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello world")]
    [InlineData("\0\u0001￿")]
    [InlineData("Gain=#010203")]
    [InlineData("PresetId=no-such-preset")]
    [InlineData("PresetId=parchment\nGain=notacolour")]
    [InlineData("PresetId=parchment\nBogus=#010203")]
    [InlineData("PresetId=parchment\nGain")]
    [InlineData("PresetId=parchment\n=#010203")]
    [InlineData("PresetId=parchment\nGain=#010203\nGain=#040506")]
    [InlineData("PresetId=parchment\nPresetId=ink-blue")]
    [InlineData("{ \"PresetId\": \"parchment\" }")]
    public void TryParse_GarbageIsFalse_AndNeverThrows(string? text)
    {
        Assert.False(ThemeText.TryParse(text, out var s));
        Assert.NotNull(s);
    }
}
