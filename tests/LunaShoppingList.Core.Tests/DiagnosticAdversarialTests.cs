using System.Text;
using System.Text.RegularExpressions;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// QA attempts to break the plugin's own log file, the known-names file and the support log's name replacement. All names are made up.
/// </summary>
public sealed class DiagnosticAdversarialTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-adv-" + Guid.NewGuid().ToString("N"));

    private string Logs => Path.Combine(root, "logs");

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private static List<string> ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    // Two game clients of one player share the plugin's config folder. Neither may overwrite the other's lines.
    [Fact]
    public void TwoWritersOnOneFolder_LoseNoLine()
    {
        using var first = new PluginLogFile(Logs, null);
        using var second = new PluginLogFile(Logs, null);
        for (var i = 0; i < 20; i++)
        {
            first.Write("first client line " + i);
            second.Write("second client line " + i);
        }

        var lines = ReadShared(Path.Combine(Logs, "plugin.log"));
        Assert.Equal(20, lines.Count(l => l.StartsWith("first client", StringComparison.Ordinal)));
        Assert.Equal(20, lines.Count(l => l.StartsWith("second client", StringComparison.Ordinal)));
    }

    // Same two clients: a name one of them saved must not be dropped when the other saves its own.
    [Fact]
    public void TwoKnownNamesFilesOnOneFolder_KeepBothNames()
    {
        var first = new KnownNamesFile(root);
        var second = new KnownNamesFile(root);
        second.Read();
        first.Add(["Oziah Quern"], []);
        second.Add(["Tvira Nako"], []);

        var known = new KnownNamesFile(root).Read();
        Assert.Contains("Oziah Quern", known.Characters);
        Assert.Contains("Tvira Nako", known.Characters);
    }

    // A Windows user name with an apostrophe, in a Users path that is not the known profile folder.
    [Theory]
    [InlineData(@"D:\Users\O'Brannock\Desktop\a.txt")]
    [InlineData("/home/o'brannock/a.txt")]
    public void AnApostropheUserName_InAnotherUsersPath_DoesNotSurvive(string path)
    {
        var scrubbed = new DiagnosticScrubber(new DiagnosticPrivacy([], [], "O'Brannock", [])).Scrub(path);
        Assert.DoesNotContain("Brannock", scrubbed, StringComparison.OrdinalIgnoreCase);
    }

    // List titles are free text: a full name typed with no separator and joined to another word.
    [Theory]
    [InlineData("OziahQuernGear")]
    [InlineData("GearForOziahQuern")]
    public void AFullNameGluedToAnotherWord_InAListTitle_IsReplaced(string title)
    {
        var scrubbed = new DiagnosticScrubber(new DiagnosticPrivacy(["Oziah Quern"], [], null, [])).Scrub(title);
        Assert.DoesNotContain("OziahQuern", scrubbed, StringComparison.OrdinalIgnoreCase);
    }

    // Many threads logging while the report reads the file and the plugin unloads: nothing throws and no line is torn.
    [Fact]
    public async Task LoggingFromManyThreads_WithReadsRotationAndDispose_ThrowsNothingAndTearsNoLine()
    {
        var failures = new List<Exception>();
        var file = new PluginLogFile(Logs, ex => { lock (failures) failures.Add(ex); });
        var filler = new string('z', 400);
        var writers = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var i = 0; i < 800; i++)
                file.Record(At, PluginLogLevel.Debug, "writer {T} line {I} {Filler} end", [t, i, filler], null);
        })).ToList();
        var reader = Task.Run(() =>
        {
            var errors = new List<string>();
            for (var i = 0; i < 20; i++)
            {
                var (_, error) = file.ReadRecent(int.MaxValue);
                if (error is not null && !error.Contains("does not exist", StringComparison.Ordinal))
                    errors.Add(error);
            }

            return errors;
        });

        await Task.WhenAll(writers);
        Assert.Empty(await reader);
        var closing = Task.Run(file.Dispose);
        file.Write("after or during dispose");
        await closing;

        Assert.Empty(failures);
        var whole = new Regex(@"^2026-12-12T12:00:00\.000Z \[DBG\] writer \d line \d+ z{400} end$");
        var all = ReadShared(Path.Combine(Logs, "plugin.previous.log")).Concat(ReadShared(Path.Combine(Logs, "plugin.log")))
            .Where(l => l != "after or during dispose").ToList();
        Assert.All(all, l => Assert.Matches(whole, l));
        // 8 x 800 lines of about 450 bytes is about 2.9 MB, so the two 1 MiB files hold the newest part only.
        Assert.InRange(all.Count, 2000, 6399);
    }

    // An exception whose text is far larger than the file may be: the log stays bounded and the report stays in its limit.
    [Fact]
    public void AHugeExceptionText_KeepsTheFileAndTheReportBounded()
    {
        using var file = new PluginLogFile(Logs, null);
        file.Write("2026-12-12T12:00:00.000Z [INF] LSL session started");
        var huge = new InvalidOperationException(string.Concat(Enumerable.Repeat("Oziah Quern said no.\n", 60_000)));
        file.Record(At, PluginLogLevel.Error, "IPC failed", null, huge);
        file.Record(At, PluginLogLevel.Error, "IPC failed again", null, new InvalidOperationException(new string('x', 5_000_000)));
        file.Write("2026-12-12T12:00:01.000Z [INF] still logging");

        var (lines, error) = file.ReadRecent(int.MaxValue);
        Assert.Null(error);
        Assert.Contains(lines!, l => l.EndsWith("still logging", StringComparison.Ordinal));
        Assert.True(new DirectoryInfo(Logs).GetFiles().Sum(f => f.Length) <= 4 * PluginLogFormat.CapBytes);

        var report = DiagnosticReport.Build(new DiagnosticReportInput
        {
            PluginVersion = "0", CreatedAt = At, LogLines = lines, CharacterNames = ["Oziah Quern"],
        });
        Assert.True(Encoding.UTF8.GetByteCount(report) <= DiagnosticReport.MaxBytes);
        Assert.DoesNotContain("Oziah", report, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("still logging", report);
    }

    // The log cuts a long message before anything is replaced; wherever the cut lands, no piece of a name may be left.
    [Fact]
    public void ACutAnywhereThroughAName_LeavesNoPieceOfItInTheReport()
    {
        const string name = "Tvi'ra Zhel-Nako";
        for (var offset = 0; offset <= name.Length + 1; offset++)
        {
            var message = new string(' ', PluginLogFormat.MaxMessageChars - offset) + name + " tail";
            var line = PluginLogFormat.Line(At, PluginLogLevel.Debug, message, null);
            var scrubbed = new DiagnosticScrubber(new DiagnosticPrivacy([name], [], null, [])).Scrub(line);
            foreach (var piece in new[] { "Tvi", "Zhe", "Nak" })
                Assert.False(scrubbed.Contains(piece, StringComparison.OrdinalIgnoreCase), $"offset {offset}: {piece}");
        }
    }

    // Every free-text field of the report's input, each carrying a name of its own, so dropping one replacement call is seen.
    [Fact]
    public void EveryFreeTextFieldOfTheReport_IsScrubbed()
    {
        const string n = "Zimsy";
        static IReadOnlyList<KeyValuePair<string, string?>> Pair(string v) => [new("label", v)];
        var input = new DiagnosticReportInput
        {
            PluginVersion = "version " + n,
            CreatedAt = At,
            Environment = Pair("environment " + n),
            Note = "note " + n,
            SettingLines = Pair("setting " + n),
            Companions = [new("Artisan", "state " + n, "answers " + n)],
            Crashes = [new("crashfile " + n + " .log", At)],
            ShoppingLists = [new() { Id = "listid " + n, Name = "listname " + n }],
            Artisan = new DiagnosticArtisan([new(1, "reported " + n)], null, [new CraftingList(2, "configonly " + n, [])], null),
            Owned = [new(false, null, "ownederror " + n)],
            LogLines = ["logline " + n, "    continuation " + n],
            RetainerNames = [n],
        };
        var report = DiagnosticReport.Build(input);
        Assert.DoesNotContain(n, report, StringComparison.OrdinalIgnoreCase);
        foreach (var channel in new[] { "version", "environment", "note", "setting", "state", "answers", "crashfile", "listid", "listname", "reported", "configonly", "ownederror", "logline", "continuation" })
            Assert.Contains(channel + " Retainer 1", report);

        var failed = DiagnosticReport.Build(input with
        {
            Crashes = null,
            CrashError = "crasherror " + n,
            LogLines = null,
            LogError = "logerror " + n,
            Artisan = new DiagnosticArtisan(null, "ipcerror " + n, null, "configerror " + n),
        });
        Assert.DoesNotContain(n, failed, StringComparison.OrdinalIgnoreCase);
        foreach (var channel in new[] { "crasherror", "logerror", "ipcerror", "configerror" })
            Assert.Contains(channel + " Retainer 1", failed);
    }

    // Without a usable known-names file the names visible when the button was pressed must still be replaced.
    [Fact]
    public void NamesInTheSnapshot_AreReplaced_WithNoKnownNamesFile()
    {
        Directory.CreateDirectory(root);
        var input = DiagnosticGather.Gather(new DiagnosticSnapshot
        {
            PluginVersion = "0",
            CreatedAt = At,
            ConfigDirectory = root,
            CharacterNames = ["Oziah Quern"],
            RosterNames = ["Zimsy"],
            Note = "Oziah Quern and Zimsy",
        }, null, null, null, CancellationToken.None);
        Assert.Contains("Character 1 and Retainer 1\n", DiagnosticReport.Build(input));
    }
}
