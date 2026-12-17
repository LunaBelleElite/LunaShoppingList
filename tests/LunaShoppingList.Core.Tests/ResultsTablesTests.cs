using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// The pure parts behind the results window's two sortable tables: the offers columns and their keys, the "Show top" cut on the
/// natural order, the route columns, one row list and one table per key, and which events make a new list (a re-sort). The ImGui
/// drawing itself cannot be tested here.
/// </summary>
public class ResultsTablesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static OfferTableRow Offer(int index, string world, int units = 1, int price = 1, long cost = 1, DateTimeOffset? reviewed = null, uint worldId = 1)
        => new(index, worldId, world, units, price, cost, reviewed ?? T0);

    private static IReadOnlyList<TableColumn<OfferTableRow>> OfferCols(Func<OfferTableRow, int>? qty = null)
        => OfferTable.Columns(qty ?? (_ => 0), 70f, 80f, 90f, 40f, 150f);

    private static RouteTableRow Line(uint item, int qty = 1, long cost = 1, int min = 1, RouteSummary? s = null)
        => new(s ?? Summary(), 5, new RouteLine(item, qty, cost, min, min, T0));

    private static RouteSummary Summary() => new(Array.Empty<WorldRoute>(), 0, Array.Empty<ShortfallItem>());

    // ---- offers columns ----

    [Fact]
    public void Offer_columns_have_the_six_titles_in_order()
        => Assert.Equal(["World", "For sale", "Unit price", "Cost", "Age", "Buy here"], OfferCols().Select(c => c.Title).ToArray());

    [Fact]
    public void Offer_column_count_constant_matches()
        => Assert.Equal(OfferTable.ColumnCount, OfferCols().Count);

    [Fact]
    public void Offer_keys_sort_on_the_right_field_for_each_column()
    {
        var cols = OfferCols(r => r.Index * 10);
        var row = Offer(3, "Alpha", units: 7, price: 11, cost: 13);
        Assert.Equal("Alpha", cols[0].Key(row));
        Assert.Equal(7, cols[1].Key(row));
        Assert.Equal(11, cols[2].Key(row));
        Assert.Equal(13L, cols[3].Key(row));
        Assert.Equal(30, cols[5].Key(row));
    }

    [Fact]
    public void Offer_columns_other_than_world_are_fixed_width_and_world_stretches()
    {
        var cols = OfferCols();
        Assert.False(cols[0].FixedWidth);
        Assert.Equal([70f, 80f, 90f, 40f, 150f], cols.Skip(1).Select(c => c.ColumnWidth).ToArray());
        Assert.All(cols.Skip(1), c => Assert.True(c.FixedWidth && c.NoResize));
    }

    [Fact]
    public void Only_the_age_header_has_a_tooltip()
    {
        var cols = OfferCols();
        Assert.Equal(OfferTable.AgeTip, cols[4].Tooltip);
        Assert.All(cols.Where((_, i) => i != 4), c => Assert.Null(c.Tooltip));
    }

    [Fact]
    public void Age_ascending_puts_the_most_recently_reviewed_first()
    {
        var cols = OfferCols();
        var rows = new[] { Offer(0, "Old", reviewed: T0.AddHours(-5)), Offer(1, "New", reviewed: T0), Offer(2, "Mid", reviewed: T0.AddHours(-1)) };
        var sorted = TableSortLevels.FromLegacy(new TableSortChoice(4, false)).Order(rows, cols);
        Assert.Equal(["New", "Mid", "Old"], sorted.Select(r => r.WorldName).ToArray());
    }

    [Fact]
    public void Age_key_uses_the_instant_not_the_clock_offset()
        => Assert.Equal(OfferTable.AgeKey(T0), OfferTable.AgeKey(T0.ToOffset(TimeSpan.FromHours(9))));

    [Fact]
    public void Buy_here_key_reads_the_quantity_function_at_sort_time()
    {
        var qty = new Dictionary<int, int> { [0] = 5, [1] = 0, [2] = 9 };
        var cols = OfferCols(r => qty[r.Index]);
        var rows = new[] { Offer(0, "a"), Offer(1, "b"), Offer(2, "c") };
        var sorted = TableSortLevels.FromLegacy(new TableSortChoice(5, true)).Order(rows, cols);
        Assert.Equal([2, 0, 1], sorted.Select(r => r.Index).ToArray());
    }

    [Fact]
    public void Offer_row_id_is_the_world_id_not_the_position()
        => Assert.Equal(77, OfferTable.RowId(Offer(4, "x", worldId: 77)));

    // ---- the natural cut ----

    [Fact]
    public void Cut_keeps_the_first_top_positions_in_natural_order()
        => Assert.Equal([0, 1, 2], OfferRowCut.Indices(10, 3, false, _ => false));

    [Fact]
    public void Cut_with_show_all_keeps_every_position()
        => Assert.Equal(Enumerable.Range(0, 10).ToArray(), OfferRowCut.Indices(10, 3, true, _ => false));

    [Fact]
    public void Cut_adds_pinned_positions_beyond_top_and_keeps_them_in_natural_order()
        => Assert.Equal([0, 1, 2, 6, 9], OfferRowCut.Indices(10, 3, false, i => i == 9 || i == 6));

    [Fact]
    public void Cut_asks_about_every_position_so_pins_are_recorded_even_when_shown_all()
    {
        var asked = new List<int>();
        OfferRowCut.Indices(5, 2, false, i => { asked.Add(i); return false; });
        OfferRowCut.Indices(3, 2, true, i => { asked.Add(i + 100); return false; });
        Assert.Equal([0, 1, 2, 3, 4, 100, 101, 102], asked);
    }

    [Fact]
    public void Cut_applies_before_sorting_so_unsorted_is_the_natural_first_top_and_a_sort_orders_only_the_cut_rows()
    {
        var all = Enumerable.Range(0, 6).Select(i => Offer(i, $"w{5 - i}", cost: i)).ToList();
        var kept = OfferRowCut.Indices(6, 3, false, _ => false).Select(i => all[i]).ToList();
        Assert.Equal([0, 1, 2], kept.Select(r => r.Index).ToArray());
        var byWorld = TableSortLevels.FromLegacy(new TableSortChoice(0, false)).Order(kept, OfferCols());
        // w3 (index 2) w4 (index 1) w5 (index 0): the cheap rows of the sorted full list (w0..w2) are not pulled in.
        Assert.Equal([2, 1, 0], byWorld.Select(r => r.Index).ToArray());
    }

    // ---- route columns ----

    [Fact]
    public void Route_columns_have_the_four_titles_and_item_stretches()
    {
        var cols = RouteTable.Columns(id => "n" + id, 30f, 40f, 50f);
        Assert.Equal(["Item", "Qty", "Price", "Cost"], cols.Select(c => c.Title).ToArray());
        Assert.False(cols[0].FixedWidth);
        Assert.Equal([30f, 40f, 50f], cols.Skip(1).Select(c => c.ColumnWidth).ToArray());
        Assert.All(cols.Skip(1), c => Assert.True(c.FixedWidth));
        Assert.Equal(RouteTable.ColumnCount, cols.Count);
    }

    [Fact]
    public void Route_keys_sort_on_the_item_name_quantity_lowest_price_and_cost()
    {
        var cols = RouteTable.Columns(id => "name" + id, 1f, 1f, 1f);
        var row = new RouteTableRow(Summary(), 5, new RouteLine(9, 4, 800, 20, 30, T0));
        Assert.Equal("name9", cols[0].Key(row));
        Assert.Equal(4, cols[1].Key(row));
        Assert.Equal(20, cols[2].Key(row));
        Assert.Equal(800L, cols[3].Key(row));
    }

    [Fact]
    public void Route_item_column_sorts_by_name_not_by_item_id()
    {
        var names = new Dictionary<uint, string> { [1] = "Zinc", [2] = "apple", [3] = "Birch" };
        var cols = RouteTable.Columns(id => names[id], 1f, 1f, 1f);
        var rows = new[] { Line(1), Line(2), Line(3) };
        var sorted = TableSortLevels.FromLegacy(new TableSortChoice(0, false)).Order(rows, cols);
        Assert.Equal<uint>([2, 3, 1], sorted.Select(r => r.Line.ItemId).ToArray());
    }

    [Fact]
    public void Route_row_id_is_the_item_id_and_table_id_carries_the_world_and_widths()
    {
        Assert.Equal(42, RouteTable.RowId(Line(42)));
        Assert.Equal("##route7_30_41_52", RouteTable.TableId(7, 30.9f, 41.2f, 52f));
        Assert.Equal("30_41_52", RouteTable.WidthSignature(30.9f, 41.2f, 52f));
    }

    // ---- the row list cache ----

    private static RowListCache<uint, int> Cache() => new();

    [Fact]
    public void Same_version_and_positions_return_the_same_list_without_building()
    {
        var cache = Cache();
        var version = new object();
        var builds = 0;
        IReadOnlyList<int> Build(IReadOnlyList<int> ix) { builds++; return ix.ToList(); }
        var a = cache.Get(1, version, [0, 1, 2], Build);
        var b = cache.Get(1, version, [0, 1, 2], Build);
        Assert.Same(a, b);
        Assert.Equal(1, builds);
    }

    [Fact]
    public void A_different_version_object_builds_a_new_list()
    {
        var cache = Cache();
        var a = cache.Get(1, new object(), [0, 1], ix => ix.ToList());
        var b = cache.Get(1, new object(), [0, 1], ix => ix.ToList());
        Assert.NotSame(a, b);
    }

    [Fact]
    public void A_changed_set_of_positions_builds_a_new_list()
    {
        var cache = Cache();
        var v = new object();
        var a = cache.Get(1, v, [0, 1], ix => ix.ToList());
        var b = cache.Get(1, v, [0, 1, 7], ix => ix.ToList());
        Assert.NotSame(a, b);
        Assert.Equal([0, 1, 7], b);
    }

    [Fact]
    public void The_same_positions_in_a_different_order_build_a_new_list()
    {
        var cache = Cache();
        var v = new object();
        var a = cache.Get(1, v, [0, 1], ix => ix.ToList());
        var b = cache.Get(1, v, [1, 0], ix => ix.ToList());
        Assert.NotSame(a, b);
    }

    [Fact]
    public void Each_key_keeps_its_own_list_and_one_key_changing_leaves_the_other()
    {
        var cache = Cache();
        var v = new object();
        var a1 = cache.Get(1, v, [0], ix => ix.ToList());
        var b1 = cache.Get(2, v, [0], ix => ix.ToList());
        Assert.NotSame(a1, b1);
        cache.Get(1, new object(), [0], ix => ix.ToList());
        Assert.Same(b1, cache.Get(2, v, [0], ix => ix.ToList()));
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void Clear_forgets_every_list()
    {
        var cache = Cache();
        var v = new object();
        var a = cache.Get(1, v, [0], ix => ix.ToList());
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.NotSame(a, cache.Get(1, v, [0], ix => ix.ToList()));
    }

    // ---- the table registry ----

    private sealed class FakeTable(TableSortLevels? carried) { public TableSortLevels? Carried { get; } = carried; }

    [Fact]
    public void The_registry_makes_one_table_per_key_and_reuses_it()
    {
        var reg = new TableRegistry<uint, FakeTable>();
        var made = 0;
        var a = reg.Get(7, "s", prev => { made++; return new FakeTable(null); });
        var again = reg.Get(7, "s", prev => { made++; return new FakeTable(null); });
        var other = reg.Get(8, "s", prev => { made++; return new FakeTable(null); });
        Assert.Same(a, again);
        Assert.NotSame(a, other);
        Assert.Equal(2, made);
        Assert.Equal(2, reg.Count);
    }

    [Fact]
    public void A_new_signature_makes_the_table_again_and_hands_over_the_previous_one()
    {
        var reg = new TableRegistry<uint, FakeTable>();
        var first = reg.Get(7, "30_41_52", prev => new FakeTable(null));
        FakeTable? seen = null;
        var second = reg.Get(7, "31_41_52", prev => { seen = prev; return new FakeTable(null); });
        Assert.NotSame(first, second);
        Assert.Same(first, seen);
        Assert.Same(second, reg.Get(7, "31_41_52", prev => new FakeTable(null)));
    }

    [Fact]
    public void The_first_make_for_a_key_gets_no_previous_table()
    {
        var reg = new TableRegistry<uint, FakeTable>();
        var gotPrevious = true;
        reg.Get(1, "s", prev => { gotPrevious = prev != null; return new FakeTable(null); });
        Assert.False(gotPrevious);
    }

    [Fact]
    public void TryGet_and_All_list_what_was_made_and_Clear_empties_it()
    {
        var reg = new TableRegistry<uint, FakeTable>();
        Assert.False(reg.TryGet(1, out _));
        var t = reg.Get(1, "s", _ => new FakeTable(null));
        Assert.True(reg.TryGet(1, out var found));
        Assert.Same(t, found);
        Assert.Equal([1u], reg.All.Select(p => p.Key).ToArray());
        reg.Clear();
        Assert.False(reg.TryGet(1, out _));
        Assert.Empty(reg.All);
    }
}
