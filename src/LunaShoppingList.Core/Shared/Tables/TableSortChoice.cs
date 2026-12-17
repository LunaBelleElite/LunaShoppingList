// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Globalization;

namespace LunaPluginsLibrary.Tables;

/// <summary>Which column a table is sorted by, and whether it runs high to low.</summary>
/// <param name="Column">Index into the table's column list.</param>
/// <param name="Descending">True for high to low.</param>
public readonly record struct TableSortChoice(int Column, bool Descending)
{
    /// <summary>Builds a choice from what the table reported, or returns the fallback when the column is out of range.</summary>
    public static TableSortChoice From(int userId, bool descending, int columnCount, TableSortChoice fallback) =>
        userId >= 0 && userId < columnCount ? new TableSortChoice(userId, descending) : fallback;

    /// <summary>The choice as short text a plugin can keep in its settings.</summary>
    public string ToText() => Column.ToString(CultureInfo.InvariantCulture) + (Descending ? ":desc" : ":asc");

    /// <summary>Reads text made by <see cref="ToText"/>; false for anything else, never throws.</summary>
    public static bool TryParse(string? text, int columnCount, out TableSortChoice choice)
    {
        choice = default;
        if (text is null)
        {
            return false;
        }

        var parts = text.Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        var direction = parts[1].Trim();
        var descending = direction.Equals("desc", StringComparison.OrdinalIgnoreCase);
        if (!descending && !direction.Equals("asc", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var column) || column >= columnCount)
        {
            return false;
        }

        choice = new TableSortChoice(column, descending);
        return true;
    }
}
