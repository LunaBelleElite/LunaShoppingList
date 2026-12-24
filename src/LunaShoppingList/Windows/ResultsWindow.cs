using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaPluginsLibrary.Tables;
using LunaPluginsLibrary.Ui;
using LunaPluginsLibrary.Windows;
using LunaShoppingList.Adapters;
using LunaShoppingList.Core;
using LunaShoppingList.Windows.Theme;

namespace LunaShoppingList.Windows;

/// <summary>The results of a Build for one list: per item the total needed and a choice of worlds, plus the route and the trade-off between worlds and gil.</summary>
public sealed class ResultsWindow : Window, IDisposable
{
    /// <summary>A listing last reviewed longer ago than this is marked stale.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

    private const string Footnote = "Prices are from Universalis, exclude market tax, and may be out of date. A click on a world name asks Lifestream to go there. Listings are bought whole, so the plan can buy more than you need. Progress counts your bags, crystals, saddlebag and retainers. Saddlebag and retainer counts are from your last visit to each.";
    private const int StackSizesShown = 4;
    private const string SurplusTip = "Listings are bought whole, so you end up with some extra.";
    private const string EstimateTip = "This world has too many listings to solve exactly, so the stacks chosen may not be the cheapest.";
    private const int TopWorlds = 8;
    private const string ReplacesTypedText = "Applies the cheapest plan. Quantities you typed are replaced.";
    private const string OptionReplacesTypedText = "Applies this plan. Quantities you typed are replaced.";
    private readonly LslStyle theme = new();

    private Vector4 Red => LslStyle.ToVector(theme.Palette.Loss);
    private Vector4 Amber => LslStyle.ToVector(theme.Palette.Warning);

    /// <summary>The display numbers of one world's offer, computed once per book.</summary>
    private readonly record struct Row(string Units, string Price, string Cost, bool Partial, bool Stale, int UnitsN, int PriceN, long CostN, DateTimeOffset Reviewed, int CoverUnits);

    // The window's own key (the list key, with "-missing" for the window of items not found) and the list's key.
    private readonly string key;
    private readonly string listKey;
    private readonly ShoppingListService service;
    private readonly IWindowHost host;
    private readonly WindowSizeMemory sizes;
    private readonly WindowSizeTracker sizeTracker;
    private readonly IItemInfo items;
    private readonly OwnedItemsService owned;
    private readonly LifestreamService lifestream;
    private readonly Action<string> onClosed;
    private readonly IWorldData worlds;
    private readonly Configuration config;
    private readonly IUniversalisClient priceClient;
    private readonly Func<uint, bool> isMarketable;

    // The left pane lists items in the order the route visits them (first world first, then down each world's lines), so it reads the
    // same as the route on the right. Items the plan buys nowhere come last, in the book's order. Rebuilt when the route changes, but
    // never while a box is being edited, so an item does not jump away from under the cursor.
    private IReadOnlyList<ItemOffers>? itemOrder;
    private RouteSummary? itemOrderSummary;
    private int itemOrderSignature;
    private readonly Dictionary<uint, string> names = new();
    private readonly Dictionary<uint, bool> openItems = new();
    private readonly HashSet<uint> showAll = new();
    private readonly HashSet<(uint, uint)> pinnedRows = new();
    // The Buy-here box being typed in (item, world) and the number typed so far; applied once when the box is left.
    private (uint, uint)? buyEdit;
    private int buyEditValue;

    // Click-to-sort state, per window only (never saved). Each item's offers table and each world's route table is a library SortableTable
    // made once and kept here, so each sorts on its own and opens unsorted, in natural order. The row lists are cached too, because the
    // table re-sorts whenever it is handed a different list object. A list is rebuilt only when the book arrives or a plan option is
    // applied (offerEpoch is replaced), when the offers shown change, or (route) when the summary changes. A typed quantity does NOT
    // rebuild a list, so a row never jumps away from under the box being edited; the new order shows the next time one of those happens.
    private readonly TableRegistry<uint, SortableTable<OfferTableRow>> offerTables = new();
    private readonly RowListCache<uint, OfferTableRow> offerRowLists = new();
    private object offerEpoch = new();
    private readonly TableRegistry<uint, SortableTable<RouteTableRow>> routeTables = new();
    private readonly RowListCache<uint, RouteTableRow> routeRowLists = new();

    private const int VisibleOptionRows = 8;

    private OfferBook book;
    // The note for the items that are not sold on the market board, built once per book instead of every frame.
    private string notOnMarketText = string.Empty;
    // What the build subtracted for what the player already holds, and the note for the items that needed nothing bought; both per book.
    private BuildContext context = BuildContext.None;
    private string coveredText = string.Empty;
    private readonly Func<uint, string?> dataCenterOf;
    private AllocationState state = null!;
    private RouteSummary? summary;
    private Dictionary<uint, Row[]> rows = new();
    private bool refreshNotice;
    private bool dirty = true;
    private bool closedReported;

    // The profit line. The finished items that can be sold (empty hides the whole line), the selling world, and the prices fetched for it.
    // A fetch runs on a background task that touches none of this: it hands its outcome over under profitGate, tagged with the
    // generation it was started for, and Draw picks it up on the UI thread only while that generation is still current.
    private IReadOnlyList<Requirement> sellableFinals = Array.Empty<Requirement>();
    private readonly object profitGate = new();
    private int fetchGeneration;
    private CancellationTokenSource? fetchCts;
    private (int Generation, IReadOnlyList<ItemListings>? Listings)? pendingFetch;
    private WorldInfo? sellingWorld;
    private IReadOnlyList<ItemListings>? sellingListings;
    private bool fetching;
    private bool fetchFailed;
    private IReadOnlyList<WorldInfo>? sellingChoices;
    // The Universalis data centers, used to drop worlds it cannot price (the game's test cloud worlds) from the selling-world box.
    // Null until the lookup lands (or if it failed): the box then shows every public world. Fetched on a background task that
    // publishes under profitGate, tagged with dcGeneration so a closed window drops a late answer.
    private IReadOnlyList<UniversalisDataCenter>? knownDataCenters;
    private (int Generation, IReadOnlyList<UniversalisDataCenter> Value)? pendingDataCenters;
    private int dcGeneration;
    private bool dcFetching;
    private CancellationTokenSource? dcCts;
    // The last profit result and what it was computed from; recomputed only when one of these changes.
    private ProfitResult? profit;
    private long profitCost;
    private bool profitHq;
    private IReadOnlyList<ItemListings>? profitListings;
    private IReadOnlyList<Requirement>? profitFinals;

    // The trade-off control: the options for the current book, the remembered budget (gil), the slider's value in the active unit,
    // and the option currently applied (null once the user edits a quantity by hand).
    private IReadOnlyList<PlanOption> planOptions = Array.Empty<PlanOption>();
    // requestedBudget is what the user asked for (set only by the slider and by choosing a plan option); budget is what is in effect
    // for the current book, Math.Min(requestedBudget, the book's largest extra). A narrower book lowers budget but never the request,
    // so a later wider book restores it.
    private long requestedBudget;
    private long budget;
    private int sliderValue;
    private bool percentUnit = true;
    private PlanOption? applied;
    private bool planOpen = true;
    // Per window, not saved: false hides the left item list so the route has the whole window.
    private bool showItems = true;
    // The last Lifestream result line, shown once near the Route title. Cleared when a new build replaces the results.
    private string lifestreamNote = string.Empty;
    // Set before the first frame is drawn, so that one frame is bracketed by log lines and no other.
    private bool drawn;
    private readonly IPluginLog log;
    private bool lifestreamAvailable;
    private long? lifestreamCheckedMs; // null until the first check: subtracting from long.MinValue overflows

    // Live progress: one tracker per build (a new build makes a new one). Update() observes every recorded item four times a second,
    // whether or not it is on screen, from the owned snapshot only; Draw reads what the last observation returned. The route's
    // progress is worked out again after each observation and whenever the route itself changes.
    private const long ObserveEveryMs = 250;
    // Shared by every results window, so a failure that repeats on every observation writes one line a minute.
    private static readonly LogThrottle LiveFailures = new(60_000);
    // The item counts, shared between a list's results windows, and the tracker the route ticks come from. In a list's first
    // window the route tracker is the shared one. The window for items not found has its own, so a world there ticks only for
    // things bought on that world; routeRecorded is what it records (empty in the first window).
    private SharedItemProgress shared = null!;
    private LiveProgress routeProgress = null!;
    private IReadOnlyList<uint> routeRecorded = [];
    // Set in the window for items not found.
    private MissingRound? round;

    // The listings marked as not there on this window's route, and the search for what they leave short. The search runs on a
    // background task that touches no window field: it hands its progress text and outcome over under searchGate, tagged with the
    // generation it was started for, and Update() picks the outcome up on the UI thread only while that generation is current.
    // A new set per route shown. A follow-up window's sets are also kept in shared.FollowUpMarks.
    private MissingStacks marks = new();
    // What the list's next search skips, as the host's memory had it at the last refresh, and the count of Clear presses this
    // window's marks have caught up with. UI thread only.
    private AvoidSnapshot avoid = AvoidSnapshot.Empty;
    private int seenClears;
    private readonly Dictionary<uint, string> worldNames = new();
    private readonly object searchGate = new();
    private int searchGeneration;
    private CancellationTokenSource? searchCts;
    private bool searching;
    private string searchStatus = string.Empty;
    private string searchError = string.Empty;
    private string searchNote = string.Empty;
    private (int Generation, MissingResult Result)? pendingSearch;
    // UI thread only: search tasks that had not ended when last looked at.
    private readonly List<Task> searchTasks = [];
    private readonly Dictionary<uint, ItemProgress> itemProgress = new();
    private readonly Dictionary<uint, bool> worldDone = new();
    private readonly Dictionary<(uint World, uint Item), LineProgress> lineProgress = new();
    private RouteSummary? progressSummary;
    private bool progressStale = true;
    private long? lastObserveMs;
    // Items and worlds already logged as done for this build, so each is logged once.
    private readonly HashSet<uint> loggedDoneItems = new();
    private readonly HashSet<uint> loggedDoneWorlds = new();
    private Vector4 DoneColour => LslStyle.ToVector(theme.Palette.Gain);

    /// <summary>
    /// Creates the window. <paramref name="listKey"/> is the list's key (also used for the window id), <paramref name="onClosed"/> is
    /// called with it when the user closes the window. <paramref name="round"/> is set for the window of items not found.
    /// </summary>
    internal ResultsWindow(string listKey, string title, OfferBook book, IReadOnlyList<PlanOption> options, BuildContext context, MissingRound? round, IItemInfo items, OwnedItemsService owned, LifestreamService lifestream, Func<uint, string?> dataCenterOf, IWorldData worlds, Configuration config, ShoppingListService service, IUniversalisClient priceClient, IWindowHost host, Action<string> onClosed, WindowSizeMemory sizes, IPluginLog log)
        : base(title + "###lsl-results-" + listKey + (round == null ? string.Empty : "-missing"))
    {
        this.log = log;
        this.sizes = sizes;
        sizeTracker = new WindowSizeTracker(sizes);
        this.listKey = listKey;
        key = round == null ? listKey : listKey + "-missing";
        this.service = service;
        this.host = host;
        this.items = items;
        this.owned = owned;
        this.lifestream = lifestream;
        this.dataCenterOf = dataCenterOf;
        this.onClosed = onClosed;
        this.worlds = worlds;
        this.config = config;
        this.priceClient = priceClient;
        isMarketable = service.IsMarketable;
        this.book = book;
        Size = new Vector2(900, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        // Escape must not close the window while the user is typing in a quantity box.
        RespectCloseHotkey = false;
        Commit(Compute(book, options, context, round));
        StartFetch();
    }

    /// <summary>
    /// Replaces the offers shown (a new Build for the same list). The user's manual changes are reset and the plan within the
    /// remembered budget is applied again to the new options; a notice says so until they edit a quantity or use the trade-off control.
    /// </summary>
    internal void Update(OfferBook book, IReadOnlyList<PlanOption> options, BuildContext context, MissingRound? round = null)
    {
        // Everything is computed first; if that throws, the previous book, rows and state stay as they were.
        Commit(Compute(book, options, context, round));
        // A search still running was started from the route just replaced.
        CancelSearch();
        refreshNotice = true;
        lifestreamNote = string.Empty;
        StartFetch();
    }

    /// <summary>Everything derived from one book, computed without touching the window's fields.</summary>
    private sealed record Computed(
        OfferBook Book,
        IReadOnlyList<PlanOption> Options,
        PlanOption? Applied,
        AllocationState State,
        Dictionary<uint, Row[]> Rows,
        Dictionary<uint, bool> OpenItems,
        HashSet<uint> Present,
        BuildContext Context,
        SharedItemProgress Shared,
        LiveProgress RouteProgress,
        IReadOnlyList<uint> RouteRecorded,
        MissingRound? Round);

    private Computed Compute(OfferBook b, IReadOnlyList<PlanOption> options, BuildContext context, MissingRound? round)
    {
        SharedItemProgress counts;
        LiveProgress route;
        IReadOnlyList<uint> routeIds = [];
        var needs = b.Items.Select(i => (i.ItemId, i.Needed)).ToList();
        if (round == null)
        {
            // A new tracker per build: pressing Find prices again starts the count over. An item with no reading at build is not recorded.
            var records = LiveProgressView.Records(needs, context.Held, context.AtBuild);
            route = new LiveProgress(context.OnlyWhatILack, records);
            counts = new SharedItemProgress(route, records.Select(r => r.ItemId).ToList(), context.OnlyWhatILack, MissingSearchView.ListQuantities(needs, context.Held));
        }
        else
        {
            // Item counts stay those of the first build. Only the route ticks start over, from readings taken at this search.
            counts = round.Shared;
            var records = MissingSearchView.Records(needs.Select(n => n.ItemId), context.AtBuild);
            route = new LiveProgress(false, records);
            routeIds = records.Select(r => r.ItemId).ToList();
        }
        var s = new AllocationState(b);
        PlanOption? pick = null;
        if (options.Count > 0)
        {
            pick = PlanFrontier.Pick(options, Math.Min(requestedBudget, options.Max(o => o.ExtraGil)));
            s.Apply(pick!.Lines);
        }
        else
        {
            s.Apply(Suggester.Suggest(b, SuggestionMode.Cheapest));
        }
        var (map, open, present) = PrecomputeRows(b);
        return new Computed(b, options, pick, s, map, open, present, context, counts, route, routeIds, round);
    }

    private void Commit(Computed c)
    {
        // Both texts are built into locals first, so a failure in either leaves the previous book and state untouched.
        var newNotOnMarketText = c.Book.NotOnMarket.Count > 0 ? NotOnMarketNote.Text(c.Book.NotOnMarket, Name) : string.Empty;
        var newCoveredText = CoveredNote(c.Context.FullyCovered);
        notOnMarketText = newNotOnMarketText;
        coveredText = newCoveredText;
        context = c.Context;
        sellableFinals = c.Context.Finals.Where(f => f.Quantity > 0 && isMarketable(f.ItemId)).ToList();
        book = c.Book;
        planOptions = c.Options;
        applied = c.Applied;
        state = c.State;
        rows = c.Rows;
        offerEpoch = new object();
        itemOrder = null;
        if (planOptions.Count > 0)
            budget = Math.Min(requestedBudget, planOptions.Max(o => o.ExtraGil));
        sliderValue = Math.Min(BudgetToSlider(budget), SliderMax());
        foreach (var id in openItems.Keys.Where(id => !c.Present.Contains(id)).ToList())
            openItems.Remove(id);
        foreach (var (id, open) in c.OpenItems)
            openItems.TryAdd(id, open);
        showAll.RemoveWhere(id => !c.Present.Contains(id));
        pinnedRows.Clear();
        summary = null;
        dirty = true;
        shared = c.Shared;
        routeProgress = c.RouteProgress;
        routeRecorded = c.RouteRecorded;
        round = c.Round;
        marks = new MissingStacks();
        round?.Shared.FollowUpMarks.Add(marks);
        seenClears = host.Avoid.ClearCount(listKey);
        RefreshAvoid();
        searchNote = string.Empty;
        itemProgress.Clear();
        worldDone.Clear();
        lineProgress.Clear();
        progressSummary = null;
        progressStale = true;
        lastObserveMs = null;
        loggedDoneItems.Clear();
        loggedDoneWorlds.Clear();
        log.Information("Results {Key}: live progress recorded for {Recorded} of {Items} items, buy only what I lack {OnlyWhatILack}",
            key, round == null ? shared.Recorded.Count : routeRecorded.Count, book.Items.Count, shared.OnlyWhatILack);
    }

    private (Dictionary<uint, Row[]> Rows, Dictionary<uint, bool> NewOpen, HashSet<uint> Present) PrecomputeRows(OfferBook b)
    {
        var now = DateTimeOffset.UtcNow;
        var map = new Dictionary<uint, Row[]>();
        var newOpen = new Dictionary<uint, bool>();
        var present = new HashSet<uint>();
        for (var i = 0; i < b.Items.Count; i++)
        {
            var item = b.Items[i];
            present.Add(item.ItemId);
            var arr = new Row[item.Worlds.Count];
            for (var j = 0; j < arr.Length; j++)
            {
                var w = item.Worlds[j];
                var units = w.UnitsForSale;
                // Cost, unit price and age describe the cheapest whole stacks covering the need (what the Cheapest plan would
                // really buy here), not the world's single cheapest listing.
                var cover = w.Cover(item.Needed);
                var lo = cover.MinUnitPrice;
                var hi = cover.MaxUnitPrice;
                var cost = cover.Cost;
                var reviewed = cover.OldestReview;
                var partial = units < item.Needed;
                arr[j] = new Row(
                    units.ToString("N0"),
                    lo == hi || hi == 0 ? lo.ToString("N0") : $"{lo:N0}-{hi:N0}",
                    partial ? $"{cost:N0} (for {units:N0} of {item.Needed:N0})" : cost.ToString("N0"),
                    partial,
                    now - reviewed > StaleAfter,
                    units,
                    lo,
                    cost,
                    reviewed,
                    cover.Units);
            }
            map[item.ItemId] = arr;
            if (!openItems.ContainsKey(item.ItemId))
                newOpen[item.ItemId] = false; // every item starts collapsed; the header still says if the plan is short
        }
        return (map, newOpen, present);
    }

    /// <inheritdoc />
    public override void OnClose()
    {
        if (closedReported)
            return;
        closedReported = true;
        onClosed(listKey);
    }

    /// <summary>Cancels a running price lookup or search and makes any late outcome stale. Safe to call twice.</summary>
    public void Dispose()
    {
        CancelSearch();
        lock (profitGate)
        {
            fetchGeneration++;
            pendingFetch = null;
            try { fetchCts?.Cancel(); } catch (ObjectDisposedException) { }
            fetchCts = null;
            dcGeneration++;
            pendingDataCenters = null;
            try { dcCts?.Cancel(); } catch (ObjectDisposedException) { }
            dcCts = null;
        }
    }

    /// <summary>
    /// The world to sell on: the saved choice if it is one of the worlds the box offers (see <see cref="SellingWorldChoices"/>),
    /// otherwise the home world, otherwise none.
    /// </summary>
    private WorldInfo? ResolveSellingWorld() =>
        SellingWorldChoices.Resolve(CurrentSellingChoices() ?? [], config.SellingWorldId, worlds.HomeWorld);

    private IReadOnlyList<WorldInfo>? CurrentSellingChoices() => sellingChoices ??= BuildSellingChoices();

    /// <summary>
    /// Starts the data-center lookup unless the answer is already known or one is running. UI thread only. The task touches no window
    /// field and no ImGui; a failure leaves the box on the unfiltered list, and the next price fetch or Retry tries again.
    /// </summary>
    private void StartDataCenterFetch()
    {
        int gen;
        CancellationTokenSource source;
        lock (profitGate)
        {
            if (knownDataCenters != null || dcFetching)
                return;
            gen = dcGeneration;
            source = new CancellationTokenSource();
            dcCts = source;
            dcFetching = true;
        }

        var token = source.Token;
        var startedMs = Environment.TickCount64;
        log.Debug("Results {Key}: asking for the data centers", key);
        _ = Task.Run(async () =>
        {
            IReadOnlyList<UniversalisDataCenter>? result = null;
            try
            {
                result = await priceClient.GetDataCentersAsync(token).ConfigureAwait(false);
                log.Debug("Results {Key}: got {Count} data centers in {Ms} ms", key, result?.Count ?? 0, Environment.TickCount64 - startedMs);
            }
            catch (Exception ex)
            {
                // cancelled or failed: the box keeps the unfiltered list
                if (token.IsCancellationRequested)
                    log.Debug("Results {Key}: the data center lookup was cancelled", key);
                else
                    log.Warning(ex, "Results {Key}: the data center lookup failed after {Ms} ms", key, Environment.TickCount64 - startedMs);
            }
            lock (profitGate)
            {
                if (dcGeneration == gen)
                {
                    dcFetching = false;
                    if (result is { Count: > 0 })
                        pendingDataCenters = (gen, result);
                }
            }
            source.Dispose();
        });
    }

    /// <summary>On the UI thread: takes a finished data-center lookup, rebuilds the box's worlds and re-resolves the selling world.</summary>
    private void TakePendingDataCenters()
    {
        IReadOnlyList<UniversalisDataCenter> arrived;
        lock (profitGate)
        {
            if (pendingDataCenters is not { } p || p.Generation != dcGeneration)
                return;
            pendingDataCenters = null;
            arrived = p.Value;
        }
        knownDataCenters = arrived;
        sellingChoices = null;
        // A saved world the filtered box no longer offers falls back to home, which needs its own price lookup.
        if (ResolveSellingWorld()?.Id != sellingWorld?.Id)
            StartFetch();
    }

    /// <summary>
    /// Starts (or restarts) the price lookup for the selling world, cancelling the one before it. UI thread only. The task works on
    /// snapshots (the finals, the world name) and never touches ImGui or window fields; it publishes through profitGate.
    /// No listing-age filter is applied on the selling world: the player wants the real lowest price there, however old.
    /// </summary>
    private void StartFetch()
    {
        StartDataCenterFetch();
        sellingWorld = ResolveSellingWorld();
        sellingListings = null;
        fetchFailed = false;
        int gen;
        CancellationTokenSource source;
        lock (profitGate)
        {
            gen = ++fetchGeneration;
            pendingFetch = null;
            try { fetchCts?.Cancel(); } catch (ObjectDisposedException) { }
            fetchCts = null;
            fetching = false;
            if (sellableFinals.Count == 0 || sellingWorld == null)
                return;
            source = new CancellationTokenSource();
            fetchCts = source;
            fetching = true;
        }

        var finals = sellableFinals;
        var worldName = sellingWorld.Name;
        var token = source.Token;
        var startedMs = Environment.TickCount64;
        log.Debug("Results {Key}: asking for selling prices of {Count} finished items", key, finals.Count);
        _ = Task.Run(async () =>
        {
            (int, IReadOnlyList<ItemListings>?)? outcome;
            try
            {
                outcome = (gen, await SellingPrices.FetchAsync(priceClient, finals, isMarketable, worldName, token).ConfigureAwait(false));
                log.Debug("Results {Key}: got selling prices in {Ms} ms", key, Environment.TickCount64 - startedMs);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                outcome = null; // superseded or closed: nobody is waiting for it
                log.Debug("Results {Key}: the selling price lookup was cancelled", key);
            }
            catch (Exception ex)
            {
                outcome = (gen, null); // the window shows "Couldn't get prices" with a Retry button
                log.Warning(ex, "Results {Key}: the selling price lookup failed after {Ms} ms", key, Environment.TickCount64 - startedMs);
            }
            lock (profitGate)
            {
                if (fetchGeneration == gen && outcome != null)
                    pendingFetch = outcome;
            }
            source.Dispose();
        });
    }

    /// <summary>On the UI thread: takes a finished lookup's outcome if it still belongs to the current generation.</summary>
    private void TakePendingFetch()
    {
        lock (profitGate)
        {
            if (pendingFetch is not { } p || p.Generation != fetchGeneration)
                return;
            pendingFetch = null;
            fetching = false;
            sellingListings = p.Listings;
            fetchFailed = p.Listings == null;
        }
    }

    private string Name(uint itemId)
    {
        if (!names.TryGetValue(itemId, out var n))
            names[itemId] = n = items.GetName(itemId);
        return n;
    }

    private RouteSummary CurrentSummary()
    {
        if (dirty || summary == null)
        {
            summary = state.Summarize(dataCenterOf);
            dirty = false;
        }
        return summary;
    }

    private void ApplyOption(PlanOption option)
    {
        refreshNotice = false;
        applied = option;
        pinnedRows.Clear();
        state.Apply(option.Lines);
        offerEpoch = new object();
        dirty = true;
    }

    private long CheapestTotal => planOptions.Count > 0 ? planOptions[0].Total : 0;

    private int SliderMax()
    {
        if (planOptions.Count == 0)
            return 1;
        if (percentUnit)
            return (int)Math.Clamp(Math.Ceiling(planOptions.Max(o => o.ExtraPercent)), 1, 100000);
        return (int)Math.Clamp(planOptions.Max(o => o.ExtraGil), 1, int.MaxValue);
    }

    private long SliderToBudget(int value)
        => percentUnit ? (long)Math.Floor(CheapestTotal * (double)value / 100.0) : value;

    private int BudgetToSlider(long gil)
    {
        if (!percentUnit)
            return (int)Math.Clamp(gil, 0, int.MaxValue);
        return CheapestTotal <= 0 ? 0 : (int)Math.Clamp(Math.Round(gil * 100.0 / CheapestTotal), 0, 100000);
    }

    private void SetBudgetFromOption(PlanOption option)
    {
        requestedBudget = option.ExtraGil;
        budget = option.ExtraGil;
        sliderValue = Math.Min(BudgetToSlider(budget), SliderMax());
        ApplyOption(option);
    }

    /// <inheritdoc />
    public override void Update()
    {
        // Runs every frame the window is open, collapsed or not, and with the item list hidden. A count only settles when it is
        // seen again after LiveProgress.SettleTime, so every recorded item is observed on this timer, never from Draw.
        TakePendingSearch();
        RefreshAvoid();
        var now = Environment.TickCount64;
        if (lastObserveMs is long last && now - last < ObserveEveryMs)
            return;
        lastObserveMs = now;
        ObserveAll();
        RefreshRouteProgress();
    }

    /// <summary>Observes every recorded item from the owned snapshot (no native reads) and logs each item once when it becomes done.</summary>
    private void ObserveAll()
    {
        uint? world = null;
        try
        {
            world = worlds.CurrentWorld?.Id;
        }
        catch (Exception ex)
        {
            if (LiveFailures.Allow("world", Environment.TickCount64))
                log.Warning(ex, "Results {Key}: reading the current world for live progress failed", key);
        }
        var at = DateTimeOffset.UtcNow;
        // Every item of the first build, whether or not this window lists it, so the shared counts stay right once the first window
        // has closed.
        foreach (var id in shared.Recorded)
        {
            try
            {
                var seen = shared.Tracker.Observe(id, owned.Reading(id), world, at);
                if (seen is null)
                {
                    itemProgress.Remove(id);
                    continue;
                }
                itemProgress[id] = seen;
                if (seen.Done && loggedDoneItems.Add(id))
                    log.Information("Results {Key}: item {ItemId} is done, {Have} of {Total}", key, id, seen.Have, seen.Total);
            }
            catch (Exception ex)
            {
                if (LiveFailures.Allow("observe", Environment.TickCount64))
                    log.Error(ex, "Results {Key}: live progress for item {ItemId} failed", key, id);
            }
        }
        foreach (var id in routeRecorded)
        {
            try
            {
                routeProgress.Observe(id, owned.Reading(id), world, at);
            }
            catch (Exception ex)
            {
                if (LiveFailures.Allow("observe", Environment.TickCount64))
                    log.Error(ex, "Results {Key}: live progress for item {ItemId} failed", key, id);
            }
        }
        progressStale = true;
    }

    /// <summary>
    /// Works out what is done on the route shown, after an observation or when the route changed (a typed quantity, a plan option).
    /// Cheap when neither happened, so Draw calls it too. Logs each world once when it becomes done. Never throws.
    /// </summary>
    private void RefreshRouteProgress()
    {
        try
        {
            var s = CurrentSummary();
            if (!progressStale && ReferenceEquals(s, progressSummary))
                return;
            progressStale = false;
            progressSummary = s;
            worldDone.Clear();
            lineProgress.Clear();
            var route = routeProgress.Route(s, creditedWorldsOnly: round != null);
            if (round != null)
                route = MissingSearchView.WithDoneItems(route, id => itemProgress.GetValueOrDefault(id) is { Done: true });
            foreach (var w in s.Worlds)
            {
                if (!route.TryGetValue(w.WorldId, out var wp))
                    continue;
                var done = wp.Done && w.Lines.Count > 0;
                worldDone[w.WorldId] = done;
                foreach (var line in wp.Lines)
                    lineProgress.TryAdd((w.WorldId, line.ItemId), line);
                if (done && loggedDoneWorlds.Add(w.WorldId))
                    log.Information("Results {Key}: world {World} is done", key, w.WorldName);
            }
        }
        catch (Exception ex)
        {
            if (LiveFailures.Allow("route", Environment.TickCount64))
                log.Error(ex, "Results {Key}: live progress for the route failed", key);
        }
    }

    // The theme is pushed around the whole window, title bar included.
    public override void PreDraw()
    {
        this.ApplyKindSize(sizes);
        theme.Push(config.Theme, log);
    }

    public override void PostDraw() => theme.Pop();

    /// <inheritdoc />
    public override void Draw()
    {
        var first = !drawn;
        drawn = true;
        if (first)
            log.Debug("Drawing results window {Key} for the first time", key);
        sizeTracker.ObserveCurrentSize();
        DrawHeader();
        ImGui.Separator();

        var avail = ImGui.GetContentRegionAvail();
        var height = Math.Max(avail.Y, ImGui.GetTextLineHeightWithSpacing() * 8);
        var leftWidth = Math.Max(avail.X * 0.62f, 200f);

        if (showItems)
        {
            try
            {
                if (ImGui.BeginChild("##items", new Vector2(leftWidth, height), true))
                    DrawItems();
            }
            finally
            {
                ImGui.EndChild();
            }

            ImGui.SameLine();
        }

        try
        {
            if (ImGui.BeginChild("##route", new Vector2(-1, height), true))
                DrawRoute();
        }
        finally
        {
            ImGui.EndChild();
        }
        if (first)
            log.Debug("Drew results window {Key}", key);
    }

    private void DrawHeader()
    {
        DrawSearchRow();

        if (refreshNotice)
            ImGui.TextDisabled($"Prices were refreshed and the plan within +{budget:N0} gil was re-applied. Manual changes were reset.");

        if (planOptions.Count == 0)
            ImGui.TextDisabled("Plan options aren't available for this list.");
        else
            DrawTradeOff();

        var s = CurrentSummary();
        ImGui.TextUnformatted($"Your choices: {Plural.Of(s.WorldCount, "world")} to visit, {s.GrandTotal:N0} gil in total");
        if (s.Unmet.Count > 0)
        {
            ImGui.SameLine();
            ImGui.TextColored(Red, $"{Plural.Of(s.Unmet.Count, "item")} not fully covered");
        }
        // The checkbox wraps to its own line when the totals leave no room for it, instead of clipping at the window edge.
        SameLineIfFits(ImGui.CalcTextSize("Show item list").X + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.Checkbox("Show item list", ref showItems);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Untick to hide the per-item prices and show only the route.");

        DrawProfit(s.GrandTotal);
    }

    private void DrawProfit(long planCost)
    {
        if (sellableFinals.Count == 0)
            return;
        TakePendingDataCenters();
        TakePendingFetch();

        ImGui.TextDisabled("Selling on");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        var preview = sellingWorld == null ? "Pick a world" : WorldLabel(sellingWorld);
        if (ImGui.BeginCombo("##sellingWorld", preview))
        {
            try
            {
                foreach (var w in CurrentSellingChoices() ?? [])
                {
                    if (ImGui.Selectable(WorldLabel(w) + "###sw" + w.Id, sellingWorld?.Id == w.Id) && sellingWorld?.Id != w.Id)
                    {
                        config.SellingWorldId = worlds.HomeWorld?.Id == w.Id ? 0u : w.Id;
                        config.Save();
                        StartFetch();
                    }
                }
            }
            finally
            {
                ImGui.EndCombo();
            }
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("HQ###profitHq", config.ProfitHq) && !config.ProfitHq)
        {
            config.ProfitHq = true;
            config.Save();
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("NQ###profitNq", !config.ProfitHq) && config.ProfitHq)
        {
            config.ProfitHq = false;
            config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Which listings the finished items are priced from. An item that cannot be HQ always uses NQ.");

        if (sellingWorld == null)
        {
            ImGui.TextDisabled("Pick the world you sell on");
            return;
        }
        if (fetching)
        {
            ImGui.TextDisabled($"Looking up prices on {sellingWorld.Name}...");
            return;
        }
        if (fetchFailed || sellingListings == null)
        {
            ImGui.TextColored(Red, $"Couldn't get prices for {sellingWorld.Name}.");
            ImGui.SameLine();
            if (ImGui.Button("Retry###profitRetry"))
                StartFetch();
            return;
        }

        var hq = config.ProfitHq;
        if (profit == null || profitCost != planCost || profitHq != hq
            || !ReferenceEquals(profitListings, sellingListings) || !ReferenceEquals(profitFinals, sellableFinals))
        {
            profit = ProfitCalculator.Compute(sellableFinals, sellingListings, hq, items.CanBeHq, planCost);
            profitCost = planCost;
            profitHq = hq;
            profitListings = sellingListings;
            profitFinals = sellableFinals;
        }

        if (!profit.TotalsAvailable)
        {
            var names = string.Join(", ", profit.Unpriced.Select(Name));
            ImGui.TextWrapped($"No {(hq ? "HQ" : "NQ")} listings on {sellingWorld.Name} for {names}, so there is no profit to show.");
            return;
        }
        ImGui.TextUnformatted($"Sells for {profit.Revenue:N0} gil.");
        ProfitLine("Profit after taxes", profit.ProfitAfterTax!.Value);
        ProfitLine("Profit before selling tax", profit.ProfitBeforeTax!.Value);
    }

    private void ProfitLine(string label, long gil)
    {
        var text = $"{label}: {gil:N0} gil.";
        if (gil < 0)
            ImGui.TextColored(Red, text);
        else
            ImGui.TextUnformatted(text);
    }

    private string WorldLabel(WorldInfo w) => worlds.HomeWorld?.Id == w.Id ? w.Name + " (home)" : w.Name;

    /// <summary>The worlds the box offers (<see cref="SellingWorldChoices.Build"/>), kept once the game has some; an empty list is not kept, so a later frame tries again.</summary>
    private IReadOnlyList<WorldInfo>? BuildSellingChoices()
    {
        var list = SellingWorldChoices.Build(worlds.AllWorlds, knownDataCenters);
        return list.Count == 0 ? null : list;
    }

    /// <summary>Puts the next widget, <paramref name="nextWidth"/> wide, on the same line when it fits in the window, otherwise leaves it to wrap onto a new line.</summary>
    private static void SameLineIfFits(float nextWidth)
    {
        var style = ImGui.GetStyle();
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + nextWidth > right)
            return;
        ImGui.SameLine();
    }

    private void DrawTradeOff()
    {
        var best = PlanFrontier.Pick(planOptions, budget);
        var label = applied != null
            ? $"Plan options: {Plural.Of(applied.WorldCount, "world")}, +{applied.ExtraGil:N0} gil ({applied.Total:N0} total)###planOptions"
            : "Plan options: edited by hand###planOptions";
        ImGui.SetNextItemOpen(planOpen);
        planOpen = ImGui.CollapsingHeader(label);
        if (!planOpen)
            return;

        var style = ImGui.GetStyle();
        var spacing = style.ItemSpacing.X;

        // Row 1: label, slider filling the width, value text, unit switch.
        const string Caption = "Willing to pay extra";
        var valueText = percentUnit ? $"+{sliderValue}% (up to +{budget:N0} gil)" : $"+{budget:N0} gil";
        var valueW = ImGui.CalcTextSize(valueText).X;
        var radioW = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X;
        var unitW = radioW * 2 + ImGui.CalcTextSize("%").X + ImGui.CalcTextSize("gil").X + spacing;
        ImGui.TextDisabled(Caption);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Max(80f, ImGui.GetContentRegionAvail().X - valueW - unitW - spacing * 2));
        var value = sliderValue;
        if (ImGui.SliderInt("##budget", ref value, 0, SliderMax(), "", ImGuiSliderFlags.AlwaysClamp))
        {
            value = Math.Clamp(value, 0, SliderMax());
            sliderValue = value;
            requestedBudget = SliderToBudget(value);
            budget = Math.Min(requestedBudget, planOptions.Max(o => o.ExtraGil));
            var pick = PlanFrontier.Pick(planOptions, budget);
            if (pick != null && !ReferenceEquals(pick, applied))
                ApplyOption(pick);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Moving this applies the best plan within that budget. Quantities you typed are replaced.");
        ImGui.SameLine();
        ImGui.TextUnformatted(valueText);
        ImGui.SameLine();
        if (ImGui.RadioButton("%###unitPercent", percentUnit) && !percentUnit)
        {
            percentUnit = true;
            sliderValue = Math.Min(BudgetToSlider(budget), SliderMax());
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("gil###unitGil", !percentUnit) && percentUnit)
        {
            percentUnit = false;
            sliderValue = Math.Min(BudgetToSlider(budget), SliderMax());
        }

        // Row 2: the readout in a green box.
        if (best != null)
            DrawGreenBox($"Fewest worlds within that: {Plural.Of(best.WorldCount, "world")}, +{best.ExtraGil:N0} gil ({best.Total:N0} total)");

        DrawOptionList();

        if (ImGui.Button("Reset to cheapest###resetCheapest"))
            SetBudgetFromOption(planOptions[0]);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(ReplacesTypedText);
        ImGui.TextDisabled("Your own quantity changes below still override the plan.");
    }

    private void DrawGreenBox(string text)
    {
        const float Pad = 6f;
        var pos = ImGui.GetCursorScreenPos();
        var local = ImGui.GetCursorPos();
        var width = ImGui.GetContentRegionAvail().X;
        var textH = ImGui.CalcTextSize(text, false, width - Pad * 2).Y;
        var size = new Vector2(width, textH + Pad * 2);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(pos, pos + size, ImGui.GetColorU32(theme.Palette.GoodBoxFill), 4f);
        dl.AddRect(pos, pos + size, ImGui.GetColorU32(theme.Palette.GoodBoxBorder), 4f, ImDrawFlags.None, 1f);
        ImGui.SetCursorPos(new Vector2(local.X + Pad, local.Y + Pad));
        ImGui.PushTextWrapPos(local.X + width - Pad);
        try
        {
            ImGui.TextUnformatted(text);
        }
        finally
        {
            ImGui.PopTextWrapPos();
        }
        ImGui.SetCursorPos(local);
        ImGui.Dummy(size);
    }

    private void DrawOptionList()
    {
        var style = ImGui.GetStyle();
        var rowH = ImGui.GetTextLineHeight() + 6f;
        var height = Math.Min(planOptions.Count, VisibleOptionRows) * (rowH + style.ItemSpacing.Y) + style.WindowPadding.Y * 2;
        var maxExtra = planOptions.Max(o => o.ExtraGil);
        const float Pad = 8f;
        var leftW = ImGui.CalcTextSize("000 worlds").X;
        var rightW = ImGui.CalcTextSize("+99,999,999 gil").X;
        var accent = ImGui.GetColorU32(theme.Palette.Accent);
        var selectedBg = ImGui.GetColorU32(ImGuiCol.Header);
        var hoverBg = ImGui.GetColorU32(ImGuiCol.HeaderHovered, 0.5f);
        var textStrong = ImGui.GetColorU32(ImGuiCol.Text);
        var textNormal = ImGui.GetColorU32(ImGuiCol.Text, 0.8f);
        var track = ImGui.GetColorU32(theme.Palette.BarTrack);
        var fill = ImGui.GetColorU32(ImGuiCol.PlotHistogram);
        try
        {
            if (!ImGui.BeginChild("##options", new Vector2(-1, height), true))
                return;
            for (var i = 0; i < planOptions.Count; i++)
            {
                var option = planOptions[i];
                ImGui.PushID(i);
                try
                {
                    var width = ImGui.GetContentRegionAvail().X;
                    var pos = ImGui.GetCursorScreenPos();
                    if (ImGui.InvisibleButton("##row", new Vector2(width, rowH)))
                        SetBudgetFromOption(option);
                    var selected = ReferenceEquals(option, applied);
                    var hovered = ImGui.IsItemHovered();
                    if (hovered)
                        ImGui.SetTooltip(i == 0 ? ReplacesTypedText : OptionReplacesTypedText);
                    var dl = ImGui.GetWindowDrawList();
                    var max = pos + new Vector2(width, rowH);
                    if (selected)
                    {
                        dl.AddRectFilled(pos, max, selectedBg, 3f);
                        dl.AddRect(pos, max, accent, 3f, ImDrawFlags.None, 1f);
                    }
                    else if (hovered)
                    {
                        dl.AddRectFilled(pos, max, hoverBg, 3f);
                    }

                    var textY = pos.Y + (rowH - ImGui.GetTextLineHeight()) * 0.5f;
                    var textColor = selected ? textStrong : textNormal;
                    dl.AddText(new Vector2(pos.X + Pad, textY), textColor, Plural.Of(option.WorldCount, "world"));
                    var rightText = i == 0 ? "cheapest" : $"+{option.ExtraGil:N0} gil";
                    dl.AddText(new Vector2(pos.X + width - Pad - ImGui.CalcTextSize(rightText).X, textY), textColor, rightText);

                    var barX = pos.X + Pad + leftW + Pad;
                    var barW = Math.Max(20f, width - Pad * 4 - leftW - rightW);
                    var barY = pos.Y + rowH * 0.5f - 3f;
                    dl.AddRectFilled(new Vector2(barX, barY), new Vector2(barX + barW, barY + 6f), track, 3f);
                    if (option.ExtraGil > 0 && maxExtra > 0)
                    {
                        var fillW = Math.Max(2f, barW * (float)option.ExtraGil / maxExtra);
                        dl.AddRectFilled(new Vector2(barX, barY), new Vector2(barX + fillW, barY + 6f), fill, 3f);
                    }
                }
                finally
                {
                    ImGui.PopID();
                }
            }
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    /// <summary>The items in route order; see <see cref="itemOrder"/>.</summary>
    private IReadOnlyList<ItemOffers> ItemsInRouteOrder()
    {
        var s = CurrentSummary();
        // The route tables may be sorted by the user; the left pane follows what the right shows. Each sorted route table keeps the rows
        // as it last drew them (Ordered), so the signature of those orders tells when the right side changed. An unsorted table adds nothing.
        var signature = 0;
        foreach (var (_, table) in routeTables.All)
        {
            if (table.Levels.Count > 0)
                signature = HashCode.Combine(signature, table.Levels.ToText(), System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(table.Ordered));
        }
        if (itemOrder != null && ((ReferenceEquals(itemOrderSummary, s) && signature == itemOrderSignature) || ImGui.IsAnyItemActive()))
            return itemOrder;

        var byId = new Dictionary<uint, ItemOffers>();
        foreach (var it in book.Items)
            byId.TryAdd(it.ItemId, it);

        var ordered = new List<ItemOffers>(book.Items.Count);
        var seen = new HashSet<uint>();
        foreach (var w in s.Worlds)
        {
            // Only a sorted table, drawn for this very route, decides the order; otherwise the world's lines go in their natural order.
            IReadOnlyList<RouteTableRow>? shown = routeTables.TryGet(w.WorldId, out var rt) && rt.Levels.Count > 0
                && rt.Ordered.Count == w.Lines.Count && rt.Ordered.Count > 0 && ReferenceEquals(rt.Ordered[0].Summary, s) ? rt.Ordered : null;
            for (var k = 0; k < w.Lines.Count; k++)
            {
                var l = shown == null ? w.Lines[k] : shown[k].Line;
                if (byId.TryGetValue(l.ItemId, out var it) && seen.Add(l.ItemId))
                    ordered.Add(it);
            }
        }
        foreach (var it in book.Items)
            if (seen.Add(it.ItemId))
                ordered.Add(it);

        itemOrder = ordered;
        itemOrderSummary = s;
        itemOrderSignature = signature;
        return ordered;
    }

    private void DrawItems()
    {
        RefreshRouteProgress();
        foreach (var item in ItemsInRouteOrder())
        {
            ImGui.PushID((int)item.ItemId);
            try
            {
                DrawItem(item);
            }
            finally
            {
                ImGui.PopID();
            }
            ImGui.Spacing();
        }

        // Items the player already holds in full were left out of the prices on purpose; one dim line says which.
        if (coveredText.Length > 0)
        {
            ImGui.Separator();
            ImGui.PushTextWrapPos(0f);
            try
            {
                ImGui.TextDisabled(coveredText);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }

        if (book.Skipped.Count > 0)
        {
            ImGui.Separator();
            ImGui.TextUnformatted("Skipped (you unticked these)");
            foreach (var s in book.Skipped)
                ImGui.BulletText($"{Name(s.ItemId)} x{s.Quantity:N0}");
        }

        // Items that cannot be bought on the market board were not priced; they are not "short" and not in any count above.
        if (book.NotOnMarket.Count > 0)
        {
            ImGui.Separator();
            ImGui.PushTextWrapPos(0f);
            try
            {
                ImGui.TextDisabled(notOnMarketText);
            }
            finally
            {
                ImGui.PopTextWrapPos();
            }
        }

        DrawFootnote();
    }

    private const int CoveredNamesShown = 8;

    /// <summary>The one-line note for items fully held, at most <see cref="CoveredNamesShown"/> names then ", +N more"; empty when there are none.</summary>
    private string CoveredNote(IReadOnlyList<Requirement> covered)
    {
        if (covered.Count == 0)
            return string.Empty;
        var shown = string.Join(", ", covered.Take(CoveredNamesShown).Select(r => $"{Name(r.ItemId)} x{r.Quantity:N0}"));
        var more = covered.Count > CoveredNamesShown ? $", +{covered.Count - CoveredNamesShown:N0} more" : string.Empty;
        return $"Already covered by what you hold: {shown}{more}";
    }

    /// <summary>The prices disclaimer. Drawn under the item list, or under the route when the item list is hidden, so it is always on screen once.</summary>
    private static void DrawFootnote()
    {
        ImGui.Separator();
        ImGui.TextWrapped(Footnote);
    }

    private void DrawItem(ItemOffers item)
    {
        var allocated = state.Allocated(item.ItemId);
        var unmet = state.Unmet(item.ItemId);
        // The live count comes from the last observation (Update, every 250 ms), never from a read here. "plan buys" is what
        // the current plan would purchase; it is not reduced as things are bought.
        var listQuantity = shared.ListQuantities.GetValueOrDefault(item.ItemId, item.Needed);
        var live = itemProgress.GetValueOrDefault(item.ItemId);
        var title = LiveProgressView.ItemTitle(Name(item.ItemId), shared.OnlyWhatILack, live, listQuantity, allocated, unmet, state.Surplus(item.ItemId));

        // A done item is drawn dimmed and stays where it is. The ### id keeps the open state while the text changes.
        var done = live is { Done: true };
        ImGui.SetNextItemOpen(openItems.TryGetValue(item.ItemId, out var wasOpen) && wasOpen);
        if (done)
            ImGui.PushStyleColor(ImGuiCol.Text, theme.Palette.TextMuted);
        bool open;
        try
        {
            open = ImGui.CollapsingHeader($"{title}###item{item.ItemId}");
        }
        finally
        {
            if (done)
                ImGui.PopStyleColor();
        }
        openItems[item.ItemId] = open;
        if (!open)
            return;

        // Short in red, surplus dim: listings are bought whole, so a plan can end up with a few extra.
        var missing = state.Unmet(item.ItemId);
        var extra = state.Surplus(item.ItemId);
        if (missing > 0)
            ImGui.TextColored(Red, $"short by {missing:N0}");
        else if (extra > 0)
        {
            ImGui.TextDisabled($"surplus {extra:N0}");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(SurplusTip);
        }

        if (item.Worlds.Count == 0)
        {
            ImGui.TextDisabled(item.DroppedListings > 0 && context.MaxAgeHours > 0
                ? $"No listings newer than {Plural.Of(context.MaxAgeHours, "hour")} ({item.DroppedListings:N0} hidden)"
                : MissingSearchView.NoListingsText(item.ItemId, context.Avoid, round?.LeaveOut));
            return;
        }

        // Listings older than the age limit were left out, so say so rather than silently showing a possibly higher price.
        if (item.DroppedListings > 0 && context.MaxAgeHours > 0)
            ImGui.TextDisabled($"{Plural.Of(item.DroppedListings, "older listing")} hidden");

        var all = showAll.Contains(item.ItemId);
        if (item.Worlds.Count > TopWorlds
            && ImGui.SmallButton(all ? $"Show top {Plural.Of(TopWorlds, "world")}###toggle" : $"Show all {Plural.Of(item.Worlds.Count, "world")}###toggle"))
        {
            if (all)
                showAll.Remove(item.ItemId);
            else
                showAll.Add(item.ItemId);
            all = !all;
        }

        var itemRows = rows[item.ItemId];
        var offerList = OfferRowsFor(item, itemRows, all);
        var table = OfferTableFor(item.ItemId, itemRows);
        // Display order only. Everything below looks the world up by item id and world id, never by displayed position.
        table.Draw(offerList, row => DrawOfferRow(item, itemRows[row.Index], item.Worlds[row.Index]));
    }

    /// <summary>
    /// The rows of an item's offers table, cut by natural position first ("Show top N", plus every world holding a quantity) so
    /// that unsorted shows the natural first N and a sort only orders the rows that are shown. The same list object comes back
    /// until the book or plan changes or the shown positions change, so the table keeps its order between frames.
    /// </summary>
    private IReadOnlyList<OfferTableRow> OfferRowsFor(ItemOffers item, Row[] itemRows, bool all)
    {
        var shown = OfferRowCut.Indices(item.Worlds.Count, TopWorlds, all, i =>
        {
            var key = (item.ItemId, item.Worlds[i].WorldId);
            if (state.GetQuantity(item.ItemId, key.WorldId) > 0)
                pinnedRows.Add(key);
            return pinnedRows.Contains(key);
        });
        return offerRowLists.Get(item.ItemId, offerEpoch, shown, positions => positions.Select(i =>
        {
            var w = item.Worlds[i];
            var r = itemRows[i];
            return new OfferTableRow(i, w.WorldId, w.WorldName, r.UnitsN, r.PriceN, r.CostN, r.Reviewed);
        }).ToList());
    }

    /// <summary>
    /// The item's offers table, made once. The fixed columns are as wide as their header and their widest text, so a price range such
    /// as "15,150-17,000" is never cut off. The table is not resizable and its id carries the widths, so when the data needs other
    /// widths the table is made again (carrying the sort it had) and ImGui starts it at the new widths.
    /// </summary>
    private SortableTable<OfferTableRow> OfferTableFor(uint itemId, Row[] itemRows)
    {
        var units = FitWidth("For sale", itemRows.Select(x => x.Units));
        var price = FitWidth("Unit price", itemRows.Select(x => x.Price));
        var cost = FitWidth("Cost", itemRows.Select(x => x.Cost));
        var age = FitWidth("Age", new[] { "stale" });
        // The Buy column holds an InputInt, so its width follows the font (the box itself fills the cell), not a fixed pixel count.
        var buy = ImGui.GetFontSize() * 9f;
        var widths = $"{(int)units}_{(int)price}_{(int)cost}_{(int)age}_{(int)buy}";
        return offerTables.Get(itemId, widths, previous => new SortableTable<OfferTableRow>($"##offers_{widths}",
            OfferTable.Columns(r => state.GetQuantity(itemId, r.WorldId), units, price, cost, age, buy), null, null,
            new SortableTableOptions<OfferTableRow>
            {
                TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp,
                AllowUnsorted = true,
                MultiLevel = true,
                StartLevels = previous?.Levels,
                RowId = OfferTable.RowId,
                PushHeaderStyle = _ => theme.HeaderRow(),
            }));
    }

    private void DrawOfferRow(ItemOffers item, Row r, WorldOffer w)
    {
        var qty = state.GetQuantity(item.ItemId, w.WorldId);
        ImGui.TableSetColumnIndex(0);
        if (DrawWorldLink(w.WorldName, "go"))
            lifestreamNote = lifestream.GoTo(w.WorldName);
        if (qty > 0)
        {
            DrawStackText(state.StackSizes(item.ItemId, w.WorldId), qty);
            DrawLineNote(lineProgress.GetValueOrDefault((w.WorldId, item.ItemId)), qty);
        }
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.Units);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(r.Price);
        ImGui.TableNextColumn();
        if (r.Partial)
            ImGui.TextColored(Amber, r.Cost);
        else
            ImGui.TextUnformatted(r.Cost);
        if (r.CoverUnits > item.Needed && ImGui.IsItemHovered())
            ImGui.SetTooltip($"Listings are bought whole, so covering your need takes {Plural.Of(r.CoverUnits, "unit")} here.");
        ImGui.TableNextColumn();
        if (r.Stale)
            ImGui.TextColored(Amber, "stale");
        ImGui.TableNextColumn();
        // The box only ever shows a legal total. A typed number is applied on Enter or when the box is left (never per
        // keystroke, so state never holds an illegal amount) and snaps up through SetQuantity; the +/- buttons step
        // through the legal totals. The built-in step buttons are off (step 0) in favour of those.
        var style = ImGui.GetStyle();
        var buttonW = ImGui.CalcTextSize("+").X + style.FramePadding.X * 2;
        ImGui.SetNextItemWidth(Math.Max(ImGui.GetFontSize() * 2f, ImGui.GetContentRegionAvail().X - (buttonW + style.ItemSpacing.X) * 2));
        // The box edits a local copy that is kept across frames while it has focus (ImGui only writes the variable on a
        // frame where the text changed, so a fresh copy each frame would be lost on the frame the box is left).
        var thisBox = (item.ItemId, w.WorldId);
        var typed = buyEdit == thisBox ? buyEditValue : qty;
        ImGui.InputInt("##buy", ref typed, 0, 0);
        var edited = false;
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            // Fires once, on Enter and on click-away. Comparing with the stored quantity stops a repeat apply.
            if (typed != qty)
            {
                state.SetQuantity(item.ItemId, w.WorldId, typed);
                edited = true;
            }
            buyEdit = null;
        }
        else if (ImGui.IsItemActive())
        {
            buyEdit = thisBox;
            buyEditValue = typed;
        }
        else if (buyEdit == thisBox)
        {
            buyEdit = null; // left without an edit
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("-##less"))
            edited |= StepBuy(item.ItemId, w.WorldId, -1);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Step down to the next smaller amount that can be bought whole (0 removes it)");
        ImGui.SameLine();
        if (ImGui.SmallButton("+##more"))
            edited |= StepBuy(item.ItemId, w.WorldId, 1);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Step up to the next larger amount that can be bought whole");
        if (edited)
        {
            pinnedRows.Add((item.ItemId, w.WorldId));
            refreshNotice = false;
            applied = null;
            dirty = true;
        }
    }

    /// <summary>Steps one item's quantity on one world to the next (or previous) legal total; true when the quantity changed.</summary>
    private bool StepBuy(uint itemId, uint worldId, int direction)
    {
        var before = state.GetQuantity(itemId, worldId);
        return state.StepQuantity(itemId, worldId, direction) != before;
    }

    /// <summary>The real purchase for one line, e.g. "buy 2 stacks (20 + 99), 119 units" or "buy 1 stack of 99". Empty when nothing is bought.</summary>
    internal static string StackText(IReadOnlyList<int> sizes, int quantity)
    {
        if (sizes.Count == 0)
            return string.Empty;
        if (sizes.Count == 1)
            return "buy 1 stack of " + sizes[0].ToString("N0", CultureInfo.InvariantCulture);
        var shown = string.Join(" + ", sizes.Take(StackSizesShown).Select(s => s.ToString("N0", CultureInfo.InvariantCulture)));
        var more = sizes.Count > StackSizesShown ? $", +{(sizes.Count - StackSizesShown).ToString("N0", CultureInfo.InvariantCulture)} more" : string.Empty;
        return $"buy {Plural.Of(sizes.Count, "stack")} ({shown}{more}), {Plural.Of(quantity, "unit")}";
    }

    /// <summary>Draws <see cref="StackText"/> dim; its tooltip lists every stack size.</summary>
    private static void DrawStackText(IReadOnlyList<int> sizes, int quantity)
    {
        var text = StackText(sizes, quantity);
        if (text.Length == 0)
            return;
        ImGui.TextDisabled(text);
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            try
            {
                ImGui.PushTextWrapPos(ImGui.GetFontSize() * 30f);
                ImGui.TextUnformatted("Stack sizes: " + string.Join(", ", sizes.Select(s => s.ToString("N0", CultureInfo.InvariantCulture))));
                ImGui.PopTextWrapPos();
            }
            finally
            {
                ImGui.EndTooltip();
            }
        }
    }

    /// <summary>Draws a line's live progress under it: "done" in the theme's gain colour, "got X of Y" dim, nothing before anything arrived.</summary>
    private void DrawLineNote(LineProgress? line, int quantity)
    {
        var note = LiveProgressView.LineNote(line, quantity);
        if (note == null)
            return;
        if (line is { Done: true })
            ImGui.TextColored(DoneColour, note);
        else
            ImGui.TextDisabled(note);
    }

    private static string RoutePriceText(RouteLine l)
        => l.MinUnitPrice == l.MaxUnitPrice ? l.MinUnitPrice.ToString("N0") : $"{l.MinUnitPrice:N0}-{l.MaxUnitPrice:N0}";

    /// <summary>
    /// A fixed column width that fits its header (with room for the sort arrow) and the widest of its texts, plus cell padding.
    /// The table id carries the widths, so a table whose data needs other widths is made again.
    /// </summary>
    private static float FitWidth(string header, IEnumerable<string> texts)
    {
        var widest = ImGui.CalcTextSize(header).X + ImGui.GetFontSize();
        foreach (var t in texts)
            widest = Math.Max(widest, ImGui.CalcTextSize(t).X);
        return widest + ImGui.GetStyle().CellPadding.X * 2;
    }

    /// <summary>
    /// Draws a world name as a link-styled, frameless small button; true when clicked. The click is the only thing that ever asks
    /// Lifestream to travel. <paramref name="idPrefix"/> keeps the id apart between the item tables and the route panel.
    /// </summary>
    private bool DrawWorldLink(string world, string idPrefix)
    {
        var p = theme.Palette;
        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, p.LinkHovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, p.LinkActive);
        ImGui.PushStyleColor(ImGuiCol.Text, p.Link);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0f, 0f));
        bool clicked;
        try
        {
            clicked = ImGui.SmallButton($"{world}##{idPrefix}go");
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(4);
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            // The plugin list is read at most every few seconds, never every frame.
            var now = Environment.TickCount64;
            if (lifestreamCheckedMs is not long checkedAt || now - checkedAt > 5000)
            {
                lifestreamAvailable = lifestream.IsAvailable();
                lifestreamCheckedMs = now;
            }
            ImGui.SetTooltip(lifestreamAvailable
                ? $"Ask Lifestream to take you to {world}"
                : $"Ask Lifestream to take you to {world}\nLifestream must be installed (and loaded) for this to work.");
        }
        return clicked;
    }

    private void DrawRoute()
    {
        var s = CurrentSummary();
        RefreshRouteProgress();
        ImGui.TextUnformatted("Route");
        if (lifestreamNote.Length > 0)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextDisabled(lifestreamNote);
            ImGui.PopTextWrapPos();
        }
        ImGui.Separator();

        // With more than one data center on the route each gets a heading with its subtotal; with one (or no lookup) the list is flat.
        if (s.DataCenters.Count > 1)
        {
            foreach (var group in s.DataCenters)
            {
                var dcName = string.IsNullOrWhiteSpace(group.Name) ? "Other" : group.Name;
                ImGui.Spacing();
                ImGui.TextUnformatted($"{dcName} - {Plural.Of(group.Worlds.Count, "world")} - {group.Subtotal:N0} gil");
                ImGui.Separator();
                foreach (var w in group.Worlds)
                    DrawRouteWorld(s, w);
            }
        }
        else
        {
            foreach (var w in s.Worlds)
                DrawRouteWorld(s, w);
        }

        ImGui.Separator();
        ImGui.TextUnformatted($"Grand total: {s.GrandTotal:N0} gil");
        ImGui.TextUnformatted($"Worlds to visit: {s.WorldCount:N0}");
        if (!showItems)
            DrawFootnote();
    }

    private void DrawRouteWorld(RouteSummary s, WorldRoute w)
    {
        {
            // The arrow and the empty-labelled header toggle the section; the world name is a separate link drawn over the header's row
            // (AllowOverlap lets that later widget take its own clicks), then the plain rest of the old header text.
            var rowX = ImGui.GetCursorPosX();
            var open = ImGui.CollapsingHeader($"##route{w.WorldId}", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.AllowItemOverlap);
            ImGui.SameLine();
            ImGui.SetCursorPosX(rowX + ImGui.GetTreeNodeToLabelSpacing());
            if (DrawWorldLink(w.WorldName, "route"))
                lifestreamNote = lifestream.GoTo(w.WorldName);
            // Right click only, so the link's left click still asks Lifestream to travel.
            DrawWorldMenu(w.WorldId);
            ImGui.SameLine(0, 0);
            // A done world stays where it is, its words dimmed with "done" added.
            var worldIsDone = worldDone.GetValueOrDefault(w.WorldId);
            var suffix = LiveProgressView.WorldSuffix(worldIsDone, w.Lines.Count, w.Total);
            if (worldIsDone)
                ImGui.TextDisabled(suffix);
            else
                ImGui.TextUnformatted(suffix);
            if (!open)
                return;
            // The columns can be dragged by their borders. They start as wide as their longest text, and a resizable table keeps
            // its first widths, so the widths are part of the table id: when the data needs different widths the table starts over.
            var qtyWidth = FitWidth("Qty", w.Lines.Select(l => l.Quantity.ToString("N0")));
            var priceWidth = FitWidth("Price", w.Lines.Select(RoutePriceText));
            var costWidth = FitWidth("Cost", w.Lines.Select(l => l.Cost.ToString("N0")));
            var routeRows = routeRowLists.Get(w.WorldId, s, Enumerable.Range(0, w.Lines.Count).ToArray(),
                positions => positions.Select(p => new RouteTableRow(s, w.WorldId, w.Lines[p])).ToList());
            var routeTable = routeTables.Get(w.WorldId, RouteTable.WidthSignature(qtyWidth, priceWidth, costWidth), previous => new SortableTable<RouteTableRow>(
                RouteTable.TableId(w.WorldId, qtyWidth, priceWidth, costWidth), RouteTable.Columns(Name, qtyWidth, priceWidth, costWidth), null, null,
                new SortableTableOptions<RouteTableRow>
                {
                    TableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchProp,
                    AllowUnsorted = true,
                    MultiLevel = true,
                    StartLevels = previous?.Levels,
                    RowId = RouteTable.RowId,
                    PushHeaderStyle = _ => theme.HeaderRow(),
                }));
            routeTable.Draw(routeRows, row => DrawRouteRow(w, row.Line));
        }
    }

    private void DrawRouteRow(WorldRoute w, RouteLine l)
    {
        ImGui.TableSetColumnIndex(0);
        var itemName = Name(l.ItemId);
        var line = lineProgress.GetValueOrDefault((w.WorldId, l.ItemId));
        var lineDone = line is { Done: true };
        // Clicking the name copies it, so it can be pasted into the market board search. A done line's name is dimmed.
        if (lineDone)
            ImGui.PushStyleColor(ImGuiCol.Text, theme.Palette.TextMuted);
        // Measured before drawing: it reads where the name is about to start.
        var nameCutOff = CutText.IsCutOff(itemName);
        bool copy;
        try
        {
            copy = ImGui.Selectable($"{itemName}##copy{w.WorldId}_{l.ItemId}");
        }
        finally
        {
            if (lineDone)
                ImGui.PopStyleColor();
        }
        if (copy)
            ImGui.SetClipboardText(itemName);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(TextFit.CopyTip(itemName, nameCutOff));
        DrawNotThereMenu(w.WorldId, l);
        DrawStackText(l.StackSizes, l.Quantity);
        if (l.Approximate)
        {
            if (l.StackSizes.Count > 0)
                ImGui.SameLine();
            ImGui.TextDisabled("(estimate)");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(EstimateTip);
        }
        DrawLineNote(line, l.Quantity);
        DrawMarkNote(w.WorldId, l);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(l.Quantity.ToString("N0"));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(RoutePriceText(l));
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(l.Cost.ToString("N0"));
    }

    // ---- Items not found ----

    /// <summary>Search tasks of this window that have not ended yet. UI thread only.</summary>
    internal Task[] RunningSearches => searchTasks.Where(t => !t.IsCompleted).ToArray();

    /// <summary>The search button at the top, the number marked beside it, and the search's progress, failure or "nothing short" line.</summary>
    private void DrawSearchRow()
    {
        bool busy;
        string status, error;
        lock (searchGate)
        {
            busy = searching;
            status = searchStatus;
            error = searchError;
        }

        var marked = marks.MarkedCount;
        var unreachable = CurrentSummary().Worlds.Count(w => avoid.Worlds.ContainsKey(w.WorldId));
        var anyMark = marked > 0 || unreachable > 0;
        var clicked = false;
        ImGui.BeginDisabled(!anyMark || busy);
        try
        {
            clicked = ImGui.Button("Find new places for marked items###findMissing");
        }
        finally
        {
            ImGui.EndDisabled();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Right-click an item name in the route to mark it as not there, or a world name to mark it unreachable.");
        if (anyMark)
        {
            ImGui.SameLine();
            ImGui.TextColored(Amber, MissingSearchView.MarkedText(marked, unreachable));
        }

        DrawSkipRow();

        if (busy)
            ImGui.TextDisabled(status);
        if (searchNote.Length > 0)
            ImGui.TextDisabled(searchNote);
        if (error.Length > 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, theme.Palette.Loss);
            try
            {
                ImGui.TextWrapped(error);
            }
            finally
            {
                ImGui.PopStyleColor();
            }
        }

        if (clicked)
            StartSearch();
    }

    /// <summary>While anything is remembered for the list: what searches are skipping, with a button that forgets it all.</summary>
    private void DrawSkipRow()
    {
        if (MissingSearchView.SkipText(avoid, DateTimeOffset.UtcNow, WorldName, Name) is not { } text)
            return;
        var clear = ImGui.SmallButton("Clear##skips");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Forget these, and the marks in this list's results windows. Press Find prices to see them again.");
        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Text, theme.Palette.TextMuted);
        ImGui.PushTextWrapPos(0f);
        try
        {
            ImGui.TextUnformatted(text);
        }
        finally
        {
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }
        if (!clear)
            return;
        host.Avoid.Clear(listKey);
        // Follow-up routes already replaced or closed still hold marks the first window's search would carry.
        foreach (var earlier in shared.FollowUpMarks)
            earlier.Clear();
        RefreshAvoid();
        log.Information("Results {Key}: remembered marks cleared", key);
    }

    /// <summary>
    /// Takes the list's memory as it is now and drops this window's marks that it no longer holds (run out, forgotten in another
    /// window, or cleared), so the notes, ticks, count and search agree with it.
    /// </summary>
    private void RefreshAvoid()
    {
        var clears = host.Avoid.ClearCount(listKey);
        if (clears != seenClears)
        {
            seenClears = clears;
            marks.Clear();
            searchNote = string.Empty;
        }
        avoid = host.Avoid.Snapshot(listKey, DateTimeOffset.UtcNow);
        marks.DropForgotten(avoid);
    }

    private string WorldName(uint worldId)
    {
        if (worldNames.TryGetValue(worldId, out var name))
            return name;
        name = worlds.AllWorlds.FirstOrDefault(w => w.Id == worldId)?.Name;
        if (name == null)
            return "World " + worldId.ToString(CultureInfo.InvariantCulture);
        return worldNames[worldId] = name;
    }

    /// <summary>The right-click menu of a world name in the route.</summary>
    private void DrawWorldMenu(uint worldId)
    {
        if (!ImGui.BeginPopupContextItem($"##worldMenu{worldId}"))
            return;
        try
        {
            DrawUnreachableEntry(worldId);
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    /// <summary>The "World unreachable" menu entry. Its tick is the list's memory, so every window of the list agrees.</summary>
    private void DrawUnreachableEntry(uint worldId)
    {
        var set = avoid.Worlds.ContainsKey(worldId);
        if (!ImGui.MenuItem("World unreachable", string.Empty, set))
            return;
        if (set)
            host.Avoid.ForgetWorld(listKey, worldId);
        else
            host.Avoid.MarkWorld(listKey, worldId, DateTimeOffset.UtcNow);
        searchNote = string.Empty;
        RefreshAvoid();
        log.Information(set
            ? "Results {Key}: world {WorldId} no longer marked unreachable"
            : "Results {Key}: world {WorldId} marked unreachable", key, worldId);
    }

    /// <summary>The right-click menu of a route line's item name: the whole line, and each stack when there are several. A tick takes the mark back.</summary>
    private void DrawNotThereMenu(uint worldId, RouteLine line)
    {
        if (!ImGui.BeginPopupContextItem($"##notThere{worldId}_{line.ItemId}"))
            return;
        try
        {
            var all = line.Stacks.Count > 0 && marks.MarkedOnLine(worldId, line) == line.Stacks.Count;
            if (ImGui.MenuItem("Not there", string.Empty, all))
            {
                if (all)
                    marks.UnmarkLine(worldId, line);
                else
                    marks.MarkLine(worldId, line);
                MarksChanged(worldId, line.ItemId, !all);
            }
            DrawUnreachableEntry(worldId);
            if (line.Stacks.Count < 2)
                return;
            ImGui.Separator();
            // One entry per distinct listing: identical stacks cannot be told apart, so they are counted on one entry.
            foreach (var listing in marks.ListingsOnLine(worldId, line))
            {
                var label = MissingSearchView.StackLabel(line.Stacks[listing.Index], listing.Marked, listing.Count);
                if (ImGui.MenuItem($"{label}###stack{listing.Index}", string.Empty, listing.Marked == listing.Count))
                    MarksChanged(worldId, line.ItemId, marks.Toggle(worldId, line, listing.Index));
            }
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    private void MarksChanged(uint worldId, uint itemId, bool marked)
    {
        searchNote = string.Empty;
        host.Avoid.Record(listKey, marks, itemId, worldId, marked, DateTimeOffset.UtcNow);
        RefreshAvoid();
        log.Information(marked
            ? "Results {Key}: item {ItemId} on world {WorldId} marked not there, {Count} stacks marked in all"
            : "Results {Key}: item {ItemId} on world {WorldId} mark taken back, {Count} stacks marked in all", key, itemId, worldId, marks.MarkedCount);
    }

    private void DrawMarkNote(uint worldId, RouteLine line)
    {
        if (avoid.Worlds.ContainsKey(worldId) && !LineDone(worldId, line.ItemId))
        {
            ImGui.TextColored(Amber, MissingSearchView.UnreachableNote);
            return;
        }
        var note = MissingSearchView.MarkNote(marks.MarkedOnLine(worldId, line), line.Stacks.Count);
        if (note != null)
            ImGui.TextColored(Amber, note);
    }

    private bool LineDone(uint worldId, uint itemId) => lineProgress.GetValueOrDefault((worldId, itemId)) is { Done: true };

    /// <summary>
    /// Starts the price search for what the marks leave short, with the travel scope and listing age limit of the search behind this
    /// window. UI thread only. The task works on snapshots and publishes through searchGate.
    /// </summary>
    private void StartSearch()
    {
        lock (searchGate)
        {
            if (searching)
                return;
            searchError = string.Empty;
        }
        searchNote = string.Empty;

        RefreshAvoid();
        RefreshRouteProgress();
        var skips = avoid;

        MissingSearch search;
        BuildContext searchContext;
        try
        {
            // A follow-up window carries what its own search left out. The first window carries what was marked in the follow-ups.
            var carried = round?.LeaveOut ?? shared.FollowUpMarks.SelectMany(m => m.Marked).ToList();
            search = marks.BuildSearch(CurrentSummary(), carried, skips.Worlds.Keys.ToList(), LineDone);
            if (search.Requirements.Count == 0)
            {
                searchNote = "Nothing is short, so there is nothing to search for.";
                log.Information("Results {Key}: nothing is short with {Count} stacks marked, no search made", key, marks.MarkedCount);
                return;
            }

            // Read here on the UI thread from the published snapshot: the new window's route ticks count from this moment.
            var atSearch = new Dictionary<uint, OwnedReading>();
            foreach (var r in search.Requirements)
                atSearch[r.ItemId] = owned.Reading(r.ItemId);
            searchContext = new BuildContext(BuildContext.None.Held, BuildContext.None.FullyCovered, context.MaxAgeHours)
            {
                Scope = context.Scope,
                OnlyWhatILack = shared.OnlyWhatILack,
                AtBuild = atSearch,
                Avoid = skips,
            };
        }
        catch (Exception ex)
        {
            log.Error(ex, "Results {Key}: starting the search for missing items failed", key);
            lock (searchGate)
                searchError = "Could not start the search: " + ex.Message;
            return;
        }

        int gen;
        var source = new CancellationTokenSource();
        var token = source.Token;
        lock (searchGate)
        {
            gen = ++searchGeneration;
            pendingSearch = null;
            searching = true;
            searchStatus = "Looking for the missing items...";
            searchCts = source;
        }

        // Snapshots only from here: the task reads no window field.
        var priceService = service;
        var pluginLog = log;
        var windowKey = key;
        var requirements = search.Requirements;
        var leaveOut = search.LeaveOut;
        var nextRound = new MissingRound(leaveOut, shared);
        var maxAgeHours = searchContext.MaxAgeHours;
        var filter = new ListingFilter(maxAgeHours > 0 ? TimeSpan.FromHours(maxAgeHours) : null, DateTimeOffset.UtcNow);
        var report = new SearchProgress(this, gen);
        var startedMs = Environment.TickCount64;
        log.Information("Results {Key}: search for missing items starting: {Count} items, {LeftOut} listings left out, {Worlds} unreachable worlds and {Pairs} items on a world skipped, scope {Scope}",
            key, requirements.Count, leaveOut.Count, skips.Worlds.Count, skips.Items.Count, searchContext.Scope);

        searchTasks.RemoveAll(t => t.IsCompleted);
        searchTasks.Add(Task.Run(async () =>
        {
            try
            {
                var found = await priceService.BuildOfferBookAsync(requirements, searchContext.Scope, new ExclusionState(), report, token, filter, leaveOut, skips).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                IReadOnlyList<PlanOption> options;
                try
                {
                    report.Report("Working out the cheapest plans...");
                    options = PlanFrontier.BuildDetailed(found, PlanFrontier.DefaultWorkBudget, PlanFrontier.DefaultExactWorkBudget, token).Options;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    pluginLog.Warning(ex, "Results {Key}: computing the plan options failed", windowKey);
                    options = Array.Empty<PlanOption>();
                }
                token.ThrowIfCancellationRequested();
                pluginLog.Information("Results {Key}: search for missing items finished: {Count} items in {Ms} ms", windowKey, found.Items.Count, Environment.TickCount64 - startedMs);
                report.Finish(() => pendingSearch = (gen, new MissingResult(found, options, searchContext, nextRound)));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                pluginLog.Information("Results {Key}: search for missing items cancelled after {Ms} ms", windowKey, Environment.TickCount64 - startedMs);
            }
            catch (Exception ex)
            {
                pluginLog.Error(ex, "Results {Key}: search for missing items failed after {Ms} ms", windowKey, Environment.TickCount64 - startedMs);
                report.Finish(() =>
                {
                    searching = false;
                    searchError = ex is TaskCanceledException { InnerException: TimeoutException }
                        ? "Could not find prices: a request timed out. Try again."
                        : "Could not find prices: " + ex.Message;
                });
            }
            finally
            {
                source.Dispose();
            }
        }));
    }

    /// <summary>Cancels a running search and makes sure its outcome is never shown. Safe when none runs.</summary>
    private void CancelSearch()
    {
        lock (searchGate)
        {
            searchGeneration++;
            pendingSearch = null;
            searching = false;
            searchStatus = string.Empty;
            searchError = string.Empty;
            try { searchCts?.Cancel(); } catch (ObjectDisposedException) { }
            searchCts = null;
        }
    }

    /// <summary>On the UI thread: hands a finished search to the host exactly once, if it still belongs to the current generation.</summary>
    private void TakePendingSearch()
    {
        MissingResult result;
        lock (searchGate)
        {
            if (pendingSearch is not { } p || p.Generation != searchGeneration)
                return;
            pendingSearch = null;
            searching = false;
            result = p.Result;
        }

        try
        {
            host.ShowMissing(listKey, result);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Results {Key}: opening the window for items not found failed", key);
            lock (searchGate)
                searchError = "Could not open the new route: " + ex.Message;
        }
    }

    /// <summary>What a search task may touch: its progress text and outcome, under the gate and only while its generation is current.</summary>
    private sealed class SearchProgress(ResultsWindow owner, int gen) : IProgress<string>
    {
        public void Report(string value) => Finish(() => owner.searchStatus = value);

        public void Finish(Action publish)
        {
            lock (owner.searchGate)
            {
                if (owner.searchGeneration == gen && owner.searching)
                    publish();
            }
        }
    }
}
