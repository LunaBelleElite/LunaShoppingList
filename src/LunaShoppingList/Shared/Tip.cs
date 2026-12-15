// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Gil Tracker (same author, AGPL-3.0).
using Dalamud.Bindings.ImGui;

namespace LunaPluginsLibrary.Ui;

/// <summary>Shows a wrapped tooltip for the control drawn just before the call.</summary>
public static class Tip
{
    private const float WrapEms = 24f;

    /// <summary>Shows the text in a tooltip while the previous item is hovered, even a disabled one.</summary>
    /// <param name="text">The plain-language explanation; nothing is shown for blank text.</param>
    public static void Last(string? text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Show(text);
        }
    }

    /// <summary>Shows the text in a wrapped tooltip now, for a caller that has already checked the hover itself.</summary>
    /// <param name="text">The text; nothing is shown for blank text.</param>
    public static void Show(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        ImGui.BeginTooltip();
        try
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * WrapEms);
            try
            {
                ImGui.TextUnformatted(text);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }
        finally
        {
            ImGui.EndTooltip();
        }
    }
}
