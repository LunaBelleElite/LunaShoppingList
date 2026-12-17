// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>When a table must order its rows again.</summary>
public static class TableReorder
{
    /// <summary>True when the rows are a different list object, their count changed, the choice changed, or a re-sort was asked for.</summary>
    public static bool Needed<T>(IReadOnlyList<T>? lastRows, int lastCount, TableSortChoice lastChoice, IReadOnlyList<T> rows, TableSortChoice choice, bool invalidated) =>
        invalidated || !ReferenceEquals(rows, lastRows) || rows.Count != lastCount || choice != lastChoice;

    /// <summary>The same rule for multi-level sorts: also true when the levels changed (value equality).</summary>
    public static bool Needed<T>(IReadOnlyList<T>? lastRows, int lastCount, TableSortLevels lastLevels, IReadOnlyList<T> rows, TableSortLevels levels, bool invalidated) =>
        invalidated || !ReferenceEquals(rows, lastRows) || rows.Count != lastCount || !levels.Equals(lastLevels);
}
