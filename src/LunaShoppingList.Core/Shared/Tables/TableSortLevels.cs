// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Globalization;

namespace LunaPluginsLibrary.Tables;

/// <summary>
/// An immutable, value-equal multi-level sort: 0 to <see cref="MaxLevels"/> <see cref="TableSortChoice"/> levels, most
/// significant first, with no column used twice. No levels means unsorted: rows stay in their natural order.
/// Every editing method returns a new instance and never throws for bad input; text and header clicks are handled here
/// so the drawing code only has to pass on what the user did.
/// </summary>
public sealed class TableSortLevels : IEquatable<TableSortLevels>
{
    /// <summary>The most levels a sort can have.</summary>
    public const int MaxLevels = 4;

    private readonly TableSortChoice[] levels;

    private TableSortLevels(TableSortChoice[] levels) => this.levels = levels;

    /// <summary>No levels: unsorted, natural order.</summary>
    public static TableSortLevels Empty { get; } = new(Array.Empty<TableSortChoice>());

    /// <summary>How many levels there are.</summary>
    public int Count => levels.Length;

    /// <summary>The levels, most significant first.</summary>
    public IReadOnlyList<TableSortChoice> Levels => levels;

    /// <summary>The level at the index, most significant first.</summary>
    public TableSortChoice this[int index] => levels[index];

    /// <summary>The most significant level, or null when unsorted.</summary>
    public TableSortChoice? Primary => levels.Length == 0 ? null : levels[0];

    /// <summary>
    /// Builds levels from choices, dropping what cannot be kept instead of throwing: columns outside 0 to
    /// <paramref name="columnCount"/> - 1, a column already used earlier (the first use wins), and anything past
    /// <see cref="MaxLevels"/> valid levels.
    /// </summary>
    public static TableSortLevels From(IEnumerable<TableSortChoice> choices, int columnCount)
    {
        var kept = new List<TableSortChoice>();
        foreach (var choice in choices)
        {
            if (kept.Count >= MaxLevels)
            {
                break;
            }

            if (choice.Column >= 0 && choice.Column < columnCount && !kept.Exists(k => k.Column == choice.Column))
            {
                kept.Add(choice);
            }
        }

        return kept.Count == 0 ? Empty : new TableSortLevels(kept.ToArray());
    }

    /// <summary>One level from a single old-style choice; a negative column gives <see cref="Empty"/>.</summary>
    public static TableSortLevels FromLegacy(TableSortChoice choice) =>
        choice.Column < 0 ? Empty : new TableSortLevels(new[] { choice });

    /// <summary>
    /// Returns the rows in this sort's order; the input is not changed. Unsorted returns a copy in natural order. A level
    /// whose column the table does not have is skipped.
    /// </summary>
    /// <remarks>
    /// Done by sorting once per level from the LEAST significant to the MOST significant with the stable
    /// <see cref="TableSort.Order{T}"/>. A stable sort leaves rows it finds equal in their incoming order, so after the
    /// last (most significant) pass, rows tied on that key are still in the order the earlier passes gave them, which is
    /// the order of the next level down, and so on. Sorting most significant first would let the later passes destroy
    /// that order. Missing keys (null, NaN) go last at every level in both directions, as TableSort already does.
    /// </remarks>
    public List<T> Order<T>(IReadOnlyList<T> rows, IReadOnlyList<TableColumn<T>> columns)
    {
        var result = new List<T>(rows);
        for (var i = levels.Length - 1; i >= 0; i--)
        {
            if (levels[i].Column < columns.Count)
            {
                result = TableSort.Order(result, columns, levels[i]);
            }
        }

        return result;
    }

    /// <summary>
    /// The levels after a header click. Rules, with "cycle" meaning ascending, then descending, then (see each rule) off:
    /// <list type="bullet">
    /// <item>Plain click (<paramref name="additive"/> false), unsorted: the column becomes the only level, ascending.</item>
    /// <item>Plain click on the primary column: it cycles and every other level is dropped. Ascending becomes descending.
    /// Descending becomes unsorted when <paramref name="tristate"/> is true, otherwise ascending again.</item>
    /// <item>Plain click on any other column, including a secondary level: it becomes the only level, ascending.</item>
    /// <item>Additive click (the modifier key ImGui uses for multi-sort: Shift in Dear ImGui's own documentation, not confirmed in game) on a column not present: it is appended ascending; when there are already
    /// <see cref="MaxLevels"/> levels it replaces the last one.</item>
    /// <item>Additive click on a column that is present: that level cycles in place. Ascending becomes descending.
    /// Descending removes the level when other levels remain or <paramref name="tristate"/> is true; when it is the only
    /// level and tristate is false it becomes ascending again, so a non-tristate table never ends up unsorted.</item>
    /// </list>
    /// </summary>
    public TableSortLevels Click(int column, bool additive, bool tristate)
    {
        var at = IndexOf(column);
        if (!additive)
        {
            if (at != 0)
            {
                return Single(new TableSortChoice(column, false));
            }

            if (!levels[0].Descending)
            {
                return Single(new TableSortChoice(column, true));
            }

            return tristate ? Empty : Single(new TableSortChoice(column, false));
        }

        if (at < 0)
        {
            var list = new List<TableSortChoice>(levels);
            if (list.Count >= MaxLevels)
            {
                list.RemoveAt(list.Count - 1);
            }

            list.Add(new TableSortChoice(column, false));
            return new TableSortLevels(list.ToArray());
        }

        var copy = (TableSortChoice[])levels.Clone();
        if (!copy[at].Descending)
        {
            copy[at] = new TableSortChoice(column, true);
            return new TableSortLevels(copy);
        }

        if (tristate || levels.Length > 1)
        {
            return Without(at);
        }

        copy[at] = new TableSortChoice(column, false);
        return new TableSortLevels(copy);
    }

    /// <summary>
    /// Sets one level ("Sort by" is 0, "Then by" n is n) and removes the same column from every other level, closing
    /// the gap it leaves. The level may be 0 to <see cref="Count"/> (the last appends) and under <see cref="MaxLevels"/>.
    /// An out-of-range level or a negative column changes nothing.
    /// </summary>
    public TableSortLevels With(int level, TableSortChoice choice)
    {
        if (level < 0 || level > levels.Length || level >= MaxLevels || choice.Column < 0)
        {
            return this;
        }

        var list = new List<TableSortChoice>(levels);
        if (level == list.Count)
        {
            list.Add(choice);
        }
        else
        {
            list[level] = choice;
        }

        var result = new List<TableSortChoice>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            if (i == level || list[i].Column != choice.Column)
            {
                result.Add(list[i]);
            }
        }

        return new TableSortLevels(result.ToArray());
    }

    /// <summary>Removes one level; an index that does not exist changes nothing.</summary>
    public TableSortLevels Without(int level)
    {
        if (level < 0 || level >= levels.Length)
        {
            return this;
        }

        var list = new List<TableSortChoice>(levels);
        list.RemoveAt(level);
        return list.Count == 0 ? Empty : new TableSortLevels(list.ToArray());
    }

    /// <summary>The levels as short text for settings, such as "2:desc,0:asc"; unsorted is the empty string.</summary>
    public string ToText() => string.Join(",", levels.Select(l => l.ToText()));

    /// <summary>
    /// Reads text made by <see cref="ToText"/>. Blank text is unsorted (true). Anything else must be fully valid: a bad
    /// entry, a column out of range, a repeated column or more than <see cref="MaxLevels"/> entries gives false and
    /// <see cref="Empty"/>. Never throws.
    /// </summary>
    public static bool TryParse(string? text, int columnCount, out TableSortLevels parsed)
    {
        parsed = Empty;
        if (text is null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var parts = text.Split(',');
        if (parts.Length > MaxLevels)
        {
            return false;
        }

        var list = new List<TableSortChoice>();
        foreach (var part in parts)
        {
            if (!TableSortChoice.TryParse(part, columnCount, out var choice) || list.Exists(k => k.Column == choice.Column))
            {
                return false;
            }

            list.Add(choice);
        }

        parsed = new TableSortLevels(list.ToArray());
        return true;
    }

    /// <inheritdoc />
    public bool Equals(TableSortLevels? other) => other is not null && levels.AsSpan().SequenceEqual(other.levels);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as TableSortLevels);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var level in levels)
        {
            hash.Add(level);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString() => ToText();

    private int IndexOf(int column) => Array.FindIndex(levels, l => l.Column == column);

    private static TableSortLevels Single(TableSortChoice choice) => new(new[] { choice });
}
