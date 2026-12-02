using LunaShoppingList.Core;
using Xunit;

namespace LunaShoppingList.Core.Tests;

public class TravelScopeResolverTests
{
    // Fixture only: realistic example names, not Core data.
    private static readonly WorldInfo[] Worlds =
    [
        W(1, "Adamantoise", "Aether", "North America"),
        W(2, "Cactuar", "Aether", "North America"),
        W(3, "Ragnarok", "Chaos", "Europe"),
        W(4, "Cerberus", "Chaos", "Europe"),
        W(5, "Alpha", "Light", "Europe"),
        W(6, "Ravana", "Materia", "Oceania"),
        W(7, "Bismarck", "Materia", "Oceania"),
        W(8, "Behemoth", "Primal", "North America"),
        W(9, "Halicarnassus", "Crystal", "North America"),
        W(10, "Cuchulainn", "Dynamis", "North America"),
        W(11, "Aegis", "Elemental", "Japan"),
        W(12, "Gungnir", "Elemental", "Japan"),
        W(99, "TestWorld", "Aether", "North America", isPublic: false),
        W(98, "TestChaos", "Chaos", "Europe", isPublic: false),
        W(97, "TestMateria", "Materia", "Oceania", isPublic: false),
        W(96, "TestElemental", "Elemental", "Japan", isPublic: false),
    ];

    private static WorldInfo W(uint id, string name, string dc, string region, bool isPublic = true) =>
        new(id, name, dc, region, dc, isPublic);

    private static WorldInfo ById(uint id) => Worlds.Single(w => w.Id == id);

    private static string[] Names(TravelScopeResult r) => r.Worlds.Select(w => w.Name).ToArray();

    [Fact]
    public void CrossWorld_AetherWorld_SeesAllNorthAmericanDcsButNotMateria()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(1), Worlds);
        Assert.Equal(
            ["Adamantoise", "Cactuar", "Halicarnassus", "Cuchulainn", "Behemoth"],
            Names(r));
        Assert.Equal(["Aether", "Crystal", "Dynamis", "Primal"], r.UniversalisScopes);
        Assert.DoesNotContain(r.Worlds, w => w.DataCenter == "Materia");
    }

    [Fact]
    public void CrossWorld_MateriaWorld_SeesOnlyOceania()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(6), Worlds);
        Assert.Equal(["Bismarck", "Ravana"], Names(r));
        Assert.Equal(["Materia"], r.UniversalisScopes);
    }

    [Fact]
    public void CrossWorld_ChaosWorld_SeesEurope()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(3), Worlds);
        Assert.Equal(["Cerberus", "Ragnarok", "Alpha"], Names(r));
        Assert.Equal(["Chaos", "Light"], r.UniversalisScopes);
    }

    [Fact]
    public void CrossDataCenter_FromNorthAmerica_ReturnsOwnRegionPlusChaosAndMateria_PublicWorldsOnly()
    {
        // Superseded 2026-12-01: before Data Center Travel covered NA and Europe this was own region plus
        // Materia (7 worlds, scopes Aether/Crystal/Dynamis/Materia/Primal, nothing from Chaos).
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(1), Worlds);
        Assert.Equal(
            ["Adamantoise", "Cactuar", "Cerberus", "Ragnarok", "Halicarnassus", "Cuchulainn", "Bismarck", "Ravana", "Behemoth"],
            Names(r));
        Assert.DoesNotContain(r.Worlds, w => w.Id is 99 or 98 or 97 or 96);
        Assert.DoesNotContain(r.Worlds, w => w.PhysicalDataCenter == "Elemental");
        Assert.DoesNotContain(r.Worlds, w => w.PhysicalDataCenter == "Light");
        Assert.Equal(
            ["Aether", "Chaos", "Crystal", "Dynamis", "Materia", "Primal"],
            r.UniversalisScopes);
    }

    [Fact]
    public void CrossDataCenter_FromEurope_ReturnsEuropePlusAetherAndMateria()
    {
        // Superseded 2026-12-01: before, Europe got Europe plus Materia and no North America worlds.
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(3), Worlds);
        Assert.Equal(["Adamantoise", "Cactuar", "Cerberus", "Ragnarok", "Alpha", "Bismarck", "Ravana"], Names(r));
        Assert.DoesNotContain(r.Worlds, w => w.PhysicalDataCenter is "Elemental" or "Primal" or "Crystal" or "Dynamis");
        Assert.DoesNotContain(r.Worlds, w => !w.IsPublic);
    }

    [Fact]
    public void CrossDataCenter_FromJapan_ReturnsOwnRegionPlusMateriaOnly()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(11), Worlds);
        Assert.Equal(["Aegis", "Gungnir", "Bismarck", "Ravana"], Names(r));
        Assert.DoesNotContain(r.Worlds, w => w.PhysicalDataCenter is "Aether" or "Chaos");
        Assert.DoesNotContain(r.Worlds, w => !w.IsPublic);
    }

    [Fact]
    public void CrossDataCenter_FromUnknownGroup_ReturnsOwnRegionPlusMateriaOnly()
    {
        var current = W(500, "Elsewhere", "Primal", "North America");
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, Worlds);
        Assert.Equal(["Adamantoise", "Cactuar", "Halicarnassus", "Cuchulainn", "Bismarck", "Ravana", "Behemoth", "Elsewhere"], Names(r));
        Assert.DoesNotContain(r.Worlds, w => w.PhysicalDataCenter is "Chaos" or "Elemental");
    }

    [Fact]
    public void CrossDataCenter_FromBlankPhysicalGroup_ReturnsOwnRegionPlusMateriaOnly()
    {
        var current = new WorldInfo(500, "Elsewhere", "Primal", "North America", "", true);
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, Worlds);
        Assert.Equal(["Adamantoise", "Cactuar", "Halicarnassus", "Cuchulainn", "Bismarck", "Ravana", "Behemoth", "Elsewhere"], Names(r));
    }

    [Theory]
    [InlineData("aether")]
    [InlineData("AETHER")]
    public void CrossDataCenter_OriginGroupMatchIgnoresCase(string physical)
    {
        var current = new WorldInfo(500, "Elsewhere", "Aether", "North America", physical, true);
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, Worlds);
        Assert.Contains(r.Worlds, w => w.Name == "Cerberus");
        Assert.Contains(r.Worlds, w => w.Name == "Bismarck");
    }

    [Theory]
    [InlineData(TravelScopeKind.CrossDataCenter, 1u)]
    [InlineData(TravelScopeKind.CrossDataCenter, 3u)]
    [InlineData(TravelScopeKind.CrossDataCenter, 6u)]
    [InlineData(TravelScopeKind.CrossDataCenter, 11u)]
    [InlineData(TravelScopeKind.CrossWorld, 1u)]
    [InlineData(TravelScopeKind.CrossWorld, 3u)]
    [InlineData(TravelScopeKind.CrossWorld, 6u)]
    [InlineData(TravelScopeKind.CrossWorld, 11u)]
    public void CurrentWorldIsAlwaysIncluded(TravelScopeKind kind, uint id)
    {
        var r = TravelScopeResolver.Resolve(kind, ById(id), Worlds);
        Assert.Contains(r.Worlds, w => w.Id == id);
    }

    [Theory]
    [InlineData(1u, new[] { "Adamantoise", "Cactuar", "Halicarnassus", "Cuchulainn", "Behemoth" })]
    [InlineData(3u, new[] { "Cerberus", "Ragnarok", "Alpha" })]
    [InlineData(6u, new[] { "Bismarck", "Ravana" })]
    [InlineData(11u, new[] { "Aegis", "Gungnir" })]
    public void CrossWorld_UnchangedFromEachOrigin(uint id, string[] expected)
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(id), Worlds);
        Assert.Equal(expected, Names(r));
    }

    [Fact]
    public void CrossDataCenter_NonPublicWorldsInDestinationGroupsAreExcluded()
    {
        foreach (var origin in new uint[] { 1, 3, 6, 11 })
        {
            var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(origin), Worlds);
            Assert.DoesNotContain(r.Worlds, w => w.Id is 96 or 97 or 98 or 99);
        }
    }

    [Fact]
    public void CrossDataCenter_FromMateria_ReturnsOnlyMateria()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(6), Worlds);
        Assert.Equal(["Bismarck", "Ravana"], Names(r));
    }

    [Theory]
    [InlineData(TravelScopeKind.CrossWorld)]
    [InlineData(TravelScopeKind.CrossDataCenter)]
    public void NonPublicWorldsExcluded(TravelScopeKind kind)
    {
        var r = TravelScopeResolver.Resolve(kind, ById(1), Worlds);
        Assert.DoesNotContain(r.Worlds, w => !w.IsPublic);
    }

    [Fact]
    public void NonPublicCurrentWorldPresentInAll_IsNotIncluded()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(99), Worlds);
        Assert.DoesNotContain(r.Worlds, w => w.Id == 99);
        Assert.Contains(r.Worlds, w => w.Id == 1);
    }

    [Fact]
    public void CurrentAbsentFromAll_IsIncludedEvenIfNonPublic()
    {
        var current = W(500, "Elsewhere", "Aether", "North America", isPublic: false);
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, current, Worlds);
        Assert.Equal(1, r.Worlds.Count(w => w.Id == 500));
    }

    [Fact]
    public void CurrentAbsentFromAll_CrossDataCenter_IsIncluded()
    {
        var current = W(500, "Elsewhere", "Zed", "Mars");
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, Worlds);
        Assert.Equal(["Bismarck", "Ravana", "Elsewhere"], Names(r));
        Assert.Contains("Zed", r.UniversalisScopes);
    }

    [Fact]
    public void EmptyAll_ReturnsJustCurrent()
    {
        foreach (var kind in new[] { TravelScopeKind.CrossWorld, TravelScopeKind.CrossDataCenter })
        {
            var r = TravelScopeResolver.Resolve(kind, ById(1), []);
            Assert.Equal(["Adamantoise"], Names(r));
            Assert.Equal(["Aether"], r.UniversalisScopes);
        }
    }

    [Fact]
    public void CurrentInAll_IsNotDuplicated()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(1), Worlds);
        Assert.Equal(1, r.Worlds.Count(w => w.Id == 1));
    }

    [Fact]
    public void DuplicateIdsInAll_AreCollapsed()
    {
        var dup = Worlds.Concat(Worlds).ToArray();
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(1), dup);
        // Superseded 2026-12-01: was 7 before Chaos joined the Aether route.
        Assert.Equal(9, r.Worlds.Count);
        Assert.Equal(r.Worlds.Count, r.Worlds.Select(w => w.Id).Distinct().Count());
    }

    // ---- qa-tester additions (2026-11-21): duplicate Ids that are NOT identical copies ----

    [Fact]
    public void DuplicateId_CurrentWorldWinsOverItsConflictingCopyInAll()
    {
        var current = W(1, "Adamantoise", "Aether", "North America");
        var all = new[] { W(1, "Renamed", "Primal", "North America"), W(2, "Cactuar", "Aether", "North America") };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, current, all);
        var one = Assert.Single(r.Worlds, w => w.Id == 1);
        Assert.Equal("Adamantoise", one.Name);
        Assert.Equal("Aether", one.DataCenter);
        Assert.Equal(["Aether"], r.UniversalisScopes);
    }

    [Fact]
    public void DuplicateId_FirstPublicCopyInAllWinsAndInputOrderDecides()
    {
        var current = W(1, "Cur", "Aether", "R");
        var first = W(5, "First", "Aether", "R");
        var second = W(5, "Second", "Aether", "R");
        Assert.Equal("First", Assert.Single(TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, [current, first, second]).Worlds, w => w.Id == 5).Name);
        Assert.Equal("Second", Assert.Single(TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, [current, second, first]).Worlds, w => w.Id == 5).Name);
    }

    [Fact]
    public void DuplicateId_NonPublicCopyDoesNotShadowAPublicCopy()
    {
        var current = W(1, "Cur", "Aether", "R");
        var hidden = W(5, "Hidden", "Aether", "R", isPublic: false);
        var visible = W(5, "Visible", "Aether", "R");
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, [hidden, visible]);
        Assert.Equal("Visible", Assert.Single(r.Worlds, w => w.Id == 5).Name);
    }

    [Fact]
    public void NullEntriesInAll_AreIgnored()
    {
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(1), [null!, ById(2), null!]);
        Assert.Equal(["Adamantoise", "Cactuar"], Names(r));
    }

    [Fact]
    public void Order_IsDeterministicUnderShuffle()
    {
        string[] expected =
        [
            // Superseded 2026-12-01: Cerberus and Ragnarok (Chaos) added to the Aether route.
            "Adamantoise", "Cactuar", "Cerberus", "Ragnarok", "Halicarnassus", "Cuchulainn",
            "Bismarck", "Ravana", "Behemoth",
        ];
        var rng = new Random(12345);
        for (var i = 0; i < 20; i++)
        {
            var shuffled = Worlds.OrderBy(_ => rng.Next()).ToArray();
            var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, ById(1), shuffled);
            Assert.Equal(expected, Names(r));
        }
    }

    [Fact]
    public void Order_IsDataCenterThenNameThenId_IgnoreCase()
    {
        // Ids 1 and 2 share DC and name (case differs), so Id decides; "aether"/"beta" sorts after "Aether"/"Alpha".
        var all = new[]
        {
            W(3, "beta", "aether", "R"),
            W(2, "alpha", "Aether", "R"),
            W(1, "Alpha", "Aether", "R"),
            W(4, "Zed", "Aether", "R"),
            W(5, "Mid", "bravo", "R"),
        };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, all[1], all);
        Assert.Equal([1u, 2u, 3u, 4u, 5u], r.Worlds.Select(w => w.Id).ToArray());
    }

    [Fact]
    public void RegionAndDataCenterComparison_IgnoreCase()
    {
        var all = new[]
        {
            W(1, "A", "Aether", "North America"),
            W(2, "B", "PRIMAL", "NORTH AMERICA"),
            W(3, "C", "aether", "north america"),
        };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, all[0], all);
        Assert.Equal(3, r.Worlds.Count);
        // Aether and aether collapse to one scope.
        Assert.Equal(2, r.UniversalisScopes.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("   ")]
    public void CrossWorld_EmptyRegion_FailsSafeToOwnDataCenter(string? region)
    {
        var current = W(1, "Adamantoise", "Aether", region!);
        var all = new[]
        {
            current,
            W(2, "Cactuar", "Aether", region!),
            W(8, "Behemoth", "Primal", "North America"),
            W(6, "Ravana", "Materia", region!),
        };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, current, all);
        Assert.Equal(["Adamantoise", "Cactuar"], Names(r));
        Assert.Equal(["Aether"], r.UniversalisScopes);
    }

    [Fact]
    public void CrossWorld_EmptyRegionOnOthers_DoesNotMatchRealRegionCurrent()
    {
        var all = new[] { W(1, "A", "X", "Reg"), W(2, "B", "Y", "") };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, all[0], all);
        Assert.Equal(["A"], Names(r));
    }

    [Fact]
    public void CrossDataCenter_EmptyRegion_FailsSafeToOwnDataCenterPlusRouteGroups()
    {
        // Superseded 2026-12-01: the route follows the physical group (Aether), so Chaos joins; before it was
        // own data center plus Materia only (Aether, Materia).
        var current = W(1, "Adamantoise", "Aether", "");
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossDataCenter, current, Worlds);
        Assert.Equal(["Adamantoise", "Cactuar", "Cerberus", "Ragnarok", "Bismarck", "Ravana"], Names(r));
        Assert.Equal(["Aether", "Chaos", "Materia"], r.UniversalisScopes);
    }

    [Fact]
    public void Scopes_AreDistinctAndSortedOrdinalIgnoreCase()
    {
        var all = new[]
        {
            W(1, "A", "crystal", "R"), W(2, "B", "Aether", "R"), W(3, "C", "Crystal", "R"),
            W(4, "D", "Primal", "R"), W(5, "E", "Aether", "R"),
        };
        var r = TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, all[1], all);
        Assert.Equal(3, r.UniversalisScopes.Count);
        Assert.Equal("Aether", r.UniversalisScopes[0]);
        Assert.Equal("Primal", r.UniversalisScopes[2]);
    }

    [Fact]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, null!, Worlds));
        Assert.Throws<ArgumentNullException>(() => TravelScopeResolver.Resolve(TravelScopeKind.CrossWorld, ById(1), null!));
    }

    [Fact]
    public void UndefinedKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelScopeResolver.Resolve((TravelScopeKind)99, ById(1), Worlds));
    }
}
