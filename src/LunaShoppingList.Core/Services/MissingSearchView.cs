using System.Globalization;

namespace LunaShoppingList.Core;

/// <summary>
/// What the results windows need around <see cref="MissingStacks"/>: the words for the marks, and what live progress needs in the
/// window showing the follow-up search. No dashes or semicolons in any of the words.
/// </summary>
public static class MissingSearchView
{
    /// <summary>The note under a route line: "not there", "1 of 2 stacks not there", or null when nothing is marked.</summary>
    public static string? MarkNote(int marked, int stacks)
    {
        if (marked <= 0)
            return null;
        return marked >= stacks ? "not there" : string.Format(CultureInfo.InvariantCulture, "{0:N0} of {1:N0} stacks not there", marked, stacks);
    }

    /// <summary>
    /// The menu entry for one listing of a line, e.g. "Stack of 20 HQ at 1,500 gil each". When the line has several identical
    /// ones it ends with how many are marked, e.g. ", 1 of 2".
    /// </summary>
    public static string StackLabel(PriceStep step, int marked = 0, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(step);
        var label = string.Format(CultureInfo.InvariantCulture, "Stack of {0:N0}{1} at {2:N0} gil each", step.Quantity, step.Hq ? " HQ" : string.Empty, step.UnitPrice);
        return count > 1 ? string.Format(CultureInfo.InvariantCulture, "{0}, {1:N0} of {2:N0}", label, marked, count) : label;
    }

    /// <summary>The text beside the search button.</summary>
    public static string MarkedText(int marked) => string.Format(CultureInfo.InvariantCulture, "{0:N0} marked", marked);

    /// <summary>
    /// The records of the follow-up window's own route tracker: one per item with a reading taken when its search started. Nothing
    /// is held and the need is never reached, so only what arrives on a world ticks anything there.
    /// </summary>
    public static IReadOnlyList<BuildRecord> Records(IEnumerable<uint> itemIds, IReadOnlyDictionary<uint, OwnedReading> atSearch)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        ArgumentNullException.ThrowIfNull(atSearch);
        var records = new List<BuildRecord>();
        foreach (var id in itemIds.Distinct())
            if (atSearch.TryGetValue(id, out var reading))
                records.Add(new BuildRecord(id, int.MaxValue, 0, reading));
        return records;
    }

    /// <summary>
    /// The first build's list quantity per item (planned need plus what was held), which the follow-up windows keep showing in
    /// place of the missing amount. A repeated item keeps its first entry.
    /// </summary>
    public static IReadOnlyDictionary<uint, int> ListQuantities(IEnumerable<(uint ItemId, int Needed)> items, IReadOnlyDictionary<uint, int> held)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(held);
        var quantities = new Dictionary<uint, int>();
        foreach (var (itemId, needed) in items)
            quantities.TryAdd(itemId, (int)Math.Min((long)needed + held.GetValueOrDefault(itemId), int.MaxValue));
        return quantities;
    }

    /// <summary><paramref name="route"/> with every line of a done item ticked, and each world done when all its lines are.</summary>
    public static IReadOnlyDictionary<uint, WorldProgress> WithDoneItems(IReadOnlyDictionary<uint, WorldProgress> route, Func<uint, bool> itemDone)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(itemDone);
        return route.ToDictionary(pair => pair.Key, pair =>
        {
            var lines = pair.Value.Lines
                .Select(l => itemDone(l.ItemId) ? l with { Done = true, StacksDone = l.StacksDone.Select(_ => true).ToArray() } : l)
                .ToList();
            return new WorldProgress(pair.Value.WorldId, lines.All(l => l.Done), lines);
        });
    }
}
