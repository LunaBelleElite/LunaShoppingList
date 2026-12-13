namespace LunaShoppingList.Core.Theme;

/// <summary>
/// Chooses which surface the window body and the cards are drawn on, so the theme's body text is always readable
/// on the body. Pure and colour-only: colours are packed uint in 0xAABBGGRR order.
/// </summary>
public static class ThemeSurfaces
{
    /// <summary>The minimum contrast ratio body text needs against the surface it is drawn on.</summary>
    public const double MinTextContrast = 4.5;

    /// <summary>
    /// The colour of the window body: the page colour when the theme's text can be read on it, otherwise the panel.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed body colour.</returns>
    public static uint BodyColour(LslTheme theme) =>
        Contrast(theme.Text, theme.Page) >= MinTextContrast ? theme.Page : theme.Panel;

    /// <summary>
    /// The colour of cards drawn on the body: the panel normally, the alternate panel when the panel is already the
    /// body, so cards stay visible against it.
    /// </summary>
    /// <param name="theme">The theme.</param>
    /// <returns>The packed card colour.</returns>
    public static uint CardColour(LslTheme theme) =>
        BodyColour(theme) == theme.Page ? theme.Panel : theme.PanelAlt;

    /// <summary>The WCAG contrast ratio between two colours.</summary>
    /// <param name="a">The first packed colour.</param>
    /// <param name="b">The second packed colour.</param>
    /// <returns>The ratio, from 1 to 21.</returns>
    public static double Contrast(uint a, uint b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(uint abgr) =>
        (0.2126 * Channel(abgr & 0xFF)) + (0.7152 * Channel((abgr >> 8) & 0xFF)) + (0.0722 * Channel((abgr >> 16) & 0xFF));

    private static double Channel(uint c)
    {
        var s = c / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
