using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

public class ThemeColourTests
{
    [Fact]
    public void FromRgb_IsAbgrWithAlpha255()
    {
        Assert.Equal(0xFF332211u, ThemeColour.FromRgb(0x11, 0x22, 0x33));
        Assert.Equal(0xFF0000FFu, ThemeColour.FromRgb(255, 0, 0));
    }

    [Fact]
    public void ToHex_WritesRgbOrderLowercase_IgnoringAlpha()
    {
        Assert.Equal("#112233", ThemeColour.ToHex(0xFF332211));
        Assert.Equal("#abcdef", ThemeColour.ToHex(0x00EFCDAB));
    }

    [Fact]
    public void Hex_RoundTrips()
    {
        foreach (var hex in new[] { "#000000", "#ffffff", "#c9a24a", "#0e1729" })
        {
            Assert.True(ThemeColour.TryParseHex(hex, out var c));
            Assert.Equal(hex, ThemeColour.ToHex(c));
            Assert.Equal(0xFFu, c >> 24);
        }
    }

    [Fact]
    public void TryParseHex_AcceptsNoHashAndUpperCase()
    {
        Assert.True(ThemeColour.TryParseHex("C9A24A", out var c));
        Assert.Equal(0xFF4AA2C9u, c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#gg0000")]
    [InlineData("##112233")]
    [InlineData(" #112233")]
    [InlineData("#+12233")]
    public void TryParseHex_RejectsBadText(string? text)
    {
        Assert.False(ThemeColour.TryParseHex(text, out _));
    }
}
