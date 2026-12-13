namespace LunaShoppingList.Core.Tests;

/// <summary>The fixed session lines, short ids, other plugins' state and the two log rate limits.</summary>
public sealed class SessionLogTests
{
    // Literals on purpose: the support log looks for these exact texts in the file.
    [Fact]
    public void TheSessionStartAndCleanEndMessages_AreFixed()
    {
        Assert.Equal("LSL session started", SessionLog.Started);
        Assert.Equal("LSL session closed cleanly", SessionLog.ClosedCleanly);
    }

    [Fact]
    public void ShortId_IsTheLastFourDigits_PaddedWithZeros()
    {
        Assert.Equal("6789", SessionLog.ShortId(123456789UL));
        Assert.Equal("0042", SessionLog.ShortId(10042UL));
        Assert.Equal("0007", SessionLog.ShortId(7UL));
    }

    [Fact]
    public void PluginState_SaysLoadedNotLoadedOrNotInstalled_WithTheVersion()
    {
        var installed = new (string, string, bool)[] { ("Artisan", "4.0.1", true), ("Lifestream", "2.5", false) };
        Assert.Equal("loaded 4.0.1", SessionLog.PluginState("Artisan", installed));
        Assert.Equal("installed 2.5, not loaded", SessionLog.PluginState("Lifestream", installed));
        Assert.Equal("not installed", SessionLog.PluginState("InventoryTools", installed));
    }

    [Fact]
    public void PluginState_PrefersTheLoadedCopy_WhateverItsPlace()
    {
        var installed = new (string, string, bool)[] { ("Artisan", "1.0", false), ("Artisan", "2.0", true), ("Artisan", "3.0", false) };
        Assert.Equal("loaded 2.0", SessionLog.PluginState("Artisan", installed));
    }

    [Fact]
    public void Throttle_LetsEachKeyThroughOncePerInterval()
    {
        var throttle = new LogThrottle(1000);
        Assert.True(throttle.Allow("a", 5000));
        Assert.False(throttle.Allow("a", 5999));
        Assert.True(throttle.Allow("b", 5999));
        Assert.True(throttle.Allow("a", 6000));
        Assert.False(throttle.Allow("a", 6001));
    }

    [Fact]
    public void RoundGate_LogsTheFirstRound_ThenKeepsIdenticalOnesQuiet_UntilTheHeartbeat()
    {
        var gate = new RoundLogGate();
        Assert.True(gate.Allow(30, false, 1000));
        Assert.False(gate.Allow(30, false, 11_000));
        Assert.False(gate.Allow(30, false, 1000 + 299_999));
        Assert.True(gate.Allow(30, false, 1000 + 300_000));
        Assert.False(gate.Allow(30, false, 1000 + 300_001));
    }

    [Fact]
    public void RoundGate_LogsAChangedSize_AndAnyRoundWithNewItems()
    {
        var gate = new RoundLogGate();
        Assert.True(gate.Allow(30, false, 0));
        Assert.True(gate.Allow(31, false, 10));
        Assert.False(gate.Allow(31, false, 20));
        Assert.True(gate.Allow(31, true, 30));
    }
}
