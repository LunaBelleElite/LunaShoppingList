using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// Edges of the remembered marks: the exact expiry instant, re-marking, list separation, forgetting, clearing, what an unreachable
/// world may ask for, the case where every world is ruled out, and use from several threads at once.
/// </summary>
public class AvoidMemoryAdversarialTests
{
    private const uint Item = 100;
    private const uint Other = 200;
    private const uint WorldA = 1;
    private const uint WorldB = 2;
    private const string Key = "custom-1";
    private const string Second = "custom-2";

    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Fifteen = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    private static readonly WorldInfo A = new(WorldA, "Alpha", "Aaa", "R1", "Aaa", true);
    private static readonly WorldInfo B = new(WorldB, "Beta", "Aaa", "R1", "Aaa", true);

    private sealed class FakeWorlds : IWorldData
    {
        public WorldInfo? CurrentWorld => A;
        public WorldInfo? HomeWorld => A;
        public IReadOnlyList<WorldInfo> AllWorlds { get; } = [A, B];
    }

    private sealed class FakeClient(params Listing[] listings) : IUniversalisClient
    {
        public Task<IReadOnlyList<UniversalisDataCenter>> GetDataCentersAsync(CancellationToken ct)
            => Task.FromResult<IReadOnlyList<UniversalisDataCenter>>([new("Aaa", "R1", [WorldA, WorldB])]);

        public Task<IReadOnlyList<ItemListings>> GetListingsAsync(IReadOnlyCollection<uint> itemIds, string scope, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ItemListings>>(itemIds.Select(i => new ItemListings(i, listings.Where(l => l.ItemId == i).ToList())).ToList());
    }

    private static Listing L(uint item, WorldInfo w, int price, int qty = 100) => new(item, w.Id, w.Name, price, qty, false, T0);

    private static RouteLine Line(uint item, params PriceStep[] stacks)
        => new(item, stacks.Sum(s => s.Quantity), 0, 1, 1, T0)
        {
            Stacks = stacks,
            StackSizes = stacks.Select(s => s.Quantity).ToArray(),
        };

    private static PriceStep Step(int price, int qty) => new(price, qty, false, T0);

    private static RouteSummary Route(ItemCoverage[] coverage, params (uint World, RouteLine[] Lines)[] worlds)
        => new(worlds.Select(w => new WorldRoute(w.World, "w" + w.World, w.Lines, 0)).ToList(), 0, []) { Items = coverage };

    // ---- The fifteen minutes ----

    [Fact]
    public void TheLifetime_IsFifteenMinutes() => Assert.Equal(Fifteen, AvoidMemory.Lifetime);

    [Theory]
    [InlineData(-1, true)]   // one tick before the fifteen minutes are up
    [InlineData(0, false)]   // exactly fifteen minutes
    [InlineData(1, false)]   // one tick after
    public void AMark_RunsOutAtExactlyFifteenMinutes(int ticksFromExpiry, bool remembered)
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        memory.MarkItem(Key, Item, WorldB, T0);

        var snapshot = memory.Snapshot(Key, T0 + Fifteen + TimeSpan.FromTicks(ticksFromExpiry));

        Assert.Equal(remembered ? 1 : 0, snapshot.Worlds.Count);
        Assert.Equal(remembered ? 1 : 0, snapshot.Items.Count);
    }

    [Fact]
    public void ARemarkJustBeforeExpiry_RunsAFullFifteenMinutesMore_AndOnlyForThatMark()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        memory.MarkWorld(Key, WorldB, T0);
        var again = T0 + Fifteen - Tick;
        memory.MarkWorld(Key, WorldA, again);

        Assert.Equal(new[] { WorldA }, memory.Snapshot(Key, again + Fifteen - Tick).Worlds.Keys);
        Assert.True(memory.Snapshot(Key, again + Fifteen).IsEmpty);
    }

    [Fact]
    public void AMarkThatRanOut_CanBeMadeAgain()
    {
        var memory = new AvoidMemory();
        memory.MarkItem(Key, Item, WorldA, T0);
        Assert.True(memory.Snapshot(Key, T0 + Fifteen).IsEmpty);

        memory.MarkItem(Key, Item, WorldA, T0 + Fifteen);

        Assert.Single(memory.Snapshot(Key, T0 + Fifteen).Items);
    }

    // ---- Lists apart, forgetting, clearing ----

    [Fact]
    public void TheSameItemAndWorld_OnTwoLists_AreSeparateMarksWithSeparateTimes()
    {
        var memory = new AvoidMemory();
        memory.MarkItem(Key, Item, WorldA, T0);
        memory.MarkItem(Second, Item, WorldA, T0.AddMinutes(10));

        memory.ForgetItem(Second, Item, WorldB);   // another world: nothing
        memory.ForgetWorld(Second, WorldA);        // the world itself was never marked: the item mark stays

        Assert.True(memory.Snapshot(Key, T0 + Fifteen).IsEmpty);
        Assert.Equal(T0.AddMinutes(10), memory.Snapshot(Second, T0 + Fifteen).Items[(Item, WorldA)]);
        Assert.True(memory.Snapshot("never-marked", T0).IsEmpty);
    }

    [Fact]
    public void Clear_DropsOnlyThatList_AndCountsEveryPress_EvenWithNothingToDrop()
    {
        var memory = new AvoidMemory();
        memory.MarkItem(Second, Item, WorldA, T0);
        Assert.Equal(0, memory.ClearCount(Key));

        memory.Clear(Key);
        memory.Clear(Key);

        Assert.Equal(2, memory.ClearCount(Key));
        Assert.Equal(0, memory.ClearCount(Second));
        Assert.Single(memory.Snapshot(Second, T0).Items);
    }

    [Fact]
    public void ForgettingWhatIsNotThere_DoesNothing()
    {
        var memory = new AvoidMemory();
        memory.ForgetWorld(Key, WorldA);
        memory.ForgetItem(Key, Item, WorldA);

        Assert.True(memory.Snapshot(Key, T0).IsEmpty);
        Assert.Equal(0, memory.ClearCount(Key));
    }

    [Fact]
    public void ASnapshot_KeepsItsItemsAfterForgetting_AndAfterExpiry()
    {
        var memory = new AvoidMemory();
        memory.MarkItem(Key, Item, WorldA, T0);
        var taken = memory.Snapshot(Key, T0);

        memory.ForgetItem(Key, Item, WorldA);
        memory.MarkItem(Key, Other, WorldB, T0);
        memory.Snapshot(Key, T0 + Fifteen);

        Assert.Equal(new[] { (Item, WorldA) }, taken.Items.Keys);
        Assert.Empty(taken.Filter([new ItemListings(Item, [L(Item, A, 1)])])[0].Listings);
        Assert.Single(taken.Filter([new ItemListings(Other, [L(Other, B, 1)])])[0].Listings);
    }

    // ---- What an unreachable world may ask for ----

    [Fact]
    public void AnUnreachableLine_AsksForNoMoreThanTheItemIsShortWithoutIt()
    {
        // Needed 100, the route buys 120 (30 on A, 90 on B): without A it is 10 short, not 30.
        var route = Route([new ItemCoverage(Item, 100, 120)],
            (WorldA, [Line(Item, Step(10, 30))]), (WorldB, [Line(Item, Step(11, 90))]));

        var search = new MissingStacks().BuildSearch(route, unreachableWorlds: [WorldA]);

        Assert.Equal(new[] { new Requirement(Item, 10) }, search.Requirements);
    }

    [Fact]
    public void AnUnreachableLineCoveredBySurplus_AsksForNothing()
    {
        var route = Route([new ItemCoverage(Item, 100, 130)],
            (WorldA, [Line(Item, Step(10, 30))]), (WorldB, [Line(Item, Step(11, 100))]));

        Assert.Empty(new MissingStacks().BuildSearch(route, unreachableWorlds: [WorldA]).Requirements);
    }

    [Fact]
    public void AnItemTheRouteNeverFullyCovered_AsksOnlyForTheLostUnits()
    {
        var route = Route([new ItemCoverage(Item, 100, 60)], (WorldA, [Line(Item, Step(10, 60))]));

        var search = new MissingStacks().BuildSearch(route, unreachableWorlds: [WorldA]);

        Assert.Equal(new[] { new Requirement(Item, 60) }, search.Requirements);
    }

    [Fact]
    public void EveryRouteWorldUnreachable_AsksForEverythingOnTheRoute_OncePerItem()
    {
        var route = Route([new ItemCoverage(Item, 100, 100)],
            (WorldA, [Line(Item, Step(10, 60))]), (WorldB, [Line(Item, Step(11, 40))]));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, route.Worlds[0].Lines[0]);
        marks.MarkLine(WorldB, route.Worlds[1].Lines[0]);

        var search = marks.BuildSearch(route, unreachableWorlds: [WorldA, WorldB]);

        Assert.Equal(new[] { new Requirement(Item, 100) }, search.Requirements);
        Assert.Equal(2, search.LeaveOut.Count);
    }

    [Fact]
    public void ADoneLine_StaysDone_WhileTheSameItemIsShortOnAnotherUnreachableWorld()
    {
        var route = Route([new ItemCoverage(Item, 100, 100)],
            (WorldA, [Line(Item, Step(10, 60))]), (WorldB, [Line(Item, Step(11, 40))]));

        var search = new MissingStacks().BuildSearch(route, unreachableWorlds: [WorldA, WorldB], lineDone: (w, _) => w == WorldA);

        Assert.Equal(new[] { new Requirement(Item, 40) }, search.Requirements);
    }

    [Fact]
    public void AnUnreachableWorldNotOnTheRoute_ChangesNothing()
    {
        var route = Route([new ItemCoverage(Item, 60, 60)], (WorldA, [Line(Item, Step(10, 60))]));

        var search = new MissingStacks().BuildSearch(route, carried: null, unreachableWorlds: [99u]);

        Assert.Empty(search.Requirements);
        Assert.Empty(search.LeaveOut);
    }

    // ---- Every world ruled out ----

    [Theory]
    [InlineData(true)]   // both worlds unreachable
    [InlineData(false)]  // the item not there on both worlds
    public async Task EveryWorldRuledOut_TheItemComesOutUnmet_AndThePlanStillBuilds(bool wholeWorlds)
    {
        var memory = new AvoidMemory();
        foreach (var world in new[] { WorldA, WorldB })
            if (wholeWorlds)
                memory.MarkWorld(Key, world, T0);
            else
                memory.MarkItem(Key, Item, world, T0);
        var service = new ShoppingListService(new FakeWorlds(), new FakeClient(L(Item, A, 10), L(Item, B, 20)));

        var book = await service.BuildOfferBookAsync([new(Item, 100)], TravelScopeKind.CrossWorld, new ExclusionState(), null, default,
            avoid: memory.Snapshot(Key, T0));

        var item = Assert.Single(book.Items);
        Assert.Empty(item.Worlds);

        // What the results window does with the book: options, the pick, the state, the route.
        var options = PlanFrontier.BuildDetailed(book, PlanFrontier.DefaultWorkBudget, PlanFrontier.DefaultExactWorkBudget, default).Options;
        var state = new AllocationState(book);
        if (options.Count > 0)
            state.Apply(PlanFrontier.Pick(options, 0)!.Lines);
        else
            state.Apply(Suggester.Suggest(book, SuggestionMode.Cheapest));
        var route = state.Summarize(_ => null);

        Assert.Empty(route.Worlds);
        Assert.Equal(0, route.GrandTotal);
        Assert.Equal(100, Assert.Single(route.Unmet).Missing);
        // And searching again from that empty route asks for nothing and does not fail.
        Assert.Empty(new MissingStacks().BuildSearch(route, unreachableWorlds: [WorldA, WorldB]).Requirements);
    }

    [Fact]
    public void AnEmptySnapshot_HandsTheListingsBackUntouched()
    {
        IReadOnlyList<ItemListings> listings = [new ItemListings(Item, [L(Item, A, 1)])];

        Assert.Same(listings, AvoidSnapshot.Empty.Filter(listings));
    }

    // ---- The skip line ----

    [Theory]
    [InlineData(0L, "15")]
    [InlineData(1L, "15")]                              // one tick in: still shown as 15
    [InlineData(14 * TimeSpan.TicksPerMinute, "1")]     // exactly one minute left
    [InlineData(15 * TimeSpan.TicksPerMinute - 1, "1")] // never "0 min" while still remembered
    [InlineData(20 * TimeSpan.TicksPerMinute, "1")]     // a stale snapshot drawn late
    public void SkipText_MinutesLeft_AreRoundedUp_AndNeverBelowOne(long ticksAfterMark, string minutes)
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);

        var text = MissingSearchView.SkipText(memory.Snapshot(Key, T0), T0 + TimeSpan.FromTicks(ticksAfterMark), _ => "Alpha", _ => "x");

        Assert.Equal($"Skipping: Alpha (unreachable, {minutes} min)", text);
    }

    // Whatever is remembered, the skip line is there, so its Clear button can be reached.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SkipText_IsNeverNull_WhileAnythingIsRemembered(bool world, bool pairOnThatWorld)
    {
        var memory = new AvoidMemory();
        if (world)
            memory.MarkWorld(Key, WorldA, T0);
        if (pairOnThatWorld)
            memory.MarkItem(Key, Item, WorldA, T0);

        Assert.NotNull(MissingSearchView.SkipText(memory.Snapshot(Key, T0), T0, _ => "Alpha", _ => "x"));
    }

    // ---- Several threads ----

    [Fact]
    public async Task MarkingClearingAndSnapshotting_AtOnce_NeverThrows_AndKeepsListsApart()
    {
        var memory = new AvoidMemory();
        using var stop = new CancellationTokenSource();

        var readers = Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                var mine = memory.Snapshot(Key, T0);
                Assert.All(mine.Items.Keys, k => Assert.Equal(Item, k.ItemId));
                Assert.All(memory.Snapshot(Second, T0).Items.Keys, k => Assert.Equal(Other, k.ItemId));
                mine.Filter([new ItemListings(Item, [L(Item, A, 1)])]);
            }
        })).ToArray();

        Parallel.For(0, 4000, i =>
        {
            var world = (uint)(i % 50);
            memory.MarkItem(Key, Item, world, T0);
            memory.MarkItem(Second, Other, world, T0);
            memory.MarkWorld(Key, world, T0);
            if (i % 7 == 0)
                memory.Clear(Key);
            if (i % 11 == 0)
                memory.ForgetItem(Key, Item, world);
        });
        stop.Cancel();
        await Task.WhenAll(readers);

        Assert.Equal(572, memory.ClearCount(Key));
        Assert.Equal(50, memory.Snapshot(Second, T0).Items.Count);
    }
}
