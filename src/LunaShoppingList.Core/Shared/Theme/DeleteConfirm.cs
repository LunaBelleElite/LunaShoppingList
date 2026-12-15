// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>
/// Deleting a saved theme takes two presses on the same name. The first is forgotten once the button has not been shown:
/// the window was closed or folded up, another tab was picked or the section was collapsed.
/// </summary>
public sealed class DeleteConfirm
{
    private string? armed;
    private long shownFrame;

    /// <summary>Call on every frame the button is drawn, before asking about it.</summary>
    /// <param name="frame">The number of the frame being drawn.</param>
    public void Shown(long frame)
    {
        // Anything but the same frame or the next one means there was a frame without the button.
        if (frame != shownFrame && frame != shownFrame + 1)
            armed = null;
        shownFrame = frame;
    }

    /// <summary>Whether the next press on this name deletes it.</summary>
    /// <param name="name">The theme's name.</param>
    /// <returns>True after one press on it.</returns>
    public bool IsArmed(string name) => armed == name;

    /// <summary>A press on the button.</summary>
    /// <param name="name">The picked theme's name.</param>
    /// <returns>True when this is the second press, so the theme is to be deleted.</returns>
    public bool Press(string name)
    {
        var confirmed = IsArmed(name);
        armed = confirmed ? null : name;
        return confirmed;
    }

    /// <summary>Forgets a first press.</summary>
    public void Disarm() => armed = null;
}
