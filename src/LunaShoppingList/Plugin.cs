using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using LunaPluginsLibrary.Theme;
using LunaPluginsLibrary.Ui;
using LunaShoppingList.Adapters;
using LunaShoppingList.Core;
using LunaShoppingList.Core.Theme;
using LunaShoppingList.Windows;
using LunaShoppingList.Windows.Theme;

namespace LunaShoppingList;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameInventory GameInventory { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;

    private const string CommandName = "/lsl";

    public readonly WindowSystem WindowSystem = new("LunaShoppingList");
    private ListBrowserWindow Browser { get; init; }
    // The settings window every Luna plugin shares the look of: this plugin's own tabs, then Appearance.
    private LunaSettingsWindow SettingsWindow { get; init; }
    private WindowManager Windows { get; init; }

    internal Configuration Configuration { get; }
    internal LuminaRecipeData RecipeData { get; }
    internal LuminaItemInfo ItemInfo { get; }
    internal LuminaItemSources ItemSources { get; }
    internal DropSourceIndex DropSources { get; }
    internal DalamudWorldData WorldData { get; }
    internal ArtisanListSource ArtisanLists { get; }
    internal HttpClientGetter HttpGetter { get; }
    internal ShoppingListService ShoppingService { get; }
    internal OwnedItemsService OwnedItems { get; }
    internal LifestreamService Lifestream { get; }
    internal AllaganCraftListAdapter CraftLists { get; }
    private readonly DiagnosticDump diagnosticDump;
    private readonly LunaShoppingListIpc? ipc;
    private readonly PluginLogFile? logFile;
    private readonly DiagnosticReportWriter supportLog;
    private readonly LslStyle settingsStyle = new();
    private readonly PaletteCache settingsPalettes = new();
    private int failedSteps;

    public Plugin()
    {
        // First of all: every later log call, Debug and Verbose included, is also kept in the plugin's own log file.
        logFile = OpenLogFile();
        Log = new CapturingPluginLog(Log, logFile, () => DateTimeOffset.UtcNow);

        var startedMs = Environment.TickCount64;
        Log.Information(SessionLog.Started);
        try
        {
            Log.Information("LSL {Version} starting", typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "unknown");
            LogOtherPlugins();

            Log.Debug("Startup: loading settings");
            Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
            Log.Debug("Startup: starting game data");
            RecipeData = new LuminaRecipeData(DataManager, Log);
            RecipeData.WarmUp();
            ItemInfo = new LuminaItemInfo(DataManager, Log);
            ItemInfo.WarmUp();
            ItemSources = new LuminaItemSources(DataManager, Log);
            ItemSources.WarmUp();
            DropSources = HttpDropSources.Create(Log, PluginInterface.GetPluginConfigDirectory());
            DropSources.WarmUp();
            Log.Debug("Startup: starting services");
            WorldData = new DalamudWorldData(PlayerState, DataManager);
            ArtisanLists = new ArtisanListSource(PluginInterface, Log);
            HttpGetter = new HttpClientGetter();
            var universalis = new UniversalisClient(HttpGetter, TimeSpan.FromMinutes(10), () => DateTimeOffset.UtcNow);
            // The selling-world price lookup has its own client with no cache, so choosing a world again is never answered from the 10-minute cache.
            var sellingPrices = new UniversalisClient(HttpGetter, TimeSpan.Zero, () => DateTimeOffset.UtcNow);
            // Items not sold on the market board are never sent to Universalis; until the item index is built every item counts as marketable.
            ShoppingService = new ShoppingListService(WorldData, universalis, ItemInfo.IsMarketable);
            OwnedItems = new OwnedItemsService(PluginInterface, Framework, GameInventory, GameGui, PlayerState, Condition, Log);
            Lifestream = new LifestreamService(PluginInterface, Log);
            CraftLists = new AllaganCraftListAdapter(PluginInterface, Log);
            diagnosticDump = new DiagnosticDump(DataManager, PlayerState, Log, ChatGui, ArtisanLists, ItemInfo);

            supportLog = new DiagnosticReportWriter(PluginInterface, DataManager, PlayerState, ClientState, Framework, Configuration, OwnedItems, logFile, Log);

            Log.Debug("Startup: starting windows");
            var configDirectory = PluginInterface.GetPluginConfigDirectory();
            var themesFolder = ThemeLibrary.SharedFolder(configDirectory);
            ImportOldThemes(configDirectory, themesFolder);
            Windows = new WindowManager(WindowSystem, Configuration, ArtisanLists, ItemInfo, RecipeData, RecipeData, WorldData, ShoppingService, sellingPrices,
                new MaterialsCalculator(RecipeData), OwnedItems, Lifestream, ItemSources, DropSources, OpenSettings, Log);
            Browser = new ListBrowserWindow(Configuration, ArtisanLists, ItemInfo, ItemInfo, RecipeData, RecipeData, Windows, CraftLists, supportLog, Log);
            WindowSystem.AddWindow(Browser);
            SettingsGear.AddTo(Browser, OpenSettings);
            // Built now, not on first open: it is what tells the library where the colour-vision choice is kept.
            SettingsWindow = new LunaSettingsWindow(new PluginLook
            {
                PluginName = "Luna Shopping List",
                WindowId = "LunaShoppingListSettings",
                Profile = LslLook.Profile,
                GetTheme = () => Configuration.Theme,
                Save = Configuration.Save,
                PushStyle = settings => settingsStyle.PushScope(settings, Log),
                ThemesFolder = themesFolder,
                ExtraTabs = [Browser.SupportLogTab],
                SlotTip = LslLook.SlotTip,
                GroupTitle = LslLook.GroupTitle,
                ResetSlotTip = LslLook.ResetSlotTip,
                AppearanceNote = LslLook.AdjustedNote,
                ErrorColour = settings => settingsPalettes.Get(settings).Loss,
                LogPrefix = "[LSL]",
            }, Log);
            WindowSystem.AddWindow(SettingsWindow);

            Log.Debug("Startup: registering IPC");
            // Other plugins can add an item to My shopping lists as a goal. A failure to register only loses the IPC, never the plugin.
            try
            {
                ipc = new LunaShoppingListIpc(PluginInterface, Configuration, RecipeData, list =>
                {
                    Log.Information("Another plugin added a goal to shopping list {Id}", list.Id);
                    Configuration.Save();
                    Windows.RefreshCustomList(list.Id);
                }, Log);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Registering the Luna Shopping List IPC failed");
            }

            Log.Debug("Startup: registering the command and UI callbacks");
            CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
            {
                HelpMessage = "Opens Luna Shopping List. '/lsl dump' prints a diagnostic to chat and /xllog."
            });

            PluginInterface.UiBuilder.Draw += DrawUi;
            PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
            PluginInterface.UiBuilder.OpenConfigUi += OpenSettings;

            Log.Information("LSL startup finished in {Ms} ms", Environment.TickCount64 - startedMs);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "LSL startup failed after {Ms} ms", Environment.TickCount64 - startedMs);
            throw;
        }
    }

    public void Dispose()
    {
        var startedMs = Environment.TickCount64;
        failedSteps = 0;
        Log.Information("LSL unloading");
        // Each step is independent: one that throws must not skip the ones after it (above all the final save).
        Step("remove UI callbacks", () =>
        {
            PluginInterface.UiBuilder.Draw -= DrawUi;
            PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
            PluginInterface.UiBuilder.OpenConfigUi -= OpenSettings;
        });
        // Saves a theme edit not yet saved, while the settings it goes into are still there.
        Step("dispose settings window", SettingsWindow.Dispose);
        // Stops a support log still being made, while what it reads is still there.
        Step("cancel support log", supportLog.Dispose);
        // Before any service or window is disposed, so no other plugin can change a list while the rest is torn down.
        Step("unregister IPC", () => ipc?.Dispose());
        // Stops a vendor index build still running and silences its log.
        Step("dispose item sources", ItemSources.Dispose);
        // Stops a monster-drop download still running and silences its log.
        Step("dispose drop sources", DropSources.Dispose);
        // Cancels every running build and waits briefly for it, so they are done with the HTTP client first.
        Step("dispose windows", Windows.Dispose);
        Step("remove windows", WindowSystem.RemoveAllWindows);
        // Stops counting and writes any retainer or saddlebag record not yet saved.
        Step("dispose owned items", OwnedItems.Dispose);
        Step("remove command", () => CommandManager.RemoveHandler(CommandName));
        Step("dispose HTTP getter", HttpGetter.Dispose);
        // The last line of a session: a clean unload writes SessionLog.ClosedCleanly and nothing after it.
        Log.Debug("Unload took {Ms} ms", Environment.TickCount64 - startedMs);
        if (failedSteps == 0)
            Log.Information(SessionLog.ClosedCleanly);
        else
            Log.Warning("LSL session closed with {Count} failed unload steps", failedSteps);
        // Last, so everything logged while unloading is in the file.
        logFile?.Dispose();
    }

    // <config>/logs. A failure leaves the plugin logging only to Dalamud. A later write failure is told to Dalamud's log
    // directly, never through the capturing wrapper, so it cannot recurse.
    private static PluginLogFile? OpenLogFile()
    {
        var raw = Log;
        try
        {
            return new PluginLogFile(Path.Combine(PluginInterface.GetPluginConfigDirectory(), "logs"),
                ex => raw.Warning(ex, "The plugin's own log file had a problem; some lines may be missing from it"));
        }
        catch (Exception ex)
        {
            raw.Warning(ex, "The plugin's own log file could not be set up");
            return null;
        }
    }

    private void Step(string what, Action action)
    {
        Log.Debug("Unload step starting: {Step}", what);
        try
        {
            action();
            Log.Debug("Unload step done: {Step}", what);
        }
        catch (Exception ex)
        {
            failedSteps++;
            Log.Error(ex, "Unloading failed at step: {Step}", what);
        }
    }

    // Which of the plugins LSL works with are there, so a report can tell what could have been involved.
    private static void LogOtherPlugins()
    {
        try
        {
            var installed = PluginInterface.InstalledPlugins.Select(p => (p.InternalName, p.Version.ToString(), p.IsLoaded)).ToList();
            Log.Information("Other plugins: Artisan {Artisan}; Allagan Tools {AllaganTools}; Lifestream {Lifestream}",
                SessionLog.PluginState("Artisan", installed), SessionLog.PluginState("InventoryTools", installed),
                SessionLog.PluginState("Lifestream", installed));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Reading the installed plugin list failed");
        }
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("dump", StringComparison.OrdinalIgnoreCase))
        {
            // The dump looks items up by name; refuse rather than build the name index on the game thread.
            if (ItemInfo.IsNameIndexReady)
            {
                Log.Information("/lsl dump starting");
                diagnosticDump.Run();
                Log.Information("/lsl dump done");
            }
            else
            {
                Log.Information("/lsl dump refused: item names are still loading");
                ChatGui.Print("Item names are still loading; try /lsl dump again in a moment.", "LSL");
            }
        }
        else
            Browser.Toggle();
    }

    private void DrawUi()
    {
        // Window changes queued during the last frame are applied here, never inside the window system's draw.
        Windows.ProcessPending();
        WindowSystem.Draw();
    }

    public void ToggleMainUi() => Browser.Toggle();

    // The title-bar gear and the plugin installer's settings button.
    private void OpenSettings()
    {
        SettingsWindow.IsOpen = true;
        SettingsWindow.BringToFront();
    }

    // Brings this plugin's own saved themes into the folder all Luna plugins share, once: the library remembers what it copied.
    private static void ImportOldThemes(string configDirectory, string themesFolder)
    {
        try
        {
            var library = new ThemeLibrary(themesFolder, (operation, ex) => Log.Warning("Themes: the {Operation} step failed ({Kind})", operation, ex.GetType().Name));
            var result = library.ImportFrom(Path.Combine(configDirectory, "themes"), "Shopping List");
            if (!result.AlreadyDone)
                Log.Information("Themes: brought over {Copied} saved themes ({Renamed} under a new name, {Same} already there, {Skipped} skipped)", result.Copied, result.Renamed, result.Same, result.Skipped);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Bringing over the saved themes failed");
        }
    }
}
