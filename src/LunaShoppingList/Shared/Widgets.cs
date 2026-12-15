// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Gil Tracker (same author, AGPL-3.0).
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Ui;

/// <summary>Controls more than one plugin draws. Colours are packed 0xAABBGGRR values, usually the theme's accent.</summary>
public static class Widgets
{
    private const int ReasonMaxBytes = 200;

    /// <summary>A button that stands out from the panel behind it: tinted with the accent and outlined in it, and stronger
    /// again under the pointer. It is the last item, so a tooltip can follow the call.</summary>
    /// <param name="label">The label, with its id.</param>
    /// <param name="accent">The accent colour.</param>
    /// <returns>True when clicked.</returns>
    public static bool ActionButton(string label, uint accent)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, ThemeColour.WithAlpha(accent, 0.28f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ThemeColour.WithAlpha(accent, 0.48f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ThemeColour.WithAlpha(accent, 0.68f));
        ImGui.PushStyleColor(ImGuiCol.Border, accent);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, MathF.Max(1f, ImGuiHelpers.GlobalScale));
        try
        {
            return ImGui.Button(label);
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(4);
        }
    }

    /// <summary>A text box for a reason, outlined in the accent while one is still wanted. The box is the last item, so a
    /// tooltip can follow the call.</summary>
    /// <param name="id">The box's id.</param>
    /// <param name="hint">The text inside the empty box.</param>
    /// <param name="reason">What is typed, at most 200 bytes.</param>
    /// <param name="wanted">Whether to outline the box.</param>
    /// <param name="accent">The accent colour.</param>
    public static void ReasonBox(string id, string hint, ref string reason, bool wanted, uint accent)
    {
        if (!wanted)
        {
            ImGui.InputTextWithHint(id, hint, ref reason, ReasonMaxBytes);
            return;
        }

        ImGui.PushStyleColor(ImGuiCol.Border, accent);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, MathF.Max(1f, 1.5f * ImGuiHelpers.GlobalScale));
        try
        {
            ImGui.InputTextWithHint(id, hint, ref reason, ReasonMaxBytes);
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }
    }

    /// <summary>The line under a reason box that is still wanted, in the accent colour.</summary>
    /// <param name="prompt">The line.</param>
    /// <param name="accent">The accent colour.</param>
    public static void ReasonPrompt(string prompt, uint accent)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, accent);
        try
        {
            ImGui.TextUnformatted(prompt);
        }
        finally
        {
            ImGui.PopStyleColor();
        }
    }

    /// <summary>The header of a group of settings, closed until it is clicked, with a tooltip.</summary>
    /// <param name="title">The header's title; it also makes the id, so it must differ between sections.</param>
    /// <param name="tooltip">The tooltip; null or blank for none.</param>
    /// <returns>True when the section is open and its contents are to be drawn.</returns>
    public static bool Section(string title, string? tooltip)
    {
        var open = ImGui.CollapsingHeader(title + "##section");
        Tip.Last(tooltip);
        return open;
    }
}
