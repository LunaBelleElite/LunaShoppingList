using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// QA pass lsl-qa-live (2026-12-12): ways the live count-down can tell the player something untrue while they shop. Each test
/// states the true counts; a failure means the window would show more or less than that.
/// </summary>
public class LiveProgressAdversarialTests
{
    private const uint Item = 100;
    private const uint WorldA = 1;
    private const uint WorldB = 2;
    private const ulong Me = 77;
    private const ulong Retainer = 5;

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddHours(1);

    private DateTimeOffset clock = T0.AddHours(2);

    private static OwnedReading Bags(long bags, params StoredCount[] stores)
        => new(Me, bags, bags + stores.Sum(s => s.Count), stores);

    private static StoredCount Ret(long count, DateTimeOffset at) => new(Retainer, at, count);

    private static LiveProgress Off(int needed, OwnedReading atBuild)
        => new(false, [new BuildRecord(Item, needed, 0, atBuild)]);

    private static LiveProgress Lack(int needed, int held, OwnedReading atBuild)
        => new(true, [new BuildRecord(Item, needed, held, atBuild)]);

    private ItemProgress? Look(LiveProgress p, OwnedReading now, uint? world = null)
    {
        p.Observe(Item, now, world, clock = clock.AddSeconds(60));
        return p.Observe(Item, now, world, clock = clock.AddSeconds(60));
    }

    private static RouteLine Line(params int[] stacks) => new(Item, stacks.Sum(), 0, 1, 1, T0) { StackSizes = stacks };

    private static RouteSummary Route(params (uint World, RouteLine Line)[] worlds)
        => new(worlds.Select(w => new WorldRoute(w.World, "w" + w.World, [w.Line], 0)).ToList(), 0, []);

    // ---- The first change to a record after the build is a real move, not a late revelation ----

    /// <summary>
    /// The record was fresh at the build (retainer window already open, or saddlebag re-opened within a minute: identical contents
    /// are not re-stamped), so the first new stamp is the move itself. Withdrawing 80 then reads as 80 bought.
    /// </summary>
    [Fact]
    public void Off_FirstChangeOfARecordIsAWithdrawal_IsNotAGain()
    {
        var p = Off(300, Bags(0, Ret(80, T0)));
        Look(p, Bags(0, Ret(80, T0)));

        var r = Look(p, Bags(80, Ret(0, T1)))!;

        Assert.Equal((0, 300), (r.Have, r.ToGo));
    }

    /// <summary>The same hole the other way round: what was bought and then put away vanishes, so it is bought again.</summary>
    [Fact]
    public void Off_FirstChangeOfARecordIsAnEntrustOfBoughtItems_StillCounts()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));
        Look(p, Bags(100, Ret(10, T0)));

        var r = Look(p, Bags(0, Ret(110, T1)))!;

        Assert.Equal((100, 200), (r.Have, r.ToGo));
    }

    // ---- Allagan Tools ----

    private static OwnedReading Real(int bags, int cachedRetainer, int? allagan, DateTimeOffset at)
    {
        var cache = new OwnedCache();
        cache.ReplaceRetainer(Retainer, "r", at, new Dictionary<uint, int> { [Item] = cachedRetainer }, new Dictionary<uint, int>());
        var summary = OwnedLookup.Summarize(Item, new Dictionary<uint, int> { [Item] = bags }, cache, _ => allagan);
        return OwnedReading.From(Me, summary, cache);
    }

    /// <summary>
    /// Allagan Tools is asked only every 10 s and the larger figure wins, so just after a withdrawal the units are in the bags and
    /// still in its retainer count. Truth: 200 held of 300.
    /// </summary>
    [Fact]
    public void Lack_WithdrawalWhileAllaganToolsIsStillStale_IsNotCountedTwice()
    {
        var p = Lack(100, 200, Real(0, 200, 200, T0));

        var r = Look(p, Real(200, 0, 200, T1))!;

        Assert.False(r.Done);
        Assert.Equal(100, r.ToGo);
    }

    /// <summary>
    /// The 200 held were known only through Allagan Tools, which then unloads or updates. The count must be unknown or stay, not
    /// drop to "have 0, 300 to go".
    /// </summary>
    [Fact]
    public void Lack_AllaganToolsGoesAway_DoesNotAskForTheHeldUnitsAgain()
    {
        static OwnedReading Read(int? allagan)
        {
            var cache = new OwnedCache();
            var summary = OwnedLookup.Summarize(Item, new Dictionary<uint, int>(), cache, allagan is null ? null : _ => allagan);
            return OwnedReading.From(Me, summary, cache);
        }

        var p = Lack(100, 200, Read(200));

        var r = Look(p, Read(null));

        Assert.True(r is null || r.ToGo == 100, $"shown: have {r?.Have}, {r?.ToGo} to go");
    }

    // ---- Route ----

    /// <summary>Both 40-stacks were bought. Ticking the 50 instead says it is bought and the two 40s are not.</summary>
    [Fact]
    public void Route_StacksThatExactlyMakeTheArrival_AreTheOnesTicked()
    {
        var p = Off(130, Bags(0));
        Look(p, Bags(80), WorldA);

        var line = p.Route(Route((WorldA, Line(50, 40, 40))))[WorldA].Lines[0];

        Assert.Equal(new[] { false, true, true }, line.StacksDone.ToArray());
    }

    /// <summary>
    /// Bought on A, then the counts go unknown (zoning) before 5 s passed. The arrival must not tick world B, where nothing was
    /// bought.
    /// </summary>
    [Fact]
    public void Route_UnknownWhileTravelling_DoesNotMoveThePurchaseToTheNextWorld()
    {
        var p = Off(200, Bags(0));
        p.Observe(Item, Bags(100), WorldA, clock);
        p.Observe(Item, new OwnedReading(0, null, null, []), null, clock.AddSeconds(2));
        p.Observe(Item, Bags(100), WorldB, clock.AddSeconds(30));
        p.Observe(Item, Bags(100), WorldB, clock.AddSeconds(40));

        var route = p.Route(Route((WorldA, Line(100)), (WorldB, Line(100))));

        Assert.False(route[WorldB].Done);
        Assert.True(route[WorldA].Done);
    }

    [Fact]
    public void Route_ClockSetBack_TheCountStillSettles()
    {
        var p = Off(200, Bags(0));
        p.Observe(Item, Bags(100), WorldA, clock);
        var back = clock.AddHours(-1);
        p.Observe(Item, Bags(100), WorldA, back);
        p.Observe(Item, Bags(100), WorldA, back.AddSeconds(10));

        Assert.True(p.Route(Route((WorldA, Line(100))))[WorldA].Done);
    }

    // ---- Smaller ----

    /// <summary>The class says a store that stops being reported keeps its count; one that already counted does not.</summary>
    [Fact]
    public void Off_AStoreThatAlreadyCounted_KeepsItsCountWhenNoLongerReported()
    {
        var p = Off(300, Bags(0, Ret(10, T0)));
        Look(p, Bags(100, Ret(10, T1)));
        Look(p, Bags(0, Ret(110, T1.AddMinutes(5))));

        var r = Look(p, Bags(0))!;

        Assert.Equal((100, 200), (r.Have, r.ToGo));
    }

    /// <summary>Needed + held beyond int range: what was held must not count as arrived on the route.</summary>
    [Fact]
    public void Route_HugeQuantities_HeldIsNotCountedAsArrived()
    {
        var p = Lack(int.MaxValue, 1000, Bags(1000));
        Look(p, Bags(1000), WorldA);

        Assert.Equal(0, p.Route(Route((WorldA, Line(1000))))[WorldA].Lines[0].Got);
    }
}
