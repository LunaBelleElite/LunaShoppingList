// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using LunaPluginsLibrary.Windows;

namespace LunaPluginsLibrary.Ui;

/// <summary>Connects a window to the remembered size of its kind.</summary>
public static class WindowSizes
{
    /// <summary>
    /// Call from PreDraw. Makes the remembered size of the kind the window's first-use size, so it applies only to a
    /// window ImGui has no saved size for. With nothing remembered the window is left as it is, so give it its default
    /// Size with SizeCondition FirstUseEver when you make it.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="memory">The memory of the window's kind.</param>
    public static void ApplyKindSize(this Window window, WindowSizeMemory memory)
    {
        if (memory.Remembered is not { } size)
            return;
        // Dalamud multiplies Size by the UI scale, which is why the remembered size is kept without it.
        window.Size = size;
        window.SizeCondition = ImGuiCond.FirstUseEver;
    }

    /// <summary>Call from Draw, before any child window is begun.</summary>
    /// <param name="tracker">The tracker of the window being drawn.</param>
    public static void ObserveCurrentSize(this WindowSizeTracker tracker)
        => tracker.Observe(ImGui.GetWindowSize(), ImGuiHelpers.GlobalScale, ImGui.IsWindowCollapsed(), Environment.TickCount64);
}
