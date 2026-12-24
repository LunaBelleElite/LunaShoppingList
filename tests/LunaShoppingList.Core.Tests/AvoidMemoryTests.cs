using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>What is remembered about "Not there" and "World unreachable", and what the next search and fetch do with it.</summary>
public class AvoidMemoryTests
{
    private const uint Item = 100;
    private const uint Other = 200;
    private const uint WorldA = 1;
    private const uint WorldB = 2;
    private const string Key = "custom-1";

    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero);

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

    private static ShoppingListService Service(params Listing[] listings) => new(new FakeWorlds(), new FakeClient(listings));

    private static uint[] WorldsOffering(OfferBook book, uint item)
        => book.Items.Single(i => i.ItemId == item).Worlds.Select(w => w.WorldId).Order().ToArray();

    // ---- The reported bug: a mark must not send the player back to the same world ----

    [Fact]
    public async Task ANotThereMark_DoesNotOfferThatItemOnThatWorldAgain()
    {
        var line = Line(Item, Step(10, 100));
        var route = new RouteSummary([new WorldRoute(WorldA, "Alpha", [line], 1000)], 1000, []) { Items = [new ItemCoverage(Item, 100, 100)] };
        var service = Service(L(Item, A, 10), L(Item, A, 11), L(Item, B, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, line);

        var memory = new AvoidMemory();
        memory.Record(Key, marks, Item, WorldA, true, T0);

        var search = marks.BuildSearch(route);
        var book = await service.BuildOfferBookAsync(search.Requirements, TravelScopeKind.CrossWorld, new ExclusionState(), null, default,
            leaveOut: search.LeaveOut, avoid: memory.Snapshot(Key, T0));

        Assert.Equal(new[] { WorldB }, WorldsOffering(book, Item));
    }

    [Fact]
    public async Task AFreshPriceBuild_SkipsTheMarkedItemOnThatWorldOnly()
    {
        var memory = new AvoidMemory();
        memory.MarkItem(Key, Item, WorldA, T0);
        var service = Service(L(Item, A, 10), L(Item, B, 20), L(Other, A, 5), L(Other, B, 6));

        var book = await service.BuildOfferBookAsync([new(Item, 100), new(Other, 100)], TravelScopeKind.CrossWorld, new ExclusionState(), null, default,
            avoid: memory.Snapshot(Key, T0));

        Assert.Equal(new[] { WorldB }, WorldsOffering(book, Item));
        Assert.Equal(new[] { WorldA, WorldB }, WorldsOffering(book, Other));
    }

    [Fact]
    public async Task AnUnreachableWorld_IsSkippedForEveryItem()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        var service = Service(L(Item, A, 10), L(Item, B, 20), L(Other, A, 5), L(Other, B, 6));

        var book = await service.BuildOfferBookAsync([new(Item, 100), new(Other, 100)], TravelScopeKind.CrossWorld, new ExclusionState(), null, default,
            avoid: memory.Snapshot(Key, T0));

        Assert.Equal(new[] { WorldB }, WorldsOffering(book, Item));
        Assert.Equal(new[] { WorldB }, WorldsOffering(book, Other));
    }

    // ---- Remembering ----

    [Fact]
    public void AMark_IsRememberedForFifteenMinutes_ThenDropped()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        memory.MarkItem(Key, Item, WorldB, T0);

        var before = memory.Snapshot(Key, T0.AddMinutes(15).AddSeconds(-1));
        Assert.Equal(new[] { WorldA }, before.Worlds.Keys);
        Assert.Equal(new[] { (Item, WorldB) }, before.Items.Keys);

        Assert.True(memory.Snapshot(Key, T0.AddMinutes(15)).IsEmpty);
    }

    [Fact]
    public void MarkingAgain_StartsTheFifteenMinutesAgain()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        memory.MarkItem(Key, Item, WorldB, T0);
        memory.MarkWorld(Key, WorldA, T0.AddMinutes(10));
        memory.MarkItem(Key, Item, WorldB, T0.AddMinutes(10));

        var later = memory.Snapshot(Key, T0.AddMinutes(20));

        Assert.Single(later.Worlds);
        Assert.Single(later.Items);
    }

    [Fact]
    public void EachListHasItsOwnMemory_AndForgetAndClearTouchOnlyWhatTheyName()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        memory.MarkWorld(Key, WorldB, T0);
        memory.MarkItem(Key, Item, WorldA, T0);
        memory.MarkItem(Key, Other, WorldA, T0);
        memory.MarkWorld("custom-2", WorldA, T0);

        memory.ForgetWorld(Key, WorldA);
        memory.ForgetItem(Key, Item, WorldA);

        var left = memory.Snapshot(Key, T0);
        Assert.Equal(new[] { WorldB }, left.Worlds.Keys);
        Assert.Equal(new[] { (Other, WorldA) }, left.Items.Keys);

        memory.Clear(Key);

        Assert.True(memory.Snapshot(Key, T0).IsEmpty);
        Assert.Equal(1, memory.ClearCount(Key));
        Assert.Equal(0, memory.ClearCount("custom-2"));
        Assert.Single(memory.Snapshot("custom-2", T0).Worlds);
    }

    [Fact]
    public void ASnapshot_DoesNotChangeAfterItIsTaken()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld(Key, WorldA, T0);
        var taken = memory.Snapshot(Key, T0);

        memory.Clear(Key);
        memory.MarkWorld(Key, WorldB, T0);

        Assert.Equal(new[] { WorldA }, taken.Worlds.Keys);
    }

    [Fact]
    public void TakingOneStackBack_KeepsTheItemWhileAnotherIsMarked_AndDoesNotRefreshIt()
    {
        var line = Line(Item, Step(10, 20), Step(12, 80));
        var marks = new MissingStacks();
        var memory = new AvoidMemory();
        marks.MarkLine(WorldA, line);
        memory.Record(Key, marks, Item, WorldA, true, T0);

        marks.Unmark(WorldA, line, 0);
        memory.Record(Key, marks, Item, WorldA, false, T0.AddMinutes(5));

        Assert.Equal(T0, memory.Snapshot(Key, T0.AddMinutes(5)).Items[(Item, WorldA)]);

        marks.Unmark(WorldA, line, 1);
        memory.Record(Key, marks, Item, WorldA, false, T0.AddMinutes(6));

        Assert.True(memory.Snapshot(Key, T0.AddMinutes(6)).IsEmpty);
    }

    [Fact]
    public void AnyMarked_IsForThatItemOnThatWorldOnly()
    {
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, Line(Item, Step(10, 20)));

        Assert.True(marks.AnyMarked(WorldA, Item));
        Assert.False(marks.AnyMarked(WorldB, Item));
        Assert.False(marks.AnyMarked(WorldA, Other));
    }

    // ---- A tick never outlives its memory, and unticking leaves nothing behind ----

    [Fact]
    public void AMarkJustMadeAndRecorded_IsKept()
    {
        var line = Line(Item, Step(10, 20));
        var marks = new MissingStacks();
        var memory = new AvoidMemory();
        marks.MarkLine(WorldA, line);
        memory.Record(Key, marks, Item, WorldA, true, T0);

        marks.DropForgotten(memory.Snapshot(Key, T0));

        Assert.True(marks.IsMarked(WorldA, line, 0));
    }

    [Fact]
    public void AMarkThatRanOut_IsDropped_AndAsksForNothing_WhileANewerOneStays()
    {
        var old = Line(Item, Step(10, 20));
        var newer = Line(Other, Step(5, 30));
        var route = new RouteSummary([new WorldRoute(WorldA, "Alpha", [old, newer], 0)], 0, []) { Items = [new ItemCoverage(Item, 20, 20), new ItemCoverage(Other, 30, 30)] };
        var marks = new MissingStacks();
        var memory = new AvoidMemory();
        marks.MarkLine(WorldA, old);
        memory.Record(Key, marks, Item, WorldA, true, T0);
        marks.MarkLine(WorldA, newer);
        memory.Record(Key, marks, Other, WorldA, true, T0.AddMinutes(10));

        marks.DropForgotten(memory.Snapshot(Key, T0.AddMinutes(15)));

        Assert.False(marks.IsMarked(WorldA, old, 0));
        Assert.True(marks.IsMarked(WorldA, newer, 0));
        Assert.Equal(1, marks.MarkedCount);
        Assert.Equal(new[] { new Requirement(Other, 30) }, marks.BuildSearch(route).Requirements);
    }

    [Fact]
    public void AMarkForgottenFromAnotherWindow_IsDroppedOnThatWorldOnly()
    {
        var line = Line(Item, Step(10, 20));
        var marks = new MissingStacks();
        var memory = new AvoidMemory();
        foreach (var world in new[] { WorldA, WorldB })
        {
            marks.MarkLine(world, line);
            memory.Record(Key, marks, Item, world, true, T0);
        }

        memory.ForgetItem(Key, Item, WorldA);
        marks.DropForgotten(memory.Snapshot(Key, T0));

        Assert.False(marks.IsMarked(WorldA, line, 0));
        Assert.True(marks.IsMarked(WorldB, line, 0));
    }

    [Fact]
    public void UntickingALine_RemovesMarksARePlanMovedOffIt()
    {
        var before = Line(Item, Step(10, 20));
        var replanned = Line(Item, Step(12, 80));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, before);
        marks.MarkLine(WorldB, before);
        marks.MarkLine(WorldA, replanned);

        marks.UnmarkLine(WorldA, replanned);

        Assert.False(marks.AnyMarked(WorldA, Item));
        Assert.True(marks.AnyMarked(WorldB, Item));
    }

    [Fact]
    public void TogglingTheLastMarkedStackOff_RemovesHiddenMarksToo_ButNotWhileAnotherStackIsMarked()
    {
        var line = Line(Item, Step(12, 80), Step(13, 5));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, Line(Item, Step(10, 20)));   // moved off the line since
        marks.MarkLine(WorldA, line);

        Assert.False(marks.Toggle(WorldA, line, 0));
        Assert.Equal(2, marks.MarkedCount);

        Assert.False(marks.Toggle(WorldA, line, 1));
        Assert.Equal(0, marks.MarkedCount);
    }

    // ---- What an unreachable world leaves short ----

    private static RouteSummary TwoWorldRoute()
    {
        var first = new WorldRoute(WorldA, "Alpha", [Line(Item, Step(10, 60)), Line(Other, Step(5, 30))], 0);
        var second = new WorldRoute(WorldB, "Beta", [Line(Item, Step(11, 40))], 0);
        return new RouteSummary([first, second], 0, []) { Items = [new ItemCoverage(Item, 100, 100), new ItemCoverage(Other, 30, 30)] };
    }

    [Fact]
    public void AnUnreachableWorld_MakesEveryLineOnItShort_AndLeavesPlannedStacksOfThoseItemsOut()
    {
        var search = new MissingStacks().BuildSearch(TwoWorldRoute(), unreachableWorlds: [WorldA]);

        Assert.Equal(new[] { new Requirement(Item, 60), new Requirement(Other, 30) }, search.Requirements);
        Assert.Contains(new StackKey(Item, WorldB, 11, 40, false), search.LeaveOut);
    }

    [Fact]
    public void ADoneLineOnAnUnreachableWorld_IsNotShort()
    {
        var search = new MissingStacks().BuildSearch(TwoWorldRoute(), unreachableWorlds: [WorldA], lineDone: (w, i) => w == WorldA && i == Item);

        Assert.Equal(new[] { new Requirement(Other, 30) }, search.Requirements);
    }

    [Fact]
    public void ALineBothMarkedAndUnreachable_IsCountedOnce()
    {
        // Need 100 of 200 bought, so the cap on what is short does not hide a double count.
        var lines = new WorldRoute(WorldA, "Alpha", [Line(Item, Step(10, 30), Step(12, 30))], 0);
        var route = new RouteSummary([lines], 0, []) { Items = [new ItemCoverage(Item, 200, 60)] };
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, lines.Lines[0]);

        var search = marks.BuildSearch(route, unreachableWorlds: [WorldA]);

        // 200 needed, 0 really bought: short 200, but only the 60 on this line were found missing.
        Assert.Equal(new[] { new Requirement(Item, 60) }, search.Requirements);
    }

    [Fact]
    public void MarksElsewhere_AreCountedOnTopOfAnUnreachableWorld()
    {
        var route = TwoWorldRoute();
        var marks = new MissingStacks();
        marks.MarkLine(WorldB, route.Worlds[1].Lines[0]);

        var search = marks.BuildSearch(route, unreachableWorlds: [WorldA]);

        Assert.Equal(new[] { new Requirement(Item, 100), new Requirement(Other, 30) }, search.Requirements);
    }
}
