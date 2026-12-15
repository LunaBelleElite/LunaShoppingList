// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Wording ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>Every word the Appearance tab and the settings gear show, apart from those in <see cref="ThemeLibraryText"/>.</summary>
public static class AppearanceText
{
    /// <summary>The tab's title.</summary>
    public const string TabTitle = "Appearance";

    /// <summary>The tab's tooltip, unless the plugin gives its own.</summary>
    public const string TabTip = "Changes the colours of this plugin's windows and keeps your saved themes.";

    /// <summary>The line shown when the plugin has no theme to edit.</summary>
    public const string NoTheme = "The theme settings are not available.";

    /// <summary>The tooltip of the settings gear.</summary>
    public const string GearTip = "Opens the settings.";

    /// <summary>The preset picker.</summary>
    public const string PresetLabel = "Preset";

    /// <summary>The preset picker's tooltip.</summary>
    public const string PresetTip = "Picks the colours everything starts from. Your own colours stay on top.";

    /// <summary>The colour-vision picker.</summary>
    public const string ColourVisionLabel = "Colour vision";

    /// <summary>Its first choice.</summary>
    public const string ColourVisionStandard = "Standard";

    /// <summary>Its second choice.</summary>
    public const string ColourVisionRedGreen = "Red-green";

    /// <summary>Its third choice.</summary>
    public const string ColourVisionBlueYellow = "Blue-yellow";

    /// <summary>Its tooltip.</summary>
    public const string ColourVisionTip = "Picks gain, loss and warning colours that are easier to tell apart. Your Luna plugins share this choice.";

    /// <summary>The line under the picker when a colour of your own stands in for a safe one.</summary>
    public const string ColourVisionOwnColours = "Your own gain, loss or warning colours are still used. Reset them to get the safe ones.";

    /// <summary>The label after the preview swatches.</summary>
    public const string Preview = "Preview";

    /// <summary>The button beside a colour of your own.</summary>
    public const string ResetSlotButton = "Reset";

    /// <summary>Its tooltip.</summary>
    public const string ResetSlotTip = "Removes your own colour.";

    /// <summary>The button that drops your own colours.</summary>
    public const string ResetAllButton = "Reset to preset";

    /// <summary>Its tooltip.</summary>
    public const string ResetAllTip = "Removes all your own colours and keeps the preset.";

    /// <summary>The copy button.</summary>
    public const string CopyButton = "Copy theme as text";

    /// <summary>Its tooltip.</summary>
    public const string CopyTip = "Copies the preset and your own colours so you can share them.";

    /// <summary>The paste button.</summary>
    public const string PasteButton = "Paste theme";

    /// <summary>Its tooltip.</summary>
    public const string PasteTip = "Reads a theme copied from this window.";

    /// <summary>Shown when the pasted text is not a theme.</summary>
    public const string PasteFailed = "That isn't a theme. Copy one from this window.";

    /// <summary>The tooltip of the My themes heading.</summary>
    public const string MyThemesTip = "Themes you have saved. Each one is a text file in the themes folder.";

    /// <summary>The hint inside the empty name box.</summary>
    public const string NameHint = "Theme name...";

    /// <summary>The name box's tooltip.</summary>
    public const string NameTip = "The name to save your current colours under.";

    /// <summary>The save button for a new name.</summary>
    public const string SaveButton = "Save";

    /// <summary>The save button for a name already saved.</summary>
    public const string ReplaceButton = "Replace";

    /// <summary>The save button's tooltip when the typed name is refused.</summary>
    public const string SaveBadNameTip = "That name can't be used.";

    /// <summary>The save button's tooltip when nothing is typed.</summary>
    public const string SaveNoNameTip = "Type a name first.";

    /// <summary>The save button's tooltip for a name already saved.</summary>
    public const string ReplaceTip = "Replaces the saved theme of this name with your current colours.";

    /// <summary>The save button's tooltip for a new name.</summary>
    public const string SaveTip = "Saves the preset and your own colours under this name.";

    /// <summary>The saved-theme picker's tooltip.</summary>
    public const string PickTip = "Picks one of your saved themes.";

    /// <summary>The load button.</summary>
    public const string LoadButton = "Load";

    /// <summary>Its tooltip.</summary>
    public const string LoadTip = "Applies the picked theme in place of your current colours.";

    /// <summary>The delete button before a first press.</summary>
    public const string DeleteButton = "Delete";

    /// <summary>Its tooltip before a first press.</summary>
    public const string DeleteTip = "Deletes the picked theme. It asks once more first.";

    /// <summary>Its tooltip after a first press.</summary>
    public const string DeleteArmedTip = "Press to delete the picked theme's file for good.";

    /// <summary>The button that opens the themes folder.</summary>
    public const string OpenFolderButton = "Open themes folder";

    /// <summary>Its tooltip.</summary>
    public const string OpenFolderTip = "Opens the folder with your theme files, so you can copy or share them.";

    /// <summary>The heading over one group of colours.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The heading.</returns>
    public static string GroupTitle(ThemeSlotGroup group) => group switch
    {
        ThemeSlotGroup.Surfaces => "Surfaces",
        ThemeSlotGroup.Text => "Text",
        ThemeSlotGroup.Accents => "Accents",
        _ => "Good news, losses and warnings",
    };

    /// <summary>What a colour is used for.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The tooltip.</returns>
    public static string SlotTip(ThemeSlot slot) => slot switch
    {
        ThemeSlot.Page => "Colours the backdrop behind each window.",
        ThemeSlot.Panel => "Colours boxes, popups and tooltips.",
        ThemeSlot.PanelAlt => "Colours buttons, input boxes and striped rows.",
        ThemeSlot.Rule => "Colours separator lines and table borders.",
        ThemeSlot.Border => "Colours the outlines of windows and boxes.",
        ThemeSlot.HeaderBg => "Colours table headers, and the title bar and tabs.",
        ThemeSlot.Text => "Colours body text.",
        ThemeSlot.TextMuted => "Colours secondary, dimmed text.",
        ThemeSlot.HeaderText => "Colours text on a table header.",
        ThemeSlot.Accent => "Colours links, check marks and bars.",
        ThemeSlot.ButtonHover => "Colours a button under the pointer.",
        ThemeSlot.ButtonActive => "Colours a button while it is pressed.",
        ThemeSlot.ScrollGrab => "Colours the draggable part of a scrollbar.",
        ThemeSlot.ScrollGrabHover => "Colours the scrollbar grab under the pointer.",
        ThemeSlot.Selection => "Tints selected rows, section headings and tabs.",
        ThemeSlot.Gain => "Colours good news, such as a gain.",
        ThemeSlot.Loss => "Colours errors and losses.",
        ThemeSlot.Warning => "Colours warnings, such as out-of-date information.",
        _ => "Colours part of the windows.",
    };
}
