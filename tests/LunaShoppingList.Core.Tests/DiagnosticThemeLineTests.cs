using LunaPluginsLibrary.Theme;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;
using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests;

public sealed class DiagnosticThemeLineTests
{
    // The plugin's Configuration has this member; the report is built by SettingLines(config).
    private sealed class SettingsStandIn
    {
        public ThemeSettings Theme { get; set; } = new() { PresetId = "ink-blue", Overrides = new() { ["Text"] = 0xFF000000u } };
    }

    [Fact]
    public void SettingsSection_SaysWhichThemeIsInUse()
    {
        var line = Assert.Single(DiagnosticReport.SettingLines(new SettingsStandIn()));

        Assert.Equal("ink-blue, 1 custom colour(s)", line.Value);
    }
}
