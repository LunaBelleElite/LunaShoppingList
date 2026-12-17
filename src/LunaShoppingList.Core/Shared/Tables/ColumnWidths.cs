// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Pixel widths a plugin asks for at run time.</summary>
public static class ColumnWidths
{
    /// <summary>Throws unless the width is a finite number of 0 or more.</summary>
    public static void Check(float pixels)
    {
        if (float.IsNaN(pixels) || float.IsInfinity(pixels) || pixels < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(pixels), pixels, "The width must be 0 or a positive number.");
        }
    }

    /// <summary>The width to apply: the request, but a fixed column is never narrower than the width the plugin planned.</summary>
    public static float Effective(float planned, bool fixedWidth, float requested) =>
        fixedWidth ? Math.Max(planned, requested) : requested;
}
