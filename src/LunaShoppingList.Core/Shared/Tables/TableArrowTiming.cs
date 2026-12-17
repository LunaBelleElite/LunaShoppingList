// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>When the header arrow may be moved to a sort set from code.</summary>
public static class TableArrowTiming
{
    /// <summary>
    /// True when the pending arrow move may be applied now. Not while a hide or show is still waiting to reach ImGui (the column is
    /// still disabled there and ImGui would drop the sort), and not while the primary column is hidden. A move that waits keeps
    /// its pending flag and is applied on a later frame.
    /// </summary>
    public static bool CanApply(bool pending, bool hiddenChangePending, bool primaryHidden) =>
        pending && !hiddenChangePending && !primaryHidden;
}
