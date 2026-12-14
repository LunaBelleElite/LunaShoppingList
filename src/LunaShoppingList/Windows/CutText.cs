using Dalamud.Bindings.ImGui;
using LunaShoppingList.Core;

namespace LunaShoppingList.Windows;

/// <summary>Item names that may be cut off where they are drawn: hovering one then shows all of it.</summary>
internal static class CutText
{
    /// <summary>
    /// Whether the text, drawn next, will be cut off. Call before drawing it: it reads the cursor and the width left.
    /// The width is measured from the text, because a selectable's own rectangle is as wide as its column.
    /// </summary>
    public static bool IsCutOff(string text) => TextFit.CutOff(
        ImGui.CalcTextSize(text).X, ImGui.GetContentRegionAvail().X, ImGui.GetCursorScreenPos().X,
        ImGui.GetWindowPos().X + ImGui.GetWindowSize().X);

    /// <summary>Draws the text; hovering it shows all of it when it is cut off.</summary>
    public static void Full(string text)
    {
        var cutOff = IsCutOff(text);
        ImGui.TextUnformatted(text);
        if (cutOff && ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }
}
