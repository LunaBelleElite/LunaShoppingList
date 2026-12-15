namespace LunaShoppingList.Core.Tests;

public sealed class CraftListKeyTests
{
    [Fact]
    public void For_TheSameListReopened_GivesTheSameKey()
        => Assert.Equal(CraftListKey.For("Submarine parts", _ => false), CraftListKey.For("Submarine parts", _ => false));

    // The key is the window's saved identity, so it must not change between game sessions.
    [Fact]
    public void For_IsTheSameInEverySession()
        => Assert.Equal("craft-3b1df25798938d55-1", CraftListKey.For("Submarine parts", _ => false));

    [Fact]
    public void For_DifferentLists_GiveDifferentKeys()
        => Assert.NotEqual(CraftListKey.For("Submarine parts", _ => false), CraftListKey.For("Airship parts", _ => false));

    [Fact]
    public void For_AListAlreadyOpen_GivesTheNextFreeKey()
    {
        var first = CraftListKey.For("Submarine parts", _ => false);
        var second = CraftListKey.For("Submarine parts", k => k == first);
        var third = CraftListKey.For("Submarine parts", k => k == first || k == second);

        Assert.Equal(3, new[] { first, second, third }.Distinct().Count());
        Assert.Equal(second, CraftListKey.For("Submarine parts", k => k == first || k == third));
    }
}
