// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Theme;

/// <summary>Which colour vision the gain, loss and warning colours are picked for.</summary>
public enum ColourVision
{
    /// <summary>The preset's own colours.</summary>
    Standard,
    /// <summary>Colours that stay apart with red-green colour blindness.</summary>
    RedGreen,
    /// <summary>Colours that stay apart with blue-yellow colour blindness.</summary>
    BlueYellow,
}

/// <summary>
/// The player's colour-vision choice, one for every plugin: a small file in the themes folder. A change made by another
/// plugin is picked up within two seconds. No member throws for a disk problem.
/// </summary>
public static class ColourVisionSetting
{
    // Not ".txt", so it is never listed as a saved theme.
    private const string FileName = "colour-vision.cfg";
    private const long RereadMs = 2000;
    // Far more than any choice needs; a longer file is not one.
    private const int MaxFileBytes = 256;

    private static readonly object Gate = new();
    private static string? folder;
    private static Action<string, Exception>? failed;
    private static Func<long> clock = () => Environment.TickCount64;
    private static long nextRead;
    private static bool readFailed;
    private static ColourVision current;
    private static int generation;

    /// <summary>The choice now; Standard when off or when there is no file. A file that cannot be read for the moment
    /// leaves the choice as it was. The file is looked at no
    /// more than once every two seconds, so this may be called every frame.</summary>
    public static ColourVision Current
    {
        get
        {
            lock (Gate)
            {
                Reread();
                return current;
            }
        }
    }

    /// <summary>A number that rises each time <see cref="Current"/> changes. It looks at the file as
    /// <see cref="Current"/> does.</summary>
    public static int Generation
    {
        get
        {
            lock (Gate)
            {
                Reread();
                return generation;
            }
        }
    }

    /// <summary>Says where the choice is kept, and reads it.</summary>
    /// <param name="themesFolder">The themes folder every plugin shares, which need not exist yet; null or blank turns the
    /// setting off.</param>
    /// <param name="onFailure">Told of a disk problem: what was being done ("colour-vision read" or "colour-vision save")
    /// and why. A file that stays unreadable is reported once.</param>
    /// <param name="milliseconds">A clock in milliseconds; null means the system's.</param>
    public static void Use(string? themesFolder, Action<string, Exception>? onFailure = null, Func<long>? milliseconds = null)
    {
        lock (Gate)
        {
            folder = string.IsNullOrWhiteSpace(themesFolder) ? null : themesFolder;
            failed = onFailure;
            clock = milliseconds ?? (() => Environment.TickCount64);
            nextRead = long.MinValue;
            readFailed = false;
            if (folder is null)
            {
                Change(ColourVision.Standard);
            }
            else
            {
                Reread();
            }
        }
    }

    /// <summary>Stores a choice for every plugin.</summary>
    /// <param name="value">The choice.</param>
    /// <returns>False, with nothing changed, when the setting is off or the file cannot be written.</returns>
    public static bool Set(ColourVision value)
    {
        lock (Gate)
        {
            if (folder is null)
            {
                return false;
            }

            try
            {
                Directory.CreateDirectory(folder);
                ThemeLibrary.WriteWhole(Path.Combine(folder, FileName), true, partial => File.WriteAllText(partial, value.ToString()));
            }
            catch (Exception ex)
            {
                failed?.Invoke("colour-vision save", ex);
                return false;
            }

            nextRead = clock() + RereadMs;
            Change(value);
            return true;
        }
    }

    /// <summary>Whether a theme has its own gain, loss or warning colour, which the choice does not replace.</summary>
    /// <param name="settings">The theme, or null.</param>
    /// <param name="profile">Only the slots it shows count, so that there is something to reset; null counts all three.</param>
    /// <returns>True when one of those is overridden.</returns>
    public static bool HasOwnSignalColour(ThemeSettings? settings, ThemeProfile? profile = null) =>
        settings?.Overrides is { } own && ColourVisionPalettes.Slots.Any(
            slot => (profile is null || profile.Slots.Contains(slot)) && own.ContainsKey(slot.ToString()));

    private static void Reread()
    {
        if (folder is null)
        {
            return;
        }

        var now = clock();
        if (now < nextRead)
        {
            return;
        }

        nextRead = now + RereadMs;
        Change(Read(Path.Combine(folder, FileName)));
    }

    private static ColourVision Read(string path)
    {
        try
        {
            var text = ReadShared(path);
            readFailed = false;
            return text switch
            {
                nameof(ColourVision.RedGreen) => ColourVision.RedGreen,
                nameof(ColourVision.BlueYellow) => ColourVision.BlueYellow,
                _ => ColourVision.Standard,
            };
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Nothing has been chosen yet.
            readFailed = false;
        }
        catch (Exception ex)
        {
            if (!readFailed)
            {
                readFailed = true;
                failed?.Invoke("colour-vision read", ex);
            }

            return current;
        }

        return ColourVision.Standard;
    }

    // Shared for writing and deleting, so that another plugin can replace the file while this one reads it.
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > MaxFileBytes)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }

    private static void Change(ColourVision value)
    {
        if (value == current)
        {
            return;
        }

        current = value;
        generation++;
    }
}

// The gain, loss and warning colours for each choice, apart from each other under a simulation of that colour vision and
// readable on the preset panels of the same brightness.
internal static class ColourVisionPalettes
{
    public static readonly ThemeSlot[] Slots = [ThemeSlot.Gain, ThemeSlot.Loss, ThemeSlot.Warning];

    // Above this luminance, black text contrasts more with a panel than white text does.
    private const double LightPanel = 0.179;

    // In the order of Slots.
    private static readonly uint[] RedGreenDark = Colours(0x5ca5ff, 0xff7d66, 0xfac638);
    private static readonly uint[] RedGreenLight = Colours(0x1e60c0, 0x6c0618, 0x8a6000);
    private static readonly uint[] BlueYellowDark = Colours(0x4bd2a7, 0xfb6a6a, 0xfac638);
    private static readonly uint[] BlueYellowLight = Colours(0x117453, 0xb62820, 0x855800);

    // Replaces each of the three colours that the player has not set.
    public static ThemeColours Apply(ThemeColours colours, ColourVision vision, IReadOnlyDictionary<string, uint>? own)
    {
        if (vision == ColourVision.Standard)
        {
            return colours;
        }

        var light = ThemeColour.Luminance(colours[ThemeSlot.Panel]) > LightPanel;
        var safe = vision == ColourVision.RedGreen
            ? (light ? RedGreenLight : RedGreenDark)
            : (light ? BlueYellowLight : BlueYellowDark);
        for (var i = 0; i < Slots.Length; i++)
        {
            if (own is null || !own.ContainsKey(Slots[i].ToString()))
            {
                colours = colours.With(Slots[i], safe[i]);
            }
        }

        return colours;
    }

    // From 0xRRGGBB.
    private static uint[] Colours(params int[] rgb) =>
        rgb.Select(c => ThemeColour.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)).ToArray();
}
