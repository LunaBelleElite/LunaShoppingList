namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>
/// The colour-vision choice is one static setting that the library's resolver reads, so a test that turns it on runs alone,
/// after all the others, and turns it off again.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ColourVisionCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Colour vision setting";
}
