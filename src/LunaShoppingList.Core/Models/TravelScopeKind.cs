namespace LunaShoppingList.Core;

/// <summary>How far the user is willing to travel to shop.</summary>
public enum TravelScopeKind
{
    /// <summary>Worlds reachable from a main-city aetheryte: the same region as the current world.</summary>
    CrossWorld,

    /// <summary>The same region as CrossWorld plus the regions Data Center Travel reaches from the current one: North America and Europe reach each other and Oceania, Japan reaches Oceania, Oceania reaches none. See <see cref="TravelScopeResolver"/>.</summary>
    CrossDataCenter,
}
