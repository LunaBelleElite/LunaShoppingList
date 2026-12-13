using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using LunaShoppingList.Adapters;
using LunaShoppingList.Core;

namespace LunaShoppingList.Windows;

/// <summary>
/// Owns the window system and the per-list windows. Window callbacks run inside the window system's draw,
/// so adding and removing windows is queued and applied by <see cref="ProcessPending"/> before the next draw.
/// </summary>
internal sealed class WindowManager : IWindowHost, IDisposable
{
    private const string ResultsTitleSuffix = " - where to buy";

    private readonly Configuration config;
    private readonly IArtisanListSource artisan;
    private readonly IItemInfo items;
    private readonly IRecipeLookup recipes;
    private readonly IRecipeData recipeData;
    private readonly IWorldData worlds;
    private readonly ShoppingListService service;
    // A second Universalis client with no cache, so choosing the selling world again always fetches fresh prices.
    private readonly IUniversalisClient sellingPrices;
    private readonly MaterialsCalculator calc;
    private readonly OwnedItemsService owned;
    private readonly LifestreamService lifestream;
    private readonly IItemSources sources;
    private readonly IDropSources drops;
    private readonly IPluginLog log;

    private readonly Dictionary<string, ListWindow> listWindows = new();
    private readonly Dictionary<string, ResultsWindow> resultsWindows = new();
    private readonly Queue<Action> pending = new();

    // Closed list windows whose cancelled build had not ended yet. Unload waits for them too, and disposing
    // them again once the build has ended releases their cancellation source.
    private readonly List<ListWindow> closingWindows = new();
    private int pasteCounter;

    public WindowManager(WindowSystem windowSystem, Configuration config, IArtisanListSource artisan, IItemInfo items,
        IRecipeLookup recipes, IRecipeData recipeData, IWorldData worlds, ShoppingListService service, IUniversalisClient sellingPrices, MaterialsCalculator calc, OwnedItemsService owned, LifestreamService lifestream, IItemSources sources, IDropSources drops, IPluginLog log)
    {
        WindowSystem = windowSystem;
        this.config = config;
        this.artisan = artisan;
        this.items = items;
        this.recipes = recipes;
        this.recipeData = recipeData;
        this.worlds = worlds;
        this.service = service;
        this.sellingPrices = sellingPrices;
        this.calc = calc;
        this.owned = owned;
        this.lifestream = lifestream;
        this.sources = sources;
        this.drops = drops;
        this.log = log;
    }

    public WindowSystem WindowSystem { get; }

    /// <summary>Opens the window for an Artisan list, or brings it to the front if it is already open.</summary>
    public void OpenArtisanList(int id, string name)
    {
        var key = "artisan-" + id;
        if (listWindows.TryGetValue(key, out var existing))
        {
            log.Information("List window {Key} is already open; bringing it to the front", key);
            existing.IsOpen = true;
            existing.BringToFront();
            return;
        }
        AddList(key, name, id, null, null);
    }

    /// <summary>Opens the window for a saved custom list, or brings it to the front if it is already open.</summary>
    public void OpenCustomList(string id)
    {
        var list = config.FindCustomList(id);
        if (list == null) return;
        var key = CustomKey(id);
        if (listWindows.TryGetValue(key, out var existing))
        {
            log.Information("List window {Key} is already open; bringing it to the front", key);
            existing.IsOpen = true;
            existing.BringToFront();
            return;
        }
        AddList(key, list.Name, null, null, id);
    }

    /// <summary>Closes the list window and the results window of a custom list; a running build is cancelled. Safe if neither is open.</summary>
    public void CloseCustomList(string id)
    {
        var key = CustomKey(id);
        CloseList(key);
        OnResultsClosed(key);
    }

    /// <summary>Raised by <see cref="RefreshCustomList"/> with the list id, so the list browser can drop what it worked out from the old list.</summary>
    public event Action<string>? CustomListChanged;

    /// <summary>Makes an open window for a custom list read the saved list again, and raises <see cref="CustomListChanged"/>. Safe if the window is not open.</summary>
    public void RefreshCustomList(string id)
    {
        if (listWindows.TryGetValue(CustomKey(id), out var window))
            window.ReloadCustomList();
        CustomListChanged?.Invoke(id);
    }

    /// <summary>
    /// Gives an open list window and results window of a custom list the list's saved name. Only the titles change:
    /// rows and a running build are left alone. Safe if neither is open.
    /// </summary>
    public void RenameCustomList(string id)
    {
        var key = CustomKey(id);
        if (listWindows.TryGetValue(key, out var window))
            window.RenameCustomList();
        if (resultsWindows.TryGetValue(key, out var results) && config.FindCustomList(id) is { } list)
            results.WindowName = list.Name + ResultsTitleSuffix + "###lsl-results-" + key;
    }

    private static string CustomKey(string id) => "custom-" + id;

    /// <summary>Opens a window for pasted ingredients; each call makes a new window.</summary>
    public void OpenPasted(IReadOnlyList<Requirement> requirements)
    {
        var n = ++pasteCounter;
        AddList("paste-" + n, $"Pasted ingredients ({n})", null, requirements, null);
    }

    /// <summary>
    /// Opens a window for ingredients worked out from another plugin's list, titled with that list's name. Each call makes a new window.
    /// <paramref name="finals"/> are the list's goals that have a recipe, kept for the profit line.
    /// The ingredients are already raw materials, so the 'Untick crafted items when a list opens' setting does not apply to it.
    /// </summary>
    public void OpenFromCraftList(string name, IReadOnlyList<Requirement> requirements, IReadOnlyList<Requirement> finals)
    {
        var n = ++pasteCounter;
        AddList("paste-" + n, string.IsNullOrWhiteSpace(name) ? $"Allagan Tools list ({n})" : name, null, requirements, null, finals);
    }

    private void AddList(string key, string title, int? artisanListId, IReadOnlyList<Requirement>? requirements, string? customListId, IReadOnlyList<Requirement>? finals = null)
    {
        var source = artisanListId != null ? "Artisan" : customListId != null ? "My shopping lists" : finals != null ? "Allagan Tools" : "pasted text";
        var startedMs = Environment.TickCount64;
        log.Information("Opening list window {Key} from {Source}", key, source);
        var session = new ShoppingSession(calc, items);
        var window = new ListWindow(key, title, artisanListId, requirements, customListId, finals, config, session, artisan, items, recipes, recipeData, worlds, service, owned, sources, drops, this, log);
        listWindows[key] = window;
        window.IsOpen = true;
        pending.Enqueue(() => WindowSystem.AddWindow(window));
        log.Information("Opened list window {Key} from {Source}: {Count} ingredients in {Ms} ms", key, source, window.IngredientCount, Environment.TickCount64 - startedMs);
    }

    /// <inheritdoc />
    public void ShowResults(string key, string title, OfferBook book, IReadOnlyList<PlanOption> options, BuildContext context)
    {
        var startedMs = Environment.TickCount64;
        if (resultsWindows.TryGetValue(key, out var existing))
        {
            log.Information("Updating results window {Key}: {Count} items", key, book.Items.Count);
            existing.Update(book, options, context);
            existing.IsOpen = true;
            existing.BringToFront();
            log.Information("Updated results window {Key} in {Ms} ms", key, Environment.TickCount64 - startedMs);
            return;
        }
        log.Information("Opening results window {Key}: {Count} items", key, book.Items.Count);
        var window = new ResultsWindow(key, title + ResultsTitleSuffix, book, options, context, items, owned, lifestream, DataCenterOf, worlds, config, sellingPrices, service.IsMarketable, OnResultsClosed, log);
        resultsWindows[key] = window;
        window.IsOpen = true;
        pending.Enqueue(() => WindowSystem.AddWindow(window));
        log.Information("Opened results window {Key} in {Ms} ms", key, Environment.TickCount64 - startedMs);
    }

    // World id to data center name, built from the game's world list on first use (UI thread) and kept once it has entries.
    private Dictionary<uint, string>? dataCenters;

    /// <summary>The data center name of a world, or null when the world is not known. Used to group the route by data center.</summary>
    private string? DataCenterOf(uint worldId)
    {
        if (dataCenters == null)
        {
            var map = new Dictionary<uint, string>();
            foreach (var w in worlds.AllWorlds)
                if (!string.IsNullOrWhiteSpace(w.DataCenter))
                    map.TryAdd(w.Id, w.DataCenter);
            if (map.Count == 0)
                return null; // not available yet: try again next time instead of caching an empty map
            dataCenters = map;
        }
        return dataCenters.GetValueOrDefault(worldId);
    }

    /// <inheritdoc />
    public void HideResults(string key) => OnResultsClosed(key);

    private void OnResultsClosed(string key)
    {
        if (!resultsWindows.Remove(key, out var window)) return;
        log.Information("Closing results window {Key}", key);
        window.Dispose();
        pending.Enqueue(() => WindowSystem.RemoveWindow(window));
        log.Information("Closed results window {Key}", key);
    }

    /// <inheritdoc />
    public void CloseList(string key)
    {
        if (!listWindows.Remove(key, out var list)) return;
        var startedMs = Environment.TickCount64;
        log.Information("Closing list window {Key}: {Count} ingredients", key, list.IngredientCount);

        // Cancelling touches no window state, so it happens now and never waits; only the window system change is queued.
        // The results window stays open until the user closes it; building the same list again updates it.
        DisposeQuietly(list);
        closingWindows.RemoveAll(w =>
        {
            if (w.RunningBuilds.Length > 0) return false;
            DisposeQuietly(w);
            return true;
        });
        if (list.RunningBuilds.Length > 0)
            closingWindows.Add(list);
        pending.Enqueue(() => WindowSystem.RemoveWindow(list));
        log.Information("Closed list window {Key} in {Ms} ms", key, Environment.TickCount64 - startedMs);
    }

    /// <summary>Applies queued window changes. Call at the start of every frame, before the window system draws.</summary>
    public void ProcessPending()
    {
        while (pending.Count > 0)
        {
            try
            {
                pending.Dequeue()();
            }
            catch (Exception ex)
            {
                log.Error(ex, "Applying a window change failed");
            }
        }
    }

    /// <summary>
    /// Cancels every build first, then waits once, about a second in total, for all of them (including builds of
    /// windows already closed) so none is still using the HTTP client when the plugin disposes it.
    /// </summary>
    public void Dispose()
    {
        // The queue only holds window system changes, which RemoveAllWindows below supersedes;
        // closed list windows were already disposed by CloseList.
        pending.Clear();
        CustomListChanged = null;

        var all = listWindows.Values.Concat(closingWindows).ToList();
        foreach (var w in all)
            DisposeQuietly(w);

        var running = all.SelectMany(w => w.RunningBuilds).ToArray();
        log.Debug("Disposing {Lists} list windows and {Results} results windows; waiting for {Builds} builds", all.Count, resultsWindows.Count, running.Length);
        try
        {
            Task.WaitAll(running, TimeSpan.FromSeconds(1));
        }
        catch (Exception)
        {
            // Shutting down: whatever a build ended with no longer matters.
        }

        // A second pass releases the sources of builds that have now ended.
        foreach (var w in all)
            DisposeQuietly(w);
        closingWindows.Clear();
        listWindows.Clear();
        foreach (var r in resultsWindows.Values)
            r.Dispose();
        resultsWindows.Clear();
        WindowSystem.RemoveAllWindows();
    }

    private void DisposeQuietly(ListWindow window)
    {
        try
        {
            window.Dispose();
        }
        catch (Exception ex)
        {
            log.Error(ex, "Disposing a list window failed");
        }
    }
}
