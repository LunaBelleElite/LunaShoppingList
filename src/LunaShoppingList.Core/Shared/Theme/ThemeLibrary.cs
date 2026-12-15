// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
// Ported from Luna Shopping List (same author, AGPL-3.0).
namespace LunaPluginsLibrary.Theme;

/// <summary>
/// The player's saved themes: one <see cref="ThemeText"/> file per theme in a folder of their own, so they outlive a settings
/// reset and can be copied or sent as files. No method throws for a disk problem: it answers
/// false or an empty list, and tells whoever was given to the constructor.
/// </summary>
public sealed class ThemeLibrary
{
    /// <summary>The longest name a theme can have.</summary>
    public const int MaxNameLength = 40;

    /// <summary>The name of the themes folder that every plugin shares.</summary>
    public const string SharedFolderName = "LunaThemes";

    private const string Extension = ".txt";
    private const long MaxFileBytes = 64 * 1024;
    private const int MaxLabelLength = 20;
    private const string ForbiddenCharacters = "<>:\"/\\|?*";

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "CONIN$", "CONOUT$", "COM\u00b9", "COM\u00b2", "COM\u00b3", "LPT\u00b9", "LPT\u00b2", "LPT\u00b3",
    };

    private readonly Action<string, Exception>? failed;

    /// <summary>Uses a folder, which need not exist yet.</summary>
    /// <param name="folder">Where the theme files are kept.</param>
    /// <param name="failed">Told of a disk problem: what was being done ("list", "save", "load", "delete", "open" or "import") and why.</param>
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

            var text = ThemeText.Serialize(settings);
            WriteWhole(PathOf(name), true, partial => File.WriteAllText(partial, text));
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

    /// <summary>The themes folder every plugin shares: beside the plugins' own config folders.</summary>
    /// <param name="pluginConfigDirectory">One plugin's config folder.</param>
    /// <returns>The shared folder's path; nothing is created.</returns>
    /// <exception cref="ArgumentException">The folder has no parent.</exception>
    public static string SharedFolder(string pluginConfigDirectory)
    {
        var parent = Path.GetDirectoryName(pluginConfigDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(parent)
            ? throw new ArgumentException("The folder has no parent.", nameof(pluginConfigDirectory))
            : Path.Combine(parent, SharedFolderName);
    }

    /// <summary>Copies a plugin's own saved themes into this folder, each old file once. Nothing in the old folder is
    /// changed. A theme whose name is taken by different colours is copied as "name (label)", then "name (label 2)" and so
    /// on. A marker file lists the old files already brought over, which are skipped from then on, so a theme deleted here
    /// stays deleted. A file that is not a theme, or cannot be read or copied, is not listed and is tried again next time.
    /// </summary>
    /// <param name="oldFolder">The plugin's old themes folder, which need not exist.</param>
    /// <param name="pluginLabel">A short name for the plugin: a theme name of at most 20 characters.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentException">The label cannot be used.</exception>
    public ThemeImportResult ImportFrom(string oldFolder, string pluginLabel)
    {
        if (!TryCleanName(pluginLabel, out var label) || label.Length > MaxLabelLength)
        {
            throw new ArgumentException("The label must be a theme name of at most 20 characters.", nameof(pluginLabel));
        }

        int copied = 0, renamed = 0, same = 0, skipped = 0;
        try
        {
            var marker = Path.Combine(Folder, ".imported-" + label.Replace(" ", string.Empty));
            var ranBefore = File.Exists(marker);
            var handled = new HashSet<string>(ranBefore ? File.ReadAllLines(marker) : [], StringComparer.OrdinalIgnoreCase);
            var waiting = Directory.Exists(oldFolder)
                ? Directory.GetFiles(oldFolder, "*" + Extension)
                    .Where(f => !handled.Contains(Path.GetFileName(f)))
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : [];
            if (ranBefore && waiting.Length == 0)
            {
                return new ThemeImportResult(true, 0, 0, 0, 0);
            }

            // Made before anything is copied: a theme that could not be listed would come back after being deleted.
            Directory.CreateDirectory(Folder);
            if (!ranBefore)
            {
                File.WriteAllBytes(marker, []);
            }

            foreach (var source in waiting)
            {
                if (!TryReadTheme(source, out var name, out var bytes, out var theme))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    var target = FreeName(name, label, theme, out var alreadyThere);
                    if (alreadyThere)
                    {
                        same++;
                    }
                    else
                    {
                        // Never over a file: one that appeared since the name was picked makes this one fail and be retried.
                        WriteWhole(PathOf(target), false, partial => File.WriteAllBytes(partial, bytes));
                        if (target == name)
                        {
                            copied++;
                        }
                        else
                        {
                            renamed++;
                        }
                    }

                    File.AppendAllText(marker, Path.GetFileName(source) + "\n");
                }
                catch (Exception ex)
                {
                    failed?.Invoke("import", ex);
                }
            }
        }
        catch (Exception ex)
        {
            failed?.Invoke("import", ex);
        }

        return new ThemeImportResult(false, copied, renamed, same, skipped);
    }

    // Written beside the file first and then moved onto it, so a failed write leaves no half theme. The temporary name
    // is new each time: every plugin writes into the same folder.
    internal static void WriteWhole(string target, bool replace, Action<string> write)
    {
        var partial = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            write(partial);
            File.Move(partial, target, replace);
        }
        catch
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception)
            {
                // The write's own failure is the one to report.
            }

            throw;
        }
    }

    // One old file, if it is a theme this library would list and load.
    private bool TryReadTheme(string path, out string name, out byte[] bytes, out ThemeSettings theme)
    {
        bytes = [];
        theme = new ThemeSettings();
        if (!TryCleanName(Path.GetFileNameWithoutExtension(path), out name))
        {
            return false;
        }

        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
            {
                return false;
            }

            bytes = File.ReadAllBytes(path);
            using var reader = new StreamReader(new MemoryStream(bytes));
            return ThemeText.TryParse(reader.ReadToEnd(), out theme);
        }
        catch (Exception ex)
        {
            failed?.Invoke("import", ex);
            return false;
        }
    }

    // The name to copy a theme to: its own, else "name (label)", "name (label 2)" and so on, stopping at the first that
    // is unused or already holds the same theme.
    private string FreeName(string name, string label, ThemeSettings theme, out bool alreadyThere)
    {
        var wanted = ThemeText.Serialize(theme);
        var candidate = name;
        for (var number = 1; ; number++)
        {
            // Windows finds the file whatever its case.
            var existing = Directory.EnumerateFiles(Folder, "*" + Extension)
                .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), candidate, StringComparison.OrdinalIgnoreCase));
            alreadyThere = existing is not null && ThemeText.TryParse(File.ReadAllText(existing), out var held)
                && ThemeText.Serialize(held) == wanted;
            if (existing is null || alreadyThere)
            {
                return candidate;
            }

            var suffix = number == 1 ? $" ({label})" : $" ({label} {number})";
            var keep = Math.Min(name.Length, MaxNameLength - suffix.Length);
            if (char.IsHighSurrogate(name[keep - 1]))
            {
                keep--;
            }

            candidate = name[..keep].Trim() + suffix;
        }
    }

    private string PathOf(string name) => Path.Combine(Folder, name + Extension);
}
