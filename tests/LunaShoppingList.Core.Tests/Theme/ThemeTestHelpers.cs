using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

internal static class ThemeTestHelpers
{
    public static readonly string[] PresetIds = { "dark-ledger", "parchment", "ink-blue", "forest-banker", "burgundy-leather", "moonlit-plum" };

    public static IEnumerable<object[]> PresetIdRows() => PresetIds.Select(i => new object[] { i });

    public static LslTheme Preset(string id)
    {
        Assert.True(ThemePresets.TryGet(id, out _), "preset missing: " + id);
        return LslTheme.From(ThemeResolver.Resolve(new ThemeSettings { PresetId = id }, LslLook.Profile));
    }

    private static double Channel(byte c)
    {
        var s = c / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    public static double Luminance(uint abgr)
    {
        var r = (byte)(abgr & 0xFF);
        var g = (byte)((abgr >> 8) & 0xFF);
        var b = (byte)((abgr >> 16) & 0xFF);
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    public static double Contrast(uint a, uint b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        var hi = Math.Max(la, lb);
        var lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    public static uint Rgb(string hex)
    {
        Assert.True(ThemeColour.TryParseHex(hex, out var c));
        return c;
    }
}
