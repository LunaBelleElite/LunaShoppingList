using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LunaShoppingList.Core;

// Ported from Luna Gil Tracker (same author, AGPL-3.0); LSL adds the content id rules and drops the ledger folder form.

/// <summary>A folder whose full path is replaced by a short label in a report.</summary>
/// <param name="Path">The full path as the computer knows it.</param>
/// <param name="Label">What is written instead, such as <c>&lt;config&gt;</c>.</param>
public sealed record DiagnosticPath(string Path, string Label);

/// <summary>Everything that must not appear in a report.</summary>
/// <param name="CharacterNames">The first is written as "Character 1", and so on.</param>
/// <param name="RetainerNames">The first is written as "Retainer 1". A null or blank name keeps its number and replaces nothing.</param>
/// <param name="UserName">The computer's user name, or null.</param>
/// <param name="Paths">Folders written as their label.</param>
public sealed record DiagnosticPrivacy(IReadOnlyList<string> CharacterNames, IReadOnlyList<string?> RetainerNames, string? UserName, IReadOnlyList<DiagnosticPath> Paths);

/// <summary>
/// Replaces private words in report text. Pure; never throws for any text. Privacy comes before readability: a name that is
/// also an ordinary word is replaced wherever it stands as a word of its own.
/// </summary>
/// <remarks>
/// In order: known folders become their label (either slash, any case, a space also written as %20); the user part of any
/// <c>\Users\</c>, <c>/home/</c> or <c>\Documents and Settings\</c> path becomes <c>&lt;user&gt;</c>; every GUID is cut to its
/// first eight characters; the number in an <c>owned-N.json</c> file name and any run of 15 or more digits (a character content
/// id) becomes <c>&lt;id&gt;</c>; then, in one pass so a replacement is never scanned again, character and retainer names and the
/// user name. Any apostrophe in a name matches any of them or none; a hyphen matches a hyphen, a space or nothing; each piece of
/// a hyphenated name with three or more letters is matched on its own. A full character or retainer name matches anywhere, any
/// case, inside another word too; a single part of a name, and the user name, only where no ASCII letter touches it on either
/// side. An "s" that ends the word after a name is read as a genitive and written as "'s". A name part of one letter is never
/// matched on its own.
/// </remarks>
public sealed class DiagnosticScrubber
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly Regex ProfileSegment = new(
        @"(?<=[\\/])(Users|home|Documents and Settings)([\\/]+)(?:[^\\/\r\n""'<>|:*?]|'(?=[\p{L}\p{N}]))+",
        Options, Timeout);

    private static readonly Regex LongId = new(
        @"(?<![0-9A-Fa-f])([0-9A-Fa-f]{8})-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}(?![0-9A-Fa-f])",
        RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex OwnedFile = new(@"(?<=owned-)\d+", Options, Timeout);

    private static readonly Regex ContentId = new(@"(?<!\d)\d{15,}(?!\d)", RegexOptions.CultureInvariant, Timeout);

    private readonly Regex? _paths;
    private readonly string[] _pathLabels;
    private readonly Regex? _names;
    private readonly string[] _nameReplacements;

    /// <summary>Prepares the replacements.</summary>
    /// <param name="privacy">What must not appear.</param>
    public DiagnosticScrubber(DiagnosticPrivacy privacy)
    {
        ArgumentNullException.ThrowIfNull(privacy);
        var paths = privacy.Paths
            .Where(p => !string.IsNullOrWhiteSpace(p.Path))
            .Select(p => (Pattern: PathPattern(p.Path), Length: p.Path.Length, p.Label))
            .Where(p => p.Pattern.Length > 0)
            .OrderByDescending(p => p.Length)
            .ToArray();
        _pathLabels = paths.Select(p => p.Label).ToArray();
        // A full stop after the path does not stop the match; a dot followed by more of a name does.
        _paths = paths.Length == 0
            ? null
            : new Regex(string.Join("|", paths.Select((p, i) => "(?<p" + i.ToString(CultureInfo.InvariantCulture) + ">" + p.Pattern + @"(?![\p{L}\p{N}_\-])(?!\.[\p{L}\p{N}]))")), Options, Timeout);

        var names = NamePatterns(privacy);
        _nameReplacements = names.Select(n => n.Replacement).ToArray();
        _names = names.Count == 0
            ? null
            : new Regex(
                string.Join("|", names.Select((n, i) => "(?<n" + i.ToString(CultureInfo.InvariantCulture) + ">"
                    + (n.Anywhere
                        ? "(?:" + n.Pattern + @")(?<gs>s(?![A-Za-z]))?"
                        : @"(?<![A-Za-z])(?:" + n.Pattern + @")(?<gs>s)?(?![A-Za-z])")
                    + ")")),
                Options, Timeout);
    }

    /// <summary>The text with every private word replaced.</summary>
    /// <param name="text">The text; null reads as empty.</param>
    /// <returns>The scrubbed text.</returns>
    public string Scrub(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            var s = text;
            if (_paths is not null)
            {
                s = _paths.Replace(s, m => _pathLabels[GroupIndex(m, "p", _pathLabels.Length)]);
            }

            s = ProfileSegment.Replace(s, m => m.Groups[1].Value + m.Groups[2].Value + "<user>");
            s = LongId.Replace(s, m => m.Groups[1].Value);
            s = OwnedFile.Replace(s, "<id>");
            s = ContentId.Replace(s, "<id>");
            if (_names is not null)
            {
                s = _names.Replace(s, m => _nameReplacements[GroupIndex(m, "n", _nameReplacements.Length)] + (m.Groups["gs"].Success ? "'s" : string.Empty));
            }

            return s;
        }
        catch (RegexMatchTimeoutException)
        {
            // Never let a slow match leak the original text.
            return "(this text was left out: it took too long to check for names)";
        }
    }

    private static int GroupIndex(Match m, string prefix, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (m.Groups[prefix + i.ToString(CultureInfo.InvariantCulture)].Success)
            {
                return i;
            }
        }

        return 0;
    }

    private static string PathPattern(string path)
    {
        var trimmed = path.Trim().TrimEnd('\\', '/');
        var sb = new StringBuilder(trimmed.Length * 2);
        var lastWasSeparator = false;
        foreach (var c in trimmed)
        {
            if (c is '\\' or '/')
            {
                if (!lastWasSeparator)
                {
                    sb.Append(@"[\\/]+");
                }

                lastWasSeparator = true;
                continue;
            }

            lastWasSeparator = false;
            sb.Append(c == ' ' ? "(?: |%20)" : Regex.Escape(c.ToString()));
        }

        return sb.ToString();
    }

    // Anywhere: a full character or retainer name, replaced even when other letters touch it.
    private sealed record NamePattern(string Pattern, string Replacement, int Rank, int Length, bool Anywhere = false);

    private static List<NamePattern> NamePatterns(DiagnosticPrivacy privacy)
    {
        var list = new List<NamePattern>();
        for (var i = 0; i < privacy.CharacterNames.Count; i++)
        {
            var label = "Character " + (i + 1).ToString(CultureInfo.InvariantCulture);
            var name = (privacy.CharacterNames[i] ?? string.Empty).Trim();
            var parts = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }

            if (parts.Length > 1)
            {
                // The full name with any separator (or none) between its parts.
                var joined = string.Join(@"(?:\s+|%20|\+|_|\.)?", parts.Select(Flexible));
                list.Add(new NamePattern(joined, label, 0, name.Length, Anywhere: true));
            }

            AddLiteral(list, name, label, parts.Length > 1 ? 1 : 2, anywhere: true);
            for (var p = 0; p < parts.Length && parts.Length > 1; p++)
            {
                var which = p == 0 ? " first name" : p == parts.Length - 1 ? " last name" : " name";
                AddLiteral(list, parts[p], label + which, 3);
                AddPieces(list, parts[p], label + which);
            }
        }

        for (var i = 0; i < privacy.RetainerNames.Count; i++)
        {
            var name = (privacy.RetainerNames[i] ?? string.Empty).Trim();
            var label = "Retainer " + (i + 1).ToString(CultureInfo.InvariantCulture);
            AddLiteral(list, name, label, 2, anywhere: true);
            AddPieces(list, name, label);
        }

        AddLiteral(list, (privacy.UserName ?? string.Empty).Trim(), "<user>", 2);

        // Longer, fuller forms first, so a full name wins over its parts and an encoded form over its plain one.
        // The first registration of a pattern wins, so two characters sharing a first name both use the earlier number.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return list
            .Select((n, order) => (n, order))
            .OrderBy(x => x.n.Rank == 0 ? 0 : 1)
            .ThenByDescending(x => x.n.Length)
            .ThenBy(x => x.order)
            .Select(x => x.n)
            .Where(n => seen.Add(n.Pattern))
            .ToList();
    }

    private static void AddLiteral(List<NamePattern> list, string text, string replacement, int rank, bool anywhere = false)
    {
        if (text.Length < 2)
        {
            return;
        }

        // The name as written, with any apostrophe and any hyphen; then its URL-encoded form exactly.
        list.Add(new NamePattern(Flexible(text), replacement, rank, text.Length, anywhere));
        var escaped = Uri.EscapeDataString(text);
        if (!string.Equals(escaped, text, StringComparison.OrdinalIgnoreCase))
        {
            list.Add(new NamePattern(Regex.Escape(escaped), replacement, rank, escaped.Length, anywhere));
        }
    }

    // Each piece of a hyphenated name with three or more letters, on its own, with the label of the whole part.
    private static void AddPieces(List<NamePattern> list, string part, string replacement)
    {
        var pieces = part.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (pieces.Length < 2)
        {
            return;
        }

        foreach (var piece in pieces)
        {
            if (piece.Count(char.IsLetter) >= 3)
            {
                list.Add(new NamePattern(Flexible(piece), replacement, 4, piece.Length));
            }
        }
    }

    // Straight, right and left curly, modifier letter apostrophe, modifier letter prime, backtick, acute accent.
    private const string Apostrophes = "'’‘ʼʹ`´";
    private const string AnyApostrophe = "(?:['’‘ʼʹ`´]|%27)?";
    private const string AnyHyphen = @"(?:-|\s+|%20)?";

    // The pattern for a name written any of the ways a player might: any apostrophe or none, a hyphen as a hyphen, a space or nothing.
    private static string Flexible(string text)
    {
        var sb = new StringBuilder(text.Length * 4);
        foreach (var c in text)
        {
            sb.Append(Apostrophes.Contains(c, StringComparison.Ordinal) ? AnyApostrophe : c == '-' ? AnyHyphen : Regex.Escape(c.ToString()));
        }

        return sb.ToString();
    }
}
