using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

public class LiveProgressTests
{
    private const uint Item = 100;
    private const uint Other = 200;
    private const uint WorldA = 1;
    private const uint WorldB = 2;
    private const uint Elsewhere = 9;
    private const ulong Me = 77;
    private const ulong Retainer = 5;

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddHours(1);
    private static readonly DateTimeOffset T2 = T0.AddHours(2);

    private static OwnedReading Bags(long bags, params StoredCount[] stores)
        => new(Me, bags, bags + stores.Sum(s => s.Count), stores);

    private static StoredCount Ret(long count, DateTimeOffset at) => new(Retainer, at, count);

    private static LiveProgress Off(int needed, OwnedReading atBuild)
        => new(false, [new BuildRecord(Item, needed, 0, atBuild)]);

    private static LiveProgress Lack(int needed, int held, OwnedReading atBuild)
        => new(true, [new BuildRecord(Item, needed, held, atBuild)]);

    // A clock that moves a long way between looks, so each look made through See has settled by the next.
    private DateTimeOffset clock = T0;

    private DateTimeOffset Later(int seconds = 60) => clock = clock.AddSeconds(seconds);

    /// <summary>Looks at an item twice, long enough apart that the count has settled.</summary>
    private ItemProgress? Look(LiveProgress p, uint item, OwnedReading now, uint? world = null)
    {
        p.Observe(item, now, world, Later());
        return p.Observe(item, now, world, Later());
    }

    private (int Have, int ToGo, bool Done) See(LiveProgress p, OwnedReading now, uint? world = null)
    {
        var r = Look(p, Item, now, world);
        Assert.NotNull(r);
        return (r.Have, r.ToGo, r.Done);
    }

    // ---- The reading ----

    [Fact]
    public void From_CarriesBagsEveryStoreAndTheTotalTheSubtractionUses()
    {
        var cache = new OwnedCache();
        cache.ReplaceSaddlebag(T0, new Dictionary<uint, int> { [Item] = 3 });
        cache.ReplaceRetainer(5, "a", T1, new Dictionary<uint, int> { [Item] = 10 }, new Dictionary<uint, int> { [Item] = 4 });
        cache.ReplaceRetainer(6, "b", T2, new Dictionary<uint, int>(), new Dictionary<uint, int>());
        var summary = OwnedLookup.Summarize(Item, new Dictionary<uint, int> { [Item] = 20 }, cache, _ => 50);

        var reading = OwnedReading.From(Me, summary, cache);

        Assert.Equal(Me, reading.Character);
        Assert.Equal(20L, reading.OnPerson);
        Assert.Equal(73L, reading.Total); // 20 bags + 3 saddlebag + 50 (the larger retainer figure)
        Assert.Equal(
            new[] { new StoredCount(0, T0, 3), new StoredCount(5, T1, 14), new StoredCount(6, T2, 0) },
            reading.Stores.OrderBy(s => s.Store).ToArray());
    }

    [Fact]
    public void From_BagsNotReadYet_TotalIsUnknownEvenWithRetainerCounts()
    {
        var cache = new OwnedCache();
        cache.ReplaceRetainer(5, "a", T1, new Dictionary<uint, int> { [Item] = 10 }, new Dictionary<uint, int>());

        var reading = OwnedReading.From(Me, OwnedLookup.Summarize(Item, null, cache, null), cache);

        Assert.Null(reading.OnPerson);
        Assert.Null(reading.Total);
        Assert.Equal(new[] { new StoredCount(5, T1, 10) }, reading.Stores.ToArray());
    }

    // ---- Buy only what I lack is off: progress is what was gained since the build ----

    [Fact]
    public void Off_CountsWhatWasGainedSinceTheBuild_NotWhatWasAlreadyHeld()
    {
        var p = Off(300, Bags(50));

        Assert.Equal((0, 300, false), See(p, Bags(50)));
        Assert.Equal((180, 120, false), See(p, Bags(230)));
        Assert.Equal(300, Look(p, Item, Bags(230))!.Total);
    }

    [Fact]
    public void Off_MoreThanNeededFromWholeStacks_IsDoneAndNeverAboveTheNeed()
    {
        var p = Off(100, Bags(0));

        Assert.Equal((100, 0, true), See(p, Bags(119)));
    }

    [Fact]
    public void Off_CountFallsBelowTheBuild_NeverNegative()
    {
        var p = Off(300, Bags(50));

        Assert.Equal((0, 300, false), See(p, Bags(10)));
    }

    // Superseded 2026-12-12 by owner ruling (once an item is done it stays done, even if the count later drops). Was
    // Off_CountFallsAfterDone_GoesBackToWhatIsStillThere, expecting (200, 100, false) after the fall.
    [Fact]
    public void Off_CountFallsAfterDone_StaysDone()
    {
        var p = Off(300, Bags(0));
        See(p, Bags(300));

        Assert.Equal((300, 0, true), See(p, Bags(200)));
    }

    [Fact]
    public void Done_AFalseRiseShorterThanTheSettleTime_IsNeverShownOrKeptAsDone()
    {
        var p = Off(100, Bags(0));
        var t = Later();

        var rise = p.Observe(Item, Bags(100), WorldA, t)!;
        Assert.Equal(100, rise.Have);
        Assert.False(rise.Done);
        Assert.False(p.Observe(Item, Bags(100), WorldA, t.AddSeconds(4))!.Done);
        p.Observe(Item, Bags(0), WorldA, t.AddSeconds(4.5));

        Assert.Equal((0, 100, false), See(p, Bags(0), WorldA));
        Assert.False(p.Route(Route((WorldA, [Line(Item, 100)])))[WorldA].Done);
    }

    [Fact]
    public void Off_RecordShowsTheMoveABitBeforeTheBags_IsStillAMove()
    {
        var p = Off(300, Bags(0, Ret(80, T0)));
        See(p, Bags(0, Ret(80, T0)));
        var t = Later();
        p.Observe(Item, Bags(0, Ret(0, T1)), null, t);
        p.Observe(Item, Bags(80, Ret(0, T1)), null, t.AddSeconds(1));
        p.Observe(Item, Bags(80, Ret(0, T1)), null, t.AddSeconds(2));

        Assert.Equal((0, 300, false), See(p, Bags(80, Ret(0, T1))));
    }

    [Fact]
    public void Off_BagsShowTheMoveABitBeforeTheRecord_IsStillAMove()
    {
        var p = Off(300, Bags(0, Ret(80, T0)));
        See(p, Bags(0, Ret(80, T0)));
        var t = Later();
        p.Observe(Item, Bags(80, Ret(80, T0)), null, t);
        p.Observe(Item, Bags(80, Ret(0, T1)), null, t.AddSeconds(1));
        p.Observe(Item, Bags(80, Ret(0, T1)), null, t.AddSeconds(3));

        Assert.Equal((0, 300, false), See(p, Bags(80, Ret(0, T1))));
    }

    [Fact]
    public void Off_StaleRecordAndAMoveInOneChange_OnlyTheBagsPartIsAMove()
    {
        // The record said 50 but only 30 were really there; those 30 were withdrawn. Nothing was bought.
        var p = Off(300, Bags(0, Ret(50, T0)));
        See(p, Bags(0, Ret(50, T0)));

        Assert.Equal((0, 300, false), See(p, Bags(30, Ret(0, T1))));
        Assert.Equal((20, 280, false), See(p, Bags(50, Ret(0, T1))));
    }

    [Fact]
    public void Off_BoughtWhileAStaleRecordIsRevealedHigher_TheBagsGoingTheSameWayAreNotAMove()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));
        See(p, Bags(0, Ret(10, T0)));

        Assert.Equal((100, 200, false), See(p, Bags(100, Ret(400, T1))));
    }

    [Fact]
    public void Off_RecordRevealedHigher_WhileItIsBeingDecided_IsNotShownAsBought()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));

        Assert.Equal(0, p.Observe(Item, Bags(0, Ret(400, T1)), null, Later())!.Have);
    }

    [Fact]
    public void Off_FirstEverRetainerRead_RevealsOldStock_NotAGain()
    {
        var p = Off(300, Bags(0));

        Assert.Equal((0, 300, false), See(p, Bags(0, Ret(500, T1))));
    }

    [Fact]
    public void Off_StaleRecordSaidTooMuch_CorrectionDoesNotHideWhatWasBought()
    {
        var p = Off(300, Bags(0, Ret(50, T0)));
        See(p, Bags(30, Ret(50, T0)));

        Assert.Equal((30, 270, false), See(p, Bags(30, Ret(0, T1))));
    }

    [Fact]
    public void Off_StaleRecordSaidTooLittle_CorrectionIsNotAGain()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));

        Assert.Equal((0, 300, false), See(p, Bags(0, Ret(400, T1))));
    }

    [Fact]
    public void Off_WithdrawingFromARetainerAfterItWasRead_IsNotAGain()
    {
        var p = Off(300, Bags(0, Ret(80, T0)));
        See(p, Bags(0, Ret(80, T1)));

        Assert.Equal((0, 300, false), See(p, Bags(80, Ret(0, T2))));
    }

    [Fact]
    public void Off_EntrustingBoughtItemsAfterTheRetainerWasRead_StillCounts()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));
        See(p, Bags(100, Ret(10, T0)));
        See(p, Bags(100, Ret(10, T1)));

        Assert.Equal((100, 200, false), See(p, Bags(0, Ret(110, T2))));
    }

    [Fact]
    public void Off_AStoreThatIsNoLongerReported_KeepsItsCount()
    {
        var p = Off(300, Bags(0, Ret(80, T0)));

        Assert.Equal((100, 200, false), See(p, Bags(100)));
    }

    // ---- Buy only what I lack is on: have is what you hold now ----

    [Fact]
    public void Lack_HaveIsHeldPlusBought_OutOfTheListQuantity()
    {
        var p = Lack(120, 180, Bags(180));

        Assert.Equal((180, 120, false), See(p, Bags(180)));
        Assert.Equal((240, 60, false), See(p, Bags(240)));
        Assert.Equal((300, 0, true), See(p, Bags(310)));
    }

    [Fact]
    public void Lack_HeldWasWrong_FollowsTheRealCountWithinTheListQuantity()
    {
        var p = Lack(10, 50, Bags(0, Ret(50, T0)));

        Assert.Equal((35, 25, false), See(p, Bags(30, Ret(5, T1))));
        Assert.Equal((0, 60, false), See(p, Bags(0, Ret(0, T1))));
    }

    [Fact]
    public void Lack_StockRevealedAfterTheBuild_IsHeld()
    {
        var p = Lack(300, 0, Bags(0));

        Assert.Equal((300, 0, true), See(p, Bags(0, Ret(500, T1))));
    }

    private static OwnedReading Read(int bags, int? cachedRetainer, int? allagan, DateTimeOffset at, int? saddlebag = null)
    {
        var cache = new OwnedCache();
        if (saddlebag is int inSaddlebag)
            cache.ReplaceSaddlebag(at, new Dictionary<uint, int> { [Item] = inSaddlebag });
        if (cachedRetainer is int cached)
            cache.ReplaceRetainer(Retainer, "r", at, new Dictionary<uint, int> { [Item] = cached }, new Dictionary<uint, int>());
        var summary = OwnedLookup.Summarize(Item, new Dictionary<uint, int> { [Item] = bags }, cache, allagan is null ? null : _ => allagan);
        return OwnedReading.From(Me, summary, cache);
    }

    [Fact]
    public void Lack_ARetainerOnlyAllaganToolsKnewIsVisited_IsNotCountedTwice()
    {
        var p = Lack(100, 200, Read(0, null, 200, T0));

        Assert.Equal((200, 100, false), See(p, Read(0, 200, 200, T1)));
        Assert.Equal((200, 100, false), See(p, Read(0, 200, null, T1)));
    }

    [Fact]
    public void Lack_AllaganToolsKnewMoreThanTheRecord_ARecordRevealedLowerKeepsWhatItKnew()
    {
        // Allagan Tools counts 80 over every retainer; this plugin's stale record of the one retainer it read said 50, really 35.
        var p = Lack(100, 80, Read(0, 50, 80, T0));

        Assert.Equal((80, 100, false), See(p, Read(0, 35, null, T1)));
    }

    [Fact]
    public void Lack_ARecordRevealedHigherThatAllaganToolsAlreadyCounted_IsNotShownTwiceWhileItIsBeingDecided()
    {
        var p = Lack(100, 80, Read(0, 50, 80, T0));

        Assert.Equal(80, p.Observe(Item, Read(0, 80, 80, T1), null, Later())!.Have);
        Assert.Equal((80, 100, false), See(p, Read(0, 80, 80, T1)));
    }

    [Fact]
    public void Lack_SaddlebagFirstRead_DoesNotTakeFromTheAllaganToolsFigure()
    {
        // Allagan Tools is asked about retainers only, so a saddlebag read cannot be the units it counted.
        var p = Lack(100, 200, Read(0, null, 200, T0));

        Assert.Equal((250, 50, false), See(p, Read(0, null, 200, T1, saddlebag: 50)));
    }

    [Fact]
    public void Lack_AllaganToolsAnswersOnlyAfterTheBuild_IsNotCountedAsHeld()
    {
        // A rise in its figure cannot be told from its lag, so it does not count; the plan already buys these units.
        var p = Lack(300, 0, Read(0, null, null, T0));

        Assert.Equal((0, 300, false), See(p, Read(0, null, 200, T0)));
    }

    // ---- Unknown ----

    [Fact]
    public void BagsUnreadNow_ShowsNothing()
    {
        var unread = new OwnedReading(Me, null, null, []);

        Assert.Null(Look(Off(10, Bags(0)), Item, unread));
        Assert.Null(Look(Lack(10, 0, Bags(0)), Item, unread));
    }

    [Fact]
    public void Off_BagsUnreadAtBuild_ShowsNothing_WhileLackStillKnows()
    {
        var unread = new OwnedReading(Me, null, null, []);

        Assert.Null(Look(Off(10, unread), Item, Bags(10)));
        Assert.Equal((10, 0, true), See(Lack(10, 0, unread), Bags(10)));
    }

    [Fact]
    public void AnotherCharacterOrNobody_ShowsNothing_AndDisturbsNothing()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));

        Assert.Null(Look(p, Item, new OwnedReading(88, 999, 999, [Ret(999, T1)])));
        Assert.Null(Look(p, Item, new OwnedReading(0, 999, 999, [])));
        Assert.Equal((100, 200, false), See(p, Bags(100, Ret(10, T0))));
    }

    [Fact]
    public void ItemTheBuildDidNotRecord_ShowsNothing()
    {
        Assert.Null(Look(Off(10, Bags(0)), Other, Bags(10)));
    }

    // ---- Route ----

    private static RouteLine Line(uint item, params int[] stacks)
        => new(item, stacks.Sum(), 0, 1, 1, T0) { StackSizes = stacks };

    private static RouteSummary Route(params (uint World, RouteLine[] Lines)[] worlds)
        => new(worlds.Select(w => new WorldRoute(w.World, "w" + w.World, w.Lines, 0)).ToList(), 0, []);

    private static RouteSummary TwoWorlds() => Route((WorldA, [Line(Item, 100)]), (WorldB, [Line(Item, 100)]));

    private static (bool A, bool B) Done(LiveProgress p, RouteSummary route)
    {
        var r = p.Route(route);
        return (r[WorldA].Done, r[WorldB].Done);
    }

    [Fact]
    public void Route_ArrivalsCountForTheWorldYouAreOn()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldB);

        Assert.Equal((false, true), Done(p, TwoWorlds()));
        Assert.Equal(100, p.Route(TwoWorlds())[WorldB].Lines[0].Got);
        Assert.Equal(0, p.Route(TwoWorlds())[WorldA].Lines[0].Got);
    }

    [Fact]
    public void Route_TravellingOnDoesNotMoveWhatWasBoughtBefore()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldA);
        See(p, Bags(100), WorldB);

        Assert.Equal((true, false), Done(p, TwoWorlds()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Elsewhere)]
    public void Route_WorldUnknownOrNotOnTheRoute_FillsInRouteOrder(uint? world)
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), world);

        Assert.Equal((true, false), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_MoreThanThisWorldsShare_SpillsInRouteOrder()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(150), WorldB);

        Assert.Equal(50, p.Route(TwoWorlds())[WorldA].Lines[0].Got);
        Assert.Equal(100, p.Route(TwoWorlds())[WorldB].Lines[0].Got);
    }

    [Fact]
    public void Route_AWorldIsTickedOnlyOnceTheCountHasHeld()
    {
        var p = Off(200, Bags(0));
        var t = Later();

        Assert.Equal(100, p.Observe(Item, Bags(100), WorldB, t)!.Have);
        Assert.Equal((false, false), Done(p, TwoWorlds()));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(4));
        Assert.Equal((false, false), Done(p, TwoWorlds()));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(5));
        Assert.Equal((false, true), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_TheWorldIsTheOneWhereTheCountFirstAppeared()
    {
        var p = Off(200, Bags(0));
        var t = Later();
        p.Observe(Item, Bags(100), WorldB, t);
        p.Observe(Item, Bags(100), WorldA, t.AddSeconds(30));

        Assert.Equal((false, true), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_ACountStillChanging_StartsItsWaitAgain()
    {
        var p = Off(200, Bags(0));
        var t = Later();
        p.Observe(Item, Bags(50), WorldB, t);
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(4));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(6));

        Assert.Equal((false, false), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_AWithdrawalSeenBeforeTheRetainerRecord_DoesNotStickToThatWorld()
    {
        var p = Off(200, Bags(0));
        var t = Later();
        p.Observe(Item, Bags(80), WorldA, t);
        p.Observe(Item, Bags(0), WorldA, t.AddSeconds(2));
        See(p, Bags(100), WorldB);

        Assert.Equal((false, true), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_ADepositSeenBeforeTheRetainerRecord_DoesNotMoveWhatWasBought()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldA);
        var t = Later();
        p.Observe(Item, Bags(0), WorldB, t);
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(2));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(60));

        Assert.Equal((true, false), Done(p, TwoWorlds()));
    }

    // Superseded 2026-12-12 by owner ruling (once a world is ticked it stays ticked). Was
    // Route_UsedUpThenBoughtAgainElsewhere_CountsForTheNewWorld, expecting (false, true): the fall unticked A and the rise ticked B.
    // A ticked world now stays, and a rise only counts once the count passes its highest: a rise back to a count already reached
    // cannot be told from the same units coming back (from the house, say), so it ticks nothing new.
    [Fact]
    public void Route_UsedUpThenBoughtAgain_AWorldIsTickedOnlyWhenTheCountPassesItsHighest()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldA);
        See(p, Bags(0), WorldA);
        See(p, Bags(100), WorldB);

        Assert.Equal((true, false), Done(p, TwoWorlds()));
        See(p, Bags(150), WorldB);
        Assert.Equal(50, p.Route(TwoWorlds())[WorldB].Lines[0].Got);
    }

    [Fact]
    public void Route_ACountThatCameAndWent_LeavesNothingWaiting()
    {
        var p = Off(200, Bags(0));
        var t = Later();
        p.Observe(Item, Bags(100), WorldA, t);
        p.Observe(Item, Bags(0), WorldA, t.AddSeconds(2));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(60));
        p.Observe(Item, Bags(100), WorldB, t.AddSeconds(66));

        Assert.Equal((false, true), Done(p, TwoWorlds()));
    }

    // Superseded 2026-12-12 by owner ruling (ticks stay). Was Route_AFallComesOffTheNewestArrivalFirst, expecting (true, false).
    [Fact]
    public void Route_AFall_UnticksNoWorld()
    {
        var p = Off(300, Bags(0));
        See(p, Bags(100), WorldA);
        See(p, Bags(200), WorldB);
        See(p, Bags(100), WorldB);

        Assert.Equal((true, true), Done(p, TwoWorlds()));
    }

    // Superseded 2026-12-12 by owner ruling (ticks stay). Was Route_CountReallyDown_TheWorldIsNoLongerDone, expecting
    // (false, false) and Got 40 on B.
    [Fact]
    public void Route_CountReallyDown_TheWorldStaysDone()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldB);
        See(p, Bags(40), WorldB);

        Assert.Equal((false, true), Done(p, TwoWorlds()));
        Assert.Equal(100, p.Route(TwoWorlds())[WorldB].Lines[0].Got);
    }

    [Fact]
    public void Route_ItemDone_EveryLineOfItIsDone()
    {
        var p = Off(100, Bags(0));
        var route = Route((WorldA, [Line(Item, 99)]), (WorldB, [Line(Item, 20)]));
        See(p, Bags(100), WorldA);

        Assert.Equal((true, true), Done(p, route));
        Assert.Equal(new[] { true }, p.Route(route)[WorldB].Lines[0].StacksDone.ToArray());
        Assert.Equal(20, p.Route(route)[WorldB].Lines[0].Got);
    }

    [Fact]
    public void Route_AWorldWithOneItemLeft_IsNotDone()
    {
        var p = new LiveProgress(false, [new BuildRecord(Item, 10, 0, Bags(0)), new BuildRecord(Other, 10, 0, Bags(0))]);
        var route = Route((WorldA, [Line(Item, 10), Line(Other, 10)]));
        Look(p, Item, Bags(10), WorldA);
        Look(p, Other, Bags(0), WorldA);

        var world = p.Route(route)[WorldA];

        Assert.False(world.Done);
        Assert.Equal(new[] { true, false }, world.Lines.Select(l => l.Done).ToArray());
    }

    [Fact]
    public void Route_PlanTypedShort_TheWorldIsDoneButTheItemIsNot()
    {
        var p = Off(200, Bags(0));
        var route = Route((WorldA, [Line(Item, 100)]));

        Assert.Equal((100, 100, false), See(p, Bags(100), WorldA));
        Assert.True(p.Route(route)[WorldA].Done);
    }

    [Fact]
    public void Route_PlanRaisedAfterBuying_IsNoLongerDone()
    {
        var p = Off(300, Bags(0));
        See(p, Bags(100), WorldA);

        Assert.True(p.Route(Route((WorldA, [Line(Item, 100)])))[WorldA].Done);
        Assert.False(p.Route(Route((WorldA, [Line(Item, 99, 99)])))[WorldA].Done);
    }

    [Theory]
    [InlineData(20, true, false)]
    [InlineData(99, false, true)]
    [InlineData(19, false, false)]
    [InlineData(119, true, true)]
    public void Route_StacksAreTickedWhenWhatArrivedCoversThem(int arrived, bool small, bool large)
    {
        var p = Off(500, Bags(0));
        See(p, Bags(arrived), WorldA);

        var line = p.Route(Route((WorldA, [Line(Item, 20, 99)])))[WorldA].Lines[0];

        Assert.Equal(new[] { small, large }, line.StacksDone.ToArray());
    }

    [Fact]
    public void Route_UnknownCount_NothingIsDone()
    {
        var p = Off(100, Bags(0));
        Look(p, Item, new OwnedReading(Me, null, null, []), WorldA);

        var world = p.Route(Route((WorldA, [Line(Item, 100)])))[WorldA];

        Assert.False(world.Done);
        Assert.False(world.Lines[0].Done);
        Assert.Equal(0, world.Lines[0].Got);
        Assert.Equal(new[] { false }, world.Lines[0].StacksDone.ToArray());
    }

    // Superseded 2026-12-12 by owner ruling (done stays done, ticks stay). Was Route_CountBecomesUnknownAgain_TheTickIsDropped,
    // expecting the world not done once the count went unknown.
    [Fact]
    public void Route_CountBecomesUnknownAgain_TheTickAndTheDoneStay()
    {
        var p = Off(100, Bags(0));
        See(p, Bags(100), WorldA);
        var unknown = Look(p, Item, new OwnedReading(Me, null, null, []), WorldA);

        Assert.True(p.Route(Route((WorldA, [Line(Item, 100)])))[WorldA].Done);
        Assert.True(unknown!.Done);
    }

    [Fact]
    public void Route_PartBoughtThenUnknown_TheWorldStaysTicked()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), WorldA);
        Look(p, Item, new OwnedReading(Me, null, null, []), WorldA);

        Assert.Equal((true, false), Done(p, TwoWorlds()));
    }

    [Fact]
    public void Route_TwoStackChoicesFitExactly_TheLargerStacksAreTicked()
    {
        var p = Off(500, Bags(0));
        See(p, Bags(50), WorldA);

        var line = p.Route(Route((WorldA, [Line(Item, 50, 30, 20)])))[WorldA].Lines[0];

        Assert.Equal(new[] { true, false, false }, line.StacksDone.ToArray());
    }

    [Fact]
    public void Route_TickedStacksStay_WhenALaterCountFitsOtherStacksBetter()
    {
        var p = Off(500, Bags(0));
        var route = Route((WorldA, [Line(Item, 60, 40, 30)]));
        See(p, Bags(40), WorldA);
        Assert.Equal(new[] { false, true, false }, p.Route(route)[WorldA].Lines[0].StacksDone.ToArray());

        See(p, Bags(60), WorldA);

        Assert.Equal(new[] { false, true, false }, p.Route(route)[WorldA].Lines[0].StacksDone.ToArray());
    }

    [Fact]
    public void Route_LackMode_CountsOnlyWhatArrivedBeyondWhatWasHeld()
    {
        var p = Lack(100, 180, Bags(180));
        var route = Route((WorldA, [Line(Item, 100)]));
        See(p, Bags(240), WorldA);

        Assert.Equal(60, p.Route(route)[WorldA].Lines[0].Got);
        Assert.False(p.Route(route)[WorldA].Done);
    }

    // ---- Text ----

    [Theory]
    [InlineData(false, 180, 1300, "got 180 of 1,300, 1,120 to go")]
    [InlineData(true, 180, 300, "have 180 of 300, 120 to go")]
    [InlineData(false, 300, 300, "done, got 300 of 300")]
    [InlineData(true, 1300, 1300, "done, have 1,300 of 1,300")]
    public void Text_ReadsPlainly(bool lack, int have, int total, string expected)
    {
        Assert.Equal(expected, LiveProgress.Text(lack, new ItemProgress(Item, have, total)));
    }

    // ---- Credited worlds only (the window for what was not there) ----

    private static (int A, int B) Got(LiveProgress p, RouteSummary route, bool creditedWorldsOnly)
    {
        var r = p.Route(route, creditedWorldsOnly);
        return (r[WorldA].Lines[0].Got, r[WorldB].Lines[0].Got);
    }

    [Fact]
    public void Route_CreditedWorldsOnly_WhatIsMoreThanThisWorldsShareDoesNotSpill()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(150), WorldB);

        Assert.Equal((0, 100), Got(p, TwoWorlds(), true));
        Assert.Equal((50, 100), Got(p, TwoWorlds(), false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Elsewhere)]
    public void Route_CreditedWorldsOnly_AnArrivalOnNoWorldOfTheRouteTicksNothing(uint? world)
    {
        var p = Off(200, Bags(0));
        See(p, Bags(100), world);

        Assert.Equal((0, 0), Got(p, TwoWorlds(), true));
        Assert.Equal((false, false), (p.Route(TwoWorlds(), true)[WorldA].Done, p.Route(TwoWorlds(), true)[WorldB].Done));
    }

    [Fact]
    public void Route_CreditedWorldsOnly_ADoneItemStillTicksEveryLine()
    {
        var p = Off(200, Bags(0));
        See(p, Bags(200), Elsewhere);

        var r = p.Route(TwoWorlds(), true);

        Assert.Equal((true, true), (r[WorldA].Done, r[WorldB].Done));
        Assert.Equal((100, 100), Got(p, TwoWorlds(), true));
    }
}
