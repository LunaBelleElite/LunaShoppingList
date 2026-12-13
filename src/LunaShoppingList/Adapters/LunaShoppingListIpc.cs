using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using LunaShoppingList.Core;

namespace LunaShoppingList.Adapters;

/// <summary>
/// Publishes the IPC providers other plugins call to add an item to "My shopping lists" (contract version 1, see
/// <see cref="ListIpcApi"/>). All logic is in Core; this only registers and unregisters the call gates. Calls run on the
/// caller's thread and never build the recipe index: while it is missing they are refused with a "still loading" message.
/// </summary>
internal sealed class LunaShoppingListIpc : IDisposable
{
    internal const string ApiVersionName = "LunaShoppingList.ApiVersion";
    internal const string GetCustomListsName = "LunaShoppingList.GetCustomLists";
    internal const string AddGoalToNewListName = "LunaShoppingList.AddGoalToNewList";
    internal const string AddGoalToListName = "LunaShoppingList.AddGoalToList";

    private const string StillLoadingText = "Recipe data is still loading, try again in a moment";
    private const string RecipesFailedText = "Recipe data could not be loaded. Check /xllog, then try again.";

    private readonly IPluginLog log;
    private readonly ICallGateProvider<int> apiVersion;
    private readonly ICallGateProvider<string> getCustomLists;
    private readonly ICallGateProvider<string, uint, int, string> addGoalToNewList;
    private readonly ICallGateProvider<string, uint, int, string> addGoalToList;
    // Other plugins may ask these two over and over, so each is logged at most once a minute.
    private readonly LogThrottle reads = new(60_000);

    public LunaShoppingListIpc(IDalamudPluginInterface pi, Configuration config, LuminaRecipeData recipes, Action<CustomList> commit, IPluginLog log)
    {
        this.log = log;
        var api = new ListIpcApi(
            () => config.CustomLists,
            recipes,
            // Reading IsResultIndexReady starts a paced background build when the index is missing; it never builds it here.
            () => recipes.IsResultIndexReady ? null : recipes.IsResultIndexFailed ? RecipesFailedText : StillLoadingText,
            commit,
            ex => log.Error(ex, "A Luna Shopping List IPC call failed"));

        apiVersion = pi.GetIpcProvider<int>(ApiVersionName);
        getCustomLists = pi.GetIpcProvider<string>(GetCustomListsName);
        addGoalToNewList = pi.GetIpcProvider<string, uint, int, string>(AddGoalToNewListName);
        addGoalToList = pi.GetIpcProvider<string, uint, int, string>(AddGoalToListName);

        apiVersion.RegisterFunc(() => Read(ApiVersionName, api.ApiVersion));
        getCustomLists.RegisterFunc(() => Read(GetCustomListsName, api.GetCustomLists));
        addGoalToNewList.RegisterFunc((name, item, quantity) => Add(AddGoalToNewListName, () => api.AddGoalToNewList(name, item, quantity)));
        addGoalToList.RegisterFunc((id, item, quantity) => Add(AddGoalToListName, () => api.AddGoalToList(id, item, quantity)));
    }

    private T Read<T>(string call, Func<T> answer)
    {
        var logged = reads.Allow(call, Environment.TickCount64);
        if (logged)
            log.Debug("IPC call {Call} received", call);
        var result = answer();
        if (logged)
            log.Debug("IPC call {Call} answered", call);
        return result;
    }

    private string Add(string call, Func<string> answer)
    {
        var startedMs = Environment.TickCount64;
        log.Information("IPC call {Call} received", call);
        var result = answer();
        log.Information("IPC call {Call} answered in {Ms} ms", call, Environment.TickCount64 - startedMs);
        return result;
    }

    public void Dispose()
    {
        // Each gate is unregistered on its own, so one that throws does not leave the others registered.
        foreach (var gate in new ICallGateProvider[] { apiVersion, getCustomLists, addGoalToNewList, addGoalToList })
        {
            try
            {
                gate.UnregisterFunc();
            }
            catch (Exception ex)
            {
                log.Error(ex, "Unregistering a Luna Shopping List IPC provider failed");
            }
        }
    }
}
