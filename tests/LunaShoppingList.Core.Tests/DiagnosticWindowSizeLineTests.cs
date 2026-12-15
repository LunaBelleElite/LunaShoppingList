using LunaPluginsLibrary.Windows;

namespace LunaShoppingList.Core.Tests;

public sealed class DiagnosticWindowSizeLineTests
{
    // The plugin's Configuration has members of this type; the report is built by SettingLines(config).
    private sealed class SettingsStandIn
    {
        public WindowSizeSetting ListWindowSize { get; set; } = new() { Width = 612.5f, Height = 480f };
        public WindowSizeSetting ResultsWindowSize { get; set; } = new();
    }

    [Fact]
    public void SettingsSection_SaysTheRememberedSizes()
    {
        var lines = DiagnosticReport.SettingLines(new SettingsStandIn()).ToDictionary(l => l.Key, l => l.Value);

        Assert.Equal("612.5 x 480", lines["ListWindowSize"]);
        Assert.Equal("0 x 0", lines["ResultsWindowSize"]);
    }
}
