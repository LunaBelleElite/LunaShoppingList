using LunaShoppingList.Core;

namespace LunaShoppingList.Windows;

/// <summary>
/// What a build knew beyond the offer book, for the results window: how many units of each item were already held and
/// subtracted (never the house), the items whose whole need was held, the listing age limit in hours (0 = none), and the list's finished items.
/// </summary>
internal sealed record BuildContext(IReadOnlyDictionary<uint, int> Held, IReadOnlyList<Requirement> FullyCovered, int MaxAgeHours)
{
    /// <summary>The finished items the list crafts, for the profit line; empty when the list has none (pasted lists), which hides the line.</summary>
    public IReadOnlyList<Requirement> Finals { get; init; } = [];

    /// <summary>
    /// "Buy only what I lack" as it was when the build started. Recorded because <see cref="Held"/> is empty both when the box was
    /// off and when it was on but nothing was held.
    /// </summary>
    public bool OnlyWhatILack { get; init; }

    /// <summary>The owned counts of every ticked item when the build started, for live progress. Empty gives no progress.</summary>
    public IReadOnlyDictionary<uint, OwnedReading> AtBuild { get; init; } = new Dictionary<uint, OwnedReading>();

    /// <summary>Nothing subtracted and no age limit.</summary>
    public static readonly BuildContext None = new(new Dictionary<uint, int>(), [], 0);
}

/// <summary>What a list window needs from whoever owns the windows: open its results window, and tell it when the list window closes.</summary>
internal interface IWindowHost
{
    /// <summary>
    /// Opens the results window for the list <paramref name="key"/> with <paramref name="book"/>, or updates and focuses it if it is already open.
    /// Called on the UI thread.
    /// </summary>
    void ShowResults(string key, string title, OfferBook book, IReadOnlyList<PlanOption> options, BuildContext context);

    /// <summary>
    /// Removes the results window for <paramref name="key"/> if one is open (its old plan no longer matches the list). Safe if none
    /// is open. Called on the UI thread.
    /// </summary>
    void HideResults(string key);

    /// <summary>The list window for <paramref name="key"/> was closed: dispose it and cancel its build. Its results window stays open.</summary>
    void CloseList(string key);
}
