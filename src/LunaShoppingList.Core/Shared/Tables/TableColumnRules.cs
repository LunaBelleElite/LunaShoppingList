// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Column flag decisions kept apart from ImGui so they can be tested.</summary>
public static class TableColumnRules
{
    /// <summary>
    /// Whether a column gets ImGui's PreferSortDescending flag. On the column that starts the table sorted the flag decides the
    /// starting direction (ImGui reads it together with DefaultSort), so there it follows the start direction and nothing else;
    /// on every other column it follows what the column asked for.
    /// </summary>
    public static bool PreferSortDescending(bool columnPrefersDescending, bool isStartColumn, bool startDescending) =>
        isStartColumn ? startDescending : columnPrefersDescending;
}
