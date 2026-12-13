using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

public class LiveProgressViewTests
{
    private const ulong Me = 77;

    private static OwnedReading Reading(long bags) => new(Me, bags, bags, []);

    [Fact]
    public void Records_TakesNeededHeldAndReading_PerItem()
    {
        var a = Reading(5);
        var b = Reading(0);
        var records = LiveProgressView.Records(
            [(100u, 120), (200u, 30)],
            new Dictionary<uint, int> { [100] = 180 },
            new Dictionary<uint, OwnedReading> { [100] = a, [200] = b });

        Assert.Equal(2, records.Count);
        Assert.Equal(new BuildRecord(100, 120, 180, a), records[0]);
        Assert.Equal(new BuildRecord(200, 30, 0, b), records[1]);
    }

    [Fact]
    public void Records_ItemWithNoReading_GetsNoRecord()
    {
        var records = LiveProgressView.Records(
            [(100u, 120), (200u, 30)],
            new Dictionary<uint, int>(),
            new Dictionary<uint, OwnedReading> { [200] = Reading(1) });

        Assert.Equal(200u, Assert.Single(records).ItemId);
    }

    [Fact]
    public void Records_RepeatedItem_KeepsTheFirstOnly()
    {
        var records = LiveProgressView.Records(
            [(100u, 120), (100u, 7)],
            new Dictionary<uint, int>(),
            new Dictionary<uint, OwnedReading> { [100] = Reading(1) });

        Assert.Equal(120, Assert.Single(records).Needed);
        // And the tracker accepts the result (it would throw on a repeated id).
        _ = new LiveProgress(false, records);
    }

    [Fact]
    public void ItemTitle_BoxOff_Counting()
        => Assert.Equal("Cloudsail: got 180 of 300, 120 to go (plan buys 300)",
            LiveProgressView.ItemTitle("Cloudsail", false, new ItemProgress(1, 180, 300), 300, 300, 0, 0));

    [Fact]
    public void ItemTitle_BoxOn_Counting()
        => Assert.Equal("Cloudsail: have 180 of 300, 120 to go (plan buys 120)",
            LiveProgressView.ItemTitle("Cloudsail", true, new ItemProgress(1, 180, 300), 300, 120, 0, 0));

    [Fact]
    public void ItemTitle_Done_HasNoPlanPart()
        => Assert.Equal("Cloudsail: done, got 300 of 300",
            LiveProgressView.ItemTitle("Cloudsail", false, new ItemProgress(1, 300, 300), 300, 320, 0, 20));

    [Fact]
    public void ItemTitle_DoneBoxOn_SaysHave()
        => Assert.Equal("Cloudsail: done, have 300 of 300",
            LiveProgressView.ItemTitle("Cloudsail", true, new ItemProgress(1, 300, 300), 300, 120, 0, 0));

    [Fact]
    public void ItemTitle_CountNotKnown_SaysNeed()
        => Assert.Equal("Cloudsail: need 1,300 (plan buys 1,300)",
            LiveProgressView.ItemTitle("Cloudsail", false, null, 1300, 1300, 0, 0));

    [Fact]
    public void ItemTitle_Short()
        => Assert.Equal("Cloudsail: got 0 of 300, 300 to go (plan buys 280, short by 20)",
            LiveProgressView.ItemTitle("Cloudsail", false, new ItemProgress(1, 0, 300), 300, 280, 20, 0));

    [Fact]
    public void ItemTitle_Surplus()
        => Assert.Equal("Cloudsail: need 300 (plan buys 320, surplus 20)",
            LiveProgressView.ItemTitle("Cloudsail", false, null, 300, 320, 0, 20));

    [Fact]
    public void ItemTitle_ShortWinsOverSurplus()
        => Assert.Equal("Cloudsail: need 300 (plan buys 280, short by 20)",
            LiveProgressView.ItemTitle("Cloudsail", false, null, 300, 280, 20, 5));

    [Fact]
    public void WorldSuffix_NotDone()
        => Assert.Equal(", 3 items, 12,000 gil", LiveProgressView.WorldSuffix(false, 3, 12000));

    [Fact]
    public void WorldSuffix_Done()
        => Assert.Equal(", done, 3 items, 12,000 gil", LiveProgressView.WorldSuffix(true, 3, 12000));

    [Fact]
    public void WorldSuffix_OneItem()
        => Assert.Equal(", 1 item, 500 gil", LiveProgressView.WorldSuffix(false, 1, 500));

    [Fact]
    public void LineNote_Done()
        => Assert.Equal("done", LiveProgressView.LineNote(new LineProgress(1, 119, true, [true, true]), 119));

    [Fact]
    public void LineNote_DoneEvenWithFewerCounted()
        => Assert.Equal("done", LiveProgressView.LineNote(new LineProgress(1, 0, true, [true]), 119));

    [Fact]
    public void LineNote_PartBought()
        => Assert.Equal("got 20 of 1,119", LiveProgressView.LineNote(new LineProgress(1, 20, false, [true, false]), 1119));

    [Fact]
    public void LineNote_NothingYet_IsNull()
        => Assert.Null(LiveProgressView.LineNote(new LineProgress(1, 0, false, [false]), 119));

    [Fact]
    public void LineNote_NoProgress_IsNull()
        => Assert.Null(LiveProgressView.LineNote(null, 119));
}
