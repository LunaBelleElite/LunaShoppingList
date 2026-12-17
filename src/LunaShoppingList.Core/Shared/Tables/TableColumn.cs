// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>One column of a library table. Every column is sortable: there is no way to declare one that is not.</summary>
/// <typeparam name="T">The row type.</typeparam>
public sealed class TableColumn<T>
{
    /// <summary>Makes a column.</summary>
    /// <param name="title">The header text; not blank.</param>
    /// <param name="key">What the column sorts on. A column that shows an action sorts on whatever it acts on.</param>
    /// <param name="tooltip">Optional plain-language explanation shown over the header.</param>
    /// <param name="columnWidth">Stretch weight; 0 means automatic. With <paramref name="fixedWidth"/> it is the width in pixels, and 0 fits the content.</param>
    /// <param name="noHide">True when the player may not hide the column.</param>
    /// <param name="fixedWidth">True for a fixed pixel width rather than a stretch weight.</param>
    /// <param name="noResize">True when the player may not drag the column's edge.</param>
    /// <param name="preferDescending">True when the first click on this header sorts high to low (ImGui PreferSortDescending). Does not change the start sort.</param>
    public TableColumn(string title, Func<T, IComparable?> key, string? tooltip = null, float columnWidth = 0f, bool noHide = false, bool fixedWidth = false, bool noResize = false, bool preferDescending = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(key);
        if (float.IsNaN(columnWidth) || float.IsInfinity(columnWidth) || columnWidth < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(columnWidth), columnWidth, "The width must be 0 or a positive number.");
        }

        Title = title;
        Key = key;
        Tooltip = tooltip;
        ColumnWidth = columnWidth;
        NoHide = noHide;
        FixedWidth = fixedWidth;
        NoResize = noResize;
        PreferDescending = preferDescending;
    }

    /// <summary>The header text.</summary>
    public string Title { get; }

    /// <summary>What the column sorts on.</summary>
    public Func<T, IComparable?> Key { get; }

    /// <summary>The header tooltip, or null for none.</summary>
    public string? Tooltip { get; }

    /// <summary>Stretch weight; 0 means automatic.</summary>
    public float ColumnWidth { get; }

    /// <summary>True when the player may not hide the column.</summary>
    public bool NoHide { get; }

    /// <summary>True when ColumnWidth is a fixed width in pixels rather than a stretch weight.</summary>
    public bool FixedWidth { get; }

    /// <summary>True when the player may not resize the column.</summary>
    public bool NoResize { get; }

    /// <summary>True when the first click on the header sorts high to low.</summary>
    public bool PreferDescending { get; }
}
