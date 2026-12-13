using System.Text;

namespace LunaShoppingList.Core;

/// <summary>Writes a report to a new file; an earlier one is never overwritten.</summary>
public static class ReportFile
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes <paramref name="text"/> into <paramref name="folder"/> under the first free name for the time.</summary>
    /// <returns>Where it was written, or why not. Only cancellation throws.</returns>
    public static DiagnosticWriteResult Write(string folder, DateTimeOffset createdAt, string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Directory.CreateDirectory(folder);
            var bytes = Utf8.GetBytes(text);
            for (var attempt = 1; attempt <= 100; attempt++)
            {
                var path = Path.Combine(folder, DiagnosticReport.FileName(createdAt, attempt));
                if (File.Exists(path))
                {
                    continue;
                }

                // Only a name taken in between moves on; a failed write deletes this call's own partial file and fails.
                FileStream stream;
                try
                {
                    stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                }
                catch (IOException) when (File.Exists(path))
                {
                    continue;
                }

                try
                {
                    using (stream)
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
                catch (Exception)
                {
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception)
                    {
                        // Best effort: the write failure is what is reported.
                    }

                    throw;
                }

                return DiagnosticWriteResult.Written(path);
            }

            return DiagnosticWriteResult.Failed("every file name for this second is taken, try again in a moment");
        }
        catch (Exception ex)
        {
            return DiagnosticWriteResult.Failed(ex.Message);
        }
    }
}

/// <summary>Runs one report at a time off the calling thread; disposing cancels the running one.</summary>
public sealed class ReportRunner : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cancel = new();
    private Task _task = Task.CompletedTask;
    private DiagnosticWriteResult? _last;
    private bool _disposed;

    /// <summary>True while a report is being made.</summary>
    public bool Running
    {
        get
        {
            lock (_gate)
            {
                return !_task.IsCompleted;
            }
        }
    }

    /// <summary>The newest finished report's result, or null.</summary>
    public DiagnosticWriteResult? Last => Volatile.Read(ref _last);

    /// <summary>The running (or last) report's task. It never faults.</summary>
    public Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _task;
            }
        }
    }

    /// <summary>Starts <paramref name="work"/> unless one is running or this is disposed.</summary>
    public bool Start(Func<CancellationToken, DiagnosticWriteResult> work)
    {
        lock (_gate)
        {
            if (_disposed || !_task.IsCompleted)
            {
                return false;
            }

            var token = _cancel.Token;
            _task = Task.Run(() =>
            {
                DiagnosticWriteResult result;
                try
                {
                    result = work(token);
                }
                catch (OperationCanceledException)
                {
                    result = DiagnosticWriteResult.Failed("the plugin was closed before the support log was finished");
                }
                catch (Exception ex)
                {
                    result = DiagnosticWriteResult.Failed(ex.Message);
                }

                Volatile.Write(ref _last, result);
            });
            return true;
        }
    }

    /// <summary>Cancels a running report and waits up to two seconds for it; later starts are refused.</summary>
    public void Dispose()
    {
        Task task;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            task = _task;
        }

        _cancel.Cancel();
        // The task never faults, so only the time limit can end this early.
        task.Wait(TimeSpan.FromSeconds(2));
    }
}
