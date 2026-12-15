using LunaPluginsLibrary.Theme;
using LunaShoppingList.Core.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>The theme panel edits the theme object in place, so a palette kept by the object alone would go stale.</summary>
public class PaletteCacheTests
{
    [Fact]
    public void TheSameThemeUntouched_GivesTheSamePalette()
    {
        var cache = new PaletteCache();
        var settings = new ThemeSettings();

        Assert.Same(cache.Get(settings), cache.Get(settings));
    }

    [Fact]
    public void TheSameObjectEditedInPlace_GivesANewPalette()
    {
        var cache = new PaletteCache();
        var settings = new ThemeSettings();
        var before = cache.Get(settings);

        settings.CopyFrom(new ThemeSettings { PresetId = "parchment" });
        var after = cache.Get(settings);

        Assert.NotSame(before, after);
        Assert.Equal("#f6eed6", ThemeColour.ToHex(after.Popup));
        Assert.NotEqual(before.Popup, after.Popup);
    }

    [Fact]
    public void AnotherObject_GivesANewPalette_EvenWhenItsRevisionMatches()
    {
        var cache = new PaletteCache();
        var first = new ThemeSettings();
        var second = new ThemeSettings { PresetId = "ink-blue" };
        Assert.Equal(first.Revision, second.Revision);

        var before = cache.Get(first);

        Assert.NotSame(before, cache.Get(second));
        Assert.NotEqual(before.Popup, cache.Get(second).Popup);
    }
}

/// <summary>The colour-vision choice raises the revision too, so a chosen vision reaches a palette that was already held.</summary>
[Collection(ColourVisionCollection.Name)]
public sealed class PaletteCacheColourVisionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-cache-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        ColourVisionSetting.Use(null);
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public void ChangingTheColourVision_GivesANewPaletteForTheSameObject()
    {
        ColourVisionSetting.Use(Path.Combine(root, "LunaThemes"));
        Assert.True(ColourVisionSetting.Set(ColourVision.Standard));
        var cache = new PaletteCache();
        var settings = new ThemeSettings();
        var standard = cache.Get(settings);

        Assert.True(ColourVisionSetting.Set(ColourVision.RedGreen));
        var safe = cache.Get(settings);

        Assert.NotSame(standard, safe);
        Assert.NotEqual(standard.Gain, safe.Gain);
    }
}
