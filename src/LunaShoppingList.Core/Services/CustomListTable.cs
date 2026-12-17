using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core;

/// <summary>
/// The columns of the two tables in the list browser (goals and plain items), as data the window hands to the library's
/// sortable table. The third column holds the Remove buttons: it keeps no visible title and never sorts.
/// </summary>
public static class CustomListTable
{
    /// <summary>The column that holds the Remove buttons.</summary>
    public const int ActionsColumn = 2;

    /// <summary>The header title of the buttons column: ImGui hides everything after the two hashes, so no text shows.</summary>
    public const string ActionsTitle = "##actions";

    /// <summary>The columns that ignore a header click.</summary>
    public static IReadOnlyList<int> NotSortable { get; } = [ActionsColumn];

    /// <summary>Item (stretch weight 1), Qty (fixed pixel width) and the buttons column (fixed pixel width).</summary>
    public static IReadOnlyList<TableColumn<CustomListItem>> Columns(Func<uint, string> name, float qtyWidth, float actionsWidth)
    {
        return new List<TableColumn<CustomListItem>>
        {
            new("Item", r => name(r.ItemId), columnWidth: 1f),
            new("Qty", r => r.Quantity, columnWidth: qtyWidth, fixedWidth: true),
            new(ActionsTitle, _ => null, columnWidth: actionsWidth, fixedWidth: true),
        };
    }

    /// <summary>The ImGui id of a row: the item id, never its position.</summary>
    public static int RowId(CustomListItem row) => (int)row.ItemId;
}
