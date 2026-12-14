namespace LunaShoppingList.Core.Tests;

/// <summary>When an item name is cut off, and what the route's copy tooltip then says.</summary>
public class TextFitTests
{
    [Theory]
    [InlineData(100f, 120f, 0f, 500f, false)]     // fits
    [InlineData(130f, 120f, 0f, 500f, true)]      // wider than its column
    [InlineData(120.4f, 120f, 0f, 500f, false)]   // under half a pixel over is rounding
    [InlineData(120.6f, 120f, 0f, 500f, true)]
    [InlineData(100f, 120f, 450f, 500f, true)]    // runs past the window's edge
    [InlineData(100f, 120f, 400f, 500f, false)]   // ends exactly on it
    public void CutOff(float textWidth, float available, float textLeft, float windowRight, bool expected) =>
        Assert.Equal(expected, TextFit.CutOff(textWidth, available, textLeft, windowRight));

    [Fact]
    public void CopyTip_IsUnchangedWhenTheNameShows() =>
        Assert.Equal("Click to copy the item name", TextFit.CopyTip("Grade 8 Tincture of Strength", false));

    [Fact]
    public void CopyTip_LeadsWithTheWholeNameWhenItIsCutOff() =>
        Assert.Equal("Grade 8 Tincture of Strength\nClick to copy the item name", TextFit.CopyTip("Grade 8 Tincture of Strength", true));
}
