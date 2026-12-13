namespace LunaShoppingList.Core.Tests;

/// <summary>Writing the report file, and running one report at a time.</summary>
public sealed class ReportWritingTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "lsl-write-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset At = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
    }

    [Fact]
    public void AReport_NeverOverwritesAnEarlierOne()
    {
        var first = ReportFile.Write(dir, At, "one", CancellationToken.None);
        var second = ReportFile.Write(dir, At, "two", CancellationToken.None);
        Assert.True(first.Ok && second.Ok);
        Assert.Equal("one", File.ReadAllText(first.Path!));
        Assert.Equal("two", File.ReadAllText(second.Path!));
        Assert.Equal("lsl-report-20260304-050607-2.txt", Path.GetFileName(second.Path));
    }

    [Fact]
    public void ACancelledReport_WritesNothing()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => ReportFile.Write(dir, At, "x", cancel.Token));
        Assert.False(Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any());
    }

    [Fact]
    public void AFolderThatCannotBeMade_IsAFailure_NotAnException()
    {
        Directory.CreateDirectory(dir);
        var blocked = Path.Combine(dir, "file");
        File.WriteAllText(blocked, "x");
        var result = ReportFile.Write(blocked, At, "x", CancellationToken.None);
        Assert.False(result.Ok);
        Assert.False(string.IsNullOrEmpty(result.Error));
    }

    [Fact]
    public async Task OnlyOneReportRunsAtATime_AndTheResultIsKept()
    {
        using var gate = new ManualResetEventSlim();
        using var runner = new ReportRunner();
        Assert.True(runner.Start(_ =>
        {
            gate.Wait(TimeSpan.FromSeconds(10));
            return DiagnosticWriteResult.Written("p");
        }));
        Assert.True(runner.Running);
        Assert.False(runner.Start(_ => DiagnosticWriteResult.Written("q")));
        gate.Set();
        await runner.Completion;
        Assert.False(runner.Running);
        Assert.Equal("p", runner.Last!.Path);
    }

    [Fact]
    public async Task AReportThatThrows_EndsAsAFailure()
    {
        using var runner = new ReportRunner();
        Assert.True(runner.Start(_ => throw new InvalidOperationException("boom")));
        await runner.Completion;
        Assert.False(runner.Last!.Ok);
        Assert.Equal("boom", runner.Last.Error);
    }

    [Fact]
    public void Dispose_CancelsTheRunningReport_AndRefusesLaterOnes()
    {
        var runner = new ReportRunner();
        var sawCancel = false;
        Assert.True(runner.Start(token =>
        {
            sawCancel = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            token.ThrowIfCancellationRequested();
            return DiagnosticWriteResult.Written("p");
        }));
        runner.Dispose();
        Assert.True(runner.Completion.IsCompleted);
        Assert.True(sawCancel);
        Assert.False(runner.Last!.Ok);
        Assert.False(runner.Start(_ => DiagnosticWriteResult.Written("q")));
    }
}
