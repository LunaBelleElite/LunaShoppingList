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

    /// <summary>The travel scope the prices were asked for, so a follow-up search for items not found uses the same one.</summary>
    public TravelScopeKind Scope { get; init; } = TravelScopeKind.CrossWorld;

    /// <summary>The owned counts of every ticked item when the build started, for live progress. Empty gives no progress.</summary>
    public IReadOnlyDictionary<uint, OwnedReading> AtBuild { get; init; } = new Dictionary<uint, OwnedReading>();

    /// <summary>What the list's memory ruled out when the prices were asked for.</summary>
    public AvoidSnapshot Avoid { get; init; } = AvoidSnapshot.Empty;

    /// <summary>Nothing subtracted and no age limit.</summary>
    public static readonly BuildContext None = new(new Dictionary<uint, int>(), [], 0);
}

/// <summary>
/// The item counts of a list's first results window, shared by the follow-up windows so they all show the same "got X of Y".
/// The tracker is observed on the UI thread only, and goes on being observed after the first window has closed.
/// </summary>
/// <param name="Tracker">The first build's tracker.</param>
/// <param name="Recorded">The items it records.</param>
/// <param name="OnlyWhatILack">"Buy only what I lack" as it was at that build.</param>
/// <param name="ListQuantities">The list quantity per item as that build had it.</param>
internal sealed record SharedItemProgress(LiveProgress Tracker, IReadOnlyList<uint> Recorded, bool OnlyWhatILack, IReadOnlyDictionary<uint, int> ListQuantities)
{
    /// <summary>
    /// The marks of each follow-up route shown since that build, replaced or closed ones included, so that the first window's
    /// search does not offer those listings again. UI thread only.
    /// </summary>
    public List<MissingStacks> FollowUpMarks { get; } = [];
}

/// <summary>What a follow-up window needs beyond an ordinary build.</summary>
/// <param name="LeaveOut">The listings its search left out; its own next search carries them.</param>
/// <param name="Shared">The first window's item counts.</param>
internal sealed record MissingRound(IReadOnlyList<StackKey> LeaveOut, SharedItemProgress Shared);

/// <summary>The outcome of a search for items not found. <paramref name="Context"/>'s <see cref="BuildContext.AtBuild"/> was read when the search started.</summary>
internal sealed record MissingResult(OfferBook Book, IReadOnlyList<PlanOption> Options, BuildContext Context, MissingRound Round);

/// <summary>What the windows need from whoever owns them: open and close results windows, and tell it when a list window closes.</summary>
internal interface IWindowHost
{
    /// <summary>
    /// Opens the results window for the list <paramref name="key"/> with <paramref name="book"/>, or updates and focuses it if it is already open.
    /// Called on the UI thread.
    /// </summary>
    void ShowResults(string key, string title, OfferBook book, IReadOnlyList<PlanOption> options, BuildContext context);

    /// <summary>
    /// Removes the results window and the window for items not found of <paramref name="key"/>, whichever are open (their old plans
    /// no longer match the list). Safe if none is open. Called on the UI thread.
    /// </summary>
    void HideResults(string key);

    /// <summary>
    /// Opens the window for the items not found of the list <paramref name="key"/>, or updates and focuses it if it is already open.
    /// Called on the UI thread.
    /// </summary>
    void ShowMissing(string key, MissingResult result);

    /// <summary>The "Not there" and "World unreachable" marks remembered per list key, shared by all of a list's windows.</summary>
    AvoidMemory Avoid { get; }

    /// <summary>The list window for <paramref name="key"/> was closed: dispose it and cancel its build. Its results window stays open.</summary>
    void CloseList(string key);
}
