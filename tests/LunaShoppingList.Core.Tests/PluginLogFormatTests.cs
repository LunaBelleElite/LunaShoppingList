namespace LunaShoppingList.Core.Tests;

/// <summary>How one line of the plugin's own log file is written, when the file is rotated, and how the newest lines are picked.</summary>
public sealed class PluginLogFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 21, 6, 19, 123, TimeSpan.FromHours(2));

    [Fact]
    public void Line_IsUtcTime_LevelCode_ThenTheMessage()
    {
        Assert.Equal("2026-12-12T19:06:19.123Z [DBG] [LSL] hello", PluginLogFormat.Line(At, PluginLogLevel.Debug, "[LSL] hello", null));
    }

    [Theory]
    [InlineData(PluginLogLevel.Verbose, "VRB")]
    [InlineData(PluginLogLevel.Debug, "DBG")]
    [InlineData(PluginLogLevel.Information, "INF")]
    [InlineData(PluginLogLevel.Warning, "WRN")]
    [InlineData(PluginLogLevel.Error, "ERR")]
    [InlineData(PluginLogLevel.Fatal, "FTL")]
    public void EveryLevel_HasItsOwnCode(PluginLogLevel level, string code)
    {
        Assert.Equal(code, PluginLogFormat.Code(level));
    }

    [Fact]
    public void AnException_FollowsOnIndentedLines_WithItsStackTrace()
    {
        var text = PluginLogFormat.Line(At, PluginLogLevel.Error, "[LSL] failed", "System.IO.IOException: disk\r\n   at A.B()\n   at C.D()");
        var lines = text.Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.Equal("2026-12-12T19:06:19.123Z [ERR] [LSL] failed", lines[0]);
        Assert.Equal("    System.IO.IOException: disk", lines[1]);
        Assert.Equal("       at A.B()", lines[2]);
        Assert.Equal("       at C.D()", lines[3]);
    }

    [Fact]
    public void AMultiLineMessage_IsIndentedAfterItsFirstLine_SoEachRecordStartsWithATime()
    {
        var lines = PluginLogFormat.Line(At, PluginLogLevel.Information, "one\r\ntwo\rthree", null).Split('\n');
        Assert.Equal(new[] { "2026-12-12T19:06:19.123Z [INF] one", "    two", "    three" }, lines);
    }

    [Fact]
    public void AnOverlongMessage_IsCut_AndSaysSo()
    {
        var text = PluginLogFormat.Line(At, PluginLogLevel.Information, new string('x', PluginLogFormat.MaxMessageChars + 50), null);
        Assert.EndsWith("(cut)", text, StringComparison.Ordinal);
        Assert.True(text.Length < PluginLogFormat.MaxMessageChars + 60);
    }

    [Fact]
    public void NullMessage_IsAnEmptyMessage()
    {
        Assert.Equal("2026-12-12T19:06:19.123Z [WRN] ", PluginLogFormat.Line(At, PluginLogLevel.Warning, null, null));
    }

    [Theory]
    [InlineData(0, 2_000_000, 1_000, false)]   // an empty file always takes the line, however long
    [InlineData(999, 1, 1_000, false)]         // exactly at the cap is still fine
    [InlineData(999, 2, 1_000, true)]          // one byte over rotates
    [InlineData(5_000, 1, 1_000, true)]
    public void ShouldRotate_OnlyWhenTheLineWouldPassTheCap(long current, long incoming, long cap, bool expected)
    {
        Assert.Equal(expected, PluginLogFormat.ShouldRotate(current, incoming, cap));
    }

    [Fact]
    public void TheCap_IsAboutOneMegabyte()
    {
        Assert.Equal(1_048_576L, PluginLogFormat.CapBytes);
    }

    [Fact]
    public void Tail_TakesTheNewestLines_ReachingIntoThePreviousFileOnlyWhenNeeded()
    {
        var previous = new[] { "p1", "p2", "p3" };
        var current = new[] { "c1", "c2" };
        Assert.Equal(new[] { "c1", "c2" }, PluginLogFormat.Tail(previous, current, 2));
        Assert.Equal(new[] { "p3", "c1", "c2" }, PluginLogFormat.Tail(previous, current, 3));
        Assert.Equal(new[] { "p1", "p2", "p3", "c1", "c2" }, PluginLogFormat.Tail(previous, current, 50));
        Assert.Empty(PluginLogFormat.Tail(previous, current, 0));
        Assert.Equal(new[] { "c1" }, PluginLogFormat.Tail(null, new[] { "c1" }, 5));
        Assert.Equal(new[] { "p3" }, PluginLogFormat.Tail(previous, null, 1));
    }

    // The raw file is not scrubbed, and the support report can only replace a name it can see whole: a cut must not halve a word.
    [Theory]
    [InlineData("Aiko'Tanaka-Vell")]
    [InlineData("first_last.name+x%20y")]
    public void TheCut_MovesBackOverTheWordItLandsIn(string word)
    {
        var lead = new string('x', PluginLogFormat.MaxMessageChars - 5) + " ";
        var text = PluginLogFormat.Line(At, PluginLogLevel.Information, lead + word + " tail", null);
        Assert.Equal("2026-12-12T19:06:19.123Z [INF] " + lead + "...(cut)", text);
    }

    [Fact]
    public void ARunTooLongToBeAName_IsCutWhereItStands()
    {
        var text = PluginLogFormat.Line(At, PluginLogLevel.Information, new string('x', PluginLogFormat.MaxMessageChars + 1), null);
        Assert.Equal("2026-12-12T19:06:19.123Z [INF] " + new string('x', 8000) + "...(cut)", text);
    }

    [Fact]
    public void TheCut_NeverLeavesAHighSurrogateAlone()
    {
        var lead = new string(' ', PluginLogFormat.MaxMessageChars - 1);
        var text = PluginLogFormat.Line(At, PluginLogLevel.Information, lead + "\U0001F600 tail", null);
        Assert.Equal("2026-12-12T19:06:19.123Z [INF] " + lead + "...(cut)", text);
    }
}
