// LunaPluginsLibrary (AGPL-3.0). Plugins get a copy of this file from the sync script: change it in the library, never in a plugin.
namespace LunaPluginsLibrary.Tables;

/// <summary>Runs a plugin's header style hook so a hook that throws can never break the table or leave the style half-pushed.</summary>
public sealed class SafeHeaderStyle
{
    private readonly Func<int, IDisposable?>? hook;

    /// <summary>Wraps a hook; null means no styling.</summary>
    public SafeHeaderStyle(Func<int, IDisposable?>? hook)
    {
        this.hook = hook;
    }

    /// <summary>True once the hook or a scope it returned has thrown; the hook is not called again after that.</summary>
    public bool Failed { get; private set; }

    /// <summary>Calls the hook for a column; null when there is no hook, it already failed, it returned null, or it threw.</summary>
    public IDisposable? Push(int column)
    {
        if (hook is null || Failed)
        {
            return null;
        }

        try
        {
            return hook(column);
        }
        catch (Exception)
        {
            Failed = true;
            return null;
        }
    }

    /// <summary>Disposes a scope from <see cref="Push"/>, swallowing anything it throws.</summary>
    public void Pop(IDisposable? scope)
    {
        if (scope is null)
        {
            return;
        }

        try
        {
            scope.Dispose();
        }
        catch (Exception)
        {
            Failed = true;
        }
    }
}
