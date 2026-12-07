using System.Text.Json;
using System.Text.Json.Serialization;

namespace LunaShoppingList.Core;

/// <summary>
/// The logic behind the plugin's IPC providers (contract version 1), so other plugins can add a finished item to "My shopping
/// lists" as a goal, the same way the per-item Add with subcrafts button does. Results are JSON strings and nothing throws:
/// any exception is passed to the error callback and returned as a failure.
/// </summary>
public sealed class ListIpcApi
{
    /// <summary>The contract version returned by <see cref="ApiVersion"/>.</summary>
    public const int Version = 1;

    /// <summary>Message for a list id that matches no list.</summary>
    public const string ListGoneMessage = "That list no longer exists";

    private const string UnexpectedMessage = "Something went wrong, see the Dalamud log";

    private readonly Func<List<CustomList>> lists;
    private readonly IRecipeLookup recipes;
    private readonly Func<string?> recipeNotReady;
    private readonly Action<CustomList> commit;
    private readonly Action<Exception>? onError;

    /// <param name="lists">The player's lists (the saved configuration's list, changed in place).</param>
    /// <param name="recipes">The recipe lookup; only called once <paramref name="recipeNotReady"/> returns null.</param>
    /// <param name="recipeNotReady">Null when recipe data is ready, otherwise the message to return.</param>
    /// <param name="commit">Saves and refreshes after a list changed (called once per successful add).</param>
    /// <param name="onError">Optional: receives any exception caught.</param>
    public ListIpcApi(Func<List<CustomList>> lists, IRecipeLookup recipes, Func<string?> recipeNotReady, Action<CustomList> commit, Action<Exception>? onError = null)
    {
        this.lists = lists ?? throw new ArgumentNullException(nameof(lists));
        this.recipes = recipes ?? throw new ArgumentNullException(nameof(recipes));
        this.recipeNotReady = recipeNotReady ?? throw new ArgumentNullException(nameof(recipeNotReady));
        this.commit = commit ?? throw new ArgumentNullException(nameof(commit));
        this.onError = onError;
    }

    /// <summary>The contract version, 1.</summary>
    public int ApiVersion() => Version;

    /// <summary>The lists as a JSON array of <c>{"id","name"}</c>, in list order. An empty array on any error.</summary>
    public string GetCustomLists()
    {
        try
        {
            var result = new List<ListEntry>();
            foreach (var l in lists())
                if (l != null) result.Add(new ListEntry(l.Id, l.Name));
            return JsonSerializer.Serialize(result);
        }
        catch (Exception ex)
        {
            Report(ex);
            return "[]";
        }
    }

    /// <summary>
    /// Creates a list named <paramref name="listName"/> holding the item as a goal. The name and the goal are both checked
    /// first, so a refusal creates no list. Returns <c>{"ok","listId","message"}</c>.
    /// </summary>
    public string AddGoalToNewList(string listName, uint itemId, int quantity)
    {
        List<CustomList>? all = null;
        CustomList? added = null;
        try
        {
            var notReady = recipeNotReady();
            if (notReady != null) return Fail(notReady);
            all = lists();
            var created = CustomListOps.Create(all, listName);
            if (!created.Ok) return Fail(created.Error ?? UnexpectedMessage);
            var list = created.List!;
            var problem = CustomListOps.CheckAddGoal(list, itemId, quantity, recipes);
            if (problem != null) return Fail(problem);
            all.Add(list);
            added = list;
            CustomListOps.AddGoal(list, itemId, quantity);
            CustomListOps.PruneExclusions(list, recipes);
            commit(list);
            return Ok(list.Id);
        }
        catch (Exception ex)
        {
            Report(ex);
            // A failure must leave no new list behind.
            if (added != null) all?.Remove(added);
            return Fail(UnexpectedMessage);
        }
    }

    /// <summary>
    /// Adds the item as a goal to the list with id <paramref name="listId"/>, merging into an existing goal (quantities add).
    /// Returns <c>{"ok","listId","message"}</c>; the list id is returned on a merge too.
    /// </summary>
    public string AddGoalToList(string listId, uint itemId, int quantity)
    {
        try
        {
            var notReady = recipeNotReady();
            if (notReady != null) return Fail(notReady);
            var list = string.IsNullOrEmpty(listId) ? null : lists().Find(l => l != null && l.Id == listId);
            if (list == null) return Fail(ListGoneMessage);
            var problem = CustomListOps.CheckAddGoal(list, itemId, quantity, recipes);
            if (problem != null) return Fail(problem);
            CustomListOps.AddGoal(list, itemId, quantity);
            CustomListOps.PruneExclusions(list, recipes);
            commit(list);
            return Ok(list.Id);
        }
        catch (Exception ex)
        {
            Report(ex);
            return Fail(UnexpectedMessage);
        }
    }

    private void Report(Exception ex)
    {
        try
        {
            onError?.Invoke(ex);
        }
        catch
        {
            // Logging must never turn a handled failure into a throw across IPC.
        }
    }

    private static string Ok(string listId) => JsonSerializer.Serialize(new AddResult(true, listId, string.Empty));

    private static string Fail(string message) => JsonSerializer.Serialize(new AddResult(false, string.Empty, message));

    private sealed record ListEntry([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("name")] string Name);

    private sealed record AddResult(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("listId")] string ListId,
        [property: JsonPropertyName("message")] string Message);
}
