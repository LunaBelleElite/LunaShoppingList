using LunaPluginsLibrary.Theme;
using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>The colour of the lines between table columns: Rule mixed 45% toward the drawn text colour.</summary>
public class LslPaletteTableLineTests
{
    // Own mix, so the test does not trust the code under test.
    private static uint Lerp(uint from, uint to, double t)
    {
        byte C(int shift)
        {
            var a = (from >> shift) & 0xFF;
            var b = (to >> shift) & 0xFF;
            return (byte)Math.Round(a + ((b - (double)a) * t), MidpointRounding.AwayFromZero);
        }

        return ThemeColour.FromRgb(C(0), C(8), C(16));
    }

    [Theory]
    [InlineData("dark-ledger", "#887f6b")]
    [InlineData("parchment", "#837350")]
    [InlineData("ink-blue", "#7b89a2")]
    [InlineData("forest-banker", "#848f7d")]
    [InlineData("burgundy-leather", "#867458")]
    [InlineData("moonlit-plum", "#8a829b")]
    public void TableLine_IsRuleFortyFivePercentTowardText(string id, string expected)
    {
        var theme = Preset(id);
        var p = LslPalette.From(theme);

        Assert.Equal(expected, ThemeColour.ToHex(p.TableLine));
        Assert.Equal(0xFFu, p.TableLine >> 24);
        // Separators and resize grips keep the plain rule colour.
        Assert.Equal(theme.Rule, p.Rule);
    }

    [Fact]
    public void TableLine_FollowsTheTextThatIsDrawn_NotAnUnreadableTextSlot()
    {
        var theme = Preset("dark-ledger") with { Text = Rgb("#1c1914") };
        var p = LslPalette.From(theme);

        Assert.NotEqual(theme.Text, p.Text);
        Assert.Equal(Lerp(theme.Rule, p.Text, 0.45), p.TableLine);
    }

    private static void NotHarderToSeeThanRule(LslTheme theme, LslPalette p, string id)
    {
        foreach (var (name, surface) in new[] { ("Body", p.Body), ("Child", p.Child), ("Popup", p.Popup) })
        {
            var line = Contrast(p.TableLine, surface);
            var rule = Contrast(theme.Rule, surface);
            Assert.True(line >= rule, $"{id} {name}: line {line:F2}, plain Rule {rule:F2}");
        }
    }

    [Fact]
    public void ADarkRuleOnAMidPanel_StaysPlainRule()
    {
        var theme = Preset("dark-ledger") with { Rule = Rgb("#000000"), Panel = Rgb("#555555") };
        var p = LslPalette.From(theme);

        NotHarderToSeeThanRule(theme, p, "mid panel");
        Assert.Equal("#000000", ThemeColour.ToHex(p.TableLine));
    }

    [Fact]
    public void TheBodyAlone_CanHoldTheLineBack()
    {
        var theme = Preset("dark-ledger") with { Rule = Rgb("#000000"), Page = Rgb("#555555") };
        var p = LslPalette.From(theme);

        Assert.True(Contrast(Lerp(theme.Rule, p.Text, 0.45), p.Child) >= Contrast(theme.Rule, p.Child));
        Assert.Equal("#000000", ThemeColour.ToHex(p.TableLine));
    }

    // Colours whose channels move in opposite directions: 45% is worse than Rule on this surface and 44% is not.
    [Fact]
    public void WhenAWeakerMixIsNoWorse_TheStrongestSuchMixIsUsed()
    {
        var rule = Rgb("#563800");
        var ink = Rgb("#7000ff");
        var surface = Rgb("#00ff41");

        Assert.True(Contrast(Lerp(rule, ink, 0.45), surface) < Contrast(rule, surface));
        Assert.True(Contrast(Lerp(rule, ink, 0.44), surface) >= Contrast(rule, surface));
        Assert.Equal(Lerp(rule, ink, 0.44), LslPalette.TableLineColour(rule, ink, surface));
    }

    [Fact]
    public void WithAnyColours_TheLineIsNeverHarderToSeeThanRule_AndKeepsTheFullMixWhereThatIsNoWorse()
    {
        var random = new Random(150);
        uint Any() => ThemeColour.FromRgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
        var held = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var theme = Preset(PresetIds[i % PresetIds.Length]) with { Rule = Any(), Panel = Any() };
            if (i % 2 == 0)
                theme = theme with { Page = Any(), PanelAlt = Any(), Text = Any() };
            var p = LslPalette.From(theme);

            NotHarderToSeeThanRule(theme, p, "case " + i);
            var full = Lerp(theme.Rule, p.Text, 0.45);
            if (new[] { p.Body, p.Child, p.Popup }.All(s => Contrast(full, s) >= Contrast(theme.Rule, s)))
                Assert.Equal(full, p.TableLine);
            else
                held++;
        }

        // The sweep is only worth something if it met the case it guards.
        Assert.True(held > 100, "held back " + held);
    }
}
