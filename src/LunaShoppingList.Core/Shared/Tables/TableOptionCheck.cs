// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Checks for the numbers in a table's options.</summary>
public static class TableOptionCheck
{
    /// <summary>Throws for a negative count of frozen rows or columns.</summary>
    public static void Freeze(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
    }

    /// <summary>Throws for a negative, NaN or infinite outer size.</summary>
    public static void OuterSize(float x, float y)
    {
        if (float.IsNaN(x) || float.IsInfinity(x) || x < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, "The outer size must be 0 or a positive number.");
        }

        if (float.IsNaN(y) || float.IsInfinity(y) || y < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, "The outer size must be 0 or a positive number.");
        }
    }
}
