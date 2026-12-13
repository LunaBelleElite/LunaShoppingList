namespace LunaShoppingList.Core.Tests;

/// <summary>What the support log reads from disk, on made-up files.</summary>
public sealed class DiagnosticSourcesTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "lsl-sources-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);

    public DiagnosticSourcesTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, true);

    private static OwnedCache With(string retainer)
    {
        var cache = new OwnedCache();
        cache.ReplaceRetainer(1, retainer, Now, new Dictionary<uint, int> { [1] = 1 }, new Dictionary<uint, int>());
        return cache;
    }

    [Fact]
    public void OwnedRecords_TakeTheLiveOneForTheCurrentCharacter_AndTheFilesForTheOthers()
    {
        File.WriteAllText(Path.Combine(dir, "owned-100.json"), With("Stale").ToJson());
        File.WriteAllText(Path.Combine(dir, "owned-200.json"), With("Other").ToJson());
        File.WriteAllText(Path.Combine(dir, "owned-300.json"), "damaged");
        File.WriteAllText(Path.Combine(dir, "owned-300.json.bad"), "damaged");
        File.WriteAllText(Path.Combine(dir, "owned-200.json.tmp"), "damaged");

        var records = DiagnosticSources.OwnedRecords(dir, 100, With("Live"));

        Assert.Equal(3, records.Count);
        Assert.True(records[0].LoggedIn);
        Assert.Equal("Live", records[0].Cache!.Retainers[0].Name);
        Assert.Equal("Other", records[1].Cache!.Retainers[0].Name);
        Assert.False(records[1].LoggedIn);
        Assert.Null(records[2].Cache);
        Assert.NotNull(records[2].Error);
    }

    [Fact]
    public void OwnedRecords_WithNobodyLoggedInAndNoFolder_IsEmpty()
        => Assert.Empty(DiagnosticSources.OwnedRecords(Path.Combine(dir, "none"), 0, new OwnedCache()));

    [Fact]
    public void ArtisanConfig_IsParsed_OrSaysWhyNot()
    {
        var path = Path.Combine(dir, "Artisan.json");
        Assert.Contains("not found", DiagnosticSources.ArtisanConfig(path).Error);
        File.WriteAllText(path, """{"NewCraftingLists":[{"ID":1,"Name":"A","Recipes":[{"ID":5,"Quantity":2}]}]}""");
        Assert.Single(DiagnosticSources.ArtisanConfig(path).Lists!);
        File.WriteAllText(path, "{");
        var bad = DiagnosticSources.ArtisanConfig(path);
        Assert.Null(bad.Lists);
        Assert.NotNull(bad.Error);
    }

    [Fact]
    public void CrashReports_AreTheLastSevenDaysOfDalamudsFiles_NewestFirst()
    {
        void Make(string name, int daysAgo)
        {
            var path = Path.Combine(dir, name);
            File.WriteAllText(path, "secret contents");
            File.SetLastWriteTimeUtc(path, Now.AddDays(-daysAgo).UtcDateTime);
        }

        Make("dalamud_appcrash_old.log", 8);
        Make("dalamud_appcrash_a.log", 6);
        Make("dalamud_appcrash_b.log", 1);
        Make("dalamud.log", 0);
        var (crashes, error) = DiagnosticSources.CrashReports(dir, Now);
        Assert.Null(error);
        Assert.Equal(["dalamud_appcrash_b.log", "dalamud_appcrash_a.log"], crashes!.Select(c => c.FileName).ToArray());
        Assert.Equal(Now.AddDays(-1), crashes![0].At);
    }

    [Fact]
    public void CrashReports_WithNoFolder_SayWhy()
    {
        var (crashes, error) = DiagnosticSources.CrashReports(null, Now);
        Assert.Null(crashes);
        Assert.NotNull(error);
    }
}
