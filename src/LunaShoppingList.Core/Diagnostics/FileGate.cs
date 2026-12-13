using System.Security.Cryptography;
using System.Text;

namespace LunaShoppingList.Core;

/// <summary>
/// A lock on one file path, shared by every process of this user: two game clients share the plugin's folder. Entering waits
/// no longer than asked and never throws; <see cref="Held"/> says whether it worked. Dispose on the same thread.
/// </summary>
internal sealed class FileGate : IDisposable
{
    /// <summary>How long to wait for another client before going on without the gate.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(250);

    private readonly Mutex? _mutex;

    private FileGate(Mutex? mutex, bool held)
    {
        _mutex = mutex;
        Held = held;
    }

    public bool Held { get; }

    /// <summary>The named mutex for <paramref name="path"/>; the same file written in another case gives the same name.</summary>
    internal static string Name(string path) =>
        "LunaShoppingList-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));

    public static FileGate Enter(string path, TimeSpan wait)
    {
        Mutex? mutex = null;
        var held = false;
        try
        {
            mutex = new Mutex(false, Name(path));
            held = mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            held = true; // the client holding it died; the gate is ours now
        }
        catch (Exception)
        {
            // The mutex cannot be made (one client runs elevated, say): go on without it.
        }

        return new FileGate(mutex, held);
    }

    public void Dispose()
    {
        if (Held)
        {
            _mutex!.ReleaseMutex();
        }

        _mutex?.Dispose();
    }
}
