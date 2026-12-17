// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>
/// Orders table rows by a column. The sort is stable (tied rows keep their input order, ascending or descending), strings
/// compare ordinally ignoring case, and null or NaN keys sort last in both directions. Number types compare by value
/// with each other; a number is never read from text. Keys of other, different types do not throw: they group by type
/// name, then compare within the type, and a type that cannot compare with itself counts as equal.
/// </summary>
public static class TableSort
{
    private const string NumberGroup = "Number";

    /// <summary>Returns the rows in the order the choice asks for; the input is not changed. Never throws for bad keys.</summary>
    /// <param name="rows">The rows to order.</param>
    /// <param name="columns">The table's columns.</param>
    /// <param name="choice">The column and direction; one out of range sorts by column 0 ascending.</param>
    public static List<T> Order<T>(IReadOnlyList<T> rows, IReadOnlyList<TableColumn<T>> columns, TableSortChoice choice)
    {
        var count = rows.Count;
        if (count < 2 || columns.Count == 0)
        {
            return new List<T>(rows);
        }

        var inRange = choice.Column >= 0 && choice.Column < columns.Count;
        var key = columns[inRange ? choice.Column : 0].Key;
        var descending = inRange && choice.Descending;

        var keys = new SortKey[count];
        for (var i = 0; i < count; i++)
        {
            keys[i] = Describe(key, rows[i]);
        }

        var order = MergeSort(keys, descending);
        var result = new List<T>(count);
        foreach (var index in order)
        {
            result.Add(rows[index]);
        }

        return result;
    }

    private readonly record struct SortKey(bool Missing, string Group, IComparable? Value, double Number);

    private static SortKey Describe<T>(Func<T, IComparable?> key, T row)
    {
        IComparable? value;
        try
        {
            value = key(row);
        }
        catch (Exception)
        {
            return new SortKey(true, "", null, 0);
        }

        switch (value)
        {
            case null:
                return new SortKey(true, "", null, 0);
            case string:
                return new SortKey(false, "System.String", value, 0);
            case double d:
                return Num(d);
            case float f:
                return Num(f);
            case decimal m:
                return Num((double)m);
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                return Num(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
            default:
                return new SortKey(false, value.GetType().FullName ?? value.GetType().Name, value, 0);
        }
    }

    private static SortKey Num(double d) =>
        double.IsNaN(d) ? new SortKey(true, "", null, 0) : new SortKey(false, NumberGroup, null, d);

    // Negative: a goes first. Missing keys go last whatever the direction.
    private static int Compare(SortKey a, SortKey b, bool descending)
    {
        if (a.Missing || b.Missing)
        {
            return a.Missing == b.Missing ? 0 : (a.Missing ? 1 : -1);
        }

        var result = CompareValues(a, b);
        return descending ? -result : result;
    }

    private static int CompareValues(SortKey a, SortKey b)
    {
        var groups = string.CompareOrdinal(a.Group, b.Group);
        if (groups != 0)
        {
            return groups;
        }

        if (a.Group == NumberGroup)
        {
            return a.Number.CompareTo(b.Number);
        }

        if (a.Value is string x && b.Value is string y)
        {
            return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }

        try
        {
            return a.Value!.CompareTo(b.Value);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // A hand-written merge sort over row indexes: stable by construction, and a comparer that disagrees with itself
    // cannot make it throw, which the framework sorts can.
    private static int[] MergeSort(SortKey[] keys, bool descending)
    {
        var from = new int[keys.Length];
        for (var i = 0; i < from.Length; i++)
        {
            from[i] = i;
        }

        var to = new int[keys.Length];
        for (var width = 1; width < keys.Length; width *= 2)
        {
            for (var start = 0; start < keys.Length; start += 2 * width)
            {
                var mid = Math.Min(start + width, keys.Length);
                var end = Math.Min(start + 2 * width, keys.Length);
                int l = start, r = mid, o = start;
                while (l < mid && r < end)
                {
                    // Take from the right only when it is strictly first, so ties keep the left (earlier) row.
                    to[o++] = Compare(keys[from[r]], keys[from[l]], descending) < 0 ? from[r++] : from[l++];
                }

                while (l < mid)
                {
                    to[o++] = from[l++];
                }

                while (r < end)
                {
                    to[o++] = from[r++];
                }
            }

            (from, to) = (to, from);
        }

        return from;
    }
}
