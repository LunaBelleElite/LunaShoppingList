// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>The words of the My themes part of the Appearance section.</summary>
public static class ThemeLibraryText
{
    /// <summary>The heading.</summary>
    public const string Heading = "My themes";

    /// <summary>Shown when nothing is saved.</summary>
    public const string NoneSaved = "No saved themes yet.";

    /// <summary>A name that cannot be a file name.</summary>
    public const string BadName =
        "Use up to 40 characters, without \\ / : * ? \" < > | or ##, no dot at either end, and not a Windows device name such as CON.";

    /// <summary>After saving.</summary>
    public const string Saved = "Theme saved.";

    /// <summary>After a failed save.</summary>
    public const string SaveFailed = "That theme could not be saved.";

    /// <summary>After loading.</summary>
    public const string Loaded = "Theme loaded.";

    /// <summary>After a failed load.</summary>
    public const string LoadFailed = "That theme could not be loaded.";

    /// <summary>After deleting.</summary>
    public const string Deleted = "Theme deleted.";

    /// <summary>After a failed delete.</summary>
    public const string DeleteFailed = "That theme could not be deleted.";

    /// <summary>When the folder will not open.</summary>
    public const string FolderFailed = "The folder could not be opened.";

    /// <summary>The delete button after one press. The saved themes are shared, so deleting one deletes it for every plugin.</summary>
    public const string ConfirmDeleteEverywhere = "Confirm delete (all plugins)";
}
