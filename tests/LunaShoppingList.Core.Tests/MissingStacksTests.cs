using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>Listings marked as not there: the marks, the follow-up search built from them, and taking listings out of a fetch.</summary>
public class MissingStacksTests
{
    private const uint Item = 100;
    private const uint Other = 200;
    private const uint WorldA = 1;
    private const uint WorldB = 2;

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static PriceStep Step(int price, int qty, bool hq = false, int ageDays = 0) => new(price, qty, hq, T0.AddDays(-ageDays));

    private static RouteLine Line(uint item, params PriceStep[] stacks)
        => new(item, stacks.Sum(s => s.Quantity), 0, 1, 1, T0)
        {
            Stacks = stacks,
            StackSizes = stacks.Select(s => s.Quantity).ToArray(),
        };

    private static (uint World, RouteLine Line) On(uint world, RouteLine line) => (world, line);

    /// <summary>A route over the lines, with each item's need; bought is what the lines add up to.</summary>
    private static RouteSummary Route((uint Item, int Needed)[] needs, params (uint World, RouteLine Line)[] lines)
    {
        var worlds = lines.GroupBy(l => l.World)
            .Select(g => new WorldRoute(g.Key, "w" + g.Key, g.Select(l => l.Line).ToList(), 0))
            .ToList();
        var items = needs
            .Select(n => new ItemCoverage(n.Item, n.Needed, lines.Where(l => l.Line.ItemId == n.Item).Sum(l => l.Line.Quantity)))
            .ToList();
        return new RouteSummary(worlds, 0, []) { Items = items };
    }

    private static (uint, int)[] Need(uint item, int needed) => [(item, needed)];

    private static StackKey Key(uint item, uint world, int price, int qty, bool hq = false) => new(item, world, price, qty, hq);

    private static StackKey[] Sorted(IEnumerable<StackKey> keys)
        => keys.OrderBy(k => k.ItemId).ThenBy(k => k.WorldId).ThenBy(k => k.UnitPrice).ThenBy(k => k.Quantity).ThenBy(k => k.Hq).ToArray();

    // ---- The marks ----

    [Fact]
    public void Mark_OneStackOfALine_MarksOnlyThatOne()
    {
        var line = Line(Item, Step(10, 20), Step(12, 99));
        var marks = new MissingStacks();

        marks.Mark(WorldA, line, 1);

        Assert.False(marks.IsMarked(WorldA, line, 0));
        Assert.True(marks.IsMarked(WorldA, line, 1));
        Assert.Equal(1, marks.MarkedOnLine(WorldA, line));
        Assert.Equal(1, marks.MarkedCount);
    }

    [Fact]
    public void Mark_TheSameStackTwice_CountsOnce()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();

        marks.Mark(WorldA, line, 0);
        marks.Mark(WorldA, line, 0);

        Assert.Equal(1, marks.MarkedCount);
        Assert.False(marks.IsMarked(WorldA, line, 1));
    }

    [Fact]
    public void Mark_TwoIdenticalStacks_AreMarkedOneAtATime()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();

        marks.Mark(WorldA, line, 0);
        Assert.Equal(1, marks.MarkedOnLine(WorldA, line));

        marks.Mark(WorldA, line, 1);
        Assert.Equal(2, marks.MarkedOnLine(WorldA, line));
        Assert.Equal(2, marks.MarkedCount);

        marks.Unmark(WorldA, line, 1);
        Assert.True(marks.IsMarked(WorldA, line, 0));
        Assert.False(marks.IsMarked(WorldA, line, 1));
        Assert.Equal(1, marks.MarkedCount);
    }

    [Fact]
    public void MarkLine_MarksEveryStack_AndAgainChangesNothing()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20), Step(12, 99));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 0);

        marks.MarkLine(WorldA, line);
        marks.MarkLine(WorldA, line);

        Assert.Equal(3, marks.MarkedOnLine(WorldA, line));
        Assert.Equal(3, marks.MarkedCount);
    }

    [Fact]
    public void Unmark_TakesOneMarkBack_AndAStackNotMarkedIsLeftAlone()
    {
        var line = Line(Item, Step(10, 20), Step(12, 99));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 0);

        marks.Unmark(WorldA, line, 1);
        Assert.Equal(1, marks.MarkedCount);
        Assert.True(marks.IsMarked(WorldA, line, 0));

        marks.Unmark(WorldA, line, 0);
        Assert.Equal(0, marks.MarkedCount);
        Assert.False(marks.IsMarked(WorldA, line, 0));
    }

    [Fact]
    public void UnmarkLine_ClearsThatLineOnly()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20));
        var elsewhere = Line(Item, Step(10, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, line);
        marks.MarkLine(WorldB, elsewhere);

        marks.UnmarkLine(WorldA, line);

        Assert.Equal(0, marks.MarkedOnLine(WorldA, line));
        Assert.Equal(1, marks.MarkedOnLine(WorldB, elsewhere));
        Assert.Equal(1, marks.MarkedCount);
    }

    [Theory]
    [InlineData(Other, WorldA, 10, 20, false)]
    [InlineData(Item, WorldB, 10, 20, false)]
    [InlineData(Item, WorldA, 11, 20, false)]
    [InlineData(Item, WorldA, 10, 21, false)]
    [InlineData(Item, WorldA, 10, 20, true)]
    public void AListingDifferingInAnyPartOfItsIdentity_IsNotMarked(uint item, uint world, int price, int qty, bool hq)
    {
        var marks = new MissingStacks();
        marks.Mark(WorldA, Line(Item, Step(10, 20)), 0);

        Assert.False(marks.IsMarked(world, Line(item, Step(price, qty, hq)), 0));
        Assert.Equal(0, marks.MarkedOnLine(world, Line(item, Step(price, qty, hq))));
    }

    [Fact]
    public void TheReviewTimeIsNotPartOfAListingsIdentity()
    {
        var marks = new MissingStacks();
        marks.Mark(WorldA, Line(Item, Step(10, 20, ageDays: 0)), 0);

        Assert.True(marks.IsMarked(WorldA, Line(Item, Step(10, 20, ageDays: 3)), 0));
    }

    [Fact]
    public void MarksSurviveTheRouteBeingPlannedAgain()
    {
        var marks = new MissingStacks();
        marks.Mark(WorldA, Line(Item, Step(10, 20), Step(12, 99)), 1);

        var replanned = Line(Item, Step(12, 99), Step(13, 5), Step(14, 6));

        Assert.True(marks.IsMarked(WorldA, replanned, 0));
        Assert.Equal(1, marks.MarkedOnLine(WorldA, replanned));
        Assert.Equal(1, marks.MarkedCount);
    }

    [Fact]
    public void Clear_DropsEveryMark()
    {
        var line = Line(Item, Step(10, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, line);
        marks.MarkLine(WorldB, line);

        marks.Clear();

        Assert.Equal(0, marks.MarkedCount);
        Assert.False(marks.IsMarked(WorldA, line, 0));
    }

    // ---- The follow-up search ----

    [Fact]
    public void Search_AsksForTheMarkedUnits_AndLeavesOutEveryListingTheRouteHasForThatItem()
    {
        var mine = Line(Item, Step(10, 20), Step(12, 80));
        var elsewhere = Line(Item, Step(15, 30));
        var untouched = Line(Other, Step(7, 5));
        var route = Route([(Item, 130), (Other, 5)], On(WorldA, mine), On(WorldA, untouched), On(WorldB, elsewhere));
        var marks = new MissingStacks();
        marks.Mark(WorldA, mine, 0);

        var search = marks.BuildSearch(route);

        Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 20), Key(Item, WorldA, 12, 80), Key(Item, WorldB, 15, 30) }, Sorted(search.LeaveOut));
    }

    // Need 100, stacks 99 and 20 bought (19 spare). Losing the 20 leaves 99, so only 1 is short.
    [Fact]
    public void Search_ASurplusCoversPartOfWhatWasNotThere()
    {
        var line = Line(Item, Step(10, 99), Step(11, 20));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 1);

        var search = marks.BuildSearch(Route(Need(Item, 100), On(WorldA, line)));

        Assert.Equal(new[] { new Requirement(Item, 1) }, search.Requirements);
    }

    [Fact]
    public void Search_NothingShort_AsksForNothingButStillLeavesTheListingsOut()
    {
        var line = Line(Item, Step(10, 99), Step(11, 20));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 1);

        var search = marks.BuildSearch(Route(Need(Item, 90), On(WorldA, line)));

        Assert.Empty(search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 99), Key(Item, WorldA, 11, 20) }, Sorted(search.LeaveOut));
    }

    // The route was already 40 short; only the 20 marked are looked for.
    [Fact]
    public void Search_NeverAsksForMoreThanWasMarked()
    {
        var line = Line(Item, Step(10, 40), Step(11, 20));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 1);

        var search = marks.BuildSearch(Route(Need(Item, 100), On(WorldA, line)));

        Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
    }

    [Theory]
    [InlineData(50, 20)] // 50 short: capped at the 20 marked
    [InlineData(88, 12)] // 12 short
    [InlineData(100, 0)] // the new plan already covers the need
    public void Search_AMarkedListingNoLongerOnTheRouteStillCounts_AndIsNotTakenOffWhatIsBought(int nowBought, int asked)
    {
        var marks = new MissingStacks();
        marks.Mark(WorldA, Line(Item, Step(10, 20)), 0);

        var search = marks.BuildSearch(Route(Need(Item, 100), On(WorldB, Line(Item, Step(12, nowBought)))));

        Assert.Equal(asked == 0 ? [] : new[] { new Requirement(Item, asked) }, search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 20), Key(Item, WorldB, 12, nowBought) }, Sorted(search.LeaveOut));
    }

    // Two identical listings marked, then the plan changed to buy only one of them: one of the two marks is on the route.
    [Fact]
    public void Search_MoreMarksThanTheRouteHas_OnlyTheOnesOnTheRouteComeOffWhatIsBought()
    {
        var two = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, two);
        var replanned = Route(Need(Item, 100), On(WorldA, Line(Item, Step(10, 20))), On(WorldB, Line(Item, Step(12, 70))));

        var search = marks.BuildSearch(replanned);

        // Still good: 90 bought less the 20 on the route that is marked = 70, so 30 short of the 40 marked.
        Assert.Equal(new[] { new Requirement(Item, 30) }, search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 20), Key(Item, WorldA, 10, 20), Key(Item, WorldB, 12, 70) }, Sorted(search.LeaveOut));
    }

    [Fact]
    public void Search_OneOfTwoIdenticalStacksMarked_LeavesBothOut_OnceEach()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 0);

        var search = marks.BuildSearch(Route(Need(Item, 40), On(WorldA, line)));

        Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 20), Key(Item, WorldA, 10, 20) }, Sorted(search.LeaveOut));
    }

    // Carried listings were taken out before this route was planned, so an identical one here is another listing.
    [Fact]
    public void Search_CarriesEarlierRoundsForward_AddingToThisRoundsIdenticalListings()
    {
        var line = Line(Item, Step(10, 20));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 0);
        StackKey[] carried = [Key(Item, WorldA, 10, 20), Key(Other, WorldB, 7, 5)];

        var search = marks.BuildSearch(Route(Need(Item, 20), On(WorldA, line)), carried);

        Assert.Equal(new[] { new Requirement(Item, 20) }, search.Requirements);
        Assert.Equal(new[] { Key(Item, WorldA, 10, 20), Key(Item, WorldA, 10, 20), Key(Other, WorldB, 7, 5) }, Sorted(search.LeaveOut));
    }

    [Fact]
    public void Search_TwoItems_AreWorkedOutSeparately_InItemOrder()
    {
        var second = Line(Other, Step(7, 5), Step(8, 6));
        var first = Line(Item, Step(10, 20), Step(11, 30));
        var route = Route([(Other, 11), (Item, 50)], On(WorldA, second), On(WorldB, first));
        var marks = new MissingStacks();
        marks.Mark(WorldA, second, 1);
        marks.Mark(WorldB, first, 1);

        var search = marks.BuildSearch(route);

        Assert.Equal(new[] { new Requirement(Item, 30), new Requirement(Other, 6) }, search.Requirements);
        Assert.Equal(4, search.LeaveOut.Count);
    }

    [Fact]
    public void Search_NoMarks_AsksForNothing_AndKeepsOnlyWhatWasCarried()
    {
        StackKey[] carried = [Key(Item, WorldA, 10, 20)];

        var search = new MissingStacks().BuildSearch(Route(Need(Item, 100), On(WorldA, Line(Item, Step(12, 50)))), carried);

        Assert.Empty(search.Requirements);
        Assert.Equal(carried, search.LeaveOut);
    }

    // ---- Taking listings out of a fetch ----

    private static Listing L(uint item, uint world, int price, int qty, bool hq = false, int ageDays = 0)
        => new(item, world, "w" + world, price, qty, hq, T0.AddDays(-ageDays));

    [Fact]
    public void Without_RemovesAtMostAsManyAsAreListed()
    {
        ItemListings[] fetched = [new(Item, [L(Item, WorldA, 10, 20), L(Item, WorldA, 10, 20), L(Item, WorldA, 10, 20), L(Item, WorldA, 12, 99)])];

        var left = MissingStacks.Without(fetched, [Key(Item, WorldA, 10, 20), Key(Item, WorldA, 10, 20)]);

        Assert.Equal(new[] { L(Item, WorldA, 10, 20), L(Item, WorldA, 12, 99) }, Assert.Single(left).Listings);
    }

    [Theory]
    [InlineData(Other, WorldA, 10, 20, false)]
    [InlineData(Item, WorldB, 10, 20, false)]
    [InlineData(Item, WorldA, 11, 20, false)]
    [InlineData(Item, WorldA, 10, 21, false)]
    [InlineData(Item, WorldA, 10, 20, true)]
    public void Without_KeepsAListingDifferingInAnyPartOfItsIdentity(uint item, uint world, int price, int qty, bool hq)
    {
        ItemListings[] fetched = [new(item, [L(item, world, price, qty, hq)])];

        var left = MissingStacks.Without(fetched, [Key(Item, WorldA, 10, 20)]);

        Assert.Equal(new[] { L(item, world, price, qty, hq) }, Assert.Single(left).Listings);
    }

    // Of identical listings the newest goes: an old one may be dropped by the age filter anyway, the newest is what was shown.
    [Fact]
    public void Without_OfIdenticalListings_TakesTheNewestReviewFirst()
    {
        ItemListings[] fetched = [new(Item, [L(Item, WorldA, 10, 20, ageDays: 9), L(Item, WorldA, 10, 20, ageDays: 1), L(Item, WorldA, 10, 20, ageDays: 5)])];

        var left = MissingStacks.Without(fetched, [Key(Item, WorldA, 10, 20)]);

        Assert.Equal(new[] { L(Item, WorldA, 10, 20, ageDays: 9), L(Item, WorldA, 10, 20, ageDays: 5) }, Assert.Single(left).Listings);
    }

    [Fact]
    public void Without_EachItemLosesOnlyItsOwn()
    {
        ItemListings[] fetched = [new(Item, [L(Item, WorldA, 10, 20)]), new(Other, [L(Other, WorldA, 10, 20)])];

        var left = MissingStacks.Without(fetched, [Key(Other, WorldA, 10, 20)]);

        Assert.Equal(new[] { Item, Other }, left.Select(i => i.ItemId));
        Assert.Single(left[0].Listings);
        Assert.Empty(left[1].Listings);
    }

    // ---- Together: plan, mark, search again ----

    [Fact]
    public void AListingMarkedOnASummarizedRoute_IsNotSuggestedAgain()
    {
        ItemListings[] fetched = [new(Item, [L(Item, WorldA, 10, 20), L(Item, WorldA, 11, 20), L(Item, WorldA, 12, 20)])];
        var allowed = new HashSet<uint> { WorldA };
        var book = OfferBookBuilder.Build([new Requirement(Item, 20)], fetched, allowed, new ExclusionState());
        var route = RouteSummarizer.Summarize(book, [new AllocationLine(Item, WorldA, 20)]);
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, route.Worlds[0].Lines[0]);

        var search = marks.BuildSearch(route);
        var again = OfferBookBuilder.Build(search.Requirements, MissingStacks.Without(fetched, search.LeaveOut), allowed, new ExclusionState());

        Assert.Equal(new[] { 11, 12 }, Assert.Single(Assert.Single(again.Items).Worlds).Steps.Select(s => s.UnitPrice));
    }

    // ---- One menu entry per listing ----

    [Fact]
    public void ListingsOnLine_GivesOneEntryPerDistinctListing()
    {
        var line = Line(Item, Step(10, 20), Step(12, 99), Step(10, 20, ageDays: 3), Step(10, 20, hq: true));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 0);

        Assert.Equal(
            new[] { new LineListing(0, 2, 1), new LineListing(1, 1, 0), new LineListing(3, 1, 0) },
            marks.ListingsOnLine(WorldA, line));
    }

    [Fact]
    public void ListingsOnLine_NeverShowsMoreMarkedThanTheLineHas()
    {
        var two = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, two);

        Assert.Equal(new[] { new LineListing(0, 1, 1) }, marks.ListingsOnLine(WorldA, Line(Item, Step(10, 20))));
    }

    [Fact]
    public void Toggle_MarksOneMoreOfAListingEachTime_ThenClearsThem()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20), Step(12, 99));
        var marks = new MissingStacks();
        marks.Mark(WorldA, line, 2);

        Assert.True(marks.Toggle(WorldA, line, 0));
        Assert.Equal(2, marks.MarkedCount);
        Assert.True(marks.Toggle(WorldA, line, 0));
        Assert.Equal(3, marks.MarkedCount);
        Assert.False(marks.Toggle(WorldA, line, 0));

        Assert.Equal(1, marks.MarkedCount);
        Assert.True(marks.IsMarked(WorldA, line, 2));
    }

    [Fact]
    public void Toggle_AfterAPlanChange_ClearsEveryMarkOfTheListingShown()
    {
        var two = Line(Item, Step(10, 20), Step(10, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, two);

        Assert.False(marks.Toggle(WorldA, Line(Item, Step(10, 20)), 0));

        Assert.Equal(0, marks.MarkedCount);
    }

    // ---- Marks carried from the window of items not found ----

    [Fact]
    public void Marked_GivesOneEntryPerMark()
    {
        var line = Line(Item, Step(10, 20), Step(10, 20), Step(12, 99));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, line);

        Assert.Equal(Sorted([Key(Item, WorldA, 10, 20), Key(Item, WorldA, 10, 20), Key(Item, WorldA, 12, 99)]), Sorted(marks.Marked));
    }

    [Fact]
    public void BuildSearch_CarryingAnotherWindowsMarks_LeavesOnlyThoseOutOnTop()
    {
        var first = Line(Item, Step(10, 20));
        var second = Line(Item, Step(11, 20));
        var marks = new MissingStacks();
        marks.MarkLine(WorldA, first);
        var later = new MissingStacks();
        later.MarkLine(WorldB, second);

        var search = marks.BuildSearch(Route(Need(Item, 20), On(WorldA, first)), later.Marked);

        Assert.Equal(Sorted([Key(Item, WorldA, 10, 20), Key(Item, WorldB, 11, 20)]), Sorted(search.LeaveOut));
        Assert.Equal(20, Assert.Single(search.Requirements).Quantity);
    }
}
