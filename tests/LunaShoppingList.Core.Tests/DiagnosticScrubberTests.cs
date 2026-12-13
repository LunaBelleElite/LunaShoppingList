namespace LunaShoppingList.Core.Tests;

/// <summary>Names, the computer user name, folders and character content ids are replaced wherever they turn up. All names are made up.</summary>
public sealed class DiagnosticScrubberTests
{
    private static DiagnosticScrubber Make(
        IReadOnlyList<string>? characters = null,
        IReadOnlyList<string?>? retainers = null,
        string? user = "Qorin",
        IReadOnlyList<DiagnosticPath>? paths = null) =>
        new(new DiagnosticPrivacy(characters ?? ["Tvi'ra Zhel-Nako", "Oziah Quern"], retainers ?? ["Zimsy", "Vok'boro", "Pell-Quorra"], user, paths ?? []));

    [Theory]
    [InlineData("Tvi'ra Zhel-Nako", "Character 1")]
    [InlineData("TVI\u2019RA ZHEL NAKO", "Character 1")]
    [InlineData("tvira_zhelnako", "Character 1")]
    [InlineData("Tvi%27ra%20Zhel-Nako", "Character 1")]
    [InlineData("Tvi'ra's list", "Character 1 first name's list")]
    [InlineData("Nako was here", "Character 1 last name was here")]
    [InlineData("Oziah Quern and Quern", "Character 2 and Character 2 last name")]
    public void CharacterNames_InAnyWrittenForm_AreReplaced(string written, string expected) => Assert.Equal(expected, Make().Scrub(written));

    [Theory]
    [InlineData("Zimsy", "Retainer 1")]
    [InlineData("zimsys bag", "Retainer 1's bag")]
    [InlineData("Vokboro and Vok`boro", "Retainer 2 and Retainer 2")]
    [InlineData("Pell Quorra, pellquorra, Quorra", "Retainer 3, Retainer 3, Retainer 3")]
    public void RetainerNames_WithApostrophesHyphensAndPossessives_AreReplaced(string written, string expected) => Assert.Equal(expected, Make().Scrub(written));

    [Fact]
    public void ANamelessRetainer_KeepsItsNumber() => Assert.Equal("Retainer 2", Make(retainers: [null, "Zimsy"]).Scrub("Zimsy"));

    // Superseded 2026-12-12 by the ruling that a full character or retainer name is replaced even inside a word. Before:
    // ANameInsideAnotherWord_IsLeftAlone, "Zimsyesque" (a full retainer name) stayed "Zimsyesque". A single part of a name
    // still stays.
    [Fact]
    public void ANamePartInsideAnotherWord_IsLeftAlone_ButAFullNameIsNot()
    {
        Assert.Equal("Quernstone", Make().Scrub("Quernstone"));
        Assert.Equal("Retainer 1esque", Make().Scrub("Zimsyesque"));
    }

    [Fact]
    public void TheUserName_IsReplaced_AloneAndInPaths()
    {
        Assert.Equal("user <user>", Make().Scrub("user qorin"));
        Assert.Equal(@"D:\Users\<user>\x and /home/<user>/y", Make(user: null).Scrub(@"D:\Users\Somebody Else\x and /home/somebody/y"));
    }

    [Fact]
    public void KnownFolders_BecomeTheirLabel_LongestFirst_WithEitherSlash_AndBeforeAFullStop()
    {
        var s = Make(user: null, paths:
        [
            new(@"E:\Games\XIV Launcher", "<xivlauncher>"),
            new(@"E:\Games\XIV Launcher\pluginConfigs\LunaShoppingList", "<config>"),
        ]);
        Assert.Equal(@"<config>\reports and <xivlauncher>/addon", s.Scrub(@"E:\Games\XIV Launcher\pluginConfigs\LunaShoppingList\reports and e:/games/xiv%20launcher/addon"));
        Assert.Equal("saved in <config>. Done", s.Scrub(@"saved in E:\Games\XIV Launcher\pluginConfigs\LunaShoppingList. Done"));
    }

    [Theory]
    [InlineData(@"<c>\owned-18014398512345678.json was kept", @"<c>\owned-<id>.json was kept")]
    [InlineData("owned-4242.json.bad", "owned-<id>.json.bad")]
    [InlineData("content 18014398512345678 loaded", "content <id> loaded")]
    [InlineData("stamp 20261212012345 and 123456 items", "stamp 20261212012345 and 123456 items")]
    public void CharacterContentIds_DoNotSurvive(string written, string expected) => Assert.Equal(expected, Make().Scrub(written));

    [Fact]
    public void ALongGuid_IsCutToItsFirstEight() => Assert.Equal("list abcdef01", Make().Scrub("list abcdef01-2345-4678-9abc-def012345678"));

    [Fact]
    public void NullOrEmptyText_GivesEmpty()
    {
        Assert.Equal(string.Empty, Make().Scrub(null));
        Assert.Equal(string.Empty, Make().Scrub(""));
    }
}
