// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>UI scale for fixed pixel column widths.</summary>
public static class ColumnScale
{
    /// <summary>The scale to use: NaN, infinite, zero or negative gives 1.</summary>
    public static float Sanitise(float scale) => float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f ? 1f : scale;

    /// <summary>A planned pixel width times the (sanitised) scale.</summary>
    public static float Scaled(float planned, float scale) => planned * Sanitise(scale);

    /// <summary>True when the sanitised scale moved by more than a hair.</summary>
    public static bool Changed(float last, float next) => Math.Abs(Sanitise(next) - Sanitise(last)) > 0.0001f;

    /// <summary>The column ImGui says the player is resizing (its raw index, -1 for none), or -1 when that is not a column of the table.</summary>
    public static int ResizedIndex(int raw, int columnCount) => raw >= 0 && raw < columnCount ? raw : -1;

    /// <summary>Whether a scale change is applied to a column: a fixed column with a planned width, no explicit pixel width, not dragged.</summary>
    public static bool ShouldReapply(bool fixedWidth, float planned, bool explicitWidth, bool dragged) =>
        fixedWidth && planned > 0f && !explicitWidth && !dragged;
}
