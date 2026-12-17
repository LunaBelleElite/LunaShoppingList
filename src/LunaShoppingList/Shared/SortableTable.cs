// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
using System.Collections.ObjectModel;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using LunaPluginsLibrary.Tables;

namespace LunaPluginsLibrary.Ui;

/// <summary>
/// A table whose every column header is sortable. The columns come from <see cref="TableColumn{T}"/>, which has no way to
/// opt out of sorting, and this class always sets the sortable flag and gives each column its index as the user id.
/// The rows are re-sorted only when the choice changes, the rows list is a different object, or its count changes
/// (or <see cref="Invalidate"/> was called).
/// </summary>
/// <typeparam name="T">The row type.</typeparam>
public sealed class SortableTable<T>
{
    // The library's own table flags, used unless SortableTableOptions.TableFlags replaces them. Sortable is added again below.
    private const ImGuiTableFlags DefaultFlags = ImGuiTableFlags.Sortable | ImGuiTableFlags.Resizable | ImGuiTableFlags.RowBg
        | ImGuiTableFlags.Borders | ImGuiTableFlags.SizingStretchProp;

    // ImGui can move its own sort for a frame or two after columns are hidden or shown; a spec seen then is not a click.
    private const int SettleFrames = 2;

    private readonly string id;
    private readonly IReadOnlyList<TableColumn<T>> columns;
    private readonly Action<TableSortChoice>? changed;
    private readonly SortableTableOptions<T> options;
    private readonly SafeHeaderStyle headerStyle;
    private readonly bool[] noHide;
    private readonly bool anyNoHide;
    private readonly float?[] widthOverride;
    private readonly bool[] widthDirty;
    private readonly bool[] notSortable;
    private readonly SafeProvider<Vector2> outerSize;
    private readonly SafeProvider<float> scaleProvider;
    private readonly bool[] resized;
    private float lastScale = 1f;
    private bool scaleSeen;
    private TableSortLevels levels;
    private bool specsSeen;
    private IReadOnlyList<T>? lastRows;
    private int lastCount = -1;
    private TableSortLevels lastLevels = TableSortLevels.Empty;
    private bool invalidated;
    private IReadOnlyList<T> ordered = Array.Empty<T>();
    private bool pendingArrow;
    private bool[] hidden;
    private ReadOnlyCollection<bool> hiddenView;
    private bool pushHidden;
    private bool hiddenSeen;
    private int settle;

    /// <summary>Makes a table.</summary>
    /// <param name="id">The ImGui id of the table; must be unique in its window.</param>
    /// <param name="columns">The columns, in the order they are drawn.</param>
    /// <param name="start">The sort to start with; column 0 ascending when null or out of range.</param>
    /// <param name="changed">Called when the user clicks a header, so a plugin can save the choice. Not called for the start or for <see cref="SetChoice"/>.</param>
    /// <param name="options">Optional settings; null gives the 0.4.0.0 table.</param>
    public SortableTable(string id, IReadOnlyList<TableColumn<T>> columns, TableSortChoice? start = null, Action<TableSortChoice>? changed = null, SortableTableOptions<T>? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(columns);
        this.id = id;
        this.columns = columns;
        this.changed = changed;
        this.options = options ?? new SortableTableOptions<T>();
        TableOptionCheck.Freeze(this.options.FreezeRows, this.options.FreezeColumns);
        TableRowLimit.Check(this.options.RowLimit);
        TableOptionCheck.OuterSize(this.options.OuterSize.X, this.options.OuterSize.Y);
        headerStyle = new SafeHeaderStyle(this.options.PushHeaderStyle);
        outerSize = new SafeProvider<Vector2>(this.options.OuterSizeProvider);
        scaleProvider = new SafeProvider<float>(this.options.WidthScale);
        notSortable = TableNotSortable.Mask(this.options.NotSortableColumns, columns.Count);
        resized = new bool[columns.Count];
        levels = StartLevelsFor(start, columns.Count);
        pendingArrow = this.options.MultiLevel && levels.Count > 1;
        noHide = columns.Select(c => c.NoHide).ToArray();
        anyNoHide = noHide.Any(n => n);
        widthOverride = new float?[columns.Count];
        widthDirty = new bool[columns.Count];
        hidden = new bool[columns.Count];
        hiddenView = Array.AsReadOnly(hidden);
    }

    /// <summary>
    /// The primary (most significant) sort level. When the table is unsorted (only with AllowUnsorted) this is the 0.4.1.0 default,
    /// column 0 ascending, which is not a sort: read <see cref="Levels"/> to tell.
    /// </summary>
    public TableSortChoice Choice => levels.Primary ?? default;

    /// <summary>All the sort levels the table is showing now, most significant first; empty when unsorted (natural order).</summary>
    public TableSortLevels Levels => levels;

    /// <summary>The rows as last drawn, in the order shown; empty before the first Draw.</summary>
    public IReadOnlyList<T> Ordered => ordered;

    /// <summary>How many rows the last Draw had to show, before <c>RowLimit</c>; 0 before the first Draw.</summary>
    public int TotalRows { get; private set; }

    /// <summary>How many rows the last Draw showed (<c>RowLimit</c> applied, footer rows not counted); 0 before the first Draw. For text like "first N of M".</summary>
    public int ShownRows { get; private set; }

    /// <summary>The index of the first column that is not hidden, or -1 when every column is hidden. A plugin puts a SpanAllColumns Selectable in that column.</summary>
    public int FirstVisibleColumn => HiddenColumns.FirstVisible(hidden);

    /// <summary>One flag per column: true when the column is hidden. Follows SetColumnHidden at once and the player's header menu after each Draw.</summary>
    public IReadOnlyList<bool> Hidden => hiddenView;

    /// <summary>Forces the rows to be ordered again on the next Draw, for edits made in place or counts that change without the list changing.</summary>
    public void Invalidate() => invalidated = true;

    /// <summary>
    /// Sets the sort from code. The choice is validated like <see cref="TableSortChoice.From"/> (a column out of range leaves it
    /// as it is), the rows re-order on the next Draw, and the header arrow moves then too. The table does not call <c>changed</c>
    /// for this, and the spec ImGui reports because of the arrow move is not taken as a click.
    /// </summary>
    public void SetChoice(TableSortChoice next)
    {
        if (next.Column < 0 || next.Column >= columns.Count || notSortable[next.Column])
        {
            return;
        }

        SetLevels(TableSortLevels.FromLegacy(next));
    }

    /// <summary>
    /// Sets all the sort levels from code. Columns that are not in the table, repeats and levels past the maximum are dropped; a
    /// single-level table keeps only the first level; empty levels are ignored unless AllowUnsorted. The rows re-order on the next
    /// Draw and every header arrow moves then too (columns no longer sorted lose theirs). The table does not call <c>changed</c>
    /// or <c>ChangedLevels</c> for this, and the specs ImGui reports because of the arrow moves are not taken as a click.
    /// </summary>
    public void SetLevels(TableSortLevels next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var kept = TableNotSortable.Drop(TableSortLevels.From(next.Levels.Take(options.MultiLevel ? TableSortLevels.MaxLevels : 1), columns.Count), notSortable);
        if (kept.Count == 0 && !options.AllowUnsorted)
        {
            return;
        }

        levels = kept;
        pendingArrow = true;
    }

    /// <summary>Hides or shows a column; applied during the next Draw. A column with NoHide stays shown. Safe to call between frames.</summary>
    public void SetColumnHidden(int column, bool hide)
    {
        var next = HiddenColumns.Apply(hidden, noHide, column, hide);
        if (!HiddenColumns.Differs(hidden, next))
        {
            return;
        }

        SetHidden(next);
        pushHidden = true;
    }

    /// <summary>True when the column is hidden.</summary>
    public bool IsColumnHidden(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, hidden.Length);
        return hidden[column];
    }

    /// <summary>
    /// Asks for a column's width in pixels, applied once on the next Draw (applying it every frame would fight the player
    /// dragging the edge). A fixed column is never made narrower than the width the plugin gave it.
    /// </summary>
    public void SetColumnWidth(int column, float pixels)
    {
        CheckColumn(column);
        ColumnWidths.Check(pixels);
        widthOverride[column] = pixels;
        widthDirty[column] = true;
    }

    /// <summary>Drops a width asked for with <see cref="SetColumnWidth"/>; a fixed column goes back to the width the plugin gave it, a stretch column keeps what it has.</summary>
    public void ClearColumnWidth(int column)
    {
        CheckColumn(column);
        widthOverride[column] = null;
        widthDirty[column] = true;
    }

    /// <summary>Draws the table: the sortable header row, then drawRow for each row in the chosen order.</summary>
    /// <param name="rows">The rows to show.</param>
    /// <param name="drawRow">Draws one row's cells; the table has already started the row.</param>
    /// <param name="extra">Table flags added to the table's own.</param>
    public void Draw(IReadOnlyList<T> rows, Action<T> drawRow, ImGuiTableFlags extra = ImGuiTableFlags.None)
    {
        if (columns.Count == 0)
        {
            return;
        }

        var tableFlags = (options.TableFlags ?? DefaultFlags) | ImGuiTableFlags.Sortable | extra;

        // Hideable only gives the player the header menu for hiding. The library's default flags do not have it, so a plain
        // table is unchanged; it is added when the plugin's flags ask for it, a column has NoHide, a callback wants to hear
        // about hiding, or a column is hidden.
        if (HiddenColumns.WantsHideable((tableFlags & ImGuiTableFlags.Hideable) != 0, anyNoHide, options.HiddenChanged is not null, hidden.Any(h => h)))
        {
            tableFlags |= ImGuiTableFlags.Hideable;
        }

        if (options.MultiLevel)
        {
            tableFlags |= ImGuiTableFlags.SortMulti;
        }

        if (options.AllowUnsorted)
        {
            tableFlags |= ImGuiTableFlags.SortTristate;
        }

        // The outer size and the scale are read before BeginTable, every frame. A provider that throws is ignored from then on.
        var outer = outerSize.TryGet(out var given) ? TableOuterSize.Sanitise(given) : options.OuterSize;
        var scale = scaleProvider.TryGet(out var asked) ? ColumnScale.Sanitise(asked) : 1f;

        if (!ImGui.BeginTable(id, columns.Count, tableFlags, outer))
        {
            return;
        }

        try
        {
            for (var i = 0; i < columns.Count; i++)
            {
                ImGui.TableSetupColumn(columns[i].Title, ColumnFlags(i), InitWidth(i, scale), (uint)i);
            }

            if (options.FreezeRows > 0 || options.FreezeColumns > 0)
            {
                ImGui.TableSetupScrollFreeze(options.FreezeColumns, options.FreezeRows);
            }

            NoteResize();
            ApplyWidths(scale);
            var ours = ApplyArrow() || settle > 0;
            DrawHeaderRow();
            NoteResize();
            var dropped = SyncHidden();
            ReadSortSpecs(ours || dropped);
            if (settle > 0)
            {
                settle--;
            }

            Refresh(rows);
            TotalRows = ordered.Count;
            ShownRows = TableRowLimit.Shown(TotalRows, options.RowLimit);
            for (var r = 0; r < ShownRows; r++)
            {
                ImGui.TableNextRow();
                DrawOneRow(ordered[r], drawRow);
            }

            // Footer rows: after every sorted row, also when there are none. Not sorted and not counted. An exception from it
            // still reaches the finally below, so the table is always ended.
            options.DrawFooter?.Invoke();
        }
        finally
        {
            ImGui.EndTable();
        }
    }

    // 0.4.1.0 start rules, plus StartLevels. A start that leaves nothing sorted is forced to the default (column 0 ascending)
    // unless unsorted is allowed; with unsorted allowed and no start given at all the table starts unsorted.
    private TableSortLevels StartLevelsFor(TableSortChoice? start, int columnCount)
    {
        // The default start is the first column that sorts (column 0 ascending when every column does). A start that names a
        // column that does not sort is dropped like one out of range: the constructor does not throw for a saved sort.
        var fallback = new TableSortChoice(Math.Max(0, TableNotSortable.FirstSortable(notSortable)), false);
        if (options.StartLevels is { } given)
        {
            var kept = TableNotSortable.Drop(TableSortLevels.From(given.Levels.Take(options.MultiLevel ? TableSortLevels.MaxLevels : 1), columnCount), notSortable);
            return kept.Count > 0 || options.AllowUnsorted ? kept : TableSortLevels.FromLegacy(fallback);
        }

        var one = start is { } s ? TableSortChoice.From(s.Column, s.Descending, columnCount, fallback) : fallback;
        if (one.Column >= 0 && one.Column < notSortable.Length && notSortable[one.Column])
        {
            one = fallback;
        }

        return options.AllowUnsorted && start is null ? TableSortLevels.Empty : TableSortLevels.FromLegacy(one);
    }

    private void CheckColumn(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, columns.Count);
    }

    private void SetHidden(bool[] next)
    {
        hidden = next;
        hiddenView = Array.AsReadOnly(next);
    }

    private ImGuiTableColumnFlags ColumnFlags(int index)
    {
        var column = columns[index];
        var flags = ImGuiTableColumnFlags.None;
        if (column.NoHide)
        {
            flags |= ImGuiTableColumnFlags.NoHide;
        }

        if (column.FixedWidth)
        {
            flags |= ImGuiTableColumnFlags.WidthFixed;
        }

        if (column.NoResize)
        {
            flags |= ImGuiTableColumnFlags.NoResize;
        }

        // A column named in NotSortableColumns never sorts: ImGui reports no spec for it and a click does nothing.
        if (notSortable[index])
        {
            flags |= ImGuiTableColumnFlags.NoSort;
        }

        // What the first click does. On the column that starts the sort the start direction rules (see TableColumnRules), so the
        // start sort is the one the 0.5.0.0 table had; on any other column it is what the column asked for.
        var startLevel = levels.Primary;
        var isStart = startLevel is { } at && index == at.Column;
        if (TableColumnRules.PreferSortDescending(column.PreferDescending, isStart, startLevel is { Descending: true }))
        {
            flags |= ImGuiTableColumnFlags.PreferSortDescending;
        }

        // With nothing sorted (only when unsorted is allowed) no column gets DefaultSort, so ImGui starts with no sort.
        if (levels.Primary is not { } primary || index != primary.Column)
        {
            return flags;
        }

        return primary.Descending
            ? flags | ImGuiTableColumnFlags.DefaultSort | ImGuiTableColumnFlags.PreferSortDescending
            : flags | ImGuiTableColumnFlags.DefaultSort;
    }

    // The width ImGui is given when it first sets a column up: a fixed pixel width follows the UI scale, a stretch weight does not.
    private float InitWidth(int index, float scale) =>
        columns[index].FixedWidth ? ColumnScale.Scaled(columns[index].ColumnWidth, scale) : columns[index].ColumnWidth;

    // Reads which column ImGui says the player is resizing; a column dragged by hand is left alone when the scale changes.
    private void NoteResize()
    {
        var table = ImGuiP.GetCurrentTable();
        if (table.IsNull)
        {
            return;
        }

        foreach (var raw in new int[] { table.ResizedColumn, table.LastResizedColumn })
        {
            var at = ColumnScale.ResizedIndex(raw, columns.Count);
            if (at >= 0)
            {
                resized[at] = true;
            }
        }
    }

    // Before the first row, while ImGui still lets the layout change: sets a width asked for since the last Draw, and when the UI
    // scale changed, applies it again to the fixed columns the player has not dragged and that have no SetColumnWidth.
    private void ApplyWidths(float scale)
    {
        var scaleChanged = scaleSeen && ColumnScale.Changed(lastScale, scale);
        scaleSeen = true;
        lastScale = scale;
        for (var i = 0; i < columns.Count; i++)
        {
            var column = columns[i];
            if (!widthDirty[i])
            {
                if (scaleChanged && ColumnScale.ShouldReapply(column.FixedWidth, column.ColumnWidth, widthOverride[i] is not null, resized[i]))
                {
                    ImGuiP.TableSetColumnWidth(i, ColumnScale.Scaled(column.ColumnWidth, scale));
                }

                continue;
            }

            widthDirty[i] = false;
            float? width = widthOverride[i] is { } asked
                ? ColumnWidths.Effective(ColumnScale.Scaled(column.ColumnWidth, scale), column.FixedWidth, asked)
                : (column.FixedWidth && column.ColumnWidth > 0f ? ColumnScale.Scaled(column.ColumnWidth, scale) : null);
            if (width is > 0f)
            {
                ImGuiP.TableSetColumnWidth(i, width.Value);
            }
        }
    }

    // Moves the header arrow to the choice set from code. True when it did, so the spec ImGui reports for it is not read as a click.
    // A hidden column has no arrow to move, so the move waits until it is shown.
    private bool ApplyArrow()
    {
        // Also waits while a hide or show from code (pushHidden) has not been sent to ImGui yet: until SyncHidden enables the column
        // the arrow would be set on a column ImGui still has disabled, and ImGui drops that sort. SyncHidden runs later in the same
        // frame, so the move is applied on the next one.
        if (!TableArrowTiming.CanApply(pendingArrow, pushHidden, levels.Primary is { } first && hidden[first.Column]))
        {
            return false;
        }

        pendingArrow = false;
        if (levels.Count == 0)
        {
            // Needs the tristate table flag, which AllowUnsorted adds; SetLevels never lets levels be empty without it.
            for (var c = 0; c < columns.Count; c++)
            {
                ImGuiP.TableSetColumnSortDirection(c, ImGuiSortDirection.None, true);
            }

            return true;
        }

        // The first call without append clears every other column's sort; the rest are appended in level order. A hidden
        // secondary column has no arrow to move (ImGui drops the sort of a disabled column), so it is skipped.
        for (var i = 0; i < levels.Count; i++)
        {
            if (i > 0 && hidden[levels[i].Column])
            {
                continue;
            }

            ImGuiP.TableSetColumnSortDirection(levels[i].Column, levels[i].Descending ? ImGuiSortDirection.Descending : ImGuiSortDirection.Ascending, i > 0);
        }

        return true;
    }

    // Draws the header row cell by cell, exactly as TableHeadersRow does, so each header can carry a tooltip.
    private void DrawHeaderRow()
    {
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < columns.Count; i++)
        {
            // As TableHeadersRow does: a hidden or clipped column is skipped, with no header and no tooltip (Tip.Last would
            // otherwise show the previous item's). Before any push, so nothing is left unpopped.
            if (!ImGui.TableSetColumnIndex(i))
            {
                continue;
            }

            ImGui.PushID(i);
            var style = headerStyle.Push(i);
            var cut = false;
            try
            {
                if (options.CutHeaderText)
                {
                    cut = HeaderIsCut(columns[i].Title, notSortable[i]);
                }

                ImGui.TableHeader(columns[i].Title);
            }
            finally
            {
                headerStyle.Pop(style);
                ImGui.PopID();
            }

            Tip.Last(options.CutHeaderText ? TableHeaderText.Tooltip(columns[i].Title, columns[i].Tooltip, cut) : columns[i].Tooltip);
        }
    }

    // ImGui keeps room for the sort arrow beside every sortable header (not one that cannot sort) and cuts a title that does not fit with "...".
    private static bool HeaderIsCut(string title, bool notSortable)
    {
        var style = ImGui.GetStyle();
        var titleWidth = ImGui.CalcTextSize(title).X;
        var arrow = TableHeaderText.SortArrowWidth(ImGui.GetFontSize(), style.FramePadding.X, notSortable);
        var visibleRight = ImGui.GetWindowPos().X + ImGui.GetWindowSize().X;
        return TableHeaderText.IsCut(titleWidth, arrow, ImGui.GetContentRegionAvail().X + style.CellPadding.X, ImGui.GetCursorScreenPos().X + titleWidth, visibleRight);
    }

    // One row. With RowId set the row's cells live under that id, so ImGui state (an open menu, a focused input, a checkbox)
    // stays with the row when a re-sort moves it; the id is popped in a finally so an exception cannot unbalance the id stack.
    private void DrawOneRow(T row, Action<T> drawRow)
    {
        if (options.RowId is not { } rowId)
        {
            drawRow(row);
            return;
        }

        ImGui.PushID(rowId(row));
        try
        {
            drawRow(row);
        }
        finally
        {
            ImGui.PopID();
        }
    }

    // After the header row. A change pushed from code is sent to ImGui; otherwise what ImGui shows is read back, which is how the
    // player's choices in its header menu are noticed.
    private bool SyncHidden()
    {
        if (pushHidden)
        {
            for (var i = 0; i < columns.Count; i++)
            {
                ImGui.TableSetColumnEnabled(i, !hidden[i]);
            }

            pushHidden = false;
            settle = SettleFrames;
            return DropHiddenSort(false);
        }

        var enabled = new bool[columns.Count];
        for (var i = 0; i < enabled.Length; i++)
        {
            enabled[i] = (ImGui.TableGetColumnFlags(i) & ImGuiTableColumnFlags.IsEnabled) != 0;
        }

        var next = HiddenColumns.FromEnabled(enabled, noHide);
        if (!hiddenSeen)
        {
            // The first reading is what ImGui kept from before; it is the start, not a change.
            hiddenSeen = true;
            SetHidden(next);
            return DropHiddenSort(false);
        }

        if (!HiddenColumns.Differs(hidden, next))
        {
            return false;
        }

        SetHidden(next);
        settle = SettleFrames;
        options.HiddenChanged?.Invoke(hiddenView);
        return DropHiddenSort(true);
    }

    // ImGui drops the sort of a column that is hidden. The table does the same to its own levels, so Levels and Choice match the
    // arrows and the rows are not left sorted by a column nobody can see. A table that must stay sorted moves to the first shown
    // column that sorts. The arrows are moved on the next Draw. A change the player made also goes to the callbacks; one made by
    // code (SetColumnHidden) or found on the first frame does not, as with HiddenChanged. True when the levels changed.
    private bool DropHiddenSort(bool notify)
    {
        var next = TableHiddenSort.Resolve(levels, hidden, notSortable, options.AllowUnsorted);
        if (next.Equals(levels))
        {
            return false;
        }

        var previous = levels.Primary;
        levels = next;
        pendingArrow = true;
        if (notify)
        {
            if (levels.Primary is { } now && now != previous)
            {
                changed?.Invoke(now);
            }

            options.ChangedLevels?.Invoke(levels);
        }

        return true;
    }

    private void ReadSortSpecs(bool ours)
    {
        var specs = ImGui.TableGetSortSpecs();
        if (specs.IsNull || !specs.SpecsDirty)
        {
            return;
        }

        specs.SpecsDirty = false;

        // Without MultiLevel only the first spec is read, as in 0.4.1.0. Zero specs is "unsorted" only when that is allowed.
        var count = options.MultiLevel ? specs.SpecsCount : Math.Min(1, specs.SpecsCount);
        if (count <= 0 && !options.AllowUnsorted)
        {
            return;
        }

        var list = new List<(int UserId, bool Descending)>(Math.Max(count, 0));
        for (var i = 0; i < count; i++)
        {
            var spec = specs.Specs[i];
            list.Add(((int)spec.ColumnUserID, spec.SortDirection == ImGuiSortDirection.Descending));
        }

        var next = TableSortSpecs.Translate(list, columns.Count, notSortable);
        if (next.Count == 0 && count > 0 && !options.AllowUnsorted)
        {
            // Specs that name no column of ours: keep what we have, as 0.4.1.0 did.
            return;
        }

        var previous = levels.Primary;
        var firstFrame = !specsSeen;
        specsSeen = true;
        var verdict = TableSortSync.JudgeLevels(ours, firstFrame, next, levels);
        if (verdict == SortSpecVerdict.Ignore)
        {
            return;
        }

        levels = next;

        // The first report only repeats the starting sort, so it is not a click.
        if (verdict == SortSpecVerdict.Click)
        {
            if (levels.Primary is { } now && now != previous)
            {
                changed?.Invoke(now);
            }

            options.ChangedLevels?.Invoke(levels);
        }
    }

    private void Refresh(IReadOnlyList<T> rows)
    {
        if (!TableReorder.Needed(lastRows, lastCount, lastLevels, rows, levels, invalidated))
        {
            return;
        }

        if (options.OrderLevels is { } orderLevels)
        {
            ordered = orderLevels(rows, levels) ?? throw new InvalidOperationException("SortableTableOptions.OrderLevels returned null.");
        }
        else if (options.Order is { } order && levels.Count == 1)
        {
            ordered = order(rows, levels[0]) ?? throw new InvalidOperationException("SortableTableOptions.Order returned null.");
        }
        else
        {
            ordered = levels.Order(rows, columns);
        }

        lastRows = rows;
        lastCount = rows.Count;
        lastLevels = levels;
        invalidated = false;
    }
}
