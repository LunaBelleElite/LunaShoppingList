// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Ui;

/// <summary>One tab a plugin adds to the settings window, beside Appearance.</summary>
/// <param name="Title">The tab's title: not blank, not repeated and not the Appearance tab's.</param>
/// <param name="Draw">Draws the tab's contents. It must leave ImGui's pushes and pops balanced, also when it throws.
/// It is drawn inside a region that scrolls, under a tab bar that stays in place.</param>
/// <param name="Tooltip">The text shown while the pointer is over the tab; null or blank for none.</param>
/// <param name="AfterAppearance">True to draw the tab after the Appearance tab instead of before it. Tabs keep the order
/// the plugin lists them in within each side. The default, false, is the order from before this option existed.</param>
public sealed record SettingsTab(string Title, Action Draw, string? Tooltip = null, bool AfterAppearance = false);
