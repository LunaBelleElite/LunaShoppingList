namespace LunaShoppingList.Core;

/// <summary>
/// The stacks on a route that the player found were no longer for sale, and the follow-up search for what they leave short.
/// Marks are kept by listing (<see cref="StackKey"/>), not by route line, so they survive the route being planned again. Identical
/// listings are counted: among identical stacks on one line, the first ones read as marked.
/// Not thread safe.
/// </summary>
public sealed class MissingStacks
{
    private readonly Dictionary<StackKey, int> marks = [];

    /// <summary>Stacks marked in total, including any no longer on the route shown.</summary>
    public int MarkedCount => marks.Values.Sum();

    /// <summary>Whether the stack at <paramref name="stackIndex"/> of the line's <see cref="RouteLine.Stacks"/> is marked.</summary>
    public bool IsMarked(uint worldId, RouteLine line, int stackIndex)
    {
        ArgumentNullException.ThrowIfNull(line);
        var key = Key(worldId, line, stackIndex);
        var identicalBefore = 0;
        for (var i = 0; i < stackIndex; i++)
            if (Key(worldId, line, i) == key)
                identicalBefore++;
        return identicalBefore < marks.GetValueOrDefault(key);
    }

    /// <summary>How many of the line's stacks are marked.</summary>
    public int MarkedOnLine(uint worldId, RouteLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Enumerable.Range(0, line.Stacks.Count).Count(i => IsMarked(worldId, line, i));
    }

    /// <summary>Marks one stack of a line. A stack that already reads as marked is left alone.</summary>
    public void Mark(uint worldId, RouteLine line, int stackIndex)
    {
        if (IsMarked(worldId, line, stackIndex))
            return;
        var key = Key(worldId, line, stackIndex);
        marks[key] = marks.GetValueOrDefault(key) + 1;
    }

    /// <summary>Marks every stack of a line.</summary>
    public void MarkLine(uint worldId, RouteLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        for (var i = 0; i < line.Stacks.Count; i++)
            Mark(worldId, line, i);
    }

    /// <summary>Takes one mark back from a stack that reads as marked.</summary>
    public void Unmark(uint worldId, RouteLine line, int stackIndex)
    {
        if (!IsMarked(worldId, line, stackIndex))
            return;
        var key = Key(worldId, line, stackIndex);
        // A re-plan can leave fewer of a listing on the line than are marked. The excess goes first, so the click shows.
        var left = Math.Min(marks[key], OnLine(worldId, line, key)) - 1;
        if (left > 0)
            marks[key] = left;
        else
            marks.Remove(key);
    }

    /// <summary>Takes back every mark on the listings the line has, so none of its stacks reads as marked.</summary>
    public void UnmarkLine(uint worldId, RouteLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        for (var i = 0; i < line.Stacks.Count; i++)
            marks.Remove(Key(worldId, line, i));
    }

    /// <summary>The line's distinct listings in line order, with how many of each it has and how many are marked.</summary>
    public IReadOnlyList<LineListing> ListingsOnLine(uint worldId, RouteLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Enumerable.Range(0, line.Stacks.Count)
            .GroupBy(i => Key(worldId, line, i))
            .Select(g => new LineListing(g.First(), g.Count(), Math.Min(g.Count(), marks.GetValueOrDefault(g.Key))))
            .ToList();
    }

    /// <summary>
    /// One click on the entry of a listing: marks one more of it, or takes all its marks back when every one on the line is
    /// marked. True when it marked.
    /// </summary>
    public bool Toggle(uint worldId, RouteLine line, int stackIndex)
    {
        ArgumentNullException.ThrowIfNull(line);
        var key = Key(worldId, line, stackIndex);
        var marked = marks.GetValueOrDefault(key);
        if (marked >= OnLine(worldId, line, key))
        {
            marks.Remove(key);
            return false;
        }

        marks[key] = marked + 1;
        return true;
    }

    /// <summary>Every mark, one entry each: what another window's search carries so these listings are not offered again.</summary>
    public IReadOnlyList<StackKey> Marked => marks.SelectMany(m => Enumerable.Repeat(m.Key, m.Value)).ToList();

    /// <summary>Drops every mark.</summary>
    public void Clear() => marks.Clear();

    /// <summary>
    /// The search for what the marks leave short on <paramref name="route"/>. Per item: the marked units, but never more than the
    /// item is short once the marked stacks still on the route are taken off what the route buys. The listings left out are
    /// <paramref name="carried"/> (from earlier rounds), plus, for each item with marks, every marked listing and every listing the
    /// route buys, a listing that is both counting once.
    /// </summary>
    public MissingSearch BuildSearch(RouteSummary route, IReadOnlyList<StackKey>? carried = null)
    {
        ArgumentNullException.ThrowIfNull(route);
        var onRoute = new Dictionary<StackKey, int>();
        foreach (var world in route.Worlds)
            foreach (var line in world.Lines)
                for (var i = 0; i < line.Stacks.Count; i++)
                {
                    var key = Key(world.WorldId, line, i);
                    onRoute[key] = onRoute.GetValueOrDefault(key) + 1;
                }

        var requirements = new List<Requirement>();
        foreach (var item in route.Items.OrderBy(i => i.ItemId))
        {
            long marked = 0, markedOnRoute = 0;
            foreach (var (key, count) in marks)
            {
                if (key.ItemId != item.ItemId)
                    continue;
                marked += (long)key.Quantity * count;
                markedOnRoute += (long)key.Quantity * Math.Min(count, onRoute.GetValueOrDefault(key));
            }

            var units = Math.Min(marked, Math.Max(0, item.Needed - (item.Bought - markedOnRoute)));
            if (units > 0)
                requirements.Add(new Requirement(item.ItemId, (int)units));
        }

        var markedItems = marks.Keys.Select(k => k.ItemId).ToHashSet();
        var leaveOut = new List<StackKey>(carried ?? []);
        foreach (var key in marks.Keys.Union(onRoute.Keys.Where(k => markedItems.Contains(k.ItemId))))
        {
            var count = Math.Max(marks.GetValueOrDefault(key), onRoute.GetValueOrDefault(key));
            leaveOut.AddRange(Enumerable.Repeat(key, count));
        }

        return new MissingSearch(requirements, leaveOut);
    }

    /// <summary>
    /// The fetched listings without those in <paramref name="leaveOut"/>: each entry removes at most one matching listing. Of
    /// identical listings the newest review goes first, so a twin too old to be offered is not the one taken.
    /// </summary>
    public static IReadOnlyList<ItemListings> Without(IReadOnlyList<ItemListings> listings, IReadOnlyList<StackKey> leaveOut)
    {
        ArgumentNullException.ThrowIfNull(listings);
        ArgumentNullException.ThrowIfNull(leaveOut);
        var toRemove = leaveOut.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
        var result = new List<ItemListings>(listings.Count);
        foreach (var item in listings)
        {
            var gone = new HashSet<int>();
            foreach (var i in Enumerable.Range(0, item.Listings.Count).OrderByDescending(i => item.Listings[i].LastReview))
            {
                var l = item.Listings[i];
                var key = new StackKey(l.ItemId, l.WorldId, l.PricePerUnit, l.Quantity, l.Hq);
                if (toRemove.GetValueOrDefault(key) <= 0)
                    continue;
                toRemove[key]--;
                gone.Add(i);
            }

            result.Add(item with { Listings = item.Listings.Where((_, i) => !gone.Contains(i)).ToList() });
        }

        return result;
    }

    private static int OnLine(uint worldId, RouteLine line, StackKey key)
        => Enumerable.Range(0, line.Stacks.Count).Count(i => Key(worldId, line, i) == key);

    private static StackKey Key(uint worldId, RouteLine line, int stackIndex)
    {
        var step = line.Stacks[stackIndex];
        return new StackKey(line.ItemId, worldId, step.UnitPrice, step.Quantity, step.Hq);
    }
}
