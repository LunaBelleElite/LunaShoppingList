using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// The columns of the list browser's two tables (goals and plain items) as data: the titles, what each column sorts on, which
/// column ignores a header click, the widths, and the row id. The ImGui drawing itself cannot be tested here.
/// </summary>
public class CustomListTableTests
{
    private static readonly Dictionary<uint, string> Names = new() { [1] = "Cobalt Ore", [2] = "apple", [3] = "Zinc", [4] = "Birch Log" };

    private static IReadOnlyList<TableColumn<CustomListItem>> Cols() =>
        CustomListTable.Columns(id => Names[id], qtyWidth: 120f, actionsWidth: 64f);

    private static List<CustomListItem> Rows(params (uint item, int qty)[] rows) =>
        rows.Select(r => new CustomListItem { ItemId = r.item, Quantity = r.qty }).ToList();

    private static List<uint> Ids(IEnumerable<CustomListItem> rows) => rows.Select(r => r.ItemId).ToList();

    [Fact]
    public void Titles_are_item_qty_and_a_hidden_actions_title()
    {
        var cols = Cols();
        Assert.Equal(["Item", "Qty", "##actions"], cols.Select(c => c.Title).ToArray());
        Assert.Equal("##actions", CustomListTable.ActionsTitle);
        Assert.Equal(2, CustomListTable.ActionsColumn);
    }

    [Fact]
    public void Only_the_buttons_column_ignores_a_header_click()
    {
        Assert.Equal([2], CustomListTable.NotSortable.ToArray());
    }

    [Fact]
    public void Item_stretches_and_the_other_two_are_fixed_pixel_widths()
    {
        var cols = Cols();
        Assert.False(cols[0].FixedWidth);
        Assert.Equal(1f, cols[0].ColumnWidth);
        Assert.True(cols[1].FixedWidth);
        Assert.Equal(120f, cols[1].ColumnWidth);
        Assert.True(cols[2].FixedWidth);
        Assert.Equal(64f, cols[2].ColumnWidth);
    }

    [Fact]
    public void Unsorted_levels_keep_the_stored_order()
    {
        var rows = Rows((3, 5), (1, 9), (2, 1));
        Assert.Equal([3u, 1u, 2u], Ids(TableSortLevels.Empty.Order(rows, Cols())));
    }

    [Fact]
    public void Item_column_sorts_by_name_ignoring_case_and_not_by_id()
    {
        var rows = Rows((1, 1), (2, 1), (3, 1), (4, 1));
        var asc = TableSortLevels.FromLegacy(new TableSortChoice(0, false)).Order(rows, Cols());
        Assert.Equal([2u, 4u, 1u, 3u], Ids(asc));
        var desc = TableSortLevels.FromLegacy(new TableSortChoice(0, true)).Order(rows, Cols());
        Assert.Equal([3u, 1u, 4u, 2u], Ids(desc));
    }

    [Fact]
    public void Qty_column_sorts_by_number_so_9_comes_before_10()
    {
        var rows = Rows((1, 10), (2, 9), (3, 100));
        var asc = TableSortLevels.FromLegacy(new TableSortChoice(1, false)).Order(rows, Cols());
        Assert.Equal([2u, 1u, 3u], Ids(asc));
    }

    [Fact]
    public void Two_levels_sort_by_qty_then_by_name()
    {
        var rows = Rows((3, 5), (1, 5), (2, 1), (4, 5));
        var levels = TableSortLevels.From([new TableSortChoice(1, false), new TableSortChoice(0, false)], 3);
        Assert.Equal([2u, 4u, 1u, 3u], Ids(levels.Order(rows, Cols())));
    }

    [Fact]
    public void Row_id_is_the_item_id_never_the_position()
    {
        Assert.Equal(1234, CustomListTable.RowId(new CustomListItem { ItemId = 1234, Quantity = 1 }));
        Assert.Equal(1234, CustomListTable.RowId(new CustomListItem { ItemId = 1234, Quantity = 99 }));
        Assert.NotEqual(CustomListTable.RowId(new CustomListItem { ItemId = 5 }), CustomListTable.RowId(new CustomListItem { ItemId = 6 }));
    }

    [Fact]
    public void The_table_options_accept_the_columns_and_the_not_sortable_list()
    {
        // The library checks these when a table is made; the same check, run here, catches a bad index early.
        var mask = TableNotSortable.Mask(CustomListTable.NotSortable, Cols().Count);
        Assert.Equal([false, false, true], mask);
    }
}
