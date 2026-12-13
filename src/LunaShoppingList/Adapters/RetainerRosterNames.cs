using FFXIVClientStructs.FFXIV.Client.Game;

namespace LunaShoppingList.Adapters;

/// <summary>
/// The names in the game's retainer list, copied into strings. Call on the framework or draw thread. Used only to feed the
/// support log's name replacement and the known-names file. The list is filled once the game has loaded the retainers
/// (normally after a summoning bell was used this session). Never throws. Compile-checked only.
/// </summary>
internal static class RetainerRosterNames
{
    public static IReadOnlyList<string> Read()
    {
        try
        {
            unsafe
            {
                var manager = RetainerManager.Instance();
                if (manager is null)
                    return Array.Empty<string>();
                var names = new List<string>();
                foreach (ref var retainer in manager->Retainers)
                {
                    if (retainer.RetainerId != 0 && !string.IsNullOrWhiteSpace(retainer.NameString))
                        names.Add(retainer.NameString);
                }
                return names;
            }
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }
}
