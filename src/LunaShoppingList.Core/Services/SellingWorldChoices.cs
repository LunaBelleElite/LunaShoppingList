namespace LunaShoppingList.Core;

/// <summary>The worlds offered in the "Selling on" box of the profit line.</summary>
public static class SellingWorldChoices
{
    /// <summary>
    /// The public, named worlds sorted by name (case ignored). When <paramref name="knownDataCenters"/> has entries, worlds that no
    /// Universalis data center lists are dropped (the game's test cloud worlds: Universalis cannot price them), the same rule the
    /// shopping list fetch applies. If that would leave nothing, or no data centers are known, the unfiltered public list is returned,
    /// so the player is never left with an empty box.
    /// </summary>
    public static IReadOnlyList<WorldInfo> Build(IReadOnlyList<WorldInfo> allWorlds, IReadOnlyList<UniversalisDataCenter>? knownDataCenters)
    {
        ArgumentNullException.ThrowIfNull(allWorlds);
        var open = allWorlds
            .Where(w => w.IsPublic && !string.IsNullOrWhiteSpace(w.Name))
            .OrderBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (knownDataCenters is not { Count: > 0 })
            return open;
        var known = knownDataCenters.SelectMany(d => d.WorldIds).ToHashSet();
        var filtered = open.Where(w => known.Contains(w.Id)).ToList();
        return filtered.Count == 0 ? open : filtered;
    }

    /// <summary>The saved world if it is one of <paramref name="choices"/>, otherwise <paramref name="home"/> (which may be null).</summary>
    public static WorldInfo? Resolve(IReadOnlyList<WorldInfo> choices, uint savedWorldId, WorldInfo? home)
    {
        if (savedWorldId != 0)
        {
            var chosen = choices.FirstOrDefault(w => w.Id == savedWorldId);
            if (chosen != null)
                return chosen;
        }
        return home;
    }
}
