using System.Text.Json;

namespace LunaShoppingList.Core.Tests;

/// <summary>
/// The pure logic behind the plugin's IPC providers (AddGoalToNewList, AddGoalToList, GetCustomLists, ApiVersion): what
/// comes back as JSON, which lists change, and when the plugin is told to save and refresh.
/// </summary>
public class ListIpcApiTests
{
    private const uint Sword = 100;      // craftable: needs 2 x Ore (201) and 1 x Ingot (150)
    private const uint Ingot = 150;      // craftable: needs 3 x Ore
    private const uint Ore = 201;        // raw
    private const uint Raw = 300;        // no recipe

    private sealed class FakeLookup : IRecipeLookup
    {
        public bool Throw;
        private readonly Dictionary<uint, RecipeInfo> _map = new();
        public FakeLookup Add(uint result, int yield, params (uint item, int amount)[] ing)
        {
            _map[result] = new RecipeInfo(result + 5000, result, yield, ing.Select(i => new Ingredient(i.item, i.amount)).ToList());
            return this;
        }
        public RecipeInfo? FindRecipeForItem(uint itemId)
        {
            if (Throw) throw new InvalidOperationException("recipe sheet exploded");
            return _map.TryGetValue(itemId, out var r) ? r : null;
        }
    }

    private sealed class Harness
    {
        public List<CustomList> Lists = new();
        public FakeLookup Recipes = new FakeLookup().Add(Sword, 1, (Ore, 2), (Ingot, 1)).Add(Ingot, 1, (Ore, 3));
        public string? NotReady;
        public List<CustomList> Commits = new();
        public List<Exception> Errors = new();
        public Action<CustomList>? OnCommit;
        public ListIpcApi Api;

        public Harness()
        {
            Api = new ListIpcApi(() => Lists, Recipes, () => NotReady, l => { Commits.Add(l); OnCommit?.Invoke(l); }, Errors.Add);
        }

        public CustomList AddList(string id, string name)
        {
            var l = new CustomList { Id = id, Name = name };
            Lists.Add(l);
            return l;
        }
    }

    private static (bool ok, string listId, string message) Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return (root.GetProperty("ok").GetBoolean(), root.GetProperty("listId").GetString()!, root.GetProperty("message").GetString()!);
    }

    private static (uint, int)[] Goals(CustomList l) => l.Goals.Select(g => (g.ItemId, g.Quantity)).ToArray();

    // ---------- version and list listing ----------

    [Fact]
    public void ApiVersion_IsOne() => Assert.Equal(1, new Harness().Api.ApiVersion());

    [Fact]
    public void GetCustomLists_NoLists_EmptyArray()
    {
        using var doc = JsonDocument.Parse(new Harness().Api.GetCustomLists());
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.Equal(0, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public void GetCustomLists_ListsInOrder_WithIdsAndNames_SpecialCharactersIntact()
    {
        var h = new Harness();
        h.AddList("id-b", "Zeta \"quoted\" \\ back");
        h.AddList("id-a", "Alpha #1 100% é日");
        h.AddList("id-c", "Mid");
        using var doc = JsonDocument.Parse(h.Api.GetCustomLists());
        var items = doc.RootElement.EnumerateArray().ToArray();
        Assert.Equal(3, items.Length);
        Assert.Equal("id-b", items[0].GetProperty("id").GetString());
        Assert.Equal("Zeta \"quoted\" \\ back", items[0].GetProperty("name").GetString());
        Assert.Equal("id-a", items[1].GetProperty("id").GetString());
        Assert.Equal("Alpha #1 100% é日", items[1].GetProperty("name").GetString());
        Assert.Equal("id-c", items[2].GetProperty("id").GetString());
        Assert.Equal(2, items[0].EnumerateObject().Count());
    }

    [Fact]
    public void GetCustomLists_Exception_ReturnsEmptyArray_AndLogs()
    {
        var h = new Harness();
        var api = new ListIpcApi(() => throw new InvalidOperationException("boom"), h.Recipes, () => null, _ => { }, h.Errors.Add);
        using var doc = JsonDocument.Parse(api.GetCustomLists());
        Assert.Equal(0, doc.RootElement.GetArrayLength());
        Assert.Single(h.Errors);
    }

    // ---------- AddGoalToNewList ----------

    [Fact]
    public void NewList_Ok_CreatesListWithGoal_ReturnsIdAndEmptyMessage_CommitsOnce()
    {
        var h = new Harness();
        var (ok, listId, message) = Parse(h.Api.AddGoalToNewList("  My Swords ", Sword, 3));
        Assert.True(ok);
        Assert.Equal("", message);
        var list = Assert.Single(h.Lists);
        Assert.Equal(list.Id, listId);
        Assert.Equal("My Swords", list.Name);
        Assert.Equal(new[] { (Sword, 3) }, Goals(list));
        Assert.Empty(list.Items);
        Assert.Same(list, Assert.Single(h.Commits));
    }

    [Fact]
    public void NewList_NewListIsAddedBeforeCommit()
    {
        var h = new Harness();
        var seen = false;
        h.OnCommit = l => seen = h.Lists.Contains(l) && l.Goals.Count == 1;
        h.Api.AddGoalToNewList("A", Sword, 1);
        Assert.True(seen);
    }

    [Fact]
    public void NewList_DuplicateName_Refused_NoListCreated_NoCommit()
    {
        var h = new Harness();
        h.AddList("x", "Swords");
        var (ok, listId, message) = Parse(h.Api.AddGoalToNewList(" swords ", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Equal("You already have a list with that name", message);
        Assert.Single(h.Lists);
        Assert.Empty(h.Lists[0].Goals);
        Assert.Empty(h.Commits);
    }

    [Theory]
    [InlineData("", "Enter a name for the list")]
    [InlineData("   ", "Enter a name for the list")]
    [InlineData(null, "Enter a name for the list")]
    public void NewList_EmptyName_Refused(string? name, string expected)
    {
        var h = new Harness();
        var (ok, _, message) = Parse(h.Api.AddGoalToNewList(name!, Sword, 1));
        Assert.False(ok);
        Assert.Equal(expected, message);
        Assert.Empty(h.Lists);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void NewList_OverLongName_Refused_AndExactlyMaxAccepted()
    {
        var h = new Harness();
        var (ok, _, message) = Parse(h.Api.AddGoalToNewList(new string('a', 61), Sword, 1));
        Assert.False(ok);
        Assert.Equal("Names can be at most 60 characters", message);
        Assert.Empty(h.Lists);
        Assert.True(Parse(h.Api.AddGoalToNewList(new string('a', 60), Sword, 1)).ok);
        Assert.Single(h.Lists);
    }

    [Theory]
    [InlineData(Raw, "This item cannot be crafted")]
    [InlineData(0u, "Item is not valid")]
    [InlineData(9999u, "This item cannot be crafted")]
    public void NewList_UncraftableOrInvalidItem_CreatesNoList_NoCommit(uint item, string expected)
    {
        var h = new Harness();
        var (ok, listId, message) = Parse(h.Api.AddGoalToNewList("Fresh", item, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Equal(expected, message);
        Assert.Empty(h.Lists);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void NewList_RecipeWithNoIngredients_CreatesNoList()
    {
        var h = new Harness();
        h.Recipes.Add(400, 1, (0, 5), (Ore, 0));
        var (ok, _, message) = Parse(h.Api.AddGoalToNewList("Fresh", 400, 1));
        Assert.False(ok);
        Assert.Equal("This recipe has no ingredients", message);
        Assert.Empty(h.Lists);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(int.MinValue, 1)]
    [InlineData(1, 1)]
    [InlineData(9_999_999, 9_999_999)]
    [InlineData(10_000_000, 9_999_999)]
    [InlineData(int.MaxValue, 9_999_999)]
    public void NewList_QuantityClamped(int asked, int stored)
    {
        var h = new Harness();
        Assert.True(Parse(h.Api.AddGoalToNewList("Q", Sword, asked)).ok);
        Assert.Equal(new[] { (Sword, stored) }, Goals(h.Lists[0]));
    }

    [Fact]
    public void NewList_IndexNotReady_Refused_NothingCreated_FirstThing()
    {
        var h = new Harness { NotReady = "Recipe data is still loading, try again in a moment" };
        var (ok, listId, message) = Parse(h.Api.AddGoalToNewList("N", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Equal("Recipe data is still loading, try again in a moment", message);
        Assert.Empty(h.Lists);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void NewList_IndexFailedMessage_IsPassedThrough()
    {
        var h = new Harness { NotReady = "Recipe data could not be loaded" };
        Assert.Equal("Recipe data could not be loaded", Parse(h.Api.AddGoalToNewList("N", Sword, 1)).message);
    }

    [Fact]
    public void NewList_RecipeLookupThrows_OkFalse_Logged_NoList()
    {
        var h = new Harness();
        h.Recipes.Throw = true;
        var (ok, listId, message) = Parse(h.Api.AddGoalToNewList("Boom", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.False(string.IsNullOrEmpty(message));
        Assert.Contains("recipe sheet exploded", Assert.Single(h.Errors).Message);
        Assert.Empty(h.Lists);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void NewList_CommitThrows_OkFalse_Logged_ListRolledBack()
    {
        var h = new Harness();
        h.OnCommit = _ => throw new IOException("disk full");
        var (ok, listId, _) = Parse(h.Api.AddGoalToNewList("Save", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Single(h.Errors);
        Assert.Empty(h.Lists);
    }

    [Fact]
    public void NewList_WorksWithoutErrorCallback()
    {
        var h = new Harness();
        h.Recipes.Throw = true;
        var api = new ListIpcApi(() => h.Lists, h.Recipes, () => null, _ => { });
        Assert.False(Parse(api.AddGoalToNewList("x", Sword, 1)).ok);
    }

    [Fact]
    public void NewList_ReturnedListIdIsListedByGetCustomLists()
    {
        var h = new Harness();
        var id = Parse(h.Api.AddGoalToNewList("Listed", Sword, 1)).listId;
        using var doc = JsonDocument.Parse(h.Api.GetCustomLists());
        var only = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal(id, only.GetProperty("id").GetString());
    }

    // ---------- AddGoalToList ----------

    [Fact]
    public void ToList_Ok_AddsGoal_ReturnsId_CommitsOnce()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        var (ok, listId, message) = Parse(h.Api.AddGoalToList("L1", Sword, 2));
        Assert.True(ok);
        Assert.Equal("L1", listId);
        Assert.Equal("", message);
        Assert.Equal(new[] { (Sword, 2) }, Goals(list));
        Assert.Same(list, Assert.Single(h.Commits));
    }

    [Fact]
    public void ToList_ExistingGoal_QuantitiesAdd_ReturnsListId()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        list.Goals.Add(new CustomListItem { ItemId = Sword, Quantity = 4 });
        var (ok, listId, _) = Parse(h.Api.AddGoalToList("L1", Sword, 3));
        Assert.True(ok);
        Assert.Equal("L1", listId);
        Assert.Equal(new[] { (Sword, 7) }, Goals(list));
    }

    [Fact]
    public void ToList_MergeSaturatesAtMax()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        list.Goals.Add(new CustomListItem { ItemId = Sword, Quantity = 9_999_990 });
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, int.MaxValue)).ok);
        Assert.Equal(new[] { (Sword, 9_999_999) }, Goals(list));
    }

    [Fact]
    public void ToList_UnknownId_Refused_NoCommit()
    {
        var h = new Harness();
        h.AddList("L1", "Mine");
        var (ok, listId, message) = Parse(h.Api.AddGoalToList("nope", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Equal("That list no longer exists", message);
        Assert.Empty(h.Lists[0].Goals);
        Assert.Empty(h.Commits);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ToList_NullOrEmptyId_Refused(string? id)
    {
        var h = new Harness();
        h.AddList("L1", "Mine");
        Assert.Equal("That list no longer exists", Parse(h.Api.AddGoalToList(id!, Sword, 1)).message);
    }

    [Fact]
    public void ToList_NullEntryInLists_Skipped()
    {
        var h = new Harness();
        h.Lists.Add(null!);
        h.AddList("L1", "Mine");
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, 1)).ok);
    }

    [Theory]
    [InlineData(Raw, "This item cannot be crafted")]
    [InlineData(0u, "Item is not valid")]
    public void ToList_UncraftableOrInvalid_ListUnchanged_NoCommit(uint item, string expected)
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        var (ok, listId, message) = Parse(h.Api.AddGoalToList("L1", item, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.Equal(expected, message);
        Assert.Empty(list.Goals);
        Assert.Empty(h.Commits);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(int.MaxValue, 9_999_999)]
    public void ToList_QuantityClamped(int asked, int stored)
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, asked)).ok);
        Assert.Equal(new[] { (Sword, stored) }, Goals(list));
    }

    [Fact]
    public void ToList_IndexNotReady_Refused_ListUnchanged()
    {
        var h = new Harness { NotReady = "Recipe data is still loading, try again in a moment" };
        var list = h.AddList("L1", "Mine");
        var (ok, _, message) = Parse(h.Api.AddGoalToList("L1", Sword, 1));
        Assert.False(ok);
        Assert.Equal("Recipe data is still loading, try again in a moment", message);
        Assert.Empty(list.Goals);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void ToList_Exception_OkFalse_Logged()
    {
        var h = new Harness();
        h.AddList("L1", "Mine");
        h.Recipes.Throw = true;
        var (ok, listId, message) = Parse(h.Api.AddGoalToList("L1", Sword, 1));
        Assert.False(ok);
        Assert.Equal("", listId);
        Assert.False(string.IsNullOrEmpty(message));
        Assert.Single(h.Errors);
        Assert.Empty(h.Commits);
    }

    [Fact]
    public void ToList_PrunesStaleExclusions()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        list.ExcludedItemIds.Add(777);
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, 1)).ok);
        Assert.DoesNotContain(777u, list.ExcludedItemIds);
    }

    [Fact]
    public void ToList_KeepsExclusionOfARealMaterial()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        list.ExcludedItemIds.Add(Ore);
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, 1)).ok);
        Assert.Contains(Ore, list.ExcludedItemIds);
    }

    [Fact]
    public void ToList_PlainRowsUntouched()
    {
        var h = new Harness();
        var list = h.AddList("L1", "Mine");
        list.Items.Add(new CustomListItem { ItemId = Sword, Quantity = 5 });
        Assert.True(Parse(h.Api.AddGoalToList("L1", Sword, 2)).ok);
        Assert.Equal(5, list.Items[0].Quantity);
        Assert.Equal(new[] { (Sword, 2) }, Goals(list));
    }

    [Fact]
    public void ToList_TooLargeToExpand_Refused_ListUnchanged()
    {
        var h = new Harness();
        // A chain of 5,001 distinct craftable items passes the 5,000-item cap.
        for (uint i = 1; i <= 5001; i++)
            h.Recipes.Add(10_000 + i, 1, (10_000 + i + 1, 1));
        h.Recipes.Add(15_002, 1, (Ore, 1));
        var list = h.AddList("L1", "Mine");
        var (ok, _, message) = Parse(h.Api.AddGoalToList("L1", 10_001, 1));
        Assert.False(ok);
        Assert.Equal("This list is too large to expand", message);
        Assert.Empty(list.Goals);
        Assert.Empty(h.Commits);
    }
}
