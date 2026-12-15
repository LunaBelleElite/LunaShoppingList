// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Theme;

/// <summary>What <see cref="ThemeLibrary.ImportFrom"/> did with an old themes folder.</summary>
/// <param name="AlreadyDone">True when an earlier import had run and no old file was left to handle; nothing was touched.</param>
/// <param name="Copied">Themes copied under their own name.</param>
/// <param name="Renamed">Themes copied under a new name, because a different theme already had theirs.</param>
/// <param name="Same">Themes that were already there with the same colours.</param>
/// <param name="Skipped">Files that were not imported because their name or contents are not a theme's, or they could not be
/// read.</param>
public sealed record ThemeImportResult(bool AlreadyDone, int Copied, int Renamed, int Same, int Skipped);
