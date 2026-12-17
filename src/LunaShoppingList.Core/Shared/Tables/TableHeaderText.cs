// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Header text that does not fit its cell.</summary>
public static class TableHeaderText
{
    /// <summary>The width ImGui keeps beside a sortable header for its sort arrow; 0 for a column that cannot sort, which gets no arrow room.</summary>
    public static float SortArrowWidth(float fontSize, float framePaddingX, bool notSortable = false) =>
        notSortable ? 0f : MathF.Floor(fontSize * 0.65f + framePaddingX);

    /// <summary>True when the title plus the arrow room does not fit the cell, or runs past the visible edge.</summary>
    public static bool IsCut(float titleWidth, float arrowWidth, float available, float itemRight, float visibleRight) =>
        titleWidth + arrowWidth > available + 0.5f || itemRight > visibleRight;

    /// <summary>The header's hover text: the full title first when it is cut; null when there is nothing to show.</summary>
    public static string? Tooltip(string title, string? tooltip, bool cut) =>
        cut ? (tooltip is null ? title : title + "\n" + tooltip) : tooltip;
}
