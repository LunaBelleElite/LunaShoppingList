using LibraryThemeSettings = LunaPluginsLibrary.Theme.ThemeSettings;

namespace LunaShoppingList.Core.Theme;

/// <summary>
/// Holds the palette of one theme and works it out again when the theme changes. The theme panel edits the theme object in
/// place, so the object alone says nothing about whether it changed: the cache keys on the object and its
/// <c>Revision</c>, which also rises when the colour-vision choice changes.
/// </summary>
public sealed class PaletteCache
{
    private LibraryThemeSettings? source;
    private int revision;
    private LslPalette? palette;

    /// <summary>The palette for a theme, as held or worked out again.</summary>
    /// <param name="settings">The live theme object.</param>
    /// <returns>The palette.</returns>
    public LslPalette Get(LibraryThemeSettings settings)
    {
        var current = settings.Revision;
        if (palette is null || !ReferenceEquals(source, settings) || revision != current)
        {
            palette = LslLook.PaletteFor(settings);
            source = settings;
            revision = current;
        }

        return palette;
    }
}
