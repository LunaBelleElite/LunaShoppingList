namespace LunaShoppingList.Core.Tests;

/// <summary>The local file of names already seen, and its format.</summary>
public sealed class KnownNamesTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "lsl-names-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
    }

    [Fact]
    public void Add_KeepsEachNameOnce_IgnoringCase_AndSaysWhetherAnythingWasNew()
    {
        var (book, changed) = KnownNamesBook.Add(KnownNamesBook.Empty, ["Oziah Quern", " ", null, "OZIAH QUERN"], ["Zimsy"]);
        Assert.True(changed);
        Assert.Equal(["Oziah Quern"], book.Characters);
        Assert.Equal(["Zimsy"], book.Retainers);
        Assert.False(KnownNamesBook.Add(book, ["oziah quern"], ["ZIMSY"]).Changed);
    }

    [Fact]
    public void Add_PastTheCap_DropsTheOldest()
    {
        var names = Enumerable.Range(0, KnownNamesBook.MaxPerKind + 2).Select(i => "name" + i).ToArray();
        var book = KnownNamesBook.Add(KnownNamesBook.Empty, [], names).Book;
        Assert.Equal(KnownNamesBook.MaxPerKind, book.Retainers.Count);
        Assert.Equal("name2", book.Retainers[0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("[1]")]
    public void Parse_OfADamagedFile_GivesNoNames(string? text) => Assert.Empty(KnownNamesBook.Parse(text).Retainers);

    [Fact]
    public void TheFile_RemembersNamesForTheNextSession()
    {
        Assert.Null(new KnownNamesFile(dir).Add(["Oziah Quern"], ["Zimsy"]));
        var again = new KnownNamesFile(dir).Read();
        Assert.Equal(["Oziah Quern"], again.Characters);
        Assert.Equal(["Zimsy"], again.Retainers);
        Assert.True(File.Exists(Path.Combine(dir, "known-names.json")));
    }

    [Fact]
    public void AFileThatCannotBeWritten_SaysSoOnce_AndStillKnowsTheName()
    {
        Directory.CreateDirectory(Path.Combine(dir, "known-names.json"));
        var file = new KnownNamesFile(dir);
        Assert.NotNull(file.Add([], ["Zimsy"]));
        Assert.Null(file.Add([], ["Pell"]));
        Assert.Contains("Zimsy", file.Read().Retainers);
    }
}
