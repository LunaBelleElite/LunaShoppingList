using System.Text;
using System.Text.Json;

namespace LunaShoppingList.Core;

// Ported from Luna Gil Tracker (same author, AGPL-3.0).

/// <summary>The character and retainer names the plugin has seen, oldest first.</summary>
/// <param name="Characters">Character names.</param>
/// <param name="Retainers">Retainer names.</param>
public sealed record KnownNames(IReadOnlyList<string> Characters, IReadOnlyList<string> Retainers);

/// <summary>
/// The format of the known-names file: every character and retainer name the plugin has seen, kept so a renamed, dismissed or
/// never-recorded name is still replaced in a later support log. It is never written into a report. Pure; never throws.
/// </summary>
public static class KnownNamesBook
{
    /// <summary>The most names kept of each kind; past it the oldest are dropped.</summary>
    public const int MaxPerKind = 200;

    private const int MaxNameChars = 64;

    /// <summary>An empty book.</summary>
    public static KnownNames Empty { get; } = new([], []);

    /// <summary>Reads the file text. A missing, damaged or odd file reads as whatever names it still holds, or none.</summary>
    public static KnownNames Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.ValueKind != JsonValueKind.Object
                ? Empty
                : Add(Empty, Strings(doc.RootElement, "characters"), Strings(doc.RootElement, "retainers")).Book;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    /// <summary>The file text.</summary>
    public static string Serialize(KnownNames names) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["version"] = 1,
        ["characters"] = names.Characters,
        ["retainers"] = names.Retainers,
    });

    /// <summary>
    /// Adds the names not yet known (trimmed; compared ignoring case; blank and overlong names are skipped). Past
    /// <see cref="MaxPerKind"/> the oldest names are dropped. Changed says whether anything was added.
    /// </summary>
    public static (KnownNames Book, bool Changed) Add(KnownNames book, IEnumerable<string?> characters, IEnumerable<string?> retainers)
    {
        var (c, changedC) = Merge(book.Characters, characters);
        var (r, changedR) = Merge(book.Retainers, retainers);
        return changedC || changedR ? (new KnownNames(c, r), true) : (book, false);
    }

    private static (IReadOnlyList<string> List, bool Changed) Merge(IReadOnlyList<string> known, IEnumerable<string?> seen)
    {
        var list = known.ToList();
        var set = new HashSet<string>(list, StringComparer.OrdinalIgnoreCase);
        var changed = false;
        foreach (var raw in seen)
        {
            var name = raw?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameChars || !set.Add(name))
            {
                continue;
            }

            list.Add(name);
            changed = true;
        }

        if (list.Count > MaxPerKind)
        {
            list.RemoveRange(0, list.Count - MaxPerKind);
        }

        return (list, changed);
    }

    private static IEnumerable<string?> Strings(JsonElement root, string property) =>
        root.TryGetProperty(property, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()).ToArray()
            : [];
}

/// <summary>
/// <c>&lt;config&gt;/known-names.json</c>, in the format of <see cref="KnownNamesBook"/>. Thread-safe (one lock); never throws;
/// written only when a new name is added. Two game clients share it, so every save and read is made under a <see cref="FileGate"/>
/// and joins what is on disk with what this client knows. A save that fails, or finds the other client holding the gate, stays
/// pending, so a later call tries again.
/// </summary>
public sealed class KnownNamesFile(string configDirectory)
{
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(configDirectory, "known-names.json");
    private KnownNames? _book;
    private bool _failedOnce;
    private bool _unsaved;

    /// <summary>Adds the names not yet known.</summary>
    /// <returns>A short reason the first time the file could not be read or written (for the caller to log), otherwise null.</returns>
    public string? Add(IEnumerable<string?> characters, IEnumerable<string?> retainers)
    {
        lock (_gate)
        {
            try
            {
                var (book, changed) = KnownNamesBook.Add(Load(), characters, retainers);
                _book = book;
                _unsaved |= changed;
                if (_unsaved)
                {
                    Save(book);
                }

                return null;
            }
            catch (Exception ex)
            {
                if (_failedOnce)
                {
                    return null;
                }

                _failedOnce = true;
                return ex.GetType().Name;
            }
        }
    }

    /// <summary>The names known so far, the other client's included; only this client's when the file cannot be read.</summary>
    public KnownNames Read()
    {
        lock (_gate)
        {
            try
            {
                using var gate = FileGate.Enter(_path, FileGate.Wait);
                return _book = Join(ReadDisk(), _book ?? KnownNamesBook.Empty);
            }
            catch (Exception)
            {
                return _book ?? KnownNamesBook.Empty;
            }
        }
    }

    private void Save(KnownNames book)
    {
        using var gate = FileGate.Enter(_path, FileGate.Wait);
        if (!gate.Held)
        {
            return;
        }

        var joined = Join(ReadDisk(), book);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, KnownNamesBook.Serialize(joined), new UTF8Encoding(false));
            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            // Gone already when the move worked; deleting a missing file does nothing.
            File.Delete(temp);
        }

        _book = joined;
        _unsaved = false;
    }

    private static KnownNames Join(KnownNames first, KnownNames second) =>
        KnownNamesBook.Add(first, second.Characters, second.Retainers).Book;

    private KnownNames ReadDisk() => KnownNamesBook.Parse(File.Exists(_path) ? File.ReadAllText(_path) : null);

    private KnownNames Load() => _book ??= ReadDisk();
}
