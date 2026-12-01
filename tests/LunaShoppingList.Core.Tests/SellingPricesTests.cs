namespace LunaShoppingList.Core.Tests;

public class SellingPricesTests
{
    private static readonly DateTimeOffset Old = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FakeClient : IUniversalisClient
    {
        public List<(string Scope, uint[] Ids)> Calls { get; } = [];
        public Exception? Throw { get; set; }

        public Task<IReadOnlyList<UniversalisDataCenter>> GetDataCentersAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<ItemListings>> GetListingsAsync(IReadOnlyCollection<uint> itemIds, string scope, CancellationToken ct)
        {
            Calls.Add((scope, itemIds.OrderBy(i => i).ToArray()));
            if (Throw != null) throw Throw;
            // One very old listing per item: it must come back unfiltered.
            return Task.FromResult<IReadOnlyList<ItemListings>>(itemIds.Select(i => new ItemListings(i, [new Listing(i, 1, scope, 100, 1, false, Old)])).ToList());
        }
    }

    [Fact]
    public async Task AsksTheNamedWorldForTheMarketableDistinctIdsOnly()
    {
        var c = new FakeClient();
        var r = await SellingPrices.FetchAsync(c, [new(5, 2), new(900, 1), new(5, 3), new(7, 1)], id => id < 900, "Alpha", CancellationToken.None);
        var call = Assert.Single(c.Calls);
        Assert.Equal("Alpha", call.Scope);
        Assert.Equal(new uint[] { 5, 7 }, call.Ids);
        Assert.Equal(2, r.Count);
    }

    [Fact]
    public async Task KeepsOldListings_NoAgeFilter()
    {
        var r = await SellingPrices.FetchAsync(new FakeClient(), [new(5, 1)], _ => true, "Alpha", CancellationToken.None);
        Assert.Equal(Old, r[0].Listings[0].LastReview);
    }

    [Fact]
    public async Task NothingMarketable_MakesNoCall()
    {
        var c = new FakeClient();
        var r = await SellingPrices.FetchAsync(c, [new(900, 1)], _ => false, "Alpha", CancellationToken.None);
        Assert.Empty(c.Calls);
        Assert.Empty(r);
    }

    [Fact]
    public async Task ClientFailure_Propagates()
    {
        var c = new FakeClient { Throw = new HttpRequestException("down") };
        await Assert.ThrowsAsync<HttpRequestException>(() => SellingPrices.FetchAsync(c, [new(5, 1)], _ => true, "Alpha", CancellationToken.None));
    }
}
