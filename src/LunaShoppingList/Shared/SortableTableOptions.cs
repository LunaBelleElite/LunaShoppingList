// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Numerics;
using Dalamud.Bindings.ImGui;
using LunaPluginsLibrary.Tables;

namespace LunaPluginsLibrary.Ui;

/// <summary>
/// Optional settings for a <see cref="SortableTable{T}"/>. Every property is optional and the default of each reproduces the
/// 0.4.0.0 table exactly, so a plugin that does not pass options sees no change.
/// </summary>
/// <typeparam name="T">The row type.</typeparam>
public sealed class SortableTableOptions<T>
{
    /// <summary>
    /// Replaces the library's default table flags (Resizable, RowBg, Borders, SizingStretchProp) when set. The Sortable flag is
    /// always added and cannot be removed. The Hideable flag is added on top when the plugin asks for hiding another way: a
    /// column has NoHide, <see cref="HiddenChanged"/> is set, or a column is hidden.
    /// </summary>
    public ImGuiTableFlags? TableFlags { get; init; }

    /// <summary>The outer size given to BeginTable; zero (the default) lets ImGui choose.</summary>
    public Vector2 OuterSize { get; init; }

    /// <summary>Rows kept in view when the table scrolls; the header row counts as one. Default 0 (none).</summary>
    public int FreezeRows { get; init; }

    /// <summary>Columns kept in view when the table scrolls sideways. Default 0 (none).</summary>
    public int FreezeColumns { get; init; }

    /// <summary>
    /// True to show a header's full title first in its hover text when the title does not fit its column (ImGui itself draws the
    /// title cut with "..." and keeps room for the sort arrow). Default false: the hover text is only the column's tooltip.
    /// </summary>
    public bool CutHeaderText { get; init; }

    /// <summary>
    /// Replaces <see cref="TableSort.Order"/> when a plugin keeps its own cached sort and the sort has exactly one level (more levels, or none, use the built-in order unless <see cref="OrderLevels"/> is set). It is called under the same rules as the
    /// built-in sort: only when the rows list is a different object, its count changed, the choice changed, or Invalidate was called.
    /// </summary>
    public Func<IReadOnlyList<T>, TableSortChoice, IReadOnlyList<T>>? Order { get; init; }

    /// <summary>Called with the new hidden flags (one per column) when the player's hiding in the header menu changes them. Never on the first frame, never for SetColumnHidden.</summary>
    public Action<IReadOnlyList<bool>>? HiddenChanged { get; init; }

    /// <summary>Called with a column's index to push styles for its header; the returned scope is disposed right after that header. A hook that throws is ignored from then on.</summary>
    public Func<int, IDisposable?>? PushHeaderStyle { get; init; }

    /// <summary>
    /// True to let the player sort by several columns (hold the modifier key ImGui uses for multi-sort when clicking a header to add a level: Shift in Dear ImGui's own documentation, not confirmed in game; at most <see cref="TableSortLevels.MaxLevels"/>).
    /// Adds ImGuiTableFlags.SortMulti and reads every sort spec ImGui reports. Default false: one level, as in 0.4.1.0.
    /// </summary>
    public bool MultiLevel { get; init; }

    /// <summary>
    /// True to let the table be unsorted, in natural row order: adds ImGuiTableFlags.SortTristate (a third click clears the
    /// sort) and puts DefaultSort on no column unless the start levels are not empty. Default false: a sort is always forced.
    /// </summary>
    public bool AllowUnsorted { get; init; }

    /// <summary>
    /// The levels to start with, validated against the column count. When null the constructor's start choice is used (0.4.1.0 rules).
    /// Empty levels start unsorted only when <see cref="AllowUnsorted"/> is true; otherwise the default start sort is used.
    /// </summary>
    public TableSortLevels? StartLevels { get; init; }

    /// <summary>
    /// Called with the new levels when the user clicks a header (including to unsorted). Never on the first frame and never for
    /// SetLevels or SetChoice. The single-choice callback still fires only when the primary choice changed and there is one.
    /// </summary>
    public Action<TableSortLevels>? ChangedLevels { get; init; }

    /// <summary>
    /// Replaces the built-in ordering whenever it is set, for any levels (including none, which is natural order); wins over
    /// <see cref="Order"/>. Called under the same re-order rules as <see cref="Order"/>, plus when the levels changed.
    /// </summary>
    public Func<IReadOnlyList<T>, TableSortLevels, IReadOnlyList<T>>? OrderLevels { get; init; }

    /// <summary>
    /// Gives the outer size every frame, before BeginTable; when set it wins over <see cref="OuterSize"/>. A NaN, infinite or
    /// negative component is made 0 (ImGui chooses) and never throws. A provider that throws is ignored from then on and
    /// <see cref="OuterSize"/> is used. Default null: <see cref="OuterSize"/> only.
    /// </summary>
    public Func<Vector2>? OuterSizeProvider { get; init; }

    /// <summary>
    /// Draws footer rows inside the table, after the last sorted row (also when there are no rows): start each with
    /// ImGui.TableNextRow() and move between cells with TableNextColumn(). Not sorted, not counted. ImGui has no sticky footer:
    /// the footer sits after the last row and scrolls with the rows. If it throws, the table is still ended and the exception goes on to the caller.
    /// </summary>
    public Action? DrawFooter { get; init; }

    /// <summary>
    /// Columns that are shown but do not sort: clicking their header does nothing and they never appear in the sort levels
    /// (a start, <c>SetChoice</c> or <c>SetLevels</c> naming one is dropped; the default start sort is the first column that
    /// sorts). The columns are checked when the table is made: an index out of range, a repeat, or every column named throws.
    /// Default null: every column sorts.
    /// </summary>
    public IReadOnlyList<int>? NotSortableColumns { get; init; }

    /// <summary>
    /// The UI scale, read every frame, that fixed pixel column widths are multiplied by (<c>TableColumn.FixedWidth</c> with a width above 0).
    /// NaN, infinite and zero or negative values count as 1. When it changes at run time the widths of fixed columns the player has
    /// not dragged and that have no <c>SetColumnWidth</c> are applied again. <c>SetColumnWidth</c> pixels are absolute and never scaled. Default null: scale 1.
    /// </summary>
    public Func<float>? WidthScale { get; init; }

    /// <summary>
    /// The most rows shown, counted after sorting (the first N in the sorted order); 0 (the default) shows every row. A negative
    /// number throws when the table is made. <c>TotalRows</c> and <c>ShownRows</c> on the table give the counts from the last Draw.
    /// </summary>
    public int RowLimit { get; init; }

    /// <summary>
    /// Gives each row a stable ImGui id: when set, each row's cells are drawn between PushID(id) and PopID (popped even if the row
    /// throws), so a right-click menu, a focused input or a checkbox stays with its row when a re-sort moves it. Ids should be unique
    /// per row. Default null: no id is pushed.
    /// </summary>
    public Func<T, int>? RowId { get; init; }
}
