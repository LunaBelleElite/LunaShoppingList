// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Ui;

/// <summary>What one plugin tells the library about itself, so that the settings window can be drawn for it.</summary>
public sealed class PluginLook
{
    /// <summary>The plugin's name as shown in the window title.</summary>
    public required string PluginName { get; init; }

    /// <summary>The window's stable ImGui id; it must differ between plugins.</summary>
    public required string WindowId { get; init; }

    /// <summary>The slots used, the preview swatches and the plugin's own preset colours.</summary>
    public required ThemeProfile Profile { get; init; }

    /// <summary>The theme object in the plugin's settings. It must return the live object, never a copy and never null:
    /// it is read every frame and edited in place (see <see cref="ThemeSettings.Revision"/>).</summary>
    public required Func<ThemeSettings> GetTheme { get; init; }

    /// <summary>Saves the plugin's settings.</summary>
    public required Action Save { get; init; }

    /// <summary>Pushes the plugin's own style for the theme; the result is disposed after the window is drawn. If it
    /// throws part-way, the library cannot undo what was already pushed, so it must do that itself before throwing.</summary>
    public required Func<ThemeSettings, IDisposable> PushStyle { get; init; }

    /// <summary>A second push for the inside of the window, such as a body text colour that differs from the title bar's;
    /// null for none. Pushed when the window's contents start being drawn and disposed when they end. The same rule as
    /// <see cref="PushStyle"/> applies when it throws.</summary>
    public Func<ThemeSettings, IDisposable>? PushBodyStyle { get; init; }

    /// <summary>Where saved themes are kept, normally the <see cref="ThemeLibrary.SharedFolderName"/> folder beside the
    /// plugins' own config folders.</summary>
    public required string ThemesFolder { get; init; }

    /// <summary>The plugin's tabs, drawn before Appearance.</summary>
    public IReadOnlyList<SettingsTab> ExtraTabs { get; init; } = Array.Empty<SettingsTab>();

    /// <summary>The plugin's own tooltip for the Appearance tab; null gives the usual one, blank none.</summary>
    public string? AppearanceTabTip { get; init; }

    /// <summary>The plugin's own tooltip for the Reset button beside a colour; null gives the usual one, blank none.</summary>
    public string? ResetSlotTip { get; init; }

    /// <summary>The plugin's own tooltip for a slot; null, or a null result, gives the usual one.</summary>
    public Func<ThemeSlot, string?>? SlotTip { get; init; }

    /// <summary>The plugin's own heading for a group; null, or a null result, gives the usual one.</summary>
    public Func<ThemeSlotGroup, string?>? GroupTitle { get; init; }

    /// <summary>A line shown under the colours, such as that some are adjusted to stay readable; null for none.</summary>
    public string? AppearanceNote { get; init; }

    /// <summary>The colour of error text; null gives the theme's loss colour.</summary>
    public Func<ThemeSettings, uint>? ErrorColour { get; init; }

    /// <summary>What the library's own log lines start with, such as "[LGT]", so they can be told apart from other
    /// plugins'; empty for nothing.</summary>
    public string LogPrefix { get; init; } = string.Empty;

    // Braces are doubled because the result is used as a log message template.
    internal string LogLine(string template) => LogPrefix.Length == 0
        ? template
        : LogPrefix.Replace("{", "{{").Replace("}", "}}") + " " + template;
}
