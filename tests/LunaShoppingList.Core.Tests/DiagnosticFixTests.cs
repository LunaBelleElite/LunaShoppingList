using System.Collections;
using System.Text;

namespace LunaShoppingList.Core.Tests;

/// <summary>Two game clients sharing one folder, a log that recovers, capped exception text, a cancellable report and glued names. All names are made up.</summary>
public sealed class DiagnosticFixTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-fix-" + Guid.NewGuid().ToString("N"));

    private string Logs => Path.Combine(root, "logs");
    private string Current => Path.Combine(Logs, "plugin.log");
    private string Previous => Path.Combine(Logs, "plugin.previous.log");
    private string Names => Path.Combine(root, "known-names.json");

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

    // Holds the file's gate on a thread of its own, as another game client would, until disposed.
    private sealed class OtherClient : IDisposable
    {
        private readonly ManualResetEventSlim release = new();
        private readonly Thread thread;

        public OtherClient(string path)
        {
            using var taken = new ManualResetEventSlim();
            thread = new Thread(() =>
            {
                using var mutex = new Mutex(false, FileGate.Name(path));
                mutex.WaitOne();
                taken.Set();
                release.Wait();
                mutex.ReleaseMutex();
            });
            thread.Start();
            taken.Wait();
        }

        public void Dispose()
        {
            release.Set();
            thread.Join();
            release.Dispose();
        }
    }

    [Fact]
    public void AfterTheOtherClientRotated_ALineGoesToTheCurrentFile()
    {
        using var first = new PluginLogFile(Logs, null);
        using var second = new PluginLogFile(Logs, null);
        first.Write(new string('a', 1_048_000));
        second.Write("second before");
        first.Write(new string('b', 1_000)); // past the cap: the first client moves the file
        second.Write("second after");

        Assert.Equal(new[] { new string('b', 1_000), "second after" }, ReadShared(Current));
        Assert.Contains("second before", ReadShared(Previous));
    }

    [Fact]
    public async Task TwoClientsWritingAtTheSameTime_LoseNoLine()
    {
        var failures = new List<Exception>();
        using var first = new PluginLogFile(Logs, ex => { lock (failures) failures.Add(ex); });
        using var second = new PluginLogFile(Logs, ex => { lock (failures) failures.Add(ex); });
        using var start = new Barrier(2);
        Task Run(PluginLogFile file, string who) => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            for (var i = 0; i < 1500; i++)
                file.Write(who + " " + i);
        }, TaskCreationOptions.LongRunning);

        await Task.WhenAll(Run(first, "one"), Run(second, "two"));

        Assert.Empty(failures);
        Assert.Equal(3000, ReadShared(Current).Distinct().Count());
    }

    [Fact]
    public void WhileTheOtherClientHoldsTheGate_ALineIsStillWritten_ButNothingIsMoved()
    {
        Directory.CreateDirectory(Logs);
        File.WriteAllText(Current, new string('a', 1_048_575) + "\n");
        using var file = new PluginLogFile(Logs, null);
        using (new OtherClient(Current))
            file.Write("held");

        Assert.False(File.Exists(Previous));
        Assert.Equal("held", ReadShared(Current)[^1]);
        file.Write("free");
        Assert.Equal(new[] { "free" }, ReadShared(Current));
    }

    [Fact]
    public void AGateAbandonedByAClientThatDied_IsTakenAndGivenBackAgain()
    {
        using var keep = new Mutex(false, FileGate.Name(Current)); // keeps the name alive after the thread ends
        var dead = new Thread(() => keep.WaitOne());
        dead.Start();
        dead.Join();

        using (var gate = FileGate.Enter(Current, TimeSpan.FromSeconds(1)))
            Assert.True(gate.Held);

        var free = false;
        var after = new Thread(() =>
        {
            try
            {
                free = keep.WaitOne(TimeSpan.FromSeconds(1));
                if (free)
                    keep.ReleaseMutex();
            }
            catch (AbandonedMutexException)
            {
                keep.ReleaseMutex(); // nobody took the abandoned gate and gave it back: not free
            }
        });
        after.Start();
        after.Join();
        Assert.True(free);
    }

    [Fact]
    public void AfterTheLogGaveUp_ItTriesAgainFiveSecondsLater()
    {
        long now = 1_000;
        Directory.CreateDirectory(Current); // a folder where the file goes: it can never be opened
        using var file = new PluginLogFile(Logs, null, () => now);
        for (var i = 0; i < 3; i++)
            file.Write("lost");
        Directory.Delete(Current);

        now += 4_999;
        file.Write("too soon");
        Assert.False(File.Exists(Current));

        now += 1;
        file.Write("back");
        file.Write("and on");
        Assert.Equal(new[] { "back", "and on" }, ReadShared(Current));
    }

    [Fact]
    public void ARetryThatFails_WaitsAnotherFiveSeconds()
    {
        long now = 1_000;
        Directory.CreateDirectory(Current);
        using var file = new PluginLogFile(Logs, null, () => now);
        for (var i = 0; i < 3; i++)
            file.Write("lost");
        now += 5_000;
        file.Write("retry, still blocked");
        Directory.Delete(Current);

        now += 4_999;
        file.Write("too soon");
        Assert.False(File.Exists(Current));
        now += 1;
        file.Write("back");
        Assert.Equal(new[] { "back" }, ReadShared(Current));
    }

    [Fact]
    public void AnOverlongExceptionText_IsCutLikeTheMessage()
    {
        var head = new string(' ', PluginLogFormat.MaxMessageChars - 3);
        var line = PluginLogFormat.Line(At, PluginLogLevel.Error, "failed", head + "Zimsy and more");
        Assert.Equal("2026-12-12T12:00:00.000Z [ERR] failed\n    " + head + "...(cut)", line);
        var fits = new string('e', PluginLogFormat.MaxMessageChars);
        Assert.EndsWith("\n    " + fits, PluginLogFormat.Line(At, PluginLogLevel.Error, "failed", fits), StringComparison.Ordinal);
    }

    [Fact]
    public void ACancelledReport_IsNotBuilt()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var input = new DiagnosticReportInput { PluginVersion = "0", CreatedAt = At };
        Assert.Throws<OperationCanceledException>(() => DiagnosticReport.Build(input, cancel.Token));
    }

    [Fact]
    public void CancellingWhileTheLogIsReplaced_StopsAtOnce()
    {
        using var cancel = new CancellationTokenSource();
        var lines = new CancellingLines(cancel, 1000, cancelAt: 990);
        var input = new DiagnosticReportInput { PluginVersion = "0", CreatedAt = At, LogLines = lines };
        Assert.Throws<OperationCanceledException>(() => DiagnosticReport.Build(input, cancel.Token));
        Assert.Equal(990, lines.Lowest);
    }

    // The last two lines end the "previous session" search at once; after that only the log section walks down the list.
    private sealed class CancellingLines(CancellationTokenSource cancel, int count, int cancelAt) : IReadOnlyList<string>
    {
        public int Lowest { get; private set; } = int.MaxValue;
        public int Count => count;

        public string this[int index]
        {
            get
            {
                Lowest = Math.Min(Lowest, index);
                if (index == cancelAt)
                    cancel.Cancel();
                return index == count - 1 ? "x [INF] " + SessionLog.Started
                    : index == count - 2 ? "x [INF] " + SessionLog.ClosedCleanly
                    : "x [DBG] line";
            }
        }

        public IEnumerator<string> GetEnumerator() => Enumerable.Range(0, count).Select(i => this[i]).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Theory]
    [InlineData("GearForZimsy", "GearForRetainer 1")]
    [InlineData("zimsyshop", "Retainer 1shop")]
    [InlineData("myZimsys bag", "myRetainer 1's bag")]
    [InlineData("xxTvi'raZhelNakoyy", "xxCharacter 1yy")]
    public void AFullName_IsReplacedEvenInsideAWord(string written, string expected) =>
        Assert.Equal(expected, new DiagnosticScrubber(new DiagnosticPrivacy(["Tvi'ra Zhel-Nako"], ["Zimsy"], null, [])).Scrub(written));

    [Theory]
    [InlineData("Quernstone")]
    [InlineData("GearForOziah")]
    [InlineData("Qorins")]
    [InlineData("xxQorin")]
    public void APartOfAName_OrTheUserName_InsideAWord_IsLeftAlone(string written)
    {
        var scrubbed = new DiagnosticScrubber(new DiagnosticPrivacy(["Oziah Quern"], [], "Qorin", [])).Scrub(written);
        Assert.Equal(written == "Qorins" ? "<user>'s" : written, scrubbed);
    }

    [Theory]
    [InlineData(@"open 'D:\Users\bob' failed", @"open 'D:\Users\<user>' failed")]
    [InlineData("at '/home/bob'.", "at '/home/<user>'.")]
    public void AQuoteAfterAUsersPath_IsNotPartOfTheName(string written, string expected) =>
        Assert.Equal(expected, new DiagnosticScrubber(new DiagnosticPrivacy([], [], null, [])).Scrub(written));

    [Fact]
    public void Read_SeesNamesTheOtherClientSavedSince()
    {
        var first = new KnownNamesFile(root);
        first.Add(["Oziah Quern"], []);
        new KnownNamesFile(root).Add([], ["Zimsy"]);
        Assert.Contains("Zimsy", first.Read().Retainers);
        Assert.Contains("Oziah Quern", first.Read().Characters);
    }

    [Fact]
    public void ASave_DoesNotUseTheSharedTempName()
    {
        Directory.CreateDirectory(Names + ".tmp"); // where every client used to write first
        Assert.Null(new KnownNamesFile(root).Add([], ["Zimsy"]));
        Assert.Contains("Zimsy", new KnownNamesFile(root).Read().Retainers);
    }

    [Fact]
    public void AFailedSave_LeavesNoTempFileBehind()
    {
        Directory.CreateDirectory(Names);
        Assert.NotNull(new KnownNamesFile(root).Add([], ["Zimsy"]));
        Assert.Empty(Directory.GetFiles(root));
    }

    [Fact]
    public void WhileTheOtherClientHoldsTheGate_TheNamesWaitForALaterCall()
    {
        var file = new KnownNamesFile(root);
        using (new OtherClient(Names))
            Assert.Null(file.Add([], ["Zimsy"]));
        Assert.False(File.Exists(Names));
        Assert.Null(file.Add([], []));
        Assert.Contains("Zimsy", new KnownNamesFile(root).Read().Retainers);
    }
}
