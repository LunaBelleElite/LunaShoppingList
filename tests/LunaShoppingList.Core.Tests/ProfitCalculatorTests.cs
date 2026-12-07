namespace LunaShoppingList.Core.Tests;

public class ProfitCalculatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Listing L(uint item, int price, bool hq = false) => new(item, 1, "World", price, 1, hq, T0);

    private static ItemListings Item(uint id, params Listing[] ls) => new(id, ls);

    private static Requirement F(uint id, int qty) => new(id, qty);

    private static readonly Func<uint, bool> AllHq = _ => true;

    private static ProfitResult Run(Requirement[] finals, ItemListings[] listings, bool hq = false, Func<uint, bool>? canBeHq = null, long cost = 0)
        => ProfitCalculator.Compute(finals, listings, hq, canBeHq ?? AllHq, cost);

    [Fact]
    public void NormalCase_TotalsAndProfit()
    {
        var r = Run([F(1, 3), F(2, 2)], [Item(1, L(1, 1001), L(1, 2000)), Item(2, L(2, 501))], cost: 1000);
        Assert.True(r.TotalsAvailable);
        Assert.Equal(2, r.Rows.Count);
        Assert.Equal(3000, r.Rows[0].Revenue);
        Assert.Equal(1000, r.Rows[1].Revenue);
        Assert.Equal(4000, r.Revenue);
        Assert.Equal(3800, r.RevenueAfterTax);
        // Superseded 2026-12-06 (buyer's 5% purchase tax on the plan cost: 1000 -> 50): was 3000 / 2800.
        Assert.Equal(2950, r.ProfitBeforeTax);
        Assert.Equal(2750, r.ProfitAfterTax);
    }

    [Fact]
    public void UnitPrice_IsLowestListingMinusOneGil()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 500), L(1, 300), L(1, 400))]);
        Assert.Equal(299, r.Rows[0].UnitPrice);
        Assert.Equal(299, r.Revenue);
    }

    [Fact]
    public void UnitPrice_ClampsAtZeroWhenLowestIsOneGil()
    {
        var r = Run([F(1, 5)], [Item(1, L(1, 1))]);
        Assert.Equal(0, r.Rows[0].UnitPrice);
        Assert.Equal(0, r.Revenue);
        Assert.True(r.TotalsAvailable);
    }

    [Fact]
    public void UnitPrice_ClampsAtZeroWhenLowestIsZeroGil()
    {
        // 1 gil minus 1 is already 0, so only a 0-gil listing (bad data) exercises the clamp itself.
        var r = Run([F(1, 5)], [Item(1, L(1, 0), L(1, 10))]);
        Assert.Equal(0, r.Rows[0].UnitPrice);
        Assert.Equal(0, r.Revenue);
        Assert.Equal(0, r.ProfitBeforeTax);
    }

    [Fact]
    public void Hq_UsesOnlyHqListings()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 100), L(1, 900, hq: true), L(1, 700, hq: true))], hq: true);
        Assert.Equal(699, r.Rows[0].UnitPrice);
        Assert.True(r.Rows[0].Hq);
    }

    [Fact]
    public void Nq_UsesOnlyNqListings()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 100), L(1, 50, hq: true))], hq: false);
        Assert.Equal(99, r.Rows[0].UnitPrice);
        Assert.False(r.Rows[0].Hq);
    }

    [Fact]
    public void Hq_NoHqListings_DoesNotFallBackToNq()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 100))], hq: true);
        Assert.True(r.Rows[0].NoListings);
        Assert.False(r.TotalsAvailable);
    }

    [Fact]
    public void ItemThatCannotBeHq_UsesNqListingsEvenWhenHqWanted()
    {
        var r = Run([F(1, 2), F(2, 1)], [Item(1, L(1, 100), L(1, 10, hq: true)), Item(2, L(2, 800, hq: true))], hq: true, canBeHq: id => id == 2);
        Assert.Equal(99, r.Rows[0].UnitPrice);
        Assert.False(r.Rows[0].Hq);
        Assert.Equal(799, r.Rows[1].UnitPrice);
        Assert.True(r.Rows[1].Hq);
    }

    [Fact]
    public void NoListingsOfNeededQuality_MakesTotalsUnavailableAndNamesTheItem()
    {
        var r = Run([F(1, 1), F(2, 1), F(3, 1)], [Item(1, L(1, 100)), Item(3, L(3, 100, hq: true))], cost: 50);
        Assert.False(r.TotalsAvailable);
        Assert.Equal(new uint[] { 2, 3 }, r.Unpriced);
        Assert.Null(r.Revenue);
        Assert.Null(r.RevenueAfterTax);
        Assert.Null(r.ProfitBeforeTax);
        Assert.Null(r.ProfitAfterTax);
        Assert.False(r.Rows[0].NoListings);
        Assert.True(r.Rows[1].NoListings);
    }

    [Fact]
    public void ItemMissingFromListingsEntirely_IsUnpriced()
    {
        var r = Run([F(9, 1)], []);
        Assert.Equal(new uint[] { 9 }, r.Unpriced);
        Assert.Null(r.Revenue);
    }

    [Fact]
    public void FinalsWithSameItemAreMerged()
    {
        var r = Run([F(1, 2), F(1, 3)], [Item(1, L(1, 101))]);
        Assert.Single(r.Rows);
        Assert.Equal(5, r.Rows[0].Quantity);
        Assert.Equal(500, r.Revenue);
    }

    [Fact]
    public void NonPositiveQuantitiesAreIgnored()
    {
        var r = Run([F(1, 0), F(2, -4), F(3, 1)], [Item(3, L(3, 11))]);
        Assert.Single(r.Rows);
        Assert.Equal(3u, r.Rows[0].ItemId);
        Assert.True(r.TotalsAvailable);
        Assert.Equal(10, r.Revenue);
    }

    [Theory]
    [InlineData(1001, 1000, 50, 950)]   // revenue 1000, divisible by 20: tax 50
    [InlineData(1011, 1010, 51, 959)]   // revenue 1010: 50.5 rounds up to 51
    [InlineData(2, 1, 1, 0)]            // revenue 1: tax 0.05 rounds up to 1
    public void Tax_IsFivePercentRoundedUp(int lowest, long revenue, long tax, long after)
    {
        var r = Run([F(1, 1)], [Item(1, L(1, lowest))]);
        Assert.Equal(revenue, r.Rows[0].Revenue);
        Assert.Equal(tax, r.Rows[0].Tax);
        Assert.Equal(after, r.Rows[0].RevenueAfterTax);
        Assert.Equal(after, r.RevenueAfterTax);
    }

    [Fact]
    public void ZeroRevenue_HasZeroTax()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 1))]);
        Assert.Equal(0, r.Rows[0].Tax);
    }

    [Fact]
    public void NegativeProfit_IsReported()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 101))], cost: 5000);
        // Superseded 2026-12-06 (buyer's 5% purchase tax on the plan cost: 5000 -> 250): was -4900 / -4905.
        Assert.Equal(-5150, r.ProfitBeforeTax);
        Assert.Equal(-5155, r.ProfitAfterTax);
    }

    [Fact]
    public void EmptyFinals_AvailableWithZeroRevenueAndProfitIsMinusCostPlusPurchaseTax()
    {
        var r = Run([], [], cost: 300);
        Assert.True(r.TotalsAvailable);
        Assert.Empty(r.Rows);
        Assert.Empty(r.Unpriced);
        Assert.Equal(0, r.Revenue);
        // Superseded 2026-12-06 (buyer's 5% purchase tax on the plan cost: 300 -> 15): was -300 / -300.
        Assert.Equal(-315, r.ProfitBeforeTax);
        Assert.Equal(-315, r.ProfitAfterTax);
    }

    [Fact]
    public void BothProfitFigures_SubtractPlanCostPlusBuyerTax()
    {
        // Revenue 1000 (1001 listing), tax 50, after-tax 950. Cost 2000 -> purchase tax 100.
        var r = Run([F(1, 1)], [Item(1, L(1, 1001))], cost: 2000);
        Assert.Equal(1000, r.Revenue);
        Assert.Equal(950, r.RevenueAfterTax);
        Assert.Equal(-1100, r.ProfitBeforeTax);
        Assert.Equal(-1150, r.ProfitAfterTax);
    }

    [Theory]
    [InlineData(101, 6)]
    [InlineData(1, 1)]
    [InlineData(20, 1)]
    [InlineData(21, 2)]
    [InlineData(1000, 50)]
    public void PurchaseTax_IsFivePercentOfPlanCostRoundedUp(long cost, long expectedTax)
    {
        var r = Run([], [], cost: cost);
        Assert.Equal(-(cost + expectedTax), r.ProfitBeforeTax);
        Assert.Equal(-(cost + expectedTax), r.ProfitAfterTax);
    }

    [Fact]
    public void ZeroPlanCost_HasNoPurchaseTax()
    {
        var r = Run([F(1, 1)], [Item(1, L(1, 1001))], cost: 0);
        Assert.Equal(1000, r.ProfitBeforeTax);
        Assert.Equal(950, r.ProfitAfterTax);
    }

    [Fact]
    public void UnpricedItem_StillMakesProfitNullDespiteCost()
    {
        var r = Run([F(1, 1)], [], cost: 1000);
        Assert.False(r.TotalsAvailable);
        Assert.Null(r.ProfitBeforeTax);
        Assert.Null(r.ProfitAfterTax);
    }

    [Fact]
    public void LargeRevenueDoesNotOverflowInt()
    {
        var r = Run([F(1, 1000)], [Item(1, L(1, 2_000_000_001))]);
        Assert.Equal(2_000_000_000_000L, r.Revenue);
    }
}
