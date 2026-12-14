using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>Saved themes: one text file each, and no disk problem escapes.</summary>
public sealed class ThemeLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lsl-themes-" + Guid.NewGuid().ToString("N"));
    private readonly List<(string Operation, Exception Error)> _errors = [];
    private readonly ThemeLibrary _library;

    public ThemeLibraryTests() => _library = new ThemeLibrary(Path.Combine(_root, "themes"), (op, ex) => _errors.Add((op, ex)));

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

    private static ThemeSettings Burgundy() => new()
    {
        PresetId = "burgundy-leather",
        Overrides = new Dictionary<string, uint> { ["Rule"] = 0xFF123456u },
    };

    private string FileOf(string name) => Path.Combine(_library.Folder, name + ".txt");

    [Fact]
    public void ASavedTheme_IsListed_AndLoadsBackAsItWas()
    {
        Assert.Empty(_library.Names());

        Assert.True(_library.Save("  My leather  ", Burgundy()));

        Assert.Equal(new[] { "My leather" }, _library.Names());
        Assert.True(_library.TryLoad("My leather", out var loaded));
        Assert.Equal("burgundy-leather", loaded.PresetId);
        Assert.Equal(0xFF123456u, loaded.Overrides["Rule"]);
        Assert.Empty(_errors);
    }

    [Fact]
    public void TheFile_IsTheSameTextAsCopyThemeAsText()
    {
        Assert.True(_library.Save("shared", Burgundy()));

        Assert.Equal("PresetId=burgundy-leather\nRule=#563412\n", File.ReadAllText(FileOf("shared")));
    }

    [Fact]
    public void SavingTheSameName_Replaces_AndLeavesNoPartFile()
    {
        Assert.True(_library.Save("a", Burgundy()));
        Assert.True(_library.Save("a", new ThemeSettings { PresetId = "ink-blue" }));

        Assert.True(_library.TryLoad("a", out var loaded));
        Assert.Equal("ink-blue", loaded.PresetId);
        Assert.Single(Directory.GetFiles(_library.Folder));
    }

    [Fact]
    public void Names_AreAlphabetical_IgnoringCase_AndSkipFilesThatCouldNotBeSavedHere()
    {
        Directory.CreateDirectory(_library.Folder);
        foreach (var file in new[] { "c.txt", "B.txt", "a.txt", "two##hashes.txt", "notes.md", "d.txt.part" })
        {
            File.WriteAllText(Path.Combine(_library.Folder, file), "x");
        }

        Assert.Equal(new[] { "a", "B", "c" }, _library.Names());
    }

    [Fact]
    public void Delete_RemovesOnlyThatTheme()
    {
        _library.Save("b", Burgundy());
        _library.Save("A", Burgundy());

        Assert.True(_library.Delete("b"));

        Assert.False(_library.Delete("b"));
        Assert.Equal(new[] { "A" }, _library.Names());
        Assert.Empty(_errors);
    }

    [Fact]
    public void AFileThatIsNotATheme_DoesNotLoad()
    {
        Directory.CreateDirectory(_library.Folder);
        File.WriteAllText(FileOf("notes"), "hello");

        Assert.False(_library.TryLoad("notes", out var settings));
        Assert.Equal("dark-ledger", settings.PresetId);
        Assert.False(_library.TryLoad("missing", out _));
    }

    [Fact]
    public void AFileOver64KiB_DoesNotLoad_EvenWhenItsTextIsATheme()
    {
        Directory.CreateDirectory(_library.Folder);
        const string Theme = "PresetId=ink-blue\n";
        File.WriteAllText(FileOf("just"), Theme + new string('\n', 65_536 - Theme.Length));
        File.WriteAllText(FileOf("over"), Theme + new string('\n', 65_537 - Theme.Length));

        Assert.True(_library.TryLoad("just", out _));
        Assert.False(_library.TryLoad("over", out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData(".hidden")]
    [InlineData("../outside")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    [InlineData("a\"b")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a|b")]
    [InlineData("what?")]
    [InlineData("ends.")]
    [InlineData("two##hashes")]
    [InlineData("con")]
    [InlineData("LPT1.old")]
    [InlineData("nul .old")]
    [InlineData("tab\there")]
    [InlineData("12345678901234567890123456789012345678901")]
    public void ARefusedName_WritesNothing(string? typed)
    {
        Assert.False(ThemeLibrary.TryCleanName(typed, out var name));
        Assert.Equal(string.Empty, name);
        Assert.False(_library.Save(typed, Burgundy()));
        Assert.False(_library.TryLoad(typed, out _));
        Assert.False(_library.Delete(typed));
        Assert.False(Directory.Exists(_root));
    }

    [Theory]
    [InlineData("1234567890123456789012345678901234567890", "1234567890123456789012345678901234567890")]
    [InlineData(" one # sign ", "one # sign")]
    [InlineData("v1.2 console", "v1.2 console")]
    public void AnAllowedName_IsTrimmedAndKept(string typed, string expected)
    {
        Assert.True(ThemeLibrary.TryCleanName(typed, out var name));
        Assert.Equal(expected, name);
    }

    [Fact]
    public void Save_WhenTheFolderCannotBeMade_AnswersFalseAndReports()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(_library.Folder, "a file where the folder should be");

        Assert.False(_library.Save("a", Burgundy()));

        Assert.Equal("save", Assert.Single(_errors).Operation);
    }

    [Fact]
    public void Save_OntoAFolderOfThatName_AnswersFalseAndReports()
    {
        Directory.CreateDirectory(FileOf("a"));

        Assert.False(_library.Save("a", Burgundy()));

        Assert.Equal("save", Assert.Single(_errors).Operation);
    }

    [Fact]
    public void Load_OfAFileHeldOpenElsewhere_AnswersFalseAndReports()
    {
        Assert.True(_library.Save("a", Burgundy()));
        using var held = new FileStream(FileOf("a"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.False(_library.TryLoad("a", out var settings));

        Assert.Equal("dark-ledger", settings.PresetId);
        Assert.Equal("load", Assert.Single(_errors).Operation);
    }

    [Fact]
    public void Delete_OfAReadOnlyFile_AnswersFalseAndReports()
    {
        Assert.True(_library.Save("a", Burgundy()));
        File.SetAttributes(FileOf("a"), FileAttributes.ReadOnly);

        Assert.False(_library.Delete("a"));

        Assert.Equal("delete", Assert.Single(_errors).Operation);
    }

    [Fact]
    public void EnsureFolder_MakesTheFolder_OrAnswersFalseAndReports()
    {
        Assert.True(_library.EnsureFolder());
        Assert.True(Directory.Exists(_library.Folder));

        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "x");
        var library = new ThemeLibrary(blocked, (op, ex) => _errors.Add((op, ex)));

        Assert.False(library.EnsureFolder());
        Assert.Equal("open", Assert.Single(_errors).Operation);
    }

    [Fact]
    public void WithNobodyToTell_AFailureStillOnlyAnswersFalse()
    {
        Directory.CreateDirectory(_root);
        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "x");

        Assert.False(new ThemeLibrary(blocked).Save("a", Burgundy()));
    }
}
