// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>
/// An edit waiting to be saved. It stays waiting until a save succeeds; after a failed one the next try is held back,
/// so a save that keeps failing is not run every frame.
/// </summary>
public sealed class PendingSave
{
    private const long RetryMs = 5000;

    private bool dirty;
    private long retryAt;

    /// <summary>Records an edit.</summary>
    public void Mark()
    {
        dirty = true;
        retryAt = 0;
    }

    /// <summary>Saves a waiting edit, unless a try failed less than five seconds ago. What the save throws is passed on.</summary>
    /// <param name="nowMs">A millisecond clock.</param>
    /// <param name="save">The save.</param>
    public void SaveIfDue(long nowMs, Action save)
    {
        if (!dirty || nowMs < retryAt)
            return;
        retryAt = nowMs + RetryMs;
        SaveNow(save);
    }

    /// <summary>Saves a waiting edit at once. What the save throws is passed on.</summary>
    /// <param name="save">The save.</param>
    public void SaveNow(Action save)
    {
        if (!dirty)
            return;
        save();
        dirty = false;
    }
}
