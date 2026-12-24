using LunaShoppingList.Core;

namespace LunaShoppingList.Core.Tests;

/// <summary>The words for "not there" marks, and what the window showing the follow-up search needs for live progress.</summary>
public class MissingSearchViewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static OwnedReading Reading(long onPerson) => new(1, onPerson, onPerson, []);

    [Fact]
    public void MarkNote_NothingMarked_IsNull()
        => Assert.Null(MissingSearchView.MarkNote(0, 2));

    [Fact]
    public void MarkNote_EveryStackMarked()
    {
        Assert.Equal("not there", MissingSearchView.MarkNote(1, 1));
        Assert.Equal("not there", MissingSearchView.MarkNote(2, 2));
    }

    [Fact]
    public void MarkNote_SomeStacksMarked()
        => Assert.Equal("1 of 2 stacks not there", MissingSearchView.MarkNote(1, 2));

    [Fact]
    public void StackLabel_NamesTheSizeAndUnitPrice()
        => Assert.Equal("Stack of 1,020 at 1,500 gil each", MissingSearchView.StackLabel(new PriceStep(1500, 1020, false, T0)));

    [Fact]
    public void StackLabel_SaysWhenTheStackIsHq()
        => Assert.Equal("Stack of 20 HQ at 10 gil each", MissingSearchView.StackLabel(new PriceStep(10, 20, true, T0)));

    [Fact]
    public void StackLabel_CountsIdenticalStacks()
    {
        var step = new PriceStep(10, 20, false, T0);

        Assert.Equal("Stack of 20 at 10 gil each, 0 of 2", MissingSearchView.StackLabel(step, 0, 2));
        Assert.Equal("Stack of 20 at 10 gil each, 1 of 2", MissingSearchView.StackLabel(step, 1, 2));
    }

    [Fact]
    public void MarkedText_GivesTheNumber()
    {
        Assert.Equal("1 marked", MissingSearchView.MarkedText(1));
        Assert.Equal("1,200 marked", MissingSearchView.MarkedText(1200));
    }

    [Fact]
    public void MarkedText_AlsoCountsUnreachableWorlds()
    {
        Assert.Equal("1 world unreachable", MissingSearchView.MarkedText(0, 1));
        Assert.Equal("2 marked, 3 worlds unreachable", MissingSearchView.MarkedText(2, 3));
    }

    [Fact]
    public void UnreachableNote_SaysSo() => Assert.Equal("world unreachable", MissingSearchView.UnreachableNote);

    [Fact]
    public void SkipText_NothingRemembered_IsNull()
        => Assert.Null(MissingSearchView.SkipText(AvoidSnapshot.Empty, T0, _ => "w", _ => "i"));

    [Fact]
    public void SkipText_NamesWorldsThenItems_WithMinutesLeftRoundedUp()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld("k", 1, T0);
        memory.MarkItem("k", 100, 2, T0.AddMinutes(-3));
        var names = new Dictionary<uint, string> { [1] = "Behemoth", [2] = "Cactuar" };

        var text = MissingSearchView.SkipText(memory.Snapshot("k", T0.AddMinutes(3).AddSeconds(30)), T0.AddMinutes(3).AddSeconds(30), w => names[w], _ => "Ash Lumber");

        Assert.Equal("Skipping: Behemoth (unreachable, 12 min), Ash Lumber on Cactuar (9 min)", text);
    }

    [Fact]
    public void SkipText_LeavesOutItemsOfAWorldThatIsUnreachableAnyway()
    {
        var memory = new AvoidMemory();
        memory.MarkWorld("k", 1, T0);
        memory.MarkItem("k", 100, 1, T0);

        Assert.Equal("Skipping: Behemoth (unreachable, 15 min)", MissingSearchView.SkipText(memory.Snapshot("k", T0), T0, _ => "Behemoth", _ => "Ash Lumber"));
    }

    [Fact]
    public void NoListingsText_SaysSoPlainly_WhenNothingSkippedCouldBeWhy()
    {
        var memory = new AvoidMemory();
        memory.MarkItem("k", 200, 1, T0);

        Assert.Equal("No listings in the worlds you chose", MissingSearchView.NoListingsText(100, memory.Snapshot("k", T0), [new StackKey(200, 1, 1, 1, false)]));
        Assert.Equal("No listings in the worlds you chose", MissingSearchView.NoListingsText(100, AvoidSnapshot.Empty, null));
    }

    [Theory]
    [InlineData("world")]
    [InlineData("item")]
    [InlineData("leftOut")]
    public void NoListingsText_PointsAtTheMarks_WhenTheyCouldBeWhy(string skipped)
    {
        var memory = new AvoidMemory();
        if (skipped == "world")
            memory.MarkWorld("k", 1, T0);
        if (skipped == "item")
            memory.MarkItem("k", 100, 1, T0);
        StackKey[]? leftOut = skipped == "leftOut" ? [new StackKey(100, 1, 1, 1, false)] : null;

        Assert.Equal("Nothing is left outside what you marked", MissingSearchView.NoListingsText(100, memory.Snapshot("k", T0), leftOut));
    }

    [Fact]
    public void Records_AreNeverDoneByThemselves_AndHoldNothing()
    {
        var reading = Reading(7);
        var records = MissingSearchView.Records([100u], new Dictionary<uint, OwnedReading> { [100] = reading });

        var record = Assert.Single(records);
        Assert.Equal(new BuildRecord(100, int.MaxValue, 0, reading), record);
    }

    [Fact]
    public void Records_SkipAnItemWithNoReading_AndARepeat()
    {
        var records = MissingSearchView.Records([100u, 200u, 100u], new Dictionary<uint, OwnedReading> { [100] = Reading(0) });

        Assert.Equal(100u, Assert.Single(records).ItemId);
    }

    [Fact]
    public void ListQuantities_AddWhatWasHeld_AndKeepTheFirstEntry()
    {
        var quantities = MissingSearchView.ListQuantities(
            [(100u, 40), (200u, 5), (100u, 99)],
            new Dictionary<uint, int> { [100] = 10 });

        Assert.Equal(2, quantities.Count);
        Assert.Equal(50, quantities[100]);
        Assert.Equal(5, quantities[200]);
    }

    [Fact]
    public void ListQuantities_DoNotOverflow()
        => Assert.Equal(int.MaxValue, MissingSearchView.ListQuantities([(100u, int.MaxValue)], new Dictionary<uint, int> { [100] = 1 })[100]);

    private static IReadOnlyDictionary<uint, WorldProgress> TwoWorlds() => new Dictionary<uint, WorldProgress>
    {
        [1] = new(1, false, [new(100, 0, false, [false, false]), new(200, 3, false, [false])]),
        [2] = new(2, false, [new(200, 0, false, [false])]),
    };

    [Fact]
    public void WithDoneItems_TicksTheLinesOfADoneItem_AndLeavesTheRest()
    {
        var shown = MissingSearchView.WithDoneItems(TwoWorlds(), id => id == 100);

        var first = shown[1].Lines[0];
        Assert.True(first.Done);
        Assert.Equal([true, true], first.StacksDone);
        Assert.False(shown[1].Lines[1].Done);
        Assert.Equal(3, shown[1].Lines[1].Got);
        Assert.False(shown[1].Done);
        Assert.False(shown[2].Done);
    }

    [Fact]
    public void WithDoneItems_AWorldIsDoneWhenEveryLineIs()
    {
        var shown = MissingSearchView.WithDoneItems(TwoWorlds(), id => id == 200);

        Assert.True(shown[2].Done);
        Assert.False(shown[1].Done);
    }

    [Fact]
    public void WithDoneItems_KeepsALineTheRouteAlreadyTicked()
    {
        var route = new Dictionary<uint, WorldProgress> { [1] = new(1, true, [new(100, 5, true, [true])]) };

        var shown = MissingSearchView.WithDoneItems(route, _ => false);

        Assert.True(shown[1].Done);
        Assert.True(shown[1].Lines[0].Done);
    }
}
