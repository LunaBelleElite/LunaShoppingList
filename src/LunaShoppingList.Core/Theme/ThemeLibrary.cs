namespace LunaShoppingList.Core.Theme;

/// <summary>
/// The player's saved themes: one <see cref="ThemeText"/> file per theme in a folder of their own, so they outlive a settings
/// reset and can be copied or sent as files. Ported from Luna Gil Tracker. No method throws for a disk problem: it answers
/// false or an empty list, and tells whoever was given to the constructor.
/// </summary>
public sealed class ThemeLibrary
{
    /// <summary>The longest name a theme can have.</summary>
    public const int MaxNameLength = 40;

    private const string Extension = ".txt";
    private const long MaxFileBytes = 64 * 1024;
    private const string ForbiddenCharacters = "<>:\"/\\|?*";

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly Action<string, Exception>? failed;

    /// <summary>Uses a folder, which need not exist yet.</summary>
    /// <param name="folder">Where the theme files are kept.</param>
    /// <param name="failed">Told of a disk problem: what was being done ("list", "save", "load", "delete" or "open") and why.</param>
    public ThemeLibrary(string folder, Action<string, Exception>? failed = null)
    {
        Folder = folder;
        this.failed = failed;
    }

    /// <summary>Where the theme files are kept.</summary>
    public string Folder { get; }

    /// <summary>Turns what was typed into a theme name, which is also its file name.</summary>
    /// <param name="typed">The typed text.</param>
    /// <param name="name">The name without surrounding spaces; empty when refused.</param>
    /// <returns>False when empty, too long, starting or ending with a dot, holding "##" or a character a file name cannot,
    /// or a Windows device name.</returns>
    public static bool TryCleanName(string? typed, out string name)
    {
        name = string.Empty;
        var trimmed = typed?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxNameLength || trimmed[0] == '.' || trimmed[^1] == '.'
            || trimmed.Contains("##", StringComparison.Ordinal) || trimmed.Any(c => char.IsControl(c) || ForbiddenCharacters.Contains(c))
            || DeviceNames.Contains(trimmed.Split('.')[0].TrimEnd()))
        {
            return false;
        }

        name = trimmed;
        return true;
    }

    /// <summary>The saved themes' names, in alphabetical order. A file dropped into the folder by hand is listed too.</summary>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> Names()
    {
        try
        {
            if (!Directory.Exists(Folder))
            {
                return [];
            }

            return Directory.EnumerateFiles(Folder, "*" + Extension)
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => TryCleanName(n, out var clean) && string.Equals(clean, n, StringComparison.Ordinal))
                .Select(n => n!)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception ex)
        {
            failed?.Invoke("list", ex);
            return [];
        }
    }

    /// <summary>Saves a theme under a name, replacing one of the same name.</summary>
    /// <param name="typed">The name.</param>
    /// <param name="settings">The theme.</param>
    /// <returns>False for a refused name or a failed write.</returns>
    public bool Save(string? typed, ThemeSettings settings)
    {
        if (!TryCleanName(typed, out var name))
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(Folder);

            // Written beside the file first, so a failed write leaves the old theme whole.
            var partial = PathOf(name) + ".part";
            File.WriteAllText(partial, ThemeText.Serialize(settings));
            File.Move(partial, PathOf(name), true);
            return true;
        }
        catch (Exception ex)
        {
            failed?.Invoke("save", ex);
            return false;
        }
    }

    /// <summary>Reads a saved theme.</summary>
    /// <param name="typed">The name.</param>
    /// <param name="settings">The theme; a fresh default when not read.</param>
    /// <returns>False when there is no such file, it cannot be read, or it is not a theme.</returns>
    public bool TryLoad(string? typed, out ThemeSettings settings)
    {
        settings = new ThemeSettings();
        if (!TryCleanName(typed, out var name))
        {
            return false;
        }

        try
        {
            var file = new FileInfo(PathOf(name));
            if (!file.Exists || file.Length > MaxFileBytes)
            {
                return false;
            }

            return ThemeText.TryParse(File.ReadAllText(file.FullName), out settings);
        }
        catch (Exception ex)
        {
            failed?.Invoke("load", ex);
            return false;
        }
    }

    /// <summary>Deletes a saved theme.</summary>
    /// <param name="typed">The name.</param>
    /// <returns>True when a file was removed.</returns>
    public bool Delete(string? typed)
    {
        if (!TryCleanName(typed, out var name))
        {
            return false;
        }

        try
        {
            if (!File.Exists(PathOf(name)))
            {
                return false;
            }

            File.Delete(PathOf(name));
            return true;
        }
        catch (Exception ex)
        {
            failed?.Invoke("delete", ex);
            return false;
        }
    }

    /// <summary>Makes the folder if it is not there, so that it can be opened.</summary>
    /// <returns>True when the folder exists.</returns>
    public bool EnsureFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            return true;
        }
        catch (Exception ex)
        {
            failed?.Invoke("open", ex);
            return false;
        }
    }

    private string PathOf(string name) => Path.Combine(Folder, name + Extension);
}
