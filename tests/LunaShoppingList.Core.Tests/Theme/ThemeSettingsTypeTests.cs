using System.Reflection;
using LunaPluginsLibrary.Theme;
using Newtonsoft.Json;
using ThemeSettings = LunaShoppingList.Core.Theme.ThemeSettings;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>
/// Players' settings files name the type of the stored theme. The type stays as an empty class over the library's, so that
/// their saved looks keep loading; anything added to it would not be saved.
/// </summary>
public class ThemeSettingsTypeTests
{
    [Fact]
    public void TheSavedTypeName_IsTheOldOne()
    {
        Assert.Equal("LunaShoppingList.Core.Theme.ThemeSettings", typeof(ThemeSettings).FullName);
        Assert.Equal("LunaShoppingList.Core", typeof(ThemeSettings).Assembly.GetName().Name);

        var json = JsonConvert.SerializeObject(new ThemeSettings(), new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects });
        Assert.Contains("\"$type\":\"LunaShoppingList.Core.Theme.ThemeSettings, LunaShoppingList.Core\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void TheClass_ExtendsTheLibrarys_AndAddsNothing()
    {
        Assert.Equal(typeof(LunaPluginsLibrary.Theme.ThemeSettings), typeof(ThemeSettings).BaseType);
        var own = typeof(ThemeSettings).GetMembers(
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        Assert.All(own, member => Assert.Equal(MemberTypes.Constructor, member.MemberType));
        Assert.Empty(typeof(ThemeSettings).GetCustomAttributes(inherit: false));
    }

    [Fact]
    public void TheSettingsEditedInPlace_StayOurType()
    {
        var settings = new ThemeSettings { PresetId = "ink-blue" };
        settings.CopyFrom(new ThemeSettings { PresetId = "parchment" });

        Assert.IsType<ThemeSettings>(settings);
        Assert.Equal("parchment", settings.PresetId);
        Assert.IsType<ThemeSettings>(ThemeResolver.ResetAll(settings));
    }
}
