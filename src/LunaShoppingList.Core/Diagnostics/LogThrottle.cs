namespace LunaShoppingList.Core;

/// <summary>Lets a repeating log line through at most once per interval for each key. Times are passed in. Thread-safe.</summary>
public sealed class LogThrottle(long intervalMs)
{
    /// <summary>Whether the line for <paramref name="key"/> may be written now; saying yes starts that key's interval.</summary>
    public bool Allow(string key, long nowMs)
    {
        lock (_last)
        {
            if (_last.TryGetValue(key, out var at) && nowMs - at < intervalMs)
                return false;
            _last[key] = nowMs;
            return true;
        }
    }

    private readonly Dictionary<string, long> _last = new(StringComparer.Ordinal);
}

/// <summary>
/// Decides which rounds of a repeating count query are logged: the first, one with items asked about for the first time, one
/// whose size differs from the last logged round, and otherwise one per <see cref="HeartbeatMs"/>. Times are passed in.
/// </summary>
public sealed class RoundLogGate
{
    /// <summary>How long identical rounds stay unlogged.</summary>
    public const long HeartbeatMs = 300_000;

    /// <summary>Whether this round is logged; saying yes remembers its size and time.</summary>
    public bool Allow(int items, bool hasFresh, long nowMs)
    {
        if (!hasFresh && items == _items && nowMs - _atMs < HeartbeatMs)
            return false;
        _items = items;
        _atMs = nowMs;
        return true;
    }

    // -1 items: nothing logged yet, so the first round always differs.
    private int _items = -1;
    private long _atMs;
}
