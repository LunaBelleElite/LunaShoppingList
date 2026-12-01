namespace LunaShoppingList.Core;

/// <summary>Fetches the listings of the finished items on the selling world, for the profit line.</summary>
public static class SellingPrices
{
    /// <summary>
    /// Asks <paramref name="client"/> for the listings of the marketable finished items on <paramref name="worldName"/>. Items for which
    /// <paramref name="isMarketable"/> is false are never asked for. No client call is made when none is left. Every listing is kept:
    /// the listing-age filter of the shopping plan is deliberately not applied to the selling world. Failures and cancellation are not caught.
    /// </summary>
    public static async Task<IReadOnlyList<ItemListings>> FetchAsync(IUniversalisClient client, IReadOnlyList<Requirement> finals, Func<uint, bool> isMarketable, string worldName, CancellationToken ct)
    {
        var ids = finals.Where(f => f.Quantity > 0 && isMarketable(f.ItemId)).Select(f => f.ItemId).Distinct().OrderBy(i => i).ToList();
        if (ids.Count == 0) return [];
        return await client.GetListingsAsync(ids, worldName, ct).ConfigureAwait(false);
    }
}
