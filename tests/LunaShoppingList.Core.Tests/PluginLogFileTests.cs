using System.Text;

namespace LunaShoppingList.Core.Tests;

/// <summary>The plugin's own log file on disk: append, flush, rotation and what happens when writing fails.</summary>
public sealed class PluginLogFileTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 19, 6, 19, 123, TimeSpan.Zero);

    private readonly string root = Path.Combine(Path.GetTempPath(), "lsl-log-tests-" + Guid.NewGuid().ToString("N"));
    private readonly List<Exception> failures = new();

    private string Logs => Path.Combine(root, "logs");
    private string Current => Path.Combine(Logs, "plugin.log");
    private string Previous => Path.Combine(Logs, "plugin.previous.log");

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private PluginLogFile Open() => new(Logs, failures.Add);

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private void FillCurrent(int bytes)
    {
        Directory.CreateDirectory(Logs);
        File.WriteAllText(Current, new string('a', bytes - 1) + "\n");
    }

    [Fact]
    public void Creating_MakesTheLogsFolder_ButNoFileYet()
    {
        using var file = Open();
        Assert.True(Directory.Exists(Logs));
        Assert.False(File.Exists(Current));
    }

    [Fact]
    public void Write_IsOnDiskAtOnce_WhileTheFileIsStillOpen()
    {
        using var file = Open();
        file.Write("one");
        Assert.Equal("one\n", ReadShared(Current));
        file.Write("two");
        Assert.Equal("one\ntwo\n", ReadShared(Current));
    }

    [Fact]
    public void Write_HasNoByteOrderMark()
    {
        using (var file = Open())
            file.Write("a");
        Assert.Equal(new byte[] { (byte)'a', (byte)'\n' }, File.ReadAllBytes(Current));
    }

    [Fact]
    public void ANewSession_AppendsToTheOldFile()
    {
        using (var first = Open())
            first.Write("session one");
        using (var second = Open())
            second.Write("session two");
        Assert.Equal("session one\nsession two\n", File.ReadAllText(Current));
    }

    [Theory]
    [InlineData(PluginLogLevel.Verbose, "VRB")]
    [InlineData(PluginLogLevel.Debug, "DBG")]
    [InlineData(PluginLogLevel.Information, "INF")]
    [InlineData(PluginLogLevel.Warning, "WRN")]
    [InlineData(PluginLogLevel.Error, "ERR")]
    [InlineData(PluginLogLevel.Fatal, "FTL")]
    public void Record_KeepsEveryLevel_WithTheTemplateFilledIn(PluginLogLevel level, string code)
    {
        using (var file = Open())
            file.Record(At, level, "list {Id} has {Count}", new object[] { 7, 3 }, null);
        Assert.Equal("2026-12-12T19:06:19.123Z [" + code + "] list 7 has 3\n", File.ReadAllText(Current));
    }

    [Fact]
    public void Record_PutsTheExceptionUnderTheMessage()
    {
        using (var file = Open())
            file.Record(At, PluginLogLevel.Error, "failed", null, new InvalidOperationException("boom"));
        Assert.Equal("2026-12-12T19:06:19.123Z [ERR] failed\n    System.InvalidOperationException: boom\n", File.ReadAllText(Current));
    }

    [Fact]
    public void Record_AnExceptionThatCannotBePrinted_IsStillNamed()
    {
        using (var file = Open())
            file.Record(At, PluginLogLevel.Error, "failed", null, new Unprintable());
        var text = File.ReadAllText(Current);
        Assert.Contains("Unprintable (its text could not be read)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileAtTheCap_IsMovedToPrevious_BeforeTheNextLine()
    {
        FillCurrent(1_048_576 - 3);
        using (var file = Open())
        {
            file.Write("ab");   // exactly the cap: stays
            Assert.False(File.Exists(Previous));
            file.Write("next"); // past it: rotates first
        }

        Assert.Equal(1_048_576, new FileInfo(Previous).Length);
        Assert.Equal("next\n", File.ReadAllText(Current));
    }

    [Fact]
    public void ASecondRotation_ReplacesThePreviousFile()
    {
        Directory.CreateDirectory(Logs);
        File.WriteAllText(Previous, "very old\n");
        FillCurrent(1_048_576);
        using (var file = Open())
            file.Write("new");

        Assert.Equal(1_048_576, new FileInfo(Previous).Length);
        Assert.Equal("new\n", File.ReadAllText(Current));
    }

    [Fact]
    public void AMoveThatFails_KeepsLogging_UntilTwiceTheCap()
    {
        Directory.CreateDirectory(Previous); // a folder where the previous file goes: the move cannot work
        FillCurrent(1_048_576);
        using (var file = Open())
        {
            for (var i = 0; i < 10; i++)
                file.Write("line " + i);
            Assert.EndsWith("line 9\n", ReadShared(Current), StringComparison.Ordinal);

            var block = new string('b', 100_000);
            for (var i = 0; i < 20; i++)
                file.Write(block);
        }

        var length = new FileInfo(Current).Length;
        Assert.InRange(length, 2 * 1_048_576 - 100_001, 2 * 1_048_576);
        Assert.Single(failures);
    }

    [Fact]
    public void AMoveThatFailed_IsTriedAgainAfterFiftyMoreLines()
    {
        Directory.CreateDirectory(Previous);
        FillCurrent(1_048_576);
        using var file = Open();
        file.Write("first"); // the failed move
        Directory.Delete(Previous);
        for (var i = 0; i < 49; i++)
            file.Write("waiting");
        Assert.False(File.Exists(Previous));
        file.Write("moved");

        Assert.True(File.Exists(Previous));
        Assert.Equal("moved\n", ReadShared(Current));
    }

    [Fact]
    public void WritingNeverThrows_AndTheFirstFailureIsReportedOnce()
    {
        Directory.CreateDirectory(Current); // a folder where the file goes: it can never be opened
        using var file = Open();
        for (var i = 0; i < 10; i++)
            file.Write("x");
        Assert.Single(failures);
    }

    // Renamed 2026-12-12 (was AfterThreeFailuresInARow_TheFileStopsForTheSession): the file now tries again after five
    // seconds (DiagnosticFixTests.AfterTheLogGaveUp_ItTriesAgainFiveSecondsLater). The assertions are unchanged.
    [Fact]
    public void AfterThreeFailuresInARow_TheFileStopsForAWhile()
    {
        Directory.CreateDirectory(Current);
        using var file = Open();
        for (var i = 0; i < 3; i++)
            file.Write("lost");
        Directory.Delete(Current);
        file.Write("after");
        Assert.False(File.Exists(Current));
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void ASuccessfulWrite_ResetsTheFailureCount()
    {
        using var file = Open();
        Directory.CreateDirectory(Current);
        file.Write("lost");
        file.Write("lost");
        Directory.Delete(Current);
        file.Write("one");

        // A locked byte range makes the next writes fail; if the two earlier failures still counted, the first of these would end the file.
        using (var other = new FileStream(Current, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            other.Lock(0, 1_000_000);
            file.Write("lost");
            file.Write("lost");
            other.Unlock(0, 1_000_000);
        }

        file.Write("two");
        Assert.Equal("one\ntwo\n", ReadShared(Current));
    }

    [Fact]
    public void AFailureCallbackThatThrows_DoesNotEscape()
    {
        Directory.CreateDirectory(Current);
        using var file = new PluginLogFile(Logs, _ => throw new InvalidOperationException("callback"));
        file.Write("x");
    }

    [Fact]
    public void AfterDispose_NothingMoreIsWritten()
    {
        var file = Open();
        file.Write("kept");
        file.Dispose();
        file.Write("late");
        file.Record(At, PluginLogLevel.Error, "late", null, null);
        Assert.Equal("kept\n", File.ReadAllText(Current));
        Assert.Empty(failures);
    }

    [Fact]
    public void ReadRecent_TakesTheNewestLinesAcrossBothFiles()
    {
        Directory.CreateDirectory(Logs);
        File.WriteAllText(Previous, "p1\np2\n");
        using var file = Open();
        file.Write("c1");

        var (lines, error) = file.ReadRecent(2);
        Assert.Null(error);
        Assert.Equal(new[] { "p2", "c1" }, lines);
    }

    [Fact]
    public void ReadRecent_WithNoFile_SaysWhy()
    {
        using var file = Open();
        var (lines, error) = file.ReadRecent(10);
        Assert.Null(lines);
        Assert.Equal("The plugin log file does not exist yet.", error);
    }

    private sealed class Unprintable : Exception
    {
        public override string ToString() => throw new InvalidOperationException("no text");
    }
}
