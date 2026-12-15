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
