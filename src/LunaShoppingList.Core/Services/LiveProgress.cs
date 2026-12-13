using System.Globalization;

namespace LunaShoppingList.Core;

/// <summary>
/// Follows one build's progress as the player buys: nothing is re-priced or re-planned, only counted. Make a new one for every
/// build and call <see cref="Observe"/> for every recorded item on a timer (every frame, or at most 250 ms apart), whether or not
/// it is on screen: the world an arrival counts for is the one the player is on when it is first seen, a count only ticks or
/// finishes anything once a later call sees it still there after <see cref="SettleTime"/>, and a record's first change is only
/// judged once a call <see cref="MoveSkew"/> later has seen the bags.
/// <para>
/// With "Buy only what I lack" off, what you have is what was gained since the build: the change in bags and crystals plus the
/// change in each saddlebag and retainer record. With it on, it is what you hold now, except that changes in the Allagan Tools
/// figure after the build are not trusted (it can lag or go away); only this plugin's own records follow the count.
/// </para>
/// <para>
/// A record is only as old as the last visit, so the first fresh read of each one after the build is split: the part matched by
/// the bags moving the opposite way within <see cref="MoveSkew"/> is a move (an entrust or a withdrawal), the rest is what was
/// there all along (a revelation, not a gain). Changes after that read are moves and count. A record that stops being reported
/// keeps its last count.
/// </para>
/// <para>
/// Done stays done, and ticked worlds and stacks stay ticked, even if the count later falls (owner ruling, 2026-12-12). Both only
/// happen from a count that has held for <see cref="SettleTime"/>, and the route only ticks from a count above the highest one
/// already counted, so the same units going out and back cannot tick anything twice.
/// </para>
/// Not thread safe.
/// </summary>
public sealed class LiveProgress
{
    private sealed class Store(ulong id, StoredCount first, bool revealed)
    {
        public ulong Id { get; } = id;

        /// <summary>The stamp of the build's record, compared to spot the first fresh read.</summary>
        public DateTimeOffset Stamp { get; } = first.CapturedUtc;

        /// <summary>The count later counts are compared with: the build's, corrected by what the first fresh read revealed.</summary>
        public long Base { get; set; } = first.Count;

        /// <summary>The last count reported.</summary>
        public long Last { get; set; } = first.Count;

        /// <summary>True once the first fresh read has been judged (or the store was first seen after the build).</summary>
        public bool Revealed { get; set; } = revealed;

        /// <summary>A first fresh read waiting to be judged: its count, when it showed, and the bags before it.</summary>
        public (long Count, DateTimeOffset Seen, long BagsBefore)? Fresh { get; set; }
    }

    private sealed class Tracked
    {
        public Tracked(BuildRecord record)
        {
            Record = record;
            Stores = record.AtBuild.Stores.ToDictionary(s => s.Store, s => new Store(s.Store, s, false));
            if (record.AtBuild is { Total: long total, OnPerson: long bags })
                Surplus = Math.Max(0, total - bags - record.AtBuild.Stores.Sum(s => s.Count));
        }

        public BuildRecord Record { get; }

        public Dictionary<ulong, Store> Stores { get; }

        /// <summary>Recent bag counts, oldest first: the newest one at least <see cref="MoveSkew"/> old, and everything since.</summary>
        public List<(DateTimeOffset At, long Count)> Bags { get; } = [];

        /// <summary>
        /// Box on: what the Allagan Tools figure added over this plugin's own retainer records at the build (null until known). Its
        /// later changes are not followed; only a retainer record revealing what it already counted takes from it.
        /// </summary>
        public long? Surplus { get; set; }

        /// <summary>The settled arrivals by the world the player stood on when each first showed (0 = not known), oldest first.</summary>
        public List<(uint World, int Units)> Credits { get; } = [];

        /// <summary>The highest settled arrival count: the sum of <see cref="Credits"/>.</summary>
        public int High { get; set; }

        /// <summary>A count above <see cref="High"/> not yet held for <see cref="SettleTime"/>: the value, where it first showed and when.</summary>
        public (int Units, uint World, DateTimeOffset Since)? Pending { get; set; }

        /// <summary>When the count last reached the list quantity, while it has stayed there.</summary>
        public DateTimeOffset? FullSince { get; set; }

        public bool Done { get; set; }

        public DateTimeOffset? LastAt { get; set; }

        /// <summary>A clock set back moves every remembered time back with it, so waits are still measured from the last call.</summary>
        public void Follow(DateTimeOffset at)
        {
            if (LastAt is { } last && at < last)
            {
                var by = at - last;
                if (Pending is { } p)
                    Pending = (p.Units, p.World, p.Since + by);
                if (FullSince is { } full)
                    FullSince = full + by;
                for (var i = 0; i < Bags.Count; i++)
                    Bags[i] = (Bags[i].At + by, Bags[i].Count);
                foreach (var store in Stores.Values)
                    if (store.Fresh is { } f)
                        store.Fresh = (f.Count, f.Seen + by, f.BagsBefore);
            }

            LastAt = at;
        }
    }

    private sealed class Ticks(int count)
    {
        public bool[] Stacks { get; } = new bool[count];

        public int Units { get; set; }
    }

    /// <summary>
    /// How long a count has to hold before it ticks the route or finishes the item. The bags and a retainer's record are not read
    /// at the same moment, so moving items between them shows a short rise or fall that never happened.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How far apart the bags and a record may show the same move. Both are read about once a second, so one can show it up to
    /// about a second before the other.
    /// </summary>
    public static readonly TimeSpan MoveSkew = TimeSpan.FromSeconds(1.5);

    private readonly bool onlyWhatILack;
    private readonly Dictionary<uint, Tracked> items;
    private readonly Dictionary<(uint World, uint Item, int Quantity, string Stacks), Ticks> ticks = [];

    /// <summary>Starts following a build. <paramref name="onlyWhatILack"/> is the box as it was when the build started.</summary>
    public LiveProgress(bool onlyWhatILack, IEnumerable<BuildRecord> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        this.onlyWhatILack = onlyWhatILack;
        this.items = items.ToDictionary(r => r.ItemId, r => new Tracked(r));
    }

    /// <summary>
    /// Takes the counts of one item as they are now. Returns null, meaning show nothing, for an item the build did not record,
    /// and, unless the item is already done, for counts of another character and while the count is unknown. A count at the list
    /// quantity is <see cref="ItemProgress.Done"/> only once it has held for <see cref="SettleTime"/>; from then on the item is
    /// returned as done whatever the counts say.
    /// </summary>
    /// <param name="itemId">Item row id.</param>
    /// <param name="now">The counts now.</param>
    /// <param name="currentWorld">The world the player is on, or null when not known.</param>
    /// <param name="at">The time now.</param>
    public ItemProgress? Observe(uint itemId, OwnedReading now, uint? currentWorld, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(now);
        if (!items.TryGetValue(itemId, out var item))
            return null;

        item.Follow(at);
        var (record, total) = (item.Record, (int)Math.Min((long)item.Record.Needed + item.Record.Held, int.MaxValue));
        if (Count(item, now, at) is not long counted)
        {
            // A wait for a route tick survives the gap (zoning), so the arrival keeps the world it first showed on.
            item.FullSince = null;
            return item.Done ? new ItemProgress(itemId, total, total) : null;
        }

        var have = (int)Math.Clamp(counted, 0, total);
        Settle(item, (int)Math.Max(0, (long)have - record.Held), currentWorld ?? 0, at);
        if (have < total)
            item.FullSince = null;
        else if (at - (item.FullSince ??= at) >= SettleTime)
            item.Done = true;

        return item.Done ? new ItemProgress(itemId, total, total) : new ItemProgress(itemId, have, total, Confirmed: false);
    }

    private long? Count(Tracked item, OwnedReading now, DateTimeOffset at)
    {
        var atBuild = item.Record.AtBuild;
        if (now.Character == 0 || now.Character != atBuild.Character || now.OnPerson is not long bags)
            return null;
        if (!onlyWhatILack && atBuild.OnPerson is null)
            return null;

        Remember(item, bags, at);
        foreach (var s in now.Stores)
        {
            if (!item.Stores.TryGetValue(s.Store, out var store))
            {
                item.Stores[s.Store] = new Store(s.Store, s, true);
                Reveal(item, s.Store, s.Count);
                continue;
            }

            store.Last = s.Count;
            if (store.Revealed || store.Fresh is not null || s.CapturedUtc == store.Stamp)
                continue;
            if (s.Count == store.Base)
                store.Revealed = true;
            else
                store.Fresh = (s.Count, at, BagsAt(item, at - MoveSkew));
        }

        foreach (var store in item.Stores.Values)
        {
            if (store.Fresh is not { } fresh || at - fresh.Seen < MoveSkew)
                continue;
            var change = fresh.Count - store.Base;
            var bagsMoved = bags - fresh.BagsBefore;
            var moved = Math.Sign(bagsMoved) == -Math.Sign(change) ? Math.Sign(change) * Math.Min(Math.Abs(change), Math.Abs(bagsMoved)) : 0;
            store.Base = fresh.Count - moved;
            store.Revealed = true;
            store.Fresh = null;
            Reveal(item, store.Id, change - moved);
        }

        // While a first fresh read waits to be judged, it is taken whichever way counts less.
        if (onlyWhatILack)
        {
            item.Surplus ??= Math.Max(0, (now.Total ?? bags) - bags - now.Stores.Sum(s => s.Count));
            var surplus = item.Surplus.Value;
            foreach (var store in item.Stores.Values)
                if (store is { Fresh: { } f } && store.Id != OwnedReading.SaddlebagStore && f.Count > store.Base)
                    surplus = Math.Max(0, surplus - (f.Count - store.Base));
            return bags + item.Stores.Values.Sum(s => s.Last) + surplus;
        }

        var gained = bags - atBuild.OnPerson!.Value;
        foreach (var store in item.Stores.Values)
            gained += store.Fresh is null ? store.Last - store.Base : Math.Min(0, store.Last - store.Base);
        return gained;
    }

    private static void Remember(Tracked item, long bags, DateTimeOffset at)
    {
        if (item.Bags.Count == 0 && item.Record.AtBuild.OnPerson is long before)
            item.Bags.Add((at - MoveSkew, before));
        item.Bags.Add((at, bags));
        while (item.Bags.Count > 1 && item.Bags[1].At <= at - MoveSkew)
            item.Bags.RemoveAt(0);
    }

    private static long BagsAt(Tracked item, DateTimeOffset when)
    {
        var found = item.Bags[0].Count;
        foreach (var (at, count) in item.Bags)
            if (at <= when)
                found = count;
        return found;
    }

    /// <summary>Box on: a retainer record revealing units takes them from what Allagan Tools added, so they count once.</summary>
    private void Reveal(Tracked item, ulong store, long units)
    {
        if (onlyWhatILack && store != OwnedReading.SaddlebagStore && item.Surplus is long surplus && surplus > 0)
            item.Surplus = Math.Max(0, surplus - units);
    }

    private static void Settle(Tracked item, int arrived, uint world, DateTimeOffset at)
    {
        if (arrived <= item.High)
        {
            item.Pending = null;
            return;
        }

        if (item.Pending is not { } pending || pending.Units != arrived)
            item.Pending = pending = (arrived, world, at);
        if (at - pending.Since < SettleTime)
            return;

        item.Pending = null;
        item.Credits.Add((pending.World, arrived - item.High));
        item.High = arrived;
    }

    /// <summary>
    /// What is done on the route being shown (hand edits included), by world id, as of the last <see cref="Observe"/> of each
    /// item. Settled arrivals go first to the worlds the player was on when they showed; the rest fills the route in its own
    /// order. A done item ticks its lines at once. Ticked stacks stay ticked for as long as the line is unchanged.
    /// With <paramref name="creditedWorldsOnly"/>, nothing spills: an arrival ticks only lines on the world it was first seen on,
    /// and one on an unknown world or a world not on the route ticks nothing.
    /// </summary>
    public IReadOnlyDictionary<uint, WorldProgress> Route(RouteSummary route, bool creditedWorldsOnly = false)
    {
        ArgumentNullException.ThrowIfNull(route);
        var got = new Dictionary<(uint Item, uint World), int>();
        var lines = route.Worlds.SelectMany(w => w.Lines.Select(l => (w.WorldId, Line: l))).ToList();
        foreach (var (itemId, item) in items)
        {
            var left = item.High;
            var mine = lines.Where(l => l.Line.ItemId == itemId).ToList();
            foreach (var (world, units) in item.Credits)
                foreach (var (_, line) in mine.Where(l => l.WorldId == world))
                    Give(world, line, units);
            if (!creditedWorldsOnly)
                foreach (var (world, line) in mine)
                    Give(world, line, int.MaxValue);

            void Give(uint world, RouteLine line, int most)
            {
                var had = got.GetValueOrDefault((itemId, world));
                var give = Math.Min(Math.Min(most, left), line.Quantity - had);
                got[(itemId, world)] = had + give;
                left -= give;
            }
        }

        return route.Worlds.ToDictionary(w => w.WorldId, w =>
        {
            var done = w.Lines.Select(l => Line(w.WorldId, l, got)).ToList();
            return new WorldProgress(w.WorldId, done.All(l => l.Done), done);
        });
    }

    private LineProgress Line(uint worldId, RouteLine line, Dictionary<(uint Item, uint World), int> got)
    {
        var itemDone = items.TryGetValue(line.ItemId, out var item) && item.Done;
        var units = itemDone ? line.Quantity : got.GetValueOrDefault((line.ItemId, worldId));
        var done = itemDone || units >= line.Quantity;

        var key = (worldId, line.ItemId, line.Quantity, string.Join(',', line.StackSizes));
        if (!ticks.TryGetValue(key, out var ticked))
            ticks[key] = ticked = new Ticks(line.StackSizes.Count);
        if (done)
            Array.Fill(ticked.Stacks, true);
        else if (units != ticked.Units)
            Tick(line.StackSizes, ticked.Stacks, units);
        ticked.Units = units;

        return new LineProgress(line.ItemId, units, done, ticked.Stacks.ToArray());
    }

    /// <summary>
    /// Adds to <paramref name="ticked"/> the unticked stacks that make the most of what arrived beyond the stacks already ticked
    /// without going over it; among equal fits, the one taking the largest stacks first.
    /// </summary>
    private static void Tick(IReadOnlyList<int> sizes, bool[] ticked, int units)
    {
        var budget = (long)units;
        for (var i = 0; i < sizes.Count; i++)
            if (ticked[i])
                budget -= sizes[i];
        var open = Enumerable.Range(0, sizes.Count).Where(i => !ticked[i] && sizes[i] > 0 && sizes[i] <= budget)
            .OrderByDescending(i => sizes[i]).ToList();
        if (open.Count == 0)
            return;
        var most = (int)Math.Min(budget, open.Sum(i => (long)sizes[i]));

        // reach[k][s]: some of open[k..] add up to exactly s.
        var reach = new bool[open.Count + 1][];
        reach[open.Count] = new bool[most + 1];
        reach[open.Count][0] = true;
        for (var k = open.Count - 1; k >= 0; k--)
        {
            var (next, size) = (reach[k + 1], sizes[open[k]]);
            var here = (bool[])next.Clone();
            for (var s = size; s <= most; s++)
                here[s] |= next[s - size];
            reach[k] = here;
        }

        var target = most;
        while (!reach[0][target])
            target--;
        for (var k = 0; k < open.Count; k++)
        {
            var size = sizes[open[k]];
            if (size > target || !reach[k + 1][target - size])
                continue;
            ticked[open[k]] = true;
            target -= size;
        }
    }

    /// <summary>The words for one item, e.g. "have 180 of 300, 120 to go".</summary>
    public static string Text(bool onlyWhatILack, ItemProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var verb = onlyWhatILack ? "have" : "got";
        var count = string.Format(CultureInfo.InvariantCulture, "{0} {1:N0} of {2:N0}", verb, progress.Have, progress.Total);
        return progress.Done
            ? "done, " + count
            : string.Format(CultureInfo.InvariantCulture, "{0}, {1:N0} to go", count, progress.ToGo);
    }
}
