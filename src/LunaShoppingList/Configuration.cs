using System.Runtime.Serialization;
using Dalamud.Configuration;
using LunaPluginsLibrary.Theme;
using LunaPluginsLibrary.Windows;
using LunaShoppingList.Core;
using Newtonsoft.Json.Serialization;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;

namespace LunaShoppingList;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Excluded item ids per Artisan list id.</summary>
    public Dictionary<int, HashSet<uint>> ExcludedItemsByList { get; set; } = new();

    /// <summary>
    /// Item ids the player ticked on by hand, per Artisan list id, so Exclude crafted items does not untick them again.
    /// A settings file without the member loads as empty.
    /// </summary>
    public Dictionary<int, HashSet<uint>> IncludedItemsByList { get; set; } = new();

    /// <summary>
    /// When true, an Artisan list opens with every ingredient that has a recipe unticked, on top of its saved choices.
    /// A settings file without the member loads as false.
    /// </summary>
    public bool ExcludeCraftedItems { get; set; }

    /// <summary>
    /// When true, Find prices buys only what the player lacks: what they hold (bags, saddlebag, retainers, never the house) is subtracted first.
    /// A settings file without the member loads as false.
    /// </summary>
    public bool BuyOnlyWhatILack { get; set; }

    /// <summary>
    /// Listings last reviewed longer ago than this many hours are ignored when prices are found; 0 turns the filter off.
    /// A settings file without the member loads as 24; a hand-edited value is clamped to 0..720 on load.
    /// </summary>
    public int MaxListingAgeHours { get; set; } = DefaultMaxListingAgeHours;

    internal const int DefaultMaxListingAgeHours = 24;

    internal const int MaxListingAgeHoursLimit = 720;

    /// <summary>World whose market the profit line sells on; 0 means the character's home world. A settings file without the member loads as 0.</summary>
    public uint SellingWorldId { get; set; }

    /// <summary>When true, the profit line prices the finished items as high quality where they can be. A settings file without the member loads as true.</summary>
    public bool ProfitHq { get; set; } = true;

    /// <summary>The window colours: a preset plus the player's own. A settings file without the member loads as the default preset.</summary>
    public ThemeSettings Theme { get; set; } = new();

    /// <summary>The size new list windows open at. A settings file without the member remembers none.</summary>
    public WindowSizeSetting ListWindowSize { get; set; } = new();

    /// <summary>The size new results windows open at. A settings file without the member remembers none.</summary>
    public WindowSizeSetting ResultsWindowSize { get; set; } = new();

    public TravelScopeKind LastScope { get; set; } = TravelScopeKind.CrossWorld;

    /// <summary>Last chosen Artisan list id, or null if none.</summary>
    public int? LastListId { get; set; }

    /// <summary>
    /// Shopping lists the player made. A settings file without the member, or with null, loads as an empty list;
    /// missing entries are dropped and blank or repeated ids replaced (see <see cref="CustomListOps.Normalize"/>).
    /// </summary>
    public List<CustomList> CustomLists
    {
        get => customLists;
        set
        {
            customLists = value ?? new();
            CustomListOps.Normalize(customLists);
        }
    }

    private List<CustomList> customLists = new();

    /// <summary>The saved custom list with this id, or null if there is none.</summary>
    public CustomList? FindCustomList(string id) => CustomLists.FirstOrDefault(l => l?.Id == id);

    // The settings reader may fill the existing list in place without calling the setter, so repair after loading too.
    [OnDeserialized]
    internal void OnDeserialized(StreamingContext context)
    {
        CustomListOps.Normalize(customLists);
        ExcludedItemsByList ??= new();
        IncludedItemsByList ??= new();
        DropNullSets(ExcludedItemsByList);
        DropNullSets(IncludedItemsByList);
        MaxListingAgeHours = Math.Clamp(MaxListingAgeHours, 0, MaxListingAgeHoursLimit);
        Theme = ThemeResolver.Repair(Theme, out _);
        ListWindowSize ??= new();
        ResultsWindowSize ??= new();
    }

    // A theme or window size in a shape its type cannot take in at all (a list, say, or a word for a number) costs that
    // setting, never the whole settings file.
    [OnError]
    internal void OnLoadError(StreamingContext context, ErrorContext error)
    {
        if (IsWithin(nameof(Theme)) || IsWithin(nameof(ListWindowSize)) || IsWithin(nameof(ResultsWindowSize)))
            error.Handled = true;

        bool IsWithin(string member) => error.Path == member || error.Path.StartsWith(member + ".", StringComparison.Ordinal);
    }

    // A null inner set would reach session.LoadFromList and throw; an absent entry means the same as an empty one.
    private static void DropNullSets(Dictionary<int, HashSet<uint>> map)
    {
        foreach (var id in map.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList())
            map.Remove(id);
    }

    public void Save()
    {
        var startedMs = Environment.TickCount64;
        Plugin.Log.Debug("Saving settings");
        Plugin.PluginInterface.SavePluginConfig(this);
        Plugin.Log.Debug("Saved settings in {Ms} ms", Environment.TickCount64 - startedMs);
    }

    /// <summary>
    /// Drops saved exclusions for lists Artisan no longer has, and saves if anything was dropped.
    /// An empty set is ignored: it is what an unloaded Artisan or a failed IPC call returns.
    /// </summary>
    internal void PruneExcludedLists(IEnumerable<int> currentListIds)
    {
        var current = currentListIds.ToHashSet();
        if (current.Count == 0)
            return;
        var stale = ExcludedItemsByList.Keys.Where(id => !current.Contains(id)).ToList();
        var staleIncludes = IncludedItemsByList.Keys.Where(id => !current.Contains(id)).ToList();
        if (stale.Count == 0 && staleIncludes.Count == 0)
            return;
        foreach (var id in stale)
            ExcludedItemsByList.Remove(id);
        foreach (var id in staleIncludes)
            IncludedItemsByList.Remove(id);
        Save();
    }
}
