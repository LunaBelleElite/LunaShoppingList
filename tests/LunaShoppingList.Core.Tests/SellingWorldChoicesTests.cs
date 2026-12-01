namespace LunaShoppingList.Core.Tests;

public class SellingWorldChoicesTests
{
    private static WorldInfo W(uint id, string name, string group = "Aether", bool isPublic = true) =>
        new(id, name, group, "NA", group, isPublic);

    private static UniversalisDataCenter Dc(string name, params uint[] ids) => new(name, "X", ids);

    private static string[] Names(IReadOnlyList<WorldInfo> l) => l.Select(w => w.Name).ToArray();

    [Fact]
    public void KeepsRealWorldsFromEveryGroup()
    {
        var worlds = new[] { W(1, "Adamantoise"), W(2, "Alpha", "Chaos"), W(3, "Aegis", "Elemental"), W(4, "Bismarck", "Materia") };
        var dcs = new[] { Dc("Aether", 1), Dc("Chaos", 2), Dc("Elemental", 3), Dc("Oceania", 4) };

        Assert.Equal(new[] { "Adamantoise", "Aegis", "Alpha", "Bismarck" }, Names(SellingWorldChoices.Build(worlds, dcs)));
    }

    [Fact]
    public void DropsAPublicWorldNoDataCenterLists_TheCloudCase()
    {
        var worlds = new[] { W(1, "Adamantoise"), W(900, "Cloud One", "NA Cloud DC (Beta)") };
        var dcs = new[] { Dc("Aether", 1) };

        Assert.Equal(new[] { "Adamantoise" }, Names(SellingWorldChoices.Build(worlds, dcs)));
    }

    [Fact]
    public void SortsByNameIgnoringCase()
    {
        var worlds = new[] { W(1, "zalera"), W(2, "Alpha"), W(3, "Bismarck"), W(4, "adamantoise") };

        Assert.Equal(new[] { "adamantoise", "Alpha", "Bismarck", "zalera" }, Names(SellingWorldChoices.Build(worlds, null)));
    }

    [Fact]
    public void ExcludesNonPublicAndBlankNamedWorlds()
    {
        var worlds = new[] { W(1, "Alpha"), W(2, "Hidden", isPublic: false), W(3, ""), W(4, "   ") };
        var dcs = new[] { Dc("Aether", 1, 2, 3, 4) };

        Assert.Equal(new[] { "Alpha" }, Names(SellingWorldChoices.Build(worlds, dcs)));
    }

    [Fact]
    public void NullKnownList_ReturnsTheUnfilteredPublicList()
    {
        var worlds = new[] { W(1, "Alpha"), W(900, "Cloud One", "NA Cloud DC (Beta)"), W(2, "Hidden", isPublic: false) };

        Assert.Equal(new[] { "Alpha", "Cloud One" }, Names(SellingWorldChoices.Build(worlds, null)));
    }

    [Fact]
    public void EmptyKnownList_ReturnsTheUnfilteredPublicList()
    {
        var worlds = new[] { W(1, "Alpha"), W(900, "Cloud One", "NA Cloud DC (Beta)") };

        Assert.Equal(new[] { "Alpha", "Cloud One" }, Names(SellingWorldChoices.Build(worlds, Array.Empty<UniversalisDataCenter>())));
    }

    [Fact]
    public void FilteringThatWouldEmptyTheList_FallsBackToTheUnfilteredList()
    {
        var worlds = new[] { W(1, "Alpha"), W(2, "Beta") };
        var dcs = new[] { Dc("Aether", 77, 78) };

        Assert.Equal(new[] { "Alpha", "Beta" }, Names(SellingWorldChoices.Build(worlds, dcs)));
    }

    [Fact]
    public void AnIdListedInTwoDataCenters_DoesNotDuplicateTheEntry()
    {
        var worlds = new[] { W(1, "Alpha"), W(2, "Beta") };
        var dcs = new[] { Dc("Aether", 1, 1, 2), Dc("Chaos", 1) };

        Assert.Equal(new[] { "Alpha", "Beta" }, Names(SellingWorldChoices.Build(worlds, dcs)));
    }

    [Fact]
    public void Resolve_UsesTheSavedWorldWhenItIsInTheChoices()
    {
        var alpha = W(1, "Alpha");
        var home = W(2, "Beta");

        Assert.Same(alpha, SellingWorldChoices.Resolve([alpha, home], 1, home));
    }

    [Fact]
    public void Resolve_FallsBackToHomeWhenTheSavedWorldIsNotInTheChoices()
    {
        var home = W(2, "Beta");
        var choices = SellingWorldChoices.Build([W(2, "Beta"), W(900, "Cloud One", "NA Cloud DC (Beta)")], [Dc("Aether", 2)]);

        Assert.Same(home, SellingWorldChoices.Resolve(choices, 900, home));
    }

    [Fact]
    public void Resolve_ZeroSavedIdMeansHome()
    {
        var home = W(2, "Beta");

        Assert.Same(home, SellingWorldChoices.Resolve([W(1, "Alpha"), home], 0, home));
    }

    [Fact]
    public void Resolve_NoHomeAndNoMatch_IsNull()
    {
        Assert.Null(SellingWorldChoices.Resolve([W(1, "Alpha")], 5, null));
    }
}
