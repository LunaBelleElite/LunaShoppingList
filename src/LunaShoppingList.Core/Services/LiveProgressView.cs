using System.Globalization;

namespace LunaShoppingList.Core;

/// <summary>
/// What the results window needs around <see cref="LiveProgress"/>: the records a build starts it with, and the words drawn for
/// items, worlds and route lines. No dashes or semicolons in any of it.
/// </summary>
public static class LiveProgressView
{
    /// <summary>
    /// One record per priced item: its planned need, what "Buy only what I lack" subtracted (0 when nothing) and its reading at
    /// build. An item with no reading gets no record, so it shows no progress. A repeated item keeps its first entry.
    /// </summary>
    public static IReadOnlyList<BuildRecord> Records(IEnumerable<(uint ItemId, int Needed)> items, IReadOnlyDictionary<uint, int> held, IReadOnlyDictionary<uint, OwnedReading> atBuild)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(atBuild);
        var seen = new HashSet<uint>();
        var records = new List<BuildRecord>();
        foreach (var (itemId, needed) in items)
        {
            if (!seen.Add(itemId) || !atBuild.TryGetValue(itemId, out var reading))
                continue;
            records.Add(new BuildRecord(itemId, needed, held.GetValueOrDefault(itemId), reading));
        }
        return records;
    }

    /// <summary>
    /// An item's header, e.g. "Cloudsail: have 180 of 300, 120 to go (plan buys 120)". A done item drops the plan part. With no
    /// progress (count not known, or not recorded) it reads "Cloudsail: need 300 (plan buys 300)".
    /// </summary>
    /// <param name="name">Item name.</param>
    /// <param name="onlyWhatILack">"Buy only what I lack" as it was at build.</param>
    /// <param name="progress">What <see cref="LiveProgress.Observe"/> last returned, or null.</param>
    /// <param name="listQuantity">The list's quantity: the planned need plus what was held at build.</param>
    /// <param name="planBuys">Units the current plan buys. Not reduced as things are bought.</param>
    /// <param name="shortBy">Units the plan cannot cover.</param>
    /// <param name="surplus">Units the plan buys beyond the need.</param>
    public static string ItemTitle(string name, bool onlyWhatILack, ItemProgress? progress, int listQuantity, int planBuys, int shortBy, int surplus)
    {
        if (progress is { Done: true })
            return $"{name}: {LiveProgress.Text(onlyWhatILack, progress)}";
        var plan = shortBy > 0
            ? string.Format(CultureInfo.InvariantCulture, "(plan buys {0:N0}, short by {1:N0})", planBuys, shortBy)
            : surplus > 0
                ? string.Format(CultureInfo.InvariantCulture, "(plan buys {0:N0}, surplus {1:N0})", planBuys, surplus)
                : string.Format(CultureInfo.InvariantCulture, "(plan buys {0:N0})", planBuys);
        var count = progress is null
            ? string.Format(CultureInfo.InvariantCulture, "need {0:N0}", listQuantity)
            : LiveProgress.Text(onlyWhatILack, progress);
        return $"{name}: {count} {plan}";
    }

    /// <summary>What follows a world's name in the route, e.g. ", done, 3 items, 12,000 gil".</summary>
    public static string WorldSuffix(bool done, int items, long gil)
        => (done ? ", done, " : ", ") + Plural.Of(items, "item") + ", " + gil.ToString("N0", CultureInfo.InvariantCulture) + " gil";

    /// <summary>
    /// The note under a route line or an offers row: "done", "got 20 of 119" while part bought, or null when nothing has arrived
    /// for it yet or there is no progress.
    /// </summary>
    public static string? LineNote(LineProgress? line, int quantity)
    {
        if (line is null)
            return null;
        if (line.Done)
            return "done";
        return line.Got > 0 ? string.Format(CultureInfo.InvariantCulture, "got {0:N0} of {1:N0}", line.Got, quantity) : null;
    }
}
