using LunaPluginsLibrary.Theme;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

public class ThemeSurfacesTests
{
    public static IEnumerable<object[]> Presets() => ThemeTestHelpers.PresetIdRows();

    [Theory]
    [MemberData(nameof(Presets))]
    public void TextReadableOnBody(string id)
    {
        var t = ThemeTestHelpers.Preset(id);
        Assert.True(ThemeTestHelpers.Contrast(t.Text, ThemeSurfaces.BodyColour(t)) >= 4.5, id);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void MutedTextReadableOnBody(string id)
    {
        var t = ThemeTestHelpers.Preset(id);
        Assert.True(ThemeTestHelpers.Contrast(t.TextMuted, ThemeSurfaces.BodyColour(t)) >= 3.0, id);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void TextReadableOnCard(string id)
    {
        var t = ThemeTestHelpers.Preset(id);
        Assert.True(ThemeTestHelpers.Contrast(t.Text, ThemeSurfaces.CardColour(t)) >= 4.5, id);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void CardDiffersFromBody(string id)
    {
        var t = ThemeTestHelpers.Preset(id);
        Assert.NotEqual(ThemeSurfaces.BodyColour(t), ThemeSurfaces.CardColour(t));
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void GainAndLossReadableOnBodyAndCard(string id)
    {
        var t = ThemeTestHelpers.Preset(id);
        foreach (var surface in new[] { ThemeSurfaces.BodyColour(t), ThemeSurfaces.CardColour(t) })
        {
            Assert.True(ThemeTestHelpers.Contrast(t.Gain, surface) >= 3.0, id + " gain");
            Assert.True(ThemeTestHelpers.Contrast(t.Loss, surface) >= 3.0, id + " loss");
        }
    }

    [Theory]
    [InlineData("dark-ledger", false)]
    [InlineData("parchment", false)]
    [InlineData("ink-blue", false)]
    [InlineData("forest-banker", false)]
    [InlineData("burgundy-leather", true)]
    [InlineData("moonlit-plum", false)]
    public void OnlyBurgundyFallsBackToPanel(string id, bool panel)
    {
        var t = ThemeTestHelpers.Preset(id);
        Assert.Equal(panel ? t.Panel : t.Page, ThemeSurfaces.BodyColour(t));
    }

    [Fact]
    public void CustomDarkTextOnDarkPagePicksPanel()
    {
        var t = ThemeTestHelpers.Preset("dark-ledger") with { Text = 0xFF202020, Page = 0xFF101010, Panel = 0xFFE0E0E0, PanelAlt = 0xFFD0D0D0 };
        Assert.Equal(t.Panel, ThemeSurfaces.BodyColour(t));
        Assert.Equal(t.PanelAlt, ThemeSurfaces.CardColour(t));
    }

    [Fact]
    public void CustomLightTextOnDarkPagePicksPage()
    {
        var t = ThemeTestHelpers.Preset("dark-ledger") with { Text = 0xFFF0F0F0, Page = 0xFF101010, Panel = 0xFF303030 };
        Assert.Equal(t.Page, ThemeSurfaces.BodyColour(t));
        Assert.Equal(t.Panel, ThemeSurfaces.CardColour(t));
    }

    [Fact]
    public void ThresholdBoundary()
    {
        // Black page; grey text. Find a grey just under and just over 4.5:1 with literal values.
        // Luminance of 0x76 grey = 0.1812 -> (0.2312/0.05)=4.62 (passes); 0x74 grey = 0.1746 -> 4.49 (fails).
        var pass = ThemeTestHelpers.Preset("dark-ledger") with { Page = 0xFF000000, Text = 0xFF767676, Panel = 0xFFFFFFFF };
        var fail = pass with { Text = 0xFF747474 };
        Assert.True(ThemeSurfaces.Contrast(pass.Text, pass.Page) >= 4.5);
        Assert.True(ThemeSurfaces.Contrast(fail.Text, fail.Page) < 4.5);
        Assert.Equal(pass.Page, ThemeSurfaces.BodyColour(pass));
        Assert.Equal(fail.Panel, ThemeSurfaces.BodyColour(fail));
    }

    [Fact]
    public void ContrastKnownValues()
    {
        Assert.Equal(21.0, ThemeSurfaces.Contrast(0xFF000000, 0xFFFFFFFF), 6);
        Assert.Equal(1.0, ThemeSurfaces.Contrast(0xFF808080, 0xFF808080), 6);
    }
}
