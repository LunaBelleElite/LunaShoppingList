using LunaPluginsLibrary.Tables;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// Adversarial checks on the data behind the five library tables (goals/items, ingredients, offers, routes) and on the library
/// sort rules we rely on (stable ties in both directions, unsorted keeps the stored order, missing keys last). Written by the QA
/// pass lsl-tbl-qa, 2026-12-17. Each group names what breaking it makes go red.
/// </summary>
public class TableAdversarialTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static TableSortLevels Lv(params (int Column, bool Desc)[] levels)
        => TableSortLevels.From(levels.Select(l => new TableSortChoice(l.Column, l.Desc)), 16);

    private static ItemSource Gil(long cost) => new(ItemSourceKind.GilVendor, "gil", 1, cost, "Npc", "Zone", 0, 0);
    private static ItemSource Cur(string currency, long cost) => new(ItemSourceKind.CurrencyVendor, currency, 100, cost, "Npc", "Zone", 0, 0);

    // ================= goals and plain items =================

    private static readonly Dictionary<uint, string> Names = new() { [1] = "Cobalt Ore", [2] = "apple", [3] = "Apple", [4] = "Birch Log" };

    private static IReadOnlyList<TableColumn<CustomListItem>> CustomCols(Func<uint, string>? name = null)
        => CustomListTable.Columns(name ?? (id => Names.GetValueOrDefault(id, "n" + id)), 120f, 64f);

    private static List<CustomListItem> Items(params (uint Id, int Qty)[] rows)
        => rows.Select(r => new CustomListItem { ItemId = r.Id, Quantity = r.Qty }).ToList();

    private static uint[] Ids(IEnumerable<CustomListItem> rows) => rows.Select(r => r.ItemId).ToArray();

    [Fact]
    public void Custom_TiedQuantities_KeepStoredOrder_AscendingAndDescending()
    {
        var rows = Items((10, 5), (11, 5), (12, 5), (13, 2), (14, 5));
        Assert.Equal([13u, 10, 11, 12, 14], Ids(Lv((1, false)).Order(rows, CustomCols())));
        // Descending must NOT reverse the ties: a naive reverse of the ascending result would give 14,12,11,10,13.
        Assert.Equal([10u, 11, 12, 14, 13], Ids(Lv((1, true)).Order(rows, CustomCols())));
    }

    [Fact]
    public void Custom_NamesDifferingOnlyByCase_TieAndKeepStoredOrder_BothDirections()
    {
        // ids 2 ("apple") and 3 ("Apple") compare equal ignoring case.
        var rows = Items((3, 1), (2, 1), (4, 1), (1, 1));
        Assert.Equal([3u, 2, 4, 1], Ids(Lv((0, false)).Order(rows, CustomCols())));
        Assert.Equal([1u, 4, 3, 2], Ids(Lv((0, true)).Order(rows, CustomCols())));
    }

    [Fact]
    public void Custom_SortingDoesNotChangeTheInput_AndUnsortedGivesTheStoredOrderBack()
    {
        var rows = Items((4, 9), (1, 3), (3, 7), (2, 1));
        var before = Ids(rows);
        Lv((1, false)).Order(rows, CustomCols());
        Lv((0, true)).Order(rows, CustomCols());
        Assert.Equal(before, Ids(rows));
        var back = TableSortLevels.Empty.Order(rows, CustomCols());
        Assert.Equal(before, Ids(back));
        Assert.NotSame(rows, back);
    }

    [Fact]
    public void Custom_EmptyAndSingleRowLists_SortInEveryColumnAndDirection()
    {
        var none = new List<CustomListItem>();
        var one = Items((9, 4));
        for (var c = 0; c < 3; c++)
        foreach (var d in new[] { false, true })
        {
            Assert.Empty(Lv((c, d)).Order(none, CustomCols()));
            Assert.Equal([9u], Ids(Lv((c, d)).Order(one, CustomCols())));
        }
    }

    [Fact]
    public void Custom_SortingTheButtonsColumn_ChangesNothing_BothDirections()
    {
        // The window refuses the click, but a saved level on column 2 must still be harmless: every key is null (missing).
        var rows = Items((3, 1), (1, 9), (2, 5));
        Assert.Equal([3u, 1, 2], Ids(Lv((2, false)).Order(rows, CustomCols())));
        Assert.Equal([3u, 1, 2], Ids(Lv((2, true)).Order(rows, CustomCols())));
    }

    [Fact]
    public void Custom_ANameLookupThatReturnsNullOrThrows_SortsThoseRowsLast_BothDirections_WithoutThrowing()
    {
        string? Name(uint id) => id switch { 7 => null, 8 => throw new InvalidOperationException("sheet not ready"), _ => "n" + id };
        var cols = CustomListTable.Columns(id => Name(id)!, 1f, 1f);
        var rows = Items((7, 1), (8, 1), (2, 1), (1, 1));
        Assert.Equal([1u, 2, 7, 8], Ids(Lv((0, false)).Order(rows, cols)));
        Assert.Equal([2u, 1, 7, 8], Ids(Lv((0, true)).Order(rows, cols)));
    }

    [Fact]
    public void Custom_QuantityExtremes_AndNegatives_SortNumerically()
    {
        var rows = Items((1, int.MaxValue), (2, 0), (3, int.MinValue), (4, -1), (5, 10), (6, 9));
        Assert.Equal([3u, 4, 2, 6, 5, 1], Ids(Lv((1, false)).Order(rows, CustomCols())));
        Assert.Equal([1u, 5, 6, 2, 4, 3], Ids(Lv((1, true)).Order(rows, CustomCols())));
    }

    [Fact]
    public void Custom_TwoLevels_SecondLevelDirectionIsKeptInsideTies()
    {
        var rows = Items((1, 2), (2, 2), (4, 2), (3, 1));
        // qty ascending, then name DEscending inside the tie: apple(2) before Birch(4)? no: descending is Cobalt(1), Birch(4), apple(2).
        Assert.Equal([3u, 1, 4, 2], Ids(Lv((1, false), (0, true)).Order(rows, CustomCols())));
        // qty descending, then name ascending.
        Assert.Equal([2u, 4, 1, 3], Ids(Lv((1, true), (0, false)).Order(rows, CustomCols())));
    }

    [Fact]
    public void Custom_RowId_IsInjectiveForTheWholeUnsignedRange_AndNeverThrows()
    {
        var ids = new uint[] { 0, 1, 2, int.MaxValue, (uint)int.MaxValue + 1, (uint)int.MaxValue + 2, uint.MaxValue - 1, uint.MaxValue };
        var rowIds = ids.Select(i => CustomListTable.RowId(new CustomListItem { ItemId = i })).ToArray();
        Assert.Equal(ids.Length, rowIds.Distinct().Count());
    }

    // ================= ingredients =================

    private sealed record Ing(uint Id, bool Included, long? Count, uint Item = 0);

    private static IReadOnlyList<TableColumn<Ing>> IngCols() =>
    [
        new("Buy", r => IngredientTable.BuyKey(r.Included)),
        new("Count", r => IngredientTable.CountKey(r.Count)),
    ];

    private static uint[] IngIds(IEnumerable<Ing> rows) => rows.Select(r => r.Id).ToArray();

    [Fact]
    public void CountColumn_UnknownSortsBelowZero_Ascending_AndLastDescending_TiesStable()
    {
        var rows = new List<Ing> { new(1, true, 5), new(2, true, null), new(3, true, 0), new(4, true, null), new(5, true, 12), new(6, true, 0) };
        Assert.Equal([2u, 4, 3, 6, 1, 5], IngIds(Lv((1, false)).Order(rows, IngCols())));
        Assert.Equal([5u, 1, 3, 6, 2, 4], IngIds(Lv((1, true)).Order(rows, IngCols())));
    }

    [Fact]
    public void CountColumn_LargeAndNegativeCounts_StayOrderedAroundTheUnknown()
    {
        var rows = new List<Ing> { new(1, true, long.MaxValue), new(2, true, null), new(3, true, -5), new(4, true, 1_000_000) };
        Assert.Equal([2u, 3, 4, 1], IngIds(Lv((1, false)).Order(rows, IngCols())));
    }

    [Fact]
    public void BuyColumn_TickedFirstAscending_UntickedFirstDescending_StableInsideEachGroup()
    {
        var rows = new List<Ing> { new(1, false, 0), new(2, true, 0), new(3, false, 0), new(4, true, 0), new(5, true, 0) };
        Assert.Equal([2u, 4, 5, 1, 3], IngIds(Lv((0, false)).Order(rows, IngCols())));
        Assert.Equal([1u, 3, 2, 4, 5], IngIds(Lv((0, true)).Order(rows, IngCols())));
    }

    [Fact]
    public void Ingredients_BuyThenCount_TieBreakAndEmptyAndSingle()
    {
        var rows = new List<Ing> { new(1, true, 9), new(2, false, 1), new(3, true, 2), new(4, false, null) };
        Assert.Equal([3u, 1, 4, 2], IngIds(Lv((0, false), (1, false)).Order(rows, IngCols())));
        Assert.Empty(Lv((0, false), (1, true)).Order(new List<Ing>(), IngCols()));
        Assert.Equal([7u], IngIds(Lv((1, true)).Order([new Ing(7, true, null)], IngCols())));
    }

    // ---- when to sort again ----

    private static TableSortLevels IngLevels(params int[] columns)
        => TableSortLevels.From(columns.Select(c => new TableSortChoice(c, false)), IngredientTable.ColumnCount);

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void NeedsResort_ExactlyOneSecond_IsTrue_OneMillisecondLess_IsFalse(int column)
    {
        Assert.True(IngredientTable.NeedsResort(IngLevels(column), 5_000 + IngredientTable.CountRefreshMs, 5_000, true, true));
        Assert.False(IngredientTable.NeedsResort(IngLevels(column), 5_000 + IngredientTable.CountRefreshMs - 1, 5_000, true, true));
        Assert.Equal(1000, IngredientTable.CountRefreshMs);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(1000L)]
    [InlineData(1_000_000_000L)]
    public void NeedsResort_ClockGoingBackwards_NeverResorts_ForACountColumn(long back)
        => Assert.False(IngredientTable.NeedsResort(IngLevels(3, 4, 5), 10_000 - back, 10_000, true, true));

    [Fact]
    public void NeedsResort_ClockGoingBackwards_StillResortsWhenTheVendorIndexChanges()
        => Assert.True(IngredientTable.NeedsResort(IngLevels(6), 1, 10_000, true, false));

    [Fact]
    public void NeedsResort_ACountColumnAsTheFourthLevel_Counts()
    {
        var levels = IngLevels(0, 1, 2, 5);
        Assert.Equal(4, levels.Count);
        Assert.True(IngredientTable.NeedsResort(levels, 20_000, 10_000, true, true));
    }

    [Fact]
    public void NeedsResort_ARecentCountSort_DoesNotHideAVendorStateChange_AndTheOtherWayRound()
    {
        // A count level that is not yet due must not swallow the vendor change, and a vendor level with no change must not
        // suppress the count timer.
        Assert.True(IngredientTable.NeedsResort(IngLevels(3, 6), 10_100, 10_000, true, false));
        Assert.True(IngredientTable.NeedsResort(IngLevels(6, 3), 12_000, 10_000, true, true));
        Assert.False(IngredientTable.NeedsResort(IngLevels(6, 3), 10_100, 10_000, true, true));
    }

    [Fact]
    public void NeedsResort_BuyItemAndQtyColumns_NeverTriggerOnTimeOrVendorChange()
        => Assert.False(IngredientTable.NeedsResort(IngLevels(0, 1, 2), long.MaxValue / 2, 0, true, false));

    // ---- the vendor column through a real sort ----

    private static (List<Requirement> Rows, Func<uint, IReadOnlyList<ItemSource>> For) Book(params (uint Id, ItemSource[] Sources)[] items)
    {
        var map = items.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => (IReadOnlyList<ItemSource>)g.First().Sources);
        return (items.Select(i => new Requirement(i.Id, 1)).ToList(), id => map[id]);
    }

    private static IReadOnlyList<TableColumn<Requirement>> VendorCols(VendorRanks ranks, List<Requirement> rows, Func<bool> ready, Func<uint, IReadOnlyList<ItemSource>> sources)
        => [new("Vendor", r => ranks.Rank(rows, ready(), sources, r.ItemId))];

    private static uint[] ReqIds(IEnumerable<Requirement> rows) => rows.Select(r => r.ItemId).ToArray();

    [Fact]
    public void Vendor_Sort_AscendingBestFirstNoVendorLast_DescendingNoVendorFirst_TiesInStoredOrder()
    {
        var (rows, src) = Book((1, [Cur("Gem", 5)]), (2, []), (3, [Gil(900)]), (4, [Gil(100)]), (5, []), (6, [Gil(100)]));
        var cols = VendorCols(new VendorRanks(), rows, () => true, src);
        Assert.Equal([4u, 6, 3, 1, 2, 5], ReqIds(Lv((0, false)).Order(rows, cols)));
        Assert.Equal([2u, 5, 1, 3, 4, 6], ReqIds(Lv((0, true)).Order(rows, cols)));
    }

    [Fact]
    public void Vendor_Ranks_AreDense_AndTheNoVendorRankIsTheLargest()
    {
        var (rows, src) = Book((1, [Gil(100)]), (2, [Gil(200)]), (3, [Cur("Gem", 1)]), (4, []), (5, [Cur("Gem", 1)]));
        var ranks = new VendorRanks();
        var got = rows.Select(r => ranks.Rank(rows, true, src, r.ItemId)).ToArray();
        Assert.Equal([0, 1, 2, 3, 2], got);
    }

    [Fact]
    public void Vendor_TheBestSourceDecides_WhateverOrderTheSourcesArriveIn()
    {
        // [dear, cheap] and [cheap] have the same best source, so they tie; a worse best source ranks after both.
        var (rows, src) = Book((1, [Gil(900), Gil(100)]), (2, [Gil(100)]), (3, [Gil(300), Gil(500)]));
        var ranks = new VendorRanks();
        Assert.Equal(ranks.Rank(rows, true, src, 1), ranks.Rank(rows, true, src, 2));
        Assert.True(ranks.Rank(rows, true, src, 2) < ranks.Rank(rows, true, src, 3));
    }

    [Fact]
    public void Vendor_CurrencyNamesDifferingOnlyByCase_AreOneRank()
    {
        var (rows, src) = Book((1, [Cur("Gemstone", 5)]), (2, [Cur("GEMSTONE", 5)]), (3, [Cur("gemstone", 6)]));
        var ranks = new VendorRanks();
        Assert.Equal(ranks.Rank(rows, true, src, 1), ranks.Rank(rows, true, src, 2));
        Assert.True(ranks.Rank(rows, true, src, 2) < ranks.Rank(rows, true, src, 3));
    }

    [Fact]
    public void Vendor_ARepeatedItemId_GivesBothRowsTheSameKey_AndTheyKeepStoredOrder()
    {
        var rows = new List<Requirement> { new(1, 4), new(2, 1), new(1, 9), new(3, 1) };
        IReadOnlyList<ItemSource> Src(uint id) => id switch { 1 => [Gil(500)], 2 => [Gil(100)], _ => [] };
        var cols = VendorCols(new VendorRanks(), rows, () => true, Src);
        var asc = Lv((0, false)).Order(rows, cols);
        Assert.Equal([2u, 1, 1, 3], ReqIds(asc));
        Assert.Equal([4, 9], asc.Where(r => r.ItemId == 1).Select(r => r.Quantity).ToArray());
        var desc = Lv((0, true)).Order(rows, cols);
        Assert.Equal([3u, 1, 1, 2], ReqIds(desc));
        Assert.Equal([4, 9], desc.Where(r => r.ItemId == 1).Select(r => r.Quantity).ToArray());
    }

    [Fact]
    public void Vendor_NotReady_LeavesStoredOrderBothDirections_ThenTheRealOrderOnceReady()
    {
        var (rows, src) = Book((1, [Gil(900)]), (2, []), (3, [Gil(100)]));
        var ready = false;
        var cols = VendorCols(new VendorRanks(), rows, () => ready, src);
        Assert.Equal([1u, 2, 3], ReqIds(Lv((0, false)).Order(rows, cols)));
        Assert.Equal([1u, 2, 3], ReqIds(Lv((0, true)).Order(rows, cols)));
        ready = true;
        Assert.Equal([3u, 1, 2], ReqIds(Lv((0, false)).Order(rows, cols)));
        ready = false;
        Assert.Equal([1u, 2, 3], ReqIds(Lv((0, false)).Order(rows, cols)));
    }

    [Fact]
    public void Vendor_EmptyAndSingleRowLists_AndAnItemOutsideTheRows()
    {
        var ranks = new VendorRanks();
        var none = new List<Requirement>();
        Assert.Equal(int.MaxValue, ranks.Rank(none, true, _ => [], 5));
        var (rows, src) = Book((7, [Gil(1)]));
        Assert.Equal(0, ranks.Rank(rows, true, src, 7));
        Assert.Equal(int.MaxValue, ranks.Rank(rows, true, src, 8));
    }

    // ================= offers =================

    private static OfferTableRow Offer(int index, uint world, int units = 1, int price = 1, long cost = 1, DateTimeOffset? reviewed = null)
        => new(index, world, "w" + world, units, price, cost, reviewed ?? T0);

    private static IReadOnlyList<TableColumn<OfferTableRow>> OfferCols(Func<OfferTableRow, int>? qty = null)
        => OfferTable.Columns(qty ?? (_ => 0), 1f, 1f, 1f, 1f, 1f);

    private static int[] Idx(IEnumerable<OfferTableRow> rows) => rows.Select(r => r.Index).ToArray();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Offers_TiedKeys_KeepNaturalOrder_InEveryColumnAndBothDirections(int column)
    {
        // Every numeric column ties on every row (Buy here returns 0 for all): the order must be the natural one either way.
        var rows = Enumerable.Range(0, 7).Select(i => Offer(i, (uint)(100 + i))).ToList();
        Assert.Equal(Enumerable.Range(0, 7).ToArray(), Idx(Lv((column, false)).Order(rows, OfferCols())));
        Assert.Equal(Enumerable.Range(0, 7).ToArray(), Idx(Lv((column, true)).Order(rows, OfferCols())));
    }

    [Fact]
    public void Offers_AgeKey_EqualInstants_TieAndKeepNaturalOrder_BothDirections()
    {
        var rows = new[] { Offer(0, 1, reviewed: T0), Offer(1, 2, reviewed: T0.ToOffset(TimeSpan.FromHours(5))), Offer(2, 3, reviewed: T0) };
        Assert.Equal([0, 1, 2], Idx(Lv((4, false)).Order(rows, OfferCols())));
        Assert.Equal([0, 1, 2], Idx(Lv((4, true)).Order(rows, OfferCols())));
    }

    [Fact]
    public void Offers_AgeKey_ExtremeInstants_AscendingNewestFirst_DescendingOldestFirst()
    {
        var rows = new[]
        {
            Offer(0, 1, reviewed: T0),
            Offer(1, 2, reviewed: DateTimeOffset.MinValue),
            Offer(2, 3, reviewed: DateTimeOffset.MaxValue),
            Offer(3, 4, reviewed: T0.AddSeconds(1)),
            Offer(4, 5, reviewed: DateTimeOffset.UnixEpoch),
        };
        Assert.Equal([2, 3, 0, 4, 1], Idx(Lv((4, false)).Order(rows, OfferCols())));
        Assert.Equal([1, 4, 0, 3, 2], Idx(Lv((4, true)).Order(rows, OfferCols())));
    }

    [Fact]
    public void Offers_AgeKey_ASecondApart_IsStillTold_AtTodaysTickCounts()
    {
        // Ticks are about 6.4e17: past 2^53, so the library's conversion to double cannot tell ticks less than 128 apart.
        // A second is 10,000,000 ticks, so real review times (whole seconds) are safe. Pins that margin.
        var rows = new[] { Offer(0, 1, reviewed: T0), Offer(1, 2, reviewed: T0.AddSeconds(1)), Offer(2, 3, reviewed: T0.AddSeconds(-1)) };
        Assert.Equal([1, 0, 2], Idx(Lv((4, false)).Order(rows, OfferCols())));
    }

    [Fact]
    public void Offers_AgeKey_IsTheNegatedTicks()
    {
        Assert.Equal(-T0.UtcTicks, OfferTable.AgeKey(T0));
        Assert.Equal(0L, OfferTable.AgeKey(DateTimeOffset.MinValue));
        Assert.Equal(-DateTimeOffset.MaxValue.UtcTicks, OfferTable.AgeKey(DateTimeOffset.MaxValue));
    }

    [Fact]
    public void Offers_BuyHereKey_ReadsTheLiveQuantity_SoTheNextSortSeesAnEditMade_AfterTheFirst()
    {
        var qty = new Dictionary<uint, int> { [1] = 0, [2] = 0, [3] = 0 };
        var cols = OfferCols(r => qty[r.WorldId]);
        var rows = new[] { Offer(0, 1), Offer(1, 2), Offer(2, 3) };
        Assert.Equal([0, 1, 2], Idx(Lv((5, true)).Order(rows, cols)));
        qty[3] = 4;
        Assert.Equal([2, 0, 1], Idx(Lv((5, true)).Order(rows, cols)));
    }

    [Fact]
    public void Offers_OneRowAndNoRows_SortInEveryColumn()
    {
        foreach (var c in Enumerable.Range(0, 6))
        {
            Assert.Empty(Lv((c, true)).Order(new List<OfferTableRow>(), OfferCols()));
            Assert.Equal([0], Idx(Lv((c, false)).Order([Offer(0, 1)], OfferCols())));
        }
    }

    [Fact]
    public void Offers_WorldNamesDifferingOnlyByCase_Tie_AndKeepNaturalOrder()
    {
        var rows = new[] { new OfferTableRow(0, 1, "odin", 1, 1, 1, T0), new OfferTableRow(1, 2, "Odin", 1, 1, 1, T0), new OfferTableRow(2, 3, "Alpha", 1, 1, 1, T0) };
        Assert.Equal([2, 0, 1], Idx(Lv((0, false)).Order(rows, OfferCols())));
        Assert.Equal([0, 1, 2], Idx(Lv((0, true)).Order(rows, OfferCols())));
    }

    // ---- the Show top cut ----

    private static List<OfferTableRow> Natural(int n) => Enumerable.Range(0, n).Select(i => Offer(i, (uint)(50 + i), cost: n - i, price: (i * 7) % 5)).ToList();

    [Fact]
    public void Cut_FewerRowsThanTop_ExactlyTop_AndOnePast()
    {
        Assert.Equal([0, 1, 2], OfferRowCut.Indices(3, 8, false, _ => false));
        Assert.Equal(Enumerable.Range(0, 8).ToArray(), OfferRowCut.Indices(8, 8, false, _ => false));
        Assert.Equal(Enumerable.Range(0, 8).ToArray(), OfferRowCut.Indices(9, 8, false, _ => false));
    }

    [Fact]
    public void Cut_NoRows_AndNegativeCount_GiveNothing_AndZeroOrNegativeTopShowsOnlyThePinned()
    {
        Assert.Empty(OfferRowCut.Indices(0, 8, false, _ => true));
        Assert.Empty(OfferRowCut.Indices(-3, 8, true, _ => true));
        Assert.Equal([2, 4], OfferRowCut.Indices(6, 0, false, i => i is 2 or 4));
        Assert.Equal([2, 4], OfferRowCut.Indices(6, -5, false, i => i is 2 or 4));
        Assert.Empty(OfferRowCut.Indices(6, 0, false, _ => false));
    }

    [Fact]
    public void Cut_APinInsideTheTop_IsNotListedTwice_AndEverythingPinnedIsAll()
    {
        Assert.Equal([0, 1, 2, 3, 9], OfferRowCut.Indices(10, 4, false, i => i is 1 or 2 or 9));
        Assert.Equal(Enumerable.Range(0, 5).ToArray(), OfferRowCut.Indices(5, 1, false, _ => true));
    }

    [Fact]
    public void Cut_MatchesTheModel_OnRandomInputs_AndIsAscendingAndUnique()
    {
        var rnd = new Random(20261217);
        for (var round = 0; round < 500; round++)
        {
            var count = rnd.Next(0, 30);
            var top = rnd.Next(-2, 12);
            var all = rnd.Next(4) == 0;
            var pins = Enumerable.Range(0, count).Where(_ => rnd.Next(5) == 0).ToHashSet();
            var got = OfferRowCut.Indices(count, top, all, pins.Contains);
            var expected = Enumerable.Range(0, count).Where(i => all || i < top || pins.Contains(i)).ToArray();
            Assert.Equal(expected, got);
        }
    }

    [Fact]
    public void Cut_APinStaysShownWhenTheQuantityGoesBackToZero_UntilThePinsAreCleared()
    {
        // The window records a pin the first time a world holds a quantity and keeps it (pinnedRows); a plan option clears them.
        var quantity = new Dictionary<int, int> { [9] = 3 };
        var pinned = new HashSet<int>();
        bool IsPinned(int i)
        {
            if (quantity.GetValueOrDefault(i) > 0) pinned.Add(i);
            return pinned.Contains(i);
        }
        Assert.Equal([0, 1, 2, 9], OfferRowCut.Indices(12, 3, false, IsPinned));
        quantity[9] = 0;
        Assert.Equal([0, 1, 2, 9], OfferRowCut.Indices(12, 3, false, IsPinned));
        pinned.Clear();
        Assert.Equal([0, 1, 2], OfferRowCut.Indices(12, 3, false, IsPinned));
    }

    [Fact]
    public void Cut_AQuantityTypedWhileShowAllIsOn_StillPinsTheWorld_SoItSurvivesBackToTopEight()
    {
        // The window turns Show all on, the user types a quantity on world 10, then switches back to the top 8: the world must
        // stay. That only works when the pin predicate also runs for the positions that Show all keeps anyway.
        var quantity = new Dictionary<int, int>();
        var pinned = new HashSet<int>();
        bool IsPinned(int i)
        {
            if (quantity.GetValueOrDefault(i) > 0) pinned.Add(i);
            return pinned.Contains(i);
        }
        Assert.Equal(Enumerable.Range(0, 12).ToArray(), OfferRowCut.Indices(12, 8, true, IsPinned));
        quantity[10] = 2;
        Assert.Equal(Enumerable.Range(0, 12).ToArray(), OfferRowCut.Indices(12, 8, true, IsPinned));
        // The typed quantity goes back to zero while everything is still shown: only a pin recorded during that frame keeps world 10.
        quantity[10] = 0;
        Assert.Equal(Enumerable.Range(0, 12).ToArray(), OfferRowCut.Indices(12, 8, true, IsPinned));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 10],OfferRowCut.Indices(12, 8, false, IsPinned));
    }

    [Fact]
    public void Cut_ThenSort_ThenUnsort_ReturnsToTheNaturalFirstEight_ShowAllReturnsAllTwelve()
    {
        var natural = Natural(12);
        var kept = OfferRowCut.Indices(12, 8, false, _ => false).Select(i => natural[i]).ToList();
        var byCost = Lv((3, false)).Order(kept, OfferCols());
        // Cost falls with the index, so cheapest-first over the cut reverses it, and no row past the cut is pulled in.
        Assert.Equal([7, 6, 5, 4, 3, 2, 1, 0], Idx(byCost));
        Assert.Equal(Enumerable.Range(0, 8).ToArray(), Idx(TableSortLevels.Empty.Order(kept, OfferCols())));
        var all = OfferRowCut.Indices(12, 8, true, _ => false).Select(i => natural[i]).ToList();
        Assert.Equal(Enumerable.Range(0, 12).ToArray(), Idx(TableSortLevels.Empty.Order(all, OfferCols())));
        Assert.Equal(Enumerable.Range(0, 12).Reverse().ToArray(), Idx(Lv((3, false)).Order(all, OfferCols())));
    }

    [Fact]
    public void Cut_APinnedWorldPastTheTop_IsSortedWithTheOthers_AndUnsortedBackInNaturalPlace()
    {
        var natural = Natural(12);
        var kept = OfferRowCut.Indices(12, 8, false, i => i == 10).Select(i => natural[i]).ToList();
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 10], Idx(kept));
        Assert.Equal([10, 7, 6, 5, 4, 3, 2, 1, 0], Idx(Lv((3, false)).Order(kept, OfferCols())));
        Assert.Equal(Idx(kept), Idx(TableSortLevels.Empty.Order(kept, OfferCols())));
    }

    // ---- the row list cache ----

    [Fact]
    public void Cache_SamePositionsInAnotherListInstance_GiveTheSameRows()
    {
        var cache = new RowListCache<uint, int>();
        var v = new object();
        var a = cache.Get(1, v, new List<int> { 0, 1, 2 }, ix => ix.ToList());
        var b = cache.Get(1, v, new[] { 0, 1, 2 }, ix => ix.ToList());
        Assert.Same(a, b);
    }

    [Fact]
    public void Cache_TheCallerMutatingItsIndexList_AfterAGet_DoesNotCorruptTheStoredPositions()
    {
        var cache = new RowListCache<uint, int>();
        var v = new object();
        var mine = new List<int> { 0, 1, 2 };
        var a = cache.Get(1, v, mine, ix => ix.ToList());
        mine.Add(99);
        // The stored copy is still {0,1,2}: asking with the OLD content is a hit, with the mutated content a rebuild.
        Assert.Same(a, cache.Get(1, v, new[] { 0, 1, 2 }, ix => ix.ToList()));
        var b = cache.Get(1, v, mine, ix => ix.ToList());
        Assert.NotSame(a, b);
        Assert.Equal([0, 1, 2, 99], b);
    }

    [Fact]
    public void Cache_TheSameNumberOfPositions_ButOneDifferent_BuildsANewList()
    {
        var cache = new RowListCache<uint, int>();
        var v = new object();
        var a = cache.Get(1, v, new[] { 0, 1, 2 }, ix => ix.ToList());
        var b = cache.Get(1, v, new[] { 0, 1, 3 }, ix => ix.ToList());
        Assert.NotSame(a, b);
        Assert.Equal([0, 1, 3], b);
    }

    [Fact]
    public void Cache_EmptyPositions_AreCached_AndAGrowingThenShrinkingCutBuildsEachTimeItChanges()
    {
        var cache = new RowListCache<string, int>();
        var v = new object();
        var builds = 0;
        IReadOnlyList<int> Build(IReadOnlyList<int> ix) { builds++; return ix.ToList(); }
        var empty1 = cache.Get("a", v, Array.Empty<int>(), Build);
        Assert.Same(empty1, cache.Get("a", v, Array.Empty<int>(), Build));
        var one = cache.Get("a", v, new[] { 4 }, Build);
        var back = cache.Get("a", v, Array.Empty<int>(), Build);
        Assert.NotSame(empty1, back);
        Assert.NotSame(one, back);
        Assert.Equal(3, builds);
    }

    [Fact]
    public void Cache_ABuildThatThrows_LeavesThePreviousListInPlace()
    {
        var cache = new RowListCache<uint, int>();
        var v = new object();
        var a = cache.Get(1, v, new[] { 0 }, ix => ix.ToList());
        Assert.Throws<InvalidOperationException>(() => cache.Get(1, new object(), new[] { 0 }, _ => throw new InvalidOperationException()));
        Assert.Same(a, cache.Get(1, v, new[] { 0 }, ix => ix.ToList()));
    }

    [Fact]
    public void Cache_TheVersionIsComparedByIdentity_NotByEquality()
    {
        var cache = new RowListCache<uint, int>();
        var a = cache.Get(1, new string('x', 3), new[] { 0 }, ix => ix.ToList());
        var b = cache.Get(1, new string('x', 3), new[] { 0 }, ix => ix.ToList());
        Assert.NotSame(a, b);
    }

    // ---- the table registry ----

    private sealed class Table(TableSortLevels? levels) { public TableSortLevels? Levels { get; } = levels; }

    [Fact]
    public void Registry_ARebuildOnASignatureChange_CarriesTheLevels_AndOtherKeysAreUntouched()
    {
        var reg = new TableRegistry<uint, Table>();
        var w1 = reg.Get(1, "30_41_52", _ => new Table(null));
        var w2 = reg.Get(2, "30_41_52", _ => new Table(Lv((1, true))));
        var w1b = reg.Get(1, "31_41_52", prev => new Table(Lv((2, false), (0, true))));
        Assert.NotSame(w1, w1b);
        Assert.Same(w2, reg.Get(2, "30_41_52", _ => throw new InvalidOperationException("must not remake world 2")));
        Assert.Equal("2:asc,0:desc", w1b.Levels!.ToText());
        Assert.Equal("1:desc", w2.Levels!.ToText());
        // The carried levels really come from the previous table: remake world 2 and read them back.
        var w2b = reg.Get(2, "99", prev => new Table(prev!.Levels));
        Assert.Equal("1:desc", w2b.Levels!.ToText());
        Assert.Equal(2, reg.Count);
    }

    [Fact]
    public void Registry_AMakeThatThrows_KeepsTheOldTable_AndTheNextTryMakesAgain()
    {
        var reg = new TableRegistry<uint, Table>();
        var old = reg.Get(1, "a", _ => new Table(null));
        Assert.Throws<InvalidOperationException>(() => reg.Get(1, "b", _ => throw new InvalidOperationException()));
        Assert.True(reg.TryGet(1, out var still));
        Assert.Same(old, still);
        var made = 0;
        reg.Get(1, "b", _ => { made++; return new Table(null); });
        reg.Get(1, "b", _ => { made++; return new Table(null); });
        Assert.Equal(1, made);
    }

    [Fact]
    public void Registry_AfterClear_TheMakeGetsNoPreviousTable()
    {
        var reg = new TableRegistry<uint, Table>();
        reg.Get(1, "a", _ => new Table(Lv((1, true))));
        reg.Clear();
        var sawPrevious = true;
        reg.Get(1, "a", prev => { sawPrevious = prev != null; return new Table(null); });
        Assert.False(sawPrevious);
    }

    [Fact]
    public void Registry_TheSignatureIsComparedOrdinally_ByContent_NotByReference()
    {
        var reg = new TableRegistry<uint, Table>();
        var a = reg.Get(1, new string("sig".ToCharArray()), _ => new Table(null));
        Assert.Same(a, reg.Get(1, new string("sig".ToCharArray()), _ => throw new InvalidOperationException()));
        Assert.NotSame(a, reg.Get(1, "SIG", _ => new Table(null)));
    }

    // ================= routes =================

    private static RouteSummary Summarize(OfferBook book, params AllocationLine[] lines) => RouteSummarizer.Summarize(book, lines);

    private static PriceStep Step(int price, int qty, int ageDays = 0) => new(price, qty, false, T0.AddDays(-ageDays));

    [Fact]
    public void Route_TableIds_OfTwoWorlds_Differ_AndStartWithTheWorldAndEndWithTheWidthSignature()
    {
        for (var world = 0u; world < 40; world++)
        {
            var id = RouteTable.TableId(world, 30.9f, 41.2f, 52f);
            Assert.Equal($"##route{world}_" + RouteTable.WidthSignature(30.9f, 41.2f, 52f), id);
        }
        Assert.NotEqual(RouteTable.TableId(1, 30, 41, 52), RouteTable.TableId(2, 30, 41, 52));
        // 1_23 / 12_3 style collisions: the separators keep the widths apart.
        Assert.NotEqual(RouteTable.WidthSignature(1, 23, 4), RouteTable.WidthSignature(12, 3, 4));
    }

    [Fact]
    public void Route_RowIds_AreUniquePerWorld_EvenWithRepeatedAllocationLinesAndABookThatRepeatsAnItem()
    {
        var world = new WorldOffer(10, "A", [Step(10, 5), Step(12, 5)]);
        var world2 = new WorldOffer(11, "B", [Step(9, 5)]);
        var book = new OfferBook([new ItemOffers(1, 6, [world, world2]), new ItemOffers(2, 4, [world]), new ItemOffers(1, 3, [world])], []);
        var s = Summarize(book, new AllocationLine(1, 10, 2), new AllocationLine(1, 10, 3), new AllocationLine(2, 10, 4), new AllocationLine(1, 11, 1), new AllocationLine(2, 10, 1));
        Assert.NotEmpty(s.Worlds);
        foreach (var w in s.Worlds)
        {
            var rows = w.Lines.Select(l => new RouteTableRow(s, w.WorldId, l)).ToList();
            Assert.Equal(rows.Count, rows.Select(RouteTable.RowId).Distinct().Count());
        }
    }

    [Fact]
    public void Route_RowIds_AreUniquePerWorld_OnRandomBooksAndAllocations()
    {
        var rnd = new Random(1217);
        for (var round = 0; round < 200; round++)
        {
            var worlds = Enumerable.Range(0, rnd.Next(1, 5)).Select(i => new WorldOffer((uint)(10 + i), "W" + i,
                Enumerable.Range(0, rnd.Next(1, 4)).Select(_ => Step(rnd.Next(1, 50), rnd.Next(1, 20), rnd.Next(0, 3))).OrderBy(p => p.UnitPrice).ToList())).ToList();
            var items = Enumerable.Range(1, rnd.Next(1, 5)).Select(i => new ItemOffers((uint)i, rnd.Next(1, 30), worlds)).ToList();
            var lines = Enumerable.Range(0, rnd.Next(0, 12))
                .Select(_ => new AllocationLine((uint)rnd.Next(1, 7), (uint)rnd.Next(10, 16), rnd.Next(-2, 15))).ToArray();
            var s = Summarize(new OfferBook(items, []), lines);
            foreach (var w in s.Worlds)
            {
                var ids = w.Lines.Select(l => RouteTable.RowId(new RouteTableRow(s, w.WorldId, l))).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
            }
        }
    }

    [Fact]
    public void Route_PriceColumn_SortsOnTheLowestUnitPrice_TiesStable_BothDirections()
    {
        var s = new RouteSummary([], 0, []);
        RouteTableRow Row(uint item, int min, int max, int qty = 1, long cost = 1) => new(s, 7, new RouteLine(item, qty, cost, min, max, T0));
        var rows = new[] { Row(1, 20, 90), Row(2, 10, 10), Row(3, 20, 15), Row(4, 10, 99), Row(5, 5, 5) };
        var cols = RouteTable.Columns(id => "n" + id, 1f, 1f, 1f);
        Assert.Equal([5u, 2, 4, 1, 3], Lv((2, false)).Order(rows, cols).Select(r => r.Line.ItemId).ToArray());
        Assert.Equal([1u, 3, 2, 4, 5], Lv((2, true)).Order(rows, cols).Select(r => r.Line.ItemId).ToArray());
    }

    [Fact]
    public void Route_CostAndQuantity_SortNumerically_NotAsText()
    {
        var s = new RouteSummary([], 0, []);
        RouteTableRow Row(uint item, int qty, long cost) => new(s, 7, new RouteLine(item, qty, cost, 1, 1, T0));
        var rows = new[] { Row(1, 10, 1_000), Row(2, 9, 99_999), Row(3, 100, 20), Row(4, 9, 5_000_000_000L) };
        var cols = RouteTable.Columns(id => "n" + id, 1f, 1f, 1f);
        Assert.Equal([2u, 4, 1, 3], Lv((1, false)).Order(rows, cols).Select(r => r.Line.ItemId).ToArray());
        Assert.Equal([3u, 1, 2, 4], Lv((3, false)).Order(rows, cols).Select(r => r.Line.ItemId).ToArray());
    }

    [Fact]
    public void Route_EmptyAndSingleLine_Sort()
    {
        var s = new RouteSummary([], 0, []);
        var cols = RouteTable.Columns(id => "n" + id, 1f, 1f, 1f);
        Assert.Empty(Lv((0, false)).Order(new List<RouteTableRow>(), cols));
        Assert.Single(Lv((3, true)).Order([new RouteTableRow(s, 1, new RouteLine(1, 1, 1, 1, 1, T0))], cols));
    }
}
