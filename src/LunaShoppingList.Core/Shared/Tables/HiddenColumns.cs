// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>The pure bookkeeping for which columns of a table are hidden.</summary>
public static class HiddenColumns
{
    /// <summary>The hidden flags after asking for one column to be hidden or shown; a NoHide column stays shown. Does not change the input.</summary>
    public static bool[] Apply(IReadOnlyList<bool> current, IReadOnlyList<bool> noHide, int column, bool hidden)
    {
        var result = current.ToArray();
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, result.Length);
        result[column] = hidden && !(column < noHide.Count && noHide[column]);
        return result;
    }

    /// <summary>The hidden flags that ImGui's enabled flags mean: disabled is hidden, except for a NoHide column.</summary>
    public static bool[] FromEnabled(IReadOnlyList<bool> enabled, IReadOnlyList<bool> noHide)
    {
        var result = new bool[enabled.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = !enabled[i] && !(i < noHide.Count && noHide[i]);
        }

        return result;
    }

    /// <summary>True when the two snapshots differ in length or in any column.</summary>
    public static bool Differs(IReadOnlyList<bool> a, IReadOnlyList<bool> b)
    {
        if (a.Count != b.Count)
        {
            return true;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the table should carry the Hideable flag.</summary>
    public static bool WantsHideable(bool flagsAskForIt, bool anyNoHide, bool hasCallback, bool anyHidden) =>
        flagsAskForIt || anyNoHide || hasCallback || anyHidden;

    /// <summary>The index of the first column that is not hidden, or -1 when every column is hidden (or there are none).</summary>
    public static int FirstVisible(IReadOnlyList<bool> hidden)
    {
        for (var i = 0; i < hidden.Count; i++)
        {
            if (!hidden[i])
            {
                return i;
            }
        }

        return -1;
    }
}
