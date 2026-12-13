namespace LunaShoppingList.Core;

/// <summary>
/// What one stored place (a retainer, or the saddlebag under <see cref="OwnedReading.SaddlebagStore"/>) held of one item the last
/// time this plugin read it, and when that was.
/// </summary>
public readonly record struct StoredCount(ulong Store, DateTimeOffset CapturedUtc, long Count);

/// <summary>The owned counts of one item at one moment.</summary>
/// <param name="Character">Content id of the character the counts belong to; 0 means nobody.</param>
/// <param name="OnPerson">Bags plus crystals read live; <c>null</c> until they have been read.</param>
/// <param name="Total">Bags, crystals, saddlebag and retainers (the figure "Buy only what I lack" subtracts); <c>null</c> until the bags have been read.</param>
/// <param name="Stores">One entry per captured saddlebag and retainer, including those that hold none of the item.</param>
public sealed record OwnedReading(ulong Character, long? OnPerson, long? Total, IReadOnlyList<StoredCount> Stores)
{
    /// <summary>The <see cref="StoredCount.Store"/> of the saddlebag (no retainer has id 0).</summary>
    public const ulong SaddlebagStore = 0;

    /// <summary>A reading from the merged summary of one item and the record it was made from.</summary>
    public static OwnedReading From(ulong character, OwnedSummary summary, OwnedCache cache)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(cache);
        var item = summary.ItemId;
        var stores = new List<StoredCount>();
        if (cache.Saddlebag is { } bag)
            stores.Add(new StoredCount(SaddlebagStore, bag.CapturedUtc, cache.SaddlebagCount(item)));
        foreach (var r in cache.Retainers)
            stores.Add(new StoredCount(r.Id, r.CapturedUtc, (long)r.Stored.GetValueOrDefault(item) + r.Market.GetValueOrDefault(item)));
        long? total = summary.OnYou is int now ? (long)now + (summary.Saddlebag ?? 0) + (summary.Retainers ?? 0) : null;
        return new OwnedReading(character, summary.OnYou, total, stores);
    }
}

/// <summary>What a build knew about one item it priced.</summary>
/// <param name="ItemId">Item row id.</param>
/// <param name="Needed">Units the offer book plans for (<see cref="ItemOffers.Needed"/>).</param>
/// <param name="Held">Units subtracted by "Buy only what I lack"; 0 when the box was off.</param>
/// <param name="AtBuild">The owned counts at the moment the build started.</param>
public sealed record BuildRecord(uint ItemId, int Needed, int Held, OwnedReading AtBuild);

/// <summary>How far one item has got.</summary>
/// <param name="ItemId">Item row id.</param>
/// <param name="Have">Units counted towards <paramref name="Total"/>, from 0 to <paramref name="Total"/>.</param>
/// <param name="Total">The list's quantity: the planned need plus what was held at build.</param>
/// <param name="Confirmed">
/// False while a count at <paramref name="Total"/> has not yet held long enough to be trusted (<see cref="LiveProgress.SettleTime"/>):
/// it then reads "0 to go" but is not done.
/// </param>
public sealed record ItemProgress(uint ItemId, int Have, int Total, bool Confirmed = true)
{
    /// <summary>Units still to get.</summary>
    public int ToGo => Total - Have;

    /// <summary>True when nothing is left to get and that has been confirmed.</summary>
    public bool Done => ToGo == 0 && Confirmed;
}

/// <summary>One item on one world of the route.</summary>
/// <param name="ItemId">Item row id.</param>
/// <param name="Got">Units counted towards this world's quantity, never more than it.</param>
/// <param name="Done">The item is done, or this world's quantity has arrived.</param>
/// <param name="StacksDone">One flag per <see cref="RouteLine.StackSizes"/> entry, in the same order.</param>
public sealed record LineProgress(uint ItemId, int Got, bool Done, IReadOnlyList<bool> StacksDone);

/// <summary>One world of the route.</summary>
/// <param name="WorldId">World row id.</param>
/// <param name="Done">Every line on this world is done.</param>
/// <param name="Lines">In the same order as <see cref="WorldRoute.Lines"/>.</param>
public sealed record WorldProgress(uint WorldId, bool Done, IReadOnlyList<LineProgress> Lines);
