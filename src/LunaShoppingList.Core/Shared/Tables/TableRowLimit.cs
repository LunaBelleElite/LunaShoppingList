// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>The row limit option: how many of the sorted rows a table shows.</summary>
public static class TableRowLimit
{
    /// <summary>Throws for a negative limit; 0 means no limit.</summary>
    public static void Check(int limit) => ArgumentOutOfRangeException.ThrowIfNegative(limit);

    /// <summary>How many rows are shown: all of them for limit 0, otherwise at most the limit.</summary>
    public static int Shown(int total, int limit) => limit == 0 ? total : Math.Min(total, limit);
}
