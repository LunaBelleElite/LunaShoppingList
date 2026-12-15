using System.Globalization;
using System.Text;

namespace LunaShoppingList.Core;

/// <summary>
/// The window key of a list taken from another plugin. It comes from the list's name, so the same list gets the same
/// window id, and with it the size the player gave it, every time it is opened.
/// </summary>
public static class CraftListKey
{
    /// <summary>The first key for <paramref name="name"/> that <paramref name="isOpen"/> does not report as in use.</summary>
    public static string For(string name, Func<string, bool> isOpen)
    {
        // FNV-1a: string.GetHashCode differs from one run to the next. The name itself stays out of keys and logs.
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(name))
            hash = unchecked((hash ^ b) * 1099511628211UL);

        var stem = "craft-" + hash.ToString("x16", CultureInfo.InvariantCulture) + "-";
        var n = 1;
        while (isOpen(stem + n.ToString(CultureInfo.InvariantCulture)))
            n++;
        return stem + n.ToString(CultureInfo.InvariantCulture);
    }
}
