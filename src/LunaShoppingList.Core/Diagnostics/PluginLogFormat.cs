using System.Globalization;
using System.Text;

namespace LunaShoppingList.Core;

/// <summary>How serious a plugin log line is, from least to most.</summary>
public enum PluginLogLevel : byte
{
    /// <summary>Detailed tracing.</summary>
    Verbose,

    /// <summary>Debugging detail; kept in the plugin's own file even when the host's log leaves it out.</summary>
    Debug,

    /// <summary>Ordinary information.</summary>
    Information,

    /// <summary>A possible problem.</summary>
    Warning,

    /// <summary>A failure the plugin recovered from.</summary>
    Error,

    /// <summary>A failure the plugin could not recover from.</summary>
    Fatal,
}

/// <summary>The plugin's own log file: how a line is written, when the file is rotated, and how the newest lines are picked. Pure.</summary>
public static class PluginLogFormat
{
    /// <summary>The size a log file may grow to before it is moved aside as the previous file (1 MiB).</summary>
    public const long CapBytes = 1_048_576;

    /// <summary>The longest message kept, and the longest exception text; a longer one is cut and ends with "(cut)".</summary>
    public const int MaxMessageChars = 8000;

    private const string Indent = "    ";

    /// <summary>The three-letter code written for a level.</summary>
    /// <param name="level">The level.</param>
    /// <returns>VRB, DBG, INF, WRN, ERR or FTL.</returns>
    public static string Code(PluginLogLevel level) => level switch
    {
        PluginLogLevel.Verbose => "VRB",
        PluginLogLevel.Debug => "DBG",
        PluginLogLevel.Information => "INF",
        PluginLogLevel.Warning => "WRN",
        PluginLogLevel.Error => "ERR",
        PluginLogLevel.Fatal => "FTL",
        _ => "???",
    };

    /// <summary>
    /// One log record: the UTC time with milliseconds, the level code in brackets and the message. Further lines of the message
    /// and every line of the exception follow, each indented by four spaces, so every record starts with its time.
    /// </summary>
    /// <param name="at">When it was logged.</param>
    /// <param name="level">The level.</param>
    /// <param name="message">The rendered message; null reads as empty.</param>
    /// <param name="exception">The exception's full text with its stack trace, or null.</param>
    /// <returns>The record, lines joined by <c>\n</c>, without a trailing newline.</returns>
    public static string Line(DateTimeOffset at, PluginLogLevel level, string? message, string? exception)
    {
        var text = Capped(message ?? string.Empty);

        var sb = new StringBuilder(text.Length + 40);
        sb.Append(at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture))
            .Append(" [").Append(Code(level)).Append("] ");
        var first = true;
        foreach (var part in SplitLines(text))
        {
            if (!first)
            {
                sb.Append('\n').Append(Indent);
            }

            sb.Append(part);
            first = false;
        }

        if (!string.IsNullOrEmpty(exception))
        {
            foreach (var part in SplitLines(Capped(exception)))
            {
                sb.Append('\n').Append(Indent).Append(part);
            }
        }

        return sb.ToString();
    }

    // The log file is not scrubbed, and a cut inside a name leaves a fragment a later name replacement can no longer recognise,
    // so the cut moves back over the word it lands in: letters, digits, any apostrophe, a hyphen and the separators a name can
    // be written with (% _ . +). It stops at a space, a slash or any other mark. A run of more than MaxBackOff such characters
    // is not a name and is cut where it stands. A high surrogate is never left alone.
    private const int MaxBackOff = 100;

    private static string Capped(string text) =>
        text.Length <= MaxMessageChars ? text : text[..CutPoint(text, MaxMessageChars)] + "...(cut)";

    private static int CutPoint(string text, int limit)
    {
        var cut = limit;
        if (!IsWordChar(text[limit]))
        {
            // The cut falls between words: nothing to drop.
            return char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
        }

        while (cut > 0 && limit - cut < MaxBackOff && IsWordChar(text[cut - 1]))
        {
            cut--;
        }

        if (cut > 0 && limit - cut >= MaxBackOff && IsWordChar(text[cut - 1]))
        {
            cut = limit;
        }

        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
        {
            cut--;
        }

        return cut;
    }

    private static bool IsWordChar(char c) =>
        char.IsLetterOrDigit(c) || char.IsSurrogate(c) || c is '\'' or '’' or '‘' or 'ʼ' or 'ʹ' or '`' or '´' or '-' or '%' or '_' or '.' or '+';

    /// <summary>Whether the file must be moved aside before a record is added: only when it is not empty and the record would take it past the cap.</summary>
    /// <param name="currentBytes">The file's size now.</param>
    /// <param name="incomingBytes">The size of the record to add.</param>
    /// <param name="capBytes">The cap.</param>
    /// <returns>True to rotate first.</returns>
    public static bool ShouldRotate(long currentBytes, long incomingBytes, long capBytes) =>
        currentBytes > 0 && currentBytes + incomingBytes > capBytes;

    /// <summary>The newest lines: the end of the current file, reaching back into the previous file only when the current one has too few.</summary>
    /// <param name="previous">The previous file's lines, oldest first, or null.</param>
    /// <param name="current">The current file's lines, oldest first, or null.</param>
    /// <param name="max">How many lines at most.</param>
    /// <returns>The lines, oldest first.</returns>
    public static IReadOnlyList<string> Tail(IReadOnlyList<string>? previous, IReadOnlyList<string>? current, int max)
    {
        if (max <= 0)
        {
            return Array.Empty<string>();
        }

        var all = (previous ?? Array.Empty<string>()).Concat(current ?? Array.Empty<string>()).ToList();
        return all.Count <= max ? all : all.GetRange(all.Count - max, max);
    }

    private static IEnumerable<string> SplitLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
}
