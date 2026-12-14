using System.Text;
using LunaShoppingList.Core.Theme;
using static LunaShoppingList.Core.Tests.Theme.ThemeTestHelpers;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>Saved themes under round trips, a sister plugin's files and half-done writes.</summary>
public sealed class ThemeLibraryAdversarialTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lsl-themes-qa-" + Guid.NewGuid().ToString("N"));
    private readonly ThemeLibrary _library;

    public ThemeLibraryAdversarialTests() => _library = new ThemeLibrary(Path.Combine(_root, "themes"));

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, true);
    }

    private string FileOf(string name) => Path.Combine(_library.Folder, name + ".txt");

    [Theory]
    [MemberData(nameof(ThemeTestHelpers.PresetIdRows), MemberType = typeof(ThemeTestHelpers))]
    public void EverySlot_SurvivesSaveListAndLoad(string preset)
    {
        var settings = new ThemeSettings { PresetId = preset };
        var n = 0u;
        foreach (var slot in Enum.GetValues<ThemeSlot>())
        {
            settings.Overrides[slot.ToString()] = 0xFF000000u | (++n * 0x0A0F13u);
        }

        Assert.True(_library.Save("all", settings));
        Assert.Equal(new[] { "all" }, _library.Names());
        Assert.True(_library.TryLoad("all", out var loaded));

        Assert.Equal(preset, loaded.PresetId);
        Assert.Equal(settings.Overrides.OrderBy(k => k.Key), loaded.Overrides.OrderBy(k => k.Key));
    }

    // The text Luna Gil Tracker writes: its 17 slots (no Warning), in its editor order, here as Notepad might re-save it.
    [Fact]
    public void AGilTrackerThemeFile_Loads()
    {
        string[] slots =
        [
            "Page", "Panel", "PanelAlt", "Rule", "Border", "HeaderBg", "Text", "TextMuted", "HeaderText", "Accent",
            "ButtonHover", "ButtonActive", "ScrollGrab", "ScrollGrabHover", "Selection", "Gain", "Loss",
        ];
        Directory.CreateDirectory(_library.Folder);
        File.WriteAllText(
            FileOf("tracker"),
            "PresetId=moonlit-plum\r\n" + string.Concat(slots.Select(s => s + "=#102030\r\n")),
            new UTF8Encoding(true));

        Assert.True(_library.TryLoad("tracker", out var loaded));

        Assert.Equal("moonlit-plum", loaded.PresetId);
        Assert.Equal(17, loaded.Overrides.Count);
        Assert.All(loaded.Overrides.Values, c => Assert.Equal(Rgb("#102030"), c));
    }

    [Fact]
    public void SavingUnderADifferentCase_ReplacesTheOneTheme()
    {
        Assert.True(_library.Save("Foo", new ThemeSettings { PresetId = "ink-blue" }));
        Assert.True(_library.Save("foo", new ThemeSettings { PresetId = "parchment" }));

        Assert.Equal(new[] { "foo" }, _library.Names());
        Assert.True(_library.TryLoad("FOO", out var loaded));
        Assert.Equal("parchment", loaded.PresetId);
    }

    [Fact]
    public void AFailedReplace_LeavesTheOldThemeWhole()
    {
        Assert.True(_library.Save("a", new ThemeSettings { PresetId = "ink-blue" }));
        File.SetAttributes(FileOf("a"), FileAttributes.ReadOnly);

        Assert.False(_library.Save("a", new ThemeSettings { PresetId = "parchment" }));

        Assert.Equal("PresetId=ink-blue\n", File.ReadAllText(FileOf("a")));
        Assert.Equal(new[] { "a" }, _library.Names());
    }

    [Fact]
    public void ALeftoverPartFile_IsNotListed_AndTheNextSaveUsesItUp()
    {
        Directory.CreateDirectory(_library.Folder);
        File.WriteAllText(FileOf("a") + ".part", "half a th");

        Assert.Empty(_library.Names());
        Assert.True(_library.Save("a", new ThemeSettings { PresetId = "ink-blue" }));

        Assert.Equal(FileOf("a"), Assert.Single(Directory.GetFiles(_library.Folder)));
    }
}
