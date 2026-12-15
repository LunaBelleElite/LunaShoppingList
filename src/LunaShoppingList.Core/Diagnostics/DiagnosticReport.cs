using LunaPluginsLibrary.Theme;
using LunaPluginsLibrary.Windows;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace LunaShoppingList.Core;

/// <summary>One of the plugins LSL works with.</summary>
/// <param name="Name">What the player calls it.</param>
/// <param name="State">Installed, loaded and version (<see cref="SessionLog.PluginState"/>).</param>
/// <param name="Answers">Whether it answered when asked.</param>
public sealed record DiagnosticCompanion(string Name, string State, string Answers);

/// <summary>One character's owned-items record, or why it could not be read.</summary>
/// <param name="LoggedIn">True for the character logged in now.</param>
/// <param name="Cache">The record, or null.</param>
/// <param name="Error">Why it is null.</param>
public sealed record DiagnosticOwnedRecord(bool LoggedIn, OwnedCache? Cache, string? Error);

/// <summary>Artisan's lists as it reports them and as its config file holds them; a null list could not be read.</summary>
public sealed record DiagnosticArtisan(IReadOnlyList<ArtisanListInfo>? FromArtisan, string? ArtisanError, IReadOnlyList<CraftingList>? FromConfig, string? ConfigError);

/// <summary>A Dalamud crash report file: its name and when it was written.</summary>
public sealed record DiagnosticCrash(string FileName, DateTimeOffset At);

/// <summary>Everything the report is built from. Nothing here touches a file.</summary>
public sealed record DiagnosticReportInput
{
    /// <summary>The plugin's version.</summary>
    public required string PluginVersion { get; init; }

    /// <summary>When the report was made, in local time with its offset.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Header lines.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> Environment { get; init; } = [];

    /// <summary>The player's note.</summary>
    public string? Note { get; init; }

    /// <summary>The settings as label and value.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> SettingLines { get; init; } = [];

    /// <summary>The other plugins.</summary>
    public IReadOnlyList<DiagnosticCompanion> Companions { get; init; } = [];

    /// <summary>The plugin's log lines, oldest first, or null.</summary>
    public IReadOnlyList<string>? LogLines { get; init; }

    /// <summary>Why the log could not be read.</summary>
    public string? LogError { get; init; }

    /// <summary>Recent crash reports, or null when they could not be listed.</summary>
    public IReadOnlyList<DiagnosticCrash>? Crashes { get; init; }

    /// <summary>Why they could not be listed.</summary>
    public string? CrashError { get; init; }

    /// <summary>The player's shopping lists.</summary>
    public IReadOnlyList<CustomList> ShoppingLists { get; init; } = [];

    /// <summary>Artisan's lists.</summary>
    public DiagnosticArtisan? Artisan { get; init; }

    /// <summary>The owned-items records.</summary>
    public IReadOnlyList<DiagnosticOwnedRecord> Owned { get; init; } = [];

    /// <summary>Character names to replace; never printed.</summary>
    public IReadOnlyList<string> CharacterNames { get; init; } = [];

    /// <summary>Retainer names to replace besides those on the records; never printed.</summary>
    public IReadOnlyList<string> RetainerNames { get; init; } = [];

    /// <summary>The computer's user name.</summary>
    public string? UserName { get; init; }

    /// <summary>Folders replaced by a label.</summary>
    public IReadOnlyList<DiagnosticPath> Paths { get; init; } = [];
}

/// <summary>
/// Builds the support log: one plain text file in sections. Pure. Every piece of text that came from outside goes through
/// <see cref="DiagnosticScrubber"/>. A section that fails says so and the rest is written. Each section has a byte cap; the
/// log takes the bytes left, newest lines first, so the whole stays within <see cref="MaxBytes"/>.
/// </summary>
public static class DiagnosticReport
{
    /// <summary>The longest player note kept, in characters.</summary>
    public const int MaxNoteChars = 2000;

    /// <summary>The longest log line kept, in characters.</summary>
    public const int MaxLogLineChars = 2000;

    /// <summary>The report's size limit in UTF-8 bytes.</summary>
    public const int MaxBytes = 1_000_000;

    private const int SmallCap = 16 * 1024;
    private const int ListCap = 192 * 1024;
    private const string Footer = "## End of report\n";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Builds the report text, lines ending in <c>\n</c>. Only cancellation throws once the replacements are prepared.</summary>
    /// <param name="input">Everything the report is built from.</param>
    /// <param name="token">Checked between sections and between log lines.</param>
    public static string Build(DiagnosticReportInput input, CancellationToken token = default)
    {
        var records = input.Owned.OrderBy(r => r.LoggedIn ? 0 : 1).ToArray();
        // Retainer numbers run over the records in the order they are printed, so a number means the same retainer everywhere.
        var retainerNames = records.SelectMany(r => r.Cache?.Retainers ?? []).Select(r => (string?)r.Name).ToList();
        retainerNames.AddRange(input.RetainerNames.Where(n => !retainerNames.Contains(n, StringComparer.OrdinalIgnoreCase)));
        // Not inside a section: if the replacements cannot be prepared there is no report at all, never an unscrubbed one.
        var scrubber = new DiagnosticScrubber(new DiagnosticPrivacy(
            input.CharacterNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), retainerNames, input.UserName, input.Paths));

        var sb = new StringBuilder(64 * 1024);
        sb.Append("Luna Shopping List support log\n");
        sb.Append("Made by the plugin on this computer. Nothing was sent anywhere.\n");
        sb.Append("Names the plugin knows are replaced; check for any other names before you share it.\n\n");

        Section(token, sb, "Header", s => Header(s, input, scrubber), SmallCap);
        Section(token, sb, "Player note", s => Note(s, input, scrubber), SmallCap);
        Section(token, sb, "Settings", s => Settings(s, input, scrubber), SmallCap);
        Section(token, sb, "Other plugins", s => Companions(s, input, scrubber), SmallCap);
        Section(token, sb, "Last session", s => LastSession(s, input, scrubber), SmallCap);
        Section(token, sb, "My shopping lists", s => ShoppingLists(s, input, scrubber), ListCap);
        Section(token, sb, "Artisan lists", s => Artisan(s, input, scrubber), ListCap);
        Section(token, sb, "Owned counts", s => Owned(s, records, scrubber), ListCap);
        LogSection(sb, input, scrubber, token);
        sb.Append(Footer);
        return sb.ToString();
    }

    /// <summary><c>lsl-report-yyyyMMdd-HHmmss.txt</c>, with <c>-N</c> for attempt N above 1.</summary>
    public static string FileName(DateTimeOffset createdAt, int attempt)
    {
        var stem = "lsl-report-" + createdAt.ToString("yyyyMMdd-HHmmss", Inv);
        return attempt > 1 ? stem + "-" + attempt.ToString(Inv) + ".txt" : stem + ".txt";
    }

    /// <summary>Every public property of <paramref name="settings"/> as name and value; a collection is only counted.</summary>
    public static IReadOnlyList<KeyValuePair<string, string?>> SettingLines(object settings)
    {
        var lines = new List<KeyValuePair<string, string?>>();
        foreach (var p in settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead)
            {
                continue;
            }

            string? text;
            try
            {
                text = p.GetValue(settings) switch
                {
                    null => "-",
                    ThemeSettings t => t.PresetId + ", " + t.Overrides.Count.ToString(Inv) + " custom colour(s)",
                    WindowSizeSetting w => w.Width.ToString(Inv) + " x " + w.Height.ToString(Inv),
                    string str => str.Length == 0 ? "(empty)" : str,
                    ICollection c => c.Count.ToString(Inv) + " item(s)",
                    IEnumerable => "(a list)",
                    IFormattable f => f.ToString(null, Inv),
                    var other => other.ToString(),
                };
            }
            catch (Exception ex)
            {
                text = "(could not be read: " + ex.GetType().Name + ")";
            }

            lines.Add(new KeyValuePair<string, string?>(p.Name, text));
        }

        return lines;
    }

    /// <summary>A copy of the lists that later edits do not change.</summary>
    public static IReadOnlyList<CustomList> CopyLists(IEnumerable<CustomList> lists) => lists.Select(l => new CustomList
    {
        Id = l.Id,
        Name = l.Name,
        Items = l.Items.Select(Copy).ToList(),
        Goals = l.Goals.Select(Copy).ToList(),
        ExcludedItemIds = [.. l.ExcludedItemIds],
    }).ToList();

    private static CustomListItem Copy(CustomListItem i) => new() { ItemId = i.ItemId, Quantity = i.Quantity };

    /// <summary>
    /// How the session before this one ended, from the log: the lines before the last session start line, back to the start
    /// line before that. Only a record's own first line counts (a continuation line is indented).
    /// </summary>
    public static string PreviousSession(IReadOnlyList<string>? lines)
    {
        static bool Says(string line, string level, string message) =>
            !line.StartsWith(' ') && line.EndsWith("[" + level + "] " + message, StringComparison.Ordinal);

        var all = lines ?? [];
        var current = -1;
        for (var i = all.Count - 1; i >= 0 && current < 0; i--)
        {
            if (Says(all[i], "INF", SessionLog.Started))
            {
                current = i;
            }
        }

        if (current < 0)
        {
            return "unknown (the log does not show where this session started)";
        }

        if (current == 0)
        {
            return "unknown (no earlier session in the log)";
        }

        for (var i = current - 1; i >= 0; i--)
        {
            if (Says(all[i], "INF", SessionLog.ClosedCleanly))
            {
                return "ended cleanly";
            }

            if (!all[i].StartsWith(' ') && all[i].Contains("[WRN] LSL session closed with ", StringComparison.Ordinal))
            {
                return "closed with failed unload steps";
            }

            if (Says(all[i], "INF", SessionLog.Started))
            {
                break;
            }
        }

        return "did not end cleanly";
    }

    private static void Section(CancellationToken token, StringBuilder sb, string name, Action<StringBuilder> body, int cap)
    {
        token.ThrowIfCancellationRequested();
        sb.Append("## ").Append(name).Append('\n');
        var part = new StringBuilder();
        try
        {
            body(part);
            AppendCapped(sb, part.ToString(), cap);
        }
        catch (Exception ex)
        {
            sb.Append("This section could not be built (").Append(ex.GetType().Name).Append("). The rest of the report is still written.\n");
        }

        sb.Append('\n');
    }

    // The section's lines while they fit in its cap; the rest are counted in one closing line.
    private static void AppendCapped(StringBuilder sb, string part, int cap)
    {
        if (Encoding.UTF8.GetByteCount(part) <= cap)
        {
            sb.Append(part);
            return;
        }

        var lines = part.Split('\n');
        var total = lines.Length - (lines[^1].Length == 0 ? 1 : 0);
        var budget = cap - 100; // room for the closing line
        var kept = 0;
        while (kept < total)
        {
            var bytes = Encoding.UTF8.GetByteCount(lines[kept]) + 1;
            if (bytes > budget)
            {
                break;
            }

            sb.Append(lines[kept]).Append('\n');
            budget -= bytes;
            kept++;
        }

        sb.Append('(').Append((total - kept).ToString(Inv)).Append(" more line(s) left out to keep the report small)\n");
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);

    private static void Header(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        s.Append("LSL version: ").Append(scrub.Scrub(input.PluginVersion)).Append('\n');
        s.Append("Created (UTC): ").Append(Time(input.CreatedAt)).Append('\n');
        var offset = input.CreatedAt.Offset;
        s.Append("Local offset: ").Append(offset < TimeSpan.Zero ? "-" : "+").Append(offset.Duration().ToString(@"hh\:mm", Inv)).Append('\n');
        foreach (var pair in input.Environment)
        {
            s.Append(pair.Key).Append(": ").Append(string.IsNullOrWhiteSpace(pair.Value) ? "(not available)" : scrub.Scrub(pair.Value)).Append('\n');
        }
    }

    private static void Note(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        // Scrubbed first, then cut: a name across the cut would leave a fragment that no longer matches.
        var note = scrub.Scrub(input.Note).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        s.Append(note.Length == 0 ? "(none)" : Cut(note, MaxNoteChars)).Append('\n');
    }

    // Never leaves half of a surrogate pair.
    private static string Cut(string text, int max) =>
        text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    private static void Settings(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        foreach (var line in input.SettingLines)
        {
            s.Append(line.Key).Append(" = ").Append(scrub.Scrub(line.Value)).Append('\n');
        }
    }

    private static void Companions(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        foreach (var c in input.Companions)
        {
            s.Append(c.Name).Append(": ").Append(scrub.Scrub(c.State)).Append(", answers: ").Append(scrub.Scrub(c.Answers)).Append('\n');
        }
    }

    private static void LastSession(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        s.Append("Previous session: ").Append(PreviousSession(input.LogLines)).Append('\n');
        s.Append("Dalamud crash reports from the last 7 days:");
        if (input.Crashes is null)
        {
            s.Append(" could not be listed: ").Append(scrub.Scrub(input.CrashError)).Append('\n');
            return;
        }

        s.Append(input.Crashes.Count == 0 ? " none\n" : "\n");
        foreach (var crash in input.Crashes)
        {
            s.Append("  ").Append(scrub.Scrub(crash.FileName)).Append(" at ").Append(Time(crash.At)).Append('\n');
        }
    }

    // Ten entries to a line, so a capped section loses whole lines and stays readable.
    private static void Counts(StringBuilder s, string label, IEnumerable<(uint Item, long Count)> counts)
    {
        foreach (var line in counts.Select(c => c.Item.ToString(Inv) + " x " + c.Count.ToString(Inv)).Chunk(10))
        {
            s.Append("    ").Append(label).Append(": ").Append(string.Join(", ", line)).Append('\n');
        }
    }

    private static void ShoppingLists(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        if (input.ShoppingLists.Count == 0)
        {
            s.Append("(none)\n");
            return;
        }

        foreach (var list in input.ShoppingLists)
        {
            s.Append('"').Append(scrub.Scrub(list.Name)).Append("\" id ").Append(scrub.Scrub(list.Id)).Append('\n');
            Counts(s, "items", list.Items.Select(i => (i.ItemId, (long)i.Quantity)));
            Counts(s, "goals", list.Goals.Select(i => (i.ItemId, (long)i.Quantity)));
            foreach (var line in list.ExcludedItemIds.Order().Chunk(10))
            {
                s.Append("    unticked: ").Append(string.Join(", ", line)).Append('\n');
            }
        }
    }

    private static void Artisan(StringBuilder s, DiagnosticReportInput input, DiagnosticScrubber scrub)
    {
        if (input.Artisan is not { } artisan)
        {
            s.Append("(not available)\n");
            return;
        }

        if (artisan.FromArtisan is null)
        {
            s.Append("asking Artisan: ").Append(scrub.Scrub(artisan.ArtisanError ?? "no answer")).Append('\n');
        }

        if (artisan.FromConfig is null)
        {
            s.Append("saved config: could not be read: ").Append(scrub.Scrub(artisan.ConfigError ?? "unknown error")).Append('\n');
        }

        var saved = artisan.FromConfig?.GroupBy(l => l.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var list in artisan.FromArtisan ?? [])
        {
            s.Append(list.Id.ToString(Inv)).Append(": \"").Append(scrub.Scrub(list.Name)).Append('"');
            if (saved is null)
            {
                s.Append(", unknown whether readable\n");
            }
            else if (saved.TryGetValue(list.Id, out var stored))
            {
                s.Append(", ").Append(stored.Items.Count.ToString(Inv)).Append(" entries, readable\n");
            }
            else
            {
                s.Append(", not readable (not in Artisan's saved config)\n");
            }
        }

        var reported = (artisan.FromArtisan ?? []).Select(l => l.Id).ToHashSet();
        foreach (var list in (artisan.FromConfig ?? []).Where(l => !reported.Contains(l.Id)))
        {
            s.Append(list.Id.ToString(Inv)).Append(": \"").Append(scrub.Scrub(list.Name)).Append("\", ")
                .Append(list.Items.Count.ToString(Inv)).Append(" entries, readable")
                .Append(artisan.FromArtisan is null ? "\n" : " (not reported by Artisan)\n");
        }
    }

    // Retainers and houses by number only: a retainer's name is private and a house label is the house's address.
    private static void Owned(StringBuilder s, IReadOnlyList<DiagnosticOwnedRecord> records, DiagnosticScrubber scrub)
    {
        if (records.Count == 0)
        {
            s.Append("(no records)\n");
            return;
        }

        var retainer = 0;
        var house = 0;
        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            s.Append("Record ").Append((i + 1).ToString(Inv)).Append(record.LoggedIn ? ", logged in\n" : "\n");
            if (record.Cache is not { } cache)
            {
                s.Append("  could not be read: ").Append(scrub.Scrub(record.Error)).Append('\n');
                continue;
            }

            foreach (var r in cache.Retainers)
            {
                var all = r.Stored.Keys.Concat(r.Market.Keys).Distinct().Count();
                var total = r.Stored.Values.Sum(v => (long)v) + r.Market.Values.Sum(v => (long)v);
                Place(s, "Retainer " + (++retainer).ToString(Inv), r.CapturedUtc, all, total);
                Counts(s, "stored", r.Stored.Select(p => (p.Key, (long)p.Value)));
                Counts(s, "market", r.Market.Select(p => (p.Key, (long)p.Value)));
            }

            if (cache.Saddlebag is { } bag)
            {
                Place(s, "Saddlebag", bag.CapturedUtc, bag.Items.Count, bag.Items.Values.Sum(v => (long)v));
                Counts(s, "stored", bag.Items.Select(p => (p.Key, (long)p.Value)));
            }
            else
            {
                s.Append("  Saddlebag: never read\n");
            }

            foreach (var h in cache.Houses)
            {
                var totals = h.Totals;
                Place(s, "House " + (++house).ToString(Inv), h.CapturedUtc, totals.Count, totals.Values.Sum());
                Counts(s, "held", totals.Select(p => (p.Key, p.Value)));
            }
        }
    }

    private static void Place(StringBuilder s, string name, DateTimeOffset at, int kinds, long total) =>
        s.Append("  ").Append(name).Append(": last read ").Append(Time(at)).Append(", ")
            .Append(kinds.ToString(Inv)).Append(" item kinds, ").Append(total.ToString(Inv)).Append(" items\n");

    private static void LogSection(StringBuilder sb, DiagnosticReportInput input, DiagnosticScrubber scrub, CancellationToken token)
    {
        var kept = new List<string>();
        var left = 0;
        try
        {
            var lines = input.LogLines ?? [];
            var budget = MaxBytes - (Encoding.UTF8.GetByteCount(sb.ToString()) + Encoding.UTF8.GetByteCount(Footer) + 256);
            for (var i = lines.Count - 1; i >= 0; i--)
            {
                token.ThrowIfCancellationRequested();
                var line = scrub.Scrub(lines[i]);
                if (line.Length > MaxLogLineChars)
                {
                    line = Cut(line, MaxLogLineChars) + "...(cut)";
                }

                var bytes = Encoding.UTF8.GetByteCount(line) + 1;
                if (bytes > budget)
                {
                    break;
                }

                budget -= bytes;
                kept.Add(line);
            }

            left = lines.Count - kept.Count;
            kept.Reverse();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sb.Append("## Recent plugin log\nThis section could not be built (").Append(ex.GetType().Name).Append(").\n\n");
            return;
        }

        sb.Append("## Recent plugin log (last ").Append(kept.Count.ToString(Inv)).Append(" lines)\n");
        if (input.LogLines is null)
        {
            sb.Append(string.IsNullOrWhiteSpace(input.LogError) ? "(no log lines)" : scrub.Scrub(input.LogError)).Append('\n');
        }

        if (left > 0)
        {
            sb.Append('(').Append(left.ToString(Inv)).Append(" older line(s) left out to keep the report small)\n");
        }

        foreach (var line in kept)
        {
            sb.Append(line).Append('\n');
        }

        sb.Append('\n');
    }
}
