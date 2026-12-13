namespace LunaShoppingList.Core;

/// <summary>
/// What a market-board listing is recognised by. Not the review time, which changes whenever the listing is seen again. Two
/// identical listings have equal keys, so they are counted rather than told apart.
/// </summary>
public readonly record struct StackKey(uint ItemId, uint WorldId, int UnitPrice, int Quantity, bool Hq);

/// <summary>One distinct listing on a route line, for one menu entry.</summary>
/// <param name="Index">Position in <see cref="RouteLine.Stacks"/> of the first stack of it.</param>
/// <param name="Count">How many of the line's stacks are this listing.</param>
/// <param name="Marked">How many of those are marked, never more than <paramref name="Count"/>.</param>
public readonly record struct LineListing(int Index, int Count, int Marked);

/// <summary>A follow-up search for what was not there.</summary>
/// <param name="Requirements">What still has to be bought, ordered by item id; empty when nothing is short.</param>
/// <param name="LeaveOut">Listings not to offer again, one entry per listing (identical listings appear once each).</param>
public sealed record MissingSearch(IReadOnlyList<Requirement> Requirements, IReadOnlyList<StackKey> LeaveOut);
