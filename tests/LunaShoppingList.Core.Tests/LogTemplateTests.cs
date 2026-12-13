using System.Globalization;

namespace LunaShoppingList.Core.Tests;

/// <summary>The plugin's own log file renders each message template the way the log line would read.</summary>
public sealed class LogTemplateTests
{
    [Fact]
    public void NamedHoles_TakeTheValuesInOrder()
    {
        Assert.Equal("[LSL] startup step failed: history store (3)", LogTemplate.Render("[LSL] startup step failed: {Step} ({Count})", new object?[] { "history store", 3 }));
    }

    [Fact]
    public void NumberedHoles_UseTheirIndex_EvenOutOfOrder()
    {
        Assert.Equal("b then a then b", LogTemplate.Render("{1} then {0} then {1}", new object?[] { "a", "b" }));
    }

    [Fact]
    public void DoubledBraces_AreLiteralBraces()
    {
        Assert.Equal("{literal} x", LogTemplate.Render("{{literal}} {X}", new object?[] { "x" }));
    }

    [Fact]
    public void AHoleWithNoValue_StaysAsWritten_AndNothingThrows()
    {
        Assert.Equal("a {Missing} b", LogTemplate.Render("a {Missing} b", Array.Empty<object?>()));
        Assert.Equal("a {Missing} b", LogTemplate.Render("a {Missing} b", null));
    }

    [Fact]
    public void AnUnclosedBrace_IsKeptLiterally()
    {
        Assert.Equal("open { here 5", LogTemplate.Render("open { here {N}", new object?[] { 5 }));
        Assert.Equal("tail {", LogTemplate.Render("tail {", Array.Empty<object?>()));
    }

    [Fact]
    public void FormatAndCaptureMarkers_AreHonoured_InTheInvariantCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("1,234.50 and x", LogTemplate.Render("{Amount:N2} and {@Thing}", new object?[] { 1234.5m, "x" }));
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }
    }

    [Fact]
    public void NullTemplate_IsEmpty_AndANullValue_ReadsNull()
    {
        Assert.Equal(string.Empty, LogTemplate.Render(null, new object?[] { 1 }));
        Assert.Equal("v=null", LogTemplate.Render("v={V}", new object?[] { null }));
    }

    [Fact]
    public void AValueWhoseToStringThrows_DoesNotThrow()
    {
        Assert.Equal("v=<unprintable>", LogTemplate.Render("v={V}", new object?[] { new Throws() }));
    }

    private sealed class Throws
    {
        public override string ToString() => throw new InvalidOperationException("boom");
    }
}
