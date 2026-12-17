using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core;

/// <summary>
/// One row of an item's offers table in the results window: the numbers each column sorts on, plus <see cref="Index"/>, the row's
/// natural position in the item's worlds. The window looks the shown text up by that index, so a sorted row never mixes up.
/// </summary>
public sealed record OfferTableRow(int Index, uint WorldId, string WorldName, int Units, int Price, long Cost, DateTimeOffset Reviewed);

/// <summary>The columns of an item's offers table (World, For sale, Unit price, Cost, Age, Buy here) as data for the library's sortable table.</summary>
public static class OfferTable
{
    /// <summary>How many columns the offers table has.</summary>
    public const int ColumnCount = 6;
    /// <summary>The Age header tooltip.</summary>
    public const string AgeTip = "Marked stale when the oldest listing used is over 24 hours old.";

    /// <summary>Age sorts so that ascending is the most recently reviewed first, as the old table did.</summary>
    public static long AgeKey(DateTimeOffset reviewed) => -reviewed.UtcTicks;

    /// <summary>World stretches. The others are fixed pixel widths. The Buy here key reads the quantity chosen right now through <paramref name="quantity"/>.</summary>
    public static IReadOnlyList<TableColumn<OfferTableRow>> Columns(Func<OfferTableRow, int> quantity, float unitsWidth, float priceWidth, float costWidth, float ageWidth, float buyWidth)
    {
        return new List<TableColumn<OfferTableRow>>
        {
            new("World", r => r.WorldName),
            new("For sale", r => r.Units, columnWidth: unitsWidth, fixedWidth: true, noResize: true),
            new("Unit price", r => r.Price, columnWidth: priceWidth, fixedWidth: true, noResize: true),
            new("Cost", r => r.Cost, columnWidth: costWidth, fixedWidth: true, noResize: true),
            new("Age", r => AgeKey(r.Reviewed), AgeTip, columnWidth: ageWidth, fixedWidth: true, noResize: true),
            new("Buy here", r => quantity(r), columnWidth: buyWidth, fixedWidth: true, noResize: true),
        };
    }

    /// <summary>The ImGui id of a row: the world id, never its position.</summary>
    public static int RowId(OfferTableRow row) => (int)row.WorldId;
}

/// <summary>One line of a world's route table. <see cref="Summary"/> is the route it came from, so a stale row is recognisable.</summary>
public sealed record RouteTableRow(RouteSummary Summary, uint WorldId, RouteLine Line);

/// <summary>The columns of a world's route table (Item, Qty, Price, Cost) as data for the library's sortable table.</summary>
public static class RouteTable
{
    /// <summary>How many columns the route table has.</summary>
    public const int ColumnCount = 4;

    /// <summary>Item stretches. The others are fixed pixel widths. Price sorts on the lowest unit price, as the old table did.</summary>
    public static IReadOnlyList<TableColumn<RouteTableRow>> Columns(Func<uint, string> name, float qtyWidth, float priceWidth, float costWidth)
    {
        return new List<TableColumn<RouteTableRow>>
        {
            new("Item", r => name(r.Line.ItemId)),
            new("Qty", r => r.Line.Quantity, columnWidth: qtyWidth, fixedWidth: true),
            new("Price", r => r.Line.MinUnitPrice, columnWidth: priceWidth, fixedWidth: true),
            new("Cost", r => r.Line.Cost, columnWidth: costWidth, fixedWidth: true),
        };
    }

    /// <summary>The ImGui id of a row: the item id, never its position.</summary>
    public static int RowId(RouteTableRow row) => (int)row.Line.ItemId;

    /// <summary>The id of a world's table. The widths are part of it, so a table whose data needs other widths starts over.</summary>
    public static string TableId(uint worldId, float qtyWidth, float priceWidth, float costWidth)
        => $"##route{worldId}_{(int)qtyWidth}_{(int)priceWidth}_{(int)costWidth}";

    /// <summary>The widths part of a world's table: when it changes the table is made again.</summary>
    public static string WidthSignature(float qtyWidth, float priceWidth, float costWidth)
        => $"{(int)qtyWidth}_{(int)priceWidth}_{(int)costWidth}";
}

/// <summary>The "Show top N" cut of an item's offers, made on the natural order before any sorting.</summary>
public static class OfferRowCut
{
    /// <summary>
    /// The natural positions to show, ascending. With <paramref name="showAll"/> every position. Otherwise the first
    /// <paramref name="top"/> positions plus any position <paramref name="isPinned"/> says is pinned (it holds a quantity).
    /// </summary>
    public static IReadOnlyList<int> Indices(int count, int top, bool showAll, Func<int, bool> isPinned)
    {
        var kept = new List<int>();
        for (var i = 0; i < count; i++)
        {
            // isPinned runs for every position, also those already kept: the caller records a pin as a side effect.
            var pinned = isPinned(i);
            if (showAll || i < top || pinned)
                kept.Add(i);
        }
        return kept;
    }
}

/// <summary>
/// Holds one row list per key and hands back the same list object until its inputs change, because the library's table re-sorts
/// when it is given a different list. Rows are rebuilt when the version object is a different instance or the chosen natural
/// positions differ.
/// </summary>
public sealed class RowListCache<TKey, TRow> where TKey : notnull
{
    private sealed record Entry(object Version, int[] Indices, IReadOnlyList<TRow> Rows);

    private readonly Dictionary<TKey, Entry> entries = new();

    /// <summary>How many keys hold a list.</summary>
    public int Count => entries.Count;

    /// <summary>The rows for the key: the same list object while the version and positions are unchanged, else built again.</summary>
    public IReadOnlyList<TRow> Get(TKey key, object version, IReadOnlyList<int> indices, Func<IReadOnlyList<int>, IReadOnlyList<TRow>> build)
    {
        if (entries.TryGetValue(key, out var e) && ReferenceEquals(e.Version, version) && e.Indices.AsSpan().SequenceEqual(indices.ToArray()))
            return e.Rows;
        var rows = build(indices);
        entries[key] = new Entry(version, indices.ToArray(), rows);
        return rows;
    }

    /// <summary>Forgets every list.</summary>
    public void Clear() => entries.Clear();
}

/// <summary>One table per key (an item or a world), made once and reused. A changed signature makes the table again.</summary>
public sealed class TableRegistry<TKey, TTable> where TKey : notnull where TTable : class
{
    private sealed record Entry(string Signature, TTable Table);

    private readonly Dictionary<TKey, Entry> entries = new();

    /// <summary>How many tables were made.</summary>
    public int Count => entries.Count;

    /// <summary>The table for the key. <paramref name="make"/> is called with the previous table (null when there is none) only when there is no entry or its signature differs.</summary>
    public TTable Get(TKey key, string signature, Func<TTable?, TTable> make)
    {
        entries.TryGetValue(key, out var e);
        if (e != null && e.Signature == signature)
            return e.Table;
        var table = make(e?.Table);
        entries[key] = new Entry(signature, table);
        return table;
    }

    /// <summary>The table for a key when one was made.</summary>
    public bool TryGet(TKey key, out TTable table)
    {
        if (entries.TryGetValue(key, out var e))
        {
            table = e.Table;
            return true;
        }
        table = null!;
        return false;
    }

    /// <summary>Every key with its table.</summary>
    public IEnumerable<KeyValuePair<TKey, TTable>> All => entries.Select(p => new KeyValuePair<TKey, TTable>(p.Key, p.Value.Table));

    /// <summary>Forgets every table.</summary>
    public void Clear() => entries.Clear();
}
