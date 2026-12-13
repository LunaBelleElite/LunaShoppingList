namespace LunaShoppingList.Core.Tests;

/// <summary>
/// A whole support log built from made-up files and made-up game data: no character, retainer or computer user name, profile
/// path or content id survives, whichever way it got in.
/// </summary>
public sealed class DiagnosticEndToEndTests : IDisposable
{
    private const ulong Me = 18014398512345678;
    private const ulong Alt = 18014398587654321;
    private static readonly DateTimeOffset Now = new(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] Secrets =
    [
        "Tvi", "Zhel", "Nako", "Oziah", "Quern", "Zimsy", "Vok", "boro", "Pell", "Quorra", "Brindle", "Qorin", "Wrenfield",
        "18014398512345678", "18014398587654321",
    ];

    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-e2e-" + Guid.NewGuid().ToString("N"));
    private string Launcher => Path.Combine(root, "Users", "Wrenfield", "XIVLauncher");
    private string Config => Path.Combine(Launcher, "pluginConfigs", "LunaShoppingList");

    public DiagnosticEndToEndTests() => Directory.CreateDirectory(Config);

    public void Dispose() => Directory.Delete(root, true);

    private static OwnedCache Retainer(string name, ulong id)
    {
        var cache = new OwnedCache();
        cache.ReplaceRetainer(id, name, Now.AddHours(-1), new Dictionary<uint, int> { [5057] = 4 }, new Dictionary<uint, int>());
        return cache;
    }

    private string BuildReport()
    {
        // The other character's record, and one that is damaged.
        File.WriteAllText(Path.Combine(Config, $"owned-{Alt}.json"), Retainer("Pell-Quorra", 2).ToJson());
        File.WriteAllText(Path.Combine(Config, "owned-18014398500000001.json"), "damaged");
        var artisanConfig = Path.Combine(Launcher, "pluginConfigs", "Artisan.json");
        File.WriteAllText(artisanConfig, """{"NewCraftingLists":[{"ID":1,"Name":"Zimsy's restock","Recipes":[{"ID":5,"Quantity":2}]}]}""");
        File.WriteAllText(Path.Combine(Launcher, "dalamud_appcrash_20260319.log"), "Tvi'ra crashed");
        File.SetLastWriteTimeUtc(Path.Combine(Launcher, "dalamud_appcrash_20260319.log"), Now.AddDays(-1).UtcDateTime);

        // A retainer and a character seen only in an earlier session.
        var names = new KnownNamesFile(Config);
        names.Add(["Oziah Quern"], ["Brindle"]);

        using var log = new PluginLogFile(Path.Combine(Config, "logs"), null);
        log.Write("2026-03-20T10:00:00.000Z [INF] LSL session started");
        log.Record(Now, PluginLogLevel.Warning, "The record could not be read and was kept as owned-{Id}.json.bad", [Me], null);
        log.Record(Now, PluginLogLevel.Warning, "Could not read Artisan config", null,
            new IOException($"Artisan config not found at {artisanConfig}."));
        log.Record(Now, PluginLogLevel.Information, "[LSL] {Line}", ["  Vok'boro's list"], null);
        log.Record(Now, PluginLogLevel.Debug, "path {Path}", [Path.Combine(Config, $"owned-{Me}.json")], null);
        log.Record(Now, PluginLogLevel.Debug, "elsewhere C:\\Users\\Wrenfield\\Desktop\\x for Qorin on {Id}", [Alt], null);
        log.Record(Now, PluginLogLevel.Debug, "saved to {Path}", [Path.Combine(root, "Users", "Wrenfield", "Documents", "a.txt")], null);
        log.Write("2026-03-20T11:00:00.000Z [INF] LSL session started");

        var snapshot = new DiagnosticSnapshot
        {
            PluginVersion = "1.3.0.0",
            CreatedAt = Now,
            ConfigDirectory = Config,
            ArtisanConfigPath = artisanConfig,
            LauncherDirectory = Launcher,
            UserName = "Qorin",
            Note = "Tvi'ra Zhel-Nako here, TVIRAs retainer zimsy and Brindle lost items. See " + Config + " and Zhel's alt Oziah.",
            Environment = [new("Operating system", "made up")],
            SettingLines = [new("Odd", "made for Vokboro")],
            Companions = [new("Artisan", "loaded 1.0", "no: IpcError at " + Launcher)],
            ShoppingLists = [new() { Id = "abcdef01-2345-4678-9abc-def012345678", Name = "Pell's mats for Tvi'ra", Items = [new() { ItemId = 5057, Quantity = 2 }] }],
            ArtisanFromIpc = [new(1, "Zimsy's restock"), new(2, "Quern gifts")],
            ContentId = Me,
            CurrentOwned = Retainer("Zimsy", 1),
            CharacterNames = ["Tvi'ra Zhel-Nako"],
            RosterNames = ["Zimsy", "Vok'boro"],
        };
        var input = DiagnosticGather.Gather(snapshot, log, names, Path.Combine(root, "Users", "Wrenfield"), CancellationToken.None);
        var result = ReportFile.Write(Path.Combine(Config, "reports"), Now, DiagnosticReport.Build(input), CancellationToken.None);
        Assert.True(result.Ok, result.Error);
        return File.ReadAllText(result.Path!);
    }

    [Fact]
    public void NoNamePathOrContentId_Survives()
    {
        var report = BuildReport();
        foreach (var secret in Secrets)
            Assert.DoesNotContain(secret, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(root, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("abcdef01-2345", report);
    }

    [Fact]
    public void TheReportStillSaysWhatHappened()
    {
        var report = BuildReport();
        Assert.Contains("Character 1 here", report);
        Assert.Contains("<config>", report);
        Assert.Contains("<user-profile>" + Path.DirectorySeparatorChar + "Documents", report);
        Assert.Contains("owned-<id>.json", report);
        Assert.Contains("Previous session: did not end cleanly\n", report);
        Assert.Contains("dalamud_appcrash_20260319.log at ", report);
        Assert.Contains("1: \"Retainer 1's restock\", 1 entries, readable\n", report);
        Assert.Contains("5057 x 4", report);
        Assert.Contains("could not be read", report);
        Assert.Contains("5057 x 2", report);
    }

    [Fact]
    public void TheNamesSeen_AreRememberedForLater()
    {
        BuildReport();
        var known = new KnownNamesFile(Config).Read();
        Assert.Contains("Tvi'ra Zhel-Nako", known.Characters);
        Assert.Contains("Pell-Quorra", known.Retainers);
        Assert.Contains("Vok'boro", known.Retainers);
        Assert.Contains("Zimsy", known.Retainers);
    }
}
