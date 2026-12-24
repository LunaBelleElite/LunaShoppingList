namespace LunaShoppingList.Core;

/// <summary>What a list's next search must not offer, as it stood at one moment. Does not change after it is taken.</summary>
public sealed class AvoidSnapshot
{
    /// <summary>Nothing to skip.</summary>
    public static readonly AvoidSnapshot Empty = new(new Dictionary<uint, DateTimeOffset>(), new Dictionary<(uint, uint), DateTimeOffset>());

    internal AvoidSnapshot(IReadOnlyDictionary<uint, DateTimeOffset> worlds, IReadOnlyDictionary<(uint ItemId, uint WorldId), DateTimeOffset> items)
    {
        Worlds = worlds;
        Items = items;
    }

    /// <summary>Unreachable worlds, each with the time it was marked.</summary>
    public IReadOnlyDictionary<uint, DateTimeOffset> Worlds { get; }

    /// <summary>Items not there on a world, each with the time of the latest mark.</summary>
    public IReadOnlyDictionary<(uint ItemId, uint WorldId), DateTimeOffset> Items { get; }

    /// <summary>True when nothing is skipped.</summary>
    public bool IsEmpty => Worlds.Count == 0 && Items.Count == 0;

    /// <summary>The fetched listings without those on an unreachable world or for an item not there on that world.</summary>
    public IReadOnlyList<ItemListings> Filter(IReadOnlyList<ItemListings> listings)
    {
        ArgumentNullException.ThrowIfNull(listings);
        if (IsEmpty)
            return listings;
        return listings
            .Select(item => item with
            {
                Listings = item.Listings.Where(l => !Worlds.ContainsKey(l.WorldId) && !Items.ContainsKey((l.ItemId, l.WorldId))).ToList(),
            })
            .ToList();
    }
}

/// <summary>
/// The "Not there" and "World unreachable" marks of each list, remembered for <see cref="Lifetime"/> from the mark. In memory
/// only. The caller gives the time. Thread safe.
/// </summary>
public sealed class AvoidMemory
{
    /// <summary>How long a mark is remembered.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly object gate = new();
    private readonly Dictionary<(string List, uint WorldId), DateTimeOffset> worlds = [];
    private readonly Dictionary<(string List, uint ItemId, uint WorldId), DateTimeOffset> items = [];
    private readonly Dictionary<string, int> clears = [];

    /// <summary>Remembers, or refreshes, that a world cannot be reached.</summary>
    public void MarkWorld(string listKey, uint worldId, DateTimeOffset now)
    {
        lock (gate)
            worlds[(listKey, worldId)] = now;
    }

    /// <summary>Remembers, or refreshes, that an item is not there on a world.</summary>
    public void MarkItem(string listKey, uint itemId, uint worldId, DateTimeOffset now)
    {
        lock (gate)
            items[(listKey, itemId, worldId)] = now;
    }

    /// <summary>Forgets an unreachable world.</summary>
    public void ForgetWorld(string listKey, uint worldId)
    {
        lock (gate)
            worlds.Remove((listKey, worldId));
    }

    /// <summary>Forgets an item that was not there on a world.</summary>
    public void ForgetItem(string listKey, uint itemId, uint worldId)
    {
        lock (gate)
            items.Remove((listKey, itemId, worldId));
    }

    /// <summary>
    /// What to record after a click on a "Not there" entry, going by the marks as they are now: a new mark remembers the item on the
    /// world (again), and taking the last one back forgets it. Taking one of several back changes nothing, the time included.
    /// </summary>
    public void Record(string listKey, MissingStacks marks, uint itemId, uint worldId, bool marked, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(marks);
        if (marked)
            MarkItem(listKey, itemId, worldId, now);
        else if (!marks.AnyMarked(worldId, itemId))
            ForgetItem(listKey, itemId, worldId);
    }

    /// <summary>Forgets everything for a list and counts it in <see cref="ClearCount"/>.</summary>
    public void Clear(string listKey)
    {
        lock (gate)
        {
            foreach (var key in worlds.Keys.Where(k => k.List == listKey).ToList())
                worlds.Remove(key);
            foreach (var key in items.Keys.Where(k => k.List == listKey).ToList())
                items.Remove(key);
            clears[listKey] = clears.GetValueOrDefault(listKey) + 1;
        }
    }

    /// <summary>How many times the list has been cleared, so each of its windows can drop its own marks.</summary>
    public int ClearCount(string listKey)
    {
        lock (gate)
            return clears.GetValueOrDefault(listKey);
    }

    /// <summary>What is still remembered for a list at <paramref name="now"/>. Marks that have run out are dropped.</summary>
    public AvoidSnapshot Snapshot(string listKey, DateTimeOffset now)
    {
        lock (gate)
        {
            foreach (var key in worlds.Where(w => now - w.Value >= Lifetime).Select(w => w.Key).ToList())
                worlds.Remove(key);
            foreach (var key in items.Where(i => now - i.Value >= Lifetime).Select(i => i.Key).ToList())
                items.Remove(key);
            return new AvoidSnapshot(
                worlds.Where(w => w.Key.List == listKey).ToDictionary(w => w.Key.WorldId, w => w.Value),
                items.Where(i => i.Key.List == listKey).ToDictionary(i => (i.Key.ItemId, i.Key.WorldId), i => i.Value));
        }
    }
}
