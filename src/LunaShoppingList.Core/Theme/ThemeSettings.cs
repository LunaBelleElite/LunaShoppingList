namespace LunaShoppingList.Core.Theme;

/// <summary>
/// The stored theme choice. Everything is in <see cref="LunaPluginsLibrary.Theme.ThemeSettings"/>; this empty class only keeps the
/// type name that players' settings files already hold, so their saved looks keep loading. It must have no members and no
/// attributes of its own.
/// </summary>
public sealed class ThemeSettings : LunaPluginsLibrary.Theme.ThemeSettings
{
}
