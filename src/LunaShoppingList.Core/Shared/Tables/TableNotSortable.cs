// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Columns that are shown but do not sort (<c>SortableTableOptions.NotSortableColumns</c>), kept apart from ImGui so they can be tested.</summary>
public static class TableNotSortable
{
    /// <summary>
    /// One flag per column, true for a column that does not sort. Null or empty means every column sorts. Throws for an index out
    /// of range, an index named twice, or when every column is named (a table must keep one column to sort on).
    /// </summary>
    public static bool[] Mask(IReadOnlyList<int>? columns, int columnCount)
    {
        var mask = new bool[columnCount];
        if (columns is null)
        {
            return mask;
        }

        foreach (var column in columns)
        {
            if (column < 0 || column >= columnCount)
            {
                throw new ArgumentOutOfRangeException(nameof(columns), column, "A column that does not sort must be a column of the table.");
            }

            if (mask[column])
            {
                throw new ArgumentException($"Column {column} is named twice in the columns that do not sort.", nameof(columns));
            }

            mask[column] = true;
        }

        if (columnCount > 0 && columns.Count == columnCount)
        {
            throw new ArgumentException("Every column is marked as not sortable; a table needs at least one column to sort on.", nameof(columns));
        }

        return mask;
    }

    /// <summary>The first column that sorts, or -1 when none does.</summary>
    public static int FirstSortable(bool[] mask) => Array.IndexOf(mask, false);

    /// <summary>The levels without any that name a column that does not sort. A level whose column the mask does not cover is kept.</summary>
    public static TableSortLevels Drop(TableSortLevels levels, bool[] mask)
    {
        if (levels.Levels.All(l => l.Column < 0 || l.Column >= mask.Length || !mask[l.Column]))
        {
            return levels;
        }

        return TableSortLevels.From(levels.Levels.Where(l => !mask[l.Column]), mask.Length);
    }
}
