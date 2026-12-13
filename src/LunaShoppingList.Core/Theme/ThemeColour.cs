namespace LunaShoppingList.Core.Theme;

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
}
