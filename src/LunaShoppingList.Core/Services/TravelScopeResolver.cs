namespace LunaShoppingList.Core;

/// <summary>Works out which worlds a travel scope covers.</summary>
public static class TravelScopeResolver
{
    /// <summary>
    /// The game's name for the Oceania physical data center group. It is the one name written in code,
    /// because the World sheet has no region field that tells Oceania apart (every world reads Region 1).
    /// </summary>
    public const string OceaniaGroup = "Materia";

    /// <summary>The game's name for the North America data center group Data Center Travel starts from.</summary>
    public const string NorthAmericaGroup = "Aether";

    /// <summary>The game's name for the Europe data center group Data Center Travel starts from.</summary>
    public const string EuropeGroup = "Chaos";

    /// <summary>The game's name for the Japan data center group Data Center Travel starts from.</summary>
    public const string JapanGroup = "Elemental";

    /// <summary>
    /// The one place the Data Center Travel routes live: for each origin group, the destination groups
    /// reachable besides the origin's own region. An origin that is not listed (including a blank one) gets
    /// <see cref="DefaultDestinations"/>, never anything wider.
    /// </summary>
    private static readonly Dictionary<string, string[]> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        [NorthAmericaGroup] = [EuropeGroup, OceaniaGroup],
        [EuropeGroup] = [NorthAmericaGroup, OceaniaGroup],
        [JapanGroup] = [OceaniaGroup],
        [OceaniaGroup] = [],
    };

    private static readonly string[] DefaultDestinations = [OceaniaGroup];

    /// <summary>Resolves the worlds reachable for a scope.</summary>
    /// <remarks>
    /// CrossWorld: every public world in the same region as <paramref name="current"/> (a main-city
    /// aetheryte reaches the whole region). If the current region is null or blank, only worlds in the
    /// current world's own data center are returned (fail safe, never everything).
    /// CrossDataCenter: the same worlds as CrossWorld plus the public worlds of the groups Data Center Travel
    /// reaches from the current world's <c>PhysicalDataCenter</c> (ordinal, ignoring case). Aether (North
    /// America) adds Chaos and Materia; Chaos (Europe) adds Aether and Materia; Elemental (Japan) adds
    /// Materia; Materia (Oceania) adds nothing, because Oceania players can't visit other regions. Any other,
    /// unknown or blank origin gets Materia, never anything wider. Square Enix calls the North America and
    /// Europe route temporary, so it may need removing later. The current world is always included when
    /// it is public or absent from <paramref name="all"/>, and is never duplicated. Worlds are distinct by
    /// Id and ordered by data center, name (ordinal, ignoring case), then Id. Universalis scopes are the
    /// distinct data center names of the result, sorted the same way. The group names written in code are
    /// <see cref="NorthAmericaGroup"/>, <see cref="EuropeGroup"/>, <see cref="JapanGroup"/> and
    /// <see cref="OceaniaGroup"/>, because the game data has no flag for the routes.
    /// </remarks>
    /// <param name="kind">CrossWorld (same region) or CrossDataCenter (same region plus the Data Center Travel routes).</param>
    /// <param name="current">The current world of the player.</param>
    /// <param name="all">Every known world.</param>
    /// <returns>The reachable worlds and the Universalis scopes covering them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> or <paramref name="all"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
    public static TravelScopeResult Resolve(TravelScopeKind kind, WorldInfo current, IReadOnlyList<WorldInfo> all)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(all);

        Func<WorldInfo, bool> sameRegion = string.IsNullOrWhiteSpace(current.Region)
            ? w => Same(w.DataCenter, current.DataCenter)
            : w => Same(w.Region, current.Region);

        Func<WorldInfo, bool> inScope;
        switch (kind)
        {
            case TravelScopeKind.CrossWorld:
                inScope = sameRegion;
                break;
            case TravelScopeKind.CrossDataCenter:
                var destinations = DestinationsFor(current.PhysicalDataCenter);
                inScope = w => sameRegion(w) || destinations.Any(g => Same(w.PhysicalDataCenter, g));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown travel scope.");
        }

        var known = all.Where(w => w is not null).ToList();
        var currentAbsent = known.All(w => w.Id != current.Id);

        var candidates = new List<WorldInfo>();
        if (current.IsPublic || currentAbsent)
        {
            candidates.Add(current);
        }

        candidates.AddRange(known.Where(w => w.IsPublic && inScope(w)));

        var worlds = candidates
            .GroupBy(w => w.Id)
            .Select(g => g.First())
            .OrderBy(w => w.DataCenter, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(w => w.Id)
            .ToList();

        var scopes = worlds
            .Select(w => w.DataCenter)
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new TravelScopeResult(worlds, scopes);
    }

    private static string[] DestinationsFor(string? originGroup) =>
        originGroup is not null && Routes.TryGetValue(originGroup, out var dest) ? dest : DefaultDestinations;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
