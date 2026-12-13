using System.Runtime.InteropServices;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using LunaShoppingList.Core;

namespace LunaShoppingList.Adapters;

/// <summary>
/// The game side of the support log: copies on the draw thread what only lives there, then lets Core read the files, build the
/// text and write it in a task (one at a time, cancelled on unload). Also keeps the known-names file up to date. What goes into
/// the text, and every privacy rule, is Core's (<see cref="DiagnosticReport"/>). Never throws. Compile-checked only.
/// </summary>
internal sealed class DiagnosticReportWriter : IDisposable
{
    private const long NoteNamesEveryMs = 10_000;

    private readonly IDalamudPluginInterface pi;
    private readonly IDataManager data;
    private readonly IPlayerState player;
    private readonly IClientState clientState;
    private readonly IFramework framework;
    private readonly Configuration config;
    private readonly OwnedItemsService owned;
    private readonly PluginLogFile? logFile;
    private readonly IPluginLog log;
    private readonly KnownNamesFile? knownNames;
    private readonly ReportRunner runner = new();
    private long nextNoteMs;
    private bool noteFailureLogged;

    public DiagnosticReportWriter(IDalamudPluginInterface pi, IDataManager data, IPlayerState player, IClientState clientState,
        IFramework framework, Configuration config, OwnedItemsService owned, PluginLogFile? logFile, IPluginLog log)
    {
        this.pi = pi;
        this.data = data;
        this.player = player;
        this.clientState = clientState;
        this.framework = framework;
        this.config = config;
        this.owned = owned;
        this.logFile = logFile;
        this.log = log;
        knownNames = Safe(() => new KnownNamesFile(pi.GetPluginConfigDirectory()));
        framework.Update += NoteNames;
    }

    public bool Running => runner.Running;

    /// <summary>The newest finished report's result, or null.</summary>
    public DiagnosticWriteResult? Last => runner.Last;

    /// <summary>Starts one report with the player's note. Call on the draw thread.</summary>
    public void Start(string note)
    {
        if (runner.Running)
            return;
        log.Information("Support log requested");
        try
        {
            var snapshot = Snapshot(note);
            var profile = Safe(() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            runner.Start(token => Create(snapshot, profile, token));
        }
        catch (Exception ex)
        {
            log.Error(ex, "Support log could not be started");
            runner.Start(_ => DiagnosticWriteResult.Failed(ex.Message));
        }
    }

    // Runs in the runner's task, which turns anything thrown here into a failed result.
    private DiagnosticWriteResult Create(DiagnosticSnapshot snapshot, string? profile, CancellationToken token)
    {
        try
        {
            var input = DiagnosticGather.Gather(snapshot, logFile, knownNames, profile, token);
            var text = DiagnosticReport.Build(input, token);
            var result = ReportFile.Write(Path.Combine(snapshot.ConfigDirectory, "reports"), snapshot.CreatedAt, text, token);
            if (result.Ok)
                log.Information("Support log written: {File}", Path.GetFileName(result.Path!));
            else
                log.Error("Support log could not be written: {Reason}", result.Error!);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Support log could not be written");
            throw;
        }
    }

    public void Dispose()
    {
        framework.Update -= NoteNames;
        runner.Dispose();
    }

    // Every part is read on its own: one that fails is left out or says so, and the report is still made.
    private DiagnosticSnapshot Snapshot(string note)
    {
        var configDirectory = pi.GetPluginConfigDirectory();
        var pluginConfigs = Safe(() => pi.ConfigDirectory.Parent);
        var current = owned.Current;
        var (artisanLists, artisanAnswer, artisanError) = AskArtisan();
        var installed = Safe(() => pi.InstalledPlugins.Select(p => (p.InternalName, p.Version.ToString(), p.IsLoaded)).ToList());
        string State(string name) => installed is null ? "unknown" : SessionLog.PluginState(name, installed);
        var pluginFolder = Safe(() => pi.AssemblyLocation.DirectoryName);

        return new DiagnosticSnapshot
        {
            PluginVersion = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown",
            CreatedAt = DateTimeOffset.Now,
            ConfigDirectory = configDirectory,
            ArtisanConfigPath = pluginConfigs is null ? null : Path.Combine(pluginConfigs.FullName, "Artisan.json"),
            LauncherDirectory = pluginConfigs?.Parent?.FullName,
            UserName = Safe(() => Environment.UserName),
            Note = note,
            Environment = EnvironmentLines(),
            SettingLines = Safe(() => DiagnosticReport.SettingLines(config)) ?? [new("settings", "(could not be read)")],
            Companions =
            [
                new("Artisan", State("Artisan"), artisanAnswer),
                new("Allagan Tools", State("InventoryTools"), Ask(() =>
                    pi.GetIpcSubscriber<bool>("AllaganTools.IsInitialized").InvokeFunc() ? "yes, ready" : "yes, still starting")),
                new("Lifestream", State("Lifestream"), Ask(() =>
                    pi.GetIpcSubscriber<bool>("Lifestream.IsBusy").InvokeFunc() ? "yes, busy" : "yes, idle")),
            ],
            ShoppingLists = Safe(() => DiagnosticReport.CopyLists(config.CustomLists)) ?? [],
            ArtisanFromIpc = artisanLists,
            ArtisanError = artisanError,
            ContentId = current.ContentId,
            CurrentOwned = current.ContentId == 0 ? null : current.Cache,
            CharacterNames = LoggedInName(),
            RosterNames = RetainerRosterNames.Read(),
            Paths = string.IsNullOrWhiteSpace(pluginFolder) ? [] : [new DiagnosticPath(pluginFolder, "<plugin-folder>")],
        };
    }

    private (IReadOnlyList<ArtisanListInfo>? Lists, string Answer, string? Error) AskArtisan()
    {
        try
        {
            var lists = pi.GetIpcSubscriber<Dictionary<int, string>>("Artisan.GetLists").InvokeFunc()
                .Select(kv => new ArtisanListInfo(kv.Key, kv.Value)).ToList();
            return (lists, "yes", null);
        }
        catch (Exception ex)
        {
            var error = "no (" + ex.GetType().Name + ")";
            return (null, error, error);
        }
    }

    private static string Ask(Func<string> call)
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            return "no (" + ex.GetType().Name + ")";
        }
    }

    private IReadOnlyList<KeyValuePair<string, string?>> EnvironmentLines()
    {
        var lines = new List<KeyValuePair<string, string?>>();
        void Add(string label, Func<string?> read) => lines.Add(new(label, Ask(() => read() ?? "")));
        Add("Dalamud version", () => pi.GetDalamudVersion().Version.ToString());
        Add("Dalamud API level (plugin)", () => pi.Manifest.DalamudApiLevel.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("Dev plugin", () => pi.IsDev.ToString());
        Add("Game version", () => data.GameData.Repositories.TryGetValue("ffxiv", out var repo) ? repo.Version : null);
        Add("Game language", () => clientState.ClientLanguage.ToString());
        Add("Dalamud language", () => pi.UiLanguage);
        Add("Operating system", () => RuntimeInformation.OSDescription);
        Add(".NET runtime", () => Environment.Version.ToString());
        return lines;
    }

    private IReadOnlyList<string> LoggedInName()
    {
        var name = Safe(() => player.IsLoaded ? player.CharacterName : null);
        return string.IsNullOrWhiteSpace(name) ? [] : [name];
    }

    // About every 10 seconds the names visible now go into the known-names file, so a retainer later renamed or dismissed
    // is still replaced. The file is written only when a name is new.
    private void NoteNames(IFramework _)
    {
        var ms = Environment.TickCount64;
        if (knownNames is null || ms < nextNoteMs)
            return;
        nextNoteMs = ms + NoteNamesEveryMs;
        try
        {
            var retainers = RetainerRosterNames.Read().Concat(owned.Current.Cache.Retainers.Select(r => r.Name));
            var failed = knownNames.Add(LoggedInName(), retainers);
            if (failed is not null)
                log.Warning("The known-names file could not be written ({Kind}); the support log still replaces the names on record", failed);
        }
        catch (Exception ex)
        {
            if (!noteFailureLogged)
            {
                noteFailureLogged = true;
                log.Warning("Noting names for the support log failed ({Kind}); further failures are not logged", ex.GetType().Name);
            }
        }
    }

    private static T? Safe<T>(Func<T?> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
