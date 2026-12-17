// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>What the sort becomes when the player (or code) hides a column that is part of it, kept apart from ImGui so it can be tested.</summary>
public static class TableHiddenSort
{
    /// <summary>
    /// The levels without any whose column is hidden. When that leaves nothing and unsorted is not allowed, the first column that is
    /// shown and sorts, ascending. When no column is shown and sortable, or nothing was hidden, the levels are returned as they are
    /// (the same instance when nothing changes).
    /// </summary>
    public static TableSortLevels Resolve(TableSortLevels levels, IReadOnlyList<bool> hidden, bool[] notSortable, bool allowUnsorted)
    {
        var kept = levels.Levels.Where(l => l.Column < 0 || l.Column >= hidden.Count || !hidden[l.Column]).ToArray();
        if (kept.Length == levels.Count)
        {
            return levels;
        }

        if (kept.Length > 0)
        {
            return TableSortLevels.From(kept, hidden.Count);
        }

        if (allowUnsorted)
        {
            return TableSortLevels.Empty;
        }

        for (var c = 0; c < hidden.Count; c++)
        {
            if (!hidden[c] && !(c < notSortable.Length && notSortable[c]))
            {
                return TableSortLevels.FromLegacy(new TableSortChoice(c, false));
            }
        }

        return levels;
    }
}
