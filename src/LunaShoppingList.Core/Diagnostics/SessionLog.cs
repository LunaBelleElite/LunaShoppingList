namespace LunaShoppingList.Core;

/// <summary>The fixed messages and small helpers the plugin's log lines share. Pure.</summary>
public static class SessionLog
{
    /// <summary>The first line a session writes.</summary>
    public const string Started = "LSL session started";

    /// <summary>The last line of a session that unloaded with every step succeeding; its absence means it did not.</summary>
    public const string ClosedCleanly = "LSL session closed cleanly";

    /// <summary>The last four digits of an id, enough to tell retainers or houses apart without writing the id itself.</summary>
    public static string ShortId(ulong id) => (id % 10_000).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>One other plugin's state: "loaded 1.0", "installed 1.0, not loaded" or "not installed". A loaded copy wins over an unloaded one.</summary>
    public static string PluginState(string internalName, IEnumerable<(string InternalName, string Version, bool IsLoaded)> installed)
    {
        (string Version, bool IsLoaded)? found = null;
        foreach (var p in installed)
        {
            if (!string.Equals(p.InternalName, internalName, StringComparison.Ordinal))
                continue;
            if (p.IsLoaded)
                return "loaded " + p.Version;
            found = (p.Version, false);
        }
        return found is { } f ? "installed " + f.Version + ", not loaded" : "not installed";
    }
}
