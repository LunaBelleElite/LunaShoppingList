namespace LunaShoppingList.Core;

/// <summary>Text that may not fit where it is drawn.</summary>
public static class TextFit
{
    private const string CopyHint = "Click to copy the item name";

    /// <summary>True when text did not fit its column, or ran past the window's edge.</summary>
    /// <param name="textWidth">The width of the whole text.</param>
    /// <param name="available">The width there was for it.</param>
    /// <param name="textLeft">Where the text starts, in screen pixels.</param>
    /// <param name="windowRight">The window's right edge, in screen pixels.</param>
    /// <returns>True when part of the text cannot be seen.</returns>
    public static bool CutOff(float textWidth, float available, float textLeft, float windowRight) =>
        textWidth > available + 0.5f || textLeft + textWidth > windowRight;

    /// <summary>The tooltip of a name that is copied when clicked: the whole name first when it is cut off.</summary>
    /// <param name="name">The item's name.</param>
    /// <param name="cutOff">Whether the name is cut off.</param>
    /// <returns>The tooltip text.</returns>
    public static string CopyTip(string name, bool cutOff) => cutOff ? name + "\n" + CopyHint : CopyHint;
}
