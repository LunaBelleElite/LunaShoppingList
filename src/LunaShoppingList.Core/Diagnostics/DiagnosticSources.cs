using System.Globalization;

namespace LunaShoppingList.Core;

/// <summary>What the support log reads from disk. Each read says why it failed instead of throwing.</summary>
public static class DiagnosticSources
{
    /// <summary>How far back a Dalamud crash report is listed.</summary>
    public static readonly TimeSpan CrashAge = TimeSpan.FromDays(7);

    private const int MaxCrashes = 20;

    /// <summary>
    /// Every character's owned-items record: the live one first for the logged-in character (its file may be a few seconds
    /// old), then the <c>owned-{contentId}.json</c> files. A content id never leaves this method.
    /// </summary>
    public static IReadOnlyList<DiagnosticOwnedRecord> OwnedRecords(string configDirectory, ulong currentContentId, OwnedCache? current)
    {
        var records = new List<DiagnosticOwnedRecord>();
        if (currentContentId != 0 && current is not null)
        {
            records.Add(new DiagnosticOwnedRecord(true, current, null));
        }

        try
        {
            if (!Directory.Exists(configDirectory))
            {
                return records;
            }

            foreach (var path in Directory.EnumerateFiles(configDirectory, "owned-*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                // The pattern also matches longer extensions on Windows, so the name is checked exactly.
                var name = Path.GetFileName(path);
                if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    || !ulong.TryParse(name["owned-".Length..^".json".Length], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                    || (id == currentContentId && current is not null))
                {
                    continue;
                }

                try
                {
                    records.Add(OwnedCache.TryFromJson(File.ReadAllText(path), out var cache)
                        ? new DiagnosticOwnedRecord(false, cache, null)
                        : new DiagnosticOwnedRecord(false, null, "the file is damaged or from an unknown version"));
                }
                catch (Exception ex)
                {
                    records.Add(new DiagnosticOwnedRecord(false, null, ex.GetType().Name + ": " + ex.Message));
                }
            }
        }
        catch (Exception ex)
        {
            records.Add(new DiagnosticOwnedRecord(false, null, ex.GetType().Name + ": " + ex.Message));
        }

        return records;
    }

    /// <summary>The lists in Artisan's saved config file, or why they could not be read.</summary>
    public static (IReadOnlyList<CraftingList>? Lists, string? Error) ArtisanConfig(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return (null, "not found");
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return (ArtisanConfigParser.ParseLists(reader.ReadToEnd()), null);
        }
        catch (Exception ex)
        {
            return (null, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>Name and time of the Dalamud crash reports of the last seven days, newest first. Their contents are not read.</summary>
    public static (IReadOnlyList<DiagnosticCrash>? Crashes, string? Error) CrashReports(string? folder, DateTimeOffset now)
    {
        try
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return (null, "the folder with the crash reports was not found");
            }

            var found = new DirectoryInfo(folder)
                .EnumerateFiles("dalamud_appcrash_*.log")
                .Select(f => new DiagnosticCrash(f.Name, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)))
                .Where(c => now - c.At <= CrashAge)
                .OrderByDescending(c => c.At)
                .Take(MaxCrashes)
                .ToList();
            return (found, null);
        }
        catch (Exception ex)
        {
            return (null, ex.GetType().Name + ": " + ex.Message);
        }
    }
}

/// <summary>What the plugin copies on the draw thread when the button is pressed. Nothing in it changes afterwards.</summary>
public sealed record DiagnosticSnapshot
{
    /// <summary>The plugin's version.</summary>
    public required string PluginVersion { get; init; }

    /// <summary>When the button was pressed, in local time with its offset.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The plugin's config folder.</summary>
    public required string ConfigDirectory { get; init; }

    /// <summary>Artisan's config file, or null.</summary>
    public string? ArtisanConfigPath { get; init; }

    /// <summary>The XIVLauncher folder, or null.</summary>
    public string? LauncherDirectory { get; init; }

    /// <summary>The computer's user name, or null.</summary>
    public string? UserName { get; init; }

    /// <summary>The player's note, or null.</summary>
    public string? Note { get; init; }

    /// <summary>Header lines: versions and the like.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> Environment { get; init; } = [];

    /// <summary>The settings as label and value.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> SettingLines { get; init; } = [];

    /// <summary>The other plugins' state.</summary>
    public IReadOnlyList<DiagnosticCompanion> Companions { get; init; } = [];

    /// <summary>A copy of the player's shopping lists (<see cref="DiagnosticReport.CopyLists"/>).</summary>
    public IReadOnlyList<CustomList> ShoppingLists { get; init; } = [];

    /// <summary>The lists Artisan reports over IPC, or null when it did not answer.</summary>
    public IReadOnlyList<ArtisanListInfo>? ArtisanFromIpc { get; init; }

    /// <summary>Why Artisan did not answer, or null.</summary>
    public string? ArtisanError { get; init; }

    /// <summary>The logged-in character's content id (0 = none). Used only to skip its file; never written.</summary>
    public ulong ContentId { get; init; }

    /// <summary>The logged-in character's live owned-items record, or null.</summary>
    public OwnedCache? CurrentOwned { get; init; }

    /// <summary>Character names visible now. Only fed to the replacement and the known-names file.</summary>
    public IReadOnlyList<string> CharacterNames { get; init; } = [];

    /// <summary>The game's retainer list. Only fed to the replacement and the known-names file.</summary>
    public IReadOnlyList<string> RosterNames { get; init; } = [];

    /// <summary>More folders to hide behind a label.</summary>
    public IReadOnlyList<DiagnosticPath> Paths { get; init; } = [];
}

/// <summary>Adds to a <see cref="DiagnosticSnapshot"/> what is read from disk. Runs off the draw thread.</summary>
public static class DiagnosticGather
{
    /// <summary>Builds the report's input, remembering every name seen.</summary>
    /// <param name="snapshot">The copied game data.</param>
    /// <param name="log">The plugin's own log file, or null.</param>
    /// <param name="knownNames">The known-names file, or null.</param>
    /// <param name="userProfile">The user profile folder, or null.</param>
    /// <param name="token">Cancels between the reads.</param>
    public static DiagnosticReportInput Gather(DiagnosticSnapshot snapshot, PluginLogFile? log, KnownNamesFile? knownNames, string? userProfile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var owned = DiagnosticSources.OwnedRecords(snapshot.ConfigDirectory, snapshot.ContentId, snapshot.CurrentOwned);
        var recorded = owned.SelectMany(r => r.Cache?.Retainers ?? []).Select(r => r.Name);
        knownNames?.Add(snapshot.CharacterNames, snapshot.RosterNames.Concat(recorded));
        var known = knownNames?.Read() ?? KnownNamesBook.Empty;

        token.ThrowIfCancellationRequested();
        var (config, configError) = DiagnosticSources.ArtisanConfig(snapshot.ArtisanConfigPath);
        var (crashes, crashError) = DiagnosticSources.CrashReports(snapshot.LauncherDirectory, snapshot.CreatedAt);

        token.ThrowIfCancellationRequested();
        IReadOnlyList<string>? lines = null;
        var logError = "The plugin log file was not available this session.";
        if (log is not null)
        {
            (lines, var error) = log.ReadRecent(int.MaxValue);
            logError = error ?? string.Empty;
        }

        var paths = new List<DiagnosticPath> { new(snapshot.ConfigDirectory, "<config>") };
        void AddPath(string? path, string label)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                paths.Add(new DiagnosticPath(path, label));
            }
        }

        AddPath(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(snapshot.ConfigDirectory)), "<plugin-configs>");
        AddPath(snapshot.LauncherDirectory, "<xivlauncher>");
        AddPath(userProfile, "<user-profile>");
        paths.AddRange(snapshot.Paths);

        return new DiagnosticReportInput
        {
            PluginVersion = snapshot.PluginVersion,
            CreatedAt = snapshot.CreatedAt,
            Environment = snapshot.Environment,
            Note = snapshot.Note,
            SettingLines = snapshot.SettingLines,
            Companions = snapshot.Companions,
            LogLines = lines,
            LogError = logError,
            Crashes = crashes,
            CrashError = crashError,
            ShoppingLists = snapshot.ShoppingLists,
            Artisan = new DiagnosticArtisan(snapshot.ArtisanFromIpc, snapshot.ArtisanError, config, configError),
            Owned = owned,
            CharacterNames = snapshot.CharacterNames.Concat(known.Characters).ToList(),
            RetainerNames = snapshot.RosterNames.Concat(known.Retainers).ToList(),
            UserName = snapshot.UserName,
            Paths = paths,
        };
    }
}
