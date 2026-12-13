using System.Text;

namespace LunaShoppingList.Core;

/// <summary>
/// The plugin's own log file, <c>plugin.log</c> in the folder given, with one previous file (<c>plugin.previous.log</c>). It keeps
/// every line it is given, Debug ones included, and appends across sessions. The file is opened and closed for each record, so
/// what was logged survives the process dying and no handle goes stale when another client moves the file. When a record would
/// take the file past <see cref="PluginLogFormat.CapBytes"/> the file is moved over the previous one first. Two game clients
/// share the folder, so each write is made under a <see cref="FileGate"/>; when the other client does not give it up in time
/// the line is appended without it and nothing is moved. Thread-safe, and writing never throws: the first failure is reported
/// once through the callback given at construction (which must not log back into this file), and after three write failures
/// in a row the file stops trying for <see cref="RetryAfterMs"/>, then tries one line, and so on until a write works. A failed
/// move is not counted: the line is still appended, the move is tried again after another <see cref="RotateRetryWrites"/> lines
/// (written or skipped, so the retry never stalls), and past twice the cap new lines are skipped until a move works. A
/// successful write resets the count.
/// </summary>
public sealed class PluginLogFile : IDisposable
{
    private const int MaxFailures = 3;

    /// <summary>How long the file is left alone after three failures in a row.</summary>
    private const long RetryAfterMs = 5_000;

    /// <summary>How many more lines are offered after a failed move before the move is tried again (counted whether written or skipped).</summary>
    private const int RotateRetryWrites = 50;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly object _gate = new();
    private readonly string _path;
    private readonly string _previousPath;
    private readonly Action<Exception>? _onFirstFailure;
    private readonly Func<long> _milliseconds;
    private long _retryAt;
    private int _failures;
    private bool _reported;
    private int _writesUntilRotate;
    private bool _disposed;

    /// <summary>Prepares the file in <paramref name="directory"/>, creating the folder. Opens nothing yet.</summary>
    /// <param name="directory">The folder for the two files.</param>
    /// <param name="onFirstFailure">Told about the first failure only; must write somewhere other than this file.</param>
    /// <param name="milliseconds">A monotonic clock in milliseconds, for the wait before a retry; null uses the computer's.</param>
    public PluginLogFile(string directory, Action<Exception>? onFirstFailure, Func<long>? milliseconds = null)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "plugin.log");
        _previousPath = Path.Combine(directory, "plugin.previous.log");
        _onFirstFailure = onFirstFailure;
        _milliseconds = milliseconds ?? (() => Environment.TickCount64);
    }

    /// <summary>Adds one record (it may span several lines) and a newline, closing the file at once so nothing is lost if the game closes.</summary>
    /// <param name="record">The formatted record.</param>
    public void Write(string record)
    {
        Exception? first = null;
        lock (_gate)
        {
            if (_disposed || (_failures >= MaxFailures && _milliseconds() < _retryAt))
            {
                return;
            }

            try
            {
                var bytes = Utf8.GetBytes(record + "\n");
                using var gate = FileGate.Enter(_path, FileGate.Wait);
                var stream = Open();
                try
                {
                    // Without the gate the other client may be moving the file right now, so only the holder moves it.
                    if (gate.Held && PluginLogFormat.ShouldRotate(stream.Length, bytes.Length, PluginLogFormat.CapBytes) && --_writesUntilRotate <= 0)
                    {
                        stream.Dispose();
                        var failed = TryRotate();
                        if (failed is not null)
                        {
                            _writesUntilRotate = RotateRetryWrites;
                            first = Report(failed);
                        }

                        stream = Open();
                    }

                    // When the move keeps failing (another program holds the file) the line is skipped rather than grow without end.
                    if (stream.Length + bytes.Length <= 2L * PluginLogFormat.CapBytes)
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        _failures = 0;
                    }
                }
                finally
                {
                    stream.Dispose();
                }
            }
            catch (Exception ex)
            {
                if (++_failures >= MaxFailures)
                {
                    _retryAt = _milliseconds() + RetryAfterMs;
                }

                first ??= Report(ex);
            }
        }

        if (first is not null)
        {
            try
            {
                _onFirstFailure?.Invoke(first);
            }
            catch (Exception)
            {
                // Reporting the failure must never throw into the game or loop back here.
            }
        }
    }

    /// <summary>Formats one log call and writes it. Never throws, whatever the template, values or exception are.</summary>
    /// <param name="at">When it was logged.</param>
    /// <param name="level">The level.</param>
    /// <param name="template">The message template.</param>
    /// <param name="values">The template's values, or null.</param>
    /// <param name="exception">The exception, or null.</param>
    public void Record(DateTimeOffset at, PluginLogLevel level, string? template, IReadOnlyList<object?>? values, Exception? exception)
    {
        try
        {
            string? exceptionText = null;
            if (exception is not null)
            {
                try
                {
                    exceptionText = exception.ToString();
                }
                catch (Exception)
                {
                    exceptionText = exception.GetType().FullName + " (its text could not be read)";
                }
            }

            Write(PluginLogFormat.Line(at, level, LogTemplate.Render(template, values), exceptionText));
        }
        catch (Exception)
        {
            // The file must never throw into the game; the host's own log still gets the line.
        }
    }

    /// <summary>The newest lines of the previous and current files together, oldest first.</summary>
    /// <param name="max">How many lines at most.</param>
    /// <returns>The lines, or null with the reason when nothing could be read.</returns>
    public (IReadOnlyList<string>? Lines, string? Error) ReadRecent(int max)
    {
        lock (_gate)
        {
            try
            {
                using var gate = FileGate.Enter(_path, FileGate.Wait);
                var previous = ReadLines(_previousPath);
                var current = ReadLines(_path);
                if (previous is null && current is null)
                {
                    return (null, "The plugin log file does not exist yet.");
                }

                return (PluginLogFormat.Tail(previous, current, max), null);
            }
            catch (Exception ex)
            {
                return (null, "The plugin log file could not be read (" + ex.GetType().Name + ").");
            }
        }
    }

    /// <summary>Closes the file. Later writes are ignored.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }
    }

    // Unbuffered: the write goes to the system at once, and a failed one leaves nothing behind to be written on close.
    private FileStream Open() => new(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);

    // Moves the full file over the previous one. Null when it worked, else what failed.
    private Exception? TryRotate()
    {
        try
        {
            File.Move(_path, _previousPath, overwrite: true);
            _writesUntilRotate = 0;
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    // The first failure of the session, handed to the callback once (outside the lock); null for every later one.
    private Exception? Report(Exception ex)
    {
        if (_reported)
        {
            return null;
        }

        _reported = true;
        return ex;
    }

    private static List<string>? ReadLines(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: true);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return lines;
    }
}
