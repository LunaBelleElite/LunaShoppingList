using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core;

/// <summary>The pure decisions behind the list window's ingredients table: its id, its sort keys and when it must be sorted again.</summary>
public static class IngredientTable
{
    /// <summary>Buy, Item, Qty, On you, Retainers, House, Vendor.</summary>
    public const int BuyColumn = 0, ItemColumn = 1, QuantityColumn = 2, OnYouColumn = 3, RetainersColumn = 4, HouseColumn = 5, VendorColumn = 6;

    /// <summary>The number of columns.</summary>
    public const int ColumnCount = 7;

    /// <summary>How long a sort by a count column is kept before it is made again, in milliseconds.</summary>
    public const long CountRefreshMs = 1000;

    /// <summary>The table id. It carries the column count and the wanted Vendor width, so a changed layout starts the table over.</summary>
    public static string TableId(int wantedWidth) => $"##ingredients{ColumnCount}c{wantedWidth}";

    /// <summary>The Buy sort key: ticked rows first when ascending.</summary>
    public static IComparable BuyKey(bool included) => included ? 0 : 1;

    /// <summary>A count column's sort key: an unknown count ('-') sorts lowest.</summary>
    public static IComparable CountKey(long? total) => total ?? long.MinValue;

    /// <summary>
    /// True when the sorted order may be out of date although the rows did not change: a count column is a sort level and
    /// a second has passed, or the Vendor column is a sort level and the vendor index became ready (or not) since the last frame.
    /// </summary>
    public static bool NeedsResort(TableSortLevels levels, long nowMs, long lastSortMs, bool vendorsReady, bool lastVendorsReady)
    {
        foreach (var level in levels.Levels)
        {
            if (level.Column is OnYouColumn or RetainersColumn or HouseColumn && nowMs - lastSortMs >= CountRefreshMs)
                return true;
            if (level.Column == VendorColumn && vendorsReady != lastVendorsReady)
                return true;
        }

        return false;
    }
}

/// <summary>The Vendor column's sort keys: a rank per item, taken from <see cref="ItemSourceOrder"/>, kept until the rows or the vendor state change.</summary>
public sealed class VendorRanks
{
    /// <summary>
    /// The rank of an item: 0 for the best vendor, higher for later ones, equal for ties, and the highest for items with no vendor
    /// (so they come last ascending and first descending, as the Vendor column always sorted). While the vendor index is not ready
    /// every item ties. An item not in the rows gets <see cref="int.MaxValue"/>.
    /// </summary>
    public int Rank(IReadOnlyList<Requirement> rows, bool ready, Func<uint, IReadOnlyList<ItemSource>> sourcesFor, uint itemId)
    {
        if (!ReferenceEquals(rows, builtFor) || ready != builtReady)
        {
            ranks = Build(rows, ready, sourcesFor);
            builtFor = rows;
            builtReady = ready;
        }

        return ranks.TryGetValue(itemId, out var rank) ? rank : int.MaxValue;
    }

    private IReadOnlyList<Requirement>? builtFor;
    private bool builtReady;
    private Dictionary<uint, int> ranks = new();

    private static Dictionary<uint, int> Build(IReadOnlyList<Requirement> rows, bool ready, Func<uint, IReadOnlyList<ItemSource>> sourcesFor)
    {
        // A repeated id keeps its first sources instead of throwing on the draw thread.
        var sources = new Dictionary<uint, IReadOnlyList<ItemSource>>();
        foreach (var r in rows)
        {
            if (!sources.ContainsKey(r.ItemId))
                sources[r.ItemId] = ready ? sourcesFor(r.ItemId) : [];
        }

        var ordered = sources.OrderBy(p => p.Value, Comparer<IReadOnlyList<ItemSource>>.Create(ItemSourceOrder.Compare)).ToList();
        var result = new Dictionary<uint, int>();
        var rank = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (i > 0 && ItemSourceOrder.Compare(ordered[i - 1].Value, ordered[i].Value) != 0)
                rank++;
            result[ordered[i].Key] = rank;
        }

        return result;
    }
}
