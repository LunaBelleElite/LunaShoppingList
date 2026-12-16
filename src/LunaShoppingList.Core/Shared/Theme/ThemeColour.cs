// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Gil Tracker (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>Helpers for packed 0xAABBGGRR colours.</summary>
public static class ThemeColour
{
    /// <summary>Packs an opaque colour.</summary>
    /// <param name="r">Red.</param>
    /// <param name="g">Green.</param>
    /// <param name="b">Blue.</param>
    /// <returns>The colour with alpha 255.</returns>
    public static uint FromRgb(byte r, byte g, byte b) => 0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r;

    /// <summary>Formats a colour as "#rrggbb" (alpha is not written).</summary>
    /// <param name="colour">The packed colour.</param>
    /// <returns>The hex text.</returns>
    public static string ToHex(uint colour) =>
        "#" + (colour & 0xFF).ToString("x2") + ((colour >> 8) & 0xFF).ToString("x2") + ((colour >> 16) & 0xFF).ToString("x2");

    /// <summary>Reads "#rrggbb" or "rrggbb" (either case).</summary>
    /// <param name="text">The text.</param>
    /// <param name="colour">The opaque colour when parsed.</param>
    /// <returns>True when the text is a six-digit hex colour.</returns>
    public static bool TryParseHex(string? text, out uint colour)
    {
        colour = 0;
        if (text is null)
        {
            return false;
        }

        var s = text.StartsWith('#') ? text.AsSpan(1) : text.AsSpan();
        if (s.Length != 6)
        {
            return false;
        }

        uint v = 0;
        foreach (var ch in s)
        {
            if (!Uri.IsHexDigit(ch))
            {
                return false;
            }

            v = (v << 4) | (uint)Convert.ToInt32(ch.ToString(), 16);
        }

        colour = FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>The WCAG relative luminance of a colour. Alpha is ignored.</summary>
    /// <param name="colour">The packed colour.</param>
    /// <returns>From 0 (black) to 1 (white).</returns>
    public static double Luminance(uint colour) =>
        (0.2126 * Linear(colour & 0xFF)) + (0.7152 * Linear((colour >> 8) & 0xFF)) + (0.0722 * Linear((colour >> 16) & 0xFF));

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

    /// <summary>The smallest contrast a label needs against its fill to be comfortable to read.</summary>
    public const double ReadableContrast = 4.5;

    /// <summary>The colour to draw a label in on a fill: the theme's own text colour when it reads on the fill, otherwise
    /// the theme's Page colour when that reads, otherwise whichever of the two and black and white reads best. Alpha is ignored, so pass the fill as it shows.</summary>
    /// <param name="fill">The packed fill behind the label.</param>
    /// <param name="theme">The theme whose Text and Page colours are used.</param>
    /// <returns>The packed label colour.</returns>
    public static uint LabelOn(uint fill, ThemeColours theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return LabelOn(fill, theme[ThemeSlot.Text], theme[ThemeSlot.Page]);
    }

    /// <summary>The colour to draw a label in on a fill: <paramref name="text"/> when it reads on the fill, otherwise
    /// <paramref name="page"/> when that reads, otherwise whichever of page, black and white reads best (the earlier wins a tie).
    /// "Reads" means a contrast of at least <see cref="ReadableContrast"/>.</summary>
    /// <param name="fill">The packed fill behind the label.</param>
    /// <param name="text">The usual label colour.</param>
    /// <param name="page">The theme's page colour, tried before black and white.</param>
    /// <returns>The packed label colour.</returns>
    public static uint LabelOn(uint fill, uint text, uint page)
    {
        if (Contrast(text, fill) >= ReadableContrast)
        {
            return text;
        }

        var best = page;
        var bestContrast = Contrast(page, fill);
        if (bestContrast >= ReadableContrast)
        {
            return page;
        }

        foreach (var candidate in new[] { FromRgb(0, 0, 0), FromRgb(255, 255, 255) })
        {
            var contrast = Contrast(candidate, fill);
            if (contrast > bestContrast)
            {
                best = candidate;
                bestContrast = contrast;
            }
        }

        return best;
    }

    /// <summary>A colour part of the way from one colour to another, channel by channel.</summary>
    /// <param name="from">The colour at share 0.</param>
    /// <param name="to">The colour at share 1.</param>
    /// <param name="share">How far to go, from 0 to 1.</param>
    /// <returns>The opaque mix.</returns>
    public static uint Blend(uint from, uint to, double share)
    {
        byte Mix(int shift)
        {
            var a = (int)((from >> shift) & 0xFF);
            var b = (int)((to >> shift) & 0xFF);
            return (byte)Math.Round(a + ((b - a) * share), MidpointRounding.AwayFromZero);
        }

        return FromRgb(Mix(0), Mix(8), Mix(16));
    }

    /// <summary>A colour with each channel multiplied by a factor.</summary>
    /// <param name="colour">The packed colour.</param>
    /// <param name="factor">The factor, from 0 to 1.</param>
    /// <returns>The opaque result.</returns>
    public static uint Scale(uint colour, double factor)
    {
        byte Part(int shift) => (byte)Math.Round(((colour >> shift) & 0xFF) * factor, MidpointRounding.AwayFromZero);
        return FromRgb(Part(0), Part(8), Part(16));
    }

    /// <summary>A colour with its alpha multiplied by a factor, such as to make a tint of it.</summary>
    /// <param name="colour">The packed colour.</param>
    /// <param name="factor">The factor; below 0 counts as 0 and above 1 as 1.</param>
    /// <returns>The same colour with the scaled alpha.</returns>
    public static uint WithAlpha(uint colour, float factor)
    {
        var alpha = (uint)MathF.Round((colour >> 24) * Math.Clamp(factor, 0f, 1f));
        return (colour & 0x00FFFFFF) | (alpha << 24);
    }

    private static double Linear(uint channel)
    {
        var s = channel / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
