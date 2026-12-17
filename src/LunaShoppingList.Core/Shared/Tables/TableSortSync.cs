// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>What a dirty sort spec means to the table.</summary>
public enum SortSpecVerdict
{
    /// <summary>Nothing to do: not a user change.</summary>
    Ignore,

    /// <summary>Take the choice without telling the plugin (the first report only repeats the start).</summary>
    Adopt,

    /// <summary>The player clicked a header: take the choice and tell the plugin.</summary>
    Click,
}

/// <summary>Decides whether a sort spec that ImGui reported was the player's click or the table's own doing.</summary>
public static class TableSortSync
{
    /// <summary>Judges one dirty spec.</summary>
    public static SortSpecVerdict Judge(bool ours, bool firstReport, TableSortChoice reported, TableSortChoice current) 
    {
        if (ours || reported == current)
        {
            return SortSpecVerdict.Ignore;
        }

        return firstReport ? SortSpecVerdict.Adopt : SortSpecVerdict.Click;
    }

    /// <summary>Judges the full set of specs ImGui reported as levels (empty is a legal report when the table can be unsorted).</summary>
    public static SortSpecVerdict JudgeLevels(bool ours, bool firstReport, TableSortLevels reported, TableSortLevels current) =>
        ours || reported.Equals(current)
            ? SortSpecVerdict.Ignore
            : firstReport ? SortSpecVerdict.Adopt : SortSpecVerdict.Click;
}
