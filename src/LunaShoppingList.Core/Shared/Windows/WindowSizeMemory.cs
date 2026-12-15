// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
using System.Numerics;
using LunaPluginsLibrary.Theme;

namespace LunaPluginsLibrary.Windows;

/// <summary>
/// The size last given to any window of one kind, such as list windows or result windows, and when to save it. A
/// window never seen before opens at it. Sizes are before the UI scale. Make one for each kind.
/// </summary>
/// <param name="setting">Where the size is kept. The plugin owns it and saves it.</param>
public sealed class WindowSizeMemory(WindowSizeSetting setting)
{
    private const long SettleMs = 1000;
    private const float Smallest = 50f;
    private const float Largest = 10000f;

    private readonly PendingSave pending = new();
    private long changedAt;

    /// <summary>The remembered size, or null when there is none or what the settings file holds is not usable.</summary>
    public Vector2? Remembered
    {
        get
        {
            var size = new Vector2(setting.Width, setting.Height);
            return IsUsable(size) ? size : null;
        }
    }

    /// <summary>Saves a new size once it has stopped changing for a second. Call every frame. What the save throws is passed on.</summary>
    /// <param name="nowMs">A millisecond clock, the same one the trackers are given: <see cref="Environment.TickCount64"/> for a
    /// tracker used through the ImGui adapter.</param>
    /// <param name="save">Saves the plugin's settings.</param>
    public void SaveIfSettled(long nowMs, Action save)
    {
        if (nowMs - changedAt >= SettleMs)
            pending.SaveIfDue(nowMs, save);
    }

    /// <summary>Saves a new size at once, for unload. What the save throws is passed on.</summary>
    /// <param name="save">Saves the plugin's settings.</param>
    public void Flush(Action save) => pending.SaveNow(save);

    // NaN fails both comparisons, so it is rejected too.
    internal static bool IsUsable(Vector2 size)
        => size.X >= Smallest && size.X <= Largest && size.Y >= Smallest && size.Y <= Largest;

    internal void Resized(Vector2 size, long nowMs)
    {
        (setting.Width, setting.Height) = (size.X, size.Y);
        changedAt = nowMs;
        pending.Mark();
    }
}
