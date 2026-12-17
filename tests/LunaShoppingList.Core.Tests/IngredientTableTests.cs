using LunaPluginsLibrary.Tables;
using LunaShoppingList.Core;
using Xunit;

namespace LunaShoppingList.Core.Tests;

public class IngredientTableTests
{
    private static ItemSource Gil(long cost) => new(ItemSourceKind.GilVendor, "gil", 1, cost, "Npc", "Zone", 0, 0);
    private static ItemSource Cur(string currency, long cost) => new(ItemSourceKind.CurrencyVendor, currency, 100, cost, "Npc", "Zone", 0, 0);

    private static TableSortLevels Sorted(params int[] columns)
        => TableSortLevels.From(columns.Select(c => new TableSortChoice(c, false)), IngredientTable.ColumnCount);

    // ---- layout ----

    [Fact]
    public void The_table_id_carries_the_column_count_and_the_wanted_width()
        => Assert.Equal("##ingredients7c240", IngredientTable.TableId(240));

    [Fact]
    public void A_different_wanted_width_gives_a_different_id()
        => Assert.NotEqual(IngredientTable.TableId(240), IngredientTable.TableId(241));

    [Fact]
    public void The_column_order_is_the_old_one()
        => Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6 }, new[]
        {
            IngredientTable.BuyColumn, IngredientTable.ItemColumn, IngredientTable.QuantityColumn, IngredientTable.OnYouColumn,
            IngredientTable.RetainersColumn, IngredientTable.HouseColumn, IngredientTable.VendorColumn,
        });

    // ---- keys ----

    [Fact]
    public void A_ticked_row_has_the_lower_buy_key()
    {
        Assert.Equal(0, IngredientTable.BuyKey(true));
        Assert.Equal(1, IngredientTable.BuyKey(false));
    }

    [Fact]
    public void A_known_count_is_its_own_key()
        => Assert.Equal(42L, IngredientTable.CountKey(42));

    [Fact]
    public void An_unknown_count_sorts_below_a_known_zero()
    {
        Assert.Equal(long.MinValue, IngredientTable.CountKey(null));
        Assert.True(IngredientTable.CountKey(null).CompareTo(IngredientTable.CountKey(0)) < 0);
    }

    // ---- when to sort again ----

    [Theory]
    [InlineData(3, 1000, true)]
    [InlineData(4, 1000, true)]
    [InlineData(5, 1000, true)]
    [InlineData(3, 999, false)]
    [InlineData(1, 5000, false)]
    [InlineData(2, 5000, false)]
    [InlineData(0, 5000, false)]
    public void A_count_column_sorts_again_after_a_second(int column, long elapsedMs, bool expected)
        => Assert.Equal(expected, IngredientTable.NeedsResort(Sorted(column), 10_000 + elapsedMs, 10_000, true, true));

    [Fact]
    public void A_count_column_as_a_second_level_also_counts()
        => Assert.True(IngredientTable.NeedsResort(Sorted(1, 4), 12_000, 10_000, true, true));

    [Fact]
    public void No_sort_never_sorts_again()
        => Assert.False(IngredientTable.NeedsResort(TableSortLevels.Empty, 99_000, 0, true, false));

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void The_vendor_column_sorts_again_when_the_vendor_index_changes_state(bool ready, bool lastReady, bool expected)
        => Assert.Equal(expected, IngredientTable.NeedsResort(Sorted(6), 10_100, 10_000, ready, lastReady));

    [Fact]
    public void The_vendor_state_does_not_matter_when_vendor_is_not_a_sort_level()
        => Assert.False(IngredientTable.NeedsResort(Sorted(1), 10_100, 10_000, true, false));

    // ---- vendor ranks ----

    private static (List<Requirement> Rows, Dictionary<uint, IReadOnlyList<ItemSource>> Sources) Rows(params (uint Id, ItemSource[] Sources)[] items)
        => (items.Select(i => new Requirement(i.Id, 1)).ToList(), items.ToDictionary(i => i.Id, i => (IReadOnlyList<ItemSource>)i.Sources));

    [Fact]
    public void Vendors_rank_gil_before_currency_and_cheap_before_dear_with_no_vendor_last()
    {
        var (rows, src) = Rows((1, [Cur("Gem", 1)]), (2, []), (3, [Gil(900)]), (4, [Gil(100)]));
        var ranks = new VendorRanks();
        int R(uint id) => ranks.Rank(rows, true, i => src[i], id);
        Assert.True(R(4) < R(3));
        Assert.True(R(3) < R(1));
        Assert.True(R(1) < R(2));
    }

    [Fact]
    public void Equal_vendors_share_a_rank()
    {
        var (rows, src) = Rows((1, [Gil(100)]), (2, [Gil(100)]), (3, [Gil(200)]));
        var ranks = new VendorRanks();
        Assert.Equal(ranks.Rank(rows, true, i => src[i], 1), ranks.Rank(rows, true, i => src[i], 2));
        Assert.True(ranks.Rank(rows, true, i => src[i], 2) < ranks.Rank(rows, true, i => src[i], 3));
    }

    [Fact]
    public void Two_rows_with_no_vendor_share_the_last_rank()
    {
        var (rows, src) = Rows((1, []), (2, [Gil(5)]), (3, []));
        var ranks = new VendorRanks();
        Assert.Equal(ranks.Rank(rows, true, i => src[i], 1), ranks.Rank(rows, true, i => src[i], 3));
        Assert.True(ranks.Rank(rows, true, i => src[i], 2) < ranks.Rank(rows, true, i => src[i], 1));
    }

    [Fact]
    public void While_the_vendor_index_is_not_ready_every_row_ties()
    {
        var (rows, src) = Rows((1, [Gil(5)]), (2, []), (3, [Cur("Gem", 9)]));
        var ranks = new VendorRanks();
        var all = new uint[] { 1, 2, 3 }.Select(id => ranks.Rank(rows, false, i => src[i], id)).Distinct().ToList();
        Assert.Single(all);
    }

    [Fact]
    public void An_item_that_is_not_in_the_rows_gets_the_largest_rank()
    {
        var (rows, src) = Rows((1, [Gil(5)]));
        Assert.Equal(int.MaxValue, new VendorRanks().Rank(rows, true, i => src[i], 99));
    }

    [Fact]
    public void A_repeated_item_id_does_not_throw_and_keeps_its_first_sources()
    {
        var rows = new List<Requirement> { new(1, 1), new(2, 1), new(1, 5) };
        var asked = 0;
        var ranks = new VendorRanks();
        // The first answer for item 1 is dear and any later one is cheap: first wins means item 1 stays behind item 2.
        IReadOnlyList<ItemSource> For(uint id) => id == 2 ? [Gil(100)] : ++asked == 1 ? [Gil(900)] : [Gil(50)];
        Assert.True(ranks.Rank(rows, true, For, 2) < ranks.Rank(rows, true, For, 1));
    }

    [Fact]
    public void The_ranks_are_kept_for_the_same_rows_and_state()
    {
        var (rows, src) = Rows((1, [Gil(5)]), (2, [Gil(9)]));
        var calls = 0;
        var ranks = new VendorRanks();
        IReadOnlyList<ItemSource> For(uint id) { calls++; return src[id]; }
        ranks.Rank(rows, true, For, 1);
        ranks.Rank(rows, true, For, 2);
        ranks.Rank(rows, true, For, 1);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void The_ranks_are_made_again_for_a_new_rows_list()
    {
        var (rows, src) = Rows((1, [Gil(5)]), (2, [Gil(9)]));
        var calls = 0;
        var ranks = new VendorRanks();
        IReadOnlyList<ItemSource> For(uint id) { calls++; return src[id]; }
        ranks.Rank(rows, true, For, 1);
        ranks.Rank(rows.ToList(), true, For, 1);
        Assert.Equal(4, calls);
    }

    [Fact]
    public void The_ranks_are_made_again_when_the_vendor_index_becomes_ready()
    {
        var (rows, src) = Rows((1, [Gil(900)]), (2, [Gil(100)]));
        var ranks = new VendorRanks();
        Assert.Equal(ranks.Rank(rows, false, i => src[i], 1), ranks.Rank(rows, false, i => src[i], 2));
        Assert.True(ranks.Rank(rows, true, i => src[i], 2) < ranks.Rank(rows, true, i => src[i], 1));
    }
}
