namespace LunaShoppingList.Core.Tests;

/// <summary>The sections of the support log, their limits and failures.</summary>
public sealed class DiagnosticReportTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static DiagnosticReportInput Input() => new() { PluginVersion = "9.8.7", CreatedAt = T0 };

    private static OwnedCache Cache()
    {
        var cache = new OwnedCache();
        cache.ReplaceRetainer(7, "Zimsy", T0.AddDays(-1), new Dictionary<uint, int> { [5057] = 12, [5058] = 3 }, new Dictionary<uint, int> { [2] = 40 });
        cache.ReplaceSaddlebag(T0.AddDays(-2), new Dictionary<uint, int> { [4] = 9 });
        cache.ReplaceHouse(99, "W5 P12", T0.AddDays(-3), new Dictionary<HousePlace, IReadOnlyDictionary<uint, int>>
        {
            [HousePlace.Storeroom] = new Dictionary<uint, int> { [8] = 2 },
        });
        return cache;
    }

    private static string Section(string report, string heading)
    {
        var from = report.IndexOf("## " + heading, StringComparison.Ordinal);
        Assert.True(from >= 0, "no section " + heading);
        var to = report.IndexOf("\n## ", from + 3, StringComparison.Ordinal);
        return to < 0 ? report[from..] : report[from..to];
    }

    [Fact]
    public void TheSections_AreAllThere_InOrder()
    {
        var report = DiagnosticReport.Build(Input());
        var headings = report.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(
            ["## Header", "## Player note", "## Settings", "## Other plugins", "## Last session", "## My shopping lists", "## Artisan lists", "## Owned counts", "## Recent plugin log", "## End of report"],
            headings.Select(h => h.Split(" (")[0]).ToArray());
        Assert.Contains("Nothing was sent anywhere.", report);
        Assert.Contains("check for any other names", report);
    }

    [Fact]
    public void HeaderNoteSettingsAndCompanions_AreWritten()
    {
        var report = DiagnosticReport.Build(Input() with
        {
            Environment = [new("Dalamud version", "15.1"), new("Game version", null)],
            Note = "  it froze  ",
            SettingLines = [new("ProfitHq", "True")],
            Companions = [new("Artisan", "loaded 4.0", "yes")],
        });
        var header = Section(report, "Header");
        Assert.Contains("LSL version: 9.8.7\n", header);
        Assert.Contains("Created (UTC): 2026-03-04T05:06:07Z\n", header);
        Assert.Contains("Dalamud version: 15.1\n", header);
        Assert.Contains("Game version: (not available)\n", header);
        Assert.Contains("\nit froze\n", Section(report, "Player note"));
        Assert.Contains("ProfitHq = True\n", Section(report, "Settings"));
        Assert.Contains("Artisan: loaded 4.0, answers: yes\n", Section(report, "Other plugins"));
    }

    private sealed class MadeUpSettings
    {
        public bool Flag { get; set; } = true;
        public int? Nothing { get; set; }
        public List<int> Things { get; set; } = [1, 2];
        public string Broken => throw new InvalidOperationException("no");
    }

    [Fact]
    public void SettingLines_ListEveryPublicProperty_WithCountsForCollections()
    {
        var lines = DiagnosticReport.SettingLines(new MadeUpSettings()).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("True", lines["Flag"]);
        Assert.Equal("-", lines["Nothing"]);
        Assert.Equal("2 item(s)", lines["Things"]);
        Assert.StartsWith("(could not be read", lines["Broken"]);
    }

    [Fact]
    public void ShoppingLists_ShowNamesItemIdsQuantitiesAndGoals()
    {
        var list = new CustomList
        {
            Id = "aaaa", Name = "Glamour mats",
            Items = [new() { ItemId = 5057, Quantity = 12 }],
            Goals = [new() { ItemId = 2000, Quantity = 1 }],
            ExcludedItemIds = [5057],
        };
        var section = Section(DiagnosticReport.Build(Input() with { ShoppingLists = [list] }), "My shopping lists");
        Assert.Contains("\"Glamour mats\"", section);
        Assert.Contains("items: 5057 x 12\n", section);
        Assert.Contains("goals: 2000 x 1\n", section);
        Assert.Contains("unticked: 5057\n", section);
    }

    [Fact]
    public void CopyLists_IsNotChangedByLaterEdits()
    {
        var list = new CustomList { Id = "a", Name = "one", Items = [new() { ItemId = 1, Quantity = 1 }], Goals = [new() { ItemId = 3, Quantity = 1 }] };
        var copy = DiagnosticReport.CopyLists([list]);
        list.Name = "two";
        list.Items[0].Quantity = 50;
        list.Goals.Clear();
        list.ExcludedItemIds.Add(9);
        Assert.Equal("one", copy[0].Name);
        Assert.Equal(1, copy[0].Items[0].Quantity);
        Assert.Single(copy[0].Goals);
        Assert.Empty(copy[0].ExcludedItemIds);
    }

    [Fact]
    public void ArtisanLists_SayWhichCanBeRead()
    {
        var artisan = new DiagnosticArtisan(
            [new(1, "Alpha"), new(2, "Premade")], null,
            [new(1, "Alpha", [new(100, 1, false, false), new(101, 2, false, false)]), new(3, "Only saved", [])], null);
        var section = Section(DiagnosticReport.Build(Input() with { Artisan = artisan }), "Artisan lists");
        Assert.Contains("1: \"Alpha\", 2 entries, readable\n", section);
        Assert.Contains("2: \"Premade\", not readable (not in Artisan's saved config)\n", section);
        Assert.Contains("3: \"Only saved\", 0 entries, readable (not reported by Artisan)\n", section);
    }

    [Fact]
    public void ArtisanLists_WithAnUnreadableConfig_SaySo()
    {
        var artisan = new DiagnosticArtisan([new(1, "Alpha")], null, null, "file is locked");
        var section = Section(DiagnosticReport.Build(Input() with { Artisan = artisan }), "Artisan lists");
        Assert.Contains("saved config: could not be read: file is locked\n", section);
        Assert.Contains("1: \"Alpha\", unknown whether readable\n", section);
    }

    [Fact]
    public void Owned_ShowsRetainersByNumber_WithTimesAndCounts_AndHidesHouseLabels()
    {
        var section = Section(DiagnosticReport.Build(Input() with { Owned = [new(true, Cache(), null)] }), "Owned counts");
        Assert.Contains("Record 1, logged in\n", section);
        Assert.Contains("Retainer 1: last read 2026-03-03T05:06:07Z, 3 item kinds, 55 items\n", section);
        Assert.Contains("stored: 5057 x 12, 5058 x 3\n", section);
        Assert.Contains("market: 2 x 40\n", section);
        Assert.Contains("Saddlebag: last read 2026-03-02T05:06:07Z, 1 item kinds, 9 items\n", section);
        Assert.Contains("House 1: last read 2026-03-01T05:06:07Z, 1 item kinds, 2 items\n", section);
        Assert.DoesNotContain("W5 P12", section);
        Assert.DoesNotContain("Zimsy", section);
    }

    [Fact]
    public void Owned_PutsTheLoggedInRecordFirst_AndNumbersRetainersAcrossRecords()
    {
        var other = new OwnedCache();
        other.ReplaceRetainer(1, "Vok'boro", T0, new Dictionary<uint, int> { [1] = 1 }, new Dictionary<uint, int>());
        var report = DiagnosticReport.Build(Input() with
        {
            Owned = [new(false, other, null), new(true, Cache(), null)],
            Note = "Zimsy then Vok'boro",
        });
        Assert.Contains("Retainer 1 then Retainer 2", report);
    }

    private sealed class Exploding : IReadOnlyList<CustomList>
    {
        public CustomList this[int index] => throw new InvalidOperationException("boom");
        public int Count => throw new InvalidOperationException("boom");
        public IEnumerator<CustomList> GetEnumerator() => throw new InvalidOperationException("boom");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void AFailingSection_SaysSo_AndTheRestIsWritten()
    {
        var report = DiagnosticReport.Build(Input() with { ShoppingLists = new Exploding(), Owned = [new(true, Cache(), null)] });
        Assert.Contains("This section could not be built (InvalidOperationException)", Section(report, "My shopping lists"));
        Assert.Contains("Retainer 1:", Section(report, "Owned counts"));
        Assert.EndsWith("## End of report\n", report);
    }

    [Fact]
    public void AnOwnedRecordThatCouldNotBeRead_SaysSo()
    {
        var section = Section(DiagnosticReport.Build(Input() with { Owned = [new(false, null, "IOException: locked")] }), "Owned counts");
        Assert.Contains("could not be read: IOException: locked\n", section);
    }

    [Fact]
    public void TheLog_KeepsTheNewestLines_AndTheReportStaysUnderTheCap()
    {
        var lines = Enumerable.Range(0, 3000).Select(i => i.ToString("D5") + " " + new string('x', 995)).ToArray();
        var report = DiagnosticReport.Build(Input() with { LogLines = lines });
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(report) <= DiagnosticReport.MaxBytes);
        Assert.True(report.Length > 900_000);
        Assert.Contains("02999 ", report);
        Assert.DoesNotContain("00000 ", report);
        Assert.Contains("older line(s) left out", report);
    }

    [Fact]
    public void ABigSection_IsCut_SoTheLogStillFits()
    {
        var lists = Enumerable.Range(0, 20_000).Select(i => new CustomList { Id = "i" + i, Name = new string('n', 60) }).ToList();
        var report = DiagnosticReport.Build(Input() with { ShoppingLists = lists, LogLines = ["the last log line"] });
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(report) <= DiagnosticReport.MaxBytes);
        Assert.Contains("more line(s) left out", Section(report, "My shopping lists"));
        Assert.Contains("the last log line", report);
    }

    [Fact]
    public void ALongNoteAndLogLine_AreCut()
    {
        var report = DiagnosticReport.Build(Input() with { Note = new string('a', 5000), LogLines = [new string('b', 5000)] });
        Assert.Contains("\n" + new string('a', DiagnosticReport.MaxNoteChars) + "\n", report);
        Assert.Contains("\n" + new string('b', DiagnosticReport.MaxLogLineChars) + "...(cut)\n", report);
    }

    [Theory]
    [InlineData("[INF] LSL session started|[INF] LSL session closed cleanly|[INF] LSL session started", "ended cleanly")]
    [InlineData("[INF] LSL session started|[DBG] x|[INF] LSL session started", "did not end cleanly")]
    [InlineData("[INF] LSL session started|[INF] LSL session closed cleanly|[INF] LSL session started|[DBG] x|[INF] LSL session started", "did not end cleanly")]
    [InlineData("[INF] LSL session started|[WRN] LSL session closed with 2 failed unload steps|[INF] LSL session started", "closed with failed unload steps")]
    [InlineData("[INF] LSL session closed cleanly|[INF] LSL session started", "ended cleanly")]
    [InlineData("[INF] LSL session started|    [INF] LSL session closed cleanly|[INF] LSL session started", "did not end cleanly")]
    [InlineData("[INF] LSL session started", "unknown (no earlier session in the log)")]
    [InlineData("[DBG] x", "unknown (the log does not show where this session started)")]
    public void PreviousSession_IsReadFromTheStartAndCloseLines(string lines, string expected)
    {
        // A continuation line starts with spaces and carries no time of its own.
        var stamped = lines.Split('|').Select(l => l.StartsWith(' ') ? l : "2026-03-04T05:06:07.000Z " + l).ToArray();
        Assert.Equal(expected, DiagnosticReport.PreviousSession(stamped));
    }

    [Fact]
    public void LastSession_ShowsTheAnswer_AndCrashReportsByNameAndTime()
    {
        var section = Section(DiagnosticReport.Build(Input() with
        {
            LogLines = ["t [INF] LSL session started", "t [INF] LSL session started"],
            Crashes = [new("dalamud_appcrash_1.log", T0.AddDays(-1))],
        }), "Last session");
        Assert.Contains("Previous session: did not end cleanly\n", section);
        Assert.Contains("dalamud_appcrash_1.log at 2026-03-03T05:06:07Z\n", section);
    }

    [Theory]
    [InlineData(1, "lsl-report-20260304-050607.txt")]
    [InlineData(2, "lsl-report-20260304-050607-2.txt")]
    public void TheFileName_CarriesTheLocalTime(int attempt, string expected) => Assert.Equal(expected, DiagnosticReport.FileName(T0, attempt));

    [Fact]
    public void TheWindowWords_HaveNoDashesOrSemicolons()
    {
        var words = typeof(DiagnosticText).GetFields().Select(f => (string)f.GetValue(null)!).Append(DiagnosticText.Failed("disk full")).ToArray();
        Assert.True(words.Length > 8);
        Assert.All(words, w => Assert.Equal(-1, w.IndexOfAny([';', '–', '—'])));
        Assert.Equal("Support log", DiagnosticText.Heading);
        Assert.Equal("Create support log", DiagnosticText.CreateButton);
        Assert.Equal("What went wrong? (optional)", DiagnosticText.NoteLabel);
    }
}
