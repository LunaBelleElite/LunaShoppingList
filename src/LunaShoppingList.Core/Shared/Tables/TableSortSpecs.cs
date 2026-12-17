// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Turns the sort specs ImGui reports into <see cref="TableSortLevels"/>, so the translation is testable without ImGui.</summary>
public static class TableSortSpecs
{
    /// <summary>
    /// The levels for specs given most significant first as (column user id, descending). A user id that is not a column is
    /// dropped, so is a column already seen (the first wins), and only the first <see cref="TableSortLevels.MaxLevels"/> valid
    /// ones are kept. No specs, or none valid, gives <see cref="TableSortLevels.Empty"/>.
    /// </summary>
    public static TableSortLevels Translate(IEnumerable<(int UserId, bool Descending)> specs, int columnCount) =>
        TableSortLevels.From(specs.Select(s => new TableSortChoice(s.UserId, s.Descending)), columnCount);

    /// <summary>
    /// Like <see cref="Translate(IEnumerable{ValueTuple{int, bool}}, int)"/>, and a spec naming a column that does not sort
    /// (see <see cref="TableNotSortable"/>) is dropped before the levels are counted.
    /// </summary>
    public static TableSortLevels Translate(IEnumerable<(int UserId, bool Descending)> specs, int columnCount, bool[] notSortable) =>
        Translate(specs.Where(s => s.UserId < 0 || s.UserId >= notSortable.Length || !notSortable[s.UserId]), columnCount);
}
