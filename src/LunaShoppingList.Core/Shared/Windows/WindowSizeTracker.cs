// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using System.Numerics;

namespace LunaPluginsLibrary.Windows;

/// <summary>Notices when one window is resized and tells its kind's memory. Make one for each window id.</summary>
/// <param name="memory">The memory of the window's kind.</param>
public sealed class WindowSizeTracker(WindowSizeMemory memory)
{
    private Vector2? previousPixels;

    /// <summary>
    /// Call with the window's size on each drawn frame. The first frame is the size to compare with; after that a size
    /// differing from this window's previous one is a resize. A collapsed window's size is its title bar, so it is
    /// skipped, and so is a size that is not a number or is out of range.
    /// </summary>
    /// <param name="pixels">The window's size on screen.</param>
    /// <param name="uiScale">The UI scale.</param>
    /// <param name="collapsed">Whether the window is collapsed.</param>
    /// <param name="nowMs">A millisecond clock.</param>
    public void Observe(Vector2 pixels, float uiScale, bool collapsed, long nowMs)
    {
        var size = pixels / uiScale;
        if (collapsed || !WindowSizeMemory.IsUsable(size))
            return;
        if (previousPixels is { } previous && previous != pixels)
            memory.Resized(size, nowMs);
        previousPixels = pixels;
    }
}
