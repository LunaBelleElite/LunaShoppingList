using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// QA pass lsl-missing-qa (2026-12-13): attacks on the "not there" marks. Each test says what it guards. Tests named
/// CHARACTERIZATION record current behaviour that the window has to live with; they do not endorse it.
/// </summary>
public class MissingStacksAdversarialTests
{
    private const uint Item = 100;
    private const uint Other = 200;

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly WorldInfo Alpha = new(1, "Alpha", "Aaa", "R1", "Aaa", true);
    private static readonly WorldInfo Beta = new(2, "Beta", "Aaa", "R1", "Aaa", true);

    private sealed class Worlds : IWorldData
    {
        public WorldInfo? CurrentWorld => Alpha;
        public WorldInfo? HomeWorld => Alpha;
        public IReadOnlyList<WorldInfo> AllWorlds { get; } = [Alpha, Beta];
    }

    /// <summary>A market that never changes: the worst case, where every listing marked as gone is still reported.</summary>
    private sealed class Market(IReadOnlyList<Listing> listings) : IUniversalisClient
    {
        public IReadOnlyList<Listing> Listings { get; } = listings;

        public Task<IReadOnlyList<UniversalisDataCenter>> GetDataCentersAsync(CancellationToken ct)
            => Task.FromResult<IReadOnlyList<UniversalisDataCenter>>([new("Aaa", "R1", [1, 2])]);

        public Task<IReadOnlyList<ItemListings>> GetListingsAsync(IReadOnlyCollection<uint> itemIds, string scope, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ItemListings>>(
                itemIds.Select(id => new ItemListings(id, Listings.Where(l => l.ItemId == id).ToList())).ToList());
    }

    private static Listing L(uint item, WorldInfo w, int price, int qty, bool hq = false, int ageDays = 0)
        => new(item, w.Id, w.Name, price, qty, hq, T0.AddDays(-ageDays));

    private static Task<OfferBook> Fetch(Market market, IReadOnlyList<Requirement> need, IReadOnlyList<StackKey>? leaveOut = null, ListingFilter? filter = null)
        => new ShoppingListService(new Worlds(), market)
            .BuildOfferBookAsync(need, TravelScopeKind.CrossWorld, new ExclusionState(), null, default, filter, leaveOut);

    private static RouteSummary Plan(OfferBook book)
        => RouteSummarizer.Summarize(book, Suggester.Suggest(book, SuggestionMode.Cheapest));

    private static RouteSummary PlanOf(OfferBook book, params (uint Item, WorldInfo World, int Quantity)[] lines)
        => RouteSummarizer.Summarize(book, lines.Select(l => new AllocationLine(l.Item, l.World.Id, l.Quantity)).ToList());

    private static RouteLine LineOf(RouteSummary route, WorldInfo w, uint item = Item)
        => route.Worlds.Single(x => x.WorldId == w.Id).Lines.Single(x => x.ItemId == item);

    private static StackKey KeyOf(Listing l) => new(l.ItemId, l.WorldId, l.PricePerUnit, l.Quantity, l.Hq);

    private static StackKey KeyOf(RouteLine line, uint world, PriceStep s) => new(line.ItemId, world, s.UnitPrice, s.Quantity, s.Hq);

    private static Dictionary<StackKey, int> Count(IEnumerable<StackKey> keys)
        => keys.GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());

    private static int OfferedCount(OfferBook book, StackKey k)
        => book.Items.Where(i => i.ItemId == k.ItemId)
            .SelectMany(i => i.Worlds).Where(w => w.WorldId == k.WorldId)
            .SelectMany(w => w.Steps).Count(s => s.UnitPrice == k.UnitPrice && s.Quantity == k.Quantity && s.Hq == k.Hq);

    // ---- HQ and NQ twins ----

    [Fact]
    public async Task HqAndNqTwins_MarkingOneLeavesTheOtherOnOffer()
    {
        var market = new Market([L(Item, Alpha, 10, 20), L(Item, Alpha, 10, 20, hq: true)]);
        var route = Plan(await Fetch(market, [new(Item, 20)]));
        var line = LineOf(route, Alpha);
        var bought = Assert.Single(line.Stacks).Hq;
        var marks = new MissingStacks();
        marks.MarkLine(Alpha.Id, line);

        var search = marks.BuildSearch(route);
        var again = await Fetch(market, search.Requirements, search.LeaveOut);

        var left = Assert.Single(Assert.Single(Assert.Single(again.Items).Worlds).Steps);
        Assert.Equal(!bought, left.Hq);
    }

    // ---- Identical listings ----

    // Three identical listings, two on the route, one marked: both route ones are left out and the third is still offered.
    [Fact]
    public async Task ThreeIdenticalListings_TheOneNotOnTheRouteIsStillOffered()
    {
        var market = new Market([L(Item, Alpha, 10, 20), L(Item, Alpha, 10, 20), L(Item, Alpha, 10, 20)]);
        var route = PlanOf(await Fetch(market, [new(Item, 40)]), (Item, Alpha, 40));
        var marks = new MissingStacks();
        marks.Mark(Alpha.Id, LineOf(route, Alpha), 0);

        var search = marks.BuildSearch(route);
        var again = await Fetch(market, search.Requirements, search.LeaveOut);

        Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
        Assert.Equal(1, OfferedCount(again, KeyOf(market.Listings[0])));
    }

    // Finding (lsl-missing-qa): two marks, the plan then changed to buy one of the pair. "Take the mark back" on the one line
    // shown has to work in one go; today the line keeps reading "not there" until it is asked twice.
    [Fact]
    public void Unmark_AfterAPlanChangeLeftOneOfTwoMarkedTwins_ClearsTheStackShown()
    {
        var two = new RouteLine(Item, 40, 400, 10, 10, T0) { Stacks = [new(10, 20, false, T0), new(10, 20, false, T0)], StackSizes = [20, 20] };
        var one = new RouteLine(Item, 20, 200, 10, 10, T0) { Stacks = [new(10, 20, false, T0)], StackSizes = [20] };
        var marks = new MissingStacks();
        marks.MarkLine(Alpha.Id, two);

        marks.Unmark(Alpha.Id, one, 0);

        Assert.False(marks.IsMarked(Alpha.Id, one, 0));
    }

    // Identical stacks cannot be told apart, so Mark on the second of a pair marks the FIRST, and Mark on the same index again
    // marks the second listing rather than doing nothing. The window's menu does not call it this way: it has one entry per
    // distinct listing (ListingsOnLine and Toggle).
    [Fact]
    public void CHARACTERIZATION_MarkingTheSecondOfTwoTwinsTwice_MarksBoth()
    {
        var line = new RouteLine(Item, 40, 400, 10, 10, T0) { Stacks = [new(10, 20, false, T0), new(10, 20, false, T0)], StackSizes = [20, 20] };
        var marks = new MissingStacks();

        marks.Mark(Alpha.Id, line, 1);
        Assert.Equal((true, false, 1), (marks.IsMarked(Alpha.Id, line, 0), marks.IsMarked(Alpha.Id, line, 1), marks.MarkedCount));

        marks.Mark(Alpha.Id, line, 1);
        Assert.Equal((true, true, 2), (marks.IsMarked(Alpha.Id, line, 0), marks.IsMarked(Alpha.Id, line, 1), marks.MarkedCount));
    }

    // ---- Repeat marking ----

    [Fact]
    public async Task MarkAndUnmarkRepeatedly_EndsWhereItStarted()
    {
        var market = new Market([L(Item, Alpha, 10, 20), L(Item, Alpha, 10, 20), L(Item, Beta, 11, 30)]);
        var route = PlanOf(await Fetch(market, [new(Item, 70)]), (Item, Alpha, 40), (Item, Beta, 30));
        var marks = new MissingStacks();

        for (var round = 0; round < 3; round++)
        {
            foreach (var w in route.Worlds)
                foreach (var line in w.Lines)
                {
                    marks.MarkLine(w.WorldId, line);
                    marks.MarkLine(w.WorldId, line);
                }

            Assert.Equal(3, marks.MarkedCount);
            Assert.Equal(new[] { new Requirement(Item, 70) }, marks.BuildSearch(route).Requirements);
            Assert.Equal(3, marks.BuildSearch(route).LeaveOut.Count);

            foreach (var w in route.Worlds)
                foreach (var line in w.Lines)
                {
                    marks.UnmarkLine(w.WorldId, line);
                    marks.UnmarkLine(w.WorldId, line);
                }

            Assert.Equal(0, marks.MarkedCount);
            Assert.Empty(marks.BuildSearch(route).Requirements);
            Assert.Empty(marks.BuildSearch(route).LeaveOut);
        }
    }

    // ---- One item over two worlds ----

    // Need 100: 60 on Alpha, 70 on Beta, so 30 spare. Losing Alpha's 60 leaves 70, 30 short; losing both is 100 short, not 130.
    [Theory]
    [InlineData(true, false, 30)]
    [InlineData(false, true, 40)]
    [InlineData(true, true, 100)]
    public async Task AnItemOnTwoWorlds_AsksForWhatIsShortNotWhatWasMarked(bool alpha, bool beta, int asked)
    {
        var market = new Market([L(Item, Alpha, 10, 60), L(Item, Beta, 11, 70)]);
        var route = PlanOf(await Fetch(market, [new(Item, 100)]), (Item, Alpha, 60), (Item, Beta, 70));
        var marks = new MissingStacks();
        if (alpha)
            marks.MarkLine(Alpha.Id, LineOf(route, Alpha));
        if (beta)
            marks.MarkLine(Beta.Id, LineOf(route, Beta));

        Assert.Equal(new[] { new Requirement(Item, asked) }, marks.BuildSearch(route).Requirements);
    }

    // ---- Listing age together with leaving out ----

    [Theory]
    [InlineData(new[] { 30, 1 }, 1, 0)]    // old twin and fresh twin, fresh one marked: nothing usable is left
    [InlineData(new[] { 1, 30 }, 1, 0)]    // the same in the other fetch order
    [InlineData(new[] { 2, 1, 30 }, 1, 1)] // two fresh, one old: the fresh one not on the route stays
    [InlineData(new[] { 2, 1, 30 }, 2, 0)]
    public async Task AnAgeLimitAndLeftOutTwins_OnlyFreshListingsNotOnTheRouteRemain(int[] ages, int onRoute, int stillOffered)
    {
        var market = new Market(ages.Select(a => L(Item, Alpha, 10, 20, ageDays: a)).ToList());
        var filter = new ListingFilter(TimeSpan.FromDays(7), T0);
        var route = PlanOf(await Fetch(market, [new(Item, 20 * onRoute)], filter: filter), (Item, Alpha, 20 * onRoute));
        var marks = new MissingStacks();
        marks.MarkLine(Alpha.Id, LineOf(route, Alpha));

        var search = marks.BuildSearch(route);
        var again = await Fetch(market, search.Requirements, search.LeaveOut, filter);

        Assert.Equal(stillOffered, OfferedCount(again, KeyOf(market.Listings[0])));
    }

    // ---- Several rounds ----

    // Each round is a new window: its own marks, the previous search's leave-out list carried in. Against a market that never
    // changes, five identical listings must be offered exactly once each and then run out.
    [Fact]
    public async Task Rounds_FiveIdenticalListings_AreEachOfferedOnceThenRunOut()
    {
        var market = new Market(Enumerable.Range(0, 5).Select(_ => L(Item, Alpha, 10, 20)).ToList());
        var book = await Fetch(market, [new(Item, 20)]);
        IReadOnlyList<StackKey> carried = [];

        for (var round = 1; round <= 5; round++)
        {
            var route = Plan(book);
            Assert.Equal(20, LineOf(route, Alpha).Quantity);
            var marks = new MissingStacks();
            marks.MarkLine(Alpha.Id, LineOf(route, Alpha));
            var search = marks.BuildSearch(route, carried);

            Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
            Assert.Equal(round, search.LeaveOut.Count);
            carried = search.LeaveOut;
            book = await Fetch(market, search.Requirements, carried);
            Assert.Equal(5 - round, OfferedCount(book, KeyOf(market.Listings[0])));
        }

        Assert.Empty(Plan(book).Worlds);
    }

    // The window must not keep one MissingStacks across rounds AND carry the list: the earlier marks would be added twice.
    [Fact]
    public async Task CHARACTERIZATION_OneMarksObjectReusedAcrossRoundsWithACarriedList_LeavesOutTooMany()
    {
        var market = new Market(Enumerable.Range(0, 3).Select(_ => L(Item, Alpha, 10, 20)).ToList());
        var marks = new MissingStacks();
        var first = Plan(await Fetch(market, [new(Item, 20)]));
        marks.MarkLine(Alpha.Id, LineOf(first, Alpha));
        var one = marks.BuildSearch(first);
        var second = Plan(await Fetch(market, one.Requirements, one.LeaveOut));

        var two = marks.BuildSearch(second, one.LeaveOut);

        Assert.Equal(2, two.LeaveOut.Count); // one listing marked once: a fresh MissingStacks would give 2 only after marking the second
    }

    // Round two finds only 10 of the 30 asked. Marking those 10 asks for 10 again, not for the 20 never found.
    [Fact]
    public async Task CHARACTERIZATION_UnitsAnEarlierRoundCouldNotFindAreNotAskedForAgain()
    {
        var market = new Market([L(Item, Alpha, 10, 30), L(Item, Beta, 11, 10)]);
        var first = PlanOf(await Fetch(market, [new(Item, 30)]), (Item, Alpha, 30));
        var marks = new MissingStacks();
        marks.MarkLine(Alpha.Id, LineOf(first, Alpha));
        var one = marks.BuildSearch(first);
        var second = Plan(await Fetch(market, one.Requirements, one.LeaveOut));
        var later = new MissingStacks();
        later.MarkLine(Beta.Id, LineOf(second, Beta));

        Assert.Equal(new[] { new Requirement(Item, 10) }, later.BuildSearch(second, one.LeaveOut).Requirements);
    }

    // Seeded books full of twins, plans, random marks and unmarks, several rounds against an unchanging market.
    [Fact]
    public async Task RandomRounds_NeverRemoveMoreThanTheMarketHas_AndNeverAskForMoreThanMarkedOrShort()
    {
        var roundsRun = 0;
        for (var seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            var listings = new List<Listing>();
            foreach (var item in new[] { Item, Other })
                for (var i = random.Next(2, 14); i > 0; i--)
                    listings.Add(L(item, random.Next(2) == 0 ? Alpha : Beta, 10 + random.Next(2), 5 * random.Next(1, 4), random.Next(4) == 0, random.Next(3)));
            var market = new Market(listings);
            var inMarket = Count(listings.Select(KeyOf));
            var book = await Fetch(market, [new(Item, random.Next(1, 60)), new(Other, random.Next(1, 60))]);
            IReadOnlyList<StackKey> carried = [];

            for (var round = 0; round < 4; round++)
            {
                var at = $"seed {seed} round {round}";
                var route = random.Next(2) == 0 ? Plan(book) : RandomPlan(book, random);
                var marks = new MissingStacks();
                var marked = new Dictionary<uint, long>();
                var markedOnRoute = new List<StackKey>();
                foreach (var world in route.Worlds)
                    foreach (var line in world.Lines)
                    {
                        Assert.Equal(line.StackSizes, line.Stacks.Select(s => s.Quantity));
                        Assert.Equal(line.Cost, line.Stacks.Sum(s => (long)s.Quantity * s.UnitPrice));
                        for (var i = 0; i < line.Stacks.Count; i++)
                            if (random.Next(3) == 0)
                                marks.Mark(world.WorldId, line, i);
                        for (var i = 0; i < line.Stacks.Count; i++)
                            if (marks.IsMarked(world.WorldId, line, i))
                            {
                                marked[line.ItemId] = marked.GetValueOrDefault(line.ItemId) + line.Stacks[i].Quantity;
                                markedOnRoute.Add(KeyOf(line, world.WorldId, line.Stacks[i]));
                            }
                    }

                Assert.True(markedOnRoute.Count == marks.MarkedCount, at);
                var search = marks.BuildSearch(route, carried);

                var expected = route.Items
                    .Select(c => (c.ItemId, Units: Math.Min(marked.GetValueOrDefault(c.ItemId), Math.Max(0, c.Needed - (c.Bought - marked.GetValueOrDefault(c.ItemId))))))
                    .Where(x => x.Units > 0)
                    .Select(x => new Requirement(x.ItemId, (int)x.Units));
                Assert.Equal(expected, search.Requirements);

                var leftOut = Count(search.LeaveOut);
                var before = Count(carried);
                var onRoute = Count(route.Worlds.SelectMany(w => w.Lines.SelectMany(l => l.Stacks.Select(s => KeyOf(l, w.WorldId, s)))));
                var touched = markedOnRoute.Select(k => k.ItemId).ToHashSet();
                foreach (var key in inMarket.Keys.Union(leftOut.Keys))
                {
                    var want = before.GetValueOrDefault(key) + (touched.Contains(key.ItemId) ? onRoute.GetValueOrDefault(key) : 0);
                    Assert.True(leftOut.GetValueOrDefault(key) == want, $"{at}: {key} left out {leftOut.GetValueOrDefault(key)}, expected {want}");
                    Assert.True(leftOut.GetValueOrDefault(key) <= inMarket.GetValueOrDefault(key), $"{at}: {key} left out more than exist");
                }

                if (search.Requirements.Count == 0)
                    break;
                carried = search.LeaveOut;
                book = await Fetch(market, search.Requirements, carried);
                roundsRun++;
                foreach (var item in book.Items)
                    foreach (var key in inMarket.Keys.Where(k => k.ItemId == item.ItemId))
                        Assert.True(OfferedCount(book, key) == inMarket[key] - leftOut.GetValueOrDefault(key), $"{at}: offered count of {key}");
            }
        }

        Assert.True(roundsRun > 300, $"only {roundsRun} follow-up searches ran; the generator no longer exercises them");
    }

    private static RouteSummary RandomPlan(OfferBook book, Random random)
        => RouteSummarizer.Summarize(book, book.Items
            .SelectMany(i => i.Worlds.Where(_ => random.Next(3) > 0).Select(w => new AllocationLine(i.ItemId, w.WorldId, random.Next(1, w.UnitsForSale + 1))))
            .ToList());

    // ---- The second window's ticks ----

    private const ulong Me = 77;

    private static OwnedReading Bags(long bags) => new(Me, bags, bags, []);

    private static DateTimeOffset See(LiveProgress p, long bags, uint? world, DateTimeOffset at)
    {
        p.Observe(Item, Bags(bags), world, at);
        p.Observe(Item, Bags(bags), world, at.AddSeconds(60));
        return at.AddSeconds(120);
    }

    private static RouteSummary TwentyOn(params (WorldInfo World, int Price)[] lines)
        => new(lines.Select(l => new WorldRoute(l.World.Id, l.World.Name,
            [new RouteLine(Item, 20, 20 * l.Price, l.Price, l.Price, T0) { Stacks = [new(l.Price, 20, false, T0)], StackSizes = [20] }], 20 * l.Price)).ToList(), 0, []);

    // The window showing the follow-up search needs its OWN tracker, read when its search starts, with a need that is never
    // reached and "Buy only what I lack" off: then nothing bought or held before it opened ticks anything there.
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 20)] // CHARACTERIZATION: with the box on, what is already held counts as arrived where the player stands
    public void AFollowUpTracker_TicksNothingForWhatWasHeldAtItsSearch_OnlyWithTheBoxOff(bool onlyWhatILack, int gotAtOnce)
    {
        var p = new LiveProgress(onlyWhatILack, [new BuildRecord(Item, int.MaxValue, 0, Bags(20))]);
        var at = See(p, 20, Alpha.Id, T0);

        Assert.Equal(gotAtOnce, p.Route(TwentyOn((Alpha, 12)), creditedWorldsOnly: true)[Alpha.Id].Lines[0].Got);

        See(p, 40, Alpha.Id, at);
        Assert.True(p.Route(TwentyOn((Alpha, 12)), creditedWorldsOnly: true)[Alpha.Id].Lines[0].Done);
    }

    // One tracker must not serve both windows: ticked stacks are remembered by world, item and stack sizes, so a stack the first
    // window's fill-the-route rule ticked shows ticked in the second, on a world where nothing was bought.
    [Fact]
    public void CHARACTERIZATION_OneTrackerForBothWindows_CarriesTicksAcross()
    {
        var p = new LiveProgress(false, [new BuildRecord(Item, 40, 0, Bags(0))]);
        See(p, 20, null, T0);
        Assert.True(p.Route(TwentyOn((Alpha, 10), (Beta, 10)))[Alpha.Id].Lines[0].StacksDone[0]);

        var second = p.Route(TwentyOn((Alpha, 12)), creditedWorldsOnly: true)[Alpha.Id].Lines[0];

        Assert.Equal((0, true), (second.Got, second.StacksDone[0]));
    }
}
