// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Numerics;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Ui;

/// <summary>The gear in a window's title bar that opens the settings.</summary>
public static class SettingsGear
{
    /// <summary>Makes the button.</summary>
    /// <param name="openSettings">What a click does.</param>
    /// <param name="tooltip">The tooltip; null for the usual one.</param>
    /// <returns>The button.</returns>
    public static TitleBarButton Create(Action openSettings, string? tooltip = null)
    {
        ArgumentNullException.ThrowIfNull(openSettings);
        return new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(2f, 1f),
            Click = _ => openSettings(),
            ShowTooltip = () => Tip.Show(tooltip ?? AppearanceText.GearTip),
        };
    }

    /// <summary>Adds the gear to a window's title bar. Does nothing for a window that was not built.</summary>
    /// <param name="window">The window, or null.</param>
    /// <param name="openSettings">What a click does.</param>
    /// <param name="tooltip">The tooltip; null for the usual one.</param>
    public static void AddTo(Window? window, Action openSettings, string? tooltip = null) =>
        window?.TitleBarButtons.Add(Create(openSettings, tooltip));
}
